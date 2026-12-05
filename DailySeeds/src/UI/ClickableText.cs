using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DailySeeds.UI
{
    /// <summary>A text line that reacts like a link: underlined and brighter on hover, an action on click.</summary>
    internal sealed class ClickableText : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private TextMeshProUGUI _text;
        private Color _normal;
        private Action _onClick;

        public static ClickableText Attach(TextMeshProUGUI text, Action onClick)
        {
            var c = text.gameObject.AddComponent<ClickableText>();
            c._text = text;
            c._normal = text.color;
            c._onClick = onClick;
            text.raycastTarget = true;
            return c;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _text.fontStyle |= FontStyles.Underline;
            _text.color = Color.Lerp(_normal, UiKit.Gold, 0.35f);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _text.fontStyle &= ~FontStyles.Underline;
            _text.color = _normal;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            PlayerCamera.PlayUISound("click");
            _onClick?.Invoke();
        }

        private void OnDisable()
        {
            if (_text == null) return;
            _text.fontStyle &= ~FontStyles.Underline;
            _text.color = _normal;
        }
    }
}
