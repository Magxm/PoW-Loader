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
    internal static class TextUtil
    {
        private static Font _Font;

        //Font for the English texts, chosen in the config file (see EnglishPatch.FontName). Looked up once, it is the same object every time.
        //A font that is not installed on this PC falls back to the Arial built into Unity.
        public static Font UIFont
        {
            get
            {
                if (_Font == null)
                {
                    _Font = LoadFont(EnglishPatch.FontName);
                }
                return _Font;
            }
        }

        private static Font _CombatFont;
        private static bool _CombatFontLoaded;

        //Font for the combat texts in the game's own font, chosen in the config file (see EnglishPatch.CombatFontName).
        //null when the setting is empty, those texts then keep the game's font.
        public static Font CombatFont
        {
            get
            {
                return OptionalFont(ref _CombatFont, ref _CombatFontLoaded, EnglishPatch.CombatFontName);
            }
        }

        private static Font _MessageFont;
        private static bool _MessageFontLoaded;

        //Font for the messages popping up on screen in the game's own font, chosen in the config file (see EnglishPatch.MessageFontName).
        //null when the setting is empty, those texts then keep the game's font.
        public static Font MessageFont
        {
            get
            {
                return OptionalFont(ref _MessageFont, ref _MessageFontLoaded, EnglishPatch.MessageFontName);
            }
        }

        private static Font _DialogueFont;
        private static bool _DialogueFontLoaded;

        //Font for the dialogue text in the talk box, chosen in the config file (see EnglishPatch.DialogueFontName).
        //The English font when the setting is empty.
        public static Font DialogueFont
        {
            get
            {
                return OptionalFont(ref _DialogueFont, ref _DialogueFontLoaded, EnglishPatch.DialogueFontName) ?? UIFont;
            }
        }

        //Loads the font of an optional font setting once; null when the setting is empty
        private static Font OptionalFont(ref Font font, ref bool loaded, string fontName)
        {
            if (!loaded)
            {
                loaded = true;
                font = string.IsNullOrEmpty(fontName?.Trim()) ? null : LoadFont(fontName);
            }
            return font;
        }

        //Dialogue texts of the talk box, registered by WGMessage_UpdateWidget_Hook
        public static readonly HashSet<WGText> DialogueTexts = new HashSet<WGText>();

        //Name Unity gives the game's own font (Kaiu, the Windows font DFKai-SB)
        private const string GameFont = "Kaiu";

        //Texts under root that are still written in the game's own font get the given font, the other fonts are left alone
        public static void ReplaceGameFont(Component root, Font font)
        {
            if (root == null || font == null)
            {
                return;
            }

            foreach (Text text in root.GetComponentsInChildren<Text>(true))
            {
                if (text.font != null && text.font.name == GameFont)
                {
                    text.font = font;
                }
            }
        }

        //Texts of the screen being searched for badges, one list for every search (a screen is searched each time it is shown)
        private static readonly List<Text> _BadgeSearch = new List<Text>();

        //The 新 ("new") badges under root, a text over a red ring, get the English "New" from StringTable (General_New)
        public static void TranslateNewBadges(Component root)
        {
            string english = null;
            root.GetComponentsInChildren(true, _BadgeSearch);
            foreach (Text text in _BadgeSearch)
            {
                if (text.text == null || text.text.Trim() != "新")
                {
                    continue;
                }

                english = english ?? Heluo.Game.Data.Get<StringTable>("General_New")?.Text ?? "New";
                text.text = english;
                text.font = UIFont;
                //The box is sized for one Chinese character. Wrapping or truncating would hide the word, so it may overflow
                //and we shrink the font ourselves until the word is as wide as the box
                text.resizeTextForBestFit = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                float width = text.rectTransform.rect.width;
                if (width > 0 && text.preferredWidth > width)
                {
                    text.fontSize = Mathf.Max(8, Mathf.FloorToInt(text.fontSize * width / text.preferredWidth));
                }
            }
            _BadgeSearch.Clear();
        }

        private static Font LoadFont(string name)
        {
            Font arial = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (string.IsNullOrEmpty(name) || name.Trim().Equals("Arial", System.StringComparison.OrdinalIgnoreCase))
            {
                return arial;
            }

            name = name.Trim();
            string simplifiedName = Simplified(name);
            string[] installedFonts = Font.GetOSInstalledFontNames();

            //The exact name first, then the same name written with other spaces or capitals ("EdoSZ" for "Edo SZ")
            string match = null;
            foreach (string installed in installedFonts)
            {
                if (installed.Equals(name, System.StringComparison.OrdinalIgnoreCase))
                {
                    match = installed;
                    break;
                }
            }
            if (match == null)
            {
                foreach (string installed in installedFonts)
                {
                    if (Simplified(installed) == simplifiedName)
                    {
                        match = installed;
                        break;
                    }
                }
            }

            if (match != null)
            {
                //Arial behind it for any character the chosen font does not have
                Font font = Font.CreateDynamicFontFromOSFont(new[] { match, "Arial" }, 20);
                if (font != null)
                {
                    Debug.Log("[EnglishPatch] Using the font " + match);
                    return font;
                }
            }

            //Helping to find the right name: the installed fonts that share the start of the name
            string start = simplifiedName.Substring(0, Mathf.Min(3, simplifiedName.Length));
            var similar = new List<string>();
            foreach (string installed in installedFonts)
            {
                if (start.Length > 0 && Simplified(installed).Contains(start))
                {
                    similar.Add(installed);
                }
            }
            if (similar.Count > 0)
            {
                Debug.LogWarning("[EnglishPatch] Installed fonts with a similar name: " + string.Join(", ", similar.ToArray()));
            }
            Debug.LogWarning("[EnglishPatch] The font '" + name + "' is not installed on this PC (or only for one Windows user), using Arial instead");
            return arial;
        }

        //Lower case, without spaces, dashes and underscores
        private static string Simplified(string fontName)
        {
            return fontName.Replace(" ", "").Replace("-", "").Replace("_", "").ToLowerInvariant();
        }

        private static readonly AccessTools.FieldRef<WGText, Text> _WGTextText = AccessTools.FieldRefAccess<WGText, Text>("text");

        //The Text a WGText shows
        public static Text TextOf(WGText wgText)
        {
            return wgText == null ? null : _WGTextText(wgText);
        }

        /*
         * Drops what is kept for widgets that no longer exist (a battle screen is made again for every battle), checked
         * only once the dictionary has grown, so it costs nothing on most calls.
         */
        public static void Prune<T>(HashSet<T> kept) where T : UnityEngine.Object
        {
            if (kept.Count >= 64)
            {
                kept.RemoveWhere(item => item == null);
            }
        }

        public static void Prune<TKey, TValue>(Dictionary<TKey, TValue> kept) where TKey : UnityEngine.Object
        {
            if (kept.Count < 64)
            {
                return;
            }
            var gone = new List<TKey>();
            foreach (TKey key in kept.Keys)
            {
                if (key == null)
                {
                    gone.Add(key);
                }
            }
            foreach (TKey key in gone)
            {
                kept.Remove(key);
            }
        }

        /*
         * Settings to measure a text as it is drawn, but keeping every line: a text set to cut lines that do not fit gives
         * nothing for a line a little taller than its area (Arial 20 in an area 20 high), so it could not be measured.
         */
        public static TextGenerationSettings Measuring(Text text, Vector2 size)
        {
            TextGenerationSettings settings = text.GetGenerationSettings(size);
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            return settings;
        }

        private static readonly AccessTools.FieldRef<WGStringTable, string> _StringTableId = AccessTools.FieldRefAccess<WGStringTable, string>("id");

        //The StringTable id a label of the prefab shows (SecondaryInterface0107...)
        public static string StringId(WGStringTable label)
        {
            return label == null ? null : _StringTableId(label);
        }

        //Horizontal world position of the drawn text (not of its rect), using its one line width and alignment
        public static void VisibleX(Text text, out float left, out float right)
        {
            Rect rect = text.rectTransform.rect;
            float width = text.preferredWidth;
            float xMin;
            switch ((int)text.alignment % 3)
            {
                case 0: xMin = rect.xMin; break;
                case 1: xMin = rect.center.x - width / 2f; break;
                default: xMin = rect.xMax - width; break;
            }
            left = text.rectTransform.TransformPoint(new Vector3(xMin, 0f, 0f)).x;
            right = text.rectTransform.TransformPoint(new Vector3(xMin + width, 0f, 0f)).x;
        }

        //Font size each text had before ShrinkToWidth changed it, texts are reused for different strings
        private static readonly Dictionary<Text, int> _OriginalWidthFitSize = new Dictionary<Text, int>();

        //Keeps a text on one line and shrinks it (never below minSize) until it is not wider than its rect
        public static void ShrinkToWidth(Text text, int minSize, float margin = 0f)
        {
            if (text == null)
            {
                return;
            }

            if (!_OriginalWidthFitSize.TryGetValue(text, out int originalSize))
            {
                originalSize = text.fontSize;
                Prune(_OriginalWidthFitSize);
                _OriginalWidthFitSize[text] = originalSize;
            }
            text.fontSize = originalSize;
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            float width = text.rectTransform.rect.width - margin;
            while (text.preferredWidth > width && text.fontSize > minSize)
            {
                text.fontSize--;
            }
        }

        //Font size each text had before ShrinkToBox changed it, texts are reused for different strings
        private static readonly Dictionary<Text, int> _OriginalBoxFitSize = new Dictionary<Text, int>();

        //Wraps a text at spaces and shrinks it (never below minSize) until it fits its rect without breaking a word.
        //Unlike best fit it never hides the text, at the minimum size it may overflow a little.
        //verticalPadding is room kept free above and below the text.
        public static void ShrinkToBox(Text text, int minSize, float verticalPadding = 0f)
        {
            if (text == null || string.IsNullOrEmpty(text.text))
            {
                return;
            }

            if (!_OriginalBoxFitSize.TryGetValue(text, out int originalSize))
            {
                originalSize = text.fontSize;
                Prune(_OriginalBoxFitSize);
                _OriginalBoxFitSize[text] = originalSize;
            }
            text.fontSize = originalSize;
            text.resizeTextForBestFit = false;
            text.text = text.text.Replace('\u00A0', ' ');
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            Rect rect = text.rectTransform.rect;
            string[] words = text.text.Split(new[] { ' ', '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
            while (text.fontSize > minSize && (text.preferredHeight > rect.height - 2f * verticalPadding || WidestWord(text, words) > rect.width))
            {
                text.fontSize--;
            }
        }

        //Wraps a text at spaces and shrinks it (never below minSize) until it takes at most maxLines lines and no word is wider than its rect.
        //Shares the original sizes with ShrinkToBox, so RestoreBoxFit gives it back too.
        public static void ShrinkToLines(Text text, int maxLines, int minSize)
        {
            if (text == null || string.IsNullOrEmpty(text.text))
            {
                return;
            }

            if (!_OriginalBoxFitSize.TryGetValue(text, out int originalSize))
            {
                originalSize = text.fontSize;
                Prune(_OriginalBoxFitSize);
                _OriginalBoxFitSize[text] = originalSize;
            }
            text.fontSize = originalSize;
            text.resizeTextForBestFit = false;
            text.text = text.text.Replace('\u00A0', ' ');
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            Rect rect = text.rectTransform.rect;
            string[] words = text.text.Split(new[] { ' ', '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
            while (text.fontSize > minSize && (LineCount(text) > maxLines || WidestWord(text, words) > rect.width))
            {
                text.fontSize--;
            }
        }

        //Only used to count lines, one is enough for all texts. Made on first use, from the game's own thread.
        private static TextGenerator _LineCounter;

        private static int LineCount(Text text)
        {
            TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(text.rectTransform.rect.width, 100000f));
            settings.horizontalOverflow = HorizontalWrapMode.Wrap;
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            if (_LineCounter == null)
            {
                _LineCounter = new TextGenerator();
            }
            _LineCounter.Populate(text.text, settings);
            return _LineCounter.lineCount;
        }

        //The text broken at the space that makes its longest line the shortest
        public static string TwoLines(Text text, string content)
        {
            string best = content;
            float bestWidth = float.MaxValue;
            for (int i = content.IndexOf(' '); i >= 0; i = content.IndexOf(' ', i + 1))
            {
                string split = content.Substring(0, i) + "\n" + content.Substring(i + 1);
                float width = LinesWidth(text, split);
                if (width < bestWidth)
                {
                    best = split;
                    bestWidth = width;
                }
            }
            return best;
        }

        //Width of the widest line of a text (lines split at \n, not wrapped) at the text's current size
        public static float LinesWidth(Text text, string content)
        {
            TextGenerationSettings settings = text.GetGenerationSettings(Vector2.zero);
            settings.horizontalOverflow = HorizontalWrapMode.Overflow;
            float widest = 0f;
            foreach (string line in content.Split('\n'))
            {
                widest = Mathf.Max(widest, text.cachedTextGeneratorForLayout.GetPreferredWidth(line, settings) / text.pixelsPerUnit);
            }
            return widest;
        }

        //Gives a text shrunk by ShrinkToBox its original size back, for reused texts that should not be fitted anymore
        public static void RestoreBoxFit(Text text)
        {
            if (text != null && _OriginalBoxFitSize.TryGetValue(text, out int originalSize))
            {
                text.fontSize = originalSize;
            }
        }

        private static float WidestWord(Text text, string[] words)
        {
            TextGenerationSettings settings = text.GetGenerationSettings(Vector2.zero);
            settings.horizontalOverflow = HorizontalWrapMode.Overflow;
            float widest = 0f;
            foreach (string word in words)
            {
                widest = Mathf.Max(widest, text.cachedTextGeneratorForLayout.GetPreferredWidth(word, settings) / text.pixelsPerUnit);
            }
            return widest;
        }

        /*
         * Unity's Text has no justified alignment, so we do it ourselves: we let Unity break the lines at the rect width,
         * then widen the spaces of every line until it reaches the right edge. Extra space finer than one space is a space
         * with a smaller <size>, smaller sizes do not make the line taller. The last line of a paragraph stays left aligned.
         * The lines are joined with line breaks and the text no longer wraps by itself, so Unity keeps our lines as they are.
         * Color tags are kept, texts with other rich text tags (they change the width) or not aligned to the left are left alone.
         */
        public static string Justified(Text text, string content)
        {
            if (text == null || text.font == null || string.IsNullOrEmpty(content) || (int)text.alignment % 3 != 0)
            {
                return content;
            }

            //Color tags do not change the width of the text, so the lines are worked out without them and they are put back
            //where they were. Any other tag (size, bold...) changes the width, those texts are left alone.
            var tags = new List<KeyValuePair<int, string>>();
            var plain = new StringBuilder();
            int from = 0;
            foreach (System.Text.RegularExpressions.Match tag in _ColorTag.Matches(content))
            {
                plain.Append(content, from, tag.Index - from);
                tags.Add(new KeyValuePair<int, string>(plain.Length, tag.Value));
                from = tag.Index + tag.Length;
            }
            plain.Append(content, from, content.Length - from);
            if (plain.ToString().IndexOf('<') >= 0)
            {
                return content;
            }
            string original = content;
            content = plain.ToString();

            float width = text.rectTransform.rect.width;
            if (width <= 0f)
            {
                return original;
            }

            content = content.Replace('\u00A0', ' ');
            TextGenerationSettings wrapped = text.GetGenerationSettings(new Vector2(width, 100000f));
            wrapped.horizontalOverflow = HorizontalWrapMode.Wrap;
            wrapped.verticalOverflow = VerticalWrapMode.Overflow;
            wrapped.resizeTextForBestFit = false;
            wrapped.richText = true;
            TextGenerationSettings oneLine = wrapped;
            oneLine.horizontalOverflow = HorizontalWrapMode.Overflow;

            TextGenerator generator = JustifyGenerator;
            generator.Populate(content, wrapped);
            //A copy, measuring the lines below fills the generator again
            UILineInfo[] lines = generator.GetLinesArray();

            float scale = text.pixelsPerUnit;
            float[] smallSpace = SpaceWidths(text, generator, oneLine);
            float spaceWidth = smallSpace[0];
            if (spaceWidth <= 0f)
            {
                return original;
            }

            var result = new StringBuilder();
            int nextTag = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                int start = lines[i].startCharIdx;
                int end = i + 1 < lines.Length ? lines[i + 1].startCharIdx : content.Length;
                if (start >= content.Length)
                {
                    break;
                }
                end = Mathf.Min(Mathf.Max(start, end), content.Length);
                bool paragraphEnd = i + 1 >= lines.Length || end == start || content[end - 1] == '\n';

                //The line without the spaces and line break around it
                while (start < end && content[start] == ' ')
                {
                    start++;
                }
                while (end > start && (content[end - 1] == ' ' || content[end - 1] == '\n' || content[end - 1] == '\r'))
                {
                    end--;
                }
                string line = content.Substring(start, end - start);

                if (i > 0)
                {
                    result.Append('\n');
                }

                int gaps = 0;
                foreach (char c in line)
                {
                    if (c == ' ')
                    {
                        gaps++;
                    }
                }

                float extra = width - generator.GetPreferredWidth(line, oneLine) / scale - 0.5f;
                bool justify = !paragraphEnd && gaps > 0 && extra > 0f;

                //Spreading the extra width over the spaces, keeping track of the rounding so the line still ends at the edge
                float perGap = justify ? extra / gaps : 0f;
                float added = 0f;
                int gap = 0;
                for (int c = start; c < end; c++)
                {
                    //The color tags that were in front of this character
                    while (nextTag < tags.Count && tags[nextTag].Key <= c)
                    {
                        result.Append(tags[nextTag].Value);
                        nextTag++;
                    }

                    result.Append(content[c]);
                    if (!justify || content[c] != ' ')
                    {
                        continue;
                    }

                    gap++;
                    float missing = perGap * gap - added;
                    int spaces = Mathf.FloorToInt(missing / spaceWidth);
                    result.Append(' ', spaces);
                    added += spaces * spaceWidth;

                    //The rest is one smaller space, the size whose width comes closest
                    float rest = missing - spaces * spaceWidth;
                    int best = 0;
                    for (int size = 1; size < smallSpace.Length; size++)
                    {
                        if (Mathf.Abs(smallSpace[size] - rest) < Mathf.Abs(smallSpace[best] - rest))
                        {
                            best = size;
                        }
                    }
                    if (best > 0)
                    {
                        result.Append("<size=").Append(best).Append("> </size>");
                        added += smallSpace[best];
                    }
                }
            }
            for (; nextTag < tags.Count; nextTag++)
            {
                result.Append(tags[nextTag].Value);
            }

            //Nothing to justify (a single line, or only paragraph ends), the text stays as it was
            return lines.Length < 2 ? original : result.ToString();
        }

        private static readonly System.Text.RegularExpressions.Regex _ColorTag = new System.Text.RegularExpressions.Regex("<color=[^>]*>|</color>");

        //One generator for every justifying, made when first used
        private static TextGenerator _JustifyGenerator;
        private static TextGenerator JustifyGenerator => _JustifyGenerator ?? (_JustifyGenerator = new TextGenerator());

        /*
         * Width of a space at the text's size ([0]) and at every smaller size ([size], glyph widths are rounded to whole
         * pixels so they are measured, not assumed). The same for every text of that font, size, style and scale, so it is
         * measured once (the dialogue is justified on every line shown, this was about 20 measures each time).
         */
        private static readonly Dictionary<string, float[]> _SpaceWidths = new Dictionary<string, float[]>();

        private static float[] SpaceWidths(Text text, TextGenerator generator, TextGenerationSettings oneLine)
        {
            string key = text.font.GetInstanceID() + "/" + text.fontSize + "/" + (int)text.fontStyle + "/" + text.pixelsPerUnit;
            if (_SpaceWidths.TryGetValue(key, out float[] widths))
            {
                return widths;
            }
            float scale = text.pixelsPerUnit;
            float pair = generator.GetPreferredWidth("xx", oneLine);
            widths = new float[Mathf.Max(1, text.fontSize)];
            widths[0] = (generator.GetPreferredWidth("x x", oneLine) - pair) / scale;
            for (int size = 1; size < widths.Length; size++)
            {
                widths[size] = (generator.GetPreferredWidth("x<size=" + size + "> </size>x", oneLine) - pair) / scale;
            }
            _SpaceWidths[key] = widths;
            return widths;
        }

        //What each text was justified into and at which width: the same text set again is not worked out again
        private static readonly Dictionary<Text, JustifiedText> _Justified = new Dictionary<Text, JustifiedText>();

        private struct JustifiedText
        {
            public string Result;
            public float Width;
            public int Size;
        }

        //Justifies a text in place, see Justified
        public static void Justify(Text text)
        {
            if (text == null || text.font == null)
            {
                return;
            }

            float width = text.rectTransform.rect.width;
            if (_Justified.TryGetValue(text, out JustifiedText done) && done.Result == text.text && done.Width == width && done.Size == text.fontSize)
            {
                //Already our lines: they must not be wrapped again (a hook may have set the text to wrap meanwhile)
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                return;
            }

            string justified;
            try
            {
                justified = Justified(text, text.text);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[EnglishPatch] Could not justify '" + text.text + "': " + e);
                return;
            }
            if (justified != text.text)
            {
                text.supportRichText = true;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.text = justified;
                Prune(_Justified);
                _Justified[text] = new JustifiedText { Result = justified, Width = width, Size = text.fontSize };
            }
        }

        //Shrinks a wrapping text until it is not taller than its rect, never below minSize. It is not truncated, so a very long text may still overflow a little.
        public static void ShrinkToHeight(Text text, int minSize)
        {
            if (text == null || string.IsNullOrEmpty(text.text))
            {
                return;
            }

            text.text = text.text.Replace('\u00A0', ' ');
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            float height = text.rectTransform.rect.height;
            while (text.preferredHeight > height && text.fontSize > minSize)
            {
                text.fontSize--;
            }
        }

        //The screen a widget belongs to: the closest UIForm above it, also when they are hidden
        public static UIForm OwningForm(Component component)
        {
            for (Transform t = component.transform; t != null; t = t.parent)
            {
                UIForm form = t.GetComponent<UIForm>();
                if (form != null)
                {
                    return form;
                }
            }
            return null;
        }

        //A width in the local units of a rect, converted to world units
        public static float WorldWidth(RectTransform rect, float localWidth)
        {
            return rect.TransformVector(new Vector3(localWidth, 0f, 0f)).x;
        }

        private static readonly System.Text.RegularExpressions.Regex _SizeTag = new System.Text.RegularExpressions.Regex(@"<size=(\d+)>");

        //Scales the <size=N> rich text tags of a text, so they shrink together with the font size
        /// <summary>
        /// The scales from <paramref name="start"/> down to <paramref name="min"/> in 0.05 steps, both included. Counted in
        /// whole steps: subtracting 0.05f from a float ends at 0.84999996 and skips a 0.85 minimum.
        /// </summary>
        public static IEnumerable<float> ScaleSteps(float start, float min)
        {
            for (int step = Mathf.RoundToInt(start * 20f); step >= Mathf.RoundToInt(min * 20f); step--)
            {
                yield return step / 20f;
            }
        }

        public static string ScaleSizeTags(string text, float scale)
        {
            return _SizeTag.Replace(text, m => "<size=" + Mathf.Max(1, Mathf.RoundToInt(int.Parse(m.Groups[1].Value) * scale)) + ">");
        }

        //Shrinks a text to fit its rect and lets it wrap at spaces
        public static void FitToBox(Text text, int minSize)
        {
            text.text = text.text.Replace('\u00A0', ' ');
            if (!text.resizeTextForBestFit)
            {
                text.resizeTextMaxSize = text.fontSize;
                text.resizeTextMinSize = minSize;
                text.resizeTextForBestFit = true;
            }
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
        }

        //Height of one line of text for its font size, Arial and most English fonts are about this tall
        private const float LineHeight = 1.25f;

        /*
         * Short texts stay on one line, longer ones wrap and may grow downwards.
         * An area less than one line high (sized for the game's font) set to cut lines that do not fit showed nothing at
         * all with Arial ("Turn", the skill key numbers), so such a text may go past its area.
         */
        public static void FitWrapping(Text text)
        {
            if (text.verticalOverflow == VerticalWrapMode.Truncate && text.rectTransform.rect.height < text.fontSize * LineHeight)
            {
                text.verticalOverflow = VerticalWrapMode.Overflow;
            }
            if (text.text.Length <= 20)
            {
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            else
            {
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
            }
        }
    }
}
