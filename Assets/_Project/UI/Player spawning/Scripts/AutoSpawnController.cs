using System;
using System.Threading.Tasks;
using Core.Diagnostics;
using Core.Matches;
using Core.PlayerSpawning;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace UI.PlayerSpawning
{
    public sealed class AutoSpawnController : MonoBehaviour
    {
        [SerializeField] private SpawnLocalPlayerButton _spawnButton;
        [SerializeField] private Image _fillImage;
        [SerializeField, Min(0.01f)] private float _autoSpawnSeconds = 17f;
        [SerializeField, Min(0.01f)] private float _fillSeconds = 10f;

        [Inject] private MatchController _match;
        [Inject] private PlayerCharacterSpawner _spawner;

        private double _deadline;
        private double _retryAt;
        private int _version;
        private bool _running;
        private bool _autoSpawnRequested;

        private void Awake() => SetFill(0f);
        private void OnEnable() => ResetTimer();
        private void OnDisable() => ResetTimer();

        private void Update()
        {
            // This controller lives outside the tabs and death/weapon UI groups.
            // Closing a tab or opening Esc must not restart the countdown.
            if (_match == null || _spawner == null || !_match.IsSpawned || !_spawner.IsSpawned ||
                !_spawner.IsClient || _spawner.LocalPlayerCharacter != null || _spawner.IsPostDeathUiDelayed ||
                !(_match.CanManualSpawn || _match.IsRespawnOffered))
            {
                ResetTimer();
                return;
            }

            double now = Time.unscaledTimeAsDouble;
            if (!_running)
            {
                _running = true;
                _deadline = now + _autoSpawnSeconds;
            }

            double remaining = Math.Max(0, _deadline - now);
            double fillDuration = Math.Max(0.01d, Math.Min(_fillSeconds, _autoSpawnSeconds));
            SetFill(Mathf.Clamp01(1f - (float)(remaining / fillDuration)));

            if (remaining > 0 || _autoSpawnRequested || _spawnButton.IsRequestPending ||
                now < _retryAt || !_match.CanManualSpawn) return;

            _autoSpawnRequested = true;
            AsyncDiagnostics.Observe(SpawnAutomatically(_version), "AutoSpawnController.SpawnPlayer");
        }

        private async Task SpawnAutomatically(int version)
        {
            try
            {
                // Use the manual button's current loadout and its existing request
                // guard. The server still validates the normal spawn request.
                await _spawnButton.SpawnPlayer();
            }
            finally
            {
                if (this != null && version == _version)
                {
                    _autoSpawnRequested = false;
                    _retryAt = Time.unscaledTimeAsDouble + 1d;
                }
            }
        }

        private void ResetTimer()
        {
            if (_running || _autoSpawnRequested) ++_version;
            _running = false;
            _autoSpawnRequested = false;
            _deadline = 0;
            _retryAt = 0;
            SetFill(0f);
        }

        private void SetFill(float value)
        {
            if (_fillImage != null && _fillImage.fillAmount != value)
                _fillImage.fillAmount = value;
        }
    }
}
