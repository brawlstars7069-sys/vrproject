using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.Movement;

namespace MageArena.Visuals
{
    [DefaultExecutionOrder(20)]
    public class MageVisualSync : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MageMovementController movement;
        [SerializeField] private Animator animator;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Renderer[] bodyRenderers;

        [Header("First / Third Person Toggle (V)")]
        [SerializeField] private bool thirdPersonView = false;
        [SerializeField] private Vector3 firstPersonCamLocalPos = new Vector3(0f, 1.52f, 0f);
        [SerializeField] private Vector3 thirdPersonCamOffset = new Vector3(0.45f, 1.85f, -3.2f);
        [SerializeField] private float cameraLerpSpeed = 12f;

        [Header("Ground Contact & Slide Pose")]
        [Tooltip("Height from the sole of the boot up to the LeftFoot/RightFoot bone pivot.")]
        [SerializeField] private float footSoleOffset = 0.105f;
        [SerializeField] private float groundOffsetSmoothSpeed = 22f;
        [SerializeField] private LayerMask groundLayerMask = ~0;
        [SerializeField] private float slideSpineLeanDeg = -18f;
        [SerializeField] private float slideChestLeanDeg = -8f;
        [SerializeField] private float slideFrontLegExtendDeg = -22f;

        [Header("Fallback Robe Skirt Avoidance (used only if MageClothPhysics is absent)")]
        [SerializeField] private float skirtMaxPushAngle = 55f;
        [SerializeField] private float skirtSmoothSpeed = 16f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int VerticalVelHash = Animator.StringToHash("VerticalVelocity");
        private static readonly int MantleProgressHash = Animator.StringToHash("MantleProgress");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int IsSlidingHash = Animator.StringToHash("IsSliding");
        private static readonly int IsCrouchingHash = Animator.StringToHash("IsCrouching");
        private static readonly int IsMantlingHash = Animator.StringToHash("IsMantling");
        private static readonly int IsStunnedHash = Animator.StringToHash("IsStunned");
        private static readonly int IsChannelingHash = Animator.StringToHash("IsChanneling");
        private static readonly int Cast1HHash = Animator.StringToHash("Cast1H");
        private static readonly int Cast2HHash = Animator.StringToHash("Cast2H");
        private static readonly int CastCallHash = Animator.StringToHash("CastCall");
        private static readonly int CastOmniHash = Animator.StringToHash("CastOmni");
        private static readonly int MeleeHash = Animator.StringToHash("Melee");

        private CharacterController _controller;
        private Component _clothPhysics;
        private MageBodyEmotes _emoteRig;
        private float _slideBlend;
        private float _currentVisualYOffset;
        private string _debugPoseOverride;

        public float CurrentGroundY { get; private set; }
        public bool IsVisuallyGrounded { get; private set; } = true;
        public bool IsThirdPerson => thirdPersonView;
        public bool IsRemoteProxy { get; private set; }

        public void SetRemoteProxyMode(bool isRemote)
        {
            IsRemoteProxy = isRemote;
            if (isRemote)
            {
                thirdPersonView = true;
                ApplyVisibilityMode();
            }
        }

        public void ApplyNetworkAnimState(float speed, bool grounded, bool sliding, bool crouching, bool mantling, bool stunned, bool channeling)
        {
            if (animator == null || animator.runtimeAnimatorController == null || !animator.enabled) return;
            animator.SetFloat(SpeedHash, speed, 0.08f, Time.deltaTime);
            animator.SetFloat(MoveXHash, 0f, 0.1f, Time.deltaTime);
            animator.SetFloat(MoveYHash, speed, 0.08f, Time.deltaTime);
            animator.SetFloat(VerticalVelHash, grounded ? 0f : -3f, 0.1f, Time.deltaTime);
            animator.SetBool(IsGroundedHash, grounded);
            animator.SetBool(IsSlidingHash, sliding);
            animator.SetBool(IsCrouchingHash, crouching);
            animator.SetBool(IsMantlingHash, mantling);
            animator.SetBool(IsStunnedHash, stunned);
            animator.SetBool(IsChannelingHash, channeling);
            _slideBlend = Mathf.Lerp(_slideBlend, sliding ? 1f : 0f, 14f * Time.deltaTime);
        }

        public void TriggerMelee()
        {
            if (animator != null && animator.enabled) animator.SetTrigger(MeleeHash);
        }

        public void TriggerCast(MageArena.Magic.SpellDefinition spell, bool isSelfCast)
        {
            if (animator == null || !animator.enabled || spell == null) return;

            if (isSelfCast)
            {
                animator.SetTrigger(CastOmniHash);
                return;
            }

            switch (spell.lmbBehavior)
            {
                case MageArena.Magic.SpellLmbBehavior.WaterBolt:
                case MageArena.Magic.SpellLmbBehavior.StormBolt:
                case MageArena.Magic.SpellLmbBehavior.Fireball:
                case MageArena.Magic.SpellLmbBehavior.ShockingWater:
                    animator.SetTrigger(Cast1HHash);
                    break;
                case MageArena.Magic.SpellLmbBehavior.ChainLightning:
                case MageArena.Magic.SpellLmbBehavior.ElectricWhirlpool:
                case MageArena.Magic.SpellLmbBehavior.TripleLightning:
                case MageArena.Magic.SpellLmbBehavior.SkyWrathAoE:
                case MageArena.Magic.SpellLmbBehavior.FireTornado:
                    animator.SetTrigger(CastCallHash);
                    break;
                default:
                    animator.SetTrigger(Cast2HHash);
                    break;
            }
        }

        public void SetChanneling(bool channeling)
        {
            if (animator != null && animator.enabled) animator.SetBool(IsChannelingHash, channeling);
        }

        public void SetDebugPoseOverride(string pose)
        {
            _debugPoseOverride = string.IsNullOrEmpty(pose) ? null : pose;
            if (animator == null || !animator.enabled) return;
            if (_debugPoseOverride == null) return;

            bool isCrouch = _debugPoseOverride == "Crouch";
            bool isSlide = _debugPoseOverride == "Slide";
            bool isChannel = _debugPoseOverride == "CastChannel";

            animator.SetBool(IsGroundedHash, true);
            animator.SetBool(IsCrouchingHash, isCrouch);
            animator.SetBool(IsSlidingHash, isSlide);
            animator.SetBool(IsMantlingHash, false);
            animator.SetBool(IsStunnedHash, false);
            animator.SetBool(IsChannelingHash, isChannel);
            animator.SetFloat(SpeedHash, _debugPoseOverride == "Sprint" ? 10.5f : (isSlide ? 12f : 0f));

            if (isChannel)
            {
                animator.Play("Locomotion", 0, 0f);
                animator.Play("CastChannel", 1, 0.25f);
            }
            else if (_debugPoseOverride == "Cast2H")
            {
                animator.Play("Locomotion", 0, 0f);
                animator.Play("CastDirect2H", 1, 0.35f);
            }
            else if (isCrouch)
            {
                animator.Play("Crouch", 0, 0.25f);
                animator.Play("Empty", 1, 0f);
            }
            else if (isSlide)
            {
                animator.Play("Slide", 0, 0.25f);
                animator.Play("Empty", 1, 0f);
                _slideBlend = 1f;
            }
            else if (_debugPoseOverride == "Sprint")
            {
                animator.Play("Locomotion", 0, 0.25f);
                animator.Play("Empty", 1, 0f);
            }
            else if (_debugPoseOverride == "Idle")
            {
                animator.Play("Locomotion", 0, 0f);
                animator.Play("Empty", 1, 0f);
                _slideBlend = 0f;
            }

            if (!isSlide) _slideBlend = 0f;
            animator.Update(0.05f);
            ApplySlidePoseAndGrounding(instant: true);
        }

        private Transform _hips;
        private Transform _spine;
        private Transform _chest;
        private Transform _head;
        private Transform _leftUpperLeg;
        private Transform _rightLowerLeg;
        private float _smoothStrafeBank;
        private float _smoothLookPitch;
        private Transform _leftFoot;
        private Transform _rightFoot;
        private Transform _leftUpperArm;
        private Transform _leftLowerArm;
        private Transform _leftHand;
        private Transform _rightUpperArm;
        private Transform _rightLowerArm;
        private Transform _rightHand;
        private Transform[] _legPoints;
        private readonly List<Transform> _skirtBones = new List<Transform>();
        private readonly List<Quaternion> _skirtBaseLocalRots = new List<Quaternion>();
        private float[] _skirtCurrentAngles;

        // Team skin swap (Red default vs Blue Mage Robe)
        private readonly Dictionary<Renderer, Material[]> _originalBodyMaterials = new Dictionary<Renderer, Material[]>();
        private bool _isBlueTeamRobe;

        // 3rd-person CTF flag-carrying pose & waving flag prop
        private bool _isCarryingFlag;
        private int _carriedFlagTeam;
        private float _flagCarryBlend;
        private GameObject _carriedFlag3P;
        private Renderer[] _carriedFlag3PCloth;
        private Renderer[] _carriedFlag3PAllRenderers;

        private MageHoodEyesController FindHoodEyesController()
        {
            var eyes = GetComponentInChildren<MageHoodEyesController>(true);
            if (eyes == null) eyes = GetComponentInParent<MageHoodEyesController>(true);
            return eyes;
        }

        public void SetTeamRobeBlue(bool isBlue)
        {
            if (isBlue != _isBlueTeamRobe || _originalBodyMaterials.Count == 0)
            {
                var eyes = FindHoodEyesController();
                if (eyes != null) eyes.SetBlueTeam(isBlue);
            }
            if (_isBlueTeamRobe == isBlue && _originalBodyMaterials.Count > 0) return;
            _isBlueTeamRobe = isBlue;

            if (bodyRenderers == null || bodyRenderers.Length == 0)
            {
                bodyRenderers = GetComponentsInChildren<Renderer>(true);
            }

            var blueMat = isBlue ? Resources.Load<Material>("CTF/Mat_Mage_Robe_Blue") : null;
            foreach (var r in bodyRenderers)
            {
                if (r == null) continue;
                if (_carriedFlag3P != null && r.transform.IsChildOf(_carriedFlag3P.transform)) continue;
                if (r.gameObject.name.Contains("HoodEye") || r.gameObject.name.Contains("HoodVoid")) continue;

                if (!_originalBodyMaterials.ContainsKey(r))
                {
                    _originalBodyMaterials[r] = r.sharedMaterials;
                }

                var orig = _originalBodyMaterials[r];
                if (!isBlue || blueMat == null)
                {
                    r.sharedMaterials = orig;
                }
                else
                {
                    var mats = new Material[orig.Length];
                    for (int i = 0; i < orig.Length; i++)
                    {
                        bool isRobe = orig[i] != null
                            && !orig[i].name.Contains("HoodVoid")
                            && !orig[i].name.Contains("Trousers")
                            && !r.gameObject.name.Contains("Trousers")
                            && (orig[i].name.Contains("Robe") || orig[i].name.Contains("Mage"));
                        mats[i] = isRobe ? blueMat : orig[i];
                    }
                    r.sharedMaterials = mats;
                }
            }
        }

        public void SetCarryingFlag(bool carrying, int flagTeam)
        {
            _isCarryingFlag = carrying;
            if (carrying && flagTeam != 0) _carriedFlagTeam = flagTeam;

            if (carrying && _carriedFlag3P == null)
            {
                _carriedFlag3P = CtfFlagVisualBuilder.CreateCarriedFlagProp(
                    transform, "CarriedFlag3P", poleLength: 2.30f, clothWidth: 0.72f, clothHeight: 1.05f,
                    layer: gameObject.layer, out _carriedFlag3PCloth);
                _carriedFlag3PAllRenderers = _carriedFlag3P.GetComponentsInChildren<Renderer>(true);
                ApplyVisibilityMode();
            }

            if (_carriedFlag3P != null)
            {
                _carriedFlag3P.SetActive(carrying);
                if (carrying)
                {
                    CtfFlagVisualBuilder.ApplyFlagTeamMaterial(_carriedFlag3PCloth, _carriedFlagTeam);
                }
            }
        }

        private void Awake()
        {
            if (movement == null) movement = GetComponentInParent<MageMovementController>();
            if (movement != null) _controller = movement.GetComponent<CharacterController>();
            if (animator == null) animator = GetComponent<Animator>();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (bodyRenderers == null || bodyRenderers.Length == 0)
            {
                bodyRenderers = GetComponentsInChildren<Renderer>(true);
            }

            _clothPhysics = GetComponent("MageClothPhysics");
            if (_controller != null)
            {
                _currentVisualYOffset = -_controller.skinWidth;
            }

            CacheBones();
            ApplyVisibilityMode();
        }

        private void CacheBones()
        {
            _skirtBones.Clear();
            _skirtBaseLocalRots.Clear();

            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("skirt.") && !t.name.StartsWith("skirt_tip"))
                {
                    _skirtBones.Add(t);
                    _skirtBaseLocalRots.Add(t.localRotation);
                }
            }
            _skirtCurrentAngles = new float[_skirtBones.Count];

            if (animator != null && animator.isHuman)
            {
                _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                _head = animator.GetBoneTransform(HumanBodyBones.Head);
                _leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                _rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                _leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                _rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                _leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                _leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                _rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (movement != null) _emoteRig = new MageBodyEmotes(animator, transform);

                var pts = new List<Transform>();
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg));
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.RightLowerLeg));
                AddIfNotNull(pts, _leftFoot);
                AddIfNotNull(pts, _rightFoot);
                _legPoints = pts.ToArray();
            }
        }

        private static void AddIfNotNull(List<Transform> list, Transform t)
        {
            if (t != null) list.Add(t);
        }

        private void Update()
        {
            _emoteRig?.Restore();
            if (IsRemoteProxy)
            {
                transform.localRotation = Quaternion.identity;
                return;
            }

            var kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame)
            {
                thirdPersonView = !thirdPersonView;
                ApplyVisibilityMode();
            }

            // Never tilt the root visual transform (that caused floating feet / floor clipping during slide!)
            transform.localRotation = Quaternion.identity;

            if (movement != null && animator != null && animator.runtimeAnimatorController != null && animator.enabled)
            {
                if (_debugPoseOverride != null)
                {
                    bool isSlide = _debugPoseOverride == "Slide";
                    bool isMantle = _debugPoseOverride == "Mantle";
                    float dbgSpd = _debugPoseOverride == "Sprint" ? 10.5f : (isSlide ? 12f : 0f);
                    animator.SetBool(IsGroundedHash, !isMantle);
                    animator.SetBool(IsCrouchingHash, _debugPoseOverride == "Crouch");
                    animator.SetBool(IsSlidingHash, isSlide);
                    animator.SetBool(IsMantlingHash, isMantle);
                    animator.SetBool(IsChannelingHash, _debugPoseOverride == "CastChannel");
                    animator.SetFloat(SpeedHash, dbgSpd);
                    animator.SetFloat(MoveXHash, 0f);
                    animator.SetFloat(MoveYHash, dbgSpd);
                    animator.SetFloat(VerticalVelHash, 0f);
                    animator.SetFloat(MantleProgressHash, isMantle ? 0.45f : 0f);
                    _slideBlend = isSlide ? 1f : 0f;
                }
                else
                {
                    MovementState st = movement.CurrentState;
                    Vector2 localVel = movement.LocalHorizontalVelocity;
                    animator.SetFloat(SpeedHash, movement.HorizontalSpeed, 0.08f, Time.deltaTime);
                    animator.SetFloat(MoveXHash, localVel.x, 0.09f, Time.deltaTime);
                    animator.SetFloat(MoveYHash, localVel.y, 0.09f, Time.deltaTime);
                    animator.SetFloat(VerticalVelHash, movement.VerticalVelocity, 0.06f, Time.deltaTime);
                    animator.SetFloat(MantleProgressHash, movement.MantleNormalizedProgress);
                    animator.SetBool(IsGroundedHash, movement.IsGrounded);
                    animator.SetBool(IsSlidingHash, st == MovementState.Slide);
                    animator.SetBool(IsCrouchingHash, st == MovementState.Crouch);
                    animator.SetBool(IsMantlingHash, st == MovementState.Mantle);
                    animator.SetBool(IsStunnedHash, movement.IsStunned);

                    float targetSlide = st == MovementState.Slide ? 1f : 0f;
                    _slideBlend = Mathf.Lerp(_slideBlend, targetSlide, 14f * Time.deltaTime);

                    float targetBank = st == MovementState.Mantle || st == MovementState.Slide
                        ? 0f
                        : Mathf.Clamp(-localVel.x * 0.65f, -6.5f, 6.5f);
                    _smoothStrafeBank = Mathf.Lerp(_smoothStrafeBank, targetBank, 9f * Time.deltaTime);

                    float targetPitch = (st == MovementState.Mantle || st == MovementState.Slide)
                        ? 0f
                        : Mathf.Clamp(movement.LookPitch * 0.45f, -24f, 24f);
                    _smoothLookPitch = Mathf.Lerp(_smoothLookPitch, targetPitch, 11f * Time.deltaTime);
                }
            }

            if (cameraTransform != null && thirdPersonView)
            {
                cameraTransform.localPosition = Vector3.Lerp(
                    cameraTransform.localPosition,
                    thirdPersonCamOffset,
                    cameraLerpSpeed * Time.deltaTime);
            }
        }

        private void OnDisable() => _emoteRig?.Restore();

        private void LateUpdate()
        {
            ApplyLivingSecondaryPosture();
            ApplySlidePoseAndGrounding(instant: false);
            ApplyFlagCarryPose3P();
            if (_emoteRig != null && movement != null) _emoteRig.Apply(movement.Emotes.Pose);

            // Only run legacy fallback skirt pushout if MageClothPhysics is not installed
            if (_clothPhysics == null)
            {
                UpdateLegacySkirtAvoidance();
            }
        }

        private void ApplyLivingSecondaryPosture()
        {
            if (IsRemoteProxy || _debugPoseOverride != null) return;

            // Subtle living aim-pitch tracking & athletic strafe banking so 3P mage looks alive and reactive
            if (Mathf.Abs(_smoothLookPitch) > 0.25f)
            {
                Vector3 rightAxis = transform.right;
                if (_spine != null) _spine.Rotate(rightAxis, _smoothLookPitch * 0.20f, Space.World);
                if (_chest != null) _chest.Rotate(rightAxis, _smoothLookPitch * 0.35f, Space.World);
                if (_head != null) _head.Rotate(rightAxis, _smoothLookPitch * 0.45f, Space.World);
            }

            if (Mathf.Abs(_smoothStrafeBank) > 0.15f)
            {
                Vector3 fwdAxis = transform.forward;
                if (_spine != null) _spine.Rotate(fwdAxis, _smoothStrafeBank * 0.55f, Space.World);
                if (_chest != null) _chest.Rotate(fwdAxis, _smoothStrafeBank * 0.45f, Space.World);
            }
        }

        private void ApplyFlagCarryPose3P()
        {
            float targetBlend = _isCarryingFlag ? 1f : 0f;
            _flagCarryBlend = Mathf.Lerp(_flagCarryBlend, targetBlend, Mathf.Clamp01(Time.deltaTime * 11f));
            if (_flagCarryBlend < 0.005f) return;

            float speed = movement != null ? movement.HorizontalSpeed : 0f;
            float runBob = Mathf.Sin(Time.time * 10.5f) * Mathf.Clamp01(speed / 9f);

            // Halo-style heroic diagonal two-handed flag-carry pose:
            // Slight athletic forward lean, right hand raised by right shoulder gripping upper shaft,
            // left hand brought diagonally across torso gripping lower shaft!
            if (_chest != null)
            {
                _chest.Rotate(transform.right, (8f + runBob * 2.5f) * _flagCarryBlend, Space.World);
                _chest.Rotate(transform.up, -12f * _flagCarryBlend, Space.World);
            }

            if (_rightUpperArm != null && _rightLowerArm != null && _rightHand != null)
            {
                Vector3 shoulderTargetDir = (transform.right * 0.45f + transform.up * 0.55f + transform.forward * 0.45f).normalized;
                AimBoneToward(_rightUpperArm, _rightLowerArm, shoulderTargetDir, _flagCarryBlend * 0.85f);
                Vector3 handTargetDir = (transform.up * 0.85f + transform.forward * 0.35f - transform.right * 0.15f).normalized;
                AimBoneToward(_rightLowerArm, _rightHand, handTargetDir, _flagCarryBlend * 0.90f);
            }

            if (_leftUpperArm != null && _leftLowerArm != null && _leftHand != null)
            {
                Vector3 shoulderTargetDir = (-transform.right * 0.25f - transform.up * 0.55f + transform.forward * 0.72f).normalized;
                AimBoneToward(_leftUpperArm, _leftLowerArm, shoulderTargetDir, _flagCarryBlend * 0.85f);
                Vector3 handTargetDir = (transform.right * 0.78f + transform.forward * 0.45f - transform.up * 0.18f).normalized;
                AimBoneToward(_leftLowerArm, _leftHand, handTargetDir, _flagCarryBlend * 0.90f);
            }

            if (_carriedFlag3P != null && _carriedFlag3P.activeSelf)
            {
                Vector3 upperGrip = _rightHand != null
                    ? _rightHand.position
                    : transform.TransformPoint(new Vector3(0.32f, 1.48f, 0.18f));
                Vector3 lowerGrip = _leftHand != null
                    ? _leftHand.position
                    : transform.TransformPoint(new Vector3(-0.14f, 1.06f, 0.34f));

                // Pole runs diagonally from lower-left-front hand through upper-right-shoulder hand!
                Vector3 poleDir = upperGrip - lowerGrip;
                if (poleDir.sqrMagnitude < 0.04f)
                {
                    poleDir = transform.TransformDirection(new Vector3(0.50f, 0.72f, -0.35f));
                }
                poleDir.Normalize();

                Vector3 midGrip = Vector3.Lerp(lowerGrip, upperGrip, 0.52f);
                _carriedFlag3P.transform.position = midGrip;
                Vector3 poleUp = Vector3.Cross(poleDir, transform.right).normalized;
                if (poleUp.y < 0f) poleUp = -poleUp;
                _carriedFlag3P.transform.rotation = Quaternion.LookRotation(poleDir, poleUp);
            }
        }

        private static void AimBoneToward(Transform bone, Transform child, Vector3 desiredWorldDir, float weight)
        {
            Vector3 curDir = child.position - bone.position;
            if (curDir.sqrMagnitude < 0.0001f || desiredWorldDir.sqrMagnitude < 0.0001f) return;
            Quaternion delta = Quaternion.FromToRotation(curDir.normalized, desiredWorldDir.normalized);
            bone.rotation = Quaternion.Slerp(bone.rotation, delta * bone.rotation, Mathf.Clamp01(weight));
        }

        private void ApplySlidePoseAndGrounding(bool instant)
        {
            // 1. Apply grounded upper-body & lead-leg power-slide lean (on bones, NOT root transform!)
            if (_slideBlend > 0.005f)
            {
                Vector3 rightAxis = transform.right;
                if (_spine != null)
                {
                    _spine.Rotate(rightAxis, slideSpineLeanDeg * _slideBlend, Space.World);
                }
                if (_chest != null)
                {
                    _chest.Rotate(rightAxis, slideChestLeanDeg * _slideBlend, Space.World);
                }
                if (_leftUpperLeg != null)
                {
                    _leftUpperLeg.Rotate(rightAxis, slideFrontLegExtendDeg * _slideBlend, Space.World);
                }
            }

            // 2. Exact foot-to-floor grounding so boots never levitate or sink in Idle, Crouch, or Slide!
            Transform rootTransform = transform.parent != null ? transform.parent : transform;
            float skinWidth = _controller != null ? _controller.skinWidth : 0.08f;
            bool isGrounded = _debugPoseOverride != null
                || IsRemoteProxy
                || (movement != null && movement.IsGrounded && movement.CurrentState != MovementState.Mantle);
            IsVisuallyGrounded = isGrounded;

            // Sample actual floor height right beneath the player
            float fallbackGroundY = rootTransform.position.y - skinWidth;
            float groundY = fallbackGroundY;
            Vector3 rayOrigin = rootTransform.position + Vector3.up * 0.65f;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 1.35f, groundLayerMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform != rootTransform && !hit.transform.IsChildOf(rootTransform))
                {
                    groundY = hit.point.y;
                }
            }
            CurrentGroundY = groundY;

            float targetLocalY = -skinWidth;
            if (isGrounded && _leftFoot != null && _rightFoot != null)
            {
                float lowestFootY = Mathf.Min(_leftFoot.position.y, _rightFoot.position.y);
                float currentSoleY = lowestFootY - footSoleOffset;
                float errorY = groundY - currentSoleY;
                targetLocalY = Mathf.Clamp(transform.localPosition.y + errorY, -0.45f, 0.12f);
            }

            if (instant)
            {
                _currentVisualYOffset = targetLocalY;
            }
            else
            {
                _currentVisualYOffset = Mathf.Lerp(_currentVisualYOffset, targetLocalY, groundOffsetSmoothSpeed * Time.deltaTime);
            }

            Vector3 lp = transform.localPosition;
            lp.y = _currentVisualYOffset;
            transform.localPosition = lp;
        }

        private void UpdateLegacySkirtAvoidance()
        {
            if (_hips == null || _legPoints == null || _skirtBones.Count == 0) return;

            Vector3 hipsPos = _hips.position;
            float speedFactor = movement != null ? Mathf.Clamp01(movement.HorizontalSpeed / 10.5f) : 0f;

            for (int i = 0; i < _skirtBones.Count; i++)
            {
                Transform skirt = _skirtBones[i];
                if (skirt == null) continue;

                skirt.localRotation = _skirtBaseLocalRots[i];

                Vector3 skirtDirXZ = skirt.position - hipsPos;
                skirtDirXZ.y = 0f;
                if (skirtDirXZ.sqrMagnitude < 0.0001f) continue;
                skirtDirXZ.Normalize();

                float targetAngle = speedFactor * 10f;

                for (int j = 0; j < _legPoints.Length; j++)
                {
                    Transform leg = _legPoints[j];
                    if (leg == null) continue;

                    Vector3 legOffset = leg.position - hipsPos;
                    Vector3 legXZ = new Vector3(legOffset.x, 0f, legOffset.z);
                    float radialDist = legXZ.magnitude;
                    if (radialDist < 0.08f) continue;

                    float alignment = Vector3.Dot(skirtDirXZ, legXZ / radialDist);
                    if (alignment > 0.25f)
                    {
                        float push = Mathf.Clamp((radialDist - 0.12f) * 145f * alignment, 0f, skirtMaxPushAngle);
                        if (push > targetAngle)
                        {
                            targetAngle = push;
                        }
                    }
                }

                _skirtCurrentAngles[i] = Mathf.Lerp(_skirtCurrentAngles[i], targetAngle, skirtSmoothSpeed * Time.deltaTime);

                if (_skirtCurrentAngles[i] > 0.5f)
                {
                    Vector3 pushAxis = Vector3.Cross(Vector3.up, skirtDirXZ).normalized;
                    skirt.Rotate(pushAxis, -_skirtCurrentAngles[i], Space.World);
                }
            }
        }

        private void ApplyVisibilityMode()
        {
            if (bodyRenderers == null) return;

            ShadowCastingMode mode = thirdPersonView ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (Renderer r in bodyRenderers)
            {
                if (r != null)
                {
                    if (r.gameObject.name.Contains("HoodEye") || r.gameObject.name.Contains("HoodVoid_"))
                    {
                        r.enabled = thirdPersonView;
                        continue;
                    }
                    r.shadowCastingMode = mode;
                }
            }
            var eyesCtrl = FindHoodEyesController();
            if (eyesCtrl != null) eyesCtrl.SetVisible(thirdPersonView);
            if (_carriedFlag3PAllRenderers != null)
            {
                foreach (Renderer r in _carriedFlag3PAllRenderers)
                {
                    if (r != null) r.shadowCastingMode = mode;
                }
            }

            if (cameraTransform != null && !IsRemoteProxy)
            {
                if (!thirdPersonView)
                {
                    cameraTransform.localPosition = firstPersonCamLocalPos;
                }
                var cam = cameraTransform.GetComponent<Camera>();
                if (cam != null)
                {
                    var camData = cam.GetUniversalAdditionalCameraData();
                    if (camData != null)
                    {
                        camData.renderPostProcessing = true;
                        camData.volumeLayerMask = ~0;
                    }
                }
            }
        }
    }
}
