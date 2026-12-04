using System.Collections.Generic;
using System.Linq;
using System.Text;
using DailySeeds.Integrity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DailySeeds.UI
{
    /// <summary>
    /// Mod check of the seeded-run screen: a button in the footer whose frame shows the category the installed
    /// mods put a run in (green Vanilla, blue Prepared, yellow Modded, pulsing red not ranked), and a full-screen
    /// list of the mods with their class and the registry note (tooltip). "Adjust mod list as" turns mods off by
    /// renaming (ModToggle); the player restarts the game.
    /// </summary>
    internal sealed class ModPanel : MonoBehaviour
    {
        private static readonly Color Green = new Color(0.35f, 0.85f, 0.4f);
        private static readonly Color Blue = new Color(0.45f, 0.72f, 1f);
        private static readonly Color Yellow = new Color(1f, 0.8f, 0.2f);
        private static readonly Color Grey = new Color(0.6f, 0.6f, 0.65f);

        private Image[] _border;
        private TextMeshProUGUI _title, _sub;

        private RectTransform _overlay, _list;
        private ArrowScroll _scroll;
        private TextMeshProUGUI _header, _summary, _message;
        private Button _asVanilla, _asModded, _reset;

        private BuildCategory _category = BuildCategory.Checking;
        private List<ModLine> _lines = new List<ModLine>();
        private string _listKey, _armed;
        private bool _restartNeeded;

        public bool Shown => _overlay != null && _overlay.gameObject.activeSelf;

        private void OnEnable() => ModCheck.Changed += Refresh;
        private void OnDisable() => ModCheck.Changed -= Refresh;

        // ---- footer button ----

        public void BuildButton(RectTransform footer, Vector2 size)
        {
            Button button = UiKit.Panel(footer, "Mods", Show, out _);
            ((RectTransform)button.transform).Place(new Vector2(0f, 0.5f), Vector2.zero, size);
            _border = UiKit.Border(button.transform, Color.white, 3f);
            _title = UiKit.FitText(button.transform, "Title", "", 30f, TextAlignmentOptions.BottomLeft);
            _title.rectTransform.Stretch(20f, 16f, 8f, size.y * 0.48f);
            _sub = UiKit.FitText(button.transform, "Sub", "", 20f, TextAlignmentOptions.TopLeft, UiKit.Dim);
            _sub.rectTransform.Stretch(20f, 16f, size.y * 0.55f, 8f);
        }

        private void Update()
        {
            if (_border == null) return;
            Color c = CategoryColor(_category);
            if (_category == BuildCategory.Banned) c.a = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f));
            foreach (Image side in _border) side.color = c;
            if (Shown) Layout();
        }

        private string _laidSummary, _laidMessage;

        /// <summary>The list takes all the height the summary above and the message below do not use.</summary>
        private void Layout()
        {
            if (_summary.text == _laidSummary && _message.text == _laidMessage) return;
            float width = _summary.rectTransform.rect.width;
            if (width <= 0f) return;
            _laidSummary = _summary.text;
            _laidMessage = _message.text;
            float summary = _summary.text.Length == 0 ? 0f : Mathf.Min(_summary.GetPreferredValues(_summary.text, width, 0f).y, 160f);
            float message = _message.text.Length == 0 ? 0f : Mathf.Min(_message.GetPreferredValues(_message.text, width, 0f).y, 130f);
            Band(_summary.rectTransform, 104f, summary + 2f);
            _message.rectTransform.offsetMin = new Vector2(0f, 118f);
            _message.rectTransform.offsetMax = new Vector2(0f, 120f + message);
            ((RectTransform)_scroll.transform).Stretch(0f, 0f, 104f + summary + 8f, 118f + message + (message > 0f ? 10f : 0f));
        }

        // ---- overlay ----

        public void BuildOverlay(RectTransform root)
        {
            RectTransform column = UiKit.Window(root, "Mods", out _overlay);

            Band(UiKit.FitText(column, "Title", "YOUR MODS", 44f, TextAlignmentOptions.BottomLeft, UiKit.Gold).rectTransform, 0f, 56f);
            _header = UiKit.FitText(column, "Header", "", 26f);
            Band(_header.rectTransform, 62f, 36f);
            _summary = UiKit.Text(column, "Summary", "", 20f, TextAlignmentOptions.TopLeft, UiKit.Dim);
            Band(_summary.rectTransform, 104f, 30f); // heights follow the texts (Layout)

            _list = UiKit.ScrollArea(column, "List", out _scroll);
            ((RectTransform)_scroll.transform).Stretch(0f, 0f, 206f, 210f);
            _list.GetComponent<VerticalLayoutGroup>().spacing = 6f;

            _message = UiKit.Text(column, "Message", "", 20f, TextAlignmentOptions.BottomLeft);
            _message.rectTransform.anchorMin = new Vector2(0f, 0f);
            _message.rectTransform.anchorMax = new Vector2(1f, 0f);
            _message.rectTransform.offsetMin = new Vector2(0f, 120f);
            _message.rectTransform.offsetMax = new Vector2(0f, 200f);

            TextMeshProUGUI label = UiKit.FitText(column, "Adjust", "Adjust mod list as:", 22f, TextAlignmentOptions.BottomLeft, UiKit.Dim);
            label.rectTransform.anchorMin = new Vector2(0f, 0f);
            label.rectTransform.anchorMax = new Vector2(1f, 0f);
            label.rectTransform.offsetMin = new Vector2(0f, 82f);
            label.rectTransform.offsetMax = new Vector2(0f, 112f);

            RectTransform footer = UiKit.Rect("Footer", column);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.offsetMin = new Vector2(0f, 0f);
            footer.offsetMax = new Vector2(0f, 72f);
            _asVanilla = Action(footer, "Vanilla", 0f, 180f, "vanilla");
            _asModded = Action(footer, "Modded", 195f, 180f, "modded");
            _reset = Action(footer, "Reset", 390f, 160f, "reset");
            UiKit.Tooltip(_asVanilla.gameObject, "Adjust as Vanilla", "Turns off every mod that is not on the Vanilla list (loadout mods too). Restart the game afterwards.");
            UiKit.Tooltip(_asModded.gameObject, "Adjust as Modded", "Turns off only banned mods, so runs are ranked on the Modded boards. Restart the game afterwards.");
            UiKit.Tooltip(_reset.gameObject, "Reset", "Turns every mod Daily Seeds turned off back on. Restart the game afterwards.");
            Button close = UiKit.TextButton(footer, "Close", "Close", 28f, Hide, out _);
            ((RectTransform)close.transform).Place(new Vector2(1f, 0.5f), Vector2.zero, new Vector2(180f, 72f));

            _overlay.gameObject.SetActive(false);
        }

        private Button Action(RectTransform footer, string label, float x, float width, string action)
        {
            Button b = UiKit.TextButton(footer, label, label, 26f, () => OnAction(action), out _);
            ((RectTransform)b.transform).Place(new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(width, 72f));
            return b;
        }

        private static void Band(RectTransform rt, float top, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(0f, -(top + height));
            rt.offsetMax = new Vector2(0f, -top);
        }

        public void Show()
        {
            _armed = null;
            _message.text = "";
            _listKey = null;
            _laidSummary = _laidMessage = null;
            _overlay.gameObject.SetActive(true);
            ModCheck.Refresh();
            Refresh();
            _scroll.ResetToTop();
        }

        public void Hide()
        {
            _armed = null;
            _overlay.gameObject.SetActive(false);
        }

        // ---- state ----

        /// <summary>Recomputes the category (button) and, while the list is open, the list and its notes.</summary>
        public void Refresh()
        {
            if (_title == null) return;
            _lines = ModCheck.Lines();
            _category = ModCheck.Category(_lines, out List<string> moddedOptions, out List<string> unrankedOptions);
            bool pending = _restartNeeded || _lines.Any(l => l.DisabledPending);

            _title.text = "MODS:  " + Colored(CategoryName(_category), _category);
            int loaded = _lines.Count(l => !l.DisabledNow);
            _sub.text = pending ? "<color=orange>Restart the game to apply the changes</color>" : $"{loaded} mods. Click to review.";

            if (!Shown) return;
            _header.text = "Results go to:  " + Colored(BoardName(_category), _category);
            _summary.text = Summary(moddedOptions, unrankedOptions, pending);
            bool canAdjust = ModCheck.Loaded;
            _asVanilla.interactable = canAdjust;
            _asModded.interactable = canAdjust;
            _reset.interactable = ModToggle.HasChanges;

            string key = string.Join("|", _lines.Select(l => $"{l.Guid}:{l.Class}:{l.DisabledPending}:{l.DisabledNow}:{l.Note}"));
            if (key == _listKey) return;
            _listKey = key;
            foreach (Transform child in _list) Destroy(child.gameObject);
            foreach (ModLine line in _lines) Row(line);
        }

        private void Row(ModLine line)
        {
            Color c = ClassColor(line.Class);
            string hex = ColorUtility.ToHtmlStringRGB(c);
            var sb = new StringBuilder();
            sb.Append($"<noparse>{line.Name}</noparse>");
            if (!string.IsNullOrEmpty(line.Version)) sb.Append($"  <color=#9a9a9a><size=80%>{line.Version}</size></color>");
            sb.Append($"    <color=#{hex}><size=80%>{ClassName(line)}</size></color>");
            if (line.DisabledNow) sb.Append("  <color=#9a9a9a><size=80%>turned off by Daily Seeds</size></color>");
            else if (line.DisabledPending) sb.Append("  <color=orange><size=80%>off after restart</size></color>");
            TextMeshProUGUI text = UiKit.Text(_list, "Mod", sb.ToString(), 22f, TextAlignmentOptions.MidlineLeft, line.DisabledNow ? UiKit.Dim : Color.white);
            // Tooltip: only the reviewer's note, in the colour of the mod's class.
            if (string.IsNullOrEmpty(line.Note) || line.Self) return;
            text.raycastTarget = true;
            UiKit.Tooltip(text.gameObject, $"<color=#{hex}><noparse>{line.Name}</noparse></color>", $"<color=#{hex}><noparse>{line.Note}</noparse></color>");
        }

        private string Summary(List<string> moddedOptions, List<string> unrankedOptions, bool pending)
        {
            var sb = new StringBuilder();
            var loaded = _lines.Where(l => !l.DisabledNow).ToList();
            switch (_category)
            {
                case BuildCategory.Checking: sb.AppendLine("Checking the mod list with the server..."); break;
                case BuildCategory.NoServer: sb.AppendLine(ModCheck.Error + " The server decides the category when a run starts."); break;
                case BuildCategory.Banned:
                    var banned = loaded.Where(l => l.Class == ModClass.Banned).Select(l => l.Name).ToList();
                    banned.AddRange(IncompatibleMods.DetectLoaded());
                    sb.AppendLine("<color=#ff6060>Runs are not ranked" + (banned.Count > 0 ? ": " + string.Join(", ", banned) : "") + ".</color>");
                    break;
                case BuildCategory.Modded:
                    int other = loaded.Count(l => l.Class == ModClass.Modded || l.Class == ModClass.NotReviewed);
                    if (other > 0) sb.AppendLine($"{other} mod(s) are not on the Vanilla list. Hover a mod for the reviewer's note.");
                    break;
                case BuildCategory.Prepared: sb.AppendLine("Loadout mods put runs on the Prepared boards."); break;
                default: sb.AppendLine("Every mod is allowed on the Vanilla boards."); break;
            }
            if (unrankedOptions.Count > 0)
                sb.AppendLine("<color=#ff6060>QoL Unknown option " + string.Join(", ", unrankedOptions.Select(Short)) + " is on: not ranked. Turn it off in the settings.</color>");
            if (moddedOptions.Count > 0)
                sb.AppendLine("<color=orange>QoL Unknown gameplay options (" + string.Join(", ", moddedOptions.Select(Short)) + ") mean Modded. Turn them off in the settings for Vanilla.</color>");
            if (MultiplayerProbe.SessionRunning()) sb.AppendLine("Multiplayer session: results go to the multiplayer boards.");
            if (!string.IsNullOrEmpty(Plugin.SeedOverride.Value)) sb.AppendLine("<color=orange>Debug seed override active.</color>");
            if (pending) sb.AppendLine("<color=orange>Mod changes apply after you restart the game.</color>");
            return sb.ToString().TrimEnd();
        }

        private static string Short(string option) => option.StartsWith("qol.game.") ? option.Substring("qol.game.".Length) : option;

        // ---- adjust ----

        private void OnAction(string action)
        {
            List<ModLine> loaded = _lines.Where(l => l.Info != null).ToList();
            List<ModLine> targets = action == "vanilla"
                ? loaded.Where(l => !l.Self && !l.Required && !l.DisabledPending && l.Class != ModClass.Vanilla).ToList()
                : action == "modded"
                    ? loaded.Where(l => !l.Self && !l.Required && !l.DisabledPending && l.Class == ModClass.Banned).ToList()
                    : null;

            if (action != "reset" && targets.Count == 0)
            {
                _armed = null;
                _message.text = action == "vanilla" ? "Nothing to turn off: every loaded mod is on the Vanilla list." : "Nothing to turn off: no banned mods are loaded.";
                return;
            }
            if (_armed != action)
            {
                _armed = action;
                _message.text = action == "reset"
                    ? "<color=orange>Click Reset again to turn every mod Daily Seeds turned off back on.</color>"
                    : $"<color=orange>Click {(action == "vanilla" ? "Vanilla" : "Modded")} again to turn off: {string.Join(", ", targets.Select(t => t.Name))}.</color>";
                return;
            }
            _armed = null;

            ModToggle.Result r = action == "reset"
                ? ModToggle.Reset()
                : ModToggle.Disable(targets, loaded.Except(targets));
            if (r.Done.Count > 0) _restartNeeded = true;
            var sb = new StringBuilder();
            if (r.Done.Count > 0)
                sb.AppendLine((action == "reset" ? "Turned back on: " : "Turned off: ") + string.Join(", ", r.Done) + ". <color=orange>Restart the game to apply.</color>");
            else sb.AppendLine(action == "reset" ? "Nothing to turn back on." : "Nothing was turned off.");
            if (r.Deferred) sb.AppendLine("<color=#9a9a9a>Some files are in use: they are renamed when you close the game.</color>");
            if (r.Skipped.Count > 0) sb.AppendLine("<color=#ff6060>Kept: " + string.Join("; ", r.Skipped) + "</color>");
            _message.text = sb.ToString().TrimEnd();
            _listKey = null;
            Refresh();
        }

        // ---- names and colours ----

        private static string Colored(string text, BuildCategory c) => $"<color=#{ColorUtility.ToHtmlStringRGB(CategoryColor(c))}>{text}</color>";

        private static Color CategoryColor(BuildCategory c)
        {
            switch (c)
            {
                case BuildCategory.Vanilla: return Green;
                case BuildCategory.Prepared: return Blue;
                case BuildCategory.Modded: return Yellow;
                case BuildCategory.Banned: return UiKit.Red;
                default: return Grey;
            }
        }

        private static string CategoryName(BuildCategory c)
        {
            switch (c)
            {
                case BuildCategory.Vanilla: return "VANILLA";
                case BuildCategory.Prepared: return "PREPARED";
                case BuildCategory.Modded: return "MODDED";
                case BuildCategory.Banned: return "NOT RANKED";
                case BuildCategory.NoServer: return "UNKNOWN";
                default: return "CHECKING...";
            }
        }

        private static string BoardName(BuildCategory c)
        {
            switch (c)
            {
                case BuildCategory.Vanilla: return "Vanilla leaderboards";
                case BuildCategory.Prepared: return "Prepared leaderboards";
                case BuildCategory.Modded: return "Modded leaderboards";
                case BuildCategory.Banned: return "no leaderboard (not ranked)";
                case BuildCategory.NoServer: return "unknown (no connection)";
                default: return "checking...";
            }
        }

        private static Color ClassColor(ModClass c)
        {
            switch (c)
            {
                case ModClass.Vanilla: return Green;
                case ModClass.Prepared: return Blue;
                case ModClass.Modded: return Yellow;
                case ModClass.Banned: return UiKit.Red;
                default: return ModCheck.Loaded ? new Color(1f, 0.6f, 0.2f) : Grey;
            }
        }

        private static string ClassName(ModLine line)
        {
            if (line.Required) return "REQUIRED";
            switch (line.Class)
            {
                case ModClass.Vanilla: return "VANILLA";
                case ModClass.Prepared: return "PREPARED";
                case ModClass.Modded: return "MODDED";
                case ModClass.Banned: return "BANNED";
                default: return ModCheck.Loaded ? "NOT REVIEWED" : "?";
            }
        }
    }
}
