using System;
using System.Reflection;

namespace PoW_ModAPI.API
{
    //Kept for mods built against older ModAPI versions; nothing in this solution uses it anymore.
    [Obsolete("Use HarmonyLib.Traverse or HarmonyLib.AccessTools instead")]
    public class Utility
    {
        public static T GetPrivateVariableValue<T>(object obj, Type type, string fieldName)
        {
            return (T)GetPrivateField(type, fieldName).GetValue(obj);
        }

        public static void SetPrivateVariableValue<T>(object obj, Type type, string fieldName, T newValue)
        {
            GetPrivateField(type, fieldName).SetValue(obj, newValue);
        }

        //A clear error instead of a NullReferenceException when the game renamed or removed the field
        private static FieldInfo GetPrivateField(Type type, string fieldName)
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null)
            {
                throw new MissingFieldException(type.FullName, fieldName);
            }
            return field;
        }
    }
}
