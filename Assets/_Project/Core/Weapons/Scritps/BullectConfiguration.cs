using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace Core.Weapons
{
    [Serializable]
    public record BulletConfiguration
    {
        public Transform ShotPoint;
        public float Damage;
        public AnimationCurve DamageMultiplyPerDistance;
        [FormerlySerializedAs("MaxDistance")]
        [Min(0.1f)]
        public float AimCameraDistance = 15f;
        [Min(0f)]
        public float MaxTravelDistance = 30f;
        public float Speed;
        [Min(0f), Tooltip("Base spread, added to the speed and spray spread before applying the distance multiplier.")]
        public float BaseSpread = 0.1f;
        public AnimationCurve SpreadPerSpeed;
        public AnimationCurve SpreadPerSpray;
        [Tooltip("Multiplier for the total spread, including Base Spread, at the distance from the shot point to the aim point, in meters.")]
        public AnimationCurve SpreadPerDistance;
        public float SpraySpreadFallRate = 2f;
    }
}
