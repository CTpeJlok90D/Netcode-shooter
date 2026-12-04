using Core.Diagnostics;
using System;
using System.Threading.Tasks;
using Core.PlayerSpawning;
using Core.Matches;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    public class SpawnLocalPlayerButton : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private TMP_Text _label;

        [Inject] private SpawnConfigurationContainer _container;
        [Inject] private MatchController _match;
        private bool _requestPending;

        private PlayerCharacterSpawner _playerSpawner;
        public bool IsRequestPending => _requestPending;

        [Inject]
        public void ZInit(PlayerCharacterSpawner playerSpawner)
        {
            _playerSpawner = playerSpawner;
        }

        private void OnEnable()
        {
            _button.onClick.AddListener(OnButtonClick);
            _button.interactable = true;
        }

        private void OnDisable()
        {
            _button.onClick.RemoveListener(OnButtonClick);
        }

        private void OnButtonClick() => AsyncDiagnostics.Observe(SpawnPlayer(), "SpawnLocalPlayerButton.SpawnPlayer");
        private void Update()
        {
            if (_match == null) return;
            double remaining = _match.RespawnSecondsRemaining;
            _button.interactable = !_requestPending && _match.CanManualSpawn;
            if (_label != null) _label.text = remaining > 0 ? $"Spawn ({Mathf.CeilToInt((float)remaining)})" : "Spawn";
        }
        public async Task SpawnPlayer()
        {
            if (_requestPending || !_match.CanManualSpawn) return;
            var token = Application.exitCancellationToken;
            try
            {
                _requestPending = true;
                _button.interactable = false;

                SpawnConfiguration config = _container.SpawnConfiguration;
                config.playerID = NetworkManager.Singleton.LocalClientId;
                _container.SpawnConfiguration = config;

                await _playerSpawner.SpawnLocalPlayer(_container.SpawnConfiguration);
            }
            catch (Exception e)
            {
                if (!token.IsCancellationRequested) Debug.LogException(e);
            }
            finally
            {
                _requestPending = false;
                if (!token.IsCancellationRequested && this != null && _button != null)
                    _button.interactable = _match.CanManualSpawn;
            }
        }
    }
}
