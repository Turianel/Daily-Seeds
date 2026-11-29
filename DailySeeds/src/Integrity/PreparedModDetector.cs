using System.Collections.Generic;
using BepInEx.Bootstrap;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Presence check for loadout mods that only give starting gear and do not change generation.
    /// A run with any of them goes to the "Prepared" subcategory. Detection only: these mods are not
    /// touched, read or patched. Deeper integration is planned after 1.0 via a compatibility layer.
    /// </summary>
    internal static class PreparedModDetector
    {
        public const string Subcategory = "Prepared";

        /// <summary>Known loadout mods by BepInEx GUID.</summary>
        private static readonly string[] KnownGuids =
        {
            "com.casprepared.loadout",                      // CasPrepared (multiplayer build)
            "com.casprepared.standalone",                   // CasPrepared Standalone
            "mcshooturface.casualtiesunknown.starterkits"   // Starter Kits
        };

        public static List<string> DetectLoaded()
        {
            var found = new List<string>();
            foreach (string guid in KnownGuids)
            {
                if (Chainloader.PluginInfos.ContainsKey(guid)) found.Add(guid);
            }
            return found;
        }
    }
}
