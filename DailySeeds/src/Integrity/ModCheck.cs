using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using DailySeeds.Core;
using DailySeeds.Net;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DailySeeds.Integrity
{
    /// <summary>Leaderboard class of one mod, from the server's mod registry.</summary>
    internal enum ModClass
    {
        Vanilla,
        Prepared,
        Modded,
        Banned,
        NotReviewed // not in the registry yet: counts as Modded
    }

    /// <summary>Category the current mod list puts a run in (same rules as the server's categorise()).</summary>
    internal enum BuildCategory
    {
        Checking,
        NoServer,
        Vanilla,
        Prepared,
        Modded,
        Banned
    }

    internal sealed class ModLine
    {
        public string Guid, Name, Version, Location, Note;
        public ModClass Class;
        public PluginInfo Info; // null for a mod Daily Seeds disabled (not loaded)
        public bool Self, Required;
        public bool Core; // Daily Seeds and the mods it is built around: listed last, dimmed, no feedback
        public bool DisabledPending; // renamed (or queued), still loaded until the game restarts
        public bool DisabledNow; // renamed and not loaded
    }

    /// <summary>
    /// Downloads the public mod registry (GET /v1/mods) and classifies the installed mods with it. Nothing
    /// about the player is sent: the check runs locally, the server only decides again when a run starts.
    /// </summary>
    internal static class ModCheck
    {
        private sealed class Entry
        {
            public string Name, Category, Note;
        }

        private static readonly Dictionary<string, Entry> Registry = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private static readonly HashSet<string> RequiredGuids = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Base mods besides the required ones: Casualties Together and CUCoreLib.</summary>
        private static readonly HashSet<string> CoreGuids = new HashSet<string>(StringComparer.Ordinal) { "CasualtiesMP", "net.cucorelib" };

        private static bool _loading;
        private static float _fetchedAt = -1f;
        private const float CacheSeconds = 300f;

        public static bool Loaded { get; private set; }
        public static string Error { get; private set; }

        /// <summary>Raised on the main thread when the registry arrives or fails.</summary>
        public static event Action Changed;

        public static void Refresh(bool force = false)
        {
            if (!ServerClient.Enabled || ServerClient.Instance == null)
            {
                Error = "Server disabled in the config (Server.Enabled).";
                return;
            }
            if (_loading || (!force && Loaded && Time.unscaledTime - _fetchedAt < CacheSeconds)) return;
            _loading = true;
            ServerClient.Instance.Get("/v1/mods", res =>
            {
                _loading = false;
                if (!res.Ok)
                {
                    Error = res.Unreachable ? "Leaderboard server unreachable." : "Mod list error: " + res.Message;
                    Changed?.Invoke();
                    return;
                }
                Registry.Clear();
                RequiredGuids.Clear();
                if (res.Body["mods"] is JArray mods)
                    foreach (JToken m in mods)
                    {
                        string guid = m.Value<string>("guid");
                        if (!string.IsNullOrEmpty(guid))
                            Registry[guid] = new Entry { Name = m.Value<string>("name"), Category = m.Value<string>("category"), Note = m.Value<string>("note") };
                    }
                if (res.Body["required"] is JArray req)
                    foreach (string g in req.Values<string>()) RequiredGuids.Add(g);
                Loaded = true;
                Error = null;
                _fetchedAt = Time.unscaledTime;
                DebugLog.Verbose($"Mod registry: {Registry.Count} mods.");
                Changed?.Invoke();
            });
            // Loadout rules of the current periods, so a Prepared player sees them before starting.
            ServerClient.Instance.Get("/v1/loadout", res =>
            {
                if (!res.Ok || !(res.Body["periods"] is JObject periods)) return;
                LoadoutRules.Clear();
                foreach (JProperty p in periods.Properties())
                {
                    var r = p.Value as JObject;
                    LoadoutRules[p.Name] = r == null
                        ? "CasPrepared's default rules (budget 100)"
                        : $"{r.Value<string>("name")}: budget {r.Value<int>("budget")}" +
                          (r.Value<bool>("allowOnly") ? $", only {(r["prices"] as JObject)?.Count ?? 0} items" : "") +
                          (r.Value<string>("provider") == "none" ? ", no items" : "");
                }
                Changed?.Invoke();
            });
        }

        /// <summary>Period id -> one-line summary of its loadout rules (current Daily and Weekly).</summary>
        public static readonly Dictionary<string, string> LoadoutRules = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Loaded plugins, plus mods Daily Seeds disabled that are no longer loaded.</summary>
        public static List<ModLine> Lines()
        {
            var lines = new List<ModLine>();
            foreach (PluginInfo info in Chainloader.PluginInfos.Values)
            {
                if (info?.Metadata == null) continue;
                var line = new ModLine
                {
                    Guid = info.Metadata.GUID,
                    Name = info.Metadata.Name,
                    Version = info.Metadata.Version?.ToString(),
                    Location = info.Location,
                    Info = info,
                    Self = info.Metadata.GUID == ModInfo.Guid,
                    DisabledPending = ModToggle.IsMarked(info.Location)
                };
                Classify(line);
                lines.Add(line);
            }
            foreach (ModToggle.Record r in ModToggle.Records)
            {
                if (lines.Any(l => l.Guid == r.Guid) || !ModToggle.IsRenamed(r)) continue;
                var line = new ModLine { Guid = r.Guid, Name = r.Name, Version = r.Version, Location = r.Original, DisabledNow = true };
                Classify(line);
                lines.Add(line);
            }
            return lines.OrderBy(l => l.Core).ThenByDescending(l => Severity(l.Class)).ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void Classify(ModLine line)
        {
            line.Required = RequiredGuids.Contains(line.Guid) || line.Guid == QolSeedProbe.Guid;
            line.Core = line.Self || line.Required || CoreGuids.Contains(line.Guid);
            if (line.Self)
            {
                line.Class = ModClass.Vanilla;
                line.Note = "This mod.";
                return;
            }
            if (!Registry.TryGetValue(line.Guid, out Entry e))
            {
                line.Class = ModClass.NotReviewed;
                return;
            }
            line.Note = e.Note;
            switch (e.Category)
            {
                case "vanilla": line.Class = ModClass.Vanilla; break;
                case "prepared": line.Class = ModClass.Prepared; break;
                case "banned": line.Class = ModClass.Banned; break;
                default: line.Class = ModClass.Modded; break;
            }
        }

        private static int Severity(ModClass c) =>
            c == ModClass.Banned ? 4 : c == ModClass.NotReviewed ? 3 : c == ModClass.Modded ? 2 : c == ModClass.Prepared ? 1 : 0;

        /// <summary>Category of the loaded mods and QoL options right now (mods disabled but still loaded count).</summary>
        public static BuildCategory Category(List<ModLine> lines, out List<string> moddedOptions, out List<string> unrankedOptions)
        {
            QolOptions.Enabled(out moddedOptions, out unrankedOptions);
            if (!Loaded) return Error != null ? BuildCategory.NoServer : BuildCategory.Checking;
            var loaded = lines.Where(l => !l.DisabledNow).ToList();
            if (unrankedOptions.Count > 0 || loaded.Any(l => l.Class == ModClass.Banned) || IncompatibleMods.DetectLoaded().Count > 0)
                return BuildCategory.Banned;
            if (moddedOptions.Count > 0 || loaded.Any(l => l.Class == ModClass.Modded || l.Class == ModClass.NotReviewed))
                return BuildCategory.Modded;
            return loaded.Any(l => l.Class == ModClass.Prepared) ? BuildCategory.Prepared : BuildCategory.Vanilla;
        }
    }
}
