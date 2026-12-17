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
        private Vector3 _externalPullVelocity;

        public MovementState CurrentState { get; private set; } = MovementState.Idle;
        public float HorizontalSpeed => new Vector3(_horizontalVelocity.x, 0f, _horizontalVelocity.z).magnitude;
        public Vector2 LocalHorizontalVelocity => new Vector2(Vector3.Dot(_horizontalVelocity, transform.right), Vector3.Dot(_horizontalVelocity, transform.forward));
        public float VerticalVelocity => _verticalVelocity;
        public float LookPitch => _pitch;
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsMantling => _isMantling;
        public float MantleNormalizedProgress => _isMantling ? Mathf.Clamp01(_mantleTimer / Mathf.Max(0.05f, _activeMantleDuration)) : 0f;
        public bool IsStunned => _stunTimer > 0f || _tornadoLiftTimer > 0f;
        public bool IsInSelfTornado => _tornadoLiftTimer > 0f;
        public bool IsCursorLocked => _cursorLocked;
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

        public void StartSelfTornadoLift(float duration, float liftHeight = 4.5f)
        {
            _isMantling = false;
            _isSliding = false;
            _isDashing = false;
            _isSprinting = false;
            _tornadoLiftDuration = Mathf.Max(0.2f, duration);
            _tornadoLiftTimer = _tornadoLiftDuration;
            _tornadoStartY = transform.position.y;
            _tornadoTargetY = _tornadoStartY + liftHeight;
            _horizontalVelocity = Vector3.zero;
            _verticalVelocity = 0f;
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
            LockCursor(true);
        }

        private void OnDestroy()
        {
            MageArena.UI.GameSettings.OnSettingsChanged -= ApplySavedSettings;
        }

        private void ApplySavedSettings()
        {
            mouseSensitivity = MageArena.UI.GameSettings.MouseSensitivity;
        }

        private void Update()
        {
            HandleCursorToggle();

            if (_cursorLocked)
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
                _horizontalVelocity = _slideDirection * Mathf.Max(slideInitialSpeed, HorizontalSpeed + 3f);
                return;
            }

            if (_isSliding)
            {
                _slideTimer -= Time.deltaTime;
                float t = 1f - Mathf.Clamp01(_slideTimer / slideDuration);
                float targetSlideSpeed = Mathf.Lerp(slideInitialSpeed, slideMinSpeed, t);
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

            float speedMult = Mathf.Clamp(ExternalSpeedMultiplier, 0.1f, 2f);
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

        private void UpdateSelfTornadoLift()
        {
            _tornadoLiftTimer -= Time.deltaTime;
            float elapsed = _tornadoLiftDuration - Mathf.Max(0f, _tornadoLiftTimer);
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
            Vector3 euler = playerCamera.transform.localEulerAngles;
            float currentZ = euler.z > 180f ? euler.z - 360f : euler.z;
            float nextZ = Mathf.Lerp(currentZ, targetRoll, 12f * Time.deltaTime);
            playerCamera.transform.localEulerAngles = new Vector3(euler.x, euler.y, nextZ);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.collider == null) return;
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
