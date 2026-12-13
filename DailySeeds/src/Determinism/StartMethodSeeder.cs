using System;
using System.Collections.Generic;
using System.Reflection;
using DailySeeds.Core;
using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;

namespace DailySeeds.Determinism
{
    /// <summary>
    /// Some loot is rolled in Start() rather than during generation (e.g. CorpseScript), i.e. on a
    /// later frame and on the shared Random stream. During a seeded run every parameterless
    /// void Start() of the game's MonoBehaviours runs on a private stream whose seed is derived from
    /// the layer seed, the component type and the object's position, plus an ordinal to separate
    /// objects that share a cell. The outer Random state is restored afterwards.
    /// </summary>
    internal static class StartMethodSeeder
    {
        internal struct Scope
        {
            public bool Active;
            public Random.State Outer;
        }

        private const float CellSize = 0.5f;
        private static readonly Dictionary<ulong, int> Ordinals = new Dictionary<ulong, int>();
        private static readonly Dictionary<Type, ulong> TypeHashes = new Dictionary<Type, ulong>();

        public static int PatchedCount { get; private set; }

        public static void ResetOrdinals() => Ordinals.Clear();

        public static void PatchAll(Harmony harmony)
        {
            var prefix = new HarmonyMethod(typeof(StartMethodSeeder).GetMethod(nameof(Prefix), BindingFlags.NonPublic | BindingFlags.Static));
            var finalizer = new HarmonyMethod(typeof(StartMethodSeeder).GetMethod(nameof(Finalizer), BindingFlags.NonPublic | BindingFlags.Static));

            Type[] types;
            try
            {
                types = typeof(WorldGeneration).Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = Array.FindAll(ex.Types, t => t != null);
            }

            foreach (Type type in types)
            {
                // WorldGeneration.Start is seeded by DeterminismPatches.WorldStartPrefix.
                if (type == typeof(WorldGeneration) || type.IsAbstract || type.ContainsGenericParameters) continue;
                if (!typeof(MonoBehaviour).IsAssignableFrom(type)) continue;

                MethodInfo start = type.GetMethod("Start",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                    null, Type.EmptyTypes, null);
                if (start == null || start.ReturnType != typeof(void) || start.IsAbstract) continue;

                try
                {
                    harmony.Patch(start, prefix: prefix, finalizer: finalizer);
                    PatchedCount++;
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"Could not patch {type.Name}.Start: {ex.Message}");
                }
            }
            Plugin.Log.LogInfo($"Seeded Start() on {PatchedCount} component types");
        }

        private static void Prefix(MonoBehaviour __instance, out Scope __state)
        {
            __state = default;
            if (!RunContext.Active || __instance == null) return;

            Type type = __instance.GetType();
            if (!TypeHashes.TryGetValue(type, out ulong typeHash))
            {
                typeHash = SeedMath.Fnv1a64(type.FullName);
                TypeHashes[type] = typeHash;
            }

            Vector3 p = __instance.transform.position;
            long cx = (long)Mathf.Floor(p.x / CellSize);
            long cy = (long)Mathf.Floor(p.y / CellSize);
            ulong key = SeedMath.Mix(RunContext.LayerSeed ^ typeHash, cx, cy);

            Ordinals.TryGetValue(key, out int ordinal);
            Ordinals[key] = ordinal + 1;

            __state.Active = true;
            __state.Outer = Random.state;
            Random.InitState(SeedMath.ToUnitySeed(SeedMath.Mix(key, ordinal)));
        }

        private static void Finalizer(Scope __state)
        {
            if (__state.Active) Random.state = __state.Outer;
        }
    }
}
