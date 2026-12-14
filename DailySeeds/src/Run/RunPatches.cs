using DailySeeds.Net;
using System.Linq;
using System.Collections.Generic;
using DailySeeds.Core;
using DailySeeds.Determinism;
using DailySeeds.Integrity;
using HarmonyLib;

namespace DailySeeds.Run
{
    [HarmonyPatch]
    internal static class RunPatches
    {
        /// <summary>Any StartRun not issued by this mod is a vanilla run: drop an armed seeded run.</summary>
        [HarmonyPatch(typeof(PreRunScript), nameof(PreRunScript.StartRun))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void StartRunPrefix()
        {
            if (RunStarter.InvokingStartRun) return;
            if (RunContext.Pending != null && MultiplayerProbe.LobbyWaiting())
            {
                // Casualties Together: the host launches the armed run from the lobby character select.
                DebugLog.Verbose("StartRun from the multiplayer lobby: the armed seeded run is kept.");
                return;
            }
            if (RunContext.Pending != null) DebugLog.Info("Vanilla run started: armed seeded run dropped.");
            RunContext.DropPending("vanilla run started");
            RunContext.PendingResume = null;
        }

        /// <summary>Resuming a save: remember the seeded run bound to it (activated at world start).</summary>
        [HarmonyPatch(typeof(PreRunScript), nameof(PreRunScript.LoadRun))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void LoadRunPrefix(PreRunScript __instance, string fileName)
        {
            RunContext.DropPending("a save is loaded");
            if (__instance.startedLoading) return;
            RunContext.PendingResumeFile = fileName;
            RunContext.PendingResume = RunStorage.PeekSidecar(fileName);
            if (RunContext.PendingResume != null)
            {
                DebugLog.Info($"Save belongs to seeded run {RunContext.PendingResume.PeriodId}/{RunContext.PendingResume.Difficulty}; it resumes on load.");
                // The run's loadout rules again: CasPrepared dropped them when the game went back to the menu.
                RunRecord resume = RunContext.PendingResume;
                string startHash = resume.LoadoutRulesHash;
                if (!RunStarter.ApplyLoadoutRules(resume, out string error)) DebugLog.Warn(error + " Purchases after loading will not match.");
                else if (resume.LoadoutRules != null && startHash != null && resume.LoadoutRulesHash != startHash)
                    DebugLog.Warn("CasPrepared reports other rules than at the start of the run.");
            }
        }

        [HarmonyPatch(typeof(PreRunScript), nameof(PreRunScript.StartTutorial))]
        [HarmonyPrefix]
        private static void StartTutorialPrefix()
        {
            RunContext.DropPending("tutorial started");
            RunContext.PendingResume = null;
        }

        /// <summary>
        /// The world scene loads: activate the armed (or resumed) seeded run, or make sure none is
        /// active. Done in Awake so the run is active before any Start runs. The tutorial flag is
        /// set inside Awake.
        /// </summary>
        [HarmonyPatch(typeof(WorldGeneration), "Awake")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.First)]
        private static void WorldAwakePostfix(WorldGeneration __instance)
        {
            RunRecord pending = RunContext.Pending;
            RunRecord resume = RunContext.PendingResume;
            string resumeFile = RunContext.PendingResumeFile;
            RunContext.Pending = null;
            RunContext.PendingResume = null;
            RunContext.PendingResumeFile = null;
            RunContext.Clear();

            // Another mod announced its own seed for this world (QoL Unknown's random seeded run).
            bool foreignSeed = ForeignSeedWatcher.Pending;
            string foreignMessage = ForeignSeedWatcher.LastMessage;
            ForeignSeedWatcher.Consume();

            if (__instance.biomeOverride == WorldGeneration.OverrideSceneType.Tutorial)
            {
                if (pending != null || resume != null) DebugLog.Info("Tutorial scene: seeded run not activated.");
                RunContext.Pending = pending;
                RunContext.DropPending("tutorial scene");
                return;
            }

            if (SaveSystem.loadedRun)
            {
                if (resume == null) return;
                RunStorage.ConsumeSidecar(resumeFile);
                resume.SaveLoads++;
                ResumeIntegrity.OnResume(resume);
                if (foreignSeed) MarkForeignSeed(resume, foreignMessage, cancelOnServer: false);
                RunContext.Activate(resume);
                RunContext.InWorld = true;
                RunContext.WorldSceneHandle = __instance.gameObject.scene.handle;
                DebugLog.Info($"Resumed seeded run {resume.PeriodId}/{resume.Difficulty} (load #{resume.SaveLoads}).");
                return;
            }

            if (pending == null) return;
            _foreignSeedMessage = foreignSeed ? foreignMessage ?? "unknown" : null;
            Activate(pending);
            RunContext.WorldSceneHandle = __instance.gameObject.scene.handle;
        }

        /// <summary>
        /// The world will not be the seeded one. A server run that has no layer yet is cancelled (the Daily
        /// attempt comes back) and the run continues offline, unranked; a resumed run is flagged.
        /// </summary>
        /// <summary>Set for the Activate call when another mod announced its own seed for this world.</summary>
        private static string _foreignSeedMessage;

        internal static void MarkForeignSeed(RunRecord record, string message, bool cancelOnServer)
        {
            record.Integrity.SeedOverriddenByMod = true;
            record.Integrity.Notes.Add("seed replaced by another mod: " + message);
            string alert = "QoL Unknown replaced the seed of this run with its own random seed, so this is not the seeded world. ";
            if (cancelOnServer && record.ServerRunId != null)
            {
                ServerClient.Enqueue("cancel", record, $"/v1/runs/{record.ServerRunId}/cancel", new { token = record.ServerToken });
                record.ServerRunId = null;
                record.ServerToken = null;
                record.Offline = true;
                alert += "The run continues offline and unranked; your attempt was given back.";
            }
            else alert += "This run will not be ranked.";
            DebugLog.Warn(alert);
            RunContext.PendingAlert = alert;
        }

        private static void Activate(RunRecord record)
        {
            record.StartedUtc = System.DateTime.UtcNow;
            record.Character = PreRunScript.characterSelected;
            record.Integrity = IntegrityScanner.Scan();
            record.Integrity.CheatsActiveAtStart = SteamManager.disableAchievements;
            if (_foreignSeedMessage != null) MarkForeignSeed(record, _foreignSeedMessage, cancelOnServer: true);
            _foreignSeedMessage = null;
            record.Integrity.HostedMultiplayer = MultiplayerProbe.SessionRunning();
            record.Integrity.MultiplayerDetected = record.Integrity.HostedMultiplayer;
            record.PreparedMods = PreparedModDetector.DetectLoaded();
            record.Subcategory = record.PreparedMods.Count > 0 ? PreparedModDetector.Subcategory : null;
            if (QolOptions.Merge(record.Integrity))
                DebugLog.Warn("QoL Unknown gameplay options on (" + string.Join(", ", record.Integrity.ModdedOptions.Concat(record.Integrity.UnrankedOptions)) +
                              "): this run goes to the Modded leaderboards" + (record.Integrity.UnrankedOptions.Count > 0 ? " and is not ranked." : "."));

            string actual = Difficulty.Detect(WorldGeneration.runSettings, out string mismatch);
            if (actual != record.Difficulty)
            {
                record.Integrity.RunSettingsModified = true;
                record.Integrity.Notes.Add($"settings at world start: {actual ?? "custom"} ({mismatch}), armed as {record.Difficulty}");
                DebugLog.Warn($"Run settings changed after arming ({actual ?? "custom"}: {mismatch}). This run will not be ranked.");
            }

            // Mod world settings (CUCoreLib) must still be the preset values captured when the run was armed.
            if (WorldSettingsProbe.Available)
            {
                record.WorldSettings = WorldSettingsProbe.Snapshot();
                List<string> changed = WorldSettingsProbe.Diff(record.WorldSettingsAtArm, record.WorldSettings);
                if (changed.Count > 0)
                {
                    record.Integrity.RunSettingsModified = true;
                    record.Integrity.Notes.Add("world settings changed after arming: " + string.Join("; ", changed));
                    DebugLog.Warn("Mod world settings changed after arming (" + string.Join("; ", changed) + "). This run will not be ranked.");
                }
                else if (record.WorldSettings.Count > 0)
                    DebugLog.Verbose($"  world settings: {record.WorldSettings.Count}, unchanged since arming");
            }

            RunContext.Activate(record);
            RunContext.InWorld = true;

            if (record.Mode == RunMode.Daily && !record.Integrity.SeedOverriddenByMod) RunStorage.MarkAttempted(record.PeriodId, record.Difficulty);

            DebugLog.Info($"Seeded run started: {record.Mode} {record.PeriodId}, {Difficulty.DisplayName(record.Difficulty)}, seed {record.RunSeed}, character {record.Character}");
            DebugLog.Verbose($"  plugins: {record.Integrity.Plugins.Count} other, harmony owners: {record.Integrity.HarmonyOwners.Count}, " +
                             $"prepared: {(record.PreparedMods.Count > 0 ? string.Join(", ", record.PreparedMods) : "none")}, " +
                             $"multiplayer: {record.Integrity.HostedMultiplayer}, cheats at start: {record.Integrity.CheatsActiveAtStart}");
            if (record.Mode == RunMode.Daily) DebugLog.Verbose($"  daily attempt {record.PeriodId}/{record.Difficulty} consumed");
        }

        /// <summary>The vanilla "save and exit" at the end of a layer.</summary>
        [HarmonyPatch(typeof(WorldGeneration), nameof(WorldGeneration.SaveAndExit))]
        [HarmonyPrefix]
        private static void SaveAndExitPrefix()
        {
            if (RunContext.Active) RunContext.ExitSaveRequested = true;
        }

        /// <summary>
        /// Casualties Together saves a multiplayer game by calling SaveGame again for every player from
        /// inside its own SaveGame prefix. Only the outermost call (all files written) binds the save.
        /// </summary>
        private static int _saveDepth;

        /// <summary>Save slots before the outermost SaveGame: the slot it writes is the new one.</summary>
        private static HashSet<string> _slotsBefore;

        [HarmonyPatch(typeof(SaveSystem), nameof(SaveSystem.SaveGame))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void SaveGamePrefix()
        {
            if (_saveDepth++ == 0) _slotsBefore = RunContext.Active && RunContext.ExitSaveRequested ? RunStorage.SnapshotSlots() : null;
        }

        [HarmonyPatch(typeof(SaveSystem), nameof(SaveSystem.SaveGame))]
        [HarmonyFinalizer]
        private static void SaveGameFinalizer(System.Exception __exception)
        {
            _saveDepth = System.Math.Max(0, _saveDepth - 1);
            if (_saveDepth > 0 || __exception != null || !RunContext.Active) return;
            if (!RunContext.ExitSaveRequested)
            {
                DebugLog.Verbose("SaveGame outside save-and-exit (autosave or another mod's save): the seeded run continues.");
                return;
            }
            RunContext.ExitSaveRequested = false;
            RunContext.Suspending = true;
            ResumeIntegrity.OnSuspend(RunContext.Current);
            RunClock.Flush(); // the run's own time goes into the save
            RunStorage.WriteSidecar(RunContext.Current, _slotsBefore);
            _slotsBefore = null;
        }

        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.EndSequence))]
        [HarmonyPrefix]
        private static void EndSequencePrefix(int type)
        {
            if (RunContext.Active) Plugin.Tracker.OnEndSequence(type);
        }
    }
}
