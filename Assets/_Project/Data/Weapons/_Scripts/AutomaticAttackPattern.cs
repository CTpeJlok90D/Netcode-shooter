using Core.Diagnostics;
using System;
using System.Threading.Tasks;
using Core.Weapons;
using Unity.Netcode;
using UnityEngine;

namespace Data.Weapons
{
    [CreateAssetMenu(fileName = "New automatic attack pattern", menuName = "Game/Weapons/Attack patterns/Automatic")]
    public class AutomaticAttackPattern : FirearmAttackPattern
    {
        private Reloadeble _reloadeble;
        private bool _isAttacking;
        private bool _attackDelay;
        private int _attackVersion;

        public override bool CanAttack => _reloadeble == null || _reloadeble.NeedReload == false;
        public override event Action Attacked;
        public override event Action DryFire;

        public override void AfterInit()
        {
            _reloadeble = Firearm.GetComponent<Reloadeble>();
            Bullet = new(Firearm.BullectConfiguration);
        }

        public override void OnAttackStart()
        {
            if (_reloadeble != null && _reloadeble.NeedReload)
            {
                DryFire?.Invoke();
                return;
            }

            _isAttacking = true;
            if (!_attackDelay)
                AsyncDiagnostics.Observe(Attack(), "AutomaticAttackPattern.Attack");
        }

        private async Task Attack()
        {
            var token = Firearm.SpawnToken;
            int version = ++_attackVersion;
            _attackDelay = true;
            try
            {
                float delayBetweenShots = 1 / Firearm.RateOfFire;
                while (_isAttacking && !token.IsCancellationRequested && CanAttack && Firearm.TopdownCharacter != null)
                {
                    if (!Firearm.RequestShot()) break;
                    Attacked?.Invoke();
                    await Awaitable.WaitForSecondsAsync(delayBetweenShots, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                if (version == _attackVersion) _attackDelay = false;
            }
        }

        public override void OnAttackStop()
        {
            _isAttacking = false;
        }

        public override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            ++_attackVersion;
            _attackDelay = false;
        }

        private void OnDestroy()
        {
            _isAttacking = false;
        }
    }
}
