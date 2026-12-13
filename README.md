<p align="center"> 
<img width="336" height="336" alt="DailySeedsIcon" src="https://github.com/user-attachments/assets/85cd4b8d-3836-4af9-b791-e6ca2ee68136" />


<h1 align="center"> Daily Seeds </h1>


A BepInEx mod for **Casualties: Unknown**: Gives players to run the same world and competes on a shared online leaderboard.

- **Daily**: a new world every day (UTC). One attempt per difficulty.
- **Weekly**: a new world every Monday (UTC). Unlimited attempts; your best run counts.

Each difficulty preset (Tough, Relaxed, Paradise, Desolate, Unchipped, Endless) has its own world and its own leaderboard.

Public leaderboard: <https://dailyseeds.dailyseeds-server.workers.dev/leaderboard>

> **Status: public alpha.** Expect bugs, and leaderboards may be reset while testing. Please report problems in [Issues](../../issues) and attach `BepInEx/LogOutput.log`.

## Installation

**With a mod manager (Thunderstore / r2modman):** install Daily Seeds; BepInEx comes with it.

**By hand (GitHub or Nexus Mods):**

1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (x64, Mono) in the game folder.
2. Download [`DailySeeds.zip`](../../releases/latest/download/DailySeeds.zip) (latest release; older ones are in [Releases](../../releases)).
3. Extract it into `Casualties Unknown/BepInEx/plugins/`, so you get `BepInEx/plugins/DailySeeds/DailySeeds.dll`.

You need the Steam version of the game, because the leaderboard signs you in with Steam. Without a connection you can still play offline, but those runs are not ranked.

**Optional:** [Casualties: Together](https://thunderstore.io/c/casualties-unknown/) for multiplayer seeded runs. Only the host needs Daily Seeds.

## How to play

1. On the main menu, click the **Daily Seeds** on main screen.
2. Pick **Daily** or **Weekly**, then a difficulty, then press **Next**.
3. Choose a character and press **Start**.

The right side of the screen shows the leaderboard for your selection. **? How it works** opens the in-game guide.

You can continue a seeded run with the normal save and exit at the end of a layer. Continue before the period ends and keep the same mods.

## Score

| | Points |
|---|---|
| Depth on the way down (layers 1 to 10) | +10 per metre |
| Finishing layer 10 | +20000 |
| Reaching an ending (the credits) | +2000 |
| In-game time | −1 per second |

Time is the game time your character lived, not real time: the game's own time skip is allowed and counts in full. Loading screens and pauses do not count, so a fast PC gives no advantage. The leaderboard also shows the real time the player spent. Equal scores go to whoever finished first.

## Leaderboards

Every result lands on exactly one board. The board is chosen in four steps:

1. **Solo or Multiplayer.** Runs played in a Casualties: Together session have their own boards.
2. **Daily or Weekly.**
3. **Vanilla, Prepared or Modded.**
   - *Vanilla*: no mods that change the game. Libraries and approved fixes are fine.
   - *Prepared*: loadout mods that change your starting gear (Casualties: Prepared, Starter Kits).
   - *Modded*: any other gameplay mod, even together with a loadout mod. Mods the server does not know yet count as Modded until they are reviewed.
4. **Difficulty.**
Note: if you think that some mods can be count as Vanilla-like, you can ask me for add it into Vanilla list.

Daily attempts are counted separately for solo and multiplayer.

A run is **not ranked** in any of these cases:

- cheats or console commands that disable achievements were used;
- multiplayer cheats (`sv_cheats`) were turned on;
- the run settings differ from the chosen preset;
- an older save was loaded;
- mods or game files changed during the run.

## How it works

The game has no seeds of its own. Daily Seeds makes world generation deterministic:

- **Generation.** Every generation step of a layer is seeded from the run seed and the layer, so a drill pod or a mod rolling extra random numbers does not shift the rest of the world. With QoL Unknown installed, its own seeding is switched off during seeded runs, so the world is the same with or without it.
- **Spawned objects.** Objects that roll their contents on spawn (corpses, loot and so on) use the same per-layer seed.
- **Run seed.** The server hands out the run seed for each period and difficulty.

After every layer, the mod sends a fingerprint of the generated world to the server. The server uses it to check that all players really got the same world.

When a game update changes world generation, the server notices from those fingerprints. It closes the running leaderboards and starts new ones. Updates that do not touch generation change nothing.

The server is a Cloudflare Worker with a D1 database (see [`server/`](server/)). Design notes are in [`DESIGN.md`](DESIGN.md).

### Data sent to the server

- **Your SteamID**, only to confirm you own the game. It is never shown.
- **Your Steam name and avatar**, shown on the leaderboard.
- **Run data**:
  - the list of installed mods (name, version, file hash);
  - the game version;
  - the run statistics;
  - a fingerprint of each generated layer.

Nothing else is collected.

## Compatibility

| Mod | Status |
|---|---|
| Casualties: Together | Supported (multiplayer boards) |
| CUCoreLib | Fine (Vanilla) |
| Safe Spawn Fix | Fine (Vanilla) |
| Casualties: Prepared, Starter Kits | Prepared boards |
| QoL Unknown | Recommended, not required. Default options stay Vanilla; its gameplay options mean Modded; V6 ilmenite generation changes the world and is not allowed |
| Other gameplay mods | Modded boards |

### For mod authors

If your mod changes world generation or seeds `UnityEngine.Random` on its own, please leave generation alone while a seeded run is active. Daily Seeds (plugin GUID `dailyseeds.cu`) exposes:

```csharp
DailySeeds.DailySeedsApi.SeededRunActive // bool: a seeded run is armed or being played
DailySeeds.DailySeedsApi.RunSeed         // string (hex) or null
```

The flag is already true inside a `PreRunScript.StartRun` prefix. It stays true through the Casualties: Together lobby and the whole run. You can read it by reflection, so no hard dependency is needed.

## Building from source

Requirements: .NET SDK and the game installed. The game folder is detected automatically from the usual Steam locations; otherwise set `ManualBaseGamePath` in [`DailySeeds/vars.targets`](DailySeeds/vars.targets).

```
dotnet build DailySeeds                           # Debug, copied into BepInEx/plugins/DailySeeds
python release/release.py 0.2.0 --dry-run         # Release zips in release/out/
```

Server: see [`server/README.md`](server/README.md).

## TODO

- [ ] **Menu art**: a proper sprite for the seeded-runs sign (`assets/menu_button.png`) and a mod icon.
- [ ] **Menu style**: virtual-simulation terminal look.
- [ ] **More testing**:
  - multiplayer runs;
  - continuing saved runs;
  - result delivery after connection loss;
  - game-update handling.
- [ ] **Prepared rules**: shared loadout rules per period for loadout mods ([`LOADOUT_CONTRACT.md`](LOADOUT_CONTRACT.md), after 1.0).
- [x] **Publishing**: Thunderstore and Nexus Mods packages (`release/release.py`, `.github/workflows/publish.yml`).
- [ ] **1.0 release.**
- [ ] **further updates and events**

## License

[MIT](LICENSE): free to use, modify and share, as long as the copyright notice (Turianel Black) is kept.
