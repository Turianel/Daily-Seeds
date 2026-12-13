using System;
using BepInEx.Logging;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Interim protection until QoL Unknown can skip its own seeding during a Daily Seeds run: listens to
    /// the BepInEx log (the standard listener mechanism, nothing inside QoL) for QoL announcing its random
    /// seeded run. QoL logs it inside StartRun, before the world is generated, and the seed also survives a
    /// refused StartRun into the next run, so the flag stays up until a world has actually been generated.
    /// </summary>
    internal sealed class ForeignSeedWatcher : ILogListener
    {
        private const string QolSource = "QoL Unknown";
        private const string QolSeedMessage = "Random seeded run started";

        /// <summary>A foreign seed is waiting for the next world generation.</summary>
        public static bool Pending { get; private set; }
        public static string LastMessage { get; private set; }

        public static void Install() => Logger.Listeners.Add(new ForeignSeedWatcher());

        /// <summary>Called once the world scene has started (the foreign seed is used or gone).</summary>
        public static void Consume()
        {
            Pending = false;
            LastMessage = null;
        }

        public void LogEvent(object sender, LogEventArgs e)
        {
            try
            {
                // With its world seeding switched off (QolGate), QoL's own random seed no longer reaches the world.
                if (e.Source?.SourceName != QolSource || QolGate.Active) return;
                string text = e.Data?.ToString();
                if (text == null || !text.StartsWith(QolSeedMessage, StringComparison.Ordinal)) return;
                Pending = true;
                LastMessage = text;
            }
            catch (Exception)
            {
                // never break logging
            }
        }

        public void Dispose()
        {
        }
    }
}
