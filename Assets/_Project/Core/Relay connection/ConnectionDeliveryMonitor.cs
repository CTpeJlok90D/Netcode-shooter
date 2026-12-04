using System;
using System.Collections.Generic;
using Core.Diagnostics;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Core.Conncetion
{
    public sealed class ConnectionDeliveryMonitor : MonoBehaviour
    {
        private const string MessageName = "NetcodeShooter/delivery/v1";
        private const string FailureMessage = "Обновления игры перестали поступать. Подключитесь к комнате повторно.";
        private readonly Dictionary<ulong, ReliableDeliveryProgress> _peers = new();
        private readonly List<ulong> _removePeers = new();
        private readonly HashSet<ulong> _failedPeers = new();
        private RelayConnection _relay;
        private NetworkManager _manager;
        private CustomMessagingManager _messages;
        private ReliableDeliveryProgress _serverProgress;
        private double _timeout;
        private double _nextProbe;
        private uint _sequence;

        public void Initialize(RelayConnection relay, float timeoutSeconds)
        {
            Detach();
            _relay = relay;
            _timeout = Math.Max(3, timeoutSeconds);
        }

        private void Update()
        {
            var manager = NetworkManager.Singleton;
            bool active = _relay != null && _relay.State == RelayConnectionState.Connected &&
                manager != null && manager.IsListening && !manager.ShutdownInProgress;
            var messages = active ? manager.CustomMessagingManager : null;
            if (!ReferenceEquals(messages, _messages))
            {
                Detach();
                if (messages != null)
                {
                    _manager = manager;
                    _messages = messages;
                    _serverProgress = new ReliableDeliveryProgress(Time.realtimeSinceStartupAsDouble, _timeout);
                    _messages.RegisterNamedMessageHandler(MessageName, OnMessage);
                }
            }
            if (_messages == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (_manager.IsServer)
            {
                // Peers enroll themselves only after Relay reports local scene sync complete.
                _removePeers.Clear();
                foreach (var peer in _peers)
                {
                    if (!_manager.ConnectedClients.ContainsKey(peer.Key)) _removePeers.Add(peer.Key);
                    else if (peer.Value.HasTimedOut(now))
                    {
                        NetworkDiagnostics.Write(null, "reliable_delivery_timeout", $"peer={peer.Key} age={peer.Value.Age(now):F3}");
                        _failedPeers.Add(peer.Key);
                        _manager.DisconnectClient(peer.Key, FailureMessage);
                        _removePeers.Add(peer.Key);
                    }
                }
                foreach (ulong client in _removePeers) _peers.Remove(client);
                if (now < _nextProbe) return;
                _nextProbe = now + 1;
                if (++_sequence == 0) ++_sequence;
                foreach (var peer in _peers) Send(peer.Key, _sequence, _manager.ServerTime.Time);
            }
            else if (_serverProgress.HasTimedOut(now))
            {
                NetworkDiagnostics.Write(null, "reliable_delivery_timeout", $"peer=server age={_serverProgress.Age(now):F3}");
                // The disconnect message might itself be stuck. Shut down locally as well.
                _relay.ReportDeliveryFailure(FailureMessage);
                Detach();
            }
            else if (now >= _nextProbe)
            {
                _nextProbe = now + 1;
                // Sequence zero enrolls the peer; duplicate enrollments never reset its timeout.
                Send(NetworkManager.ServerClientId, 0, _manager.ServerTime.Time);
            }
        }

        private void OnMessage(ulong sender, FastBufferReader reader)
        {
            if (_manager == null || !_manager.IsListening || !reader.TryBeginRead(sizeof(uint) + sizeof(double))) return;
            reader.ReadValueSafe(out uint sequence);
            reader.ReadValueSafe(out double sent);
            if (_manager.IsServer)
            {
                if (sender == NetworkManager.ServerClientId || _failedPeers.Contains(sender) || !_manager.ConnectedClients.ContainsKey(sender)) return;
                if (sequence == 0)
                {
                    if (!_peers.ContainsKey(sender))
                        _peers.Add(sender, new ReliableDeliveryProgress(Time.realtimeSinceStartupAsDouble, _timeout));
                    return;
                }
                if (_peers.TryGetValue(sender, out var peer) && unchecked((int)(_sequence - sequence)) >= 0)
                    peer.Observe(sequence, _manager.ServerTime.Time - sent, Time.realtimeSinceStartupAsDouble);
            }
            else if (sender == NetworkManager.ServerClientId)
            {
                _serverProgress.Observe(sequence, _manager.ServerTime.Time - sent, Time.realtimeSinceStartupAsDouble);
                Send(sender, sequence, sent);
            }
        }

        private void Send(ulong client, uint sequence, double sent)
        {
            using var writer = new FastBufferWriter(sizeof(uint) + sizeof(double), Allocator.Temp);
            writer.WriteValueSafe(sequence);
            writer.WriteValueSafe(sent);
            _messages.SendNamedMessage(MessageName, client, writer, NetworkDelivery.ReliableSequenced);
        }

        private void Detach()
        {
            _messages?.UnregisterNamedMessageHandler(MessageName);
            _messages = null;
            _manager = null;
            _peers.Clear();
            _failedPeers.Clear();
            _sequence = 0;
            _nextProbe = 0;
        }

        private void OnDestroy() => Detach();
    }
}
