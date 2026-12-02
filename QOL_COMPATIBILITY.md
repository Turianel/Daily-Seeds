# QoL Unknown compatibility — investigation notes

**Status (2026-12-03): QoL Unknown is required.** Daily Seeds hands its world seed to QoL and QoL generates every
seeded world, in single player and multiplayer (determinism version 3). Without QoL, seeded runs do not start (client
and server). With its default options QoL counts as Vanilla. Sections below "Decision" are the history.

## Problem

Daily Seeds needs every player to get the same world for the same seed. The game has no seed concept:
generation uses the global `UnityEngine.Random`, and Daily Seeds seeds it through Harmony patches
(see DESIGN.md §1).

QoL Unknown (1.1.5) has its own seeded-runs system (README: *"Seeded runs for consistent worlds"*,
*"Mid-layer saves that retain world generation"*). In single player it starts a **random seeded run on
every StartRun** and logs:

```
[Info   :QoL Unknown] Random seeded run started with seed: -1421500006
```

This overrides the Daily Seeds seed: two attempts on the same Daily Seeds seed give different terrain.

## Constraints

- QoL Unknown's DLL must **not** be decompiled or read. Only public sources are used: its README,
  BepInEx log output, the in-game settings store, CUCoreLib's source, and Casualties Together's source.
- QoL has no public API to disable or set its seed. An issue was filed with the author; no reply so far.

## Decision (2026-12-03)

- **Why not reproduce QoL's scheme:** version 2 reproduced it without QoL, after Dune's LeaderboardMod
  (https://github.com/Jyan-sei/LeaderboardMod). Tests on 2026-12-01 (seed `test1`, Weekly Relaxed) showed QoL 1.1.5
  builds worlds differently: the worlds split by the end of `WorldGenerateStructures`, QoL adds a
  `ScaleStructureCounts` stage, and trader pods differed. Dune's mirror follows an older QoL. The current scheme is not
  public, so a reproduction cannot be kept in sync. `Determinism/QolSeedScheme.cs` was removed.
- **What Daily Seeds does now:**
  - `RunStarter.CanStart` refuses without QoL ("QoL Unknown is required"); the server refuses `/v1/runs/start`
    without `org.bepinex.plugins.qol_unknown` in the plugin list (`required_mod_missing`).
  - `RunStarter.Arm`: before `StartRun`, `QoL_Unknown.SeedManager.SetSeed(string)` gets the world seed
    (`SeedMath.ToWorldSeed(runSeed)`, a positive non-zero int); `IsSeeded` and `CurrentSeed` are checked. If QoL
    refuses, the run does not start. Same in multiplayer: Together loads the world later and QoL keeps the seed.
  - Every layer: QoL must report our world seed, else the run is flagged `SeedOverriddenByMod`.
  - Kept: `SeededCoroutine` (starts from the state QoL's stage prefixes set), `StartMethodSeeder`, seasonal events
    by period date, `ForeignSeedWatcher`, QoL gameplay options (Modded / unranked).
  - Server: QoL is `vanilla` in the mod registry (migration `0006_qol_required.sql`).
- **Risk:** a QoL update that changes its scheme changes the worlds. The game-build check does not catch it; the
  fingerprints do. Then bump `DeterminismVersion` or pin the QoL version.

### Test results (2026-12-03, Weekly Relaxed, seed `d549d5041f784a7c`)

1. Single player, same seed twice: equal `blocks` (`389971de2b3ce73b`). Passed.
2. Mid-layer saves: QoL writes its own save file, and loading it always starts an ordinary (unseeded) run. Daily Seeds
   only resumes its own layer-transition saves, so a QoL save cannot continue a seeded run: no save-abuse path.
3. Multiplayer (Together), same seed twice: equal `blocks` (`3bb9de973aa36141`). Passed; differs from single player,
   which is fine (separate boards).
4. Without QoL: the start is blocked with "QoL Unknown is required". Passed.
5. In multiplayer, Together shows the vanilla character screen, where QoL adds a seed field. It is empty by default;
   left empty, it changes nothing. A seed typed there would be caught by the per-layer check (run unranked).

## What the public sources say

### CUCoreLib

- The Settings docs (https://cucorelib.jimmyking.dev/docs/settings/) and the source have **no seed API**.
  `ModOptionsRegistry` and `WorldSettingsRegistry` do not touch the seed.
- CUCoreLib only **reads** QoL's seed, through reflection in a private class
  (`Registries/StructureRegistry.cs`, `StructureSeededRandom`), so that its structures follow QoL seeded runs:
  - plugin GUID checked: `org.bepinex.plugins.qolunknown`;
  - `QoL_Unknown.SeedManager.IsSeeded`, `QoL_Unknown.SeedManager.CurrentSeed`;
  - `QoL_Unknown.SeededRunPatcher.GetSeededRange(int, int)` replaces `UnityEngine.Random.Range` when seeded.
- The last point suggests that QoL draws generation randomness from **its own RNG**, not only from
  `UnityEngine.Random`. That explains why swapping `Random.state` (our `SeededCoroutine`) cannot override it.

### QoL settings

Turning off QoL's "Save and Load anytime" option does **not** stop the random seeded run (tested). The
seeding runs regardless of QoL's options.

### Casualties Together

With Together installed, Daily Seeds worlds are correct even with QoL loaded, and the log has **no**
`Random seeded run started` line. From Together's source:

- `Patches/WorldGenerationPatches.cs` — its prefix on `PreRunScript.StartRun` returns `false` and only
  opens the lobby.
- `Fullgame/CharacterSelectWait.cs` (`HostProceed`) — the world is then loaded directly through
  `WorldMP.LoadVanillaGeneratedWorld`, **without ever running `StartRun`**.
- Together also replaces `WorldGeneration.GenerateWorld` with a Harmony reverse-patched vanilla copy
  (`WorldMP.Patched_GenerateWorld`). Experiment 1 shows this is not the reason QoL is bypassed.

## Experiments

All runs: Weekly `W-2026-W49`, Relaxed, `SeedOverride` set, layer 0 seed `d549d5041f784a7c`.
Hashes are from the `[Fingerprint]` log line and `BepInEx/DailySeeds/results/*.json`.

### 1. `Debug.CleanWorldgen` — vanilla GenerateWorld via reverse patch: failed

Copies Together's `GenerateWorld` replacement (`Determinism/CleanWorldgen.cs`). QoL still logged its random
seed, and the terrain differed:

| Run | QoL seed | blocks |
|---|---|---|
| 1 | -1421500006 | `0a6fc474a5d030ad` |
| 2 | 68140954 | `4b3ef788af0f02b7` |

QoL's influence does not go through the `GenerateWorld` method body.

### 2. `Debug.DirectLaunch` — start the world without `StartRun`: works

`Run/RunStarter.cs` → `LaunchDirect`: does what the vanilla `PreRunScript.StartRun` body does
(`SaveSystem.loadedRun = false`, `WorldGeneration.runSettings = menu.runSettings`,
`startedLoading = true`, `StartCoroutine(WaitLoad())`) without calling `StartRun` itself. Only in single player;
it does nothing when Together is installed. Test: fresh game start, DS + QoL, no Together.

| Run | QoL log line | blocks | entities (count) | fluid |
|---|---|---|---|---|
| 1 | none | `0386fdedb76d8dfd` | `f40eb25e…` (2250) | `fe34e83b…` |
| 2 | none | `0386fdedb76d8dfd` | `74e92579…` (2253) | `9659cfad…` |

- QoL no longer starts its random seeded run, and the terrain is identical.
- The entity hash and the ±3 entity count also vary in runs **without** QoL and with Together: it is
  pre-existing noise in Daily Seeds' fingerprint, not caused by QoL.
- The fluid hash is stable without QoL but differs with QoL. A likely cause is QoL's changed water physics
  (README: *"water physics is more lenient"*), because the fingerprint is taken after the fluid has started
  to settle. Not proven.
- **Decision (user):** entity and fluid differences are acceptable run-to-run variance for now.

### 3. Baseline without QoL: direct launch is NOT enough (2026-11-30)

Same seed (`test1`, Weekly W49, Relaxed), save and Continue after layer 0. Mods in every run: CUCoreLib,
Comforts Unknown: Performance, Safe Spawn Fix.

| Run | layer 0 blocks | layer 1 blocks | QoL seed state (`SeedManager.IsSeeded`) |
|---|---|---|---|
| SP, no QoL (reference) | `72bd33dd135d598b` | `294064ecf5f0e786` | — |
| MP (Together) + QoL + CasPrepared | `72bd33dd135d598b` | — | — |
| SP + QoL, direct launch | `0386fdedb76d8dfd` | `e29d3737b96aa937` | layer 0: false; layer 1 (after Continue): **true** |

- With Together, QoL has no effect on generation at all: the world equals the no-QoL reference.
- In single player, QoL changes generation **even when its seed is not active**. Stage hashes diverge at
  `WorldGenerateStructures`. In addition, a stage `ScaleStructureCounts` appears; it is not in the game,
  CUCoreLib or Together, so it belongs to QoL. It takes the place of CUCoreLib's `GenerateRegisteredStructures`
  stage, and `FinishWorldGeneration` is no longer a nested stage.
- On loading a save, QoL logs `[SeededRun] Migrated save had seed 0, assigned random seed …` and its seed is
  active for the next layer. `ForeignSeedWatcher` does not catch this line; `QolSeedProbe` does.
- Experiment 2's conclusion was wrong: the two direct-launch runs matched each other, but not the reference.

**Consequence:** QoL can be allowed in multiplayer (Together) runs, but stays incompatible in single player
until QoL offers a way to leave generation alone.

## Open items

1. Apply migration 0006 on the server (`npm run db:migrate:remote`) and deploy.
2. Separately: make the entity fingerprint stable (it varies even without mods).

## For the QoL Unknown author

What would remove the need for this workaround (any one of these):

- a public flag or method to **skip QoL's seeded run and its world-generation patches for the next run** (e.g. `SeedManager.SuppressNextRun()`),
  or a check for a well-known marker set by another mod;
- or a way to **provide the seed** QoL uses, so both mods share one deterministic source;
- or exposing either of the above through CUCoreLib (same author), e.g. a seed provider hook.

Daily Seeds would then call it only during its own seeded runs, and QoL's behaviour for normal runs stays unchanged.
