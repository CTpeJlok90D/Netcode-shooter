using Core.Lobby;
using Core.Players;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI.PlayerSpawning
{
    public sealed class LobbyTeamPlayerRow : MonoBehaviour
    {
        [SerializeField] private TMP_Text _nicknameLabel;
        [SerializeField] private Button _moveRedButton;
        [SerializeField] private Button _moveBlueButton;

        private LobbySession _session;
        private NicknameContainer _nickname;
        private ulong _clientId;
        private LobbyTeam _team;
        private bool _bound;

        public void Initialize(LobbySession session, ulong clientId)
        {
            _session = session;
            _clientId = clientId;
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() { if (_session != null) Bind(); }
        private void OnDisable()
        {
            if (!_bound) return;
            _bound = false;
            _moveRedButton.onClick.RemoveListener(MoveRed);
            _moveBlueButton.onClick.RemoveListener(MoveBlue);
            if (_nickname != null) _nickname.Changed -= UpdateNickname;
            _nickname = null;
        }

        private void Bind()
        {
            if (_bound) return;
            _bound = true;
            _moveRedButton.onClick.AddListener(MoveRed);
            _moveBlueButton.onClick.AddListener(MoveBlue);
            Refresh(_team);
        }

        public void Refresh(LobbyTeam team)
        {
            _team = team;
            NicknameContainer nickname = null;
            foreach (var player in Player.List)
            {
                if (player.OwnerClientId == _clientId && player.NetworkManager == _session.NetworkManager)
                {
                    nickname = player.GetComponent<NicknameContainer>();
                    break;
                }
            }
            if (_nickname != nickname)
            {
                if (_nickname != null) _nickname.Changed -= UpdateNickname;
                _nickname = nickname;
                if (_nickname != null && _bound) _nickname.Changed += UpdateNickname;
            }
            UpdateNickname(_nickname != null ? _nickname.Nickname : null);
            bool canMove = _session.CanEdit && _session.UsesTeams;
            _moveRedButton.gameObject.SetActive(canMove && team != LobbyTeam.Red);
            _moveBlueButton.gameObject.SetActive(canMove && team != LobbyTeam.Blue);
        }

        private void UpdateNickname(string nickname) =>
            _nicknameLabel.text = string.IsNullOrWhiteSpace(nickname) ? $"Player {_clientId}" : nickname;

        private void MoveRed() => _session.TryMovePlayer(_clientId, LobbyTeam.Red);
        private void MoveBlue() => _session.TryMovePlayer(_clientId, LobbyTeam.Blue);
    }
}
