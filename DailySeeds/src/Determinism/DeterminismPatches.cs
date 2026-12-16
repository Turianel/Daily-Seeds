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
        /// Every layer is produced by one GenerateWorld coroutine. Daily Seeds seeds it alone (QoL Unknown's seeding is
        /// switched off by QolGate): a private Random stream per layer (SeededCoroutine) that StageSeeder reseeds at
        /// every stage. The layer seed depends only on the run seed and the layer's position (depth, distance travelled,
        /// Endless loops, merc run): drilling past a layer gives the same seed as walking through it, and loading a save
        /// regenerates the same layer.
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
            var observer = new LayerObserver(w, layerSeed);
            StageSeeder.Reset(layerSeed, observer);

            DebugLog.Info($"Generating layer {w.biomeDepth} (traveled {w.totalTraveled}, loops {w.endlessLoops}) with seed {SeedMath.ToHex(layerSeed)}");
            RunRecord r = RunContext.Current;
            if (Integrity.QolGate.Missing && !r.Integrity.SeedOverriddenByMod)
                Run.RunPatches.MarkForeignSeed(r, $"QoL Unknown's world seeding could not be turned off on layer {w.biomeDepth}",
                    cancelOnServer: r.Layers.Count == 0 && r.SaveLoads == 0);
            __result = new SeededCoroutine(__result, SeedMath.ToUnitySeed(layerSeed), observer);
        }

        /// <summary>Per-scene randomness before generation (sky, rain, first earthquake): from the run seed.</summary>
        [HarmonyPatch(typeof(WorldGeneration), "Start")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void WorldStartPrefix()
        {
            if (RunContext.Active) Random.InitState(SeedMath.ToUnitySeed(SeedMath.Mix(RunContext.RunSeed, "scene-start")));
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
            else if ((d.Month == 12 && d.Day >= 10) || (d.Month == 1 && d.Day <= 4)) // game 1.1.0 dates
                __result = SeasonalManager.SeasonalEventType.Holidays;
            else
                __result = SeasonalManager.SeasonalEventType.None;
            return false;
        }
    }
}
