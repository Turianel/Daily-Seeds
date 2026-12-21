using System;
using DailySeeds.Core;
using DailySeeds.Integrity;
using UnityEngine;

namespace DailySeeds.Run
{
    /// <summary>
    /// Follows a seeded run: maximum depth, multiplayer/cheat flags, loadout snapshots and the end
    /// of the run. Layers are recorded by <see cref="LayerObserver"/>. A death is provisional until
    /// the player leaves the scene, because the game allows revival from the death screen.
    /// </summary>
    internal sealed class RunTracker : MonoBehaviour
    {
        /// <summary>biomeDepth of the ascent layer (the 11th); WorldGeneration resets totalTraveled there.</summary>
        internal const int AscentLayer = 10;

        private float _pollTimer;
        private bool _pendingDeath;

        private void Update()
        {
            RunClock.Tick();
            if (!RunContext.Active) return;
            if (RunContext.InWorld)
                VitalsTracker.Tick(PlayerCamera.main != null ? PlayerCamera.main.body : null,
                    WorldGeneration.world == null || WorldGeneration.world.generatingWorld);
            _pollTimer -= Time.unscaledDeltaTime;
            if (_pollTimer > 0f) return;
            _pollTimer = 1f;

            RunRecord r = RunContext.Current;
            if (RunContext.PendingAlert != null && PlayerCamera.main != null)
            {
                PlayerCamera.main.DoAlert(RunContext.PendingAlert);
                RunContext.PendingAlert = null;
            }
            LoadoutBridge.Poll(r);
            if (QolOptions.Merge(r.Integrity))
                DebugLog.Warn("QoL Unknown gameplay option switched on during the seeded run (" +
                              string.Join(", ", r.Integrity.ModdedOptions) + "): this run goes to the Modded leaderboards.");
            if (!r.Integrity.MultiplayerDetected && MultiplayerProbe.SessionRunning())
            {
                r.Integrity.MultiplayerDetected = true;
                DebugLog.Warn("Multiplayer session detected during seeded run: Multiplayer category.");
            }
            if (!r.Integrity.CheatsUsed && MultiplayerProbe.CheatRulesOn())
            {
                r.Integrity.CheatsUsed = true;
                r.Integrity.Notes.Add("multiplayer cheat rule on (sv_cheats / AllowClientCheatCommands)");
                const string msg = "Multiplayer cheats were turned on: this seeded run will not be ranked.";
                DebugLog.Warn(msg);
                RunContext.PendingAlert = msg;
            }
            if (SteamManager.disableAchievements && !r.Integrity.CheatsUsed && !r.Integrity.CheatsActiveAtStart)
            {
                // Covers loading a save the game itself marked as cheated.
                r.Integrity.CheatsUsed = true;
                DebugLog.Warn("Achievements disabled (cheat or cheated save): this run will not be ranked.");
            }

            WorldGeneration w = WorldGeneration.world;
            PlayerCamera cam = PlayerCamera.main;
            if (w == null || cam == null || cam.body == null || w.generatingWorld) return;

            float depth = w.PlayerTotalDepthMeters();
            if (depth > r.MaxDepthMeters) r.MaxDepthMeters = depth;
            if (w.biomeDepth < AscentLayer && depth > r.MaxDescentDepthMeters) r.MaxDescentDepthMeters = depth;
            if (w.biomeDepth > r.DeepestBiome) r.DeepestBiome = w.biomeDepth;

            if (r.StartLoadout != null && r.SettledLoadout == null
                && RunClock.GameSeconds - r.StartLoadout.GameTime >= Plugin.LoadoutGraceSeconds.Value)
            {
                r.SettledLoadout = LoadoutSnapshot.Capture();
                DebugLog.Verbose($"Settled loadout: {r.SettledLoadout?.Items.Count ?? 0} item(s)");
            }

            if (_pendingDeath && cam.body.alive)
            {
                _pendingDeath = false;
                r.Outcome = RunOutcome.InProgress;
                DebugLog.Info("Player revived; run continues.");
            }
        }

        private void OnApplicationQuit()
        {
            if (RunContext.Active && RunContext.InWorld) OnLeavingRun();
        }

        /// <summary>Called from PlayerCamera.EndSequence(type).</summary>
        public void OnEndSequence(int type)
        {
            if (!RunContext.Active) return;
            Capture((RunOutcome)type);
            if (type == 0)
            {
                _pendingDeath = true;
                DebugLog.Info($"Death at {RunContext.Current.FinalDepthMeters:0} m (final once the scene is left).");
                return;
            }
            DebugLog.Info("Ending reached: " + (RunOutcome)type);
            Finish();
        }

        /// <summary>Called when the gameplay scene is left (menu, quit) without saving.</summary>
        public void OnLeavingRun()
        {
            if (!RunContext.Active) return;
            if (RunContext.Suspending)
            {
                DebugLog.Info("Seeded run saved; it resumes when this save is loaded.");
                RunContext.Clear();
                return;
            }
            if (!_pendingDeath) Capture(RunOutcome.Abandoned);
            Finish();
        }

        private static void Capture(RunOutcome outcome)
        {
            RunRecord r = RunContext.Current;
            WorldGeneration w = WorldGeneration.world;
            PlayerCamera cam = PlayerCamera.main;
            r.Outcome = outcome;
            RunClock.Flush(); // GameTime / RealTime are the run clock's totals
            if (w != null)
            {
                if (cam != null && cam.body != null)
                {
                    r.FinalDepthMeters = w.PlayerTotalDepthMeters();
                    if (r.FinalDepthMeters > r.MaxDepthMeters) r.MaxDepthMeters = r.FinalDepthMeters;
                    if (w.biomeDepth < AscentLayer && r.FinalDepthMeters > r.MaxDescentDepthMeters) r.MaxDescentDepthMeters = r.FinalDepthMeters;
                }
            }
            if (cam != null)
            {
                r.Calories = cam.caloriesConsumed;
                if (cam.body != null) r.Character = cam.body.charType;
            }
        }

        private void Finish()
        {
            try
            {
                FinishCore();
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Error while finishing the seeded run: " + ex);
            }
            finally
            {
                // Never leave a finished run active, whatever failed above.
                RunContext.Clear();
            }
        }

        private void FinishCore()
        {
            RunRecord r = RunContext.Current;
            _pendingDeath = false;
            r.FinishedUtc = DateTime.UtcNow;

            string actual = Difficulty.Detect(WorldGeneration.runSettings, out string detail);
            if (actual != r.Difficulty && !r.Integrity.RunSettingsModified)
            {
                r.Integrity.RunSettingsModified = true;
                r.Integrity.Notes.Add($"settings at finish: {actual ?? "custom"} ({detail})");
                DebugLog.Warn("Run settings changed during the run: this run will not be ranked.");
            }

            try
            {
                string path = RunStorage.WriteResult(r);
                DebugLog.Info($"Seeded run finished: {r.Outcome}, {r.PeriodId}/{r.Difficulty}, depth {r.MaxDepthMeters:0} m, " +
                              $"time {TimeSpan.FromSeconds(r.GameTime):hh\\:mm\\:ss}, {r.Layers.Count} layer(s).");
                DebugLog.Verbose("Result saved to " + path);
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not write run result: " + ex);
            }
            if (r.ServerRunId != null) Net.ServerClient.EnqueueFinish(r);
            else if (r.Offline) DebugLog.Info("Offline run: the result stays local and is not ranked.");
        }
    }
}
