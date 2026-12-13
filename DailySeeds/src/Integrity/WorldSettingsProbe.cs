using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Per-run world settings registered by mods through CUCoreLib's public WorldSettingsRegistry
    /// (CUCoreLib 1.2+). They live in CUCoreLib, not in the vanilla run settings, so they are checked
    /// separately. Picking a vanilla preset resets them to that preset's defaults; a seeded run must keep
    /// those values. Soft dependency: reflection on public members only, nothing when CUCoreLib is absent.
    /// </summary>
    internal static class WorldSettingsProbe
    {
        private const string RegistryType = "CUCoreLib.Registries.WorldSettingsRegistry";

        private static bool _resolved;
        private static PropertyInfo _settings;
        private static MethodInfo _get;

        public static bool Available
        {
            get
            {
                Resolve();
                return _settings != null && _get != null;
            }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            // Not AccessTools.TypeByName: it logs a warning on every install without CUCoreLib.
            Type t = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    t = asm.GetType(RegistryType, false);
                }
                catch
                {
                    // dynamic or broken assembly
                }
                if (t != null) break;
            }
            if (t == null) return;
            _settings = t.GetProperty("Settings", BindingFlags.Public | BindingFlags.Static);
            _get = t.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == "Get" && !m.IsGenericMethod && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string));
        }

        public sealed class Entry
        {
            public string Id;
            public string Name;
            public string Value;
            public string Default;
        }

        /// <summary>Every registered world setting with its current value (empty without CUCoreLib 1.2+).</summary>
        public static List<Entry> Describe()
        {
            var list = new List<Entry>();
            if (!Available) return list;
            try
            {
                foreach (object def in (IEnumerable)_settings.GetValue(null))
                {
                    Type dt = def.GetType();
                    string id = dt.GetProperty("Id")?.GetValue(def) as string;
                    if (id == null) continue;
                    list.Add(new Entry
                    {
                        Id = id,
                        Name = dt.GetProperty("Name")?.GetValue(def) as string,
                        Value = Format(_get.Invoke(null, new object[] { id })),
                        Default = Format(dt.GetProperty("DefaultValue")?.GetValue(def))
                    });
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Could not read CUCoreLib world settings: " + ex.Message);
            }
            return list;
        }

        /// <summary>Current values by id.</summary>
        public static Dictionary<string, string> Snapshot() => Describe().ToDictionary(e => e.Id, e => e.Value, StringComparer.Ordinal);

        /// <summary>Settings whose value differs from <paramref name="expected"/>, as "id: old -> new".</summary>
        public static List<string> Diff(Dictionary<string, string> expected, Dictionary<string, string> now)
        {
            var diffs = new List<string>();
            if (expected == null || now == null) return diffs;
            foreach (var kv in now)
            {
                expected.TryGetValue(kv.Key, out string before);
                if (before != kv.Value) diffs.Add($"{kv.Key}: {before ?? "-"} -> {kv.Value}");
            }
            foreach (string id in expected.Keys.Where(k => !now.ContainsKey(k))) diffs.Add($"{id}: removed");
            return diffs;
        }

        private static string Format(object v)
        {
            if (v == null) return "null";
            if (v is float f) return f.ToString("R", CultureInfo.InvariantCulture);
            if (v is double d) return d.ToString("R", CultureInfo.InvariantCulture);
            if (v is bool b) return b ? "true" : "false";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }
}
