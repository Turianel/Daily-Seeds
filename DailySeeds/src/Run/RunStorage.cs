using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using DailySeeds.Core;
using DailySeeds.Integrity;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using UnityEngine;

namespace DailySeeds.Run
{
    /// <summary>Local files: finished run records, the daily attempt log and the save sidecar.</summary>
    internal static class RunStorage
    {
        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            Converters = { new StringEnumConverter() }
        };

        public static string RootDir => Path.Combine(BepInEx.Paths.BepInExRootPath, "DailySeeds");
        public static string ResultsDir => Path.Combine(RootDir, "results");
        private static string AttemptsPath => Path.Combine(RootDir, "attempts.json");

        public static string Serialize(object value) => JsonConvert.SerializeObject(value, Json);

        public static string WriteResult(RunRecord record)
        {
            Directory.CreateDirectory(ResultsDir);
            string path = Path.Combine(ResultsDir, record.PeriodId + "_" + record.Difficulty + "_" + record.RunId + ".json");
            File.WriteAllText(path, Serialize(record));
            return path;
        }

        public static RunRecord LatestResult()
        {
            try
            {
                if (!Directory.Exists(ResultsDir)) return null;
                string latest = null;
                DateTime latestTime = DateTime.MinValue;
                foreach (string file in Directory.GetFiles(ResultsDir, "*.json"))
                {
                    DateTime t = File.GetLastWriteTimeUtc(file);
                    if (t > latestTime)
                    {
                        latestTime = t;
                        latest = file;
                    }
                }
                return latest == null ? null : JsonConvert.DeserializeObject<RunRecord>(File.ReadAllText(latest), Json);
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not read last result: " + ex.Message);
                return null;
            }
        }

        /// <summary>Writes the server's score and category into the local result of run <paramref name="runId"/>.</summary>
        public static void UpdateServerVerdict(string runId, ServerVerdict verdict)
        {
            try
            {
                if (runId == null || !Directory.Exists(ResultsDir)) return;
                foreach (string file in Directory.GetFiles(ResultsDir, "*_" + runId + ".json"))
                {
                    RunRecord r = JsonConvert.DeserializeObject<RunRecord>(File.ReadAllText(file), Json);
                    if (r == null) continue;
                    r.Server = verdict;
                    File.WriteAllText(file, Serialize(r));
                }
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not store the server result: " + ex.Message);
            }
        }

        // ---- Daily attempt log (local guard; the server is authoritative once it exists) ----
        // Keys are "<periodId>/<difficulty>": one daily attempt per difficulty.

        // Multiplayer has its own Daily attempt per difficulty ("/mp"). Casualties Together blocks single
        // player entirely, so its presence decides the context.
        public static string AttemptKey(string periodId, string difficulty) =>
            periodId + "/" + difficulty + (Integrity.MultiplayerProbe.TogetherInstalled ? "/mp" : "");

        public static bool HasAttempted(string periodId, string difficulty) => LoadAttempts().Contains(AttemptKey(periodId, difficulty));

        public static void MarkAttempted(string periodId, string difficulty)
        {
            HashSet<string> attempts = LoadAttempts();
            if (attempts.Add(AttemptKey(periodId, difficulty))) SaveAttempts(attempts);
        }

        public static List<string> ListAttempts()
        {
            var list = new List<string>(LoadAttempts());
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Removes attempts whose key starts with <paramref name="prefix"/> (all when null). Returns the count.</summary>
        public static int ResetAttempts(string prefix)
        {
            HashSet<string> attempts = LoadAttempts();
            int removed = attempts.RemoveWhere(k => prefix == null || k.StartsWith(prefix, StringComparison.Ordinal));
            if (removed > 0) SaveAttempts(attempts);
            return removed;
        }

        private static void SaveAttempts(HashSet<string> attempts)
        {
            Directory.CreateDirectory(RootDir);
            File.WriteAllText(AttemptsPath, JsonConvert.SerializeObject(attempts));
        }

        private static HashSet<string> LoadAttempts()
        {
            try
            {
                if (File.Exists(AttemptsPath))
                    return JsonConvert.DeserializeObject<HashSet<string>>(File.ReadAllText(AttemptsPath)) ?? new HashSet<string>();
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Attempt log unreadable: " + ex.Message);
            }
            return new HashSet<string>();
        }

        // ---- Resume journal: last suspend count per run, and whether that save was already loaded ----

        private sealed class JournalEntry
        {
            public int Suspends;
            public bool Resumed;
            public DateTime Utc;
        }

        private static string JournalPath => Path.Combine(RootDir, "journal.json");

        public static (int suspends, bool resumed)? JournalRead(string runId)
        {
            Dictionary<string, JournalEntry> journal = LoadJournal();
            if (!journal.TryGetValue(runId, out JournalEntry e)) return null;
            return (e.Suspends, e.Resumed);
        }

        public static void JournalWrite(string runId, int suspends, bool resumed)
        {
            try
            {
                Dictionary<string, JournalEntry> journal = LoadJournal();
                journal[runId] = new JournalEntry { Suspends = suspends, Resumed = resumed, Utc = DateTime.UtcNow };
                Directory.CreateDirectory(RootDir);
                File.WriteAllText(JournalPath, JsonConvert.SerializeObject(journal, Formatting.Indented));
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not write the resume journal: " + ex.Message);
            }
        }

        private static Dictionary<string, JournalEntry> LoadJournal()
        {
            try
            {
                if (File.Exists(JournalPath))
                    return JsonConvert.DeserializeObject<Dictionary<string, JournalEntry>>(File.ReadAllText(JournalPath))
                           ?? new Dictionary<string, JournalEntry>();
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Resume journal unreadable: " + ex.Message);
            }
            return new Dictionary<string, JournalEntry>();
        }

        // ---- Save sidecar: binds a game save to the seeded run it belongs to ----
        // Since game 1.1.0 every save is its own slot: SaveGame writes a new persistentDataPath/<guid>.sv, the
        // menu lists them all, and loading one deletes it. A seeded save gets a sidecar named after its file
        // (BepInEx/DailySeeds/saves/<guid>.json) with the save's hash, so a swapped file is not resumed as seeded.
        // Casualties Together keeps multiplayer saves in persistentDataPath/mp_save (one save.sv per player in
        // sub-folders) while a session runs; that set has its own single sidecar and is hashed as a whole.

        private sealed class Sidecar
        {
            public string SaveSha256;
            public RunRecord Record;
        }

        private static bool MultiplayerSaves => MultiplayerProbe.SessionRunning();

        private static string SavesDir => Path.Combine(RootDir, "saves");

        private static string SlotSidecarPath(string saveFile) =>
            Path.Combine(SavesDir, Path.GetFileNameWithoutExtension(saveFile) + ".json");

        private static string MpSidecarPath => Path.Combine(Application.persistentDataPath, "dailyseeds_run_mp.json");

        /// <summary>Game save slots (persistentDataPath/*.sv), newest first, in the order the menu lists them.</summary>
        public static string[] SaveSlots()
        {
            try
            {
                return Directory.GetFiles(Application.persistentDataPath, "*.sv").OrderByDescending(File.GetLastWriteTime).ToArray();
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        /// <summary>Hash of the multiplayer save set (Casualties Together), null if none.</summary>
        private static string HashMultiplayerSaves()
        {
            string dir = Path.Combine(Application.persistentDataPath, "mp_save");
            if (!Directory.Exists(dir)) return null;
            var files = new List<string>(Directory.GetFiles(dir, "save.sv", SearchOption.AllDirectories));
            if (files.Count == 0) return null;
            files.Sort(StringComparer.OrdinalIgnoreCase);
            var sb = new System.Text.StringBuilder();
            foreach (string file in files)
                sb.Append(file.Substring(dir.Length)).Append(':').Append(IntegrityScanner.HashFileUncached(file)).Append('\n');
            return SeedMath.ToHex(SeedMath.Fnv1a64(sb.ToString())) + "-" + files.Count;
        }

        /// <summary>
        /// Binds the save just written to <paramref name="record"/>. <paramref name="before"/>: the slots that existed
        /// before SaveGame; the new slot is the one that was not there (else the newest).
        /// </summary>
        public static void WriteSidecar(RunRecord record, HashSet<string> before)
        {
            if (MultiplayerSaves)
            {
                string mpHash = HashMultiplayerSaves();
                if (mpHash == null)
                {
                    DebugLog.Warn("Multiplayer save not found after SaveGame; seeded run cannot be resumed.");
                    return;
                }
                File.WriteAllText(MpSidecarPath, Serialize(new Sidecar { SaveSha256 = mpHash, Record = record }));
                DebugLog.Verbose($"Multiplayer save bound to seeded run {record.PeriodId}/{record.Difficulty} ({mpHash.Substring(0, 12)})");
                return;
            }
            string[] slots = SaveSlots();
            string file = slots.FirstOrDefault(f => before == null || !before.Contains(f)) ?? slots.FirstOrDefault();
            string hash = IntegrityScanner.HashFileUncached(file);
            if (hash == null)
            {
                DebugLog.Warn("Save file not found after SaveGame; seeded run cannot be resumed.");
                return;
            }
            Directory.CreateDirectory(SavesDir);
            File.WriteAllText(SlotSidecarPath(file), Serialize(new Sidecar { SaveSha256 = hash, Record = record }));
            DebugLog.Verbose($"Save {Path.GetFileName(file)} bound to seeded run {record.PeriodId}/{record.Difficulty} ({hash.Substring(0, 12)})");
        }

        /// <summary>Character stored in a save slot (what the game's own save list loads with), or null.</summary>
        public static int? SaveCharacter(string saveFile)
        {
            if (string.IsNullOrEmpty(saveFile) || !File.Exists(saveFile)) return null;
            try
            {
                return (int?)Newtonsoft.Json.Linq.JObject.Parse(SaveSystem.Unzip(File.ReadAllBytes(saveFile)))["character"];
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static HashSet<string> SnapshotSlots() => new HashSet<string>(SaveSlots(), StringComparer.OrdinalIgnoreCase);

        private static RunRecord ReadSidecar(string path, string expectedHash)
        {
            if (!File.Exists(path) || expectedHash == null) return null;
            try
            {
                Sidecar sidecar = JsonConvert.DeserializeObject<Sidecar>(File.ReadAllText(path), Json);
                return sidecar?.Record != null && sidecar.SaveSha256 == expectedHash ? sidecar.Record : null;
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Sidecar unreadable: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// The seeded run bound to save slot <paramref name="saveFile"/> (or, in a multiplayer session, to the
        /// multiplayer save set), null for a vanilla save. Does not consume the sidecar.
        /// </summary>
        public static RunRecord PeekSidecar(string saveFile)
        {
            if (MultiplayerSaves) return ReadSidecar(MpSidecarPath, HashMultiplayerSaves());
            if (string.IsNullOrEmpty(saveFile)) return null;
            string path = SlotSidecarPath(saveFile);
            return File.Exists(path) ? ReadSidecar(path, IntegrityScanner.HashFileUncached(saveFile)) : null;
        }

        /// <summary>The newest save slot bound to a seeded run (the multiplayer set in a session), or null.</summary>
        public static (string file, RunRecord record) LatestSeededSave()
        {
            if (MultiplayerSaves)
            {
                RunRecord mp = PeekSidecar(null);
                return mp == null ? (null, null) : ("", mp);
            }
            foreach (string file in SaveSlots())
            {
                RunRecord r = PeekSidecar(file);
                if (r != null) return (file, r);
            }
            return (null, null);
        }

        /// <summary>Removes the sidecar of a resumed save (the game deletes the save file itself on load).</summary>
        public static void ConsumeSidecar(string saveFile)
        {
            if (MultiplayerSaves) TryDelete(MpSidecarPath);
            else if (!string.IsNullOrEmpty(saveFile)) TryDelete(SlotSidecarPath(saveFile));
        }

        /// <summary>
        /// Menu start: moves the pre-1.1.0 single sidecar (bound to save.sv, which the game now lists as one slot)
        /// to the per-slot folder, and drops sidecars whose save no longer exists.
        /// </summary>
        public static void TidySidecars()
        {
            try
            {
                string legacy = Path.Combine(Application.persistentDataPath, "dailyseeds_run.json");
                string legacySave = Path.Combine(Application.persistentDataPath, "save.sv");
                if (File.Exists(legacy))
                {
                    if (File.Exists(legacySave))
                    {
                        Directory.CreateDirectory(SavesDir);
                        File.Copy(legacy, SlotSidecarPath(legacySave), overwrite: true);
                    }
                    TryDelete(legacy);
                }
                if (!Directory.Exists(SavesDir)) return;
                var slots = new HashSet<string>(SaveSlots().Select(Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
                foreach (string sidecar in Directory.GetFiles(SavesDir, "*.json"))
                    if (!slots.Contains(Path.GetFileNameWithoutExtension(sidecar))) TryDelete(sidecar);
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not tidy save sidecars: " + ex.Message);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // ignored
            }
        }

        /// <summary>Every local result.</summary>
        public static List<RunRecord> ListAllResults()
        {
            var list = new List<RunRecord>();
            try
            {
                if (!Directory.Exists(ResultsDir)) return list;
                foreach (string file in Directory.GetFiles(ResultsDir, "*.json"))
                {
                    try
                    {
                        RunRecord r = JsonConvert.DeserializeObject<RunRecord>(File.ReadAllText(file), Json);
                        if (r != null) list.Add(r);
                    }
                    catch (Exception)
                    {
                        // skip unreadable result
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not list results: " + ex.Message);
            }
            return list;
        }

        /// <summary>Local results of one period and difficulty, newest first.</summary>
        public static List<RunRecord> ListResults(string periodId, string difficulty)
        {
            var list = new List<RunRecord>();
            try
            {
                if (!Directory.Exists(ResultsDir)) return list;
                foreach (string file in Directory.GetFiles(ResultsDir, periodId + "_" + difficulty + "_*.json"))
                {
                    try
                    {
                        RunRecord r = JsonConvert.DeserializeObject<RunRecord>(File.ReadAllText(file), Json);
                        if (r != null) list.Add(r);
                    }
                    catch (Exception)
                    {
                        // skip unreadable result
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not list results: " + ex.Message);
            }
            list.Sort((x, y) => y.StartedUtc.CompareTo(x.StartedUtc));
            return list;
        }
    }
}
