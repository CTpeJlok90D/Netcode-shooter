using System;
using Core.Diagnostics;
using Core.Matches;
using Unity.Netcode;
using Unity.Netcode.Custom;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace Core.Characters
{
    [RequireComponent(typeof(DestroyEvent))]
    public class TopdownCharacter : NetworkBehaviour
    {
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private CharacterHeightParametrs _heightParametrs;
        [field: SerializeField] public float MaxEndurance { get; private set; } = 100;
        [SerializeField] private AnimationCurve _enduranceRecovery;
        [SerializeField] private float _enduranceExpenses = 25;
        [SerializeField] private SpeedModificator _defualtSpeed = new() 
        {
             AccelerationClamp = 8,
             MaxSpeedClamp = 3.5f, 
        };
        [SerializeField] private SpeedModificator _crouchingSpeedModifier = new() 
        {
             AccelerationClamp = 8,
             MaxSpeedClamp = 1.75f, 
        };
        [SerializeField] private SpeedModificator _sprintModifier = new()
        {
            AccelerationClamp = 8,
            MaxSpeedClamp = 7f, 
        };
        [field: SerializeField] public float StopSpeed { get; private set; } = 16f;

        private NetVariable<Vector3> _moveDirection;
        private NetVariable<Vector3> _lookPosition;
        private NetVariable<bool> _isCrouching;
        private NetVariable<bool> _isSprinting;
        private NetworkVariable<CharacterPose> _ownerPose;
        private CharacterPose _latestPose;
        private uint _poseSequence;
        private double _nextPosePublish;
        private double _lastPoseReceived;
        private double _nextDiagnosticSample;
        private const double PoseInterval = 1.0 / 30.0;
        public CharacterPose LatestPose => IsOwner ? _ownerPose.Value : _latestPose;
        public double PoseReceiveAge => IsOwner ? 0 : _latestPose.Sequence == 0 ? -1 : Time.realtimeSinceStartupAsDouble - _lastPoseReceived;
        public NetVariable<float> Endurance { get; private set; }
        private const float RemotePositionSharpness = 20f;
        private const float RemoteSnapDistance = 3f;
        public float MaxSpeed { get; private set; }
        public float MaxAcceleration { get; private set; }
        public Vector3 Velocity { get; private set; }
        public NetworkList<SpeedModificator> SpeedModificators { get; private set; }
        public Vector3 LookPoint => _lookPosition.Value;
        public Vector2? AimScreenPosition { get; set; }
        public Vector3? AimCursorWorldPosition { get; set; }
        public Vector3? ReticleWorldPosition { get; set; }
        public Vector2? FreeCursorScreenPosition { get; set; }
        public bool IsAimCursorReturning { get; set; }

        public static Vector2 ClampCursorToCamera(Camera camera, Vector2 position)
        {
            const float cursorMargin = 4f;
            Rect bounds = camera.pixelRect;
            Vector2 margin = Vector2.Min(Vector2.one * cursorMargin, bounds.size * 0.5f);
            return Vector2.Min(Vector2.Max(position, bounds.min + margin), bounds.max - margin);
        }

        public event Action SprintStarted;
        

        public bool IsCrouching
        {
            get 
            {
                return _isCrouching.Value;
            } 
            set
            {
                if (!IsSpawned || !IsOwner || _isCrouching.Value == value)
                {
                    return;
                }
                _isCrouching.Value = value;
            } 
        }

        public bool IsSprinting
        {
            get
            {
                return _isSprinting.Value;
            }
            set
            {
                if (!IsSpawned || !IsOwner || _isSprinting.Value == value)
                {
                    return;
                }
                _isSprinting.Value = value;
            }
        }

        public float Speed => Velocity.magnitude;

        private void Awake()
        {
            _moveDirection = new(writePerm: NetworkVariableWritePermission.Owner);
            _lookPosition = new(writePerm: NetworkVariableWritePermission.Owner);
            _isCrouching = new(writePerm: NetworkVariableWritePermission.Owner);
            _isSprinting = new(writePerm: NetworkVariableWritePermission.Owner);
            SpeedModificators = new(writePerm: NetworkVariableWritePermission.Owner);
            _ownerPose = new(writePerm: NetworkVariableWritePermission.Owner);
            Endurance = new(MaxEndurance, writePerm: NetworkVariableWritePermission.Owner);
        }

        private void OnEnable()
        {
            _isCrouching.ValueChanged += OnCrouchingValueChange;
            _isSprinting.ValueChanged += OnSprintChange;
            SpeedModificators.OnListChanged += OnListChange;   
        }

        private void OnDisable()
        {
            _isCrouching.ValueChanged -= OnCrouchingValueChange;
            _isSprinting.ValueChanged -= OnSprintChange;
            SpeedModificators.OnListChanged -= OnListChange;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _latestPose = default;
            _poseSequence = 0;
            _nextDiagnosticSample = 0;
            _ownerPose.OnValueChanged += OnPoseChanged;
            if (IsOwner && SpeedModificators.Count == 0)
                SpeedModificators.Add(_defualtSpeed);

            OnListChange(default);
            UpdateColliderHeight();
            if (IsOwner)
            {
                _lookPosition.Value = transform.position + transform.forward * 10f;
                PublishPose();
            }
            else
            {
                AcceptPose(_ownerPose.Value);
            }
            NetworkDiagnostics.Write(this, "character_spawn", $"ownerLocal={IsOwner} position={NetworkDiagnostics.Vector(transform.position)}");
        }

        public override void OnNetworkDespawn()
        {
            NetworkDiagnostics.Write(this, "character_despawn", $"seq={LatestPose.Sequence} position={NetworkDiagnostics.Vector(transform.position)}");
            _ownerPose.OnValueChanged -= OnPoseChanged;
            Velocity = Vector3.zero;
            base.OnNetworkDespawn();
        }

        private void OnPoseChanged(CharacterPose previous, CharacterPose current)
        {
            if (!IsOwner) AcceptPose(current);
        }

        private void AcceptPose(CharacterPose pose)
        {
            if (!MatchSessionLink.AllowsCombat(NetworkManager)) return;
            if (!pose.IsValid)
            {
                if (pose.Sequence != 0) NetworkDiagnostics.Write(this, "pose_rejected", $"reason=non_finite seq={pose.Sequence}");
                return;
            }
            if (_latestPose.Sequence != 0 && !pose.IsNewerThan(_latestPose)) return;
            _latestPose = pose;
            _lastPoseReceived = Time.realtimeSinceStartupAsDouble;
            if (IsServer) ApplyRemotePose(true);
        }

        private void OnListChange(NetworkListEvent<SpeedModificator> changeEvent)
        {
            float MaxSpeed = SpeedModificators.Count == 0 ? _defualtSpeed.MaxSpeedClamp : Mathf.Infinity;
            float MaxAcceleration = SpeedModificators.Count == 0 ? _defualtSpeed.AccelerationClamp : Mathf.Infinity;

            for (int i = 0; i < SpeedModificators.Count; i++)
            {
                SpeedModificator iterator = SpeedModificators[i];
                if (iterator.MaxSpeedClamp < MaxSpeed)
                {
                    MaxSpeed = iterator.MaxSpeedClamp;
                }

                if (iterator.AccelerationClamp < MaxAcceleration)
                {
                    MaxAcceleration = iterator.AccelerationClamp;
                }
            }

            this.MaxSpeed = MaxSpeed;
            this.MaxAcceleration = MaxAcceleration;
        }

        private void OnSprintChange(bool previousValue, bool newValue)
        {
            if (!IsSpawned || !IsOwner)
            {
                return;   
            }

            if (newValue)
            {
                SpeedModificators.Add(_sprintModifier);
                SpeedModificators.Remove(_defualtSpeed);
                SprintStarted?.Invoke();
                return;
            }
            
            SpeedModificators.Add(_defualtSpeed);
            SpeedModificators.Remove(_sprintModifier);
        }

        private void OnCrouchingValueChange(bool previousValue, bool newValue)
        {
            if (IsOwner && IsSpawned)
            {
                if (newValue) SpeedModificators.Add(_crouchingSpeedModifier);
                else SpeedModificators.Remove(_crouchingSpeedModifier);
            }
            UpdateColliderHeight();
        }

        private void UpdateColliderHeight()
        {
            _characterController.height = IsCrouching ? _heightParametrs.SittingHeight : _heightParametrs.DefualtHeight;
            _characterController.center = new(0, _characterController.height / 2, 0);
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner && !MatchSessionLink.AllowsCombat(NetworkManager))
            {
                Velocity = Vector3.zero;
                if (Time.realtimeSinceStartupAsDouble >= _nextPosePublish) PublishPose();
                return;
            }
            if (!IsOwner)
            {
                ApplyRemotePose(IsServer);
                SamplePoseDiagnostics();
                return;
            }
            ValidatePosition();
            ValidateRotation();
            ValidateEndurance();
            if (Time.realtimeSinceStartupAsDouble >= _nextPosePublish) PublishPose();
            SamplePoseDiagnostics();
        }

        private void PublishPose()
        {
            if (++_poseSequence == 0) ++_poseSequence;
            _ownerPose.Value = new CharacterPose
            {
                Position = transform.position, Velocity = Velocity, Yaw = transform.eulerAngles.y,
                SentServerTime = NetworkManager.ServerTime.Time, Sequence = _poseSequence
            };
            _nextPosePublish = Time.realtimeSinceStartupAsDouble + PoseInterval;
        }

        public CharacterPose CaptureShotPose()
        {
            if (IsSpawned && IsOwner) PublishPose();
            return LatestPose;
        }

        // The shot and its muzzle pose travel together. Older variable updates cannot rewind it.
        public void ApplyShotPose(CharacterPose pose)
        {
            if (IsSpawned && IsServer && !IsOwner) AcceptPose(pose);
        }

        // The server needs the latest received pose for hit tests. Only observers interpolate.
        public void RefreshServerPose()
        {
            if (IsSpawned && IsServer && !IsOwner) ApplyRemotePose(true);
        }

        private void ApplyRemotePose(bool immediate)
        {
            // Until the first owner snapshot arrives, preserve NGO's actual spawn transform.
            if (_latestPose.Sequence == 0) return;
            Vector3 position = _latestPose.Position;
            Quaternion rotation = Quaternion.Euler(0, _latestPose.Yaw, 0);
            Velocity = _latestPose.Velocity;
            float alpha = 1f - Mathf.Exp(-RemotePositionSharpness * Time.deltaTime);
            if (immediate || (transform.position - position).sqrMagnitude > RemoteSnapDistance * RemoteSnapDistance)
            {
                transform.SetPositionAndRotation(position, rotation);
                return;
            }
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, position, alpha),
                Quaternion.Slerp(transform.rotation, rotation, alpha));
        }

        private void SamplePoseDiagnostics()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextDiagnosticSample) return;
            _nextDiagnosticSample = now + 0.5;
            var pose = LatestPose;
            NetworkDiagnostics.Write(this, "pose_sample", FormattableString.Invariant(
                $"seq={pose.Sequence} sent={pose.SentServerTime:F3} age={PoseReceiveAge:F3} lag={NetworkManager.ServerTime.Time - pose.SentServerTime:F3} position={NetworkDiagnostics.Vector(transform.position)} snapshot={NetworkDiagnostics.Vector(pose.Position)} velocity={NetworkDiagnostics.Vector(Velocity)} error={Vector3.Distance(transform.position, pose.Position):F3} ownerLocal={IsOwner}"));
#endif
        }

        private void ValidateEndurance() 
        {
            if (IsSprinting) 
            {
                Endurance.Value = Mathf.Clamp(Endurance.Value - _enduranceExpenses * Time.deltaTime, 0, MaxEndurance);

                if (Endurance.Value == 0) 
                {
                    IsSprinting = false;
                }

                return;
            }

            Endurance.Value = Mathf.Clamp(Endurance.Value + _enduranceRecovery.Evaluate(Endurance.Value) * Time.deltaTime, 0, MaxEndurance);
        }

        private void ValidateRotation()
        {
            Vector3 lookDirection = _lookPosition.Value - _characterController.transform.position;
            lookDirection.y = 0;
            if (lookDirection.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.LookRotation(lookDirection);
        }

        private void ValidatePosition()
        {
            CalculateVelocity(GetAcceleration());
            _characterController.Move(Velocity * Time.deltaTime);
            _characterController.Move(Physics.gravity * Time.deltaTime);
        }

        private Vector3 GetAcceleration()
        {
            Vector3 acceleration;
            if (_moveDirection.Value == Vector3.zero)
            {
                acceleration = Velocity.normalized * -1 * MaxAcceleration;
            }
            else
            {
                acceleration = _moveDirection.Value.normalized * MaxAcceleration;
            }
            return acceleration;
        }

        private void CalculateVelocity(Vector3 acceleration)
        {
            Velocity += acceleration * Time.deltaTime;
            if (_moveDirection.Value == Vector3.zero)
            {
                Velocity = Vector3.MoveTowards(Velocity, Vector3.zero, Time.deltaTime * StopSpeed);
            }
            if (Velocity.magnitude > MaxSpeed)
            {
                Velocity = Velocity.normalized * MaxSpeed;
            }
        }

        public void Move(Vector3 destination)
        {
            if (IsSpawned && IsOwner) _moveDirection.Value = destination;
        }

        public void Warp(Vector3 destination) 
        {
            if (!IsSpawned || !IsOwner) return;
            transform.position = destination;
            Velocity = Vector3.zero;
            PublishPose();
        }

        public void SetLookPosition(Vector3 lookPosition)
        {
            if (IsSpawned && IsOwner) _lookPosition.Value = lookPosition;
        }

#if UNITY_EDITOR
        [CustomEditor(typeof(TopdownCharacter))]
        private class CEditor : Editor
        {
            private TopdownCharacter NavMeshAgentNetworkTarget => target as TopdownCharacter;
            private Vector3 _destination;
            private Vector3 _rotation;
            public override void OnInspectorGUI()
            {
                base.OnInspectorGUI();
                if (Application.IsPlaying(target) == false)
                {
                    return;
                }

                if (NavMeshAgentNetworkTarget.NetworkManager != null && NavMeshAgentNetworkTarget.NetworkManager.LocalClientId == NavMeshAgentNetworkTarget.NetworkObject.OwnerClientId)
                {
                    _destination = EditorGUILayout.Vector3Field("", _destination);
                    if (GUILayout.Button("Set destination"))
                    {
                        NavMeshAgentNetworkTarget.Move(_destination);
                    }

                    _rotation = EditorGUILayout.Vector3Field("", _rotation);
                    if (GUILayout.Button("Look rotation"))
                    {
                        NavMeshAgentNetworkTarget.SetLookPosition(_rotation);
                    }
                }
            }
        }
#endif
    }
}
