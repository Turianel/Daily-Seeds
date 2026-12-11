# Daily Seeds — design

Seeded runs shared by all players, with a leaderboard.

- **Daily**: one UTC day (`D-2026-11-28`), one attempt per difficulty.
- **Weekly**: one ISO week (`W-2026-W48`), unlimited attempts, best result counts.
- **Difficulty** = the run-settings preset chosen on the start screen: Tough (`normal`), Relaxed,
  Paradise, Desolate, Unchipped, Endless. Each difficulty has its own leaderboard and its own seed
  (`seed = H(salt | period | preset)`), so playing one difficulty does not reveal another's map.
  Custom (non-preset) settings cannot start a seeded run (`Core/Difficulty.cs`).
- The character is the player's choice and is recorded.

## 1. Determinism (client)

The game has no seed concept: all generation uses the global `UnityEngine.Random` with no
initialisation (`WorldGeneration.cs`, ~380 call sites), and generation is a coroutine spread over
many frames while other scripts also consume `Random`.

| Mechanism | Where |
|---|---|
| **QoL Unknown generates the world** (required). World seed = `ToWorldSeed(runSeed)` (positive int), handed to `SeedManager.SetSeed` before `StartRun`, in single player and multiplayer | `Integrity/QolSeedProbe.cs`, `RunStarter.Arm` |
| `GenerateWorld()` result wrapped in `SeededCoroutine`: starts from the state QoL's stage prefixes set, private `Random.State` swapped in around every `MoveNext`, nested IEnumerators flattened | `Determinism/SeededCoroutine.cs`, `DeterminismPatches.cs` |
| Daily Seeds layer seed = `Mix(runSeed, biomeDepth, totalTraveled, endlessLoops, isMercRun)`: seeds the `Start()` rolls below and labels the fingerprint | `DeterminismPatches.GenerateWorldPostfix` |
| Every `void Start()` of game MonoBehaviours runs on a stream seeded by (layer seed, type, 0.5-unit cell, ordinal). This covers loot rolled in `Start` (e.g. `CorpseScript`) | `Determinism/StartMethodSeeder.cs` |
| `SeasonalManager.GetSeasonalEvent` follows the period start date (UTC), not the local clock | `DeterminismPatches.SeasonalPrefix` |
| World generation does not depend on the character (`charType` is only used for UI) | verified in `WorldGeneration.cs` |

Not deterministic, by design: gameplay randomness (AI, combat, block-break drops). These depend
on player actions anyway.

**Verification:** after each layer the log and the in-game console print
`[Fingerprint] <period>/<difficulty> layer=N seed=… blocks=… entities=… names=… (count) fluid=…`.

- `blocks`: tiles only. Taken when `FinishWorldGeneration` is about to start, which is the same frame as entity placement and before the fade-in lets the simulation run. Same seed ⇒ same value.
- `entities`: items and building entities on a 1-unit grid. `names` is the same without positions, which is robust to physics nudges.
- `fluid`: informational only. `FluidManager` simulates liquids on a real-time timer, so this value can differ between attempts.
- Stage hashes: a tile hash after every nested generation coroutine (`LayerEntry.Stages`, `dr layers`). They show at which stage two runs diverge.

The first test build hashed fluids together with tiles, and took the hash after the fade-in. Its
`blocks` values therefore differed between attempts even without other mods.

Open risk: placement uses physics raycasts, which could depend on collider update timing. The
stage hashes are meant to catch this.

### QoL Unknown and incompatible mods

QoL Unknown is required since determinism version 3 (2026-12-03): its current seed scheme is not public, so Daily Seeds hands it the seed instead of reproducing it. Without it `RunStarter.CanStart` refuses, and the server refuses `/v1/runs/start` (`REQUIRED_MODS` in `server/src/score.ts`).

- **Seed check on every layer** (`Integrity/QolSeedProbe.cs`): QoL must report our world seed; otherwise the run is flagged `SeedOverriddenByMod` (a fresh online run is cancelled on the server).
- **Log guard** (`Integrity/ForeignSeedWatcher.cs`): flags the run if QoL logs `Random seeded run started` (QoL picked its own seed).
- **QoL gameplay options** are read from the game's `Settings` (`Integrity/QolOptions.cs`): rule-changing options put the run in Modded, `achievementswithcheats` makes it unranked.
- `Integrity/IncompatibleMods.cs`: presence check by GUID or name; a seeded run cannot start while a listed mod is loaded. The list is empty now.

Note: HarmonyX runs **every** prefix; returning false only clears `runOriginal`. A prefix of
ours cannot stop another mod's prefix from running.

## 2. Run lifecycle (client)

1. **Online start** (`Net/`): a Steam Web API ticket (identity `dailyseeds`) goes to `POST /v1/runs/start`, which returns the seed, run id and token. If the server is unreachable or refuses sign-in, the screen offers **Play offline**: a local seed (`Seeds.LocalSalt`), marked `Offline`, never ranked. Layer checkpoints, the final record and cancels go through a persistent outbox (`BepInEx/DailySeeds/outbox.json`), sent in order and retried. Dropping an armed online run (lobby closed, vanilla run, tutorial) cancels it on the server, which gives the Daily attempt back.
   The seeded-run screen (see "Menu" below) **arms** the run. It applies the chosen preset and character to the vanilla menu state, stores `RunContext.Pending` (period, difficulty, seed) and calls `PreRunScript.StartRun`.
   - In multiplayer, Casualties Together replaces `StartRun` with its lobby and character select, and loads the world later. The run stays armed until then, and can be cancelled.
   - Only the host can arm a run.
2. The `WorldGeneration.Awake` postfix (priority First) **activates** the armed run, or the run bound to a loaded save:
   - takes the integrity snapshot;
   - re-checks the difficulty against the live settings;
   - seeds the scene;
   - marks the daily attempt (`<period>/<difficulty>`) as consumed.
   Any start not issued by the mod (vanilla run, tutorial) drops the armed run, so vanilla play is untouched.
3. Each layer is recorded with its seed, game time and fingerprints. Max depth is polled every second.
4. End:
   - `EndSequence(1..3)` (endings) finishes the run.
   - `EndSequence(0)` (death) is provisional, because revival is possible, and finalises when the scene unloads.
   - Leaving without saving = `Abandoned` at the current depth.
5. Only the vanilla save-and-exit (`WorldGeneration.SaveAndExit` → `SaveGame`) suspends the run and writes a sidecar bound to the hash of the save:
   - single player: `persistentDataPath/dailyseeds_run.json`, bound to `save.sv`;
   - Casualties Together session: `dailyseeds_run_mp.json`, bound to every `save.sv` under `persistentDataPath/mp_save` (Together writes one per player).
   Together saves by calling `SaveGame` again for every player inside its own `SaveGame` prefix, so only the outermost call binds the save (depth counter, prefix priority First).
   In a Together lobby the host launches the world with the vanilla Start button of its character select, which calls `StartRun` again; while `Together.CharacterSelectWait.Waiting` is true that call keeps the armed run.
   `LoadRun` (vanilla Continue or the Continue card of the seeded screen) restores the seeded run if the hash matches. The sidecar is only read there and is deleted when the world actually loads, so a cancelled lobby keeps it. The vanilla Continue button shows a "Seeded: …" line when its save belongs to a seeded run.
6. Resuming a seeded run from its save (`Run/ResumeIntegrity.cs`) runs these checks. Each failure is stored in the record and shown in the HUD:
   - **Same mods and game files** as at the run start: game assembly hash, plugins with hashes, preloader patchers, Harmony owners. Otherwise `Integrity.ModsChangedOnResume` is set, and the run is unranked.
   - **Period not ended.** Otherwise `Integrity.ResumedAfterPeriodEnd` is set, and the result does not count for that period.
   - **Latest save of this run.** `BepInEx/DailySeeds/journal.json` keeps the suspend count per run and whether that save was already loaded. An older copy, or the same save loaded twice, sets `Integrity.SaveRestoreSuspected`, and the run is unranked.
   - Cheats active in the session make the run unranked.

   The journal only stops casual save copying, since deleting it bypasses the check. The server's per-layer checkpoints will be the authoritative check.
   On save-and-exit the player is told the deadline and these rules.
7. The result is written to `BepInEx/DailySeeds/results/<period>_<difficulty>_<runId>.json`. It will later be uploaded.

**Menu** (`UI/SeedMenuButton.cs`, `UI/SeedMenuScreen.cs`): code-built uGUI on the game's main canvas, using the game's font, selection frame, tooltips, darkening transition and character portraits.

- **Entry:** a hotspot on the panorama, parented to one `MenuParallax` layer so it moves with that layer. It behaves like the game's `AdaptiveButton`s (lights up near the cursor, label on hover). Art goes in `plugins/DailySeeds/assets/menu_button.png` (optional `menu_button_hover.png`); a placeholder frame is drawn until then. Placement is `UI.MenuButtonRect` (`layer;x;y;w;h` in layer units; default: the rock on layer 7), set by dragging in `dr menu edit` (input starts once the console is closed). The screen has its own canvas sorted above every menu canvas; the tooltip and console canvases are raised above it while it is open.
- **Guide:** the "How it works" button in the screen header opens the in-game guide (`UI/GuideText.cs`): rules, score, categories, saves, multiplayer, offline, data sent, web leaderboard link. Debug commands are not mentioned to players.
- **Screen:** left 3/4 is the preparation: steps Mode → Difficulty → Character. Cards only select (the leaderboard follows the selection), and Next moves on. A Daily difficulty already played can be selected to see its board, but Next and Start refuse it. Right 1/4 is the leaderboard of the selected mode and difficulty (local results until the server exists). Daily difficulties already played today are disabled. A suspended seeded run appears as a Continue card.
- While the screen or the editor is open, `AdaptiveButton.overlayActive` reports true, so the vanilla menu buttons do not react.

**Debugging:** the mod's messages are mirrored to the in-game console (`Debug.ConsoleOutput`), and
detailed traces are shown with `Debug.VerboseLog`. Console command `dr`:

- `help`, `status`, `seed`, `hash`, `layers`, `attempts`
- `reset daily|all`, `cancel`
- `menu open|layers|edit|reset`: open the screen, list the panorama layers, drag the entry button into place, reset it
- `verbose on|off`, `console on|off`

The command does not trigger the game's cheat check.

## 3. Integrity and categories

The client reports facts; **the server decides** the category from a whitelist it controls:

- Plugin list (GUID, version, SHA-256), BepInEx preloader patchers, and the game assembly SHA-256.
- Foreign Harmony owners and the game methods they patch.
- Casualties Together: soft-detected via `Together.Net.IsRunning` (GUID `CasualtiesMP`), polled during the run.
- Cheats:
  - `ConsoleScript.CheckForCheats` sets a flag.
  - `SteamManager.disableAchievements` already true at start ⇒ the run cannot start (restart required).
- Run settings must match the armed preset exactly, at world start and at the end of the run. Mod settings outside that dictionary (e.g. CUCoreLib `WorldSettingsRegistry`) are covered by the plugin list.

Every board is identified by four levels, in this order:

1. **Solo or Multiplayer.** Multiplayer means a Together session was detected at start or during the run (`runs.multiplayer`). It is the top level and combines with every category. Daily attempts are counted separately per level.
2. **Daily or Weekly** (the period).
3. **Category**, from the server's mod registry:

   | Category | Condition |
   |---|---|
   | Vanilla | every plugin is registered as `vanilla` (libraries, approved fixes) |
   | Prepared | at least one `prepared` (loadout) mod, the rest `vanilla` |
   | Modded | any `modded` or unknown plugin. This wins over Prepared |
   | Unranked | cheats, run settings changed from the armed preset, a `banned` mod, or a failed server check |

4. **Difficulty** (the run-settings preset).

### Prepared runs (category)

Loadout mods give starting gear without changing generation. Runs with such a mod, and no other
gameplay mod, go to the **Prepared** category.

**1.0 scope: detection only.** The client checks the BepInEx plugin list for the known GUIDs
(`Integrity/PreparedModDetector.cs`) and records `RunRecord.PreparedMods` (the HUD shows
PREPARED). The server decides the category from its registry. These mods are not read, patched or configured.

| Mod | GUID |
|---|---|
| CasPrepared (multiplayer) | `com.casprepared.loadout` |
| CasPrepared Standalone | `com.casprepared.standalone` |
| Starter Kits | `mcshooturface.casualtiesunknown.starterkits` |

- The registry marks these GUIDs `prepared`.
- The client also records the player's real inventory and skills (`StartLoadout` right after layer 0 is generated, `SettledLoadout` after 30 s of game time). This is Daily Seeds' own observation and does not touch the loadout mods. It is informational in 1.0.
- CasPrepared spawns items only after world generation, so it should not shift the seeded stream. This is from reading the source; the fingerprint test with and without the mod confirms it.

**After 1.0 (separate task):** a compatibility layer through which the period's rules (budget,
allowed items or traits) override the mods' own rules. Draft: `LOADOUT_CONTRACT.md`.

## 4. Score (server-side, `server/src/score.ts`)

Computed by the server from raw stats; clients never send a score.

```
score = 10 * D            D = deepest point on the descent layers (biomeDepth 0..9), metres
      + 20000             if the descent was completed (layer 10 finished, ascent layer 11 entered)
      + 2000              if an ending was reached (final credits)
      - 1 * t             t = in-game run time, seconds
score = max(score, 0)
```

The ascent layer (biomeDepth 10) resets `totalTraveled`, and its depth runs from ~300 m back to 0, so
it never counts as depth (`RunRecord.MaxDescentDepthMeters`). Endless never enters the ascent: the
heart on layer 10 sends it back to layer 1 and `totalTraveled` keeps growing. Ties go to the earlier
submission. Weekly ranks each player's best run.

## 5. Backend: Cloudflare Workers + D1 (`server/`)

Free tier: 100k requests/day, D1 (SQLite) with 5 GB. Setup and deploy steps: `server/README.md`.

- `GET  /v1/periods`: current Daily and Weekly period ids and bounds.
- `POST /v1/runs/start`: Steam Web API ticket (identity `dailyseeds`), mode, difficulty, plugins, multiplayer flag. The server decides the period, refuses a second Daily attempt per difficulty, and returns `runId`, a run token and the seed (HMAC of `SEED_SECRET`, period and difficulty, so it is revealed only to players who start).
- `POST /v1/runs/{id}/layer`: checkpoint per generated layer (seeds, fingerprints, game time, depth). A repeated layer index means an older save was loaded and makes the run unranked.
- Daily attempts are separate for single player and multiplayer (server: unique per player, period, difficulty, generation and multiplayer flag; client: attempt key gets `/mp` while Casualties Together is installed, since it blocks single player).
- `POST /v1/runs/{id}/cancel`: only before the first checkpoint (closed lobby). Gives the Daily attempt back.
- `POST /v1/runs/{id}/finish`: the client record. The server checks it against the checkpoints, then categorises and scores it. Checks:
  - layer seeds must follow from the run seed;
  - tiles must match other vanilla runs on the same layer seed;
  - in-game time may not pass faster than real time between checkpoints;
  - depth must be plausible against `totalTraveled`;
  - the client's integrity flags apply;
  - mods marked banned make the run unranked.
- `GET  /v1/leaderboard?period=&difficulty=&category=vanilla|prepared|modded&multiplayer=0|1`: persona name and avatar, no SteamID; each entry has the run `id`.
- `GET  /v1/mods`: the public mod registry (guid, name, category, note) and the required mods. The client's MODS button classifies the installed mods with it (nothing is sent; `Integrity/ModCheck.cs`), and "Adjust mod list" turns mods off by renaming their DLL to `*.dll.dsoff` (`Integrity/ModToggle.cs`, record in `BepInEx/DailySeeds/disabled-mods.json`). Notes are written for players.
- `PUT  /v1/admin/mods`: one category for many mods at once (unknown mods matching a search), one re-categorisation.
- **Rule sets** (`rule_sets`, migration 0009; kind `loadout` for now, the base for calendar events): a period takes an event whose dates cover its start, else its mode's default, else the common default (`server/src/loadout.ts` `resolveRules`). `/v1/runs/start` returns them as `loadoutRules` and stores them with the run; `GET /v1/loadout` shows the current ones publicly. `POST /v1/runs/{id}/loadout` takes each purchase (CasPrepared's delivered JSON) and checks it (`checkDelivery`: budget, allowed / banned items, prices, counts, rules hash); problems are stored in `runs.loadout_issues` and make the run Modded (`categorise`). Admin: `GET/PUT /v1/admin/rule-sets`, `DELETE /v1/admin/rule-sets/{id}`.
- `GET  /v1/runs/{id}`: public details of a finished run, opened by clicking a leaderboard row (game and site): mods with version and registry category, QoL gameplay options, game time at each layer. New per-run facts go here, not into the board list.
- **Rating (groundwork, off).** When a period is over (grace included) and has no open runs, every ranked player of every board gets a place and points (`server/src/rating.ts`, tables `rating_awards` / `rating_periods`, migration 0007). The points table is a placeholder (`ratingPoints`, rules `draft-1`); the cron awards only while the setting `rating_enabled` is `1`. Admin: `GET /v1/admin/rating/preview?period=` (dry run), `POST /v1/admin/rating/award?period=` (write or rewrite). No public rating endpoint yet.
- Runs still open after period end + `LATE_GRACE_HOURS` are finalised as Abandoned at their last checkpoint (hourly cron).
- **Mod registry** (`mods` table): vanilla / prepared / modded / banned. Unknown mods count as modded. Edited from `/admin` (bearer `ADMIN_TOKEN`), which also lists unknown mods seen in runs. A change re-categorises the runs of the last 8 days.
- **Game updates (generations, `server/src/builds.ts`).** A build is the SHA-256 of `Assembly-CSharp` plus the mod's `ModInfo.DeterminismVersion`, both sent at start.
  - **The first build ever seen** is generation 1. A later unknown build is *pending*: its runs are accepted but hidden from the boards.
  - **The first layer decides it.** Every run of a period and difficulty shares the layer-0 seed. The server compares its tiles with a decided build of the current generation on the same seed. Equal tiles mean a minor patch: the build joins the generation, nothing changes. Different tiles mean a **new generation**: older builds are retired (`outdated_game` at start), the running boards become final, and the period continues as a new *part* with new seeds and fresh Daily attempts.
  - **Without anything to compare**, an admin decides in `/admin`.
  - **Mod versions.** `DeterminismVersion` is bumped only when the seeding logic changes, so interface-only mod updates never split boards. `min_mod_version` (admin setting) refuses older mods (`outdated_mod`) for emergencies.
- **Public leaderboard:** `/leaderboard` (and `/`). It uses the same JSON API: `/v1/periods/history`, then `/v1/leaderboard`.
- Identity: `AUTH_MODE=steam` validates the ticket with `ISteamUserAuth/AuthenticateUserTicket` (app 4576490). Whether a non-publisher key is accepted is verified at the first deploy. `AUTH_MODE=trust` is for local testing only.
