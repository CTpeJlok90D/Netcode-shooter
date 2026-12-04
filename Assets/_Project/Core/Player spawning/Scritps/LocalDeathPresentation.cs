using System.Collections;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Core.PlayerSpawning
{
    // Local presentation outlives the network character. Death/despawn and the
    // server's respawn timer continue normally while this camera shot is held.
    public sealed class LocalDeathPresentation : MonoBehaviour
    {
        [SerializeField] private CinemachineBrain _brain;
        [SerializeField] private CinemachineCamera _menuCamera;
        [SerializeField, Min(0f)] private float _holdSeconds = 2f;
        [SerializeField, Min(0.01f)] private float _returnSeconds = 1f;

        private CinemachineCamera _snapshot;
        private Coroutine _sequence;
        private int _overrideId = -1;

        public bool IsPostDeathUiDelayed { get; private set; }

        public void BeginDeath()
        {
            Cancel();
            if (!isActiveAndEnabled) return;
            IsPostDeathUiDelayed = true;

            Camera output = _brain != null ? _brain.OutputCamera : null;
            if (output != null)
            {
                var shot = new GameObject("Local death camera");
                shot.SetActive(false);
                SceneManager.MoveGameObjectToScene(shot, gameObject.scene);
                shot.transform.SetPositionAndRotation(output.transform.position, output.transform.rotation);
                _snapshot = shot.AddComponent<CinemachineCamera>();
                _snapshot.Priority = int.MinValue;
                _snapshot.OutputChannel = _menuCamera != null ? _menuCamera.OutputChannel : OutputChannels.Default;
                _snapshot.Lens = LensSettings.FromCamera(output);
                shot.SetActive(true);
                _snapshot.ForceCameraPosition(output.transform.position, output.transform.rotation);
                _overrideId = _brain.SetCameraOverride(-1, int.MaxValue, null, _snapshot, 1f, Time.unscaledDeltaTime);
            }
            _sequence = StartCoroutine(ShowDeath());
        }

        private IEnumerator ShowDeath()
        {
            yield return new WaitForSecondsRealtime(_holdSeconds);
            IsPostDeathUiDelayed = false;

            // Existing UI visibility controllers run in Update. Let them show
            // the mode's UI and render a frame before starting the camera move.
            yield return null;
            yield return null;

            if (_brain != null && _snapshot != null && _menuCamera != null)
            {
                float duration = Mathf.Max(0.01f, _returnSeconds);
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    float weight = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                    _overrideId = _brain.SetCameraOverride(_overrideId, int.MaxValue,
                        _snapshot, _menuCamera, weight, Time.unscaledDeltaTime);
                    yield return null;
                    elapsed += Time.unscaledDeltaTime;
                }
                _brain.SetCameraOverride(_overrideId, int.MaxValue,
                    _snapshot, _menuCamera, 1f, Time.unscaledDeltaTime);
                yield return null;
            }

            _sequence = null;
            ReleaseCamera();
        }

        public void Cancel()
        {
            if (_sequence != null) StopCoroutine(_sequence);
            _sequence = null;
            IsPostDeathUiDelayed = false;
            ReleaseCamera();
        }

        private void ReleaseCamera()
        {
            if (_brain != null && _overrideId >= 0) _brain.ReleaseCameraOverride(_overrideId);
            _overrideId = -1;
            if (_snapshot != null)
            {
                _snapshot.gameObject.SetActive(false);
                Destroy(_snapshot.gameObject);
            }
            _snapshot = null;
        }

        private void OnDisable() => Cancel();
    }
}
