using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Core.Characters;
using Core.Diagnostics;
using Core.HealthSystem;
using Core.Lobby;
using Core.PlayerSpawning;
using Core.PlayersScore;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Core.Matches
{
    public sealed class MatchController : NetworkBehaviour
    {
        [SerializeField] private LobbySession _lobby;
        [SerializeField] private PlayerCharacterSpawner _spawner;
        [SerializeField] private PlayersScoreTable _scores;
        [SerializeField] private MapDefinition[] _maps;
        [SerializeField] private GameModeDefinition[] _modes;
        [SerializeField, Min(5)] private float _loadTimeoutSeconds = 120;

        private readonly NetworkVariable<MatchRuntimeState> _state = new();
        private readonly Dictionary<ulong, double> _respawnAt = new();
        private readonly HashSet<ulong> _readyClients = new();
        private CancellationTokenSource _session;
        private NetworkSceneManager _scenes;
        private TaskCompletionSource<bool> _sceneOperation;
        private string _expectedScene;
        private bool _operationRunning;
        private bool _localReady;
        private Task _previewTask;
        private string _loadedMap;
        private IMatchMode _mode;
        private GameModeDefinition _modeSettings;
        private double _localRespawnAt;
        private bool _localCanRespawn;

        public MatchRuntimeState State => _state.Value;
        public LobbyPhase Phase => _lobby.State.Phase;
        public bool IsTeamMatch => _lobby.State.GameMode == LobbyGameMode.TeamDeathmatch;
        public bool AllowsCombat => _localReady && (Phase == LobbyPhase.Warmup || Phase == LobbyPhase.InGame);
        public bool CanManualSpawn => IsSpawned && _localReady && CurrentMap != null &&
            (Phase == LobbyPhase.Warmup || (Phase == LobbyPhase.InGame && _localCanRespawn && RespawnSecondsRemaining <= 0));
        public double RespawnSecondsRemaining => IsSpawned ? Math.Max(0, _localRespawnAt - NetworkManager.ServerTime.Time) : 0;
        public bool IsRespawnOffered => IsSpawned && Phase == LobbyPhase.InGame && _localCanRespawn;
        public bool CanSpawnPlayer(ulong clientId) => IsServer && _localReady && CurrentMap != null &&
            (Phase == LobbyPhase.Warmup || (Phase == LobbyPhase.InGame && _respawnAt.TryGetValue(clientId, out double readyAt) && readyAt <= NetworkManager.ServerTime.Time));
        public bool IsTransitioning => Phase == LobbyPhase.Loading || Phase == LobbyPhase.Preparing || Phase == LobbyPhase.Countdown;
        public double SecondsRemaining => IsSpawned ? Math.Max(0, State.Deadline - NetworkManager.ServerTime.Time) : 0;
        public event Action Changed;

        public LobbyTeam GetPlayerTeam(ulong clientId) =>
            _lobby.Snapshot.TryGetTeam(clientId, out var team) ? team : LobbyTeam.None;

        public LobbyTeam GetSpawnTeam(ulong clientId) =>
            IsTeamMatch && Phase != LobbyPhase.Warmup ? GetPlayerTeam(clientId) : LobbyTeam.None;

        public bool ShouldAwardKill(ulong killerId, ulong victimId)
        {
            if (killerId == victimId) return false;
            if (!IsSpawned || Phase != LobbyPhase.InGame || !IsTeamMatch) return true;
            var killer = GetPlayerTeam(killerId);
            var victim = GetPlayerTeam(victimId);
            return killer != LobbyTeam.None && victim != LobbyTeam.None && killer != victim;
        }

        public bool CanDamagePlayer(ulong? attackerId, ulong victimId)
        {
            if (!IsSpawned || Phase != LobbyPhase.InGame || !IsTeamMatch ||
                !attackerId.HasValue || attackerId.Value == victimId) return true;
            var attacker = GetPlayerTeam(attackerId.Value);
            var victim = GetPlayerTeam(victimId);
            if (attacker == LobbyTeam.None || victim == LobbyTeam.None) return false;
            return attacker != victim || (_modeSettings != null && _modeSettings.AllowFriendlyFire);
        }

        public MapContext CurrentMap
        {
            get
            {
                var scene = SceneManager.GetSceneByName(_loadedMap ?? string.Empty);
                if (!scene.IsValid() || !scene.isLoaded) return null;
                foreach (var root in scene.GetRootGameObjects())
                    if (root.TryGetComponent<MapContext>(out var context)) return context;
                return null;
            }
        }

        public async Task EnsurePreviewMapAsync(CancellationToken token)
        {
            if (_previewTask == null || _previewTask.IsCompleted) _previewTask = LoadPreviewAsync();
            while (!_previewTask.IsCompleted) await Awaitable.NextFrameAsync(token);
            await _previewTask;
        }

        private void Start() => AsyncDiagnostics.Observe(EnsurePreviewMapAsync(destroyCancellationToken), "Match.PreviewMap");

        private async Task LoadPreviewAsync()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) return;
            var city = FindMap(LobbyMap.City);
            if (city == null) throw new InvalidOperationException("Warmup map is not configured.");
            SceneManager.SetActiveScene(gameObject.scene);
            foreach (var map in _maps)
            {
                if (map == null || map == city) continue;
                var other = SceneManager.GetSceneByName(map.SceneName);
                if (other.IsValid() && other.isLoaded)
                    await WaitLocalOperation(SceneManager.UnloadSceneAsync(other), destroyCancellationToken);
            }
            if (!SceneManager.GetSceneByName(city.SceneName).isLoaded)
                await WaitLocalOperation(SceneManager.LoadSceneAsync(city.SceneName, LoadSceneMode.Additive), destroyCancellationToken);
            _loadedMap = city.SceneName;
            if (CurrentMap == null || !CurrentMap.IsValid) throw new InvalidOperationException("Warmup map has no valid spawn points.");
            CurrentMap.ApplyEnvironment();
        }

        private static async Task WaitLocalOperation(AsyncOperation operation, CancellationToken token)
        {
            if (operation == null) throw new InvalidOperationException("Scene operation did not start.");
            while (!operation.isDone) await Awaitable.NextFrameAsync(token);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            EndSession();
            _session = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken, Application.exitCancellationToken);
            _scenes = NetworkManager.SceneManager;
            _scenes.PostSynchronizationSceneUnloading = true;
            _scenes.OnSceneEvent += OnSceneEvent;
            _scenes.OnLoadEventCompleted += OnLoadCompleted;
            _scenes.OnUnloadEventCompleted += OnUnloadCompleted;
            _lobby.Changed += NotifyChanged;
            _state.OnValueChanged += OnStateChanged;
            _localReady = IsServer;
            if (IsServer)
            {
                _scenes.SetClientSynchronizationMode(LoadSceneMode.Additive);
                _state.Value = default;
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                foreach (ulong clientId in NetworkManager.ConnectedClientsIds) _readyClients.Add(clientId);
                Health.ServerDeath += OnServerDeath;
            }
            // Scene synchronization can adopt an already loaded preview scene.
            foreach (var map in _maps)
                if (map != null && SceneManager.GetSceneByName(map.SceneName).isLoaded) _loadedMap = map.SceneName;
            NotifyChanged();
        }

        public override void OnNetworkDespawn() { EndSession(); base.OnNetworkDespawn(); NotifyChanged(); }
        public override void OnDestroy() { EndSession(); base.OnDestroy(); }

        private void EndSession()
        {
            if (_scenes != null)
            {
                _scenes.OnSceneEvent -= OnSceneEvent;
                _scenes.OnLoadEventCompleted -= OnLoadCompleted;
                _scenes.OnUnloadEventCompleted -= OnUnloadCompleted;
            }
            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            Health.ServerDeath -= OnServerDeath;
            if (_lobby != null) _lobby.Changed -= NotifyChanged;
            _state.OnValueChanged -= OnStateChanged;
            var session = _session;
            _session = null;
            session?.Cancel(); session?.Dispose();
            _sceneOperation = null;
            _scenes = null;
            _respawnAt.Clear();
            _readyClients.Clear();
            _operationRunning = false;
            _localReady = false;
            _localCanRespawn = false;
            _localRespawnAt = 0;
            _mode = null;
            _modeSettings = null;
        }

        public string GetLaunchBlockReason(LobbyState settings)
        {
            var map = FindMap(settings.Map);
            if (map == null || !Application.CanStreamedLevelBeLoaded(map.SceneName)) return "Map is unavailable";
            if (!map.Supports(settings.GameMode)) return "Mode is unavailable on this map";
            if ((settings.GameMode != LobbyGameMode.Deathmatch && settings.GameMode != LobbyGameMode.TeamDeathmatch) ||
                FindMode(settings.GameMode) == null) return "Mode is not implemented yet";
            return _operationRunning ? "Waiting for map loading" : string.Empty;
        }

        public bool TryStartMatch()
        {
            if (!IsSpawned || !IsHost || _operationRunning || Phase != LobbyPhase.Warmup ||
                !string.IsNullOrEmpty(GetLaunchBlockReason(_lobby.State))) return false;
            _operationRunning = true;
            _lobby.BeginMatch();
            AsyncDiagnostics.Observe(TransitionAsync(false, _session), "Match.Start");
            return true;
        }

        public bool TryReturnToLobby()
        {
            if (!IsSpawned || !IsHost || _operationRunning || Phase != LobbyPhase.Finished) return false;
            _operationRunning = true;
            _lobby.SetPhase(LobbyPhase.Loading);
            AsyncDiagnostics.Observe(TransitionAsync(true, _session), "Match.ReturnToLobby");
            return true;
        }

        private async Task TransitionAsync(bool toLobby, CancellationTokenSource session)
        {
            var token = session.Token;
            try
            {
                _respawnAt.Clear();
                ResetRespawnWindowsRpc();
                _spawner.ClearCharacters();
                var state = State;
                ++state.MatchId; state.Deadline = 0; state.HasWinner = false;
                state.WinnerClientId = 0; state.WinnerTeam = LobbyTeam.None;
                state.RedScore = state.BlueScore = state.KillLimit = 0;
                state.Message = toLobby ? "Возвращение в лобби…" : "Загрузка карты…";
                _state.Value = state;
                await SwitchMapAsync(FindMap(toLobby ? LobbyMap.City : _lobby.State.Map),
                    toLobby ? LobbyGameMode.Deathmatch : _lobby.State.GameMode, token);
                token.ThrowIfCancellationRequested();
                _scores.ResetScores();
                if (toLobby) { _mode = null; _lobby.SetPhase(LobbyPhase.Warmup); return; }
                _lobby.SetPhase(LobbyPhase.Preparing);
                _modeSettings = FindMode(_lobby.State.GameMode);
                _mode = CreateMode(_modeSettings);
                var players = new List<ulong>(_readyClients);
                foreach (ulong clientId in players)
                    if (!await _spawner.SpawnForMatchAsync(clientId, token))
                        if (NetworkManager.ConnectedClients.ContainsKey(clientId)) throw new InvalidOperationException("Player preparation failed.");
                state = State;
                state.KillLimit = Math.Max(1, _modeSettings.KillLimit);
                state.Message = "Матч начинается…";
                state.Deadline = NetworkManager.ServerTime.Time + _modeSettings.CountdownSeconds;
                _state.Value = state;
                _lobby.SetPhase(LobbyPhase.Countdown);
                while (NetworkManager.ServerTime.Time < state.Deadline) await Awaitable.NextFrameAsync(token);
                // Include clients that finished synchronizing during preparation/countdown.
                foreach (ulong clientId in new List<ulong>(_readyClients))
                    if (!_spawner.HasCharacter(clientId) && !await _spawner.SpawnForMatchAsync(clientId, token))
                        if (NetworkManager.ConnectedClients.ContainsKey(clientId)) throw new InvalidOperationException("Late player preparation failed.");
                state = State; state.Message = default;
                state.Deadline = NetworkManager.ServerTime.Time + _modeSettings.DurationSeconds;
                _state.Value = state;
                _lobby.SetPhase(LobbyPhase.InGame);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (ReferenceEquals(_session, session))
                {
                    var state = State; state.Message = "Не удалось подготовить матч. Вернитесь в лобби и повторите запуск.";
                    state.Deadline = 0; _state.Value = state;
                    _lobby.SetPhase(LobbyPhase.Finished);
                }
            }
            finally
            {
                if (ReferenceEquals(_session, session)) { _operationRunning = false; NotifyChanged(); }
            }
        }

        private async Task SwitchMapAsync(MapDefinition map, LobbyGameMode mode, CancellationToken token)
        {
            if (map == null) throw new InvalidOperationException("Map is not configured.");
            SceneManager.SetActiveScene(gameObject.scene);
            foreach (var entry in _maps)
            {
                if (entry == null) continue;
                var scene = SceneManager.GetSceneByName(entry.SceneName);
                if (!scene.IsValid() || !scene.isLoaded) continue;
                _expectedScene = scene.name;
                _sceneOperation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                RequireStarted(_scenes.UnloadScene(scene));
                await WaitSceneOperation(token);
            }
            _expectedScene = map.SceneName;
            _sceneOperation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            RequireStarted(_scenes.LoadScene(map.SceneName, LoadSceneMode.Additive));
            await WaitSceneOperation(token);
            _loadedMap = map.SceneName;
            if (CurrentMap == null || !CurrentMap.IsValidFor(mode))
                throw new InvalidOperationException($"Map has no enabled spawn points with positive weights for {mode}.");
        }

        private static void RequireStarted(SceneEventProgressStatus result)
        {
            if (result != SceneEventProgressStatus.Started) throw new InvalidOperationException("Scene operation failed: " + result);
        }

        private async Task WaitSceneOperation(CancellationToken token)
        {
            var operation = _sceneOperation.Task;
            double deadline = Time.realtimeSinceStartupAsDouble + _loadTimeoutSeconds;
            while (!operation.IsCompleted)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Map synchronization timed out.");
                await Awaitable.NextFrameAsync(token);
            }
            await operation;
            // Start the next scene event outside NGO's completion callback.
            await Awaitable.NextFrameAsync(token);
            _sceneOperation = null;
        }

        private void OnLoadCompleted(string scene, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
        {
            _localReady = true;
            CurrentMap?.ApplyEnvironment();
            CompleteSceneOperation(scene, timedOut);
            NotifyChanged();
        }
        private void OnUnloadCompleted(string scene, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut) => CompleteSceneOperation(scene, timedOut);
        private void CompleteSceneOperation(string scene, List<ulong> timedOut)
        {
            if (!IsServer || scene != _expectedScene || _sceneOperation == null) return;
            if (timedOut.Count > 0) _sceneOperation.TrySetException(new TimeoutException("Some players could not load the map."));
            else _sceneOperation.TrySetResult(true);
        }
        private void OnSceneEvent(SceneEvent sceneEvent)
        {
            if (sceneEvent.ClientId != NetworkManager.LocalClientId) return;
            if (sceneEvent.SceneEventType == SceneEventType.Load || sceneEvent.SceneEventType == SceneEventType.Unload) _localReady = false;
            if (sceneEvent.SceneEventType == SceneEventType.LoadComplete)
                foreach (var map in _maps) if (map != null && map.SceneName == sceneEvent.SceneName) _loadedMap = map.SceneName;
            if (sceneEvent.SceneEventType == SceneEventType.SynchronizeComplete)
            {
                _localReady = true;
                CurrentMap?.ApplyEnvironment();
            }
            NotifyChanged();
        }

        private void OnClientConnected(ulong clientId)
        {
            _readyClients.Add(clientId);
            if (Phase == LobbyPhase.InGame) AllowRespawn(clientId, 0);
        }
        private void OnClientDisconnected(ulong clientId)
        {
            _readyClients.Remove(clientId);
            _respawnAt.Remove(clientId);
        }
        private void OnServerDeath(Health victim, DamageInfo info)
        {
            if (Phase != LobbyPhase.InGame || victim.NetworkManager != NetworkManager ||
                !victim.TryGetComponent<TopdownCharacter>(out _)) return;
            if (info.CountsTowardsScore && _mode is TeamDeathmatchMode teams && info.SenderClientId is ulong killerId &&
                ShouldAwardKill(killerId, victim.OwnerClientId))
            {
                teams.RecordKill(GetPlayerTeam(killerId), GetPlayerTeam(victim.OwnerClientId));
                var state = State;
                state.RedScore = teams.RedScore;
                state.BlueScore = teams.BlueScore;
                _state.Value = state;
            }
            AllowRespawn(victim.OwnerClientId, _modeSettings.RespawnSeconds);
        }

        private void AllowRespawn(ulong clientId, float delay)
        {
            double deadline = NetworkManager.ServerTime.Time + delay;
            _respawnAt[clientId] = deadline;
            SetRespawnWindowRpc(deadline, true, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        internal void OnCharacterSpawned(ulong clientId)
        {
            if (!IsServer) return;
            _respawnAt.Remove(clientId);
            SetRespawnWindowRpc(0, false, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void SetRespawnWindowRpc(double deadline, bool allowed, RpcParams target)
        {
            _localRespawnAt = deadline;
            _localCanRespawn = allowed;
            NotifyChanged();
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void ResetRespawnWindowsRpc()
        {
            _localCanRespawn = false;
            _localRespawnAt = 0;
            NotifyChanged();
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || Phase != LobbyPhase.InGame || _mode == null) return;
            if (_mode.TryGetResult(_scores, SecondsRemaining <= 0, out ulong winner, out bool hasWinner, out LobbyTeam winnerTeam))
            {
                var state = State; state.HasWinner = hasWinner; state.WinnerClientId = winner; state.Deadline = 0;
                state.WinnerTeam = winnerTeam;
                _state.Value = state; _respawnAt.Clear(); ResetRespawnWindowsRpc(); _lobby.SetPhase(LobbyPhase.Finished); return;
            }
        }

        private static IMatchMode CreateMode(GameModeDefinition settings) => settings.Mode switch
        {
            LobbyGameMode.Deathmatch => new DeathmatchMode(Math.Max(1, settings.KillLimit)),
            LobbyGameMode.TeamDeathmatch => new TeamDeathmatchMode(settings.KillLimit),
            _ => throw new InvalidOperationException("Mode is not implemented yet.")
        };

        private MapDefinition FindMap(LobbyMap map) { foreach (var item in _maps) if (item != null && item.Map == map) return item; return null; }
        private GameModeDefinition FindMode(LobbyGameMode mode) { foreach (var item in _modes) if (item != null && item.Mode == mode) return item; return null; }
        private void OnStateChanged(MatchRuntimeState previous, MatchRuntimeState current) => NotifyChanged();
        private void NotifyChanged() => Changed?.Invoke();
    }
}
