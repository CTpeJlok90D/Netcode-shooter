using Core.Conncetion;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.Connection
{
    public class ShutdownButton : MonoBehaviour
    {
        [SerializeField] private Button _stopButton;
        private RelayConnection _relay;

        [Inject]
        private void ZInit(RelayConnection relay) => _relay = relay;
        
        private void OnEnable()
        {
            _stopButton.onClick.AddListener(OnClick);
        }

        private void OnDisable()
        {
            _stopButton.onClick.RemoveListener(OnClick);
        }

        private void OnClick()
        {
            _relay.Disconnect();
        }
    }
}
