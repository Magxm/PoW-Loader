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
    //The turn number of the battle screen kept the game's font, it gets the CombatFont directly every time the turn changes.
    //Turn 1 is shown before the first turn change, so also when the battle sets up its victory conditions.
    [HarmonyPatch]
    public class WgBattleRound_UpdateRound_Hook
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(WgBattleRound), "UpdateRound");
            yield return AccessTools.Method(typeof(WgBattleRound), "UpdateCondition");
        }

        public static void Postfix(WgBattleRound __instance, Text ___text_current, Text ___text_win_lose, GameObject ___tipObj)
        {
            TextUtil.Prune(_Origin);
            TextUtil.Prune(_AreaOrigin);
            TextUtil.Prune(_Label);
            TextUtil.Prune(_Logo);
            TextUtil.Prune(_Band);

            Font font = TextUtil.CombatFont;
            if (font != null && ___text_current != null)
            {
                ___text_current.font = font;
            }

            //The status formats come from StringTable, whose spaces the game turns into non-breaking ones: "survives (Not Achieved)"
            //was one word, and the line broke after the character's name. Normal spaces let it break before the status, a short
            //status in brackets keeps its own spaces non-breaking so it is never split
            if (___text_win_lose != null && ___text_win_lose.text != null && ___text_win_lose.text.IndexOf('\u00A0') >= 0)
            {
                string text = ___text_win_lose.text.Replace('\u00A0', ' ');
                ___text_win_lose.text = _ShortBrackets.Replace(text, m => m.Value.Replace(' ', '\u00A0'));
            }

            Schedule(__instance, ___text_current, ___text_win_lose, ___tipObj);
        }

        private static void Schedule(WgBattleRound round, Text current, Text winLose, GameObject tip)
        {
            LayoutSettler.PlaceUntilSettled(round, () =>
            {
                if (current != null)
                {
                    TurnFirst(round, current, winLose, tip);
                }
                if (winLose != null)
                {
                    CenterConditions(winLose);
                }
            });
        }

        //"(Not Achieved)", "(Achieved)", "(Failure)": a bracket short enough to always fit on a line
        private static readonly System.Text.RegularExpressions.Regex _ShortBrackets = new System.Text.RegularExpressions.Regex(@"\([^()\n]{1,14}\)");

        private static readonly AccessTools.FieldRef<WgBattleRound, Text> _Current = AccessTools.FieldRefAccess<WgBattleRound, Text>("text_current");
        private static readonly AccessTools.FieldRef<WgBattleRound, Text> _WinLose = AccessTools.FieldRefAccess<WgBattleRound, Text>("text_win_lose");
        private static readonly AccessTools.FieldRef<WgBattleRound, GameObject> _Tip = AccessTools.FieldRefAccess<WgBattleRound, GameObject>("tipObj");

        //The round label turns from 回合 into "Turn" after the round is set up: placed again then (WGStringTable_UpdateString_Hook)
        internal static void LabelChanged(Text label)
        {
            //Every label of the game goes through here, only the round label is looked at further
            string written = label.text == null ? "" : label.text.Trim();
            if (!written.Equals("Turn", System.StringComparison.OrdinalIgnoreCase) && written != "回合")
            {
                return;
            }
            WgBattleRound round = label.GetComponentInParent<WgBattleRound>();
            if (round != null)
            {
                _Label.Remove(round);
                Schedule(round, _Current(round), _WinLose(round), _Tip(round));
            }
        }

        /*
         * The victory and failure conditions: a long text came close to the bottom of the dark area behind it. The area
         * grows downwards when the text needs it, keeping at least ConditionGap above and below the letters, and the
         * text is put in its middle so both gaps are the same.
         */
        private const float ConditionGap = 12f;

        private static readonly Dictionary<RectTransform, Vector2[]> _AreaOrigin = new Dictionary<RectTransform, Vector2[]>();

        private static void CenterConditions(Text text)
        {
            if (!text.isActiveAndEnabled || string.IsNullOrEmpty(text.text))
            {
                return;
            }
            RectTransform rect = text.rectTransform;
            Reset(rect);
            RectTransform area = WGTalentItem_UpdateWidget_Hook.BoxOf(text);
            if (area == rect || area.IsChildOf(rect))
            {
                return;
            }

            if (!_AreaOrigin.TryGetValue(area, out Vector2[] origin))
            {
                origin = new[] { area.sizeDelta, area.anchoredPosition };
                _AreaOrigin[area] = origin;
            }
            area.sizeDelta = origin[0];
            area.anchoredPosition = origin[1];

            Rect? ink = InkLayout.InkRect(text);
            if (ink == null)
            {
                return;
            }
            Vector3[] corners = new Vector3[4];
            area.GetWorldCorners(corners);
            float gap = Mathf.Abs(area.TransformVector(new Vector3(0f, ConditionGap, 0f)).y);
            float missing = ink.Value.height + 2f * gap - (corners[1].y - corners[0].y);
            //A measure gone wrong would make a huge area: only a few lines more are ever needed
            if (missing > (corners[1].y - corners[0].y) * 2f)
            {
                return;
            }
            if (missing > 0f && area.parent != null && area.GetComponentInParent<LayoutGroup>() == null)
            {
                //Taller by what is missing, with the top edge where it was
                float local = Mathf.Abs(area.parent.InverseTransformVector(new Vector3(0f, missing, 0f)).y) / Mathf.Max(0.0001f, area.localScale.y);
                area.sizeDelta += new Vector2(0f, local);
                area.anchoredPosition -= new Vector2(0f, local * (1f - area.pivot.y) * area.localScale.y);
            }

            float? shift = InkLayout.ShiftToMiddle(text, area);
            if (shift != null && Mathf.Abs(shift.Value) < area.rect.height)
            {
                rect.anchoredPosition += new Vector2(0f, shift.Value);
            }
        }

        /*
         * The round shows "1  Turn", the number before a bigger "Turn". It now reads "Turn 1": the label starts where the
         * number started, the number follows it after a space, and sits on the same baseline.
         */
        private const float SpaceWidth = 0.3f;

        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();
        //Made when first used, not when the hook is set up
        private static TextGenerator _Gen;
        private static TextGenerator _Generator => _Gen ?? (_Gen = new TextGenerator());

        //"Turn" and the crossed swords of each round widget, looked for once
        private static readonly Dictionary<WgBattleRound, Text> _Label = new Dictionary<WgBattleRound, Text>();
        private static readonly Dictionary<WgBattleRound, Image> _Logo = new Dictionary<WgBattleRound, Image>();
        private static readonly Dictionary<WgBattleRound, RectTransform> _Band = new Dictionary<WgBattleRound, RectTransform>();

        private static void TurnFirst(WgBattleRound round, Text number, Text winLose, GameObject tip)
        {
            if (!_Label.TryGetValue(round, out Text label) || label == null || !label.isActiveAndEnabled)
            {
                label = LabelOf(round, number, winLose, tip);
                _Label[round] = label;
            }
            if (label == null || number.rectTransform.parent == null || label.rectTransform.parent == null)
            {
                Warn(round, "no label found next to the number");
                return;
            }
            if (LayoutLog.Enabled) LayoutLog.Once("turn label " + round.GetInstanceID(), "Turn label: " + LayoutLog.Describe(label) + " | number: " + LayoutLog.Describe(number));

            //"Turn" in the game's font is a little taller than its area (sized for 回合), it was cut and not shown
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            //The number as big as "Turn", allowed past its area which is sized for the smaller number
            number.resizeTextForBestFit = false;
            number.fontSize = label.fontSize;
            number.horizontalOverflow = HorizontalWrapMode.Overflow;
            number.verticalOverflow = VerticalWrapMode.Overflow;

            LayoutGroup layout = number.transform.parent.GetComponent<LayoutGroup>();
            if (layout != null && label.transform.parent == number.transform.parent)
            {
                //A layout places them side by side, putting the label first is enough
                if (label.transform.GetSiblingIndex() > number.transform.GetSiblingIndex())
                {
                    label.transform.SetSiblingIndex(number.transform.GetSiblingIndex());
                }
                if (LayoutLog.Enabled) LayoutLog.Once("turn layout " + round.GetInstanceID(), "Turn: placed by the layout " + layout.GetType().Name + ", only swapped");
                return;
            }

            Reset(number.rectTransform);
            Reset(label.rectTransform);
            Rect? numberInk = InkLayout.InkRect(number);
            Rect? labelInk = InkLayout.InkRect(label);
            float? numberBase = Baseline(number);
            float? labelBase = Baseline(label);
            if (numberInk == null || labelInk == null || numberBase == null || labelBase == null)
            {
                Warn(round, "nothing drawn when measured (label " + (labelInk != null) + ", number " + (numberInk != null) + ")");
                return;
            }

            float left = Mathf.Min(numberInk.Value.xMin, labelInk.Value.xMin);
            float space = Mathf.Abs(label.rectTransform.TransformVector(new Vector3(label.fontSize * SpaceWidth, 0f, 0f)).x);
            //"Turn 1" as a whole in the middle under the crossed swords above it, when they are found
            float width = labelInk.Value.width + space + numberInk.Value.width;
            if (!_Logo.TryGetValue(round, out Image logo) || logo == null || !logo.isActiveAndEnabled)
            {
                logo = LogoAbove(round, label, labelInk.Value, width);
                _Logo[round] = logo;
            }
            if (logo != null)
            {
                Vector3[] corners = new Vector3[4];
                logo.rectTransform.GetWorldCorners(corners);
                left = (corners[0].x + corners[2].x) / 2f - width / 2f;
            }

            //Top to bottom in the middle of the dark band behind it: the letters of "Turn", capitals' top to baseline
            float up = 0f;
            if (!_Band.TryGetValue(round, out RectTransform band) || band == null || !band.gameObject.activeInHierarchy)
            {
                band = WGTalentItem_UpdateWidget_Hook.BoxOf(label);
                Vector3[] edges = new Vector3[4];
                band.GetWorldCorners(edges);
                //The label's own area or a big background is not the band
                if (band == label.rectTransform || edges[1].y - edges[0].y > labelInk.Value.height * 3f)
                {
                    band = null;
                }
                _Band[round] = band;
            }
            float? letters = SkillBarNames.LettersMiddle(label);
            if (band != null && letters != null)
            {
                up = SkillBarNames.Middle(band) - letters.Value;
            }

            //A measure gone wrong (a font the measuring does not suit) would throw the texts far away: then the round is
            //left as the game shows it. The real moves are a few letters wide at most.
            float limit = labelInk.Value.height * 6f;
            float baseline = labelBase.Value - numberBase.Value;
            if (Mathf.Abs(up) > labelInk.Value.height)
            {
                up = 0f;
            }
            if (Mathf.Abs(baseline) > labelInk.Value.height)
            {
                baseline = 0f;
            }
            if (LayoutLog.Enabled) LayoutLog.Once("turn moves " + round.GetInstanceID() + " " + number.text, "Turn measures: label drawn " + LayoutLog.R(labelInk.Value) + ", number drawn "
                + LayoutLog.R(numberInk.Value) + ", baselines " + labelBase.Value.ToString("F1") + " / " + numberBase.Value.ToString("F1")
                + ", logo " + (logo != null ? logo.name : "none") + ", band " + (band != null ? band.name : "none") + ", up " + up.ToString("F1")
                + ", label moves " + (left - labelInk.Value.xMin).ToString("F1") + ", number moves " + (left + labelInk.Value.width + space - numberInk.Value.xMin).ToString("F1")
                + ", limit " + limit.ToString("F1"));
            if (labelInk.Value.width <= 0f || Mathf.Abs(left - labelInk.Value.xMin) > limit
                || Mathf.Abs(left + labelInk.Value.width + space - numberInk.Value.xMin) > limit)
            {
                Warn(round, "the moves measured were too big (" + label.text + ")");
                return;
            }

            Vector3 labelMove = new Vector3(left - labelInk.Value.xMin, up, 0f);
            Vector3 numberMove = new Vector3(left + labelInk.Value.width + space - numberInk.Value.xMin, baseline + up, 0f);
            //One inside the other moves along with it
            if (label.transform.IsChildOf(number.transform))
            {
                labelMove -= numberMove;
            }
            else if (number.transform.IsChildOf(label.transform))
            {
                numberMove -= labelMove;
            }
            Move(label, labelMove);
            Move(number, numberMove);
        }

        /*
         * The crossed swords: the closest small image above "Turn", on the round or next to it, not further to the side than
         * the width of "Turn 1". Small is up to about two times the height of "Turn" each way, the backgrounds are bigger.
         */
        private static Image LogoAbove(WgBattleRound round, Text label, Rect ink, float width)
        {
            float size = ink.height * 2.5f;
            float middle = ink.xMin + width / 2f;
            Vector3[] corners = new Vector3[4];
            Image best = null;
            float bestDistance = float.MaxValue;
            Transform root = round.transform.parent != null ? round.transform.parent : round.transform;
            foreach (Image image in root.GetComponentsInChildren<Image>())
            {
                if (label.transform.IsChildOf(image.transform))
                {
                    continue;
                }
                image.rectTransform.GetWorldCorners(corners);
                float w = corners[2].x - corners[0].x, h = corners[1].y - corners[0].y;
                float x = (corners[0].x + corners[2].x) / 2f;
                if (w > size || h > size || w <= 0f || corners[0].y < ink.yMax || Mathf.Abs(x - middle) > width)
                {
                    continue;
                }
                float distance = corners[0].y - ink.yMax;
                if (distance < bestDistance)
                {
                    best = image;
                    bestDistance = distance;
                }
            }
            return best;
        }

        //The "Turn" text: the closest other text of the round on the same height as the number, outside the conditions
        //Written once per round widget to the log (F9) when the round is left as the game shows it
        private static readonly HashSet<WgBattleRound> _Warned = new HashSet<WgBattleRound>();

        private static void Warn(WgBattleRound round, string why)
        {
            TextUtil.Prune(_Warned);
            if (_Warned.Add(round))
            {
                Debug.LogWarning("[EnglishPatch] Turn number not moved: " + why);
                if (LayoutLog.Enabled) LayoutLog.Once("turn warn " + round.GetInstanceID(), "Turn not moved: " + why);
            }
        }

        //The text written "Turn" (the translation of the round label), else the closest text on the number's height
        private static Text LabelOf(WgBattleRound round, Text number, Text winLose, GameObject tip)
        {
            foreach (Text other in round.GetComponentsInChildren<Text>())
            {
                string written = other.text == null ? "" : other.text.Trim();
                if (other != number && (written.Equals("Turn", System.StringComparison.OrdinalIgnoreCase) || written == "回合"))
                {
                    return other;
                }
            }

            Vector3[] own = new Vector3[4];
            number.rectTransform.GetWorldCorners(own);
            Vector3[] corners = new Vector3[4];
            Text best = null;
            float bestDistance = float.MaxValue;
            foreach (Text other in round.GetComponentsInChildren<Text>())
            {
                if (other == number || other == winLose || (tip != null && other.transform.IsChildOf(tip.transform))
                    || string.IsNullOrEmpty(other.text) || other.text.Trim().Length < 2)
                {
                    continue;
                }
                other.rectTransform.GetWorldCorners(corners);
                if (corners[1].y <= own[0].y || corners[0].y >= own[1].y)
                {
                    continue;
                }
                float distance = Mathf.Abs((corners[0].x + corners[2].x) / 2f - (own[0].x + own[2].x) / 2f);
                if (distance < bestDistance)
                {
                    best = other;
                    bestDistance = distance;
                }
            }
            return best;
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

        private static void Move(Text text, Vector3 world)
        {
            RectTransform rect = text.rectTransform;
            Vector3 local = rect.parent.InverseTransformVector(world);
            rect.anchoredPosition += new Vector2(local.x, local.y);
        }

        //World height of the line the text is written on: the bottom of an "H" laid out like it
        private static float? Baseline(Text text)
        {
            RectTransform rect = text.rectTransform;
            TextGenerationSettings settings = TextUtil.Measuring(text, rect.rect.size);
            settings.richText = false;
            _Generator.Populate("H", settings);
            IList<UIVertex> verts = _Generator.verts;
            if (verts.Count < 4 || text.pixelsPerUnit <= 0f)
            {
                return null;
            }
            float bottom = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                bottom = Mathf.Min(bottom, verts[i].position.y);
            }
            return rect.TransformPoint(new Vector3(0f, bottom / text.pixelsPerUnit, 0f)).y;
        }
    }

    /*
     * The drawn letters of a text. Unity puts the line of a text in the middle of its box, but the English fonts draw
     * their capitals low in that line, so a text that must sit in the middle of something (a badge, a plate) is
     * measured by what it draws and moved by that. Used by the combat key numbers, the skill levels, the labels on
     * plates, the battle conditions and the save / load tab names.
     */

    [HarmonyPatch]
    public class UIBattle_SkillHotKeys_Hook
    {
        //Part of the prefab opacity the badges keep
        private const float BadgeAlpha = 0.8f;

        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();
        private static readonly Dictionary<Image, float> _Alpha = new Dictionary<Image, float>();
        //Made when first used, not when the hook is set up

        //The numbers are shown again when the skill bar opens or changes, and when the keys are refreshed
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UIBattle), "OpenMenu");
            yield return AccessTools.Method(typeof(UIBattle), "UpdateMenu");
            yield return AccessTools.Method(typeof(UIBattle), "RefreshKeyHint");
            yield return AccessTools.Method(typeof(UIBattle), "KeyHintShow");
        }

        public static void Postfix(UIBattle __instance, List<WGText> ___SkillHotKeys, UIBattleUnitMenu ___unit_menu)
        {
            TextUtil.Prune(_Origin);
            TextUtil.Prune(_Alpha);

            Text[] texts = ___SkillHotKeys == null ? new Text[0] : ___SkillHotKeys.ConvertAll(TextUtil.TextOf).ToArray();
            System.Action names = SkillBarNames.Placer(___unit_menu, texts);
            LayoutSettler.PlaceUntilSettled(__instance, () =>
            {
                Place(texts);
                names();
            });
        }

        private static void Place(Text[] texts)
        {
            foreach (Text text in texts)
            {
                if (text == null || !text.isActiveAndEnabled || string.IsNullOrEmpty(text.text))
                {
                    continue;
                }

                //A line of some fonts is a little taller than the number's area, it was cut and the number not shown
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;

                RectTransform rect = text.rectTransform;
                Vector2 origin = InkLayout.AtOrigin(_Origin, rect);

                Image badge = BadgeOf(text);
                if (badge == null || rect.parent == null)
                {
                    continue;
                }
                if (!_Alpha.TryGetValue(badge, out float alpha))
                {
                    alpha = badge.color.a;
                    _Alpha[badge] = alpha;
                }
                Color color = badge.color;
                color.a = alpha * BadgeAlpha;
                badge.color = color;

                Vector3? ink = InkLayout.InkCenter(text);
                if (ink == null)
                {
                    if (LayoutLog.Enabled) LayoutLog.Once("key " + text.GetInstanceID(), "Key number '" + text.text + "': nothing drawn when measured, " + LayoutLog.Describe(text));
                    continue;
                }
                Vector3 middle = InkLayout.DrawnMiddle(badge);
                //The number is moved within its badge, a move bigger than the badge is a measure gone wrong
                Vector2 badgeSize = badge.rectTransform.rect.size;
                bool sane = InkLayout.MoveInk(rect, origin, ink.Value, middle, badgeSize, out Vector3 shift);
                if (LayoutLog.Enabled) LayoutLog.Once("key " + text.GetInstanceID(), "Key number '" + text.text + "': " + LayoutLog.Describe(text)
                    + ", drawn middle " + LayoutLog.V(ink.Value) + ", badge '" + badge.name + "' size " + LayoutLog.V(badgeSize)
                    + " middle " + LayoutLog.V(middle) + ", move " + LayoutLog.V(shift) + (sane ? "" : " TOO BIG, not moved"));
            }
        }

        //The smallest image around the number, the number itself or one next to it, no more than a few times its size
        internal static Image BadgeOf(Text text)
        {
            Vector3[] own = new Vector3[4];
            text.rectTransform.GetWorldCorners(own);
            Vector3 middle = (own[0] + own[2]) / 2f;
            float size = Mathf.Abs(text.rectTransform.TransformVector(new Vector3(0f, text.fontSize, 0f)).y);
            Vector3[] corners = new Vector3[4];
            Image best = null;
            float bestArea = float.MaxValue;
            Transform parent = text.transform.parent;
            if (parent == null)
            {
                return null;
            }
            var candidates = new List<Transform> { parent };
            foreach (Transform child in parent)
            {
                candidates.Add(child);
            }
            foreach (Transform t in candidates)
            {
                Image image = t.GetComponent<Image>();
                if (image == null || !image.isActiveAndEnabled)
                {
                    continue;
                }
                image.rectTransform.GetWorldCorners(corners);
                float width = corners[2].x - corners[0].x, height = corners[1].y - corners[0].y;
                if (middle.x < corners[0].x || middle.x > corners[2].x || middle.y < corners[0].y || middle.y > corners[1].y
                    || width > size * 4f || height > size * 4f)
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
}
