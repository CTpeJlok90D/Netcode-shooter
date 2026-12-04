using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Core.Diagnostics
{
    public sealed class NetworkDiagnosticsRunner : MonoBehaviour
    {
        private double _lastSample;
        private int _frames;
        private float _maxFrame;
        private CustomMessagingManager _messages;
        private NetworkManager _manager;
        private uint _probeSequence;
        private double _lastReliableReceive;
        private double _lastUnreliableReceive;
        private const string ReliableProbe = "NetDiag/v2/reliable";
        private const string UnreliableProbe = "NetDiag/v2/unreliable";

        private void Awake() => _lastSample = Time.realtimeSinceStartupAsDouble;

        private void Update()
        {
            NetworkDiagnostics.DrainErrors();
            BindMessages();
            _frames++;
            _maxFrame = Mathf.Max(_maxFrame, Time.unscaledDeltaTime);
            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                NetworkDiagnostics.Write(null, "user_marker", "F8: visible desync");
                Debug.Log("[NetDiag] Desync marked.");
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now - _lastSample < 1) return;
            var manager = NetworkManager.Singleton;
            ulong rtt = manager != null && manager.IsClient && !manager.IsServer && manager.IsConnectedClient
                ? manager.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId) : 0;
            NetworkDiagnostics.Write(null, "runtime", FormattableString.Invariant(
                $"fps={_frames / (now - _lastSample):F1} maxFrameMs={_maxFrame * 1000:F1} focused={Application.isFocused} background={Application.runInBackground} timeScale={Time.timeScale:F2} tickRate={manager?.NetworkConfig.TickRate ?? 0} rttMs={rtt}"));
            SampleDelivery(now);
            SampleTransport();
            NetworkDiagnostics.Flush();
            _lastSample = now;
            _frames = 0;
            _maxFrame = 0;
        }

        private void BindMessages()
        {
            var manager = NetworkManager.Singleton;
            var messages = manager != null && manager.IsListening ? manager.CustomMessagingManager : null;
            if (ReferenceEquals(messages, _messages)) return;
            UnbindMessages();
            _manager = manager;
            _messages = messages;
            _probeSequence = 0;
            _lastReliableReceive = _lastUnreliableReceive = Time.realtimeSinceStartupAsDouble;
            if (_messages == null) return;
            _messages.RegisterNamedMessageHandler(ReliableProbe, (sender, reader) => OnProbe(sender, reader, true));
            _messages.RegisterNamedMessageHandler(UnreliableProbe, (sender, reader) => OnProbe(sender, reader, false));
            NetworkDiagnostics.Write(null, "delivery_probe_bound", $"manager={manager.GetEntityId()} server={manager.IsServer}");
        }

        private void UnbindMessages()
        {
            if (_messages != null)
            {
                _messages.UnregisterNamedMessageHandler(ReliableProbe);
                _messages.UnregisterNamedMessageHandler(UnreliableProbe);
            }
            _messages = null;
            _manager = null;
        }

        // Both probes use the same connection, but different delivery pipelines. RTT alone
        // cannot detect a stalled reliable stream while UDP packets/ACKs still flow.
        private void SampleDelivery(double now)
        {
            if (_messages == null || _manager == null || !_manager.IsListening) return;
            if (_manager.IsServer)
            {
                ++_probeSequence;
                using var writer = new FastBufferWriter(sizeof(uint) + sizeof(double), Allocator.Temp);
                writer.WriteValueSafe(_probeSequence);
                writer.WriteValueSafe(_manager.ServerTime.Time);
                foreach (ulong client in _manager.ConnectedClientsIds)
                {
                    if (client == NetworkManager.ServerClientId) continue;
                    _messages.SendNamedMessage(ReliableProbe, client, writer, NetworkDelivery.ReliableSequenced);
                    _messages.SendNamedMessage(UnreliableProbe, client, writer, NetworkDelivery.UnreliableSequenced);
                    ulong transportId = _manager.GetTransportIdFromClientId(client);
                    ulong rtt = transportId != ulong.MaxValue ? _manager.NetworkConfig.NetworkTransport.GetCurrentRtt(transportId) : 0;
                    NetworkDiagnostics.Write(null, "delivery_probe_sent", $"peer={client} seq={_probeSequence} rttMs={rtt}");
                }
            }
            else if (_manager.IsConnectedClient)
                NetworkDiagnostics.Write(null, "delivery_probe_age", FormattableString.Invariant(
                    $"reliable={now - _lastReliableReceive:F3} unreliable={now - _lastUnreliableReceive:F3}"));
        }

        private void OnProbe(ulong sender, FastBufferReader reader, bool reliable)
        {
            if (_manager == null || !_manager.IsListening || !reader.TryBeginRead(sizeof(uint) + sizeof(double))) return;
            reader.ReadValueSafe(out uint sequence);
            reader.ReadValueSafe(out double sent);
            double lag = _manager.ServerTime.Time - sent;
            string channel = reliable ? "reliable" : "unreliable";
            if (_manager.IsServer)
            {
                if (!_manager.ConnectedClients.ContainsKey(sender)) return;
                NetworkDiagnostics.Write(null, "delivery_probe_ack", FormattableString.Invariant(
                    $"peer={sender} channel={channel} seq={sequence} roundTrip={lag:F3}"));
                return;
            }
            if (sender != NetworkManager.ServerClientId) return;
            if (reliable) _lastReliableReceive = Time.realtimeSinceStartupAsDouble;
            else _lastUnreliableReceive = Time.realtimeSinceStartupAsDouble;
            NetworkDiagnostics.Write(null, "delivery_probe_received", FormattableString.Invariant(
                $"channel={channel} seq={sequence} lag={lag:F3}"));
            using var writer = new FastBufferWriter(sizeof(uint) + sizeof(double), Allocator.Temp);
            writer.WriteValueSafe(sequence);
            writer.WriteValueSafe(sent);
            _messages.SendNamedMessage(reliable ? ReliableProbe : UnreliableProbe, sender, writer,
                reliable ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
        }

        private void SampleTransport()
        {
            if (_manager == null || !_manager.IsListening || !(_manager.NetworkConfig.NetworkTransport is UnityTransport transport)) return;
            var driver = transport.GetNetworkDriver();
            if (!driver.IsCreated) return;
            var stats = driver.GetStatistics();
            NetworkDiagnostics.Write(null, "transport_sample", FormattableString.Invariant(
                $"rxPackets={stats.RxTotalPackets} txPackets={stats.TxTotalPackets} rxBytes={stats.RxTotalBytes} txBytes={stats.TxTotalBytes} rxKbps={stats.RxBandwidth.Current:F1} txKbps={stats.TxBandwidth.Current:F1} rxPacketMax={stats.RxPacketSizes.Maximum} txPacketMax={stats.TxPacketSizes.Maximum} rxPacketMean={stats.RxPacketSizes.Mean:F1} txPacketMean={stats.TxPacketSizes.Mean:F1} rxQueueMax={stats.RxMaximumQueueUsage} txQueueMax={stats.TxMaximumQueueUsage} queueCapacity={transport.MaxPacketQueueSize}"));
            TransportConnectionDiagnostics.Sample(_manager, transport);
        }

        private void OnApplicationFocus(bool focused) => NetworkDiagnostics.Write(null, "focus", focused.ToString());
        private void OnApplicationPause(bool paused) => NetworkDiagnostics.Write(null, "pause", paused.ToString());
        private void OnApplicationQuit() => NetworkDiagnostics.Close();
        private void OnDestroy()
        {
            UnbindMessages();
            NetworkDiagnostics.Write(null, "session_end", "Diagnostics runner destroyed.");
            NetworkDiagnostics.Close();
        }
    }
}
