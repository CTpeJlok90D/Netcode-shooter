using System;
using Core.Characters;
using Core.HealthSystem;
using Core.Lobby;
using Core.Matches;
using Core.Players;
using Unity.Netcode;
using UnityEngine;

namespace Core.PlayersScore
{
    [RequireComponent(typeof(NetworkObject))]
    public class PlayersScoreTable : NetworkBehaviour
    {
        public NetworkList<PlayerScore> Scores { get; private set; }
        public event Action Changed;
        public event Action<string, string, string, bool, LobbyTeam, LobbyTeam, DeathCause> PlayerDeathReported;

        private void Awake()
        {
            Scores = new();
            Scores.OnListChanged += OnScoresChanged;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
            {
                if (Scores.Count > 0)
                {
                    Scores.Clear();
                }

                Player.Join += OnPlayerJoin;
                Player.Left += OnPlayerLeft;
                Health.ServerDeath += OnServerDeath;
                foreach (Player player in Player.List)
                {
                    OnPlayerJoin(player);
                }
            }

            Changed?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeServerEvents();
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            UnsubscribeServerEvents();
            if (Scores != null) Scores.OnListChanged -= OnScoresChanged;
            base.OnDestroy();
        }

        private void UnsubscribeServerEvents()
        {
            Player.Join -= OnPlayerJoin;
            Player.Left -= OnPlayerLeft;
            Health.ServerDeath -= OnServerDeath;
        }

        private void OnScoresChanged(NetworkListEvent<PlayerScore> change) => Changed?.Invoke();

        public void ResetScores()
        {
            if (!IsSpawned || !IsServer) return;
            for (int i = 0; i < Scores.Count; ++i)
            {
                var score = Scores[i];
                score.Kills = score.Deaths = score.Damage = 0;
                Scores[i] = score;
            }
        }

        private void OnPlayerJoin(Player player)
        {
            if (player.NetworkManager != NetworkManager || FindScoreIndex(player.OwnerClientId) >= 0)
            {
                return;
            }

            Scores.Add(new PlayerScore
            {
                PlayerID = player.OwnerClientId,
                PlayerObject = player.NetworkObject
            });
        }

        private void OnPlayerLeft(Player player)
        {
            if (player.NetworkManager != NetworkManager)
            {
                return;
            }

            int index = FindScoreIndex(player.OwnerClientId);
            if (index >= 0)
            {
                Scores.RemoveAt(index);
            }
        }

        private void OnServerDeath(Health victim, DamageInfo damage)
        {
            if (victim.NetworkManager != NetworkManager || !victim.TryGetComponent<TopdownCharacter>(out _))
            {
                return;
            }

            ulong victimId = victim.OwnerClientId;
            int victimIndex = FindScoreIndex(victimId);
            if (victimIndex < 0)
            {
                return;
            }

            if (damage.CountsTowardsScore)
            {
                PlayerScore victimScore = Scores[victimIndex];
                victimScore.Deaths++;
                Scores[victimIndex] = victimScore;
            }

            string killerName = null;
            var match = MatchSessionLink.For(NetworkManager);
            LobbyTeam killerTeam = LobbyTeam.None;
            LobbyTeam victimTeam = match != null ? match.GetPlayerTeam(victimId) : LobbyTeam.None;
            bool selfInflicted = !damage.SenderClientId.HasValue || damage.SenderClientId == victimId;
            if (damage.SenderClientId is ulong killerId && killerId != victimId)
            {
                int killerIndex = FindScoreIndex(killerId);
                killerTeam = match != null ? match.GetPlayerTeam(killerId) : LobbyTeam.None;
                if (damage.CountsTowardsScore && killerIndex >= 0 && (match == null || match.ShouldAwardKill(killerId, victimId)))
                {
                    PlayerScore killerScore = Scores[killerIndex];
                    killerScore.Kills++;
                    Scores[killerIndex] = killerScore;
                }

                killerName = GetNickname(killerId);
            }

            ReportPlayerDeathRpc(killerName ?? string.Empty, GetNickname(victimId),
                damage.WeaponName ?? string.Empty, selfInflicted, killerTeam, victimTeam, damage.Cause);
        }

        private string GetNickname(ulong playerId)
        {
            if (TryGetScore(playerId, out PlayerScore score) &&
                score.PlayerObject.TryGet(out NetworkObject playerObject, NetworkManager) &&
                playerObject.TryGetComponent(out NicknameContainer nickname) &&
                !string.IsNullOrWhiteSpace(nickname.Nickname))
            {
                return nickname.Nickname;
            }

            return $"Player {playerId}";
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void ReportPlayerDeathRpc(string killer, string victim, string weapon, bool selfInflicted,
            LobbyTeam killerTeam, LobbyTeam victimTeam, DeathCause cause)
        {
            // Preserve the teams at the time of the death, independently of
            // later roster changes, nicknames, and player disconnections.
            PlayerDeathReported?.Invoke(killer, victim, weapon, selfInflicted, killerTeam, victimTeam, cause);
        }

        public bool TryGetScore(ulong playerId, out PlayerScore score)
        {
            int index = FindScoreIndex(playerId);
            score = index >= 0 ? Scores[index] : default;
            return index >= 0;
        }

        private int FindScoreIndex(ulong playerId)
        {
            for (int i = 0; i < Scores.Count; i++)
            {
                if (Scores[i].PlayerID == playerId)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
