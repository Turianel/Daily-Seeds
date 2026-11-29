using DailySeeds.Core;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    [HarmonyPatch]
    internal static class CheatPatches
    {
        /// <summary>Called by every console command the game itself considers a cheat.</summary>
        [HarmonyPatch(typeof(ConsoleScript), "CheckForCheats")]
        [HarmonyPostfix]
        private static void CheckForCheatsPostfix()
        {
            if (!RunContext.Active || RunContext.Current.Integrity.CheatsUsed) return;
            RunContext.Current.Integrity.CheatsUsed = true;
            DebugLog.Warn("Cheat command used: this seeded run will not be ranked.");
        }
    }
}
