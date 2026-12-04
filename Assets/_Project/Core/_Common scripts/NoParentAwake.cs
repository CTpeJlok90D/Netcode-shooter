using UnityEngine;

namespace Core
{
    public class NoParentAwake : MonoBehaviour
    {
        [SerializeField, Tooltip("Use the local rotation as the world rotation after detaching, without inheriting the parent's rotation.")]
        private bool _useLocalRotationAsWorld;

        private void Awake()
        {
            Quaternion localRotation = transform.localRotation;
            transform.SetParent(null);
            if (_useLocalRotationAsWorld)
            {
                transform.rotation = localRotation;
            }
        }
    }
}
