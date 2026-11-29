using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Soft detection of a live Casualties Together session (plugin GUID "CasualtiesMP", static
    /// properties Together.Net.IsRunning / IsClient). No compile-time dependency on the mod.
    /// </summary>
    internal static class MultiplayerProbe
    {
        private const string TogetherGuid = "CasualtiesMP";
        private static bool _resolved;
        private static PropertyInfo _isRunning;
        private static PropertyInfo _isClient;
        private static PropertyInfo _lobbyWaiting;

        public static bool TogetherInstalled => Chainloader.PluginInfos.ContainsKey(TogetherGuid);

        public static bool SessionRunning()
        {
            Resolve();
            if (!TogetherInstalled) return false;
            if (_isRunning == null) return true; // unknown API version: be conservative
            return Read(_isRunning, true);
        }

        /// <summary>True for a client in a running session. Before a transport starts Together
        /// reports Client mode, so this is only meaningful together with <see cref="SessionRunning"/>.</summary>
        public static bool IsClientInSession()
        {
            if (!SessionRunning()) return false;
            return _isClient == null || Read(_isClient, true);
        }

        /// <summary>
        /// True while Together's lobby character select is open (Together.CharacterSelectWait.Waiting).
        /// Its Start button is the vanilla one and calls PreRunScript.StartRun again to launch the world.
        /// </summary>
        public static bool LobbyWaiting()
        {
            if (!SessionRunning()) return false;
            return _lobbyWaiting != null && Read(_lobbyWaiting, false);
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            if (!TogetherInstalled) return;
            Type net = AccessTools.TypeByName("Together.Net");
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            _isRunning = net?.GetProperty("IsRunning", flags);
            _isClient = net?.GetProperty("IsClient", flags);
            _lobbyWaiting = AccessTools.TypeByName("Together.CharacterSelectWait")?.GetProperty("Waiting", flags);
            if (_isRunning == null)
                Plugin.Log.LogWarning("Casualties Together is installed but Together.Net.IsRunning was not found; treating as multiplayer.");
        }

        private static bool Read(PropertyInfo p, bool fallback)
        {
            try
            {
                return (bool)p.GetValue(null);
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }
}
