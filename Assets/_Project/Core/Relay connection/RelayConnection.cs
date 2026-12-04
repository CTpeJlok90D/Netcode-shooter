using System;
using Core.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace Core.Conncetion
{
    public enum RelayConnectionState { Idle, Connecting, Connected, Failed }

    public class RelayConnection : IDisposable
    {
        public event Action<string> Started;
        public event Action Joined;
        public event Action Changed;

        public string JoinCode { get; private set; }
        public RelayConnectionState State { get; private set; }
        public string Message { get; private set; } = string.Empty;
        public float Progress { get; private set; }
        public float ProgressLimit { get; private set; }
        public bool CanConnect => !_disposed && !_ownerToken.IsCancellationRequested &&
            _attempt == null && State != RelayConnectionState.Connected;

        private readonly CancellationToken _ownerToken;
        private readonly TimeSpan _timeout;
        private readonly int _maxDatagramBytes;
        private CancellationTokenSource _attempt;
        private NetworkManager _manager;
        private TaskCompletionSource<bool> _connected;
        private Task _initialization;
        private Task _signIn;
        private string _connectionFailure;
        private bool _disposed;
        private readonly Func<CancellationToken, Task> _beforeNetworkStart;

        public RelayConnection(CancellationToken ownerToken, float timeoutSeconds = 30f, int maxDatagramBytes = 1200,
            Func<CancellationToken, Task> beforeNetworkStart = null)
        {
            _ownerToken = ownerToken;
            _timeout = TimeSpan.FromSeconds(Mathf.Max(1f, timeoutSeconds));
            _maxDatagramBytes = maxDatagramBytes;
            _beforeNetworkStart = beforeNetworkStart;
        }

        public Task<bool> CreateRelay(CancellationToken token = default) => ConnectAsync(true, null, token);
        public Task<bool> JoinRelay(string joinCode, CancellationToken token = default) => ConnectAsync(false, joinCode, token);
        public void CancelConnection() => _attempt?.Cancel();

        private async Task<bool> ConnectAsync(bool host, string joinCode, CancellationToken cancellationToken)
        {
            if (!CanConnect || _ownerToken.IsCancellationRequested) return false;
            var manager = NetworkManager.Singleton;
            if (manager != null && manager.IsListening && !manager.ShutdownInProgress) return false;

            using var timeout = new CancellationTokenSource(_timeout);
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(
                _ownerToken, Application.exitCancellationToken, cancellationToken, timeout.Token);
            var token = lifetime.Token;
            _attempt = lifetime;
            bool networkStartAttempted = false;
            bool success = false;
            var finalState = RelayConnectionState.Failed;
            string finalMessage = string.Empty;
            JoinCode = null;

            try
            {
                SetStatus(RelayConnectionState.Connecting, "Подготовка подключения…", 0f, 0.1f);
                token.ThrowIfCancellationRequested();
                if (manager == null) throw new InvalidOperationException("Сетевой менеджер недоступен.");
                if (!host && string.IsNullOrWhiteSpace(joinCode))
                    throw new InvalidOperationException("Введите код комнаты.");
                joinCode = joinCode?.Trim().ToUpperInvariant();

                // A failed previous attempt may still be shutting down over several frames.
                while (manager != null && manager.ShutdownInProgress)
                    await Task.Delay(50, token);

                SetStatus(RelayConnectionState.Connecting, "Подключение к сервисам…", 0.1f, 0.25f);
                token.ThrowIfCancellationRequested();
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    // A cancelled attempt may leave an SDK request running. Reuse it on retry.
                    if (_initialization == null || _initialization.IsCompleted)
                        _initialization = UnityServices.InitializeAsync();
                    await WaitAsync(_initialization, token);
                }

                SetStatus(RelayConnectionState.Connecting, "Авторизация…", 0.25f, 0.45f);
                token.ThrowIfCancellationRequested();
                if (!AuthenticationService.Instance.IsAuthorized)
                {
                    if (_signIn == null || _signIn.IsCompleted)
                        _signIn = AuthenticationService.Instance.SignInAnonymouslyAsync();
                    await WaitAsync(_signIn, token);
                }

                SetStatus(RelayConnectionState.Connecting, host ? "Создание комнаты…" : "Поиск комнаты…", 0.45f, 0.65f);
                token.ThrowIfCancellationRequested();
                Allocation allocation = null;
                JoinAllocation joinedAllocation = null;
                if (host)
                {
                    var allocationTask = RelayService.Instance.CreateAllocationAsync(4);
                    await WaitAsync(allocationTask, token);
                    allocation = await allocationTask;
                    var codeTask = RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                    await WaitAsync(codeTask, token);
                    joinCode = await codeTask;
                }
                else
                {
                    var joinTask = RelayService.Instance.JoinAllocationAsync(joinCode);
                    await WaitAsync(joinTask, token);
                    joinedAllocation = await joinTask;
                }

                token.ThrowIfCancellationRequested();
                if (manager == null || manager != NetworkManager.Singleton || manager.IsListening || manager.ShutdownInProgress)
                    throw new InvalidOperationException("Сетевой менеджер не готов. Повторите подключение.");
                var transport = manager.GetComponent<UnityTransport>();
                if (transport == null) throw new InvalidOperationException("Сетевой транспорт недоступен.");

                SetStatus(RelayConnectionState.Connecting, "Подключение к серверу…", 0.65f, 0.8f);
                if (host)
                    transport.SetHostRelayData(allocation.RelayServer.IpV4, (ushort)allocation.RelayServer.Port,
                        allocation.AllocationIdBytes, allocation.Key, allocation.ConnectionData);
                else
                    transport.SetClientRelayData(joinedAllocation.RelayServer.IpV4, (ushort)joinedAllocation.RelayServer.Port,
                        joinedAllocation.AllocationIdBytes, joinedAllocation.Key, joinedAllocation.ConnectionData,
                        joinedAllocation.HostConnectionData);

                RelayTransportConfiguration.Apply(_maxDatagramBytes);
                if (_beforeNetworkStart != null) await _beforeNetworkStart(token);
                // Subscribe before StartHost: the local host callback can run synchronously.
                Attach(manager);
                _connected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                SetStatus(RelayConnectionState.Connecting, "Синхронизация игры…", 0.8f, 0.95f);
                token.ThrowIfCancellationRequested();
                networkStartAttempted = true;
                if (!(host ? manager.StartHost() : manager.StartClient()))
                    throw new InvalidOperationException("Не удалось запустить подключение.");

                await WaitAsync(_connected.Task, token);
                if (manager.SceneManager != null) manager.SceneManager.PostSynchronizationSceneUnloading = true;
                token.ThrowIfCancellationRequested();
                if (_connectionFailure != null || manager == null || !manager.IsConnectedClient || manager.ShutdownInProgress)
                    throw new InvalidOperationException(_connectionFailure ?? "Соединение с сервером потеряно.");
                JoinCode = joinCode;
                success = true;
                finalState = RelayConnectionState.Connected;
                finalMessage = "Готово";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                finalState = timeout.IsCancellationRequested ? RelayConnectionState.Failed : RelayConnectionState.Idle;
                finalMessage = timeout.IsCancellationRequested
                    ? "Время подключения истекло. Повторите попытку."
                    : "Подключение отменено.";
            }
            catch (Exception exception)
            {
                finalMessage = DescribeFailure(exception);
                if (!_disposed && !_ownerToken.IsCancellationRequested) Debug.LogException(exception);
            }
            finally
            {
                if (!success)
                {
                    Detach();
                    JoinCode = null;
                    if (networkStartAttempted && manager != null && !manager.ShutdownInProgress)
                        manager.Shutdown();
                }
                _connected = null;
                _attempt = null;
            }

            if (!_disposed && !_ownerToken.IsCancellationRequested && !Application.exitCancellationToken.IsCancellationRequested)
            {
                SetStatus(finalState, finalMessage, success ? 1f : 0f, success ? 1f : 0f);
                if (success)
                {
                    if (host) Started?.Invoke(JoinCode);
                    Joined?.Invoke();
                }
            }
            return success;
        }

        private static string DescribeFailure(Exception exception)
        {
            if (exception is RelayServiceException relayException)
            {
                switch (relayException.Reason)
                {
                    case RelayExceptionReason.JoinCodeNotFound:
                    case RelayExceptionReason.AllocationNotFound:
                    case RelayExceptionReason.EntityNotFound:
                        return "Комната не найдена. Проверьте код или попросите новый.";
                    case RelayExceptionReason.InvalidArgument:
                    case RelayExceptionReason.InvalidRequest:
                        return "Не удалось подключиться. Проверьте код комнаты.";
                    case RelayExceptionReason.Unauthorized:
                        return "Не удалось авторизоваться. Повторите попытку.";
                    default:
                        return "Сервис подключения недоступен. Повторите попытку позже.";
                }
            }
            return exception is InvalidOperationException ? exception.Message
                : "Не удалось подключиться. Проверьте соединение и повторите попытку.";
        }

        // SDK calls have no cancellation token. Late responses must never start a stale connection.
        private static async Task WaitAsync(Task operation, CancellationToken token)
        {
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => cancelled.TrySetCanceled()))
            {
                if (await Task.WhenAny(operation, cancelled.Task) != operation || token.IsCancellationRequested)
                {
                    AsyncDiagnostics.Observe(operation, "Relay SDK response after cancellation");
                    token.ThrowIfCancellationRequested();
                }
                token.ThrowIfCancellationRequested();
                await operation;
            }
        }

        private void Attach(NetworkManager manager)
        {
            Detach();
            _manager = manager;
            _connectionFailure = null;
            manager.OnClientConnectedCallback += OnConnected;
            manager.OnClientDisconnectCallback += OnDisconnected;
            manager.OnClientStopped += OnStopped;
            manager.OnServerStopped += OnStopped;
            manager.OnTransportFailure += OnTransportFailure;
        }

        private void Detach()
        {
            if (_manager != null)
            {
                _manager.OnClientConnectedCallback -= OnConnected;
                _manager.OnClientDisconnectCallback -= OnDisconnected;
                _manager.OnClientStopped -= OnStopped;
                _manager.OnServerStopped -= OnStopped;
                _manager.OnTransportFailure -= OnTransportFailure;
            }
            _manager = null;
        }

        private void OnConnected(ulong clientId)
        {
            if (_manager != null && clientId == _manager.LocalClientId)
                _connected?.TrySetResult(true);
        }

        private void OnDisconnected(ulong clientId)
        {
            if (_manager != null && clientId == _manager.LocalClientId)
                ConnectionLost(string.IsNullOrWhiteSpace(_manager.DisconnectReason)
                    ? "Соединение с сервером потеряно." : _manager.DisconnectReason);
        }

        private void OnStopped(bool wasHost) => ConnectionLost("Соединение с сервером закрыто.");
        private void OnTransportFailure() => ConnectionLost("Ошибка сетевого транспорта.");

        private void ConnectionLost(string reason)
        {
            if (State == RelayConnectionState.Connecting)
            {
                _connectionFailure = reason;
                _connected?.TrySetException(new InvalidOperationException(reason));
            }
            else if (State == RelayConnectionState.Connected)
            {
                Detach();
                JoinCode = null;
                SetStatus(RelayConnectionState.Failed, reason, 0f, 0f);
            }
        }

        public void Disconnect()
        {
            if (_attempt != null) { CancelConnection(); return; }
            var manager = _manager;
            Detach();
            JoinCode = null;
            if (manager != null && !manager.ShutdownInProgress) manager.Shutdown();
            SetStatus(RelayConnectionState.Idle, string.Empty, 0f, 0f);
        }

        public void ReportDeliveryFailure(string reason)
        {
            if (_disposed || State != RelayConnectionState.Connected) return;
            var manager = _manager;
            Detach();
            JoinCode = null;
            if (manager != null && !manager.ShutdownInProgress) manager.Shutdown();
            SetStatus(RelayConnectionState.Failed, reason, 0f, 0f);
        }

        private void SetStatus(RelayConnectionState state, string message, float progress, float limit)
        {
            State = state;
            Message = message;
            Progress = progress;
            ProgressLimit = limit;
            Changed?.Invoke();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CancelConnection();
            var manager = _manager;
            Detach();
            if (manager != null && !manager.ShutdownInProgress) manager.Shutdown();
        }
    }
}
