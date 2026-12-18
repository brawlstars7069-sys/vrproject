using System.Collections.Generic;
using UnityEngine;

namespace MageArena.Visuals
{
    /// <summary>
    /// Directs the showcase Mage in AlchemyMenuScene on a continuous living loop:
    ///   0) Chair (10s)     — relaxed dark-fantasy seated pose on the wooden chair with lively glances & subtle motion
    ///   1) Bookshelf (8s)  — standing before the left bookcase with right hand thoughtfully on chin & left arm supporting elbow
    ///   2) Breach (8s)     — squatting/crouching near the blasted wall breach gazing out at the moonlit mountains
    /// Teleports cleanly between spots with multi-layer arcane VFX at both departure and arrival points!
    /// </summary>
    public class AlchemyMenuMageDirector : MonoBehaviour
    {
        public enum MenuPoseState
        {
            SittingOnChair = 0,
            InspectingBookshelf = 1,
            CrouchingAtBreach = 2
        }

        [Header("Waypoints")]
        [SerializeField] private Vector3 chairPos = new Vector3(2.659f, 0f, 7.478f);
        [SerializeField] private float chairYaw = 146.1f;
        [SerializeField] private float chairSeatHeight = 0.49f;

        [SerializeField] private Vector3 bookshelfPos = new Vector3(-3.28f, 0f, 6.72f);
        [SerializeField] private float bookshelfYaw = -105f;

        [SerializeField] private Vector3 breachPos = new Vector3(1.05f, 0f, 13.75f);
        [SerializeField] private float breachYaw = -14f;

        [Header("Durations (seconds)")]
        [SerializeField] private float chairDuration = 10.0f;
        [SerializeField] private float bookshelfDuration = 8.0f;
        [SerializeField] private float breachDuration = 8.0f;

        [Header("Teleport FX")]
        [SerializeField] private GameObject teleportVfxPrefab;

        private Animator _animator;
        private Transform _hips, _spine, _chest, _neck, _head;
        private Transform _lUpperLeg, _lLowerLeg, _lFoot;
        private Transform _rUpperLeg, _rLowerLeg, _rFoot;
        private Transform _lShoulder, _lUpperArm, _lLowerArm, _lHand;
        private Transform _rShoulder, _rUpperArm, _rLowerArm, _rHand;
        private struct ClothBonePair
        {
            public Transform root;
            public Transform tip;
            public Quaternion rootBind;
            public Quaternion tipBind;
            public Vector3 restOffsetLocal; // radial offset from hips in character space
            public bool isSleeve;
            public bool isRight;
        }

        private readonly List<ClothBonePair> _clothChains = new List<ClothBonePair>();
        private readonly List<Transform> _rightFingers = new List<Transform>();
        private readonly List<Transform> _leftFingers = new List<Transform>();
        private readonly List<Quaternion> _rightFingerBind = new List<Quaternion>();
        private readonly List<Quaternion> _leftFingerBind = new List<Quaternion>();
        private Renderer[] _renderers;

        private bool _rigCached;
        private Vector3 _hipsBindLocalPos;
        private Quaternion _hipsBindLocalRot;
        private Quaternion _spineBindLocalRot;
        private Quaternion _chestBindLocalRot;
        private Quaternion _neckBindLocalRot;
        private Quaternion _headBindLocalRot;
        private Quaternion _lULegBind, _lLLegBind, _lFootBind;
        private Quaternion _rULegBind, _rLLegBind, _rFootBind;
        private Quaternion _lUArmBind, _lLArmBind, _lHandBind;
        private Quaternion _rUArmBind, _rLArmBind, _rHandBind;
        private float _standingHipY = 0.96f;

        private MenuPoseState _state = MenuPoseState.SittingOnChair;
        private float _stateTimer;
        private float _poseClock;

        // Teleport animation phase
        private bool _isTeleporting;
        private float _tpTimer;
        private bool _tpSwapped;
        private MenuPoseState _nextState;
        private Vector3 _baseScale = Vector3.one;

        public void ConfigureWaypoints(
            Vector3 chairPosition, float chairYawDeg, float seatY,
            Vector3 shelfPosition, float shelfYawDeg,
            Vector3 breachPosition, float breachYawDeg,
            GameObject tpVfxPrefab)
        {
            chairPos = chairPosition;
            chairYaw = chairYawDeg;
            chairSeatHeight = seatY;
            bookshelfPos = shelfPosition;
            bookshelfYaw = shelfYawDeg;
            breachPos = breachPosition;
            breachYaw = breachYawDeg;
            teleportVfxPrefab = tpVfxPrefab;
        }

        private void Awake()
        {
            _baseScale = transform.localScale;
            CacheRig();
            if (_animator != null)
            {
                _animator.SetBool("IsGrounded", true);
                _animator.SetFloat("Speed", 0f);
                _animator.Play("Locomotion", 0, 0f);
            }
            if (teleportVfxPrefab == null)
            {
                teleportVfxPrefab = Resources.Load<GameObject>("VFX/AlchemyMenu/VFX_MageTeleportArcane");
            }
            SnapToState(MenuPoseState.SittingOnChair);
        }

        private void CacheRig()
        {
            if (_rigCached) return;
            _animator = GetComponentInChildren<Animator>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);

            if (_animator != null && !_animator.isInitialized)
            {
                _animator.Rebind();
            }

            var lookup = new Dictionary<string, Transform>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (!lookup.ContainsKey(tr.name)) lookup[tr.name] = tr;
            }

            Transform FindBone(HumanBodyBones hb, string fallbackName)
            {
                if (_animator != null && _animator.isHuman)
                {
                    var b = _animator.GetBoneTransform(hb);
                    if (b != null) return b;
                }
                return lookup.TryGetValue(fallbackName, out var f) ? f : null;
            }

            _hips = FindBone(HumanBodyBones.Hips, "hips");
            _spine = FindBone(HumanBodyBones.Spine, "spine");
            _chest = FindBone(HumanBodyBones.Chest, "chest");
            _neck = FindBone(HumanBodyBones.Neck, "neck");
            _head = FindBone(HumanBodyBones.Head, "head");

            _lUpperLeg = FindBone(HumanBodyBones.LeftUpperLeg, "thigh.L");
            _lLowerLeg = FindBone(HumanBodyBones.LeftLowerLeg, "shin.L");
            _lFoot = FindBone(HumanBodyBones.LeftFoot, "foot.L");
            _rUpperLeg = FindBone(HumanBodyBones.RightUpperLeg, "thigh.R");
            _rLowerLeg = FindBone(HumanBodyBones.RightLowerLeg, "shin.R");
            _rFoot = FindBone(HumanBodyBones.RightFoot, "foot.R");

            _lShoulder = FindBone(HumanBodyBones.LeftShoulder, "shoulder.L");
            _lUpperArm = FindBone(HumanBodyBones.LeftUpperArm, "upper_arm.L");
            _lLowerArm = FindBone(HumanBodyBones.LeftLowerArm, "forearm.L");
            _lHand = FindBone(HumanBodyBones.LeftHand, "hand.L");
            _rShoulder = FindBone(HumanBodyBones.RightShoulder, "shoulder.R");
            _rUpperArm = FindBone(HumanBodyBones.RightUpperArm, "upper_arm.R");
            _rLowerArm = FindBone(HumanBodyBones.RightLowerArm, "forearm.R");
            _rHand = FindBone(HumanBodyBones.RightHand, "hand.R");

            if (_hips != null)
            {
                _hipsBindLocalPos = _hips.localPosition;
                _hipsBindLocalRot = _hips.localRotation;
            }
            // Compute exact standing hip height from actual leg bone lengths (immune to prior posed hip offsets!)
            if (_lUpperLeg != null && _lLowerLeg != null && _lFoot != null)
            {
                float thigh = Vector3.Distance(_lUpperLeg.position, _lLowerLeg.position);
                float shin = Vector3.Distance(_lLowerLeg.position, _lFoot.position);
                float hipAboveUpperLeg = _hips != null ? Mathf.Max(0f, _hips.position.y - _lUpperLeg.position.y) : 0.06f;
                _standingHipY = Mathf.Clamp(thigh + shin + hipAboveUpperLeg + 0.06f, 0.88f, 1.06f);
            }
            else
            {
                _standingHipY = 0.96f;
            }
            if (_spine != null) _spineBindLocalRot = _spine.localRotation;
            if (_chest != null) _chestBindLocalRot = _chest.localRotation;
            if (_neck != null) _neckBindLocalRot = _neck.localRotation;
            if (_head != null) _headBindLocalRot = _head.localRotation;
            if (_lUpperLeg != null) _lULegBind = _lUpperLeg.localRotation;
            if (_lLowerLeg != null) _lLLegBind = _lLowerLeg.localRotation;
            if (_lFoot != null) _lFootBind = _lFoot.localRotation;
            if (_rUpperLeg != null) _rULegBind = _rUpperLeg.localRotation;
            if (_rLowerLeg != null) _rLLegBind = _rLowerLeg.localRotation;
            if (_rFoot != null) _rFootBind = _rFoot.localRotation;
            if (_lUpperArm != null) _lUArmBind = _lUpperArm.localRotation;
            if (_lLowerArm != null) _lLArmBind = _lLowerArm.localRotation;
            if (_lHand != null) _lHandBind = _lHand.localRotation;
            if (_rUpperArm != null) _rUArmBind = _rUpperArm.localRotation;
            if (_rLowerArm != null) _rLArmBind = _rLowerArm.localRotation;
            if (_rHand != null) _rHandBind = _rHand.localRotation;

            _clothChains.Clear();
            var allTransforms = GetComponentsInChildren<Transform>(true);
            foreach (var tr in allTransforms)
            {
                string n = tr.name;
                if (n.StartsWith("skirt.") && !n.Contains("tip"))
                {
                    Transform tip = tr.childCount > 0 ? tr.GetChild(0) : null;
                    Vector3 rel = _hips != null ? transform.InverseTransformVector(tr.position - _hips.position) : Vector3.zero;
                    _clothChains.Add(new ClothBonePair
                    {
                        root = tr,
                        tip = tip,
                        rootBind = tr.localRotation,
                        tipBind = tip != null ? tip.localRotation : Quaternion.identity,
                        restOffsetLocal = rel,
                        isSleeve = false
                    });
                }
                else if (n.StartsWith("sleeve_mid"))
                {
                    Transform tip = tr.childCount > 0 ? tr.GetChild(0) : null;
                    _clothChains.Add(new ClothBonePair
                    {
                        root = tr,
                        tip = tip,
                        rootBind = tr.localRotation,
                        tipBind = tip != null ? tip.localRotation : Quaternion.identity,
                        restOffsetLocal = Vector3.zero,
                        isSleeve = true,
                        isRight = n.EndsWith(".R")
                    });
                }
            }

            CacheHandFingers(_rHand, _rightFingers, _rightFingerBind);
            CacheHandFingers(_lHand, _leftFingers, _leftFingerBind);
            _rigCached = true;
        }

        private static void CacheHandFingers(Transform hand, List<Transform> list, List<Quaternion> bind)
        {
            list.Clear();
            bind.Clear();
            if (hand == null) return;
            for (int i = 0; i < hand.childCount; i++)
            {
                var c = hand.GetChild(i);
                list.Add(c);
                bind.Add(c.localRotation);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _poseClock += dt;

            if (_isTeleporting)
            {
                UpdateTeleportTransition(dt);
                return;
            }

            _stateTimer += dt;
            float limit = _state == MenuPoseState.SittingOnChair
                ? chairDuration
                : (_state == MenuPoseState.InspectingBookshelf ? bookshelfDuration : breachDuration);

            if (_stateTimer >= limit)
            {
                MenuPoseState target = _state == MenuPoseState.SittingOnChair
                    ? MenuPoseState.InspectingBookshelf
                    : (_state == MenuPoseState.InspectingBookshelf ? MenuPoseState.CrouchingAtBreach : MenuPoseState.SittingOnChair);
                BeginTeleportTo(target);
            }
        }

        private void BeginTeleportTo(MenuPoseState target)
        {
            _isTeleporting = true;
            _tpTimer = 0f;
            _tpSwapped = false;
            _nextState = target;
            SpawnTeleportVfx(transform.position);
        }

        private void UpdateTeleportTransition(float dt)
        {
            _tpTimer += dt;
            const float outDur = 0.22f;
            const float gapDur = 0.16f;
            const float inDur = 0.26f;

            if (_tpTimer < outDur)
            {
                float u = _tpTimer / outDur;
                float xz = Mathf.Lerp(1f, 0.04f, u * u);
                float y = Mathf.Lerp(1f, 1.38f, u);
                transform.localScale = new Vector3(_baseScale.x * xz, _baseScale.y * y, _baseScale.z * xz);
            }
            else if (_tpTimer < outDur + gapDur)
            {
                SetRenderersVisible(false);
            }
            else
            {
                if (!_tpSwapped)
                {
                    _tpSwapped = true;
                    SnapToState(_nextState);
                    SpawnTeleportVfx(transform.position);
                    SetRenderersVisible(true);
                }

                float u = Mathf.Clamp01((_tpTimer - (outDur + gapDur)) / inDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float xz = Mathf.Lerp(0.05f, 1f, ease);
                float y = Mathf.Lerp(1.32f, 1f, ease);
                transform.localScale = new Vector3(_baseScale.x * xz, _baseScale.y * y, _baseScale.z * xz);

                if (u >= 1f)
                {
                    transform.localScale = _baseScale;
                    _isTeleporting = false;
                }
            }
        }

        private void SetRenderersVisible(bool visible)
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].enabled = visible;
            }
        }

        private void SpawnTeleportVfx(Vector3 basePos)
        {
            if (teleportVfxPrefab == null) return;
            var fx = Instantiate(teleportVfxPrefab, basePos + Vector3.up * 0.08f, Quaternion.identity);
            Destroy(fx, 2.8f);
        }

        private void SnapToState(MenuPoseState target)
        {
            _state = target;
            _stateTimer = 0f;
            switch (target)
            {
                case MenuPoseState.SittingOnChair:
                    transform.position = chairPos;
                    transform.rotation = Quaternion.Euler(0f, chairYaw, 0f);
                    break;
                case MenuPoseState.InspectingBookshelf:
                    transform.position = bookshelfPos;
                    transform.rotation = Quaternion.Euler(0f, bookshelfYaw, 0f);
                    break;
                case MenuPoseState.CrouchingAtBreach:
                    transform.position = breachPos;
                    transform.rotation = Quaternion.Euler(0f, breachYaw, 0f);
                    break;
            }
        }

        private void LateUpdate()
        {
            if (!_rigCached) CacheRig();
            if (_hips == null) return;
            RestoreCleanBindPose();
            ApplyCurrentPose(_state, _poseClock);
        }

        /// <summary>
        /// Allows Editor verification tools to inspect any of the 3 living poses immediately in Edit Mode!
        /// </summary>
        public void ApplyPoseForEditorPreview(MenuPoseState previewState, float sampleTime = 1.5f)
        {
            _baseScale = Vector3.one;
            transform.localScale = _baseScale;
            CacheRig();
            if (_animator != null)
            {
                _animator.enabled = true;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _animator.SetBool("IsGrounded", true);
                _animator.SetBool("IsCrouching", false);
                _animator.SetBool("IsSliding", false);
                _animator.SetBool("IsMantling", false);
                _animator.SetFloat("Speed", 0f);
                _animator.Play("Locomotion", 0, 0f);
                _animator.Update(0.05f);
                // Disable Animator while rendering Edit-Mode procedural pose so SkinnedMeshRenderer reads our modified bone Transforms directly!
                _animator.enabled = false;
            }
            RestoreCleanBindPose();
            SnapToState(previewState);
            ApplyCurrentPose(previewState, sampleTime);
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.forceMatrixRecalculationPerRender = true;
            }
        }

        public void RestoreBindPoseAtChairForEditMode()
        {
            RestoreCleanBindPose();
            if (_animator != null) _animator.enabled = true;
            SnapToState(MenuPoseState.SittingOnChair);
        }

        private void RestoreCleanBindPose()
        {
            if (!_rigCached) return;
            if (_hips != null) { _hips.localPosition = _hipsBindLocalPos; _hips.localRotation = _hipsBindLocalRot; }
            if (_spine != null) _spine.localRotation = _spineBindLocalRot;
            if (_chest != null) _chest.localRotation = _chestBindLocalRot;
            if (_neck != null) _neck.localRotation = _neckBindLocalRot;
            if (_head != null) _head.localRotation = _headBindLocalRot;
            if (_lUpperLeg != null) _lUpperLeg.localRotation = _lULegBind;
            if (_lLowerLeg != null) _lLowerLeg.localRotation = _lLLegBind;
            if (_lFoot != null) _lFoot.localRotation = _lFootBind;
            if (_rUpperLeg != null) _rUpperLeg.localRotation = _rULegBind;
            if (_rLowerLeg != null) _rLowerLeg.localRotation = _rLLegBind;
            if (_rFoot != null) _rFoot.localRotation = _rFootBind;
            if (_lUpperArm != null) _lUpperArm.localRotation = _lUArmBind;
            if (_lLowerArm != null) _lLowerArm.localRotation = _lLArmBind;
            if (_lHand != null) _lHand.localRotation = _lHandBind;
            if (_rUpperArm != null) _rUpperArm.localRotation = _rUArmBind;
            if (_rLowerArm != null) _rLowerArm.localRotation = _rLArmBind;
            if (_rHand != null) _rHand.localRotation = _rHandBind;
            for (int i = 0; i < _clothChains.Count; i++)
            {
                var c = _clothChains[i];
                if (c.root != null) c.root.localRotation = c.rootBind;
                if (c.tip != null) c.tip.localRotation = c.tipBind;
            }
        }

        private void ApplyCurrentPose(MenuPoseState state, float t)
        {
            // Gentle organic breathing & periodic micro-gesture curves
            float breath = Mathf.Sin(t * 1.65f);
            float slowWave = Mathf.Sin(t * 0.55f);
            float glance = Mathf.Sin(t * 0.42f) * 0.7f + Mathf.Sin(t * 1.15f + 0.8f) * 0.3f;

            switch (state)
            {
                case MenuPoseState.SittingOnChair:
                    ApplySittingChairPose(t, breath, slowWave, glance);
                    break;
                case MenuPoseState.InspectingBookshelf:
                    ApplyBookshelfThinkingPose(t, breath, slowWave, glance);
                    break;
                case MenuPoseState.CrouchingAtBreach:
                    ApplyBreachSquatPose(t, breath, slowWave, glance);
                    break;
            }
        }

        // =========================================================================
        // POSE 1: RELAXED CHAIR LOUNGE POSE
        // - Leaning comfortably back against the chair backrest, facing exact chair forward
        // - Hands clasped behind the head, elbows flared wide (zero sleeve clipping!)
        // - Right leg crossed casually over left leg (with gentle relaxed foot bob!)
        // - Front/side/back skirt & hanging sleeves cleanly draped around chair & crossed legs!
        // =========================================================================
        private void ApplySittingChairPose(float t, float breath, float slowWave, float glance)
        {
            Transform f = transform;
            Vector3 fwd = f.forward;
            Vector3 right = f.right;
            Vector3 up = f.up;

            // Seat pelvis solidly ON TOP of the actual wooden seat plank (do NOT clamp below chairSeatHeight!)
            float seatY = Mathf.Clamp(chairSeatHeight, 0.45f, 0.62f);
            float hipY = seatY + 0.085f + breath * 0.005f;
            _hips.position = f.position + up * hipY + fwd * 0.025f;

            // Relaxed lean back onto the wooden backrest + subtle organic breathing expansion
            if (_spine != null) _spine.Rotate(right, -10.5f + breath * 1.4f, Space.World);
            if (_chest != null)
            {
                _chest.Rotate(right, -8.5f + breath * 1.5f, Space.World);
                _chest.Rotate(up, slowWave * 3.0f, Space.World);
                _chest.Rotate(fwd, slowWave * 1.4f, Space.World);
            }

            // Head lifted & angled subtly toward the camera so BOTH glowing crimson eyes shine out from the dark hood!
            if (_head != null)
            {
                float headYaw = -14.0f + glance * 9f;
                float headPitch = 5.5f + Mathf.Sin(t * 0.68f + 0.9f) * 2.6f;
                _head.Rotate(up, headYaw, Space.World);
                _head.Rotate(right, headPitch, Space.World);
                _head.Rotate(fwd, -1.5f + slowWave * 1.8f, Space.World);
            }

            // LEFT LEG (supporting leg): thigh rests cleanly across the wooden seat, left boot planted on stone floor!
            Vector3 lFootGoal = f.position + up * 0.06f + fwd * 0.50f - right * 0.11f;
            if (_lUpperLeg != null && _lLowerLeg != null && _lFoot != null)
            {
                EmotePose.Solve(_lUpperLeg, _lLowerLeg, _lFoot, lFootGoal, fwd - right * 0.12f + up * 0.35f, 1f);
                _lFoot.rotation = Quaternion.LookRotation(fwd - right * 0.06f, up);
            }

            // RIGHT LEG CROSSED OVER LEFT LEG:
            // Right thigh crosses cleanly OVER left thigh/knee above the wooden seat, right shin dangling casually left!
            float footBob = Mathf.Sin(t * 1.35f) * 0.020f;
            Vector3 rFootGoal = f.position + up * (0.30f + footBob) + fwd * 0.56f - right * 0.32f;
            if (_rUpperLeg != null && _rLowerLeg != null && _rFoot != null)
            {
                Vector3 rKneePole = fwd * 0.78f - right * 0.28f + up * 1.15f;
                EmotePose.Solve(_rUpperLeg, _rLowerLeg, _rFoot, rFootGoal, rKneePole, 1f);
                _rFoot.rotation = Quaternion.LookRotation((fwd - right * 0.42f - up * 0.28f).normalized, up);
            }

            // HANDS BEHIND THE HEAD:
            // Both hands clasped cleanly behind the back of the head; wide elbows clear of torso & hood!
            Vector3 headPivot = _head != null ? _head.position : (f.position + up * (hipY + 0.56f) - fwd * 0.12f);
            Vector3 behindHeadCenter = headPivot + up * 0.14f - fwd * 0.11f;
            float armRelax = breath * 0.009f;

            Vector3 lHandGoal = behindHeadCenter - right * 0.055f + up * armRelax;
            Vector3 rHandGoal = behindHeadCenter + right * 0.055f - up * armRelax;

            if (_lUpperArm != null && _lLowerArm != null && _lHand != null)
            {
                Vector3 lPole = -right * 0.96f + fwd * 0.34f + up * 0.16f;
                EmotePose.Solve(_lUpperArm, _lLowerArm, _lHand, lHandGoal, lPole, 1f);
            }
            if (_rUpperArm != null && _rLowerArm != null && _rHand != null)
            {
                Vector3 rPole = right * 0.96f + fwd * 0.34f + up * 0.16f;
                EmotePose.Solve(_rUpperArm, _rLowerArm, _rHand, rHandGoal, rPole, 1f);
            }

            CurlFingers(_leftFingers, _leftFingerBind, 32f);
            CurlFingers(_rightFingers, _rightFingerBind, 32f);
            DrapeClothForPose(MenuPoseState.SittingOnChair);
        }

        // =========================================================================
        // POSE 2: STANDING AT LEFT BOOKSHELF (Hand thoughtfully on "chin"!)
        // =========================================================================
        private void ApplyBookshelfThinkingPose(float t, float breath, float slowWave, float glance)
        {
            Transform f = transform;
            Vector3 fwd = f.forward;
            Vector3 right = f.right;
            Vector3 up = f.up;

            // Keep clean upright grounded Idle legs from Animator (only subtle weight sway & breathing!)
            _hips.position += up * (breath * 0.005f) + right * (slowWave * 0.018f);

            // Slight thoughtful forward lean & subtle ribcage breathing
            if (_spine != null) _spine.Rotate(right, 3f + breath * 1.0f, Space.World);
            if (_chest != null)
            {
                _chest.Rotate(right, 2.5f + breath * 1.1f, Space.World);
                _chest.Rotate(up, 8f + slowWave * 3.0f, Space.World);
            }

            // Head slowly scans along the upper & middle bookshelves with occasional thoughtful nod
            if (_head != null)
            {
                float scanPitch = -10f + Mathf.Sin(t * 0.62f) * 7.5f;
                float scanYaw = Mathf.Sin(t * 0.45f + 0.5f) * 12f;
                _head.Rotate(up, scanYaw, Space.World);
                _head.Rotate(right, scanPitch, Space.World);
                _head.Rotate(fwd, 3f + slowWave * 2.2f, Space.World);
            }

            // Right hand raised unmistakably right underneath his chin/hood rim!
            // (On Mage.fbx, Head bone pivot sits at the base of the neck, so +0.12m up + 0.14m forward hits the chin!)
            Vector3 headBase = _head != null ? _head.position : (f.position + up * 1.52f);
            Vector3 chinPoint = headBase + up * (0.12f + Mathf.Sin(t * 1.1f) * 0.012f) + fwd * 0.14f + right * 0.02f;

            if (_rUpperArm != null && _rLowerArm != null && _rHand != null)
            {
                EmotePose.Solve(_rUpperArm, _rLowerArm, _rHand, chinPoint, right * 0.35f - up * 0.85f + fwd * 0.55f, 1f);
            }

            // Left arm folded neatly across the chest supporting the right elbow (classic scholar thinker pose!)
            Vector3 chestBase = _chest != null ? _chest.position : (f.position + up * 1.28f);
            Vector3 elbowSupport = chestBase + up * 0.09f + fwd * 0.24f + right * 0.14f;

            if (_lUpperArm != null && _lLowerArm != null && _lHand != null)
            {
                EmotePose.Solve(_lUpperArm, _lLowerArm, _lHand, elbowSupport, -right * 0.55f - up * 0.80f + fwd * 0.25f, 1f);
            }

            CurlFingers(_rightFingers, _rightFingerBind, 38f + breath * 4f);
            CurlFingers(_leftFingers, _leftFingerBind, 28f);
            DrapeClothForPose(MenuPoseState.InspectingBookshelf);
        }

        // =========================================================================
        // POSE 3: SQUATTING AT THE BLAST BREACH (Gazing out at the night mountains!)
        // =========================================================================
        private void ApplyBreachSquatPose(float t, float breath, float slowWave, float glance)
        {
            Transform f = transform;
            Vector3 fwd = f.forward;
            Vector3 right = f.right;
            Vector3 up = f.up;

            // Low dark-fantasy crouch/squat ("сидя на корточках") with subtle breathing bob
            float squatHipY = 0.48f + breath * 0.014f;
            _hips.position = f.position + up * squatHipY - fwd * 0.08f + right * (slowWave * 0.018f);

            // Forward contemplative hunch looking out through the breach into the misty mountain valley
            if (_spine != null) _spine.Rotate(right, 16f + breath * 1.6f, Space.World);
            if (_chest != null)
            {
                _chest.Rotate(right, 14f + breath * 1.5f, Space.World);
                _chest.Rotate(up, slowWave * 4.5f, Space.World);
            }

            // Head looks UP slightly toward the moon & soaring alpine peaks, scanning slowly across the vista
            if (_head != null)
            {
                float vistaYaw = glance * 19f;
                float vistaPitch = -22f + Mathf.Sin(t * 0.58f + 1.1f) * 5.0f;
                _head.Rotate(up, vistaYaw, Space.World);
                _head.Rotate(right, vistaPitch, Space.World);
                _head.Rotate(fwd, slowWave * 2.5f, Space.World);
            }

            // Deeply flexed squatting legs (knees bent sharply forward & slightly outward, feet planted!)
            Vector3 lFootGoal = f.position + up * 0.08f + fwd * 0.08f - right * 0.21f;
            Vector3 rFootGoal = f.position + up * 0.08f - fwd * 0.04f + right * 0.22f;
            if (_lUpperLeg != null && _lLowerLeg != null && _lFoot != null)
            {
                EmotePose.Solve(_lUpperLeg, _lLowerLeg, _lFoot, lFootGoal, fwd - right * 0.42f + up * 0.28f, 1f);
                _lFoot.rotation = Quaternion.LookRotation(fwd - right * 0.22f, up);
            }
            if (_rUpperLeg != null && _rLowerLeg != null && _rFoot != null)
            {
                EmotePose.Solve(_rUpperLeg, _rLowerLeg, _rFoot, rFootGoal, fwd + right * 0.44f + up * 0.28f, 1f);
                _rFoot.rotation = Quaternion.LookRotation(fwd + right * 0.22f, up);
            }

            // Left forearm resting across left knee; right hand dangling near right knee/rubble for balance
            Vector3 lHandGoal = f.position + up * (0.48f + breath * 0.01f) + fwd * 0.34f - right * 0.14f;
            Vector3 rHandGoal = f.position + up * (0.28f + slowWave * 0.02f) + fwd * 0.26f + right * 0.30f;
            if (_lUpperArm != null && _lLowerArm != null && _lHand != null)
            {
                EmotePose.Solve(_lUpperArm, _lLowerArm, _lHand, lHandGoal, -right * 0.85f - up * 0.4f + fwd * 0.15f, 1f);
            }
            if (_rUpperArm != null && _rLowerArm != null && _rHand != null)
            {
                EmotePose.Solve(_rUpperArm, _rLowerArm, _rHand, rHandGoal, right * 0.85f - up * 0.4f - fwd * 0.1f, 1f);
            }

            CurlFingers(_leftFingers, _leftFingerBind, 24f);
            CurlFingers(_rightFingers, _rightFingerBind, 20f + breath * 6f);
            DrapeClothForPose(MenuPoseState.CrouchingAtBreach);
        }

        private static void CurlFingers(List<Transform> fingers, List<Quaternion> binds, float curlDeg)
        {
            for (int i = 0; i < fingers.Count && i < binds.Count; i++)
            {
                if (fingers[i] == null) continue;
                fingers[i].localRotation = binds[i] * Quaternion.Euler(curlDeg, 0f, 0f);
            }
        }

        /// <summary>
        /// Explicitly aims all 8 skirt bone chains (skirt.00..07 -> skirt_tip) and both hanging wizard sleeves
        /// (sleeve_mid.L/R -> sleeve_tip) using real world directions so the robe drapes naturally over crossed
        /// seated thighs, around chair edges, and off raised arms with ZERO clipping!
        /// </summary>
        private void DrapeClothForPose(MenuPoseState state)
        {
            if (_clothChains.Count == 0) return;
            Transform f = transform;
            Vector3 fwd = f.forward;
            Vector3 right = f.right;
            Vector3 up = f.up;

            for (int i = 0; i < _clothChains.Count; i++)
            {
                var c = _clothChains[i];
                if (c.root == null || c.tip == null) continue;

                if (c.isSleeve)
                {
                    // Drape hanging sleeves naturally downward & outward away from torso/hood!
                    float sideSign = c.isRight ? 1f : -1f;
                    Vector3 sleeveDir = state == MenuPoseState.SittingOnChair
                        ? (-up * 0.78f + right * (sideSign * 0.60f) - fwd * 0.15f).normalized
                        : (-up * 0.92f + right * (sideSign * 0.35f)).normalized;
                    EmotePose.Aim(c.root, c.tip, sleeveDir);
                    continue;
                }

                // Skirt bone chain radial direction in character XZ plane
                Vector3 radialLocal = new Vector3(c.restOffsetLocal.x, 0f, c.restOffsetLocal.z);
                if (radialLocal.sqrMagnitude < 0.0001f) radialLocal = Vector3.forward;
                radialLocal.Normalize();
                Vector3 outwardWorld = f.TransformDirection(radialLocal);
                float dotFwd = radialLocal.z; // +1 = front of robe, -1 = back of robe

                if (state == MenuPoseState.SittingOnChair)
                {
                    Vector3 desiredRootDir;
                    if (dotFwd > 0.15f)
                    {
                        // Front skirt panels: sleek natural wool drape over crossed thighs (zero bell flare!)
                        desiredRootDir = (fwd * 0.36f - up * 0.88f + outwardWorld * 0.18f).normalized;
                    }
                    else if (dotFwd < -0.20f)
                    {
                        // Back skirt panels: hang cleanly down just past the rear seat edge
                        desiredRootDir = (-up * 0.90f + outwardWorld * 0.36f - fwd * 0.12f).normalized;
                    }
                    else
                    {
                        // Side skirt panels: drape naturally downward just outside the wooden seat edges
                        desiredRootDir = (-up * 0.88f + outwardWorld * 0.38f + fwd * 0.12f).normalized;
                    }
                    EmotePose.Aim(c.root, c.tip, desiredRootDir);

                    // Gently drape the tip bone naturally downward with gravity
                    if (c.tip.childCount > 0)
                    {
                        Vector3 tipDir = dotFwd > 0.15f
                            ? (-up * 0.90f + fwd * 0.34f + outwardWorld * 0.24f).normalized
                            : (-up * 0.94f + outwardWorld * 0.30f).normalized;
                        EmotePose.Aim(c.tip, c.tip.GetChild(0), tipDir);
                    }
                }
                else if (state == MenuPoseState.CrouchingAtBreach)
                {
                    Vector3 desiredRootDir = dotFwd > 0.1f
                        ? (fwd * 0.68f - up * 0.60f + outwardWorld * 0.42f).normalized
                        : (-up * 0.68f + outwardWorld * 0.68f).normalized;
                    EmotePose.Aim(c.root, c.tip, desiredRootDir);
                }
            }
        }
    }
}
