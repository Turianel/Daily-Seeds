using System;
using System.Globalization;

namespace DailySeeds.Core
{
    public enum RunMode
    {
        Daily,
        Weekly
    }

    /// <summary>A leaderboard period (one UTC day or one ISO week).</summary>
    public sealed class SeedPeriod
    {
        public RunMode Mode { get; }
        public string Id { get; }
        public DateTime StartUtc { get; }
        public DateTime EndUtc { get; }

        public SeedPeriod(RunMode mode, string id, DateTime startUtc, DateTime endUtc)
        {
            Mode = mode;
            Id = id;
            StartUtc = startUtc;
            EndUtc = endUtc;
        }

        public TimeSpan TimeLeft(DateTime utcNow) => EndUtc - utcNow;

        public override string ToString() => Id;
    }

    /// <summary>
    /// Computes the current period for each mode. All boundaries are UTC so every player
    /// shares the same period regardless of their local time zone.
    /// </summary>
    public static class SeedSchedule
    {
        public static SeedPeriod Current(RunMode mode) => ForInstant(mode, DateTime.UtcNow);

        public static SeedPeriod ForInstant(RunMode mode, DateTime utc)
        {
            DateTime day = utc.Date;
            if (mode == RunMode.Daily)
            {
                string id = "D-" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return new SeedPeriod(mode, id, day, day.AddDays(1));
            }

            // ISO 8601 week: weeks start on Monday, week 1 contains the first Thursday.
            int dayOfWeek = ((int)day.DayOfWeek + 6) % 7; // Monday = 0
            DateTime monday = day.AddDays(-dayOfWeek);
            DateTime thursday = monday.AddDays(3);
            int isoYear = thursday.Year;
            int week = (thursday.DayOfYear - 1) / 7 + 1;
            string weekId = string.Format(CultureInfo.InvariantCulture, "W-{0}-W{1:00}", isoYear, week);
            return new SeedPeriod(mode, weekId, monday, monday.AddDays(7));
        }

        /// <summary>
        /// Local seed derivation. The ranked seed will later come from the server so it cannot be
        /// scouted before the period opens; until then a configurable salt is used.
        /// </summary>
        public static ulong DeriveRunSeed(SeedPeriod period, string difficulty, string salt)
        {
            return SeedMath.SplitMix64(SeedMath.Fnv1a64((salt ?? string.Empty) + "|" + period.Id + "|" + difficulty));
        }
    }
}
