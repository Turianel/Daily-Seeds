namespace DailySeeds.UI
{
    /// <summary>Text of the in-game guide (the "?" button). Rich text for TextMeshPro.</summary>
    internal static class GuideText
    {
        public const string LeaderboardUrl = "https://dailyseeds.dailyseeds-server.workers.dev/leaderboard";

        /// <summary>Feedback on a mod's category: a prefilled GitHub issue, or the Discord invite (button hidden while empty).</summary>
        public const string IssuesUrl = "https://github.com/Turianel/Daily-Seeds/issues/new";
        public const string DiscordUrl = "https://discord.gg/targetplanet";

        public static readonly (string title, string body)[] Sections =
        {
            ("Daily Seeds",
             "Every player gets the same world and competes on one leaderboard.\n" +
             "<color=#ffc300>Daily</color>: a new world every day (UTC). One attempt per difficulty.\n" +
             "<color=#ffc300>Weekly</color>: a new world every Monday (UTC). Unlimited attempts, your best run counts."),

            ("How to play",
             "Pick a mode and a difficulty, press Next, choose your character and press Start.\n" +
             "Each difficulty (Tough, Relaxed, Paradise, Desolate, Unchipped, Endless) has its own world and its own leaderboard. " +
             "You can select a difficulty you already played today to look at its leaderboard; only starting it is blocked.\n" +
             "Click a leaderboard row to see the mods and layers of that run."),

            ("Score",
             "+10 per metre on the way down (layers 1 to 10).\n" +
             "+20000 for finishing layer 10 and starting the climb back up.\n" +
             "+2000 for reaching an ending (the credits).\n" +
             "-1 per second of in-game time (what your character lived). The game's own time skip is allowed and counts in full. Loading screens and pauses do not count.\n" +
             "In Endless, depth is everything. Equal scores go to whoever finished first."),

            ("Saving and continuing",
             "Use the normal save and exit at the end of a layer to continue later, with the vanilla Continue button or the Continue card on the seeded-run screen.\n" +
             "Continue before the period ends and with the same mods. Loading an older copy of the save, or changing mods in between, makes the run unranked."),

            ("Leaderboards",
             "Every result lands on exactly one board, chosen in this order:\n" +
             "1. <color=#ffc300>Solo or Multiplayer</color>: runs played in a Casualties Together session have their own boards.\n" +
             "2. <color=#ffc300>Daily or Weekly</color>.\n" +
             "3. <color=#ffc300>Vanilla, Prepared or Modded</color>. Vanilla: no mods that change the game (libraries and approved fixes are fine). " +
             "Prepared: loadout mods that change your starting gear. Modded: any other gameplay mod, even together with a loadout mod. " +
             "Mods the server does not know yet count as Modded until they are reviewed. " +
             "The MODS button (bottom left) shows where your current mods put a run, and can turn off the mods that keep you off a board.\n" +
             "4. <color=#ffc300>Difficulty</color>.\n" +
             "Daily attempts are counted separately for solo and multiplayer.\n" +
             "QoL Unknown is supported: the world is the same with or without it. With its default options the run stays Vanilla; its gameplay options put the run on the Modded boards."),

            ("Fair play",
             "A run is not ranked if cheats or console commands that disable achievements were used, if multiplayer cheats (the lobby rule sv_cheats) were on, if the run settings differ from the chosen preset, " +
             "if an older save was loaded, or if mods or game files changed during the run. Suspicious results can be removed by moderation."),

            ("Multiplayer",
             "The host starts the seeded run from this screen, then launches it from the lobby as usual. Players who join do not need Daily Seeds. " +
             "The run is recorded once, for the host."),

            ("Offline",
             "If the leaderboard server cannot be reached, you can still play the period offline. Offline runs use a local world and are never ranked."),

            ("Game updates",
             "If a game update changes how worlds are generated, the running leaderboards close and new ones start, with fresh Daily attempts. " +
             "Updates that do not touch world generation change nothing."),

            ("Data sent to the server",
             "Your SteamID, to confirm the game is yours. It is never shown.\n" +
             "Your Steam name and avatar, shown on the leaderboard.\n" +
             "The list of installed mods (name, version, file hash), the game version, the run statistics and a fingerprint of each generated layer.\n" +
             "Nothing else is collected."),

            ("Leaderboard on the web",
             "<color=#ffc300>" + LeaderboardUrl + "</color>")
        };
    }
}
