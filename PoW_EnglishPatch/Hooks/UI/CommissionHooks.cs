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
     * Quest results: rewards were "{item}x{count}" with nothing between them ("Lithospermum Angelica Oilx2"). They are written
     * "{item} 2 pcs" and "{item} 1 pc" instead. Money ("300 Money") has no count and stays as it is.
     */
    [HarmonyPatch(typeof(WGEvaluationReward), "UpdateWidget")]
    public class WGEvaluationReward_UpdateWidget_Hook
    {
        private static readonly System.Text.RegularExpressions.Regex _Count = new System.Text.RegularExpressions.Regex(@"\s*[xX×](\d+)$");

        public static void Postfix(WGText ___content, WGImage ___icon)
        {
            Text text = TextUtil.TextOf(___content);
            if (text == null || string.IsNullOrEmpty(text.text))
            {
                return;
            }

            text.text = _Count.Replace(text.text, m => " " + m.Groups[1].Value + (m.Groups[1].Value == "1" ? " pc" : " pcs"));

            //Long item names ran out of the reward box to the left, under the item icon
            TextUtil.ShrinkToWidth(text, MinSize);
            PlaceReward(text, ___icon);
        }

        /*
         * Rewards were centered while the criteria above them are left aligned. They are left aligned now and start where the
         * criteria texts start, never left of the item icon (with a small gap). A reward wider than the room from there to the
         * right edge of its box shrinks to fit. The rows are reused for every reward, so the position is always taken from the
         * one the game gave the text.
         */
        private static void PlaceReward(Text text, WGImage icon)
        {
            RectTransform rect = text.rectTransform;
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                _Origin[rect] = origin;
            }
            rect.anchoredPosition = origin;
            text.alignment = TextAnchor.MiddleLeft;

            float boxLeft = rect.TransformPoint(new Vector3(rect.rect.xMin, 0f, 0f)).x;
            float boxRight = rect.TransformPoint(new Vector3(rect.rect.xMax, 0f, 0f)).x;

            //Where the criteria texts start, or the left of the box
            float start = boxLeft;
            Text criteria = CriteriaText(text);
            if (criteria != null)
            {
                TextUtil.VisibleX(criteria, out start, out _);
            }

            RectTransform iconRect = icon == null ? null : icon.transform as RectTransform;
            if (iconRect != null)
            {
                Vector3[] corners = new Vector3[4];
                iconRect.GetWorldCorners(corners);
                start = Mathf.Max(start, corners[2].x + rect.TransformVector(new Vector3(IconGap, 0f, 0f)).x);
            }

            float room = boxRight - start;
            while (rect.TransformVector(new Vector3(text.preferredWidth, 0f, 0f)).x > room && text.fontSize > MinSize)
            {
                text.fontSize--;
            }

            rect.anchoredPosition = origin + new Vector2(rect.InverseTransformVector(new Vector3(start - boxLeft, 0f, 0f)).x, 0f);
        }

        //Text of the first criteria line of the result screen the reward belongs to
        private static Text CriteriaText(Text reward)
        {
            UIEvaluation form = reward.GetComponentInParent<UIEvaluation>();
            WGEvaluationPoint[] points = form == null ? null : _Points(form);
            if (points == null)
            {
                return null;
            }

            foreach (WGEvaluationPoint point in points)
            {
                Text text = point == null ? null : TextUtil.TextOf(_Description(point));
                if (text != null)
                {
                    return text;
                }
            }
            return null;
        }

        private const int MinSize = 14;
        //Room left between the item icon and the text
        private const float IconGap = 8f;
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();
        private static readonly AccessTools.FieldRef<UIEvaluation, WGEvaluationPoint[]> _Points = AccessTools.FieldRefAccess<UIEvaluation, WGEvaluationPoint[]>("evaluationPoint");
        private static readonly AccessTools.FieldRef<WGEvaluationPoint, WGText> _Description = AccessTools.FieldRefAccess<WGEvaluationPoint, WGText>("description");
    }

    /*
     * Some texts are written straight into a screen's prefab in Chinese, not taken from the text files, so no translation
     * reaches them. They are replaced when the screen is shown, and get the English font.
     */
    [HarmonyPatch(typeof(UIEvaluation), "Show")]
    public class UIEvaluation_Show_FixedTexts_Hook
    {
        private static readonly Dictionary<string, string> _Texts = new Dictionary<string, string>
        {
            //Bottom of the quest result screen, same wording as SecondaryInterface2903
            { "按下任意鍵繼續遊戲", "Press Any Key to Continue" },
            { "按下任意键继续游戏", "Press Any Key to Continue" },
        };

        public static void Postfix(UIEvaluation __instance)
        {
            foreach (Text text in __instance.GetComponentsInChildren<Text>(true))
            {
                if (text.text != null && _Texts.TryGetValue(text.text.Trim(), out string english))
                {
                    text.text = english;
                    text.font = TextUtil.UIFont;
                    //The box is as wide as the Chinese text, the English one wrapped and its second line was cut off
                    text.horizontalOverflow = HorizontalWrapMode.Overflow;
                    text.verticalOverflow = VerticalWrapMode.Overflow;
                }
            }
        }
    }

    [HarmonyPatch(typeof(UICommission), "Show")]
    public class UICommission_Show_Hook
    {
        public static void Postfix(ref UICommission __instance)
        {
            //Adjusting some elements to make the UI less scuffed (bc English texts are longer)
            RectTransform dynamicCanvas = (RectTransform)__instance.transform.Find("DynamicCanvas");
            RectTransform proclamation = (RectTransform)dynamicCanvas.transform.Find("Proclamation");
            Transform limit = (Transform)proclamation.transform.Find("Limit");

            //Updating the Credits Button Text
            RectTransform limit_Icon = (RectTransform)limit.Find("Limit_Icon");
            RectTransform limit_Title = (RectTransform)limit.Find("Limit_Title");
            RectTransform limit_Content = (RectTransform)limit.Find("Limit_Content");

            limit_Icon.localPosition = new Vector3(-295f, -384f, 0);
            limit_Title.localPosition = new Vector3(-170f, -384f, 0);
            limit_Content.localPosition = new Vector3(-11.37f, -385.82f, 0);
        }
    }

    /*
     * Quest list rows: the time ("2 Turns") ran into the hourglass icon on its left. It shrinks a size at a time (not below
     * MinSize) until its drawn letters start IconGap right of the icon, and is moved right if that is still not enough.
     * Always from the size and place the game gives it, the rows are reused.
     */
    [HarmonyPatch(typeof(WGCommissionScrollBtn), "UpdateWidget")]
    public class WGCommissionScrollBtn_UpdateWidget_Hook
    {
        private const int MinSize = 14;
        private const float IconGap = 4f;

        private static readonly AccessTools.FieldRef<WGScrollBtn, WGText> _Remark = AccessTools.FieldRefAccess<WGScrollBtn, WGText>("remark");
        private static readonly AccessTools.FieldRef<WGScrollBtn, WGImage> _RemarkIcon = AccessTools.FieldRefAccess<WGScrollBtn, WGImage>("remarkIcon");
        private static readonly Dictionary<Text, int> _Size = new Dictionary<Text, int>();
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();

        public static void Postfix(WGCommissionScrollBtn __instance)
        {
            Text time = TextUtil.TextOf(_Remark(__instance));
            WGImage iconWidget = _RemarkIcon(__instance);
            if (time == null || iconWidget == null || string.IsNullOrEmpty(time.text) || time.rectTransform.parent == null)
            {
                return;
            }
            RectTransform rect = time.rectTransform;
            if (!_Size.TryGetValue(time, out int size))
            {
                TextUtil.Prune(_Size);
                TextUtil.Prune(_Origin);
                size = time.fontSize;
                _Size[time] = size;
                _Origin[rect] = rect.anchoredPosition;
            }
            time.fontSize = size;
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                _Origin[rect] = origin;
            }
            rect.anchoredPosition = origin;
            time.horizontalOverflow = HorizontalWrapMode.Overflow;

            Vector3[] corners = new Vector3[4];
            ((RectTransform)iconWidget.transform).GetWorldCorners(corners);
            float limit = Mathf.Max(corners[0].x, corners[2].x) + Mathf.Abs(rect.TransformVector(new Vector3(IconGap, 0f, 0f)).x);
            float? left = InkLayout.InkLeft(time);
            while (left != null && left.Value < limit && time.fontSize > MinSize)
            {
                time.fontSize--;
                left = InkLayout.InkLeft(time);
            }
            if (left != null && left.Value < limit)
            {
                rect.anchoredPosition += new Vector2(rect.parent.InverseTransformVector(new Vector3(limit - left.Value, 0f, 0f)).x, 0f);
            }
        }
    }

    //Quest screen reward rows ("Crimson Phoenix Dex Powder  1 pc"): kept on one line, shrunk until they fit their row
    [HarmonyPatch(typeof(WGCommissionIntroduction), "UpdateWidget")]
    public class WGCommissionIntroduction_UpdateWidget_Hook
    {
        private const int MinSize = 14;

        /*
         * Several criteria ("All four basic stats 40; participate with Duan Hong'er and Zhong Ruoxin") took three widely
         * spaced lines and ran over the line under their row. The lines are drawn closer, then smaller if still needed,
         * until the last one ends above that line (RowLineAbove the "Reward" heading's capitals, at 1920x1080).
         */
        private const float RowLineAbove = 20f;
        private const float MinLineSpacing = 0.85f;
        private static readonly Dictionary<Text, int> _CriteriaSize = new Dictionary<Text, int>();

        private static void FitCriteria(Text criteria, Text label, Text below)
        {
            if (criteria == null)
            {
                return;
            }
            if (!_CriteriaSize.TryGetValue(criteria, out int size))
            {
                TextUtil.Prune(_CriteriaSize);
                size = criteria.fontSize;
                _CriteriaSize[criteria] = size;
            }
            criteria.fontSize = size;
            criteria.lineSpacing = 1f;
            //Drawn from the top of a tall area, the first line can be far from the label: a bigger move is allowed
            SameLine.Align(criteria, label, 6f);
            if (below == null || !SkillBarNames.LettersSpan(below, out float belowTop, out float _))
            {
                return;
            }
            float limit = belowTop + Mathf.Abs(below.rectTransform.TransformVector(new Vector3(0f, RowLineAbove, 0f)).y);
            for (int step = 0; step < 20; step++)
            {
                if (!SkillBarNames.LettersSpan(criteria, out float _, out float lastBase))
                {
                    return;
                }
                //Room for letters going below the line (g, p, y)
                float descent = Mathf.Abs(criteria.rectTransform.TransformVector(new Vector3(0f, criteria.fontSize * 0.25f, 0f)).y);
                if (lastBase - descent >= limit)
                {
                    return;
                }
                if (criteria.lineSpacing > MinLineSpacing)
                {
                    criteria.lineSpacing = Mathf.Max(MinLineSpacing, criteria.lineSpacing - 0.05f);
                }
                else if (criteria.fontSize > MinSize)
                {
                    criteria.fontSize--;
                }
                else
                {
                    return;
                }
                SameLine.Align(criteria, label, 6f);
            }
        }

        public static void Postfix(WGCommissionIntroduction __instance, WGText[] ___EvaluationReward, WGText ___PickUpConditionDescription, WGText ___DeadLine)
        {
            /*
             * "Courtesy 380; Daytime" sat under its "Criteria" label: its first line goes on the label's line like the rows
             * above, from the top, so more criteria take more lines below. The date of "Validity" goes on that word's line.
             */
            Text criteria = TextUtil.TextOf(___PickUpConditionDescription);
            Text deadline = TextUtil.TextOf(___DeadLine);
            if (criteria != null)
            {
                criteria.alignment = (TextAnchor)((int)criteria.alignment % 3);
                criteria.verticalOverflow = VerticalWrapMode.Overflow;
                criteria.text = (criteria.text ?? "").Replace('\u00A0', ' ');
            }
            SameLine.Keep(criteria);
            SameLine.Keep(deadline);
            /*
             * The labels by their text, on the whole quest screen (the "Criteria" label is not inside this widget), looked
             * for again while placing: on the first update their English text is not set yet.
             */
            Transform screen = TextUtil.OwningForm(__instance) is UIForm form ? form.transform : __instance.transform.root;
            string criteriaWords = Heluo.Game.Data.Get<StringTable>("SecondaryInterface1713")?.Text;
            string validityWords = Heluo.Game.Data.Get<StringTable>("SecondaryInterface1715")?.Text;
            string rewardWords = Heluo.Game.Data.Get<StringTable>("SecondaryInterface1714")?.Text;
            Text criteriaLabel = null, deadlineLabel = null, rewardLabel = null;
            LayoutSettler.PlaceUntilSettled(__instance, () =>
            {
                if (criteriaLabel == null) criteriaLabel = SameLine.Find(screen, criteriaWords);
                if (deadlineLabel == null) deadlineLabel = SameLine.Find(screen, validityWords);
                if (rewardLabel == null) rewardLabel = SameLine.Find(screen, rewardWords);
                FitCriteria(criteria, criteriaLabel, rewardLabel);
                SameLine.Align(deadline, deadlineLabel);
            });

            if (___EvaluationReward == null)
            {
                return;
            }

            foreach (WGText reward in ___EvaluationReward)
            {
                TextUtil.ShrinkToWidth(TextUtil.TextOf(reward), MinSize);
            }

            AlignRows(___EvaluationReward);
        }

        /*
         * The reward texts are spaced a little wider apart than the lines between the rows: the first one sits in the middle
         * of its row, the second about 2 pixels and the third about 7 pixels too low (measured at 1920x1080).
         * The rows below the first one are moved up so every text sits in the middle of its row. The lines are this much
         * closer together than the texts were (51.5 against 55 pixels), so it works the same at any resolution.
         */
        private const float RowToTextSpacing = 51.5f / 55f;

        //Where each reward text sits in the prefab, so we always move it from there
        private static readonly Dictionary<RectTransform, Vector2> _RowOrigin = new Dictionary<RectTransform, Vector2>();

        private static void AlignRows(WGText[] rewards)
        {
            if (rewards.Length < 3)
            {
                return;
            }

            RectTransform[] rects = new RectTransform[rewards.Length];
            for (int i = 0; i < rewards.Length; i++)
            {
                Text text = TextUtil.TextOf(rewards[i]);
                if (text == null)
                {
                    return;
                }
                rects[i] = text.rectTransform;
                if (!_RowOrigin.TryGetValue(rects[i], out Vector2 origin))
                {
                    origin = rects[i].anchoredPosition;
                    TextUtil.Prune(_RowOrigin);
                    _RowOrigin[rects[i]] = origin;
                }
                rects[i].anchoredPosition = origin;
            }

            float first = Center(rects[0]);
            float spacing = (first - Center(rects[2])) / 2f * RowToTextSpacing;
            for (int i = 1; i < rects.Length; i++)
            {
                rects[i].position += new Vector3(0f, first - i * spacing - Center(rects[i]), 0f);
            }
        }

        //Vertical world position of the middle of a rect
        private static float Center(RectTransform rect)
        {
            return rect.TransformPoint(rect.rect.center).y;
        }
    }

    //Quest rewards are built in code as "{name}  {count}個", 個 being the Chinese counter for items
    [HarmonyPatch(typeof(CtrlCommission), "get_reward")]
    public class CtrlCommission_GetReward_Hook
    {
        public static void Postfix(ref string __result)
        {
            if (__result == null || !__result.EndsWith("個"))
            {
                return;
            }

            string withoutCounter = __result.Substring(0, __result.Length - 1);
            string count = System.Text.RegularExpressions.Regex.Match(withoutCounter, @"\d+$").Value;
            __result = withoutCounter + (count == "1" ? " pc" : " pcs");
        }
    }
}
