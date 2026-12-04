using Core.Players;
using Core.PlayersScore;
using TMPro;
using UnityEngine;
using Core.Lobby;

namespace UI.PlayersTable
{
    public class PlayerScoreContainer : MonoBehaviour
    {
        [SerializeField] private TMP_Text _nicknameLabel;
        [SerializeField] private TMP_Text _scoreLabel;

        private PlayersScoreTable _scoreTable;
        private ulong _playerId;
        private NicknameContainer _nickname;
        private Color _defaultNicknameColor;
        private bool _bound;
        private bool _styleCached;

        private void Awake() => CacheStyle();

        private void CacheStyle()
        {
            if (_styleCached) return;
            _styleCached = true;
            _defaultNicknameColor = _nicknameLabel.color;
            _nicknameLabel.richText = false;
        }

        public void SetTeam(LobbyTeam team)
        {
            CacheStyle();
            _nicknameLabel.color = TeamColors.For(team, _defaultNicknameColor);
        }

        public void Init(Player player, PlayersScoreTable scoreTable)
        {
            _playerId = player.OwnerClientId;
            _nickname = player.GetComponent<NicknameContainer>();
            _scoreTable = scoreTable;
            if (isActiveAndEnabled)
            {
                Bind();
            }
        }

        private void OnEnable()
        {
            if (_scoreTable != null)
            {
                Bind();
            }
        }

        private void OnDisable()
        {
            if (!_bound) return;
            _bound = false;
            if (_scoreTable != null)
            {
                _scoreTable.Changed -= UpdateScore;
            }

            if (_nickname != null)
            {
                _nickname.Changed -= UpdateNickname;
            }
        }

        private void Bind()
        {
            if (_bound) return;
            _bound = true;
            _scoreTable.Changed += UpdateScore;
            UpdateScore();

            if (_nickname != null)
            {
                _nickname.Changed += UpdateNickname;
            }

            UpdateNickname(_nickname != null ? _nickname.Nickname : null);
        }

        private void UpdateScore()
        {
            _scoreTable.TryGetScore(_playerId, out PlayerScore score);
            _scoreLabel.text = $"{score.Kills} / {score.Deaths}";
        }

        private void UpdateNickname(string nickname)
        {
            _nicknameLabel.text = string.IsNullOrWhiteSpace(nickname) ? $"Player {_playerId}" : nickname;
        }
    }
}