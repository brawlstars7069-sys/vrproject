using System.Collections.Generic;
using UnityEngine;
using MageArena.Movement;

namespace MageArena.Visuals
{
    /// <summary>
    /// Critically-damped heavy cloth bone-chain simulation for the Mage's 8x2 skirt chains
    /// (skirt.00..07 -> skirt_tip.00..07) and 2x2 wide wizard sleeve chains
    /// (sleeve_mid.L/R -> sleeve_tip.L/R).
    /// Designed to feel like heavy lined wool/velvet: calm when standing, weighted drag on movement/turns,
    /// zero collision-bounce pops, smooth leg avoidance, and floor draping in Crouch & Slide.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class MageClothPhysics : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private MageMovementController movement;
        [SerializeField] private MageVisualSync visualSync;

        [Header("Heavy Robe Skirt Physics")]
        [Tooltip("Return force toward the robe's natural hanging silhouette.")]
        [SerializeField] private float skirtStiffness = 52f;
        [Tooltip("Viscous damping (higher = heavier, less bouncy).")]
        [SerializeField] private float skirtDamping = 12f;
        [Tooltip("Downward gravity pull keeping the heavy hem anchored.")]
        [SerializeField] private float skirtGravity = 26f;
        [Tooltip("How much linear body movement lags into cloth sway (0 = rigid, 0.25 = heavy cloth).")]
        [SerializeField, Range(0f, 0.6f)] private float skirtLinearInertia = 0.20f;
        [Tooltip("How much turning yaw lags into cloth sway (keep low so turning doesn't flare the robe).")]
        [SerializeField, Range(0f, 0.5f)] private float skirtAngularInertia = 0.10f;
        [Tooltip("Backward drag scaled by horizontal run/slide speed.")]
        [SerializeField] private float skirtRunDrag = 0.32f;
        [SerializeField] private float skirtMaxTipSpeed = 2.6f;
        [SerializeField] private float skirtMaxAngleDeg = 68f;
        [SerializeField] private float skirtTipMaxAngleDeg = 68f;
        [SerializeField] private float skirtFloorClearance = 0.045f;
        [SerializeField] private float skirtOutwardFlareOnFloor = 0.35f;

        [Header("Heavy Sleeve Physics")]
        [SerializeField] private float sleeveStiffness = 48f;
        [SerializeField] private float sleeveDamping = 12f;
        [SerializeField] private float sleeveGravity = 22f;
        [SerializeField, Range(0f, 0.5f)] private float sleeveLinearInertia = 0.16f;
        [SerializeField, Range(0f, 0.5f)] private float sleeveAngularInertia = 0.08f;
        [SerializeField] private float sleeveMaxTipSpeed = 2.2f;
        [SerializeField] private float sleeveMaxAngleDeg = 32f;

        [Header("Subtle Ambient Breeze")]
        [SerializeField] private float windStrength = 0.22f;
        [SerializeField] private float windFrequency = 1.25f;
        [SerializeField] private Vector3 windDirection = new Vector3(0.75f, 0.0f, 0.66f);

        [Header("Body Capsule Collision Radii (Zero leg-through-robe clipping)")]
        [SerializeField] private float thighRadius = 0.142f;
        [SerializeField] private float shinRadius = 0.112f;
        [SerializeField] private float kneeRadius = 0.145f;
        [SerializeField] private float torsoRadius = 0.155f;
        [SerializeField] private float skirtNodeRadius = 0.036f;
        [SerializeField] private float sleeveNodeRadius = 0.022f;

        private class ClothChain
        {
            public Transform rootBone;
            public Transform tipBone;
            public Quaternion rootRestLocalRot;
            public Quaternion tipRestLocalRot;
            public Vector3 rootLocalAimAxis;
            public Vector3 tipLocalAimAxis;
            public float rootLength;
            public float tipLength;
            public Vector3 midPos;
            public Vector3 midVel;
            public Vector3 endPos;
            public Vector3 endVel;
            public float phaseOffset;
            public bool isSleeve;
        }

        private readonly List<ClothChain> _skirtChains = new List<ClothChain>();
        private readonly List<ClothChain> _sleeveChains = new List<ClothChain>();

        private Transform _hips;
        private Transform _chest;
        private Transform _leftUpperLeg;
        private Transform _leftLowerLeg;
        private Transform _leftFoot;
        private Transform _rightUpperLeg;
        private Transform _rightLowerLeg;
        private Transform _rightFoot;

        private Vector3 _lastHipsWorldPos;
        private Quaternion _lastRootYaw;
        private bool _initialized;

        public int SkirtChainCount => _skirtChains.Count;
        public int SleeveChainCount => _sleeveChains.Count;

        public float GetLowestSkirtTipY()
        {
            float minY = float.MaxValue;
            for (int i = 0; i < _skirtChains.Count; i++)
            {
                if (_skirtChains[i].endPos.y < minY) minY = _skirtChains[i].endPos.y;
            }
            return minY < float.MaxValue ? minY : 0f;
        }

        public float GetMaxSkirtTiltDeg()
        {
            float maxDeg = 0f;
            for (int i = 0; i < _skirtChains.Count; i++)
            {
                var c = _skirtChains[i];
                if (c.rootBone == null) continue;
                Vector3 dir = (c.midPos - c.rootBone.position).normalized;
                float deg = Vector3.Angle(Vector3.down, dir);
                if (deg > maxDeg) maxDeg = deg;
            }
            return maxDeg;
        }

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (movement == null) movement = GetComponentInParent<MageMovementController>();
            if (visualSync == null) visualSync = GetComponent<MageVisualSync>();

            CacheBodyBones();
            DiscoverChains();
        }

        private void OnEnable()
        {
            if (!_initialized)
            {
                ResetSimulationToCurrentPose();
            }
        }

        private void CacheBodyBones()
        {
            if (animator == null || !animator.isHuman) return;
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            _leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            _rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }

        private void DiscoverChains()
        {
            _skirtChains.Clear();
            _sleeveChains.Clear();

            var all = GetComponentsInChildren<Transform>(true);
            var byName = new Dictionary<string, Transform>(all.Length);
            foreach (Transform t in all)
            {
                if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            }

            for (int i = 0; i < 8; i++)
            {
                string rootName = $"skirt.{i:00}";
                string tipName = $"skirt_tip.{i:00}";
                if (byName.TryGetValue(rootName, out Transform rootB) && byName.TryGetValue(tipName, out Transform tipB))
                {
                    _skirtChains.Add(BuildChain(rootB, tipB, isSleeve: false, phase: i * 0.7854f));
                }
            }

            string[] sides = { ".L", ".R" };
            for (int i = 0; i < sides.Length; i++)
            {
                string rootName = "sleeve_mid" + sides[i];
                string tipName = "sleeve_tip" + sides[i];
                if (byName.TryGetValue(rootName, out Transform rootB) && byName.TryGetValue(tipName, out Transform tipB))
                {
                    _sleeveChains.Add(BuildChain(rootB, tipB, isSleeve: true, phase: i * 1.9f + 0.5f));
                }
            }
        }

        private ClothChain BuildChain(Transform rootB, Transform tipB, bool isSleeve, float phase)
        {
            Vector3 worldDelta = tipB.position - rootB.position;
            float rootLen = Mathf.Max(0.08f, worldDelta.magnitude);
            Vector3 rootLocalAim = rootB.InverseTransformDirection(worldDelta).normalized;
            if (rootLocalAim.sqrMagnitude < 0.001f) rootLocalAim = Vector3.up;

            Vector3 tipLocalAim = rootLocalAim;
            float tipLen = isSleeve ? rootLen * 0.95f : rootLen * 0.98f;

            var chain = new ClothChain
            {
                rootBone = rootB,
                tipBone = tipB,
                rootRestLocalRot = rootB.localRotation,
                tipRestLocalRot = tipB.localRotation,
                rootLocalAimAxis = rootLocalAim,
                tipLocalAimAxis = tipLocalAim,
                rootLength = rootLen,
                tipLength = tipLen,
                phaseOffset = phase,
                isSleeve = isSleeve
            };

            chain.midPos = tipB.position;
            chain.midVel = Vector3.zero;
            chain.endPos = tipB.position + tipB.TransformDirection(tipLocalAim).normalized * tipLen;
            chain.endVel = Vector3.zero;
            return chain;
        }

        public void ResetSimulationToCurrentPose()
        {
            if (_hips != null) _lastHipsWorldPos = _hips.position;
            _lastRootYaw = GetCurrentYawRotation();

            for (int i = 0; i < _skirtChains.Count; i++) ResetChain(_skirtChains[i]);
            for (int i = 0; i < _sleeveChains.Count; i++) ResetChain(_sleeveChains[i]);
            _initialized = true;
        }

        private static void ResetChain(ClothChain c)
        {
            if (c.rootBone == null || c.tipBone == null) return;
            c.rootBone.localRotation = c.rootRestLocalRot;
            c.tipBone.localRotation = c.tipRestLocalRot;
            c.midPos = c.tipBone.position;
            c.midVel = Vector3.zero;
            c.endPos = c.tipBone.position + c.tipBone.TransformDirection(c.tipLocalAimAxis).normalized * c.tipLength;
            c.endVel = Vector3.zero;
        }

        public void SimulateImmediateSteps(int steps, float dt = 0.016f)
        {
            if (!_initialized) ResetSimulationToCurrentPose();
            for (int i = 0; i < steps; i++)
            {
                StepSimulation(dt);
            }
        }

        private Quaternion GetCurrentYawRotation()
        {
            Transform refT = transform.parent != null ? transform.parent : transform;
            return Quaternion.Euler(0f, refT.eulerAngles.y, 0f);
        }

        private void LateUpdate()
        {
            if (!_initialized)
            {
                ResetSimulationToCurrentPose();
            }

            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.025f);
            StepSimulation(dt);
        }

        private void StepSimulation(float dt)
        {
            Vector3 hipsPos = _hips != null ? _hips.position : transform.position;
            Vector3 hipsDelta = hipsPos - _lastHipsWorldPos;
            _lastHipsWorldPos = hipsPos;

            Quaternion currentYaw = GetCurrentYawRotation();
            Quaternion yawDelta = currentYaw * Quaternion.Inverse(_lastRootYaw);
            _lastRootYaw = currentYaw;

            // Teleport guard
            if (hipsDelta.sqrMagnitude > 2.25f)
            {
                ResetSimulationToCurrentPose();
                return;
            }

            float groundY = visualSync != null
                ? visualSync.CurrentGroundY
                : (transform.parent != null ? transform.parent.position.y - 0.08f : transform.position.y);

            Vector3 windDirNorm = windDirection.sqrMagnitude > 0.001f ? windDirection.normalized : Vector3.forward;
            float t = Time.time;

            // Gentle, heavy velocity drag only when actually moving fast (walk/sprint/slide)
            // Works for BOTH Local Owner and Remote Proxies via visualSync.CurrentHorizontalSpeed!
            Vector3 playerVelDrag = Vector3.zero;
            float horizSpeed = visualSync != null
                ? visualSync.CurrentHorizontalSpeed
                : (movement != null ? movement.HorizontalSpeed : 0f);
            if (horizSpeed > 1.2f)
            {
                float speedFactor = Mathf.Clamp(horizSpeed, 0f, 15f);
                playerVelDrag = -transform.forward * (speedFactor * skirtRunDrag);
            }

            for (int i = 0; i < _skirtChains.Count; i++)
            {
                SolveSkirtChain(_skirtChains[i], dt, hipsPos, hipsDelta, yawDelta, groundY, windDirNorm, playerVelDrag, t);
            }

            for (int i = 0; i < _sleeveChains.Count; i++)
            {
                SolveSleeveChain(_sleeveChains[i], dt, hipsPos, hipsDelta, yawDelta, groundY, windDirNorm, playerVelDrag, t);
            }
        }

        private static void CarryNodeWithBody(ref Vector3 pos, Vector3 pivot, Vector3 linearDelta, Quaternion yawDelta, float linearInertia, float angularInertia)
        {
            // Apply most of linear translation & yaw rotation directly so turning on the spot doesn't fling the robe
            pos += linearDelta * (1f - linearInertia);
            Quaternion carriedYaw = Quaternion.Slerp(Quaternion.identity, yawDelta, 1f - angularInertia);
            pos = pivot + carriedYaw * (pos - pivot);
        }

        private void SolveSkirtChain(
            ClothChain c, float dt, Vector3 hipsPos, Vector3 hipsDelta, Quaternion yawDelta,
            float groundY, Vector3 windDir, Vector3 playerVelDrag, float time)
        {
            if (c.rootBone == null || c.tipBone == null) return;

            c.rootBone.localRotation = c.rootRestLocalRot;
            c.tipBone.localRotation = c.tipRestLocalRot;

            Vector3 rootPos = c.rootBone.position;
            Vector3 restDir1 = c.rootBone.TransformDirection(c.rootLocalAimAxis).normalized;
            // Anchor rest slightly downward so heavy cloth hangs straight
            Vector3 weightedRestDir1 = Vector3.Slerp(restDir1, Vector3.down, 0.22f).normalized;
            Vector3 restMidPos = rootPos + weightedRestDir1 * c.rootLength;

            CarryNodeWithBody(ref c.midPos, hipsPos, hipsDelta, yawDelta, skirtLinearInertia, skirtAngularInertia);
            CarryNodeWithBody(ref c.endPos, hipsPos, hipsDelta, yawDelta, skirtLinearInertia, skirtAngularInertia);

            // Very subtle ambient breeze (heavy wool barely flutters at rest)
            float gust = 0.55f + 0.45f * Mathf.Sin(time * windFrequency + c.phaseOffset);
            Vector3 windForce = windDir * (windStrength * gust) + playerVelDrag;

            Vector3 panelOutXZ = rootPos - hipsPos;
            panelOutXZ.y = 0f;
            if (panelOutXZ.sqrMagnitude > 0.0001f) panelOutXZ.Normalize();
            else panelOutXZ = transform.forward;

            // --- NODE 1: critically-damped spring-damper (collisions do NOT inject bounce velocity!) ---
            Vector3 acc1 = (restMidPos - c.midPos) * skirtStiffness
                         + Vector3.down * (skirtGravity * 0.35f)
                         + windForce * 0.55f
                         - c.midVel * skirtDamping;
            c.midVel += acc1 * dt;
            if (c.midVel.sqrMagnitude > skirtMaxTipSpeed * skirtMaxTipSpeed)
            {
                c.midVel = c.midVel.normalized * skirtMaxTipSpeed;
            }
            c.midPos += c.midVel * dt;

            // Collide smoothly with thighs/shins/floor without injecting upward launch velocity
            bool hitLeg1 = PushOutOfLegs(ref c.midPos, skirtNodeRadius, panelOutXZ);
            bool hitFloor1 = ApplyFloorDraping(ref c.midPos, rootPos, hipsPos, groundY + skirtFloorClearance + 0.03f, skirtOutwardFlareOnFloor * 0.5f);
            if (hitLeg1 || hitFloor1) c.midVel *= 0.45f;

            Vector3 dir1 = (c.midPos - rootPos).normalized;
            if (dir1.sqrMagnitude < 0.0001f) dir1 = weightedRestDir1;
            // Heavy robe cannot fly upward from wind/turns, but CAN drape cleanly over a raised knee!
            if (!hitFloor1 && !hitLeg1 && dir1.y > -0.25f)
            {
                dir1.y = -0.25f;
                dir1.Normalize();
            }
            dir1 = ClampConeDirection(dir1, weightedRestDir1, skirtMaxAngleDeg);
            c.midPos = rootPos + dir1 * c.rootLength;

            // Final guaranteed post-clamp leg-clearance pass (zero velocity bounce)
            if (PushOutOfLegs(ref c.midPos, skirtNodeRadius, panelOutXZ))
            {
                dir1 = (c.midPos - rootPos).normalized;
                c.midPos = rootPos + dir1 * c.rootLength;
            }

            // Apply rotation to segment 1
            Vector3 curWorldAim1 = c.rootBone.TransformDirection(c.rootLocalAimAxis).normalized;
            c.rootBone.rotation = Quaternion.FromToRotation(curWorldAim1, dir1) * c.rootBone.rotation;

            // --- NODE 2: skirt hem tip ---
            Vector3 tipRootPos = c.tipBone.position;
            c.tipBone.localRotation = c.tipRestLocalRot;
            Vector3 restDir2 = c.tipBone.TransformDirection(c.tipLocalAimAxis).normalized;
            Vector3 targetDir2 = Vector3.Slerp(restDir2, Vector3.down, 0.32f).normalized;
            Vector3 restEndPos = tipRootPos + targetDir2 * c.tipLength;

            Vector3 acc2 = (restEndPos - c.endPos) * (skirtStiffness * 0.85f)
                         + Vector3.down * (skirtGravity * 0.45f)
                         + windForce
                         - c.endVel * skirtDamping;
            c.endVel += acc2 * dt;
            if (c.endVel.sqrMagnitude > skirtMaxTipSpeed * skirtMaxTipSpeed)
            {
                c.endVel = c.endVel.normalized * skirtMaxTipSpeed;
            }
            c.endPos += c.endVel * dt;

            bool hitLeg2 = PushOutOfLegs(ref c.endPos, skirtNodeRadius, panelOutXZ);
            bool hitFloor2 = ApplyFloorDraping(ref c.endPos, tipRootPos, hipsPos, groundY + skirtFloorClearance, skirtOutwardFlareOnFloor);
            if (hitLeg2 || hitFloor2) c.endVel *= 0.4f;

            Vector3 dir2 = (c.endPos - tipRootPos).normalized;
            if (dir2.sqrMagnitude < 0.0001f) dir2 = targetDir2;
            if (!hitFloor2 && !hitLeg2 && dir2.y > -0.18f)
            {
                dir2.y = -0.18f;
                dir2.Normalize();
            }
            dir2 = ClampConeDirection(dir2, dir1, skirtTipMaxAngleDeg);
            c.endPos = tipRootPos + dir2 * c.tipLength;

            // Final guaranteed leg-clearance + floor safety pass
            if (PushOutOfLegs(ref c.endPos, skirtNodeRadius, panelOutXZ))
            {
                dir2 = (c.endPos - tipRootPos).normalized;
                c.endPos = tipRootPos + dir2 * c.tipLength;
            }
            if (ApplyFloorDraping(ref c.endPos, tipRootPos, hipsPos, groundY + skirtFloorClearance, skirtOutwardFlareOnFloor * 0.4f))
            {
                dir2 = (c.endPos - tipRootPos).normalized;
                c.endPos = tipRootPos + dir2 * c.tipLength;
                c.endVel.y = Mathf.Max(0f, c.endVel.y);
            }

            Vector3 curWorldAim2 = c.tipBone.TransformDirection(c.tipLocalAimAxis).normalized;
            c.tipBone.rotation = Quaternion.FromToRotation(curWorldAim2, dir2) * c.tipBone.rotation;
        }

        private void SolveSleeveChain(
            ClothChain c, float dt, Vector3 hipsPos, Vector3 hipsDelta, Quaternion yawDelta,
            float groundY, Vector3 windDir, Vector3 playerVelDrag, float time)
        {
            if (c.rootBone == null || c.tipBone == null) return;

            c.rootBone.localRotation = c.rootRestLocalRot;
            c.tipBone.localRotation = c.tipRestLocalRot;

            Vector3 rootPos = c.rootBone.position;
            Vector3 restDir1 = c.rootBone.TransformDirection(c.rootLocalAimAxis).normalized;
            // The open cuff hangs from the forearm even when the palm turns up.
            if (movement != null)
            {
                var pose = movement.Emotes.Pose;
                float weight = c.rootBone.name == "sleeve_mid.R" ? pose.Weight : pose.Ski;
                if (weight > 0f)
                    restDir1 = Vector3.Slerp(restDir1, Vector3.down, weight * .76f).normalized;
            }
            Vector3 targetDir1 = Vector3.Slerp(restDir1, Vector3.down, 0.35f).normalized;
            Vector3 targetMidPos = rootPos + targetDir1 * c.rootLength;

            CarryNodeWithBody(ref c.midPos, hipsPos, hipsDelta, yawDelta, sleeveLinearInertia, sleeveAngularInertia);
            CarryNodeWithBody(ref c.endPos, hipsPos, hipsDelta, yawDelta, sleeveLinearInertia, sleeveAngularInertia);

            float gust = 0.55f + 0.45f * Mathf.Sin(time * (windFrequency * 1.2f) + c.phaseOffset);
            Vector3 windForce = windDir * (windStrength * 0.7f * gust) + playerVelDrag * 0.5f;

            // --- NODE 1: sleeve_mid ---
            Vector3 acc1 = (targetMidPos - c.midPos) * sleeveStiffness
                         + Vector3.down * (sleeveGravity * 0.35f)
                         + windForce * 0.6f
                         - c.midVel * sleeveDamping;
            c.midVel += acc1 * dt;
            if (c.midVel.sqrMagnitude > sleeveMaxTipSpeed * sleeveMaxTipSpeed)
            {
                c.midVel = c.midVel.normalized * sleeveMaxTipSpeed;
            }
            c.midPos += c.midVel * dt;

            if (PushOutOfTorso(ref c.midPos, sleeveNodeRadius)) c.midVel *= 0.4f;
            if (c.midPos.y < groundY + 0.05f) c.midPos.y = groundY + 0.05f;

            Vector3 dir1 = (c.midPos - rootPos).normalized;
            if (dir1.sqrMagnitude < 0.0001f) dir1 = targetDir1;
            dir1 = ClampConeDirection(dir1, restDir1, sleeveMaxAngleDeg);
            c.midPos = rootPos + dir1 * c.rootLength;

            Vector3 curWorldAim1 = c.rootBone.TransformDirection(c.rootLocalAimAxis).normalized;
            c.rootBone.rotation = Quaternion.FromToRotation(curWorldAim1, dir1) * c.rootBone.rotation;

            // --- NODE 2: sleeve_tip ---
            Vector3 tipRootPos = c.tipBone.position;
            c.tipBone.localRotation = c.tipRestLocalRot;
            Vector3 targetDir2 = Vector3.Slerp(dir1, Vector3.down, 0.30f).normalized;
            Vector3 targetEndPos = tipRootPos + targetDir2 * c.tipLength;

            Vector3 acc2 = (targetEndPos - c.endPos) * (sleeveStiffness * 0.85f)
                         + Vector3.down * (sleeveGravity * 0.4f)
                         + windForce
                         - c.endVel * sleeveDamping;
            c.endVel += acc2 * dt;
            if (c.endVel.sqrMagnitude > sleeveMaxTipSpeed * sleeveMaxTipSpeed)
            {
                c.endVel = c.endVel.normalized * sleeveMaxTipSpeed;
            }
            c.endPos += c.endVel * dt;

            if (PushOutOfTorso(ref c.endPos, sleeveNodeRadius)) c.endVel *= 0.4f;
            if (c.endPos.y < groundY + 0.04f) c.endPos.y = groundY + 0.04f;

            Vector3 dir2 = (c.endPos - tipRootPos).normalized;
            if (dir2.sqrMagnitude < 0.0001f) dir2 = targetDir2;
            dir2 = ClampConeDirection(dir2, dir1, sleeveMaxAngleDeg * 0.85f);
            c.endPos = tipRootPos + dir2 * c.tipLength;

            Vector3 curWorldAim2 = c.tipBone.TransformDirection(c.tipLocalAimAxis).normalized;
            c.tipBone.rotation = Quaternion.FromToRotation(curWorldAim2, dir2) * c.tipBone.rotation;
        }

        private bool PushOutOfLegs(ref Vector3 point, float nodeRadius, Vector3 outwardBias)
        {
            bool hit = false;
            if (_leftUpperLeg != null && _leftLowerLeg != null)
            {
                hit |= PushOutOfCapsule(ref point, _leftUpperLeg.position, _leftLowerLeg.position, thighRadius + nodeRadius, outwardBias);
            }
            if (_rightUpperLeg != null && _rightLowerLeg != null)
            {
                hit |= PushOutOfCapsule(ref point, _rightUpperLeg.position, _rightLowerLeg.position, thighRadius + nodeRadius, outwardBias);
            }
            if (_leftLowerLeg != null && _leftFoot != null)
            {
                hit |= PushOutOfCapsule(ref point, _leftLowerLeg.position, _leftFoot.position, shinRadius + nodeRadius, outwardBias);
                hit |= PushOutOfCapsule(ref point, _leftLowerLeg.position, _leftLowerLeg.position, kneeRadius + nodeRadius, outwardBias);
            }
            if (_rightLowerLeg != null && _rightFoot != null)
            {
                hit |= PushOutOfCapsule(ref point, _rightLowerLeg.position, _rightFoot.position, shinRadius + nodeRadius, outwardBias);
                hit |= PushOutOfCapsule(ref point, _rightLowerLeg.position, _rightLowerLeg.position, kneeRadius + nodeRadius, outwardBias);
            }
            return hit;
        }

        private bool PushOutOfTorso(ref Vector3 point, float nodeRadius)
        {
            if (_hips != null && _chest != null)
            {
                return PushOutOfCapsule(ref point, _hips.position, _chest.position, torsoRadius + nodeRadius, Vector3.zero);
            }
            return false;
        }

        private static bool ApplyFloorDraping(ref Vector3 point, Vector3 anchorPos, Vector3 hipsPos, float minY, float outwardFlare)
        {
            if (point.y >= minY) return false;

            float penetration = minY - point.y;
            point.y = minY;

            Vector3 radialXZ = new Vector3(point.x - hipsPos.x, 0f, point.z - hipsPos.z);
            if (radialXZ.sqrMagnitude < 0.0004f)
            {
                radialXZ = new Vector3(anchorPos.x - hipsPos.x, 0f, anchorPos.z - hipsPos.z);
            }
            if (radialXZ.sqrMagnitude > 0.0001f)
            {
                point += radialXZ.normalized * (penetration * outwardFlare);
            }
            return true;
        }

        private static bool PushOutOfCapsule(ref Vector3 point, Vector3 a, Vector3 b, float radius, Vector3 outwardBias)
        {
            Vector3 ab = b - a;
            float abLenSq = ab.sqrMagnitude;
            float t = abLenSq > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / abLenSq) : 0f;
            Vector3 closest = a + ab * t;
            Vector3 diff = point - closest;
            float distSq = diff.sqrMagnitude;
            if (distSq < radius * radius)
            {
                float dist = Mathf.Sqrt(distSq);
                Vector3 pushDir = dist > 1e-5f ? (diff / dist) : (outwardBias.sqrMagnitude > 0.01f ? outwardBias : Vector3.forward);
                if (outwardBias.sqrMagnitude > 0.01f && Vector3.Dot(pushDir, outwardBias) < 0.1f)
                {
                    pushDir = (pushDir + outwardBias * 1.4f).normalized;
                }
                point = closest + pushDir * radius;
                return true;
            }
            return false;
        }

        private static Vector3 ClampConeDirection(Vector3 dir, Vector3 refDir, float maxAngleDeg)
        {
            float angle = Vector3.Angle(refDir, dir);
            if (angle <= maxAngleDeg || angle < 0.001f) return dir;
            return Vector3.Slerp(refDir, dir, maxAngleDeg / angle).normalized;
        }
    }
}
