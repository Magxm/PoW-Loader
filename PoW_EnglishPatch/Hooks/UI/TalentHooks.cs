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
    [HarmonyPatch(typeof(WGTraitBtn), "UpdateWidget")]
    public class WGTraitBtn_UpdateWidget_Hook
    {
        public static void Postfix(ref WGText ___itemName)
        {
            Text text = ___itemName.GetComponent<Text>();
            text.alignment = TextAnchor.MiddleLeft;
            text.rectTransform.offsetMin = new Vector2(-120f, -20f);
        }
    }

    /*
     * Status tab traits: the description shrinks (down to 15) to fit its box, and is justified. It sat near the top of the
     * dark box behind it, with much less room below than above, so it is also centered in that box: the drawn letters of the
     * whole text, as Unity lays them out, have the same room above and below.
     */
    [HarmonyPatch(typeof(WGTalentItem), "UpdateWidget")]
    public class WGTalentItem_UpdateWidget_Hook
    {
        private const int MinSize = 15;
        //Room kept above and below the text inside the box
        private const float BoxPadding = 8f;

        //Where each description is in the prefab, the items are reused for every character
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();

        public static void Postfix(WGTalentItem __instance)
        {
            System.Array talents = Traverse.Create(__instance).Field("talents").GetValue() as System.Array;
            if (talents == null)
            {
                return;
            }

            //The texts of each trait, read once here and not on every placing
            Text[] names = new Text[talents.Length];
            Text[] descriptions = new Text[talents.Length];
            for (int i = 0; i < talents.Length; i++)
            {
                Traverse talent = Traverse.Create(talents.GetValue(i));
                names[i] = TextUtil.TextOf(talent.Field("name").GetValue<WGText>());
                descriptions[i] = TextUtil.TextOf(talent.Field("description").GetValue<WGText>());
            }

            for (int i = 0; i < talents.Length; i++)
            {
                FitName(names[i]);

                Text text = descriptions[i];
                if (text == null || string.IsNullOrEmpty(text.text))
                {
                    continue;
                }

                RectTransform rect = text.rectTransform;
                ResetPosition(text);
                RectTransform box = BoxOf(text);
                TextUtil.ShrinkToHeight(text, MinSize);
                float room = WorldHeight(box) - 2f * Mathf.Abs(box.TransformVector(new Vector3(0f, BoxPadding, 0f)).y);
                while (Mathf.Abs(rect.TransformVector(new Vector3(0f, text.preferredHeight, 0f)).y) > room && text.fontSize > MinSize)
                {
                    text.fontSize--;
                }

                //Middle of its own rect first, then the drawn letters are centered in the box
                text.alignment = TextAnchor.MiddleLeft;
                TextUtil.Justify(text);
            }

            //The tab slides in and its layout is only finished in the next frames, until then the places measured can be off
            LayoutSettler.PlaceUntilSettled(__instance, () => Place(names, descriptions));
        }

        //Puts the names and descriptions where they belong, from where the game put them (can be done again at any time)
        private static void Place(Text[] names, Text[] descriptions)
        {
            for (int i = 0; i < names.Length; i++)
            {
                Text text = descriptions[i];
                Text name = names[i];
                if (name != null && name.isActiveAndEnabled && !string.IsNullOrEmpty(name.text))
                {
                    ResetPosition(name);
                    PlaceName(name, text);
                }
                if (text != null && text.isActiveAndEnabled && !string.IsNullOrEmpty(text.text))
                {
                    ResetPosition(text);
                    CenterInBox(text, BoxOf(text));
                }
            }
        }

        //Back where the prefab has it, the items are reused for every character
        private static void ResetPosition(Text text)
        {
            RectTransform rect = text.rectTransform;
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_Origin);
                _Origin[rect] = origin;
            }
            rect.anchoredPosition = origin;
        }

        /*
         * The trait name ("Gifted") sits after the big "Traits :" title, in a smaller font, and was lower than it.
         * It stays where it starts across, and is moved up or down so its letters have the same middle as the title's
         * (middle of the capitals and lower case bands, see WGNurturanceBtn_UpdateButton_Hook).
         */
        private static readonly Dictionary<Text, TextAnchor> _Alignment = new Dictionary<Text, TextAnchor>();

        private static void FitName(Text name)
        {
            if (name == null || string.IsNullOrEmpty(name.text))
            {
                return;
            }

            if (!_Alignment.TryGetValue(name, out TextAnchor alignment))
            {
                alignment = name.alignment;
                TextUtil.Prune(_Alignment);
                _Alignment[name] = alignment;
            }
            //Same side across as in the prefab, middle top to bottom
            switch ((int)alignment % 3)
            {
                case 0: name.alignment = TextAnchor.MiddleLeft; break;
                case 1: name.alignment = TextAnchor.MiddleCenter; break;
                default: name.alignment = TextAnchor.MiddleRight; break;
            }
            TextUtil.ShrinkToWidth(name, 12);
        }

        private static void PlaceName(Text name, Text description)
        {
            RectTransform rect = name.rectTransform;
            Text title = TitleOf(name, description);
            //A group placing both would move the title along with the name
            if (title == null || (LayoutOf(name) != null && LayoutOf(name) == LayoutOf(title)))
            {
                return;
            }
            ResetLayout(name);
            //On the same line as "Traits": the baselines lined up (the name is smaller, so their middles differ)
            if (rect.parent == null || !SkillBarNames.LettersSpan(name, out float _, out float nameBase)
                || !SkillBarNames.LettersSpan(title, out float _, out float titleBase))
            {
                return;
            }
            float shift = titleBase - nameBase;
            //A move bigger than the name itself is a measure gone wrong
            if (Mathf.Abs(shift) > Mathf.Abs(rect.TransformVector(new Vector3(0f, rect.rect.height, 0f)).y))
            {
                return;
            }
            Shift(name, rect.parent.InverseTransformVector(new Vector3(0f, shift, 0f)).y);
        }

        //The title found for each name, the items are reused so it is looked for once
        private static readonly Dictionary<Text, Text> _Titles = new Dictionary<Text, Text>();

        //The "Traits" title on the same row as the name: the biggest other text nearby that overlaps it top to bottom
        private static Text TitleOf(Text name, Text description)
        {
            if (_Titles.TryGetValue(name, out Text cached) && cached != null && cached.isActiveAndEnabled)
            {
                return cached;
            }
            Text found = FindTitle(name, description);
            if (found != null)
            {
                TextUtil.Prune(_Titles);
                _Titles[name] = found;
            }
            return found;
        }

        private static Text FindTitle(Text name, Text description)
        {
            Vector3[] own = new Vector3[4];
            name.rectTransform.GetWorldCorners(own);
            Vector3[] corners = new Vector3[4];
            Text best = null;
            Transform root = name.transform.parent;
            if (root != null && root.parent != null && root.GetComponent<UIForm>() == null)
            {
                root = root.parent;
            }
            if (root == null)
            {
                return null;
            }
            foreach (Text other in root.GetComponentsInChildren<Text>())
            {
                if (other == name || other == description || string.IsNullOrEmpty(other.text) || other.text.Trim().Length < 2)
                {
                    continue;
                }
                other.rectTransform.GetWorldCorners(corners);
                if (corners[1].y <= own[0].y || corners[0].y >= own[1].y)
                {
                    continue;
                }
                if (best == null || other.fontSize > best.fontSize)
                {
                    best = other;
                }
            }
            return best;
        }

        /*
         * The dark box behind a text: the smallest image that spans the text across and holds its middle, among its parents
         * and their other children (the box can be an image drawn behind the text, not only one of its parents).
         * The text's own rect when there is none.
         */
        internal static RectTransform BoxOf(Text text)
        {
            Vector3[] own = new Vector3[4];
            text.rectTransform.GetWorldCorners(own);
            float middle = (own[0].y + own[1].y) / 2f;
            Vector3[] corners = new Vector3[4];
            RectTransform best = null;
            float bestArea = float.MaxValue;
            int levels = 0;
            for (Transform t = text.transform.parent; t != null && levels < 4 && t.GetComponent<UIForm>() == null; t = t.parent, levels++)
            {
                Consider(t);
                foreach (Transform child in t)
                {
                    if (child != text.transform && child.gameObject.activeInHierarchy)
                    {
                        Consider(child);
                    }
                }
            }
            return best ?? text.rectTransform;

            void Consider(Transform t)
            {
                RectTransform rect = t as RectTransform;
                Image image = t.GetComponent<Image>();
                if (rect == null || image == null || !image.enabled)
                {
                    return;
                }
                rect.GetWorldCorners(corners);
                float area = (corners[2].x - corners[0].x) * (corners[1].y - corners[0].y);
                if (corners[0].x <= own[0].x + 1f && corners[2].x >= own[2].x - 1f && corners[0].y < middle && corners[1].y > middle && area < bestArea)
                {
                    best = rect;
                    bestArea = area;
                }
            }
        }

        private static float WorldHeight(RectTransform rect)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return corners[1].y - corners[0].y;
        }

        /*
         * Moves the text so the top of its first line and the bottom of its last line are as far from the box edges.
         * When a layout group places the text, a moved text is put back by the next layout pass, so the shift goes into the
         * group's padding instead (more at the top and less at the bottom moves it down by the same amount, whatever the
         * child alignment). The padding of each group is always taken from the prefab, the items are reused.
         */
        private static void CenterInBox(Text text, RectTransform box)
        {
            ResetLayout(text);
            float? shift = InkLayout.ShiftToMiddle(text, box);
            if (shift != null)
            {
                Shift(text, shift.Value);
            }
        }

        //The layout group that places the text, if any
        private static LayoutGroup LayoutOf(Text text)
        {
            RectTransform rect = text.rectTransform;
            LayoutElement element = text.GetComponent<LayoutElement>();
            if (rect.parent == null || (element != null && element.ignoreLayout))
            {
                return null;
            }
            return rect.parent.GetComponent<LayoutGroup>();
        }

        //Puts back the prefab padding of the group placing the text, so it is measured where the game puts it
        private static void ResetLayout(Text text)
        {
            LayoutGroup layout = LayoutOf(text);
            if (layout == null)
            {
                return;
            }
            if (!_Padding.TryGetValue(layout, out RectOffset original))
            {
                original = new RectOffset(layout.padding.left, layout.padding.right, layout.padding.top, layout.padding.bottom);
                TextUtil.Prune(_Padding);
                _Padding[layout] = original;
            }
            layout.padding = new RectOffset(original.left, original.right, original.top, original.bottom);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)text.rectTransform.parent);
        }

        //Moves the text up by this much (units of its parent), through the padding of its layout group if it has one
        private static void Shift(Text text, float shift)
        {
            LayoutGroup layout = LayoutOf(text);
            if (layout != null)
            {
                ResetLayout(text);
                int units = Mathf.RoundToInt(shift);
                RectOffset original = _Padding[layout];
                layout.padding = new RectOffset(original.left, original.right, original.top - units, original.bottom + units);
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)text.rectTransform.parent);
            }
            else
            {
                text.rectTransform.anchoredPosition += new Vector2(0f, shift);
            }
        }

        private static readonly Dictionary<LayoutGroup, RectOffset> _Padding = new Dictionary<LayoutGroup, RectOffset>();
    }
}
