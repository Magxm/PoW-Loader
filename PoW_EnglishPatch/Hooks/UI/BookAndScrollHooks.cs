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
    [HarmonyPatch(typeof(UIQuest), "SetTrackedQuest")]
    public class UIQuest_SetTrackedQuest_Hook
    {
        public static void Postfix(ref UIQuest __instance, ref WGText ___questName, ref WGText ___description)
        {
            ___questName.GetComponent<Text>().fontSize = 18;
            ___description.GetComponent<Text>().fontSize = 16;
            //Longer quest texts still ran out of the box at 16, those shrink until they fit
            TextUtil.ShrinkToHeight(___description.GetComponent<Text>(), 12);
        }
    }

    /*
     * The skill and inner art selection popup (Skills tab): the name area of each row was sized for a few Chinese
     * characters, English names wrapped into two or three lines and ran over the "Lv" below them. The name area is now
     * as wide as "Long Howl from Heavenly Gate" plus a little, its left end stays where it is, longer names take two lines.
     * The small scroll in front of "Lv" is drawn a little smaller, so it does not touch names of two lines.
     * Every other list with this button (gear selection, the Medicine tab, combat) gets the same wider names
     * ("Bloodstained Iron Claw" on one line), never past the "New" badge some lists show on the right, nor past the
     * right edge of the row itself.
     */
    [HarmonyPatch(typeof(WGScrollBtn), "UpdateWidget")]
    public class WGScrollBtn_UpdateWidget_Hook
    {
        private const float NameWidth = 290f;
        //The small icon in front of "Lv" or the count (a scroll, a hand) is drawn smaller, on every list
        private const float LevelIconScale = 0.65f;

        //Size each scroll has in the prefab, and size and place of what sits inside it ("Lv 10" is a child of the scroll)
        private static readonly Dictionary<Transform, Vector3> _OriginalIconScale = new Dictionary<Transform, Vector3>();
        private static readonly Dictionary<Transform, Vector3[]> _OriginalChild = new Dictionary<Transform, Vector3[]>();

        //Width and position each name area has in the prefab
        private static readonly Dictionary<RectTransform, Vector2[]> _Original = new Dictionary<RectTransform, Vector2[]>();

        //Room kept between a name and the "New" badge
        private const float SignGap = 6f;

        public static void Postfix(WGScrollBtn __instance, WGText ___itemName, WGImage ___remarkIcon, GameObject ___sign)
        {
            Text name = TextUtil.TextOf(___itemName);
            if (name == null)
            {
                return;
            }

            //The small icon in front of the level or the count (the "Lv" scroll of skills, the count of items), on every list
            Transform levelIcon = ___remarkIcon != null ? ___remarkIcon.transform : null;
            if (levelIcon != null)
            {
                if (!_OriginalIconScale.TryGetValue(levelIcon, out Vector3 scale))
                {
                    scale = levelIcon.localScale;
                    TextUtil.Prune(_OriginalIconScale);
                    _OriginalIconScale[levelIcon] = scale;
                }
                levelIcon.localScale = scale * LevelIconScale;

                //What sits inside the scroll gets the opposite, so "Lv 10" keeps its size and place
                foreach (Transform child in levelIcon)
                {
                    if (!_OriginalChild.TryGetValue(child, out Vector3[] inside))
                    {
                        inside = new[] { child.localScale, child.localPosition };
                        TextUtil.Prune(_OriginalChild);
                        _OriginalChild[child] = inside;
                    }
                    child.localScale = inside[0] / LevelIconScale;
                    child.localPosition = inside[1] / LevelIconScale;
                }
            }

            RectTransform rect = name.rectTransform;
            if (!_Original.TryGetValue(rect, out Vector2[] original))
            {
                original = new[] { rect.sizeDelta, rect.anchoredPosition };
                TextUtil.Prune(_Original);
                _Original[rect] = original;
            }
            rect.sizeDelta = original[0];
            rect.anchoredPosition = original[1];

            float grow = NameWidth - rect.rect.width;
            //Not past the right edge of the row
            if (__instance.transform is RectTransform row && rect.parent != null)
            {
                Vector3[] edges = new Vector3[4];
                row.GetWorldCorners(edges);
                float rowRight = Mathf.Max(edges[0].x, edges[2].x);
                rect.GetWorldCorners(edges);
                float nameRight = Mathf.Max(edges[0].x, edges[2].x);
                float room = Mathf.Abs(rect.parent.InverseTransformVector(new Vector3(rowRight - nameRight, 0f, 0f)).x) * Mathf.Sign(rowRight - nameRight) - SignGap;
                grow = Mathf.Min(grow, room / Mathf.Max(0.0001f, rect.localScale.x));
            }
            //Not past the "New" badge
            if (___sign != null && ___sign.activeInHierarchy && ___sign.transform is RectTransform sign && rect.parent != null)
            {
                Vector3[] corners = new Vector3[4];
                sign.GetWorldCorners(corners);
                float signLeft = corners[0].x;
                rect.GetWorldCorners(corners);
                float room = rect.parent.InverseTransformVector(new Vector3(signLeft - corners[2].x, 0f, 0f)).x - SignGap;
                grow = Mathf.Min(grow, room / Mathf.Max(0.0001f, rect.localScale.x));
            }
            if (grow > 0f)
            {
                rect.sizeDelta += new Vector2(grow, 0f);
                rect.anchoredPosition += new Vector2(grow * rect.pivot.x, 0f);
            }

            //Never more than two lines (long item names took three and ran into the count below): shrinks if needed
            TextUtil.ShrinkToLines(name, MaxLines, MinNameSize);
        }

        private const int MaxLines = 2;
        private const int MinNameSize = 12;
    }

    [HarmonyPatch(typeof(WGBookBtn), "UpdateWidget")]
    public class WGBookBtn_UpdateWidget_Hook
    {
        public static void Postfix(WGBookBtn __instance, ref WGText ___itemName, List<WGImage> ___difficultIcons)
        {
            Widen(__instance, TextUtil.TextOf(___itemName));
            //Long book names took 3 lines and ran into "Remaining Chapters", they shrink until they take at most 2
            TextUtil.ShrinkToLines(TextUtil.TextOf(___itemName), NameLines, NameMinSize);
            KeepVolumeTogether(TextUtil.TextOf(___itemName));
            AlignChapters(__instance, TextUtil.TextOf(___itemName), ___difficultIcons);

            //A button shown for the first time is not laid out yet ("Remaining Chapters" may not even have its English text),
            //so the move above is off and it jumped into place only on the next update. It is done again right before the
            //screen is drawn, after Unity has laid everything out.
            TextUtil.Prune(_Pending);
            _Pending[__instance] = ___difficultIcons;
            if (!_Subscribed)
            {
                Canvas.willRenderCanvases += AlignPending;
                _Subscribed = true;
            }
        }

        /*
         * The name area ended well before the right edge of the row, names wrapped early ("Palm of Thirty Six / Heavenly
         * Spirits: Vol II"). It now reaches the row's right edge (less RowGap), its left edge stays.
         */
        private const float RowGap = 12f;
        private static readonly Dictionary<RectTransform, Vector2[]> _NameOriginal = new Dictionary<RectTransform, Vector2[]>();

        private static void Widen(WGBookBtn button, Text name)
        {
            if (name == null || !(button.transform is RectTransform row) || name.rectTransform.parent == null)
            {
                return;
            }
            RectTransform rect = name.rectTransform;
            if (!_NameOriginal.TryGetValue(rect, out Vector2[] original))
            {
                TextUtil.Prune(_NameOriginal);
                original = new[] { rect.sizeDelta, rect.anchoredPosition };
                _NameOriginal[rect] = original;
            }
            rect.sizeDelta = original[0];
            rect.anchoredPosition = original[1];

            //Both right edges in the space of the name's parent
            Transform space = rect.parent;
            Vector3[] corners = new Vector3[4];
            row.GetWorldCorners(corners);
            float rowRight = Mathf.Max(space.InverseTransformPoint(corners[0]).x, space.InverseTransformPoint(corners[2]).x);
            rect.GetWorldCorners(corners);
            float nameRight = Mathf.Max(space.InverseTransformPoint(corners[0]).x, space.InverseTransformPoint(corners[2]).x);
            float grow = (rowRight - RowGap - nameRight) / Mathf.Max(0.0001f, Mathf.Abs(rect.localScale.x));
            //Only wider, and not more than the name area itself again (a row found far bigger is not the name's row)
            if (grow <= 0f || grow > rect.rect.width)
            {
                return;
            }
            rect.sizeDelta += new Vector2(grow, 0f);
            rect.anchoredPosition += new Vector2(grow * rect.pivot.x * Mathf.Abs(rect.localScale.x), 0f);
        }

        //"Vol" and its number on the same line ("Hundred Forms of Sands : Vol / I" broke between them)
        private static readonly System.Text.RegularExpressions.Regex _Volume = new System.Text.RegularExpressions.Regex(@"\bVol ([IVX]+)\b");

        private static void KeepVolumeTogether(Text name)
        {
            if (name != null && name.text != null && name.text.IndexOf("Vol ", System.StringComparison.Ordinal) >= 0)
            {
                name.text = _Volume.Replace(name.text, "Vol\u00A0$1");
            }
        }

        private static readonly Dictionary<WGBookBtn, List<WGImage>> _Pending = new Dictionary<WGBookBtn, List<WGImage>>();
        private static bool _Subscribed;
        private static readonly AccessTools.FieldRef<WGBookBtn, WGText> _ItemName = AccessTools.FieldRefAccess<WGBookBtn, WGText>("itemName");

        //Runs after Unity's own layout (it registered first), once for each button updated since the last frame
        private static void AlignPending()
        {
            if (_Pending.Count == 0)
            {
                return;
            }

            foreach (var pending in _Pending)
            {
                //A button destroyed in the meantime compares equal to null
                if (pending.Key != null)
                {
                    AlignChapters(pending.Key, TextUtil.TextOf(_ItemName(pending.Key)), pending.Value);
                }
            }
            _Pending.Clear();
        }

        private const int NameLines = 2;
        private const int NameMinSize = 14;

        /*
         * "Remaining Chapters" and the chapter icons after it started under the book cover, and the icons were tall enough to
         * reach into the book name above. They move right so "Remaining Chapters" starts where the book name starts,
         * and the icons get smaller.
         */
        private const string ChaptersId = "SecondaryInterface2207";
        private const float IconScale = 0.75f;

        //Position and scale each of them has in the prefab, so we always start from there
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();
        private static readonly Dictionary<Transform, Vector3> _Scale = new Dictionary<Transform, Vector3>();

        //The "Remaining Chapters" label of each button, found once (the list reuses its buttons)
        private static readonly Dictionary<WGBookBtn, Text> _Label = new Dictionary<WGBookBtn, Text>();

        private static void AlignChapters(WGBookBtn button, Text name, List<WGImage> icons)
        {
            if (!_Label.TryGetValue(button, out Text label))
            {
                foreach (WGStringTable table in button.GetComponentsInChildren<WGStringTable>(true))
                {
                    if (TextUtil.StringId(table) == ChaptersId)
                    {
                        label = table.GetComponent<Text>();
                        break;
                    }
                }
                TextUtil.Prune(_Label);
                _Label[button] = label;
            }
            if (name == null || label == null || string.IsNullOrEmpty(name.text))
            {
                return;
            }

            var parts = new List<Transform> { label.transform };
            if (icons != null)
            {
                foreach (WGImage icon in icons)
                {
                    if (icon == null)
                    {
                        continue;
                    }
                    if (!_Scale.TryGetValue(icon.transform, out Vector3 scale))
                    {
                        scale = icon.transform.localScale;
                        TextUtil.Prune(_Scale);
                        _Scale[icon.transform] = scale;
                    }
                    icon.transform.localScale = scale * IconScale;
                    parts.Add(icon.transform);
                }
            }

            //What gets moved: each part, or the layout group holding it (a layout group puts its children back), never something inside another one that moves
            var movers = new List<RectTransform>();
            foreach (Transform part in parts)
            {
                Transform mover = part.parent != null && part.parent.GetComponent<LayoutGroup>() != null ? part.parent : part;
                if (mover is RectTransform rect && !movers.Contains(rect))
                {
                    movers.Add(rect);
                }
            }
            movers.RemoveAll(m => movers.Exists(other => other != m && m.IsChildOf(other)));

            foreach (RectTransform mover in movers)
            {
                if (!_Origin.TryGetValue(mover, out Vector2 origin))
                {
                    origin = mover.anchoredPosition;
                    TextUtil.Prune(_Origin);
                    _Origin[mover] = origin;
                }
                mover.anchoredPosition = origin;
            }

            TextUtil.VisibleX(name, out float nameLeft, out _);
            TextUtil.VisibleX(label, out float labelLeft, out _);
            float shift = nameLeft - labelLeft;
            if (shift <= 0f)
            {
                return;
            }
            foreach (RectTransform mover in movers)
            {
                mover.position += new Vector3(shift, 0f, 0f);
            }
        }
    }

    //Hobby labels on the relationship screen (Calligraphy, Alcohol...), the pills are sized for 2 Chinese characters
    [HarmonyPatch(typeof(WGFavItem), "SetFavItem")]
    public class WGFavItem_SetFavItem_Hook
    {
        public static void Postfix(Text ___item_name)
        {
            if (___item_name == null || !___item_name.gameObject.activeSelf || string.IsNullOrEmpty(___item_name.text))
            {
                return;
            }

            TextUtil.ShrinkToWidth(___item_name, 12);
            PlateCenter.CenterOnPlate(___item_name);
        }
    }
}
