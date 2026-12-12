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
    [HarmonyPatch(typeof(UIRelationship), "UpdateRelationship")]
    public class UIRelationship_UpdateRelationship_Hook
    {
        public static void Postfix(UIRelationship __instance, ref Text ___community_name, ref Text ___community_introduction, WGFavorability[] ___community_fav_level)
        {
            //Before fitting the abilities, so they are measured in the font they are shown in
            TextUtil.ReplaceGameFont(__instance, TextUtil.UIFont);
            RelationshipAbilities.Fit(___community_fav_level);

            ___community_name.font = TextUtil.UIFont;
            ___community_introduction.font = TextUtil.UIFont;

            //The name box is sized for 2-4 Chinese characters, "Nan Feihuang" wrapped at the space and only "Nan" was left. We keep it on one line and shrink it to fit.
            TextUtil.ShrinkToWidth(___community_name, 16);

            //The game turns every space into a non-breaking space (StringTool.Replace), so English lines broke in the middle of words. Turning them back allows wrapping at spaces.
            ___community_introduction.text = ___community_introduction.text.Replace('\u00A0', ' ');

            //Longer bios got cut off at the bottom of the Info box, so we let the text shrink until it fits with a little room
            //above and below, then justify it. It sits in the middle of the box, so the room is the same at the top and bottom.
            TextUtil.ShrinkToBox(___community_introduction, 12, BioPadding);
            ___community_introduction.alignment = TextAnchor.MiddleLeft;
            TextUtil.Justify(___community_introduction);

            //The text sits closer to the right edge of the Info box than to the left one, moved left so both gaps are about the same
            RectTransform rect = ___community_introduction.rectTransform;
            if (!_BioOrigin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_BioOrigin);
                _BioOrigin[rect] = origin;
            }
            rect.anchoredPosition = origin + new Vector2(-BioShift, 0f);
        }

        private const float BioShift = 8f;
        private const float BioPadding = 4f;

        //Where the bio sits in the prefab, so we always move it from there
        private static readonly Dictionary<RectTransform, Vector2> _BioOrigin = new Dictionary<RectTransform, Vector2>();
    }

    /*
     * Relationship screen, the ability text of every level: the text area was wider than the gray bar behind it,
     * so long texts ran past the bar. The text area now ends a little before the right end of the bar, and all
     * levels get the same font size, the largest at which every unlocked text fits on its lines.
     */
    public static class RelationshipAbilities
    {
        private const float Margin = 12f;
        private const int MinSize = 14;

        private static readonly AccessTools.FieldRef<WGFavorability, Text> _Content = AccessTools.FieldRefAccess<WGFavorability, Text>("content");

        //Width, position and font size each text has in the prefab
        private static readonly Dictionary<Text, float[]> _Original = new Dictionary<Text, float[]>();

        public static void Fit(WGFavorability[] levels)
        {
            if (levels == null)
            {
                return;
            }

            var texts = new List<Text>();
            foreach (WGFavorability level in levels)
            {
                Text content = level != null ? _Content(level) : null;
                RectTransform bar = content != null ? content.transform.parent as RectTransform : null;
                if (bar == null)
                {
                    continue;
                }

                RectTransform rect = content.rectTransform;
                if (!_Original.TryGetValue(content, out float[] original))
                {
                    original = new[] { rect.sizeDelta.x, rect.anchoredPosition.x, content.fontSize };
                    TextUtil.Prune(_Original);
                    _Original[content] = original;
                }
                rect.sizeDelta = new Vector2(original[0], rect.sizeDelta.y);
                rect.anchoredPosition = new Vector2(original[1], rect.anchoredPosition.y);
                content.fontSize = (int)original[2];

                //Keeping the left end, the right end comes Margin before the end of the bar
                float left = rect.rect.xMin;
                float barRight = rect.InverseTransformPoint(bar.TransformPoint(new Vector3(bar.rect.xMax, 0f, 0f))).x;
                float width = barRight - Margin - left;
                if (width > 0f && width < rect.rect.width)
                {
                    float shrink = rect.rect.width - width;
                    rect.sizeDelta -= new Vector2(shrink, 0f);
                    rect.anchoredPosition -= new Vector2(shrink * (1f - rect.pivot.x), 0f);
                }

                content.text = content.text.Replace('\u00A0', ' ');
                content.horizontalOverflow = HorizontalWrapMode.Wrap;
                texts.Add(content);
            }

            int size = int.MaxValue;
            foreach (Text text in texts)
            {
                size = Mathf.Min(size, text.fontSize);
            }
            while (size > MinSize && !AllFit(texts, size))
            {
                size--;
            }
            foreach (Text text in texts)
            {
                text.fontSize = size;
            }
        }

        //Whether every unlocked text fits its area at this size without breaking its lines
        private static bool AllFit(List<Text> texts, int size)
        {
            foreach (Text text in texts)
            {
                //Locked levels hide their text
                if (!text.gameObject.activeSelf || string.IsNullOrEmpty(text.text))
                {
                    continue;
                }

                text.fontSize = size;
                float width = text.rectTransform.rect.width;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                bool fits = text.preferredWidth <= width;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                if (!fits || text.preferredHeight > text.rectTransform.rect.height)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
