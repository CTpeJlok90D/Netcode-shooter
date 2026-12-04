using Core.Character;
using Core.Characters;
using Core.Items;
using Core.PlayerSpawning;
using Core.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using Zenject;

namespace UI.Sightmark
{
    // Update the cursor after Cinemachine applies the active camera blend.
    [DefaultExecutionOrder(150)]
    public class Sightmark : MonoBehaviour
    {
        private const float ObstructionDistanceTolerance = 0.05f;

        [field: SerializeField] public Animator Animator { get; private set; }
        [field: SerializeField] public InputActionReference MousePosition { get; private set; }
        [field: SerializeField] private string FloatValueName { get; set; } = "Spread";
        [field: Inject] public PlayerCharacterSpawner PlayerSpawner { get; private set; }
        [SerializeField] private RectTransform _cursorDot;

        private TopdownCharacter _character;
        private UsebleReference _usebleReference;
        private Firearm _firearm;
        private WeaponLocalReference _weaponReference;

        private void Awake()
        {
            Animator.speed = 0;
            MousePosition.action.Enable();
            _weaponReference = GetComponentInParent<WeaponLocalReference>(true);
        }

        private void ValidateReferences()
        {
            if (PlayerSpawner != null && PlayerSpawner.LocalPlayerCharacter != null)
            {
                _usebleReference = PlayerSpawner.LocalPlayerCharacter.GetComponent<Inventory>().Selected;
                _character = PlayerSpawner.LocalPlayerCharacter.GetComponent<TopdownCharacter>();

                _firearm = null;
                if (_usebleReference.Value != null)
                {
                    _firearm = _usebleReference.Value.GetComponent<Firearm>();
                }
            }
        }

        private void LateUpdate()
        {
            if (_weaponReference != null)
            {
                _firearm = _weaponReference.Value;
                _character = _firearm != null ? _firearm.TopdownCharacter : null;
            }
            else if (_usebleReference == null || _character == null || _firearm == null || _firearm.Useble != _usebleReference.Value)
            {
                ValidateReferences();
            }

            Camera camera = Camera.main;
            Vector2 fallbackPosition = UnityEngine.Cursor.lockState == CursorLockMode.Locked && camera != null
                ? camera.pixelRect.center
                : MousePosition.action.ReadValue<Vector2>();
            Vector2 cursorPosition = _character?.FreeCursorScreenPosition ?? fallbackPosition;
            Vector3? cursorWorldPosition = _character?.AimCursorWorldPosition;
            if (camera != null && cursorWorldPosition is Vector3 anchoredCursor)
            {
                cursorPosition = camera.WorldToScreenPoint(anchoredCursor);
                if (_character.IsAimCursorReturning)
                {
                    Vector2 visiblePosition = TopdownCharacter.ClampCursorToCamera(camera, cursorPosition);
                    if (visiblePosition != cursorPosition)
                    {
                        cursorWorldPosition = null;
                        cursorPosition = visiblePosition;
                    }
                }
            }

            // The cursor follows raw input. The sight always follows the
            // smoothed weapon aim, including before the first shot and after recoil.
            Vector2 reticlePosition = _character?.AimScreenPosition ?? cursorPosition;
            Vector3? reticleWorldPosition = _character?.ReticleWorldPosition;
            if (camera != null && reticleWorldPosition is Vector3 aimPosition)
            {
                reticlePosition = camera.WorldToScreenPoint(aimPosition);
            }

            transform.position = GetSightmarkPosition(camera, reticlePosition, reticleWorldPosition);
            if (_cursorDot != null)
            {
                _cursorDot.position = cursorPosition;
            }

            if (_character == null || _firearm == null)
            {
                return;
            }

            Bullet bullet = _firearm.AttackPattern.Bullet;

            float spread = bullet.GetSpreadRange(_character.Velocity.magnitude, _character.LookPoint);
            Animator.SetFloat(FloatValueName, spread);
        }

        private Vector2 GetSightmarkPosition(Camera camera, Vector2 cursorPosition, Vector3? cursorWorldPosition)
        {
            if (camera == null || _character == null || _firearm == null ||
                !_firearm.AttackPattern.Bullet.TryGetPredictedImpact(_character.LookPoint, out RaycastHit impact))
            {
                return cursorPosition;
            }

            if (!cursorWorldPosition.HasValue)
            {
                if (!Physics.Raycast(camera.ScreenPointToRay(cursorPosition), out RaycastHit cursorHit))
                {
                    return cursorPosition;
                }
                cursorWorldPosition = cursorHit.point;
            }

            Vector3 playerPosition = _character.transform.position;
            float targetDistance = Vector3.Distance(playerPosition, cursorWorldPosition.Value);
            float impactDistance = Vector3.Distance(playerPosition, impact.point);
            Vector3 projectedImpact = camera.WorldToScreenPoint(impact.point);
            return impactDistance + ObstructionDistanceTolerance < targetDistance && projectedImpact.z > 0f
                ? (Vector2)projectedImpact
                : cursorPosition;
        }
    }
}
