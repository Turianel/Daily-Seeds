using System;
using System.Reflection;
using BepInEx.Bootstrap;
using DailySeeds.Core;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Read-only check of QoL Unknown's own seeded-run state, so a layer generated under QoL's seed is
    /// flagged even when QoL does not log it (e.g. a seed left over from an earlier run, or one assigned on
    /// load). Uses the same two static fields CUCoreLib reads by reflection (CUCoreLib source,
    /// Registries/StructureRegistry.cs): QoL_Unknown.SeedManager.IsSeeded and .CurrentSeed.
    /// Nothing in QoL is called, patched or written.
    /// </summary>
    internal static class QolSeedProbe
    {
        /// <summary>QoL's plugin GUID as BepInEx registers it (from the chainloader cache).</summary>
        private const string QolGuid = "org.bepinex.plugins.qol_unknown";

        private static bool _initialised;
        private static MemberInfo _isSeeded;
        private static MemberInfo _currentSeed;

        /// <summary>True when QoL is loaded and its seed state could be read.</summary>
        public static bool TryRead(out bool seeded, out long seed)
        {
            seeded = false;
            seed = 0;
            try
            {
                Init();
                if (_isSeeded == null) return false;
                seeded = Convert.ToBoolean(Get(_isSeeded));
                object s = _currentSeed != null ? Get(_currentSeed) : null;
                if (s != null) seed = Convert.ToInt64(s);
                return true;
            }
            catch (Exception e)
            {
                DebugLog.Verbose("QoL seed state not readable: " + e.Message);
                return false;
            }
        }

        private static void Init()
        {
            if (_initialised) return;
            _initialised = true;
            if (!Chainloader.PluginInfos.ContainsKey(QolGuid)) return;
            Type t = AccessTools.TypeByName("QoL_Unknown.SeedManager");
            if (t == null) return;
            _isSeeded = Member(t, "IsSeeded");
            _currentSeed = Member(t, "CurrentSeed");
            DebugLog.Verbose("QoL seed state readable: " + (_isSeeded != null));
        }

        private static MemberInfo Member(Type t, string name) =>
            (MemberInfo)AccessTools.Field(t, name) ?? AccessTools.Property(t, name);

        private static object Get(MemberInfo m) =>
            m is FieldInfo f ? f.GetValue(null) : ((PropertyInfo)m).GetValue(null, null);
    }
}
