using System;
using System.Collections.Generic;
using System.Linq;
using DailySeeds.Core;
using DailySeeds.Determinism;
using DailySeeds.Integrity;
using DailySeeds.Run;
using HarmonyLib;

namespace DailySeeds.UI
{
    /// <summary>
    /// "dr" console command for testing: state, seeds, fingerprints and resetting local attempts.
    /// It never calls the game's cheat check, so using it does not disable achievements.
    /// </summary>
    [HarmonyPatch]
    internal static class DebugCommands
    {
        private const string Name = "dr";

        private static readonly (string sub, string help)[] Subs =
        {
            ("help", "List the subcommands."),
            ("status", "Current period, menu difficulty, armed and active seeded run."),
            ("seed", "Run seed and current layer seed."),
            ("hash", "Tile hash of the current world right now."),
            ("layers", "Fingerprints and stage hashes of the layers of the active run."),
            ("attempts", "List the local daily attempts."),
            ("reset", "reset daily | reset all: forget local daily attempts (today / everything)."),
            ("cancel", "Drop an armed seeded run that has not started yet."),
            ("qol", "QoL Unknown: every qol.* game setting with its value, and its seeded-run state."),
            ("world", "Mod world settings registered through CUCoreLib, with current and default values."),
            ("patches", "patches [owner|all]: Harmony patches on world generation (default: QoL Unknown's), with their kind."),
            ("override", "override <text> | off: seed override for offline test runs (same text = same worlds); no value shows it."),
            ("menu", "menu open | layers | edit | reset: seeded-run screen and the panorama button placement."),
            ("vitals", "Damage, sleep, meals and drinks counted in this seeded run, and per layer."),
            ("gui", "Other mods' IMGUI elements that block the Daily Seeds menu now, with the mod that drew them."),
            ("verbose", "verbose on|off: detailed trace in the console and log."),
            ("console", "console on|off: mirror the mod's messages to this console.")
        };

        [HarmonyPatch(typeof(ConsoleScript), nameof(ConsoleScript.RegisterAllCommands))]
        [HarmonyPostfix]
        private static void RegisterPostfix() => Register();

        public static void Register()
        {
            if (ConsoleScript.SearchExact(Name) != null) return;
            var fill = new Dictionary<int, List<string>>
            {
                [0] = Subs.Select(s => s.sub).ToList(),
                [1] = new List<string> { "daily", "all", "on", "off", "open", "layers", "edit", "reset", "qol", "test1" }
            };
            ConsoleScript.Commands.Add(new Command(Name, "Daily Seeds debug commands. 'dr help' lists them.", Execute, fill,
                ("subcommand", "help, status, seed, hash, layers, attempts, reset, cancel, menu, verbose, console"),
                ("value", "Argument of the subcommand.")));
        }

        private static void Execute(string[] args)
        {
            string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "help";
            string value = args.Length > 2 ? args[2].ToLowerInvariant() : null;
            string raw = args.Length > 2 ? string.Join(" ", args.Skip(2)) : null;
            switch (sub)
            {
                case "help":
                    foreach (var s in Subs) DebugLog.Reply($"dr {s.sub} - {s.help}");
                    break;
                case "status":
                    Status();
                    break;
                case "seed":
                    if (!RunContext.Active)
                    {
                        DebugLog.Reply("No active seeded run.");
                        break;
                    }
                    DebugLog.Reply($"run seed {RunContext.Current.RunSeed}, layer seed {SeedMath.ToHex(RunContext.LayerSeed)}");
                    break;
                case "hash":
                    DebugLog.Reply(WorldGeneration.world != null
                        ? $"blocks={WorldFingerprint.HashBlocks(WorldGeneration.world)} fluid={WorldFingerprint.HashFluid()}"
                        : "No world loaded.");
                    break;
                case "layers":
                    Layers();
                    break;
                case "attempts":
                    List<string> attempts = RunStorage.ListAttempts();
                    DebugLog.Reply(attempts.Count == 0 ? "No daily attempts recorded." : "Attempts: " + string.Join(", ", attempts));
                    break;
                case "reset":
                    Reset(value);
                    break;
                case "menu":
                    Menu(value);
                    break;
                case "world":
                    if (!WorldSettingsProbe.Available)
                    {
                        DebugLog.Reply("No CUCoreLib world settings (CUCoreLib 1.2+ not installed).");
                        break;
                    }
                    var entries = WorldSettingsProbe.Describe();
                    DebugLog.Reply($"World settings: {entries.Count}");
                    foreach (var e in entries) DebugLog.Reply($"  {e.Id} = {e.Value} (default {e.Default}) {e.Name}");
                    break;
                case "qol":
                    Qol();
                    break;
                case "patches":
                    Patches(value ?? "qol");
                    break;
                case "override":
                    Override(raw);
                    break;
                case "cancel":
                    if (RunContext.Pending == null) DebugLog.Reply("Nothing armed.");
                    else RunStarter.Cancel();
                    break;
                case "vitals":
                    Vitals();
                    break;
                case "gui":
                    ForeignGui.DumpNextFrame();
                    break;
                case "verbose":
                    Toggle(Plugin.VerboseLog, value, "Verbose log");
                    break;
                case "console":
                    Toggle(Plugin.ConsoleOutput, value, "Console output");
                    break;
                default:
                    DebugLog.Reply($"Unknown subcommand '{sub}'. Try 'dr help'.");
                    break;
            }
        }

        private static void Vitals()
        {
            if (!RunContext.Active)
            {
                DebugLog.Reply("No active seeded run.");
                return;
            }
            RunRecord r = RunContext.Current;
            DebugLog.Reply("Run: " + Describe(r.Vitals));
            foreach (LayerEntry l in r.Layers)
                DebugLog.Reply($"  reached layer {l.BiomeDepth}{(l.ArrivedByPod ? " (drill pod)" : "")} at {l.GameTime / 60f:0.0} min: " + Describe(l.Vitals));
        }

        private static string Describe(VitalsTotals v)
        {
            if (v == null) return "-";
            return $"hits {v.Hits} (damage {v.Damage:0}), bones {v.BonesBroken}, limbs lost {v.LimbsLost}, " +
                   $"sleeps {v.Sleeps} ({v.SleepGameSeconds / 3600f:0.0} h), meals {v.Meals} ({v.FoodEaten:0}), drinks {v.Drinks} ({v.WaterDrunk:0})";
        }

        private static void Qol()
        {
            DebugLog.Reply(QolSeedProbe.TryRead(out bool seeded, out long seed)
                ? $"QoL seed state: seeded={seeded}, seed={seed}"
                : "QoL seed state: not readable (QoL not loaded?)");
            int n = 0;
            foreach (Setting s in Settings.settings ?? new List<Setting>())
            {
                if (s?.name == null || !s.name.StartsWith("qol.", StringComparison.Ordinal)) continue;
                string v;
                switch (s)
                {
                    case SettingBool b: v = b.value.ToString(); break;
                    case SettingInt i: v = i.value.ToString(); break;
                    case SettingDropdown d: v = d.value.ToString(); break;
                    case SettingFloat f: v = f.value.ToString(System.Globalization.CultureInfo.InvariantCulture); break;
                    default: v = "(" + s.GetType().Name + ")"; break;
                }
                DebugLog.Reply($"  {s.name} = {v}");
                n++;
            }
            DebugLog.Reply($"QoL settings: {n}");
        }

        private static void Status()
        {
            DateTime now = DateTime.UtcNow;
            DebugLog.Reply($"Daily {SeedSchedule.ForInstant(RunMode.Daily, now).Id}, Weekly {SeedSchedule.ForInstant(RunMode.Weekly, now).Id} (UTC {now:yyyy-MM-dd HH:mm})");
            DebugLog.Reply($"Server: {(Net.ServerClient.Enabled ? Plugin.ServerUrl.Value : "disabled")}, unsent messages {Net.ServerClient.Pending}, " +
                           $"Steam {(Net.SteamTicket.Available ? "ok" : "not running")}" +
                           (RunContext.Current != null ? $", run {(RunContext.Current.Offline ? "offline" : RunContext.Current.ServerRunId)}" : "") +
                           (RunContext.Pending != null ? $", armed {(RunContext.Pending.Offline ? "offline" : RunContext.Pending.ServerRunId)}" : ""));
            if (PreRunScript.instance != null)
            {
                string d = RunStarter.MenuDifficulty(out string mismatch);
                DebugLog.Reply("Menu difficulty: " + (d != null ? $"{Difficulty.DisplayName(d)} ({d})" : "custom - " + mismatch));
            }
            DebugLog.Reply($"Multiplayer: installed={MultiplayerProbe.TogetherInstalled}, session={MultiplayerProbe.SessionRunning()}, client={MultiplayerProbe.IsClientInSession()}");
            List<string> incompatible = IncompatibleMods.DetectLoaded();
            DebugLog.Reply("Incompatible mods: " + (incompatible.Count > 0 ? string.Join("; ", incompatible) : "none"));
            List<string> prepared = PreparedModDetector.DetectLoaded();
            DebugLog.Reply("Prepared mods: " + (prepared.Count > 0 ? string.Join(", ", prepared) : "none"));
            if (RunContext.Pending != null)
                DebugLog.Reply($"Armed: {RunContext.Pending.Mode} {RunContext.Pending.PeriodId}/{RunContext.Pending.Difficulty}, seed {RunContext.Pending.RunSeed}");
            if (RunContext.PendingResume != null)
                DebugLog.Reply($"Resume pending: {RunContext.PendingResume.PeriodId}/{RunContext.PendingResume.Difficulty}");
            if (!RunContext.Active)
            {
                DebugLog.Reply("Active: none");
                return;
            }
            RunRecord r = RunContext.Current;
            DebugLog.Reply($"Active: {r.Mode} {r.PeriodId}/{r.Difficulty}, seed {r.RunSeed}, layers {r.Layers.Count}, max depth {r.MaxDepthMeters:0} m, outcome {r.Outcome}");
            DebugLog.Reply($"Flags: MP={r.Integrity.MultiplayerDetected} cheats={r.Integrity.CheatsUsed} settingsModified={r.Integrity.RunSettingsModified} subcategory={r.Subcategory ?? "-"}");
            DebugLog.Reply($"Saves: suspends={r.Suspends} loads={r.SaveLoads} modsChanged={r.Integrity.ModsChangedOnResume} afterPeriodEnd={r.Integrity.ResumedAfterPeriodEnd} restoredCopy={r.Integrity.SaveRestoreSuspected}");
            foreach (ResumeEntry e in r.Resumes)
                DebugLog.Reply($"    resume {e.Utc:yyyy-MM-dd HH:mm} #{e.Suspends}: " + (e.Notes.Count == 0 ? "ok" : string.Join("; ", e.Notes)));
        }

        /// <summary>
        /// Harmony patches on WorldGeneration (and its iterator classes) whose owner contains <paramref name="filter"/>:
        /// what another mod changes in world generation, from Harmony's own records of the loaded patches.
        /// </summary>
        private static void Patches(string filter)
        {
            bool all = filter == "all";
            int n = 0;
            foreach (System.Reflection.MethodBase m in Harmony.GetAllPatchedMethods().OrderBy(x => x.DeclaringType?.FullName).ThenBy(x => x.Name))
            {
                Type t = m.DeclaringType;
                if (t != typeof(WorldGeneration) && t?.DeclaringType != typeof(WorldGeneration)) continue;
                HarmonyLib.Patches info = Harmony.GetPatchInfo(m);
                if (info == null) continue;
                string target = (t == typeof(WorldGeneration) ? "WorldGeneration" : "WorldGeneration+" + t.Name) + "." + m.Name;
                foreach (var (kind, list) in new[] { ("prefix", info.Prefixes), ("postfix", info.Postfixes), ("transpiler", info.Transpilers), ("finalizer", info.Finalizers) })
                    foreach (Patch p in list)
                    {
                        if (!all && p.owner.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        DebugLog.Reply($"{target}: {kind} {p.owner} -> {p.PatchMethod.DeclaringType?.FullName}.{p.PatchMethod.Name} (priority {p.priority})");
                        n++;
                    }
            }
            DebugLog.Reply($"{n} patch(es) on world generation" + (all ? "." : $" from owners matching '{filter}'."));
        }

        /// <summary>Debug.SeedOverride from the console (saved in the config like any setting).</summary>
        private static void Override(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                DebugLog.Reply(string.IsNullOrEmpty(Plugin.SeedOverride.Value)
                    ? "Seed override off: runs use the period's seed."
                    : $"Seed override '{Plugin.SeedOverride.Value}': offline test runs, same text = same worlds. 'dr override off' to stop.");
                return;
            }
            Plugin.SeedOverride.Value = text.Trim().Equals("off", StringComparison.OrdinalIgnoreCase) ? "" : text.Trim();
            DebugLog.Reply(string.IsNullOrEmpty(Plugin.SeedOverride.Value)
                ? "Seed override off."
                : $"Seed override set to '{Plugin.SeedOverride.Value}'. The next seeded run starts offline on it.");
        }

        private static void Layers()
        {
            if (!RunContext.Active || RunContext.Current.Layers.Count == 0)
            {
                DebugLog.Reply("No layers recorded.");
                return;
            }
            foreach (LayerEntry l in RunContext.Current.Layers)
            {
                DebugLog.Reply($"L{l.BiomeDepth} seed={l.LayerSeed} blocks={l.BlocksHash} entities={l.EntitiesHash} names={l.EntityNamesHash} ({l.EntityCount})");
                foreach (string stage in l.Stages) DebugLog.Reply("    " + stage);
            }
        }

        private static void Reset(string scope)
        {
            int removed;
            switch (scope)
            {
                case "daily":
                    removed = RunStorage.ResetAttempts(SeedSchedule.Current(RunMode.Daily).Id + "/");
                    DebugLog.Info($"Reset today's daily attempts ({removed} removed).");
                    break;
                case "all":
                    removed = RunStorage.ResetAttempts(null);
                    DebugLog.Info($"Reset all daily attempts ({removed} removed).");
                    break;
                default:
                    DebugLog.Reply("Usage: dr reset daily | dr reset all");
                    break;
            }
        }

        private static void Toggle(BepInEx.Configuration.ConfigEntry<bool> entry, string value, string label)
        {
            if (value == "on") entry.Value = true;
            else if (value == "off") entry.Value = false;
            else if (value != null)
            {
                DebugLog.Reply("Use on or off.");
                return;
            }
            DebugLog.Reply(label + ": " + (entry.Value ? "ON" : "OFF"));
        }

        private static void Menu(string value)
        {
            switch (value)
            {
                case "open":
                    if (SeedMenuScreen.Instance == null) DebugLog.Reply("Open the main menu first.");
                    else SeedMenuScreen.Open();
                    break;
                case "layers":
                    SeedMenuButton.DumpLayers();
                    break;
                case "edit":
                    SeedMenuButton.ToggleEdit();
                    break;
                case "reset":
                    SeedMenuButton.ResetPlacement();
                    break;
                default:
                    DebugLog.Reply("dr menu open | layers | edit | reset");
                    break;
            }
        }
    }
}
