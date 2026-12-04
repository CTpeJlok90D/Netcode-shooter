using Unity.Cinemachine;
using UnityEngine;

namespace Data.Weapons
{
    public class CameraAim : SimpleAim
    {
        [SerializeField] private CinemachineCamera _camera;
        [SerializeField] private Transform _lookTransform;
        [SerializeField] private int _noAimPriority = -1;
        [SerializeField] private int _aimPriority = 100;

        private CinemachineFollow _follow;

        protected override void Awake()
        {
            base.Awake();
            _follow = _camera.GetComponent<CinemachineFollow>();
        }

        protected override void OnAim()
        {
            base.OnAim();
            if (_camera.isActiveAndEnabled)
            {
                Vector3 followOffset = _follow.FollowOffset;
                followOffset.y = Weapon.BullectConfiguration.AimCameraDistance;
                _follow.FollowOffset = followOffset;
            }
        }

        protected override void OnAimStop()
        {
            base.OnAimStop();
            if (_camera.isActiveAndEnabled)
            {
                _camera.Priority = _noAimPriority;
            }
        }

        private void Update()
        {
            if (!_camera.isActiveAndEnabled || !IsAiming ||
                Character == null || Character.AimCursorWorldPosition is not Vector3 cursorPosition)
            {
                return;
            }

            _lookTransform.position = cursorPosition;
            if (_camera.Priority.Value != _aimPriority)
            {
                _camera.Priority = _aimPriority;
            }
        }
    }
}
