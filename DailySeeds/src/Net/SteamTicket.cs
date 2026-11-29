using System;
using System.Collections;
using System.Text;
using DailySeeds.Core;
using Steamworks;
using UnityEngine;

namespace DailySeeds.Net
{
    /// <summary>
    /// Steam Web API ticket (ISteamUser::GetAuthTicketForWebApi, identity "dailyseeds"). The server
    /// validates it with ISteamUserAuth/AuthenticateUserTicket. The game's SteamManager runs the callbacks.
    /// </summary>
    internal static class SteamTicket
    {
        public const string Identity = "dailyseeds";
        private const float TimeoutSeconds = 10f;

        private static Callback<GetTicketForWebApiResponse_t> _callback;
        private static HAuthTicket _waitingFor = HAuthTicket.Invalid;
        private static string _ticket;
        private static string _error;

        public static bool Available => SteamManager.instance != null && SteamManager.instance.initialized;

        /// <summary>Requests a ticket; <paramref name="done"/> gets (hex ticket, null) or (null, error).</summary>
        public static IEnumerator Request(Action<string, string> done)
        {
            if (!Available)
            {
                done(null, "Steam is not running");
                yield break;
            }
            if (_callback == null) _callback = Callback<GetTicketForWebApiResponse_t>.Create(OnTicket);

            _ticket = null;
            _error = null;
            _waitingFor = SteamUser.GetAuthTicketForWebApi(Identity);
            if (_waitingFor == HAuthTicket.Invalid)
            {
                done(null, "Steam did not create a ticket");
                yield break;
            }

            float until = Time.unscaledTime + TimeoutSeconds;
            while (_ticket == null && _error == null && Time.unscaledTime < until) yield return null;
            done(_ticket, _ticket != null ? null : _error ?? "Steam ticket timed out");
        }

        /// <summary>Releases a ticket once the server has validated it.</summary>
        public static void Release()
        {
            if (_waitingFor == HAuthTicket.Invalid) return;
            try
            {
                SteamUser.CancelAuthTicket(_waitingFor);
            }
            catch (Exception)
            {
                // Steam gone
            }
            _waitingFor = HAuthTicket.Invalid;
        }

        private static void OnTicket(GetTicketForWebApiResponse_t r)
        {
            if (r.m_hAuthTicket != _waitingFor) return;
            if (r.m_eResult != EResult.k_EResultOK || r.m_rgubTicket == null)
            {
                _error = "Steam ticket failed: " + r.m_eResult;
                return;
            }
            var sb = new StringBuilder(r.m_cubTicket * 2);
            for (int i = 0; i < r.m_cubTicket && i < r.m_rgubTicket.Length; i++) sb.Append(r.m_rgubTicket[i].ToString("x2"));
            _ticket = sb.ToString();
            DebugLog.Verbose($"Steam ticket received ({r.m_cubTicket} bytes).");
        }
    }
}
