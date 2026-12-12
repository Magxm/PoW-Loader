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
     * Combat skill bar: the key numbers (1 to 9) under the buttons sat off the middle of the dark badge behind them.
     * Each one is put in the middle of its badge (its drawn digit, both ways), and the badge is lighter (more see-through), it was a heavy black spot.
     */
    /*
     * Tooltip texts (the skill Effect in combat, buffs, traits): the row is made exactly as high as the text, and a line
     * of text has room for tall letters above it but little below, so the text sat low: a big gap under the heading
     * above it and almost none at the bottom of the tooltip. The row now keeps a set gap above the first line's letters
     * and a bigger one below the last line's.
     */
    [HarmonyPatch(typeof(WGTip), "SetTipType")]
    public class WGTip_SetTipType_Hook
    {
        private const float TopGap = 4f;
        private const float BottomGap = 14f;

        /*
         * The element wheel tip ("Element changed to Metal..."): the text started far from the left edge of the tip, past
         * its dark border, and was left aligned. It starts closer to the border, using the room, and is justified.
         */
        private const float ElementTipWider = 42f;

        private static readonly Dictionary<RectTransform, float> _Left = new Dictionary<RectTransform, float>();

        /*
         * Heading rows of a tip ("Min criteria NOT reached, slower learning" in the training tip) are one line high, a longer
         * English heading wrapped into a second line over the next row, and broke inside a word (non-breaking spaces).
         * It stays on one line and shrinks (its size tags with it) until it fits the row, never below MinTitleScale.
         */
        private const float MinTitleScale = 0.6f;
        private const float TitlePadding = 8f;

        //Below this a heading is not shrunk to stay on one line, it goes on two justified lines instead
        private const float MinOneLineScale = 0.85f;
        private static readonly System.Text.RegularExpressions.Regex _AnySize = new System.Text.RegularExpressions.Regex("</?size[^>]*>");

        private static void OneLineTitle(WGTitleValue row)
        {
            Text title = row.Title;
            if (title == null || !title.gameObject.activeSelf || string.IsNullOrEmpty(title.text))
            {
                return;
            }
            string original = title.text.Replace('\u00A0', ' ');
            title.text = original;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            float room = title.rectTransform.rect.width - 2f * TitlePadding;
            if (room <= 0f || TextUtil.LinesWidth(title, original) <= room)
            {
                return;
            }
            //The row sets the size every time, so the shrinking starts again from it
            int size = title.fontSize;
            foreach (float scale in TextUtil.ScaleSteps(0.95f, MinOneLineScale))
            {
                title.text = TextUtil.ScaleSizeTags(original, scale);
                title.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * scale));
                if (TextUtil.LinesWidth(title, title.text) <= room)
                {
                    return;
                }
            }

            /*
             * Too long for one line ("Unlock special outing event to level up your friendship when the friendship bar is
             * full." ran far out of the tip): two lines at most, shrinking only if needed, justified, and the row made as
             * high as the two lines.
             */
            string plain = _AnySize.Replace(original, "");
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.alignment = (TextAnchor)((int)title.alignment / 3 * 3);
            title.text = plain;
            foreach (float scale in TextUtil.ScaleSteps(1f, MinTitleScale))
            {
                title.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * scale));
                _Generator.Populate(plain, TextUtil.Measuring(title, title.rectTransform.rect.size));
                if (_Generator.lineCount <= 2)
                {
                    break;
                }
            }
            TextUtil.Justify(title);
            row.SetHihgt(Mathf.CeilToInt(title.preferredHeight + TitlePadding));
        }

        /*
         * The training tip (main life screen): the level change ("Lv. 1 → Lv. 1"), the damage change and the rows with only a
         * heading ("Middle of Month Bonus") sat to one side of the tip while its headings are centered. Their drawn letters,
         * name and value together, are put in the middle of the tip. Rows with a name and a value ("Energy -12") stay.
         */
        //Where the game put each text of the training tip rows, and the type of each row, kept when the row is set
        private static readonly Dictionary<RectTransform, Vector2> _GamePosition = new Dictionary<RectTransform, Vector2>();
        private static readonly Dictionary<WGTitleValue, WGTip.TipType> _RowType = new Dictionary<WGTitleValue, WGTip.TipType>();

        //The Socialize tip keeps the size 20 the English texts have elsewhere
        private const int SocialSize = 20;
        private const int SocialMinSize = 14;
        private static readonly Dictionary<Text, string> _GameText = new Dictionary<Text, string>();

        //A Socialize tip row from the game's text: size 20, from the left margin, wrapped lines justified, row as high as them
        private static void SocialRow(WGTitleValue row)
        {
            Text title = row.Title;
            if (title == null || !_GameText.TryGetValue(title, out string game) || string.IsNullOrEmpty(game))
            {
                return;
            }
            //Placed again every frame for a moment: a row already made from this text is left as it is
            if (_SocialDone.TryGetValue(title, out string[] done) && done[0] == game && done[1] == title.text)
            {
                return;
            }
            title.fontSize = SocialSize;
            title.alignment = (TextAnchor)((int)title.alignment / 3 * 3);
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.text = _AnySize.Replace(game, "").Replace('\u00A0', ' ');
            //Two lines at most: the tip's background does not grow, a third line ran out of it. Smaller until it fits.
            _Generator.Populate(title.text, TextUtil.Measuring(title, title.rectTransform.rect.size));
            int lines = _Generator.lineCount;
            while (lines > 2 && title.fontSize > SocialMinSize)
            {
                title.fontSize--;
                _Generator.Populate(title.text, TextUtil.Measuring(title, title.rectTransform.rect.size));
                lines = _Generator.lineCount;
            }
            TextUtil.Justify(title);
            if (lines > 1)
            {
                row.SetHihgt(Mathf.CeilToInt(title.preferredHeight + TitlePadding));
            }
            if (row.Value != null)
            {
                row.Value.fontSize = SocialSize;
            }
            TextUtil.Prune(_SocialDone);
            _SocialDone[title] = new[] { game, title.text };
        }

        private static readonly Dictionary<Text, string[]> _SocialDone = new Dictionary<Text, string[]>();

        /*
         * Places a whole tip of the life screen from where the game put its texts, the first and last rows staying where
         * they are. Training tip: each row centered (CenterTrainingRow), rows evenly spaced by the tops of their letters.
         * Socialize tip: a paragraph from one left margin (SocialRow), its first line centered, rows evenly spaced by the
         * gaps between their letters.
         */
        //A number, maybe signed, maybe inside rich text tags ("<color=...>8</color>")
        private static readonly System.Text.RegularExpressions.Regex _Number = new System.Text.RegularExpressions.Regex(@"^(\s*(?:<[^>]+>\s*)*)([+-])?\s*(\d+)(\s*(?:<[^>]+>\s*)*)$");
        private static readonly System.Text.RegularExpressions.Regex _AnyTag = new System.Text.RegularExpressions.Regex("<[^>]*>");

        //Text without tags, with normal spaces, trimmed, for comparing (the game writes non-breaking spaces)
        private static string Plain(string text)
        {
            return text == null ? "" : _AnyTag.Replace(text, "").Replace('\u00A0', ' ').Trim();
        }

        //"8" becomes "+ 8", "-12" becomes "- 12"; 0 and texts that are not a plain number stay as they are
        private static void Signed(Text value)
        {
            if (value == null || !value.isActiveAndEnabled || string.IsNullOrEmpty(value.text))
            {
                return;
            }
            System.Text.RegularExpressions.Match m = _Number.Match(value.text.Replace('\u00A0', ' '));
            if (!m.Success || m.Groups[3].Value.TrimStart('0').Length == 0)
            {
                return;
            }
            string signed = m.Groups[1].Value + (m.Groups[2].Value == "-" ? "- " : "+ ") + m.Groups[3].Value + m.Groups[4].Value;
            if (value.text != signed)
            {
                value.text = signed;
            }
        }

        //Where the top of the last row's letters goes, in row heights above the bottom of the tip (as with a full tip)
        private const float TurnFromBottom = 1.1f;

        private static void PlaceTrainingTip(WGTip tip)
        {
            if (tip == null || !tip.isActiveAndEnabled)
            {
                return;
            }
            WGTitleValue[] all = tip.GetComponentsInChildren<WGTitleValue>();
            //The Socialize tip (friendship): a paragraph, every line from the same left margin, wrapped lines justified
            bool social = false;
            foreach (WGTitleValue row in all)
            {
                //Only shown lines: the rows are reused, a hidden one still holds the text of an earlier tip
                if (row.Title != null && row.Title.isActiveAndEnabled && row.Title.text != null
                    && row.Title.text.IndexOf("friend", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    social = true;
                    break;
                }
            }

            var rows = new List<WGTitleValue>();
            //The rows drawn below the "Activity Outcome" heading (by position, the order of the rows is not the order shown)
            string outcome = Plain(Heluo.Game.Data.Get<StringTable>("SecondaryInterface1001")?.Text);
            float outcomeY = float.NaN;
            foreach (WGTitleValue row in all)
            {
                if (outcome.Length > 0 && row.Title != null && row.Title.isActiveAndEnabled && Plain(row.Title.text) == outcome)
                {
                    outcomeY = row.transform.position.y;
                }
            }
            foreach (WGTitleValue row in all)
            {
                foreach (Text text in new[] { row.Title, row.Value })
                {
                    if (text != null && _GamePosition.TryGetValue(text.rectTransform, out Vector2 position))
                    {
                        text.rectTransform.anchoredPosition = position;
                    }
                }
                if (social)
                {
                    SocialRow(row);
                }
                else if (_RowType.TryGetValue(row, out WGTip.TipType type))
                {
                    //The gains and costs listed under "Activity Outcome" are written "+ 8" and "- 12"
                    if (!float.IsNaN(outcomeY) && row.transform.position.y < outcomeY && type == WGTip.TipType.TitleValue)
                    {
                        Signed(row.Value);
                    }
                    CenterTrainingRow(row, type);
                }
                rows.Add(row);
            }

            //Socialize: every line starts where the first one does ("Relationship Lv 4" started further left than the rest)
            if (social)
            {
                float start = float.NaN;
                foreach (WGTitleValue row in rows)
                {
                    Text title = row.Title;
                    float left = float.MaxValue, right = float.MinValue;
                    if (title == null || !title.isActiveAndEnabled || string.IsNullOrEmpty(title.text) || !InkX(title, ref left, ref right))
                    {
                        continue;
                    }
                    if (float.IsNaN(start))
                    {
                        //The other lines keep this start; the first line itself ("Relationship Lv 4...") goes in the middle
                        start = left;
                        Vector3[] edges = new Vector3[4];
                        ((RectTransform)row.transform).GetWorldCorners(edges);
                        float middle = (edges[0].x + edges[2].x) / 2f - (left + right) / 2f;
                        RectTransform first = title.rectTransform;
                        if (first.parent != null && Mathf.Abs(middle) < first.rect.width / 2f)
                        {
                            first.anchoredPosition += new Vector2(first.parent.InverseTransformVector(new Vector3(middle, 0f, 0f)).x, 0f);
                        }
                        continue;
                    }
                    RectTransform rect = title.rectTransform;
                    if (rect.parent != null && Mathf.Abs(start - left) < rect.rect.width / 4f)
                    {
                        rect.anchoredPosition += new Vector2(rect.parent.InverseTransformVector(new Vector3(start - left, 0f, 0f)).x, 0f);
                    }
                }
            }

            //Top and bottom of each row's letters
            var tops = new List<float>();
            var bottoms = new List<float>();
            var texts = new List<Text[]>();
            foreach (WGTitleValue row in rows)
            {
                float top = float.MinValue, bottom = float.MaxValue;
                var shown = new List<Text>();
                foreach (Text text in new[] { row.Title, row.Value })
                {
                    if (text == null || !text.isActiveAndEnabled || string.IsNullOrEmpty(text.text))
                    {
                        continue;
                    }
                    //The training tip is spaced by the tops of its letters below, only the Socialize tip needs the spans
                    if (!social)
                    {
                        shown.Add(text);
                        top = bottom = 0f;
                    }
                    else if (SkillBarNames.LettersSpan(text, out float textTop, out float textBottom))
                    {
                        top = Mathf.Max(top, textTop);
                        bottom = Mathf.Min(bottom, textBottom);
                        shown.Add(text);
                    }
                }
                if (shown.Count > 0)
                {
                    tops.Add(top);
                    bottoms.Add(bottom);
                    texts.Add(shown.ToArray());
                }
            }
            int count = tops.Count;
            if (count < 3)
            {
                return;
            }

            /*
             * The training tip: every row is one line in the same size, so equal steps between the tops of their capitals and
             * digits give equal gaps. Measured on the drawn letters without the enlarged arrows, whose taller line put the
             * level and damage rows off when measured from the line.
             */
            if (!social)
            {
                var capTops = new float[count];
                for (int i = 0; i < count; i++)
                {
                    float top = float.MinValue;
                    foreach (Text text in texts[i])
                    {
                        if (CapsTop(text, out float textTop))
                        {
                            top = Mathf.Max(top, textTop);
                        }
                    }
                    if (top == float.MinValue)
                    {
                        return;
                    }
                    capTops[i] = top;
                }
                /*
                 * The last row ("1 Turn required") sits at the bottom of the tip: the tip keeps its height, with few rows
                 * (Nap) the last one was left high up. Its letters go TurnFromBottom (in rows) above the tip's bottom.
                 */
                RectTransform tipRect = tip.transform as RectTransform;
                float last = capTops[count - 1];
                if (tipRect != null)
                {
                    Vector3[] edges = new Vector3[4];
                    tipRect.GetWorldCorners(edges);
                    float rowHeight = Mathf.Abs(rows[0].transform.TransformVector(new Vector3(0f, ((RectTransform)rows[0].transform).rect.height, 0f)).y);
                    float wanted = edges[0].y + rowHeight * TurnFromBottom;
                    //Only lower, and only within the tip
                    if (wanted < last && wanted > edges[0].y)
                    {
                        foreach (Text text in texts[count - 1])
                        {
                            RectTransform rect = text.rectTransform;
                            if (rect.parent != null)
                            {
                                rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, wanted - last, 0f)).y);
                            }
                        }
                    }
                }

                //The other rows evenly spaced between the first and the one before the last, as the game stacked them
                int end = count - 2;
                if (end < 2)
                {
                    return;
                }
                float step = (capTops[0] - capTops[end]) / end;
                if (step <= 0f)
                {
                    return;
                }
                for (int i = 1; i < end; i++)
                {
                    float move = capTops[0] - i * step - capTops[i];
                    foreach (Text text in texts[i])
                    {
                        RectTransform rect = text.rectTransform;
                        if (rect.parent != null)
                        {
                            rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, move, 0f)).y);
                        }
                    }
                }
                return;
            }
            float letters = 0f;
            for (int i = 0; i < count; i++)
            {
                letters += tops[i] - bottoms[i];
            }
            float gap = (tops[0] - bottoms[count - 1] - letters) / (count - 1);
            //A gap that cannot be right (rows out of order, a measure gone wrong) leaves the rows where they are
            if (gap <= 0f || gap > (tops[0] - bottoms[count - 1]))
            {
                return;
            }
            float wantedTop = tops[0];
            for (int i = 0; i < count; i++)
            {
                float move = wantedTop - tops[i];
                foreach (Text text in texts[i])
                {
                    RectTransform rect = text.rectTransform;
                    if (rect.parent != null)
                    {
                        rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, move, 0f)).y);
                    }
                }
                wantedTop -= (tops[i] - bottoms[i]) + gap;
            }
        }
        private static readonly System.Text.RegularExpressions.Regex _Italic = new System.Text.RegularExpressions.Regex("</?i>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        //Every text of the training tip is drawn in this size (see TrainingSize)
        private const int TitleSize = 22;

        /*
         * The training tip (main life screen) mixed sizes 20 to 36 (headings, names, values, lines with their own size tag).
         * Every text and size tag gets TitleSize; the arrows of the level and damage changes, drawn bigger on purpose,
         * keep that much bigger.
         */
        private static readonly System.Text.RegularExpressions.Regex _SizeTag = new System.Text.RegularExpressions.Regex(@"<size=(\d+(?:\.\d+)?)>(\s*→)?");

        private static void TrainingSize(Text text)
        {
            if (text == null || string.IsNullOrEmpty(text.text) || text.fontSize <= 0)
            {
                return;
            }
            float scale = (float)TitleSize / text.fontSize;
            text.text = _SizeTag.Replace(text.text, m => m.Groups[2].Success
                ? "<size=" + Mathf.Max(1, Mathf.RoundToInt(float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * scale)) + ">" + m.Groups[2].Value
                : "<size=" + TitleSize + ">");
            text.fontSize = TitleSize;
        }

        private static void CenterTrainingRow(WGTitleValue row, WGTip.TipType type)
        {
            Text title = row.Title, value = row.Value;
            bool hasTitle = title != null && title.gameObject.activeSelf && !string.IsNullOrEmpty(title.text);
            bool hasValue = value != null && value.gameObject.activeSelf && !string.IsNullOrEmpty(value.text);
            bool centered = type == WGTip.TipType.LevelUP || type == WGTip.TipType.TitleImportantValue
                || (type == WGTip.TipType.TitleValue && hasTitle && !hasValue);
            if (!centered || (!hasTitle && !hasValue))
            {
                return;
            }

            //The level change in the same size as the damage line (a heading, TitleSize), its arrow with it
            if (type == WGTip.TipType.LevelUP && hasValue && value.fontSize > 0 && value.fontSize != TitleSize)
            {
                value.text = TextUtil.ScaleSizeTags(value.text, (float)TitleSize / value.fontSize);
                value.fontSize = TitleSize;
            }

            //"Str +" and its "7" stood at the two ends of the row: the number follows the name after a space, in the name's
            //size and on the name's baseline
            if (type == WGTip.TipType.TitleImportantValue && hasTitle && hasValue)
            {
                if (value.fontSize > 0 && value.fontSize != title.fontSize)
                {
                    value.text = TextUtil.ScaleSizeTags(value.text, (float)title.fontSize / value.fontSize);
                    value.fontSize = title.fontSize;
                }
                //The number was slanted (italic), it is upright like the name, and in the same font
                value.fontStyle = title.fontStyle;
                value.font = title.font;
                if (value.text.IndexOf("<i>", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    value.text = _Italic.Replace(value.text, "");
                }
                /*
                 * On the name's line: same font, size and style as the name, so given the same vertical box (anchors,
                 * pivot, height, position) and the same vertical alignment, Unity writes both on the same line. Measuring
                 * each and moving one gave a pixel or two of difference from row to row.
                 */
                RectTransform valueRect = value.rectTransform, titleRect = title.rectTransform;
                if (valueRect.parent == titleRect.parent)
                {
                    valueRect.anchorMin = new Vector2(valueRect.anchorMin.x, titleRect.anchorMin.y);
                    valueRect.anchorMax = new Vector2(valueRect.anchorMax.x, titleRect.anchorMax.y);
                    valueRect.pivot = new Vector2(valueRect.pivot.x, titleRect.pivot.y);
                    valueRect.sizeDelta = new Vector2(valueRect.sizeDelta.x, titleRect.sizeDelta.y);
                    valueRect.anchoredPosition = new Vector2(valueRect.anchoredPosition.x, titleRect.anchoredPosition.y);
                    value.alignment = (TextAnchor)((int)title.alignment / 3 * 3 + (int)value.alignment % 3);
                }

                float titleLeft = float.MaxValue, titleRight = float.MinValue, valueLeft = float.MaxValue, valueRight = float.MinValue;
                if (InkX(title, ref titleLeft, ref titleRight) && InkX(value, ref valueLeft, ref valueRight) && value.rectTransform.parent != null)
                {
                    float space = Mathf.Abs(title.rectTransform.TransformVector(new Vector3(title.fontSize * 0.3f, 0f, 0f)).x);
                    float move = titleRight + space - valueLeft;
                    value.rectTransform.anchoredPosition += new Vector2(value.rectTransform.parent.InverseTransformVector(new Vector3(move, 0f, 0f)).x, 0f);
                }
            }

            float left = float.MaxValue, right = float.MinValue;
            if (hasTitle && !InkX(title, ref left, ref right) || hasValue && !InkX(value, ref left, ref right))
            {
                return;
            }
            Vector3[] corners = new Vector3[4];
            ((RectTransform)row.transform).GetWorldCorners(corners);
            float shift = (corners[0].x + corners[2].x) / 2f - (left + right) / 2f;

            /*
             * Top to bottom too: the rows are as high as each other but their letters sat at different heights in them (the
             * damage is drawn bigger, the level's arrow is resized), so the gaps between those rows differed. The letters,
             * capitals' top to baseline, are put in the middle of the row, which makes the rows evenly spaced.
             */
            float top = float.MinValue, bottom = float.MaxValue;
            foreach (Text text in new[] { hasTitle ? title : null, hasValue ? value : null })
            {
                if (text != null && SkillBarNames.LettersSpan(text, out float textTop, out float textBottom))
                {
                    top = Mathf.Max(top, textTop);
                    bottom = Mathf.Min(bottom, textBottom);
                }
            }
            float up = top > bottom ? (corners[0].y + corners[1].y) / 2f - (top + bottom) / 2f : 0f;
            //Within the row, a bigger move is a measure gone wrong
            if (Mathf.Abs(up) > corners[1].y - corners[0].y)
            {
                up = 0f;
            }

            //The game puts both texts back at their place every time the row is set, so the move does not add up
            foreach (Text text in new[] { hasTitle ? title : null, hasValue ? value : null })
            {
                RectTransform rect = text != null ? text.rectTransform : null;
                if (rect != null && rect.parent != null)
                {
                    Vector3 local = rect.parent.InverseTransformVector(new Vector3(shift, up, 0f));
                    rect.anchoredPosition += new Vector2(local.x, local.y);
                }
            }
        }

        //World height of the top of a text's drawn characters, the tallest one left out when the text has an enlarged arrow
        private static bool CapsTop(Text text, out float top)
        {
            top = 0f;
            RectTransform rect = text.rectTransform;
            _Generator.Populate(text.text, TextUtil.Measuring(text, rect.rect.size));
            IList<UIVertex> verts = _Generator.verts;
            if (verts.Count < 4 || text.pixelsPerUnit <= 0f)
            {
                return false;
            }
            var tops = new List<float>();
            float tallest = 0f;
            int tallestIndex = -1;
            for (int i = 0; i + 3 < verts.Count; i += 4)
            {
                float low = float.MaxValue, high = float.MinValue;
                for (int k = 0; k < 4; k++)
                {
                    low = Mathf.Min(low, verts[i + k].position.y);
                    high = Mathf.Max(high, verts[i + k].position.y);
                }
                //Spaces and rich text tags draw nothing
                if (high - low < 0.5f)
                {
                    continue;
                }
                if (high - low > tallest)
                {
                    tallest = high - low;
                    tallestIndex = tops.Count;
                }
                tops.Add(high);
            }
            if (text.text.IndexOf('→') >= 0 && tallestIndex >= 0 && tops.Count > 1)
            {
                tops.RemoveAt(tallestIndex);
            }
            if (tops.Count == 0)
            {
                return false;
            }
            float max = float.MinValue;
            foreach (float t in tops)
            {
                max = Mathf.Max(max, t);
            }
            top = rect.TransformPoint(new Vector3(0f, max / text.pixelsPerUnit, 0f)).y;
            return true;
        }

        //Widens left..right (world) with the drawn letters of a text, false when nothing is drawn
        private static bool InkX(Text text, ref float left, ref float right)
        {
            if (!InkLayout.InkSpanX(text, out float inkLeft, out float inkRight))
            {
                return false;
            }
            left = Mathf.Min(left, inkLeft);
            right = Mathf.Max(right, inkRight);
            return true;
        }

        private static void ElementTip(Text text, RectTransform rect)
        {
            if (!_Left.TryGetValue(rect, out float left))
            {
                left = rect.offsetMin.x;
                TextUtil.Prune(_Left);
                _Left[rect] = left;
            }
            rect.offsetMin = new Vector2(left - ElementTipWider, rect.offsetMin.y);
            TextUtil.Justify(text);
        }

        private static readonly TextGenerator _Generator = new TextGenerator();

        public static void Postfix(WGTitleValue titlevalue, WGTip.TipType type)
        {
            if (titlevalue != null && TextUtil.OwningForm(titlevalue) is UINurturance)
            {
                if (titlevalue.Title != null)
                {
                    TextUtil.Prune(_GameText);
                    _GameText[titlevalue.Title] = titlevalue.Title.text;
                }
                TrainingSize(titlevalue.Title);
                TrainingSize(titlevalue.Value);
            }
            if (titlevalue != null && (type == WGTip.TipType.Title || type == WGTip.TipType.BigTitle || type == WGTip.TipType.VeryBigTitle))
            {
                OneLineTitle(titlevalue);
            }
            if (titlevalue != null && TextUtil.OwningForm(titlevalue) is UINurturance)
            {
                /*
                 * The tip's layout gives the rows their width only after this, so they were placed for the wrong width
                 * and only came right when the tip was set again a few seconds later. They are placed again over the next
                 * frames, each time from where the game put the texts.
                 */
                Text title = titlevalue.Title, value = titlevalue.Value;
                TextUtil.Prune(_GamePosition);
                if (title != null) _GamePosition[title.rectTransform] = title.rectTransform.anchoredPosition;
                if (value != null) _GamePosition[value.rectTransform] = value.rectTransform.anchoredPosition;
                TextUtil.Prune(_RowType);
                _RowType[titlevalue] = type;
                //The row is still hidden when it is set (shown right after), GetComponentInParent skips hidden objects
                WGTip tip = null;
                for (Transform t = titlevalue.transform.parent; t != null && tip == null; t = t.parent)
                {
                    tip = t.GetComponent<WGTip>();
                }
                if (tip != null)
                {
                    LayoutSettler.PlaceUntilSettled(tip, () => PlaceTrainingTip(tip));
                }
            }
            if (titlevalue == null || (type != WGTip.TipType.Context && type != WGTip.TipType.TraitContext))
            {
                return;
            }
            Text text = titlevalue.Title;
            if (text == null || string.IsNullOrEmpty(text.text) || text.pixelsPerUnit <= 0f)
            {
                return;
            }

            //The rows are reused: a justified text is set to not wrap (its lines are made by Justify), so the next text
            //would stay on one line. Wrapping first, so the text is measured and justified at the width of the row.
            text.horizontalOverflow = HorizontalWrapMode.Wrap;

            //Words wrap at spaces, the game's non-breaking spaces made lines break inside words ("fro / m")
            if (text.text.IndexOf('\u00A0') >= 0)
            {
                text.text = text.text.Replace('\u00A0', ' ');
            }
            RectTransform rect = text.rectTransform;
            if (TextUtil.OwningForm(titlevalue) is UIAttributeList)
            {
                ElementTip(text, rect);
            }

            //Drawn from the top of a tall enough area, where its letters start and end below that top
            float width = rect.rect.width;
            TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(width, text.preferredHeight + 200f));
            settings.textAnchor = TextAnchor.UpperLeft;
            _Generator.Populate(text.text, settings);
            IList<UIVertex> verts = _Generator.verts;
            if (verts.Count == 0)
            {
                return;
            }
            float bottom = float.MaxValue, top = float.MinValue;
            foreach (UIVertex vert in verts)
            {
                bottom = Mathf.Min(bottom, vert.position.y);
                top = Mathf.Max(top, vert.position.y);
            }
            float areaTop = settings.generationExtents.y * (1f - rect.pivot.y) * text.pixelsPerUnit;
            float inkTop = (areaTop - top) / text.pixelsPerUnit;
            float inkHeight = (top - bottom) / text.pixelsPerUnit;

            //Row as high as the letters and the gaps, the text from the top of the row with its letters TopGap below it
            titlevalue.SetHihgt(Mathf.CeilToInt(TopGap + inkHeight + BottomGap));
            text.alignment = (TextAnchor)((int)text.alignment % 3);
            text.verticalOverflow = VerticalWrapMode.Overflow;
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)titlevalue.transform);

            Vector3[] row = new Vector3[4];
            ((RectTransform)titlevalue.transform).GetWorldCorners(row);
            Vector3[] own = new Vector3[4];
            rect.GetWorldCorners(own);
            //Where the text's top should be, in world units: TopGap below the row top, raised by the room above its letters
            float wanted = row[1].y - Mathf.Abs(rect.TransformVector(new Vector3(0f, TopGap - inkTop, 0f)).y) * Mathf.Sign(TopGap - inkTop);
            if (rect.parent != null)
            {
                rect.anchoredPosition += new Vector2(0f, rect.parent.InverseTransformVector(new Vector3(0f, wanted - own[1].y, 0f)).y);
            }
        }
    }
}
