using System;
using System.Collections.Generic;
using System.Reflection;
using DailySeeds.Core;
using HarmonyLib;
using Random = UnityEngine.Random;

namespace DailySeeds.Determinism
{
    /// <summary>
    /// Seeds every stage of layer generation on its own: right before a stage runs, UnityEngine.Random is set from
    /// (layer seed, stage name, how many times the stage ran on this layer). One stray Random call somewhere (another
    /// mod, or the game's own path-dependent code such as the broken drill pod's random tilt in FinishWorldGeneration
    /// after a drill) then shifts nothing after the next stage. Only inside a seeded generation (SeededCoroutine), so
    /// calls from elsewhere (console commands, other mods outside generation) keep the game's normal randomness.
    /// </summary>
    internal static class StageSeeder
    {
        /// <summary>WorldGeneration methods that generate part of a layer (iterators run right after the call).</summary>
        private static readonly string[] Stages =
        {
            "WorldPreprocess", "WorldCreateBackground", "WorldGenerateTerrain", "WorldGenerateWorldBorders",
            "WorldPlaceChip", "WorldGenerateStructures", "GenerateLifePods", "GenerateDropCapsules", "GenerateCollapsedPods", "GenerateOres",
            "GenerateTree", "GenerateBigMushroom", "WorldPlacePlayer", "WorldPlaceEntities", "FinishWorldGeneration",
            "PlaceLiquids", "PlaceCrystals", "DistributeMiniBarrels", "ApplyLayerModifiers", "DistributeEntities"
        };

        private static readonly Dictionary<string, int> Calls = new Dictionary<string, int>(StringComparer.Ordinal);
        private static ulong _layerSeed;

        /// <summary>A new layer starts generating (GenerateWorld).</summary>
        public static void Reset(ulong layerSeed)
        {
            _layerSeed = layerSeed;
            Calls.Clear();
        }

        public static void PatchAll(Harmony harmony)
        {
            int ok = 0;
            foreach (string name in Stages)
            {
                foreach (MethodInfo m in AccessTools.GetDeclaredMethods(typeof(WorldGeneration)))
                {
                    if (m.Name != name) continue;
                    try
                    {
                        harmony.Patch(m, prefix: new HarmonyMethod(typeof(StageSeeder), nameof(Prefix)) { priority = Priority.First });
                        ok++;
                    }
                    catch (Exception e)
                    {
                        DebugLog.Warn($"Stage seeding of WorldGeneration.{name} not applied: {e.Message}");
                    }
                }
            }
            DebugLog.Verbose($"Stage seeding: {ok} WorldGeneration methods.");
        }

        private static void Prefix(MethodBase __originalMethod)
        {
            if (!SeededCoroutine.InGeneration || !RunContext.Active) return;
            string stage = __originalMethod.Name;
            Calls.TryGetValue(stage, out int n);
            Calls[stage] = n + 1;
            Random.InitState(SeedMath.ToUnitySeed(SeedMath.Mix(SeedMath.Mix(_layerSeed, stage), n)));
        }
    }
}
