using Core.Conncetion;
using Core.Lobby;
using Core.LocalUI;
using Core.PlayerCharacterInput;
using Core.PlayerSpawning;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    [DefaultExecutionOrder(-100)]
    public sealed class EscapeMenu : MonoBehaviour
    {
        [SerializeField] private GameObject _view;
        [SerializeField] private Button _continueButton;

        private RelayConnection _relay;
        private LobbySession _lobby;
        private PlayerCharacterSpawner _spawner;
        private InputAction _toggleAction;
        private NetworkObject _character;
        private GameplayInputGate _inputGate;
        private EscapeMenuState _menuState;
        private bool _bound;

        public bool IsOpen { get; private set; }

        [Inject]
        private void Construct(RelayConnection relay, LobbySession lobby, PlayerCharacterSpawner spawner, EscapeMenuState menuState)
        {
            Unbind();
            _relay = relay;
            _lobby = lobby;
            _spawner = spawner;
            _menuState = menuState;
            if (isActiveAndEnabled) Bind();
        }

        private void Awake()
        {
            _view.SetActive(false);
            _toggleAction = new InputAction("Escape menu", InputActionType.Button, "<Keyboard>/escape");
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() => Bind();
        private void OnDisable() => Unbind();
        private void OnDestroy() => _toggleAction?.Dispose();

        private void Bind()
        {
            if (_bound || _toggleAction == null || _relay == null || _spawner == null || _lobby == null) return;
            _bound = true;
            _continueButton.onClick.AddListener(Continue);
            _toggleAction.performed += OnToggle;
            _relay.Changed += OnConnectionChanged;
            _lobby.Changed += OnLobbyChanged;
            _spawner.PlayerSpawned += OnPlayerSpawned;
            _toggleAction.Enable();
            RefreshCharacter();
        }

        private void Unbind()
        {
            if (!_bound) return;
            _bound = false;
            _toggleAction.Disable();
            _toggleAction.performed -= OnToggle;
            _continueButton.onClick.RemoveListener(Continue);
            if (_relay != null) _relay.Changed -= OnConnectionChanged;
            if (_lobby != null) _lobby.Changed -= OnLobbyChanged;
            if (_spawner != null) _spawner.PlayerSpawned -= OnPlayerSpawned;
            SetOpen(false);
            _character = null;
            _inputGate = null;
        }

        private void Update() => RefreshCharacter();
        private void OnPlayerSpawned(SpawnConfiguration _) => RefreshCharacter();

        private void RefreshCharacter()
        {
            var character = _spawner != null ? _spawner.LocalPlayerCharacter : null;
            if (_character == character) return;
            if (_inputGate != null) _inputGate.SetBlocked(false);
            _character = character;
            _inputGate = character != null ? character.GetComponentInChildren<GameplayInputGate>(true) : null;
            if (_inputGate != null) _inputGate.SetBlocked(IsOpen);
        }

        private void OnToggle(InputAction.CallbackContext _)
        {
            if (_relay.State == RelayConnectionState.Connected) SetOpen(!IsOpen);
        }

        private void OnConnectionChanged()
        {
            if (_relay.State != RelayConnectionState.Connected) SetOpen(false);
        }

        private void OnLobbyChanged()
        {
            if (!_lobby.IsSpawned || _lobby.State.Phase == LobbyPhase.Loading ||
                _lobby.State.Phase == LobbyPhase.Preparing || _lobby.State.Phase == LobbyPhase.Countdown)
                SetOpen(false);
        }

        public void Continue() => SetOpen(false);

        private void SetOpen(bool open)
        {
            IsOpen = open;
            _menuState?.SetOpen(open);
            RefreshCharacter();
            if (_inputGate != null) _inputGate.SetBlocked(open);
            _view.SetActive(open);

            var events = EventSystem.current;
            if (open)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                _continueButton.Select();
            }
            else
            {
                if (events != null && events.currentSelectedGameObject != null &&
                    events.currentSelectedGameObject.transform.IsChildOf(_view.transform))
                    events.SetSelectedGameObject(null);
                if (_character == null)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
        }
    }
}
