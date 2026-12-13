using System;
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
            try
            {
                UiKit.Init(__instance);
                SeedMenuButton.Create(__instance);
                SeedMenuScreen.Create(__instance);
                __instance.gameObject.AddComponent<ContinueMarker>();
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
    /// Marks the vanilla Continue button when the save belongs to a seeded run, so it is clear that
    /// Continue resumes it. Re-checked every couple of seconds: a multiplayer session started from the
    /// lobby switches which save Continue loads.
    /// </summary>
    internal sealed class ContinueMarker : MonoBehaviour
    {
        private TextMeshProUGUI _text;
        private string _baseText;
        private string _suffix = "";
        private float _next;

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2f;

            PreRunScript menu = PreRunScript.instance;
            if (menu == null || menu.saveTimeText == null) return;
            if (_text == null)
            {
                _text = menu.saveTimeText;
                _baseText = _text.text;
            }
            else if (_text.text != _baseText + _suffix)
            {
                _baseText = _text.text; // rewritten by the game or another mod
            }

            RunRecord seeded = menu.loadButton != null && menu.loadButton.interactable ? RunStorage.PeekSidecarForCurrentSave() : null;
            _suffix = seeded == null ? "" : $"\n<size=70%><color=#ffc300>Seeded: {seeded.Mode} {seeded.PeriodId} · {Difficulty.DisplayName(seeded.Difficulty)}</color></size>";
            string wanted = _baseText + _suffix;
            if (_text.text != wanted) _text.text = wanted;
        }
    }
}
