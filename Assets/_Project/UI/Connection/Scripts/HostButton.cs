using Core.Diagnostics;
using Core.Conncetion;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.Starter
{
    public class HostButton : MonoBehaviour
    {
        
        [SerializeField] private Button _startHostButton;

        private RelayConnection _relay;

        [Inject]
        private void ZInit(RelayConnection relayConnection)
        {
            _relay = relayConnection;
            _relay.Changed += UpdateButton;
            UpdateButton();
        }

        private void OnEnable()
        {
            _startHostButton.onClick.AddListener(StartHost);
            UpdateButton();
        }

        private void OnDisable()
        {
            _startHostButton.onClick.RemoveListener(StartHost);
        }

        private void OnDestroy()
        {
            if (_relay != null) _relay.Changed -= UpdateButton;
        }

        private void UpdateButton() => _startHostButton.interactable = _relay != null && _relay.CanConnect;

        private void StartHost() => AsyncDiagnostics.Observe(_relay.CreateRelay(), "Relay.CreateRelay");
    }
}
