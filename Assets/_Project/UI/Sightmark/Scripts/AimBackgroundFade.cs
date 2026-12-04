using Core.Weapons;
using UnityEngine;

namespace UI.Sightmark
{
    [DefaultExecutionOrder(200)]
    public sealed class AimBackgroundFade : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _background;
        [SerializeField] private RectTransform _cursor;
        [SerializeField] private RectTransform _unmask;
        [SerializeField, Min(0f)] private float _fadeDuration = 0.2f;

        private WeaponLocalReference _weaponReference;
        private Firearm _weapon;
        private Aimable _aimable;

        private void Awake()
        {
            _weaponReference = GetComponentInParent<WeaponLocalReference>(true);
        }

        private void LateUpdate()
        {
            Firearm weapon = _weaponReference != null ? _weaponReference.Value : null;
            if (_weapon != weapon)
            {
                _weapon = weapon;
                _aimable = weapon != null ? weapon.GetComponent<Aimable>() : null;
            }

            bool isAiming = _aimable != null && _aimable.IsAiming;
            _unmask.position = _cursor.position;

            float targetAlpha = isAiming ? 1f : 0f;
            _background.alpha = _fadeDuration > 0f
                ? Mathf.MoveTowards(_background.alpha, targetAlpha, Time.unscaledDeltaTime / _fadeDuration)
                : targetAlpha;

            bool visible = _background.alpha > 0f;
            if (_background.gameObject.activeSelf != visible)
            {
                _background.gameObject.SetActive(visible);
            }
        }

        private void OnDisable()
        {
            _background.alpha = 0f;
            _background.gameObject.SetActive(false);
        }
    }
}
