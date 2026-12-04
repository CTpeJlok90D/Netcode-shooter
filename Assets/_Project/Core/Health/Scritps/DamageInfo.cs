using System;
using Unity.Netcode;
using UnityEngine;

namespace Core.HealthSystem
{
    public enum DeathCause : byte
    {
        Standard,
        VoluntaryFall
    }

    [Serializable]
    public struct DamageInfo
    {
        public GameObject Sender;
        public float Count;
        public ulong? SenderClientId { get; }
        public string WeaponName { get; }
        public ulong WeaponNetworkId { get; }
        public uint ShotId { get; }
        public DeathCause Cause { get; }
        public bool CountsTowardsScore => Cause != DeathCause.VoluntaryFall;

        public DamageInfo(GameObject sender, float count, string weaponName = null, ulong weaponNetworkId = 0, uint shotId = 0,
            DeathCause cause = DeathCause.Standard)
        {
            Sender = sender;
            Count = count;
            WeaponName = weaponName;
            WeaponNetworkId = weaponNetworkId;
            ShotId = shotId;
            Cause = cause;
            SenderClientId = sender != null && sender.TryGetComponent(out NetworkObject networkObject)
                ? networkObject.OwnerClientId
                : null;
        }
    }
}
