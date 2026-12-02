using System.Collections.Generic;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// QoL Unknown's gameplay switches, read from the game's own Settings store (Settings.settings), never
    /// from QoL's code. List approved by the user (2026-11-29, revised 2026-12-03):
    ///  - interface, video and convenience options are fine for Vanilla, also safespawn (fixes game bugs),
    ///    autosaveonexit and deleteautosaveondeath (QoL saves never continue a seeded run), besttoolefficiency and additionalrecipes;
    ///  - options that change the rules put the run in Modded;
    ///  - skillallocation only counts once a starting STR / RES / INT value is entered (empty = -1, on by default);
    ///  - achievements-with-cheats makes it unranked.
    /// </summary>
    internal static class QolOptions
    {
        public static readonly string[] Modded =
        {
            "qol.game.disableradline",
            "qol.game.disablelineofsight",
            "qol.game.preventcreaturegriefing",
            "qol.game.nanotechrealtime",
            "qol.game.v6ilmenite",
            "qol.game.minigameqol" // easier locks and shorter codes
        };

        /// <summary>Starting skill points of skillallocation; -1 (empty) leaves the character's own.</summary>
        private const string SkillAllocation = "qol.game.skillallocation";
        private static readonly string[] SkillValues = { SkillAllocation + ".str", SkillAllocation + ".res", SkillAllocation + ".int" };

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
            bool skillSwitch = false, skillEntered = false;
            foreach (Setting s in all)
            {
                if (s?.name == SkillAllocation) skillSwitch = IsOn(s);
                else if (s?.name != null && System.Array.IndexOf(SkillValues, s.name) >= 0 && Number(s, out float v) && v >= 0f) skillEntered = true;
                if (s?.name == null || !s.name.StartsWith("qol.", System.StringComparison.Ordinal) || !IsOn(s)) continue;
                if (System.Array.IndexOf(Modded, s.name) >= 0) modded.Add(s.name);
                else if (System.Array.IndexOf(Unranked, s.name) >= 0) unranked.Add(s.name);
            }
            if (skillSwitch && skillEntered) modded.Add(SkillAllocation);
        }

        private static bool Number(Setting s, out float value)
        {
            switch (s)
            {
                case SettingInt i: value = i.value; return true;
                case SettingFloat f: value = f.value; return true;
                default: value = 0f; return false;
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
