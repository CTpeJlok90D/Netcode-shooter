using System;
using System.Threading.Tasks;
using Core.HealthSystem;
using Core.Diagnostics;
using UnityEngine;


namespace Core.Weapons
{
    public sealed class Bullet : IDisposable
    {
        public delegate void ShotListener(ShotInfo info);
        public event ShotListener Shot;

        private BulletConfiguration _configuration;
        private float _bulletNumber;
        private bool _isDestroyed;

        public float GetSpreadRange(float senderSpeed, Vector3 targetPoint)
        {
            float speedSpread = _configuration.SpreadPerSpeed.Evaluate(senderSpeed);
            float spraySpread = _configuration.SpreadPerSpray.Evaluate(_bulletNumber);
            float distance = Vector3.Distance(_configuration.ShotPoint.position, targetPoint);
            float distanceMultiplier = _configuration.SpreadPerDistance.Evaluate(distance);
            return (_configuration.BaseSpread + (speedSpread + spraySpread) / 2f) * distanceMultiplier;
        }

        public Bullet(BulletConfiguration configuration)
        {
            _configuration = configuration;
        }

        public void Dispose()
        {
            _isDestroyed = true;
            Shot = null;
        }

        public void ResetSpread() => _bulletNumber = 0;

        public void UpdateSpread(float deltaTime)
        {
            if (!_isDestroyed)
                _bulletNumber = Mathf.Max(0, _bulletNumber - _configuration.SpraySpreadFallRate * deltaTime);
        }

        public void RecordShot() => _bulletNumber++;
        public void PublishShot(ShotInfo info) => Shot?.Invoke(info);

        // Only the server calls this method; no client-supplied damage or hit target.
        public ShotInfo TraceServerShot(GameObject sender, float senderSpeed, Vector3 targetPoint, string weaponName, ulong weaponNetworkId = 0, uint shotId = 0)
        {
            float spread = Mathf.Max(0, GetSpreadRange(senderSpeed, targetPoint));
            Vector3 offset = new(UnityEngine.Random.Range(-spread, spread), UnityEngine.Random.Range(-spread, spread), UnityEngine.Random.Range(-spread, spread));
            Ray ray = CreateShotRay(targetPoint + offset);
            float maxDistance = _configuration.MaxTravelDistance;
            ShotInfo info = new() { startPosition = ray.origin, endPosition = ray.GetPoint(maxDistance) };
            RecordShot();
            if (!TryTraceShot(ray, out RaycastHit hit, sender))
            {
                NetworkDiagnostics.Write(sender.GetComponent<Core.Characters.TopdownCharacter>(), "shot_miss", FormattableString.Invariant(
                    $"weapon={weaponNetworkId} shot={shotId} spread={spread:F3} origin={NetworkDiagnostics.Vector(ray.origin)} end={NetworkDiagnostics.Vector(info.endPosition)}"));
                return info;
            }

            info.hittenObject = hit.collider.gameObject;
            info.endPosition = hit.point;
            var health = hit.collider.GetComponentInParent<Health>();
            if (health != null && health.IsSpawned)
            {
                // Preserve the actual Health object for hit audio and the network reference.
                info.hittenObject = health.gameObject;
                info.hitHealth = true;
                info.hitNetworkId = health.NetworkObjectId;
                float damage = _configuration.Damage * _configuration.DamageMultiplyPerDistance.Evaluate(hit.distance);
                float delay = hit.distance / Mathf.Max(_configuration.Speed, 0.001f);
                NetworkDiagnostics.Write(health, "hit_scheduled", FormattableString.Invariant(
                    $"weapon={weaponNetworkId} shot={shotId} shooter={sender.GetComponent<Unity.Netcode.NetworkObject>().OwnerClientId} damage={damage:F3} distance={hit.distance:F3} delay={delay:F3} targetPosition={NetworkDiagnostics.Vector(health.transform.position)} poseAge={health.GetComponent<Core.Characters.TopdownCharacter>()?.PoseReceiveAge ?? 0:F3}"));
                AsyncDiagnostics.Observe(ApplyDamageAfterFlight(health, new DamageInfo(sender, damage, weaponName, weaponNetworkId, shotId), delay),
                    $"Bullet flight weapon={weaponNetworkId} shot={shotId}");
            }
            else NetworkDiagnostics.Write(sender.GetComponent<Core.Characters.TopdownCharacter>(), "shot_blocked",
                $"weapon={weaponNetworkId} shot={shotId} collider={hit.collider.name} layer={hit.collider.gameObject.layer} trigger={hit.collider.isTrigger} point={NetworkDiagnostics.Vector(hit.point)}");
            return info;
        }

        private static async Task ApplyDamageAfterFlight(Health health, DamageInfo info, float delay)
        {
            var token = Application.exitCancellationToken;
            uint targetLife = health.SpawnRevision;
            var manager = health.NetworkManager;
            try
            {
                if (delay > 0) await Awaitable.WaitForSecondsAsync(delay, token);
                if (!token.IsCancellationRequested && health != null && health.IsSpawned && health.IsServer &&
                    health.NetworkManager == manager && health.SpawnRevision == targetLife)
                    health.DealDamage(info);
                else NetworkDiagnostics.Write(health, "damage_skipped", $"weapon={info.WeaponNetworkId} shot={info.ShotId} reason=target_despawned_or_session_changed");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception e) { Debug.LogException(e); }
        }

        public bool TryGetPredictedImpact(Vector3 targetPoint, out RaycastHit hit) =>
            TryTraceShot(CreateShotRay(targetPoint), out hit, _configuration.ShotPoint.GetComponentInParent<Core.Characters.TopdownCharacter>()?.gameObject);

        private Ray CreateShotRay(Vector3 aimPoint)
        {
            Vector3 origin = _configuration.ShotPoint.position;
            return new Ray(origin, (aimPoint - origin).normalized);
        }

        private bool TryTraceShot(Ray ray, out RaycastHit hit, GameObject sender)
        {
            hit = default;
            float nearest = float.PositiveInfinity;
            foreach (var candidate in Physics.RaycastAll(ray, _configuration.MaxTravelDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.UseGlobal))
            {
                if (sender != null && candidate.collider.transform.IsChildOf(sender.transform)) continue;
                if (candidate.distance >= nearest) continue;
                nearest = candidate.distance;
                hit = candidate;
            }
            return hit.collider != null;
        }

    }

    public struct ShotInfo
    {
        public Vector3 startPosition;
        public Vector3 endPosition;
        public GameObject hittenObject;
        // A fatal hit can despawn its target before the shot result reaches observers.
        public bool hitHealth;
        public ulong hitNetworkId;
    }
}
