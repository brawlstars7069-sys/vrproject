using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using MageArena.Magic;
using MageArena.Movement;

namespace MageArena.Visuals
{
    public enum FpsCastAnimType
    {
        None,
        MeleeRight,
        MeleeLeft,
        Cast1H,
        Cast2H,
        CastCall,
        SelfCast
    }

    /// <summary>
    /// Fluid, organically smoothed FPS Viewmodel animation controller for MageFPSArms.
    /// Drives all 43 bones cleanly from bind pose with natural asymmetry, living finger micro-motion,
    /// distributed forearm twist (zero wrist pinch), subtle vertical sprint bob, Invoker-style
    /// orbiting elemental orbs above the left palm, and snappy anticipation/follow-through on all casts & punches.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class MageFPSArmsController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MageMovementController movement;
        [SerializeField] private SpellCasterController spellCaster;
        [SerializeField] private MageVisualSync visualSync;
        [SerializeField] private Camera viewmodelCamera;

        [Header("Base Placement Relative to Camera")]
        [SerializeField] private Vector3 baseLocalPosition = new Vector3(0f, -0.315f, 0.035f);
        [SerializeField] private Vector3 baseLocalEuler = new Vector3(3.8f, 0f, 0f);

        [Header("Mouse Sway & Subtle Vertical Bobbing")]
        [SerializeField] private float swayAmount = 0.010f;
        [SerializeField] private float swayMax = 0.026f;
        [SerializeField] private float swaySmooth = 11f;
        [SerializeField] private float walkBobFreq = 8.4f;
        [SerializeField] private float sprintBobFreq = 12.0f;

        [Header("Elemental Orbs (Above Left Palm)")]
        [SerializeField] private float orbRingRadius = 0.048f;
        [SerializeField] private float orbSize = 0.020f;
        [SerializeField] private float orbOrbitSpeedDeg = 98f;
        [SerializeField] private float orbHoverHeight = 0.114f;

        private struct ArmRig
        {
            public Transform upperArm, forearm, forearmTwist, hand;
            public Transform sleeveMid, sleeveTip;
            public Transform[] thumb, index, middle, ring, pinky;

            public Quaternion uaBind, faBind, ftBind, handBind, smBind, stBind;
            public Quaternion[] thumbBind, indexBind, middleBind, ringBind, pinkyBind;
        }

        private struct ArmPose
        {
            public float uaForward;
            public float uaPitch;
            public float uaRoll;
            public float faBend;
            public float faPitch;
            public float supination;
            public float wristPitch;
            public float wristYaw;

            public float thumbCurl;
            public float indexCurl;
            public float middleCurl;
            public float ringCurl;
            public float pinkyCurl;
            public float fingerSpread;

            public static ArmPose Lerp(in ArmPose a, in ArmPose b, float t)
            {
                return new ArmPose
                {
                    uaForward = Mathf.Lerp(a.uaForward, b.uaForward, t),
                    uaPitch = Mathf.Lerp(a.uaPitch, b.uaPitch, t),
                    uaRoll = Mathf.Lerp(a.uaRoll, b.uaRoll, t),
                    faBend = Mathf.Lerp(a.faBend, b.faBend, t),
                    faPitch = Mathf.Lerp(a.faPitch, b.faPitch, t),
                    supination = Mathf.Lerp(a.supination, b.supination, t),
                    wristPitch = Mathf.Lerp(a.wristPitch, b.wristPitch, t),
                    wristYaw = Mathf.Lerp(a.wristYaw, b.wristYaw, t),
                    thumbCurl = Mathf.Lerp(a.thumbCurl, b.thumbCurl, t),
                    indexCurl = Mathf.Lerp(a.indexCurl, b.indexCurl, t),
                    middleCurl = Mathf.Lerp(a.middleCurl, b.middleCurl, t),
                    ringCurl = Mathf.Lerp(a.ringCurl, b.ringCurl, t),
                    pinkyCurl = Mathf.Lerp(a.pinkyCurl, b.pinkyCurl, t),
                    fingerSpread = Mathf.Lerp(a.fingerSpread, b.fingerSpread, t),
                };
            }
        }

        private ArmRig _left;
        private ArmRig _right;
        private Renderer[] _armRenderers;
        private Animator _selfAnimator;

        // Smoothed output poses for silky organic motion (eliminates stiff snapping!)
        private ArmPose _smoothL;
        private ArmPose _smoothR;
        private bool _poseInitialized;

        // Elemental orbs above left palm
        private Transform _orbRingRoot;
        private readonly Transform[] _orbs = new Transform[3];
        private readonly Renderer[] _orbRenderers = new Renderer[3];
        private readonly Material[] _orbMaterials = new Material[3];
        private readonly float[] _orbScales = new float[3];
        private Light _orbGlowLight;
        private float _orbOrbitAngle;

        // Smooth locomotion & mode blends
        private float _magicBlend;
        private float _flagCarryBlend;
        private bool _isCarryingFlag;
        private int _carriedFlagTeam;
        private GameObject _carriedFlag1P;
        private Renderer[] _carriedFlag1PCloth;
        private readonly Dictionary<Renderer, Material[]> _originalArmMats = new Dictionary<Renderer, Material[]>();
        private bool _isBlueTeamRobe;

        public void SetTeamRobeBlue(bool isBlue)
        {
            if (_isBlueTeamRobe == isBlue && _originalArmMats.Count > 0) return;
            _isBlueTeamRobe = isBlue;
            if (_armRenderers == null || _armRenderers.Length == 0) _armRenderers = GetComponentsInChildren<Renderer>(true);

            var blueMat = isBlue ? Resources.Load<Material>("CTF/Mat_Mage_Robe_Blue") : null;
            foreach (var r in _armRenderers)
            {
                if (r == null) continue;
                if (_carriedFlag1P != null && r.transform.IsChildOf(_carriedFlag1P.transform)) continue;
                if (!_originalArmMats.ContainsKey(r)) _originalArmMats[r] = r.sharedMaterials;
                var orig = _originalArmMats[r];
                if (!isBlue || blueMat == null)
                {
                    r.sharedMaterials = orig;
                }
                else
                {
                    var mats = new Material[orig.Length];
                    for (int i = 0; i < orig.Length; i++)
                    {
                        bool isRobe = orig[i] != null && (orig[i].name.Contains("Robe") || orig[i].name.Contains("Mage"));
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

            if (carrying && _carriedFlag1P == null)
            {
                int vmLayer = LayerMask.NameToLayer("Viewmodel");
                if (vmLayer < 0) vmLayer = gameObject.layer;
                _carriedFlag1P = CtfFlagVisualBuilder.CreateCarriedFlagProp(
                    transform, "CarriedFlag1P", poleLength: 1.55f, clothWidth: 0.42f, clothHeight: 0.62f,
                    layer: vmLayer, out _carriedFlag1PCloth);
            }

            if (_carriedFlag1P != null)
            {
                _carriedFlag1P.SetActive(carrying);
                if (carrying)
                {
                    CtfFlagVisualBuilder.ApplyFlagTeamMaterial(_carriedFlag1PCloth, _carriedFlagTeam);
                }
            }
        }
        private float _walkBlend;
        private float _sprintBlend;
        private float _crouchBlend;
        private float _slideBlend;
        private float _airBlend;
        private float _mantleBlend;
        private float _channelBlend;
        private float _bobPhase;
        private float _mantleProgress;
        private bool _wasGrounded = true;
        private float _landingDip;
        private float _jumpLift;

        // Mouse sway & spring recoil
        private Vector3 _swayOffset;
        private Vector3 _swayRotOffset;
        private Vector3 _recoilOffset;
        private Vector3 _recoilVel;

        // Action overlay state
        private FpsCastAnimType _activeAction = FpsCastAnimType.None;
        private float _actionTimer;
        private float _actionDuration = 0.4f;
        private bool _nextMeleeLeft;

        // Finger twitch pulses on element 1 / 2 / 3 selection
        private float _thumbTwitchTimer;
        private float _indexTwitchTimer;
        private float _pinkyTwitchTimer;
        private const float TwitchDuration = 0.24f;

        // Optional diagnostic preview override
        private string _debugPose;
        private readonly List<ElementType> _debugOrbs = new List<ElementType>();

        private static readonly Color WaterColor = new Color(0.18f, 0.86f, 1.0f, 1f);
        private static readonly Color StormColor = new Color(0.45f, 0.52f, 1.0f, 1f);
        private static readonly Color FlameColor = new Color(1.0f, 0.42f, 0.10f, 1f);

        private void Awake()
        {
            if (movement == null) movement = GetComponentInParent<MageMovementController>();
            if (spellCaster == null) spellCaster = GetComponentInParent<SpellCasterController>();
            if (visualSync == null && movement != null) visualSync = movement.GetComponentInChildren<MageVisualSync>(true);

            _selfAnimator = GetComponent<Animator>();
            if (_selfAnimator != null) _selfAnimator.enabled = false;

            _armRenderers = GetComponentsInChildren<Renderer>(true);
            CacheArmRig(ref _left, ".L");
            CacheArmRig(ref _right, ".R");
            CreateElementalOrbs();

            if (spellCaster != null)
            {
                spellCaster.OnElementAdded += HandleElementAdded;
                spellCaster.OnSpellCast += HandleSpellCast;
                spellCaster.OnMeleeAttack += HandleMeleeAttack;
            }
        }

        private void OnDestroy()
        {
            if (spellCaster != null)
            {
                spellCaster.OnElementAdded -= HandleElementAdded;
                spellCaster.OnSpellCast -= HandleSpellCast;
                spellCaster.OnMeleeAttack -= HandleMeleeAttack;
            }

            for (int i = 0; i < _orbMaterials.Length; i++)
            {
                if (_orbMaterials[i] != null) Destroy(_orbMaterials[i]);
            }
        }

        private void CacheArmRig(ref ArmRig rig, string side)
        {
            rig.upperArm = FindDeep(transform, "upper_arm" + side);
            rig.forearm = FindDeep(transform, "forearm" + side);
            rig.forearmTwist = FindDeep(transform, "forearm_twist" + side);
            rig.hand = FindDeep(transform, "hand" + side);
            rig.sleeveMid = FindDeep(transform, "sleeve_mid" + side);
            rig.sleeveTip = FindDeep(transform, "sleeve_tip" + side);

            rig.thumb = FindChain(transform, "thumb", side);
            rig.index = FindChain(transform, "index", side);
            rig.middle = FindChain(transform, "middle", side);
            rig.ring = FindChain(transform, "ring", side);
            rig.pinky = FindChain(transform, "pinky", side);

            if (rig.upperArm != null) rig.uaBind = rig.upperArm.localRotation;
            if (rig.forearm != null) rig.faBind = rig.forearm.localRotation;
            if (rig.forearmTwist != null) rig.ftBind = rig.forearmTwist.localRotation;
            if (rig.hand != null) rig.handBind = rig.hand.localRotation;
            if (rig.sleeveMid != null) rig.smBind = rig.sleeveMid.localRotation;
            if (rig.sleeveTip != null) rig.stBind = rig.sleeveTip.localRotation;

            rig.thumbBind = CaptureBinds(rig.thumb);
            rig.indexBind = CaptureBinds(rig.index);
            rig.middleBind = CaptureBinds(rig.middle);
            rig.ringBind = CaptureBinds(rig.ring);
            rig.pinkyBind = CaptureBinds(rig.pinky);
        }

        private static Transform[] FindChain(Transform root, string prefix, string side)
        {
            return new[]
            {
                FindDeep(root, $"{prefix}_01{side}"),
                FindDeep(root, $"{prefix}_02{side}"),
                FindDeep(root, $"{prefix}_03{side}")
            };
        }

        private static Quaternion[] CaptureBinds(Transform[] chain)
        {
            var rots = new Quaternion[chain.Length];
            for (int i = 0; i < chain.Length; i++)
            {
                rots[i] = chain[i] != null ? chain[i].localRotation : Quaternion.identity;
            }
            return rots;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindDeep(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private void CreateElementalOrbs()
        {
            int vmLayer = LayerMask.NameToLayer("Viewmodel");
            if (vmLayer < 0) vmLayer = gameObject.layer;

            var ringGo = new GameObject("LeftPalmOrbRing");
            ringGo.layer = vmLayer;
            ringGo.transform.SetParent(transform, false);
            _orbRingRoot = ringGo.transform;

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            for (int i = 0; i < 3; i++)
            {
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = $"ElementOrb_{i}";
                sphere.layer = vmLayer;
                Destroy(sphere.GetComponent<Collider>());
                sphere.transform.SetParent(_orbRingRoot, false);
                sphere.transform.localScale = Vector3.zero;

                var rend = sphere.GetComponent<Renderer>();
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;

                var mat = new Material(shader);
                mat.SetColor("_BaseColor", WaterColor);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", WaterColor * 3.0f);
                mat.SetFloat("_Smoothness", 0.85f);
                rend.sharedMaterial = mat;

                _orbs[i] = sphere.transform;
                _orbRenderers[i] = rend;
                _orbMaterials[i] = mat;
                _orbScales[i] = 0f;
            }

            var lightGo = new GameObject("OrbPalmGlowLight");
            lightGo.layer = vmLayer;
            lightGo.transform.SetParent(_orbRingRoot, false);
            lightGo.transform.localPosition = Vector3.zero;
            _orbGlowLight = lightGo.AddComponent<Light>();
            _orbGlowLight.type = LightType.Point;
            _orbGlowLight.color = WaterColor;
            _orbGlowLight.intensity = 0f;
            _orbGlowLight.range = 0.55f;
            _orbGlowLight.shadows = LightShadows.None;
            _orbGlowLight.cullingMask = 1 << vmLayer;
        }

        private void HandleElementAdded(ElementType element)
        {
            switch (element)
            {
                case ElementType.Water:
                    _thumbTwitchTimer = TwitchDuration;
                    break;
                case ElementType.Storm:
                    _indexTwitchTimer = TwitchDuration;
                    break;
                case ElementType.Flame:
                    _pinkyTwitchTimer = TwitchDuration;
                    break;
            }

            _recoilVel += new Vector3(0f, 0.03f, -0.025f);
        }

        private void HandleMeleeAttack()
        {
            _activeAction = _nextMeleeLeft ? FpsCastAnimType.MeleeLeft : FpsCastAnimType.MeleeRight;
            _nextMeleeLeft = !_nextMeleeLeft;
            _actionDuration = 0.36f;
            _actionTimer = _actionDuration;
            _recoilVel += new Vector3(0f, -0.04f, -0.15f);
        }

        private void HandleSpellCast(SpellDefinition spell, bool isSelfCast)
        {
            if (spell == null) return;

            if (isSelfCast)
            {
                _activeAction = FpsCastAnimType.SelfCast;
                _actionDuration = 0.46f;
                _actionTimer = _actionDuration;
                _recoilVel += new Vector3(0f, 0.02f, -0.12f);
                return;
            }

            if (spell.lmbIsChanneled && spell.lmbBehavior == SpellLmbBehavior.SteamStream)
            {
                return;
            }

            switch (spell.lmbBehavior)
            {
                case SpellLmbBehavior.WaterBolt:
                case SpellLmbBehavior.StormBolt:
                case SpellLmbBehavior.Fireball:
                case SpellLmbBehavior.ShockingWater:
                    _activeAction = FpsCastAnimType.Cast1H;
                    _actionDuration = 0.40f;
                    _recoilVel += new Vector3(0f, 0.05f, -0.18f);
                    break;

                case SpellLmbBehavior.ChainLightning:
                case SpellLmbBehavior.ElectricWhirlpool:
                case SpellLmbBehavior.TripleLightning:
                case SpellLmbBehavior.SkyWrathAoE:
                case SpellLmbBehavior.FireTornado:
                    _activeAction = FpsCastAnimType.CastCall;
                    _actionDuration = 0.58f;
                    _recoilVel += new Vector3(0f, 0.08f, -0.10f);
                    break;

                default:
                    _activeAction = FpsCastAnimType.Cast2H;
                    _actionDuration = 0.50f;
                    _recoilVel += new Vector3(0f, 0.06f, -0.22f);
                    break;
            }
            _actionTimer = _actionDuration;
        }

        public void SetDebugFpsPose(string poseName)
        {
            _debugPose = string.IsNullOrEmpty(poseName) ? null : poseName;
            _debugOrbs.Clear();
            _poseInitialized = false;

            if (_debugPose == null)
            {
                _activeAction = FpsCastAnimType.None;
                _actionTimer = 0f;
                return;
            }

            _activeAction = FpsCastAnimType.None;
            _actionTimer = 0f;
            _magicBlend = 0f;
            _walkBlend = 0f;
            _sprintBlend = 0f;
            _crouchBlend = 0f;
            _slideBlend = 0f;
            _airBlend = 0f;
            _mantleBlend = 0f;
            _channelBlend = 0f;
            _thumbTwitchTimer = 0f;
            _indexTwitchTimer = 0f;
            _pinkyTwitchTimer = 0f;

            switch (_debugPose)
            {
                case "MeleeIdle":
                    break;
                case "MeleePunch":
                    _activeAction = FpsCastAnimType.MeleeRight;
                    _actionDuration = 0.36f;
                    _actionTimer = 0.22f;
                    break;
                case "MagicIdleOrbs":
                    _magicBlend = 1f;
                    _debugOrbs.Add(ElementType.Water);
                    _debugOrbs.Add(ElementType.Storm);
                    _debugOrbs.Add(ElementType.Flame);
                    for (int i = 0; i < 3; i++) _orbScales[i] = 1f;
                    break;
                case "Cast1H":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.Cast1H;
                    _actionDuration = 0.40f;
                    _actionTimer = 0.24f;
                    break;
                case "Cast2H":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.Cast2H;
                    _actionDuration = 0.50f;
                    _actionTimer = 0.28f;
                    break;
                case "CastCall":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.CastCall;
                    _actionDuration = 0.58f;
                    _actionTimer = 0.30f;
                    break;
                case "CastChannel":
                    _magicBlend = 1f;
                    _channelBlend = 1f;
                    break;
                case "SelfCast":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.SelfCast;
                    _actionDuration = 0.46f;
                    _actionTimer = 0.23f;
                    break;
                case "Slide":
                    _magicBlend = 1f;
                    _slideBlend = 1f;
                    _debugOrbs.Add(ElementType.Flame);
                    _debugOrbs.Add(ElementType.Storm);
                    _orbScales[0] = 1f;
                    _orbScales[1] = 1f;
                    break;
                case "Sprint":
                    _sprintBlend = 1f;
                    break;
                case "Mantle":
                    _mantleBlend = 1f;
                    _mantleProgress = 0.42f;
                    break;
            }

            EvaluatePose(0.016f, freezeDebug: true);
        }

        private void LateUpdate()
        {
            bool showFps = visualSync == null || !visualSync.IsThirdPerson;
            SetArmsVisible(showFps);
            if (!showFps) return;

            if (Time.timeScale <= 0.001f && _debugPose == null) return;

            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.04f);
            EvaluatePose(dt, freezeDebug: _debugPose != null);
        }

        private void SetArmsVisible(bool visible)
        {
            if (viewmodelCamera != null && viewmodelCamera.enabled != visible)
            {
                viewmodelCamera.enabled = visible;
            }
            if (_armRenderers != null)
            {
                for (int i = 0; i < _armRenderers.Length; i++)
                {
                    if (_armRenderers[i] != null && _armRenderers[i].enabled != visible)
                    {
                        _armRenderers[i].enabled = visible;
                    }
                }
            }
            if (_orbRingRoot != null && _orbRingRoot.gameObject.activeSelf != (visible && !_isCarryingFlag))
            {
                _orbRingRoot.gameObject.SetActive(visible && !_isCarryingFlag);
            }
            if (_carriedFlag1P != null && _carriedFlag1P.activeSelf != (visible && _isCarryingFlag))
            {
                _carriedFlag1P.SetActive(visible && _isCarryingFlag);
            }
        }

        private void EvaluatePose(float dt, bool freezeDebug)
        {
            if (!freezeDebug)
            {
                UpdateBlendsAndTimers(dt);
            }

            // 1. Base mode poses: Melee (closer relaxed brawler guard) vs Magic (natural sorcerer stance, palms up)
            ArmPose meleeL = BuildMeleeIdlePose(isLeft: true);
            ArmPose meleeR = BuildMeleeIdlePose(isLeft: false);
            ArmPose magicL = BuildMagicIdlePose(isLeft: true);
            ArmPose magicR = BuildMagicIdlePose(isLeft: false);

            ArmPose targetL = ArmPose.Lerp(meleeL, magicL, _magicBlend);
            ArmPose targetR = ArmPose.Lerp(meleeR, magicR, _magicBlend);

            // 2. Subtle organic living finger breathing so hands never look like frozen statues
            ApplyLivingFingerMicroMotion(ref targetL, phaseOffset: 0.0f);
            ApplyLivingFingerMicroMotion(ref targetR, phaseOffset: 1.7f);

            // 3. Locomotion overlays (subtle vertical walk/sprint bob, crouch, slide, air, mantle)
            ApplyLocomotionPose(ref targetL, ref targetR, out Vector3 rootOffset, out Vector3 rootEuler);

            // 4. Channeling Steam (13) overlay
            if (_channelBlend > 0.005f)
            {
                ApplyChannelOverlay(ref targetL, ref targetR, _channelBlend);
            }

            // 5. Active Melee / Spell Cast action overlay with smooth anticipation & follow-through
            if (_activeAction != FpsCastAnimType.None && _actionDuration > 0.01f)
            {
                float normT = 1f - Mathf.Clamp01(_actionTimer / _actionDuration);
                ApplyActionOverlay(ref targetL, ref targetR, ref rootOffset, ref rootEuler, _activeAction, normT);
            }

            // 6. Left-hand element-selection finger twitches (1=Thumb, 2=Index, 3=Pinky + Ring!)
            ApplyElementFingerTwitches(ref targetL);

            // 6b. CTF Flag-Carrying two-handed diagonal grip overlay!
            if (_flagCarryBlend > 0.005f)
            {
                ArmPose flagL = BuildFlagCarryPose(isLeft: true);
                ArmPose flagR = BuildFlagCarryPose(isLeft: false);
                targetL = ArmPose.Lerp(targetL, flagL, _flagCarryBlend);
                targetR = ArmPose.Lerp(targetR, flagR, _flagCarryBlend);
                // Heroic athletic bob & sway while carrying flag
                float fBob = Mathf.Sin(_bobPhase) * (0.012f * _walkBlend + 0.022f * _sprintBlend);
                rootOffset += new Vector3(0.01f, -0.02f + fBob, 0.02f) * _flagCarryBlend;
                rootEuler += new Vector3(2.5f, 0f, -2.5f * Mathf.Cos(_bobPhase * 0.5f) * _sprintBlend) * _flagCarryBlend;
            }

            // 7. Smooth per-joint damping so transitions feel fluid & weighted (instant when debug-frozen)
            if (!_poseInitialized || freezeDebug)
            {
                _smoothL = targetL;
                _smoothR = targetR;
                _poseInitialized = true;
            }
            else
            {
                float smoothRate = _activeAction != FpsCastAnimType.None ? 24f : 15f;
                float alpha = 1f - Mathf.Exp(-smoothRate * dt);
                _smoothL = ArmPose.Lerp(_smoothL, targetL, alpha);
                _smoothR = ArmPose.Lerp(_smoothR, targetR, alpha);
            }

            // 8. Apply root transform (closer framing + sway + subtle vertical bob + spring recoil)
            transform.localPosition = baseLocalPosition + rootOffset + _swayOffset + _recoilOffset;
            transform.localRotation = Quaternion.Euler(baseLocalEuler + rootEuler + _swayRotOffset);

            // 9. Apply final rotations to all 43 bones (distributed supination for zero wrist pinch!)
            ApplyArmRig(_left, _smoothL, isLeft: true);
            ApplyArmRig(_right, _smoothR, isLeft: false);

            // 10. Soft gravity drape on wide wizard sleeves
            ApplySleeveGravityDrape(_left);
            ApplySleeveGravityDrape(_right);

            // 11. Update 3 orbiting elemental orbs hovering above the Left Palm (hidden while carrying flag)
            if (_isCarryingFlag)
            {
                if (_orbRingRoot != null && _orbRingRoot.gameObject.activeSelf) _orbRingRoot.gameObject.SetActive(false);
                UpdateCarriedFlag1PTransform();
            }
            else
            {
                UpdateElementalOrbs(dt);
            }
        }

        private static ArmPose BuildFlagCarryPose(bool isLeft)
        {
            if (isLeft)
            {
                // Lower-left hand gripping lower shaft across front of body
                return new ArmPose
                {
                    uaForward = 24f,
                    uaPitch = -14f,
                    uaRoll = -12f,
                    faBend = 56f,
                    faPitch = 12f,
                    supination = 18f,
                    wristPitch = 4f,
                    wristYaw = 10f,
                    thumbCurl = 0.72f,
                    indexCurl = 0.88f,
                    middleCurl = 0.90f,
                    ringCurl = 0.90f,
                    pinkyCurl = 0.88f,
                    fingerSpread = 0.04f
                };
            }
            // Upper-right hand raised gripping upper shaft diagonally!
            return new ArmPose
            {
                uaForward = 16f,
                uaPitch = 14f,
                uaRoll = 10f,
                faBend = 68f,
                faPitch = 24f,
                supination = -18f,
                wristPitch = -6f,
                wristYaw = -8f,
                thumbCurl = 0.72f,
                indexCurl = 0.88f,
                middleCurl = 0.90f,
                ringCurl = 0.90f,
                pinkyCurl = 0.88f,
                fingerSpread = 0.04f
            };
        }

        private void UpdateCarriedFlag1PTransform()
        {
            if (_carriedFlag1P == null || !_carriedFlag1P.activeSelf) return;
            if (_left.hand == null || _right.hand == null) return;

            Vector3 lGrip = _left.hand.position + _left.hand.forward * 0.04f;
            Vector3 rGrip = _right.hand.position + _right.hand.forward * 0.04f;
            Vector3 poleDir = rGrip - lGrip;
            if (poleDir.sqrMagnitude < 0.005f)
            {
                poleDir = transform.TransformDirection(new Vector3(0.65f, 0.55f, 0.25f));
            }
            poleDir.Normalize();

            _carriedFlag1P.transform.position = Vector3.Lerp(lGrip, rGrip, 0.56f);
            Vector3 upRef = Vector3.Cross(poleDir, transform.forward).normalized;
            if (upRef.y < 0f) upRef = -upRef;
            _carriedFlag1P.transform.rotation = Quaternion.LookRotation(poleDir, upRef);
        }

        private void UpdateBlendsAndTimers(float dt)
        {
            bool isMagic = spellCaster != null && spellCaster.CurrentMode == CombatMode.Magic;
            _magicBlend = Mathf.MoveTowards(_magicBlend, isMagic ? 1f : 0f, dt * 5.8f);
            _flagCarryBlend = Mathf.MoveTowards(_flagCarryBlend, _isCarryingFlag ? 1f : 0f, dt * 8.5f);

            bool isChannel = spellCaster != null && spellCaster.IsChannelingSteam;
            _channelBlend = Mathf.MoveTowards(_channelBlend, isChannel ? 1f : 0f, dt * 8.0f);

            MovementState st = movement != null ? movement.CurrentState : MovementState.Idle;
            float speed = movement != null ? movement.HorizontalSpeed : 0f;
            bool grounded = movement == null || movement.IsGrounded;

            if (_wasGrounded && !grounded)
            {
                _jumpLift = 0.036f;
            }
            else if (!_wasGrounded && grounded)
            {
                _landingDip = -0.052f;
            }
            _wasGrounded = grounded;
            _jumpLift = Mathf.Lerp(_jumpLift, 0f, dt * 7f);
            _landingDip = Mathf.Lerp(_landingDip, 0f, dt * 9f);

            float targetWalk = (st == MovementState.Walk || (st == MovementState.Crouch && speed > 0.3f)) ? Mathf.Clamp01(speed / 6.5f) : 0f;
            float targetSprint = st == MovementState.Sprint ? Mathf.Clamp01(speed / 10.5f) : 0f;
            float targetCrouch = st == MovementState.Crouch ? 1f : 0f;
            float targetSlide = st == MovementState.Slide ? 1f : 0f;
            float targetAir = st == MovementState.Air ? 1f : 0f;
            float targetMantle = st == MovementState.Mantle ? 1f : 0f;

            _walkBlend = Mathf.Lerp(_walkBlend, targetWalk, dt * 9f);
            _sprintBlend = Mathf.Lerp(_sprintBlend, targetSprint, dt * 9f);
            _crouchBlend = Mathf.Lerp(_crouchBlend, targetCrouch, dt * 10f);
            _slideBlend = Mathf.Lerp(_slideBlend, targetSlide, dt * 11f);
            _airBlend = Mathf.Lerp(_airBlend, targetAir, dt * 8f);
            _mantleBlend = Mathf.Lerp(_mantleBlend, targetMantle, dt * 13f);

            if (st == MovementState.Mantle)
            {
                _mantleProgress = Mathf.Clamp01(_mantleProgress + dt * 1.4f);
            }
            else
            {
                _mantleProgress = 0f;
            }

            float bobFreq = Mathf.Lerp(walkBobFreq, sprintBobFreq, _sprintBlend);
            if (_walkBlend > 0.02f || _sprintBlend > 0.02f)
            {
                _bobPhase += dt * bobFreq;
            }

            if (_actionTimer > 0f)
            {
                _actionTimer -= dt;
                if (_actionTimer <= 0f)
                {
                    _actionTimer = 0f;
                    _activeAction = FpsCastAnimType.None;
                }
            }

            if (_thumbTwitchTimer > 0f) _thumbTwitchTimer = Mathf.Max(0f, _thumbTwitchTimer - dt);
            if (_indexTwitchTimer > 0f) _indexTwitchTimer = Mathf.Max(0f, _indexTwitchTimer - dt);
            if (_pinkyTwitchTimer > 0f) _pinkyTwitchTimer = Mathf.Max(0f, _pinkyTwitchTimer - dt);

            // Smooth rotational + positional mouse sway
            Vector3 targetSway = Vector3.zero;
            Vector3 targetSwayRot = Vector3.zero;
            if (movement != null && movement.IsCursorLocked && Mouse.current != null)
            {
                Vector2 md = Mouse.current.delta.ReadValue();
                targetSway.x = Mathf.Clamp(-md.x * swayAmount * 0.07f, -swayMax, swayMax);
                targetSway.y = Mathf.Clamp(-md.y * swayAmount * 0.07f, -swayMax, swayMax);
                targetSwayRot.y = Mathf.Clamp(-md.x * 0.09f, -3.2f, 3.2f);
                targetSwayRot.x = Mathf.Clamp(md.y * 0.08f, -2.5f, 2.5f);
                targetSwayRot.z = Mathf.Clamp(-md.x * 0.07f, -2.5f, 2.5f);
            }
            _swayOffset = Vector3.Lerp(_swayOffset, targetSway, dt * swaySmooth);
            _swayRotOffset = Vector3.Lerp(_swayRotOffset, targetSwayRot, dt * swaySmooth);

            // Damped spring recoil recovery
            Vector3 recoilAcc = -_recoilOffset * 145f - _recoilVel * 19f;
            _recoilVel += recoilAcc * dt;
            _recoilOffset += _recoilVel * dt;
        }

        private static ArmPose BuildMeleeIdlePose(bool isLeft)
        {
            // Clean, balanced AAA FPS brawler guard: hands closer together in the lower-middle third,
            // burgundy & gold cuffs framing both wrists without crowding the crosshair, natural L/R asymmetry.
            return new ArmPose
            {
                uaForward = isLeft ? 63f : 61f,
                uaPitch = isLeft ? -22f : -25f,
                uaRoll = 8f,
                faBend = isLeft ? 39f : 41f,
                faPitch = isLeft ? 22f : 24f,
                supination = isLeft ? 74f : 70f,
                wristPitch = isLeft ? 2f : 4f,
                wristYaw = isLeft ? 8f : 10f,
                thumbCurl = 0.48f,
                indexCurl = 0.46f,
                middleCurl = 0.54f,
                ringCurl = 0.62f,
                pinkyCurl = 0.70f,
                fingerSpread = 0.05f
            };
        }

        private static ArmPose BuildMagicIdlePose(bool isLeft)
        {
            // Natural battle-mage stance (hands closer together, burgundy & gold cuffs clearly framed):
            // - Left hand cradles the 3 orbiting elemental orbs comfortably palm-up in the lower-left third.
            // - Right hand sits slightly poised/higher with open curved sorcerer fingers ready to cast.
            return new ArmPose
            {
                uaForward = isLeft ? 65f : 63f,
                uaPitch = isLeft ? -18f : -15f,
                uaRoll = 8f,
                faBend = isLeft ? 40f : 38f,
                faPitch = isLeft ? 14f : 20f,
                supination = isLeft ? 158f : 146f,
                wristPitch = isLeft ? -24f : -16f,
                wristYaw = isLeft ? 12f : 8f,
                thumbCurl = 0.14f,
                indexCurl = isLeft ? 0.14f : 0.16f,
                middleCurl = isLeft ? 0.20f : 0.22f,
                ringCurl = isLeft ? 0.28f : 0.30f,
                pinkyCurl = isLeft ? 0.36f : 0.36f,
                fingerSpread = 0.32f
            };
        }

        private static void ApplyLivingFingerMicroMotion(ref ArmPose pose, float phaseOffset)
        {
            float t = Time.time * 1.85f + phaseOffset;
            pose.indexCurl = Mathf.Clamp01(pose.indexCurl + Mathf.Sin(t) * 0.022f);
            pose.middleCurl = Mathf.Clamp01(pose.middleCurl + Mathf.Sin(t + 0.6f) * 0.025f);
            pose.ringCurl = Mathf.Clamp01(pose.ringCurl + Mathf.Sin(t + 1.2f) * 0.028f);
            pose.pinkyCurl = Mathf.Clamp01(pose.pinkyCurl + Mathf.Sin(t + 1.8f) * 0.032f);
        }

        private void ApplyLocomotionPose(ref ArmPose L, ref ArmPose R, out Vector3 rootOffset, out Vector3 rootEuler)
        {
            float t = Time.time;
            float breathe = Mathf.Sin(t * 2.0f);
            rootOffset = new Vector3(0f, breathe * 0.0045f + _jumpLift + _landingDip, 0f);
            rootEuler = new Vector3(breathe * 0.4f, 0f, 0f);

            // Walk: clean, barely-noticeable vertical step bob (minimal horizontal sway!)
            if (_walkBlend > 0.01f)
            {
                float vertBob = Mathf.Sin(_bobPhase * 2f);
                float tinySide = Mathf.Sin(_bobPhase);
                rootOffset.y += vertBob * 0.0065f * _walkBlend;
                rootOffset.x += tinySide * 0.0025f * _walkBlend;
                L.uaPitch += vertBob * 1.4f * _walkBlend;
                R.uaPitch += vertBob * 1.4f * _walkBlend;
            }

            // Sprint: smooth, restrained vertical up-and-down jog bounce (NO wide side-to-side flailing!)
            if (_sprintBlend > 0.01f)
            {
                float vertBob = Mathf.Sin(_bobPhase * 2f);
                float tinySide = Mathf.Sin(_bobPhase);
                rootOffset.y += (-0.018f + vertBob * 0.012f) * _sprintBlend;
                rootOffset.x += tinySide * 0.0045f * _sprintBlend;
                rootOffset.z -= 0.016f * _sprintBlend;
                rootEuler.x += (3.2f + vertBob * 0.7f) * _sprintBlend;
                rootEuler.z += tinySide * 0.4f * _sprintBlend;

                // Subtle compact sprint readiness with synchronized vertical cushion
                L.uaPitch += (-4.5f + vertBob * 2.6f) * _sprintBlend;
                R.uaPitch += (-4.5f + vertBob * 2.6f) * _sprintBlend;
                L.faPitch += (-2.0f - vertBob * 1.4f) * _sprintBlend;
                R.faPitch += (-2.0f - vertBob * 1.4f) * _sprintBlend;
                L.faBend += 5f * _sprintBlend;
                R.faBend += 5f * _sprintBlend;
            }

            // Crouch: lower, tucked compact posture
            if (_crouchBlend > 0.01f)
            {
                rootOffset.y -= 0.032f * _crouchBlend;
                rootOffset.z += 0.018f * _crouchBlend;
                L.faBend += 6f * _crouchBlend;
                R.faBend += 6f * _crouchBlend;
            }

            // Slide: sleek low-center combat tilt (hands angled naturally for momentum balance)
            if (_slideBlend > 0.01f)
            {
                rootOffset += new Vector3(-0.018f, -0.048f, 0.025f) * _slideBlend;
                rootEuler += new Vector3(3.5f, 0f, -7.5f) * _slideBlend;

                L.uaPitch += -9f * _slideBlend;
                L.uaForward += -5f * _slideBlend;
                R.uaPitch += 6f * _slideBlend;
                R.uaForward += 6f * _slideBlend;
                R.supination = Mathf.Lerp(R.supination, 52f, _slideBlend * 0.45f);
            }

            // Jump / Air: buoyant weightless hover
            if (_airBlend > 0.01f)
            {
                rootOffset.y -= 0.020f * _airBlend;
                L.uaPitch += 6.5f * _airBlend;
                R.uaPitch += 6.5f * _airBlend;
                L.uaForward -= 4f * _airBlend;
                R.uaForward -= 4f * _airBlend;
            }

            // Mantle (Ledge Climb): hands reach up, grip ledge firmly, pull body over with weight
            if (_mantleBlend > 0.01f)
            {
                float grabPhase = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_mantleProgress / 0.35f));
                float pullPhase = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_mantleProgress - 0.30f) / 0.65f));
                float pitchCurve = Mathf.Lerp(32f, -22f, pullPhase) * grabPhase;

                ArmPose mantlePose = new ArmPose
                {
                    uaForward = Mathf.Lerp(74f, 58f, pullPhase),
                    uaPitch = pitchCurve,
                    uaRoll = 0f,
                    faBend = Mathf.Lerp(22f, 48f, pullPhase),
                    faPitch = Mathf.Lerp(26f, -8f, pullPhase),
                    supination = 12f,
                    wristPitch = 26f,
                    wristYaw = 0f,
                    thumbCurl = 0.78f,
                    indexCurl = 0.88f,
                    middleCurl = 0.90f,
                    ringCurl = 0.90f,
                    pinkyCurl = 0.90f,
                    fingerSpread = 0.14f
                };

                L = ArmPose.Lerp(L, mantlePose, _mantleBlend);
                R = ArmPose.Lerp(R, mantlePose, _mantleBlend);
                rootOffset.z += Mathf.Lerp(0.07f, -0.04f, pullPhase) * _mantleBlend;
                rootOffset.y += Mathf.Lerp(0.05f, -0.07f, pullPhase) * _mantleBlend;
            }
        }

        private void ApplyChannelOverlay(ref ArmPose L, ref ArmPose R, float weight)
        {
            float jitter = Mathf.Sin(Time.time * 40f) * 1.2f;
            float jitter2 = Mathf.Cos(Time.time * 35f) * 1.0f;

            ArmPose chanL = new ArmPose
            {
                uaForward = 76f + jitter,
                uaPitch = 14f + jitter2,
                uaRoll = 6f,
                faBend = 28f,
                faPitch = 24f,
                supination = 96f,
                wristPitch = 44f,
                wristYaw = -4f,
                thumbCurl = 0.12f,
                indexCurl = 0.08f,
                middleCurl = 0.12f,
                ringCurl = 0.16f,
                pinkyCurl = 0.22f,
                fingerSpread = 0.60f
            };
            ArmPose chanR = chanL;
            chanR.uaForward = 76f - jitter;
            chanR.uaPitch = 14f - jitter2;

            L = ArmPose.Lerp(L, chanL, weight);
            R = ArmPose.Lerp(R, chanR, weight);
        }

        private void ApplyActionOverlay(
            ref ArmPose L, ref ArmPose R,
            ref Vector3 rootOffset, ref Vector3 rootEuler,
            FpsCastAnimType action, float t)
        {
            switch (action)
            {
                case FpsCastAnimType.MeleeRight:
                case FpsCastAnimType.MeleeLeft:
                {
                    bool isLeftPunch = action == FpsCastAnimType.MeleeLeft;
                    // Snappy anticipation (0..0.16) -> explosive punch snap (0.16..0.44) -> smooth recovery (0.44..1.0)
                    float windup = EvalSmoothBell(t, 0.0f, 0.13f, 0.26f);
                    float thrust = EvalSnappyBell(t, 0.14f, 0.36f, 1.0f);

                    ArmPose punchPose = new ArmPose
                    {
                        uaForward = 78f,
                        uaPitch = 30f,
                        uaRoll = -6f,
                        faBend = 36f,
                        faPitch = 34f,
                        supination = 26f, // Crisp forward boxer jab impact!
                        wristPitch = -4f,
                        wristYaw = 12f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    ArmPose offHandGuard = new ArmPose
                    {
                        uaForward = 52f,
                        uaPitch = -32f,
                        uaRoll = 8f,
                        faBend = 46f,
                        faPitch = 16f,
                        supination = 68f,
                        wristPitch = 0f,
                        wristYaw = 4f,
                        thumbCurl = 0.68f,
                        indexCurl = 0.72f,
                        middleCurl = 0.78f,
                        ringCurl = 0.82f,
                        pinkyCurl = 0.85f,
                        fingerSpread = 0f
                    };

                    if (isLeftPunch)
                    {
                        L.uaForward -= windup * 11f;
                        L.uaPitch -= windup * 5f;
                        L = ArmPose.Lerp(L, punchPose, thrust);
                        R = ArmPose.Lerp(R, offHandGuard, thrust * 0.85f);
                        rootEuler.y += thrust * 4.2f;
                        rootEuler.z -= thrust * 1.8f;
                    }
                    else
                    {
                        R.uaForward -= windup * 11f;
                        R.uaPitch -= windup * 5f;
                        R = ArmPose.Lerp(R, punchPose, thrust);
                        L = ArmPose.Lerp(L, offHandGuard, thrust * 0.85f);
                        rootEuler.y -= thrust * 4.2f;
                        rootEuler.z += thrust * 1.8f;
                    }
                    rootOffset.z += thrust * 0.065f - windup * 0.025f;
                    break;
                }

                case FpsCastAnimType.Cast1H:
                {
                    // Crisp 1-handed forward palm thrust with subtle wrist flick follow-through
                    float windup = EvalSmoothBell(t, 0.0f, 0.15f, 0.28f);
                    float thrust = EvalSnappyBell(t, 0.14f, 0.38f, 1.0f);
                    float wristLag = EvalSmoothBell(t, 0.24f, 0.48f, 0.95f);

                    ArmPose castR = new ArmPose
                    {
                        uaForward = 76f,
                        uaPitch = 20f,
                        uaRoll = 4f,
                        faBend = 30f,
                        faPitch = 28f,
                        supination = 82f,
                        wristPitch = 36f + wristLag * 18f,
                        wristYaw = -4f,
                        thumbCurl = 0.06f,
                        indexCurl = 0.04f,
                        middleCurl = 0.06f,
                        ringCurl = 0.10f,
                        pinkyCurl = 0.14f,
                        fingerSpread = 0.78f
                    };

                    R.uaForward -= windup * 12f;
                    R.uaPitch -= windup * 5f;
                    R = ArmPose.Lerp(R, castR, thrust);
                    L.uaForward -= thrust * 5f;
                    L.uaPitch -= thrust * 4f;
                    rootOffset.z += thrust * 0.055f;
                    break;
                }

                case FpsCastAnimType.Cast2H:
                {
                    // Fluid dual-hand gather -> explosive two-hand push with open palms & follow-through
                    float gather = EvalSmoothBell(t, 0.0f, 0.22f, 0.38f);
                    float push = EvalSnappyBell(t, 0.20f, 0.46f, 1.0f);
                    float wristLag = EvalSmoothBell(t, 0.30f, 0.56f, 0.96f);

                    ArmPose gatherPose = new ArmPose
                    {
                        uaForward = 56f,
                        uaPitch = -8f,
                        uaRoll = 12f,
                        faBend = 54f,
                        faPitch = 24f,
                        supination = 122f,
                        wristPitch = 8f,
                        wristYaw = 14f,
                        thumbCurl = 0.26f,
                        indexCurl = 0.26f,
                        middleCurl = 0.30f,
                        ringCurl = 0.34f,
                        pinkyCurl = 0.38f,
                        fingerSpread = 0.30f
                    };

                    ArmPose pushPose = new ArmPose
                    {
                        uaForward = 76f,
                        uaPitch = 20f,
                        uaRoll = 0f,
                        faBend = 28f,
                        faPitch = 28f,
                        supination = 74f,
                        wristPitch = 40f + wristLag * 16f,
                        wristYaw = -6f,
                        thumbCurl = 0.06f,
                        indexCurl = 0.04f,
                        middleCurl = 0.06f,
                        ringCurl = 0.10f,
                        pinkyCurl = 0.14f,
                        fingerSpread = 0.85f
                    };

                    L = ArmPose.Lerp(L, gatherPose, gather);
                    R = ArmPose.Lerp(R, gatherPose, gather);
                    L = ArmPose.Lerp(L, pushPose, push);
                    R = ArmPose.Lerp(R, pushPose, push);
                    rootOffset.z += push * 0.068f - gather * 0.032f;
                    break;
                }

                case FpsCastAnimType.CastCall:
                {
                    // Dramatic skyward summon: Right hand sweeps UP and clenches firmly into a fist!
                    float rise = EvalSnappyBell(t, 0.0f, 0.40f, 1.0f);
                    float clench = EvalSmoothBell(t, 0.20f, 0.46f, 0.90f);

                    ArmPose callR = new ArmPose
                    {
                        uaForward = 72f,
                        uaPitch = 40f,
                        uaRoll = 8f,
                        faBend = 28f,
                        faPitch = 40f,
                        supination = 124f,
                        wristPitch = -6f,
                        wristYaw = 8f,
                        thumbCurl = Mathf.Lerp(0.12f, 1.00f, clench),
                        indexCurl = Mathf.Lerp(0.10f, 1.00f, clench),
                        middleCurl = Mathf.Lerp(0.12f, 1.00f, clench),
                        ringCurl = Mathf.Lerp(0.16f, 1.00f, clench),
                        pinkyCurl = Mathf.Lerp(0.20f, 1.00f, clench),
                        fingerSpread = Mathf.Lerp(0.65f, 0.0f, clench)
                    };

                    R = ArmPose.Lerp(R, callR, rise);
                    L.uaPitch -= rise * 7f;
                    rootOffset.y += rise * 0.028f;
                    break;
                }

                case FpsCastAnimType.SelfCast:
                {
                    // Pull palms decisively inward toward chest and clench tightly into fists!
                    float pull = EvalSnappyBell(t, 0.0f, 0.44f, 1.0f);
                    float clench = EvalSmoothBell(t, 0.16f, 0.48f, 0.92f);

                    ArmPose selfR = new ArmPose
                    {
                        uaForward = 60f,
                        uaPitch = 14f,
                        uaRoll = 14f,
                        faBend = 56f,
                        faPitch = 34f,
                        supination = 146f,
                        wristPitch = -10f,
                        wristYaw = 14f,
                        thumbCurl = Mathf.Lerp(0.12f, 1.00f, clench),
                        indexCurl = Mathf.Lerp(0.10f, 1.00f, clench),
                        middleCurl = Mathf.Lerp(0.12f, 1.00f, clench),
                        ringCurl = Mathf.Lerp(0.16f, 1.00f, clench),
                        pinkyCurl = Mathf.Lerp(0.20f, 1.00f, clench),
                        fingerSpread = Mathf.Lerp(0.40f, 0.0f, clench)
                    };

                    ArmPose selfL = selfR;
                    selfL.faBend = 50f;

                    R = ArmPose.Lerp(R, selfR, pull);
                    L = ArmPose.Lerp(L, selfL, pull * 0.72f);
                    rootOffset.z -= pull * 0.038f;
                    break;
                }
            }
        }

        private void ApplyElementFingerTwitches(ref ArmPose leftPose)
        {
            if (_thumbTwitchTimer > 0f)
            {
                float p = Mathf.Sin((1f - _thumbTwitchTimer / TwitchDuration) * Mathf.PI);
                leftPose.thumbCurl = Mathf.Clamp01(leftPose.thumbCurl + p * 0.65f);
            }

            if (_indexTwitchTimer > 0f)
            {
                float p = Mathf.Sin((1f - _indexTwitchTimer / TwitchDuration) * Mathf.PI);
                leftPose.indexCurl = Mathf.Clamp01(leftPose.indexCurl + p * 0.74f);
            }

            if (_pinkyTwitchTimer > 0f)
            {
                float p = Mathf.Sin((1f - _pinkyTwitchTimer / TwitchDuration) * Mathf.PI);
                leftPose.pinkyCurl = Mathf.Clamp01(leftPose.pinkyCurl + p * 0.78f);
                // Anatomical human tendon coupling: curling pinky pulls the ring finger along!
                leftPose.ringCurl = Mathf.Clamp01(leftPose.ringCurl + p * 0.48f);
            }
        }

        private void ApplyArmRig(in ArmRig rig, in ArmPose p, bool isLeft)
        {
            float sideSign = isLeft ? 1f : -1f;

            // Anatomically accurate supination: keep upperArm & forearm hinge pure (so elbows bend cleanly
            // and wide wizard sleeves ALWAYS drape naturally downward), and distribute radius/ulna supination
            // smoothly across forearm_twist (62%) + hand (38%) for zero wrist pinch!
            float ftTwist = (p.supination * 0.62f) * sideSign;
            float handTwist = (p.supination * 0.38f) * sideSign;

            if (rig.upperArm != null)
            {
                rig.upperArm.localRotation = rig.uaBind * Quaternion.Euler(p.uaPitch, p.uaRoll * sideSign, p.uaForward * sideSign);
            }
            if (rig.forearm != null)
            {
                rig.forearm.localRotation = rig.faBind * Quaternion.Euler(p.faPitch, 0f, p.faBend * sideSign);
            }
            if (rig.forearmTwist != null)
            {
                rig.forearmTwist.localRotation = rig.ftBind * Quaternion.Euler(0f, ftTwist, 0f);
            }
            if (rig.hand != null)
            {
                rig.hand.localRotation = rig.handBind * Quaternion.Euler(p.wristPitch, handTwist, p.wristYaw * sideSign);
            }

            ApplyThumbChain(rig.thumb, rig.thumbBind, p.thumbCurl, sideSign);
            ApplyFingerChain(rig.index, rig.indexBind, p.indexCurl, spreadDeg: -8f * p.fingerSpread * sideSign);
            ApplyFingerChain(rig.middle, rig.middleBind, p.middleCurl, spreadDeg: -1f * p.fingerSpread * sideSign);
            ApplyFingerChain(rig.ring, rig.ringBind, p.ringCurl, spreadDeg: 6f * p.fingerSpread * sideSign);
            ApplyFingerChain(rig.pinky, rig.pinkyBind, p.pinkyCurl, spreadDeg: 13f * p.fingerSpread * sideSign);
        }

        private static void ApplyThumbChain(Transform[] chain, Quaternion[] binds, float curl01, float sideSign)
        {
            if (chain == null || binds == null) return;
            float c = Mathf.Clamp01(curl01);
            // Local +Z is already mirrored between L and R thumb bones, so -Z curls BOTH thumbs cleanly INWARD across the palm!
            if (chain.Length > 0 && chain[0] != null) chain[0].localRotation = binds[0] * Quaternion.Euler(-16f * c, 18f * c * sideSign, -36f * c);
            if (chain.Length > 1 && chain[1] != null) chain[1].localRotation = binds[1] * Quaternion.Euler(-22f * c, 0f, -18f * c);
            if (chain.Length > 2 && chain[2] != null) chain[2].localRotation = binds[2] * Quaternion.Euler(-38f * c, 0f, -8f * c);
        }

        private static void ApplyFingerChain(Transform[] chain, Quaternion[] binds, float curl01, float spreadDeg)
        {
            if (chain == null || binds == null) return;
            float c = Mathf.Clamp01(curl01);
            float a0 = -68f * c;
            float a1 = -82f * c;
            float a2 = -58f * c;

            if (chain.Length > 0 && chain[0] != null) chain[0].localRotation = binds[0] * Quaternion.Euler(a0, 0f, spreadDeg);
            if (chain.Length > 1 && chain[1] != null) chain[1].localRotation = binds[1] * Quaternion.Euler(a1, 0f, 0f);
            if (chain.Length > 2 && chain[2] != null) chain[2].localRotation = binds[2] * Quaternion.Euler(a2, 0f, 0f);
        }

        private static void ApplySleeveGravityDrape(in ArmRig rig)
        {
            if (rig.sleeveMid == null || rig.sleeveTip == null) return;

            rig.sleeveMid.localRotation = rig.smBind;
            rig.sleeveTip.localRotation = rig.stBind;

            Vector3 curDir = (rig.sleeveTip.position - rig.sleeveMid.position).normalized;
            if (curDir.sqrMagnitude < 0.001f) return;

            Vector3 desiredDir = Vector3.Slerp(curDir, Vector3.down, 0.38f).normalized;
            float ang = Vector3.Angle(curDir, desiredDir);
            if (ang > 24f)
            {
                desiredDir = Vector3.Slerp(curDir, desiredDir, 24f / ang).normalized;
            }
            rig.sleeveMid.rotation = Quaternion.FromToRotation(curDir, desiredDir) * rig.sleeveMid.rotation;
        }

        private void UpdateElementalOrbs(float dt)
        {
            if (_orbRingRoot == null || _left.hand == null) return;

            Vector3 palmCenter = _left.hand.TransformPoint(new Vector3(0f, 0.052f, 0f));
            _orbRingRoot.position = palmCenter + transform.up * orbHoverHeight + transform.right * 0.015f - transform.forward * 0.015f;
            _orbRingRoot.rotation = Quaternion.LookRotation(transform.forward, transform.up) * Quaternion.Euler(20f, 0f, 0f);

            _orbOrbitAngle += orbOrbitSpeedDeg * dt;
            if (_orbOrbitAngle > 360f) _orbOrbitAngle -= 360f;

            IReadOnlyList<ElementType> activeElements = null;
            bool showOrbs = false;

            if (_debugPose != null)
            {
                activeElements = _debugOrbs;
                showOrbs = _debugOrbs.Count > 0;
            }
            else if (spellCaster != null && spellCaster.CurrentMode == CombatMode.Magic && _magicBlend > 0.35f)
            {
                activeElements = spellCaster.ComboBuffer.Slots;
                showOrbs = activeElements != null && activeElements.Count > 0;
            }

            Color avgColor = Color.black;
            int visibleCount = 0;

            for (int i = 0; i < 3; i++)
            {
                bool active = showOrbs && activeElements != null && i < activeElements.Count;
                float targetScale = active ? 1f : 0f;
                _orbScales[i] = Mathf.MoveTowards(_orbScales[i], targetScale, dt * 8.5f);

                float angleRad = (_orbOrbitAngle + i * 120f) * Mathf.Deg2Rad;
                float bob = Mathf.Sin(Time.time * 3.4f + i * 2.1f) * 0.004f;
                _orbs[i].localPosition = new Vector3(
                    Mathf.Cos(angleRad) * orbRingRadius,
                    bob,
                    Mathf.Sin(angleRad) * orbRingRadius);

                float pulse = 1f + Mathf.Sin(Time.time * 4.8f + i * 1.7f) * 0.07f;
                _orbs[i].localScale = Vector3.one * (orbSize * _orbScales[i] * pulse);

                if (active)
                {
                    Color col = GetElementColor(activeElements[i]);
                    _orbMaterials[i].SetColor("_BaseColor", col);
                    _orbMaterials[i].SetColor("_EmissionColor", col * 3.2f);
                    avgColor += col;
                    visibleCount++;
                }
            }

            if (_orbGlowLight != null)
            {
                if (visibleCount > 0)
                {
                    _orbGlowLight.color = avgColor / visibleCount;
                    _orbGlowLight.intensity = Mathf.Lerp(_orbGlowLight.intensity, 0.08f + visibleCount * 0.03f, dt * 10f);
                }
                else
                {
                    _orbGlowLight.intensity = Mathf.Lerp(_orbGlowLight.intensity, 0f, dt * 10f);
                }
            }
        }

        private static Color GetElementColor(ElementType e)
        {
            switch (e)
            {
                case ElementType.Water: return WaterColor;
                case ElementType.Storm: return StormColor;
                case ElementType.Flame: return FlameColor;
                default: return Color.white;
            }
        }

        private static float EvalSmoothBell(float t, float start, float peak, float end)
        {
            if (t <= start || t >= end) return 0f;
            if (t < peak)
            {
                float u = (t - start) / Mathf.Max(0.001f, peak - start);
                return u * u * (3f - 2f * u);
            }
            float d = (end - t) / Mathf.Max(0.001f, end - peak);
            return d * d * (3f - 2f * d);
        }

        /// <summary>
        /// Fast, snappy attack envelope (ease-out attack into smooth damped recovery) so punches & casts feel crisp, not sluggish.
        /// </summary>
        private static float EvalSnappyBell(float t, float start, float peak, float end)
        {
            if (t <= start || t >= end) return 0f;
            if (t < peak)
            {
                float u = (t - start) / Mathf.Max(0.001f, peak - start);
                return 1f - Mathf.Pow(1f - u, 2.4f);
            }
            float d = (end - t) / Mathf.Max(0.001f, end - peak);
            return d * d * (3f - 2f * d);
        }
    }
}
