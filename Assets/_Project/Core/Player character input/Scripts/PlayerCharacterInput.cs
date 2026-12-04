using Core.Character;
using Core.Items;
using Core.Weapons;
using Core.Matches;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using TopdownCharacter = Core.Characters.TopdownCharacter;

namespace Core.PlayerCharacterInput
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(GameplayInputGate))]
    public class PlayerCharacterInput : MonoBehaviour
    {
        private const float AimHeightOffset = 1.5f;

        [field: SerializeField] public CinemachineCamera CinemachineCamera { get; private set; }
        [field: SerializeField] public TopdownCharacter NavMeshAgent { get; private set; }
        [field: SerializeField] public InputActionReference MovementInputActionReference { get; private set; }
        [field: SerializeField] public InputActionReference LookInputActionReference { get; private set; }
        [field: SerializeField] public InputActionReference MousePositionActionReference { get; private set; }
        [field: SerializeField] public InputActionReference SitActionReference { get; private set; }
        [field: SerializeField] public InputActionReference SprintActionReference { get; private set; }

        public InputAction MovementInputAction => MovementInputActionReference.action;
        public InputAction LookInputAction => LookInputActionReference.action;
        public InputAction MousePositionAction => MousePositionActionReference.action;
        public InputAction SitAction => SitActionReference.action;
        public InputAction SprintAction => SprintActionReference.action;
        private Vector2 _input;
        private Vector2 _reticleVelocity;
        private Vector3? _reticleWorldPosition;
        private Inventory _inventory;
        private Firearm _firearm;
        private Aimable _aimable;
        private GameplayInputGate _inputGate;
        private bool _wasAiming;
        private bool _ownsCursorLock;
        private bool _ignoreMouseDelta;
        private bool _isPaused;
        private bool _isRecoiling;

        private void Awake()
        {
            _inputGate = GetComponent<GameplayInputGate>();
            _inventory = NavMeshAgent.GetComponent<Inventory>();
            MovementInputAction.Enable();
            LookInputAction.Enable();
            MousePositionAction.Enable();
            SitAction.Enable();
            SprintAction.Enable();
        }

        private void OnApplicationPause(bool pause)
        {
            _isPaused = pause;
            if (pause)
            {
                ReleaseCursor();
            }
            else if (isActiveAndEnabled && Application.isFocused)
            {
                LockCursor();
            }

            if (!pause)
            {
                MovementInputAction.Enable();
                LookInputAction.Enable();
                MousePositionAction.Enable();
                SitAction.Enable();
                SprintAction.Enable();
            }
            else
            {
                MovementInputAction.Disable();
                LookInputAction.Disable();
                MousePositionAction.Disable();
                SitAction.Disable();
                SprintAction.Disable();
            }
        }
        private void OnEnable()
        {
            _inputGate.Changed += OnInputBlocked;
            _inventory.Selected.Changed += OnSelectedItemChanged;
            OnSelectedItemChanged(_inventory.Selected.Value);
            if (Application.isFocused && !_isPaused)
            {
                LockCursor();
            }

            MovementInputAction.started += OnInpuActionStart;
            MovementInputAction.performed += OnInpuActionStart;
            MovementInputAction.canceled += OnInputActionCanceled;


            SitAction.started += OnSitStart;
            SitAction.canceled += OnSitCancel;

            SprintAction.started += OnSprintStart;
            SprintAction.canceled += OnSprintStop;
        }

        private void OnDisable()
        {
            _inputGate.Changed -= OnInputBlocked;
            _input = Vector2.zero;
            _inventory.Selected.Changed -= OnSelectedItemChanged;
            OnSelectedItemChanged(null);
            ReleaseCursor();
            NavMeshAgent.AimScreenPosition = null;
            NavMeshAgent.AimCursorWorldPosition = null;
            NavMeshAgent.ReticleWorldPosition = null;
            NavMeshAgent.FreeCursorScreenPosition = null;
            NavMeshAgent.IsAimCursorReturning = false;
            _wasAiming = false;
            _reticleVelocity = Vector2.zero;
            _reticleWorldPosition = null;
            MovementInputAction.started -= OnInpuActionStart;
            MovementInputAction.performed -= OnInpuActionStart;
            MovementInputAction.canceled -= OnInputActionCanceled;

            SitAction.started -= OnSitStart;
            SitAction.canceled -= OnSitCancel;

            SprintAction.started -= OnSprintStart;
            SprintAction.canceled -= OnSprintStop;
        }

        private void Update()
        {
            if (_inputGate.IsBlocked || !Application.isFocused || _isPaused ||
                !MatchSessionLink.AllowsCombat(NavMeshAgent.NetworkManager))
            {
                ResetReticleRecoil();
                NavMeshAgent.Move(Vector3.zero);
                ReleaseCursor();
                return;
            }
            Vector3 moveDirection = new Vector3(_input.x, 0, _input.y);
            NavMeshAgent.Move(moveDirection);
            // Unity or the OS may reset the lock when switching windows.
            if (!_ownsCursorLock || Cursor.lockState != CursorLockMode.Locked)
            {
                LockCursor();
            }

            ValidateLookInput();
        }

        private void OnSprintStart(InputAction.CallbackContext context)
        {
            if (!_inputGate.IsBlocked) NavMeshAgent.IsSprinting = true;
        }

        private void OnSprintStop(InputAction.CallbackContext context)
        {
            NavMeshAgent.IsSprinting = false;
        }

        private void OnSitStart(InputAction.CallbackContext context)
        {
            if (!_inputGate.IsBlocked) NavMeshAgent.IsCrouching = true;
        }

        private void OnSitCancel(InputAction.CallbackContext context)
        {
            NavMeshAgent.IsCrouching = false;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            if (!hasFocus)
            {
                ReleaseCursor();
                NavMeshAgent.IsCrouching = false;
                NavMeshAgent.IsSprinting = false;
            }
            else if (!_isPaused)
            {
                LockCursor();
            }
        }

        private void LockCursor()
        {
            if (_inputGate.IsBlocked || !MatchSessionLink.AllowsCombat(NavMeshAgent.NetworkManager)) return;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _ownsCursorLock = true;
            // Do not interpret the OS recentering the pointer as player input.
            _ignoreMouseDelta = true;
        }

        private void ReleaseCursor()
        {
            if (!_ownsCursorLock)
            {
                return;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _ownsCursorLock = false;
        }

        private void OnInputBlocked(bool blocked)
        {
            _input = blocked ? Vector2.zero : MovementInputAction.ReadValue<Vector2>();
            if (!blocked) return;
            NavMeshAgent.Move(Vector3.zero);
            NavMeshAgent.IsCrouching = false;
            NavMeshAgent.IsSprinting = false;
            ResetReticleRecoil();
            ReleaseCursor();
        }

        private void ValidateLookInput()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return;
            }

            var selected = _inventory != null ? _inventory.Selected.Value : null;
            if (_firearm == null || _firearm.Useble != selected)
            {
                OnSelectedItemChanged(selected);
            }

            bool wasWorldAnchored = NavMeshAgent.AimCursorWorldPosition.HasValue;
            Vector2 cursorPosition = UpdateCursorPosition(camera);
            bool compensateCamera = wasWorldAnchored || NavMeshAgent.AimCursorWorldPosition.HasValue;
            Vector2 previousAimPosition = NavMeshAgent.AimScreenPosition ?? cursorPosition;
            if (compensateCamera && _reticleWorldPosition is Vector3 worldPosition)
            {
                Vector3 projected = camera.WorldToScreenPoint(worldPosition);
                if (projected.z > 0f)
                {
                    previousAimPosition = projected;
                }
            }

            Vector2 aimPosition = UpdateAimPosition(previousAimPosition, cursorPosition);
            if (compensateCamera && _reticleWorldPosition.HasValue &&
                (aimPosition - previousAimPosition).sqrMagnitude < 0.0025f)
            {
                return;
            }

            UpdateLookPosition(camera, aimPosition);
        }

        private void UpdateLookPosition(Camera camera, Vector2 aimPosition)
        {
            Ray ray = camera.ScreenPointToRay(aimPosition);
            if (Physics.Raycast(ray, out RaycastHit hitInfo))
            {
                TopdownCharacter target = hitInfo.collider.GetComponentInParent<TopdownCharacter>();
                Vector3 hitPoint = hitInfo.point;
                _reticleWorldPosition = hitPoint;
                NavMeshAgent.ReticleWorldPosition = hitPoint;
                if (target == null || target == NavMeshAgent)
                {
                    hitPoint += Vector3.up * AimHeightOffset;
                }

                NavMeshAgent.SetLookPosition(hitPoint);
            }
            else
            {
                NavMeshAgent.ReticleWorldPosition = ResolveCursorWorldPosition(camera, aimPosition, _reticleWorldPosition);
            }
        }

        private void OnSelectedItemChanged(Useble item)
        {
            var weapon = item != null ? item.GetComponent<Firearm>() : null;
            if (_firearm == weapon) return;
            if (_firearm != null) _firearm.Attacked -= OnWeaponAttack;
            ResetReticleRecoil();
            _firearm = weapon;
            _aimable = weapon != null ? weapon.GetComponent<Aimable>() : null;
            if (_firearm != null) _firearm.Attacked += OnWeaponAttack;
        }

        private void OnWeaponAttack()
        {
            if (!isActiveAndEnabled || _inputGate.IsBlocked || _firearm == null || !_firearm.IsSpawned || !_firearm.IsOwner ||
                !NavMeshAgent.IsSpawned || !NavMeshAgent.IsOwner || _firearm.ReticleKick <= 0f ||
                _inventory.Selected.Value != _firearm.Useble) return;
            Camera camera = Camera.main;
            if (camera == null) return;

            Vector2 position = NavMeshAgent.AimScreenPosition ?? GetCursorPosition(camera);
            if (NavMeshAgent.AimCursorWorldPosition.HasValue && _reticleWorldPosition is Vector3 worldPosition)
                position = camera.WorldToScreenPoint(worldPosition);
            position = TopdownCharacter.ClampCursorToCamera(camera,
                position + Vector2.up * (_firearm.ReticleKick * camera.pixelHeight));
            _reticleVelocity = Vector2.zero;
            _isRecoiling = true;
            NavMeshAgent.AimScreenPosition = position;
            UpdateLookPosition(camera, position);
        }

        private Vector2 GetCursorPosition(Camera camera)
        {
            return NavMeshAgent.AimCursorWorldPosition is Vector3 worldPosition
                ? (Vector2)camera.WorldToScreenPoint(worldPosition)
                : NavMeshAgent.FreeCursorScreenPosition ?? camera.pixelRect.center;
        }

        private void ResetReticleRecoil()
        {
            if (!_isRecoiling) return;
            _isRecoiling = false;
            _reticleVelocity = Vector2.zero;
            Camera camera = Camera.main;
            if (camera != null)
            {
                Vector2 position = GetCursorPosition(camera);
                NavMeshAgent.AimScreenPosition = position;
                UpdateLookPosition(camera, position);
            }
            else
            {
                _reticleWorldPosition = null;
                NavMeshAgent.ReticleWorldPosition = null;
            }
        }

        private Vector2 UpdateCursorPosition(Camera camera)
        {
            Vector2 mouseDelta = _ignoreMouseDelta ? Vector2.zero : LookInputAction.ReadValue<Vector2>();
            _ignoreMouseDelta = false;
            bool isAiming = _aimable != null && _aimable.IsAiming;
            bool justStoppedAiming = _wasAiming && !isAiming;
            _wasAiming = isAiming;

            Vector3? worldPosition = NavMeshAgent.AimCursorWorldPosition;
            bool isReturning = !isAiming && worldPosition.HasValue;
            NavMeshAgent.IsAimCursorReturning = isReturning;

            Vector2 previousPosition = NavMeshAgent.FreeCursorScreenPosition ?? camera.pixelRect.center;
            Vector2 freeCursorPosition = TopdownCharacter.ClampCursorToCamera(camera, previousPosition + mouseDelta);
            if (!worldPosition.HasValue)
            {
                NavMeshAgent.FreeCursorScreenPosition = freeCursorPosition;
            }

            if (!isAiming && !isReturning)
            {
                return freeCursorPosition;
            }

            Vector2 projectedPosition = worldPosition.HasValue
                ? (Vector2)camera.WorldToScreenPoint(worldPosition.Value)
                : freeCursorPosition;
            Vector2 screenPosition = worldPosition.HasValue ? projectedPosition + mouseDelta : projectedPosition;
            if (isReturning)
            {
                screenPosition = TopdownCharacter.ClampCursorToCamera(camera, screenPosition);
            }

            // Camera motion alone leaves the world point in place unless it reaches the screen edge.
            if (!worldPosition.HasValue || screenPosition != projectedPosition)
            {
                worldPosition = ResolveCursorWorldPosition(camera, screenPosition, worldPosition);
            }

            if (isReturning && !justStoppedAiming &&
                (!camera.TryGetComponent(out CinemachineBrain brain) || !brain.IsBlending))
            {
                NavMeshAgent.AimCursorWorldPosition = null;
                NavMeshAgent.IsAimCursorReturning = false;
                NavMeshAgent.FreeCursorScreenPosition = screenPosition;
            }
            else
            {
                NavMeshAgent.AimCursorWorldPosition = worldPosition;
            }
            return screenPosition;
        }

        private Vector3? ResolveCursorWorldPosition(Camera camera, Vector2 screenPosition, Vector3? worldPosition)
        {
            Ray ray = camera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                return hit.point;
            }

            Plane cursorPlane = new(Vector3.up, worldPosition ?? NavMeshAgent.transform.position);
            return cursorPlane.Raycast(ray, out float distance) ? ray.GetPoint(distance) : worldPosition;
        }

        private Vector2 UpdateAimPosition(Vector2 position, Vector2 cursorPosition)
        {
            if (_firearm != null && _firearm.ReticleInertia > 0f)
            {
                position = Vector2.SmoothDamp(position, cursorPosition, ref _reticleVelocity,
                    _firearm.ReticleInertia, _firearm.ReticleSpeed * Screen.height, Time.unscaledDeltaTime);
            }
            else
            {
                float maxDelta = _firearm != null ? _firearm.ReticleSpeed * Screen.height * Time.unscaledDeltaTime : float.PositiveInfinity;
                position = Vector2.MoveTowards(position, cursorPosition, maxDelta);
                _reticleVelocity = Vector2.zero;
            }

            NavMeshAgent.AimScreenPosition = position;
            if (_isRecoiling && (position - cursorPosition).sqrMagnitude < 0.0025f)
            {
                _isRecoiling = false;
            }
            return position;
        }

        private void OnInpuActionStart(InputAction.CallbackContext context)
        {
            if (!_inputGate.IsBlocked) _input = context.ReadValue<Vector2>();
        }

        private void OnInputActionCanceled(InputAction.CallbackContext context)
        {
            _input = new();
        }
    }
}
