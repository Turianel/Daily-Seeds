using System;
using System.IO;
using DailySeeds.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DailySeeds.UI
{
    /// <summary>
    /// Builders for the programmatic uGUI of the menu. Fonts and the selection frame are taken from the
    /// game's own main menu so the screens look like part of it.
    /// </summary>
    internal static class UiKit
    {
        public static readonly Color Gold = new Color(1f, 0.765f, 0f);
        public static readonly Color Dim = new Color(1f, 1f, 1f, 0.55f);
        public static readonly Color Red = new Color(1f, 0.38f, 0.38f);
        public static readonly Color Blue = new Color(0.5f, 0.75f, 1f);

        public static TMP_FontAsset Font { get; private set; }
        public static Sprite White { get; private set; }
        public static Sprite Frame { get; private set; }
        public static Sprite Glow { get; private set; }

        /// <summary>Sprite and image type of the game's preset selection frame (null when unavailable).</summary>
        public static Sprite SelectSprite { get; private set; }
        public static UnityEngine.UI.Image.Type SelectType { get; private set; } = UnityEngine.UI.Image.Type.Sliced;

        public static string AssetsDir => Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? "", "assets");

        public static void Init(PreRunScript menu)
        {
            Font = menu.charSelectName != null ? menu.charSelectName.font : null;
            if (Font == null && menu.versionText != null) Font = menu.versionText.font;
            if (Font == null) Font = TMP_Settings.defaultFontAsset;

            if (menu.presetSelectImage != null && menu.presetSelectImage.sprite != null)
            {
                SelectSprite = menu.presetSelectImage.sprite;
                SelectType = menu.presetSelectImage.type;
            }

            if (White == null) White = MakeWhite();
            if (Frame == null) Frame = MakeFrame();
            if (Glow == null) Glow = MakeGlow();
            if (Triangle == null) Triangle = MakeTriangle();
        }

        /// <summary>Upward-pointing triangle (scroll arrows).</summary>
        public static Sprite Triangle { get; private set; }

        /// <summary>
        /// Clipped vertical area whose content scrolls with the mouse wheel or with arrows shown above
        /// and below only when there is more to see. Add children to the returned content rect.
        /// </summary>
        public static RectTransform ScrollArea(Transform parent, string name, out ArrowScroll scroll)
        {
            RectTransform area = Rect(name, parent);
            scroll = area.gameObject.AddComponent<ArrowScroll>();
            scroll.Build();
            return scroll.Content;
        }

        private static Sprite MakeTriangle()
        {
            const int w = 32, h = 18;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float half = (h - y) / (float)h * (w * 0.5f); // apex at the top
                float d = half - Mathf.Abs(x + 0.5f - w * 0.5f);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(d)));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        // ---- elements ----

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Stretch(this RectTransform rt, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static RectTransform Anchor(this RectTransform rt, float xMin, float yMin, float xMax, float yMax)
        {
            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>Fixed-size rect anchored at a point of the parent; pivot equals the anchor.</summary>
        public static RectTransform Place(this RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, bool raycast = false)
        {
            RectTransform rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            if (sprite != null && sprite.border != Vector4.zero) img.type = UnityEngine.UI.Image.Type.Sliced;
            return img;
        }

        public static TextMeshProUGUI Text(Transform parent, string name, string text, float size,
                                           TextAlignmentOptions align = TextAlignmentOptions.TopLeft, Color? color = null)
        {
            RectTransform rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (Font != null) t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color ?? Color.white;
            t.richText = true;
            t.raycastTarget = false;
            t.enableWordWrapping = true;
            // Overflow, not Ellipsis: a layout group can squeeze a text below one line, and TMP then
            // draws nothing at all with Ellipsis.
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        /// <summary>Single-line text that shrinks to fit its rect instead of wrapping.</summary>
        public static TextMeshProUGUI FitText(Transform parent, string name, string text, float maxSize,
                                              TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, Color? color = null)
        {
            TextMeshProUGUI t = Text(parent, name, text, maxSize, align, color);
            t.enableWordWrapping = false;
            t.enableAutoSizing = true;
            t.fontSizeMax = maxSize;
            t.fontSizeMin = Mathf.Max(10f, maxSize * 0.5f);
            return t;
        }

        /// <summary>
        /// Modal window: dims the screen and centres an opaque framed panel of 50% x 70% of the screen.
        /// Returns the padded body to build into; <paramref name="overlay"/> is shown and hidden as a whole.
        /// </summary>
        public static RectTransform Window(Transform parent, string name, out RectTransform overlay)
        {
            overlay = Rect(name, parent).Stretch();
            var dim = overlay.gameObject.AddComponent<Image>();
            dim.sprite = White;
            dim.color = new Color(0f, 0f, 0f, 0.7f);
            dim.raycastTarget = true; // blocks the screen underneath

            RectTransform window = Rect("Window", overlay).Anchor(0.25f, 0.15f, 0.75f, 0.85f);
            var bg = window.gameObject.AddComponent<Image>();
            bg.sprite = White;
            bg.color = new Color(0.05f, 0.05f, 0.075f, 1f);
            bg.raycastTarget = true;
            Border(window, new Color(Gold.r, Gold.g, Gold.b, 0.75f), 2f);
            return Rect("Body", window).Stretch(36f, 36f, 20f, 24f);
        }

        /// <summary>Four solid edges inside <paramref name="parent"/>'s rect (colour them together).</summary>
        public static Image[] Border(Transform parent, Color color, float width)
        {
            var sides = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                sides[i] = Image(parent, "Border" + i, White, color);
                RectTransform rt = sides[i].rectTransform;
                rt.anchorMin = new Vector2(i == 1 ? 1f : 0f, i == 3 ? 1f : 0f);
                rt.anchorMax = new Vector2(i == 0 ? 0f : 1f, i == 2 ? 0f : 1f);
                rt.offsetMin = new Vector2(i == 1 ? -width : 0f, i == 3 ? -width : 0f);
                rt.offsetMax = new Vector2(i == 0 ? width : 0f, i == 2 ? width : 0f);
            }
            return sides;
        }

        /// <summary>A clickable panel: framed background, hover tint through the Button colour block.</summary>
        public static Button Panel(Transform parent, string name, Action onClick, out Image background)
        {
            background = Image(parent, name, Frame, Color.white, raycast: true);
            // Configure while inactive: OnEnable then applies the normal colour instantly. Configuring an
            // active button fades from white, which flashes every rebuilt button.
            background.gameObject.SetActive(false);
            var button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(0.32f, 0.32f, 0.36f, 0.55f);
            colors.highlightedColor = new Color(0.55f, 0.55f, 0.6f, 0.75f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 0.9f);
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color(0.18f, 0.18f, 0.2f, 0.45f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null)
            {
                button.onClick.AddListener(() =>
                {
                    PlayerCamera.PlayUISound("click");
                    onClick();
                });
            }
            background.gameObject.SetActive(true);
            return button;
        }

        public static Button TextButton(Transform parent, string name, string label, float fontSize, Action onClick, out TextMeshProUGUI text)
        {
            Button b = Panel(parent, name, onClick, out _);
            text = Text(b.transform, "Label", label, fontSize, TextAlignmentOptions.Center);
            text.rectTransform.Stretch(12f, 12f, 4f, 4f);
            return b;
        }

        /// <summary>Gold frame around the selected element, animated like the game's preset selection.</summary>
        public static Image SelectionFrame(Transform parent)
        {
            Image img = Image(parent, "Selection", SelectSprite ?? Frame, Gold);
            if (SelectSprite != null) img.type = SelectType;
            else img.fillCenter = false;
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            img.gameObject.AddComponent<SelectionPulse>();
            return img;
        }

        public static void Tooltip(GameObject go, string name, string desc)
        {
            var tip = go.GetComponent<UITooltip>() ?? go.AddComponent<UITooltip>();
            tip.skipLocale = true;
            tip.tipName = name;
            tip.tipDesc = desc;
        }

        /// <summary>
        /// Copy of a game UI element for display only: its buttons lose their persistent listeners and
        /// every game script except tooltips is removed, so the copy cannot call into the vanilla menu.
        /// </summary>
        public static GameObject CloneVisual(GameObject source, Transform parent)
        {
            GameObject copy = Object.Instantiate(source, parent, false);
            copy.SetActive(true);
            foreach (Button b in copy.GetComponentsInChildren<Button>(true)) b.onClick = new Button.ButtonClickedEvent();
            foreach (EventTrigger t in copy.GetComponentsInChildren<EventTrigger>(true)) Object.DestroyImmediate(t);
            foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb is UITooltip) continue;
                if (mb.GetType().Assembly == typeof(PreRunScript).Assembly) Object.DestroyImmediate(mb);
            }
            return copy;
        }

        /// <summary>Scales <paramref name="child"/> to fit inside <paramref name="cell"/>, centred.</summary>
        public static void FitInto(RectTransform child, Vector2 cell)
        {
            child.anchorMin = child.anchorMax = new Vector2(0.5f, 0.5f);
            child.pivot = new Vector2(0.5f, 0.5f);
            child.anchoredPosition = Vector2.zero;
            child.localScale = Vector3.one;
            child.localRotation = Quaternion.identity;

            // Fit what is actually drawn: game prefabs often have a small root rect with images that
            // extend far outside it.
            Rect bounds = VisibleBounds(child);
            Vector2 size = bounds.size;
            if (size.x <= 0f || size.y <= 0f) return;
            float scale = Mathf.Min(cell.x / size.x, cell.y / size.y);
            child.localScale = Vector3.one * scale;
            child.anchoredPosition = -bounds.center * scale;
        }

        /// <summary>Bounds of the enabled graphics under <paramref name="root"/>, in its local space.</summary>
        private static Rect VisibleBounds(RectTransform root)
        {
            var corners = new Vector3[4];
            bool any = false;
            Vector2 min = Vector2.zero, max = Vector2.zero;
            foreach (Graphic g in root.GetComponentsInChildren<Graphic>(false))
            {
                if (!g.enabled || g.color.a <= 0.01f) continue;
                if (g is Image img && img.sprite == null) continue;
                g.rectTransform.GetWorldCorners(corners);
                foreach (Vector3 w in corners)
                {
                    Vector2 p = root.InverseTransformPoint(w);
                    if (!any)
                    {
                        min = max = p;
                        any = true;
                    }
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
            }
            return any ? new Rect(min, max - min) : root.rect;
        }

        /// <summary>
        /// Pixel icon embedded in the DLL (assets/icons/&lt;name&gt;.png, point filtered), or null when it is
        /// not there yet. Cached.
        /// </summary>
        public static Sprite Icon(string name)
        {
            if (Icons.TryGetValue(name, out Sprite cached)) return cached;
            Sprite sprite = null;
            try
            {
                using (Stream s = typeof(UiKit).Assembly.GetManifestResourceStream("DailySeeds.icons." + name + ".png"))
                {
                    if (s != null)
                    {
                        var data = new byte[s.Length];
                        int read = 0;
                        while (read < data.Length)
                        {
                            int n = s.Read(data, read, data.Length - read);
                            if (n <= 0) break;
                            read += n;
                        }
                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                        if (ImageConversion.LoadImage(tex, data))
                            sprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not load icon " + name + ": " + ex.Message);
            }
            Icons[name] = sprite;
            return sprite;
        }

        private static readonly System.Collections.Generic.Dictionary<string, Sprite> Icons = new System.Collections.Generic.Dictionary<string, Sprite>();

        public static Sprite LoadSprite(string fileName)
        {
            string path = Path.Combine(AssetsDir, fileName);
            if (!File.Exists(path)) return null;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path))) return null;
                return Sprite.Create(tex, new UnityEngine.Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not load " + path + ": " + ex.Message);
                return null;
            }
        }

        // ---- procedural sprites ----

        private static Sprite MakeWhite()
        {
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>Filled rounded panel with a brighter 2px rim, 9-sliced.</summary>
        private static Sprite MakeFrame()
        {
            const int n = 32, r = 8;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(Mathf.Max(r - x, x - (n - 1 - r)), 0f);
                float dy = Mathf.Max(Mathf.Max(r - y, y - (n - 1 - r)), 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy); // distance past the inner square
                float edge = r - d;                       // distance to the rounded outline
                byte a;
                if (edge < 0f) a = 0;
                else if (edge < 1f) a = (byte)(255 * edge);
                else if (edge < 3f) a = 255;
                else a = 150;
                px[y * n + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r + 2, r + 2, r + 2, r + 2));
        }

        /// <summary>Soft radial highlight, like the overlays of the game's own menu buttons.</summary>
        private static Sprite MakeGlow()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * a * a));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        }
    }

    /// <summary>Keeps a selection frame around its target, growing and shrinking like the vanilla one.</summary>
    internal sealed class SelectionPulse : MonoBehaviour
    {
        public RectTransform Target;
        private RectTransform _rt;

        private void Awake() => _rt = (RectTransform)transform;

        private void LateUpdate()
        {
            if (Target == null) return;
            float grow = 20f + Mathf.PingPong(Time.unscaledTime * 24f, 24f);
            Vector2 size = Target.rect.size * (Vector2)Target.localScale + new Vector2(grow, grow);
            _rt.position = Vector3.Lerp(_rt.position, Target.TransformPoint(Target.rect.center), Time.unscaledDeltaTime * 20f);
            _rt.sizeDelta = Vector2.Lerp(_rt.sizeDelta, size, Time.unscaledDeltaTime * 20f);
        }

        public void Snap()
        {
            if (Target == null) return;
            _rt.position = Target.TransformPoint(Target.rect.center);
            _rt.sizeDelta = Target.rect.size * (Vector2)Target.localScale + new Vector2(20f, 20f);
        }
    }
}
