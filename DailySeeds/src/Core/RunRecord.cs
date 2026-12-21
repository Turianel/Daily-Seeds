using System;
using System.Collections.Generic;
using DailySeeds.Run;

namespace DailySeeds.Core
{
    /// <summary>How a run ended. Values 1..3 mirror PlayerCamera.EndSequence(type).</summary>
    public enum RunOutcome
    {
        Death = 0,
        EndingResolved = 1,
        EndingEscape = 2,
        EndingMerc = 3,
        Abandoned = 100,
        InProgress = 101
    }

    public sealed class LayerEntry
    {
        public int BiomeDepth;
        public int TotalTraveled;
        public int EndlessLoops;
        public string LayerSeed;
        public float GameTime;
        public float RealTime;
        /// <summary>Tiles only, taken right before FinishWorldGeneration (same frame as entity placement).</summary>
        public string BlocksHash;
        /// <summary>Item ids / building names with positions rounded to 1 unit, same moment.</summary>
        public string EntitiesHash;
        /// <summary>Item ids / building names only (no positions), same moment.</summary>
        public string EntityNamesHash;
        public int EntityCount;
        /// <summary>Liquids at the same moment. Informational: liquids are simulated in real time.</summary>
        public string FluidHash;
        /// <summary>"stage:blocksHash" after every generation sub-coroutine, in order.</summary>
        public List<string> Stages = new List<string>();
        /// <summary>The run's vitals counters when this layer was reached (cumulative; the server takes differences).</summary>
        public VitalsTotals Vitals;
        /// <summary>The player came down to this layer in a drill pod: the layer above may have been left in seconds.</summary>
        public bool ArrivedByPod;
    }

    /// <summary>
    /// What happened to the character, counted from the start of the run (VitalsTracker). Data for review: a real run
    /// takes damage and has to eat, drink and sleep; compared with other players on the same layers.
    /// </summary>
    public sealed class VitalsTotals
    {
        /// <summary>Times the limbs lost health (a burst of damage counts once).</summary>
        public int Hits;
        /// <summary>Limb health lost in total (skin + muscle, all limbs).</summary>
        public float Damage;
        public int BonesBroken;
        public int LimbsLost;
        public int Sleeps;
        public float SleepGameSeconds;
        /// <summary>Times hunger rose (eating several things in a row counts once).</summary>
        public int Meals;
        public float FoodEaten;
        public int Drinks;
        public float WaterDrunk;

        public VitalsTotals Copy() => (VitalsTotals)MemberwiseClone();
    }

    public sealed class PluginEntry
    {
        public string Guid;
        public string Name;
        public string Version;
        public string Sha256;
    }

    public sealed class IntegrityReport
    {
        public string GameAssemblySha256;
        public List<PluginEntry> Plugins = new List<PluginEntry>();
        public List<string> PreloaderPatchers = new List<string>();
        /// <summary>Foreign Harmony owner ids, each with the game methods it patches.</summary>
        public Dictionary<string, List<string>> HarmonyOwners = new Dictionary<string, List<string>>();
        public bool MultiplayerDetected;
        public bool CheatsUsed;
        public bool CheatsActiveAtStart;
        public bool RunSettingsModified;
        public bool HostedMultiplayer;
        /// <summary>Set when the mods or the game files differ from the run start after a save was resumed.</summary>
        public bool ModsChangedOnResume;
        /// <summary>A save of this run was resumed after the period had ended.</summary>
        public bool ResumedAfterPeriodEnd;
        /// <summary>A save of this run was loaded that the local journal had already seen (restored copy).</summary>
        public bool SaveRestoreSuspected;
        /// <summary>Gameplay options of other mods (QoL Unknown) switched on during the run: Modded category.</summary>
        public List<string> ModdedOptions = new List<string>();
        /// <summary>Options that make the run unranked (e.g. achievements with cheats).</summary>
        public List<string> UnrankedOptions = new List<string>();
        /// <summary>Another mod replaced the seed of this run (QoL Unknown's random seeded run).</summary>
        public bool SeedOverriddenByMod;
        /// <summary>Highest Time.timeScale seen while the run clock ran (the game itself goes up to 25).</summary>
        public float MaxTimeScale = 1f;
        /// <summary>Time scales the game never sets (another mod or the console), rounded; recorded, not refused.</summary>
        public List<float> UnusualTimeScales = new List<float>();
        public List<string> Notes = new List<string>();
    }

    /// <summary>Everything the client knows about one seeded run. Score is computed by the server.</summary>
    /// <summary>One purchase CasPrepared reported (its delivered JSON, LOADOUT_CONTRACT.md).</summary>
    public sealed class LoadoutRecord
    {
        public string Json;
        public DateTime Utc;
    }

    public sealed class ServerVerdict
    {
        public int Score;
        public string Category;
        public string Subcategory;
        public bool Ranked;
        public List<string> Reasons = new List<string>();
        /// <summary>Why the server moved the run to another category (e.g. a loadout that broke the rules).</summary>
        public List<string> CategoryNotes = new List<string>();
    }

    public sealed class RunRecord
    {
        public int SchemaVersion = 1;
        public string RunId = Guid.NewGuid().ToString("N");
        public string ModVersion = ModInfo.Version;
        public RunMode Mode;
        public string PeriodId;
        public string RunSeed;
        /// <summary>Run-settings preset name (normal, relaxed, paradise, desolate, unchipped, endless).</summary>
        public string Difficulty;
        public int Character;
        public DateTime StartedUtc = DateTime.UtcNow;
        public DateTime? FinishedUtc;
        public RunOutcome Outcome = RunOutcome.InProgress;
        public float MaxDepthMeters;
        /// <summary>Deepest point on the descent layers (biomeDepth 0..9), used for the score. The ascent
        /// layer resets the depth counter (from ~300 m back to 0), so it is left out.</summary>
        public float MaxDescentDepthMeters;
        public float FinalDepthMeters;
        public int DeepestBiome;
        public float GameTime;
        public float RealTime;

        /// <summary>Loadout rules from the server (JSON), handed to CasPrepared; null = CasPrepared's defaults.</summary>
        public string LoadoutRules;
        public string LoadoutRulesName;
        /// <summary>CasPrepared's hash of the rules right after they were set; every purchase must carry it.</summary>
        public string LoadoutRulesHash;
        public List<LoadoutRecord> Loadouts = new List<LoadoutRecord>();
        /// <summary>Problems the server found in the purchases: the run goes to Modded.</summary>
        public List<string> LoadoutIssues = new List<string>();
        public int Calories;
        public int SaveLoads;
        /// <summary>Number of vanilla save-and-exits; matched against the local journal on resume.</summary>
        public int Suspends;
        public List<ResumeEntry> Resumes = new List<ResumeEntry>();
        public List<LayerEntry> Layers = new List<LayerEntry>();
        public VitalsTotals Vitals = new VitalsTotals();
        /// <summary>Inventory right after the first layer finished generating.</summary>
        public LoadoutSnapshot StartLoadout;
        /// <summary>Inventory after the grace period, catching loadout mods that hand out items later.</summary>
        public LoadoutSnapshot SettledLoadout;
        public IntegrityReport Integrity = new IntegrityReport();
        /// <summary>"Prepared" when a known loadout mod is loaded, otherwise null.</summary>
        public string Subcategory;
        /// <summary>GUIDs of the loaded loadout mods that put the run into the Prepared subcategory.</summary>
        public List<string> PreparedMods = new List<string>();

        /// <summary>Run id and token issued by the server; null for offline runs.</summary>
        /// <summary>CUCoreLib world settings when the run was armed (right after the preset was applied).</summary>
        public Dictionary<string, string> WorldSettingsAtArm;
        /// <summary>CUCoreLib world settings when the world started.</summary>
        public Dictionary<string, string> WorldSettings;

        public string ServerRunId;
        public string ServerToken;
        /// <summary>Local seed (server unreachable, or debug override): never ranked.</summary>
        public bool Offline;
        /// <summary>Score and category decided by the server after the result was delivered.</summary>
        public ServerVerdict Server;
    }
}
