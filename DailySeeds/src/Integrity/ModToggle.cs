using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using DailySeeds.Core;
using Newtonsoft.Json;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// "Adjust mod list" in the mod panel: turns plugins off by renaming their DLL to *.dll.dsoff (BepInEx loads
    /// only *.dll), and back on with Reset. The player restarts the game. Only plugin DLLs inside BepInEx/plugins
    /// are touched; every rename is recorded in BepInEx/DailySeeds/disabled-mods.json so Reset restores exactly
    /// those. A loaded DLL that Windows keeps locked is renamed by a small PowerShell job when the game exits.
    /// </summary>
    internal static class ModToggle
    {
        public const string Suffix = ".dsoff";

        public sealed class Record
        {
            public string Original, Guid, Name, Version;
        }

        public sealed class Result
        {
            public readonly List<string> Done = new List<string>();
            public readonly List<string> Skipped = new List<string>();
            public bool Deferred;
        }

        private static List<Record> _records;
        private static int _jobPid;

        private static string StatePath => Path.Combine(Paths.BepInExRootPath, "DailySeeds", "disabled-mods.json");

        public static List<Record> Records
        {
            get
            {
                if (_records != null) return _records;
                _records = new List<Record>();
                try
                {
                    if (File.Exists(StatePath))
                        _records = JsonConvert.DeserializeObject<List<Record>>(File.ReadAllText(StatePath)) ?? new List<Record>();
                }
                catch (Exception e)
                {
                    DebugLog.Warn("Could not read the disabled-mod list: " + e.Message);
                }
                return _records;
            }
        }

        public static bool IsMarked(string location) =>
            !string.IsNullOrEmpty(location) && Records.Any(r => SamePath(r.Original, location));

        public static bool IsRenamed(Record r) => File.Exists(r.Original + Suffix) && !File.Exists(r.Original);

        public static bool HasChanges => Records.Count > 0 || StrayFiles().Any();

        /// <summary>Turns off <paramref name="targets"/>; a DLL shared with a kept plugin, or needed by one, stays.</summary>
        public static Result Disable(IEnumerable<ModLine> targets, IEnumerable<ModLine> keep)
        {
            var result = new Result();
            List<ModLine> kept = keep.Where(k => k.Info != null).ToList();
            var deferred = new List<string>();
            foreach (IGrouping<string, ModLine> file in targets.Where(t => t.Info != null && !t.DisabledPending)
                         .GroupBy(t => Path.GetFullPath(t.Location), StringComparer.OrdinalIgnoreCase))
            {
                string path = file.Key, names = string.Join(", ", file.Select(t => t.Name));
                if (!IsUnder(path, Paths.PluginPath) || !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    result.Skipped.Add($"{names}: not a plugin DLL in BepInEx/plugins");
                    continue;
                }
                ModLine sharing = kept.FirstOrDefault(k => SamePath(k.Location, path));
                if (sharing != null)
                {
                    result.Skipped.Add($"{names}: same file as {sharing.Name}");
                    continue;
                }
                ModLine needs = kept.FirstOrDefault(k => file.Any(t => HardDependsOn(k, t.Guid)));
                if (needs != null)
                {
                    result.Skipped.Add($"{names}: needed by {needs.Name}");
                    continue;
                }
                try
                {
                    File.Move(path, path + Suffix);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    deferred.Add(path); // in use: renamed when the game exits
                }
                foreach (ModLine t in file)
                    Records.Add(new Record { Original = path, Guid = t.Guid, Name = t.Name, Version = t.Version });
                result.Done.Add(names);
            }
            Save();
            if (deferred.Count > 0) result.Deferred = StartExitJob(deferred);
            DebugLog.Info($"Mod list adjusted: disabled {result.Done.Count} file(s)" + (deferred.Count > 0 ? $", {deferred.Count} after the game exits" : "") +
                          (result.Skipped.Count > 0 ? "; kept " + string.Join("; ", result.Skipped) : ""));
            return result;
        }

        /// <summary>Turns every mod Daily Seeds disabled back on (also *.dsoff files without a record).</summary>
        public static Result Reset()
        {
            var result = new Result();
            StopExitJob();
            var files = Records.Select(r => r.Original + Suffix).Concat(StrayFiles())
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string renamed in files)
            {
                string original = renamed.Substring(0, renamed.Length - Suffix.Length);
                if (!File.Exists(renamed)) continue; // never renamed (the exit job was stopped)
                if (File.Exists(original))
                {
                    result.Skipped.Add(Path.GetFileName(original) + ": a file with that name exists again");
                    continue;
                }
                try
                {
                    File.Move(renamed, original);
                    result.Done.Add(Path.GetFileName(original));
                }
                catch (Exception e)
                {
                    result.Skipped.Add(Path.GetFileName(original) + ": " + e.Message);
                }
            }
            Records.Clear();
            Save();
            DebugLog.Info($"Mod list reset: restored {result.Done.Count} file(s).");
            return result;
        }

        private static IEnumerable<string> StrayFiles()
        {
            try
            {
                return Directory.Exists(Paths.PluginPath)
                    ? Directory.GetFiles(Paths.PluginPath, "*.dll" + Suffix, SearchOption.AllDirectories)
                    : Enumerable.Empty<string>();
            }
            catch
            {
                return Enumerable.Empty<string>();
            }
        }

        private static bool HardDependsOn(ModLine plugin, string guid) =>
            plugin.Info.Dependencies != null && plugin.Info.Dependencies.Any(d =>
                d.DependencyGUID == guid && (d.Flags & BepInDependency.DependencyFlags.HardDependency) != 0);

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
                if (Records.Count == 0) File.Delete(StatePath);
                else File.WriteAllText(StatePath, JsonConvert.SerializeObject(Records, Formatting.Indented));
            }
            catch (Exception e)
            {
                DebugLog.Warn("Could not save the disabled-mod list: " + e.Message);
            }
        }

        /// <summary>PowerShell job: waits for this game process to exit, then renames the locked DLLs.</summary>
        private static bool StartExitJob(List<string> paths)
        {
            try
            {
                StopExitJob();
                var ps = new StringBuilder();
                ps.Append($"Wait-Process -Id {Process.GetCurrentProcess().Id} -ErrorAction SilentlyContinue; ");
                foreach (string p in paths)
                    ps.Append($"Move-Item -LiteralPath '{Quote(p)}' -Destination '{Quote(p + Suffix)}' -Force -ErrorAction SilentlyContinue; ");
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps.ToString()));
                Process job = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + encoded)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                _jobPid = job?.Id ?? 0;
                return job != null;
            }
            catch (Exception e)
            {
                DebugLog.Warn("Could not schedule the renames for when the game exits: " + e.Message);
                return false;
            }
        }

        private static void StopExitJob()
        {
            if (_jobPid == 0) return;
            try
            {
                Process p = Process.GetProcessById(_jobPid);
                if (!p.HasExited) p.Kill();
            }
            catch
            {
                // already gone
            }
            _jobPid = 0;
        }

        private static string Quote(string s) => s.Replace("'", "''");

        private static bool IsUnder(string path, string dir) =>
            !string.IsNullOrEmpty(dir) && Path.GetFullPath(path).StartsWith(Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}
