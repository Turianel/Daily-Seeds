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

        private readonly Button[] _tabs = new Button[Tabs.Length];
        private readonly TextMeshProUGUI[] _tabTexts = new TextMeshProUGUI[Tabs.Length];
        private readonly Button[] _play = new Button[2];
        private readonly TextMeshProUGUI[] _playTexts = new TextMeshProUGUI[2];
        private bool _multiplayer = Integrity.MultiplayerProbe.TogetherInstalled;
        private readonly List<(RectTransform row, RawImage avatar, TextMeshProUGUI rank, TextMeshProUGUI name, TextMeshProUGUI stats)> _rows =
            new List<(RectTransform, RawImage, TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI)>();
        private TextMeshProUGUI _status, _mine;

        private int _tab;
        private RunMode _mode;
        private string _periodId, _difficulty;
        private string _shownKey;
        private float _fetchedAt = -999f;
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
                RectTransform row = UiKit.Rect("Row" + i, area);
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

            _mine = UiKit.Text(area, "Mine", "", 18f);
            _mine.rectTransform.anchorMin = new Vector2(0f, 0f);
            _mine.rectTransform.anchorMax = new Vector2(1f, 0f);
            _mine.rectTransform.pivot = new Vector2(0.5f, 0f);
            _mine.rectTransform.offsetMin = Vector2.zero;
            _mine.rectTransform.offsetMax = new Vector2(0f, 190f);
        }

        /// <summary>Board to show; fetched again when it changes or after a minute.</summary>
        public void Show(RunMode mode, string periodId, string difficulty)
        {
            _mode = mode;
            _periodId = periodId;
            _difficulty = difficulty;
            Refresh(force: false);
        }

        public void Invalidate() => _shownKey = null;

        private void SelectTab(int index)
        {
            _tab = index;
            Refresh(force: true);
        }

        private void SelectPlay(bool multiplayer)
        {
            _multiplayer = multiplayer;
            Refresh(force: true);
        }

        private void Update()
        {
            if (_periodId != null && Time.unscaledTime - _fetchedAt > RefreshSeconds) Refresh(force: true);
        }

        private void Refresh(bool force)
        {
            if (_periodId == null) return;
            string key = $"{_multiplayer}/{_periodId}/{_tab}/{_difficulty}";
            for (int i = 0; i < _tabs.Length; i++) _tabTexts[i].color = i == _tab ? UiKit.Gold : UiKit.Dim;
            for (int i = 0; i < 2; i++) _playTexts[i].color = (i == 1) == _multiplayer ? UiKit.Gold : UiKit.Dim;
            if (!force && key == _shownKey) return;
            _shownKey = key;
            _fetchedAt = Time.unscaledTime;
            ShowMine();

            if (!ServerClient.Enabled || ServerClient.Instance == null)
            {
                SetRows(null);
                _status.text = "Server disabled in the config (Server.Enabled).";
                return;
            }
            _status.text = "Loading...";
            string category = Tabs[_tab].category;
            int request = ++_request;
            string path = $"/v1/leaderboard?multiplayer={(_multiplayer ? 1 : 0)}&period={Uri.EscapeDataString(_periodId)}&category={category}" +
                          $"&difficulty={_difficulty}&limit={MaxRows}";
            ServerClient.Instance.Get(path, res =>
            {
                if (request != _request || this == null) return; // a newer request replaced it
                if (!res.Ok)
                {
                    SetRows(null);
                    _status.text = res.Unreachable ? "Leaderboard server unreachable." : "Leaderboard error: " + res.Message;
                    return;
                }
                var entries = res.Body["entries"] as JArray;
                SetRows(entries);
                bool final = res.Body.Value<bool?>("final") ?? false;
                var parts = res.Body["parts"] as JArray;
                string part = parts != null && parts.Count > 1
                    ? $"Game updated this period: part {parts.Values<int>().ToList().IndexOf(res.Body.Value<int>("generation")) + 1} of {parts.Count}. "
                    : "";
                _status.text = part + (entries == null || entries.Count == 0 ? "No ranked runs yet. Be the first." : final ? "Final results." : "");
            });
        }

        private void SetRows(JArray entries)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                var (row, avatar, rank, name, stats) = _rows[i];
                JToken e = entries != null && i < entries.Count ? entries[i] : null;
                row.gameObject.SetActive(e != null);
                if (e == null) continue;
                rank.text = "#" + e.Value<int>("rank");
                name.text = e.Value<string>("persona") ?? "Player";
                int seconds = e.Value<int?>("gameTime") ?? 0;
                stats.text = $"<color=#ffc300>{e.Value<int>("score")}</color>  {e.Value<int>("maxDepth")} m  {TimeSpan.FromSeconds(seconds):hh\\:mm\\:ss}  {OutcomeShort(e.Value<string>("outcome"))}";
                SetAvatar(avatar, e.Value<string>("avatar"));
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
