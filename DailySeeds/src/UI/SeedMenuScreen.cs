using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using DailySeeds.Core;
using DailySeeds.Integrity;
using DailySeeds.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DailySeeds.UI
{
    /// <summary>
    /// Full-screen seeded-run menu, opened from <see cref="SeedMenuButton"/>. Left 3/4: run preparation
    /// as three steps (mode, difficulty, character). Right 1/4: leaderboard of the selected mode and
    /// difficulty (local results until the server exists). Built with uGUI on the game's main canvas.
    /// </summary>
    internal sealed class SeedMenuScreen : MonoBehaviour
    {
        private enum Step
        {
            Mode,
            Difficulty,
            Character
        }

        public static SeedMenuScreen Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._root != null && Instance._root.gameObject.activeSelf;


        private RectTransform _root, _content;
        private TextMeshProUGUI _notes, _lbTitle, _startText;
        private LeaderboardPanel _board;
        private ModPanel _mods;
        private bool _startTip;
        private Button _offline;
        private bool _awaitingStart;
        private Button _back, _start;
        private readonly Button[] _chips = new Button[3];
        private readonly TextMeshProUGUI[] _chipTexts = new TextMeshProUGUI[3];
        private readonly List<(TextMeshProUGUI text, Func<string> value)> _live = new List<(TextMeshProUGUI, Func<string>)>();
        /// <summary>Texts that pulse red while their condition holds (a period about to end); checked every frame.</summary>
        private readonly List<(TextMeshProUGUI text, Color normal, Func<bool> urgent)> _urgent = new List<(TextMeshProUGUI, Color, Func<bool>)>();

        private Step _step;
        private RunMode? _mode;
        private string _difficulty;
        private int _character;
        private bool _busy;
        private float _nextTick;
        private string _leaderboardKey;

        private SelectionPulse _selection;
        private readonly Dictionary<string, RectTransform> _selectable = new Dictionary<string, RectTransform>();
        private TextMeshProUGUI _charName, _charStats, _charDesc, _charQuirks;
        private ArrowScroll _charScroll;
        private readonly List<(int index, Graphic graphic)> _charGraphics = new List<(int, Graphic)>();

        public static void Create(PreRunScript menu)
        {
            RectTransform holder = UiKit.Rect("DailySeedsMenu", menu.mainCanvas.transform).Stretch();
            holder.SetAsLastSibling();
            Instance = holder.gameObject.AddComponent<SeedMenuScreen>();
            Instance.Build();
        }

        public static void Open()
        {
            if (Instance == null || Instance._busy || IsOpen) return;
            Instance._guideFromButton = false;
            Instance.StartCoroutine(Instance.Transition(true));
        }

        /// <summary>Opens the screen straight on the guide (the "?" button on the panorama).</summary>
        public static void OpenGuide()
        {
            if (Instance == null || Instance._busy) return;
            if (IsOpen)
            {
                Instance.ShowGuide(true);
                return;
            }
            Instance._guideFromButton = true;
            Instance.StartCoroutine(Instance.Transition(true));
        }

        private RectTransform _guide;
        private ArrowScroll _guideScroll;
        private bool _guideFromButton;
        private bool GuideShown => _guide != null && _guide.gameObject.activeSelf;

        private void ShowGuide(bool show)
        {
            _guide.gameObject.SetActive(show);
            if (show) _guideScroll.ResetToTop();
        }

        /// <summary>Closes the guide: back to the run screen, or out entirely when it was opened from the panorama.</summary>
        private void CloseGuide()
        {
            if (_guideFromButton) Close();
            else ShowGuide(false);
            _guideFromButton = false;
        }

        private void BuildGuide()
        {
            RectTransform column = UiKit.Window(_root, "Guide", out _guide);

            Band(UiKit.FitText(column, "Title", "HOW DAILY SEEDS WORKS", 44f, TextAlignmentOptions.BottomLeft, UiKit.Gold).rectTransform, 0f, 56f, 0f, 0f);

            RectTransform content = UiKit.ScrollArea(column, "Text", out _guideScroll);
            ((RectTransform)_guideScroll.transform).Stretch(0f, 0f, 70f, 92f);
            foreach (var (title, body) in GuideText.Sections)
            {
                UiKit.Text(content, "Heading", title, 28f, TextAlignmentOptions.TopLeft, UiKit.Gold);
                UiKit.Text(content, "Body", body, 21f);
            }

            RectTransform footer = UiKit.Rect("Footer", column);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.offsetMin = new Vector2(0f, 0f);
            footer.offsetMax = new Vector2(0f, 72f);
            Button web = UiKit.TextButton(footer, "Web", "Open web leaderboard", 24f, () => Application.OpenURL(GuideText.LeaderboardUrl), out _);
            ((RectTransform)web.transform).Place(new Vector2(0f, 0.5f), Vector2.zero, new Vector2(360f, 72f));
            Button close = UiKit.TextButton(footer, "Close", Loc("back", "Back"), 28f, CloseGuide, out _);
            ((RectTransform)close.transform).Place(new Vector2(1f, 0.5f), Vector2.zero, new Vector2(220f, 72f));

            _guide.gameObject.SetActive(false);
        }

        public static void Close(bool instant = false)
        {
            if (Instance == null || Instance._busy || !IsOpen) return;
            if (instant) Instance.SetOpen(false);
            else Instance.StartCoroutine(Instance.Transition(false));
        }

        private const float FadeSeconds = 0.15f;

        /// <summary>Short alpha fade (the game's full darkening is too slow for a menu).</summary>
        private IEnumerator Transition(bool open)
        {
            _busy = true;
            if (open) SetOpen(true);
            float from = open ? 0f : 1f, to = open ? 1f : 0f;
            for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
            {
                _group.alpha = Mathf.Lerp(from, to, t / FadeSeconds);
                yield return null;
            }
            _group.alpha = to;
            if (!open) SetOpen(false);
            _busy = false;
        }

        private void SetOpen(bool open)
        {
            transform.SetAsLastSibling();
            _root.gameObject.SetActive(open);
            if (!open)
            {
                RestoreOverlays();
                return;
            }
            _group.alpha = _busy ? 0f : 1f;
            RaiseAboveMenu();
            ShowGuide(_guideFromButton);
            _mods.Hide();
            Integrity.ModCheck.Refresh();
            RunStarter.ClearError();
            _leaderboardKey = null;
            _board.Invalidate();
            int chr = PreRunScript.characterSelected;
            _character = CharacterUnlocked(chr) ? chr : 0;
            GoTo(_mode == null ? Step.Mode : _step);
        }

        // ---- sorting ----
        // Parts of the menu (front panorama layer, logo) are canvases sorted above the main canvas, so the
        // screen gets its own canvas above all of them. The tooltip / darkening canvas and the console
        // must stay above the screen; they are raised while it is open and restored afterwards.

        private readonly List<(Canvas canvas, int order)> _raised = new List<(Canvas, int)>();

        private static bool IsOverlay(Canvas c)
        {
            if (c == null) return false;
            Canvas root = c.rootCanvas;
            if (GlobalDark.main != null && GlobalDark.main.canvas != null && root == GlobalDark.main.canvas.rootCanvas) return true;
            ConsoleScript console = ConsoleScript.instance;
            return console != null && console.consoleCanvas != null && c.transform.IsChildOf(console.consoleCanvas.transform.root);
        }

        private void RaiseAboveMenu()
        {
            int top = 0;
            foreach (Canvas c in FindObjectsOfType<Canvas>())
            {
                if (c == _canvas || IsOverlay(c) || c.transform.IsChildOf(transform)) continue;
                if (c.isRootCanvas || c.overrideSorting) top = Mathf.Max(top, c.sortingOrder);
            }
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = top + 1;

            RestoreOverlays();
            foreach (Canvas c in FindObjectsOfType<Canvas>())
            {
                if (!IsOverlay(c) || !(c.isRootCanvas || c.overrideSorting) || c.sortingOrder > _canvas.sortingOrder) continue;
                _raised.Add((c, c.sortingOrder));
                c.sortingOrder = _canvas.sortingOrder + 1;
            }
        }

        private void RestoreOverlays()
        {
            foreach (var (canvas, order) in _raised)
                if (canvas != null) canvas.sortingOrder = order;
            _raised.Clear();
        }

        // ---- layout ----

        private Canvas _canvas;
        private CanvasGroup _group;

        private void Build()
        {
            _root = UiKit.Rect("Root", transform).Stretch();
            _canvas = _root.gameObject.AddComponent<Canvas>();
            _root.gameObject.AddComponent<GraphicRaycaster>();
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            var bg = _root.gameObject.AddComponent<Image>();
            bg.sprite = UiKit.White;
            bg.color = new Color(0.02f, 0.02f, 0.04f, 0.94f);
            bg.raycastTarget = true; // blocks the vanilla menu underneath

            // Left: preparation (3/4).
            RectTransform left = UiKit.Rect("Prepare", _root).Anchor(0f, 0f, 0.75f, 1f);
            Band(UiKit.FitText(left, "Title", "SEEDED RUNS", 56f, TextAlignmentOptions.BottomLeft, UiKit.Gold).rectTransform, 40f, 70f, 80f, 60f);
            Band(UiKit.FitText(left, "Subtitle", "Everyone plays the same world. Pick a mode, a difficulty and a character.", 24f,
                TextAlignmentOptions.TopLeft, UiKit.Dim).rectTransform, 120f, 36f, 82f, 60f);

            RectTransform chips = Band(UiKit.Rect("Steps", left), 185f, 56f, 80f, 60f);
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                _chips[i] = UiKit.Panel(chips, "Step" + i, () => OnChip(index), out _);
                _chipTexts[i] = UiKit.FitText(_chips[i].transform, "Label", "", 22f);
                _chipTexts[i].rectTransform.Stretch(14f, 10f, 4f, 4f);
                ((RectTransform)_chips[i].transform).Anchor(i / 3f, 0f, (i + 1) / 3f, 1f);
                ((RectTransform)_chips[i].transform).offsetMin = new Vector2(i == 0 ? 0f : 8f, 0f);
                ((RectTransform)_chips[i].transform).offsetMax = new Vector2(i == 2 ? 0f : -8f, 0f);
            }

            _content = UiKit.Rect("Content", left).Stretch(80f, 60f, 275f, 175f);

            RectTransform footer = UiKit.Rect("Footer", left);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.offsetMin = new Vector2(80f, 50f);
            footer.offsetMax = new Vector2(-60f, 150f);

            // Mod check: the frame colour shows the category of the installed mods; click for the list.
            _mods = _root.gameObject.AddComponent<ModPanel>();
            _mods.BuildButton(footer, new Vector2(500f, 90f));

            // Only the error of the last start attempt; start blockers are the Start button's tooltip.
            _notes = UiKit.Text(footer, "Notes", "", 22f, TextAlignmentOptions.MidlineLeft);
            _notes.rectTransform.Stretch(520f, 600f, -10f, -10f);
            _notes.enableAutoSizing = true;
            _notes.fontSizeMax = 22f;
            _notes.fontSizeMin = 13f;
            _notes.overflowMode = TextOverflowModes.Truncate;

            _back = UiKit.TextButton(footer, "Back", Loc("back", "Back"), 32f, Back, out _);
            ((RectTransform)_back.transform).Place(new Vector2(1f, 0.5f), new Vector2(-360f, 0f), new Vector2(220f, 90f));
            _start = UiKit.TextButton(footer, "Start", Loc("startrun", "Start"), 36f, Primary, out _startText);
            ((RectTransform)_start.transform).Place(new Vector2(1f, 0.5f), Vector2.zero, new Vector2(340f, 90f));
            // Shown when the server could not be used: play the period on a local seed, unranked.
            _offline = UiKit.TextButton(footer, "Offline", "Play offline", 24f, () => StartRun(offline: true), out _);
            ((RectTransform)_offline.transform).Place(new Vector2(1f, 0.5f), new Vector2(0f, 72f), new Vector2(340f, 48f));
            UiKit.Tooltip(_offline.gameObject, "Offline run", "Local seed, not ranked. The result stays on this computer.");
            _offline.gameObject.SetActive(false);

            // Right: leaderboard (1/4).
            RectTransform right = UiKit.Rect("Leaderboard", _root).Anchor(0.75f, 0f, 1f, 1f);
            Image rbg = UiKit.Image(right, "Background", UiKit.White, new Color(0.06f, 0.06f, 0.09f, 0.95f));
            rbg.rectTransform.Stretch();
            Image line = UiKit.Image(right, "Edge", UiKit.White, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.35f));
            line.rectTransform.anchorMin = new Vector2(0f, 0f);
            line.rectTransform.anchorMax = new Vector2(0f, 1f);
            line.rectTransform.offsetMin = Vector2.zero;
            line.rectTransform.offsetMax = new Vector2(2f, 0f);
            Band(UiKit.FitText(right, "Header", "LEADERBOARD", 40f, TextAlignmentOptions.BottomLeft, UiKit.Gold).rectTransform, 40f, 80f, 40f, 30f);
            _lbTitle = UiKit.Text(right, "Board", "", 24f, TextAlignmentOptions.TopLeft, UiKit.Dim);
            Band(_lbTitle.rectTransform, 128f, 70f, 40f, 30f);
            RectTransform boardArea = UiKit.Rect("Board", right).Stretch(30f, 24f, 205f, 40f);
            _board = boardArea.gameObject.AddComponent<LeaderboardPanel>();
            _board.Build(boardArea);

            Button info = UiKit.TextButton(left, "Info", "?  How it works", 24f, () => ShowGuide(true), out _);
            ((RectTransform)info.transform).Place(new Vector2(1f, 1f), new Vector2(-60f, -50f), new Vector2(260f, 56f));

            _mods.BuildOverlay(_root);
            BuildGuide();
            _root.gameObject.SetActive(false);
        }

        /// <summary>Horizontal band at a fixed distance from the parent's top edge.</summary>
        private static RectTransform Band(RectTransform rt, float top, float height, float left, float right)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -(top + height));
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        // ---- steps ----

        private void GoTo(Step step)
        {
            _step = step;
            foreach (Transform child in _content) Destroy(child.gameObject);
            _live.Clear();
            _urgent.Clear();
            _selectable.Clear();
            _charGraphics.Clear();
            _selection = null;

            if (RunContext.Pending != null) BuildArmed();
            else if (step == Step.Mode) BuildModeStep();
            else if (step == Step.Difficulty) BuildDifficultyStep();
            else BuildCharacterStep();

            Image frame = UiKit.SelectionFrame(_content);
            _selection = frame.GetComponent<SelectionPulse>();
            UpdateSelection(snap: true);
            RefreshChrome();
        }

        private void BuildArmed()
        {
            RunRecord armed = RunContext.Pending;
            Button card = Card(_content, "Armed", null, out RectTransform body);
            ((RectTransform)card.transform).Anchor(0f, 0.45f, 1f, 1f);
            card.interactable = false;
            Line(body, $"{armed.Mode} {armed.PeriodId} · {Difficulty.DisplayName(armed.Difficulty)}", 48f, UiKit.Gold);
            Line(body, "This seeded run is armed and starts when the world loads.", 30f, Color.white);
            Line(body, "In multiplayer it starts when the host launches the run from the lobby.", 26f, UiKit.Dim);

            Button cancel = UiKit.TextButton(_content, "Cancel", "Cancel seeded run", 30f, () =>
            {
                RunStarter.Cancel();
                GoTo(Step.Mode);
            }, out _);
            ((RectTransform)cancel.transform).Place(new Vector2(0f, 0.45f), new Vector2(0f, -30f), new Vector2(380f, 80f));
            ((RectTransform)cancel.transform).pivot = new Vector2(0f, 1f);
        }

        private void BuildModeStep()
        {
            float top = 0f;
            var (suspendedFile, suspended) = RunStorage.LatestSeededSave();
            _suspendedFile = suspendedFile;
            if (suspended != null)
            {
                Button resume = Card(_content, "Continue", ContinueSuspended, out RectTransform rb);
                RectTransform rrt = Band((RectTransform)resume.transform, 0f, 130f, 0f, 0f);
                rrt.offsetMin = new Vector2(0f, rrt.offsetMin.y);
                Line(rb, $"Continue seeded run: <color=#ffc300>{suspended.Mode} {suspended.PeriodId} · {Difficulty.DisplayName(suspended.Difficulty)}</color>", 32f, Color.white);
                Line(rb, $"Saved {suspended.Suspends} time(s), deepest {suspended.MaxDepthMeters:0} m. It is also in the game's save list (Continue expedition).", 24f, UiKit.Dim);
                top = 150f;
            }

            DateTime now = DateTime.UtcNow;
            ModeCard(RunMode.Daily, "DAILY", "One attempt per difficulty", 0f, 0.49f, top);
            ModeCard(RunMode.Weekly, "WEEKLY", "Unlimited attempts, best result counts", 0.51f, 1f, top);
        }

        private void ModeCard(RunMode mode, string title, string rule, float xMin, float xMax, float top)
        {
            Button card = Card(_content, mode.ToString(), () => Select(() => _mode = mode), out RectTransform body);
            var rt = (RectTransform)card.transform;
            rt.Anchor(xMin, 0f, xMax, 1f);
            rt.offsetMax = new Vector2(0f, -top);
            _selectable["mode:" + mode] = rt;

            SeedPeriod period = SeedSchedule.Current(mode);
            Line(body, title, 72f, UiKit.Gold);
            Line(body, period.Id, 32f, UiKit.Dim);
            Line(body, rule, 30f, Color.white);
            TextMeshProUGUI ends = Live(Line(body, "", 30f, Color.white), () => "Ends in " + FormatLeft(SeedSchedule.Current(mode).TimeLeft(DateTime.UtcNow)));
            _urgent.Add((ends, Color.white, () => SeedSchedule.Current(mode).TimeLeft(DateTime.UtcNow) < EndingSoon(mode)));
            if (mode == RunMode.Daily)
            {
                int used = 0;
                foreach (RunSettingsPreset p in RunSettings.presets)
                    if (RunStorage.HasAttempted(period.Id, p.presetName)) used++;
                Line(body, used == 0 ? "No attempts used today" : $"{used} of {RunSettings.presets.Count} difficulties played today", 26f, UiKit.Dim);
            }
        }

        private void BuildDifficultyStep()
        {
            PreRunScript menu = PreRunScript.instance;
            List<RunSettingsPreset> presets = RunSettings.presets;
            const int columns = 3;
            int rows = Mathf.CeilToInt(presets.Count / (float)columns);
            for (int i = 0; i < presets.Count; i++)
            {
                string preset = presets[i].presetName;
                bool used = IsAttemptUsed(_mode.Value, preset);
                // Every difficulty can be selected to see its leaderboard; Next refuses one already played today.
                Button card = UiKit.Panel(_content, preset, () => Select(() => _difficulty = preset), out _);

                int col = i % columns, row = i / columns;
                var rt = (RectTransform)card.transform;
                rt.Anchor(col / (float)columns, 1f - (row + 1) / (float)rows, (col + 1) / (float)columns, 1f - row / (float)rows);
                rt.offsetMin = new Vector2(col == 0 ? 0f : 10f, row == rows - 1 ? 0f : 10f);
                rt.offsetMax = new Vector2(col == columns - 1 ? 0f : -10f, row == 0 ? 0f : -10f);
                _selectable["difficulty:" + preset] = rt;

                // Icon: copy of the vanilla preset button (its own label removed), name below it.
                RectTransform iconArea = UiKit.Rect("Icon", rt).Anchor(0f, 0.3f, 1f, 1f);
                iconArea.offsetMin = new Vector2(20f, 0f);
                iconArea.offsetMax = new Vector2(-20f, -18f);
                iconArea.gameObject.AddComponent<RectMask2D>(); // nothing of the copy draws outside its area
                Graphic[] icon = PresetIcon(menu, i, iconArea);
                TextMeshProUGUI name = UiKit.FitText(rt, "Name", Difficulty.DisplayName(preset), 40f, TextAlignmentOptions.Center, UiKit.Gold);
                name.rectTransform.Anchor(0f, 0.04f, 1f, 0.3f);
                name.rectTransform.offsetMin = new Vector2(16f, 0f);
                name.rectTransform.offsetMax = new Vector2(-16f, 0f);

                if (used)
                {
                    foreach (Graphic g in icon) g.color = new Color(0.35f, 0.35f, 0.35f, g.color.a);
                    name.color = UiKit.Dim;
                    Stamp(rt, "ATTEMPT USED");
                }

                string desc = Loc("preset" + preset + "dsc", "");
                string status = _mode == RunMode.Weekly ? "Unlimited attempts." : used ? "Today's attempt is used." : "One attempt today.";
                UiKit.Tooltip(card.gameObject, Difficulty.DisplayName(preset), desc + "\n\n" + status);
            }
        }

        /// <summary>The vanilla preset button for preset <paramref name="index"/> without its text, fitted into <paramref name="area"/>.</summary>
        private static Graphic[] PresetIcon(PreRunScript menu, int index, RectTransform area)
        {
            if (menu.presetRects == null || index >= menu.presetRects.Count || menu.presetRects[index] == null) return Array.Empty<Graphic>();
            try
            {
                GameObject copy = UiKit.CloneVisual(menu.presetRects[index].gameObject, area);
                foreach (TMP_Text t in copy.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t == null) continue; // already gone with a destroyed parent
                    if (t.gameObject == copy) DestroyImmediate(t);
                    else DestroyImmediate(t.gameObject);
                }
                foreach (Selectable sel in copy.GetComponentsInChildren<Selectable>(true)) sel.enabled = false;
                Graphic[] graphics = copy.GetComponentsInChildren<Graphic>(true);
                foreach (Graphic g in graphics) g.raycastTarget = false;
                UiKit.FitInto((RectTransform)copy.transform, area.rect.size);
                return graphics;
            }
            catch (Exception ex)
            {
                DebugLog.Verbose("Preset icon copy failed: " + ex.Message);
                return Array.Empty<Graphic>();
            }
        }

        /// <summary>Dark veil with a diagonal label across a card.</summary>
        private static void Stamp(RectTransform card, string text)
        {
            Image veil = UiKit.Image(card, "Veil", UiKit.White, new Color(0f, 0f, 0f, 0.45f));
            veil.rectTransform.Stretch(3f, 3f, 3f, 3f);
            TextMeshProUGUI label = UiKit.Text(card, "Stamp", text, 34f, TextAlignmentOptions.Center, UiKit.Red);
            label.enableWordWrapping = false;
            Vector2 size = card.rect.size;
            label.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Mathf.Sqrt(size.x * size.x + size.y * size.y), 60f));
            label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(size.y, size.x) * Mathf.Rad2Deg);
        }

        private void BuildCharacterStep()
        {
            PreRunScript menu = PreRunScript.instance;
            RectTransform row = UiKit.Rect("Characters", _content).Anchor(0f, 0f, 0.56f, 1f);
            int count = menu.charImages != null ? menu.charImages.Count : 0;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                bool unlocked = CharacterUnlocked(i);
                Button cell = UiKit.Panel(row, "Character" + i, () =>
                {
                    _character = index;
                    UpdateCharacterInfo();
                    UpdateSelection(snap: false);
                    RefreshChrome();
                }, out _);
                cell.interactable = unlocked;
                var rt = (RectTransform)cell.transform;
                rt.Anchor(i / (float)count, 0.12f, (i + 1) / (float)count, 1f);
                rt.offsetMin = new Vector2(i == 0 ? 0f : 10f, 0f);
                rt.offsetMax = new Vector2(i == count - 1 ? 0f : -10f, 0f);
                _selectable["character:" + i] = rt;

                foreach (Graphic g in Portrait(menu, i, rt)) _charGraphics.Add((i, g));
                if (!unlocked) UiKit.Tooltip(cell.gameObject, Loc("characterunlock", "Locked"), Loc("characterunlockdsc", ""));

                TextMeshProUGUI name = UiKit.FitText(row, "Name" + i, ShortName(i), 24f, TextAlignmentOptions.Top, unlocked ? Color.white : UiKit.Dim);
                name.rectTransform.Anchor(i / (float)count, 0f, (i + 1) / (float)count, 0.1f);
            }

            // Info: name and stats fixed, description and quirks scroll with arrows when too long.
            RectTransform info = UiKit.Rect("Info", _content).Anchor(0.59f, 0f, 1f, 1f);
            _charName = UiKit.FitText(info, "Name", "", 32f, TextAlignmentOptions.TopLeft, UiKit.Gold);
            Band(_charName.rectTransform, 0f, 42f, 0f, 0f);
            _charStats = UiKit.FitText(info, "Stats", "", 26f, TextAlignmentOptions.TopLeft);
            Band(_charStats.rectTransform, 48f, 34f, 0f, 0f);

            RectTransform content = UiKit.ScrollArea(info, "About", out _charScroll);
            ((RectTransform)_charScroll.transform).Stretch(0f, 0f, 92f, 0f);
            _charDesc = UiKit.Text(content, "Desc", "", 22f, TextAlignmentOptions.TopLeft, UiKit.Dim);
            _charQuirks = UiKit.Text(content, "Quirks", "", 22f);
            UpdateCharacterInfo();
        }

        /// <summary>Copy of the vanilla character portrait (falls back to its sprite).</summary>
        private static Graphic[] Portrait(PreRunScript menu, int i, RectTransform cell)
        {
            Image source = menu.charImages[i];
            if (source == null) return Array.Empty<Graphic>();
            RectTransform holder = UiKit.Rect("Portrait", cell).Stretch(16f, 16f, 16f, 16f);
            try
            {
                GameObject copy = UiKit.CloneVisual(source.gameObject, holder);
                foreach (Selectable sel in copy.GetComponentsInChildren<Selectable>(true)) sel.enabled = false;
                Graphic[] graphics = copy.GetComponentsInChildren<Graphic>(true);
                foreach (Graphic g in graphics) g.raycastTarget = false;
                UiKit.FitInto((RectTransform)copy.transform, new Vector2(Mathf.Max(cell.rect.width - 32f, 200f), Mathf.Max(cell.rect.height - 32f, 300f)));
                return graphics;
            }
            catch (Exception ex)
            {
                DebugLog.Verbose("Character portrait copy failed, using the sprite: " + ex.Message);
                Image img = UiKit.Image(holder, "Sprite", source.sprite, Color.white);
                img.rectTransform.Stretch();
                img.preserveAspect = true;
                return new Graphic[] { img };
            }
        }

        private void UpdateCharacterInfo()
        {
            if (_charName == null) return;
            _charName.text = Loc($"char{_character}name", "Character " + _character);
            int[] s = Skills.BaseSkills(_character);
            _charStats.text = $"[STR] {s[0]}   [RES] {s[1]}   [INT] {s[2]}";
            _charDesc.text = Loc($"char{_character}desc", "");
            _charQuirks.text = Loc($"char{_character}quirks", "");
            if (_charScroll != null) _charScroll.ResetToTop();
        }

        // ---- actions ----

        private void OnChip(int index)
        {
            if (RunContext.Pending != null) return;
            if (index == 1 && _mode == null) return;
            if (index == 2 && !CanEnterCharacterStep()) return;
            GoTo((Step)index);
        }

        private void Select(Action change)
        {
            change();
            UpdateSelection(snap: false);
            RefreshChrome();
        }

        private bool CanEnterCharacterStep() => _mode != null && _difficulty != null && !IsAttemptUsed(_mode.Value, _difficulty);

        /// <summary>Footer button: Next on the mode and difficulty steps, Start on the character step.</summary>
        private void Primary()
        {
            if (_step == Step.Mode && _mode != null) GoTo(Step.Difficulty);
            else if (_step == Step.Difficulty && CanEnterCharacterStep()) GoTo(Step.Character);
            else if (_step == Step.Character) StartRun(offline: false);
        }

        private void Back()
        {
            if (_step == Step.Mode || RunContext.Pending != null) Close();
            else GoTo(_step - 1);
        }

        private void StartRun(bool offline)
        {
            PreRunScript menu = PreRunScript.instance;
            if (menu == null || _mode == null || _difficulty == null || menu.startedLoading || RunStarter.Connecting) return;

            menu.ApplyPreset(_difficulty);
            // Through the game's method so Casualties Together sees the pick (and can enforce its lobby lock).
            if (PreRunScript.characterSelected != _character) menu.SelectCharacter(_character);
            _awaitingStart = true;
            RunStarter.Start(_mode.Value, offline);
            CheckStartOutcome();
        }

        /// <summary>After a start (possibly asynchronous, through the server): leave the screen to the game.</summary>
        private void CheckStartOutcome()
        {
            if (!_awaitingStart || RunStarter.Connecting) return;
            _awaitingStart = false;
            PreRunScript menu = PreRunScript.instance;
            if (menu == null || menu.startedLoading) return; // the game is fading out into the world
            if (RunContext.Pending != null || (menu.tutorialWarning != null && menu.tutorialWarning.activeSelf))
            {
                Close(instant: true); // multiplayer lobby or the tutorial warning takes over
                return;
            }
            RefreshChrome();
        }

        /// <summary>Save slot of the seeded run offered on the Mode step ("" = the multiplayer save set).</summary>
        private string _suspendedFile;

        private void ContinueSuspended()
        {
            PreRunScript menu = PreRunScript.instance;
            if (menu == null || menu.startedLoading || _suspendedFile == null) return;
            // The character comes from the save itself, as in the game's own save list.
            int character = RunStorage.SaveCharacter(_suspendedFile) ?? PreRunScript.characterSelected;
            menu.LoadRun(_suspendedFile, character);
            if (!menu.startedLoading) Close(instant: true);
        }

        // ---- per-frame ----

        private void Update()
        {
            if (!IsOpen || _busy) return;
            PreRunScript menu = PreRunScript.instance;
            if (menu != null && menu.startedLoading) return;

            // Another mod's modal window (IMGUI) over the screen takes Escape for itself.
            if (ForeignGui.ModalOpen) { /* leave Escape to it */ }
            else if (Input.GetKeyDown(KeyCode.Escape) && GuideShown) CloseGuide();
            else if (Input.GetKeyDown(KeyCode.Escape) && _mods.Shown) _mods.Back();
            else if (Input.GetKeyDown(KeyCode.Escape) && !RunStarter.Connecting) Back();
            CheckStartOutcome();

            if (Time.unscaledTime >= _nextTick)
            {
                _nextTick = Time.unscaledTime + 1f;
                foreach (var (text, value) in _live)
                    if (text != null) text.text = value();
                RefreshChrome();
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (var (text, normal, urgent) in _urgent)
                if (text != null) text.color = urgent() ? Color.Lerp(normal, UiKit.Red, 0.35f + 0.65f * pulse) : normal;

            foreach (var (index, graphic) in _charGraphics)
            {
                if (graphic == null) continue;
                Color target = !CharacterUnlocked(index) ? new Color(0.3f, 0.3f, 0.3f)
                    : index == _character ? Color.white : new Color(0.5f, 0.5f, 0.5f);
                graphic.color = Color.Lerp(graphic.color, target, Time.unscaledDeltaTime * 5f);
            }
        }

        private void UpdateSelection(bool snap)
        {
            if (_selection == null) return;
            string key = _step == Step.Mode && _mode != null ? "mode:" + _mode
                : _step == Step.Difficulty && _difficulty != null ? "difficulty:" + _difficulty
                : _step == Step.Character ? "character:" + _character
                : null;
            _selectable.TryGetValue(key ?? "", out RectTransform target);
            _selection.Target = target;
            _selection.gameObject.SetActive(target != null);
            if (snap && target != null)
            {
                Canvas.ForceUpdateCanvases();
                _selection.Snap();
            }
        }

        /// <summary>Step chips, the leaderboard, the footer notes and the start button.</summary>
        private void RefreshChrome()
        {
            bool armed = RunContext.Pending != null;
            string[] labels =
            {
                "1  MODE" + (_mode != null ? ":  <color=#ffc300>" + _mode + "</color>" : ""),
                "2  DIFFICULTY" + (_difficulty != null ? ":  <color=#ffc300>" + Difficulty.DisplayName(_difficulty) + "</color>" : ""),
                "3  CHARACTER" + (_step == Step.Character ? ":  <color=#ffc300>" + ShortName(_character) + "</color>" : "")
            };
            for (int i = 0; i < 3; i++)
            {
                _chipTexts[i].text = labels[i];
                _chipTexts[i].color = i == (int)_step && !armed ? Color.white : UiKit.Dim;
                _chips[i].interactable = !armed && (i == 0 || (i == 1 && _mode != null) || (i == 2 && CanEnterCharacterStep()));
            }

            bool atStart = _step == Step.Character && !armed && _mode != null && _difficulty != null;
            _start.gameObject.SetActive(!armed);
            string reason = null;
            if (_step == Step.Mode)
            {
                _start.interactable = _mode != null;
                _startText.text = Loc("next", "Next");
            }
            else if (_step == Step.Difficulty)
            {
                bool used = _difficulty != null && IsAttemptUsed(_mode.Value, _difficulty);
                _start.interactable = _difficulty != null && !used;
                _startText.text = Loc("next", "Next");
                if (used) reason = $"Today's {Difficulty.DisplayName(_difficulty)} attempt is used. Its leaderboard stays visible.";
            }
            else if (atStart)
            {
                bool can = RunStarter.CanStart(_mode.Value, _difficulty, out reason) && CharacterUnlocked(_character);
                _start.interactable = can;
                _startText.text = RunStarter.Connecting ? "Connecting..." : Loc("startrun", "Start") + " " + _mode;
                if (RunStarter.Connecting) reason = null;
            }
            _offline.gameObject.SetActive(atStart && RunStarter.OfflineOffered && !RunStarter.Connecting);

            _notes.text = string.IsNullOrEmpty(RunStarter.LastError) ? "" : "<color=#ff6060>" + RunStarter.LastError + "</color>";
            StartTooltip(armed ? null : reason);
            _mods.Refresh();
            RefreshLeaderboard();
        }

        /// <summary>Why Start is blocked (red) and what starting does, shown when hovering the button.</summary>
        private void StartTooltip(string blocker)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(blocker)) sb.AppendLine("<color=#ff6060>" + blocker + "</color>");
            if (_step == Step.Character && MultiplayerProbe.SessionRunning())
                sb.AppendLine("Multiplayer session: results go to the multiplayer leaderboards. Only the host can start.");
            string desc = sb.ToString().TrimEnd();
            if (desc.Length == 0)
            {
                if (_startTip) Destroy(_start.GetComponent<UITooltip>());
                _startTip = false;
                return;
            }
            UiKit.Tooltip(_start.gameObject, string.IsNullOrEmpty(blocker) ? _startText.text : "Can't start", desc);
            _startTip = true;
        }

        private void RefreshLeaderboard()
        {
            RunMode mode = _mode ?? RunMode.Daily;
            string difficulty = _difficulty ?? "normal";
            SeedPeriod period = SeedSchedule.Current(mode);
            string key = period.Id + "/" + difficulty;
            if (key == _leaderboardKey) return;
            _leaderboardKey = key;
            _lbTitle.text = $"{mode} {period.Id}\n{Difficulty.DisplayName(difficulty)}";
            _board.Show(mode, period.Id, difficulty);
        }

        // ---- helpers ----

        private Button Card(Transform parent, string name, Action onClick, out RectTransform body)
        {
            Button b = UiKit.Panel(parent, name, onClick, out _);
            body = UiKit.Rect("Body", b.transform).Stretch(26f, 26f, 22f, 22f);
            var layout = body.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.spacing = 8f;
            return b;
        }

        private static TextMeshProUGUI Line(Transform parent, string text, float size, Color color) =>
            UiKit.Text(parent, "Line", text, size, TextAlignmentOptions.TopLeft, color);

        private TextMeshProUGUI Live(TextMeshProUGUI text, Func<string> value)
        {
            text.text = value();
            _live.Add((text, value));
            return text;
        }

        private static bool IsAttemptUsed(RunMode mode, string difficulty) =>
            mode == RunMode.Daily && !Plugin.IgnoreAttemptLimit.Value && RunStorage.HasAttempted(SeedSchedule.Current(RunMode.Daily).Id, difficulty);

        private static bool CharacterUnlocked(int i) => i == 0 || PlayerPrefs.GetInt("wonchar" + (i - 1)) > 0;

        /// <summary>Character nickname: the quoted part of "[SAW-01] \"Experiment\"".</summary>
        private static string ShortName(int i)
        {
            string full = Loc($"char{i}name", "Character " + i);
            int a = full.IndexOf('"'), b = full.LastIndexOf('"');
            return a >= 0 && b > a ? full.Substring(a + 1, b - a - 1) : full;
        }

        private static string OutcomeName(RunOutcome o)
        {
            switch (o)
            {
                case RunOutcome.Death: return "Died";
                case RunOutcome.EndingResolved: return "<color=#ffc300>Resolved</color>";
                case RunOutcome.EndingEscape: return "<color=#ffc300>Escaped</color>";
                case RunOutcome.EndingMerc: return "<color=#ffc300>Merc ending</color>";
                case RunOutcome.Abandoned: return "Abandoned";
                default: return "In progress";
            }
        }

        /// <summary>Time left under which the period's timer pulses red: 4 hours of a Daily, a day of a Weekly.</summary>
        private static TimeSpan EndingSoon(RunMode mode) => mode == RunMode.Daily ? TimeSpan.FromHours(4) : TimeSpan.FromDays(1);

        private static string FormatLeft(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours:00}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Hours:00}:{t.Minutes:00}:{t.Seconds:00}";
        }

        private static string Loc(string key, string fallback)
        {
            try
            {
                string s = Locale.GetOther(key);
                return string.IsNullOrEmpty(s) || s == key ? fallback : s;
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }
}
