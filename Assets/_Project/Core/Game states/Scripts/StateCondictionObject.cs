using Core.Conncetion;
using System.Linq;
using UnityEngine;
using Zenject;

namespace Core.ConnectionStatuses
{
    public class ConnectionStatusObject : MonoBehaviour
    {
        [SerializeField] ConnectionStatus[] _acceptebleStates;
        [SerializeField] GameObject[] _targets;

        private RelayConnection _relay;

        [Inject]
        private void ZInit(RelayConnection relay) => _relay = relay;

        private void Start()
        {
            _relay.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (_relay != null) _relay.Changed -= Refresh;
        }

        private void Refresh()
        {
            bool connecting = _relay.State == RelayConnectionState.Connecting;
            var status = _relay.State == RelayConnectionState.Connected
                ? ConnectionStatus.Connected : ConnectionStatus.NotConnected;
            foreach (GameObject target in _targets)
            {
                target.SetActive(!connecting && _acceptebleStates.Contains(status));
            }
        }
    }
}
