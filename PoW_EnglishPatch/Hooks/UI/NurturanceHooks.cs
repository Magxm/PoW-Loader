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
    [HarmonyPatch(typeof(WGNurturanceBtn), "UpdateButton")]
    public class WGNurturanceBtn_UpdateButton_Hook
    {
        public static void Postfix(WGNurturanceBtn __instance)
        {
            Text text = __instance.Btn_Name;
            text.font = TextUtil.UIFont;
            //Every label of the life menu (main row and all its pages) sits in the middle of its banner
            text.alignment = TextAnchor.MiddleCenter;
            ShrinkSkillLevel(__instance.SkillLevelText);
            Text level = __instance.SkillLevelText;
            if (level != null && level.isActiveAndEnabled && !string.IsNullOrEmpty(level.text))
            {
                LayoutSettler.PlaceUntilSettled(__instance, () => CenterSkillLevel(level));
            }

            //Only Return, Back/Next (previous and next page), Socialize and the character names inside Socialize are fitted to their box, the other buttons keep the default size
            Nurturance nurturance = __instance.tree?.Value;
            bool fit = nurturance != null
                && (nurturance.Fuction == NurturanceFunction.Back || nurturance.Fuction == NurturanceFunction.Previous || nurturance.Fuction == NurturanceFunction.Next
                    || nurturance.Fuction == NurturanceFunction.Firend || nurturance.Id == "Nurturance_05");

            //Martial arts and inner arts tabs: long names took up to 4 lines, they shrink until they take at most 2
            if (nurturance != null && (nurturance.Fuction == NurturanceFunction.Skill || nurturance.Fuction == NurturanceFunction.Mantra))
            {
                TextUtil.ShrinkToLines(text, SkillLines, SkillMinSize);
                RaiseLabel(text);
                return;
            }

            if (!fit)
            {
                TextUtil.RestoreBoxFit(text);
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                RaiseLabel(text);
                return;
            }

            //Return, Back and Next have a tall narrow box made for Chinese written top to bottom, English is stacked letter by letter there
            Rect rect = text.rectTransform.rect;
            bool stacked = rect.height > rect.width * 1.5f;
            if (stacked && !string.IsNullOrEmpty(text.text))
            {
                text.text = string.Join("\n", System.Array.ConvertAll(text.text.Replace(" ", "").ToCharArray(), c => c.ToString()));
            }

            TextUtil.ShrinkToBox(text, MinSize);
            if (!stacked)
            {
                RaiseLabel(text);
            }
        }

        /*
         * Unity centers a line by the whole height of the font, room for descenders (g, p, y) included. The labels hardly have any,
         * so they sat low in their banner (with Arial about 7 pixels above the capitals but 4 below the letters at 1080p, more with
         * Bahnschrift). How low depends on the font, so it is measured: the label moves until the band from the baseline to the
         * top of a capital H, laid out by Unity in this label's font and size, is in the middle of the label box. If that cannot
         * be measured, it is raised by a tenth of its size (right for Arial). The buttons are updated more than once, so the
         * position is always taken from the one the game gave the label.
         */
        private static void RaiseLabel(Text text)
        {
            RectTransform rect = text.rectTransform;
            if (!_LabelOrigin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_LabelOrigin);
                _LabelOrigin[rect] = origin;
            }
            rect.anchoredPosition = origin + new Vector2(0f, CapsCenterOffset(text) ?? text.fontSize * LabelRaise);
        }

        /*
         * How far the letters of a one line text are below the middle of its box, null when Unity lays out nothing.
         * The labels are mostly lower case, so what looks centered is between the capitals (baseline to top of H) and the
         * lower case letters (baseline to top of x): the middle of both bands is put in the middle of the box. That is where
         * the Arial labels already looked right, and other fonts get the same placement from their own letters.
         */
        private static float? CapsCenterOffset(Text text)
        {
            Rect box = text.rectTransform.rect;
            TextGenerationSettings settings = text.GetGenerationSettings(box.size);
            settings.horizontalOverflow = HorizontalWrapMode.Overflow;
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            settings.textAnchor = TextAnchor.MiddleCenter;
            settings.richText = false;

            float? caps = GlyphMiddle("H", settings, text.pixelsPerUnit);
            float? lower = GlyphMiddle("x", settings, text.pixelsPerUnit);
            if (caps == null || lower == null)
            {
                return null;
            }

            //The vertices are relative to the pivot of the box
            return box.center.y - (caps.Value + lower.Value) / 2f;
        }

        //Middle height of one letter laid out with these settings, in the units of the box
        private static float? GlyphMiddle(string letter, TextGenerationSettings settings, float pixelsPerUnit)
        {
            _CapsGenerator.Populate(letter, settings);
            IList<UIVertex> verts = _CapsGenerator.verts;
            if (verts.Count < 4 || pixelsPerUnit <= 0f)
            {
                return null;
            }

            float bottom = float.MaxValue, top = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                bottom = Mathf.Min(bottom, verts[i].position.y);
                top = Mathf.Max(top, verts[i].position.y);
            }
            return (bottom + top) / 2f / pixelsPerUnit;
        }

        private const float LabelRaise = 0.1f;
        private static readonly TextGenerator _CapsGenerator = new TextGenerator();
        private static readonly Dictionary<RectTransform, Vector2> _LabelOrigin = new Dictionary<RectTransform, Vector2>();

        //The skill level next to the martial arts icons ("10") was sized for the game's font, its digits are a lot bigger in the
        //English font the life screen now uses (see UIForm_Show_LifeFont_Hook). Buttons are updated more than once, so the size
        //is always taken from the one the game gave the label.
        private static void ShrinkSkillLevel(Text level)
        {
            if (level == null)
            {
                return;
            }

            if (!_LevelSize.TryGetValue(level, out int size))
            {
                size = level.fontSize;
                TextUtil.Prune(_LevelSize);
                _LevelSize[level] = size;
            }
            level.fontSize = Mathf.RoundToInt(size * SkillLevelScale);
        }

        /*
         * The skill level ("10", "1") sat off the middle of the small diamond behind it: its drawn digits are put in the
         * middle of what the diamond draws, both ways (see UIBattle_SkillHotKeys_Hook, the same for the combat key numbers).
         */
        private static readonly Dictionary<RectTransform, Vector2> _LevelOrigin = new Dictionary<RectTransform, Vector2>();

        private static void CenterSkillLevel(Text level)
        {
            if (level == null || !level.isActiveAndEnabled || string.IsNullOrEmpty(level.text))
            {
                return;
            }
            level.verticalOverflow = VerticalWrapMode.Overflow;
            level.horizontalOverflow = HorizontalWrapMode.Overflow;

            RectTransform rect = level.rectTransform;
            Vector2 origin = InkLayout.AtOrigin(_LevelOrigin, rect);

            Image badge = UIBattle_SkillHotKeys_Hook.BadgeOf(level);
            Vector3? ink = InkLayout.InkCenter(level);
            if (badge == null || ink == null || rect.parent == null)
            {
                return;
            }
            //Within the diamond, a bigger move is a measure gone wrong
            InkLayout.MoveInk(rect, origin, ink.Value, InkLayout.DrawnMiddle(badge), badge.rectTransform.rect.size, out _);
        }

        private const float SkillLevelScale = 0.8f;
        private static readonly Dictionary<Text, int> _LevelSize = new Dictionary<Text, int>();

        private const int MinSize = 10;
        private const int SkillLines = 2;
        private const int SkillMinSize = 12;
    }

    [HarmonyPatch(typeof(WGTitleValue), "TitleFormat")]
    public class WGTitleValue_TitleFormat_Hook
    {
        public static void Postfix(ref Text ___Title)
        {
            ___Title.font = TextUtil.UIFont;
            ___Title.fontSize = 24;
            TrainingTipArrow.Raise(___Title);
        }
    }

    /*
     * The bonus tip on the main life screen ("Workout bonus!", the herbal bath buffs left, the effects enhanced): the game
     * sizes the dark box behind it for Chinese (520 wide), the English lines ran past its right edge and below it, and broke
     * inside words (the game's non-breaking spaces). The text wraps at spaces, ends Padding inside the box's right edge,
     * and shrinks (its size tags with it) until its last line ends Padding above the box's bottom.
     */
    [HarmonyPatch(typeof(UINurturance), "SetAddEffectBack")]
    public class UINurturance_SetAddEffectBack_Hook
    {
        private const float Padding = 12f;
        private const float MinScale = 0.6f;
        //The text starts this much further left in the box
        private const float ShiftLeft = 15f;

        private static readonly Dictionary<RectTransform, Vector2> _OffsetMax = new Dictionary<RectTransform, Vector2>();
        private static readonly Dictionary<RectTransform, Vector2> _Position = new Dictionary<RectTransform, Vector2>();

        public static void Postfix(RectTransform ___AddEffectBack, Text ___AddEffectTip)
        {
            Text text = ___AddEffectTip;
            if (text == null || ___AddEffectBack == null || string.IsNullOrEmpty(text.text) || !___AddEffectBack.gameObject.activeSelf)
            {
                return;
            }

            //From the prefab's area every time, the tip is shown again and again
            RectTransform rect = text.rectTransform;
            if (!_OffsetMax.TryGetValue(rect, out Vector2 offsetMax))
            {
                offsetMax = rect.offsetMax;
                TextUtil.Prune(_OffsetMax);
                _OffsetMax[rect] = offsetMax;
            }
            rect.offsetMax = offsetMax;
            if (!_Position.TryGetValue(rect, out Vector2 position))
            {
                position = rect.anchoredPosition;
                TextUtil.Prune(_Position);
                _Position[rect] = position;
            }
            rect.anchoredPosition = position - new Vector2(ShiftLeft, 0f);
            offsetMax = rect.offsetMax;

            string original = text.text.Replace('\u00A0', ' ');
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.resizeTextForBestFit = false;

            Vector3[] box = new Vector3[4];
            ___AddEffectBack.GetWorldCorners(box);
            Vector3[] own = new Vector3[4];
            rect.GetWorldCorners(own);
            float pad = Mathf.Abs(rect.TransformVector(new Vector3(Padding, 0f, 0f)).x);

            //Right edge inside the box
            float over = own[2].x - (box[2].x - pad);
            if (over > 0f && rect.parent != null)
            {
                float local = Mathf.Abs(rect.parent.InverseTransformVector(new Vector3(over, 0f, 0f)).x);
                rect.offsetMax = new Vector2(offsetMax.x - local, offsetMax.y);
            }

            //Down to the box's bottom, from where the text starts (its top, the tip is aligned to the top)
            rect.GetWorldCorners(own);
            float room = own[1].y - (box[0].y + pad);
            if (!_Size.TryGetValue(text, out int size))
            {
                size = text.fontSize;
                TextUtil.Prune(_Size);
                _Size[text] = size;
            }
            foreach (float scale in TextUtil.ScaleSteps(1f, MinScale))
            {
                text.text = scale < 1f ? TextUtil.ScaleSizeTags(original, scale) : original;
                text.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * scale));
                float height = Mathf.Abs(rect.TransformVector(new Vector3(0f, text.preferredHeight, 0f)).y);
                if (height <= room)
                {
                    break;
                }
            }
        }

        private static readonly Dictionary<Text, int> _Size = new Dictionary<Text, int>();
    }

    /*
     * The training tip (hovering a skill or inner art in the training menu) shows "Lv. 1 → Lv. 2" and "Damage 214→230".
     * Arial draws → small and low, next to the numbers it looked offset. A bigger arrow sits in the middle of the line.
     */
    internal static class TrainingTipArrow
    {
        private const float Scale = 1.4f;

        public static void Raise(Text text)
        {
            if (text == null || string.IsNullOrEmpty(text.text) || text.text.IndexOf('→') < 0 || text.text.Contains("→</size>")
                || !(TextUtil.OwningForm(text) is UINurturance))
            {
                return;
            }

            //"Lv. 1 → Lv. 2" has a space on both sides of the arrow, "Damage 214→230" had none, both get one
            text.supportRichText = true;
            text.text = text.text.Replace(" → ", "→").Replace("→", " <size=" + Mathf.RoundToInt(text.fontSize * Scale) + ">→</size> ");
        }
    }

    [HarmonyPatch(typeof(WGTitleValue), "ValueFromat")]
    public class WGTitleValue_ValueFromat_Hook
    {
        public static void Postfix(ref Text ___Value)
        {
            ___Value.font = TextUtil.UIFont;
            ___Value.fontSize = 20;
            TrainingTipArrow.Raise(___Value);
        }
    }

    //The "精神" (Energy) label above the energy bar is written in the prefab, nothing translates it
    [HarmonyPatch(typeof(UINurturance), "UpdateValue")]
    public class UINurturance_UpdateValue_Hook
    {
        //The screen is created once, so its texts only need to be searched the first time
        private static UINurturance _Translated;
        private static List<Text[]> _Bars;
        private static UINurturance _BarsOf;

        public static void Postfix(UINurturance __instance, Text ___Money, WGValueRunBar[] ___NurturanceValues, WGEmotionRunBar ___Emotion, Text ___TotalBasicValue)
        {
            /*
             * The values of the bars ("330 / 1000") sat lower than their names ("Str"): each value goes on its name's line.
             * Names and values are looked for once, then placed over the next frames (the screen slides in).
             */
            if (_Bars == null || _BarsOf != __instance)
            {
                _BarsOf = __instance;
                _Bars = new List<Text[]>();
                var displays = new List<Component>();
                foreach (WGValueRunBar bar in ___NurturanceValues ?? new WGValueRunBar[0])
                {
                    displays.Add(bar);
                }
                displays.Add(___Emotion);
                foreach (Component bar in displays)
                {
                    WGText display = bar == null ? null : Traverse.Create(bar).Field("display").GetValue<WGText>();
                    Text value = TextUtil.TextOf(display);
                    Transform root = bar != null && bar.transform.parent != null ? bar.transform.parent : null;
                    Text label = SameLine.LabelLeftOf(value, root);
                    if (value != null && label != null)
                    {
                        SameLine.Keep(value);
                        _Bars.Add(new[] { value, label });
                    }
                }
                //"(Total value: 1287)" on the line of the "Stats" heading next to it
                Text statsLabel = ___TotalBasicValue != null && ___TotalBasicValue.transform.parent != null
                    ? SameLine.LabelLeftOf(___TotalBasicValue, ___TotalBasicValue.transform.parent.parent ?? ___TotalBasicValue.transform.parent) : null;
                if (statsLabel != null)
                {
                    SameLine.Keep(___TotalBasicValue);
                    _Bars.Add(new[] { ___TotalBasicValue, statsLabel });
                }
            }
            var bars = _Bars;
            LayoutSettler.PlaceUntilSettled(__instance, () =>
            {
                foreach (Text[] pair in bars)
                {
                    SameLine.Align(pair[0], pair[1]);
                }
            });

            //The money in the top right corner is Arial in the prefab (not the game's font), it gets the English font too
            if (___Money != null && TextUtil.UIFont != null)
            {
                ___Money.font = TextUtil.UIFont;
            }

            if (_Translated == __instance)
            {
                return;
            }
            _Translated = __instance;

            foreach (Text text in __instance.GetComponentsInChildren<Text>(true))
            {
                if (text.text != null && text.text.Trim() == "精神")
                {
                    text.text = Heluo.Game.Data.Get<StringTable>("NurturanceProperty_Emotion")?.Text ?? "Energy";
                    text.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
            }
        }
    }

    /*
     * Reaching the intermediate level in one of the Four Arts adds the Intermediate (and later Expert) training of all four arts to the menu,
     * greyed out until their own art is high enough. We hide those tiers until the player qualifies for them.
     */
    [HarmonyPatch(typeof(NurturanceOrderTree), "CheckShow")]
    public class NurturanceOrderTree_CheckShow_Hook
    {
        //Intermediate (x2) and Expert (x3) tiers of Zither, Go, Calligraphy and Painting
        private static readonly System.Text.RegularExpressions.Regex _ArtTier = new System.Text.RegularExpressions.Regex(@"^Nurturance_04_[1-4][23]$");

        public static void Postfix(NurturanceOrderTree __instance, ref bool __result)
        {
            Nurturance nurturance = __instance.Value;
            if (!__result || nurturance == null || nurturance.OpenCondition == null || !_ArtTier.IsMatch(nurturance.Id))
            {
                return;
            }

            __result = nurturance.OpenCondition.GetValue<bool>();
        }
    }
}
