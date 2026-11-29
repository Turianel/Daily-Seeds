using DailySeeds.Core;

namespace DailySeeds
{
    /// <summary>
    /// Public, stable surface for other mods (soft dependency: check that the plugin "dailyseeds.cu" is
    /// loaded, then read these by reflection or a direct reference).
    ///
    /// Mods with their own seeding (e.g. a random-seed feature) should leave world generation alone while
    /// <see cref="SeededRunActive"/> is true. It turns true before Daily Seeds calls PreRunScript.StartRun
    /// (so a StartRun prefix already sees it), stays true through the lobby of Casualties Together and the
    /// whole run, and turns false when the run ends or the armed run is dropped.
    /// </summary>
    public static class DailySeedsApi
    {
        /// <summary>A seeded run is armed (about to load) or being played.</summary>
        public static bool SeededRunActive => RunContext.Active || RunContext.Pending != null || RunContext.PendingResume != null;

        /// <summary>Run seed of the armed or active seeded run (hex), null when none.</summary>
        public static string RunSeed => RunContext.Current?.RunSeed ?? RunContext.Pending?.RunSeed ?? RunContext.PendingResume?.RunSeed;

        /// <summary>API version; bumped only for breaking changes.</summary>
        public const int Version = 1;
    }
}
