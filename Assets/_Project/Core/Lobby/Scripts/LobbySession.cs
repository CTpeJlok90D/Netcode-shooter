using System;
using Unity.Netcode;
using UnityEngine;
using Core.Matches;

namespace Core.Lobby
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed class LobbySession : NetworkBehaviour
    {
        [SerializeField] private LobbyGameMode _defaultGameMode = LobbyGameMode.Deathmatch;
        [SerializeField] private LobbyMap _defaultMap = LobbyMap.City;
        [SerializeField] private MatchController _match;

        private readonly NetworkVariable<LobbySnapshot> _snapshot = new(new LobbySnapshot(),
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private NetworkManager _subscribedManager;
        private bool _launchNotified;

        public LobbySnapshot Snapshot => _snapshot.Value;
        public LobbyState State => Snapshot.Settings;
        public bool UsesTeams => State.GameMode != LobbyGameMode.Deathmatch;
        public bool IsLocalHost => IsSpawned && IsHost;
        public bool CanEdit => IsLocalHost && State.Phase == LobbyPhase.Warmup;
        public string LaunchBlockReason => _match != null ? _match.GetLaunchBlockReason(State) : "Match controller is missing";
        public bool CanLaunch => CanEdit && string.IsNullOrEmpty(LaunchBlockReason);
        public bool CanChooseTeam => IsSpawned && IsClient && UsesTeams && State.Phase == LobbyPhase.Warmup &&
            Snapshot.TryGetTeam(NetworkManager.LocalClientId, out _);
        public event Action Changed;
        public event Action<LobbyState> GameLaunched;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _launchNotified = false;
            UnsubscribeConnections();
            if (IsServer)
            {
                // Every connection starts a fresh lobby, including when Domain Reload is disabled.
                var snapshot = new LobbySnapshot().WithSettings(new LobbyState
                    { GameMode = _defaultGameMode, Map = _defaultMap, Phase = LobbyPhase.Warmup });
                foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
                    snapshot = snapshot.WithPlayer(clientId, LobbyTeam.None);
                _snapshot.Value = snapshot;
                _subscribedManager = NetworkManager;
                _subscribedManager.OnClientConnectedCallback += OnClientConnected;
                _subscribedManager.OnClientDisconnectCallback += OnClientDisconnected;
            }
            _snapshot.OnValueChanged += OnSnapshotChanged;
            Changed?.Invoke();
            NotifyLaunchIfReady();
        }

        public override void OnNetworkDespawn()
        {
            _snapshot.OnValueChanged -= OnSnapshotChanged;
            UnsubscribeConnections();
            base.OnNetworkDespawn();
            Changed?.Invoke();
        }

        public override void OnDestroy()
        {
            _snapshot.OnValueChanged -= OnSnapshotChanged;
            UnsubscribeConnections();
            base.OnDestroy();
        }

        public bool TrySetGameMode(LobbyGameMode gameMode)
        {
            if (!CanEdit || !Enum.IsDefined(typeof(LobbyGameMode), gameMode)) return false;
            var state = State;
            state.GameMode = gameMode;
            var snapshot = Snapshot.WithSettings(state);
            _snapshot.Value = gameMode == LobbyGameMode.Deathmatch ? snapshot.WithoutTeams() : snapshot;
            return true;
        }

        public bool TrySetMap(LobbyMap map)
        {
            if (!CanEdit || !Enum.IsDefined(typeof(LobbyMap), map)) return false;
            var state = State;
            state.Map = map;
            _snapshot.Value = Snapshot.WithSettings(state);
            return true;
        }

        public bool TryLaunchGame()
        {
            return CanLaunch && _match.TryStartMatch();
        }

        internal void BeginMatch() => _snapshot.Value = Snapshot.Launch();
        internal void SetPhase(LobbyPhase phase)
        {
            if (!IsServer || !IsSpawned) return;
            var state = State;
            state.Phase = phase;
            _snapshot.Value = Snapshot.WithSettings(state);
            if (phase == LobbyPhase.Warmup) _launchNotified = false;
        }

        public bool TryChooseTeam(LobbyTeam team)
        {
            if (!CanChooseTeam || !Enum.IsDefined(typeof(LobbyTeam), team)) return false;
            ChooseTeamRpc(team);
            return true;
        }

        public bool TryMovePlayer(ulong clientId, LobbyTeam team)
        {
            if (!CanEdit || !UsesTeams || !Enum.IsDefined(typeof(LobbyTeam), team) ||
                !Snapshot.TryGetTeam(clientId, out _) || !NetworkManager.ConnectedClients.ContainsKey(clientId)) return false;
            _snapshot.Value = Snapshot.WithPlayer(clientId, team);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void ChooseTeamRpc(LobbyTeam team, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!IsServer || !IsSpawned || State.Phase != LobbyPhase.Warmup || !UsesTeams ||
                !Enum.IsDefined(typeof(LobbyTeam), team) || !NetworkManager.ConnectedClients.ContainsKey(senderId) ||
                !Snapshot.TryGetTeam(senderId, out _)) return;
            // A client supplies only the team. Its player id always comes from NGO.
            _snapshot.Value = Snapshot.WithPlayer(senderId, team);
        }

        private void OnClientConnected(ulong clientId)
        {
            if (Snapshot.TryGetTeam(clientId, out _)) return;
            var team = State.Phase != LobbyPhase.Warmup && UsesTeams ? Snapshot.SmallerTeam() : LobbyTeam.None;
            _snapshot.Value = Snapshot.WithPlayer(clientId, team);
        }

        private void OnClientDisconnected(ulong clientId) => _snapshot.Value = Snapshot.WithoutPlayer(clientId);

        private void UnsubscribeConnections()
        {
            if (_subscribedManager == null) return;
            _subscribedManager.OnClientConnectedCallback -= OnClientConnected;
            _subscribedManager.OnClientDisconnectCallback -= OnClientDisconnected;
            _subscribedManager = null;
        }

        private void OnSnapshotChanged(LobbySnapshot previous, LobbySnapshot current)
        {
            if (current.Settings.Phase != LobbyPhase.InGame) _launchNotified = false;
            Changed?.Invoke();
            NotifyLaunchIfReady();
        }

        private void NotifyLaunchIfReady()
        {
            if (_launchNotified || State.Phase != LobbyPhase.InGame) return;
            // NGO may synchronize scene objects before the server's connected callback adds
            // a joining client. Wait for that client's own team to be present in the snapshot.
            if (IsClient && !Snapshot.TryGetTeam(NetworkManager.LocalClientId, out _)) return;
            _launchNotified = true;
            GameLaunched?.Invoke(State);
        }
    }
}
