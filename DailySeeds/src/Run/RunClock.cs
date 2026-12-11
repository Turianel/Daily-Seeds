using System;
using System.Collections.Generic;
using DailySeeds.Core;
using UnityEngine;

namespace DailySeeds.Run
{
    /// <summary>
    /// Time of a seeded run, kept by Daily Seeds instead of the game's TotalRunTime (which counts loading screens and,
    /// after a save is continued, real time instead of game time, so sleeping and then saving erased the time skip).
    ///  - Game seconds: what the character lived (Time.time: the game's time skip counts in full, pause does not).
    ///  - Real seconds: what the player spent (Time.realtimeSinceStartup), also without pause.
    /// Neither runs while a layer is generated or outside the world. The clock adds the difference between two
    /// timestamps whenever it stops, so the result does not depend on the frame rate. Totals live in the run
    /// record (GameTime, RealTime) and are saved with the seeded-run save, so continuing a save changes nothing.
    /// Time scales the game never uses (other mods, console) are recorded, not refused: the score is in game
    /// seconds, so a faster clock does not help, and the server's plausibility check reads the highest scale.
    /// </summary>
    internal static class RunClock
    {
        /// <summary>Time.timeScale values the game sets itself (PlayerCamera speeds and the pause).</summary>
        private static readonly float[] GameScales = { 0f, 0.16f, 1f, 3.5f, 5f, 20f, 25f };

        private static bool _running;
        private static float _game0, _real0;

        public static float GameSeconds => RunContext.Current == null ? 0f : RunContext.Current.GameTime + (_running ? Time.time - _game0 : 0f);
        public static float RealSeconds => RunContext.Current == null ? 0f : RunContext.Current.RealTime + (_running ? Time.realtimeSinceStartup - _real0 : 0f);

        /// <summary>Every frame (RunTracker): starts or stops the clock; cheap checks only.</summary>
        public static void Tick()
        {
            RunRecord r = RunContext.Current;
            WorldGeneration w = WorldGeneration.world;
            bool run = r != null && RunContext.InWorld && w != null && !w.generatingWorld && !w.doingRegen
                       && PlayerCamera.main != null && PlayerCamera.main.body != null && PlayerCamera.main.body.alive && !PauseHandler.paused;
            if (run != _running)
            {
                if (run) Start();
                else Stop();
            }
            if (_running) WatchScale(r.Integrity);
        }

        private static void Start()
        {
            _game0 = Time.time;
            _real0 = Time.realtimeSinceStartup;
            _running = true;
        }

        private static void Stop()
        {
            if (!_running) return;
            RunRecord r = RunContext.Current;
            if (r != null)
            {
                r.GameTime += Mathf.Max(0f, Time.time - _game0);
                r.RealTime += Mathf.Max(0f, Time.realtimeSinceStartup - _real0);
            }
            _running = false;
        }

        /// <summary>Folds the running segment into the record (before it is saved or reported); keeps running.</summary>
        public static void Flush()
        {
            if (!_running) return;
            Stop();
            Start();
        }

        /// <summary>The run ended or was suspended: stop without counting into another run.</summary>
        public static void Reset()
        {
            Stop();
            _running = false;
        }

        private static float _lastScale = 1f;

        private static void WatchScale(IntegrityReport integrity)
        {
            float scale = Time.timeScale;
            if (scale == _lastScale) return;
            _lastScale = scale;
            if (scale > integrity.MaxTimeScale) integrity.MaxTimeScale = scale;
            foreach (float known in GameScales)
                if (Mathf.Abs(scale - known) < 0.001f) return;
            float rounded = (float)Math.Round(scale, 2);
            if (integrity.UnusualTimeScales.Count < 10 && !integrity.UnusualTimeScales.Contains(rounded))
            {
                integrity.UnusualTimeScales.Add(rounded);
                DebugLog.Warn($"Time scale {rounded} is not one the game uses (another mod or the console); it is recorded with the run.");
            }
        }
    }
}
