using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Mods known to make seeded worlds differ between attempts. Detection by GUID or plugin name only
    /// (BepInEx metadata): these mods are never read, patched or configured. A seeded run cannot start
    /// while one is loaded. A mod marked single-player-only is fine while Casualties Together is installed,
    /// because Together generates worlds with its own copy of the generation code.
    /// </summary>
    internal static class IncompatibleMods
    {
        private static readonly (string[] guids, string name, bool singlePlayerOnly, string reason)[] Known =
        {
            // QoL Unknown: "qol_unknown" is its registered GUID (BepInEx chainloader cache); "qolunknown" is what
            // CUCoreLib checks. Tested 2026-11-30 (QOL_COMPATIBILITY.md): in single player it changes world
            // generation even with its own seed inactive; with Together the world equals the no-QoL reference.
            (new[] { "org.bepinex.plugins.qol_unknown", "org.bepinex.plugins.qolunknown" }, "QoL Unknown", true,
                "it changes world generation in single player (multiplayer runs through Casualties Together are fine)")
        };

        /// <summary>Human-readable reasons for every incompatible mod that is loaded.</summary>
        public static List<string> DetectLoaded()
        {
            var found = new List<string>();
            foreach (var (guids, name, singlePlayerOnly, reason) in Known)
            {
                if (singlePlayerOnly && MultiplayerProbe.TogetherInstalled) continue;
                if (IsLoaded(guids, name)) found.Add(name + ": " + reason);
            }
            return found;
        }

        private static bool IsLoaded(string[] guids, string name)
        {
            foreach (string guid in guids)
            {
                if (Chainloader.PluginInfos.ContainsKey(guid)) return true;
            }
            foreach (var info in Chainloader.PluginInfos.Values)
            {
                if (string.Equals(info?.Metadata?.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
