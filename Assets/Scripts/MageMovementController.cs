using UnityEngine;
using UnityEngine.InputSystem;

namespace MageArena.Movement
{
    public enum MovementState
    {
        Idle,
        Walk,
        Sprint,
        Crouch,
        Slide,
        Air,
        Mantle
    }

    [RequireComponent(typeof(CharacterController))]
    public class MageMovementController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private Camera playerCamera;

        [Header("Look")]
        [SerializeField] private float mouseSensitivity = 0.14f;
        [SerializeField] private float maxPitch = 86f;

        [Header("Ground Movement")]
        [SerializeField] private float walkSpeed = 6.5f;
        [SerializeField] private float sprintSpeed = 10.5f;
        [SerializeField] private float crouchSpeed = 4.0f;
        [SerializeField] private float sharpTurnSpeedFactor = 0.55f;
        [SerializeField] private float sharpTurnRecoveryRate = 18f;
        [SerializeField] private float airAcceleration = 18f;

        [Header("Jump & Gravity")]
        [SerializeField] private float jumpHeight = 1.65f;
        [SerializeField] private float gravity = -24f;
        [SerializeField] private float coyoteTime = 0.14f;
        [SerializeField] private float jumpBufferTime = 0.14f;

        [Header("Slide")]
        [SerializeField] private float slideInitialSpeed = 15.5f;
        [SerializeField] private float slideMinSpeed = 6.0f;
        [SerializeField] private float slideDuration = 0.75f;
        [SerializeField] private float slideCooldown = 0.6f;
        [SerializeField] private float slideJumpBoost = 1.1f;

        [Header("Dimensions")]
        [SerializeField] private float standingHeight = 2.0f;
        [SerializeField] private float crouchHeight = 1.0f;
        [SerializeField] private float standingCameraY = 1.52f;
        [SerializeField] private float crouchCameraY = 0.74f;

        [Header("Mantle / Ledge Climb")]
        [SerializeField] private float mantleReachDistance = 0.9f;
        [SerializeField] private float mantleMaxHeight = 2.65f;
        [SerializeField] private float mantleMinHeight = 0.45f;
        [SerializeField] private float mantleDurationLow = 0.28f;
        [SerializeField] private float mantleDurationMid = 0.7f;
        [SerializeField] private float mantleDurationHigh = 1.0f;
        [SerializeField] private LayerMask obstacleMask = ~0;

        [Header("Camera Feel")]
        [SerializeField] private float baseFov = 68f;
        [SerializeField] private float sprintFov = 76f;
        [SerializeField] private float slideFov = 82f;
        [SerializeField] private float slideCameraTilt = -6f;

        private CharacterController _controller;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _yaw;
        private float _pitch;

        private float _coyoteTimer;
        private float _jumpBufferTimer;

        private bool _isSliding;
        private float _slideTimer;
        private float _slideCooldownTimer;
        private Vector3 _slideDirection;

        private bool _isMantling;
        private float _mantleTimer;
        private float _activeMantleDuration;
        private float _mantleHeightDiff;
        private Vector3 _mantleStartPos;
        private Vector3 _mantleWallStandPos;
        private Vector3 _mantleEndPos;
        private float _currentGroundSpeed;
        private Vector3 _smoothedMoveDir;

        private bool _isSprinting;
        private bool _isCrouching;
        private bool _cursorLocked = true;

        private bool _isDashing;
        private float _dashTimer;
        private float _dashDuration;
        private Vector3 _dashVelocity;

        private float _stunTimer;
        private float _tornadoLiftTimer;
        private float _tornadoLiftDuration;
        private float _tornadoStartY;
        private float _tornadoTargetY;
        private bool _isEnemyTornadoTrap;
        private Vector3 _enemyTornadoAnchor;
        private float _enemyTornadoStartYaw;
        private float _enemyTornadoHoldDuration;
        private float _screenShakeTimer;
        private float _screenShakeDuration;
        private float _screenShakeIntensity;
        private Vector3 _externalPullVelocity;

        // Telekinesis (113) held-by-enemy & RMB self-levitation state
        private bool _isTelekinesisHeld;
        private ulong _telekinesisHolderClientId = ulong.MaxValue;
        private Vector3 _telekinesisHoldTargetPos;
        private float _telekinesisHoldTimeout;
        private float _selfLevitateTimer;
        private float _selfLevitateRetargetTimer;
        private Vector3 _selfLevitateDesiredVel;
        private Vector3 _selfLevitateCurrentVel;
        private float _selfLevitateDesiredHeight;
        private GameObject _selfLevitateVfx;

        public MovementState CurrentState { get; private set; } = MovementState.Idle;
        public float HorizontalSpeed => new Vector3(_horizontalVelocity.x, 0f, _horizontalVelocity.z).magnitude;
        public Vector2 LocalHorizontalVelocity => new Vector2(Vector3.Dot(_horizontalVelocity, transform.right), Vector3.Dot(_horizontalVelocity, transform.forward));
        public float VerticalVelocity => _verticalVelocity;
        public float LookPitch => _pitch;
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsMantling => _isMantling;
        public float MantleNormalizedProgress => _isMantling ? Mathf.Clamp01(_mantleTimer / Mathf.Max(0.05f, _activeMantleDuration)) : 0f;
        public bool IsStunned => _stunTimer > 0f || _tornadoLiftTimer > 0f;
        public bool IsPureStunned => _stunTimer > 0f && _tornadoLiftTimer <= 0f;
        public bool IsInSelfTornado => _tornadoLiftTimer > 0f;
        public bool IsTelekinesisHeld => _isTelekinesisHeld;
        public ulong TelekinesisHolderClientId => _telekinesisHolderClientId;
        public bool IsTelekinesisSelfLevitating => _selfLevitateTimer > 0f;
        public bool IsTelekinesisAirborne => _isTelekinesisHeld || _selfLevitateTimer > 0f;
        public bool IsMatchCountdownLocked { get; set; }
        public bool AllowLookDuringCountdown { get; set; }
        public bool IsDjing { get; set; }
        public bool IsCursorLocked => _cursorLocked;
        internal MageEmotes Emotes { get; } = new MageEmotes();
        public bool AllowEscapeCursorToggle { get; set; } = true;
        public float MouseSensitivity => mouseSensitivity;
        public Camera PlayerCamera => playerCamera;

        public void SetMouseSensitivity(float value)
        {
            mouseSensitivity = Mathf.Clamp(value, 0.02f, 1.0f);
        }

        public void SetCursorLocked(bool locked)
        {
            LockCursor(locked);
        }
        public bool CanMantle { get; private set; }
        public float ExternalSpeedMultiplier { get; set; } = 1f;
        public float TeamBuffSpeedMultiplier { get; set; } = 1f;
        public float SlideCooldownNormalized => slideCooldown <= 0f ? 1f : Mathf.Clamp01(1f - (_slideCooldownTimer / slideCooldown));

        public void ApplyVerticalLaunch(float upwardSpeed)
        {
            if (_isMantling) return;
            _isSliding = false;
            _isDashing = false;
            _coyoteTimer = 0f;
            _verticalVelocity = Mathf.Max(_verticalVelocity, upwardSpeed);
        }

        public void ApplyDash(Vector3 direction, float distance, float duration = 0.16f)
        {
            if (_isMantling || direction.sqrMagnitude < 0.0001f) return;
            _isSliding = false;
            _isCrouching = false;
            _isDashing = true;
            _dashDuration = Mathf.Max(0.05f, duration);
            _dashTimer = _dashDuration;
            _dashVelocity = direction.normalized * (distance / _dashDuration);
            _verticalVelocity = _dashVelocity.y;
            _horizontalVelocity = new Vector3(_dashVelocity.x, 0f, _dashVelocity.z);
        }

        public void ApplyPullForce(Vector3 worldAcceleration)
        {
            if (_isMantling || _tornadoLiftTimer > 0f) return;
            _externalPullVelocity += worldAcceleration * Time.deltaTime;
            if (_externalPullVelocity.magnitude > 16f)
            {
                _externalPullVelocity = _externalPullVelocity.normalized * 16f;
            }
        }

        public void ApplyStun(float duration)
        {
            if (duration <= 0f) return;
            bool wasStunned = _stunTimer > 0f;
            _stunTimer = Mathf.Max(_stunTimer, duration);
            _isSliding = false;
            _isSprinting = false;
            if (!wasStunned)
            {
                ApplyAimKick(Random.Range(-3.5f, 3.5f), Random.Range(-3.5f, 3.5f));
            }
        }

        public void ClearStun()
        {
            _stunTimer = 0f;
        }

        public void SetTelekinesisHeld(bool held, ulong holderClientId, Vector3 holdTargetPos)
        {
            if (held)
            {
                _isTelekinesisHeld = true;
                _telekinesisHolderClientId = holderClientId;
                _telekinesisHoldTargetPos = holdTargetPos;
                _telekinesisHoldTimeout = 1.6f; // Auto-releases safely if holder disconnects or stops syncing
                _selfLevitateTimer = 0f;
                DestroySelfLevitateVfx();
                _isMantling = false;
                _isSliding = false;
                _isDashing = false;
                _isSprinting = false;
                _isCrouching = false;
                _horizontalVelocity = Vector3.zero;
                _verticalVelocity = 0f;
                _externalPullVelocity = Vector3.zero;
            }
            else if (_isTelekinesisHeld)
            {
                _isTelekinesisHeld = false;
                _telekinesisHolderClientId = ulong.MaxValue;
                _telekinesisHoldTimeout = 0f;
                // Released cleanly IN PLACE (zero throw velocity!)
                _horizontalVelocity = Vector3.zero;
                _verticalVelocity = 0f;
                _externalPullVelocity = Vector3.zero;
                EnsureSafePlayablePosition();
            }
        }

        public void UpdateTelekinesisHoldTarget(Vector3 holdTargetPos)
        {
            if (!_isTelekinesisHeld) return;
            _telekinesisHoldTargetPos = holdTargetPos;
            _telekinesisHoldTimeout = 1.6f;
        }

        public void StartTelekinesisSelfLevitation(float duration = 3.5f)
        {
            _isMantling = false;
            _isSliding = false;
            _isDashing = false;
            _isSprinting = false;
            _isCrouching = false;
            _isTelekinesisHeld = false;
            _telekinesisHolderClientId = ulong.MaxValue;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _externalPullVelocity = Vector3.zero;

            _selfLevitateTimer = Mathf.Clamp(duration, 1.5f, 6.0f);
            _selfLevitateRetargetTimer = 0f;
            _selfLevitateCurrentVel = Vector3.up * 4.5f;
            PickNextSelfLevitationTarget();
            SpawnSelfLevitateVfx();
        }

        public void CancelTelekinesisSelfLevitation()
        {
            if (_selfLevitateTimer <= 0f) return;
            _selfLevitateTimer = 0f;
            _horizontalVelocity = Vector3.ClampMagnitude(_selfLevitateCurrentVel, 3.5f);
            _horizontalVelocity.y = 0f;
            _verticalVelocity = Mathf.Clamp(_selfLevitateCurrentVel.y, -2f, 2f);
            DestroySelfLevitateVfx();
            EnsureSafePlayablePosition();
        }

        private void PickNextSelfLevitationTarget()
        {
            _selfLevitateRetargetTimer = Random.Range(0.42f, 0.88f);
            float yawRad = Random.Range(0f, Mathf.PI * 2f);
            float speed = Random.Range(4.2f, 12.2f);
            Vector3 horizDir = new Vector3(Mathf.Cos(yawRad), 0f, Mathf.Sin(yawRad));

            // Steer back toward center if getting near playable bounds edge
            var bounds = MageArena.World.MapPlayableBounds.Instance;
            if (bounds != null && !bounds.IsInsidePlayableXZ(transform.position + horizDir * 3.5f, 2.2f))
            {
                Vector3 toCenter = bounds.PlayableBounds.center - transform.position;
                toCenter.y = 0f;
                if (toCenter.sqrMagnitude > 0.1f)
                {
                    horizDir = (toCenter.normalized + Random.insideUnitSphere * 0.35f);
                    horizDir.y = 0f;
                    horizDir.Normalize();
                }
            }

            float floorY = bounds != null ? bounds.SampleFloorY(transform.position) : 0f;
            _selfLevitateDesiredHeight = floorY + Random.Range(1.45f, 4.4f);
            float vy = Mathf.Clamp((_selfLevitateDesiredHeight - transform.position.y) * 2.8f + Random.Range(-1.8f, 2.4f), -5.5f, 6.5f);
            _selfLevitateDesiredVel = horizDir * speed + Vector3.up * vy;
        }

        private void UpdateTelekinesisHeld()
        {
            _telekinesisHoldTimeout -= Time.deltaTime;
            if (_telekinesisHoldTimeout <= 0f)
            {
                SetTelekinesisHeld(false, ulong.MaxValue, transform.position);
                return;
            }

            var bounds = MageArena.World.MapPlayableBounds.Instance;
            Vector3 safeTarget = bounds != null
                ? bounds.ClampInsideBounds(_telekinesisHoldTargetPos, 0.75f, 0.35f, 11f)
                : _telekinesisHoldTargetPos;

            // Gentle floating bob
            safeTarget.y += Mathf.Sin(Time.time * 4.2f) * 0.08f;

            Vector3 delta = safeTarget - transform.position;
            float dist = delta.magnitude;
            if (dist > 0.01f && _controller != null && _controller.enabled)
            {
                float maxStep = Mathf.Min(dist, 22f * Time.deltaTime);
                Vector3 move = (delta / dist) * maxStep;
                // CharacterController.Move guarantees native collision sliding against walls, ceilings & invisible borders!
                _controller.Move(move);
            }

            // Guarantee we stay strictly inside playable bounds
            if (bounds != null && !bounds.IsInsidePlayable(transform.position, 0.55f))
            {
                EnsureSafePlayablePosition();
            }

            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            CurrentState = MovementState.Air;
        }

        private void UpdateTelekinesisSelfLevitation()
        {
            _selfLevitateTimer -= Time.deltaTime;
            _selfLevitateRetargetTimer -= Time.deltaTime;

            if (_selfLevitateRetargetTimer <= 0f)
            {
                PickNextSelfLevitationTarget();
            }

            var bounds = MageArena.World.MapPlayableBounds.Instance;
            float floorY = bounds != null ? bounds.SampleFloorY(transform.position) : 0f;

            // Keep smoothly hovering between floor+1.1m and ceiling
            if (transform.position.y < floorY + 1.15f)
            {
                _selfLevitateDesiredVel.y = Mathf.Max(_selfLevitateDesiredVel.y, 4.2f);
            }
            else if (transform.position.y > floorY + 5.2f)
            {
                _selfLevitateDesiredVel.y = Mathf.Min(_selfLevitateDesiredVel.y, -3.5f);
            }

            _selfLevitateCurrentVel = Vector3.Lerp(_selfLevitateCurrentVel, _selfLevitateDesiredVel, Mathf.Clamp01(Time.deltaTime * 5.2f));

            if (_controller != null && _controller.enabled)
            {
                CollisionFlags flags = _controller.Move(_selfLevitateCurrentVel * Time.deltaTime);
                if ((flags & CollisionFlags.Sides) != 0)
                {
                    // Reflect horizontally away from walls cleanly so player never jams into geometry
                    _selfLevitateDesiredVel.x = -_selfLevitateDesiredVel.x;
                    _selfLevitateDesiredVel.z = -_selfLevitateDesiredVel.z;
                    _selfLevitateCurrentVel.x = -_selfLevitateCurrentVel.x * 0.7f;
                    _selfLevitateCurrentVel.z = -_selfLevitateCurrentVel.z * 0.7f;
                    _selfLevitateRetargetTimer = Mathf.Min(_selfLevitateRetargetTimer, 0.25f);
                }
                if ((flags & CollisionFlags.Above) != 0)
                {
                    _selfLevitateDesiredVel.y = -Mathf.Abs(_selfLevitateDesiredVel.y) - 1.5f;
                    _selfLevitateCurrentVel.y = -1.5f;
                }
            }

            if (bounds != null && !bounds.IsInsidePlayable(transform.position, 0.85f))
            {
                Vector3 clamped = bounds.ClampInsideBounds(transform.position, 0.95f, 0.45f, 9f);
                if (_controller != null && _controller.enabled)
                {
                    _controller.Move(clamped - transform.position);
                }
                PickNextSelfLevitationTarget();
            }

            _horizontalVelocity = new Vector3(_selfLevitateCurrentVel.x, 0f, _selfLevitateCurrentVel.z);
            _verticalVelocity = _selfLevitateCurrentVel.y;
            CurrentState = MovementState.Air;

            if (_selfLevitateTimer <= 0f)
            {
                CancelTelekinesisSelfLevitation();
            }
        }

        private void EnsureSafePlayablePosition()
        {
            var bounds = MageArena.World.MapPlayableBounds.Instance;
            if (bounds == null) return;
            Vector3 p = transform.position;
            Vector3 safe = bounds.ClampInsideBounds(p, 0.75f, 0.08f, 12f);
            if ((safe - p).sqrMagnitude > 0.0025f && _controller != null)
            {
                bool wasEn = _controller.enabled;
                _controller.enabled = false;
                transform.position = safe;
                _controller.enabled = wasEn;
            }
        }

        private void SpawnSelfLevitateVfx()
        {
            DestroySelfLevitateVfx();
            var go = new GameObject("VFX_Telekinesis_SelfLevitate");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            MageArena.Magic.SpellVfxHelper.SpawnTrailParticles(go, new Color(0.62f, 0.44f, 1.0f), 0.36f, 45f);
            _selfLevitateVfx = go;
        }

        private void DestroySelfLevitateVfx()
        {
            if (_selfLevitateVfx != null)
            {
                Destroy(_selfLevitateVfx);
                _selfLevitateVfx = null;
            }
        }

        public void StartSelfTornadoLift(float duration, float liftHeight = 4.5f)
        {
            _isMantling = false;
            _isSliding = false;
            _isDashing = false;
            _isSprinting = false;
            _isEnemyTornadoTrap = false;
            _tornadoLiftDuration = Mathf.Max(0.2f, duration);
            _tornadoLiftTimer = _tornadoLiftDuration;
            _tornadoStartY = transform.position.y;
            _tornadoTargetY = _tornadoStartY + liftHeight;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
        }

        /// <summary>
        /// Traps a victim hit by 223 Fire Tornado: lifts them smoothly to the peak, then holds them
        /// suspended in mid-air for holdDuration (2.0s) while spinning 2 full rotations (720 deg)
        /// and oscillating organically in XYZ like being shaken inside a raging vortex!
        /// </summary>
        public void StartEnemyTornadoTrap(Vector3 tornadoCenter, float liftHeight = 4.8f, float holdDuration = 2.0f)
        {
            const float liftPhase = 0.45f;
            _isMantling = false;
            _isSliding = false;
            _isDashing = false;
            _isSprinting = false;
            _isEnemyTornadoTrap = true;
            _enemyTornadoHoldDuration = Mathf.Max(0.5f, holdDuration);
            _tornadoLiftDuration = liftPhase + _enemyTornadoHoldDuration;
            _tornadoLiftTimer = _tornadoLiftDuration;
            _tornadoStartY = transform.position.y;
            _tornadoTargetY = _tornadoStartY + liftHeight;
            _enemyTornadoAnchor = new Vector3(
                Mathf.Lerp(transform.position.x, tornadoCenter.x, 0.45f),
                _tornadoTargetY,
                Mathf.Lerp(transform.position.z, tornadoCenter.z, 0.45f));
            _enemyTornadoStartYaw = _yaw;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _stunTimer = Mathf.Max(_stunTimer, _tornadoLiftDuration);
        }

        public void ApplyScreenShake(float intensity, float duration)
        {
            _screenShakeIntensity = Mathf.Max(_screenShakeIntensity, intensity);
            _screenShakeDuration = Mathf.Max(0.05f, duration);
            _screenShakeTimer = Mathf.Max(_screenShakeTimer, _screenShakeDuration);
        }

        public void ResetVelocityAndYaw(float yaw)
        {
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _externalPullVelocity = Vector3.zero;
            _isSliding = false;
            _isMantling = false;
            _isDashing = false;
            _isTelekinesisHeld = false;
            _telekinesisHolderClientId = ulong.MaxValue;
            _selfLevitateTimer = 0f;
            DestroySelfLevitateVfx();
            _yaw = yaw;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        public void SetDjCameraPose(float worldYaw, float pitchDegrees)
        {
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _externalPullVelocity = Vector3.zero;
            _isSliding = false;
            _isSprinting = false;
            _isCrouching = false;
            _isMantling = false;
            _isDashing = false;
            _yaw = worldYaw;
            _pitch = Mathf.Clamp(pitchDegrees, -maxPitch, maxPitch);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (cameraPivot != null)
            {
                cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            }
            CurrentState = MovementState.Idle;
        }

        public void ApplyAimKick(float pitchKickDegrees, float yawKickDegrees)
        {
            _pitch = Mathf.Clamp(_pitch + pitchKickDegrees, -maxPitch, maxPitch);
            _yaw += yawKickDegrees;
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (cameraPivot != null)
            {
                cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            }
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
            }
            if (cameraPivot == null && playerCamera != null)
            {
                cameraPivot = playerCamera.transform;
            }

            _yaw = transform.eulerAngles.y;
            ApplySavedSettings();
            MageArena.UI.GameSettings.OnSettingsChanged += ApplySavedSettings;
        }

        private void Start()
        {
            // Only lock cursor on Start() so remote network proxies (which disable this component in OnNetworkSpawn)
            // never hijack the local player's cursor!
            if (enabled)
            {
                LockCursor(true);
            }
        }

        private void OnDestroy()
        {
            Emotes.Dispose();
            MageArena.UI.GameSettings.OnSettingsChanged -= ApplySavedSettings;
        }

        private void OnDisable() => Emotes.Reset();

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Emotes.CloseWheel();
        }

        private void LateUpdate()
        {
            // Includes impulses and forced movement that do not originate from the keyboard.
            // Note: While held by Telekinesis (113), the victim IS allowed to use emotes!
            if (Time.timeScale == 0f || !_cursorLocked) return;
            if (Emotes.Active != MageEmote.None)
            {
                if (_isTelekinesisHeld)
                {
                    if (_isDashing || IsStunned || IsMantling) Emotes.Play(MageEmote.None);
                }
                else if (_isDashing || IsStunned || IsMantling || IsTelekinesisSelfLevitating ||
                    HorizontalSpeed > 0.08f || !IsGrounded || Emotes.LeftAnchor(transform.position))
                {
                    Emotes.Play(MageEmote.None);
                }
            }
        }

        private void ApplySavedSettings()
        {
            mouseSensitivity = MageArena.UI.GameSettings.MouseSensitivity;
        }

        private void Update()
        {
            if (IsDjing)
            {
                _horizontalVelocity = Vector3.zero;
                _verticalVelocity = 0f;
                _externalPullVelocity = Vector3.zero;
                _isSliding = false;
                _isSprinting = false;
                _isCrouching = false;
                _isMantling = false;
                _isDashing = false;
                CurrentState = MovementState.Idle;
                UpdateDimensions();
                if (_controller != null && _controller.enabled && !_controller.isGrounded)
                {
                    _controller.Move(new Vector3(0f, -2.5f * Time.deltaTime, 0f));
                }
                return;
            }

            if (IsMatchCountdownLocked)
            {
                _horizontalVelocity = Vector3.zero;
                _verticalVelocity = 0f;
                CurrentState = MovementState.Idle;
                // Keep CharacterController gently planted on floor so IsGrounded stays true (Idle pose, never Fall01!)
                if (_controller != null && _controller.enabled)
                {
                    _controller.Move(new Vector3(0f, -6.0f * Time.deltaTime, 0f));
                }
                if (AllowLookDuringCountdown)
                {
                    HandleCursorToggle();
                    if (Time.timeScale > 0f && _cursorLocked)
                    {
                        HandleLook();
                    }
                }
                return;
            }

            HandleCursorToggle();

            bool selectingEmote = !IsTelekinesisSelfLevitating && Emotes.ReadInput(this);
            if (Time.timeScale == 0f) return;
            if (_cursorLocked && !selectingEmote)
            {
                HandleLook();
            }

            if (_slideCooldownTimer > 0f)
            {
                _slideCooldownTimer -= Time.deltaTime;
            }

            if (_stunTimer > 0f)
            {
                _stunTimer -= Time.deltaTime;
            }

            if (_tornadoLiftTimer > 0f)
            {
                UpdateSelfTornadoLift();
                UpdateCameraFeedback();
                _externalPullVelocity = Vector3.zero;
                return;
            }

            if (_isTelekinesisHeld)
            {
                CanMantle = false;
                UpdateTelekinesisHeld();
                UpdateDimensions();
                UpdateCameraFeedback();
                _externalPullVelocity = Vector3.zero;
                return;
            }

            if (_selfLevitateTimer > 0f)
            {
                CanMantle = false;
                UpdateTelekinesisSelfLevitation();
                UpdateDimensions();
                UpdateCameraFeedback();
                _externalPullVelocity = Vector3.zero;
                return;
            }

            if (_isMantling)
            {
                UpdateMantle();
                UpdateCameraFeedback();
                _externalPullVelocity = Vector3.zero;
                return;
            }

            if (_isDashing)
            {
                _dashTimer -= Time.deltaTime;
                _controller.Move(_dashVelocity * Time.deltaTime);
                if (_dashTimer <= 0f)
                {
                    _isDashing = false;
                    _horizontalVelocity = new Vector3(_dashVelocity.x, 0f, _dashVelocity.z) * 0.45f;
                    _verticalVelocity = Mathf.Clamp(_dashVelocity.y * 0.35f, -5f, 8f);
                }
                UpdateCameraFeedback();
                _externalPullVelocity = Vector3.zero;
                return;
            }

            if (_stunTimer > 0f)
            {
                CanMantle = false;
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, Vector3.zero, 20f * Time.deltaTime);
                ApplyGravityAndMove();
                UpdateDimensions();
                UpdateState(Vector2.zero);
                UpdateCameraFeedback();
                return;
            }

            CanMantle = TryFindMantleTarget(out Vector3 mantleTarget, out Vector3 mantleWallStand);

            ReadMovementInputs(out Vector2 moveInput, out bool sprintPressed, out bool crouchPressed, out bool crouchHeld, out bool jumpPressed, out bool jumpHeld);

            if (sprintPressed)
            {
                _isSprinting = !_isSprinting;
                if (_isSprinting && _isCrouching && CanStandUp())
                {
                    _isCrouching = false;
                }
            }

            if (moveInput.sqrMagnitude < 0.01f && !_isSliding)
            {
                _isSprinting = false;
            }

            if (jumpPressed)
            {
                _jumpBufferTimer = jumpBufferTime;
            }
            else if (_jumpBufferTimer > 0f)
            {
                _jumpBufferTimer -= Time.deltaTime;
            }

            if (CanMantle && jumpHeld)
            {
                StartMantle(mantleTarget, mantleWallStand);
                UpdateCameraFeedback();
                return;
            }

            if (IsGrounded)
            {
                _coyoteTimer = coyoteTime;
                if (_verticalVelocity < 0f)
                {
                    // Keep sufficient downward stick force on slopes/stairs so sprinting down 26-35° ramps never detaches
                    _verticalVelocity = -Mathf.Max(3.5f, HorizontalSpeed * 0.85f);
                }
            }
            else
            {
                _coyoteTimer -= Time.deltaTime;
            }

            HandleSlideAndCrouch(moveInput, crouchPressed, crouchHeld);
            HandleHorizontalMovement(moveInput);
            HandleJump();
            ApplyGravityAndMove();
            UpdateDimensions();
            UpdateState(moveInput);
            UpdateCameraFeedback();
        }

        private void HandleCursorToggle()
        {
            if (!AllowEscapeCursorToggle) return;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                LockCursor(!_cursorLocked);
            }
        }

        private void LockCursor(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleLook()
        {
            var mouse = Mouse.current;
            if (mouse == null || cameraPivot == null) return;

            Vector2 delta = mouse.delta.ReadValue();
            _yaw += delta.x * mouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - delta.y * mouseSensitivity, -maxPitch, maxPitch);

            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void ReadMovementInputs(out Vector2 moveInput, out bool sprintPressed, out bool crouchPressed, out bool crouchHeld, out bool jumpPressed, out bool jumpHeld)
        {
            moveInput = Vector2.zero;
            sprintPressed = false;
            crouchPressed = false;
            crouchHeld = false;
            jumpPressed = false;
            jumpHeld = false;

            var kb = Keyboard.current;
            if (kb == null) return;

            float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            moveInput = Vector2.ClampMagnitude(new Vector2(x, y), 1f);

            sprintPressed = kb.leftShiftKey.wasPressedThisFrame;
            crouchPressed = kb.leftCtrlKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame;
            crouchHeld = kb.leftCtrlKey.isPressed || kb.cKey.isPressed;
            jumpPressed = kb.spaceKey.wasPressedThisFrame;
            jumpHeld = kb.spaceKey.isPressed;
        }

        private void HandleSlideAndCrouch(Vector2 moveInput, bool crouchPressed, bool crouchHeld)
        {
            if (!_isSliding && crouchPressed && IsGrounded && _slideCooldownTimer <= 0f && _isSprinting && moveInput.sqrMagnitude > 0.01f)
            {
                Vector3 dir = (transform.right * moveInput.x + transform.forward * moveInput.y);
                _slideDirection = dir.normalized;
                _isSliding = true;
                _isSprinting = false;
                _isCrouching = true;
                _slideTimer = slideDuration;
                float slideMult = Mathf.Clamp(TeamBuffSpeedMultiplier, 0.85f, 1.5f);
                _horizontalVelocity = _slideDirection * Mathf.Max(slideInitialSpeed * slideMult, HorizontalSpeed + 3f);
                return;
            }

            if (_isSliding)
            {
                _slideTimer -= Time.deltaTime;
                float t = 1f - Mathf.Clamp01(_slideTimer / slideDuration);
                float slideMult = Mathf.Clamp(TeamBuffSpeedMultiplier, 0.85f, 1.5f);
                float targetSlideSpeed = Mathf.Lerp(slideInitialSpeed, slideMinSpeed, t) * slideMult;
                _horizontalVelocity = _slideDirection * targetSlideSpeed;

                if (_slideTimer <= 0f || (!IsGrounded && _verticalVelocity > 0.5f))
                {
                    StopSlide(crouchHeld);
                }
            }
            else
            {
                if (crouchHeld)
                {
                    _isCrouching = true;
                    _isSprinting = false;
                }
                else if (_isCrouching && CanStandUp())
                {
                    _isCrouching = false;
                }
            }
        }

        private void StopSlide(bool keepCrouch)
        {
            _isSliding = false;
            _slideCooldownTimer = slideCooldown;
            _isCrouching = keepCrouch || !CanStandUp();
            _isSprinting = !_isCrouching;
        }

        private void HandleHorizontalMovement(Vector2 moveInput)
        {
            if (_isSliding) return;

            Vector3 desiredDir = (transform.right * moveInput.x + transform.forward * moveInput.y);
            bool hasInput = desiredDir.sqrMagnitude > 0.001f;

            float speedMult = Mathf.Clamp(ExternalSpeedMultiplier * TeamBuffSpeedMultiplier, 0.1f, 2.2f);
            float targetSpeed = 0f;
            if (hasInput)
            {
                if (_isCrouching) targetSpeed = crouchSpeed * speedMult;
                else if (_isSprinting) targetSpeed = sprintSpeed * speedMult;
                else targetSpeed = walkSpeed * speedMult;
            }

            if (IsGrounded)
            {
                if (!hasInput)
                {
                    _currentGroundSpeed = 0f;
                    _smoothedMoveDir = Vector3.zero;
                    _horizontalVelocity = Vector3.zero;
                    return;
                }

                Vector3 dirNorm = desiredDir.normalized;
                if (_smoothedMoveDir.sqrMagnitude < 0.01f)
                {
                    _smoothedMoveDir = dirNorm;
                    _currentGroundSpeed = targetSpeed;
                }
                else
                {
                    float dot = Vector3.Dot(_smoothedMoveDir.normalized, dirNorm);
                    if (dot < -0.35f)
                    {
                        _currentGroundSpeed = Mathf.Min(_currentGroundSpeed, targetSpeed * sharpTurnSpeedFactor);
                        _smoothedMoveDir = dirNorm;
                    }
                    else
                    {
                        _smoothedMoveDir = Vector3.Slerp(_smoothedMoveDir.normalized, dirNorm, 8f * Time.deltaTime);
                    }
                }

                if (_currentGroundSpeed > targetSpeed)
                {
                    _currentGroundSpeed = targetSpeed;
                }
                _currentGroundSpeed = Mathf.MoveTowards(_currentGroundSpeed, targetSpeed, sharpTurnRecoveryRate * Time.deltaTime);
                _horizontalVelocity = dirNorm * _currentGroundSpeed;
            }
            else
            {
                Vector3 targetVel = hasInput ? desiredDir.normalized * targetSpeed : Vector3.zero;
                if (hasInput)
                {
                    _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVel, airAcceleration * Time.deltaTime);
                }
            }
        }

        private void HandleJump()
        {
            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _coyoteTimer = 0f;
                _jumpBufferTimer = 0f;

                if (_isSliding)
                {
                    _horizontalVelocity *= slideJumpBoost;
                    StopSlide(false);
                }
            }
        }

        private void ApplyGravityAndMove()
        {
            bool wasGroundedBeforeMove = IsGrounded && _verticalVelocity <= 0.1f;

            _verticalVelocity += gravity * Time.deltaTime;
            Vector3 velocity = _horizontalVelocity + _externalPullVelocity + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);

            // Prevent high-speed sprinting players from phasing through remote players across network interpolation frames!
            ResolvePlayerToPlayerCollision();

            // Smooth slope/stair descent snap: prevents bouncing or losing grounded state when running down stairs
            if (wasGroundedBeforeMove && !IsGrounded && _verticalVelocity <= 0f)
            {
                float snapCheckDist = _controller.stepOffset + 0.25f;
                Vector3 rayStart = transform.position + Vector3.up * (_controller.radius + 0.05f);
                if (Physics.SphereCast(rayStart, _controller.radius * 0.85f, Vector3.down, out RaycastHit hit, snapCheckDist, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    float minWalkableY = Mathf.Cos(_controller.slopeLimit * Mathf.Deg2Rad);
                    if (hit.normal.y >= minWalkableY && hit.distance > 0.01f)
                    {
                        _controller.Move(Vector3.down * (hit.distance + 0.02f));
                        _verticalVelocity = -Mathf.Max(3.5f, HorizontalSpeed * 0.85f);
                    }
                }
            }

            _externalPullVelocity = Vector3.MoveTowards(_externalPullVelocity, Vector3.zero, 18f * Time.deltaTime);
        }

        private void ResolvePlayerToPlayerCollision()
        {
            if (_controller == null || !_controller.enabled) return;
            var allNet = FindObjectsByType<MageArena.Multiplayer.NetworkPlayerController>();
            if (allNet == null || allNet.Length <= 1) return;

            float myRadius = _controller.radius;
            Vector3 myPos = transform.position;

            for (int i = 0; i < allNet.Length; i++)
            {
                var other = allNet[i];
                if (other == null || other.gameObject == gameObject || other.IsDead.Value) continue;
                Vector3 otherPos = other.transform.position;

                // Vertical capsule overlap check
                if (Mathf.Abs(myPos.y - otherPos.y) > 1.85f) continue;

                Vector3 delta = myPos - otherPos;
                delta.y = 0f;
                float dist = delta.magnitude;
                float minDist = myRadius * 2f + 0.14f;
                if (dist < minDist)
                {
                    Vector3 pushDir = dist > 0.001f ? (delta / dist) : -transform.forward;
                    pushDir.y = 0f;
                    pushDir.Normalize();
                    float overlap = minDist - dist;
                    _controller.Move(pushDir * (overlap + 0.02f));
                    myPos = transform.position;

                    // Cancel inward sprint momentum so players solidly block each other instead of tunneling through
                    float inward = Vector3.Dot(_horizontalVelocity, -pushDir);
                    if (inward > 0f)
                    {
                        _horizontalVelocity += pushDir * inward;
                    }
                }
            }
        }

        private void UpdateSelfTornadoLift()
        {
            _tornadoLiftTimer -= Time.deltaTime;
            float elapsed = _tornadoLiftDuration - Mathf.Max(0f, _tornadoLiftTimer);

            if (_isEnemyTornadoTrap)
            {
                const float liftPhase = 0.45f;
                Vector3 desiredPos;
                if (elapsed < liftPhase)
                {
                    float lt = Mathf.Clamp01(elapsed / liftPhase);
                    float easeOut = 1f - Mathf.Pow(1f - lt, 2.4f);
                    desiredPos = new Vector3(
                        Mathf.Lerp(transform.position.x, _enemyTornadoAnchor.x, Time.deltaTime * 6f),
                        Mathf.Lerp(_tornadoStartY, _tornadoTargetY, easeOut),
                        Mathf.Lerp(transform.position.z, _enemyTornadoAnchor.z, Time.deltaTime * 6f));
                }
                else
                {
                    // Hold suspended at peak for 2.0s: 2 full 360-deg spins (720 deg) + floating turbulent XYZ shake!
                    float holdElapsed = elapsed - liftPhase;
                    float holdT = Mathf.Clamp01(holdElapsed / Mathf.Max(0.1f, _enemyTornadoHoldDuration));

                    // Smooth 2 full revolutions (720 degrees) around vertical axis
                    _yaw = _enemyTornadoStartYaw + holdT * 720f;
                    transform.rotation = Quaternion.Euler(0f, _yaw, 0f);

                    // Chaotic floating XYZ displacement as if violently buffeted inside the fire tornado
                    float shakeX = Mathf.Sin(holdElapsed * 7.4f) * 0.44f + Mathf.Cos(holdElapsed * 13.8f) * 0.18f;
                    float shakeY = Mathf.Sin(holdElapsed * 8.6f) * 0.28f + Mathf.Cos(holdElapsed * 15.2f) * 0.10f;
                    float shakeZ = Mathf.Cos(holdElapsed * 6.8f) * 0.44f + Mathf.Sin(holdElapsed * 12.4f) * 0.18f;
                    desiredPos = _enemyTornadoAnchor + new Vector3(shakeX, shakeY, shakeZ);
                }

                _controller.Move(desiredPos - transform.position);
                CurrentState = MovementState.Air;
                if (_tornadoLiftTimer <= 0f)
                {
                    _isEnemyTornadoTrap = false;
                    _verticalVelocity = -2f;
                }
                return;
            }

            float t = Mathf.Clamp01(elapsed / _tornadoLiftDuration);
            // Smooth rise to peak, hover, gentle drop near end
            float liftCurve = Mathf.Sin(t * Mathf.PI);
            float desiredY = Mathf.Lerp(_tornadoStartY, _tornadoTargetY, liftCurve);
            float deltaY = desiredY - transform.position.y;
            _controller.Move(new Vector3(0f, deltaY, 0f));
            CurrentState = MovementState.Air;
            if (_tornadoLiftTimer <= 0f)
            {
                _verticalVelocity = 0f;
            }
        }

        private void UpdateDimensions()
        {
            float targetHeight = _isCrouching ? crouchHeight : standingHeight;
            _controller.height = Mathf.Lerp(_controller.height, targetHeight, 14f * Time.deltaTime);
            _controller.center = new Vector3(0f, _controller.height * 0.5f, 0f);

            if (cameraPivot != null)
            {
                float targetCamY = _isCrouching ? crouchCameraY : standingCameraY;
                Vector3 pos = cameraPivot.localPosition;
                pos.y = Mathf.Lerp(pos.y, targetCamY, 14f * Time.deltaTime);
                cameraPivot.localPosition = pos;
            }
        }

        private bool CanStandUp()
        {
            float radius = _controller.radius * 0.9f;
            Vector3 bottom = transform.position + Vector3.up * (crouchHeight * 0.5f);
            Vector3 top = transform.position + Vector3.up * (standingHeight - radius);
            return !Physics.CheckCapsule(bottom, top, radius, obstacleMask, QueryTriggerInteraction.Ignore);
        }

        private bool TryFindMantleTarget(out Vector3 targetPos, out Vector3 wallStandPos)
        {
            targetPos = Vector3.zero;
            wallStandPos = transform.position;
            if (_isMantling) return false;

            Vector3 originLow = transform.position + Vector3.up * mantleMinHeight;
            Vector3 originMid = transform.position + Vector3.up * 1.15f;

            bool hitWall = Physics.Raycast(originLow, transform.forward, out RaycastHit wallHit, mantleReachDistance, obstacleMask, QueryTriggerInteraction.Ignore)
                        || Physics.Raycast(originMid, transform.forward, out wallHit, mantleReachDistance, obstacleMask, QueryTriggerInteraction.Ignore);

            if (!hitWall || Vector3.Dot(wallHit.normal, Vector3.up) > 0.5f)
            {
                return false;
            }

            Vector3 wallNormalXZ = new Vector3(wallHit.normal.x, 0f, wallHit.normal.z);
            if (wallNormalXZ.sqrMagnitude < 0.001f) wallNormalXZ = -transform.forward;
            wallNormalXZ.Normalize();

            // Stand cleanly OUTSIDE the wall face during the vertical pull-up so the body never clips into geometry!
            float standoff = _controller.radius + 0.14f;
            wallStandPos = new Vector3(
                wallHit.point.x + wallNormalXZ.x * standoff,
                transform.position.y,
                wallHit.point.z + wallNormalXZ.z * standoff);

            Vector3 ledgeRayStart = new Vector3(
                wallHit.point.x - wallNormalXZ.x * 0.28f,
                transform.position.y + mantleMaxHeight,
                wallHit.point.z - wallNormalXZ.z * 0.28f);

            if (!Physics.Raycast(ledgeRayStart, Vector3.down, out RaycastHit topHit, mantleMaxHeight - mantleMinHeight + 0.25f, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (topHit.normal.y < 0.72f)
            {
                return false;
            }

            float heightDiff = topHit.point.y - transform.position.y;
            if (heightDiff < mantleMinHeight || heightDiff > mantleMaxHeight)
            {
                return false;
            }

            Vector3 candidate = topHit.point + Vector3.up * 0.04f;
            float r = _controller.radius * 0.9f;
            Vector3 p1 = candidate + Vector3.up * r;
            Vector3 p2 = candidate + Vector3.up * (standingHeight - r);
            if (Physics.CheckCapsule(p1, p2, r, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            targetPos = candidate;
            return true;
        }

        private void StartMantle(Vector3 targetPos, Vector3 wallStandPos)
        {
            _isMantling = true;
            _isSliding = false;
            _isCrouching = false;
            _isSprinting = false;
            _mantleTimer = 0f;
            _mantleStartPos = transform.position;
            _mantleWallStandPos = wallStandPos;
            _mantleEndPos = targetPos;
            _mantleHeightDiff = Mathf.Max(0f, targetPos.y - transform.position.y);

            if (_mantleHeightDiff <= 1.25f)
            {
                _activeMantleDuration = mantleDurationLow;
            }
            else if (_mantleHeightDiff <= 1.95f)
            {
                _activeMantleDuration = mantleDurationMid;
            }
            else
            {
                _activeMantleDuration = mantleDurationHigh;
            }

            _verticalVelocity = 0f;
            _horizontalVelocity = Vector3.zero;
            _jumpBufferTimer = 0f;
            _coyoteTimer = 0f;
            CurrentState = MovementState.Mantle;
        }

        private void UpdateMantle()
        {
            _mantleTimer += Time.deltaTime;
            float t = Mathf.Clamp01(_mantleTimer / Mathf.Max(0.05f, _activeMantleDuration));

            float settleT = Mathf.Clamp01(t / 0.16f);
            float verticalT;
            float stepOverT;

            if (_mantleHeightDiff <= 1.25f)
            {
                // Knee-height vault: crisp vertical lift outside wall (0..0.56), then smooth step onto ledge (0.50..1.0)
                verticalT = Mathf.Clamp01(t / 0.56f);
                stepOverT = Mathf.Clamp01((t - 0.48f) / 0.52f);
            }
            else
            {
                // Head/high ledge: lock grip outside wall (0..0.14), athletic pull straight UP outside wall (0.14..0.72),
                // then step cleanly over the lip onto the top surface (0.68..1.0) — zero wall clipping, zero levitation!
                verticalT = Mathf.Clamp01((t - 0.14f) / 0.58f);
                stepOverT = Mathf.Clamp01((t - 0.68f) / 0.32f);
            }

            float settleSmooth = settleT * settleT * (3f - 2f * settleT);
            float verticalSmooth = verticalT * verticalT * (3f - 2f * verticalT);
            float stepOverSmooth = stepOverT * stepOverT * (3f - 2f * stepOverT);

            Vector3 startXZ = new Vector3(_mantleStartPos.x, 0f, _mantleStartPos.z);
            Vector3 wallXZ = new Vector3(_mantleWallStandPos.x, 0f, _mantleWallStandPos.z);
            Vector3 endXZ = new Vector3(_mantleEndPos.x, 0f, _mantleEndPos.z);

            Vector3 climbXZ = Vector3.Lerp(startXZ, wallXZ, settleSmooth);
            Vector3 xz = Vector3.Lerp(climbXZ, endXZ, stepOverSmooth);
            float y = Mathf.Lerp(_mantleStartPos.y, _mantleEndPos.y, verticalSmooth);

            Vector3 nextPos = new Vector3(xz.x, y, xz.z);
            _controller.enabled = false;
            transform.position = nextPos;
            _controller.enabled = true;

            if (t >= 1f)
            {
                _isMantling = false;
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
                _verticalVelocity = -2f;
            }
        }

        private void UpdateState(Vector2 moveInput)
        {
            if (_isMantling) CurrentState = MovementState.Mantle;
            else if (_isSliding) CurrentState = MovementState.Slide;
            else if (!IsGrounded) CurrentState = MovementState.Air;
            else if (_isCrouching) CurrentState = MovementState.Crouch;
            else if (moveInput.sqrMagnitude < 0.01f && HorizontalSpeed < 0.2f) CurrentState = MovementState.Idle;
            else if (_isSprinting) CurrentState = MovementState.Sprint;
            else CurrentState = MovementState.Walk;
        }

        private void UpdateCameraFeedback()
        {
            if (playerCamera == null) return;

            float targetFov = baseFov;
            if (CurrentState == MovementState.Slide) targetFov = slideFov;
            else if (CurrentState == MovementState.Sprint) targetFov = sprintFov;

            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, 10f * Time.deltaTime);

            float targetRoll = _isSliding ? slideCameraTilt : 0f;
            if (IsPureStunned)
            {
                // Subtle dizzy head sway while stunned
                targetRoll += Mathf.Sin(Time.time * 7.5f) * 4.5f;
            }
            else if (IsTelekinesisAirborne)
            {
                targetRoll += Mathf.Sin(Time.time * 3.4f) * 3.2f;
            }
            if (_screenShakeTimer > 0f)
            {
                _screenShakeTimer = Mathf.Max(0f, _screenShakeTimer - Time.deltaTime);
                float ratio = _screenShakeTimer / Mathf.Max(0.01f, _screenShakeDuration);
                targetRoll += Mathf.Sin(Time.time * 58f) * (_screenShakeIntensity * 14f * ratio);
            }
            Vector3 euler = playerCamera.transform.localEulerAngles;
            float currentZ = euler.z > 180f ? euler.z - 360f : euler.z;
            float nextZ = Mathf.Lerp(currentZ, targetRoll, 16f * Time.deltaTime);
            playerCamera.transform.localEulerAngles = new Vector3(euler.x, euler.y, nextZ);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.collider == null) return;

            // Push physical decorative props with body (tables feel heavy, chairs/small props slide/fly easily!)
            var prop = hit.collider.GetComponentInParent<MageArena.World.PhysicalProp>();
            if (prop != null)
            {
                Vector3 bodyDir = hit.moveDirection;
                bodyDir.y = 0f;
                if (bodyDir.sqrMagnitude < 0.01f) bodyDir = transform.forward;
                prop.ApplyBodyPush(bodyDir, Mathf.Max(HorizontalSpeed, 3.8f), _isSliding, _isSprinting);
                return;
            }

            var limb = hit.collider.GetComponent<MageArena.Visuals.MageRagdollLimb>();
            if (limb == null || limb.Corpse == null) return;

            Vector3 pushDir = hit.moveDirection;
            pushDir.y = 0f;
            if (pushDir.sqrMagnitude < 0.01f) pushDir = transform.forward;
            pushDir.Normalize();

            float speed = Mathf.Max(HorizontalSpeed, 4.5f);
            float kickMult = _isSliding ? 2.1f : (_isSprinting ? 1.55f : 1.15f);
            limb.Corpse.ApplyPlayerKick(limb.Body, pushDir * (speed * kickMult));
        }
    }
}
