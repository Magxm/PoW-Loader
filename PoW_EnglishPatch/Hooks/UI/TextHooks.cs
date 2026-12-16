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
    [HarmonyPatch]
    public class WGText_setText_Hook
    {
        public static MethodBase TargetMethod()
        {
            return typeof(WGText).GetProperty("Text").GetSetMethod();
        }

        public static void Postfix(ref WGText __instance, ref Text ___text)
        {
            bool dialogue = TextUtil.DialogueTexts.Contains(__instance);
            ___text.font = dialogue ? TextUtil.DialogueFont : TextUtil.UIFont;
            ___text.fontSize = dialogue && EnglishPatch.DialogueFontSize > 0 ? EnglishPatch.DialogueFontSize : 20;
            TextUtil.FitWrapping(___text);
            //The dialogue lines are justified, both margins straight
            if (dialogue)
            {
                TextUtil.Justify(___text);
            }
        }
    }

    /*
     * The dialogue text of the talk box can have its own font and size (DialogueFont and DialogueFontSize in the config file).
     * The message is registered the first time it is shown, from then on WGText_setText_Hook gives it that font. The first
     * line was already set before it was registered, so it is styled here once more.
     */
    [HarmonyPatch(typeof(WGMessage), "UpdateWidget")]
    public class WGMessage_UpdateWidget_Hook
    {
        private static void Widen(RectTransform rect)
        {
            if (_Widened.TryGetValue(rect, out Vector2 size) && rect.sizeDelta == size)
            {
                return;
            }
            TextUtil.Prune(_Widened);
            /*
             * Left edge WiderLeft further left, right edge NarrowerRight further left. The game sets the area's position
             * itself, so moving it did not last: the area is made wider and its pivot (the point the position is for)
             * moved, so at the position the game gives, the edges land where wanted.
             */
            float wider = WiderLeft - NarrowerRight;
            float width = rect.rect.width;
            if (width + wider <= 0f)
            {
                return;
            }
            float pivot = (rect.pivot.x * width + WiderLeft) / (width + wider);
            rect.sizeDelta += new Vector2(wider, 0f);
            rect.pivot = new Vector2(pivot, rect.pivot.y);
            _Widened[rect] = rect.sizeDelta;
        }

        /*
         * The text started far right of the left end of the talk box, with a wide empty strip before it. The text area's
         * left edge moves WiderLeft to the left, so the lines start further left, and its right edge NarrowerRight.
         * Done relative to the area as it is, once: an area remembered while the box was still being set up made the
         * text area huge (lines no longer wrapped and ran off the screen). The size set here is kept, so a message that
         * finds that size again is not widened twice, and nothing adds up.
         */
        //From the game's text area (left edge about 613, right edge about 1311 at 1920x1080): left to the portrait,
        //right to just before the mountains drawn at the end of the box (a negative value moves the right edge right)
        private const float WiderLeft = 38f;
        private const float NarrowerRight = -26f;

        private static readonly Dictionary<RectTransform, Vector2> _Widened = new Dictionary<RectTransform, Vector2>();

        public static void Postfix(WGText ___message)
        {
            Text message = TextUtil.TextOf(___message);
            if (message != null)
            {
                Widen(message.rectTransform);
            }

            TextUtil.Prune(TextUtil.DialogueTexts);
            if (___message == null || !TextUtil.DialogueTexts.Add(___message))
            {
                return;
            }

            Text text = TextUtil.TextOf(___message);
            if (text != null)
            {
                text.font = TextUtil.DialogueFont;
                text.fontSize = EnglishPatch.DialogueFontSize > 0 ? EnglishPatch.DialogueFontSize : 20;
                TextUtil.FitWrapping(text);
                TextUtil.Justify(text);
            }
        }
    }

    [HarmonyPatch(typeof(WGStringTable), "UpdateString")]
    public class WGStringTable_UpdateString_Hook
    {
        //Labels whose English text is wider than the box behind them, shrunk to the width of their box.
        //With each label id the room to keep free at both ends together, for labels on rounded backgrounds.
        private static readonly Dictionary<string, float> _FitWidth = new Dictionary<string, float>
        {
            //Relationship screen: Friendship bar label, Send Gifts and Outings buttons
            { "General_Favorability", 0f }, { "SecondaryInterface0808", 0f }, { "SecondaryInterface0803", 0f }, { "SecondaryInterface0804", 0f },
            //Relationship screen: the small "Ability" tag in front of every level
            { "SecondaryInterface0809", 10f },
            //Refine Medicine: "Amount to Refine", kept on one line
            { "Refining_Count", 0f },
        };
        private const int MinTitleSize = 14;

        //Labels on a plate of their own, their letters are put in the middle of it (see PlateCenter)
        private static readonly HashSet<string> _OnPlate = new HashSet<string>
        {
            //Relationship screen: Friendship, Send Gifts, Outings and the "Ability" tags
            "General_Favorability", "SecondaryInterface0808", "SecondaryInterface0803", "SecondaryInterface0804", "SecondaryInterface0809",
        };

        //Labels of _FitWidth whose translation has a size tag ("<size=26>Amount to Refine</size>"), it is removed so they can shrink
        private static readonly HashSet<string> _DropSizeTags = new HashSet<string>
        {
            "Refining_Count",
        };
        private static readonly System.Text.RegularExpressions.Regex _SizeTags = new System.Text.RegularExpressions.Regex(@"</?size(=\d+)?>");

        //Labels a little smaller than the size the game gives them, and by how much
        private static readonly Dictionary<string, int> _Smaller = new Dictionary<string, int>
        {
            //"Select Gear" on the Gear tab
            { "Equip_Select", 2 },
        };

        //"Medicine" in the tab bar of the character screen (Status, Skills, Gear, Medicine, Items) ran into the slanted edge
        //of the Items tab. It is a little smaller and moves a little closer to its icon (measured at 1920x1080).
        private const string MedicineId = "General_Medicine";
        private const int MedicineSmaller = 2;
        private const float MedicineShift = -4f;

        private static readonly Dictionary<RectTransform, Vector2> _MedicineOrigin = new Dictionary<RectTransform, Vector2>();

        private static void FitMedicineTab(Text text, string id)
        {
            if (id != MedicineId || !(TextUtil.OwningForm(text) is UIFormTab))
            {
                return;
            }

            if (!_OriginalSize.TryGetValue(text, out int originalSize))
            {
                originalSize = text.fontSize;
                TextUtil.Prune(_OriginalSize);
                _OriginalSize[text] = originalSize;
            }
            text.fontSize = originalSize - MedicineSmaller;

            RectTransform rect = text.rectTransform;
            if (!_MedicineOrigin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_MedicineOrigin);
                _MedicineOrigin[rect] = origin;
            }
            rect.anchoredPosition = origin + new Vector2(MedicineShift, 0f);
        }

        /*
         * "Martial Arts", "Internal Arts" and "Special Skill" (tab headings) are two short lines, the gap between them was
         * as wide as for a much bigger text. Their lines are drawn closer.
         */
        private const float TwoLineSpacing = 0.75f;
        private static readonly System.Text.RegularExpressions.Regex _Tags = new System.Text.RegularExpressions.Regex("<[^>]*>");
        private static readonly System.Text.RegularExpressions.Regex _Spaces = new System.Text.RegularExpressions.Regex(@"\s+");

        private static void TightTwoLines(Text text)
        {
            //Every label of the game comes through here: only the two headings go on to the regular expressions
            string raw = text.text;
            if (raw == null || (raw.IndexOf("Internal", System.StringComparison.OrdinalIgnoreCase) < 0 && raw.IndexOf("Special", System.StringComparison.OrdinalIgnoreCase) < 0
                && raw.IndexOf("Martial", System.StringComparison.OrdinalIgnoreCase) < 0))
            {
                return;
            }
            string plain = _Spaces.Replace(_Tags.Replace(raw, " "), " ").Trim();
            if (plain.Equals("Internal Arts", System.StringComparison.OrdinalIgnoreCase) || plain.Equals("Special Skill", System.StringComparison.OrdinalIgnoreCase)
                || plain.Equals("Martial Arts", System.StringComparison.OrdinalIgnoreCase))
            {
                text.lineSpacing = TwoLineSpacing;
            }
        }

        //Size the game gave each of those labels, they may be updated more than once
        private static readonly Dictionary<Text, int> _OriginalSize = new Dictionary<Text, int>();

        public static void Postfix(WGStringTable __instance, string ___id)
        {
            Text text = __instance.GetComponent<Text>();
            text.font = TextUtil.UIFont;
            TextUtil.FitWrapping(text);

            if (_FitWidth.TryGetValue(___id, out float margin))
            {
                //A size tag from the translation would keep the text at that size whatever font size we try
                if (_DropSizeTags.Contains(___id))
                {
                    text.text = _SizeTags.Replace(text.text, "");
                }
                TextUtil.ShrinkToWidth(text, MinTitleSize, margin);
            }
            if (_OnPlate.Contains(___id))
            {
                PlateCenter.CenterOnPlate(text);
            }

            WgBattleRound_UpdateRound_Hook.LabelChanged(text);
            TightTwoLines(text);
            SaveLoadTab.Fit(text, ___id);
            PawnshopTabs.Fit(text);
            FitMedicineTab(text, ___id);

            if (_Smaller.TryGetValue(___id, out int smaller))
            {
                if (!_OriginalSize.TryGetValue(text, out int originalSize))
                {
                    originalSize = text.fontSize;
                    TextUtil.Prune(_OriginalSize);
                    _OriginalSize[text] = originalSize;
                }
                text.fontSize = originalSize - smaller;
            }
        }
    }

    /*
     * WGPaoMaDengText is a marquee: text taller (or wider) than its box scrolls through after 2 seconds.
     * For the skill effect and the course description we shrink the font until the text fits the box, so it can be read at once.
     * Text that does not even fit at the minimum size still scrolls like before. Other marquees (like the inner art effect) stay as they are.
     */
    [HarmonyPatch(typeof(WGPaoMaDengText), "AddMessage")]
    public class WGPaoMaDengText_AddMessage_Hook
    {
        private const int MinFontSize = 16;

        //Marquees that shrink to fit, registered by the widgets owning them (see below)
        public static readonly HashSet<WGPaoMaDengText> FitToBox = new HashSet<WGPaoMaDengText>();

        //Marquees whose text is also justified
        public static readonly HashSet<WGPaoMaDengText> Justify = new HashSet<WGPaoMaDengText>();

        //Registers a marquee that shrinks to fit its box and is justified
        public static void RegisterFitAndJustify(WGPaoMaDengText marquee)
        {
            TextUtil.Prune(FitToBox);
            TextUtil.Prune(Justify);
            FitToBox.Add(marquee);
            Justify.Add(marquee);
        }

        //Font size the prefab gave each marquee text, before we started shrinking it
        private static readonly Dictionary<Text, int> _OriginalFontSize = new Dictionary<Text, int>();

        public static void Prefix(WGPaoMaDengText __instance, ref string msg, Text ___pmdText, Image ___mask)
        {
            //The original measures the text right after setting it, so the English font has to be set before that
            ___pmdText.font = TextUtil.UIFont;

            if (msg == null || !FitToBox.Contains(__instance) || __instance.direction != WGPaoMaDengText.Direction.Vertical || ___mask == null)
            {
                return;
            }

            //StringTool.Replace turned the spaces into non-breaking spaces, which made English break in the middle of words
            msg = msg.Replace('\u00A0', ' ');

            if (!_OriginalFontSize.TryGetValue(___pmdText, out int originalSize))
            {
                originalSize = ___pmdText.fontSize;
                TextUtil.Prune(_OriginalFontSize);
                _OriginalFontSize[___pmdText] = originalSize;
            }

            //A justified text was set to not wrap, measuring has to wrap again
            ___pmdText.horizontalOverflow = HorizontalWrapMode.Wrap;
            float maxHeight = ___mask.rectTransform.rect.height;
            int size = originalSize;
            string fitted = msg;
            ___pmdText.fontSize = size;
            ___pmdText.text = fitted;
            while (___pmdText.preferredHeight > maxHeight && size > MinFontSize)
            {
                size--;
                fitted = TextUtil.ScaleSizeTags(msg, (float)size / originalSize);
                ___pmdText.fontSize = size;
                ___pmdText.text = fitted;
            }
            msg = fitted;

            if (Justify.Contains(__instance))
            {
                string justified = TextUtil.Justified(___pmdText, msg);
                if (justified != msg)
                {
                    ___pmdText.supportRichText = true;
                    ___pmdText.horizontalOverflow = HorizontalWrapMode.Overflow;
                    msg = justified;
                }
            }
        }
    }

    /*
     * The tabs of the pawn shop (Weapon, Armor, Accessories, Medicine, Gift): the names were centered on the tab, so they ran
     * over their icon and into the slanted edge of the next tab. Each tab button (184 wide) holds an Icon (43 x 43) with the
     * name inside it (TabBtn_Weapon/Icon/Text). The icons get smaller (their left edge stays), and each name is centered in
     * the room between its icon and the slanted edge, shrinking only if it does not fit. Done when a name gets its English
     * text (WGStringTable.UpdateString), the shop is not laid out with English names before that.
     */
    internal static class PawnshopTabs
    {
        private const float IconScale = 0.8f;
        private const int MinSize = 12;
        //Gap between the icon and the name, in pixels at 1920x1080
        private const float Gap = 4f;

        //Name -> where its room ends, from the left edge of its tab button, before the slanted edge (pixels at 1920x1080,
        //measured on the pawn shop at the bottom of the letters, where the edge is furthest left; Weapon a little less)
        private static readonly Dictionary<string, float> _RoomRight = new Dictionary<string, float>
        {
            { "Weapon", 154f }, { "Armor", 149f }, { "Accessories", 156f }, { "Medicine", 153f }, { "Gift", 149f },
        };

        //Name -> (font sizes added after fitting, pixels moved to the left). The bag and bottle icons are drawn narrower than
        //their box, so these two names can come a little closer to them and be a little bigger.
        private static readonly Dictionary<string, Vector2> _Adjust = new Dictionary<string, Vector2>
        {
            { "Accessories", new Vector2(2f, 4f) }, { "Medicine", new Vector2(2f, 4f) },
        };

        //Size, position and alignment each name has in the prefab
        private static readonly Dictionary<Text, int> _OriginalSize = new Dictionary<Text, int>();
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();
        private static readonly Dictionary<Text, TextAnchor> _Alignment = new Dictionary<Text, TextAnchor>();

        public static void Fit(Text text)
        {
            if (text == null || text.text == null || !_RoomRight.TryGetValue(text.text.Trim(), out float roomRight) || !(TextUtil.OwningForm(text) is UIPawnshop))
            {
                return;
            }
            RectTransform button = text.GetComponentInParent<WGTabBtn>()?.transform as RectTransform;
            Image icon = text.transform.parent != null ? text.transform.parent.GetComponent<Image>() : null;
            if (button == null || icon == null || icon.transform == button)
            {
                return;
            }

            //The icon first: the name sits inside it and moves with it
            IconSizer.Shrink(icon.rectTransform, IconScale);

            RectTransform rect = text.rectTransform;
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_Origin);
                _Origin[rect] = origin;
                TextUtil.Prune(_OriginalSize);
                _OriginalSize[text] = text.fontSize;
                TextUtil.Prune(_Alignment);
                _Alignment[text] = text.alignment;
            }
            rect.anchoredPosition = origin;
            text.fontSize = _OriginalSize[text];
            text.alignment = (TextAnchor)((int)_Alignment[text] / 3 * 3 + 1);
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            float pixel = button.lossyScale.x;
            Vector3[] corners = new Vector3[4];
            button.GetWorldCorners(corners);
            float right = corners[0].x + roomRight * pixel;
            icon.rectTransform.GetWorldCorners(corners);
            float left = corners[2].x + Gap * pixel;
            if (right <= left)
            {
                return;
            }

            float room = (right - left) / rect.lossyScale.x;
            while (text.fontSize > MinSize && TextUtil.LinesWidth(text, text.text) > room)
            {
                text.fontSize--;
            }
            float move = 0f;
            if (_Adjust.TryGetValue(text.text.Trim(), out Vector2 adjust))
            {
                int fitted = text.fontSize;
                text.fontSize = Mathf.Min(_OriginalSize[text], text.fontSize + (int)adjust.x);
                move = adjust.y * pixel;
                //Bigger and closer to the icon, but not past the slanted edge (a wider font): the fitted name stays then
                float halfWidth = TextUtil.LinesWidth(text, text.text) * rect.lossyScale.x / 2f;
                if ((left + right) / 2f - move + halfWidth > right)
                {
                    text.fontSize = fitted;
                    move = 0f;
                }
            }
            float center = rect.TransformPoint(rect.rect.center).x;
            rect.position += new Vector3((left + right) / 2f - move - center, 0f, 0f);
        }
    }

    /*
     * The tabs of the save/load screen (Local storage, Cloud Save, Auto Save, Combat Autosave): the names are centered on the
     * tab, so they ran over the icon on the left and into the slanted edge of the next tab. Each name moves right, next to its
     * icon, and is fitted to the room between the icon and the slanted edge: it goes on two lines if one is too wide, and only
     * shrinks if two lines are still too wide. Room and move are measured at 1920x1080, the first tab is shaped differently.
     */
    internal static class SaveLoadTab
    {
        private const int MinSize = 14;

        //Tab name id -> (move to the right, room between the icon and the slanted edge)
        private static readonly Dictionary<string, Vector2> _Tabs = new Dictionary<string, Vector2>
        {
            { "SecondaryInterface2117", new Vector2(3f, 115f) },  //Local storage
            { "SecondaryInterface2103", new Vector2(35f, 145f) }, //Cloud Save
            { "SecondaryInterface2104", new Vector2(35f, 145f) }, //Auto Save
            { "SecondaryInterface2118", new Vector2(35f, 145f) }, //Combat Autosave
        };

        //Size and position each name has in the prefab
        private static readonly Dictionary<Text, int> _OriginalSize = new Dictionary<Text, int>();
        private static readonly Dictionary<RectTransform, Vector2> _Origin = new Dictionary<RectTransform, Vector2>();

        public static void Fit(Text text, string id)
        {
            if (text == null || string.IsNullOrEmpty(text.text) || !_Tabs.TryGetValue(id, out Vector2 tab) || !(TextUtil.OwningForm(text) is UISaveLoad))
            {
                return;
            }

            RectTransform rect = text.rectTransform;
            if (!_Origin.TryGetValue(rect, out Vector2 origin))
            {
                origin = rect.anchoredPosition;
                TextUtil.Prune(_Origin);
                _Origin[rect] = origin;
            }
            rect.anchoredPosition = origin + new Vector2(tab.x, 0f);

            if (!_OriginalSize.TryGetValue(text, out int size))
            {
                size = text.fontSize;
                TextUtil.Prune(_OriginalSize);
                _OriginalSize[text] = size;
            }
            text.fontSize = size;
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.alignment = TextAnchor.MiddleCenter;

            string oneLine = text.text.Replace('\n', ' ').Replace('\u00A0', ' ').Trim();
            text.text = TextUtil.LinesWidth(text, oneLine) <= tab.y ? oneLine : TextUtil.TwoLines(text, oneLine);
            while (text.fontSize > MinSize && TextUtil.LinesWidth(text, text.text) > tab.y)
            {
                text.fontSize--;
            }

            UIForm form = TextUtil.OwningForm(text);
            LayoutSettler.PlaceUntilSettled(form, () => SameGap(form));
        }

        /*
         * The names are centered in their room, so a short name ended far from its icon ("Cloud Save", "Auto Save").
         * Each name is moved so the gap between its icon and its drawn letters is the gap "Local storage" has.
         */
        private const string LocalStorage = "SecondaryInterface2117";

        private static readonly AccessTools.FieldRef<WGStringTable, string> _Id = AccessTools.FieldRefAccess<WGStringTable, string>("id");

        private static void SameGap(UIForm form)
        {
            if (form == null || !form.isActiveAndEnabled)
            {
                return;
            }
            Text local = null;
            var others = new List<KeyValuePair<Text, float>>();
            foreach (WGStringTable label in form.GetComponentsInChildren<WGStringTable>())
            {
                string id = _Id(label);
                Text text = label.GetComponent<Text>();
                if (id == null || text == null || !_Tabs.TryGetValue(id, out Vector2 tab) || !_Origin.TryGetValue(text.rectTransform, out Vector2 origin))
                {
                    continue;
                }
                //From where Fit put it, so placing again does not add up
                text.rectTransform.anchoredPosition = origin + new Vector2(tab.x, 0f);
                if (id == LocalStorage)
                {
                    local = text;
                }
                else
                {
                    others.Add(new KeyValuePair<Text, float>(text, tab.y));
                }
            }

            float? gap = local != null ? GapToIcon(local) : null;
            if (gap == null)
            {
                return;
            }
            foreach (KeyValuePair<Text, float> other in others)
            {
                Text text = other.Key;
                float? own = GapToIcon(text);
                RectTransform rect = text.rectTransform;
                //A gap that cannot be right (no icon found, or one far away) leaves the name where Fit put it
                if (own == null || rect.parent == null || Mathf.Abs(own.Value - gap.Value) > text.fontSize * 4f
                    || !InkLayout.InkSpanX(text, out float inkLeft, out float inkRight))
                {
                    continue;
                }
                //The letters stay inside the room Fit gave them (centred where Fit put the name), the same gap only if it fits
                float middle = rect.TransformPoint(rect.rect.center).x;
                float half = other.Value * Mathf.Abs(rect.lossyScale.x) / 2f;
                float least = middle - half - inkLeft, most = middle + half - inkRight;
                if (least > most)
                {
                    continue;
                }
                float move = Mathf.Clamp(gap.Value - own.Value, least, most);
                rect.anchoredPosition += new Vector2(rect.parent.InverseTransformVector(new Vector3(move, 0f, 0f)).x, 0f);
            }
        }

        //World distance from the right edge of the tab's icon to the left of the name's drawn letters
        private static float? GapToIcon(Text text)
        {
            float? left = InkLayout.InkLeft(text);
            if (left == null)
            {
                return null;
            }
            float inkLeft = left.Value;

            Image icon = IconOf(text, inkLeft);
            if (icon == null)
            {
                return null;
            }
            Vector3[] corners = new Vector3[4];
            icon.rectTransform.GetWorldCorners(corners);
            return inkLeft - corners[2].x;
        }

        //The small image left of the name on the same height: among the name's neighbours and its parent's neighbours
        private static Image IconOf(Text text, float inkLeft)
        {
            Vector3[] own = new Vector3[4];
            text.rectTransform.GetWorldCorners(own);
            float middle = (own[0].y + own[1].y) / 2f;
            float size = Mathf.Abs(text.rectTransform.TransformVector(new Vector3(0f, text.fontSize, 0f)).y) * 4f;
            Vector3[] corners = new Vector3[4];
            Image best = null;
            float bestRight = float.MinValue;
            Transform parent = text.transform.parent;
            for (int level = 0; level < 2 && parent != null; level++, parent = parent.parent)
            {
                foreach (Image image in parent.GetComponentsInChildren<Image>())
                {
                    image.rectTransform.GetWorldCorners(corners);
                    float width = corners[2].x - corners[0].x, height = corners[1].y - corners[0].y;
                    float centerX = (corners[0].x + corners[2].x) / 2f;
                    if (width > size || height > size || corners[0].y > middle || corners[1].y < middle || centerX >= inkLeft)
                    {
                        continue;
                    }
                    if (corners[2].x > bestRight)
                    {
                        best = image;
                        bestRight = corners[2].x;
                    }
                }
                if (best != null)
                {
                    return best;
                }
            }
            return null;
        }
    }

    //The NPC speech bubble on the reading screen: wrap at spaces and shrink the quote until it fits the bubble
    [HarmonyPatch(typeof(WGNpcTalk), "UpdateWidget")]
    public class WGNpcTalk_UpdateWidget_Hook
    {
        public static void Postfix(WGText ___npcTalk)
        {
            Text text = TextUtil.TextOf(___npcTalk);
            if (text != null)
            {
                TextUtil.FitToBox(text, 12);
            }
        }
    }
}
