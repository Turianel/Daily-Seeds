using System;
using System.Reflection;
using DailySeeds.Core;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Keeps QoL Unknown out of seeded worlds. All of QoL's world-generation seeding passes through one check,
    /// QoL_Unknown.SeededRunPatcher.ShouldUseQoLSeededWorldgen() (as QoL's author pointed out, with this exact patch):
    /// during a seeded run it answers false, so Daily Seeds alone seeds the world and a seed gives the same world with
    /// or without QoL. If a QoL version lacks the check, seeded runs cannot start while it is loaded.
    /// </summary>
    internal static class QolGate
    {
        private const string GateMethod = "QoL_Unknown.SeededRunPatcher:ShouldUseQoLSeededWorldgen";

        /// <summary>The check was found and patched.</summary>
        public static bool Active { get; private set; }

        /// <summary>QoL is loaded but its check could not be patched: its seeding would change the world.</summary>
        public static bool Missing => QolSeedProbe.Present && !Active;

        public static void Patch(Harmony harmony)
        {
            if (!QolSeedProbe.Present) return;
            try
            {
                MethodInfo gate = AccessTools.Method(GateMethod);
                if (gate == null || gate.ReturnType != typeof(bool))
                {
                    DebugLog.Warn($"QoL Unknown is loaded but {GateMethod} was not found: seeded runs are blocked with this QoL version.");
                    return;
                }
                harmony.Patch(gate, prefix: new HarmonyMethod(typeof(QolGate), nameof(Prefix)) { priority = Priority.First });
                Active = true;
                DebugLog.Verbose("QoL Unknown's world seeding is turned off during seeded runs.");
            }
            catch (Exception e)
            {
                DebugLog.Warn("Could not patch QoL Unknown's world-seeding check: " + e.Message);
            }
        }

        private static bool Prefix(ref bool __result)
        {
            if (!DailySeedsApi.SeededRunActive) return true;
            __result = false;
            return false;
        }
    }
}
