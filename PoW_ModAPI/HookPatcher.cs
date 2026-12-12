using System;
using System.Reflection;

using HarmonyLib;

using UnityEngine;

namespace ModAPI
{
    public static class HookPatcher
    {
        /// <summary>
        /// Applies every Harmony hook class of <paramref name="assembly"/> one by one, so one hook broken by a game
        /// update (e.g. a method that became ambiguous) is logged and skipped instead of stopping all the others.
        /// </summary>
        public static void PatchHooks(Harmony harmony, Assembly assembly, string logTag)
        {
            foreach (Type type in AccessTools.GetTypesFromAssembly(assembly))
            {
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                }
                catch (Exception e)
                {
                    Debug.LogError("[" + logTag + "] Could not apply hook " + type.FullName + ": " + e.Message);
                }
            }
        }
    }
}
