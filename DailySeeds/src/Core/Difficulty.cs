using System;
using System.Collections.Generic;

namespace DailySeeds.Core
{
    /// <summary>
    /// Difficulty = one of the game's run-setting presets (normal = "Tough", relaxed, paradise,
    /// desolate, unchipped, endless). Each difficulty is its own leaderboard and gets its own seed, so
    /// playing one difficulty does not reveal the map of another. Custom settings are not ranked.
    /// </summary>
    internal static class Difficulty
    {
        /// <summary>
        /// Returns the preset whose values match <paramref name="settings"/> exactly (preset values
        /// applied over "normal", like PreRunScript.ApplyPreset does), or null for custom settings.
        /// </summary>
        public static string Detect(Dictionary<string, object> settings, out string mismatch)
        {
            mismatch = null;
            if (settings == null)
            {
                mismatch = "no run settings";
                return null;
            }

            Dictionary<string, object> normal = RunSettings.GetPreset("normal").presetValues;
            string firstMismatch = null;
            foreach (RunSettingsPreset preset in RunSettings.presets)
            {
                var expected = new Dictionary<string, object>(normal);
                foreach (var kv in preset.presetValues) expected[kv.Key] = kv.Value;

                string diff = FirstDifference(settings, expected);
                if (diff == null) return preset.presetName;
                if (preset.presetName == "normal") firstMismatch = diff;
            }
            mismatch = firstMismatch;
            return null;
        }

        public static string Detect(Dictionary<string, object> settings) => Detect(settings, out _);

        /// <summary>Localised preset name as shown on the run-settings screen ("normal" shows as "Tough").</summary>
        public static string DisplayName(string preset)
        {
            if (string.IsNullOrEmpty(preset)) return "Custom";
            try
            {
                string name = Locale.GetOther("preset" + preset);
                if (!string.IsNullOrEmpty(name) && !name.StartsWith("preset", StringComparison.Ordinal)) return name;
            }
            catch (Exception)
            {
                // Locale not loaded yet.
            }
            return char.ToUpperInvariant(preset[0]) + preset.Substring(1);
        }

        private static string FirstDifference(Dictionary<string, object> actual, Dictionary<string, object> expected)
        {
            foreach (var kv in expected)
            {
                if (!actual.TryGetValue(kv.Key, out object value) || !ValuesEqual(value, kv.Value))
                    return kv.Key + "=" + (value ?? "missing") + " (expected " + kv.Value + ")";
            }
            foreach (string key in actual.Keys)
            {
                if (!expected.ContainsKey(key)) return "extra setting " + key;
            }
            return null;
        }

        private static bool ValuesEqual(object a, object b)
        {
            if (a == null || b == null) return a == b;
            if (a is float fa && b is float fb) return Math.Abs(fa - fb) < 1e-5f;
            return a.Equals(b) || a.ToString() == b.ToString();
        }
    }
}
