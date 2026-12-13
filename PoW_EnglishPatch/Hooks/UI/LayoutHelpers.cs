using System.Collections.Generic;
using System.Reflection;
using System.Text;

using HarmonyLib;

using Heluo.Data;
using Heluo.Manager;
using Heluo.Platform;
using Heluo.UI;

using UnityEngine;
using UnityEngine.UI;

namespace EnglishPatch.Hooks
{
    /*
     * Watches a buff label drawn twice as big and shrunk by half (WGBufferIcon_SetBufferOverlay_Hook.Sharpen): if an
     * animation sets its scale, the halving is gone and it would be shown twice as big, so it goes back to the game's way.
     * Only compares the scale, once per frame.
     */
    public class SharpLabelGuard : MonoBehaviour
    {
        private Vector3 _Scale;

        public void Watch(Vector3 scale)
        {
            _Scale = scale;
        }

        private void LateUpdate()
        {
            if (transform.localScale == _Scale)
            {
                return;
            }
            Text label = GetComponent<Text>();
            if (label != null)
            {
                WGBufferIcon_SetBufferOverlay_Hook.Unsharpen(label);
            }
            Destroy(this);
        }
    }

    /*
     * Keeps a picture smaller than the game makes it, with its left edge where it was. Its size is changed, not its scale, so
     * what sits inside it (a tab name) keeps its own size. Applied again right before each frame is drawn, so an animation
     * that sets the picture's size or position does not undo it: a value the animation set becomes the new base, a value we
     * set ourselves is left alone (so nothing shrinks twice).
     */
    internal static class IconSizer
    {
        private class Entry
        {
            public float Scale;
            public Vector2 BaseSize;
            public Vector2 BasePosition;
            public Vector2 SetSize;
            public Vector2 SetPosition;
        }

        private static readonly Dictionary<RectTransform, Entry> _Entries = new Dictionary<RectTransform, Entry>();
        private static bool _Subscribed;

        public static void Shrink(RectTransform icon, float scale)
        {
            if (!_Entries.TryGetValue(icon, out Entry entry))
            {
                entry = new Entry { Scale = scale, BaseSize = icon.sizeDelta, BasePosition = icon.anchoredPosition, SetSize = new Vector2(float.NaN, float.NaN) };
                TextUtil.Prune(_Entries);
                _Entries[icon] = entry;
            }
            Apply(icon, entry);
            if (!_Subscribed)
            {
                Canvas.willRenderCanvases += ApplyAll;
                _Subscribed = true;
            }
        }

        private static void Apply(RectTransform icon, Entry entry)
        {
            if (icon.sizeDelta != entry.SetSize)
            {
                entry.BaseSize = icon.sizeDelta;
            }
            if (icon.anchoredPosition != entry.SetPosition)
            {
                entry.BasePosition = icon.anchoredPosition;
            }
            entry.SetSize = entry.BaseSize * entry.Scale;
            //The size changes around the pivot, the left edge goes back to where it was
            entry.SetPosition = entry.BasePosition - new Vector2(icon.pivot.x * (entry.BaseSize.x - entry.SetSize.x), 0f);
            if (icon.sizeDelta != entry.SetSize)
            {
                icon.sizeDelta = entry.SetSize;
            }
            if (icon.anchoredPosition != entry.SetPosition)
            {
                icon.anchoredPosition = entry.SetPosition;
            }
        }

        private static readonly List<RectTransform> _Gone = new List<RectTransform>();

        private static void ApplyAll()
        {
            foreach (var pair in _Entries)
            {
                //An icon destroyed with its screen compares equal to null
                if (pair.Key == null)
                {
                    _Gone.Add(pair.Key);
                }
                else if (pair.Key.gameObject.activeInHierarchy)
                {
                    Apply(pair.Key, pair.Value);
                }
            }
            foreach (RectTransform gone in _Gone)
            {
                _Entries.Remove(gone);
            }
            _Gone.Clear();
        }
    }

    /*
     * Labels on a plate (relationship screen: Friendship, Send Gifts, Outings, the hobbies, the Ability tags): Unity puts
     * the line of a text in the middle of its box, but the capitals of the English fonts are drawn low in that line, so
     * the words sat on the bottom edge of their plate. The drawn letters are measured and moved to the middle of the
     * plate behind them (the nearest image around the label, at most a few times as tall as the letters).
     * Moved from where the label is in the prefab every time, nothing moves when no plate is found.
     */
    /*
     * Size and position a rect has in the prefab, kept the first time it is seen: widgets are reused and placed again and
     * again, every placing starts from these.
     */
    internal struct RectGeometry
    {
        public Vector2 SizeDelta;
        public Vector2 AnchoredPosition;

        public static void Restore(Dictionary<RectTransform, RectGeometry> originals, RectTransform rect)
        {
            if (!originals.TryGetValue(rect, out RectGeometry original))
            {
                original = new RectGeometry { SizeDelta = rect.sizeDelta, AnchoredPosition = rect.anchoredPosition };
                TextUtil.Prune(originals);
                originals[rect] = original;
            }
            rect.sizeDelta = original.SizeDelta;
            rect.anchoredPosition = original.AnchoredPosition;
        }
    }

    internal static class PlateCenter
    {
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();
        private const float MaxPlateHeight = 3.5f;

        public static void CenterOnPlate(Text text)
        {
            if (text != null)
            {
                LayoutSettler.PlaceUntilSettled(text, () => Place(text));
            }
        }

        private static void Place(Text text)
        {
            if (text == null || !text.isActiveAndEnabled)
            {
                return;
            }
            RectTransform rect = text.rectTransform;
            Vector2 origin = InkLayout.AtOrigin(_Origin, rect);
            if (rect.parent == null || string.IsNullOrEmpty(text.text))
            {
                return;
            }

            //The plate is looked for around the drawn letters: a label box can be much bigger than its plate (the words at its bottom)
            Vector3? ink = InkLayout.InkCenter(text);
            Image plate = ink == null ? null : PlateOf(text, ink.Value);
            if (LayoutLog.Enabled) LayoutLog.Once("plate " + text.GetInstanceID(), "Plate label '" + text.text + "': " + LayoutLog.Describe(text)
                + ", plate " + (plate == null ? "not found" : "'" + plate.name + "' size " + LayoutLog.V(plate.rectTransform.rect.size))
                + ", in " + Path(text.transform));
            if (ink == null)
            {
                return;
            }
            //No plate of its own (the hobby plates are part of a bigger picture): the label's box is the size of the band
            //it is drawn on, the letters go in the middle of the box
            RectTransform target = plate != null ? plate.rectTransform : rect;
            Vector3 middle = plate != null ? InkLayout.DrawnMiddle(plate) : rect.TransformPoint(rect.rect.center);
            Vector3 plateSize = rect.parent.InverseTransformVector(target.TransformVector(target.rect.size));
            //Within the plate, a bigger move is a measure gone wrong, unless the letters moved there fit inside the plate
            if (!InkLayout.MoveInk(rect, origin, ink.Value, middle, new Vector2(Mathf.Abs(plateSize.x) / 4f, Mathf.Abs(plateSize.y) / 2f), out Vector3 shift)
                && InkFits(text, target, middle - ink.Value))
            {
                rect.anchoredPosition = origin + new Vector2(shift.x, shift.y);
            }
        }

        //Whether the drawn letters, moved by move (world), are inside the plate
        private static bool InkFits(Text text, RectTransform plate, Vector3 move)
        {
            Rect? ink = InkLayout.InkRect(text);
            if (ink == null)
            {
                return false;
            }
            Vector3[] corners = new Vector3[4];
            plate.GetWorldCorners(corners);
            Rect moved = ink.Value;
            moved.position += new Vector2(move.x, move.y);
            return moved.xMin >= Mathf.Min(corners[0].x, corners[2].x) && moved.xMax <= Mathf.Max(corners[0].x, corners[2].x)
                && moved.yMin >= Mathf.Min(corners[0].y, corners[1].y) && moved.yMax <= Mathf.Max(corners[0].y, corners[1].y);
        }

        private static string Path(Transform t)
        {
            string path = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }

        //The smallest image around the drawn letters, among the images of the label's parent and grandparent (not the label's own)
        private static Image PlateOf(Text text, Vector3 middle)
        {
            Vector3[] corners = new Vector3[4];
            float letters = Mathf.Abs(text.rectTransform.TransformVector(new Vector3(0f, text.fontSize, 0f)).y);
            Transform root = text.transform.parent.parent ?? text.transform.parent;

            Image best = null;
            float bestArea = float.MaxValue;
            foreach (Image image in root.GetComponentsInChildren<Image>())
            {
                Transform t = image.transform;
                if (t == text.transform || t.IsChildOf(text.transform))
                {
                    continue;
                }
                if (!image.isActiveAndEnabled || image.sprite == null)
                {
                    continue;
                }
                image.rectTransform.GetWorldCorners(corners);
                float width = corners[2].x - corners[0].x, height = corners[1].y - corners[0].y;
                if (middle.x < corners[0].x || middle.x > corners[2].x || middle.y < corners[0].y || middle.y > corners[1].y
                    || height < letters * 0.8f || height > letters * MaxPlateHeight)
                {
                    continue;
                }
                if (width * height < bestArea)
                {
                    best = image;
                    bestArea = width * height;
                }
            }
            return best;
        }
    }

    /*
     * Does a placing again every frame for a moment after a widget is updated: screens slide in and finish their layout in
     * the next frames, until then the places measured can be off. The placing must give the same result when done again.
     */
    public class LayoutSettler : MonoBehaviour
    {
        //Longest time a placing is repeated, for screens that slide in slowly
        private const float Duration = 1f;
        //Frames always placed after an update, the layout of the screen settles in those
        private const int SettleFrames = 3;
        //Frames without the widget moving or changing size after which the placing stops
        private const int StillFrames = 3;

        private System.Action _Place;
        private float _Until;
        private int _Frames;
        private int _Still;
        private Matrix4x4 _LastMatrix;
        private Vector2 _LastSize;

        public static void PlaceUntilSettled(Component widget, System.Action place)
        {
            if (widget == null || place == null)
            {
                return;
            }
            LayoutSettler settler = widget.GetComponent<LayoutSettler>();
            if (settler == null)
            {
                settler = widget.gameObject.AddComponent<LayoutSettler>();
            }
            settler._Place = place;
            settler._Until = Time.unscaledTime + Duration;
            settler._Frames = 0;
            settler._Still = 0;
            settler.enabled = true;
            //Placed once right away too, so the first frame drawn is already right when the layout is ready
            settler.Place();
        }

        /*
         * Placed on the first frames after the update, then only on frames where the widget moved or changed size
         * (sliding in, the screen size changing), and stopped once it has been still for a few frames.
         */
        private void LateUpdate()
        {
            if (_Place == null || Time.unscaledTime > _Until)
            {
                enabled = false;
                return;
            }

            Matrix4x4 matrix = transform.localToWorldMatrix;
            RectTransform rect = transform as RectTransform;
            Vector2 size = rect != null ? rect.rect.size : Vector2.zero;
            bool moved = matrix != _LastMatrix || size != _LastSize;
            _LastMatrix = matrix;
            _LastSize = size;

            _Frames++;
            if (_Frames > SettleFrames && !moved)
            {
                if (++_Still >= StillFrames)
                {
                    enabled = false;
                }
                return;
            }
            _Still = 0;
            Place();
        }

        private void Place()
        {
            try
            {
                _Place();
            }
            catch (System.Exception e)
            {
                Debug.LogError("[EnglishPatch] Could not place " + name + ": " + e.Message);
                _Place = null;
                enabled = false;
            }
        }
    }

    /*
     * BepInEx/EnglishPatch_Layout.log: how texts were measured and moved (Turn label, key numbers), one line per text,
     * to find what goes wrong on another PC or with another font. Started empty every time the game starts.
     * Only when LayoutLog is on in the config file, the lines are not even put together otherwise.
     */
    internal static class LayoutLog
    {
        public static bool Enabled => EnglishPatch.LayoutLog;

        private static readonly string _Path = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "EnglishPatch_Layout.log");
        private static readonly HashSet<string> _Written = new HashSet<string>();
        private static bool _Started;

        public static void Once(string key, string line)
        {
            if (!_Written.Add(key))
            {
                return;
            }
            try
            {
                if (!_Started)
                {
                    _Started = true;
                    System.IO.File.WriteAllText(_Path, "English Patch layout log, screen " + Screen.width + "x" + Screen.height + "\n");
                }
                System.IO.File.AppendAllText(_Path, System.DateTime.Now.ToString("HH:mm:ss ") + line + "\n");
            }
            catch (System.Exception)
            {
                //The log is only a help, a file that cannot be written is left alone
            }
        }

        public static string Describe(Text text)
        {
            if (text == null)
            {
                return "none";
            }
            RectTransform rect = text.rectTransform;
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return "'" + text.text.Replace("\n", "\\n") + "' (" + text.name + ") font " + (text.font != null ? text.font.name : "none") + " size " + text.fontSize
                + " align " + text.alignment + " color " + text.color + " active " + text.isActiveAndEnabled
                + " area " + LayoutLog.V(rect.rect.size) + " at " + LayoutLog.V((corners[0] + corners[2]) / 2f) + " scale " + LayoutLog.V(rect.lossyScale);
        }

        public static string V(Vector2 v)
        {
            return "(" + v.x.ToString("F1") + ", " + v.y.ToString("F1") + ")";
        }

        public static string V(Vector3 v)
        {
            return "(" + v.x.ToString("F1") + ", " + v.y.ToString("F1") + ")";
        }

        public static string R(Rect r)
        {
            return "x " + r.xMin.ToString("F1") + ".." + r.xMax.ToString("F1") + " y " + r.yMin.ToString("F1") + ".." + r.yMax.ToString("F1");
        }
    }

    /*
     * Combat skill bar: the names under the buttons (skill names, Gear, Medicine, Standby, Party Standby) are put on one
     * line across the bar: the middle between the top of the capitals of the first line and the baseline of the last
     * line, so a one line name and a two line name have the same middle, and letters going below the line do not count.
     * The line is the average middle of the name areas.
     */
    /*
     * Names under icons that take one or two lines (battle status: inner art, gear and skills): a one line name sat at the
     * top of the room for two. Each name is put in the middle of its own area, measured from the top of the capitals of
     * its first line to the baseline of its last line, so one and two line names share the same middle.
     */
    internal static class LetterCentering
    {
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();

        public static void Center(Text text)
        {
            if (text == null || !text.isActiveAndEnabled || string.IsNullOrEmpty(text.text))
            {
                return;
            }
            RectTransform rect = text.rectTransform;
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                TextUtil.Prune(_Origin);
                origin = rect.anchoredPosition;
                _Origin[rect] = origin;
            }
            rect.anchoredPosition = origin;

            float? middle = SkillBarNames.LettersMiddle(text);
            if (middle == null || rect.parent == null)
            {
                return;
            }
            float shift = SkillBarNames.Middle(rect) - middle.Value;
            rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, shift, 0f)).y);
        }
    }

    /*
     * Puts a text's first line on the same line as a label next to it (their baselines lined up), always from where the
     * game put the text, so placing again does not add up. A move bigger than the label is a measure gone wrong.
     */
    internal static class SameLine
    {
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();

        //Remembers where the game puts the text, the first time (the game does not move these texts, a later snapshot
        //would include our own move), the placing always starts from there
        public static void Keep(Text text)
        {
            if (text != null && !_Origin.ContainsKey(text.rectTransform))
            {
                TextUtil.Prune(_Origin);
                _Origin[text.rectTransform] = text.rectTransform.anchoredPosition;
            }
        }

        public static void Align(Text text, Text label, float limitScale = 1.5f)
        {
            if (text == null || label == null || !text.isActiveAndEnabled || !label.isActiveAndEnabled
                || string.IsNullOrEmpty(text.text) || string.IsNullOrEmpty(label.text))
            {
                return;
            }
            RectTransform rect = text.rectTransform;
            if (_Origin.TryGetValue(rect, out Vector2 origin))
            {
                rect.anchoredPosition = origin;
            }
            if (rect.parent == null || !SkillBarNames.FirstBaseline(text, out float textBase) || !SkillBarNames.FirstBaseline(label, out float labelBase))
            {
                return;
            }
            float move = labelBase - textBase;
            float limit = Mathf.Abs(label.rectTransform.TransformVector(new Vector3(0f, label.fontSize * limitScale, 0f)).y);
            if (Mathf.Abs(move) > limit)
            {
                return;
            }
            rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, move, 0f)).y);
        }

        //The shown text under root reading the given words (tags and spacing left out), null when there is none
        public static Text Find(Transform root, string words)
        {
            string wanted = Plain(words);
            if (root == null || wanted.Length == 0)
            {
                return null;
            }
            foreach (Text text in root.GetComponentsInChildren<Text>())
            {
                if (Plain(text.text).Equals(wanted, System.StringComparison.OrdinalIgnoreCase))
                {
                    return text;
                }
            }
            return null;
        }

        private static readonly System.Text.RegularExpressions.Regex _Tags = new System.Text.RegularExpressions.Regex("<[^>]*>");

        private static string Plain(string text)
        {
            return text == null ? "" : _Tags.Replace(text, "").Replace('\u00A0', ' ').Trim();
        }

        //The label left of a text: the closest text on its left whose area overlaps it top to bottom, under root
        public static Text LabelLeftOf(Text text, Transform root)
        {
            if (text == null || root == null)
            {
                return null;
            }
            Vector3[] own = new Vector3[4];
            text.rectTransform.GetWorldCorners(own);
            Vector3[] corners = new Vector3[4];
            Text best = null;
            float bestRight = float.MinValue;
            foreach (Text other in root.GetComponentsInChildren<Text>())
            {
                if (other == text || string.IsNullOrEmpty(other.text))
                {
                    continue;
                }
                other.rectTransform.GetWorldCorners(corners);
                float centerX = (corners[0].x + corners[2].x) / 2f;
                if (centerX >= (own[0].x + own[2].x) / 2f || corners[1].y <= own[0].y || corners[0].y >= own[1].y)
                {
                    continue;
                }
                if (corners[2].x > bestRight)
                {
                    best = other;
                    bestRight = corners[2].x;
                }
            }
            return best;
        }
    }

    internal static class SkillBarNames
    {
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();
        private static TextGenerator _Gen;
        private static TextGenerator _Generator => _Gen ?? (_Gen = new TextGenerator());

        private static readonly AccessTools.FieldRef<UIBattleUnitMenu, WGSkillBtn[]> _Buttons = AccessTools.FieldRefAccess<UIBattleUnitMenu, WGSkillBtn[]>("skill_buttons");
        private static readonly AccessTools.FieldRef<WGSkillBtn, Text> _SkillName = AccessTools.FieldRefAccess<WGSkillBtn, Text>("skill_name");

        //A placing for the bar as it is now: the names are looked for on its first run, then only placed again
        public static System.Action Placer(UIBattleUnitMenu menu, Text[] hotKeys)
        {
            List<Text> names = null;
            return () =>
            {
                if (menu == null || !menu.isActiveAndEnabled)
                {
                    return;
                }
                if (names == null || names.Count == 0 || names.Exists(text => text == null))
                {
                    names = Find(menu, hotKeys);
                }
                Place(names);
            };
        }

        //The names of the bar: the texts at the height of the first skill name
        private static List<Text> Find(UIBattleUnitMenu menu, Text[] hotKeys)
        {
            TextUtil.Prune(_Origin);
            var names = new List<Text>();
            Text first = null;
            foreach (WGSkillBtn button in _Buttons(menu) ?? new WGSkillBtn[0])
            {
                Text name = button == null ? null : _SkillName(button);
                if (name != null && name.isActiveAndEnabled)
                {
                    first = name;
                    break;
                }
            }
            if (first == null)
            {
                return names;
            }

            foreach (Text text in menu.GetComponentsInChildren<Text>())
            {
                if (System.Array.IndexOf(hotKeys, text) < 0 && text.text != null && text.text.Trim().Length >= 2)
                {
                    //Only names moved before go back, the other texts are left as the game has them
                    if (_Origin.TryGetValue(text.rectTransform, out Vector2 origin))
                    {
                        text.rectTransform.anchoredPosition = origin;
                    }
                    names.Add(text);
                }
            }
            float band = Middle(first.rectTransform);
            float bandHeight = Mathf.Abs(first.rectTransform.TransformVector(new Vector3(0f, first.rectTransform.rect.height, 0f)).y);
            names.RemoveAll(text => Mathf.Abs(Middle(text.rectTransform) - band) > bandHeight / 2f);
            return names;
        }

        private static void Place(List<Text> names)
        {
            if (names.Count == 0)
            {
                return;
            }
            foreach (Text text in names)
            {
                Reset(text.rectTransform);
            }

            float line = 0f;
            foreach (Text text in names)
            {
                line += Middle(text.rectTransform);
            }
            line /= names.Count;

            foreach (Text text in names)
            {
                float? middle = LettersMiddle(text);
                RectTransform rect = text.rectTransform;
                if (middle == null || rect.parent == null)
                {
                    continue;
                }
                rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, line - middle.Value, 0f)).y);
            }
        }

        private static void Reset(RectTransform rect)
        {
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                _Origin[rect] = origin;
            }
            rect.anchoredPosition = origin;
        }

        //World height of the middle of a rect
        internal static float Middle(RectTransform rect)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return (corners[0].y + corners[1].y) / 2f;
        }

        //World height of the middle between the capitals' top of the first line and the baseline of the last one
        internal static float? LettersMiddle(Text text)
        {
            if (!LettersSpan(text, out float top, out float bottom))
            {
                return null;
            }
            return (top + bottom) / 2f;
        }

        //World heights of the top of the capitals of the first line and of the baseline of the last line
        internal static bool LettersSpan(Text text, out float worldTop, out float worldBottom)
        {
            return Lines(text, out worldTop, out worldBottom, out float _);
        }

        //World height of the baseline of a text's first line (the one to line up with a label next to it)
        internal static bool FirstBaseline(Text text, out float baseline)
        {
            return Lines(text, out float _, out float _, out baseline);
        }

        private static readonly System.Text.RegularExpressions.Regex _LeadingSize = new System.Text.RegularExpressions.Regex(@"^\s*(?:<color=[^>]*>\s*)?<size=(\d+(?:\.\d+)?)>");

        private static bool Lines(Text text, out float worldTop, out float worldBottom, out float firstBaseline)
        {
            worldTop = worldBottom = firstBaseline = 0f;
            RectTransform rect = text.rectTransform;
            if (text.pixelsPerUnit <= 0f)
            {
                return false;
            }

            //Where an "H" starts and ends below the top of its line, in the size the text starts with ("<size=30>Validity")
            TextGenerationSettings settings = TextUtil.Measuring(text, rect.rect.size);
            System.Text.RegularExpressions.Match lead = _LeadingSize.Match(text.text ?? "");
            settings.richText = lead.Success;
            _Generator.Populate(lead.Success ? "<size=" + lead.Groups[1].Value + ">H</size>" : "H", settings);
            if (_Generator.verts.Count < 4 || _Generator.lineCount < 1)
            {
                return false;
            }
            float capTop = float.MinValue, baseline = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                capTop = Mathf.Max(capTop, _Generator.verts[i].position.y);
                baseline = Mathf.Min(baseline, _Generator.verts[i].position.y);
            }
            float lineTop = _Generator.lines[0].topY;
            float capBelowTop = lineTop - capTop, baseBelowTop = lineTop - baseline;

            _Generator.Populate(text.text, TextUtil.Measuring(text, rect.rect.size));
            int count = _Generator.lineCount;
            if (count < 1)
            {
                return false;
            }
            float top = _Generator.lines[0].topY - capBelowTop;
            float bottom = _Generator.lines[count - 1].topY - baseBelowTop;
            worldTop = rect.TransformPoint(new Vector3(0f, top / text.pixelsPerUnit, 0f)).y;
            worldBottom = rect.TransformPoint(new Vector3(0f, bottom / text.pixelsPerUnit, 0f)).y;
            firstBaseline = rect.TransformPoint(new Vector3(0f, (_Generator.lines[0].topY - baseBelowTop) / text.pixelsPerUnit, 0f)).y;
            return true;
        }
    }
}
