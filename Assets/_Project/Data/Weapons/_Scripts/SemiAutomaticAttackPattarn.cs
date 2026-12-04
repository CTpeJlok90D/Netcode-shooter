using Core.Diagnostics;
using System;
using System.Threading.Tasks;
using Core.Weapons;
using UnityEngine;

namespace Data.Weapons
{
    [CreateAssetMenu(fileName = "New semi automatic attack pattern", menuName = "Game/Weapons/Attack patterns/Semi automatic")]
    public class SemiAutomaticAttackPattern : FirearmAttackPattern
    {
        private bool _isStoppedByDelay;
        private int _delayVersion;
        private Reloadeble _reloadeble;

        public override bool CanAttack => (_reloadeble == null || _reloadeble.NeedReload == false) && _isStoppedByDelay == false;
        public override event Action Attacked;
        public override event Action DryFire;

        public override void AfterInit()
        {
            _reloadeble = Firearm.GetComponent<Reloadeble>();
            Bullet = new(Firearm.BullectConfiguration);
        }

        public override void OnAttackStart()
        {
            if (CanAttack == false)
            {
                if (_reloadeble != null && _reloadeble.NeedReload) 
                {
                    DryFire?.Invoke();
                }
                return;
            }

            if (!Firearm.RequestShot()) return;
            Attacked?.Invoke();
            AsyncDiagnostics.Observe(DelayBetweenAttacks(), "SemiAutomaticAttackPattern.DelayBetweenAttacks");
        }

        public override void ResetRuntimeState()
        {
            base.ResetRuntimeState();
            ++_delayVersion;
            _isStoppedByDelay = false;
        }

        private async Task DelayBetweenAttacks()
        {
            var token = Firearm.SpawnToken;
            int version = ++_delayVersion;
            try 
            {
                _isStoppedByDelay = true;
                float delay = 1 / Firearm.RateOfFire;
                await Awaitable.WaitForSecondsAsync(delay, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception e) 
            {
                Debug.LogException(e);
            }
            finally
            {
                if (version == _delayVersion) _isStoppedByDelay = false;
            }
        }
    }
}
