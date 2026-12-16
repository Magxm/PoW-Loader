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
    //The skill effect box (reading screen and martial arts form) shrinks to fit
    [HarmonyPatch(typeof(WGSkillsIntroduction), "UpdateWidget")]
    public class WGSkillsIntroduction_UpdateWidget_Hook
    {
        //The skill effect shrinks to fit its box and is justified, like the course description
        public static void Prefix(WGPaoMaDengText ___effectDescription)
        {
            if (___effectDescription != null)
            {
                WGPaoMaDengText_AddMessage_Hook.RegisterFitAndJustify(___effectDescription);
            }
        }

        //The book description under the title is justified
        public static void Postfix(WGSkillsIntroduction __instance, WGText ___description, WGText ___name, WGText ___requestMP,
            WGText ___hurt, WGText ___range, WGText ___area, WGText ___cD, WGPaoMaDengText ___effectDescription)
        {
            TextUtil.Justify(TextUtil.TextOf(___description));

            if (TextUtil.OwningForm(__instance) is UIMartialArtsWindow)
            {
                RaiseStats(__instance, new[] { ___hurt, ___range, ___area, ___cD },
                    new Component[] { ___description, ___name, ___requestMP, ___effectDescription });
            }
        }

        /*
         * Skill selection popup: the Damage, Attack Distance, Attack Area and Cooldown Time rows sat low in their box
         * (about 22 above them and 13 below). The rows, names and numbers, move up a little. Only done when the part
         * holding the four numbers holds nothing else of the panel.
         */
        private const float StatsRaise = 6f;

        //Where each moved row is in the prefab, and the padding of a layout group holding the rows
        private static readonly Dictionary<RectTransform, Vector2> _OriginalRow = new Dictionary<RectTransform, Vector2>();
        private static readonly Dictionary<LayoutGroup, RectOffset> _OriginalPadding = new Dictionary<LayoutGroup, RectOffset>();

        private static void RaiseStats(WGSkillsIntroduction widget, WGText[] values, Component[] others)
        {
            Transform[] texts = System.Array.ConvertAll(values, v => TextUtil.TextOf(v) != null ? TextUtil.TextOf(v).transform : null);
            if (System.Array.IndexOf(texts, null) >= 0)
            {
                return;
            }

            //The smallest part of the panel holding all four numbers
            Transform rows = texts[0].parent;
            while (rows != null && !System.Array.TrueForAll(texts, t => t.IsChildOf(rows)))
            {
                rows = rows.parent;
            }
            //Holding only the numbers, it is the numbers column: the labels next to them are one level up
            if (rows != null && rows.GetComponentsInChildren<Text>(true).Length <= texts.Length)
            {
                rows = rows.parent;
            }
            if (rows == null || rows == widget.transform || !rows.IsChildOf(widget.transform))
            {
                return;
            }
            foreach (Component other in others)
            {
                if (other != null && other.transform.IsChildOf(rows))
                {
                    return;
                }
            }

            LayoutGroup layout = rows.GetComponent<LayoutGroup>();
            if (layout != null)
            {
                //The layout places the rows, so it gets less room on top and more below instead
                if (!_OriginalPadding.TryGetValue(layout, out RectOffset padding))
                {
                    padding = new RectOffset(layout.padding.left, layout.padding.right, layout.padding.top, layout.padding.bottom);
                    TextUtil.Prune(_OriginalPadding);
                    _OriginalPadding[layout] = padding;
                }
                layout.padding = new RectOffset(padding.left, padding.right, padding.top - (int)StatsRaise, padding.bottom + (int)StatsRaise);
                return;
            }

            foreach (Transform child in rows)
            {
                RectTransform row = child as RectTransform;
                if (row == null || child.GetComponentInChildren<Text>(true) == null)
                {
                    continue;
                }
                if (!_OriginalRow.TryGetValue(row, out Vector2 position))
                {
                    position = row.anchoredPosition;
                    TextUtil.Prune(_OriginalRow);
                    _OriginalRow[row] = position;
                }
                row.anchoredPosition = position + new Vector2(0f, StatsRaise);
            }
        }
    }

    //The inner art book description is justified like the martial arts one
    [HarmonyPatch(typeof(WGMantraIntroduction), "UpdateWidget")]
    public class WGMantraIntroduction_UpdateWidget_Hook
    {
        public static void Postfix(WGText ___description)
        {
            TextUtil.Justify(TextUtil.TextOf(___description));
        }
    }

    //The course description on the elective screen shrinks to fit, and the learnable skill rows get room for their English names
    [HarmonyPatch(typeof(WGCourseIntroduction), "UpdateWidget")]
    public class WGCourseIntroduction_UpdateWidget_Hook
    {
        private const float Gap = 8f;
        private const int MinNameSize = 12;
        //The prefab label is bigger than the skill names (20), 18 keeps it a label next to them
        private const int LabelSize = 18;

        //Where each "Qi Usage" label sits in the prefab (inside its parent, so moving or scrolling the screen does not change it), so we always move it from there
        private static readonly Dictionary<RectTransform, Vector2> _LabelOrigin = new Dictionary<RectTransform, Vector2>();

        public static void Prefix(WGPaoMaDengText ___description)
        {
            if (___description != null)
            {
                WGPaoMaDengText_AddMessage_Hook.RegisterFitAndJustify(___description);
            }
        }

        //Each skill row is: skill name, "Qi Usage" label, Qi number. Long English names ran into the label.
        //We move the label right up to the number, then shrink the name if it still does not end before the label.
        public static void Postfix(WGCourseIntroduction __instance, GameObject[] ___skillGo, WGText[] ___skills, WGText[] ___mps)
        {
            CenterDescriptionTitle(__instance);

            if (___skillGo == null || ___skills == null || ___mps == null)
            {
                return;
            }

            for (int i = 0; i < ___skillGo.Length && i < ___skills.Length && i < ___mps.Length; i++)
            {
                if (___skillGo[i] == null || !___skillGo[i].activeSelf)
                {
                    continue;
                }

                Text name = TextUtil.TextOf(___skills[i]);
                Text mp = TextUtil.TextOf(___mps[i]);
                if (name == null || mp == null)
                {
                    continue;
                }

                Text label = null;
                foreach (Text t in ___skillGo[i].GetComponentsInChildren<Text>(true))
                {
                    if (t != name && t != mp && !string.IsNullOrEmpty(t.text))
                    {
                        label = t;
                        break;
                    }
                }

                FitRow(name, label, mp);
            }
        }

        //The "Description" title ran into the diamond at the right end of its band. It gets the size the translation gives the
        //"Skills Learned" title above it (20.5), and is centered on that title, which sits in the middle of the same band.
        private const string DescriptionTitleId = "SecondaryInterface0107";
        private const string SkillsTitleId = "SecondaryInterface0106";
        private const int DescriptionTitleSize = 20;

        //Where the "Description" title sits in the prefab, so we always move it from there
        private static readonly Dictionary<RectTransform, Vector2> _TitleOrigin = new Dictionary<RectTransform, Vector2>();

        //The "Description" and "Skills Learned" titles of each course widget, found once
        private static readonly Dictionary<WGCourseIntroduction, Text[]> _Titles = new Dictionary<WGCourseIntroduction, Text[]>();

        private static void CenterDescriptionTitle(WGCourseIntroduction widget)
        {
            if (!_Titles.TryGetValue(widget, out Text[] titles))
            {
                UIForm form = TextUtil.OwningForm(widget);
                if (form == null)
                {
                    return;
                }
                titles = new Text[2];
                foreach (WGStringTable label in form.GetComponentsInChildren<WGStringTable>(true))
                {
                    string id = TextUtil.StringId(label);
                    if (id == DescriptionTitleId)
                    {
                        titles[0] = label.GetComponent<Text>();
                    }
                    else if (id == SkillsTitleId)
                    {
                        titles[1] = label.GetComponent<Text>();
                    }
                }
                TextUtil.Prune(_Titles);
                _Titles[widget] = titles;
            }

            Text title = titles[0];
            Text skills = titles[1];
            if (title == null || string.IsNullOrEmpty(title.text))
            {
                return;
            }

            title.fontSize = DescriptionTitleSize;

            RectTransform rect = title.rectTransform;
            if (!_TitleOrigin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_TitleOrigin);
                _TitleOrigin[rect] = origin;
            }
            rect.anchoredPosition = origin;

            if (skills == null || string.IsNullOrEmpty(skills.text))
            {
                return;
            }
            TextUtil.VisibleX(title, out float titleLeft, out float titleRight);
            TextUtil.VisibleX(skills, out float skillsLeft, out float skillsRight);
            rect.position += new Vector3((skillsLeft + skillsRight - titleLeft - titleRight) / 2f, 0f, 0f);
        }

        private static void FitRow(Text name, Text label, Text mp)
        {
            TextUtil.VisibleX(mp, out float mpLeft, out _);
            float rightLimit = mpLeft;

            if (label != null)
            {
                RectTransform labelRect = label.rectTransform;
                if (!_LabelOrigin.TryGetValue(labelRect, out Vector2 origin))
                {
                    origin = labelRect.anchoredPosition;
                    TextUtil.Prune(_LabelOrigin);
                    _LabelOrigin[labelRect] = origin;
                }
                labelRect.anchoredPosition = origin;
                label.fontSize = Mathf.Min(label.fontSize, LabelSize);

                TextUtil.VisibleX(label, out float labelLeft, out float labelRight);
                float shift = mpLeft - TextUtil.WorldWidth(labelRect, Gap) - labelRight;
                if (shift > 0)
                {
                    labelRect.position += new Vector3(shift, 0f, 0f);
                    labelLeft += shift;
                }
                rightLimit = labelLeft;
            }

            //One line, shrunk until it ends a gap before the label (or the number)
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            TextUtil.VisibleX(name, out float nameLeft, out float nameRight);
            float available = rightLimit - TextUtil.WorldWidth(name.rectTransform, Gap) - nameLeft;
            float width = nameRight - nameLeft;
            if (available > 0 && width > available)
            {
                name.fontSize = Mathf.Max(MinNameSize, Mathf.FloorToInt(name.fontSize * available / width));
            }
        }
    }

    /*
     * Refine Medicine: the master's speech bubble broke in the middle of words ("It / 's a hassle", the game turns the spaces
     * into non-breaking spaces). It wraps at spaces again and shrinks if it would not fit the bubble.
     * The text area was nearer the bubble's left side: it is placed with the same gap on both sides, and the lines are
     * justified, so both margins are straight.
     */
    [HarmonyPatch(typeof(WGElixirIntroduction), "UpdateWidget", new[] { typeof(ElixirIntroductionInfo) })]
    public class WGElixirIntroduction_UpdateWidget_Hook
    {
        private const int MinSize = 14;

        //The text area of the prefab (left and right edges), the bubble is shown again and again
        private static readonly Dictionary<RectTransform, Vector2[]> _Original = new Dictionary<RectTransform, Vector2[]>();

        public static void Postfix(WGElixirIntroduction __instance, WGText ___talk)
        {
            LowerEffectHeading(__instance);
            Text text = TextUtil.TextOf(___talk);
            if (text == null)
            {
                return;
            }
            SpanBubble(text);
            TextUtil.ShrinkToBox(text, MinSize);
            //Justified lines need the text aligned to the left (same height in the bubble as before)
            text.alignment = (TextAnchor)((int)text.alignment / 3 * 3);
            TextUtil.Justify(text);
        }

        /*
         * The bubble's edges on a 1920x1080 screen (left 1283, right 1708), the text kept Gap inside both. Measured on the
         * screen rather than from the game's text area, whose edges changed from one message to the next. The area gets
         * that width and its pivot is moved so its edges land there at the position the game gives it.
         */
        private const float BubbleLeft = 1283f, BubbleRight = 1708f, Gap = 32f, ReferenceWidth = 1920f;

        //The "Effect" heading sat close under the info text, it moves down EffectLower (from its place in the prefab)
        private const float EffectLower = 8f;
        private static readonly Dictionary<RectTransform, Vector2> _HeadingOrigin = new Dictionary<RectTransform, Vector2>();
        private static Text _Effect;

        private static void LowerEffectHeading(WGElixirIntroduction widget)
        {
            if (_Effect == null)
            {
                foreach (Text label in widget.GetComponentsInChildren<Text>(true))
                {
                    if (label.text != null && label.text.Trim() == "Effect")
                    {
                        _Effect = label;
                        break;
                    }
                }
                if (_Effect == null)
                {
                    return;
                }
            }
            RectTransform rect = _Effect.rectTransform;
            if (!_HeadingOrigin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_HeadingOrigin);
                _HeadingOrigin[rect] = origin;
            }
            rect.anchoredPosition = origin - new Vector2(0f, EffectLower);
        }

        private static void SpanBubble(Text text)
        {
            RectTransform rect = text.rectTransform;
            if (!_Original.TryGetValue(rect, out Vector2[] original))
            {
                original = new[] { rect.sizeDelta, rect.pivot };
                TextUtil.Prune(_Original);
                _Original[rect] = original;
            }
            rect.sizeDelta = original[0];
            rect.pivot = original[1];

            Canvas canvas = text.canvas != null ? text.canvas.rootCanvas : null;
            Transform space = rect.parent;
            if (canvas == null || space == null)
            {
                return;
            }
            //Screen points of the wanted edges, as world positions along the canvas
            Vector3[] screen = new Vector3[4];
            ((RectTransform)canvas.transform).GetWorldCorners(screen);
            float Along(float x) => Mathf.Lerp(screen[0].x, screen[2].x, x / ReferenceWidth);
            float left = space.InverseTransformPoint(new Vector3(Along(BubbleLeft + Gap), rect.position.y, rect.position.z)).x;
            float right = space.InverseTransformPoint(new Vector3(Along(BubbleRight - Gap), rect.position.y, rect.position.z)).x;
            if (right <= left)
            {
                return;
            }

            //Where the pivot is in the parent, then a width and pivot that put the edges at left and right from there
            float scale = Mathf.Abs(rect.localScale.x) > 0.0001f ? Mathf.Abs(rect.localScale.x) : 1f;
            float pivotX = space.InverseTransformPoint(rect.position).x;
            float width = (right - left) / scale;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x + width - rect.rect.width, rect.sizeDelta.y);
            rect.pivot = new Vector2((pivotX - left) / (right - left), rect.pivot.y);
        }
    }
}
