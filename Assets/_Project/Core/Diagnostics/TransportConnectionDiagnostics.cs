using System;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using UnityEngine;

namespace Core.Diagnostics
{
    public static class TransportConnectionDiagnostics
    {
        // NGO exposes transport IDs but not their conversion back to a UTP connection.
        // Use its own parser, read-only and diagnostics-only. Missing internals disable this
        // extra sample after an SDK upgrade; they never affect gameplay or transport settings.
        private static readonly MethodInfo ParseConnection = typeof(UnityTransport).GetMethod("ParseClientId",
            BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(ulong) }, null);
        private static readonly FieldInfo SendQueues = typeof(UnityTransport).GetField("m_SendQueue", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ReliablePipeline = typeof(UnityTransport).GetField("m_ReliableSequencedPipeline", BindingFlags.Instance | BindingFlags.NonPublic);
        private static bool _unavailable;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _unavailable = false;

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Sample(NetworkManager manager, UnityTransport transport)
        {
            if (_unavailable) return;
            try
            {
                if (ParseConnection == null) { _unavailable = true; return; }
                if (manager.IsServer)
                {
                    foreach (ulong client in manager.ConnectedClientsIds)
                        if (client != NetworkManager.ServerClientId) SamplePeer(manager, transport, client);
                }
                else if (manager.IsConnectedClient) SamplePeer(manager, transport, NetworkManager.ServerClientId);
            }
            catch (Exception exception)
            {
                _unavailable = true;
                NetworkDiagnostics.Write(null, "connection_diagnostics_unavailable", exception.Message);
            }
        }

        private static void SamplePeer(NetworkManager manager, UnityTransport transport, ulong peer)
        {
            ulong id = manager.GetTransportIdFromClientId(peer);
            if (id == ulong.MaxValue) return;
            var connection = (NetworkConnection)ParseConnection.Invoke(null, new object[] { id });
            var driver = transport.GetNetworkDriver();
            if (!driver.IsCreated) return;
            var stats = driver.GetConnectionStatistics(connection);
            int mtu = driver.GetMaxSupportedMessageSize(connection);
            int queued = 0;
            if (SendQueues?.GetValue(transport) is IDictionary queues)
            {
                object reliable = ReliablePipeline?.GetValue(transport);
                foreach (DictionaryEntry queue in queues)
                {
                    var targetType = queue.Key.GetType();
                    if ((ulong)targetType.GetField("ClientId").GetValue(queue.Key) != id ||
                        !Equals(targetType.GetField("NetworkPipeline").GetValue(queue.Key), reliable)) continue;
                    queued += (int)queue.Value.GetType().GetProperty("Length").GetValue(queue.Value);
                }
            }
            NetworkDiagnostics.Write(null, "connection_sample", FormattableString.Invariant(
                $"peer={peer} transport={id} mtu={mtu} sent={stats.Reliable.PacketsSent} received={stats.Reliable.PacketsReceived} resent={stats.Reliable.PacketsResent} acksReceived={stats.Reliable.AcksReceived} acksSent={stats.Reliable.AcksSent} dropped={stats.Reliable.PacketsDropped} stale={stats.Reliable.PacketsStale} duplicated={stats.Reliable.PacketsDuplicated} reliableQueuedBytes={queued} lossPercent={stats.PacketLossPercent:F2} rttMs={stats.Latency.Current}"));
        }
    }
}
