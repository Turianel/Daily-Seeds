namespace DailySeeds.Core
{
    /// <summary>
    /// Global state of the current seeded run. Inactive for vanilla runs: every patch must check
    /// <see cref="Active"/> first and leave the game untouched otherwise.
    /// </summary>
    internal static class RunContext
    {
        /// <summary>Set right before PreRunScript.StartRun/LoadRun is invoked by this mod.</summary>
        public static RunRecord Pending;

        /// <summary>Seeded run bound to the save being loaded; activated when the world scene starts.</summary>
        public static RunRecord PendingResume;

        /// <summary>Save slot file of <see cref="PendingResume"/> (game 1.1.0+: every save is its own file).</summary>
        public static string PendingResumeFile;

        public static RunRecord Current { get; private set; }

        public static bool Active => Current != null;

        public static ulong RunSeed { get; private set; }

        /// <summary>Seed of the layer currently being generated or played.</summary>
        public static ulong LayerSeed { get; set; }

        /// <summary>Seed handed to QoL Unknown for this run; QoL generates every layer from it.</summary>
        public static int WorldSeed { get; private set; }

        /// <summary>The world seed of a run record (RunSeed is stored as hex).</summary>
        public static int WorldSeedOf(RunRecord record) =>
            SeedMath.ToWorldSeed(ulong.Parse(record.RunSeed, System.Globalization.NumberStyles.HexNumber));

        /// <summary>True after SaveSystem.SaveGame: the next return to menu suspends instead of abandoning.</summary>
        public static bool Suspending { get; set; }

        /// <summary>Set by the vanilla "save and exit" path; only that save suspends the run
        /// (autosaves and layer-transition saves made by other mods do not).</summary>
        public static bool ExitSaveRequested { get; set; }

        /// <summary>True once the gameplay scene of this run has started.</summary>
        public static bool InWorld { get; set; }

        /// <summary>Handle of the gameplay scene of this run; only unloading that scene ends the run.</summary>
        public static int WorldSceneHandle { get; set; }

        /// <summary>Message shown to the player as soon as the gameplay camera exists.</summary>
        public static string PendingAlert { get; set; }

        public static void Activate(RunRecord record)
        {
            Run.RunClock.Reset();
            Integrity.LoadoutBridge.MarkSeen();
            // A run saved by a version before the run clock has no running total: continue from its last layer.
            if (record.Layers.Count > 0)
            {
                LayerEntry last = record.Layers[record.Layers.Count - 1];
                if (record.GameTime < last.GameTime) record.GameTime = last.GameTime;
                if (record.RealTime < last.RealTime) record.RealTime = last.RealTime;
            }
            Current = record;
            RunSeed = ulong.Parse(record.RunSeed, System.Globalization.NumberStyles.HexNumber);
            LayerSeed = RunSeed;
            WorldSeed = SeedMath.ToWorldSeed(RunSeed);
            Suspending = false;
            ExitSaveRequested = false;
            InWorld = false;
            Pending = null;
            PendingResume = null;
        }

        /// <summary>Drops the armed run; a server run that never reached the world is cancelled there
        /// (gives the Daily attempt back).</summary>
        public static void DropPending(string why)
        {
            RunRecord r = Pending;
            Pending = null;
            if (r?.LoadoutRules != null) Integrity.LoadoutBridge.Clear(); // the rules were for that run only
            if (r?.ServerRunId == null) return;
            DebugLog.Verbose($"Armed server run {r.ServerRunId} dropped ({why}); cancelling it on the server.");
            Net.ServerClient.Enqueue("cancel", r, $"/v1/runs/{r.ServerRunId}/cancel", new { token = r.ServerToken });
        }

        public static void Clear()
        {
            Run.RunClock.Reset();
            Current = null;
            RunSeed = 0;
            LayerSeed = 0;
            WorldSeed = 0;
            Suspending = false;
            ExitSaveRequested = false;
            InWorld = false;
        }
    }
}
