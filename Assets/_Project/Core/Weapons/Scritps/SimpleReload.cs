using Core.Diagnostics;
using System;
using System.Threading;
using System.Threading.Tasks;
using Core.Characters;
using Unity.Netcode;
using UnityEngine;

namespace Core.Weapons
{
    [RequireComponent(typeof(Clip))]
    public class SimpleReload : Reloadeble
    {
        [field: SerializeField] public Clip Clip { get; private set; }
        [field: SerializeField] public float ReloadTime { get; private set; }
        [field: SerializeField] public Firearm Firearm { get; private set; }
        [field: SerializeField] public SpeedModificator ReloadSpeedModifier { get; private set; } = new() 
        {
            AccelerationClamp = 2,
            MaxSpeedClamp = 1.5f,
        };

        public bool IsReloading { get; private set; }
        public TopdownCharacter Character => Firearm.TopdownCharacter;

        public override bool CanReload => Clip.Ammo.Value < Clip.MaxAmmo && IsReloading == false;
        public override bool NeedReload => Clip.Ammo.Value == 0;

        public override event ReloadStartedListener ReloadStarted;
        public override event ReloadStartedListener ReloadCompleted;
        public override event ReloadStartedListener ReloadCancelled;

        private TopdownCharacter _reloadingCharacter;
        private int _reloadVersion;
        private CancellationTokenSource _reloadLifetime;

        public override void Reload()
        {
            if (IsSpawned && IsOwner && CanReload && Character != null && !Character.IsSprinting)
            {
                ReloadRPC();
            }
        }

        protected virtual void OnEnable() 
        {
            Firearm.Attacked += OnAttacked;
        }
        protected virtual void OnDisable() 
        {
            Firearm.Attacked -= OnAttacked;
            ClearReloadState();
        }

        private void OnAttacked()
        {
            if (IsOwner) 
            {
                BrokeReload();
            }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
        private void ReloadRPC()
        {
            if (!IsSpawned || !isActiveAndEnabled || Application.exitCancellationToken.IsCancellationRequested || !CanReload)
            {
                return;
            }
            AsyncDiagnostics.Observe(ReloadTask(), "SimpleReload.ReloadTask");
        }

        public override void OnNetworkDespawn()
        {
            ClearReloadState();
            base.OnNetworkDespawn();
        }

        private async Task ReloadTask()
        {
            int reloadVersion = ++_reloadVersion;
            IsReloading = true;
            _reloadLifetime = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken, Application.exitCancellationToken);
            var token = _reloadLifetime.Token;
            try
            {
                if (IsOwner)
                {
                    _reloadingCharacter = Character;
                    _reloadingCharacter.SprintStarted += BrokeReload;
                    _reloadingCharacter.SpeedModificators.Add(ReloadSpeedModifier);
                }

                ReloadStarted?.Invoke();
                if (!IsCurrentReload(reloadVersion))
                {
                    return;
                }

                await LoadAmmoAsync(reloadVersion, token);
                if (!token.IsCancellationRequested && IsCurrentReload(reloadVersion))
                {
                    ClearReloadState();
                    ReloadCompleted?.Invoke();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                if (IsCurrentReload(reloadVersion)) ClearReloadState();
            }
            catch (Exception e)
            {
                if (IsCurrentReload(reloadVersion))
                {
                    ClearReloadState();
                }
                Debug.LogException(e);
            }
        }

        protected virtual async Task LoadAmmoAsync(int reloadVersion, CancellationToken token)
        {
            if (IsOwner)
            {
                Clip.Ammo.Value = 0;
            }

            await Awaitable.WaitForSecondsAsync(ReloadTime, token);
            if (!token.IsCancellationRequested && IsCurrentReload(reloadVersion) && IsOwner)
            {
                Clip.Ammo.Value = Clip.MaxAmmo;
            }
        }

        protected bool IsCurrentReload(int reloadVersion) =>
            IsReloading && _reloadVersion == reloadVersion;

        public override void BrokeReload()
        {
            if (IsSpawned && IsOwner && IsReloading)
            {
                CancelReloadRPC();
            }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
        private void CancelReloadRPC()
        {
            if (!IsReloading)
            {
                return;
            }

            ClearReloadState();
            ReloadCancelled?.Invoke();
        }

        private void ClearReloadState()
        {
            IsReloading = false;
            ++_reloadVersion;
            var lifetime = _reloadLifetime;
            _reloadLifetime = null;
            if (lifetime != null)
            {
                lifetime.Cancel();
                lifetime.Dispose();
            }
            if (_reloadingCharacter == null)
            {
                _reloadingCharacter = null;
                return;
            }

            _reloadingCharacter.SprintStarted -= BrokeReload;
            if (_reloadingCharacter.IsSpawned && _reloadingCharacter.IsOwner)
            {
                _reloadingCharacter.SpeedModificators.Remove(ReloadSpeedModifier);
            }
            _reloadingCharacter = null;
        }
    }
}
