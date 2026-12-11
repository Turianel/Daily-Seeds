using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DailySeeds.Core;
using DailySeeds.Run;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace DailySeeds.Net
{
    /// <summary>Result of one HTTP call. Status 0 means no answer (network error or timeout).</summary>
    internal sealed class ApiResponse
    {
        public long Status;
        public JObject Body;
        public string NetworkError;

        public bool Ok => Status >= 200 && Status < 300;
        public bool Unreachable => Status == 0 || Status >= 500;
        public string Error => Body?.Value<string>("error") ?? NetworkError ?? ("HTTP " + Status);
        public string Message => Body?.Value<string>("message") ?? Error;
    }

    /// <summary>
    /// Talks to the Daily Seeds Worker. Checkpoints and results go through a persistent outbox
    /// (BepInEx/DailySeeds/outbox.json) sent in order, so they survive a lost connection or a game restart.
    /// Lives on the persistent runner object (the BepInEx manager object is destroyed by the game).
    /// </summary>
    internal sealed class ServerClient : MonoBehaviour
    {
        public static ServerClient Instance { get; private set; }

        public static bool Enabled => Plugin.ServerEnabled.Value && !string.IsNullOrWhiteSpace(Plugin.ServerUrl.Value);
        private static string BaseUrl => Plugin.ServerUrl.Value.TrimEnd('/');
        private const int TimeoutSeconds = 15;

        private void Awake()
        {
            Instance = this;
            LoadOutbox();
            ResendUndelivered();
        }

        // ---- requests ----

        public static IEnumerator Send(string method, string path, object body, Action<ApiResponse> done)
        {
            string json = body == null ? null : body as string ?? JsonConvert.SerializeObject(body);
            using (var req = new UnityWebRequest(BaseUrl + path, method))
            {
                if (json != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    req.SetRequestHeader("Content-Type", "application/json");
                }
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = TimeoutSeconds;
                yield return req.SendWebRequest();

                var res = new ApiResponse { Status = req.responseCode };
                if (req.result == UnityWebRequest.Result.ConnectionError || req.result == UnityWebRequest.Result.DataProcessingError)
                {
                    res.Status = 0;
                    res.NetworkError = req.error;
                }
                try
                {
                    string text = req.downloadHandler?.text;
                    if (!string.IsNullOrEmpty(text) && text.TrimStart().StartsWith("{")) res.Body = JObject.Parse(text);
                }
                catch (Exception)
                {
                    // non-JSON body
                }
                DebugLog.Verbose($"Server {method} {path}: {(res.Status == 0 ? "no answer (" + res.NetworkError + ")" : res.Status.ToString())}");
                done?.Invoke(res);
            }
        }

        public void Get(string path, Action<ApiResponse> done) => StartCoroutine(Send("GET", path, null, done));
        public void Post(string path, object body, Action<ApiResponse> done) => StartCoroutine(Send("POST", path, body, done));

        // ---- outbox ----

        private sealed class OutboxItem
        {
            public string Kind;    // layer | finish | cancel
            public string RunId;   // local RunRecord.RunId
            public string Path;
            public string Body;    // JSON
            public int Attempts;
        }

        private List<OutboxItem> _outbox = new List<OutboxItem>();
        private bool _sending;
        private float _retryAt;

        private static string OutboxPath => Path.Combine(RunStorage.RootDir, "outbox.json");

        public static void Enqueue(string kind, RunRecord record, string path, object body)
        {
            if (Instance == null) return;
            Instance._outbox.Add(new OutboxItem
            {
                Kind = kind,
                RunId = record?.RunId,
                Path = path,
                Body = body as string ?? JsonConvert.SerializeObject(body)
            });
            Instance.SaveOutbox();
            Instance._retryAt = 0f;
        }

        public static int Pending => Instance?._outbox.Count ?? 0;

        /// <summary>Queues the final record of a server run. The token stays local: the server keeps the record for review.</summary>
        public static void EnqueueFinish(RunRecord r)
        {
            JObject record = JObject.Parse(RunStorage.Serialize(r));
            record.Remove("ServerToken");
            string body = JsonConvert.SerializeObject(new JObject { ["token"] = r.ServerToken, ["record"] = record }, Formatting.None);
            Enqueue("finish", r, $"/v1/runs/{r.ServerRunId}/finish", body);
            DebugLog.Verbose("Result queued for the server.");
        }

        /// <summary>
        /// Results of server runs that never got a server verdict and are not queued (e.g. the game closed or
        /// an error happened before queueing): queue them again. The server refuses duplicates.
        /// </summary>
        private void ResendUndelivered()
        {
            var queued = new HashSet<string>();
            foreach (OutboxItem item in _outbox)
                if (item.Kind == "finish" && item.RunId != null) queued.Add(item.RunId);
            int n = 0;
            foreach (RunRecord r in RunStorage.ListAllResults())
            {
                if (r.ServerRunId == null || r.ServerToken == null || r.Server != null || queued.Contains(r.RunId)) continue;
                if (r.StartedUtc < DateTime.UtcNow.AddDays(-9)) continue; // its period is long closed
                EnqueueFinish(r);
                n++;
            }
            if (n > 0) DebugLog.Info($"{n} undelivered result(s) queued for the server again.");
        }

        private void Update()
        {
            if (_sending || _outbox.Count == 0 || !Enabled || Time.unscaledTime < _retryAt) return;
            StartCoroutine(SendNext());
        }

        private IEnumerator SendNext()
        {
            _sending = true;
            OutboxItem item = _outbox[0];
            ApiResponse res = null;
            yield return Send("POST", item.Path, item.Body, r => res = r);

            if (res.Ok || (!res.Unreachable && res.Status != 408 && res.Status != 429))
            {
                // Done, or refused for good (4xx): either way it is not sent again.
                _outbox.RemoveAt(0);
                SaveOutbox();
                OnDelivered(item, res);
            }
            else
            {
                item.Attempts++;
                SaveOutbox();
                _retryAt = Time.unscaledTime + Mathf.Min(300f, 10f * item.Attempts);
            }
            _sending = false;
        }

        private static void OnDelivered(OutboxItem item, ApiResponse res)
        {
            if (!res.Ok)
            {
                DebugLog.Warn($"Server refused the {item.Kind} of run {item.RunId}: {res.Message}");
                if (item.Kind == "finish")
                    RunStorage.UpdateServerVerdict(item.RunId, new ServerVerdict { Reasons = new List<string> { "refused: " + res.Error } });
                return;
            }
            if (item.Kind == "layer" && res.Body?.Value<bool?>("replayed") == true)
                DebugLog.Warn("Server: this layer was already played in this run (older save loaded); the run is unranked.");
            if (item.Kind == "loadout" && res.Body?["issues"] is JArray issues && issues.Count > 0)
            {
                List<string> list = issues.ToObject<List<string>>();
                string msg = "This purchase breaks the period's loadout rules (" + string.Join("; ", list) + "). The run moves to the Modded leaderboards.";
                DebugLog.Warn(msg);
                RunRecord current = RunContext.Current;
                if (current != null && current.RunId == item.RunId)
                {
                    foreach (string i in list)
                        if (!current.LoadoutIssues.Contains(i)) current.LoadoutIssues.Add(i);
                    RunContext.PendingAlert = msg;
                }
            }
            if (item.Kind != "finish") return;

            var verdict = new ServerVerdict
            {
                Score = res.Body?.Value<int?>("score") ?? 0,
                Category = res.Body?.Value<string>("category"),
                Subcategory = res.Body?.Value<string>("subcategory"),
                Ranked = res.Body?.Value<bool?>("ranked") ?? false,
                Reasons = res.Body?["reasons"]?.ToObject<List<string>>() ?? new List<string>(),
                CategoryNotes = res.Body?["categoryNotes"]?.ToObject<List<string>>() ?? new List<string>()
            };
            RunStorage.UpdateServerVerdict(item.RunId, verdict);
            DebugLog.Info($"Server: score {verdict.Score}, {verdict.Category}{(verdict.Subcategory != null ? "/" + verdict.Subcategory : "")}, " +
                          (verdict.Ranked ? "ranked" : "unranked (" + string.Join(", ", verdict.Reasons) + ")"));
        }

        private void LoadOutbox()
        {
            try
            {
                if (File.Exists(OutboxPath))
                    _outbox = JsonConvert.DeserializeObject<List<OutboxItem>>(File.ReadAllText(OutboxPath)) ?? new List<OutboxItem>();
                if (_outbox.Count > 0) DebugLog.Verbose($"{_outbox.Count} unsent server message(s) from an earlier session.");
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Outbox unreadable: " + ex.Message);
                _outbox = new List<OutboxItem>();
            }
        }

        private void SaveOutbox()
        {
            try
            {
                Directory.CreateDirectory(RunStorage.RootDir);
                File.WriteAllText(OutboxPath, JsonConvert.SerializeObject(_outbox, Formatting.Indented));
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not write the outbox: " + ex.Message);
            }
        }
    }
}
