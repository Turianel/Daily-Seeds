using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DailySeeds.Core;
using DailySeeds.Net;
using DailySeeds.Run;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace DailySeeds.UI
{
    /// <summary>
    /// Right side of the seeded-run screen: server leaderboard of one period and difficulty with
    /// category tabs (rows show the Steam avatar and persona name), and the player's local results below.
    /// Clicking a row opens the run's details (mods, layers) over the rows; clicking them closes them.
    /// </summary>
    internal sealed class LeaderboardPanel : MonoBehaviour
    {
        private const int MaxRows = 12;
        private const float RowHeight = 46f;
        private const float RefreshSeconds = 60f;

        // Board levels: solo / multiplayer -> period (mode, from the menu) -> category -> difficulty (from the menu).
        private static readonly (string label, string category)[] Tabs =
        {
            ("Vanilla", "vanilla"),
            ("Prepared", "prepared"),
            ("Modded", "modded")
        };

        private const float RowsTop = 96f;

        private static readonly Dictionary<string, Texture2D> Avatars = new Dictionary<string, Texture2D>();

        /// <summary>Run details by run id; a finished run does not change.</summary>
        private static readonly Dictionary<string, JObject> Details = new Dictionary<string, JObject>();

        private readonly Button[] _tabs = new Button[Tabs.Length];
        private readonly TextMeshProUGUI[] _tabTexts = new TextMeshProUGUI[Tabs.Length];
        private readonly Button[] _play = new Button[2];
        private readonly TextMeshProUGUI[] _playTexts = new TextMeshProUGUI[2];
        private bool _multiplayer = Integrity.MultiplayerProbe.TogetherInstalled;
        private readonly List<(RectTransform row, RawImage avatar, TextMeshProUGUI rank, TextMeshProUGUI name, TextMeshProUGUI stats)> _rows =
            new List<(RectTransform, RawImage, TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI)>();
        private TextMeshProUGUI _status, _mine;
        private readonly string[] _rowIds = new string[MaxRows];
        private readonly string[] _rowRanks = new string[MaxRows];
        private JArray _entries;
        private Button _details;
        private TextMeshProUGUI _detailsText;
        private string _detailsId;

        /// <summary>
        /// Every board of one period and difficulty (solo / multiplayer x category), from one request to
        /// /v1/leaderboard/all. Tabs and Solo / Multiplayer switch locally; a board is fetched again only after
        /// <see cref="RefreshSeconds"/>, so clicking around sends no requests.
        /// </summary>
        private static readonly Dictionary<string, (JObject body, float at)> Boards = new Dictionary<string, (JObject, float)>();

        private int _tab;
        private RunMode _mode;
        private string _periodId, _difficulty;
        private string _shownKey;
        private string _loadingKey;
        private int _request;

        public void Build(RectTransform area)
        {
            RectTransform play = UiKit.Rect("Play", area);
            play.anchorMin = new Vector2(0f, 1f);
            play.anchorMax = new Vector2(1f, 1f);
            play.pivot = new Vector2(0.5f, 1f);
            play.offsetMin = new Vector2(0f, -40f);
            play.offsetMax = Vector2.zero;
            string[] playLabels = { "Solo", "Multiplayer" };
            for (int i = 0; i < 2; i++)
            {
                bool mp = i == 1;
                _play[i] = UiKit.Panel(play, "Play" + i, () => SelectPlay(mp), out _);
                ((RectTransform)_play[i].transform).Anchor(i / 2f, 0f, (i + 1) / 2f, 1f);
                ((RectTransform)_play[i].transform).offsetMin = new Vector2(i == 0 ? 0f : 3f, 0f);
                ((RectTransform)_play[i].transform).offsetMax = new Vector2(i == 1 ? 0f : -3f, 0f);
                _playTexts[i] = UiKit.FitText(_play[i].transform, "Label", playLabels[i], 20f, TextAlignmentOptions.Center);
                _playTexts[i].rectTransform.Stretch(4f, 4f, 2f, 2f);
            }

            RectTransform tabs = UiKit.Rect("Tabs", area);
            tabs.anchorMin = new Vector2(0f, 1f);
            tabs.anchorMax = new Vector2(1f, 1f);
            tabs.pivot = new Vector2(0.5f, 1f);
            tabs.offsetMin = new Vector2(0f, -86f);
            tabs.offsetMax = new Vector2(0f, -48f);
            for (int i = 0; i < Tabs.Length; i++)
            {
                int index = i;
                _tabs[i] = UiKit.Panel(tabs, "Tab" + i, () => SelectTab(index), out _);
                ((RectTransform)_tabs[i].transform).Anchor(i / (float)Tabs.Length, 0f, (i + 1) / (float)Tabs.Length, 1f);
                ((RectTransform)_tabs[i].transform).offsetMin = new Vector2(i == 0 ? 0f : 3f, 0f);
                ((RectTransform)_tabs[i].transform).offsetMax = new Vector2(i == Tabs.Length - 1 ? 0f : -3f, 0f);
                _tabTexts[i] = UiKit.FitText(_tabs[i].transform, "Label", Tabs[i].label, 18f, TextAlignmentOptions.Center);
                _tabTexts[i].rectTransform.Stretch(4f, 4f, 2f, 2f);
            }

            for (int i = 0; i < MaxRows; i++)
            {
                int index = i;
                Button rowButton = UiKit.Panel(area, "Row" + i, () => OpenDetails(index), out _);
                rowButton.gameObject.SetActive(false);
                ColorBlock rowColors = rowButton.colors;
                rowColors.normalColor = new Color(0.32f, 0.32f, 0.36f, 0.08f);
                rowColors.selectedColor = rowColors.normalColor;
                rowButton.colors = rowColors;
                RectTransform row = (RectTransform)rowButton.transform;
                row.anchorMin = new Vector2(0f, 1f);
                row.anchorMax = new Vector2(1f, 1f);
                row.pivot = new Vector2(0.5f, 1f);
                row.offsetMin = new Vector2(0f, -(RowsTop + (i + 1) * RowHeight));
                row.offsetMax = new Vector2(0f, -(RowsTop + i * RowHeight));
                TextMeshProUGUI rank = UiKit.FitText(row, "Rank", "", 20f, TextAlignmentOptions.MidlineRight, UiKit.Gold);
                rank.rectTransform.Anchor(0f, 0f, 0f, 1f);
                rank.rectTransform.offsetMax = new Vector2(34f, 0f);
                var avatarGo = UiKit.Rect("Avatar", row).Place(new Vector2(0f, 0.5f), new Vector2(42f, 0f), new Vector2(38f, 38f));
                avatarGo.pivot = new Vector2(0f, 0.5f);
                RawImage avatar = avatarGo.gameObject.AddComponent<RawImage>();
                avatar.raycastTarget = false;
                TextMeshProUGUI name = UiKit.FitText(row, "Name", "", 20f, TextAlignmentOptions.TopLeft);
                name.rectTransform.Stretch(88f, 0f, 2f, RowHeight * 0.45f);
                TextMeshProUGUI stats = UiKit.FitText(row, "Stats", "", 16f, TextAlignmentOptions.BottomLeft, UiKit.Dim);
                stats.rectTransform.Stretch(88f, 0f, RowHeight * 0.5f, 4f);
                row.gameObject.SetActive(false);
                _rows.Add((row, avatar, rank, name, stats));
            }

            _status = UiKit.Text(area, "Status", "", 20f, TextAlignmentOptions.TopLeft, UiKit.Dim);
            _status.rectTransform.anchorMin = new Vector2(0f, 1f);
            _status.rectTransform.anchorMax = new Vector2(1f, 1f);
            _status.rectTransform.pivot = new Vector2(0.5f, 1f);
            _status.rectTransform.offsetMin = new Vector2(0f, -(RowsTop + 84f));
            _status.rectTransform.offsetMax = new Vector2(0f, -RowsTop);

            _details = UiKit.Panel(area, "Details", CloseDetails, out _);
            var details = (RectTransform)_details.transform;
            details.anchorMin = Vector2.zero;
            details.anchorMax = Vector2.one;
            details.offsetMin = new Vector2(0f, 196f);
            details.offsetMax = new Vector2(0f, -RowsTop);
            _detailsText = UiKit.FitText(_details.transform, "Text", "", 18f, TextAlignmentOptions.TopLeft);
            _detailsText.rectTransform.Stretch(12f, 12f, 10f, 10f);
            _details.gameObject.SetActive(false);

            _mine = UiKit.Text(area, "Mine", "", 18f);
            _mine.rectTransform.anchorMin = new Vector2(0f, 0f);
            _mine.rectTransform.anchorMax = new Vector2(1f, 0f);
            _mine.rectTransform.pivot = new Vector2(0.5f, 0f);
            _mine.rectTransform.offsetMin = Vector2.zero;
            _mine.rectTransform.offsetMax = new Vector2(0f, 190f);
        }

        /// <summary>Board to show; fetched when its period or difficulty was not loaded in the last minute.</summary>
        public void Show(RunMode mode, string periodId, string difficulty)
        {
            _mode = mode;
            _periodId = periodId;
            _difficulty = difficulty;
            Refresh();
        }

        /// <summary>
        /// The seeded-run screen was opened (maybe after a run): boards older than <see cref="MinRefetchSeconds"/>
        /// are loaded again, so opening and closing the screen repeatedly does not send requests either.
        /// </summary>
        public void Invalidate()
        {
            foreach (string k in Boards.Where(b => Time.unscaledTime - b.Value.at > MinRefetchSeconds).Select(b => b.Key).ToList())
                Boards.Remove(k);
            _shownKey = null;
        }

        private const float MinRefetchSeconds = 10f;

        /// <summary>When a board last failed to load: not asked again sooner than <see cref="MinRefetchSeconds"/>.</summary>
        private static readonly Dictionary<string, float> Failed = new Dictionary<string, float>();

        private string BoardsKey => $"{_periodId}/{_difficulty}";

        private void SelectTab(int index)
        {
            _tab = index;
            Refresh();
        }

        private void SelectPlay(bool multiplayer)
        {
            _multiplayer = multiplayer;
            Refresh();
        }

        private void Update()
        {
            if (_periodId != null && _loadingKey == null && Boards.TryGetValue(BoardsKey, out var b) && Time.unscaledTime - b.at > RefreshSeconds)
                Refresh();
        }

        private void Refresh()
        {
            if (_periodId == null) return;
            string key = $"{_multiplayer}/{_periodId}/{_tab}/{_difficulty}";
            for (int i = 0; i < _tabs.Length; i++) _tabTexts[i].color = i == _tab ? UiKit.Gold : UiKit.Dim;
            for (int i = 0; i < 2; i++) _playTexts[i].color = (i == 1) == _multiplayer ? UiKit.Gold : UiKit.Dim;
            if (key != _shownKey) CloseDetails();
            _shownKey = key;
            ShowMine();

            if (!ServerClient.Enabled || ServerClient.Instance == null)
            {
                SetRows(null);
                _status.text = "Server disabled in the config (Server.Enabled).";
                return;
            }
            string boardsKey = BoardsKey;
            bool cached = Boards.TryGetValue(boardsKey, out var hit);
            if (cached) ShowBoard(hit.body);
            if (cached && Time.unscaledTime - hit.at <= RefreshSeconds) return;
            if (_loadingKey == boardsKey) return; // already on its way
            if (!cached && Failed.TryGetValue(boardsKey, out float failedAt) && Time.unscaledTime - failedAt < MinRefetchSeconds) return; // error stays shown
            if (!cached)
            {
                SetRows(null);
                _status.text = "Loading...";
            }

            _loadingKey = boardsKey;
            int request = ++_request;
            string path = $"/v1/leaderboard/all?period={Uri.EscapeDataString(_periodId)}&difficulty={_difficulty}&limit={MaxRows}";
            ServerClient.Instance.Get(path, res =>
            {
                if (this == null) return;
                if (request == _request) _loadingKey = null;
                if (res.Ok)
                {
                    Boards[boardsKey] = (res.Body, Time.unscaledTime);
                    Failed.Remove(boardsKey);
                }
                else if (!cached) Failed[boardsKey] = Time.unscaledTime;
                else
                    Boards[boardsKey] = (hit.body, Time.unscaledTime); // keep the old rows; try again later
                if (request != _request || BoardsKey != boardsKey) return; // another board is shown now
                if (res.Ok) ShowBoard(res.Body);
                else if (!cached)
                {
                    SetRows(null);
                    _status.text = res.Unreachable ? "Leaderboard server unreachable." : "Leaderboard error: " + res.Message;
                }
            });
        }

        /// <summary>Shows the selected Solo / Multiplayer board and category from a loaded period.</summary>
        private void ShowBoard(JObject body)
        {
            var entries = body["boards"]?[$"{(_multiplayer ? 1 : 0)}/{Tabs[_tab].category}"] as JArray;
            if (_detailsId == null) SetRows(entries);
            else _entries = entries;
            bool final = body.Value<bool?>("final") ?? false;
            var parts = body["parts"] as JArray;
            string part = parts != null && parts.Count > 1
                ? $"Game updated this period: part {parts.Values<int>().ToList().IndexOf(body.Value<int>("generation")) + 1} of {parts.Count}. "
                : "";
            _status.text = part + (entries == null || entries.Count == 0 ? "No ranked runs yet. Be the first." : final ? "Final results." : "");
        }

        private void SetRows(JArray entries)
        {
            _entries = entries;
            for (int i = 0; i < _rows.Count; i++)
            {
                var (row, avatar, rank, name, stats) = _rows[i];
                JToken e = entries != null && i < entries.Count ? entries[i] : null;
                _rowIds[i] = e?.Value<string>("id");
                row.gameObject.SetActive(e != null && _detailsId == null);
                if (e == null) continue;
                rank.text = "#" + e.Value<int>("rank");
                _rowRanks[i] = rank.text;
                name.text = "<noparse>" + (e.Value<string>("persona") ?? "Player") + "</noparse>" + ReviewTag(e);
                int seconds = e.Value<int?>("gameTime") ?? 0;
                stats.text = $"<color=#ffc300>{e.Value<int>("score")}</color>  {e.Value<int>("maxDepth")} m  {TimeSpan.FromSeconds(seconds):hh\\:mm\\:ss}  {OutcomeShort(e.Value<string>("outcome"))}";
                SetAvatar(avatar, e.Value<string>("avatar"));
            }
        }

        private void OpenDetails(int index)
        {
            string id = _rowIds[index];
            if (string.IsNullOrEmpty(id) || ServerClient.Instance == null) return;
            _detailsId = id;
            foreach (var r in _rows) r.row.gameObject.SetActive(false);
            _details.gameObject.SetActive(true);
            string rank = _rowRanks[index];
            if (Details.TryGetValue(id, out JObject cached))
            {
                _detailsText.text = DetailsText(cached, rank);
                return;
            }
            _detailsText.text = "Loading...";
            ServerClient.Instance.Get("/v1/runs/" + id, res =>
            {
                if (this == null || _detailsId != id) return; // closed or replaced meanwhile
                if (!res.Ok)
                {
                    _detailsText.text = (res.Unreachable ? "Leaderboard server unreachable." : "Could not load the run: " + res.Message) +
                                        "\n<color=#9a9a9a>Click to close.</color>";
                    return;
                }
                Details[id] = res.Body;
                _detailsText.text = DetailsText(res.Body, rank);
            });
        }

        private void CloseDetails()
        {
            if (_detailsId == null) return;
            _detailsId = null;
            _details.gameObject.SetActive(false);
            SetRows(_entries);
        }

        private static string DetailsText(JObject d, string rank)
        {
            var sb = new StringBuilder();
            sb.Append($"<color=#ffc300>{rank}</color> <noparse>{d.Value<string>("persona")}</noparse>{ReviewTag(d)}   <color=#9a9a9a><size=80%>click to close</size></color>\n");
            if (d.Value<string>("review") == "needs")
                sb.Append("<color=#ffb040><size=80%>This run looks unusual next to the other players on the same world and waits for a check. It keeps its place meanwhile.</size></color>\n");
            sb.Append($"<color=#ffc300>{d.Value<int>("score")}</color>  {d.Value<int>("maxDepth")} m  " +
                      $"{TimeSpan.FromSeconds(d.Value<int>("gameTime")):hh\\:mm\\:ss}  {OutcomeShort(d.Value<string>("outcome"))}\n");
            int? real = d.Value<int?>("realTime");
            sb.Append($"<color=#9a9a9a><size=80%>game time (scored) {TimeSpan.FromSeconds(d.Value<int>("gameTime")):hh\\:mm\\:ss}, " +
                      $"real time {(real == null ? "-" : TimeSpan.FromSeconds(real.Value).ToString("hh\\:mm\\:ss"))}</size></color>\n\n");

            sb.Append("<color=#ffc300>MODS</color>\n");
            var mods = d["mods"] as JArray;
            if (mods == null || mods.Count == 0) sb.Append("<color=#9a9a9a>none</color>\n");
            else
                foreach (JToken m in mods)
                {
                    sb.Append("<noparse>").Append(m.Value<string>("name")).Append("</noparse>");
                    string version = m.Value<string>("version");
                    if (!string.IsNullOrEmpty(version)) sb.Append(" <color=#9a9a9a><noparse>").Append(version).Append("</noparse></color>");
                    sb.Append(ModTag(m.Value<string>("category"))).Append('\n');
                }
            var options = d["moddedOptions"] as JArray;
            if (options != null && options.Count > 0)
                sb.Append("<color=orange>QoL gameplay options: ")
                  .Append(string.Join(", ", options.Values<string>().Select(o => o.StartsWith("qol.game.", StringComparison.Ordinal) ? o.Substring(9) : o)))
                  .Append("</color>\n");

            var layers = d["layers"] as JArray;
            if (layers != null && layers.Count > 0)
            {
                sb.Append("\n<color=#ffc300>LAYERS</color>  <color=#9a9a9a><size=80%>reached at game time / real time</size></color>\n");
                int n = 0;
                foreach (JToken l in layers)
                {
                    int? lr = l.Value<int?>("realTime");
                    sb.Append($"{l.Value<int>("biome") + 1}: {TimeSpan.FromSeconds(l.Value<int>("gameTime")):hh\\:mm\\:ss}");
                    if (lr != null) sb.Append($" <color=#9a9a9a>/ {TimeSpan.FromSeconds(lr.Value):hh\\:mm\\:ss}</color>");
                    sb.Append(++n % 2 == 0 ? "\n" : "     ");
                }
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>"Need verifying" (flagged for a check) or "Verified" (an admin checked a video), after the player name.</summary>
        private static string ReviewTag(JToken e)
        {
            switch (e.Value<string>("review"))
            {
                case "needs": return " <color=#ffb040><size=75%>Need verifying</size></color>";
                case "verified": return " <color=#7c7><size=75%>Verified</size></color>";
                default: return "";
            }
        }

        private static string ModTag(string category)
        {
            switch (category)
            {
                case "prepared": return "  <color=#80c0ff><size=80%>Prepared</size></color>";
                case "modded": return "  <color=orange><size=80%>Modded</size></color>";
                case "banned": return "  <color=#ff6060><size=80%>Banned</size></color>";
                case "unknown": return "  <color=#9a9a9a><size=80%>not reviewed</size></color>";
                default: return "";
            }
        }

        private void SetAvatar(RawImage img, string url)
        {
            img.texture = null;
            img.color = new Color(1f, 1f, 1f, 0.15f);
            if (string.IsNullOrEmpty(url) || !url.StartsWith("https://", StringComparison.Ordinal)) return;
            if (Avatars.TryGetValue(url, out Texture2D cached))
            {
                img.texture = cached;
                img.color = Color.white;
                return;
            }
            StartCoroutine(LoadAvatar(img, url));
        }

        private static IEnumerator LoadAvatar(RawImage img, string url)
        {
            using (UnityWebRequest req = UnityWebRequestTexture.GetTexture(url))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) yield break;
                Texture2D tex = DownloadHandlerTexture.GetContent(req);
                if (tex == null) yield break;
                Avatars[url] = tex;
                if (img != null)
                {
                    img.texture = tex;
                    img.color = Color.white;
                }
            }
        }

        private void ShowMine()
        {
            var sb = new StringBuilder("<color=#ffc300>YOUR RUNS</color>\n");
            List<RunRecord> runs = RunStorage.ListResults(_periodId, _difficulty);
            if (runs.Count == 0) sb.Append("<color=#9a9a9a>No runs yet.</color>");
            int shown = 0;
            foreach (RunRecord r in runs)
            {
                if (shown++ == 4) break;
                string verdict = r.Offline || r.ServerRunId == null ? "<color=#9a9a9a>offline</color>"
                    : r.Server == null ? "<color=#9a9a9a>sending...</color>"
                    : r.Server.Ranked ? $"<color=#ffc300>{r.Server.Score}</color>"
                    : $"<color=#ff6060>unranked</color> <size=80%>{string.Join(", ", r.Server.Reasons)}</size>";
                if (r.Server?.CategoryNotes != null && r.Server.CategoryNotes.Count > 0)
                    verdict += " <color=orange><size=80%>Modded: loadout broke the rules</size></color>";
                sb.Append($"{verdict}  {r.MaxDescentDepthMeters:0} m  {TimeSpan.FromSeconds(r.GameTime):hh\\:mm\\:ss}  {OutcomeShort(r.Outcome.ToString())}\n");
            }
            _mine.text = sb.ToString();
        }

        private static string OutcomeShort(string outcome)
        {
            switch (outcome)
            {
                case "Death": return "died";
                case "EndingResolved": return "<color=#ffc300>resolved</color>";
                case "EndingEscape": return "<color=#ffc300>escaped</color>";
                case "EndingMerc": return "<color=#ffc300>merc</color>";
                case "Abandoned": return "left";
                default: return "";
            }
        }
    }
}
