using UnityEngine;
using UnityEngine.UI;

namespace DailySeeds.UI
{
    /// <summary>
    /// Vertical scrolling without a scrollbar: the content is clipped, the mouse wheel scrolls it while
    /// the cursor is over it, and an arrow above / below appears only when there is more in that direction.
    /// </summary>
    internal sealed class ArrowScroll : MonoBehaviour
    {
        private const float ArrowSpace = 34f;
        private const float WheelStep = 60f;

        public RectTransform Content { get; private set; }
        private RectTransform _viewport;
        private Button _up, _down;
        private float _offset;

        public void Build()
        {
            var rt = (RectTransform)transform;
            _viewport = UiKit.Rect("Viewport", rt).Stretch(0f, 0f, ArrowSpace, ArrowSpace);
            _viewport.gameObject.AddComponent<RectMask2D>();
            // Raycast target so the wheel and tooltips work over the whole area.
            Image hit = _viewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear;

            Content = UiKit.Rect("Content", _viewport);
            Content.anchorMin = new Vector2(0f, 1f);
            Content.anchorMax = new Vector2(1f, 1f);
            Content.pivot = new Vector2(0.5f, 1f);
            Content.offsetMin = Content.offsetMax = Vector2.zero;
            var layout = Content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.spacing = 14f;
            Content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _up = Arrow(rt, "Up", new Vector2(0.5f, 1f), 0f, -1f);
            _down = Arrow(rt, "Down", new Vector2(0.5f, 0f), 180f, 1f);
        }

        private Button Arrow(RectTransform parent, string name, Vector2 anchor, float rotation, float direction)
        {
            Button b = UiKit.Panel(parent, name, () => Scroll(direction * WheelStep * 2f), out Image bg);
            ((RectTransform)b.transform).Place(anchor, Vector2.zero, new Vector2(120f, ArrowSpace - 6f));
            Image tri = UiKit.Image(b.transform, "Arrow", UiKit.Triangle, UiKit.Gold);
            tri.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(28f, 16f));
            tri.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            tri.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rotation);
            return b;
        }

        public void ResetToTop()
        {
            _offset = 0f;
            Apply();
        }

        private float Overflow
        {
            get
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(Content);
                return Mathf.Max(0f, Content.rect.height - _viewport.rect.height);
            }
        }

        private void Scroll(float delta)
        {
            _offset += delta;
            Apply();
        }

        private void Apply()
        {
            float overflow = Overflow;
            _offset = Mathf.Clamp(_offset, 0f, overflow);
            Content.anchoredPosition = new Vector2(0f, _offset);
            _up.gameObject.SetActive(_offset > 0.5f);
            _down.gameObject.SetActive(_offset < overflow - 0.5f);
        }

        private void Update()
        {
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && RectTransformUtility.RectangleContainsScreenPoint(_viewport, Input.mousePosition, null))
                _offset -= wheel * WheelStep;
            Apply();
        }
    }
}
