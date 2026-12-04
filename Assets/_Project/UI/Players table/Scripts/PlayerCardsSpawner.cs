using Core.Lobby;
using Core.Players;
using Core.PlayersScore;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

namespace UI.PlayersTable
{
    public class PlayerCardsSpawner : MonoBehaviour
    {
        [SerializeField] private PlayerScoreContainer _playerCard_PREFAB;
        [SerializeField] private Transform _cardsParent;
        private PlayersScoreTable _scoreTable;
        private LobbySession _session;
        private bool _bound;

        private readonly Dictionary<ulong, PlayerScoreContainer> _cardsForPlayers = new();
        private readonly List<KeyValuePair<ulong, PlayerScoreContainer>> _orderedCards = new();

        [Inject]
        private void Construct(PlayersScoreTable scoreTable, LobbySession session)
        {
            Unbind();
            _scoreTable = scoreTable;
            _session = session;
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() => Bind();
        private void OnDisable() => Unbind();

        private void Bind()
        {
            if (_bound || _scoreTable == null || _session == null) return;
            _bound = true;
            Player.Join += OnPlayerJoin;
            Player.Left += OnPlayerLeft;
            _session.Changed += RefreshTeams;
            _scoreTable.Changed += RefreshTeams;
            foreach (Player player in Player.List)
            {
                OnPlayerJoin(player);
            }
            RefreshTeams();
        }

        private void Unbind()
        {
            if (!_bound) return;
            _bound = false;
            Player.Join -= OnPlayerJoin;
            Player.Left -= OnPlayerLeft;
            if (_session != null) _session.Changed -= RefreshTeams;
            if (_scoreTable != null) _scoreTable.Changed -= RefreshTeams;
            foreach (PlayerScoreContainer card in _cardsForPlayers.Values)
            {
                card.gameObject.SetActive(false);
                Destroy(card.gameObject);
            }

            _cardsForPlayers.Clear();
            _orderedCards.Clear();
        }

        private void OnPlayerJoin(Player player)
        {
            if (player.NetworkManager != _scoreTable.NetworkManager) return;
            ulong playerId = player.OwnerClientId;
            if (_cardsForPlayers.ContainsKey(playerId))
            {
                return;
            }

            PlayerScoreContainer card = Instantiate(_playerCard_PREFAB, _cardsParent);
            card.Init(player, _scoreTable);
            _cardsForPlayers.Add(playerId, card);
            RefreshTeams();
        }

        private void OnPlayerLeft(Player player)
        {
            if (player.NetworkManager != _scoreTable.NetworkManager) return;
            if (_cardsForPlayers.Remove(player.OwnerClientId, out PlayerScoreContainer card))
            {
                card.gameObject.SetActive(false);
                Destroy(card.gameObject);
                RefreshTeams();
            }
        }

        private LobbyTeam TeamFor(ulong playerId) => _session.IsSpawned && _session.UsesTeams &&
            _session.Snapshot.TryGetTeam(playerId, out var team) ? team : LobbyTeam.None;

        private static int TeamOrder(LobbyTeam team) => team == LobbyTeam.Red ? 0 : team == LobbyTeam.Blue ? 1 : 2;

        private void RefreshTeams()
        {
            _orderedCards.Clear();
            foreach (var card in _cardsForPlayers)
            {
                card.Value.SetTeam(TeamFor(card.Key));
                _orderedCards.Add(card);
            }
            _orderedCards.Sort((left, right) =>
            {
                int order = TeamOrder(TeamFor(left.Key)).CompareTo(TeamOrder(TeamFor(right.Key)));
                if (order != 0) return order;
                _scoreTable.TryGetScore(left.Key, out PlayerScore leftScore);
                _scoreTable.TryGetScore(right.Key, out PlayerScore rightScore);
                order = rightScore.Kills.CompareTo(leftScore.Kills);
                if (order != 0) return order;
                order = leftScore.Deaths.CompareTo(rightScore.Deaths);
                return order != 0 ? order : left.Key.CompareTo(right.Key);
            });
            // Preserve any fixed table heading above the dynamically created rows.
            int firstRow = _cardsParent.childCount - _orderedCards.Count;
            for (int i = 0; i < _orderedCards.Count; ++i)
                _orderedCards[i].Value.transform.SetSiblingIndex(firstRow + i);
        }
    }
}
