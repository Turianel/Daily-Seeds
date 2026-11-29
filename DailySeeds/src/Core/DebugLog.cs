namespace DailySeeds.Core
{
    /// <summary>
    /// Logging that also mirrors to the in-game console (opened with the game's console key), so the
    /// mod's behaviour can be followed while playing. Verbose messages are hidden unless enabled.
    /// </summary>
    internal static class DebugLog
    {
        private const string Prefix = "<color=#7fd4ff>[DS]</color> ";

        public static void Info(string message)
        {
            Plugin.Log.LogInfo(message);
            ToConsole(message);
        }

        public static void Warn(string message)
        {
            Plugin.Log.LogWarning(message);
            ToConsole("<color=orange>" + message + "</color>");
        }

        /// <summary>Detailed trace, shown only with Debug.VerboseLog.</summary>
        public static void Verbose(string message)
        {
            if (Plugin.VerboseLog == null || !Plugin.VerboseLog.Value) return;
            Plugin.Log.LogInfo(message);
            ToConsole("<color=#9a9a9a>" + message + "</color>");
        }

        /// <summary>Console output without the BepInEx log (command replies).</summary>
        public static void Reply(string message)
        {
            ConsoleScript console = ConsoleScript.instance;
            if (console != null) console.LogToConsole(Prefix + message);
            else Plugin.Log.LogInfo(message);
        }

        private static void ToConsole(string message)
        {
            if (Plugin.ConsoleOutput == null || !Plugin.ConsoleOutput.Value) return;
            ConsoleScript console = ConsoleScript.instance;
            if (console == null) return;
            try
            {
                console.LogToConsole(Prefix + message);
            }
            catch (System.Exception)
            {
                // The console may not be initialised yet (early in loading).
            }
        }
    }
}
