using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DailySeeds.UI
{
    /// <summary>
    /// The game shows the tooltip of ANY element under the mouse (UIUtil.GetUITooltip scans every raycast hit), so
    /// tooltips of the seeded-run screen showed through its own windows (guide, mod list, feedback popup) and the
    /// vanilla menu's through the screen. While the screen is open only the topmost element under the mouse (or one of
    /// its parents) may show its tooltip; under another mod's IMGUI window there is none (ForeignGui empties the raycasts).
    /// </summary>
    [HarmonyPatch(typeof(UIUtil), nameof(UIUtil.GetUITooltip))]
    internal static class TooltipPatch
    {
        private static bool Prefix(List<RaycastResult> UICasts, ref (string, string) __result)
        {
            if (!SeedMenuScreen.IsOpen) return true;
            __result = ("", "");
            if (UICasts == null || UICasts.Count == 0 || UICasts[0].gameObject == null) return false;
            for (Transform t = UICasts[0].gameObject.transform; t != null; t = t.parent)
            {
                if (!t.TryGetComponent(out UITooltip tip)) continue;
                __result = (tip.tipName, tip.tipDesc);
                break;
            }
            return false;
        }
    }
}
