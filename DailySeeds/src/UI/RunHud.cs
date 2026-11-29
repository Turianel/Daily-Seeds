using DailySeeds.Core;
using UnityEngine;

namespace DailySeeds.UI
{
    /// <summary>Small label at the top of the screen during a seeded run: mode, period, difficulty, flags.</summary>
    internal sealed class RunHud : MonoBehaviour
    {
        private GUIStyle _style;

        private void OnGUI()
        {
            if (!RunContext.Active || !RunContext.InWorld || !Plugin.ShowHud.Value) return;
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 13, richText = true };

            RunRecord r = RunContext.Current;
            string flags = r.Subcategory != null ? " <color=#80c0ff>" + r.Subcategory.ToUpperInvariant() + "</color>" : "";
            if (r.Integrity.MultiplayerDetected) flags += " <color=orange>MP</color>";
            if (r.Offline) flags += " <color=#9a9a9a>OFFLINE</color>";
            if (r.Integrity.ModdedOptions.Count > 0) flags += " <color=orange>MODDED</color>";
            if (r.Integrity.SeedOverriddenByMod || r.Integrity.UnrankedOptions.Count > 0) flags += " <color=#ff6060>NOT SEEDED</color>";
            if (r.Integrity.CheatsUsed || r.Integrity.RunSettingsModified || r.Integrity.ModsChangedOnResume || r.Integrity.SaveRestoreSuspected)
                flags += " <color=#ff6060>UNRANKED</color>";
            else if (r.Integrity.ResumedAfterPeriodEnd) flags += " <color=#ff6060>PERIOD ENDED</color>";
            GUI.Label(new Rect(0f, 4f, Screen.width, 24f),
                $"{r.Mode.ToString().ToUpperInvariant()} {r.PeriodId} · {Difficulty.DisplayName(r.Difficulty)}{flags}", _style);
        }
    }
}
