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
    internal static class InkLayout
    {
        //Made when first used, not when the hooks are set up
        private static TextGenerator _Gen;
        private static TextGenerator _Generator => _Gen ?? (_Gen = new TextGenerator());

        //Box of the drawn letters in the text's own units, false when nothing is drawn
        private static bool LocalInk(Text text, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            RectTransform rect = text.rectTransform;
            _Generator.Populate(text.text, TextUtil.Measuring(text, rect.rect.size));
            IList<UIVertex> verts = _Generator.verts;
            if (verts.Count == 0 || text.pixelsPerUnit <= 0f)
            {
                return false;
            }
            foreach (UIVertex vert in verts)
            {
                min = Vector2.Min(min, vert.position);
                max = Vector2.Max(max, vert.position);
            }
            min /= text.pixelsPerUnit;
            max /= text.pixelsPerUnit;
            return true;
        }

        //World middle of the drawn letters
        internal static Vector3? InkCenter(Text text)
        {
            if (!LocalInk(text, out Vector2 min, out Vector2 max))
            {
                return null;
            }
            return text.rectTransform.TransformPoint((min + max) / 2f);
        }

        //World box of the drawn letters
        internal static Rect? InkRect(Text text)
        {
            if (!LocalInk(text, out Vector2 min, out Vector2 max))
            {
                return null;
            }
            Vector3 a = text.rectTransform.TransformPoint(min);
            Vector3 b = text.rectTransform.TransformPoint(max);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        //World x of the left of the drawn letters
        internal static float? InkLeft(Text text)
        {
            if (!LocalInk(text, out Vector2 min, out _))
            {
                return null;
            }
            return text.rectTransform.TransformPoint(new Vector3(min.x, 0f, 0f)).x;
        }

        //World x of the left and right of the drawn letters, false when nothing is drawn
        internal static bool InkSpanX(Text text, out float left, out float right)
        {
            left = right = 0f;
            if (!LocalInk(text, out Vector2 min, out Vector2 max))
            {
                return false;
            }
            left = text.rectTransform.TransformPoint(new Vector3(min.x, 0f, 0f)).x;
            right = text.rectTransform.TransformPoint(new Vector3(max.x, 0f, 0f)).x;
            return true;
        }

        //How far up the text has to move (in the units of its parent) so its drawn letters are in the middle of the box
        internal static float? ShiftToMiddle(Text text, RectTransform box)
        {
            RectTransform rect = text.rectTransform;
            if (rect.parent == null || !LocalInk(text, out Vector2 min, out Vector2 max))
            {
                return null;
            }
            float inkMiddle = rect.TransformPoint(new Vector3(0f, (min.y + max.y) / 2f, 0f)).y;

            Vector3[] corners = new Vector3[4];
            box.GetWorldCorners(corners);
            float boxMiddle = (corners[0].y + corners[1].y) / 2f;

            return rect.parent.InverseTransformVector(new Vector3(0f, boxMiddle - inkMiddle, 0f)).y;
        }

        /*
         * World middle of what the badge draws: an image can have a transparent margin around its picture (wider on one
         * side), then the middle of its area is not the middle of the diamond seen. The margin is taken off when known.
         */
        internal static Vector3 DrawnMiddle(Image badge)
        {
            RectTransform rect = badge.rectTransform;
            Rect area = rect.rect;
            Sprite sprite = badge.sprite;
            if (sprite != null && badge.type == Image.Type.Simple && !badge.preserveAspect && sprite.rect.width > 0f && sprite.rect.height > 0f)
            {
                Vector4 padding = UnityEngine.Sprites.DataUtility.GetPadding(sprite);
                Vector2 size = sprite.rect.size;
                area = Rect.MinMaxRect(area.xMin + area.width * padding.x / size.x, area.yMin + area.height * padding.y / size.y,
                    area.xMax - area.width * padding.z / size.x, area.yMax - area.height * padding.w / size.y);
            }
            return rect.TransformPoint(area.center);
        }

        //Puts a text back where the prefab put it (kept the first time it is seen), before it is measured and moved again
        internal static Vector2 AtOrigin(System.Collections.Generic.Dictionary<RectTransform, Vector2> origins, RectTransform rect)
        {
            if (!origins.TryGetValue(rect, out Vector2 origin))
            {
                TextUtil.Prune(origins);
                origin = rect.anchoredPosition;
                origins[rect] = origin;
            }
            rect.anchoredPosition = origin;
            return origin;
        }

        /*
         * Moves a text from its origin so the middle of its drawn letters (ink) is on middle, both world points.
         * A move bigger than maxShift (in the parent's units, each way) is a measure gone wrong: the text stays at its
         * origin. shift is the move asked for, the return value whether it was made.
         */
        internal static bool MoveInk(RectTransform rect, Vector2 origin, Vector3 ink, Vector3 middle, Vector2 maxShift, out Vector3 shift)
        {
            shift = rect.parent.InverseTransformVector(middle - ink);
            if (Mathf.Abs(shift.x) > maxShift.x || Mathf.Abs(shift.y) > maxShift.y)
            {
                return false;
            }
            rect.anchoredPosition = origin + new Vector2(shift.x, shift.y);
            return true;
        }
    }
}
