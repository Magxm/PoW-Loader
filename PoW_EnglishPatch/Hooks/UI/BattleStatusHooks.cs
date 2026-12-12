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
    [HarmonyPatch(typeof(UIBattleStatus), "UpdateView")]
    public class UIBattleStatus_UpdateView_Hook
    {
        public static void Postfix(ref UIBattleStatus __instance)
        {
            __instance.FinalCounterAttack.GetComponent<Text>().horizontalOverflow = HorizontalWrapMode.Overflow;
            __instance.FinalCrit.GetComponent<Text>().horizontalOverflow = HorizontalWrapMode.Overflow;
            __instance.FinalDodge.GetComponent<Text>().horizontalOverflow = HorizontalWrapMode.Overflow;
            __instance.FinalHit.GetComponent<Text>().horizontalOverflow = HorizontalWrapMode.Overflow;
            __instance.FinalParry.GetComponent<Text>().horizontalOverflow = HorizontalWrapMode.Overflow;

            //The bio broke in the middle of words (the game turns the spaces into non-breaking spaces) and ran over the top of
            //its box. It wraps at spaces again and shrinks until it fits the box. The text area (200 high) is a little taller
            //than the light box drawn behind it (about 190), so some room is kept free above and below, fonts with tall lines
            //(Yu Gothic) otherwise stuck out of the box.
            TextUtil.ShrinkToBox(TextUtil.TextOf(__instance.Introduction), BioMinSize, BioPadding);

            //The inner art and gear names under their icons took 3 lines and ran into the icon ("Martial Code of the Fierce
            //Marquis"), or were cut at the right ("Cordierite Handwraps"). They shrink until they take at most 2 lines.
            foreach (WGPropsIntroduction slot in new[] { __instance.Mantra, __instance.Weapon, __instance.Cloth, __instance.Jewelry })
            {
                if (slot != null)
                {
                    TextUtil.ShrinkToLines(TextUtil.TextOf(_PropsName(slot)), NameLines, NameMinSize);
                }
            }
        }

        private const int BioMinSize = 12;
        private const float BioPadding = 8f;
        private const int NameLines = 2;
        private const int NameMinSize = 12;

        private static readonly AccessTools.FieldRef<WGPropsIntroduction, WGText> _PropsName = AccessTools.FieldRefAccess<WGPropsIntroduction, WGText>("propsName");
    }

    /*
     * The label under a buff or debuff icon in combat sits on a dark tab (OverlayIcon), which reads poorly behind the English
     * labels. Its images are hidden (HideBuffLabelBackground in the config file), the round icon and the label text stay.
     * Without the tab the small label stood straight on the battlefield and looked washed out on light ground, so it gets a
     * thin dark outline instead. Done whenever an icon is set up or its label changes, the icons are reused for every buff.
     */
    [HarmonyPatch]
    public class WGBufferIcon_LabelBackground_Hook
    {
        private static readonly AccessTools.FieldRef<WGBufferIcon, GameObject> _Tab = AccessTools.FieldRefAccess<WGBufferIcon, GameObject>("OverlayIcon");
        private static readonly AccessTools.FieldRef<WGBufferIcon, Image> _Icon = AccessTools.FieldRefAccess<WGBufferIcon, Image>("Icon");
        private static readonly AccessTools.FieldRef<WGBufferIcon, Text> _Label = AccessTools.FieldRefAccess<WGBufferIcon, Text>("Overlay");

        private static readonly Color OutlineColor = new Color(0f, 0f, 0f, 0.85f);
        private static readonly Vector2 OutlineDistance = new Vector2(1f, -1f);

        //The outline is in the label's own units, a label drawn bigger and shrunk needs it bigger to look the same
        internal static Vector2 OutlineFor(Text label)
        {
            float scale = label.rectTransform.localScale.x;
            return scale > 0f ? OutlineDistance / scale : OutlineDistance;
        }

        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(WGBufferIcon), "SetBufferOverlay");
            yield return AccessTools.Method(typeof(WGBufferIcon), "SetIcon");
        }

        public static void Postfix(WGBufferIcon __instance)
        {
            GameObject tab = _Tab(__instance);
            if (!EnglishPatch.HideBuffLabelBackground || tab == null)
            {
                return;
            }

            Image icon = _Icon(__instance);
            foreach (Image image in tab.GetComponentsInChildren<Image>(true))
            {
                if (image != icon)
                {
                    image.enabled = false;
                }
            }

            Text label = _Label(__instance);
            if (label != null && label.GetComponent<Outline>() == null)
            {
                Outline outline = label.gameObject.AddComponent<Outline>();
                outline.effectColor = OutlineColor;
                outline.effectDistance = OutlineFor(label);
            }
        }
    }

    /*
     * The label under a stacking buff icon in combat is "{name}\n{level}" ("Confused" in orange, "Lv 1" below). Its box is as
     * wide as the icon, so the name broke in the middle ("Conf / used") and pushed the level out of the box.
     * Each line stays whole now, and the label shrinks until its widest line fits the space between two icons (a little
     * less, so labels of icons next to each other never touch).
     */
    [HarmonyPatch(typeof(WGBufferIcon), "SetBufferOverlay")]
    public class WGBufferIcon_SetBufferOverlay_Hook
    {
        private const int MinSize = 10;
        //Part of the distance between two icons a label may take
        private const float RoomShare = 0.95f;

        private static readonly AccessTools.FieldRef<WGBufferIcon, Text> _Overlay = AccessTools.FieldRefAccess<WGBufferIcon, Text>("Overlay");
        private static readonly AccessTools.FieldRef<WGBufferGroup, List<WGBufferIcon>> _Icons =
            AccessTools.FieldRefAccess<WGBufferGroup, List<WGBufferIcon>>("bufferItems");

        //Size each label has in the prefab, the icons are reused for every buff
        private static readonly Dictionary<Text, int> _OriginalSize = new Dictionary<Text, int>();

        public static void Postfix(WGBufferIcon __instance, int overlay)
        {
            Text label = _Overlay(__instance);
            if (overlay == 0 || label == null || string.IsNullOrEmpty(label.text))
            {
                return;
            }

            if (!_OriginalSize.TryGetValue(label, out int size))
            {
                size = label.fontSize;
                TextUtil.Prune(_OriginalSize);
                _OriginalSize[label] = size;
            }
            int sharp = Sharpen(label);
            label.fontSize = size * sharp;
            label.resizeTextForBestFit = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.text = label.text.Replace('\u00A0', ' ');
            if (sharp != 1)
            {
                label.text = TextUtil.ScaleSizeTags(label.text, sharp);
            }

            float room = Mathf.Abs(label.rectTransform.InverseTransformVector(new Vector3(WorldRoom(__instance), 0f, 0f)).x);
            while (label.fontSize > MinSize * sharp && TextUtil.LinesWidth(label, label.text) > room)
            {
                label.fontSize--;
            }

            CloseToIcon(__instance, label);
        }

        /*
         * The label sat far below the round icon, a big gap was left between them. Its letters now start IconGap below
         * the bottom of the icon (measured from the top of the capitals of its first line).
         */
        private const float IconGap = 3f;

        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();

        private static void CloseToIcon(WGBufferIcon buff, Text label)
        {
            RectTransform rect = label.rectTransform;
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                TextUtil.Prune(_Origin);
                origin = rect.anchoredPosition;
                _Origin[rect] = origin;
            }
            rect.anchoredPosition = origin;

            Image icon = buff.Icon;
            if (icon == null || rect.parent == null || !SkillBarNames.LettersSpan(label, out float top, out float bottom))
            {
                return;
            }
            Vector3[] corners = new Vector3[4];
            icon.rectTransform.GetWorldCorners(corners);
            float gap = Mathf.Abs(rect.TransformVector(new Vector3(0f, IconGap, 0f)).y);
            float up = corners[0].y - gap - top;
            //Only closer: a label already close to the icon (or over it) stays where it is
            if (up > 0f)
            {
                rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, up, 0f)).y);
            }
        }

        /*
         * Hovering a buff zooms its icon and the label with it. Text is drawn for its own size, so zoomed it was blurry.
         * The label is drawn twice as big and shrunk back by half: the same size on screen, and sharp when zoomed.
         * Done once per label (its area doubled, its scale halved), returns how much bigger its font is drawn.
         */
        private const int Sharpness = 2;

        private static readonly HashSet<Text> _Sharpened = new HashSet<Text>();

        //Labels whose scale something else sets (an animation), they keep the game's way
        private static readonly HashSet<Text> _NotSharpened = new HashSet<Text>();

        internal static int Sharpen(Text label)
        {
            if (_Sharpened.Contains(label))
            {
                return Sharpness;
            }
            RectTransform rect = label.rectTransform;
            //Only an area of fixed size can simply be doubled
            if (_NotSharpened.Contains(label) || rect.anchorMin != rect.anchorMax)
            {
                return 1;
            }
            rect.sizeDelta *= Sharpness;
            rect.localScale /= Sharpness;
            TextUtil.Prune(_Sharpened);
            _Sharpened.Add(label);
            SetOutline(label);
            label.gameObject.AddComponent<SharpLabelGuard>().Watch(rect.localScale);
            return Sharpness;
        }

        //Back to the game's way, when an animation sets the label's scale itself (it would be shown twice as big)
        internal static void Unsharpen(Text label)
        {
            if (!_Sharpened.Remove(label))
            {
                return;
            }
            TextUtil.Prune(_NotSharpened);
            _NotSharpened.Add(label);
            label.rectTransform.sizeDelta /= Sharpness;
            label.fontSize = Mathf.Max(1, label.fontSize / Sharpness);
            label.text = TextUtil.ScaleSizeTags(label.text, 1f / Sharpness);
            SetOutline(label);
        }

        private static void SetOutline(Text label)
        {
            Outline outline = label.GetComponent<Outline>();
            if (outline != null)
            {
                outline.effectDistance = WGBufferIcon_LabelBackground_Hook.OutlineFor(label);
            }
        }

        //The icon row each icon belongs to, found once (the icons stay in their row)
        private static readonly Dictionary<WGBufferIcon, WGBufferGroup> _Group = new Dictionary<WGBufferIcon, WGBufferGroup>();

        //The distance between two icons of the group, or the icon's own width when the group has a single icon
        private static float WorldRoom(WGBufferIcon icon)
        {
            if (!_Group.TryGetValue(icon, out WGBufferGroup group))
            {
                group = icon.GetComponentInParent<WGBufferGroup>();
                TextUtil.Prune(_Group);
                _Group[icon] = group;
            }
            List<WGBufferIcon> icons = group != null ? _Icons(group) : null;
            if (icons != null && icons.Count >= 2 && icons[0] != null && icons[1] != null)
            {
                return Mathf.Abs(icons[1].transform.position.x - icons[0].transform.position.x) * RoomShare;
            }
            RectTransform rect = icon.Icon != null ? icon.Icon.rectTransform : (RectTransform)icon.transform;
            return Mathf.Abs(rect.TransformVector(new Vector3(rect.rect.width, 0f, 0f)).x);
        }
    }

    //The skill row of the battle status window (a character's status in combat): the same as the skill bar
    [HarmonyPatch(typeof(UIBattleStatus), "set_all_button")]
    public class UIBattleStatus_SetAllButton_Hook
    {
        public static void Postfix(UIBattleStatus __instance)
        {
            UIBattleUnitMenu_SetAllButton_Hook.FitNames(__instance.Skill_Buttons, __instance.Special_Skill_Button);
        }
    }

    /*
     * The skill bar at the bottom of the battle screen: long skill names ran into the names next to them or were cut.
     * Each name gets the room between two skills (a little less, so neighbours keep a gap), goes on two lines if one is
     * too wide, and only shrinks if two lines are still too wide.
     */
    [HarmonyPatch(typeof(UIBattleUnitMenu), "set_all_button")]
    public class UIBattleUnitMenu_SetAllButton_Hook
    {
        private const int MinSize = 12;
        //Part of the distance between two skills a name may take
        private const float RoomShare = 0.92f;

        private static readonly AccessTools.FieldRef<WGSkillBtn, Text> _SkillName = AccessTools.FieldRefAccess<WGSkillBtn, Text>("skill_name");

        //Size each name has in the prefab, the buttons are reused for every unit
        private static readonly Dictionary<Text, int> _OriginalSize = new Dictionary<Text, int>();

        public static void Postfix(WGSkillBtn[] ___skill_buttons, WGSkillBtn ___special_skill_button)
        {
            FitNames(___skill_buttons, ___special_skill_button);
        }

        //Also used for the skill row of the battle status window (UIBattleStatus_SetAllButton_Hook)
        public static void FitNames(WGSkillBtn[] buttons, WGSkillBtn special)
        {
            if (buttons == null || buttons.Length < 2 || buttons[0] == null || buttons[1] == null)
            {
                return;
            }

            float room = Mathf.Abs(buttons[1].transform.position.x - buttons[0].transform.position.x) * RoomShare;
            foreach (WGSkillBtn button in buttons)
            {
                Fit(button, room);
            }
            Fit(special, room);
        }

        private static void Fit(WGSkillBtn button, float worldRoom)
        {
            Text name = button == null ? null : _SkillName(button);
            if (name == null || string.IsNullOrEmpty(name.text))
            {
                return;
            }

            if (!_OriginalSize.TryGetValue(name, out int size))
            {
                size = name.fontSize;
                TextUtil.Prune(_OriginalSize);
                _OriginalSize[name] = size;
            }
            name.fontSize = size;
            name.resizeTextForBestFit = false;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.verticalOverflow = VerticalWrapMode.Overflow;

            float room = Mathf.Abs(name.rectTransform.InverseTransformVector(new Vector3(worldRoom, 0f, 0f)).x);
            string oneLine = name.text.Replace('\n', ' ').Replace('\u00A0', ' ').Trim();
            name.text = TextUtil.LinesWidth(name, oneLine) <= room ? oneLine : TextUtil.TwoLines(name, oneLine);
            while (name.fontSize > MinSize && TextUtil.LinesWidth(name, name.text) > room)
            {
                name.fontSize--;
            }
        }
    }

    [HarmonyPatch(typeof(WGBattleInfo), "UpdateInfo")]
    public class WGBattleInfo_UpdateInfo_Hook
    {
        public static void Postfix(Text ___Name)
        {
            ___Name.font = TextUtil.UIFont;
            ___Name.horizontalOverflow = HorizontalWrapMode.Overflow;
        }
    }

    /*
     * The item and gear popup in combat (UIBattleInventoryWindow). It has two copies of the panel: StaticCanvas/PropsBG draws
     * the paper, the "Info", "Criteria" and "Effect" banners and their titles, DynamicCanvas/PropsIntroduction draws the same
     * banners again with the texts in them. The banners are separate objects (not part of the paper picture), so they can move.
     * The Info text area is 75 high and its 3rd line already touched the "Criteria" banner, a 4th line ran over it.
     * The Criteria and Effect parts (both copies of the banners, with their texts) move down as far as the Info text needs,
     * the Effect text keeps its bottom edge. They move at most as far as the Effect text still fits, a longer Info shrinks.
     */
    internal static class BattlePopup
    {
        //Gap kept between the Info text and the "Criteria" banner below it, and between the "Effect" banner and its text
        private const float Gap = 8f;

        //Position and size each part has in the prefab, the popup is updated for every item
        private static readonly Dictionary<RectTransform, Vector2[]> _Original = new Dictionary<RectTransform, Vector2[]>();

        public static void Layout(WGPropsIntroduction popup, Text info, Text condition, Text effect, int minSize)
        {
            RectTransform panel = popup.transform as RectTransform;
            RectTransform conditionBanner = condition != null ? condition.transform.parent as RectTransform : null;
            RectTransform effectBanner = effect != null ? effect.transform.parent as RectTransform : null;
            if (panel == null || info == null || conditionBanner == null || effectBanner == null
                || conditionBanner.name != "ConditionDescription" || effectBanner.name != "EffectDescription"
                || conditionBanner.parent != panel || effectBanner.parent != panel)
            {
                return;
            }

            Transform window = TextUtil.OwningForm(popup)?.transform;
            RectTransform staticConditionBanner = window?.Find("StaticCanvas/PropsBG/ConditionDescription") as RectTransform;
            RectTransform staticEffectBanner = window?.Find("StaticCanvas/PropsBG/EffectDescription") as RectTransform;
            PopupTitles.SetSize(TextUtil.OwningForm(popup));

            foreach (RectTransform rect in new[] { info.rectTransform, conditionBanner, effectBanner, effect.rectTransform, staticConditionBanner, staticEffectBanner })
            {
                Restore(rect);
            }

            foreach (Text text in new[] { info, effect })
            {
                text.text = text.text?.Replace('\u00A0', ' ');
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
            }

            //How far down Criteria and Effect have to go for the whole Info text, and how far they can go
            float infoTop = Top(info.rectTransform, panel);
            float conditionTop = Top(conditionBanner, panel);
            float wanted = conditionTop - (infoTop - info.preferredHeight - Gap);
            float room = Bottom(effectBanner, panel) - Gap - Bottom(effect.rectTransform, panel) - effect.preferredHeight;
            float shift = Mathf.Clamp(wanted, 0f, Mathf.Max(0f, room));

            if (shift > 0f)
            {
                foreach (RectTransform banner in new[] { conditionBanner, effectBanner, staticConditionBanner, staticEffectBanner })
                {
                    if (banner != null)
                    {
                        banner.anchoredPosition -= new Vector2(0f, shift);
                    }
                }
                //The Effect text moved down with its banner, its bottom edge goes back up to where it was
                MoveBottom(effect.rectTransform, -shift);
            }

            //Info may use the room down to the gap above the (moved) "Criteria" banner
            float infoBottom = conditionTop - shift + Gap;
            MoveBottom(info.rectTransform, Bottom(info.rectTransform, panel) - infoBottom);
            if (info.preferredHeight > info.rectTransform.rect.height)
            {
                TextUtil.ShrinkToHeight(info, minSize);
            }
            if (effect.preferredHeight > effect.rectTransform.rect.height)
            {
                TextUtil.ShrinkToHeight(effect, minSize);
            }
        }

        private static void Restore(RectTransform rect)
        {
            if (rect == null)
            {
                return;
            }
            if (!_Original.TryGetValue(rect, out Vector2[] original))
            {
                original = new[] { rect.anchoredPosition, rect.sizeDelta };
                TextUtil.Prune(_Original);
                _Original[rect] = original;
            }
            rect.anchoredPosition = original[0];
            rect.sizeDelta = original[1];
        }

        //Moves the bottom edge of a rect down by down (up when negative), the top edge stays, whatever its pivot
        private static void MoveBottom(RectTransform rect, float down)
        {
            rect.sizeDelta += new Vector2(0f, down);
            rect.anchoredPosition -= new Vector2(0f, down * (1f - rect.pivot.y));
        }

        //Top and bottom edge of a rect, in the panel's space
        private static float Top(RectTransform rect, RectTransform panel)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return panel.InverseTransformPoint(corners[1]).y;
        }

        private static float Bottom(RectTransform rect, RectTransform panel)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return panel.InverseTransformPoint(corners[0]).y;
        }
    }

    //The battle status window: inner art, gear and skill names in the middle of their areas (see LetterCentering)
    [HarmonyPatch]
    public class UIBattleStatus_CenterNames_Hook
    {
        private static readonly AccessTools.FieldRef<WGPropsIntroduction, WGText> _PropsName = AccessTools.FieldRefAccess<WGPropsIntroduction, WGText>("propsName");
        private static readonly AccessTools.FieldRef<WGSkillBtn, Text> _SkillName = AccessTools.FieldRefAccess<WGSkillBtn, Text>("skill_name");

        //After the hooks that size the names (UIBattleStatus_UpdateView_Hook, UIBattleStatus_SetAllButton_Hook)
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UIBattleStatus), "UpdateView");
            yield return AccessTools.Method(typeof(UIBattleStatus), "set_all_button");
        }

        [HarmonyPriority(Priority.Low)]
        public static void Postfix(UIBattleStatus __instance)
        {
            var names = new List<Text>();
            foreach (WGPropsIntroduction slot in new[] { __instance.Mantra, __instance.Weapon, __instance.Cloth, __instance.Jewelry })
            {
                if (slot != null)
                {
                    names.Add(TextUtil.TextOf(_PropsName(slot)));
                }
            }
            foreach (WGSkillBtn button in __instance.Skill_Buttons ?? new WGSkillBtn[0])
            {
                names.Add(button == null ? null : _SkillName(button));
            }
            names.Add(__instance.Special_Skill_Button == null ? null : _SkillName(__instance.Special_Skill_Button));

            Text[] texts = names.ToArray();
            LayoutSettler.PlaceUntilSettled(__instance, () =>
            {
                foreach (Text text in texts)
                {
                    LetterCentering.Center(text);
                }
            });
        }
    }
}
