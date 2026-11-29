using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using DailySeeds.Core;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Collects the facts the server needs to categorise a run (Vanilla / Modded / Multiplayer) or
    /// reject it. The client only reports; the whitelist decision belongs to the server.
    /// </summary>
    internal static class IntegrityScanner
    {
        private static readonly Dictionary<string, string> FileHashCache = new Dictionary<string, string>();

        public static IntegrityReport Scan()
        {
            var report = new IntegrityReport
            {
                GameAssemblySha256 = HashFile(GameAssemblyPath())
            };

            foreach (var kv in Chainloader.PluginInfos.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                PluginInfo info = kv.Value;
                if (info?.Metadata == null || info.Metadata.GUID == ModInfo.Guid) continue;
                report.Plugins.Add(new PluginEntry
                {
                    Guid = info.Metadata.GUID,
                    Name = info.Metadata.Name,
                    Version = info.Metadata.Version?.ToString(),
                    Sha256 = HashFile(info.Location)
                });
            }

            try
            {
                if (Directory.Exists(Paths.PatcherPluginPath))
                {
                    foreach (string dll in Directory.GetFiles(Paths.PatcherPluginPath, "*.dll", SearchOption.AllDirectories))
                        report.PreloaderPatchers.Add(Path.GetFileName(dll) + ":" + HashFile(dll));
                }
            }
            catch (Exception ex)
            {
                report.Notes.Add("patcher scan failed: " + ex.Message);
            }

            CollectHarmonyOwners(report);
            return report;
        }

        /// <summary>Lists every foreign Harmony owner patching a method of the game assembly.</summary>
        private static void CollectHarmonyOwners(IntegrityReport report)
        {
            Assembly game = typeof(WorldGeneration).Assembly;
            foreach (MethodBase method in Harmony.GetAllPatchedMethods())
            {
                if (method?.DeclaringType == null || method.DeclaringType.Assembly != game) continue;
                Patches info = Harmony.GetPatchInfo(method);
                if (info == null) continue;

                string name = method.DeclaringType.FullName + "." + method.Name;
                foreach (string owner in info.Owners)
                {
                    if (owner == ModInfo.Guid) continue;
                    if (!report.HarmonyOwners.TryGetValue(owner, out List<string> list))
                    {
                        list = new List<string>();
                        report.HarmonyOwners[owner] = list;
                    }
                    if (!list.Contains(name)) list.Add(name);
                }
            }
            foreach (List<string> list in report.HarmonyOwners.Values) list.Sort(StringComparer.Ordinal);
        }

        /// <summary>
        /// Assembly-CSharp.dll on disk. Assembly.Location is empty when a preloader patcher loads the game
        /// assembly from memory (e.g. Casualties Together's), so the file in the Managed folder is used.
        /// </summary>
        public static string GameAssemblyPath()
        {
            string location = typeof(WorldGeneration).Assembly.Location;
            if (!string.IsNullOrEmpty(location) && File.Exists(location)) return location;
            string managed = Path.Combine(BepInEx.Paths.ManagedPath, "Assembly-CSharp.dll");
            return File.Exists(managed) ? managed : null;
        }

        public static string HashFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (FileHashCache.TryGetValue(path, out string cached)) return cached;
            string hash = HashFileUncached(path);
            if (hash != null) FileHashCache[path] = hash;
            return hash;
        }

        public static string HashFileUncached(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                {
                    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
