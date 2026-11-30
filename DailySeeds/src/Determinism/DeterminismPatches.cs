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
        /// Seeds the per-scene randomness (sky colour, rain, first earthquake delay). Called from the
        /// WorldGeneration.Start prefix in RunPatches, right after the seeded run is activated.
        /// </summary>
        public static void SeedSceneStart()
        {
            Random.InitState(SeedMath.ToUnitySeed(SeedMath.Mix(RunContext.RunSeed, "scene-start")));
        }

        /// <summary>
        /// Every layer is produced by one GenerateWorld coroutine. Its seed depends only on the run
        /// seed and the layer's position in the run, so loading a save regenerates the same layer.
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
            if (Integrity.QolSeedProbe.TryRead(out bool qolSeeded, out long qolSeed))
            {
                DebugLog.Info($"QoL Unknown seed state: seeded={qolSeeded}, seed={qolSeed}");
                RunRecord r = RunContext.Current;
                if (qolSeeded && !r.Integrity.SeedOverriddenByMod)
                    Run.RunPatches.MarkForeignSeed(r, $"QoL Unknown seeded run active on layer {w.biomeDepth} (seed {qolSeed})",
                        cancelOnServer: r.Layers.Count == 0 && r.SaveLoads == 0);
            }
            __result = new SeededCoroutine(__result, SeedMath.ToUnitySeed(layerSeed), new LayerObserver(w, layerSeed));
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
