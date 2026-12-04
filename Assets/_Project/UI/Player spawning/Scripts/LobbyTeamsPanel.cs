using System.Collections.Generic;
using Core.Lobby;
using Core.Players;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    public sealed class LobbyTeamsPanel : MonoBehaviour
    {
        [SerializeField] private GameObject _redPanel;
        [SerializeField] private GameObject _bluePanel;
        [SerializeField] private GameObject _unassignedPanel;
        [SerializeField] private GameObject _allPlayersPanel;
        [SerializeField] private Transform _redPlayers;
        [SerializeField] private Transform _bluePlayers;
        [SerializeField] private Transform _unassignedPlayers;
        [SerializeField] private Transform _allPlayers;
        [SerializeField] private TMP_Text _redTitle;
        [SerializeField] private TMP_Text _blueTitle;
        [SerializeField] private TMP_Text _unassignedTitle;
        [SerializeField] private TMP_Text _allPlayersTitle;
        [SerializeField] private Button _joinRedButton;
        [SerializeField] private Button _joinBlueButton;
        [SerializeField] private Button _autoTeamButton;
        [SerializeField] private LobbyTeamPlayerRow _rowTemplate;

        private LobbySession _session;
        private bool _bound;
        private readonly Dictionary<ulong, LobbyTeamPlayerRow> _rows = new();
        private readonly List<ulong> _removed = new();

        [Inject]
        private void Construct(LobbySession session)
        {
            Unbind();
            _session = session;
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() => Bind();
        private void OnDisable() => Unbind();

        private void Bind()
        {
            if (_bound || _session == null) return;
            _bound = true;
            _rowTemplate.gameObject.SetActive(false);
            _session.Changed += Refresh;
            Player.Join += OnPlayerChanged;
            Player.Left += OnPlayerChanged;
            _joinRedButton.onClick.AddListener(JoinRed);
            _joinBlueButton.onClick.AddListener(JoinBlue);
            _autoTeamButton.onClick.AddListener(ChooseAuto);
            Refresh();
        }

        private void Unbind()
        {
            if (!_bound) return;
            _bound = false;
            _session.Changed -= Refresh;
            Player.Join -= OnPlayerChanged;
            Player.Left -= OnPlayerChanged;
            _joinRedButton.onClick.RemoveListener(JoinRed);
            _joinBlueButton.onClick.RemoveListener(JoinBlue);
            _autoTeamButton.onClick.RemoveListener(ChooseAuto);
            foreach (var row in _rows.Values)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            _rows.Clear();
        }

        private void JoinRed() => _session.TryChooseTeam(LobbyTeam.Red);
        private void JoinBlue() => _session.TryChooseTeam(LobbyTeam.Blue);
        private void ChooseAuto() => _session.TryChooseTeam(LobbyTeam.None);
        private void OnPlayerChanged(Player player) => Refresh();

        private void Refresh()
        {
            bool teams = _session.UsesTeams;
            _redPanel.SetActive(teams);
            _bluePanel.SetActive(teams);
            _unassignedPanel.SetActive(teams);
            _allPlayersPanel.SetActive(!teams);
            var snapshot = _session.Snapshot;
            _removed.Clear();
            foreach (ulong clientId in _rows.Keys)
                if (!_session.IsSpawned || !snapshot.TryGetTeam(clientId, out _)) _removed.Add(clientId);
            foreach (ulong clientId in _removed)
            {
                var row = _rows[clientId];
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
                _rows.Remove(clientId);
            }
            if (_session.IsSpawned)
            {
                for (int i = 0; i < snapshot.PlayerCount; ++i)
                {
                    var player = snapshot.GetPlayer(i);
                    Transform parent = !teams ? _allPlayers : player.Team == LobbyTeam.Red ? _redPlayers :
                        player.Team == LobbyTeam.Blue ? _bluePlayers : _unassignedPlayers;
                    if (!_rows.TryGetValue(player.ClientId, out var row))
                    {
                        row = Instantiate(_rowTemplate, parent);
                        row.Initialize(_session, player.ClientId);
                        _rows.Add(player.ClientId, row);
                        row.gameObject.SetActive(true);
                    }
                    else if (row.transform.parent != parent) row.transform.SetParent(parent, false);
                    row.Refresh(player.Team);
                }
            }
            _redTitle.text = $"Red team ({snapshot.Count(LobbyTeam.Red)})";
            _blueTitle.text = $"Blue team ({snapshot.Count(LobbyTeam.Blue)})";
            _unassignedTitle.text = $"No team ({snapshot.Count(LobbyTeam.None)})";
            _allPlayersTitle.text = $"Players ({snapshot.PlayerCount})";
            LobbyTeam localTeam = LobbyTeam.None;
            if (_session.IsSpawned) snapshot.TryGetTeam(_session.NetworkManager.LocalClientId, out localTeam);
            _joinRedButton.interactable = _session.CanChooseTeam && localTeam != LobbyTeam.Red;
            _joinBlueButton.interactable = _session.CanChooseTeam && localTeam != LobbyTeam.Blue;
            _autoTeamButton.interactable = _session.CanChooseTeam && localTeam != LobbyTeam.None;
        }
    }
}
