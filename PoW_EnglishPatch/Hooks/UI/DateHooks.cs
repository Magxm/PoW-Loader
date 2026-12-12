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
     * Showing the date the English way, "Year 1 Month 3" instead of "1. Year 3. Month".
     * The date box has separate texts for the unit (Chinese only), year, year unit, month and month unit.
     * SetYear and SetMonth are called on their own, so both lay out the whole line again.
    */
    public static class DateLayout
    {
        //Center of the line inside the date box and the gaps between label and number and between year and month
        private const float CenterX = 20f;
        private const float PosY = 41.5f;
        private const float LabelGap = 8f;
        private const float GroupGap = 16f;

        public static void Layout(UIDate ui)
        {
            //Child 0 of the UIDate is the UI_Date, its child 0 is the Date_BG holding Unit (0), Year (1), YearUnit (2), Month (3) and MonthUnit (4)
            Transform dateBG = ui.transform.GetChild(0).GetChild(0);
            Text unit = dateBG.GetChild(0).GetComponent<Text>();
            Text year = dateBG.GetChild(1).GetComponent<Text>();
            Text yearUnit = dateBG.GetChild(2).GetComponent<Text>();
            Text month = dateBG.GetChild(3).GetComponent<Text>();
            Text monthUnit = dateBG.GetChild(4).GetComponent<Text>();

            unit.text = "";
            unit.gameObject.SetActive(false);
            yearUnit.text = "Year";
            yearUnit.fontSize = 28;
            monthUnit.text = "Month";
            monthUnit.fontSize = 28;

            Text[] order = { yearUnit, year, monthUnit, month };
            float[] gaps = { LabelGap, GroupGap, LabelGap, 0f };
            float total = 0f;
            foreach (Text t in order)
            {
                //Left aligned on one line, keeping the vertical alignment, so each text starts where we put it
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.alignment = (TextAnchor)((int)t.alignment / 3 * 3);
                t.rectTransform.pivot = new Vector2(0f, t.rectTransform.pivot.y);
            }
            for (int i = 0; i < order.Length; i++)
            {
                total += order[i].preferredWidth + gaps[i];
            }

            float x = CenterX - total / 2f;
            for (int i = 0; i < order.Length; i++)
            {
                RectTransform rt = order[i].rectTransform;
                float width = order[i].preferredWidth;
                rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
                rt.localPosition = new Vector3(x, PosY, 0f);
                x += width + gaps[i];
            }
        }
    }

    [HarmonyPatch(typeof(UIDate), "SetYear")]
    public class UIDate_SetYear_Hook
    {
        public static void Postfix(UIDate __instance)
        {
            DateLayout.Layout(__instance);
        }
    }

    [HarmonyPatch(typeof(UIDate), "SetMonth")]
    public class UIDate_SetMonth_Hook
    {
        public static void Postfix(UIDate __instance)
        {
            DateLayout.Layout(__instance);
        }
    }
}
