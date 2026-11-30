# QoL Unknown compatibility — investigation notes

**Status (2026-11-30):** no single-player solution. Direct launch (`Debug.DirectLaunch`) avoids QoL's random
seed, but QoL still changes generation (experiment 3). In multiplayer (Casualties Together) QoL has no effect
on generation. QoL Unknown is still listed as incompatible in `Integrity/IncompatibleMods.cs`.
`Integrity/QolSeedProbe.cs` reads QoL's seed state (read-only, the fields CUCoreLib reads) on every layer and
flags the run when it is active.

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

## Current code state

| File | State |
|---|---|
| `Integrity/IncompatibleMods.cs` | QoL (GUID `org.bepinex.plugins.qol_unknown`, also `qolunknown` and the plugin name) blocks seeded runs only while Casualties Together is **not** installed |
| `Integrity/QolSeedProbe.cs` | reads `SeedManager.IsSeeded` / `CurrentSeed` on every layer; when seeded, the run is flagged (`SeedOverriddenByMod`, NOT SEEDED) and a fresh online run is cancelled |
| `Integrity/ForeignSeedWatcher.cs` | kept: flags the run when QoL logs `Random seeded run started` |
| `UI/DebugCommands.cs` | `dr qol`: QoL settings and seed state |
| Direct launch, `CleanWorldgen` | removed (did not help; see experiments 1-3) |

Server: QoL must be set from `banned` to `vanilla` in `/admin`, otherwise multiplayer runs with QoL stay unranked.
Its gameplay options still move a run to Modded through `QolOptions`.

## Open items

1. ~~Multiplayer check~~ done (2026-11-30): Together + QoL, save and Continue: layer 0 `72bd33dd135d598b`, layer 1
   `294064ecf5f0e786`, `seeded=False` on both. Identical to the no-QoL reference.
2. Single player needs the QoL author: a way to turn off its generation patches (including `ScaleStructureCounts`)
   and its seeding during a seeded run. Turning off its Safe spawn option does not help (tested: still `0386fded…`).
3. Separately: make the entity fingerprint stable (it varies even without mods).

## For the QoL Unknown author

What would remove the need for this workaround (any one of these):

- a public flag or method to **skip QoL's seeded run and its world-generation patches for the next run** (e.g. `SeedManager.SuppressNextRun()`),
  or a check for a well-known marker set by another mod;
- or a way to **provide the seed** QoL uses, so both mods share one deterministic source;
- or exposing either of the above through CUCoreLib (same author), e.g. a seed provider hook.

Daily Seeds would then call it only during its own seeded runs, and QoL's behaviour for normal runs stays unchanged.
