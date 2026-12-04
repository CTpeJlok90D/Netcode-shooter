using System.Collections;
using Core.Diagnostics;
using Core.Weapons;
using UnityEngine;
using UnityEngine.Audio;

namespace View.Items
{
    // ItemModelLoader creates a view for the selected weapon and replaces it on
    // switching. Binding the loaded view is therefore the equip event, even when
    // Addressables completes after the inventory selection has already changed.
    public sealed class OwnerWeaponSounds : MonoBehaviour
    {
        private const int TailPriority = 192;
        [SerializeField] private WeaponLocalReference _weaponReference;
        [SerializeField] private AudioResource _tail;
        [SerializeField] private AudioPull _tailPool;
        [SerializeField] private AudioSource _aim;
        [SerializeField] private AudioSource _equip;
        [SerializeField] private AudioSource _boltAction;
        [SerializeField, Min(0f), Tooltip("Delay after each shot, in seconds.")]
        private float _boltActionDelay = 0.22f;

        private Firearm _weapon;
        private Aimable _aimable;
        private bool IsLocalOwner => _weapon != null && _weapon.IsSpawned && _weapon.IsOwner;

        private void OnEnable()
        {
            _weaponReference.Changed += BindWeapon;
            _weaponReference.Attacked += OnAttack;
            BindWeapon(_weaponReference.Value);
        }

        private void OnDisable()
        {
            _weaponReference.Changed -= BindWeapon;
            _weaponReference.Attacked -= OnAttack;
            BindWeapon(null);
            CancelBoltAction();
            _aim.Stop();
            _equip.Stop();
        }

        private void BindWeapon(Firearm weapon)
        {
            if (_weapon == weapon) return;
            CancelBoltAction();
            if (_aimable != null) _aimable.Aimed -= OnAim;
            _weapon = weapon;
            _aimable = weapon != null ? weapon.GetComponent<Aimable>() : null;
            if (_aimable != null) _aimable.Aimed += OnAim;

            if (!IsLocalOwner) return;
            _equip.Play();
            if (_aimable != null && _aimable.IsAiming) OnAim();
        }

        private void OnAttack()
        {
            if (!IsLocalOwner) return;
            if (_tail != null)
                AsyncDiagnostics.Observe(_tailPool.Play(_tail, priority: TailPriority), "OwnerWeaponSounds.Tail");
            if (_boltAction != null)
                StartCoroutine(PlayBoltAction(_weapon));
        }

        private IEnumerator PlayBoltAction(Firearm weapon)
        {
            if (_boltActionDelay > 0f)
                yield return new WaitForSeconds(_boltActionDelay);
            if (IsLocalOwner && _weapon == weapon)
                _boltAction.Play();
        }

        private void CancelBoltAction()
        {
            StopAllCoroutines();
            if (_boltAction != null) _boltAction.Stop();
        }

        private void OnAim()
        {
            if (IsLocalOwner) _aim.Play();
        }
    }
}
