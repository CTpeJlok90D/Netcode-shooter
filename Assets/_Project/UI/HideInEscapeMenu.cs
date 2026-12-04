using Core.LocalUI;
using Core.PlayerCharacterInput;
using Core.Weapons;
using UnityEngine;
using Zenject;

namespace UI
{
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class HideInEscapeMenu : MonoBehaviour
    {
        private EscapeMenuState _menu;
        private CanvasGroup _group;
        private WeaponLocalReference _weaponReference;
        private GameplayInputGate _inputGate;
        private bool _bound;
        private bool _hidden;
        private float _alpha;
        private bool _interactable;
        private bool _blocksRaycasts;

        [Inject]
        private void Construct(EscapeMenuState menu)
        {
            Unbind();
            _menu = menu;
            if (isActiveAndEnabled) Bind();
        }

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            _weaponReference = GetComponentInParent<WeaponLocalReference>(true);
            if (isActiveAndEnabled) Bind();
        }

        private void OnEnable() => Bind();
        private void OnDisable() => Unbind();

        private void Start()
        {
            if (_menu != null || _weaponReference != null) return;
            // Network-spawned character canvases are instantiated outside DI.
            // Resolve their own scene's state once, after its installers have run.
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<SceneContext>(out var context) || context.Container == null) continue;
                var menu = context.Container.TryResolve<EscapeMenuState>();
                if (menu == null) continue;
                Construct(menu);
                break;
            }
        }

        private void Bind()
        {
            if (_bound || _group == null || (_menu == null && _weaponReference == null)) return;
            _bound = true;
            if (_menu != null)
            {
                _menu.Changed += Refresh;
                Refresh(_menu.IsOpen);
            }
            else
            {
                // Addressable weapon views are not created by the DI container.
                // Their owner's input gate already carries the same local state.
                _weaponReference.Changed += OnWeaponChanged;
                OnWeaponChanged(_weaponReference.Value);
            }
        }

        private void Unbind()
        {
            if (!_bound) return;
            _bound = false;
            if (_menu != null) _menu.Changed -= Refresh;
            if (_weaponReference != null) _weaponReference.Changed -= OnWeaponChanged;
            if (_inputGate != null) _inputGate.Changed -= Refresh;
            _inputGate = null;
            Refresh(false);
        }

        private void OnWeaponChanged(Firearm weapon)
        {
            if (_inputGate != null) _inputGate.Changed -= Refresh;
            var character = weapon != null ? weapon.TopdownCharacter : null;
            _inputGate = character != null ? character.GetComponentInChildren<GameplayInputGate>(true) : null;
            if (_inputGate != null) _inputGate.Changed += Refresh;
            Refresh(_inputGate != null && _inputGate.IsBlocked);
        }

        private void Refresh(bool hidden)
        {
            if (_group == null || _hidden == hidden) return;
            if (hidden)
            {
                _alpha = _group.alpha;
                _interactable = _group.interactable;
                _blocksRaycasts = _group.blocksRaycasts;
            }
            _hidden = hidden;
            _group.alpha = hidden ? 0f : _alpha;
            _group.interactable = !hidden && _interactable;
            _group.blocksRaycasts = !hidden && _blocksRaycasts;
        }
    }
}
