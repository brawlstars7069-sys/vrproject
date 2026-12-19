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
        private MageClothPhysics _clothPhysics;
        private MageBodyEmotes _emoteRig;
        private MageMelee3PAnimator _melee3P;
        private int _meleeComboFallback;
        private float _slideBlend;
        private float _currentVisualYOffset;
        private string _debugPoseOverride;

        // Procedural LateUpdate bone snapshot/restore guard (guarantees bone rotations NEVER accumulate
        // even if Animator skips a frame during pause, disable, or offscreen transition!)
        private readonly List<Transform> _procBones = new List<Transform>(18);
        private Quaternion[] _procSavedLocalRots;
        private Vector3 _procSavedHipsLocalPos;
        private bool _procSnapshotValid;

        public float CurrentGroundY { get; private set; }
        public bool IsVisuallyGrounded { get; private set; } = true;
        public bool IsThirdPerson => thirdPersonView;
        public bool IsRemoteProxy { get; private set; }
        public float CurrentHorizontalSpeed => IsRemoteProxy ? _networkSpeed : (movement != null ? movement.HorizontalSpeed : 0f);

        public void SetRemoteProxyMode(bool isRemote)
        {
            IsRemoteProxy = isRemote;
            EnforceAnimatorAlwaysActive();
            if (isRemote)
            {
                thirdPersonView = true;
                ApplyVisibilityMode();
            }
            EvaluateInitialIdlePose();
        }

        public void ResetVisualAfterRespawn()
        {
            RestoreProceduralBones();
            _emoteRig?.Restore();
            _melee3P?.RestoreFingers();
            _melee3P?.SetDebugFreeze(-1, 0f);
            _slideBlend = 0f;
            _smoothStrafeBank = 0f;
            _smoothLookPitch = 0f;
            _combatArmYieldTimer = 0f;
            _tkActionTimer = 0f;
            _tkHoldAnimBlend = 0f;
            _flailAnimBlend = 0f;
            _stunAnimBlend = 0f;
            _djAnimBlend = 0f;
            _flagCarryBlend = 0f;
            _networkGrounded = true;
            _networkMantling = false;
            _networkMantleProgress = 0f;
            _networkStunned = false;
            _networkSpeed = 0f;

            EnforceAnimatorAlwaysActive();
            EvaluateInitialIdlePose();
            if (_clothPhysics != null) _clothPhysics.ResetSimulationToCurrentPose();
        }

        public void ApplyNetworkAnimState(
            float speed, bool grounded, bool sliding, bool crouching, bool mantling, bool stunned, bool channeling,
            float localMoveX = 0f, float localMoveY = float.NaN, float verticalVel = float.NaN)
        {
            _networkStunned = stunned;
            _networkGrounded = grounded;
            _networkMantling = mantling;
            _networkSpeed = speed;
            if (mantling)
            {
                _networkMantleProgress = Mathf.Clamp01(_networkMantleProgress + Time.deltaTime * 1.45f);
            }
            else
            {
                _networkMantleProgress = 0f;
            }

            if (animator == null || animator.runtimeAnimatorController == null || !animator.enabled) return;
            if (animator.cullingMode != AnimatorCullingMode.AlwaysAnimate)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            float my = float.IsNaN(localMoveY) ? speed : localMoveY;
            float vy = float.IsNaN(verticalVel) ? (grounded ? 0f : -3f) : verticalVel;
            animator.SetFloat(SpeedHash, speed, 0.08f, Time.deltaTime);
            animator.SetFloat(MoveXHash, localMoveX, 0.09f, Time.deltaTime);
            animator.SetFloat(MoveYHash, my, 0.08f, Time.deltaTime);
            animator.SetFloat(VerticalVelHash, vy, 0.08f, Time.deltaTime);
            animator.SetFloat(MantleProgressHash, _networkMantleProgress);
            animator.SetBool(IsGroundedHash, grounded);
            animator.SetBool(IsSlidingHash, sliding);
            animator.SetBool(IsCrouchingHash, crouching);
            animator.SetBool(IsMantlingHash, mantling);
            animator.SetBool(IsStunnedHash, stunned);
            animator.SetBool(IsChannelingHash, channeling);
            _slideBlend = Mathf.Lerp(_slideBlend, sliding ? 1f : 0f, 14f * Time.deltaTime);
        }

        public void SetNetworkTelekinesisState(byte state)
        {
            _networkTelekinesisState = state;
        }

        public void SetLocalDjing(bool djing)
        {
            _localDjing = djing;
        }

        public void SetNetworkDjing(bool djing)
        {
            _networkDjing = djing;
        }

        public bool IsEffectivelyDjing()
        {
            if (_debugPoseOverride == "DJ") return true;
            if (IsRemoteProxy) return _networkDjing;
            return _localDjing || (movement != null && movement.IsDjing);
        }

        public void TriggerTelekinesisAction(MageArena.Magic.TelekinesisAnimAction action)
        {
            _activeTkAction = action;
            _tkActionTimer = action == MageArena.Magic.TelekinesisAnimAction.ThrowLaunch ? 0.42f
                : (action == MageArena.Magic.TelekinesisAnimAction.CounterBreak ? 0.48f
                : (action == MageArena.Magic.TelekinesisAnimAction.SelfLevitate ? 0.50f : 0.36f));
            _tkActionDuration = _tkActionTimer;
            _combatArmYieldTimer = Mathf.Max(_combatArmYieldTimer, _tkActionTimer);

            if (animator != null && animator.enabled)
            {
                if (action == MageArena.Magic.TelekinesisAnimAction.ThrowLaunch || action == MageArena.Magic.TelekinesisAnimAction.CounterBreak)
                    animator.SetTrigger(Cast2HHash);
                else if (action == MageArena.Magic.TelekinesisAnimAction.SelfLevitate)
                    animator.SetTrigger(CastOmniHash);
                else if (action == MageArena.Magic.TelekinesisAnimAction.ReleasePlayer)
                    animator.SetTrigger(Cast1HHash);
            }
        }

        public void TriggerMelee(int comboStep = -1)
        {
            _combatArmYieldTimer = 0.52f;
            if (_melee3P == null && animator != null && animator.isHuman)
            {
                _melee3P = new MageMelee3PAnimator(animator, transform);
            }
            int step = comboStep >= 0 ? comboStep : (_meleeComboFallback++ % MageMelee3PAnimator.ComboCount);
            _melee3P?.TriggerPunch(step);
        }

        public void TriggerCast(MageArena.Magic.SpellDefinition spell, bool isSelfCast)
        {
            _combatArmYieldTimer = 0.50f;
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
            if (animator == null) animator = GetComponent<Animator>();
            if (animator == null || !animator.enabled) return;
            if (_hips == null || _melee3P == null) CacheBones();
            if (_debugPoseOverride == null)
            {
                _melee3P?.RestoreFingers();
                _melee3P?.SetDebugFreeze(-1, 0f);
                return;
            }

            if (_melee3P == null && animator.isHuman)
            {
                _melee3P = new MageMelee3PAnimator(animator, transform);
            }

            bool isMeleePreview = _debugPoseOverride.StartsWith("Melee");
            if (isMeleePreview && int.TryParse(_debugPoseOverride.Substring(5), out int meleeIdx))
            {
                _melee3P?.RestoreFingers();
                animator.Rebind();
                animator.SetBool(IsGroundedHash, true);
                animator.SetBool(IsCrouchingHash, false);
                animator.SetBool(IsSlidingHash, false);
                animator.SetBool(IsMantlingHash, false);
                animator.SetBool(IsStunnedHash, false);
                animator.SetBool(IsChannelingHash, false);
                animator.SetFloat(SpeedHash, 0f);
                animator.Play("Locomotion", 0, 0f);
                animator.Play("Empty", 1, 0f);
                _slideBlend = 0f;
                animator.Update(0.05f);
                ApplySlidePoseAndGrounding(instant: true);
                _melee3P?.SetDebugFreeze(meleeIdx, 0.48f);
                _melee3P?.Apply(0.016f, suppressedByOtherPose: false);
                return;
            }
            _melee3P?.SetDebugFreeze(-1, 0f);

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
            else if (_debugPoseOverride == "DJ")
            {
                animator.Play("Locomotion", 0, 0f);
                animator.Play("Empty", 1, 0f);
                _slideBlend = 0f;
                _djAnimBlend = 1f;
                animator.Update(0.05f);
                ApplySlidePoseAndGrounding(instant: true);
                ApplyDjPose3P(0.016f, freezeDebug: true);
                return;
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
        private Transform _leftLowerLeg;
        private Transform _rightUpperLeg;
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

        // Telekinesis & Stun 3P procedural animations + Orbiting Yellow Stars VFX
        private MageArena.Magic.SpellCasterController _spellCaster;
        private StunStarsOrbitVfx _stunStarsVfx;
        private bool _networkStunned;
        private bool _networkGrounded = true;
        private bool _networkMantling;
        private float _networkMantleProgress;
        private float _networkSpeed;
        private bool _localDjing;
        private bool _networkDjing;
        private float _djAnimBlend;
        private byte _networkTelekinesisState; // 0=None, 1=Holding, 2=HeldFlailing, 3=SelfLevitating
        private float _stunAnimBlend;
        private float _flailAnimBlend;
        private float _tkHoldAnimBlend;
        private float _combatArmYieldTimer;
        private MageArena.Magic.TelekinesisAnimAction _activeTkAction;
        private float _tkActionTimer;
        private float _tkActionDuration = 0.4f;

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

            _clothPhysics = GetComponent<MageClothPhysics>();
            if (_controller != null)
            {
                _currentVisualYOffset = -_controller.skinWidth;
            }

            EnforceAnimatorAlwaysActive();
            CacheBones();
            _spellCaster = GetComponentInParent<MageArena.Magic.SpellCasterController>();
            if (_spellCaster != null && _spellCaster.Telekinesis != null)
            {
                _spellCaster.Telekinesis.OnTelekinesisAnim += TriggerTelekinesisAction;
            }
            EnsureStunStarsVfx();
            ApplyVisibilityMode();
            EvaluateInitialIdlePose();
        }

        private void OnEnable()
        {
            EnforceAnimatorAlwaysActive();
            if (_hips != null)
            {
                EvaluateInitialIdlePose();
            }
        }

        private void EnforceAnimatorAlwaysActive()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (animator != null)
            {
                // Critical for multiplayer & 1P shadows: NEVER allow CullUpdateTransforms to freeze bones in T-pose
                // when offscreen, behind walls, during match intro flythrough, or in ShadowsOnly mode!
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
            }
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr != null) smr.updateWhenOffscreen = true;
            }
        }

        private void EvaluateInitialIdlePose()
        {
            if (animator == null || animator.runtimeAnimatorController == null || !animator.enabled || !gameObject.activeInHierarchy) return;
            if (!animator.isInitialized) animator.Rebind();
            animator.SetBool(IsGroundedHash, true);
            animator.SetBool(IsSlidingHash, false);
            animator.SetBool(IsCrouchingHash, false);
            animator.SetBool(IsMantlingHash, false);
            animator.SetBool(IsStunnedHash, false);
            animator.SetBool(IsChannelingHash, false);
            animator.SetFloat(SpeedHash, 0f);
            animator.SetFloat(MoveXHash, 0f);
            animator.SetFloat(MoveYHash, 0f);
            animator.SetFloat(VerticalVelHash, 0f);
            animator.SetFloat(MantleProgressHash, 0f);
            animator.Update(0f);
        }

        private void SnapshotProceduralBones()
        {
            if (_procBones.Count == 0 || _procSavedLocalRots == null) return;
            if (_hips != null) _procSavedHipsLocalPos = _hips.localPosition;
            for (int i = 0; i < _procBones.Count; i++)
            {
                if (_procBones[i] != null) _procSavedLocalRots[i] = _procBones[i].localRotation;
            }
            _procSnapshotValid = true;
        }

        private void RestoreProceduralBones()
        {
            if (!_procSnapshotValid || _procSavedLocalRots == null) return;
            _procSnapshotValid = false;
            if (_hips != null) _hips.localPosition = _procSavedHipsLocalPos;
            for (int i = 0; i < _procBones.Count; i++)
            {
                if (_procBones[i] != null) _procBones[i].localRotation = _procSavedLocalRots[i];
            }
        }

        private void Start()
        {
            if (_spellCaster == null) _spellCaster = GetComponentInParent<MageArena.Magic.SpellCasterController>();
            if (_spellCaster != null && _spellCaster.Telekinesis != null)
            {
                _spellCaster.Telekinesis.OnTelekinesisAnim -= TriggerTelekinesisAction;
                _spellCaster.Telekinesis.OnTelekinesisAnim += TriggerTelekinesisAction;
            }
        }

        private void OnDestroy()
        {
            if (_spellCaster != null && _spellCaster.Telekinesis != null)
            {
                _spellCaster.Telekinesis.OnTelekinesisAnim -= TriggerTelekinesisAction;
            }
        }

        private void EnsureStunStarsVfx()
        {
            if (_stunStarsVfx != null) return;
            _stunStarsVfx = GetComponentInChildren<StunStarsOrbitVfx>(true);
            if (_stunStarsVfx == null)
            {
                var go = new GameObject("StunStarsOrbitVfx");
                go.transform.SetParent(transform, false);
                _stunStarsVfx = go.AddComponent<StunStarsOrbitVfx>();
            }
            _stunStarsVfx.Initialize(_head, transform.parent != null ? transform.parent : transform);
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
                _leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                _rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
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
                _melee3P = new MageMelee3PAnimator(animator, transform);

                var pts = new List<Transform>();
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg));
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.RightLowerLeg));
                AddIfNotNull(pts, _leftFoot);
                AddIfNotNull(pts, _rightFoot);
                _legPoints = pts.ToArray();

                _procBones.Clear();
                AddIfNotNull(_procBones, _hips);
                AddIfNotNull(_procBones, _spine);
                AddIfNotNull(_procBones, _chest);
                AddIfNotNull(_procBones, animator.GetBoneTransform(HumanBodyBones.Neck));
                AddIfNotNull(_procBones, _head);
                AddIfNotNull(_procBones, _leftUpperArm);
                AddIfNotNull(_procBones, _leftLowerArm);
                AddIfNotNull(_procBones, _leftHand);
                AddIfNotNull(_procBones, _rightUpperArm);
                AddIfNotNull(_procBones, _rightLowerArm);
                AddIfNotNull(_procBones, _rightHand);
                AddIfNotNull(_procBones, _leftUpperLeg);
                AddIfNotNull(_procBones, _leftLowerLeg);
                AddIfNotNull(_procBones, _leftFoot);
                AddIfNotNull(_procBones, _rightUpperLeg);
                AddIfNotNull(_procBones, _rightLowerLeg);
                AddIfNotNull(_procBones, _rightFoot);
                _procSavedLocalRots = new Quaternion[_procBones.Count];
                _procSnapshotValid = false;
            }
        }

        private static void AddIfNotNull(List<Transform> list, Transform t)
        {
            if (t != null) list.Add(t);
        }

        private void Update()
        {
            _emoteRig?.Restore();
            _melee3P?.RestoreFingers();
            RestoreProceduralBones();
            if (animator != null && animator.cullingMode != AnimatorCullingMode.AlwaysAnimate)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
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

        private void OnDisable()
        {
            _emoteRig?.Restore();
            _melee3P?.RestoreFingers();
            RestoreProceduralBones();
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (_combatArmYieldTimer > 0f) _combatArmYieldTimer -= dt;
            if (_tkActionTimer > 0f) _tkActionTimer = Mathf.Max(0f, _tkActionTimer - dt);

            SnapshotProceduralBones();

            ApplyLivingSecondaryPosture();
            ApplySlidePoseAndGrounding(instant: false);
            ApplyFlagCarryPose3P();
            ApplyTelekinesisCastPose3P(dt);
            ApplyTelekinesisFlailPose3P(dt);
            ApplyStunDizzyPose3P(dt);
            ApplyDjPose3P(dt, freezeDebug: false);
            bool suppressMelee = _isCarryingFlag || _tkHoldAnimBlend > 0.25f || _tkActionTimer > 0.01f
                || IsEffectivelyStunned() || IsEffectivelyDjing() || (movement != null && movement.Emotes.Pose.Weight > 0.05f);
            _melee3P?.Apply(dt, suppressMelee);
            if (_emoteRig != null && movement != null) _emoteRig.Apply(movement.Emotes.Pose);

            // Only run legacy fallback skirt pushout if MageClothPhysics is not installed
            if (_clothPhysics == null)
            {
                UpdateLegacySkirtAvoidance();
            }
        }

        private bool IsEffectivelyStunned()
        {
            if (IsRemoteProxy) return _networkStunned;
            return movement != null && movement.IsStunned && !movement.IsInSelfTornado;
        }

        private bool IsEffectivelyAirFlailing()
        {
            if (IsRemoteProxy) return _networkTelekinesisState == 2 || _networkTelekinesisState == 3;
            return movement != null && movement.IsTelekinesisAirborne;
        }

        private bool IsEffectivelyHoldingTelekinesis()
        {
            if (IsRemoteProxy) return _networkTelekinesisState == 1;
            return _spellCaster != null && _spellCaster.IsHoldingTelekinesis;
        }

        /// <summary>
        /// 3P Telekinesis (113) animations across all variants: Hold/Levitate, ThrowLaunch, ReleasePlayer, SelfLevitate, CounterBreak.
        /// </summary>
        private void ApplyTelekinesisCastPose3P(float dt)
        {
            bool holding = IsEffectivelyHoldingTelekinesis();
            _tkHoldAnimBlend = Mathf.Lerp(_tkHoldAnimBlend, holding ? 1f : 0f, Mathf.Clamp01(dt * 12f));

            if (_tkHoldAnimBlend > 0.01f)
            {
                float pulse = Mathf.Sin(Time.time * 4.5f);
                if (_chest != null)
                {
                    _chest.Rotate(transform.right, -6f * _tkHoldAnimBlend, Space.World);
                    _chest.Rotate(transform.up, (8f + pulse * 2.5f) * _tkHoldAnimBlend, Space.World);
                }
                if (_rightUpperArm != null && _rightLowerArm != null && _rightHand != null)
                {
                    Vector3 rUp = (transform.forward * 0.88f + transform.up * 0.24f + transform.right * 0.16f).normalized;
                    Vector3 rLo = (transform.forward * 0.94f + transform.up * (0.18f + pulse * 0.08f) - transform.right * 0.06f).normalized;
                    AimBoneToward(_rightUpperArm, _rightLowerArm, rUp, _tkHoldAnimBlend * 0.92f);
                    AimBoneToward(_rightLowerArm, _rightHand, rLo, _tkHoldAnimBlend * 0.92f);
                }
                if (_leftUpperArm != null && _leftLowerArm != null && _leftHand != null)
                {
                    Vector3 lUp = (transform.forward * 0.62f - transform.up * 0.25f - transform.right * 0.55f).normalized;
                    Vector3 lLo = (transform.forward * 0.85f + transform.up * (0.16f - pulse * 0.08f) + transform.right * 0.22f).normalized;
                    AimBoneToward(_leftUpperArm, _leftLowerArm, lUp, _tkHoldAnimBlend * 0.80f);
                    AimBoneToward(_leftLowerArm, _leftHand, lLo, _tkHoldAnimBlend * 0.80f);
                }
            }

            if (_tkActionTimer > 0.001f && _tkActionDuration > 0.01f)
            {
                float u = 1f - Mathf.Clamp01(_tkActionTimer / _tkActionDuration);
                float bell = Mathf.Sin(u * Mathf.PI);

                if (_activeTkAction == MageArena.Magic.TelekinesisAnimAction.ThrowLaunch)
                {
                    // Forceful double-palm forward telekinetic thrust
                    if (_chest != null) _chest.Rotate(transform.right, 14f * bell, Space.World);
                    Vector3 thrust = (transform.forward * 0.96f + transform.up * 0.18f).normalized;
                    if (_rightUpperArm != null && _rightLowerArm != null && _rightHand != null)
                    {
                        AimBoneToward(_rightUpperArm, _rightLowerArm, thrust, bell * 0.95f);
                        AimBoneToward(_rightLowerArm, _rightHand, thrust, bell * 0.95f);
                    }
                    if (_leftUpperArm != null && _leftLowerArm != null && _leftHand != null)
                    {
                        AimBoneToward(_leftUpperArm, _leftLowerArm, thrust, bell * 0.90f);
                        AimBoneToward(_leftLowerArm, _leftHand, thrust, bell * 0.90f);
                    }
                }
                else if (_activeTkAction == MageArena.Magic.TelekinesisAnimAction.CounterBreak)
                {
                    // Sharp outward psychic shockwave snap breaking enemy telekinesis!
                    if (_chest != null) _chest.Rotate(transform.right, -12f * bell, Space.World);
                    if (_rightUpperArm != null && _rightLowerArm != null && _rightHand != null)
                    {
                        Vector3 outR = (transform.right * 0.92f + transform.up * 0.35f + transform.forward * 0.15f).normalized;
                        AimBoneToward(_rightUpperArm, _rightLowerArm, outR, bell * 0.95f);
                        AimBoneToward(_rightLowerArm, _rightHand, outR, bell * 0.95f);
                    }
                    if (_leftUpperArm != null && _leftLowerArm != null && _leftHand != null)
                    {
                        Vector3 outL = (-transform.right * 0.92f + transform.up * 0.35f + transform.forward * 0.15f).normalized;
                        AimBoneToward(_leftUpperArm, _leftLowerArm, outL, bell * 0.95f);
                        AimBoneToward(_leftLowerArm, _leftHand, outL, bell * 0.95f);
                    }
                }
                else if (_activeTkAction == MageArena.Magic.TelekinesisAnimAction.SelfLevitate)
                {
                    // Sweeping twin-arm lift upward
                    Vector3 liftR = (transform.up * 0.85f + transform.right * 0.45f + transform.forward * 0.25f).normalized;
                    Vector3 liftL = (transform.up * 0.85f - transform.right * 0.45f + transform.forward * 0.25f).normalized;
                    if (_rightUpperArm != null && _rightLowerArm != null) AimBoneToward(_rightUpperArm, _rightLowerArm, liftR, bell * 0.9f);
                    if (_leftUpperArm != null && _leftLowerArm != null) AimBoneToward(_leftUpperArm, _leftLowerArm, liftL, bell * 0.9f);
                }
            }
        }

        /// <summary>
        /// 3P mid-air arm & leg flailing animation while held by Telekinesis or self-levitating with 113 RMB!
        /// Yields upper-body arms smoothly whenever the held player punches, casts, or performs an emote.
        /// </summary>
        private void ApplyTelekinesisFlailPose3P(float dt)
        {
            bool flailing = IsEffectivelyAirFlailing();
            _flailAnimBlend = Mathf.Lerp(_flailAnimBlend, flailing ? 1f : 0f, Mathf.Clamp01(dt * 11f));
            if (_flailAnimBlend < 0.005f) return;

            float t = Time.time;
            float w = _flailAnimBlend;

            // Dynamic suspended dangling torso sway
            if (_spine != null)
            {
                _spine.Rotate(transform.right, (12f + Mathf.Sin(t * 5.2f) * 9f) * w, Space.World);
                _spine.Rotate(transform.forward, Mathf.Cos(t * 4.4f) * 10f * w, Space.World);
            }
            if (_chest != null)
            {
                _chest.Rotate(transform.up, Mathf.Sin(t * 6.2f) * 14f * w, Space.World);
            }
            if (_head != null)
            {
                _head.Rotate(transform.right, (-10f + Mathf.Sin(t * 6.8f) * 11f) * w, Space.World);
                _head.Rotate(transform.up, Mathf.Cos(t * 5.1f) * 15f * w, Space.World);
            }

            // Energetic bicycle-kicking legs flailing in mid-air!
            float kickL = Mathf.Sin(t * 11.5f);
            float kickR = Mathf.Sin(t * 11.5f + Mathf.PI);
            if (_leftUpperLeg != null && _leftLowerLeg != null)
            {
                Vector3 lThighDir = (transform.forward * (0.45f + kickL * 0.48f) - transform.up * 0.72f - transform.right * 0.22f).normalized;
                AimBoneToward(_leftUpperLeg, _leftLowerLeg, lThighDir, w * 0.92f);
                if (_leftFoot != null)
                {
                    float kneeBend = Mathf.Clamp01(0.45f - kickL * 0.45f);
                    Vector3 lShinDir = (-transform.up * 0.78f - transform.forward * (0.35f + kneeBend * 0.45f) + transform.forward * (kickL * 0.35f)).normalized;
                    AimBoneToward(_leftLowerLeg, _leftFoot, lShinDir, w * 0.88f);
                }
            }
            if (_rightUpperLeg != null && _rightLowerLeg != null)
            {
                Vector3 rThighDir = (transform.forward * (0.45f + kickR * 0.48f) - transform.up * 0.72f + transform.right * 0.22f).normalized;
                AimBoneToward(_rightUpperLeg, _rightLowerLeg, rThighDir, w * 0.92f);
                if (_rightFoot != null)
                {
                    float kneeBend = Mathf.Clamp01(0.45f - kickR * 0.45f);
                    Vector3 rShinDir = (-transform.up * 0.78f - transform.forward * (0.35f + kneeBend * 0.45f) + transform.forward * (kickR * 0.35f)).normalized;
                    AimBoneToward(_rightLowerLeg, _rightFoot, rShinDir, w * 0.88f);
                }
            }

            // Waving arms asynchronously in mid-air (yields cleanly if punching, casting, or emoting!)
            bool emoteActive = movement != null && movement.Emotes.Pose.Weight > 0.05f;
            float armWeight = (_combatArmYieldTimer > 0f || emoteActive) ? 0f : w * 0.92f;
            if (armWeight > 0.01f)
            {
                float waveL = Mathf.Sin(t * 10.2f);
                float waveR = Mathf.Sin(t * 10.2f + 2.3f);
                if (_leftUpperArm != null && _leftLowerArm != null && _leftHand != null)
                {
                    Vector3 lArmDir = (-transform.right * 0.72f + transform.up * (0.35f + waveL * 0.55f) + transform.forward * (0.25f + Mathf.Cos(t * 8.4f) * 0.25f)).normalized;
                    Vector3 lForeDir = (-transform.right * 0.42f + transform.up * (0.65f + waveL * 0.45f) + transform.forward * 0.45f).normalized;
                    AimBoneToward(_leftUpperArm, _leftLowerArm, lArmDir, armWeight);
                    AimBoneToward(_leftLowerArm, _leftHand, lForeDir, armWeight);
                }
                if (_rightUpperArm != null && _rightLowerArm != null && _rightHand != null)
                {
                    Vector3 rArmDir = (transform.right * 0.72f + transform.up * (0.35f + waveR * 0.55f) + transform.forward * (0.25f + Mathf.Sin(t * 8.4f) * 0.25f)).normalized;
                    Vector3 rForeDir = (transform.right * 0.42f + transform.up * (0.65f + waveR * 0.45f) + transform.forward * 0.45f).normalized;
                    AimBoneToward(_rightUpperArm, _rightLowerArm, rArmDir, armWeight);
                    AimBoneToward(_rightLowerArm, _rightHand, rForeDir, armWeight);
                }
            }
        }

        /// <summary>
        /// 3P Stun animation: standing in place while dizzily turning head & swaying torso,
        /// accompanied by glowing 3D yellow stars orbiting above the head!
        /// </summary>
        private void ApplyStunDizzyPose3P(float dt)
        {
            bool stunned = IsEffectivelyStunned();
            _stunAnimBlend = Mathf.Lerp(_stunAnimBlend, stunned ? 1f : 0f, Mathf.Clamp01(dt * 12f));

            if (_stunStarsVfx != null)
            {
                bool showStars = stunned && (thirdPersonView || IsRemoteProxy);
                _stunStarsVfx.SetActive(showStars);
            }

            if (_stunAnimBlend < 0.005f) return;

            float t = Time.time;
            float w = _stunAnimBlend;

            // Gentle dazed torso wobble & slight twist while standing in place
            if (_spine != null)
            {
                _spine.Rotate(transform.forward, Mathf.Sin(t * 3.6f) * 6.5f * w, Space.World);
                _spine.Rotate(transform.right, (7f + Mathf.Cos(t * 4.2f) * 4.5f) * w, Space.World);
            }
            if (_chest != null)
            {
                _chest.Rotate(transform.up, Mathf.Sin(t * 3.8f) * 12f * w, Space.World);
                _chest.Rotate(transform.forward, Mathf.Sin(t * 3.6f + 0.5f) * 5.5f * w, Space.World);
            }
            // Pronounced dizzy head turning side-to-side & groggy bobbing
            if (_head != null)
            {
                _head.Rotate(transform.up, Mathf.Sin(t * 7.0f) * 28f * w, Space.World);
                _head.Rotate(transform.forward, Mathf.Cos(t * 5.2f) * 14f * w, Space.World);
                _head.Rotate(transform.right, (11f + Mathf.Sin(t * 4.6f) * 8f) * w, Space.World);
            }
        }

        /// <summary>
        /// 3P Club DJ Booth animation:
        /// - Energetic rhythmic head nodding/bobbing + torso bounce to the beat
        /// - Right hand resting & mixing/scratching on the DJ console in front of the player
        /// - Left arm raised high up in the air pumping rhythmically to the music!
        /// </summary>
        private void ApplyDjPose3P(float dt, bool freezeDebug)
        {
            bool djing = IsEffectivelyDjing();
            _djAnimBlend = freezeDebug
                ? (djing ? 1f : 0f)
                : Mathf.Lerp(_djAnimBlend, djing ? 1f : 0f, Mathf.Clamp01(dt * 10f));
            if (_djAnimBlend < 0.005f) return;

            float w = _djAnimBlend;
            float t = freezeDebug ? 0.35f : Time.time;

            // Beat-driven groove (reacts even stronger when music is actively playing!)
            float beatFreq = 12.6f; // ~120 BPM rhythmic bounce
            float beatSin = Mathf.Sin(t * beatFreq);
            float beatPulse = Mathf.Pow(0.5f + 0.5f * beatSin, 1.4f);
            float swaySin = Mathf.Sin(t * (beatFreq * 0.5f));
            float scratchSin = Mathf.Sin(t * 7.2f);

            // 1. Subtle rhythmic torso groove & shoulder sway
            if (_spine != null)
            {
                _spine.Rotate(transform.right, (5.5f + beatPulse * 5.5f) * w, Space.World);
                _spine.Rotate(transform.forward, swaySin * 4.2f * w, Space.World);
            }
            if (_chest != null)
            {
                _chest.Rotate(transform.right, (4.0f + beatPulse * 4.5f) * w, Space.World);
                _chest.Rotate(transform.up, (-6.5f + swaySin * 5.0f) * w, Space.World);
            }

            // 2. Pronounced DJ head bobbing/nodding to the beat!
            if (_head != null)
            {
                _head.Rotate(transform.right, (6.0f + beatPulse * 24.0f) * w, Space.World);
                _head.Rotate(transform.forward, swaySin * 7.5f * w, Space.World);
                _head.Rotate(transform.up, Mathf.Cos(t * 3.1f) * 8.0f * w, Space.World);
            }

            // 3. Right Arm: resting & mixing on the DJ console directly in front of the player!
            if (_rightUpperArm != null && _rightLowerArm != null && _rightHand != null)
            {
                Vector3 rUpDir = (transform.forward * 0.54f - transform.up * 0.78f + transform.right * 0.24f).normalized;
                Vector3 rForeDir = (transform.forward * 0.94f - transform.up * (0.20f + beatPulse * 0.06f) - transform.right * (0.14f - scratchSin * 0.14f)).normalized;
                AimBoneToward(_rightUpperArm, _rightLowerArm, rUpDir, w * 0.94f);
                AimBoneToward(_rightLowerArm, _rightHand, rForeDir, w * 0.96f);
            }

            // 4. Left Arm: raised HIGH UP in the air pumping rhythmically to the club beat!
            if (_leftUpperArm != null && _leftLowerArm != null && _leftHand != null)
            {
                float pump = beatPulse;
                Vector3 lUpDir = (transform.up * (0.72f + pump * 0.14f) - transform.right * 0.52f + transform.forward * 0.30f).normalized;
                Vector3 lForeDir = (transform.up * (0.94f + pump * 0.06f) - transform.right * (0.10f - pump * 0.08f) + transform.forward * (0.22f + pump * 0.18f)).normalized;
                AimBoneToward(_leftUpperArm, _leftLowerArm, lUpDir, w * 0.96f);
                AimBoneToward(_leftLowerArm, _leftHand, lForeDir, w * 0.96f);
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
                || (IsRemoteProxy && _networkGrounded && !_networkMantling && !IsEffectivelyAirFlailing())
                || (movement != null && movement.IsGrounded && movement.CurrentState != MovementState.Mantle && !movement.IsTelekinesisAirborne);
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
                    if (r.gameObject.name.Contains("HoodEye") || r.gameObject.name.Contains("HoodVoid_") || r.gameObject.name.Contains("StunStar"))
                    {
                        if (!r.gameObject.name.Contains("StunStar")) r.enabled = thirdPersonView;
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
