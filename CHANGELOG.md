# Changelog

## 0.5.0

- The time left of the current Daily and Weekly pulses red in its last hours (4 hours of a Daily, a day of a Weekly), in the seeded-run screen and on the site.
- Run review: each layer checkpoint now carries what happened to the character so far (hits and damage taken, broken bones, lost limbs, sleeps, meals, drinks) and whether the layer was reached in a drill pod. `dr vitals` shows the counts.
- Leaderboards (game and site): a run that looks unusual next to the other players on the same world is marked "Need verifying" and keeps its place until an admin checks it; a run checked from a video is marked "Verified".
- Server: automatic checks for review (finishing the game in under 50 minutes of game time, a layer walked through far faster than everyone else on it, no damage over several layers, never eating or drinking in a long run); they only mark a run, nothing is unranked or hidden. Admin: a Review tab with each layer next to the other players, and Approve / Ask for video / Verified / notes.

## 0.4.2

- Layer fingerprints with QoL Unknown are taken at the same moment as without it (before the layer comes to life), so creatures and physics no longer change them. Worlds do not change.
- The Daily Seeds menu no longer stays dead after another mod's window closes (e.g. Casualties: Together's multiplayer menu): only what is on screen now blocks clicks. A mod drawing over the whole screen no longer blocks it either. `UI.RespectOtherModWindows = false` turns that check off; `dr gui` lists what blocks the menu and which mod draws it.
- Server: solo and multiplayer fingerprints are compared apart (Casualties: Together places the host itself, and the first layer carves the start pod around the player); a layer that the other players disagree on is not held against a run.

## 0.4.1

- Game 1.1.0 support: every save is its own slot now. A seeded run is bound to the save slot it was saved to; the game's save list marks those slots with a short code, e.g. "Ranked · WL · P · SP · VNL" (Daily/Weekly, difficulty, solo/multiplayer, category), and the seeded-run screen's Continue loads the newest one. A seeded save from before the update still resumes.
- Seasonal events follow the game's new dates (holidays from December 10 to January 4).
- During the holiday event the menu sign moves right, out from behind the tree (a placement you set yourself still wins).

## 0.4.0

- QoL Unknown is optional again: during a seeded run its world seeding is switched off (the check QoL's author pointed to), and Daily Seeds seeds the world alone. A seed gives the same world with or without QoL.
- Every generation stage is seeded on its own, so a drill pod (or any stray random roll) no longer shifts the rest of the layer. New worlds for every seed (determinism version 4).
- Layer fingerprints leave out what depends on the player's path: carried items and the pod left by a drill.
- QoL Unknown's V6 ilmenite generation changes the world, so a seeded run cannot start with it (it was Modded before); switched on during a run, it makes the run unranked. The MODS window's Adjust turns it off.
- Leaderboard: one request loads every board of the period and difficulty; Solo / Multiplayer and the category tabs switch without asking the server again.
- Site: time left in the current Daily and Weekly.

## 0.3.0

- Prepared loadout rules (CasPrepared 1.4+, interop API v2): the server hands the period's rules (budget, prices, allowed items...) to CasPrepared for the run and checks every purchase. A purchase that breaks them moves the run to Modded, with a warning in game. The rules are shown in the MODS window and on the site; without server rules CasPrepared's defaults apply.
- Site: a Mods tab lists every reviewed mod by category, with the current Prepared rules.
- Tooltips no longer show through the guide, the mod window or the feedback popup. Windows other mods draw with IMGUI (Casualties Together's menus and skin browser, config managers...) are no longer clicked through: the seeded-run screen and the panorama sign ignore the mouse under them.
- Admin: Runs / Mods / Settings tabs; rule sets (defaults per mode and dated events) in Settings; purchases and loadout problems in the run details.
- Run time is kept by Daily Seeds: game seconds the character lived (scored) and real seconds the player spent. Loading screens and pauses count in neither, and continuing a save no longer turns slept-through hours into minutes. Time scales the game never uses are recorded with the run.
- Leaderboards (game and site) show game time and real time; run details show both per layer.

## 0.2.3

- Mod window: the QoL Unknown settings that change the category are listed first (on / off, Modded or not ranked), then the mods. Adjust as Vanilla / Modded also switches those settings off (no restart needed for them); Reset puts them back.
- Wrong category? Click a mod in the list (it underlines on hover): a small popup links to Discord or to a prefilled GitHub issue for that mod.
- Daily Seeds, QoL Unknown, CUCoreLib and Casualties: Together are listed last and dimmed; they cannot be turned off or disputed.

## 0.2.2

- MODS button on the seeded-run screen (replaces the notes): its frame shows where your mods put a run (green Vanilla, blue Prepared, yellow Modded, pulsing red not ranked). Click it for every mod with its category and the reviewer's note, and to adjust the mod list as Vanilla or Modded (mods are turned off by renaming their DLL; Reset turns them back on; restart the game to apply).
- Why Start is blocked is shown when hovering the button.
- Mod list and guide open as a framed window in the middle of the screen.
- Admin page: search, sorting and scrolling for mods, unknown mods and runs; classify every unknown mod matching a search at once; run details (readable reasons, mods) on click.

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
