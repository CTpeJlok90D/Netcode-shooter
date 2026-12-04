using Core.Diagnostics;
using System;
using System.Threading.Tasks;
using Core.ObjectPulling;
using Core.Weapons;
using UnityEngine;

namespace View.Weapons.Tracer
{
    public class TracerSpawner : MonoBehaviour
    {
        [SerializeField] private SmartGameObject _tracer_PREFAB;
        [SerializeField] private ShotSmokeTrail _smokeTrailPrefab;
        [SerializeField] private WeaponLocalReference _weaponLocalReference;

        private SmartGameObjectPull _objectPull;
        private bool _isDestroyed;

        public Firearm Firearm => _weaponLocalReference.Value;
        public BulletConfiguration BulletConfiguration => Firearm.BullectConfiguration;

        private void Awake()
        {
            _objectPull = new(_tracer_PREFAB);
        }

        private void OnEnable()
        {
            _weaponLocalReference.Shot += OnShot;
        }   

        private void OnDisable()
        {
            _weaponLocalReference.Shot -= OnShot;
        }

        private void OnDestroy()
        {
            _isDestroyed = true;
            _objectPull.Clear();
        }

        private void OnShot(ShotInfo info)
        {
            if (_smokeTrailPrefab != null)
            {
                // The smoke owns its lifetime, independently of the weapon view and its tracer pool.
                ShotSmokeTrail smoke = Instantiate(_smokeTrailPrefab, info.startPosition, Quaternion.identity);
                smoke.Initialize(info.startPosition, info.endPosition);
            }
            AsyncDiagnostics.Observe(TracerAnimation(BulletConfiguration, info), "TracerSpawner.TracerAnimation");
        }

        private async Task TracerAnimation(BulletConfiguration bulletConfiguration, ShotInfo info)
        {
            using var lifetime = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken, Application.exitCancellationToken);
            var token = lifetime.Token;
            try
            {
                SmartGameObject instance = _objectPull.Instantiate();
                Vector3 startPosition = info.startPosition;
                Vector3 endPoint = info.endPosition;

                instance.transform.position = startPosition;

                float flyTime = Vector3.Distance(endPoint, startPosition) / bulletConfiguration.Speed;

                for (float time = 0; time < flyTime; time += Time.deltaTime)
                {
                    float t = time/flyTime;
                    Vector3 position = Vector3.Lerp(startPosition, endPoint, t);
                    instance.transform.position = position;
                    await Awaitable.NextFrameAsync(token);
                    if (token.IsCancellationRequested) return;
                    if (instance == null) return;
                    if (_isDestroyed)
                    {
                        return;
                    }
                }

                instance.BackToThePull();
                return;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
