using System.Collections.Generic;
using System.Linq;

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
            "qol.game.minigameqol" // easier locks and shorter codes
        };

        /// <summary>
        /// Options that change world generation (v6ilmenite adds the alpha versions' ilmenite blocks): the seed would
        /// no longer give everyone the same world. A seeded run cannot start with them, and one switched on during a run
        /// makes it unranked (decided by the user, 2026-12-13).
        /// </summary>
        public static readonly string[] WorldGeneration =
        {
            "qol.game.v6ilmenite"
        };

        /// <summary>Labels of the world-generation options switched on now (empty when none or no QoL).</summary>
        public static List<string> WorldGenerationOn()
        {
            Enabled(out _, out List<string> unranked);
            return unranked.Where(o => System.Array.IndexOf(WorldGeneration, o) >= 0).Select(o => Labels[o]).ToList();
        }

        /// <summary>Starting skill points of skillallocation; -1 (empty) leaves the character's own.</summary>
        private const string SkillAllocation = "qol.game.skillallocation";
        private static readonly string[] SkillValues = { SkillAllocation + ".str", SkillAllocation + ".res", SkillAllocation + ".int" };

        public static readonly string[] Unranked =
        {
            "qol.game.achievementswithcheats",
            "qol.game.v6ilmenite"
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

        // ---- mod panel: list and auto-adjust ----

        private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
        {
            { "qol.game.disableradline", "Disable radiation line" },
            { "qol.game.disablelineofsight", "Disable line of sight" },
            { "qol.game.preventcreaturegriefing", "Prevent creature griefing" },
            { "qol.game.nanotechrealtime", "Nanotech in real time" },
            { "qol.game.v6ilmenite", "V6 ilmenite generation" },
            { "qol.game.minigameqol", "Minigame QoL (easier locks, shorter codes)" },
            { SkillAllocation, "Starting skill points (STR / RES / INT)" },
            { "qol.game.achievementswithcheats", "Achievements with cheats" }
        };

        public sealed class Rule
        {
            public string Name, Label;
            public bool On, Unranked;
        }

        /// <summary>Every QoL option that changes the category, with its state (empty when QoL is not installed).</summary>
        public static List<Rule> Rules()
        {
            var rules = new List<Rule>();
            if (Settings.settings == null || !Settings.settings.Exists(s => s?.name != null && s.name.StartsWith("qol.", System.StringComparison.Ordinal)))
                return rules;
            Enabled(out List<string> modded, out List<string> unranked);
            foreach (string name in Unranked)
                rules.Add(new Rule { Name = name, Label = Labels[name], On = unranked.Contains(name), Unranked = true });
            foreach (string name in Modded)
                rules.Add(new Rule { Name = name, Label = Labels[name], On = modded.Contains(name) });
            rules.Add(new Rule { Name = SkillAllocation, Label = Labels[SkillAllocation], On = modded.Contains(SkillAllocation) });
            return rules;
        }

        private sealed class Saved
        {
            public string Name, Value;
        }

        private static string SavedPath => System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "DailySeeds", "qol-options.json");

        /// <summary>
        /// Switches the given options off (skill allocation: clears the entered values) and saves the game settings.
        /// The previous values are kept for <see cref="Restore"/>. Returns the labels of what changed.
        /// </summary>
        public static List<string> TurnOff(IEnumerable<string> names)
        {
            var changed = new List<string>();
            List<Saved> saved = LoadSaved();
            foreach (string name in names)
            {
                IEnumerable<string> targets = name == SkillAllocation ? SkillValues : new[] { name };
                bool any = false;
                foreach (string target in targets)
                {
                    Setting s = Settings.settings?.Find(x => x?.name == target);
                    if (s == null) continue;
                    object off = name == SkillAllocation ? -1 : OffValue(s);
                    if (off == null || Equals(Convert(s, s.GetValue()), Convert(s, off))) continue;
                    if (!saved.Exists(x => x.Name == target)) saved.Add(new Saved { Name = target, Value = System.Convert.ToString(s.GetValue(), System.Globalization.CultureInfo.InvariantCulture) });
                    s.SetValue(Convert(s, off));
                    s.Apply();
                    any = true;
                }
                if (any) changed.Add(Labels.TryGetValue(name, out string label) ? label : name);
            }
            if (changed.Count > 0)
            {
                Settings.SaveSettings();
                WriteSaved(saved);
                Core.DebugLog.Info("QoL Unknown options turned off: " + string.Join(", ", changed));
            }
            return changed;
        }

        public static bool HasSaved => LoadSaved().Count > 0;

        /// <summary>Puts back the values <see cref="TurnOff"/> changed. Returns how many were restored.</summary>
        public static int Restore()
        {
            List<Saved> saved = LoadSaved();
            int n = 0;
            foreach (Saved v in saved)
            {
                Setting s = Settings.settings?.Find(x => x?.name == v.Name);
                if (s == null) continue;
                try
                {
                    s.SetValue(Convert(s, v.Value));
                    s.Apply();
                    n++;
                }
                catch (System.Exception e)
                {
                    Core.DebugLog.Warn($"Could not restore QoL option {v.Name}: {e.Message}");
                }
            }
            if (n > 0) Settings.SaveSettings();
            WriteSaved(new List<Saved>());
            return n;
        }

        private static object OffValue(Setting s)
        {
            switch (s)
            {
                case SettingBool _: return false;
                case SettingInt _: return 0;
                case SettingDropdown _: return 0;
                case SettingFloat _: return 0f;
                default: return null;
            }
        }

        /// <summary>A value in the type the setting stores.</summary>
        private static object Convert(Setting s, object value)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            switch (s)
            {
                case SettingBool _: return System.Convert.ToBoolean(value, c);
                case SettingInt _:
                case SettingDropdown _: return System.Convert.ToInt32(value, c);
                case SettingFloat _: return System.Convert.ToSingle(value, c);
                default: return value;
            }
        }

        private static List<Saved> LoadSaved()
        {
            try
            {
                return System.IO.File.Exists(SavedPath)
                    ? Newtonsoft.Json.JsonConvert.DeserializeObject<List<Saved>>(System.IO.File.ReadAllText(SavedPath)) ?? new List<Saved>()
                    : new List<Saved>();
            }
            catch
            {
                return new List<Saved>();
            }
        }

        private static void WriteSaved(List<Saved> saved)
        {
            try
            {
                if (saved.Count == 0)
                {
                    if (System.IO.File.Exists(SavedPath)) System.IO.File.Delete(SavedPath);
                    return;
                }
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SavedPath));
                System.IO.File.WriteAllText(SavedPath, Newtonsoft.Json.JsonConvert.SerializeObject(saved, Newtonsoft.Json.Formatting.Indented));
            }
            catch (System.Exception e)
            {
                Core.DebugLog.Warn("Could not save the previous QoL option values: " + e.Message);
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
