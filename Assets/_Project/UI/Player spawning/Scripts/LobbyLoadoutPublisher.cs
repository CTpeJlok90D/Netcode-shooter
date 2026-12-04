using Core.PlayerSpawning;
using UnityEngine;
using Zenject;

namespace UI.PlayerSpawning
{
    public sealed class LobbyLoadoutPublisher : MonoBehaviour
    {
        [Inject] private SpawnConfigurationContainer _container;
        [Inject] private PlayerCharacterSpawner _spawner;
        private bool _dirty = true;
        private bool _wasSpawned;

        private void OnEnable() { _dirty = true; _wasSpawned = false; }
        private void Start() => _container.SpawnConfigurationChanged += OnChanged;
        private void OnDestroy() { if (_container != null) _container.SpawnConfigurationChanged -= OnChanged; }
        private void OnChanged(SpawnConfiguration config) => _dirty = true;
        private void Update()
        {
            if (_spawner == null || !_spawner.IsSpawned || !_spawner.IsClient)
            {
                _wasSpawned = false;
                return;
            }
            if (!_wasSpawned) _dirty = true;
            _wasSpawned = true;
            if (!_dirty) return;
            _spawner.SubmitLoadout(_container.SpawnConfiguration);
            _dirty = false;
        }
    }
}
