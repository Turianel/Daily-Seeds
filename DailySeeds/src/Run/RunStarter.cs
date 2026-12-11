using System.Collections;
using System.Linq;
using DailySeeds.Core;
using DailySeeds.Integrity;
using DailySeeds.Net;
using UnityEngine;

namespace DailySeeds.Run
{
    /// <summary>
    /// Arms a seeded run from the seeded-run screen. Online: Steam ticket → server /v1/runs/start (seed,
    /// run id, token) → PreRunScript.StartRun. Offline (server unreachable, or chosen): local seed, unranked.
    /// The run is only activated when the world scene starts (RunPatches.WorldAwakePostfix), because
    /// Casualties Together replaces StartRun with its own lobby that loads the world later.
    /// </summary>
    internal static class RunStarter
    {
        public static string LastError { get; private set; }

        /// <summary>True while a start request to the server is running.</summary>
        public static bool Connecting { get; private set; }

        /// <summary>Set when the server could not be used for the last start: the menu offers an offline run.</summary>
        public static bool OfflineOffered { get; private set; }

        /// <summary>True while this mod itself calls PreRunScript.StartRun.</summary>
        public static bool InvokingStartRun { get; private set; }

        /// <summary>Difficulty of the settings currently selected on the menu, or null for custom.</summary>
        public static string MenuDifficulty(out string mismatch)
        {
            mismatch = null;
            PreRunScript menu = PreRunScript.instance;
            return menu != null ? Difficulty.Detect(menu.runSettings, out mismatch) : null;
        }

        public static bool CanStart(RunMode mode, out string reason) => CanStart(mode, MenuDifficulty(out _), out reason);

        /// <summary>Whether a seeded run of <paramref name="mode"/> on <paramref name="difficulty"/> may start now.</summary>
        public static bool CanStart(RunMode mode, string difficulty, out string reason)
        {
            reason = null;
            if (PreRunScript.instance == null)
            {
                reason = "Main menu not ready";
                return false;
            }
            if (!QolSeedProbe.Present)
            {
                reason = "QoL Unknown is required for seeded runs. Install it.";
                return false;
            }
            if (Connecting)
            {
                reason = "Connecting to the server...";
                return false;
            }
            if (SteamManager.disableAchievements)
            {
                reason = "Cheats were used this session. Restart the game.";
                return false;
            }
            if (MultiplayerProbe.IsClientInSession())
            {
                reason = "Only the host can start a seeded run.";
                return false;
            }
            if (MultiplayerProbe.CheatRulesOn())
            {
                reason = "Multiplayer cheats are on (lobby rule sv_cheats). Turn them off to start a seeded run.";
                return false;
            }
            // Casualties Together refuses StartRun outside a lobby. Do not call it then: other mods' StartRun
            // prefixes still run, and QoL Unknown arms its random seed there, which then leaks into the next run.
            if (MultiplayerProbe.TogetherInstalled && !MultiplayerProbe.SessionRunning())
            {
                reason = "Casualties Together is installed: open a multiplayer lobby first.";
                return false;
            }
            // Same reason: the game refuses StartRun until the basic course is done.
            if (PlayerPrefs.GetInt("didbasiccourse") == 0)
            {
                reason = "Finish the basic course (tutorial) first.";
                return false;
            }
            var incompatible = IncompatibleMods.DetectLoaded();
            if (incompatible.Count > 0 && !Plugin.AllowIncompatibleMods.Value)
            {
                reason = "Not compatible - " + incompatible[0];
                return false;
            }
            if (difficulty == null)
            {
                reason = "Custom run settings are not ranked. Pick a preset.";
                return false;
            }
            if (mode == RunMode.Daily && !Plugin.IgnoreAttemptLimit.Value
                && RunStorage.HasAttempted(SeedSchedule.Current(RunMode.Daily).Id, difficulty))
            {
                reason = "Today's " + Difficulty.DisplayName(difficulty) + " attempt is used.";
                return false;
            }
            return true;
        }

        public static void ClearError()
        {
            LastError = null;
            OfflineOffered = false;
        }

        /// <summary>Starts a seeded run with the difficulty currently applied to the menu.</summary>
        public static void Start(RunMode mode, bool offline = false)
        {
            LastError = null;
            if (!CanStart(mode, out string reason))
            {
                Fail(reason, offerOffline: false);
                return;
            }
            string difficulty = MenuDifficulty(out _);
            bool local = offline || !ServerClient.Enabled || !string.IsNullOrEmpty(Plugin.SeedOverride.Value);
            if (local)
            {
                OfflineOffered = false;
                SeedPeriod period = SeedSchedule.Current(mode);
                ulong seed = string.IsNullOrEmpty(Plugin.SeedOverride.Value)
                    ? SeedSchedule.DeriveRunSeed(period, difficulty, Plugin.SeedSalt.Value)
                    : SeedMath.SplitMix64(SeedMath.Fnv1a64(Plugin.SeedOverride.Value + "|" + difficulty));
                Arm(new RunRecord { Mode = mode, PeriodId = period.Id, Difficulty = difficulty, RunSeed = SeedMath.ToHex(seed), Offline = true });
                return;
            }
            ServerClient.Instance.StartCoroutine(StartOnline(mode, difficulty));
        }

        private static IEnumerator StartOnline(RunMode mode, string difficulty)
        {
            Connecting = true;
            OfflineOffered = false;
            DebugLog.Verbose("Requesting a seeded run from the server...");

            string ticket = null, ticketError = null;
            yield return SteamTicket.Request((t, e) =>
            {
                ticket = t;
                ticketError = e;
            });
            if (ticket == null)
            {
                Connecting = false;
                Fail("Steam sign-in failed: " + ticketError, offerOffline: true);
                yield break;
            }

            var body = new
            {
                ticket,
                mode = mode.ToString(),
                difficulty,
                modVersion = ModInfo.Version,
                determinism = ModInfo.DeterminismVersion,
                gameVersion = Application.version,
                gameHash = IntegrityScanner.Scan().GameAssemblySha256,
                plugins = IntegrityScanner.Scan().Plugins,
                multiplayer = MultiplayerProbe.SessionRunning(),
                moddedOptions = ModdedOptionsNow(),
                character = PreRunScript.characterSelected
            };
            ApiResponse res = null;
            yield return ServerClient.Send("POST", "/v1/runs/start", body, r => res = r);
            SteamTicket.Release();
            Connecting = false;

            if (!res.Ok)
            {
                if (res.Error == "attempt_used")
                {
                    RunStorage.MarkAttempted(SeedSchedule.Current(mode).Id, difficulty);
                    Fail("Today's " + Difficulty.DisplayName(difficulty) + " attempt is already used (server).", offerOffline: false);
                }
                else if (res.Error == "outdated_game" || res.Error == "outdated_mod") Fail(res.Message, offerOffline: true);
                else if (res.Unreachable) Fail("Leaderboard server unreachable (" + res.Error + ").", offerOffline: true);
                else Fail("Server refused the run: " + res.Message, offerOffline: res.Status == 401);
                yield break;
            }

            PreRunScript menu = PreRunScript.instance;
            if (menu == null || menu.startedLoading)
            {
                // The player left the menu meanwhile: give the attempt back.
                ServerClient.Enqueue("cancel", null, $"/v1/runs/{res.Body.Value<string>("runId")}/cancel", new { token = res.Body.Value<string>("token") });
                yield break;
            }
            var lr = res.Body["loadoutRules"] as Newtonsoft.Json.Linq.JObject;
            Arm(new RunRecord
            {
                Mode = mode,
                PeriodId = res.Body.Value<string>("periodId"),
                Difficulty = difficulty,
                RunSeed = res.Body.Value<string>("seed"),
                ServerRunId = res.Body.Value<string>("runId"),
                ServerToken = res.Body.Value<string>("token"),
                LoadoutRules = lr?["rules"]?.ToString(Newtonsoft.Json.Formatting.None),
                LoadoutRulesName = lr?.Value<string>("name")
            });
        }

        private static System.Collections.Generic.List<string> ModdedOptionsNow()
        {
            QolOptions.Enabled(out var modded, out var unranked);
            modded.AddRange(unranked);
            return modded;
        }

        private static void Fail(string message, bool offerOffline)
        {
            LastError = message;
            OfflineOffered = offerOffline;
            DebugLog.Warn("Seeded run not started: " + message);
        }

        private static void Arm(RunRecord record)
        {
            PreRunScript menu = PreRunScript.instance;
            if (WorldSettingsProbe.Available) record.WorldSettingsAtArm = WorldSettingsProbe.Snapshot();
            RunContext.PendingResume = null;
            RunContext.Pending = record;
            DebugLog.Info($"Armed {record.Mode} {record.PeriodId} on {Difficulty.DisplayName(record.Difficulty)} ({record.Difficulty}), seed {record.RunSeed}" +
                          (record.Offline ? " [offline, unranked]" : $" [server run {record.ServerRunId}]") +
                          (string.IsNullOrEmpty(Plugin.SeedOverride.Value) ? "" : " [seed override]"));

            // QoL Unknown generates the world: give it our seed before its StartRun hook would pick a random one.
            // Also in multiplayer: Casualties Together loads the world later, and QoL keeps the seed until then.
            int worldSeed = RunContext.WorldSeedOf(record);
            if (!QolSeedProbe.TrySetSeed(worldSeed))
            {
                RunContext.DropPending("QoL Unknown did not accept the seed");
                Fail("QoL Unknown did not accept the world seed. Update QoL Unknown or report this.", offerOffline: false);
                return;
            }
            DebugLog.Info($"QoL Unknown seed set to {worldSeed}.");

            // Prepared: the period's loadout rules go to CasPrepared before the world exists (contract API v2).
            if (!ApplyLoadoutRules(record, out string loadoutError))
            {
                RunContext.DropPending("loadout rules refused");
                Fail(loadoutError, offerOffline: false);
                return;
            }

            InvokingStartRun = true;
            try
            {
                menu.StartRun();
            }
            finally
            {
                InvokingStartRun = false;
            }

            if (menu.startedLoading)
            {
                DebugLog.Verbose("StartRun accepted; waiting for the world scene.");
                return;
            }
            if (MultiplayerProbe.SessionRunning())
            {
                DebugLog.Info("Multiplayer lobby: the seeded run starts when the host launches the world.");
                return;
            }

            // Refused by the game (tutorial warning) or by another mod: nothing is consumed.
            RunContext.DropPending("the game did not start the run");
            LastError = MultiplayerProbe.TogetherInstalled
                ? "The run did not start (Casualties Together blocks single player)."
                : "The run did not start. Finish the basic course first.";
            DebugLog.Warn(LastError);
        }

        /// <summary>
        /// Hands the run's loadout rules to CasPrepared (or clears old ones: CasPrepared then locks its defaults).
        /// False when the period has rules that CasPrepared cannot take: the run would not follow them.
        /// </summary>
        public static bool ApplyLoadoutRules(RunRecord record, out string error)
        {
            error = null;
            if (!LoadoutBridge.Present) return true;
            if (record.LoadoutRules == null)
            {
                LoadoutBridge.Clear();
                return true;
            }
            if (!LoadoutBridge.TrySetRules(record.LoadoutRules, out string why))
            {
                error = LoadoutBridge.SupportsRules
                    ? "CasPrepared refused this period's loadout rules: " + why
                    : "This period has loadout rules: update CasPrepared (1.4 or newer).";
                return false;
            }
            record.LoadoutRulesHash = LoadoutBridge.RulesHash;
            DebugLog.Info($"Loadout rules '{record.LoadoutRulesName}' handed to CasPrepared ({record.LoadoutRulesHash}).");
            return true;
        }

        public static void Cancel()
        {
            if (RunContext.Pending == null) return;
            DebugLog.Info("Armed seeded run cancelled.");
            RunContext.DropPending("cancelled");
        }
    }
}
