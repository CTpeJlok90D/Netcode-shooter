using Core.Lobby;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    public enum LobbyOptionKind { GameMode, Map }

    public sealed class LobbyOptionButton : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private LobbyOptionKind _kind;
        [SerializeField] private int _value;
        [SerializeField] private Color _selectedColor = new(0.192f, 0.035f, 0.129f, 0.95f);

        private LobbySession _session;
        private bool _bound;
        private bool _colorsCaptured;
        private ColorBlock _colors;

        [Inject]
        private void Construct(LobbySession session)
        {
            Unbind();
            _session = session;
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() => Bind();
        private void OnDisable() => Unbind();

        private void Bind()
        {
            if (_bound || _session == null || _button == null) return;
            if (!_colorsCaptured) { _colors = _button.colors; _colorsCaptured = true; }
            _bound = true;
            _button.onClick.AddListener(Select);
            _session.Changed += Refresh;
            Refresh();
        }

        private void Unbind()
        {
            if (!_bound) return;
            _bound = false;
            if (_button != null) _button.onClick.RemoveListener(Select);
            if (_session != null) _session.Changed -= Refresh;
        }

        private void Select()
        {
            if (_session == null) return;
            if (_kind == LobbyOptionKind.GameMode) _session.TrySetGameMode((LobbyGameMode)_value);
            else _session.TrySetMap((LobbyMap)_value);
        }

        private void Refresh()
        {
            bool selected = _kind == LobbyOptionKind.GameMode
                ? (int)_session.State.GameMode == _value : (int)_session.State.Map == _value;
            var colors = _colors;
            // Read-only clients must still distinguish the selected card from the other disabled cards.
            colors.disabledColor = selected ? _selectedColor : _colors.normalColor;
            _button.colors = colors;
            _button.interactable = _session.CanEdit && !selected;
        }
    }
}
