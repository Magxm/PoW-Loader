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
     * The item Info box (and Effect box) on the character screen:
     * Gear tab: the Info box reaches down to the bottom of the Effect box next to it, its text is in the middle of the box,
     * the texts shrink (down to 14) if they still do not fit.
     * Items tab (Gift, Books, Quest): nothing is below the Info box, every item gets the same taller box (see InfoBox.Grow).
     * Medicine tab: the Effect part moves down and gives up some height, the Info box takes that room (see InfoBox.Split).
     * WGPropsIntroduction is also used by popups (gear selection, gifts, battle items), the shop, forge, elixirs and battle status,
     * there only the Info text is justified.
     */
    [HarmonyPatch(typeof(WGPropsIntroduction), "UpdateWidget")]
    public class WGPropsIntroduction_UpdateWidget_Hook
    {
        private const int MinSize = 14;
        //The "Info" and "Effect" titles are 25 in the prefab
        private const int MedicineTitleSize = 20;
        //What the Effect box gives up for Info on the Medicine tab: it keeps room for three lines of size 20
        private const float MedicineEffectShrink = 22f;
        //Four more lines of size 20 (23 each) than the two the box was made for, plus the gap kept below the last line
        private const float ItemsExtraHeight = 100f;

        public static void Postfix(WGPropsIntroduction __instance, WGText ___description, WGText ___effectDescription, WGText ___conditionDescription)
        {
            Text info = TextUtil.TextOf(___description);
            Text effect = TextUtil.TextOf(___effectDescription);
            Text condition = TextUtil.TextOf(___conditionDescription);

            //"Suitable for:" got a space on both sides of the colon, on the Gear tab, in the gear selection and in the combat popup
            bool gearPanel = IsGearPanel(__instance);
            bool gearPopup = IsPanelOf<UIInventoryWindow>(__instance);
            bool battlePopup = IsPanelOf<UIBattleInventoryWindow>(__instance);
            if (gearPanel || gearPopup || battlePopup)
            {
                SpaceSuitableFor(condition);
            }

            //The character screen tabs, the gear selection and the combat item popup each get their own layout below.
            //The other places using this widget (gifts, shop, forge, elixirs...) are left as they are.
            if (gearPanel)
            {
                //The Info box always reaches down to the bottom of the Effect box next to it
                InfoBox.SideMargins(info);
                InfoBox.Grow(info, float.MaxValue, MinSize);
                //That box is tall, a short Info sat alone at its top while the Effect next to it is in the middle of its box.
                //The Info is in the middle of its box too, a long one still fills it.
                if (info != null)
                {
                    info.alignment = (TextAnchor)((int)info.alignment % 3 + 3);
                }
                TextUtil.ShrinkToHeight(effect, MinSize);
            }
            else if (IsPanelOf<UIInventory>(__instance) && effect == null)
            {
                //Items tab: every item gets the same box, with room for six lines, only longer texts make it bigger
                InfoBox.SideMargins(info);
                InfoBox.Grow(info, ItemsExtraHeight, MinSize);
            }
            else if (IsPanelOf<UIMedicine>(__instance) && effect != null)
            {
                //Medicine tab: the "Info" and "Effect" titles are a little smaller, and the Effect part below moves down
                //(and loses its empty space) to make room for Info
                SetTitleSize(info, MedicineTitleSize);
                SetTitleSize(effect, MedicineTitleSize);
                InfoBox.Split(info, effect, MedicineEffectShrink, MinSize);
            }
            else if (gearPopup)
            {
                //Gear selection popup: a long Info grows its band and pushes the parts below down
                InfoBox.GearPopup(info, condition, effect, MinSize);
                PopupTitles.SetSize(TextUtil.OwningForm(__instance));
            }
            else if (battlePopup)
            {
                //Item and gear popup in combat: Info is left aligned so it can be justified, Criteria and Effect stay centered,
                //and the Criteria and Effect parts move down to make room for a long Info (see BattlePopup)
                if (info != null)
                {
                    info.alignment = (TextAnchor)((int)info.alignment / 3 * 3);
                }
                BattlePopup.Layout(__instance, info, condition, effect, MinSize);
            }
            else if (TextUtil.OwningForm(__instance) is UIForm shop && (shop is UIPawnshop || shop is UIAlchemy))
            {
                //Refine Medicine: the "Effect" heading sat right under the Info text, it moves down to the middle between
                //the Info text and the effect
                if (shop is UIAlchemy)
                {
                    MoveTitleDown(effect, AlchemyEffectTitleDown);
                }

                //Pawn shop and Refine Medicine: the effect ("Restore 500 Qi") started at the left edge of the middle panel,
                //under the centered "Effect" heading. It is centered under that heading now.
                CenterUnderTitle(effect);
            }

            //The item Info is justified everywhere
            TextUtil.Justify(info);
        }

        private static readonly AccessTools.FieldRef<UIEquip, WGPropsIntroduction> _Weapon = AccessTools.FieldRefAccess<UIEquip, WGPropsIntroduction>("weapon");
        private static readonly AccessTools.FieldRef<UIEquip, WGPropsIntroduction> _Armor = AccessTools.FieldRefAccess<UIEquip, WGPropsIntroduction>("armor");
        private static readonly AccessTools.FieldRef<UIEquip, WGPropsIntroduction> _Accessories = AccessTools.FieldRefAccess<UIEquip, WGPropsIntroduction>("accessories");
        private static readonly AccessTools.FieldRef<UIFormInventory, WGPropsIntroduction> _PropsIntroduction = AccessTools.FieldRefAccess<UIFormInventory, WGPropsIntroduction>("propsIntroduction");

        //One of the weapon, armor and accessories panels of the Gear tab
        private static bool IsGearPanel(WGPropsIntroduction widget)
        {
            UIEquip equip = TextUtil.OwningForm(widget) as UIEquip;
            return equip != null && (_Weapon(equip) == widget || _Armor(equip) == widget || _Accessories(equip) == widget);
        }

        //The item panel of that inventory screen itself (Items tab: UIInventory, Medicine tab: UIMedicine, gear selection: UIInventoryWindow)
        private static bool IsPanelOf<T>(WGPropsIntroduction widget) where T : UIFormInventory
        {
            T form = TextUtil.OwningForm(widget) as T;
            return form != null && _PropsIntroduction(form) == widget;
        }

        //How far the "Effect" heading of Refine Medicine moves down (measured at 1920x1080)
        private const float AlchemyEffectTitleDown = 20f;

        //Where each moved heading sits in the prefab, so we always move it from there
        private static readonly Dictionary<RectTransform, Vector2> _TitleOrigin = new Dictionary<RectTransform, Vector2>();

        //Moves the heading of a text down (the text itself stays)
        private static void MoveTitleDown(Text text, float down)
        {
            RectTransform title = Heading(text)?.rectTransform;
            if (title == null)
            {
                return;
            }
            if (!_TitleOrigin.TryGetValue(title, out Vector2 origin))
            {
                origin = title.anchoredPosition;
                TextUtil.Prune(_TitleOrigin);
                _TitleOrigin[title] = origin;
            }
            title.anchoredPosition = origin - new Vector2(0f, down);
        }

        //Where each centered effect text sits in the prefab, so we always move it from there
        private static readonly Dictionary<RectTransform, Vector2> _EffectOrigin = new Dictionary<RectTransform, Vector2>();

        //String ids of the "Effect" heading
        private static readonly string[] _EffectTitleIds = { "General_Effect", "SecondaryInterface1406" };

        //The heading found for each text, looked up once
        private static readonly Dictionary<Text, Text> _Heading = new Dictionary<Text, Text>();

        //The "Effect" heading of an effect text: the label of its screen that shows "Effect" (by its string id or its text)
        //whose middle is closest above the middle of the effect text (on the pawn shop and Refine Medicine it is a sibling
        //named Text, the game gives it no fixed name)
        private static Text Heading(Text text)
        {
            if (text == null)
            {
                return null;
            }
            //Kept once found. Not found yet (the heading may not have its English text yet) or destroyed with its screen
            //(it then compares equal to null): looked up again.
            if (_Heading.TryGetValue(text, out Text heading) && heading != null)
            {
                return heading;
            }

            heading = null;
            UIForm form = TextUtil.OwningForm(text);
            if (form != null)
            {
                var words = new HashSet<string>();
                foreach (string id in _EffectTitleIds)
                {
                    string word = Heluo.Game.Data?.Get<StringTable>(id)?.Text;
                    if (!string.IsNullOrEmpty(word))
                    {
                        words.Add(word.Trim());
                    }
                }

                //Centers are compared: the text box can be much taller than its text, its top may be above the heading
                float center = text.rectTransform.TransformPoint(text.rectTransform.rect.center).y;
                float best = float.MaxValue;
                foreach (Text label in form.GetComponentsInChildren<Text>(true))
                {
                    if (label == text)
                    {
                        continue;
                    }
                    WGStringTable table = label.GetComponent<WGStringTable>();
                    bool isEffect = (table != null && System.Array.IndexOf(_EffectTitleIds, TextUtil.StringId(table)) >= 0)
                        || (label.text != null && words.Contains(label.text.Trim()));
                    float above = label.rectTransform.TransformPoint(label.rectTransform.rect.center).y - center;
                    if (isEffect && above > 0f && above < best)
                    {
                        best = above;
                        heading = label;
                    }
                }
            }

            TextUtil.Prune(_Heading);
            _Heading[text] = heading;
            return heading;
        }

        //Centers a text and lines it up under its heading (just centered if there is none)
        private static void CenterUnderTitle(Text text)
        {
            if (text == null)
            {
                return;
            }

            RectTransform rect = text.rectTransform;
            if (!_EffectOrigin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_EffectOrigin);
                _EffectOrigin[rect] = origin;
            }
            rect.anchoredPosition = origin;
            text.alignment = (TextAnchor)((int)text.alignment / 3 * 3 + 1);

            Text title = Heading(text);
            if (title == null || string.IsNullOrEmpty(title.text))
            {
                return;
            }
            TextUtil.VisibleX(title, out float titleLeft, out float titleRight);
            float textCenter = rect.TransformPoint(rect.rect.center).x;
            rect.position += new Vector3((titleLeft + titleRight) / 2f - textCenter, 0f, 0f);
        }

        //"Suitable for:" is SecondaryInterface0502, the game puts the character names right after it, separated by the
        //Chinese comma 、. The names become "Suitable for : Zhao Zilong, Xiao Qianling". Only that first line is changed,
        //the game may add another condition on the next line.
        private static void SpaceSuitableFor(Text condition)
        {
            string label = Heluo.Game.Data?.Get<StringTable>("SecondaryInterface0502")?.Text;
            if (condition == null || string.IsNullOrEmpty(label) || condition.text == null || !condition.text.StartsWith(label, System.StringComparison.Ordinal))
            {
                return;
            }
            string spaced = label.TrimEnd().TrimEnd(':', '：').TrimEnd() + " : ";
            string rest = condition.text.Substring(label.Length).TrimStart();
            int lineEnd = rest.IndexOf('\n');
            string names = lineEnd < 0 ? rest : rest.Substring(0, lineEnd);
            string after = lineEnd < 0 ? "" : rest.Substring(lineEnd);
            condition.text = spaced + names.Replace("、", ", ") + after;
        }

        //The title ("Info", "Effect") is the Title child of the box the text sits in
        private static void SetTitleSize(Text text, int size)
        {
            Transform title = text != null && text.transform.parent != null ? text.transform.parent.Find("Title") : null;
            Text titleText = title != null ? title.GetComponent<Text>() : null;
            if (titleText != null)
            {
                titleText.fontSize = size;
            }
        }
    }

    /*
     * The item Info box is a background image with the text stretched inside it, sized for two lines of Chinese.
     * The box keeps its top and grows down: by at least minGrow (so it does not change size from item to item),
     * and more when the text needs it, but never past the bottom of the panel it sits in.
     * A text that still does not fit shrinks (never below minSize). The text always starts at the top of the box.
     */
    public static class InfoBox
    {
        //Size and position each box has in the prefab, so we always change it from there
        private static readonly Dictionary<RectTransform, Vector2[]> _Original = new Dictionary<RectTransform, Vector2[]>();

        public static void Grow(Text text, float minGrow, int minSize)
        {
            RectTransform box = text != null ? text.transform.parent as RectTransform : null;
            RectTransform panel = box != null ? box.parent as RectTransform : null;
            if (panel == null || box.GetComponent<Image>() == null)
            {
                return;
            }

            Restore(box);
            if (string.IsNullOrEmpty(text.text))
            {
                return;
            }

            TopAlign(text);
            NormalSpaces(text);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            float missing = text.preferredHeight - text.rectTransform.rect.height;
            float wanted = Mathf.Max(missing, minGrow);
            if (wanted <= 0f)
            {
                return;
            }

            float room = Mathf.Max(0f, Bottom(box, panel) - panel.rect.yMin);
            float grow = Mathf.Min(wanted, room);
            MoveEdges(box, 0f, grow);

            if (missing > grow)
            {
                TextUtil.ShrinkToHeight(text, minSize);
            }
        }

        /*
         * Two boxes above each other (Info and Effect on the Medicine tab), laid out the same for every item:
         * the lower box moves down to the bottom of the panel and gives up belowShrink of its height, the upper box
         * grows down into all of that room. Both texts start at the top of their box and shrink only when they do not fit.
         */
        public static void Split(Text text, Text below, float belowShrink, int minSize)
        {
            RectTransform box = text != null ? text.transform.parent as RectTransform : null;
            RectTransform panel = box != null ? box.parent as RectTransform : null;
            RectTransform belowBox = below != null ? below.transform.parent as RectTransform : null;
            if (panel == null || belowBox == null || belowBox.parent != panel)
            {
                return;
            }

            Restore(box);
            Restore(belowBox);

            float drop = Mathf.Max(0f, Bottom(belowBox, panel) - panel.rect.yMin);
            float grow = drop + belowShrink;
            MoveEdges(box, 0f, grow);
            MoveEdges(belowBox, grow, drop);

            foreach (Text t in new[] { text, below })
            {
                TopAlign(t);
                NormalSpaces(t);
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                if (t.preferredHeight > t.rectTransform.rect.height)
                {
                    TextUtil.ShrinkToHeight(t, minSize);
                }
            }
        }

        /*
         * The game turns the spaces into non-breaking spaces (StringTool.Replace). Measured like that, the text breaks in the
         * middle of words and looks a line shorter than it is once the justifying turns the spaces back, so the last line
         * ended up below the box. The text is measured with normal spaces instead.
         */
        private static void NormalSpaces(Text text)
        {
            if (text != null && text.text != null && text.text.IndexOf('\u00A0') >= 0)
            {
                text.text = text.text.Replace('\u00A0', ' ');
            }
        }

        //Space between the box edges and the text, as in the Effect boxes and on the Medicine tab
        private const float LeftMargin = 25f;
        private const float RightMargin = 20f;

        //The Info text on the Gear and Items tabs sat 5 further from the left edge than every other box text
        public static void SideMargins(Text text)
        {
            if (text == null)
            {
                return;
            }
            RectTransform rect = text.rectTransform;
            rect.offsetMin = new Vector2(LeftMargin, rect.offsetMin.y);
            rect.offsetMax = new Vector2(-RightMargin, rect.offsetMax.y);
        }

        //Extra gap between the box edges and the text, at the top and the same at the bottom. The prefab leaves 9, which looked cramped.
        private const float Padding = 8f;

        //Top and bottom edge each text area has in the prefab
        private static readonly Dictionary<RectTransform, Vector2> _OriginalEdges = new Dictionary<RectTransform, Vector2>();

        //The text starts at the top of its box, with the same small gap above the first line and below the last one
        private static void TopAlign(Text text)
        {
            text.alignment = (TextAnchor)((int)text.alignment % 3);
            RectTransform rect = text.rectTransform;
            if (!_OriginalEdges.TryGetValue(rect, out Vector2 edges))
            {
                edges = new Vector2(rect.offsetMax.y, rect.offsetMin.y);
                TextUtil.Prune(_OriginalEdges);
                _OriginalEdges[rect] = edges;
            }
            rect.offsetMax = new Vector2(rect.offsetMax.x, edges.x - Padding);
            rect.offsetMin = new Vector2(rect.offsetMin.x, edges.y + Padding);
        }

        /*
         * The gear selection popup: the headings and the light bands behind the texts are part of the popup's art and
         * cannot move. The Info text area (75 high, 3 lines) sits inside its band, an Info text with more lines ran over
         * the "Criteria" heading. Such a text may now use the band down to just above that heading, and shrinks only
         * as much as it needs to fit. Texts of up to 3 lines are not changed. Only done when the popup has exactly the
         * Description, ConditionDescription and EffectDescription parts.
         */
        //How much further down the Info band goes than the text area, before the "Criteria" heading starts
        private const float PopupBandBelowText = 5f;

        public static void GearPopup(Text info, Text condition, Text effect, int minSize)
        {
            RectTransform infoHeader = info != null ? info.transform.parent as RectTransform : null;
            RectTransform conditionHeader = condition != null ? condition.transform.parent as RectTransform : null;
            RectTransform effectHeader = effect != null ? effect.transform.parent as RectTransform : null;
            if (infoHeader == null || conditionHeader == null || effectHeader == null
                || infoHeader.name != "Description" || conditionHeader.name != "ConditionDescription" || effectHeader.name != "EffectDescription"
                || infoHeader.parent != conditionHeader.parent || infoHeader.parent != effectHeader.parent)
            {
                return;
            }

            Restore(info.rectTransform);
            if (string.IsNullOrEmpty(info.text))
            {
                return;
            }

            NormalSpaces(info);
            info.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (info.preferredHeight <= info.rectTransform.rect.height)
            {
                return;
            }

            MoveEdges(info.rectTransform, 0f, PopupBandBelowText);
            TextUtil.ShrinkToHeight(info, minSize);
        }

        private static void Restore(RectTransform box)
        {
            if (box == null)
            {
                return;
            }
            if (!_Original.TryGetValue(box, out Vector2[] original))
            {
                original = new[] { box.sizeDelta, box.anchoredPosition };
                TextUtil.Prune(_Original);
                _Original[box] = original;
            }
            box.sizeDelta = original[0];
            box.anchoredPosition = original[1];
        }

        //Bottom edge of a box, in the panel's space
        private static float Bottom(RectTransform box, RectTransform panel)
        {
            Vector3[] corners = new Vector3[4];
            box.GetLocalCorners(corners);
            return panel.InverseTransformPoint(box.TransformPoint(corners[0])).y;
        }

        //Moves the top edge of a box down by topDown and its bottom edge down by bottomDown, whatever its pivot
        private static void MoveEdges(RectTransform box, float topDown, float bottomDown)
        {
            box.sizeDelta += new Vector2(0f, bottomDown - topDown);
            box.anchoredPosition += new Vector2(0f, -bottomDown + box.pivot.y * (bottomDown - topDown));
        }
    }

    /*
     * The "Info", "Criteria" and "Effect" titles of the gear selection popup and of the item and gear popup in combat:
     * "Criteria" (24-25 in the prefab) ran into the diamonds at both ends of its banner. All three get the same smaller size.
     * These popups have two copies of the panel (StaticCanvas/PropsBG draws the visible titles, DynamicCanvas/PropsIntroduction
     * has hidden ones), both are changed. Done once per popup, nothing sets the size back.
     */
    internal static class PopupTitles
    {
        private const int Size = 19;

        //String ids of the "Info", "Criteria" and "Effect" titles
        private static readonly HashSet<string> _Ids = new HashSet<string>
        {
            "General_Introduction", "General_Condition", "General_PassCondition", "General_Effect"
        };

        private static readonly string[] _Paths =
        {
            "StaticCanvas/PropsBG/Description/Title", "StaticCanvas/PropsBG/ConditionDescription/Title", "StaticCanvas/PropsBG/EffectDescription/Title",
            "DynamicCanvas/PropsIntroduction/Description/Title", "DynamicCanvas/PropsIntroduction/ConditionDescription/Title", "DynamicCanvas/PropsIntroduction/EffectDescription/Title",
        };

        private static readonly HashSet<UIForm> _Done = new HashSet<UIForm>();

        public static void SetSize(UIForm popup)
        {
            TextUtil.Prune(_Done);
            if (popup == null || !_Done.Add(popup))
            {
                return;
            }

            foreach (WGStringTable label in popup.GetComponentsInChildren<WGStringTable>(true))
            {
                Text text = label.GetComponent<Text>();
                if (text != null && _Ids.Contains(TextUtil.StringId(label)))
                {
                    text.fontSize = Size;
                }
            }
            foreach (string path in _Paths)
            {
                Text title = popup.transform.Find(path)?.GetComponent<Text>();
                if (title != null)
                {
                    title.fontSize = Size;
                }
            }
        }
    }
}
