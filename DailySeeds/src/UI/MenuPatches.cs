using System;
using System.Linq;
using DailySeeds.Core;
using DailySeeds.Run;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace DailySeeds.UI
{
    [HarmonyPatch]
    internal static class MenuPatches
    {
        /// <summary>Main menu ready: add the panorama button, the seeded-run screen and the Continue marker.</summary>
        [HarmonyPatch(typeof(PreRunScript), "Start")]
        [HarmonyPostfix]
        private static void PreRunStartPostfix(PreRunScript __instance)
        {
            // QoL may add generation patches after Daily Seeds loaded: skip any new ones too.
            Integrity.QolNeutralizer.Apply(Plugin.Harmony);
            RunStorage.TidySidecars();
            try
            {
                UiKit.Init(__instance);
                SeedMenuButton.Create(__instance);
                SeedMenuScreen.Create(__instance);
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not build the seeded-run menu: " + ex);
            }
        }

        /// <summary>The game's own menu buttons go inactive while our screen or the button editor is up.</summary>
        [HarmonyPatch(typeof(AdaptiveButton), nameof(AdaptiveButton.overlayActive), MethodType.Getter)]
        [HarmonyPostfix]
        private static void OverlayActivePostfix(ref bool __result)
        {
            if (SeedMenuScreen.IsOpen || SeedMenuButton.Editing) __result = true;
        }
    }

    /// <summary>
    /// Game 1.1.0+ save slots: the Continue button opens a list of every save (PreRunScript.RefreshSaves builds it,
    /// newest first). Saves that belong to a seeded run get a gold "Seeded" line, and the Continue button says how
    /// many there are, so it is clear which slot resumes a seeded run.
    /// </summary>
    [HarmonyPatch]
    internal static class SaveListMarker
    {
        private const string LabelName = "DailySeedsSeeded";
        private const string ContinueSuffixMark = "Daily Seeds";

        // Last, after QoL Unknown's own RefreshSaves patch (it changes the list too).
        [HarmonyPatch(typeof(PreRunScript), nameof(PreRunScript.RefreshSaves))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void RefreshSavesPostfix(PreRunScript __instance) => TryMark(__instance);

        // Opening the list again: entries another mod rebuilt after RefreshSaves get their mark too.
        [HarmonyPatch(typeof(PreRunScript), nameof(PreRunScript.ToggleSaveMenu))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void ToggleSaveMenuPostfix(PreRunScript __instance) => TryMark(__instance);

        private static void TryMark(PreRunScript menu)
        {
            try
            {
                Mark(menu);
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not mark seeded saves: " + ex.Message);
            }
        }

        private static void Mark(PreRunScript menu)
        {
            if (menu == null || menu.saveContent == null) return;
            string[] slots = RunStorage.SaveSlots();
            var seeded = new System.Collections.Generic.Dictionary<string, RunRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (string slot in slots)
            {
                RunRecord r = RunStorage.PeekSidecar(slot);
                if (r != null) seeded[Normalize(slot)] = r;
            }
            if (seeded.Count == 0) return;

            Transform content = menu.saveContent;
            int marked = 0, found = 0;
            for (int i = 0; i < content.childCount; i++)
            {
                Transform entry = content.GetChild(i);
                string file = SlotOf(entry);
                if (file == null) continue;
                found++;
                if (seeded.TryGetValue(Normalize(file), out RunRecord record) && AddLabel(entry, record)) marked++;
            }
            // No entry told its file (another mod rebuilt the buttons): fall back to RefreshSaves' order,
            // newest first, as the last children of the list.
            if (found == 0)
            {
                int first = content.childCount - slots.Length;
                for (int i = 0; first >= 0 && i < slots.Length; i++)
                    if (seeded.TryGetValue(Normalize(slots[i]), out RunRecord record) && AddLabel(content.GetChild(first + i), record)) marked++;
            }
            DebugLog.Info($"Save list: {seeded.Count} seeded save(s), {marked} entr(y/ies) marked ({found} entries matched by file).");

            if (menu.saveTimeText != null && !menu.saveTimeText.text.Contains(ContinueSuffixMark))
            {
                int ranked = seeded.Values.Count(Ranked);
                string line = ranked > 0
                    ? $"{ranked} ranked {ContinueSuffixMark} run{(ranked == 1 ? "" : "s")} saved"
                    : $"{seeded.Count} {ContinueSuffixMark} run{(seeded.Count == 1 ? "" : "s")} saved (unranked)";
                menu.saveTimeText.text += $"\n<size=70%><color=#ffc300>{line}</color></size>";
            }
        }

        /// <summary>
        /// Short board code of a saved run, e.g. "Ranked · WL · P · SP · VNL": mode (DL/WL), difficulty (T/R/P/D/U/E),
        /// solo or multiplayer (SP/MP), category (VNL/PRE/MOD, left out when not known yet).
        /// </summary>
        private static string Code(RunRecord r, bool ranked)
        {
            var parts = new System.Collections.Generic.List<string>
            {
                ranked ? "Ranked" : "Unranked",
                r.Mode == RunMode.Daily ? "DL" : "WL",
                DifficultyCode(r.Difficulty),
                r.Integrity != null && (r.Integrity.HostedMultiplayer || r.Integrity.MultiplayerDetected) ? "MP" : "SP"
            };
            string category = CategoryCode(r);
            if (category != null) parts.Add(category);
            return string.Join(" · ", parts);
        }

        private static string DifficultyCode(string difficulty)
        {
            switch (difficulty)
            {
                case "normal": return "T"; // shown as "Tough" in the game
                case "relaxed": return "R";
                case "paradise": return "P";
                case "desolate": return "D";
                case "unchipped": return "U";
                case "endless": return "E";
                default: return string.IsNullOrEmpty(difficulty) ? "?" : char.ToUpperInvariant(difficulty[0]).ToString();
            }
        }

        /// <summary>The server's category when it has judged the run, else what the client can tell now; null if unknown.</summary>
        private static string CategoryCode(RunRecord r)
        {
            string c = r.Server?.Category;
            if (string.IsNullOrEmpty(c))
            {
                if (r.Integrity != null && r.Integrity.ModdedOptions.Count > 0) c = "modded";
                else if (Integrity.ModCheck.Loaded)
                {
                    // The mods a resumed run must keep are the mods loaded now.
                    switch (Integrity.ModCheck.Category(Integrity.ModCheck.Lines(), out _, out _))
                    {
                        case Integrity.BuildCategory.Vanilla: c = "vanilla"; break;
                        case Integrity.BuildCategory.Prepared: c = "prepared"; break;
                        case Integrity.BuildCategory.Modded:
                        case Integrity.BuildCategory.Banned: c = "modded"; break;
                    }
                }
                else if (r.PreparedMods != null && r.PreparedMods.Count > 0) c = "prepared";
            }
            switch (c)
            {
                case "vanilla": return "VNL";
                case "prepared": return "PRE";
                case "modded": return "MOD";
                default: return null;
            }
        }

        /// <summary>Whether a saved seeded run can still be ranked (the server decides at the end; this is what the client knows).</summary>
        private static bool Ranked(RunRecord r)
        {
            if (r.Offline || string.IsNullOrEmpty(r.ServerRunId)) return false;
            IntegrityReport i = r.Integrity;
            return i == null || !(i.CheatsUsed || i.CheatsActiveAtStart || i.SeedOverriddenByMod || i.SaveRestoreSuspected ||
                                  i.ResumedAfterPeriodEnd || i.UnrankedOptions.Count > 0);
        }

        private static string Normalize(string path)
        {
            try
            {
                return System.IO.Path.GetFullPath(path);
            }
            catch (Exception)
            {
                return path;
            }
        }

        /// <summary>
        /// The save file a list entry loads: the game's entry button calls LoadRun(filePath, ...) from a closure that
        /// keeps filePath, so the path is read from the button's runtime listener (Unity's UnityEvent internals).
        /// </summary>
        private static string SlotOf(Transform entry)
        {
            var button = entry.GetComponent<UnityEngine.UI.Button>();
            if (button == null) return null;
            object calls = AccessTools.Field(typeof(UnityEngine.Events.UnityEventBase), "m_Calls")?.GetValue(button.onClick);
            if (calls == null) return null;
            var runtime = AccessTools.Field(calls.GetType(), "m_RuntimeCalls")?.GetValue(calls) as System.Collections.IEnumerable;
            if (runtime == null) return null;
            foreach (object call in runtime)
            {
                if (call == null) continue;
                var del = AccessTools.Field(call.GetType(), "Delegate")?.GetValue(call) as Delegate;
                string path = SvPath(del?.Target, 2);
                if (path != null) return path;
            }
            return null;
        }

        /// <summary>A string field ending in ".sv" of a closure object (or of the closures it holds).</summary>
        private static string SvPath(object target, int depth)
        {
            if (target == null || depth < 0) return null;
            foreach (var f in target.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                object v = f.GetValue(target);
                if (v is string str && str.EndsWith(".sv", StringComparison.OrdinalIgnoreCase)) return str;
                if (v != null && f.FieldType.IsClass && f.FieldType.Name.Contains("<>"))
                {
                    string nested = SvPath(v, depth - 1);
                    if (nested != null) return nested;
                }
            }
            return null;
        }

        /// <summary>
        /// A gold "Seeded" line on a save entry, styled after the entry's own "Cheated!" label (child 6) and placed one
        /// line below it. False when the entry is already marked or has no label to copy.
        /// </summary>
        private static bool AddLabel(Transform entry, RunRecord record)
        {
            if (entry.Find(LabelName) != null) return false;
            if (entry.childCount <= 6) return false; // a corrupted-save entry
            var template = entry.GetChild(6) as RectTransform;
            if (template == null || template.GetComponent<TextMeshProUGUI>() == null) return false;
            GameObject copy = UnityEngine.Object.Instantiate(template.gameObject, entry);
            copy.name = LabelName;
            // Only the text itself: the template's other scripts (localisation) would set "Cheated!" back.
            foreach (MonoBehaviour b in copy.GetComponents<MonoBehaviour>())
                if (!(b is TextMeshProUGUI)) UnityEngine.Object.DestroyImmediate(b);
            var rt = (RectTransform)copy.transform;
            float h = template.rect.height > 1f ? template.rect.height : 36f;
            // Right edge where "Cheated!" ends, minus a margin that keeps clear of the layer number below it.
            const float width = 480f, margin = 70f;
            float templateRight = template.anchoredPosition.x + (1f - template.pivot.x) * template.rect.width;
            rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
            rt.anchoredPosition = new Vector2(templateRight - margin - (1f - rt.pivot.x) * width, template.anchoredPosition.y - h);
            var text = copy.GetComponent<TextMeshProUGUI>();
            text.enabled = true;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            // The template auto-sizes to its narrow box; use the size of the entry's time line instead (always shown).
            text.enableAutoSizing = false;
            var timeText = entry.childCount > 4 ? entry.GetChild(4).GetComponent<TextMeshProUGUI>() : null;
            text.fontSize = timeText != null && timeText.fontSize > 1f ? timeText.fontSize * 0.85f : 22f;
            text.alignment = TextAlignmentOptions.MidlineRight;
            bool ranked = Ranked(record);
            text.color = ranked ? UiKit.Gold : UiKit.Dim;
            text.text = Code(record, ranked);
            copy.SetActive(true);
            return true;
        }
    }
}
