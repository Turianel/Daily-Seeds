using System;
using System.Reflection;
using DailySeeds.Core;

namespace DailySeeds.Integrity
{
    /// <summary>
    /// Bridge to CasPrepared's interop API (LOADOUT_CONTRACT.md, API v2), by reflection: no compile-time dependency.
    /// Daily Seeds hands it the period's loadout rules (SetRunRules) before the run starts and before a save is
    /// resumed, and reads the purchases back (DeliveredJson) to report them to the server, which checks them.
    /// Without rules CasPrepared notices the seeded run itself (DailySeedsApi.SeededRunActive) and locks its defaults.
    /// </summary>
    internal static class LoadoutBridge
    {
        private const string TypeName = "CasPrepared.Interop.LoadoutInterop";

        private static bool _initialised;
        private static Type _type;
        private static int _api;
        private static MethodInfo _set, _clear, _delivered;
        private static PropertyInfo _hash, _count;

        /// <summary>CasPrepared (either build) is loaded.</summary>
        public static bool Present
        {
            get
            {
                Init();
                return _type != null;
            }
        }

        /// <summary>Its interop API version (1: no run rules yet).</summary>
        public static int ApiVersion
        {
            get
            {
                Init();
                return _api;
            }
        }

        public static bool SupportsRules
        {
            get
            {
                Init();
                return _set != null && _count != null && _delivered != null;
            }
        }

        /// <summary>Applies the rules for the next run; false with CasPrepared's reason when it refuses them.</summary>
        public static bool TrySetRules(string json, out string error)
        {
            error = null;
            if (!SupportsRules)
            {
                error = $"CasPrepared {(_type == null ? "not loaded" : "API v" + _api)} has no run rules (needs API v2, CasPrepared 1.4 or newer)";
                return false;
            }
            try
            {
                object[] args = { json, null };
                bool ok = (bool)_set.Invoke(null, args);
                error = args[1] as string;
                return ok;
            }
            catch (Exception e)
            {
                error = (e.InnerException ?? e).Message;
                return false;
            }
        }

        public static void Clear()
        {
            Init();
            try
            {
                _clear?.Invoke(null, null);
            }
            catch (Exception e)
            {
                DebugLog.Verbose("CasPrepared ClearRunRules failed: " + (e.InnerException ?? e).Message);
            }
        }

        /// <summary>CasPrepared's hash of the rules in force, or null (no rules, or its defaults).</summary>
        public static string RulesHash => Get<string>(_hash);

        public static int DeliveredCount => Get<int>(_count);

        public static string Delivered(int index)
        {
            Init();
            try
            {
                return _delivered?.Invoke(null, new object[] { index }) as string;
            }
            catch
            {
                return null;
            }
        }

        // ---- purchases of the current run ----

        private static int _seen;

        /// <summary>The run starts or resumes: purchases from before (another run this session) are not its own.</summary>
        public static void MarkSeen() => _seen = Present ? DeliveredCount : 0;

        /// <summary>RunTracker tick: records new purchases and reports them to the server, which checks them.</summary>
        public static void Poll(RunRecord r)
        {
            if (!Present || !SupportsRules) return;
            int count = DeliveredCount;
            while (_seen < count)
            {
                string json = Delivered(_seen++);
                if (string.IsNullOrEmpty(json)) continue;
                var entry = new LoadoutRecord { Json = json, Utc = DateTime.UtcNow };
                r.Loadouts.Add(entry);
                DebugLog.Info($"Loadout purchase recorded ({r.Loadouts.Count}): {json}");
                if (r.ServerRunId != null)
                    Net.ServerClient.Enqueue("loadout", r, $"/v1/runs/{r.ServerRunId}/loadout", new
                    {
                        token = r.ServerToken,
                        idx = r.Loadouts.Count - 1,
                        delivery = json,
                        rulesHash = r.LoadoutRulesHash
                    });
            }
        }

        private static T Get<T>(PropertyInfo p)
        {
            Init();
            try
            {
                return p != null ? (T)p.GetValue(null, null) : default;
            }
            catch
            {
                return default;
            }
        }

        private static void Init()
        {
            if (_initialised) return;
            _initialised = true;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t;
                try
                {
                    t = asm.GetType(TypeName, false);
                }
                catch
                {
                    continue;
                }
                if (t == null) continue;
                _type = t;
                break;
            }
            if (_type == null) return;
            const BindingFlags S = BindingFlags.Public | BindingFlags.Static;
            FieldInfo api = _type.GetField("ApiVersion", S);
            if (api != null) _api = api.IsLiteral ? Convert.ToInt32(api.GetRawConstantValue()) : Convert.ToInt32(api.GetValue(null));
            _set = _type.GetMethod("SetRunRules", S, null, new[] { typeof(string), typeof(string).MakeByRefType() }, null);
            _clear = _type.GetMethod("ClearRunRules", S, null, Type.EmptyTypes, null);
            _delivered = _type.GetMethod("DeliveredJson", S, null, new[] { typeof(int) }, null);
            _hash = _type.GetProperty("RunRulesHash", S);
            _count = _type.GetProperty("DeliveredCount", S);
            DebugLog.Verbose($"CasPrepared interop: API v{_api}, run rules {(_set != null ? "supported" : "not supported")}");
        }
    }
}
