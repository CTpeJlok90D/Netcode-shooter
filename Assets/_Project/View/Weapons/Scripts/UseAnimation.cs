using Core.Items;
using UnityEngine;

namespace View.Items
{
    public class UseAnimation : MonoBehaviour
    {
        [field: SerializeField] public UsebleReference UsebleReference { get; private set; }
        [field: SerializeField] public Animator Animator { get; private set; }
        [field: SerializeField] public string AttackTriggerName { get; private set; } = "Attacked";
        private UsebleReference _subscribedReference;
        
        private void OnEnable()
        {
            if (UsebleReference == null) return;
            _subscribedReference = UsebleReference;
            _subscribedReference.Changed += OnWeaponChange;
            _subscribedReference.Used += OnWeaponAttack;
            OnWeaponChange(_subscribedReference.Value);
        }

        private void OnDisable()
        {
            // Unsubscribe from the same managed source even if Unity has already
            // destroyed its native object or cleared the serialized reference.
            var source = _subscribedReference;
            _subscribedReference = null;
            if (ReferenceEquals(source, null)) return;
            source.Changed -= OnWeaponChange;
            source.Used -= OnWeaponAttack;
        }

        private void OnWeaponAttack()
        {
            if (Animator != null) Animator.SetTrigger(AttackTriggerName);
        }

        private void OnWeaponChange(Useble useble)
        {
            if (Animator != null && useble != null && useble.View != null)
                Animator.runtimeAnimatorController = useble.View.UseAnimation;
        }
    }
}
