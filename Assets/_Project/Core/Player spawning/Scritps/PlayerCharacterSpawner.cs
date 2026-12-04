using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Core.Characters;
using Core.HealthSystem;
using Core.Diagnostics;
using Core.Players;
using Core.Matches;
using Core.Lobby;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Core.PlayerSpawning
{
    public class PlayerCharacterSpawner : NetworkBehaviour
    {
        public delegate void PlayerSpawnedListener(SpawnConfiguration spawnConfiguration);

        [SerializeField] private AssetReference _playerCharacter_PREFAB;
        [SerializeField] private LocalDeathPresentation _deathPresentation;
        private int _generation;
        private readonly Dictionary<ulong, SpawnConfiguration> _loadouts = new();

        private readonly Dictionary<ulong, NetworkObject> _playersObjects = new();
        private readonly HashSet<ulong> _pendingPlayers = new();
        private CancellationTokenSource _sessionLifetime;
        private NetworkManager _subscribedManager;
        private bool _gotCallback;
        private bool _spawnPending;
        private Health _localHealth;

        public NetworkObject LocalPlayerCharacter { get; private set; }
        public event PlayerSpawnedListener PlayerSpawned;
        public bool IsPostDeathUiDelayed => _deathPresentation != null && _deathPresentation.IsPostDeathUiDelayed;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            EndSession();
            _sessionLifetime = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken, Application.exitCancellationToken);
            if (IsServer)
            {
                _subscribedManager = NetworkManager;
                _subscribedManager.OnClientDisconnectCallback += OnClientDisconnected;
            }
        }

        public override void OnNetworkDespawn()
        {
            EndSession();
            base.OnNetworkDespawn();
        }

        public override void OnDestroy()
        {
            EndSession();
            base.OnDestroy();
        }

        private void OnClientDisconnected(ulong clientId)
        {
            _playersObjects.Remove(clientId);
            _loadouts.Remove(clientId);
        }

        private void EndSession()
        {
            UnbindLocalHealth();
            if (_deathPresentation != null) _deathPresentation.Cancel();
            if (_subscribedManager != null) _subscribedManager.OnClientDisconnectCallback -= OnClientDisconnected;
            _subscribedManager = null;
            var lifetime = _sessionLifetime;
            _sessionLifetime = null;
            ++_generation;
            _playersObjects.Clear();
            _pendingPlayers.Clear();
            _loadouts.Clear();
            _gotCallback = false;
            _spawnPending = false;
            LocalPlayerCharacter = null;
            if (lifetime == null) return;
            lifetime.Cancel();
            lifetime.Dispose();
        }

        public async Task<NetworkObject> SpawnLocalPlayer(SpawnConfiguration SpawnConfiguration)
        {
            if (!IsSpawned || _sessionLifetime == null || Player.Local == null || _spawnPending || LocalPlayerCharacter != null ||
                IsPostDeathUiDelayed || (MatchSessionLink.For(NetworkManager) is { } match && !match.CanManualSpawn))
                return null;

            var session = _sessionLifetime;
            var token = session.Token;
            _spawnPending = true;
            _gotCallback = false;
            try
            {
                token.ThrowIfCancellationRequested();
                NetworkDiagnostics.Write(this, "spawn_request", $"player={SpawnConfiguration.playerID}");
                SpawnPlayer_RPC(SpawnConfiguration);
                double deadline = Time.realtimeSinceStartupAsDouble + 30;
                while (!_gotCallback && Time.realtimeSinceStartupAsDouble < deadline)
                    await Awaitable.NextFrameAsync(token);

                token.ThrowIfCancellationRequested();
                if (!_gotCallback)
                {
                    NetworkDiagnostics.Write(this, "spawn_timeout", $"player={SpawnConfiguration.playerID}");
                    Debug.LogWarning("Player spawn request timed out.");
                }
                return LocalPlayerCharacter;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                NetworkDiagnostics.Write(this, "spawn_cancelled", $"player={SpawnConfiguration.playerID} sessionChanged={!ReferenceEquals(_sessionLifetime, session)} destroyed={this == null} exiting={Application.exitCancellationToken.IsCancellationRequested}");
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return null;
            }
            finally
            {
                if (ReferenceEquals(_sessionLifetime, session))
                {
                    _spawnPending = false;
                    _gotCallback = false;
                }
            }
        }

        public bool HasCharacter(ulong clientId) => _playersObjects.TryGetValue(clientId, out var character) && character != null && character.IsSpawned;

        public void SubmitLoadout(SpawnConfiguration config)
        {
            if (IsSpawned && IsClient) SubmitLoadoutRpc(config.mainWeapon, config.addictionalWeapon);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitLoadoutRpc(WeaponType main, WeaponType additional, RpcParams rpc = default)
        {
            ulong clientId = rpc.Receive.SenderClientId;
            if (!IsServer || !NetworkManager.ConnectedClients.ContainsKey(clientId) || !ValidLoadout(main, additional)) return;
            _loadouts[clientId] = new SpawnConfiguration { playerID = clientId, mainWeapon = main, addictionalWeapon = additional };
        }

        private static bool ValidLoadout(WeaponType main, WeaponType additional) =>
            (main == WeaponType.AK || main == WeaponType.M16 || main == WeaponType.AWP || main == WeaponType.Shotgun) &&
            (additional == WeaponType.Colt || additional == WeaponType.Revolver);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SpawnPlayer_RPC(SpawnConfiguration config, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            NetworkDiagnostics.Write(this, "spawn_server_request", $"requestedPlayer={config.playerID} sender={clientId}");
            var match = MatchSessionLink.For(NetworkManager);
            if (!IsSpawned || !IsServer || (match != null && !match.CanSpawnPlayer(clientId)) ||
                !NetworkManager.ConnectedClients.ContainsKey(clientId) || !ValidLoadout(config.mainWeapon, config.addictionalWeapon))
            {
                ReportFailure(clientId); return;
            }
            config.playerID = clientId;
            _loadouts[clientId] = config;
            AsyncDiagnostics.Observe(SpawnRequestedAsync(clientId), "PlayerSpawner.WarmupSpawn");
        }

        private async Task SpawnRequestedAsync(ulong clientId)
        {
            try
            {
                if (!await ServerSpawnAsync(clientId, _sessionLifetime.Token)) ReportFailure(clientId);
            }
            catch (OperationCanceledException) { }
        }

        public Task<bool> SpawnForMatchAsync(ulong clientId, CancellationToken token)
        {
            var match = MatchSessionLink.For(NetworkManager);
            if (!IsServer || match == null || !match.IsSpawned || match.Phase == LobbyPhase.Warmup || match.Phase == LobbyPhase.Finished)
                return Task.FromResult(false);
            return ServerSpawnAsync(clientId, token);
        }

        private async Task<bool> ServerSpawnAsync(ulong clientId, CancellationToken token)
        {
            if (!IsSpawned || !IsServer || _sessionLifetime == null || HasCharacter(clientId) || !_pendingPlayers.Add(clientId)) return false;
            int generation = _generation;
            var session = _sessionLifetime;
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, session.Token);
            token = lifetime.Token;
            AsyncOperationHandle<GameObject> handle = default;
            GameObject instance = null;
            bool transferred = false;
            try
            {
                if (!_loadouts.TryGetValue(clientId, out var config))
                    config = new SpawnConfiguration { playerID = clientId, mainWeapon = WeaponType.AK, addictionalWeapon = WeaponType.Colt };
                var match = MatchSessionLink.For(NetworkManager);
                var map = match?.CurrentMap;
                if (map == null || !NetworkManager.ConnectedClients.ContainsKey(clientId)) return false;
                config.spawnPosition = map.GetSpawnPoint(match.GetSpawnTeam(clientId)).position;
                config.playerID = clientId;
                handle = Addressables.LoadAssetAsync<GameObject>(_playerCharacter_PREFAB);
                while (!handle.IsDone) await Awaitable.NextFrameAsync(token);
                token.ThrowIfCancellationRequested();
                if (generation != _generation || !NetworkManager.ConnectedClients.ContainsKey(clientId)) return false;
                if (handle.Status != AsyncOperationStatus.Succeeded) throw handle.OperationException ?? new InvalidOperationException("Character asset failed to load.");
                // Runtime actors belong to the persistent session. The map only provides
                // spawn positions; ClearCharacters owns actor cleanup during a map change.
                instance = SessionObjects.Instantiate(handle.Result, config.spawnPosition, Quaternion.identity, gameObject.scene);
                var character = instance.GetComponent<NetworkObject>();
                var destroyEvent = instance.GetComponent<DestroyEvent>() ?? instance.AddComponent<DestroyEvent>();
                var ownedHandle = handle;
                destroyEvent.Destroyed += _ => { if (ownedHandle.IsValid()) Addressables.Release(ownedHandle); };
                transferred = true;
                character.SpawnWithOwnership(clientId);
                _playersObjects[clientId] = character;
                MatchSessionLink.For(NetworkManager)?.OnCharacterSpawned(clientId);
                config.player = character;
                SpawnPlayerSucscessCallback_RPC(config);
                NetworkDiagnostics.Write(character.GetComponent<TopdownCharacter>(), "spawn_server_success", $"player={clientId} position={NetworkDiagnostics.Vector(config.spawnPosition)}");
                return true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (instance != null)
                {
                    var character = instance.GetComponent<NetworkObject>();
                    if (character != null && character.IsSpawned) character.Despawn(true); else Destroy(instance);
                }
                return false;
            }
            finally
            {
                if (!transferred && handle.IsValid()) Addressables.Release(handle);
                if (generation == _generation) _pendingPlayers.Remove(clientId);
            }
        }

        public void ClearCharacters()
        {
            if (!IsSpawned || !IsServer) return;
            ++_generation;
            _pendingPlayers.Clear();
            // Despawn equipment before its character, including shots that were still being prepared.
            var objects = new List<NetworkObject>(NetworkManager.SpawnManager.SpawnedObjectsList);
            foreach (var item in objects)
                if (item != null && item.IsSpawned && item.TryGetComponent<Core.Items.Useble>(out _)) item.Despawn(true);
            foreach (var item in objects)
                if (item != null && item.IsSpawned && item.TryGetComponent<TopdownCharacter>(out _)) item.Despawn(true);
            _playersObjects.Clear();
            ClearLocalCharacterRpc();
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void ClearLocalCharacterRpc()
        {
            UnbindLocalHealth();
            if (_deathPresentation != null) _deathPresentation.Cancel();
            LocalPlayerCharacter = null;
            _gotCallback = true;
        }

        private void ReportFailure(ulong playerId)
        {
            if (IsSpawned && IsServer && NetworkManager.ConnectedClients.ContainsKey(playerId))
                SpawnPlayerFailedCallback_RPC(RpcTarget.Single(playerId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.Everyone)]
        private void SpawnPlayerSucscessCallback_RPC(SpawnConfiguration config)
        {
            if (_sessionLifetime == null || _sessionLifetime.IsCancellationRequested) return;
            bool isLocal = NetworkManager.LocalClientId == config.playerID;
            if (!config.player.TryGet(out NetworkObject character, NetworkManager))
            {
                NetworkDiagnostics.Write(this, "spawn_reference_missing", $"player={config.playerID} local={isLocal}");
                if (isLocal) _gotCallback = true;
                return;
            }
            if (isLocal)
            {
                UnbindLocalHealth();
                if (_deathPresentation != null) _deathPresentation.Cancel();
                LocalPlayerCharacter = character;
                _localHealth = character.GetComponent<Health>();
                if (_localHealth != null) _localHealth.Death += OnLocalDeath;
                _gotCallback = true;
            }
            NetworkDiagnostics.Write(character.GetComponent<TopdownCharacter>(), "spawn_received", $"player={config.playerID} local={isLocal} position={NetworkDiagnostics.Vector(character.transform.position)}");
            PlayerSpawned?.Invoke(config);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void SpawnPlayerFailedCallback_RPC(RpcParams target)
        {
            _gotCallback = true;
        }

        private void OnLocalDeath()
        {
            if (_localHealth != null && _localHealth.IsOwner && _deathPresentation != null)
                _deathPresentation.BeginDeath();
        }

        private void UnbindLocalHealth()
        {
            if (_localHealth != null) _localHealth.Death -= OnLocalDeath;
            _localHealth = null;
        }
    }
}
