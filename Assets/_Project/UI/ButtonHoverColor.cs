using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UI
{
    [DisallowMultipleComponent]
    public sealed class ButtonHoverColor : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Graphic _background;
        [SerializeField] private Graphic _label;
        [SerializeField] private Color _hoverBackgroundColor = new(0.14f, 0.14f, 0.14f, 0.95f);
        [SerializeField] private Color _hoverLabelColor = new(0.88f, 0.88f, 0.88f, 1f);

        private Color _normalBackgroundColor;
        private Color _normalLabelColor;
        private bool _hovered;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_hovered)
                return;

            _hovered = true;
            if (_background != null)
            {
                _normalBackgroundColor = _background.color;
                _background.color = _hoverBackgroundColor;
            }

            if (_label != null)
            {
                _normalLabelColor = _label.color;
                _label.color = _hoverLabelColor;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            RestoreColors();
        }

        private void OnDisable()
        {
            RestoreColors();
        }

        private void RestoreColors()
        {
            if (!_hovered)
                return;

            _hovered = false;
            if (_background != null)
                _background.color = _normalBackgroundColor;

            if (_label != null)
                _label.color = _normalLabelColor;
        }
    }
}
