using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DailySeeds.Core;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// QoL Unknown also changes world generation apart from its seed (QolGate): structure counts and placement
    /// (structurespawn) and layer size (worldsize). During a seeded run those of its
    /// Harmony prefixes and postfixes on world generation are skipped, so the game's own code runs and a seed gives
    /// the vanilla world. Found through Harmony's records of the loaded patches (owner ids), nothing is read from QoL:
    /// its patch methods themselves get a prefix that skips them. Transpilers cannot be skipped this way; with the
    /// default layer size they are expected to leave generation as it is (checked by the fingerprints).
    /// </summary>
    internal static class QolNeutralizer
    {
        /// <summary>QoL's Harmony owners that change generation besides the seed.</summary>
        private static readonly string[] Owners =
        {
            "org.bepinex.plugins.qol.structurespawn",
            "org.bepinex.plugins.qol.worldsize"
            // not entityspawn: it keeps the Elder Thornback away from the spawn (kept on purpose)
        };

        private static readonly HashSet<MethodInfo> Done = new HashSet<MethodInfo>();

        /// <summary>Skips the listed owners' prefixes and postfixes on WorldGeneration. Idempotent: call it again after
        /// QoL applied late patches (main menu, arming a run).</summary>
        public static void Apply(Harmony harmony)
        {
            if (!QolSeedProbe.Present) return;
            int added = 0, transpilers = 0;
            foreach (MethodBase target in Harmony.GetAllPatchedMethods().ToList())
            {
                Type t = target.DeclaringType;
                if (t != typeof(WorldGeneration) && t?.DeclaringType != typeof(WorldGeneration)) continue;
                Patches info = Harmony.GetPatchInfo(target);
                if (info == null) continue;
                transpilers += info.Transpilers.Count(p => Owners.Contains(p.owner));
                foreach (Patch p in info.Prefixes.Concat(info.Postfixes).Where(p => Owners.Contains(p.owner)))
                {
                    MethodInfo m = p.PatchMethod;
                    if (m == null || !Done.Add(m)) continue;
                    string skip = m.ReturnType == typeof(void) ? nameof(SkipVoid)
                        : m.ReturnType == typeof(bool) ? nameof(SkipBool) : null;
                    if (skip == null)
                    {
                        DebugLog.Warn($"QoL patch {m.DeclaringType?.Name}.{m.Name} returns {m.ReturnType.Name}: not skipped.");
                        continue;
                    }
                    try
                    {
                        harmony.Patch(m, prefix: new HarmonyMethod(typeof(QolNeutralizer), skip) { priority = Priority.First });
                        added++;
                    }
                    catch (Exception e)
                    {
                        DebugLog.Warn($"Could not skip QoL patch {m.DeclaringType?.Name}.{m.Name}: {e.Message}");
                    }
                }
            }
            if (added > 0)
                DebugLog.Info($"QoL Unknown: {added} generation patch(es) skipped during seeded runs" +
                              (transpilers > 0 ? $"; {transpilers} transpiler(s) cannot be skipped." : "."));
        }

        private static bool Active => DailySeedsApi.SeededRunActive;

        /// <summary>A void QoL patch method: not run during a seeded run.</summary>
        private static bool SkipVoid() => !Active;

        /// <summary>A bool QoL prefix: answers "run the original" without running during a seeded run.</summary>
        private static bool SkipBool(ref bool __result)
        {
            if (!Active) return true;
            __result = true;
            return false;
        }
    }
}
