using Core.Lobby;
using Core.Matches;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    public sealed class LobbySettingsPanel : MonoBehaviour
    {
        [SerializeField] private Button _spawnTab;
        [SerializeField] private Button _settingsTab;
        [SerializeField] private Button _teamsTab;
        [SerializeField] private GameObject _spawnPanel;
        [SerializeField] private GameObject _settingsPanel;
        [SerializeField] private GameObject _teamsPanel;
        [SerializeField] private Button _launchButton;
        [SerializeField] private TMP_Text _launchLabel;
        [SerializeField] private GameObject _notHostBanner;

        private LobbySession _session;
        private MatchController _match;
        private bool _bound;
        private int _activeTab;
        private bool _respawnOffered;

        [Inject]
        private void Construct(LobbySession session, MatchController match)
        {
            Unbind();
            _session = session;
            _match = match;
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() => Bind();
        private void OnDisable() => Unbind();

        private void Bind()
        {
            if (_bound || _session == null) return;
            _bound = true;
            _spawnTab.onClick.AddListener(ShowSpawn);
            _settingsTab.onClick.AddListener(ShowSettings);
            _teamsTab.onClick.AddListener(ShowTeams);
            _launchButton.onClick.AddListener(Launch);
            _session.Changed += Refresh;
            _match.Changed += OnMatchChanged;
            Refresh();
        }

        private void Unbind()
        {
            if (!_bound) return;
            _bound = false;
            _spawnTab.onClick.RemoveListener(ShowSpawn);
            _settingsTab.onClick.RemoveListener(ShowSettings);
            _teamsTab.onClick.RemoveListener(ShowTeams);
            _launchButton.onClick.RemoveListener(Launch);
            if (_session != null) _session.Changed -= Refresh;
            if (_match != null) _match.Changed -= OnMatchChanged;
        }

        private void ShowSpawn() { _activeTab = 0; Refresh(); }
        private void ShowSettings() { _activeTab = 1; Refresh(); }
        private void ShowTeams() { _activeTab = 2; Refresh(); }
        private void Launch() => _session.TryLaunchGame();

        private void OnMatchChanged()
        {
            bool offered = _match.IsRespawnOffered;
            if (offered && !_respawnOffered) _activeTab = 0;
            _respawnOffered = offered;
            Refresh();
        }

        private void Refresh()
        {
            _spawnPanel.SetActive(_activeTab == 0);
            _settingsPanel.SetActive(_activeTab == 1);
            _teamsPanel.SetActive(_activeTab == 2);
            _spawnTab.interactable = _activeTab != 0;
            _settingsTab.interactable = _activeTab != 1;
            _teamsTab.interactable = _activeTab != 2;
            _launchButton.gameObject.SetActive(_session.IsLocalHost);
            _launchButton.interactable = _session.CanLaunch;
            _notHostBanner.SetActive(_session.IsSpawned && !_session.IsLocalHost);
            _launchLabel.text = _session.State.Phase != LobbyPhase.Warmup ? "Game launched" :
                string.IsNullOrEmpty(_session.LaunchBlockReason) ? "Launch" : _session.LaunchBlockReason;
        }
    }
}
