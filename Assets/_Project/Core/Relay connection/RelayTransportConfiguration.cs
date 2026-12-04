using System;
using Core.Diagnostics;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;

namespace Core.Conncetion
{
    // Keep UDP datagrams comfortably below the usual Relay/path MTU. A single permanently
    // lost reliable packet blocks the following stream even while small UDP probes succeed.
    public sealed class RelayTransportConfiguration : INetworkStreamDriverConstructor
    {
        private readonly int _maxDatagramBytes;

        private RelayTransportConfiguration(int maxDatagramBytes) => _maxDatagramBytes = Math.Max(576, Math.Min(1400, maxDatagramBytes));

        public static void Apply(int maxDatagramBytes)
        {
            // Preserve any driver supplied by another integration rather than replacing it.
            if (UnityTransport.s_DriverConstructor != null && !(UnityTransport.s_DriverConstructor is RelayTransportConfiguration))
            {
                NetworkDiagnostics.Write(null, "transport_configuration_skipped", "A custom driver is already installed.");
                return;
            }
            UnityTransport.s_DriverConstructor = new RelayTransportConfiguration(maxDatagramBytes);
        }

        public void CreateDriver(UnityTransport transport, out NetworkDriver driver,
            out NetworkPipeline unreliableFragmentedPipeline, out NetworkPipeline unreliableSequencedFragmentedPipeline,
            out NetworkPipeline reliableSequencedPipeline)
        {
            // Start from NGO's settings so Relay, encryption, simulator and queue settings survive.
            var settings = transport.GetDefaultNetworkSettings();
            try
            {
                var config = settings.GetNetworkConfigParameters();
                config.maxMessageSize = Math.Min(config.maxMessageSize, _maxDatagramBytes);
                config.performPathMtuDiscovery = false;
                settings.AddRawParameterStruct(ref config);
#if UNITY_WEBGL && !UNITY_EDITOR
                bool webSockets = true;
#else
                bool webSockets = transport.UseWebSockets;
#endif
                driver = webSockets ? NetworkDriver.Create(new WebSocketNetworkInterface(), settings)
                    : NetworkDriver.Create(new UDPNetworkInterface(), settings);
                transport.GetDefaultPipelineConfigurations(ref driver, out var unreliableStages,
                    out var sequencedStages, out var reliableStages);
                unreliableFragmentedPipeline = driver.CreatePipeline(unreliableStages);
                unreliableSequencedFragmentedPipeline = driver.CreatePipeline(sequencedStages);
                reliableSequencedPipeline = driver.CreatePipeline(reliableStages);
                NetworkDiagnostics.Write(null, "transport_configuration",
                    $"maxDatagramBytes={config.maxMessageSize} pathMtuDiscovery={config.performPathMtuDiscovery} webSockets={webSockets} profile=bounded_mtu");
            }
            finally { settings.Dispose(); }
        }
    }
}
