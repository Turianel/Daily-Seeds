using System;
using System.Collections;
using DailySeeds.Core;
using DailySeeds.Run;
using HarmonyLib;
using Random = UnityEngine.Random;

namespace DailySeeds.Determinism
{
    [HarmonyPatch]
    internal static class DeterminismPatches
    {
        /// <summary>
        /// Every layer is produced by one GenerateWorld coroutine. QoL Unknown generates the world from the run's
        /// world seed (handed to it at StartRun). The Daily Seeds layer seed derived here only seeds the
        /// Start() rolls (StartMethodSeeder) and labels the fingerprint; it depends on the run seed and the
        /// layer's position, so loading a save gives the same values.
        /// </summary>
        [HarmonyPatch(typeof(WorldGeneration), "GenerateWorld")]
        [HarmonyPostfix]
        private static void GenerateWorldPostfix(WorldGeneration __instance, ref IEnumerator __result)
        {
            if (!RunContext.Active) return;

            WorldGeneration w = __instance;
            ulong layerSeed = SeedMath.Mix(RunContext.RunSeed,
                w.biomeDepth, w.totalTraveled, w.endlessLoops, w.isMercRun ? 1 : 0);
            RunContext.LayerSeed = layerSeed;
            StartMethodSeeder.ResetOrdinals();

            DebugLog.Info($"Generating layer {w.biomeDepth} (traveled {w.totalTraveled}, loops {w.endlessLoops}) with seed {SeedMath.ToHex(layerSeed)}");
            // QoL must be on our world seed on every layer (set at StartRun, restored by QoL when a save is loaded).
            bool readable = Integrity.QolSeedProbe.TryRead(out bool qolSeeded, out long qolSeed);
            DebugLog.Info(readable
                ? $"QoL Unknown seed state: seeded={qolSeeded}, seed={qolSeed} (expected {RunContext.WorldSeed})"
                : "QoL Unknown seed state: not readable");
            RunRecord r = RunContext.Current;
            if (!(readable && qolSeeded && qolSeed == RunContext.WorldSeed) && !r.Integrity.SeedOverriddenByMod)
                Run.RunPatches.MarkForeignSeed(r,
                    readable
                        ? $"QoL Unknown is not on the world seed on layer {w.biomeDepth} (seeded={qolSeeded}, seed {qolSeed})"
                        : $"QoL Unknown is not loaded on layer {w.biomeDepth}",
                    cancelOnServer: r.Layers.Count == 0 && r.SaveLoads == 0);
            // QoL's stage prefixes have already seeded Random for this layer: the wrapper
            // starts from that state and keeps the generation stream apart from other scripts between frames.
            __result = new SeededCoroutine(__result, new LayerObserver(w, layerSeed));
        }

        /// <summary>
        /// Seasonal events change generation and normally follow the local clock. During a seeded run
        /// they follow the period start date (UTC) so all players get the same world.
        /// </summary>
        [HarmonyPatch(typeof(SeasonalManager), nameof(SeasonalManager.GetSeasonalEvent))]
        [HarmonyPrefix]
        private static bool SeasonalPrefix(ref SeasonalManager.SeasonalEventType __result)
        {
            if (!RunContext.Active) return true;
            SeedPeriod period = SeedSchedule.ForInstant(RunContext.Current.Mode, RunContext.Current.StartedUtc);
            DateTime d = period.StartUtc;
            if ((d.Month == 10 && d.Day >= 10) || (d.Month == 11 && d.Day <= 1))
                __result = SeasonalManager.SeasonalEventType.Halloween;
            else if (d.Month == 12 && d.Day >= 15)
                __result = SeasonalManager.SeasonalEventType.Holidays;
            else
                __result = SeasonalManager.SeasonalEventType.None;
            return false;
        }
    }
}
