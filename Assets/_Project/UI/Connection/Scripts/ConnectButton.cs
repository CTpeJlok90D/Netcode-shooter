using Core.Diagnostics;
using Core.Conncetion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.Connection
{
    public class ConnectButton : MonoBehaviour
    {
        [SerializeField] private TMP_InputField _input;
        [SerializeField] private Button _startClientButton;
        
        private RelayConnection _relay;

        [Inject]
        private void ZInit(RelayConnection connection)
        {
            _relay = connection;
            _relay.Changed += UpdateButton;
            UpdateButton();
        }

        private void OnEnable()
        {
            _startClientButton.onClick.AddListener(StartClient);
            UpdateButton();
        }

        private void OnDisable()
        {
            _startClientButton.onClick.RemoveListener(StartClient);
        }
        
        private void OnDestroy()
        {
            if (_relay != null) _relay.Changed -= UpdateButton;
        }

        private void UpdateButton() => _startClientButton.interactable = _relay != null && _relay.CanConnect;

        private void StartClient() => AsyncDiagnostics.Observe(_relay.JoinRelay(_input.text), "Relay.JoinRelay");
    }
}
