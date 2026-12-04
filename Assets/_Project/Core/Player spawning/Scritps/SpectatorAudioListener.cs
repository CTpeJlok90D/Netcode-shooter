using Unity.Netcode;
using UnityEngine;

namespace Core.PlayerSpawning
{
    [RequireComponent(typeof(AudioListener))]
    public class SpectatorAudioListener : MonoBehaviour
    {
        [SerializeField] private PlayerCharacterSpawner _playerSpawner;

        private AudioListener _spectatorListener;
        private NetworkObject _character;
        private AudioListener _characterListener;

        private void Awake()
        {
            _spectatorListener = GetComponent<AudioListener>();
        }

        private void OnEnable()
        {
            if (_playerSpawner != null)
                _playerSpawner.PlayerSpawned += OnPlayerSpawned;

            RefreshListeners();
        }

        private void OnDisable()
        {
            if (_playerSpawner != null)
                _playerSpawner.PlayerSpawned -= OnPlayerSpawned;

            if (_characterListener != null)
                _characterListener.enabled = false;

            _character = null;
            _characterListener = null;

            if (_spectatorListener != null)
                _spectatorListener.enabled = true;
        }

        private void OnPlayerSpawned(SpawnConfiguration configuration)
        {
            RefreshListeners();
        }

        private void LateUpdate()
        {
            // Also handle despawn, loss of ownership and disconnect without relying on a spawn callback.
            RefreshListeners();
        }

        private void RefreshListeners()
        {
            var character = _playerSpawner != null ? _playerSpawner.LocalPlayerCharacter : null;
            if (character != null && (!character.IsSpawned || !character.IsOwner))
                character = null;

            if (!ReferenceEquals(_character, character))
            {
                if (_characterListener != null)
                    _characterListener.enabled = false;

                _character = character;
                _characterListener = character != null
                    ? character.GetComponentInChildren<AudioListener>(true)
                    : null;
            }

            bool useCharacterListener = _characterListener != null && _characterListener.gameObject.activeInHierarchy;
            if (useCharacterListener)
            {
                // Always disable the old listener before enabling the new one.
                if (_spectatorListener.enabled)
                    _spectatorListener.enabled = false;
                if (!_characterListener.enabled)
                    _characterListener.enabled = true;
            }
            else
            {
                if (_characterListener != null && _characterListener.enabled)
                    _characterListener.enabled = false;
                if (!_spectatorListener.enabled)
                    _spectatorListener.enabled = true;
            }
        }
    }
}
