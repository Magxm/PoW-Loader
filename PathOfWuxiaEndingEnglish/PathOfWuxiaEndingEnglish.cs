using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using Heluo;
using Heluo.UI;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace PathOfWuxiaEndingEnglish
{
    [BepInPlugin(modGUID, modName, modVersion)]
    [BepInDependency(englishPatchGUID, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInProcess("PathOfWuxia.exe")]
    public class PathOfWuxiaEndingEnglish : BaseUnityPlugin
    {
        private const string modGUID = "PathOfWuxiaEndingEnglish";
        private const string modName = "PathOfWuxiaEndingEnglish";
        private const string modVersion = "0.0.0.1";

        // The font of the endings is set in the English Patch's config file (EndingFont, else Font)
        private const string englishPatchGUID = "plugins.englishpatch";

        // Developer mode enables certain commands that assist with debugging ending translations.
        // Pressing J generates a csv of all ending text based on the <EndingIds> file
        // Pressing H plays all endings. These endings can be played from anywhere, even in the title screen.
        private const bool developerMode = false;

        // There are a few ways to disable ending translations.
        // This may be useful for grabbing original text
        // Option 1: Set this variable to true.
        // Option 2: Remove the translation csv.
        private const bool blockTranslation = false;

        // The English Patch's text files, under the game folder like ModAPI's resource folders
        private static readonly string textFilesFolder = Path.Combine(Path.Combine(Path.Combine(Path.Combine(Path.Combine(
            Paths.GameRootPath, "ModResources"), "EnglishTranslate"), "Config"), "chs"), "textfiles");

        private static ManualLogSource log;

        // a list of ending ids, taken from a file.
        // note, ending ids were retrieved manually through extracting the prefabs
        private List<string> endingIds = new List<string>();

        void Awake()
        {
            log = Logger;
        }

        void Start()
        {
            endingIds = new List<string>(ReadTextFile("EndingIds.txt"));

            // the key is the id of the text and the value is the translation
            Dictionary<string, string> endingTranslationDict = new Dictionary<string, string>();
            foreach (string translationLine in ReadTextFile("EndingTranslations.csv"))
            {
                ParseEndingTranslationLine(endingTranslationDict, translationLine);
            }

            foreach (string endingId in blockTranslation ? new List<string>() : endingIds)
            {
                // Note, do not use <directorySeparatorChar> in Game.Resource.Load, it breaks Heluo's function
                string pathEnding = $"UI/UIFrom/UIEnding_chs/{endingId}.prefab";
                GameObject endingObj = Game.Resource.Load<GameObject>(pathEnding);
                if (endingObj == null)
                {
                    continue;
                }

                foreach (var endingText in EndingTexts(endingId, endingObj))
                {
                    if (endingTranslationDict.TryGetValue(endingText.Key, out string translation))
                    {
                        endingText.Text.text = translation;
                        FormatText(endingText.Text, endingText.FontSize);
                    }
                }

                Game.Resource.Unload(pathEnding);
            }
        }

        // The lines of a file of the English Patch's text files, none (and a warning) when it is missing or unreadable
        private static string[] ReadTextFile(string fileName)
        {
            string path = Path.Combine(textFilesFolder, fileName);
            try
            {
                if (!File.Exists(path))
                {
                    log.LogWarning("Ending translation file not found: " + path);
                    return new string[0];
                }
                return File.ReadAllLines(path);
            }
            catch (Exception ex)
            {
                log.LogError("Could not read " + path + ": " + ex.Message);
                return new string[0];
            }
        }

        /**
         * Every text of an ending prefab with its translation key and the font size the English text gets:
         * Location 1, Text/Text00, single text, very commonly found as titles: "<id> title"
         * Location 2, Text/Grouop, list of text, very commonly found as paragraph text: "<id> line <name>"
         * Location 3, Text/Grouop01, list of text, used when Grouop is full, found in ending0106f_in0209dead_sub: "<id> line2 <name>"
         * Location 4, the prefab's own children, found in ending0104_b: "<id> cinematic <name>"
         * ending0103 does not have any text.
         */
        private struct EndingText
        {
            public string Key;
            public Text Text;
            public int FontSize;

            public EndingText(string key, Text text, int fontSize)
            {
                Key = key;
                Text = text;
                FontSize = fontSize;
            }
        }

        private static readonly string[] lineGroups = { "Grouop", "Grouop01" };
        private static readonly string[] lineKeys = { "line", "line2" };

        private static IEnumerable<EndingText> EndingTexts(string endingId, GameObject endingObj)
        {
            Transform textRoot = endingObj.transform.Find("Text");

            Text titleText = textRoot?.Find("Text00")?.GetComponent<Text>();
            if (titleText != null)
            {
                yield return new EndingText($"{endingId} title", titleText, 16);
            }

            for (int group = 0; group < lineGroups.Length; group++)
            {
                Transform lineParent = textRoot?.Find(lineGroups[group]);
                if (lineParent == null)
                {
                    continue;
                }
                foreach (Transform line in lineParent)
                {
                    Text lineText = line.GetComponent<Text>();
                    if (lineText != null)
                    {
                        yield return new EndingText($"{endingId} {lineKeys[group]} {line.name}", lineText, 16);
                    }
                }
            }

            foreach (Transform child in endingObj.transform)
            {
                Text cinematicText = child.GetComponent<Text>();
                if (cinematicText != null)
                {
                    yield return new EndingText($"{endingId} cinematic {child.name}", cinematicText, 72);
                }
            }
        }

        void Update()
        {
            // plays all endings in EndingIds
            if (developerMode && Input.GetKeyDown(KeyCode.H))
            {
                // loading ui ending seems to be what's causing the black screen
                UIEnding uiEnding = Game.UI.Open<UIEnding>();

                foreach (string endingId in endingIds)
                {
                    uiEnding.AddEnding(endingId);
                }

                uiEnding.AutoFinish = false;
                uiEnding.NextEnding();
            }

            // generates a csv for all endings in the file EndingIds
            if (developerMode && Input.GetKeyDown(KeyCode.J))
            {
                string dumpPath = Path.Combine(Path.Combine(Path.Combine(Paths.GameRootPath, "ModResources"), "EnglishTranslateRaw"), "EndingTranslations.csv");
                using (StreamWriter writer = new StreamWriter(dumpPath))
                {
                    writer.WriteLine("TextId,Translated,Original");

                    foreach (string endingId in endingIds)
                    {
                        // Note, do not use <directorySeparatorChar> in Game.Resource.Load, it breaks Heluo's function
                        string pathEnding = $"UI/UIFrom/UIEnding_chs/{endingId}.prefab";
                        GameObject endingObj = Game.Resource.Load<GameObject>(pathEnding);
                        if (endingObj == null)
                        {
                            continue;
                        }

                        foreach (var endingText in EndingTexts(endingId, endingObj))
                        {
                            writer.WriteLine($"{endingText.Key},,\"{RemoveNewLine(endingText.Text.text)}\"");
                        }

                        Game.Resource.Unload(pathEnding);
                    }
                }
            }
        }

        // Removes new line characters from <text>. This is used to clean text.
        private static string RemoveNewLine(string text)
        {
            return text?.Replace("\n", "")?.Replace("\r", "");
        }

        /**
         * Sets <text> to the ending font with a font size of <fontSize>.
         * This function allows english text to fit more easily.
         * Note, overflow behaviours are not specified to keep unity's word wrapping and auto shrink feature.
         */
        private static void FormatText(Text text, int fontSize)
        {
            text.font = EndingFont;
            text.fontSize = fontSize;
        }

        private static Font endingFont;

        // The font chosen in the English Patch's config file: EndingFont, or Font when it is empty. Arial without the English Patch,
        // or when the font is not installed. Looked up once.
        private static Font EndingFont
        {
            get
            {
                if (endingFont == null)
                {
                    string name = EnglishPatchSetting("EndingFont");
                    if (string.IsNullOrEmpty(name))
                    {
                        name = EnglishPatchSetting("Font");
                    }
                    endingFont = LoadFont(name);
                }
                return endingFont;
            }
        }

        // A [Text] setting of the English Patch, empty when the English Patch or the setting is missing
        private static string EnglishPatchSetting(string key)
        {
            if (Chainloader.PluginInfos.TryGetValue(englishPatchGUID, out PluginInfo info) && info.Instance != null
                && info.Instance.Config.TryGetEntry("Text", key, out ConfigEntry<string> entry))
            {
                return entry.Value?.Trim() ?? "";
            }
            return "";
        }

        // An installed Windows font by its name (spaces, dashes and capitals ignored), with Arial behind it for missing characters
        private static Font LoadFont(string name)
        {
            Font arial = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (string.IsNullOrEmpty(name) || name.Equals("Arial", StringComparison.OrdinalIgnoreCase))
            {
                return arial;
            }

            string wanted = Simplified(name);
            foreach (string installed in Font.GetOSInstalledFontNames())
            {
                if (Simplified(installed) == wanted)
                {
                    Font font = Font.CreateDynamicFontFromOSFont(new[] { installed, "Arial" }, 16);
                    if (font != null)
                    {
                        return font;
                    }
                }
            }
            log?.LogWarning("Ending font '" + name + "' is not installed, using Arial");
            return arial;
        }

        private static string Simplified(string fontName)
        {
            return fontName.Replace(" ", "").Replace("-", "").Replace("_", "").ToLowerInvariant();
        }

        /**
         * Parse <endingTranslationLine> and add the translation into <endingTranslationDict>
         *
         * EndingTranslations.csv is tab separated despite its name:
         * Column 1 contains the identifier
         * Column 2 contains the translated text, NEWLINE stands for a line break
         */
        private static void ParseEndingTranslationLine(Dictionary<string, string> endingTranslationDict, string endingTranslationLine)
        {
            string[] columns = endingTranslationLine.Split('\t');

            // if there are not 2 columns, guaranteed invalid
            if (columns.Length != 2)
            {
                return;
            }

            string textId = columns[0];
            if (endingTranslationDict.ContainsKey(textId))
            {
                log.LogWarning("EndingTranslations.csv has " + textId + " more than once, using the last one");
            }
            endingTranslationDict[textId] = columns[1].Replace("NEWLINE", "\n");
        }
    }
}
