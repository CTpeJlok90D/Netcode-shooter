using System.Threading.Tasks;
using System.Threading;
using UnityEngine;

namespace Core.Weapons
{
    public class PompReload : SimpleReload
    {
        public delegate void BulletInjectedListener();

        public event BulletInjectedListener BulletInjected;

        protected override async Task LoadAmmoAsync(int reloadVersion, CancellationToken token)
        {
            while (Clip.Ammo.Value < Clip.MaxAmmo && IsCurrentReload(reloadVersion))
            {
                await Awaitable.WaitForSecondsAsync(ReloadTime, token);
                if (token.IsCancellationRequested || !IsCurrentReload(reloadVersion))
                {
                    return;
                }

                if (IsOwner)
                {
                    Clip.Ammo.Value++;
                }
                BulletInjected?.Invoke();
            }
        }
    }
}
