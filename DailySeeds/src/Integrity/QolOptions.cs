using System.Collections.Generic;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// QoL Unknown's gameplay switches, read from the game's own Settings store (Settings.settings), never
    /// from QoL's code. List approved by the user (2026-11-29):
    ///  - interface, video and convenience options are fine for Vanilla;
    ///  - options that change the rules put the run in Modded;
    ///  - achievements-with-cheats makes it unranked.
    /// </summary>
    internal static class QolOptions
    {
        public static readonly string[] Modded =
        {
            "qol.game.disableradline",
            "qol.game.disablelineofsight",
            "qol.game.skillallocation",
            "qol.game.additionalrecipes",
            "qol.game.besttoolefficiency",
            "qol.game.preventcreaturegriefing",
            "qol.game.nanotechrealtime",
            "qol.game.v6ilmenite",
            "qol.game.safespawn",
            "qol.game.minigameqol",
            "qol.game.autosaveonexit",
            "qol.game.deleteautosaveondeath"
        };

        public static readonly string[] Unranked =
        {
            "qol.game.achievementswithcheats"
        };

        /// <summary>Listed options that are switched on now (empty when QoL is not installed).</summary>
        public static void Enabled(out List<string> modded, out List<string> unranked)
        {
            modded = new List<string>();
            unranked = new List<string>();
            List<Setting> all = Settings.settings;
            if (all == null) return;
            foreach (Setting s in all)
            {
                if (s?.name == null || !s.name.StartsWith("qol.", System.StringComparison.Ordinal) || !IsOn(s)) continue;
                if (System.Array.IndexOf(Modded, s.name) >= 0) modded.Add(s.name);
                else if (System.Array.IndexOf(Unranked, s.name) >= 0) unranked.Add(s.name);
            }
        }

        /// <summary>A switch is on when true; a numeric or dropdown option when not 0 (0 = off, e.g. preventcreaturegriefing).</summary>
        private static bool IsOn(Setting s)
        {
            switch (s)
            {
                case SettingBool b: return b.value;
                case SettingInt i: return i.value != 0;
                case SettingDropdown d: return d.value != 0;
                case SettingFloat f: return f.value != 0f;
                default: return false;
            }
        }

        /// <summary>Adds the options switched on now to the report (kept for the whole run). True if something new was seen.</summary>
        public static bool Merge(Core.IntegrityReport integrity)
        {
            Enabled(out List<string> modded, out List<string> unranked);
            bool changed = false;
            foreach (string m in modded)
                if (!integrity.ModdedOptions.Contains(m)) { integrity.ModdedOptions.Add(m); changed = true; }
            foreach (string u in unranked)
                if (!integrity.UnrankedOptions.Contains(u)) { integrity.UnrankedOptions.Add(u); changed = true; }
            return changed;
        }
    }
}
