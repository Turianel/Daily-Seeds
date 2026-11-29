using System.Collections.Generic;
using BepInEx.Bootstrap;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Mods known to make seeded worlds differ between attempts. Detection by GUID only: these mods
    /// are never read, patched or configured. A seeded run cannot start while one is loaded.
    /// </summary>
    internal static class IncompatibleMods
    {
        private static readonly (string guid, string name, string reason)[] Known =
        {
            ("org.bepinex.plugins.qol_unknown", "QoL Unknown",
                "its own seeded-runs feature changes world generation on every run")
        };

        /// <summary>Human-readable reasons for every incompatible mod that is loaded.</summary>
        public static List<string> DetectLoaded()
        {
            var found = new List<string>();
            foreach (var (guid, name, reason) in Known)
            {
                if (Chainloader.PluginInfos.ContainsKey(guid)) found.Add(name + ": " + reason);
            }
            return found;
        }
    }
}
