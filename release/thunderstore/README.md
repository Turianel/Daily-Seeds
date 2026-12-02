# Daily Seeds

Everyone plays the same world and competes on a shared online leaderboard.

- **Daily**: a new world every day (UTC). One attempt per difficulty.
- **Weekly**: a new world every Monday (UTC). Unlimited attempts; your best run counts.

Each difficulty preset (Tough, Relaxed, Paradise, Desolate, Unchipped, Endless) has its own world and its own leaderboard.

Public leaderboard: <https://dailyseeds.dailyseeds-server.workers.dev/leaderboard>

> **Public alpha.** Expect bugs, and leaderboards may be reset while testing. Please report problems on [GitHub](https://github.com/Turianel/Daily-Seeds/issues) and attach `BepInEx/LogOutput.log`.

## Requirements

- Steam version of the game: the leaderboard signs you in with Steam. Without a connection you can still play offline, but those runs are not ranked.
- **QoL Unknown** (installed automatically as a dependency): it generates the seeded world.
- Optional: **Casualties: Together** for multiplayer seeded runs. Only the host needs Daily Seeds.

## How to play

1. On the main menu, click the **Daily Seeds** sign.
2. Pick **Daily** or **Weekly**, then a difficulty, then press **Next**.
3. Choose a character and press **Start**.

The right side shows the leaderboard; click a row to see that run's mods and layers. **? How it works** opens the in-game guide.

You can continue a seeded run with the normal save and exit at the end of a layer. Continue before the period ends and keep the same mods.

## Score

| | Points |
|---|---|
| Depth on the way down (layers 1 to 10) | +10 per metre |
| Finishing layer 10 | +20000 |
| Reaching an ending (the credits) | +2000 |
| In-game time | −1 per second |

## Leaderboards

1. **Solo or Multiplayer.**
2. **Daily or Weekly.**
3. **Vanilla, Prepared or Modded.** Vanilla: no mods that change the game (libraries, approved fixes and QoL Unknown with its default gameplay options are fine). Prepared: loadout mods. Modded: any other gameplay mod. Mods the server does not know yet count as Modded until they are reviewed.
4. **Difficulty.**

A run is not ranked if cheats were used, the run settings differ from the preset, an older save was loaded, or mods changed during the run.

## Data sent to the server

Your SteamID (only to confirm you own the game, never shown), your Steam name and avatar (shown on the leaderboard), the list of installed mods, the game version, the run statistics and a fingerprint of each generated layer. Nothing else.
