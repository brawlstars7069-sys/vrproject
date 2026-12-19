using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using MageArena.Magic;
using MageArena.Movement;

namespace MageArena.Visuals
{
    public enum FpsCastAnimType
    {
        None,
        MeleeRight,
        MeleeLeft,
        MeleeHookLeft,
        MeleeUppercutRight,
        Cast1H,
        Cast2H,
        CastCall,
        SelfCast,
        CastHeavyThrow,
        CastTwinStream,
        CastWaveSweep,
        CastVortexSwirl,
        CastHealBlessing,
        CastIncinerateClap,
        TelekinesisThrow,
        TelekinesisRelease,
        TelekinesisSelf,
        TelekinesisBreak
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

        // Elemental orbs above left palm (3 custom Blender sculpted orb prefabs per slot: Water, Storm, Flame)
        private Transform _orbRingRoot;
        private readonly Transform[] _orbs = new Transform[3];
        private readonly GameObject[] _orbWaterVisuals = new GameObject[3];
        private readonly GameObject[] _orbStormVisuals = new GameObject[3];
        private readonly GameObject[] _orbFlameVisuals = new GameObject[3];
        private readonly ElementType[] _orbCurrentType = new ElementType[3];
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
                if (_orbRingRoot != null && r.transform.IsChildOf(_orbRingRoot)) continue;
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
        private float _tkHoldBlend;
        private float _tkFlailBlend;
        private float _stunBlend;
        private float _djBlend;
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
        private int _meleeComboStep;
        private float _meleeComboResetTimer;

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
                if (spellCaster.Telekinesis != null)
                {
                    spellCaster.Telekinesis.OnTelekinesisAnim += HandleTelekinesisAnim;
                }
            }
        }

        private void Start()
        {
            if (spellCaster != null && spellCaster.Telekinesis != null)
            {
                spellCaster.Telekinesis.OnTelekinesisAnim -= HandleTelekinesisAnim;
                spellCaster.Telekinesis.OnTelekinesisAnim += HandleTelekinesisAnim;
            }
        }

        private void OnDestroy()
        {
            if (spellCaster != null)
            {
                spellCaster.OnElementAdded -= HandleElementAdded;
                spellCaster.OnSpellCast -= HandleSpellCast;
                spellCaster.OnMeleeAttack -= HandleMeleeAttack;
                if (spellCaster.Telekinesis != null)
                {
                    spellCaster.Telekinesis.OnTelekinesisAnim -= HandleTelekinesisAnim;
                }
            }
        }

        private void HandleTelekinesisAnim(TelekinesisAnimAction action)
        {
            switch (action)
            {
                case TelekinesisAnimAction.ThrowLaunch:
                    _activeAction = FpsCastAnimType.TelekinesisThrow;
                    _actionDuration = 0.44f;
                    _actionTimer = _actionDuration;
                    _recoilVel += new Vector3(0f, 0.05f, -0.24f);
                    break;
                case TelekinesisAnimAction.ReleasePlayer:
                    _activeAction = FpsCastAnimType.TelekinesisRelease;
                    _actionDuration = 0.36f;
                    _actionTimer = _actionDuration;
                    _recoilVel += new Vector3(0f, 0.02f, -0.08f);
                    break;
                case TelekinesisAnimAction.SelfLevitate:
                    _activeAction = FpsCastAnimType.TelekinesisSelf;
                    _actionDuration = 0.50f;
                    _actionTimer = _actionDuration;
                    _recoilVel += new Vector3(0f, 0.09f, -0.10f);
                    break;
                case TelekinesisAnimAction.CounterBreak:
                    _activeAction = FpsCastAnimType.TelekinesisBreak;
                    _actionDuration = 0.48f;
                    _actionTimer = _actionDuration;
                    _recoilVel += new Vector3(0f, 0.04f, -0.22f);
                    break;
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

            var waterPrefab = Resources.Load<GameObject>("VFX/Orbs/OrbPrefab_Water");
            var stormPrefab = Resources.Load<GameObject>("VFX/Orbs/OrbPrefab_Storm");
            var flamePrefab = Resources.Load<GameObject>("VFX/Orbs/OrbPrefab_Flame");

            for (int i = 0; i < 3; i++)
            {
                var slotGo = new GameObject($"ElementOrb_{i}");
                slotGo.layer = vmLayer;
                slotGo.transform.SetParent(_orbRingRoot, false);
                slotGo.transform.localScale = Vector3.zero;

                _orbWaterVisuals[i] = InstantiateOrbVisual(waterPrefab, slotGo.transform, "WaterOrb", WaterColor, vmLayer, _orbRingRoot);
                _orbStormVisuals[i] = InstantiateOrbVisual(stormPrefab, slotGo.transform, "StormOrb", StormColor, vmLayer, _orbRingRoot);
                _orbFlameVisuals[i] = InstantiateOrbVisual(flamePrefab, slotGo.transform, "FlameOrb", FlameColor, vmLayer, _orbRingRoot);

                _orbWaterVisuals[i].SetActive(false);
                _orbStormVisuals[i].SetActive(false);
                _orbFlameVisuals[i].SetActive(false);

                _orbs[i] = slotGo.transform;
                _orbCurrentType[i] = (ElementType)(-1);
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
            _orbGlowLight.range = 0.65f;
            _orbGlowLight.shadows = LightShadows.None;
            _orbGlowLight.cullingMask = 1 << vmLayer;
        }

        private static GameObject InstantiateOrbVisual(GameObject prefab, Transform parent, string fallbackName, Color fallbackCol, int layer, Transform simSpace)
        {
            GameObject vis;
            if (prefab != null)
            {
                vis = Instantiate(prefab, parent, false);
                vis.name = fallbackName;
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.identity;
                vis.transform.localScale = Vector3.one;
                var dyn = vis.GetComponent<HandOrbDynamicVfx>();
                if (dyn != null) dyn.BindSimulationSpace(simSpace);
            }
            else
            {
                vis = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                vis.name = fallbackName;
                Destroy(vis.GetComponent<Collider>());
                vis.transform.SetParent(parent, false);
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                var mat = new Material(shader);
                mat.SetColor("_BaseColor", fallbackCol);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", fallbackCol * 3.0f);
                vis.GetComponent<Renderer>().sharedMaterial = mat;
            }
            SetLayerRecursively(vis, layer);
            return vis;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
            {
                SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
            }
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
            // Expressive 4-hit boxing combo: Left Snap Jab -> Right Heavy Cross -> Left Wide Hook -> Right Rising Uppercut!
            switch (_meleeComboStep % 4)
            {
                case 0:
                    _activeAction = FpsCastAnimType.MeleeLeft;
                    _actionDuration = 0.34f;
                    _recoilVel += new Vector3(0.015f, -0.025f, -0.14f);
                    break;
                case 1:
                    _activeAction = FpsCastAnimType.MeleeRight;
                    _actionDuration = 0.40f;
                    _recoilVel += new Vector3(-0.022f, -0.035f, -0.20f);
                    break;
                case 2:
                    _activeAction = FpsCastAnimType.MeleeHookLeft;
                    _actionDuration = 0.42f;
                    _recoilVel += new Vector3(0.035f, -0.02f, -0.16f);
                    break;
                default:
                    _activeAction = FpsCastAnimType.MeleeUppercutRight;
                    _actionDuration = 0.44f;
                    _recoilVel += new Vector3(-0.015f, 0.055f, -0.18f);
                    break;
            }
            _meleeComboStep = (_meleeComboStep + 1) % 4;
            _meleeComboResetTimer = 1.15f;
            _actionTimer = _actionDuration;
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
                // Quick precision single-hand snap flick (1, 2, 12)
                case SpellLmbBehavior.WaterBolt:
                case SpellLmbBehavior.StormBolt:
                case SpellLmbBehavior.ShockingWater:
                    _activeAction = FpsCastAnimType.Cast1H;
                    _actionDuration = 0.36f;
                    _recoilVel += new Vector3(0f, 0.045f, -0.16f);
                    break;

                // Weighty arcing lob / hurl for fiery & molten projectiles (3, 33, 133, 233)
                case SpellLmbBehavior.Fireball:
                case SpellLmbBehavior.FirestormOrb:
                case SpellLmbBehavior.LavaGrenade:
                case SpellLmbBehavior.MagmaOrb:
                    _activeAction = FpsCastAnimType.CastHeavyThrow;
                    _actionDuration = 0.46f;
                    _recoilVel += new Vector3(0.015f, 0.06f, -0.20f);
                    break;

                // Pressurized dual-palm forward hydro/boiling streams (11, 113)
                case SpellLmbBehavior.TwinWaterStreams:
                case SpellLmbBehavior.BoilingWater:
                    _activeAction = FpsCastAnimType.CastTwinStream;
                    _actionDuration = 0.48f;
                    _recoilVel += new Vector3(0f, 0.03f, -0.22f);
                    break;

                // Sweeping low-to-high ocean heave for Tsunami (111)
                case SpellLmbBehavior.TsunamiWave:
                    _activeAction = FpsCastAnimType.CastWaveSweep;
                    _actionDuration = 0.56f;
                    _recoilVel += new Vector3(0f, 0.09f, -0.18f);
                    break;

                // Dramatic skyward summon & lightning snap (22, 122, 222)
                case SpellLmbBehavior.ChainLightning:
                case SpellLmbBehavior.TripleLightning:
                case SpellLmbBehavior.SkyWrathAoE:
                    _activeAction = FpsCastAnimType.CastCall;
                    _actionDuration = 0.54f;
                    _recoilVel += new Vector3(0f, 0.08f, -0.10f);
                    break;

                // Circular conjuring spiral for Whirlpool & Fire Tornado (112, 223)
                case SpellLmbBehavior.ElectricWhirlpool:
                case SpellLmbBehavior.FireTornado:
                    _activeAction = FpsCastAnimType.CastVortexSwirl;
                    _actionDuration = 0.58f;
                    _recoilVel += new Vector3(0f, 0.05f, -0.12f);
                    break;

                // Reverent open-palm radiant healing offering (123 LMB)
                case SpellLmbBehavior.TrinityBolt:
                    _activeAction = FpsCastAnimType.CastHealBlessing;
                    _actionDuration = 0.50f;
                    _recoilVel += new Vector3(0f, 0.05f, -0.08f);
                    break;

                // Explosive two-handed clap detonation (333 Incinerate)
                case SpellLmbBehavior.IncinerateBlast:
                    _activeAction = FpsCastAnimType.CastIncinerateClap;
                    _actionDuration = 0.58f;
                    _recoilVel += new Vector3(0f, 0.04f, -0.28f);
                    break;

                // Condensed two-handed plasma push (23 & default)
                default:
                    _activeAction = FpsCastAnimType.Cast2H;
                    _actionDuration = 0.48f;
                    _recoilVel += new Vector3(0f, 0.055f, -0.22f);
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
            _flagCarryBlend = 0f;
            SetCarryingFlag(false, 0);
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
            for (int i = 0; i < 3; i++) _orbScales[i] = 0f;

            switch (_debugPose)
            {
                case "MeleeIdle":
                    break;
                case "MeleePunch":
                    _activeAction = FpsCastAnimType.MeleeRight;
                    _actionDuration = 0.40f;
                    _actionTimer = 0.23f;
                    break;
                case "MeleeJab":
                    _activeAction = FpsCastAnimType.MeleeLeft;
                    _actionDuration = 0.34f;
                    _actionTimer = 0.20f;
                    break;
                case "MeleeHook":
                    _activeAction = FpsCastAnimType.MeleeHookLeft;
                    _actionDuration = 0.42f;
                    _actionTimer = 0.22f;
                    break;
                case "MeleeUppercut":
                    _activeAction = FpsCastAnimType.MeleeUppercutRight;
                    _actionDuration = 0.44f;
                    _actionTimer = 0.24f;
                    break;
                case "FlagCarry":
                    SetCarryingFlag(true, 1);
                    _flagCarryBlend = 1f;
                    break;
                case "MagicIdleOrbs":
                    _magicBlend = 1f;
                    _debugOrbs.Add(ElementType.Water);
                    _debugOrbs.Add(ElementType.Storm);
                    _debugOrbs.Add(ElementType.Flame);
                    for (int i = 0; i < 3; i++) _orbScales[i] = 1f;
                    break;
                case "MagicThumbTwitch":
                    _magicBlend = 1f;
                    _debugOrbs.Add(ElementType.Water);
                    _orbScales[0] = 1f;
                    _thumbTwitchTimer = TwitchDuration * 0.5f;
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
                    _actionDuration = 0.54f;
                    _actionTimer = 0.28f;
                    break;
                case "CastHeavyThrow":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.CastHeavyThrow;
                    _actionDuration = 0.46f;
                    _actionTimer = 0.24f;
                    break;
                case "CastWaveSweep":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.CastWaveSweep;
                    _actionDuration = 0.56f;
                    _actionTimer = 0.28f;
                    break;
                case "CastVortexSwirl":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.CastVortexSwirl;
                    _actionDuration = 0.58f;
                    _actionTimer = 0.30f;
                    break;
                case "CastHealBlessing":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.CastHealBlessing;
                    _actionDuration = 0.50f;
                    _actionTimer = 0.24f;
                    break;
                case "CastIncinerateClap":
                    _magicBlend = 1f;
                    _activeAction = FpsCastAnimType.CastIncinerateClap;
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
            // Keep ViewmodelCamera enabled in URP Camera Stack so 3rd-person view NEVER loses the Dark Fantasy post-processing filter!
            if (viewmodelCamera != null)
            {
                if (!viewmodelCamera.enabled) viewmodelCamera.enabled = true;
                int vmLayer = LayerMask.NameToLayer("Viewmodel");
                int targetMask = (visible && vmLayer >= 0) ? (1 << vmLayer) : 0;
                if (viewmodelCamera.cullingMask != targetMask)
                {
                    viewmodelCamera.cullingMask = targetMask;
                }
                var vmData = viewmodelCamera.GetUniversalAdditionalCameraData();
                if (vmData != null)
                {
                    vmData.renderPostProcessing = true;
                    vmData.volumeLayerMask = ~0;
                }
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
            bool isDj = movement != null && movement.IsDjing;
            bool showOrbs = visible && !_isCarryingFlag && !isDj && (movement == null || movement.Emotes.Pose.Weight < .05f);
            if (_orbRingRoot != null && _orbRingRoot.gameObject.activeSelf != showOrbs)
            {
                _orbRingRoot.gameObject.SetActive(showOrbs);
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

            // 4b. Telekinesis (113) Active Psychic Hold overlay (outstretched gripping right hand + stabilizing left palm!)
            if (_tkHoldBlend > 0.005f)
            {
                ApplyTelekinesisHoldOverlay(ref targetL, ref targetR, ref rootOffset, _tkHoldBlend);
            }

            // 4c. Mid-air flailing hands overlay (full flailing while 113 RMB self-levitating; lighter sway when held by enemy so casting/punching feels clear!)
            if (_tkFlailBlend > 0.005f && _activeAction == FpsCastAnimType.None)
            {
                ApplyTelekinesisFlailOverlay(ref targetL, ref targetR, ref rootOffset, ref rootEuler, _tkFlailBlend);
            }

            // 4d. Stunned dizzy swaying hands overlay
            if (_stunBlend > 0.005f)
            {
                ApplyStunOverlay(ref targetL, ref targetR, ref rootOffset, ref rootEuler, _stunBlend);
            }

            // 4e. Night Club DJ Booth 1P pose (right hand mixing down on decks, left hand raised up pumping to the beat!)
            if (_djBlend > 0.005f)
            {
                float t = Time.time;
                float beat = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 12.6f), 1.4f);
                float scratch = Mathf.Sin(t * 7.2f);
                ArmPose djL = new ArmPose
                {
                    uaForward = 44f,
                    uaPitch = -36f - beat * 12f,
                    uaRoll = -16f,
                    faBend = 34f,
                    faPitch = 36f + beat * 14f,
                    supination = 64f,
                    wristPitch = 14f,
                    wristYaw = -10f,
                    thumbCurl = 0.25f,
                    indexCurl = 0.18f,
                    middleCurl = 0.22f,
                    ringCurl = 0.28f,
                    pinkyCurl = 0.30f,
                    fingerSpread = 0.45f
                };
                ArmPose djR = new ArmPose
                {
                    uaForward = 52f,
                    uaPitch = 28f,
                    uaRoll = 8f,
                    faBend = 38f,
                    faPitch = -20f,
                    supination = -18f,
                    wristPitch = -12f,
                    wristYaw = scratch * 12f,
                    thumbCurl = 0.35f,
                    indexCurl = 0.38f,
                    middleCurl = 0.42f,
                    ringCurl = 0.48f,
                    pinkyCurl = 0.52f,
                    fingerSpread = 0.18f
                };
                targetL = ArmPose.Lerp(targetL, djL, _djBlend);
                targetR = ArmPose.Lerp(targetR, djR, _djBlend);
                rootOffset += new Vector3(0f, -0.025f + beat * 0.016f, 0.02f) * _djBlend;
                rootEuler += new Vector3(beat * 2.2f, 0f, Mathf.Sin(t * 6.3f) * 1.4f) * _djBlend;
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
            if (movement != null && !freezeDebug) ApplyEmote(movement.Emotes.Pose);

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
            // Heroic, clearly framed two-handed diagonal flagpole carry in FPS view:
            // - Left hand sits comfortably lower-left gripping lower shaft.
            // - Right hand sits clearly higher upper-right gripping upper shaft,
            //   angling the waving banner diagonally UP-RIGHT proudly (just like the Halo reference!).
            if (isLeft)
            {
                return new ArmPose
                {
                    uaForward = 66f,
                    uaPitch = 8f,
                    uaRoll = 6f,
                    faBend = 46f,
                    faPitch = 12f,
                    supination = 82f,
                    wristPitch = 4f,
                    wristYaw = 8f,
                    thumbCurl = 0.92f,
                    indexCurl = 0.96f,
                    middleCurl = 0.98f,
                    ringCurl = 0.98f,
                    pinkyCurl = 0.96f,
                    fingerSpread = 0.0f
                };
            }

            return new ArmPose
            {
                uaForward = 62f,
                uaPitch = -22f,
                uaRoll = 6f,
                faBend = 48f,
                faPitch = 36f,
                supination = 84f,
                wristPitch = -4f,
                wristYaw = 6f,
                thumbCurl = 0.92f,
                indexCurl = 0.96f,
                middleCurl = 0.98f,
                ringCurl = 0.98f,
                pinkyCurl = 0.96f,
                fingerSpread = 0.0f
            };
        }

        private void UpdateCarriedFlag1PTransform()
        {
            if (_carriedFlag1P == null || !_carriedFlag1P.activeSelf) return;
            if (_left.hand == null || _right.hand == null) return;

            // Anchor flagpole DEAD-CENTER inside both curled fists (hand.up runs wrist -> palm center -> fingers, -hand.forward is palm side!)
            Vector3 lGrip = _left.hand.TransformPoint(new Vector3(0f, 0.082f, -0.026f));
            Vector3 rGrip = _right.hand.TransformPoint(new Vector3(0f, 0.082f, -0.026f));
            Vector3 poleDir = rGrip - lGrip;
            if (poleDir.sqrMagnitude < 0.005f)
            {
                poleDir = transform.TransformDirection(new Vector3(0.62f, 0.52f, 0.12f));
            }
            poleDir.Normalize();

            // Place banner smoothly along the diagonal shaft extending proudly past the upper-right hand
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

            bool isTkHold = spellCaster != null && spellCaster.IsHoldingTelekinesis;
            _tkHoldBlend = Mathf.MoveTowards(_tkHoldBlend, isTkHold ? 1f : 0f, dt * 10.0f);

            float targetFlail = 0f;
            if (movement != null)
            {
                if (movement.IsTelekinesisSelfLevitating) targetFlail = 1.0f;
                else if (movement.IsTelekinesisHeld) targetFlail = 0.45f;
            }
            _tkFlailBlend = Mathf.MoveTowards(_tkFlailBlend, targetFlail, dt * 8.5f);

            bool isPureStun = movement != null && movement.IsPureStunned;
            _stunBlend = Mathf.MoveTowards(_stunBlend, isPureStun ? 1f : 0f, dt * 9.0f);

            bool isDjing = movement != null && movement.IsDjing;
            _djBlend = Mathf.MoveTowards(_djBlend, isDjing ? 1f : 0f, dt * 8.5f);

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
                _mantleProgress = movement != null ? movement.MantleNormalizedProgress : Mathf.Clamp01(_mantleProgress + dt * 1.4f);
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

            if (_meleeComboResetTimer > 0f)
            {
                _meleeComboResetTimer -= dt;
                if (_meleeComboResetTimer <= 0f) _meleeComboStep = 0;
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
            // Distinct, athletic first-person orthodox brawler / boxer guard:
            // - Left lead fist held higher & forward framing lower-left third, knuckles angled toward target.
            // - Right power fist held slightly tighter & lower-right, cocked ready to unload a cross or uppercut!
            // - Both fists tightly clenched with thumbs locked cleanly over index/middle knuckles.
            if (isLeft)
            {
                return new ArmPose
                {
                    uaForward = 66f,
                    uaPitch = 2f,
                    uaRoll = 8f,
                    faBend = 48f,
                    faPitch = 34f,
                    supination = 76f,
                    wristPitch = 2f,
                    wristYaw = 6f,
                    thumbCurl = 0.95f,
                    indexCurl = 0.96f,
                    middleCurl = 0.98f,
                    ringCurl = 0.98f,
                    pinkyCurl = 0.98f,
                    fingerSpread = 0.0f
                };
            }

            return new ArmPose
            {
                uaForward = 58f,
                uaPitch = -8f,
                uaRoll = 10f,
                faBend = 54f,
                faPitch = 28f,
                supination = 82f,
                wristPitch = 2f,
                wristYaw = 8f,
                thumbCurl = 0.95f,
                indexCurl = 0.96f,
                middleCurl = 0.98f,
                ringCurl = 0.98f,
                pinkyCurl = 0.98f,
                fingerSpread = 0.0f
            };
        }

        private static ArmPose BuildMagicIdlePose(bool isLeft)
        {
            // Natural dark-fantasy battle-mage stance with anatomically comfortable wrists:
            // - Left hand cradles the 3 orbiting elemental orbs softly palm-up in the lower-left third.
            // - Right hand hovers slightly poised with relaxed curved sorcerer fingers ready to weave spells.
            return new ArmPose
            {
                uaForward = isLeft ? 64f : 62f,
                uaPitch = isLeft ? -18f : -14f,
                uaRoll = 6f,
                faBend = isLeft ? 39f : 37f,
                faPitch = isLeft ? 15f : 19f,
                supination = isLeft ? 148f : 132f,
                wristPitch = isLeft ? -14f : -10f,
                wristYaw = isLeft ? 8f : 5f,
                thumbCurl = 0.16f,
                indexCurl = isLeft ? 0.14f : 0.16f,
                middleCurl = isLeft ? 0.20f : 0.22f,
                ringCurl = isLeft ? 0.28f : 0.30f,
                pinkyCurl = isLeft ? 0.36f : 0.36f,
                fingerSpread = 0.30f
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

            // Mantle (Ledge Climb): synced 1:1 with MantleNormalizedProgress — reach & grip ledge lip (0..0.18),
            // pull torso up with effort (0.18..0.72), press over lip & release cleanly (0.72..1.0)!
            if (_mantleBlend > 0.01f)
            {
                float grabPhase = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_mantleProgress / 0.18f));
                float pullPhase = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_mantleProgress - 0.16f) / 0.56f));
                float pressOver = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_mantleProgress - 0.68f) / 0.32f));

                float pitchCurve = Mathf.Lerp(26f, -14f, pullPhase) * grabPhase * (1f - pressOver * 0.55f);

                ArmPose mantlePose = new ArmPose
                {
                    uaForward = Mathf.Lerp(72f, 56f, pullPhase),
                    uaPitch = pitchCurve,
                    uaRoll = -4f,
                    faBend = Mathf.Lerp(24f, 44f, pullPhase) - pressOver * 12f,
                    faPitch = Mathf.Lerp(22f, -4f, pullPhase),
                    supination = 8f, // Natural palms-down grip on ledge surface
                    wristPitch = Mathf.Lerp(18f, 12f, pullPhase),
                    wristYaw = 0f,
                    thumbCurl = Mathf.Lerp(0.75f, 0.30f, pressOver),
                    indexCurl = Mathf.Lerp(0.84f, 0.28f, pressOver),
                    middleCurl = Mathf.Lerp(0.86f, 0.30f, pressOver),
                    ringCurl = Mathf.Lerp(0.86f, 0.34f, pressOver),
                    pinkyCurl = Mathf.Lerp(0.86f, 0.38f, pressOver),
                    fingerSpread = 0.12f
                };

                L = ArmPose.Lerp(L, mantlePose, _mantleBlend);
                R = ArmPose.Lerp(R, mantlePose, _mantleBlend);
                rootOffset.z += Mathf.Lerp(0.06f, -0.03f, pullPhase) * _mantleBlend;
                rootOffset.y += (Mathf.Lerp(0.04f, -0.06f, pullPhase) + pressOver * 0.03f) * _mantleBlend;
                rootEuler.x += (Mathf.Sin(pullPhase * Mathf.PI) * 5.5f) * _mantleBlend;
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

        private void ApplyTelekinesisHoldOverlay(ref ArmPose L, ref ArmPose R, ref Vector3 rootOffset, float weight)
        {
            float pulse = Mathf.Sin(Time.time * 5.2f);
            float micro = Mathf.Cos(Time.time * 14f) * 1.1f;

            // Right hand reaches forward with clawed telekinetic grip levitating the target!
            ArmPose gripR = new ArmPose
            {
                uaForward = 80f + micro,
                uaPitch = 16f + pulse * 3.5f,
                uaRoll = -4f,
                faBend = 20f,
                faPitch = 28f,
                supination = 62f + pulse * 6f,
                wristPitch = 18f,
                wristYaw = -6f,
                thumbCurl = 0.42f,
                indexCurl = 0.46f + pulse * 0.06f,
                middleCurl = 0.50f + pulse * 0.06f,
                ringCurl = 0.56f,
                pinkyCurl = 0.60f,
                fingerSpread = 0.55f
            };

            // Left hand poised lower-forward channeling arcane stabilizer energy
            ArmPose stabL = new ArmPose
            {
                uaForward = 66f - micro * 0.6f,
                uaPitch = 6f - pulse * 2.5f,
                uaRoll = 8f,
                faBend = 38f,
                faPitch = 20f,
                supination = 132f,
                wristPitch = 12f,
                wristYaw = 6f,
                thumbCurl = 0.16f,
                indexCurl = 0.14f,
                middleCurl = 0.18f,
                ringCurl = 0.22f,
                pinkyCurl = 0.26f,
                fingerSpread = 0.48f
            };

            L = ArmPose.Lerp(L, stabL, weight);
            R = ArmPose.Lerp(R, gripR, weight);
            rootOffset.z += (0.035f + pulse * 0.008f) * weight;
            rootOffset.y += (pulse * 0.007f) * weight;
        }

        private void ApplyTelekinesisFlailOverlay(ref ArmPose L, ref ArmPose R, ref Vector3 rootOffset, ref Vector3 rootEuler, float weight)
        {
            float t = Time.time;
            float waveL = Mathf.Sin(t * 9.5f);
            float waveR = Mathf.Sin(t * 9.5f + 2.4f);

            ArmPose flailL = new ArmPose
            {
                uaForward = 62f + waveL * 14f,
                uaPitch = 16f + waveL * 18f,
                uaRoll = -14f + Mathf.Cos(t * 7.5f) * 12f,
                faBend = 34f - waveL * 14f,
                faPitch = 24f + waveL * 14f,
                supination = 72f + waveL * 24f,
                wristPitch = 14f + waveL * 16f,
                wristYaw = -8f,
                thumbCurl = 0.14f,
                indexCurl = 0.12f,
                middleCurl = 0.15f,
                ringCurl = 0.18f,
                pinkyCurl = 0.20f,
                fingerSpread = 0.85f
            };

            ArmPose flailR = new ArmPose
            {
                uaForward = 62f + waveR * 14f,
                uaPitch = 16f + waveR * 18f,
                uaRoll = -14f + Mathf.Sin(t * 7.5f) * 12f,
                faBend = 34f - waveR * 14f,
                faPitch = 24f + waveR * 14f,
                supination = 72f + waveR * 24f,
                wristPitch = 14f + waveR * 16f,
                wristYaw = -8f,
                thumbCurl = 0.14f,
                indexCurl = 0.12f,
                middleCurl = 0.15f,
                ringCurl = 0.18f,
                pinkyCurl = 0.20f,
                fingerSpread = 0.85f
            };

            L = ArmPose.Lerp(L, flailL, weight);
            R = ArmPose.Lerp(R, flailR, weight);
            rootOffset += new Vector3(Mathf.Sin(t * 5.2f) * 0.026f, Mathf.Cos(t * 6.8f) * 0.024f, 0f) * weight;
            rootEuler += new Vector3(Mathf.Sin(t * 4.8f) * 4.5f, 0f, Mathf.Cos(t * 5.6f) * 6.0f) * weight;
        }

        private void ApplyStunOverlay(ref ArmPose L, ref ArmPose R, ref Vector3 rootOffset, ref Vector3 rootEuler, float weight)
        {
            float t = Time.time;
            float sway = Mathf.Sin(t * 6.5f);
            float nod = Mathf.Cos(t * 4.8f);

            ArmPose dizzy = new ArmPose
            {
                uaForward = 54f + sway * 6f,
                uaPitch = -10f + nod * 8f,
                uaRoll = 12f,
                faBend = 54f,
                faPitch = 18f + nod * 8f,
                supination = 104f + sway * 14f,
                wristPitch = -6f + sway * 10f,
                wristYaw = 0f,
                thumbCurl = 0.35f,
                indexCurl = 0.32f,
                middleCurl = 0.38f,
                ringCurl = 0.44f,
                pinkyCurl = 0.48f,
                fingerSpread = 0.35f
            };

            L = ArmPose.Lerp(L, dizzy, weight);
            R = ArmPose.Lerp(R, dizzy, weight);
            rootOffset += new Vector3(sway * 0.022f, -0.045f + nod * 0.015f, -0.02f) * weight;
            rootEuler += new Vector3(5.5f + nod * 3.5f, sway * 4.5f, sway * 7.5f) * weight;
        }

        private void ApplyActionOverlay(
            ref ArmPose L, ref ArmPose R,
            ref Vector3 rootOffset, ref Vector3 rootEuler,
            FpsCastAnimType action, float t)
        {
            switch (action)
            {
                case FpsCastAnimType.MeleeLeft:
                {
                    // HIT 1: Snappy Left Lead Jab — rapid extension straight FORWARD & UP into center crosshair with pronation!
                    float windup = EvalSmoothBell(t, 0.0f, 0.11f, 0.22f);
                    float strike = EvalSnappyBell(t, 0.10f, 0.30f, 1.0f);

                    ArmPose jabPose = new ArmPose
                    {
                        uaForward = 82f,
                        uaPitch = 24f,
                        uaRoll = -4f,
                        faBend = 14f,
                        faPitch = 36f,
                        supination = 20f, // Crisp pronated boxer jab (knuckles horizontal on impact!)
                        wristPitch = 4f,
                        wristYaw = 8f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    ArmPose guardR = new ArmPose
                    {
                        uaForward = 54f,
                        uaPitch = -10f,
                        uaRoll = 12f,
                        faBend = 60f,
                        faPitch = 26f,
                        supination = 90f,
                        wristPitch = 2f,
                        wristYaw = 10f,
                        thumbCurl = 0.96f,
                        indexCurl = 0.98f,
                        middleCurl = 0.98f,
                        ringCurl = 0.98f,
                        pinkyCurl = 0.98f,
                        fingerSpread = 0f
                    };

                    L.uaForward -= windup * 9f;
                    L = ArmPose.Lerp(L, jabPose, strike);
                    R = ArmPose.Lerp(R, guardR, strike * 0.85f);
                    rootOffset.z += strike * 0.095f - windup * 0.02f;
                    rootOffset.y += strike * 0.024f;
                    rootOffset.x -= strike * 0.012f;
                    rootEuler.y += strike * 5.2f;
                    rootEuler.z -= strike * 2.0f;
                    break;
                }

                case FpsCastAnimType.MeleeRight:
                {
                    // HIT 2: Heavy Right Cross — cock back low-right -> explosive full-power drive straight into crosshair!
                    float windup = EvalSmoothBell(t, 0.0f, 0.16f, 0.30f);
                    float strike = EvalSnappyBell(t, 0.15f, 0.36f, 1.0f);

                    ArmPose cockR = new ArmPose
                    {
                        uaForward = 40f,
                        uaPitch = -18f,
                        uaRoll = 16f,
                        faBend = 66f,
                        faPitch = 16f,
                        supination = 96f,
                        wristPitch = 0f,
                        wristYaw = 8f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    ArmPose crossPose = new ArmPose
                    {
                        uaForward = 86f,
                        uaPitch = 26f,
                        uaRoll = -6f,
                        faBend = 12f,
                        faPitch = 38f,
                        supination = 16f, // Full pronated knockout right cross!
                        wristPitch = 4f,
                        wristYaw = 10f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    ArmPose guardL = new ArmPose
                    {
                        uaForward = 52f,
                        uaPitch = -12f,
                        uaRoll = 10f,
                        faBend = 58f,
                        faPitch = 24f,
                        supination = 84f,
                        wristPitch = 2f,
                        wristYaw = 8f,
                        thumbCurl = 0.96f,
                        indexCurl = 0.98f,
                        middleCurl = 0.98f,
                        ringCurl = 0.98f,
                        pinkyCurl = 0.98f,
                        fingerSpread = 0f
                    };

                    R = ArmPose.Lerp(R, cockR, windup);
                    R = ArmPose.Lerp(R, crossPose, strike);
                    L = ArmPose.Lerp(L, guardL, strike * 0.9f);
                    rootOffset.z += strike * 0.115f - windup * 0.032f;
                    rootOffset.y += strike * 0.026f;
                    rootOffset.x += strike * 0.018f;
                    rootEuler.y += windup * 3.5f - strike * 7.5f;
                    rootEuler.z += strike * 2.8f;
                    break;
                }

                case FpsCastAnimType.MeleeHookLeft:
                {
                    // HIT 3: Sweeping Left Hook — coil out left -> crisp horizontal arc crashing right across eye-line!
                    float windup = EvalSmoothBell(t, 0.0f, 0.18f, 0.34f);
                    float swing = EvalSnappyBell(t, 0.16f, 0.42f, 1.0f);

                    ArmPose coilL = new ArmPose
                    {
                        uaForward = 36f,
                        uaPitch = 4f,
                        uaRoll = -16f,
                        faBend = 58f,
                        faPitch = 26f,
                        supination = 76f,
                        wristPitch = 2f,
                        wristYaw = 6f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    ArmPose hookL = new ArmPose
                    {
                        uaForward = 82f,
                        uaPitch = 16f,
                        uaRoll = 18f,
                        faBend = 66f, // Bent elbow horizontal hook arc at eye-line!
                        faPitch = 34f,
                        supination = 82f,
                        wristPitch = 4f,
                        wristYaw = 10f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    L = ArmPose.Lerp(L, coilL, windup);
                    L = ArmPose.Lerp(L, hookL, swing);
                    R.uaPitch -= swing * 10f;
                    R.uaForward -= swing * 6f;
                    rootOffset.z += swing * 0.065f;
                    rootOffset.y += swing * 0.018f;
                    rootOffset.x += swing * 0.022f - windup * 0.022f;
                    rootEuler.y += swing * 8.2f - windup * 4.0f;
                    rootEuler.z -= swing * 3.2f;
                    break;
                }

                case FpsCastAnimType.MeleeUppercutRight:
                {
                    // HIT 4: Rising Right Uppercut — dip low with upturned fist -> explosive upward scoop through crosshair!
                    float dip = EvalSmoothBell(t, 0.0f, 0.18f, 0.34f);
                    float rise = EvalSnappyBell(t, 0.16f, 0.42f, 1.0f);

                    ArmPose dipR = new ArmPose
                    {
                        uaForward = 54f,
                        uaPitch = -26f,
                        uaRoll = 10f,
                        faBend = 60f,
                        faPitch = 6f,
                        supination = 142f, // Palm up for classic uppercut!
                        wristPitch = -4f,
                        wristYaw = 6f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    ArmPose upperR = new ArmPose
                    {
                        uaForward = 78f,
                        uaPitch = 32f,
                        uaRoll = 12f,
                        faBend = 54f,
                        faPitch = 44f,
                        supination = 152f,
                        wristPitch = 2f,
                        wristYaw = 10f,
                        thumbCurl = 1.0f,
                        indexCurl = 1.0f,
                        middleCurl = 1.0f,
                        ringCurl = 1.0f,
                        pinkyCurl = 1.0f,
                        fingerSpread = 0f
                    };

                    R = ArmPose.Lerp(R, dipR, dip);
                    R = ArmPose.Lerp(R, upperR, rise);
                    L.uaPitch -= rise * 10f;
                    L.uaForward -= rise * 6f;
                    rootOffset.y += rise * 0.055f - dip * 0.038f;
                    rootOffset.z += rise * 0.072f;
                    rootEuler.x += dip * 3.0f - rise * 4.5f;
                    rootEuler.y -= rise * 5.2f;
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
                        uaRoll = 12f,
                        faBend = 54f,
                        faPitch = 30f,
                        supination = 140f,
                        wristPitch = -8f,
                        wristYaw = 10f,
                        thumbCurl = Mathf.Lerp(0.12f, 1.00f, clench),
                        indexCurl = Mathf.Lerp(0.10f, 1.00f, clench),
                        middleCurl = Mathf.Lerp(0.12f, 1.00f, clench),
                        ringCurl = Mathf.Lerp(0.16f, 1.00f, clench),
                        pinkyCurl = Mathf.Lerp(0.20f, 1.00f, clench),
                        fingerSpread = Mathf.Lerp(0.38f, 0.0f, clench)
                    };

                    ArmPose selfL = selfR;
                    selfL.faBend = 48f;

                    R = ArmPose.Lerp(R, selfR, pull);
                    L = ArmPose.Lerp(L, selfL, pull * 0.76f);
                    rootOffset.z -= pull * 0.038f;
                    break;
                }

                case FpsCastAnimType.CastHeavyThrow:
                {
                    // Weighty arcing lob/hurl (Fireball 3, Firestorm 33, Lava Grenade 133, Magma 233):
                    // Cock right hand back & low -> whip upward & forward through center with open-palm arc release!
                    float windup = EvalSmoothBell(t, 0.0f, 0.18f, 0.34f);
                    float hurl = EvalSnappyBell(t, 0.16f, 0.42f, 1.0f);
                    float follow = EvalSmoothBell(t, 0.34f, 0.56f, 0.96f);

                    ArmPose cockR = new ArmPose
                    {
                        uaForward = 42f,
                        uaPitch = -24f,
                        uaRoll = -16f,
                        faBend = 58f,
                        faPitch = 12f,
                        supination = 112f,
                        wristPitch = -18f,
                        wristYaw = -12f,
                        thumbCurl = 0.36f,
                        indexCurl = 0.42f,
                        middleCurl = 0.46f,
                        ringCurl = 0.50f,
                        pinkyCurl = 0.54f,
                        fingerSpread = 0.25f
                    };

                    ArmPose releaseR = new ArmPose
                    {
                        uaForward = 80f,
                        uaPitch = 28f - follow * 14f,
                        uaRoll = 12f,
                        faBend = 20f,
                        faPitch = 30f - follow * 12f,
                        supination = 56f,
                        wristPitch = 26f + follow * 18f,
                        wristYaw = 10f,
                        thumbCurl = 0.04f,
                        indexCurl = 0.02f,
                        middleCurl = 0.04f,
                        ringCurl = 0.08f,
                        pinkyCurl = 0.12f,
                        fingerSpread = 0.88f
                    };

                    R = ArmPose.Lerp(R, cockR, windup);
                    R = ArmPose.Lerp(R, releaseR, hurl);
                    L.uaForward -= hurl * 8f;
                    L.uaPitch -= hurl * 6f;
                    rootOffset.z += hurl * 0.072f - windup * 0.03f;
                    rootOffset.y += hurl * 0.018f - windup * 0.022f;
                    rootEuler.y += windup * 4.5f - hurl * 5.2f;
                    rootEuler.z += hurl * 2.4f;
                    break;
                }

                case FpsCastAnimType.CastTwinStream:
                {
                    // Pressurized dual-palm forward hydro/boiling jet (11, 113):
                    // Both hands brace tightly forward, wrists extended cleanly, rhythmic twin pressure recoil!
                    float brace = EvalSnappyBell(t, 0.0f, 0.28f, 1.0f);
                    float pulseL = Mathf.Sin(t * Mathf.PI * 3.0f) * brace;
                    float pulseR = -pulseL;

                    ArmPose jetBase = new ArmPose
                    {
                        uaForward = 75f,
                        uaPitch = 14f,
                        uaRoll = 4f,
                        faBend = 30f,
                        faPitch = 26f,
                        supination = 86f,
                        wristPitch = 34f,
                        wristYaw = -4f,
                        thumbCurl = 0.08f,
                        indexCurl = 0.06f,
                        middleCurl = 0.08f,
                        ringCurl = 0.12f,
                        pinkyCurl = 0.16f,
                        fingerSpread = 0.68f
                    };

                    ArmPose jetL = jetBase;
                    jetL.uaForward += pulseL * 5f;
                    jetL.uaPitch += pulseL * 3f;
                    ArmPose jetR = jetBase;
                    jetR.uaForward += pulseR * 5f;
                    jetR.uaPitch += pulseR * 3f;

                    L = ArmPose.Lerp(L, jetL, brace);
                    R = ArmPose.Lerp(R, jetR, brace);
                    rootOffset.z += brace * 0.048f;
                    rootEuler.x -= brace * 2.2f;
                    break;
                }

                case FpsCastAnimType.CastWaveSweep:
                {
                    // Wide low-to-high ocean heave (111 Tsunami Wave):
                    // Dip both palms low and wide -> sweep powerfully upward and forward!
                    float dip = EvalSmoothBell(t, 0.0f, 0.22f, 0.42f);
                    float heave = EvalSnappyBell(t, 0.20f, 0.50f, 1.0f);

                    ArmPose dipPose = new ArmPose
                    {
                        uaForward = 52f,
                        uaPitch = -30f,
                        uaRoll = -8f,
                        faBend = 36f,
                        faPitch = 6f,
                        supination = 142f,
                        wristPitch = -16f,
                        wristYaw = -10f,
                        thumbCurl = 0.18f,
                        indexCurl = 0.20f,
                        middleCurl = 0.24f,
                        ringCurl = 0.28f,
                        pinkyCurl = 0.32f,
                        fingerSpread = 0.52f
                    };

                    ArmPose heavePose = new ArmPose
                    {
                        uaForward = 78f,
                        uaPitch = 32f,
                        uaRoll = 6f,
                        faBend = 22f,
                        faPitch = 34f,
                        supination = 104f,
                        wristPitch = 28f,
                        wristYaw = 6f,
                        thumbCurl = 0.04f,
                        indexCurl = 0.02f,
                        middleCurl = 0.04f,
                        ringCurl = 0.08f,
                        pinkyCurl = 0.12f,
                        fingerSpread = 0.90f
                    };

                    L = ArmPose.Lerp(L, dipPose, dip);
                    R = ArmPose.Lerp(R, dipPose, dip);
                    L = ArmPose.Lerp(L, heavePose, heave);
                    R = ArmPose.Lerp(R, heavePose, heave);
                    rootOffset.y += heave * 0.042f - dip * 0.045f;
                    rootOffset.z += heave * 0.065f;
                    rootEuler.x += dip * 4.5f - heave * 4.0f;
                    break;
                }

                case FpsCastAnimType.CastVortexSwirl:
                {
                    // Circular conjuring spiral (112 Electric Whirlpool, 223 Fire Tornado):
                    // Both hands trace opposing harmonic circles then lift upward releasing the vortex!
                    float active = EvalSmoothBell(t, 0.0f, 0.36f, 1.0f);
                    float lift = EvalSmoothBell(t, 0.45f, 0.70f, 1.0f);
                    float ang = t * Mathf.PI * 2.4f;
                    float sinA = Mathf.Sin(ang);
                    float cosA = Mathf.Cos(ang);

                    ArmPose swirlL = new ArmPose
                    {
                        uaForward = 68f + cosA * 10f,
                        uaPitch = 8f + sinA * 16f + lift * 18f,
                        uaRoll = 8f + cosA * 10f,
                        faBend = 34f - lift * 10f,
                        faPitch = 24f + sinA * 10f,
                        supination = 132f + cosA * 22f,
                        wristPitch = -6f + lift * 20f,
                        wristYaw = sinA * 12f,
                        thumbCurl = 0.16f,
                        indexCurl = 0.14f,
                        middleCurl = 0.18f,
                        ringCurl = 0.24f,
                        pinkyCurl = 0.30f,
                        fingerSpread = 0.65f
                    };

                    ArmPose swirlR = swirlL;
                    swirlR.uaForward = 68f - cosA * 10f;
                    swirlR.uaPitch = 8f - sinA * 16f + lift * 18f;
                    swirlR.supination = 132f - cosA * 22f;

                    L = ArmPose.Lerp(L, swirlL, active);
                    R = ArmPose.Lerp(R, swirlR, active);
                    rootOffset.y += lift * 0.032f;
                    rootEuler.z += sinA * 2.5f * active;
                    break;
                }

                case FpsCastAnimType.CastHealBlessing:
                {
                    // Graceful radiant healing offering (123 LMB Heal Bolt):
                    // Draw palms gently together facing skyward -> bloom smoothly forward & open!
                    float cradle = EvalSmoothBell(t, 0.0f, 0.24f, 0.48f);
                    float bloom = EvalSnappyBell(t, 0.26f, 0.56f, 1.0f);

                    ArmPose cradlePose = new ArmPose
                    {
                        uaForward = 64f,
                        uaPitch = -4f,
                        uaRoll = 14f,
                        faBend = 50f,
                        faPitch = 22f,
                        supination = 152f,
                        wristPitch = -12f,
                        wristYaw = 12f,
                        thumbCurl = 0.12f,
                        indexCurl = 0.12f,
                        middleCurl = 0.16f,
                        ringCurl = 0.20f,
                        pinkyCurl = 0.24f,
                        fingerSpread = 0.28f
                    };

                    ArmPose bloomPose = new ArmPose
                    {
                        uaForward = 72f,
                        uaPitch = 18f,
                        uaRoll = -4f,
                        faBend = 26f,
                        faPitch = 28f,
                        supination = 136f,
                        wristPitch = 14f,
                        wristYaw = -10f,
                        thumbCurl = 0.04f,
                        indexCurl = 0.04f,
                        middleCurl = 0.06f,
                        ringCurl = 0.08f,
                        pinkyCurl = 0.10f,
                        fingerSpread = 0.72f
                    };

                    L = ArmPose.Lerp(L, cradlePose, cradle);
                    R = ArmPose.Lerp(R, cradlePose, cradle);
                    L = ArmPose.Lerp(L, bloomPose, bloom);
                    R = ArmPose.Lerp(R, bloomPose, bloom);
                    rootOffset.y += bloom * 0.028f;
                    rootOffset.z += bloom * 0.042f - cradle * 0.018f;
                    break;
                }

                case FpsCastAnimType.CastIncinerateClap:
                {
                    // Explosive two-handed shockwave CLAP (333 Incinerate):
                    // Sweep arms wide apart (0..0.24) -> slam palms together right at center (0.24..0.42) -> blow back in explosive recoil!
                    float spread = EvalSmoothBell(t, 0.0f, 0.20f, 0.34f);
                    float clap = EvalSnappyBell(t, 0.22f, 0.38f, 0.72f);
                    float blastOut = EvalSmoothBell(t, 0.38f, 0.56f, 1.0f);

                    ArmPose widePose = new ArmPose
                    {
                        uaForward = 40f,
                        uaPitch = 8f,
                        uaRoll = -16f,
                        faBend = 26f,
                        faPitch = 18f,
                        supination = 72f,
                        wristPitch = 16f,
                        wristYaw = -16f,
                        thumbCurl = 0.06f,
                        indexCurl = 0.04f,
                        middleCurl = 0.06f,
                        ringCurl = 0.10f,
                        pinkyCurl = 0.14f,
                        fingerSpread = 0.85f
                    };

                    ArmPose clapPose = new ArmPose
                    {
                        uaForward = 78f,
                        uaPitch = 14f,
                        uaRoll = 18f,
                        faBend = 48f,
                        faPitch = 28f,
                        supination = 82f,
                        wristPitch = 8f,
                        wristYaw = 14f,
                        thumbCurl = 0.12f,
                        indexCurl = 0.08f,
                        middleCurl = 0.10f,
                        ringCurl = 0.12f,
                        pinkyCurl = 0.16f,
                        fingerSpread = 0.20f
                    };

                    ArmPose recoilPose = new ArmPose
                    {
                        uaForward = 72f,
                        uaPitch = 22f,
                        uaRoll = -10f,
                        faBend = 22f,
                        faPitch = 30f,
                        supination = 64f,
                        wristPitch = 36f,
                        wristYaw = -12f,
                        thumbCurl = 0.04f,
                        indexCurl = 0.02f,
                        middleCurl = 0.04f,
                        ringCurl = 0.08f,
                        pinkyCurl = 0.12f,
                        fingerSpread = 0.92f
                    };

                    L = ArmPose.Lerp(L, widePose, spread);
                    R = ArmPose.Lerp(R, widePose, spread);
                    L = ArmPose.Lerp(L, clapPose, clap);
                    R = ArmPose.Lerp(R, clapPose, clap);
                    L = ArmPose.Lerp(L, recoilPose, blastOut * 0.85f);
                    R = ArmPose.Lerp(R, recoilPose, blastOut * 0.85f);
                    rootOffset.z += clap * 0.065f - spread * 0.025f - blastOut * 0.04f;
                    break;
                }

                case FpsCastAnimType.TelekinesisThrow:
                {
                    // Explosive double-palm telekinetic launch push!
                    float pullback = EvalSmoothBell(t, 0.0f, 0.14f, 0.28f);
                    float thrust = EvalSnappyBell(t, 0.14f, 0.36f, 1.0f);

                    ArmPose pushPose = new ArmPose
                    {
                        uaForward = 88f,
                        uaPitch = 20f,
                        uaRoll = -4f,
                        faBend = 10f,
                        faPitch = 32f,
                        supination = 46f,
                        wristPitch = 42f,
                        wristYaw = -4f,
                        thumbCurl = 0.04f,
                        indexCurl = 0.02f,
                        middleCurl = 0.04f,
                        ringCurl = 0.06f,
                        pinkyCurl = 0.08f,
                        fingerSpread = 0.85f
                    };

                    L.uaForward -= pullback * 12f;
                    R.uaForward -= pullback * 12f;
                    L = ArmPose.Lerp(L, pushPose, thrust);
                    R = ArmPose.Lerp(R, pushPose, thrust);
                    rootOffset.z += thrust * 0.11f - pullback * 0.03f;
                    rootOffset.y += thrust * 0.02f;
                    break;
                }

                case FpsCastAnimType.TelekinesisRelease:
                {
                    // Graceful open-palm release for a living player
                    float open = EvalSmoothBell(t, 0.0f, 0.35f, 1.0f);
                    ArmPose relPose = new ArmPose
                    {
                        uaForward = 72f,
                        uaPitch = 10f,
                        uaRoll = -10f,
                        faBend = 26f,
                        faPitch = 20f,
                        supination = 122f,
                        wristPitch = 14f,
                        wristYaw = -12f,
                        thumbCurl = 0.04f,
                        indexCurl = 0.04f,
                        middleCurl = 0.06f,
                        ringCurl = 0.08f,
                        pinkyCurl = 0.10f,
                        fingerSpread = 0.78f
                    };
                    R = ArmPose.Lerp(R, relPose, open);
                    rootOffset.z += open * 0.03f;
                    break;
                }

                case FpsCastAnimType.TelekinesisSelf:
                {
                    // Twin palms sweeping inward then lifting dramatically upward to initiate self-levitation!
                    float sweepUp = EvalSmoothBell(t, 0.0f, 0.42f, 1.0f);
                    ArmPose liftPose = new ArmPose
                    {
                        uaForward = 68f,
                        uaPitch = 28f,
                        uaRoll = -12f,
                        faBend = 28f,
                        faPitch = 34f,
                        supination = 148f,
                        wristPitch = -8f,
                        wristYaw = -8f,
                        thumbCurl = 0.06f,
                        indexCurl = 0.04f,
                        middleCurl = 0.06f,
                        ringCurl = 0.08f,
                        pinkyCurl = 0.10f,
                        fingerSpread = 0.80f
                    };
                    L = ArmPose.Lerp(L, liftPose, sweepUp);
                    R = ArmPose.Lerp(R, liftPose, sweepUp);
                    rootOffset.y += sweepUp * 0.055f;
                    break;
                }

                case FpsCastAnimType.TelekinesisBreak:
                {
                    // Sharp outward psychic shockwave snap shattering an enemy's Telekinesis hold!
                    float snap = EvalSnappyBell(t, 0.0f, 0.28f, 1.0f);
                    ArmPose breakPose = new ArmPose
                    {
                        uaForward = 42f,
                        uaPitch = 14f,
                        uaRoll = -24f,
                        faBend = 18f,
                        faPitch = 24f,
                        supination = 52f,
                        wristPitch = 30f,
                        wristYaw = -22f,
                        thumbCurl = 0.02f,
                        indexCurl = 0.02f,
                        middleCurl = 0.02f,
                        ringCurl = 0.04f,
                        pinkyCurl = 0.06f,
                        fingerSpread = 0.96f
                    };
                    L = ArmPose.Lerp(L, breakPose, snap);
                    R = ArmPose.Lerp(R, breakPose, snap);
                    rootOffset.z += snap * 0.065f;
                    rootEuler.x -= snap * 4.5f;
                    break;
                }
            }
        }

        private void ApplyElementFingerTwitches(ref ArmPose leftPose)
        {
            if (_thumbTwitchTimer > 0f)
            {
                float p = Mathf.Sin((1f - _thumbTwitchTimer / TwitchDuration) * Mathf.PI);
                leftPose.thumbCurl = Mathf.Clamp01(leftPose.thumbCurl + p * 0.52f);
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

        private void ApplyEmote(EmotePose pose)
        {
            if (pose.Weight <= 0f) return;
            Transform frame = viewmodelCamera != null ? viewmodelCamera.transform : transform.parent;
            if (frame == null) return;
            PoseHand(_left, _smoothL, true);
            PoseHand(_right, _smoothR, false);

            void PoseHand(ArmRig arm, ArmPose idle, bool left)
            {
                float w = pose.Weight;
                float shaka = left ? 0f : pose.Shaka / w;
                float middle = left ? 0f : (pose.Gesture - pose.Shaka) / w;
                var grip = BuildMeleeIdlePose(left);
                grip.middleCurl = .99f * (1f - middle);
                grip.pinkyCurl = .99f * (1f - shaka);
                grip.thumbCurl = 1f - shaka;
                grip.indexCurl = grip.ringCurl = .99f;
                grip.supination = Mathf.Lerp(left ? 45f : 148f, 82f, pose.Ski / w);
                ApplyArmRig(arm, ArmPose.Lerp(idle, grip, w), left);
                pose.Arm(frame, arm.upperArm, arm.forearm, arm.hand, left, true);
                if (left || pose.Shaka <= 0f || arm.hand == null) return;
                // Open the thumb out of the palm plane and spread the little finger.
                Spread(arm.thumb, arm.hand.right + .38f * arm.hand.up - .10f * arm.hand.forward);
                Spread(arm.pinky, arm.hand.up - .52f * arm.hand.right);
            }

            void Spread(Transform[] digit, Vector3 direction)
            {
                if (digit[0] == null || digit[1] == null) return;
                var rot = digit[0].rotation;
                EmotePose.Aim(digit[0], digit[1], direction);
                digit[0].rotation = Quaternion.Slerp(rot, digit[0].rotation, pose.Shaka);
            }
        }

        private static void ApplyThumbChain(Transform[] chain, Quaternion[] binds, float curl01, float sideSign)
        {
            if (chain == null || binds == null) return;
            float c = Mathf.Clamp01(curl01);
            // Anatomical human thumb opposition & gentle inward flexion across all 3 phalanges
            // (~72 deg total curl instead of over-bent 120 deg, so fists and Water '1' twitch look natural).
            if (chain.Length > 0 && chain[0] != null) chain[0].localRotation = binds[0] * Quaternion.Euler(10f * c, -12f * c * sideSign, -22f * c * sideSign);
            if (chain.Length > 1 && chain[1] != null) chain[1].localRotation = binds[1] * Quaternion.Euler(3f * c, 0f, -24f * c * sideSign);
            if (chain.Length > 2 && chain[2] != null) chain[2].localRotation = binds[2] * Quaternion.Euler(0f, 0f, -26f * c * sideSign);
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

                float pulse = 1f + Mathf.Sin(Time.time * 4.8f + i * 1.7f) * 0.06f;
                _orbs[i].localScale = Vector3.one * (orbSize * 1.25f * _orbScales[i] * pulse);
                _orbs[i].localRotation = Quaternion.identity;

                if (active)
                {
                    ElementType el = activeElements[i];
                    if (_orbCurrentType[i] != el)
                    {
                        _orbCurrentType[i] = el;
                        if (_orbWaterVisuals[i] != null) _orbWaterVisuals[i].SetActive(el == ElementType.Water);
                        if (_orbStormVisuals[i] != null) _orbStormVisuals[i].SetActive(el == ElementType.Storm);
                        if (_orbFlameVisuals[i] != null) _orbFlameVisuals[i].SetActive(el == ElementType.Flame);
                    }
                    Color col = GetElementColor(el);
                    avgColor += col;
                    visibleCount++;
                }
                else if (_orbScales[i] <= 0.01f && _orbCurrentType[i] != (ElementType)(-1))
                {
                    _orbCurrentType[i] = (ElementType)(-1);
                    if (_orbWaterVisuals[i] != null) _orbWaterVisuals[i].SetActive(false);
                    if (_orbStormVisuals[i] != null) _orbStormVisuals[i].SetActive(false);
                    if (_orbFlameVisuals[i] != null) _orbFlameVisuals[i].SetActive(false);
                }
            }

            if (_orbGlowLight != null)
            {
                if (visibleCount > 0)
                {
                    _orbGlowLight.color = avgColor / visibleCount;
                    _orbGlowLight.intensity = Mathf.Lerp(_orbGlowLight.intensity, 0.14f + visibleCount * 0.05f, dt * 10f);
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
