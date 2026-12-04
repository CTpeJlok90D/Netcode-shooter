using Zenject;
using UnityEngine;
using Core.Lobby;
using Core.Matches;
using Core.LocalUI;
using Core.Settings;

namespace Core.Conncetion
{
    public class RelayInstaller : MonoInstaller
    {
        private RelayConnection _relayConnection;
        [SerializeField] private MatchController _match;
        [SerializeField, Min(1f)] private float _connectionTimeoutSeconds = 30f;
        [SerializeField, Min(3f)] private float _deliveryTimeoutSeconds = 10f;
        [SerializeField, Range(576, 1400)] private int _maxDatagramBytes = 1200;

        public override void InstallBindings()
        { 
            _relayConnection = new(destroyCancellationToken, _connectionTimeoutSeconds, _maxDatagramBytes, _match.EnsurePreviewMapAsync);
            Container
                .Bind<RelayConnection>()
                .FromInstance(_relayConnection)
                .AsSingle();
            Container.Bind<LobbySession>().FromComponentOn(gameObject).AsSingle();
            Container.Bind<MatchController>().FromInstance(_match).AsSingle();
            Container.Bind<EscapeMenuState>().AsSingle();
            Container.BindInterfacesAndSelfTo<MasterVolumeSettings>().AsSingle().NonLazy();
            var monitor = gameObject.GetComponent<ConnectionDeliveryMonitor>() ?? gameObject.AddComponent<ConnectionDeliveryMonitor>();
            monitor.Initialize(_relayConnection, _deliveryTimeoutSeconds);
        }

        private void OnDestroy() => _relayConnection?.Dispose();
    }
}
