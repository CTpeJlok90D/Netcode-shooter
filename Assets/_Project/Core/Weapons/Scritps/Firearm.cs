using Core.Items;
using Unity.Netcode;
using UnityEngine;
using Core.Characters;
using Core.Diagnostics;
using System;
using System.Threading;

namespace Core.Weapons
{
    [RequireComponent(typeof(Useble))]
    [RequireComponent(typeof(DestroyEvent))]
    public sealed class Firearm : NetworkBehaviour
    {
        [SerializeField] private string _weaponName;
        public string WeaponName => string.IsNullOrWhiteSpace(_weaponName) ? gameObject.name.Replace("(Clone)", "").Trim() : _weaponName;
        [field: SerializeField] public DestroyEvent DestroyEvent { get; private set; }
        [field: SerializeField] public Useble Useble { get; private set; }
        [field: SerializeField] public FirearmAttackPattern AttackPattern { get; private set; }
        [field: SerializeField] public Transform AttackPoint { get; private set; }
        [field: SerializeField] public float RateOfFire { get; private set; } = 3;
        [field: SerializeField] public BulletConfiguration BullectConfiguration { get; private set; }
        [field: SerializeField] public float MaxSpeedToAttack { get; private set; } = 3.5f;
        [field: SerializeField, Min(0.01f), Tooltip("Maximum reticle speed in screen heights per second.")]
        public float ReticleSpeed { get; private set; } = 4f;
        [field: SerializeField, Min(0f), Tooltip("Reticle smoothing time in seconds.")]
        public float ReticleInertia { get; private set; } = 0.08f;
        [field: SerializeField, Min(0f), Tooltip("Upward reticle kick after a shot, as a fraction of camera height (0.01 = 1%). Zero disables it. Returns using Reticle Inertia and Reticle Speed.")]
        public float ReticleKick { get; private set; } = 0f;


        private CancellationTokenSource _spawnLifetime;
        private uint _shotSequence;
        private uint _lastServerShot;
        public CancellationToken SpawnToken => _spawnLifetime?.Token ?? new CancellationToken(true);

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            EndSpawnLifetime();
            _spawnLifetime = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken, Application.exitCancellationToken);
            AttackPattern.ResetRuntimeState();
            _shotSequence = 0;
            _lastServerShot = 0;
            NetworkDiagnostics.Write(this, "weapon_spawn", $"weapon={WeaponName} ownerLocal={IsOwner}");
        }

        public override void OnNetworkDespawn()
        {
            NetworkDiagnostics.Write(this, "weapon_despawn", $"lastSent={_shotSequence} lastAccepted={_lastServerShot}");
            EndSpawnLifetime();
            _topdownCharacter = null;
            base.OnNetworkDespawn();
        }

        private void EndSpawnLifetime()
        {
            AttackPattern?.OnAttackStop();
            var lifetime = _spawnLifetime;
            _spawnLifetime = null;
            if (lifetime == null) return;
            lifetime.Cancel();
            lifetime.Dispose();
        }

        private TopdownCharacter _topdownCharacter;
        public TopdownCharacter TopdownCharacter 
        {
            get
            {
                ValidateTopdownCharacter();
                return _topdownCharacter;
            }
        }

        public event Action Attacked;

        public GameObject Owner => Useble.Owner;

        private void Awake()
        {
            AttackPattern = AttackPattern.Create(this);
            AttackPattern.Attacked += OnLocalAttacked;
        }
    
        private void ValidateTopdownCharacter()
        {
            if (_topdownCharacter != null && _topdownCharacter.gameObject == Owner)
            {
                return;
            }
            _topdownCharacter = null;
            if (Owner != null && Owner.TryGetComponent(out TopdownCharacter topdownCharacter))
            {
                _topdownCharacter = topdownCharacter;
            }
        }

        private void Update()
        {
            AttackPattern?.Bullet?.UpdateSpread(Time.deltaTime);
            if (IsSpawned && IsOwner) ValidateAttack();
        }

        private void ValidateAttack() 
        {
            if (AttackPattern == null || TopdownCharacter == null) 
            {
                return;
            }
            if ((AttackPattern.CanAttack == false || TopdownCharacter.Speed > MaxSpeedToAttack) && Useble.IsUsing)
            {
                StopAttack();
            }
        }

        private void OnEnable()
        {
            Useble.UsageHasStarted += OnUsageStart;
            Useble.UsageHasEnded += OnUsageEnd;
        }

        private void OnDisable()
        {
            AttackPattern?.OnAttackStop();
            Useble.UsageHasStarted -= OnUsageStart;
            Useble.UsageHasEnded -= OnUsageEnd;
        }

        public override void OnDestroy()
        {
            EndSpawnLifetime();
            if (AttackPattern != null) AttackPattern.Attacked -= OnLocalAttacked;
            AttackPattern?.Bullet?.Dispose();
            base.OnDestroy();
            Destroy(AttackPattern);
        }

        private void OnUsageStart() => StartAttack();
        private void StartAttack()
        {
            if (!Core.Matches.MatchSessionLink.AllowsCombat(NetworkManager)) return;
            if (!IsSpawned || !IsOwner || SpawnToken.IsCancellationRequested || TopdownCharacter == null || TopdownCharacter.Speed > MaxSpeedToAttack)
            {
                return;
            }
            
            AttackPattern.OnAttackStart();
        }

        private void OnUsageEnd() => StopAttack();
        private void StopAttack()
        {
            AttackPattern?.OnAttackStop();
        }

        private void OnLocalAttacked() => Attacked?.Invoke();

        public bool RequestShot()
        {
            if (!Core.Matches.MatchSessionLink.AllowsCombat(NetworkManager)) return false;
            var character = TopdownCharacter;
            if (!IsSpawned || !IsOwner || character == null || !character.IsSpawned || SpawnToken.IsCancellationRequested || !AttackPattern.CanAttack || character.Speed > MaxSpeedToAttack)
            {
                NetworkDiagnostics.Write(this, "shot_local_rejected", $"spawned={IsSpawned} ownerLocal={IsOwner} character={character != null} canAttack={AttackPattern?.CanAttack} speed={character?.Speed}");
                return false;
            }
            if (++_shotSequence == 0) ++_shotSequence;
            var pose = character.CaptureShotPose();
            NetworkDiagnostics.Write(this, "shot_request", FormattableString.Invariant(
                $"shot={_shotSequence} pose={pose.Sequence} position={NetworkDiagnostics.Vector(pose.Position)} muzzle={NetworkDiagnostics.Vector(BullectConfiguration.ShotPoint.position)} aim={NetworkDiagnostics.Vector(character.LookPoint)} speed={character.Speed:F3}"));
            LogAimPrediction(_shotSequence, character.LookPoint);
            if (!IsServer) AttackPattern.Bullet.RecordShot();
            Shoot_RPC(character.LookPoint, pose, _shotSequence);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void Shoot_RPC(Vector3 targetPoint, CharacterPose shotPose, uint shotId, RpcParams rpcParams = default)
        {
            if (!Core.Matches.MatchSessionLink.AllowsCombat(NetworkManager)) return;
            var character = TopdownCharacter;
            float senderSpeed = shotPose.Velocity.magnitude;
            if (!IsSpawned || !IsServer || character == null || !character.IsSpawned ||
                character.OwnerClientId != rpcParams.Receive.SenderClientId || SpawnToken.IsCancellationRequested ||
                !IsFinite(targetPoint.x) || !IsFinite(targetPoint.y) || !IsFinite(targetPoint.z) ||
                !shotPose.IsValid || !IsFinite(senderSpeed) || senderSpeed > MaxSpeedToAttack + 0.05f ||
                shotId == 0 || (_lastServerShot != 0 && unchecked((int)(shotId - _lastServerShot)) <= 0))
            {
                NetworkDiagnostics.Write(this, "shot_server_rejected", $"shot={shotId} sender={rpcParams.Receive.SenderClientId} character={character != null} characterOwner={character?.OwnerClientId} poseValid={shotPose.IsValid} speed={senderSpeed} previous={_lastServerShot}");
                return;
            }

            _lastServerShot = shotId;
            character.ApplyShotPose(shotPose);
            character.RefreshServerPose();
            // Make sure CharacterController colliders follow the replicated transforms before tracing.
            Physics.SyncTransforms();
            var bullet = AttackPattern.Bullet;
            NetworkDiagnostics.Write(this, "shot_server", FormattableString.Invariant(
                $"shot={shotId} requestedPose={shotPose.Sequence} appliedPose={character.LatestPose.Sequence} poseAge={character.PoseReceiveAge:F3} lag={NetworkManager.ServerTime.Time - shotPose.SentServerTime:F3} position={NetworkDiagnostics.Vector(character.transform.position)} muzzle={NetworkDiagnostics.Vector(BullectConfiguration.ShotPoint.position)} aim={NetworkDiagnostics.Vector(targetPoint)}"));
            var info = bullet.TraceServerShot(character.gameObject, senderSpeed, targetPoint, WeaponName, NetworkObjectId, shotId);
            if (!IsOwner) Attacked?.Invoke();
            bullet.PublishShot(info);
            NetworkObject hitNetworkObject = info.hittenObject != null ? info.hittenObject.GetComponentInParent<NetworkObject>() : null;
            bool hasNetworkHit = hitNetworkObject != null && hitNetworkObject.IsSpawned;
            if (hasNetworkHit) info.hitNetworkId = hitNetworkObject.NetworkObjectId;
            NetworkDiagnostics.Write(this, "shot_result_sent", $"shot={shotId} hit={(hasNetworkHit || info.hitHealth ? info.hitNetworkId.ToString() : "none")} health={info.hitHealth} end={NetworkDiagnostics.Vector(info.endPosition)}");
            ShotResult_RPC(shotId, info.startPosition, info.endPosition, info.hitHealth, info.hitNetworkId, hasNetworkHit,
                hasNetworkHit ? new NetworkObjectReference(hitNetworkObject) : default);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void LogAimPrediction(uint shotId, Vector3 targetPoint)
        {
            if (!AttackPattern.Bullet.TryGetPredictedImpact(targetPoint, out var hit)) return;
            var health = hit.collider.GetComponentInParent<Core.HealthSystem.Health>();
            var character = health != null ? health.GetComponent<TopdownCharacter>() : null;
            NetworkDiagnostics.Write(this, "aim_prediction", FormattableString.Invariant(
                $"shot={shotId} unspread=true target={(health != null ? health.NetworkObjectId.ToString() : "none")} collider={hit.collider.name} point={NetworkDiagnostics.Vector(hit.point)} targetPosition={NetworkDiagnostics.Vector(health != null ? health.transform.position : hit.point)} targetPose={character?.LatestPose.Sequence ?? 0} targetPoseAge={character?.PoseReceiveAge ?? 0:F3}"));
        }

        [Rpc(SendTo.NotServer)]
        private void ShotResult_RPC(uint shotId, Vector3 start, Vector3 end, bool hitHealth, ulong hitId, bool hasHit, NetworkObjectReference hitReference)
        {
            GameObject hit = null;
            if (hasHit && hitReference.TryGet(out var networkObject, NetworkManager)) hit = networkObject.gameObject;
            NetworkDiagnostics.Write(this, "shot_result_received", $"shot={shotId} hit={hitId} health={hitHealth} hasReference={hasHit} resolved={hit != null} end={NetworkDiagnostics.Vector(end)}");
            if (!IsOwner) Attacked?.Invoke();
            AttackPattern.Bullet.PublishShot(new ShotInfo { startPosition = start, endPosition = end, hittenObject = hit,
                hitHealth = hitHealth, hitNetworkId = hitId });
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            DestroyEvent ??= GetComponent<DestroyEvent>();
        }
#endif
    }
}
