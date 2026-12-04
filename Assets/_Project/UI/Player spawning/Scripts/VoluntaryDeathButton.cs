using Core.HealthSystem;
using Core.PlayerSpawning;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    public sealed class VoluntaryDeathButton : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private EscapeMenu _menu;
        private PlayerCharacterSpawner _spawner;
        private Health _health;

        [Inject]
        private void Construct(PlayerCharacterSpawner spawner)
        {
            _spawner = spawner;
            if (isActiveAndEnabled) Refresh();
        }

        private void OnEnable()
        {
            _button.onClick.AddListener(RequestDeath);
            Refresh();
        }

        private void OnDisable()
        {
            _button.onClick.RemoveListener(RequestDeath);
            BindHealth(null);
        }

        private void Update() => Refresh();

        private void Refresh()
        {
            var character = _spawner != null ? _spawner.LocalPlayerCharacter : null;
            BindHealth(character != null ? character.GetComponent<Health>() : null);
            _button.interactable = _health != null && _health.CanRequestVoluntaryDeath;
            _label.text = _health != null && _health.IsVoluntaryDeathPending
                ? $"Умереть ({Mathf.CeilToInt((float)_health.VoluntaryDeathSecondsRemaining)})"
                : "Умереть";
        }

        private void BindHealth(Health health)
        {
            if (ReferenceEquals(_health, health)) return;
            if (!ReferenceEquals(_health, null)) _health.Death -= OnDeath;
            _health = health;
            if (_health != null) _health.Death += OnDeath;
        }

        private void RequestDeath()
        {
            if (_health == null) return;
            _health.RequestVoluntaryDeath();
            Refresh();
        }

        private void OnDeath() => _menu.Continue();
    }
}
