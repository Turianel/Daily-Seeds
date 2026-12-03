# Changelog

## 0.2.1

- Thunderstore package: only the plugin DLL (no other changes).

## 0.2.0 (public alpha)

- **QoL Unknown is now required.** It generates the seeded world from the Daily Seeds seed, in single player and multiplayer, and its mid-layer saves keep working. With its default options runs stay Vanilla. Thanks to Dune (LeaderboardMod) for the approach.
- Worlds changed for every seed (determinism version 3).
- Click a leaderboard row (in game or on the site) to see the run's mods and when each layer was reached.
- QoL Unknown options safespawn, autosaveonexit, deleteautosaveondeath, besttoolefficiency and additionalrecipes no longer put a run in Modded. Skill allocation counts only when a starting STR / RES / INT value is entered.
- Server: groundwork for a player rating (points for period leaders), not active yet.

## 0.1.1

- QoL Unknown works in multiplayer (Casualties: Together). Single player is still blocked.
- QoL Unknown's own seed is checked on every layer; a run it reseeds is not ranked.
- Multiplayer cheats (`sv_cheats`) block the start and make a run unranked.
- Menu notes no longer overflow the screen.

## 0.1.0

First test build (pre-release).

- Daily and Weekly seeded runs: every player gets the same world for each difficulty preset.
- Seeded-runs menu from a sign on the main menu panorama: mode, difficulty, character, leaderboard and an in-game guide.
- Online leaderboard with Steam sign-in (persona name and avatar only), on four levels: Solo / Multiplayer, Daily / Weekly, Vanilla / Prepared / Modded, difficulty.
- Score: depth, finishing layer 10, the ending, minus in-game time.
- Casualties: Together support: the host starts the seeded run, Daily attempts are counted separately for multiplayer.
- Offline mode when the server cannot be reached (local world, unranked).
- Results are kept in an outbox and sent again if the connection drops.
- Game updates: the server detects builds that change world generation and starts new leaderboards; other updates change nothing.
- QoL Unknown is not compatible yet (it replaces the world seed).
