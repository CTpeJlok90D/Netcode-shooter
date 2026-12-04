using System;
using Core.Diagnostics;
using Core.Matches;
using Unity.Netcode;
using Unity.Netcode.Custom;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace Core.HealthSystem
{
    public class Health : NetworkBehaviour
    {
        private const double VoluntaryDeathDelay = 3d;
        [field: SerializeField] public float Max { get; private set; } = 100;
        private NetVariable<float> _value;
        private bool _isDead;
        private bool _deathNotified;
        private double _nextDiagnosticSample;
        private double _voluntaryDeathAt;
        private bool _voluntaryDeathRequestPending;
        public uint SpawnRevision { get; private set; }
        public DamageInfo LastDamageInfo { get; private set; }

        public bool IsVoluntaryDeathPending => IsSpawned && !_isDead &&
            (_voluntaryDeathRequestPending || _voluntaryDeathAt > 0);
        public bool CanRequestVoluntaryDeath => IsSpawned && IsOwner && !_isDead && Value > 0 &&
            !IsVoluntaryDeathPending && MatchSessionLink.AllowsCombat(NetworkManager);
        public double VoluntaryDeathSecondsRemaining => !IsSpawned || !IsOwner ? 0 :
            _voluntaryDeathRequestPending ? VoluntaryDeathDelay :
            _voluntaryDeathAt > 0 ? Math.Max(0, _voluntaryDeathAt - NetworkManager.ServerTime.Time) : 0;

        public float Value
        {
            get
            {
                return _isDead ? 0f : _value.Value;
            }
            private set
            {
                _value.Value = Mathf.Clamp(value, 0, Max);
            }
        }

        public delegate void DeathListener();
        public event DeathListener Death;
        public static event Action<Health, DamageInfo> ServerDeath;
        public event NetworkVariable<float>.OnValueChangedDelegate Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ServerDeath = null;
        }

        private void Awake()
        {
            _value = new NetVariable<float>(Max);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            SpawnRevision++;
            _isDead = false;
            _deathNotified = false;
            LastDamageInfo = default;
            _nextDiagnosticSample = 0;
            _voluntaryDeathAt = 0;
            _voluntaryDeathRequestPending = false;
            if (IsServer) Value = Max;
            NetworkDiagnostics.Write(this, "health_spawn", $"hp={Value} max={Max} life={SpawnRevision}");
        }

        public override void OnNetworkDespawn()
        {
            _voluntaryDeathAt = 0;
            _voluntaryDeathRequestPending = false;
            NetworkDiagnostics.Write(this, "health_despawn", $"hp={Value} dead={_isDead} life={SpawnRevision}");
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (IsSpawned && IsServer && _voluntaryDeathAt > 0)
            {
                if (!MatchSessionLink.AllowsCombat(NetworkManager))
                {
                    _voluntaryDeathAt = 0;
                    VoluntaryDeathScheduledRpc(0);
                }
                else if (NetworkManager.ServerTime.Time >= _voluntaryDeathAt)
                {
                    Kill(new DamageInfo(null, Value, cause: DeathCause.VoluntaryFall));
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!IsSpawned || Time.realtimeSinceStartupAsDouble < _nextDiagnosticSample) return;
            _nextDiagnosticSample = Time.realtimeSinceStartupAsDouble + 1;
            NetworkDiagnostics.Write(this, "health_sample", $"hp={Value} dead={_isDead} life={SpawnRevision}");
#endif
        }

        public void RequestVoluntaryDeath()
        {
            if (!CanRequestVoluntaryDeath) return;
            _voluntaryDeathRequestPending = true;
            RequestVoluntaryDeathRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestVoluntaryDeathRpc()
        {
            if (!IsSpawned || !IsServer || _isDead || Value <= 0 ||
                !TryGetComponent<Core.Characters.TopdownCharacter>(out _) ||
                !MatchSessionLink.AllowsCombat(NetworkManager))
            {
                VoluntaryDeathScheduledRpc(0);
                return;
            }
            // Repeated requests cannot restart or shorten this life's countdown.
            if (_voluntaryDeathAt <= 0)
                _voluntaryDeathAt = NetworkManager.ServerTime.Time + VoluntaryDeathDelay;
            VoluntaryDeathScheduledRpc(_voluntaryDeathAt);
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void VoluntaryDeathScheduledRpc(double deadline)
        {
            _voluntaryDeathRequestPending = false;
            _voluntaryDeathAt = deadline;
        }

        public void DealDamage(DamageInfo info)
        {
            if (!MatchSessionLink.AllowsCombat(NetworkManager)) return;
            if (!IsSpawned || _isDead || !IsServer || float.IsNaN(info.Count) || float.IsInfinity(info.Count) || info.Count <= 0)
            {
                NetworkDiagnostics.Write(this, "damage_rejected", $"weapon={info.WeaponNetworkId} shot={info.ShotId} damage={info.Count} spawned={IsSpawned} server={IsServer} dead={_isDead}");
                return;
            }

            var match = MatchSessionLink.For(NetworkManager);
            if (TryGetComponent<Core.Characters.TopdownCharacter>(out _) && match != null &&
                !match.CanDamagePlayer(info.SenderClientId, OwnerClientId))
            {
                NetworkDiagnostics.Write(this, "damage_rejected", $"reason=friendly_fire weapon={info.WeaponNetworkId} shot={info.ShotId} shooter={info.SenderClientId}");
                return;
            }

            LastDamageInfo = info;
            NetworkDiagnostics.Write(this, "damage_applied", FormattableString.Invariant(
                $"weapon={info.WeaponNetworkId} shot={info.ShotId} shooter={info.SenderClientId} damage={info.Count:F3} before={Value:F3} after={Mathf.Max(0, Value - info.Count):F3}"));
            
            float remaining = _value.Value - info.Count;
            if (remaining <= 0)
            {
                Kill(info);
                return;
            }

            Value = remaining;
        }

        private void OnEnable()
        {
            _value.ValueChanged += OnValueChange;
        }

        private void OnDisable()
        {
            _value.ValueChanged -= OnValueChange;
        }

        private void OnValueChange(float previousValue, float newValue)
        {
            NetworkDiagnostics.Write(this, "health_changed", $"before={previousValue} after={newValue}");
            Changed?.Invoke(previousValue, Value);
        }

        public void Kill() => Kill(default);

        private void Kill(DamageInfo fatalDamage)
        {
            if (!MatchSessionLink.AllowsCombat(NetworkManager)) return;
            if (!IsSpawned || !IsServer || _isDead)
            {
                return;
            }

            _isDead = true;
            _voluntaryDeathAt = 0;
            _voluntaryDeathRequestPending = false;
            Value = 0;
            LastDamageInfo = fatalDamage;
            NetworkDiagnostics.Write(this, "death_server", $"weapon={fatalDamage.WeaponNetworkId} shot={fatalDamage.ShotId} shooter={fatalDamage.SenderClientId}");
            ServerDeath?.Invoke(this, fatalDamage);
            NetworkObject sender = fatalDamage.Sender != null ? fatalDamage.Sender.GetComponent<NetworkObject>() : null;
            bool hasSender = sender != null && sender.IsSpawned;
            Death_RPC(hasSender, hasSender ? new NetworkObjectReference(sender) : default, fatalDamage.Count,
                fatalDamage.WeaponNetworkId, fatalDamage.ShotId, fatalDamage.Cause);
            NetworkObject.Despawn(true);
        }

        [Rpc(SendTo.Everyone)]
        private void Death_RPC(bool hasSender, NetworkObjectReference senderReference, float damage, ulong weaponId, uint shotId,
            DeathCause cause)
        {
            if (_deathNotified) return;
            _deathNotified = true;
            _voluntaryDeathAt = 0;
            _voluntaryDeathRequestPending = false;
            if (!IsServer)
            {
                float previous = Value;
                // A zero-HP variable delta can be discarded when Despawn follows in the same tick.
                // Apply the death state locally before notifying HUD/animation listeners.
                _isDead = true;
                GameObject sender = null;
                if (hasSender && senderReference.TryGet(out var networkObject, NetworkManager)) sender = networkObject.gameObject;
                LastDamageInfo = new DamageInfo(sender, damage, weaponNetworkId: weaponId, shotId: shotId, cause: cause);
                if (previous != 0) Changed?.Invoke(previous, 0);
            }
            NetworkDiagnostics.Write(this, "death_received", $"weapon={weaponId} shot={shotId} hp={Value}");
            Death?.Invoke();
        }

#if UNITY_EDITOR
        [CustomEditor(typeof(Health))]
        private class CEditor : Editor
        {
            private Health Health => target as Health;

            public override void OnInspectorGUI()
            {
                base.OnInspectorGUI();
                if (Health.NetworkManager != null && Health.NetworkManager.IsServer && GUILayout.Button("Kill"))
                {
                    Health.Kill();
                }
            }
        }
#endif
    }
}
