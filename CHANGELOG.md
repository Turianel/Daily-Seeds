# Changelog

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
