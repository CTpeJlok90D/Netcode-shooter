using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Core.Lobby;
using Core.HealthSystem;

namespace UI.PlayerSpawning
{
    public sealed class KillFeedEntry : MonoBehaviour
    {
        private const float VisibleDuration = 4f;
        private const float FadeDuration = 1f;

        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private TMP_Text _killer;
        [SerializeField] private TMP_Text _victim;
        [SerializeField] private TMP_Text _weaponName;
        [SerializeField] private Image _weaponIcon;

        private float _fadeStart;
        private Color _defaultKillerColor;
        private Color _defaultVictimColor;
        private bool _styleCached;

        private void Awake() => CacheStyle();

        private void CacheStyle()
        {
            if (_styleCached) return;
            _styleCached = true;
            _defaultKillerColor = _killer.color;
            _defaultVictimColor = _victim.color;
            _killer.richText = false;
            _victim.richText = false;
        }

        public void Show(string killer, string victim, string weapon, Sprite icon, float width,
            LobbyTeam killerTeam = LobbyTeam.None, LobbyTeam victimTeam = LobbyTeam.None,
            DeathCause cause = DeathCause.Standard)
        {
            // An inactive template can be shown before Unity calls Awake.
            CacheStyle();
            _killer.color = TeamColors.For(killerTeam, _defaultKillerColor);
            _victim.color = TeamColors.For(victimTeam, _defaultVictimColor);
            _killer.text = killer;
            _killer.gameObject.SetActive(!string.IsNullOrEmpty(killer));
            _victim.text = cause == DeathCause.VoluntaryFall ? $"{victim} упал" : victim;
            _weaponName.text = $"[{(string.IsNullOrEmpty(weapon) ? "?" : weapon)}]";
            _weaponName.gameObject.SetActive(icon == null);
            _weaponIcon.gameObject.SetActive(icon != null);

            if (icon != null)
            {
                _weaponIcon.sprite = icon;
                float iconWidth = width > 0f ? width : icon.rect.width;
                _weaponIcon.rectTransform.sizeDelta = new Vector2(iconWidth, iconWidth * icon.rect.height / icon.rect.width);

                // Let the horizontal layout measure the requested icon width,
                // rather than the sprite's native preferred size.
                LayoutElement layout = _weaponIcon.GetComponent<LayoutElement>();
                if (layout == null)
                {
                    layout = _weaponIcon.gameObject.AddComponent<LayoutElement>();
                }
                layout.minWidth = iconWidth;
                layout.preferredWidth = iconWidth;
                layout.flexibleWidth = 0f;
            }

            _canvasGroup.alpha = 1f;
            _fadeStart = Time.unscaledTime + VisibleDuration;
            gameObject.SetActive(true);
            RebuildFeedLayout();
        }

        private void RebuildFeedLayout()
        {
            if (transform.parent is RectTransform layout && layout.gameObject.activeInHierarchy)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(layout);
            }
        }

        private void Update()
        {
            float fadeProgress = (Time.unscaledTime - _fadeStart) / FadeDuration;
            _canvasGroup.alpha = 1f - Mathf.Clamp01(fadeProgress);
            if (fadeProgress >= 1f)
            {
                // Exclude the expired row from the layout before Destroy runs.
                gameObject.SetActive(false);
                RebuildFeedLayout();
                Destroy(gameObject);
            }
        }
    }
}
