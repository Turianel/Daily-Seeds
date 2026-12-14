using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using DailySeeds.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DailySeeds.UI
{
    /// <summary>
    /// The entry point to seeded runs on the main menu: a hotspot parented to one layer of the menu
    /// panorama (MenuParallax), so it moves with that layer like part of the picture. It behaves like the
    /// game's own menu buttons (AdaptiveButton): it lights up as the cursor approaches and shows its
    /// label on hover.
    ///
    /// Art: assets/menu_button.png (optional menu_button_hover.png) next to the plugin dll; without it a
    /// placeholder frame is drawn. Placement is stored in the config (UI.MenuButtonRect) as "layer;x;y;w;h"
    /// in layer-local units. The class can host more panorama buttons (Make); only one is used now.
    /// </summary>
    internal sealed class SeedMenuButton : MonoBehaviour
    {
        // Default rectangle on a 16:9 screen (fractions of the screen, origin bottom-left): the dark rock
        // overhang above the characters.
        private static readonly Vector2 DefaultCenter = new Vector2(0.349f, 0.775f);
        private static readonly Vector2 DefaultSize = new Vector2(0.128f, 0.227f);

        /// <summary>Panorama layer with that rock ('dr menu layers').</summary>
        private const int DefaultLayer = 7;

        /// <summary>Placement tuned in game (layer 7, label clear of the front layer); used while the config is empty.</summary>
        private const string DefaultPlacement = "7;-304.9;319.1;241.5;240.9";

        /// <summary>
        /// While the game's holiday event decorates the menu (its own dates, local clock) a tree stands over the default
        /// spot: the button moves right. Back to the default by itself once the event ends.
        /// </summary>
        private const string HolidayPlacement = "7;440;180;241.5;240.9";

        private static string SeasonalDefault()
        {
            try
            {
                // No seeded run is active in the menu, so this is the game's own answer.
                return SeasonalManager.GetSeasonalEvent() == SeasonalManager.SeasonalEventType.Holidays ? HolidayPlacement : DefaultPlacement;
            }
            catch (Exception)
            {
                return DefaultPlacement;
            }
        }

        public static SeedMenuButton Instance { get; private set; }
        public static SeedMenuButton Info { get; private set; } // not created at the moment
        public static bool Editing => (Instance != null && Instance._editing) || (Info != null && Info._editing);

        private string _artName;
        private string _placeholder;
        private string _defaultPlacement;
        private ConfigEntry<string> _config;
        private Action _click;
        private Func<string> _labelText;

        private RectTransform _rt;
        private Image _art;
        private Image _glow;
        private TextMeshProUGUI _placeholderText;
        private TextMeshProUGUI _label;
        private Sprite _sprite, _hoverSprite;
        private int _layer = -1;
        private bool _placed;
        private float _hover;

        private bool _editing;
        private bool _dragging;
        private Vector2 _grabOffset;
        private string _placementBeforeEdit;
        private bool _keysLive;

        public static void Create(PreRunScript menu)
        {
            Instance = Make(menu, "DailySeedsMenuButton", "menu_button", "DAILY\nSEEDS", SeasonalDefault(), Plugin.MenuButtonPlacement,
                SeedMenuScreen.Open, MainLabel);
        }

        private static SeedMenuButton Make(PreRunScript menu, string name, string art, string placeholder, string defaultPlacement,
                                           ConfigEntry<string> config, Action click, Func<string> label)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = menu.mainCanvas.gameObject.layer;
            go.transform.SetParent(menu.mainCanvas.transform, false);
            var b = go.AddComponent<SeedMenuButton>();
            b._artName = art;
            b._placeholder = placeholder;
            b._defaultPlacement = defaultPlacement;
            b._config = config;
            b._click = click;
            b._labelText = label;
            b.Build();
            return b;
        }

        private void Build()
        {
            _rt = (RectTransform)transform;
            _rt.anchorMin = _rt.anchorMax = _rt.pivot = new Vector2(0.5f, 0.5f);

            _sprite = UiKit.LoadSprite(_artName + ".png");
            _hoverSprite = UiKit.LoadSprite(_artName + "_hover.png");

            _glow = UiKit.Image(_rt, "Glow", UiKit.Glow, new Color(1f, 1f, 1f, 0f));
            _glow.rectTransform.Stretch(-40f, -40f, -40f, -40f);

            _art = UiKit.Image(_rt, "Art", _sprite ?? UiKit.Frame, Color.white);
            _art.rectTransform.Stretch();
            _art.preserveAspect = _sprite != null;
            if (_sprite == null)
            {
                _placeholderText = UiKit.Text(_rt, "Placeholder", _placeholder, 26f, TextAlignmentOptions.Center, UiKit.Dim);
                _placeholderText.rectTransform.Stretch(6f, 6f, 6f, 6f);
                _placeholderText.enableAutoSizing = true;
                _placeholderText.fontSizeMin = 10f;
                _placeholderText.fontSizeMax = 40f;
            }

            _label = UiKit.Text(_rt, "Label", "", 30f, TextAlignmentOptions.Top);
            _label.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            _label.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            _label.rectTransform.pivot = new Vector2(0.5f, 1f);
            _label.rectTransform.anchoredPosition = new Vector2(0f, -8f);
            _label.rectTransform.sizeDelta = new Vector2(520f, 120f);
            _label.enableWordWrapping = false;
            _label.overflowMode = TextOverflowModes.Overflow;
            _label.color = new Color(1f, 1f, 1f, 0f);
        }

        private void LateUpdate()
        {
            if (!_placed)
            {
                if (_rt == null) return;
                string placement = _config.Value;
                _placed = TryPlace(string.IsNullOrWhiteSpace(placement) ? _defaultPlacement : placement);
                if (!_placed) return;
            }

            if (_editing)
            {
                EditUpdate();
                return;
            }

            PreRunScript menu = PreRunScript.instance;
            // ForeignGui: another mod's IMGUI window over the sign (it is polled, not a uGUI button).
            bool blocked = menu == null || menu.startedLoading || SeedMenuScreen.IsOpen || VanillaOverlayActive(menu) || ForeignGui.CoversMouse;
            float distance = blocked ? 99999f : DistanceToCursor();

            float target = distance <= 0f ? 1f : Mathf.Max(1f - distance * 0.005f, 0f);
            _hover = Mathf.Lerp(_hover, target, Time.unscaledDeltaTime * 6f);
            ApplyVisuals(distance <= 0f);

            if (!blocked && distance <= 0f && Input.GetMouseButtonDown(0))
            {
                PlayerCamera.PlayUISound("click");
                _click();
            }
        }

        private void ApplyVisuals(bool hovered)
        {
            if (_sprite != null)
            {
                _art.sprite = hovered && _hoverSprite != null ? _hoverSprite : _sprite;
                float c = Mathf.Lerp(0.82f, 1f, _hover);
                _art.color = new Color(c, c, c, 1f);
                _glow.color = new Color(1f, 1f, 1f, _hover * 0.25f);
            }
            else
            {
                _art.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.12f, 0.45f, _hover));
                _glow.color = new Color(1f, 1f, 1f, _hover * 0.3f);
                _placeholderText.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.35f, 1f, _hover));
            }
            _rt.localScale = Vector3.one * Mathf.Lerp(1f, 1.03f, hovered ? 1f : 0f);

            _label.text = _labelText();
            Color lc = _label.color;
            bool armedLabel = this == Instance && RunContext.Pending != null;
            lc.a = Mathf.MoveTowards(lc.a, hovered || armedLabel ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            _label.color = new Color(1f, 1f, 1f, lc.a);
        }

        private static string MainLabel()
        {
            RunRecord armed = RunContext.Pending;
            if (armed != null)
                return $"<color=#ffc300>{armed.Mode} {armed.PeriodId} · {Difficulty.DisplayName(armed.Difficulty)}</color>\n<size=70%>armed - waiting for the world</size>";
            return "Seeded runs\n<size=70%>Daily · Weekly · Leaderboard</size>";
        }

        /// <summary>Same conditions the game uses to disable its own menu buttons.</summary>
        public static bool VanillaOverlayActive(PreRunScript menu)
        {
            return (menu.runSettingsScreen != null && menu.runSettingsScreen.activeSelf)
                   || (menu.contentWarning != null && menu.contentWarning.activeSelf)
                   || (menu.tutorialWarning != null && menu.tutorialWarning.activeSelf)
                   || (menu.creditsScreen != null && menu.creditsScreen.activeSelf)
                   || ScrollableText.textExists
                   || SettingsMenu.instance != null;
        }

        private float DistanceToCursor()
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rt, Input.mousePosition, null, out Vector2 local)) return 99999f;
            Rect r = _rt.rect;
            if (r.Contains(local)) return 0f;
            var clamped = new Vector2(Mathf.Clamp(local.x, r.xMin, r.xMax), Mathf.Clamp(local.y, r.yMin, r.yMax));
            return Vector2.Distance(local, clamped);
        }

        // ---- placement ----

        private static List<MenuParallax.ParallaxLayerInfo> Layers()
        {
            MenuParallax p = MenuParallax.instance;
            return p != null && p.parallax != null ? p.parallax.layers : null;
        }

        private bool TryPlace(string placement)
        {
            List<MenuParallax.ParallaxLayerInfo> layers = Layers();
            if (layers == null || layers.Count == 0) return false;

            if (TryParse(placement, out int layer, out Vector2 pos, out Vector2 size) && layer >= 0 && layer < layers.Count
                && layers[layer].reference != null)
            {
                Attach(layer, layers[layer].reference);
                _rt.anchoredPosition = pos;
                _rt.sizeDelta = size;
                DebugLog.Verbose($"Menu button on parallax layer {layer} at {Format(layer, pos, size)}");
                return true;
            }

            // Auto: the rock layer (or the nearest layer if the panorama changed), default screen rectangle.
            int best = DefaultLayer < layers.Count && layers[DefaultLayer].reference != null ? DefaultLayer : -1;
            for (int i = 0; best < 0 && i < layers.Count; i++)
            {
                if (layers[i].reference == null) continue;
                if (best < 0 || Mathf.Abs(layers[i].mouseMoveScale) > Mathf.Abs(layers[best].mouseMoveScale)) best = i;
            }
            if (best < 0) return false;

            float boxW = Screen.height * 16f / 9f, boxX = (Screen.width - boxW) * 0.5f;
            var center = new Vector2(boxX + DefaultCenter.x * boxW, DefaultCenter.y * Screen.height);
            var half = new Vector2(DefaultSize.x * boxW, DefaultSize.y * Screen.height) * 0.5f;

            RectTransform layerRect = layers[best].reference;
            Vector2 saved = layerRect.anchoredPosition;
            layerRect.anchoredPosition = layers[best].originalPos; // measure without the parallax offset
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layerRect, center - half, null, out Vector2 a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layerRect, center + half, null, out Vector2 b);
            layerRect.anchoredPosition = saved;

            Attach(best, layerRect);
            _rt.anchoredPosition = (a + b) * 0.5f - layerRect.rect.center;
            _rt.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            DebugLog.Verbose($"Menu button auto-placed on parallax layer {best}: {Current()} (save it with 'dr menu edit')");
            return true;
        }

        private void Attach(int layer, RectTransform parent)
        {
            _layer = layer;
            _rt.SetParent(parent, false);
            _rt.anchorMin = _rt.anchorMax = _rt.pivot = new Vector2(0.5f, 0.5f);
            _rt.SetAsLastSibling();
        }

        private string Current() => Format(_layer, _rt.anchoredPosition, _rt.sizeDelta);

        private static string Format(int layer, Vector2 pos, Vector2 size) =>
            string.Format(CultureInfo.InvariantCulture, "{0};{1:0.#};{2:0.#};{3:0.#};{4:0.#}", layer, pos.x, pos.y, size.x, size.y);

        private static bool TryParse(string s, out int layer, out Vector2 pos, out Vector2 size)
        {
            layer = -1;
            pos = size = Vector2.zero;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string[] p = s.Split(';');
            if (p.Length != 5 || !int.TryParse(p[0], out layer)) return false;
            var f = new float[4];
            for (int i = 0; i < 4; i++)
                if (!float.TryParse(p[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i])) return false;
            pos = new Vector2(f[0], f[1]);
            size = new Vector2(Mathf.Max(f[2], 10f), Mathf.Max(f[3], 10f));
            return true;
        }

        // ---- debug: layers and edit mode ----

        public static void DumpLayers()
        {
            List<MenuParallax.ParallaxLayerInfo> layers = Layers();
            if (layers == null)
            {
                DebugLog.Reply("Main menu panorama not found (open the main menu).");
                return;
            }
            for (int i = 0; i < layers.Count; i++)
            {
                RectTransform r = layers[i].reference;
                if (r == null)
                {
                    DebugLog.Reply($"  [{i}] missing");
                    continue;
                }
                var img = r.GetComponent<Image>();
                DebugLog.Reply($"  [{i}] {r.name} scale={layers[i].mouseMoveScale:0.###} size={r.rect.size.x:0}x{r.rect.size.y:0} " +
                               $"sibling={r.GetSiblingIndex()} children={r.childCount} sprite={(img != null && img.sprite != null ? img.sprite.name : "-")}");
            }
            if (Instance != null && Instance._placed) DebugLog.Reply("Button: " + Instance.Current());
        }

        public static void ToggleEdit(bool info = false)
        {
            SeedMenuButton b = info ? Info : Instance;
            if (b == null || !b._placed)
            {
                DebugLog.Reply("The menu button is not on screen (open the main menu).");
                return;
            }
            SeedMenuButton other = info ? Instance : Info;
            if (other != null && other._editing) other.EndEdit(save: true);
            if (b._editing) b.EndEdit(save: true);
            else b.BeginEdit();
        }

        public static void ResetPlacement()
        {
            foreach (SeedMenuButton b in new[] { Instance, Info })
            {
                if (b == null) continue;
                b._config.Value = "";
                b._editing = false;
                b._placed = b.TryPlace(b._defaultPlacement);
            }
            DebugLog.Reply("Menu button placement reset to the default.");
        }

        private void BeginEdit()
        {
            _editing = true;
            _keysLive = false;
            _placementBeforeEdit = Current();
            DebugLog.Reply("Menu button edit mode. Close the console, then: drag = move, wheel = size, Shift+wheel = width, " +
                           "Ctrl+wheel = height, [ ] = parallax layer, Enter = save, Esc = cancel.");
        }

        private void EndEdit(bool save)
        {
            _editing = false;
            _dragging = false;
            if (save)
            {
                _config.Value = Current();
                DebugLog.Reply("Menu button placement saved: " + Current());
            }
            else
            {
                TryPlace(_placementBeforeEdit);
                DebugLog.Reply("Menu button edit cancelled.");
            }
        }

        private static bool ConsoleOpen => ConsoleScript.instance != null && ConsoleScript.instance.active;

        private void EditUpdate()
        {
            _art.color = new Color(0.3f, 1f, 1f, 0.6f);
            _glow.color = Color.clear;
            _label.text = $"<color=#5ff>EDIT layer {_layer}</color>\n<size=60%>{Current()}</size>";
            _label.color = Color.white;

            // Input only after the console is closed, and not in the frame it closes: the Enter that sent
            // the command and the key that closed the console must not save or cancel.
            if (ConsoleOpen)
            {
                _keysLive = false;
                _dragging = false;
                return;
            }
            if (!_keysLive)
            {
                _keysLive = !Input.anyKey && !Input.anyKeyDown;
                return;
            }

            RectTransform parent = (RectTransform)_rt.parent;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, Input.mousePosition, null, out Vector2 mouse);
            Vector2 mouseAnchored = mouse - parent.rect.center;

            if (Input.GetMouseButtonDown(0) && DistanceToCursor() <= 0f)
            {
                _dragging = true;
                _grabOffset = _rt.anchoredPosition - mouseAnchored;
            }
            if (Input.GetMouseButtonUp(0)) _dragging = false;
            if (_dragging) _rt.anchoredPosition = mouseAnchored + _grabOffset;

            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f)
            {
                float k = 1f + wheel * 0.05f;
                Vector2 s = _rt.sizeDelta;
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) s.x *= k;
                else if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) s.y *= k;
                else s *= k;
                _rt.sizeDelta = new Vector2(Mathf.Max(s.x, 10f), Mathf.Max(s.y, 10f));
            }

            List<MenuParallax.ParallaxLayerInfo> layers = Layers();
            int step = Input.GetKeyDown(KeyCode.RightBracket) ? 1 : Input.GetKeyDown(KeyCode.LeftBracket) ? -1 : 0;
            if (step != 0 && layers != null)
            {
                int next = (_layer + step + layers.Count) % layers.Count;
                if (layers[next].reference != null)
                {
                    Vector3 world = _rt.position;
                    Attach(next, layers[next].reference);
                    _rt.position = world;
                }
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) EndEdit(save: true);
            else if (Input.GetKeyDown(KeyCode.Escape)) EndEdit(save: false);
        }
    }
}
