using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using DailySeeds.Core;
using DailySeeds.Determinism;
using DailySeeds.Run;
using DailySeeds.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DailySeeds
{
    public static class ModInfo
    {
        public const string Guid = "dailyseeds.cu";
        public const string Name = "Daily Seeds";
        public const string Version = "0.4.2";

        /// <summary>
        /// Version of the mod's seeding logic (determinism patches, layer seed formula). Bump it only when a
        /// change makes the same seed produce a different world: the server then treats it like a game
        /// update that changed generation. Interface fixes keep it, so players on older builds are unaffected.
        /// </summary>
        public const int DeterminismVersion = 4;
    }

    [BepInPlugin(ModInfo.Guid, ModInfo.Name, ModInfo.Version)]
    [BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
    // QoL Unknown is optional: loaded first so its world-seeding check can be switched off (Integrity/QolGate).
    [BepInDependency(Integrity.QolSeedProbe.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static RunTracker Tracker;
        internal static Harmony Harmony;

        internal static ConfigEntry<string> SeedSalt;
        internal static ConfigEntry<string> SeedOverride;
        internal static ConfigEntry<bool> IgnoreAttemptLimit;
        internal static ConfigEntry<bool> AllowIncompatibleMods;
        internal static ConfigEntry<bool> DumpEntities;
        internal static ConfigEntry<bool> ShowHud;
        internal static ConfigEntry<bool> RespectOtherModWindows;
        internal static ConfigEntry<float> LoadoutGraceSeconds;
        internal static ConfigEntry<bool> VerboseLog;
        internal static ConfigEntry<bool> ConsoleOutput;
        internal static ConfigEntry<string> MenuButtonPlacement;
        internal static ConfigEntry<bool> ServerEnabled;
        internal static ConfigEntry<string> ServerUrl;

        private void Awake()
        {
            Log = Logger;

            ServerEnabled = Config.Bind("Server", "Enabled", true,
                "Use the leaderboard server for seeds and results. Off = every run is offline (local seed, unranked).");
            ServerUrl = Config.Bind("Server", "Url", "https://dailyseeds.dailyseeds-server.workers.dev",
                "Leaderboard server address.");
            SeedSalt = Config.Bind("Seeds", "LocalSalt", "dailyseeds-dev",
                "Salt for offline seeds (server unreachable or disabled). Online runs get their seed from the server.");
            SeedOverride = Config.Bind("Debug", "SeedOverride", "",
                "If not empty, this text is hashed into the run seed instead of the period id. For determinism testing.");
            IgnoreAttemptLimit = Config.Bind("Debug", "IgnoreAttemptLimit", false,
                "Allow more than one daily attempt per difficulty locally. For testing only: the server still allows one ranked attempt.");
            AllowIncompatibleMods = Config.Bind("Debug", "AllowIncompatibleMods", false,
                "Let seeded runs start while a mod known to break seeded worlds is installed, to test compatibility. " +
                "Such runs are never ranked: the server marks those mods as banned.");
            DumpEntities = Config.Bind("Debug", "DumpEntities", false,
                "Write the sorted entity list of every generated layer to BepInEx/DailySeeds for diffing.");
            LoadoutGraceSeconds = Config.Bind("Run", "LoadoutGraceSeconds", 30f,
                "In-game seconds after the first layer is generated before the settled loadout snapshot is taken.");
            VerboseLog = Config.Bind("Debug", "VerboseLog", false,
                "Detailed trace (generation stages, snapshots, storage, server calls) in the log and the in-game console.");
            ConsoleOutput = Config.Bind("Debug", "ConsoleOutput", true,
                "Mirror the mod's messages to the in-game console.");
            ShowHud = Config.Bind("UI", "ShowHud", true, "Show the seeded-run label during gameplay.");
            RespectOtherModWindows = Config.Bind("UI", "RespectOtherModWindows", true,
                "Ignore clicks on the seeded-run screen and the menu sign where another mod draws a window over them. Turn off if the Daily Seeds menu stops reacting.");
            MenuButtonPlacement = Config.Bind("UI", "MenuButtonRect", "",
                "Seeded-runs button on the main menu panorama: 'layer;x;y;width;height' in parallax-layer units. Empty = default position.");

            var harmony = Harmony = new Harmony(ModInfo.Guid);
            harmony.PatchAll(typeof(Plugin).Assembly);
            StartMethodSeeder.PatchAll(harmony);
            ForeignGui.Patch(harmony);
            StageSeeder.PatchAll(harmony);
            Integrity.QolGate.Patch(harmony);
            Integrity.QolNeutralizer.Apply(harmony);

            // The game destroys the BepInEx manager object shortly after start (with the default
            // HideManagerGameObject = false), so per-frame components live on our own persistent object.
            var runner = new GameObject("DailySeedsRunner") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(runner);
            Tracker = runner.AddComponent<RunTracker>();
            runner.AddComponent<RunHud>();
            runner.AddComponent<Net.ServerClient>();
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            if (ConsoleScript.Commands.Count > 0) DebugCommands.Register();
            Integrity.ForeignSeedWatcher.Install();

            Log.LogInfo($"{ModInfo.Name} {ModInfo.Version} loaded");
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            if (RunContext.Active && RunContext.InWorld && scene.handle == RunContext.WorldSceneHandle) Tracker.OnLeavingRun();
        }
    }
}
