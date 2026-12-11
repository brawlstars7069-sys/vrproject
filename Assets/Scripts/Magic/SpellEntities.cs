using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using MageArena.Combat;

namespace MageArena.Magic
{
    [NoAutoStaticsCleanup]
    public static class SpellVfxHelper
    {
        private readonly struct MaterialKey : IEquatable<MaterialKey>
        {
            public readonly Color32 Color;
            public readonly bool Emissive;

            public MaterialKey(Color32 color, bool emissive)
            {
                Color = color;
                Emissive = emissive;
            }

            public bool Equals(MaterialKey other) =>
                Emissive == other.Emissive &&
                Color.r == other.Color.r && Color.g == other.Color.g &&
                Color.b == other.Color.b && Color.a == other.Color.a;

            public override bool Equals(object obj) => obj is MaterialKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = Color.r;
                    h = (h * 397) ^ Color.g;
                    h = (h * 397) ^ Color.b;
                    h = (h * 397) ^ Color.a;
                    h = (h * 397) ^ (Emissive ? 1 : 0);
                    return h;
                }
            }
        }

        private static readonly Dictionary<MaterialKey, Material> MaterialCache = new Dictionary<MaterialKey, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            MaterialCache.Clear();
        }

        public static void DisableAndDestroyCollider(GameObject go)
        {
            if (go == null) return;
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                UnityEngine.Object.Destroy(col);
            }
        }

        public static Material GetColorMaterial(Color color, bool emissive = true)
        {
            var key = new MaterialKey(color, emissive);
            if (MaterialCache.TryGetValue(key, out var cached) && cached != null)
            {
                return cached;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * 1.6f);
            }
            if (mat.HasProperty("_Smoothness"))
            {
                mat.SetFloat("_Smoothness", 0.35f);
            }
            MaterialCache[key] = mat;
            return mat;
        }

        public static void SpawnBurst(Vector3 pos, Color color, float radius = 0.6f, float lifetime = 0.25f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "SpellVFX_Burst";
            DisableAndDestroyCollider(go);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * (radius * 0.4f);
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = GetColorMaterial(color, true);

            var fx = go.AddComponent<ExpandingBurstVfx>();
            fx.Init(radius * 2f, lifetime);
        }

        public static void SpawnLightningArc(Vector3 start, Vector3 end, Color color, float width = 0.12f, float lifetime = 0.18f)
        {
            var go = new GameObject("SpellVFX_Lightning");
            var lr = go.AddComponent<LineRenderer>();
            int segments = 8;
            lr.positionCount = segments + 1;
            lr.startWidth = width;
            lr.endWidth = width * 0.45f;
            lr.useWorldSpace = true;
            lr.sharedMaterial = GetColorMaterial(color, true);
            lr.startColor = color;
            lr.endColor = Color.white;

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 p = Vector3.Lerp(start, end, t);
                if (i > 0 && i < segments)
                {
                    p += UnityEngine.Random.insideUnitSphere * 0.28f;
                }
                lr.SetPosition(i, p);
            }

            UnityEngine.Object.Destroy(go, lifetime);
        }

        public static void SpawnRing(Vector3 center, float radius, Color color, float lifetime = 0.4f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "SpellVFX_Ring";
            DisableAndDestroyCollider(go);
            go.transform.position = center + Vector3.up * 0.08f;
            go.transform.localScale = new Vector3(radius * 2f, 0.06f, radius * 2f);
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = GetColorMaterial(color, true);
            UnityEngine.Object.Destroy(go, lifetime);
        }
    }

    public class ExpandingBurstVfx : MonoBehaviour
    {
        private float _targetScale;
        private float _lifetime;
        private float _elapsed;
        private Vector3 _startScale;

        public void Init(float targetScale, float lifetime)
        {
            _targetScale = targetScale;
            _lifetime = Mathf.Max(0.05f, lifetime);
            _startScale = transform.localScale;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _lifetime);
            transform.localScale = Vector3.Lerp(_startScale, Vector3.one * _targetScale, t);
            if (_elapsed >= _lifetime)
            {
                Destroy(gameObject);
            }
        }
    }

    public class SpellProjectile : MonoBehaviour
    {
        private Vector3 _velocity;
        private float _gravity;
        private float _radius;
        private float _maxLifetime;
        private float _elapsed;
        private CombatTarget _owner;
        private Color _color;
        private Action<Vector3, CombatTarget> _onHit;
        private bool _hitTriggered;

        public static SpellProjectile Spawn(
            Vector3 origin,
            Vector3 velocity,
            float visualScale,
            float hitRadius,
            float gravity,
            float maxLifetime,
            Color color,
            CombatTarget owner,
            Action<Vector3, CombatTarget> onHit)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "SpellProjectile";
            SpellVfxHelper.DisableAndDestroyCollider(go);
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * visualScale;
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(color, true);

            var proj = go.AddComponent<SpellProjectile>();
            proj._velocity = velocity;
            proj._gravity = gravity;
            proj._radius = Mathf.Max(0.15f, hitRadius);
            proj._maxLifetime = maxLifetime;
            proj._color = color;
            proj._owner = owner;
            proj._onHit = onHit;
            return proj;
        }

        private void Update()
        {
            if (_hitTriggered) return;

            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_elapsed >= _maxLifetime)
            {
                TriggerHit(transform.position, null);
                return;
            }

            _velocity.y += _gravity * dt;
            Vector3 step = _velocity * dt;
            float dist = step.magnitude;

            if (dist > 0.0001f)
            {
                RaycastHit[] hits = Physics.SphereCastAll(transform.position, _radius, step / dist, dist, ~0, QueryTriggerInteraction.Ignore);
                if (hits.Length > 0)
                {
                    Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                    foreach (var hit in hits)
                    {
                        var target = hit.collider.GetComponentInParent<CombatTarget>();
                        if (target != null && target == _owner) continue;

                        transform.position = hit.point;
                        TriggerHit(hit.point, target);
                        return;
                    }
                }
                transform.position += step;
            }
        }

        private void TriggerHit(Vector3 pos, CombatTarget hitTarget)
        {
            if (_hitTriggered) return;
            _hitTriggered = true;
            SpellVfxHelper.SpawnBurst(pos, _color, _radius * 2.2f, 0.22f);
            _onHit?.Invoke(pos, hitTarget);
            Destroy(gameObject);
        }
    }

    public class SpellAreaHazard : MonoBehaviour
    {
        public enum HazardKind
        {
            LavaPool,
            ElectricWhirlpool,
            TsunamiWave
        }

        private HazardKind _kind;
        private CombatTarget _owner;
        private ElementMatrixConfig _cfg;
        private float _radius;
        private float _duration;
        private float _tickInterval;
        private float _dps;
        private float _ownerDamageMultiplier;
        private float _slowPercent;
        private float _pullForce;
        private float _stunWetDuration;
        private float _speed;
        private Vector3 _moveDir;
        private float _elapsed;
        private float _tickAccum;
        private Color _color;
        private readonly HashSet<CombatTarget> _enteredTargets = new HashSet<CombatTarget>();
        private bool _affectOwner;
        private float _ownerGraceTimer;

        public static SpellAreaHazard SpawnLavaPool(
            Vector3 center,
            float radius,
            float duration,
            float dps,
            float slowPercent,
            float ownerDamageMult,
            CombatTarget owner,
            ElementMatrixConfig cfg,
            float ownerGraceSeconds = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "SpellHazard_LavaPool";
            SpellVfxHelper.DisableAndDestroyCollider(go);
            go.transform.position = center + Vector3.up * 0.05f;
            go.transform.localScale = new Vector3(radius * 2f, 0.08f, radius * 2f);
            Color c = new Color(1f, 0.3f, 0.05f);
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(c, true);

            var h = go.AddComponent<SpellAreaHazard>();
            h._kind = HazardKind.LavaPool;
            h._owner = owner;
            h._cfg = cfg;
            h._radius = radius;
            h._duration = Mathf.Max(0.25f, duration);
            h._tickInterval = 0.5f;
            h._dps = dps;
            h._ownerDamageMultiplier = ownerDamageMult;
            h._slowPercent = slowPercent;
            h._affectOwner = ownerDamageMult > 0f;
            h._ownerGraceTimer = ownerGraceSeconds;
            h._color = c;
            return h;
        }

        public static SpellAreaHazard SpawnWhirlpool(
            Vector3 center,
            float radius,
            float duration,
            float totalDamage,
            float pullForce,
            float stunWetDuration,
            bool affectOwner,
            float ownerTotalDamage,
            CombatTarget owner,
            ElementMatrixConfig cfg)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "SpellHazard_Whirlpool";
            SpellVfxHelper.DisableAndDestroyCollider(go);
            go.transform.position = center + Vector3.up * 0.25f;
            go.transform.localScale = new Vector3(radius * 2f, 0.35f, radius * 2f);
            Color c = new Color(0.25f, 0.65f, 1f);
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(c, true);

            var h = go.AddComponent<SpellAreaHazard>();
            h._kind = HazardKind.ElectricWhirlpool;
            h._owner = owner;
            h._cfg = cfg;
            h._radius = radius;
            h._duration = Mathf.Max(0.25f, duration);
            h._tickInterval = 0.25f;
            h._dps = totalDamage / h._duration;
            h._ownerDamageMultiplier = affectOwner && totalDamage > 0f ? (ownerTotalDamage / totalDamage) : 0f;
            h._pullForce = pullForce;
            h._stunWetDuration = stunWetDuration;
            h._affectOwner = affectOwner;
            h._color = c;
            return h;
        }

        public static SpellAreaHazard SpawnTsunamiWave(
            Vector3 origin,
            Vector3 forward,
            float radius,
            float speed,
            float duration,
            float damage,
            CombatTarget owner,
            ElementMatrixConfig cfg)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "SpellHazard_Tsunami";
            SpellVfxHelper.DisableAndDestroyCollider(go);
            Vector3 flatForward = new Vector3(forward.x, 0f, forward.z);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            go.transform.position = origin + Vector3.up * 1.0f;
            go.transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
            go.transform.localScale = new Vector3(radius * 2f, 2.2f, 1.4f);
            Color c = new Color(0.18f, 0.62f, 0.98f);
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(c, true);

            var h = go.AddComponent<SpellAreaHazard>();
            h._kind = HazardKind.TsunamiWave;
            h._owner = owner;
            h._cfg = cfg;
            h._radius = radius;
            h._duration = duration;
            h._speed = speed;
            h._moveDir = flatForward;
            h._dps = damage;
            h._ownerDamageMultiplier = cfg != null ? cfg.selfHazardDamageMultiplier : 0.5f;
            h._affectOwner = h._ownerDamageMultiplier > 0f;
            h._ownerGraceTimer = 0.25f;
            h._color = c;
            return h;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_ownerGraceTimer > 0f) _ownerGraceTimer -= dt;
            float remaining = _duration - _elapsed;
            float step = Mathf.Min(dt, Mathf.Max(0f, remaining));
            _elapsed += dt;

            if (_kind == HazardKind.TsunamiWave)
            {
                transform.position += _moveDir * (_speed * step);
                CheckTsunamiHits();
                if (_elapsed >= _duration) Destroy(gameObject);
                return;
            }

            if (_kind == HazardKind.ElectricWhirlpool)
            {
                transform.Rotate(Vector3.up, 260f * step, Space.World);
                ApplyWhirlpoolPull();
            }

            _tickAccum += step;
            bool finished = _elapsed >= _duration;
            if (_tickAccum >= _tickInterval || (finished && _tickAccum > 0.0001f))
            {
                float tickDt = _tickAccum;
                _tickAccum = 0f;
                ApplyPeriodicTick(tickDt);
            }

            if (finished)
            {
                Destroy(gameObject);
            }
        }

        private void CheckTsunamiHits()
        {
            // Match physical wave box dimensions instead of sphere so it doesn't hit behind the caster
            Collider[] cols = Physics.OverlapBox(transform.position, new Vector3(_radius, 1.4f, 0.9f), transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            foreach (var col in cols)
            {
                var target = col.GetComponentInParent<CombatTarget>();
                if (target == null) continue;
                bool isOwner = target == _owner;
                if (isOwner && (!_affectOwner || _ownerGraceTimer > 0f)) continue;
                if (!_enteredTargets.Add(target)) continue;

                target.Model.RemoveBurning(true, _cfg);
                float dmg = isOwner ? _dps * _ownerDamageMultiplier : _dps;
                target.Model.DealDamage(dmg, isOwner, _cfg, _cfg.waterColor, "TSUNAMI");
            }
        }

        private void ApplyWhirlpoolPull()
        {
            Collider[] cols = Physics.OverlapSphere(transform.position, _radius, ~0, QueryTriggerInteraction.Ignore);
            foreach (var col in cols)
            {
                var target = col.GetComponentInParent<CombatTarget>();
                if (target == null) continue;
                if (target == _owner && !_affectOwner) continue;

                Vector3 toCenter = transform.position - target.transform.position;
                toCenter.y = 0f;
                if (toCenter.magnitude > 0.4f)
                {
                    target.ApplyPull(toCenter.normalized * _pullForce);
                }
            }
        }

        private void ApplyPeriodicTick(float stepSeconds)
        {
            Collider[] cols = Physics.OverlapSphere(transform.position, _radius, ~0, QueryTriggerInteraction.Ignore);
            var processed = new HashSet<CombatTarget>();

            foreach (var col in cols)
            {
                var target = col.GetComponentInParent<CombatTarget>();
                if (target == null || !processed.Add(target)) continue;
                bool isOwner = target == _owner;
                if (isOwner && (!_affectOwner || _ownerGraceTimer > 0f)) continue;

                if (_kind == HazardKind.LavaPool)
                {
                    // Ground check so high-jumping players don't get burned mid-air
                    if (Mathf.Abs(target.transform.position.y - transform.position.y) > 1.25f) continue;

                    float dmg = _dps * stepSeconds * (isOwner ? _ownerDamageMultiplier : 1f);
                    target.Model.RemoveWet();
                    target.Model.ApplyExternalSlow(_slowPercent, _tickInterval + 0.25f);
                    target.Model.ApplyBurning(_cfg.burningDefaultDps, _cfg.burningDefaultDuration, 1, isOwner);
                    target.Model.DealDamage(dmg, isOwner, _cfg, _color, "LAVA");
                }
                else if (_kind == HazardKind.ElectricWhirlpool)
                {
                    float dmg = _dps * stepSeconds * (isOwner ? _ownerDamageMultiplier : 1f);
                    // Only stun targets that were ALREADY Wet upon first contact (never stun Clean targets on Tick #2, and don't self-stun on 112 RMB)
                    if (_enteredTargets.Add(target) && !isOwner && target.Model.HasWet && _stunWetDuration > 0f)
                    {
                        target.ApplyStun(_stunWetDuration);
                    }
                    target.Model.RemoveBurning(true, _cfg);
                    target.Model.ApplyWet(_cfg.wetDefaultDuration, 0);
                    target.Model.DealDamage(dmg, isOwner, _cfg, _cfg.stormColor, "VORTEX");
                }
            }
        }
    }

    public class SpellFireTornado : MonoBehaviour
    {
        private Vector3 _moveDir;
        private float _speed;
        private float _radius;
        private float _duration;
        private float _totalDamage;
        private float _burnDps;
        private float _burnDuration;
        private float _pullForce;
        private float _upwardLaunch;
        private CombatTarget _owner;
        private ElementMatrixConfig _cfg;
        private float _elapsed;
        private float _tickAccum;
        private float _ownerGraceTimer = 0.25f;
        private float _ownerDamageMultiplier = 0.5f;

        public static SpellFireTornado Spawn(
            Vector3 origin,
            Vector3 forward,
            float speed,
            float radius,
            float duration,
            float totalDamage,
            float burnDps,
            float burnDuration,
            float pullForce,
            float upwardLaunch,
            CombatTarget owner,
            ElementMatrixConfig cfg)
        {
            var root = new GameObject("Spell_FireTornado");
            root.transform.position = origin;

            int rings = 5;
            for (int i = 0; i < rings; i++)
            {
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                SpellVfxHelper.DisableAndDestroyCollider(ring);
                ring.transform.SetParent(root.transform, false);
                float h = 0.5f + i * 0.85f;
                float rScale = Mathf.Lerp(0.9f, radius * 1.4f, i / (float)(rings - 1));
                ring.transform.localPosition = new Vector3(0f, h, 0f);
                ring.transform.localScale = new Vector3(rScale, 0.25f, rScale);
                var rend = ring.GetComponent<Renderer>();
                Color c = Color.Lerp(new Color(1f, 0.45f, 0.1f), new Color(1f, 0.82f, 0.35f), i / (float)(rings - 1));
                if (rend != null) rend.sharedMaterial = SpellVfxHelper.GetColorMaterial(c, true);
            }

            Vector3 flatForward = new Vector3(forward.x, 0f, forward.z);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;

            var t = root.AddComponent<SpellFireTornado>();
            t._moveDir = flatForward.normalized;
            t._speed = speed;
            t._radius = radius;
            t._duration = Mathf.Max(0.5f, duration);
            t._totalDamage = totalDamage;
            t._burnDps = burnDps;
            t._burnDuration = burnDuration > 0f ? burnDuration : (cfg != null ? cfg.burningDefaultDuration : 3f);
            t._pullForce = pullForce;
            t._upwardLaunch = upwardLaunch;
            t._owner = owner;
            t._cfg = cfg;
            t._ownerDamageMultiplier = cfg != null ? cfg.selfHazardDamageMultiplier : 0.5f;
            return t;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_ownerGraceTimer > 0f) _ownerGraceTimer -= dt;
            float remaining = _duration - _elapsed;
            float step = Mathf.Min(dt, Mathf.Max(0f, remaining));
            _elapsed += dt;
            bool finished = _elapsed >= _duration;

            transform.position += _moveDir * (_speed * step);
            transform.Rotate(Vector3.up, 420f * step, Space.World);

            Collider[] cols = Physics.OverlapSphere(transform.position + Vector3.up * 1.5f, _radius, ~0, QueryTriggerInteraction.Ignore);
            var processed = new HashSet<CombatTarget>();

            _tickAccum += step;
            bool doTick = _tickAccum >= 0.3f || (finished && _tickAccum > 0.0001f);
            float tickDt = doTick ? _tickAccum : 0f;
            if (doTick) _tickAccum = 0f;

            foreach (var col in cols)
            {
                var target = col.GetComponentInParent<CombatTarget>();
                if (target == null || !processed.Add(target)) continue;
                bool isOwner = target == _owner;
                if (isOwner && _ownerGraceTimer > 0f) continue;

                Vector3 toCenter = transform.position - target.transform.position;
                toCenter.y = 0f;
                target.ApplyPull(toCenter.normalized * _pullForce);

                if (doTick)
                {
                    target.ApplyStun(0.4f);
                    target.ApplyUpwardLaunch(_upwardLaunch);
                    float tickDmg = (_totalDamage / _duration) * tickDt * (isOwner ? _ownerDamageMultiplier : 1f);
                    target.Model.DealDamage(tickDmg, isOwner, _cfg, _cfg.flameColor, "TORNADO");
                    target.Model.ApplyBurning(_burnDps, _burnDuration, 1, isOwner);
                }
            }

            if (finished)
            {
                Destroy(gameObject);
            }
        }
    }

    public class SpellWaterPlatform : MonoBehaviour
    {
        public static void Spawn(Vector3 position, float radius, float duration, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Spell_WaterPlatform";
            // Replace default CapsuleCollider (which turns into an 8m tall sphere when scaled flat!) with a flat convex MeshCollider
            SpellVfxHelper.DisableAndDestroyCollider(go);
            var meshCol = go.AddComponent<MeshCollider>();
            meshCol.convex = true;

            go.layer = 0; // Default physical layer accessible to all players
            go.transform.position = position - Vector3.up * 0.12f;
            go.transform.localScale = new Vector3(radius * 2f, 0.12f, radius * 2f);
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(color, true);
            UnityEngine.Object.Destroy(go, duration);
        }
    }
}
