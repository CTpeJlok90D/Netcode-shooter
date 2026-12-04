using Core.Diagnostics;
using Core.Weapons;
using UnityEngine;
using UnityEngine.Audio;

namespace View.Items
{
    public class WeaponAttackSound : MonoBehaviour
    {
        private const int LocalShotPriority = 32;
        private const int RemoteShotPriority = 64;
        [field: SerializeField] public WeaponLocalReference WeaponReference { get; private set; }
        [field: SerializeField] public AudioResource AudioResource { get; private set; }
        [field: SerializeField, Min(0f), Tooltip("Maximum playback time; zero waits for the resource to finish.")]
        public float SoundLenght {get; private set;} = 3;
        [field: SerializeField] public AudioPull AudioSourcePull { get; private set; }


        private void OnEnable()
        {
            WeaponReference.Attacked += OnWeaponAttack;
        }

        private void OnDisable()
        {
            WeaponReference.Attacked -= OnWeaponAttack;
        }

        private void OnWeaponAttack()
        {
            // Unity uses smaller numbers for higher priority. The shot must stay
            // audible when long, overlapping tails exhaust the real voice budget.
            int priority = WeaponReference.Value != null && WeaponReference.Value.IsOwner
                ? LocalShotPriority : RemoteShotPriority;
            AsyncDiagnostics.Observe(AudioSourcePull.Play(AudioResource, SoundLenght, priority), "WeaponAttackSound.Play");
        }
    }
}
