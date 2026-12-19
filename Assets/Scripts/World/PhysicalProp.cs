using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using MageArena.Combat;
using MageArena.Magic;

namespace MageArena.World
{
    public enum PropWeightClass
    {
        Small = 0, // Small decorative items (potions, flasks, jugs, books, barrels, chests): up to 20 dmg
        Chair = 1, // Chairs & stools/benches: up to 50 dmg
        Table = 2  // Heavy wooden tables: up to 100 dmg
    }

    /// <summary>
    /// Interactive physical decorative prop for CTF and arena maps:
    /// - Mass-calibrated Rigidbody (Tables heavy, Chairs medium, Small props light)
    /// - Pushable by player bodies (CharacterController), fists (melee), spells, and Telekinesis (113)
    /// - When launched by Telekinesis, scatters hit props and deals speed-scaled damage to players
    ///   capped strictly at: Table <= 100, Chair <= 50, Small <= 20
    /// - Enforces MapPlayableBounds & ContinuousDynamic collisions so props never clip out of bounds!
    /// </summary>
    [NoAutoStaticsCleanup]
    [RequireComponent(typeof(Rigidbody))]
    public class PhysicalProp : MonoBehaviour
    {
        private static readonly List<PhysicalProp> ActiveProps = new List<PhysicalProp>(64);
        private static readonly Dictionary<int, PhysicalProp> PropsById = new Dictionary<int, PhysicalProp>(64);

        [Header("Prop Identity & Physics Weight")]
        [SerializeField] private int propId = -1;
        [SerializeField] private PropWeightClass weightClass = PropWeightClass.Small;
        [SerializeField] private float boundingRadius = 0.5f;

        private Rigidbody _rb;
        private Collider[] _colliders;
        private Renderer[] _renderers;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;

        // Telekinesis hold & launch damage tracking
        private bool _isHeldByTelekinesis;
        private ulong _holderClientId = ulong.MaxValue;
        private bool _isLaunched;
        private bool _allowSelfHit;
        private float _launchTimer;
        private CombatTarget _launchOwner;
        private ulong _launchOwnerClientId = ulong.MaxValue;
        private Vector3 _prevCenterPos;
        private float _prevLinearSpeed;
        private readonly HashSet<CombatTarget> _hitTargetsThisThrow = new HashSet<CombatTarget>();
        private float _lastImpactVfxTime;
        private float _lastBodyPushTime;

        public static IReadOnlyList<PhysicalProp> AllProps => ActiveProps;

        public int PropId => propId;
        public PropWeightClass WeightClass => weightClass;
        public Rigidbody Body => _rb;
        public Renderer[] Renderers => _renderers;
        public Collider[] Colliders => _colliders;
        public float BoundingRadius => Mathf.Max(0.22f, boundingRadius);
        public bool IsHeldByTelekinesis => _isHeldByTelekinesis;
        public ulong HolderClientId => _holderClientId;
        public Vector3 CenterPosition => _rb != null ? _rb.worldCenterOfMass : transform.position + Vector3.up * (boundingRadius * 0.6f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveProps.Clear();
            PropsById.Clear();
        }

        public static PhysicalProp FindById(int id)
        {
            if (id < 0) return null;
            return PropsById.TryGetValue(id, out var p) ? p : null;
        }

        public static float GetMaxDamageForClass(PropWeightClass wc)
        {
            switch (wc)
            {
                case PropWeightClass.Table: return 100f;
                case PropWeightClass.Chair: return 50f;
                default: return 20f;
            }
        }

        public static float GetDefaultMassForClass(PropWeightClass wc)
        {
            switch (wc)
            {
                case PropWeightClass.Table: return 65f;
                case PropWeightClass.Chair: return 14f;
                default: return 4.2f;
            }
        }

        public static float GetLaunchSpeedForClass(PropWeightClass wc)
        {
            switch (wc)
            {
                case PropWeightClass.Table: return 24f;
                case PropWeightClass.Chair: return 29f;
                default: return 34f;
            }
        }

        /// <summary>
        /// Pure speed-to-damage calculation (unit-testable):
        /// Below 5 m/s -> 0 damage. Scales smoothly up to strict cap (Table=100, Chair=50, Small=20).
        /// </summary>
        public static float ComputeImpactDamage(PropWeightClass wc, float impactSpeed)
        {
            const float minSpeed = 5.0f;
            if (impactSpeed < minSpeed) return 0f;
            float maxDmg = GetMaxDamageForClass(wc);
            float maxSpeed = GetLaunchSpeedForClass(wc) * 0.92f;
            float t = Mathf.Clamp01((impactSpeed - minSpeed) / Mathf.Max(1f, maxSpeed - minSpeed));
            return Mathf.Clamp(Mathf.Lerp(maxDmg * 0.20f, maxDmg, t), 0f, maxDmg);
        }

        public void ConfigureInEditor(int id, PropWeightClass wc, float radius)
        {
            propId = id;
            weightClass = wc;
            boundingRadius = Mathf.Clamp(radius, 0.2f, 2.2f);
            var rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                ApplyWeightSettings(rb, wc);
            }
        }

        private static void ApplyWeightSettings(Rigidbody rb, PropWeightClass wc)
        {
            rb.mass = GetDefaultMassForClass(wc);
            rb.useGravity = true;
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            switch (wc)
            {
                case PropWeightClass.Table:
                    rb.linearDamping = 0.85f;
                    rb.angularDamping = 0.95f;
                    break;
                case PropWeightClass.Chair:
                    rb.linearDamping = 0.50f;
                    rb.angularDamping = 0.65f;
                    break;
                default:
                    rb.linearDamping = 0.35f;
                    rb.angularDamping = 0.45f;
                    break;
            }
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            if (_rb != null)
            {
                ApplyWeightSettings(_rb, weightClass);
            }

            if (boundingRadius <= 0.1f)
            {
                Bounds b = new Bounds(transform.position, Vector3.one * 0.5f);
                bool any = false;
                foreach (var r in _renderers)
                {
                    if (r == null) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                boundingRadius = Mathf.Clamp(b.extents.magnitude * 0.72f, 0.25f, 1.8f);
            }
        }

        private void OnEnable()
        {
            if (!ActiveProps.Contains(this)) ActiveProps.Add(this);
            if (propId >= 0) PropsById[propId] = this;
        }

        private void OnDisable()
        {
            ActiveProps.Remove(this);
            if (propId >= 0 && PropsById.TryGetValue(propId, out var cur) && cur == this)
            {
                PropsById.Remove(propId);
            }
        }

        private void OnDestroy()
        {
            ActiveProps.Remove(this);
            if (propId >= 0 && PropsById.TryGetValue(propId, out var cur) && cur == this)
            {
                PropsById.Remove(propId);
            }
        }

        public void BeginTelekinesisHold(ulong holderClientId)
        {
            _isHeldByTelekinesis = true;
            _holderClientId = holderClientId;
            _isLaunched = false;
            _launchTimer = 0f;
            _hitTargetsThisThrow.Clear();

            if (_rb != null)
            {
                _rb.useGravity = false;
                _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                _rb.linearDamping = 3.2f;
                _rb.angularDamping = 1.2f;
                _rb.WakeUp();
            }
        }

        public void SteerTelekinesisHold(Vector3 safeTargetCenter, Vector3 spinAxis, float spinSpeedRad)
        {
            if (_rb == null || !_isHeldByTelekinesis) return;

            Vector3 curCenter = _rb.worldCenterOfMass;
            Vector3 toTarget = safeTargetCenter - curCenter;
            float dist = toTarget.magnitude;

            // Pull rapidly yet smoothly via velocity so PhysX collisions ALWAYS stop at walls!
            float desiredSpeed = Mathf.Min(dist * 16.5f, 24.0f);
            Vector3 desiredVel = dist > 0.01f ? (toTarget / dist) * desiredSpeed : Vector3.zero;
            _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, desiredVel, Mathf.Clamp01(Time.fixedDeltaTime * 20f));
            _rb.angularVelocity = Vector3.Lerp(_rb.angularVelocity, spinAxis.normalized * spinSpeedRad, Mathf.Clamp01(Time.fixedDeltaTime * 10f));
        }

        public void ReleaseTelekinesisDrop()
        {
            _isHeldByTelekinesis = false;
            _holderClientId = ulong.MaxValue;
            if (_rb != null)
            {
                ApplyWeightSettings(_rb, weightClass);
                _rb.linearVelocity = Vector3.ClampMagnitude(_rb.linearVelocity, 4.5f);
            }
        }

        public void LaunchTelekinesis(Vector3 launchDirection, CombatTarget owner, ulong ownerClientId, Vector3? syncPos = null, bool allowSelfHit = false)
        {
            _isHeldByTelekinesis = false;
            _holderClientId = ulong.MaxValue;
            _isLaunched = true;
            _allowSelfHit = allowSelfHit;
            _launchTimer = 2.8f;
            _launchOwner = owner;
            _launchOwnerClientId = ownerClientId;
            _hitTargetsThisThrow.Clear();

            if (_rb != null)
            {
                ApplyWeightSettings(_rb, weightClass);
                _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                if (syncPos.HasValue)
                {
                    var bounds = MapPlayableBounds.Instance;
                    Vector3 clamped = bounds != null
                        ? bounds.ClampInsideBounds(syncPos.Value, BoundingRadius + 0.35f, 0.15f, 14f)
                        : syncPos.Value;
                    _rb.position = clamped;
                }
                Vector3 dir = launchDirection.sqrMagnitude > 0.001f ? launchDirection.normalized : Vector3.forward;
                float spd = GetLaunchSpeedForClass(weightClass);
                _rb.linearVelocity = dir * spd;
                _rb.angularVelocity = Vector3.Cross(Vector3.up, dir) * 7.5f + Random.insideUnitSphere * 2.5f;
                _rb.WakeUp();
                _prevCenterPos = _rb.worldCenterOfMass;
                _prevLinearSpeed = spd;
            }
            else
            {
                _prevCenterPos = CenterPosition;
                _prevLinearSpeed = GetLaunchSpeedForClass(weightClass);
            }
        }

        public void SyncNetworkPose(Vector3 pos, Quaternion rot, Vector3 vel, Vector3 angVel)
        {
            if (_rb == null) return;
            var bounds = MapPlayableBounds.Instance;
            Vector3 safePos = bounds != null ? bounds.ClampInsideBounds(pos, BoundingRadius + 0.25f, 0.05f, 16f) : pos;
            _rb.position = Vector3.Lerp(_rb.position, safePos, 0.65f);
            _rb.rotation = Quaternion.Slerp(_rb.rotation, rot, 0.65f);
            _rb.linearVelocity = vel;
            _rb.angularVelocity = angVel;
        }

        private void FixedUpdate()
        {
            if (_rb == null) return;

            if (_isLaunched)
            {
                _launchTimer -= Time.fixedDeltaTime;
                float speed = _rb.linearVelocity.magnitude;
                float sweepSpeed = Mathf.Max(speed, _prevLinearSpeed * 0.92f);

                // Continuous swept capsule hit check against ALL players (enemies, allies, and self on RMB self-throw!)
                if (sweepSpeed >= 5.0f)
                {
                    CheckLaunchedHitAgainstPlayers(sweepSpeed);
                }

                _prevCenterPos = CenterPosition;
                _prevLinearSpeed = speed;

                if (_launchTimer <= 0f || speed < 2.2f)
                {
                    _isLaunched = false;
                    _allowSelfHit = false;
                    _hitTargetsThisThrow.Clear();
                }
            }

            // Anti-OOB & Anti-Fall-Through-Floor safeguard
            var mapBounds = MapPlayableBounds.Instance;
            if (mapBounds != null)
            {
                Bounds pb = mapBounds.PlayableBounds;
                Vector3 p = _rb.position;
                float margin = Mathf.Clamp(BoundingRadius * 0.55f, 0.25f, 0.9f);

                // If prop somehow fell beneath the world floor, reset cleanly to its spawn point
                if (p.y < pb.min.y - 2.5f)
                {
                    _rb.position = _spawnPosition + Vector3.up * 0.2f;
                    _rb.rotation = _spawnRotation;
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                    _isLaunched = false;
                    return;
                }

                bool outX = p.x < pb.min.x + margin || p.x > pb.max.x - margin;
                bool outZ = p.z < pb.min.z + margin || p.z > pb.max.z - margin;
                bool outTop = p.y > pb.max.y - margin;
                if (outX || outZ || outTop)
                {
                    Vector3 v = _rb.linearVelocity;
                    if (p.x < pb.min.x + margin && v.x < 0f) v.x = -v.x * 0.45f;
                    if (p.x > pb.max.x - margin && v.x > 0f) v.x = -v.x * 0.45f;
                    if (p.z < pb.min.z + margin && v.z < 0f) v.z = -v.z * 0.45f;
                    if (p.z > pb.max.z - margin && v.z > 0f) v.z = -v.z * 0.45f;
                    if (outTop && v.y > 0f) v.y = -Mathf.Abs(v.y) * 0.35f;

                    p.x = Mathf.Clamp(p.x, pb.min.x + margin, pb.max.x - margin);
                    p.z = Mathf.Clamp(p.z, pb.min.z + margin, pb.max.z - margin);
                    p.y = Mathf.Min(p.y, pb.max.y - margin);
                    _rb.position = p;
                    _rb.linearVelocity = v;
                }
            }
        }

        private void CheckLaunchedHitAgainstPlayers(float currentSpeed)
        {
            float probeRadius = Mathf.Clamp(BoundingRadius * 0.95f, 0.42f, 1.38f);
            Vector3 cur = CenterPosition;
            Vector3 prev = (_prevCenterPos - cur).sqrMagnitude > 0.0001f ? _prevCenterPos : cur;
            Collider[] hits = Physics.OverlapCapsule(prev, cur, probeRadius, ~0, QueryTriggerInteraction.Ignore);
            foreach (var col in hits)
            {
                if (col == null) continue;
                var target = col.GetComponentInParent<CombatTarget>();
                if (target != null)
                {
                    TryApplyLaunchedDamageToTarget(target, currentSpeed, cur);
                }
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_rb == null || collision == null) return;

            float impactSpeed = Mathf.Max(collision.relativeVelocity.magnitude, _rb.linearVelocity.magnitude);
            Vector3 hitPoint = collision.contactCount > 0 ? collision.GetContact(0).point : CenterPosition;

            if (_isLaunched && impactSpeed >= 5.0f)
            {
                var target = collision.collider != null ? collision.collider.GetComponentInParent<CombatTarget>() : null;
                if (target != null)
                {
                    TryApplyLaunchedDamageToTarget(target, impactSpeed, hitPoint);
                }

                // Scatter other physical props hit by the launched object!
                var otherProp = collision.collider != null ? collision.collider.GetComponentInParent<PhysicalProp>() : null;
                if (otherProp != null && otherProp != this && otherProp._rb != null)
                {
                    Vector3 pushDir = (otherProp.CenterPosition - CenterPosition);
                    if (pushDir.sqrMagnitude < 0.01f) pushDir = _rb.linearVelocity.normalized;
                    else pushDir.Normalize();
                    float impulseMag = Mathf.Clamp(_rb.mass * impactSpeed * 0.42f, 35f, 520f);
                    otherProp._rb.AddForce(pushDir * impulseMag + Vector3.up * (impulseMag * 0.25f), ForceMode.Impulse);
                    otherProp._rb.AddTorque(Random.onUnitSphere * (impulseMag * 0.15f), ForceMode.Impulse);
                }

                // Also scatter nearby small/medium props in a tight impact blast when a heavy table/chair slams down!
                float splashRadius = weightClass == PropWeightClass.Table ? 2.6f : (weightClass == PropWeightClass.Chair ? 1.8f : 1.1f);
                if (impactSpeed >= 10f)
                {
                    ScatterNearbyProps(hitPoint, splashRadius, impactSpeed);
                    MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(hitPoint, splashRadius + 0.5f, impactSpeed * 0.55f, impactSpeed * 0.35f, 12f);
                }
            }

            // Crisp visual & audio thud on medium/high impacts
            if (impactSpeed >= 6.5f && Time.time - _lastImpactVfxTime >= 0.16f)
            {
                _lastImpactVfxTime = Time.time;
                Color dustColor = weightClass == PropWeightClass.Table
                    ? new Color(0.85f, 0.72f, 0.52f)
                    : new Color(0.75f, 0.68f, 0.92f);
                SpellVfxHelper.SpawnBurst(hitPoint, dustColor, Mathf.Clamp(impactSpeed * 0.025f, 0.25f, 0.75f), 0.22f);
            }
        }

        private void ScatterNearbyProps(Vector3 center, float radius, float impactSpeed)
        {
            for (int i = 0; i < ActiveProps.Count; i++)
            {
                var p = ActiveProps[i];
                if (p == null || p == this || p._rb == null || p._isHeldByTelekinesis) continue;
                Vector3 delta = p.CenterPosition - center;
                float d = delta.magnitude;
                if (d > radius || d < 0.01f) continue;
                float falloff = 1f - (d / radius);
                float momentum = Mathf.Clamp(_rb.mass * impactSpeed * 0.18f * falloff, 18f, 260f);
                Vector3 dir = (delta / d + Vector3.up * 0.35f).normalized;
                p._rb.AddForce(dir * momentum, ForceMode.Impulse);
                p._rb.AddTorque(Random.onUnitSphere * (momentum * 0.12f), ForceMode.Impulse);
            }
        }

        private void TryApplyLaunchedDamageToTarget(CombatTarget target, float impactSpeed, Vector3 hitPoint)
        {
            if (target == null || target.Model == null || target.Model.CurrentHp <= 0f) return;

            bool isSelfHit = target == _launchOwner;
            // Brief grace on normal forward throws so thrower doesn't clip themselves right on release;
            // when thrown directly AT SELF via RMB (_allowSelfHit == true), hits immediately!
            if (isSelfHit && !_allowSelfHit && _launchTimer > 2.45f) return;
            if (!_hitTargetsThisThrow.Add(target)) return;

            float dmg = ComputeImpactDamage(weightClass, impactSpeed);
            if (dmg <= 0.5f) return;

            // In networked multiplayer, only the Server deals authoritative HP damage (friendly fire allowed on allies!)
            bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            bool canDealDamage = !isNetworked || NetworkManager.Singleton.IsServer;

            Vector3 velDir = _rb.linearVelocity.sqrMagnitude > 0.1f ? _rb.linearVelocity.normalized : (target.CenterPosition - CenterPosition).normalized;
            float deathScale = weightClass == PropWeightClass.Table ? 1.15f : (weightClass == PropWeightClass.Chair ? 0.90f : 0.65f);
            target.RecordDeathImpulse(velDir * (impactSpeed * deathScale) + Vector3.up * (6f + impactSpeed * 0.28f), Random.onUnitSphere * 18f);

            if (canDealDamage)
            {
                if (isSelfHit)
                {
                    target.LastAttackerClientId = target.OwnerClientId;
                }
                else if (_launchOwnerClientId != ulong.MaxValue)
                {
                    target.LastAttackerClientId = _launchOwnerClientId;
                }
                else if (_launchOwner != null)
                {
                    target.LastAttackerClientId = _launchOwner.OwnerClientId;
                }

                string tag = weightClass == PropWeightClass.Table ? "TABLE" : (weightClass == PropWeightClass.Chair ? "CHAIR" : "PROP");
                Color popCol = new Color(0.72f, 0.48f, 1.0f);
                target.Model.DealDamage(dmg, isSelfHit, target.MatrixConfig, popCol, tag);
                target.ApplyScreenShake(Mathf.Clamp(dmg / 100f * 0.50f, 0.14f, 0.50f), 0.30f);
            }

            if (isSelfHit && _rb != null)
            {
                // Bounce cleanly off the caster's chest on RMB self-slam!
                _rb.linearVelocity = -velDir * Mathf.Clamp(impactSpeed * 0.22f, 2.5f, 6.5f) + Vector3.up * 2.2f;
                _allowSelfHit = false;
            }

            SpellVfxHelper.SpawnBurst(hitPoint, new Color(0.68f, 0.45f, 1.0f), 0.68f, 0.28f);
        }

        // =========================================================================
        // BODY, MELEE & SPELL PUSHING HELPERS
        // =========================================================================
        public void ApplyBodyPush(Vector3 moveDir, float playerSpeed, bool isSliding, bool isSprinting)
        {
            if (_rb == null || _isHeldByTelekinesis) return;
            if (Time.time - _lastBodyPushTime < 0.04f) return;
            _lastBodyPushTime = Time.time;

            Vector3 dir = new Vector3(moveDir.x, 0f, moveDir.z);
            if (dir.sqrMagnitude < 0.001f) return;
            dir.Normalize();

            // Constant momentum push divided by mass -> heavy tables resist strongly, chairs slide smoothly, small items fly!
            float mult = isSliding ? 1.9f : (isSprinting ? 1.35f : 0.95f);
            float baseImpulse = Mathf.Clamp(playerSpeed, 3.2f, 16f) * 4.2f * mult;
            float upwardLift = weightClass == PropWeightClass.Table ? 0.04f : (weightClass == PropWeightClass.Chair ? 0.16f : 0.30f);

            _rb.AddForce((dir + Vector3.up * upwardLift).normalized * baseImpulse, ForceMode.Impulse);
            if (weightClass != PropWeightClass.Table)
            {
                _rb.AddTorque(Vector3.Cross(Vector3.up, dir) * (baseImpulse * 0.08f), ForceMode.Impulse);
            }
        }

        public void ApplyMeleePunch(Vector3 hitPoint, Vector3 punchDir)
        {
            if (_rb == null || _isHeldByTelekinesis) return;
            Vector3 dir = punchDir.sqrMagnitude > 0.001f ? punchDir.normalized : Vector3.forward;
            // 190 N·s impulse: Table (65kg) nudges ~2.9 m/s, Chair (14kg) flies ~13.5 m/s, Small (4.2kg) rockets!
            float impulse = 190f;
            Vector3 force = (dir + Vector3.up * 0.22f).normalized * impulse;
            _rb.AddForceAtPosition(force, hitPoint, ForceMode.Impulse);
            _rb.AddTorque(Random.onUnitSphere * (impulse * 0.06f), ForceMode.Impulse);
        }

        public static void ApplyAreaImpulse(Vector3 center, float radius, float radialImpulse, float upwardImpulse, float torqueImpulse = 12f)
        {
            if (ActiveProps.Count == 0 || radius <= 0.01f) return;
            for (int i = 0; i < ActiveProps.Count; i++)
            {
                var p = ActiveProps[i];
                if (p == null || p._rb == null || p._isHeldByTelekinesis) continue;
                Vector3 delta = p.CenterPosition - center;
                float dist = delta.magnitude;
                if (dist > radius) continue;

                float falloff = 1f - Mathf.Clamp01(dist / radius) * 0.65f;
                Vector3 dir = dist > 0.05f ? (delta / dist) : Random.onUnitSphere;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
                dir.Normalize();

                Vector3 impulse = (dir * radialImpulse + Vector3.up * upwardImpulse) * falloff;
                p._rb.AddForce(impulse, ForceMode.Impulse);
                p._rb.AddTorque(Random.onUnitSphere * (torqueImpulse * falloff), ForceMode.Impulse);
            }
        }

        public static void ApplyDirectionalImpulse(Vector3 center, float radius, Vector3 directionalImpulse, float torqueImpulse = 10f)
        {
            if (ActiveProps.Count == 0 || radius <= 0.01f) return;
            for (int i = 0; i < ActiveProps.Count; i++)
            {
                var p = ActiveProps[i];
                if (p == null || p._rb == null || p._isHeldByTelekinesis) continue;
                float dist = Vector3.Distance(p.CenterPosition, center);
                if (dist > radius) continue;

                float falloff = 1f - Mathf.Clamp01(dist / radius) * 0.5f;
                p._rb.AddForce(directionalImpulse * falloff, ForceMode.Impulse);
                p._rb.AddTorque(Random.onUnitSphere * (torqueImpulse * falloff), ForceMode.Impulse);
            }
        }
    }
}
