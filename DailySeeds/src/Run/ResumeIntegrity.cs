using System;
using System.Collections.Generic;
using System.Linq;
using DailySeeds.Core;
using DailySeeds.Integrity;

namespace DailySeeds.Run
{
    public sealed class ResumeEntry
    {
        public DateTime Utc;
        public int Suspends;
        public List<string> Notes = new List<string>();
    }

    /// <summary>
    /// Checks made when a suspended seeded run is resumed from its save:
    ///  - mods / game files must be the same as at run start;
    ///  - the run's period must not have ended;
    ///  - the save must be the latest one of this run (local journal, see RunStorage).
    /// The journal only defends against casual save copying; the server's layer checkpoints are
    /// the authoritative check once they exist.
    /// </summary>
    internal static class ResumeIntegrity
    {
        /// <summary>Called on the vanilla save-and-exit, before the sidecar is written.</summary>
        public static void OnSuspend(RunRecord record)
        {
            record.Suspends++;
            RunStorage.JournalWrite(record.RunId, record.Suspends, resumed: false);

            SeedPeriod period = SeedSchedule.ForInstant(record.Mode, record.StartedUtc);
            string message = $"Seeded run saved. Resume it before {period.EndUtc:yyyy-MM-dd HH:mm} UTC with the same mods, " +
                             "otherwise the result will not count. Loading an older copy of this save makes the run unranked.";
            DebugLog.Info(message);
            if (PlayerCamera.main != null) PlayerCamera.main.DoAlert(message);
        }

        /// <summary>Called when the seeded run bound to a loaded save is activated.</summary>
        public static void OnResume(RunRecord record)
        {
            var entry = new ResumeEntry { Utc = DateTime.UtcNow, Suspends = record.Suspends };

            // 1. Same mods and game files as at the start of the run.
            IntegrityReport now = IntegrityScanner.Scan();
            List<string> diffs = Compare(record.Integrity, now);
            if (diffs.Count > 0)
            {
                record.Integrity.ModsChangedOnResume = true;
                entry.Notes.AddRange(diffs);
                DebugLog.Warn("Mods or game files changed since the run started: " + string.Join("; ", diffs) + ". This run will not be ranked.");
            }
            if (IncompatibleMods.DetectLoaded().Count > 0)
            {
                record.Integrity.ModsChangedOnResume = true;
                entry.Notes.Add("incompatible mod loaded");
            }
            if (SteamManager.disableAchievements && !record.Integrity.CheatsUsed)
            {
                record.Integrity.CheatsUsed = true;
                entry.Notes.Add("achievements disabled at resume");
                DebugLog.Warn("Cheats were used this session: this run will not be ranked.");
            }

            // 2. Still inside the run's period.
            SeedPeriod period = SeedSchedule.ForInstant(record.Mode, record.StartedUtc);
            if (entry.Utc >= period.EndUtc)
            {
                record.Integrity.ResumedAfterPeriodEnd = true;
                entry.Notes.Add($"resumed after the end of {period.Id}");
                DebugLog.Warn($"Period {period.Id} has ended ({period.EndUtc:yyyy-MM-dd HH:mm} UTC): this result will not count.");
            }

            // 3. The save is the latest one of this run.
            (int suspends, bool resumed)? journal = RunStorage.JournalRead(record.RunId);
            if (journal == null)
            {
                entry.Notes.Add("no local journal entry");
                DebugLog.Verbose("No local journal entry for this run (journal deleted or another machine).");
            }
            else if (journal.Value.suspends != record.Suspends || journal.Value.resumed)
            {
                record.Integrity.SaveRestoreSuspected = true;
                entry.Notes.Add($"save copy: journal suspends={journal.Value.suspends} resumed={journal.Value.resumed}, save suspends={record.Suspends}");
                DebugLog.Warn("This save was already loaded or is an older copy: this run will not be ranked.");
            }
            RunStorage.JournalWrite(record.RunId, record.Suspends, resumed: true);

            record.Resumes.Add(entry);
            if (entry.Notes.Count == 0) DebugLog.Verbose("Resume checks passed.");
        }

        private static List<string> Compare(IntegrityReport start, IntegrityReport now)
        {
            var diffs = new List<string>();
            if (start == null) return diffs;

            if (start.GameAssemblySha256 != now.GameAssemblySha256) diffs.Add("game assembly changed");

            Dictionary<string, PluginEntry> a = start.Plugins.ToDictionary(p => p.Guid, p => p);
            Dictionary<string, PluginEntry> b = now.Plugins.ToDictionary(p => p.Guid, p => p);
            foreach (string guid in a.Keys.Where(g => !b.ContainsKey(g))) diffs.Add("plugin removed: " + guid);
            foreach (string guid in b.Keys.Where(g => !a.ContainsKey(g))) diffs.Add("plugin added: " + guid);
            foreach (string guid in a.Keys.Where(b.ContainsKey))
            {
                if (a[guid].Sha256 != b[guid].Sha256 || a[guid].Version != b[guid].Version) diffs.Add("plugin changed: " + guid);
            }

            if (!start.PreloaderPatchers.OrderBy(x => x).SequenceEqual(now.PreloaderPatchers.OrderBy(x => x)))
                diffs.Add("preloader patchers changed");

            var ownersA = new HashSet<string>(start.HarmonyOwners.Keys);
            var ownersB = new HashSet<string>(now.HarmonyOwners.Keys);
            if (!ownersA.SetEquals(ownersB)) diffs.Add("Harmony patch owners changed");
            return diffs;
        }
    }
}
