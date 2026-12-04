using Core.Conncetion;
using TMPro;
using UnityEngine;
using Zenject;


namespace UI.Connection._Project.UI.Connection
{
    public class JoinCodeInputField : MonoBehaviour
    {
        [SerializeField] private TMP_InputField _inputField;

        private RelayConnection _relay;

        [Inject]
        public void ZInit(RelayConnection relayConnection)
        {
            _relay = relayConnection;
        }

        private void OnEnable()
        {
            if (didStart)
            {
                OnEnableAfterStart();
            }
        }


        private void Start()
        {
            OnEnableAfterStart();
        }

        private void OnEnableAfterStart()
        {
            _relay.Started += OnStart;
            _relay.Joined += OnJoin;
            _relay.Changed += Refresh;
            UpdateJoinCode();
            Refresh();
        }

        private void OnDisable()
        {
            if (_relay == null) return;
            _relay.Started -= OnStart;
            _relay.Joined -= OnJoin;
            _relay.Changed -= Refresh;
        }

        private void OnStart(string joinCode)
        {
            UpdateJoinCode();
        }

        private void OnJoin()
        {
            UpdateJoinCode();
            _inputField.readOnly = true;
        }

        private void UpdateJoinCode()
        {
            _inputField.text = _relay.JoinCode;
        }

        private void Refresh() => _inputField.readOnly = _relay.State == RelayConnectionState.Connected;
    }
}
