using Core.HealthSystem;
using Core.Characters;
using Core.Lobby;
using Core.Matches;
using UnityEngine;
using UnityEngine.UI;

namespace View.HealthSystem
{
    public class HealthBar : MonoBehaviour
    {
        [SerializeField] private Image _fillImage;
        [SerializeField] private Health _health;
        [SerializeField] private Color _redTeamColor = new(0.94f, 0.33f, 0.31f);
        [SerializeField] private Color _blueTeamColor = new(0.26f, 0.65f, 0.96f);
        private Color _defaultColor;
        private LobbyTeam _shownTeam;

        private void Awake() => _defaultColor = _fillImage.color;

        private void LateUpdate()
        {
            var team = LobbyTeam.None;
            if (_health != null && _health.IsSpawned && _health.TryGetComponent<TopdownCharacter>(out _))
            {
                var match = MatchSessionLink.For(_health.NetworkManager);
                if (match != null && match.IsSpawned && match.IsTeamMatch)
                    team = match.GetPlayerTeam(_health.OwnerClientId);
            }
            if (team == _shownTeam) return;
            _shownTeam = team;
            _fillImage.color = team == LobbyTeam.Red ? _redTeamColor : team == LobbyTeam.Blue ? _blueTeamColor : _defaultColor;
        }

        private void OnEnable()
        {
            _health.Changed += OnHealthValueChange;
            if (didStart)
            {
                ValidateFill();
            }
        }

        private void Start()
        {
            ValidateFill();
        }

        private void OnDisable()
        {
            _health.Changed -= OnHealthValueChange;
        }

        private void OnHealthValueChange(float previousValue, float newValue) => ValidateFill();
        private void ValidateFill()
        {
            _fillImage.fillAmount = _health.Value / _health.Max;
        }
    }
}
