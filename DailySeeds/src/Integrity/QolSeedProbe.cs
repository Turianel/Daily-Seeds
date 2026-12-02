using System;
using System.Globalization;
using System.Reflection;
using DailySeeds.Core;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Bridge to QoL Unknown's seeded runs (reflection, no compile-time dependency). Uses only what other public mods
    /// use: QoL_Unknown.SeedManager.IsSeeded / CurrentSeed (read by CUCoreLib, Registries/StructureRegistry.cs) and
    /// SeedManager.SetSeed(string) (called by Dune's LeaderboardMod, Capture/WorldSeedCapture.cs; the approach was
    /// confirmed by QoL's author). QoL is required: Daily Seeds hands it the world seed and QoL generates the world.
    /// </summary>
    internal static class QolSeedProbe
    {
        /// <summary>BepInEx GUID of QoL Unknown.</summary>
        public const string Guid = "org.bepinex.plugins.qol_unknown";

        private static bool _initialised;
        private static Type _seedManager;
        private static MemberInfo _isSeeded;
        private static MemberInfo _currentSeed;
        private static MethodInfo _setSeed;

        /// <summary>QoL's SeedManager is loaded.</summary>
        public static bool Present
        {
            get
            {
                Init();
                return _seedManager != null;
            }
        }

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

        /// <summary>Gives QoL the seed for the next run; true when QoL then reports exactly that seed.</summary>
        public static bool TrySetSeed(int seed)
        {
            try
            {
                Init();
                if (_setSeed == null) return false;
                _setSeed.Invoke(null, new object[] { seed.ToString(CultureInfo.InvariantCulture) });
                return TryRead(out bool seeded, out long current) && seeded && current == seed;
            }
            catch (Exception e)
            {
                DebugLog.Warn("Could not set QoL Unknown's seed: " + (e.InnerException ?? e).Message);
                return false;
            }
        }

        private static void Init()
        {
            if (_initialised) return;
            _initialised = true;
            // Not AccessTools.TypeByName: it logs a warning on every install without QoL.
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                _seedManager = asm.GetType("QoL_Unknown.SeedManager", false);
                if (_seedManager != null) break;
            }
            if (_seedManager == null) return;
            _isSeeded = Member(_seedManager, "IsSeeded");
            _currentSeed = Member(_seedManager, "CurrentSeed");
            _setSeed = AccessTools.Method(_seedManager, "SetSeed", new[] { typeof(string) });
            DebugLog.Verbose($"QoL seed bridge: state readable={_isSeeded != null}, SetSeed={_setSeed != null}");
        }

        private static MemberInfo Member(Type t, string name) =>
            (MemberInfo)AccessTools.Field(t, name) ?? AccessTools.Property(t, name);

        private static object Get(MemberInfo m) =>
            m is FieldInfo f ? f.GetValue(null) : ((PropertyInfo)m).GetValue(null, null);
    }
}
