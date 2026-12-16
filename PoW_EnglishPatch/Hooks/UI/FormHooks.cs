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
     * Combat screens (every screen whose class starts with UIBattle: the battle screen with the victory and failure conditions,
     * the skill bar, the battle status, the stance list, the item and gear popup, the result): their texts written in the game's
     * own font (Kaiu, which is the Windows font DFKai-SB) get the CombatFont from the config file, if one is set.
     * Done every time such a screen is shown, items added to its lists are copies of texts already changed.
     */
    [HarmonyPatch(typeof(UIForm), "Show")]
    public class UIForm_Show_CombatFont_Hook
    {
        public static void Postfix(UIForm __instance)
        {
            if (__instance == null || !__instance.GetType().Name.StartsWith("UIBattle", System.StringComparison.Ordinal))
            {
                return;
            }

            TextUtil.ReplaceGameFont(__instance, TextUtil.CombatFont);
        }
    }

    /*
     * The messages popping up on screen (items acquired or lost, money, party members, stats and skills increased, notebook):
     * their texts written in the game's own font (Kaiu) get the MessageFont from the config file, if one is set.
     * Done when the screen is made and for every message, in case it makes new rows.
     */
    [HarmonyPatch]
    public class UIPromptMessage_MessageFont_Hook
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UIPromptMessage), "Awake");
            yield return AccessTools.Method(typeof(UIPromptMessage), "AddPromptMessage");
        }

        public static void Postfix(UIPromptMessage __instance)
        {
            TextUtil.ReplaceGameFont(__instance, TextUtil.MessageFont);
        }
    }

    /*
     * Screens that still had texts in the game's own font get the English font from the config file (Font, Arial by default)
     * like the rest of the English texts. Done every time the screen is shown.
     *  - UINurturance, the main life screen: energy text, "Martial arts training and reading bonus!", the stats total
     *  - UIDate, the date next to it: "Year 2 Month 6", "Mid"
     *  - UIRelationship, a character in Socialize: the relationship levels and their abilities, the hobbies
     *    (also done when another character is picked, see UIRelationship_UpdateRelationship_Hook)
     */
    [HarmonyPatch(typeof(UIForm), "Show")]
    public class UIForm_Show_LifeFont_Hook
    {
        private static readonly HashSet<string> _Forms = new HashSet<string>
        {
            "UINurturance", "UIDate", "UIRelationship"
        };

        public static void Postfix(UIForm __instance)
        {
            if (__instance == null || !_Forms.Contains(__instance.GetType().Name))
            {
                return;
            }

            TextUtil.ReplaceGameFont(__instance, TextUtil.UIFont);
        }
    }

    /*
    * Do all MainUI manipulation in this function.
    */

    [HarmonyPatch(typeof(UIMain), "Show")]
    public class UIMain_Show_Hook
    {
        public static void Postfix(ref UIMain __instance)
        {
            RectTransform dynamicCanvas = (RectTransform)__instance.transform.Find("DynamicCanvas");
            RectTransform menu = (RectTransform)dynamicCanvas.transform.Find("Menu");
            //Updating the Credits Button Text
            RectTransform btnMember = (RectTransform)menu.Find("BtnMember");
            RectTransform btn = (RectTransform)btnMember.Find("Btn");
            RectTransform btn_text = (RectTransform)btn.Find("Text");
            UnityEngine.UI.Text btn_text_text = (UnityEngine.UI.Text)btn_text.gameObject.GetComponentInChildren(typeof(UnityEngine.UI.Text));
            btn_text_text.text = "Credits";

            //Forcing the UI to update itself after all the changes we made. We just force every RectTransform to update itself
            for (int i = 0; i < __instance.transform.childCount; ++i)
            {
                Transform t = __instance.transform.GetChild(i);
                if (t != null && t.GetType() == typeof(RectTransform))
                {
                    RectTransform rt = t as RectTransform;
                    rt.ForceUpdateRectTransforms();
                }
            }
        }
    }

    //The 新 ("new") badges on the inventory tabs, if they are a text. Their tabs are set up after the screen is shown.
    [HarmonyPatch(typeof(UIInventory), "UpdateTabNotice")]
    public class UIInventory_UpdateTabNotice_Hook
    {
        public static void Postfix(List<GameObject> ___TabNotices, int index, bool isOn)
        {
            if (!isOn || ___TabNotices == null || index < 0 || index >= ___TabNotices.Count || ___TabNotices[index] == null)
            {
                return;
            }

            TextUtil.TranslateNewBadges(___TabNotices[index].transform);
        }
    }

    /*
     * The 新 ("new") badges of every other screen (library tabs and books, forge, alchemy, medicine, shop, commissions,
     * save and load tabs, help entries): a text written into the prefab, hidden or shown later. Done every time a screen
     * is shown, items added to its lists are copies of texts already changed.
     */
    [HarmonyPatch(typeof(UIForm), "Show")]
    public class UIForm_Show_NewBadge_Hook
    {
        public static void Postfix(UIForm __instance)
        {
            if (__instance != null)
            {
                TextUtil.TranslateNewBadges(__instance);
            }
        }
    }
}
