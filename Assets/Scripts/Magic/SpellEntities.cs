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
        private static Material _particleBaseMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            MaterialCache.Clear();
            _particleBaseMat = null;
        }

        public static void SetParticleMaterial(Material mat)
        {
            if (mat != null) _particleBaseMat = mat;
        }

        public static Material GetParticleMaterial(ElementMatrixConfig cfg = null)
        {
            if (_particleBaseMat != null) return _particleBaseMat;
            if (cfg != null && cfg.softParticleMaterial != null)
            {
                _particleBaseMat = cfg.softParticleMaterial;
                return _particleBaseMat;
            }

            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            _particleBaseMat = new Material(s);
            return _particleBaseMat;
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
                mat.SetColor("_EmissionColor", color * 2.0f);
            }
            if (mat.HasProperty("_Smoothness"))
            {
                mat.SetFloat("_Smoothness", 0.35f);
            }
            MaterialCache[key] = mat;
            return mat;
        }

        public static void SpawnPrefabOrBurst(GameObject prefab, Vector3 pos, Color color, float radius = 0.6f, float lifetime = 0.45f, ElementMatrixConfig cfg = null)
        {
            if (prefab != null)
            {
                var inst = UnityEngine.Object.Instantiate(prefab, pos, Quaternion.identity);
                UnityEngine.Object.Destroy(inst, Mathf.Max(0.5f, lifetime + 1.5f));
                return;
            }
            SpawnBurst(pos, color, radius, lifetime, cfg);
        }

        public static void SpawnBurst(Vector3 pos, Color color, float radius = 0.6f, float lifetime = 0.38f, ElementMatrixConfig cfg = null)
        {
            var root = new GameObject("SpellVFX_Burst");
            root.transform.position = pos;

            // Stylized particle burst (NO primitive spheres!)
            var ps = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = lifetime;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.45f, lifetime * 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 2.5f, radius * 7.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(Mathf.Max(0.12f, radius * 0.18f), Mathf.Max(0.28f, radius * 0.48f));
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(color, Color.white, 0.4f), color);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.15f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(Mathf.RoundToInt(16 + radius * 12), 14, 46)) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Max(0.06f, radius * 0.18f);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.35f), new GradientColorKey(color * 0.6f, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = grad;

            var psr = root.GetComponent<ParticleSystemRenderer>();
            if (psr != null) psr.sharedMaterial = GetParticleMaterial(cfg);

            ps.Play();

            // Brief dynamic point light flash
            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = Mathf.Clamp(3f + radius * 2f, 3f, 9f);
            light.range = Mathf.Clamp(radius * 4.5f, 3.5f, 12f);
            root.AddComponent<LightFadeOut>().Init(Mathf.Min(0.28f, lifetime));

            UnityEngine.Object.Destroy(root, lifetime + 0.55f);
        }

        public static void SpawnTrailParticles(GameObject host, Color color, float size = 0.28f, float rate = 45f, ElementMatrixConfig cfg = null)
        {
            var ps = host.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(color, Color.white, 0.3f), color);
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = size * 0.4f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var psr = host.GetComponent<ParticleSystemRenderer>();
            if (psr != null) psr.sharedMaterial = GetParticleMaterial(cfg);
        }

        public static void SpawnLightningArc(Vector3 start, Vector3 end, Color color, float width = 0.12f, float lifetime = 0.18f)
        {
            var go = new GameObject("SpellVFX_Lightning");
            var lr = go.AddComponent<LineRenderer>();
            int segments = 10;
            lr.positionCount = segments + 1;
            lr.startWidth = width;
            lr.endWidth = width * 0.4f;
            lr.useWorldSpace = true;
            lr.sharedMaterial = GetColorMaterial(Color.Lerp(color, Color.white, 0.45f), true);
            lr.startColor = Color.white;
            lr.endColor = color;

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 p = Vector3.Lerp(start, end, t);
                if (i > 0 && i < segments)
                {
                    p += UnityEngine.Random.insideUnitSphere * (0.2f + width * 1.4f);
                }
                lr.SetPosition(i, p);
            }

            // Secondary thinner jagged branch for richer stylized look
            var branch = new GameObject("SpellVFX_LightningBranch");
            branch.transform.SetParent(go.transform, false);
            var blr = branch.AddComponent<LineRenderer>();
            blr.positionCount = 6;
            blr.startWidth = width * 0.45f;
            blr.endWidth = width * 0.15f;
            blr.useWorldSpace = true;
            blr.sharedMaterial = lr.sharedMaterial;
            blr.startColor = color;
            blr.endColor = Color.white;
            for (int i = 0; i <= 5; i++)
            {
                float t = i / 5f;
                Vector3 p = Vector3.Lerp(start, end, t) + UnityEngine.Random.insideUnitSphere * (0.35f + width * 1.6f);
                if (i == 0) p = start;
                if (i == 5) p = end;
                blr.SetPosition(i, p);
            }

            UnityEngine.Object.Destroy(go, lifetime);
        }

        public static void SpawnBeamJet(Vector3 start, Vector3 end, Color coreColor, Color mistColor, float width = 0.22f, float lifetime = 0.28f, ElementMatrixConfig cfg = null)
        {
            var go = new GameObject("SpellVFX_BeamJet");
            var lr = go.AddComponent<LineRenderer>();
            int segments = 12;
            lr.positionCount = segments + 1;
            lr.startWidth = width * 0.65f;
            lr.endWidth = width * 1.15f;
            lr.useWorldSpace = true;
            lr.sharedMaterial = GetColorMaterial(Color.Lerp(coreColor, Color.white, 0.30f), true);
            lr.startColor = Color.Lerp(coreColor, Color.white, 0.45f);
            lr.endColor = mistColor;

            Vector3 dir = (end - start);
            float dist = dir.magnitude;
            Vector3 fwd = dist > 0.01f ? dir / dist : Vector3.forward;
            Vector3 perp = Vector3.Cross(fwd, Vector3.up);
            if (perp.sqrMagnitude < 0.01f) perp = Vector3.right;
            perp.Normalize();

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 p = Vector3.Lerp(start, end, t);
                if (i > 0 && i < segments)
                {
                    p += perp * (Mathf.Sin(t * Mathf.PI * 3f) * width * 0.22f);
                }
                lr.SetPosition(i, p);
            }

            // Soft mist / heat trail particles along the beam path
            var psHost = new GameObject("BeamParticles");
            psHost.transform.SetParent(go.transform, false);
            psHost.transform.position = Vector3.Lerp(start, end, 0.5f);
            psHost.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            var ps = psHost.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = lifetime;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.8f, lifetime * 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(width * 1.2f, width * 2.6f);
            main.startColor = new ParticleSystem.MinMaxGradient(coreColor, mistColor);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(Mathf.RoundToInt(dist * 3.5f), 14, 48)) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(width * 0.8f, width * 0.8f, Mathf.Max(0.5f, dist));
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.8f, 1f, 0f));
            var psr = psHost.GetComponent<ParticleSystemRenderer>();
            if (psr != null) psr.sharedMaterial = GetParticleMaterial(cfg);
            ps.Play();

            UnityEngine.Object.Destroy(go, lifetime + 0.55f);
        }

        public static void SpawnRing(Vector3 center, float radius, Color color, float lifetime = 0.4f, ElementMatrixConfig cfg = null)
        {
            var go = new GameObject("SpellVFX_Ring");
            go.transform.position = center + Vector3.up * 0.14f;

            // Pure particle ring burst (NO primitive cylinder disc!)
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = lifetime;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.55f, lifetime * 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.58f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(color, Color.white, 0.4f), color);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(Mathf.RoundToInt(22 + radius * 8), 24, 56)) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = Mathf.Max(0.2f, radius * 0.85f);
            shape.radiusThickness = 0.15f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null) psr.sharedMaterial = GetParticleMaterial(cfg);
            ps.Play();

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = Mathf.Clamp(3.5f + radius * 1.2f, 3.5f, 8.5f);
            light.range = Mathf.Clamp(radius * 3.5f, 4f, 12f);
            go.AddComponent<LightFadeOut>().Init(Mathf.Min(0.32f, lifetime));

            UnityEngine.Object.Destroy(go, lifetime + 0.55f);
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

    public class LightFadeOut : MonoBehaviour
    {
        private Light _light;
        private float _startIntensity;
        private float _duration;
        private float _elapsed;

        public void Init(float duration)
        {
            _light = GetComponent<Light>();
            _startIntensity = _light != null ? _light.intensity : 0f;
            _duration = Mathf.Max(0.05f, duration);
        }

        private void Update()
        {
            if (_light == null) return;
            _elapsed += Time.deltaTime;
            _light.intensity = Mathf.Lerp(_startIntensity, 0f, Mathf.Clamp01(_elapsed / _duration));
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
        private GameObject _hitVfxPrefab;
        private AudioClip _hitSfx;
        private float _sfxVolume = 0.75f;
        private ElementMatrixConfig _cfg;

        public static SpellProjectile Spawn(
            Vector3 origin,
            Vector3 velocity,
            float visualScale,
            float hitRadius,
            float gravity,
            float maxLifetime,
            Color color,
            CombatTarget owner,
            Action<Vector3, CombatTarget> onHit,
            GameObject projectilePrefab = null,
            GameObject hitVfxPrefab = null,
            AudioClip hitSfx = null,
            float sfxVolume = 0.75f,
            ElementMatrixConfig cfg = null)
        {
            GameObject go;
            if (projectilePrefab != null)
            {
                go = UnityEngine.Object.Instantiate(projectilePrefab, origin, Quaternion.LookRotation(velocity.sqrMagnitude > 0.01f ? velocity.normalized : Vector3.forward));
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                SpellVfxHelper.DisableAndDestroyCollider(go);
                go.transform.position = origin;
                go.transform.localScale = Vector3.one * visualScale;
                var r = go.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(color, true);

                // Glowing trail ribbon + particle trail + dynamic light
                var trail = go.AddComponent<TrailRenderer>();
                trail.time = 0.22f;
                trail.startWidth = visualScale * 0.85f;
                trail.endWidth = 0.02f;
                trail.material = SpellVfxHelper.GetColorMaterial(Color.Lerp(color, Color.white, 0.3f), true);

                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = color;
                light.intensity = 2.6f;
                light.range = 5.5f;

                var ptHost = new GameObject("TrailParticles");
                ptHost.transform.SetParent(go.transform, false);
                SpellVfxHelper.SpawnTrailParticles(ptHost, color, Mathf.Max(0.18f, visualScale * 0.75f), 42f, cfg);
            }

            go.name = "SpellProjectile";

            var proj = go.AddComponent<SpellProjectile>();
            proj._velocity = velocity;
            proj._gravity = gravity;
            proj._radius = Mathf.Max(0.15f, hitRadius);
            proj._maxLifetime = maxLifetime;
            proj._color = color;
            proj._owner = owner;
            proj._onHit = onHit;
            proj._hitVfxPrefab = hitVfxPrefab;
            proj._hitSfx = hitSfx;
            proj._sfxVolume = sfxVolume;
            proj._cfg = cfg;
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
                        if (target != null && _owner != null) target.LastAttackerClientId = _owner.OwnerClientId;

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
            Vector3 projDir = _velocity.sqrMagnitude > 0.01f ? _velocity.normalized : transform.forward;
            if (hitTarget != null)
            {
                hitTarget.RecordDeathImpulse(projDir * 18f + Vector3.up * 11f, UnityEngine.Random.onUnitSphere * 14f);
            }
            MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(pos, Mathf.Max(2.4f, _radius * 4.5f), 16f, 11f, 14f);
            MageArena.World.PhysicalProp.ApplyDirectionalImpulse(pos, Mathf.Max(2.2f, _radius * 4.0f), projDir * 145f + Vector3.up * 45f, 14f);
            SpellVfxHelper.SpawnPrefabOrBurst(_hitVfxPrefab, pos, _color, _radius * 2.4f, 0.35f, _cfg);
            if (_hitSfx != null) SpellAudioPlayer.PlayAt(_hitSfx, pos, _sfxVolume);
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
            float ownerGraceSeconds = 0f,
            AudioClip loopSfx = null,
            float sfxVolume = 0.55f)
        {
            var go = new GameObject("SpellHazard_LavaPool");
            go.transform.position = center + Vector3.up * 0.04f;
            Color c = new Color(1f, 0.3f, 0.05f);

            var vfxPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Hazard_133_LavaPool");
            if (vfxPrefab != null)
            {
                var vfx = UnityEngine.Object.Instantiate(vfxPrefab, go.transform, false);
                float scaleFactor = Mathf.Max(0.5f, radius / 2.5f);
                vfx.transform.localScale = Vector3.one * scaleFactor;
            }
            else
            {
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                SpellVfxHelper.DisableAndDestroyCollider(disc);
                disc.transform.SetParent(go.transform, false);
                disc.transform.localScale = new Vector3(radius * 2f, 0.06f, radius * 2f);
                var r = disc.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(c, true);
            }

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.42f, 0.08f);
            light.intensity = 3.2f;
            light.range = radius * 3.2f;

            if (loopSfx != null) SpellAudioPlayer.AttachLoop(go, loopSfx, sfxVolume * 0.65f, radius * 8f);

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
            ElementMatrixConfig cfg,
            AudioClip loopSfx = null,
            float sfxVolume = 0.65f)
        {
            var go = new GameObject("SpellHazard_Whirlpool");
            go.transform.position = center + Vector3.up * 0.12f;
            Color c = new Color(0.25f, 0.65f, 1f);

            var vfxPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Hazard_112_Whirlpool");
            if (vfxPrefab != null)
            {
                var vfx = UnityEngine.Object.Instantiate(vfxPrefab, go.transform, false);
                float scaleFactor = Mathf.Max(0.5f, radius / 3.2f);
                vfx.transform.localScale = Vector3.one * scaleFactor;
            }
            else
            {
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                SpellVfxHelper.DisableAndDestroyCollider(disc);
                disc.transform.SetParent(go.transform, false);
                disc.transform.localScale = new Vector3(radius * 2f, 0.25f, radius * 2f);
                var r = disc.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(c, true);
            }

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.35f, 0.78f, 1f);
            light.intensity = 3.0f;
            light.range = radius * 3f;

            if (loopSfx != null) SpellAudioPlayer.AttachLoop(go, loopSfx, sfxVolume * 0.7f, radius * 8f);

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
            var go = new GameObject("SpellHazard_Tsunami");
            Vector3 flatForward = new Vector3(forward.x, 0f, forward.z);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            go.transform.position = origin + Vector3.up * 0.85f;
            go.transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
            Color c = new Color(0.18f, 0.62f, 0.98f);

            var vfxPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Hazard_111_Tsunami");
            if (vfxPrefab != null)
            {
                var vfx = UnityEngine.Object.Instantiate(vfxPrefab, go.transform, false);
                float widthScale = Mathf.Max(0.7f, radius / 2.6f);
                vfx.transform.localScale = new Vector3(widthScale, 1f, 1f);
            }
            else
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SpellVfxHelper.DisableAndDestroyCollider(box);
                box.transform.SetParent(go.transform, false);
                box.transform.localScale = new Vector3(radius * 2f, 2.2f, 1.4f);
                var r = box.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(c, true);
            }

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.25f, 0.78f, 1f);
            light.intensity = 3.2f;
            light.range = radius * 3.5f;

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
            Collider[] cols = Physics.OverlapBox(transform.position, new Vector3(_radius, 1.4f, 0.9f), transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            foreach (var col in cols)
            {
                var target = col.GetComponentInParent<CombatTarget>();
                if (target == null) continue;
                bool isOwner = target == _owner;
                if (isOwner && (!_affectOwner || _ownerGraceTimer > 0f)) continue;
                if (!isOwner && _owner != null) target.LastAttackerClientId = _owner.OwnerClientId;
                if (!_enteredTargets.Add(target)) continue;

                target.Model.RemoveBurning(true, _cfg);
                target.RecordDeathImpulse(transform.forward * 22f + Vector3.up * 13f, UnityEngine.Random.onUnitSphere * 14f);
                float dmg = isOwner ? _dps * _ownerDamageMultiplier : _dps;
                target.Model.DealDamage(dmg, isOwner, _cfg, _cfg.waterColor, "TSUNAMI");
            }
            MageArena.Visuals.MageRagdollCorpse.ApplyDirectionalImpulseToCorpses(transform.position, _radius + 1.0f, transform.forward * 16f + Vector3.up * 9f, 12f);
            MageArena.World.PhysicalProp.ApplyDirectionalImpulse(transform.position, _radius + 1.2f, transform.forward * 165f + Vector3.up * 65f, 16f);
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
                if (!isOwner && _owner != null) target.LastAttackerClientId = _owner.OwnerClientId;

                if (_kind == HazardKind.LavaPool)
                {
                    if (Mathf.Abs(target.transform.position.y - transform.position.y) > 1.25f) continue;

                    float dmg = _dps * stepSeconds * (isOwner ? _ownerDamageMultiplier : 1f);
                    target.Model.RemoveWet();
                    target.Model.ApplyExternalSlow(_slowPercent, _tickInterval + 0.25f);
                    target.Model.ApplyBurning(_cfg.burningDefaultDps, _cfg.burningDefaultDuration, 1, isOwner);
                    target.RecordDeathImpulse(Vector3.up * 12f + UnityEngine.Random.onUnitSphere * 6f, UnityEngine.Random.onUnitSphere * 12f);
                    target.Model.DealDamage(dmg, isOwner, _cfg, _color, "LAVA");
                }
                else if (_kind == HazardKind.ElectricWhirlpool)
                {
                    float dmg = _dps * stepSeconds * (isOwner ? _ownerDamageMultiplier : 1f);
                    if (_enteredTargets.Add(target) && !isOwner && target.Model.HasWet && _stunWetDuration > 0f)
                    {
                        target.ApplyStun(_stunWetDuration);
                    }
                    target.Model.RemoveBurning(true, _cfg);
                    target.Model.ApplyWet(_cfg.wetDefaultDuration, 0);
                    target.RecordDeathImpulse(Vector3.up * 17f + UnityEngine.Random.onUnitSphere * 10f, UnityEngine.Random.onUnitSphere * 18f);
                    target.Model.DealDamage(dmg, isOwner, _cfg, _cfg.stormColor, "VORTEX");
                }
            }
            if (_kind == HazardKind.ElectricWhirlpool)
            {
                MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(transform.position, _radius + 1.0f, 5f, 9f, 16f);
                MageArena.World.PhysicalProp.ApplyAreaImpulse(transform.position, _radius + 1.2f, -95f, 75f, 22f);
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
        private readonly HashSet<CombatTarget> _trappedTargets = new HashSet<CombatTarget>();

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
            ElementMatrixConfig cfg,
            AudioClip loopSfx = null,
            float sfxVolume = 0.7f)
        {
            var root = new GameObject("Spell_FireTornado");
            root.transform.position = origin;

            var vfxPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Hazard_223_FireTornado");
            if (vfxPrefab != null)
            {
                var vfx = UnityEngine.Object.Instantiate(vfxPrefab, root.transform, false);
                float scaleFactor = Mathf.Max(0.6f, radius / 2.5f);
                vfx.transform.localScale = Vector3.one * scaleFactor;
            }
            else
            {
                var ptGo = new GameObject("TornadoSparks");
                ptGo.transform.SetParent(root.transform, false);
                ptGo.transform.localPosition = Vector3.up * 1.6f;
                SpellVfxHelper.SpawnTrailParticles(ptGo, new Color(1f, 0.65f, 0.2f), 0.45f, 50f, cfg);
            }

            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.15f);
            light.intensity = 4.2f;
            light.range = radius * 4.2f;

            if (loopSfx != null) SpellAudioPlayer.AttachLoop(root, loopSfx, sfxVolume * 0.75f, 30f);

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
                if (!isOwner && _owner != null) target.LastAttackerClientId = _owner.OwnerClientId;

                Vector3 toCenter = transform.position - target.transform.position;
                toCenter.y = 0f;
                target.ApplyPull(toCenter.normalized * _pullForce);

                if (_trappedTargets.Add(target))
                {
                    target.ApplyTornadoTrap(transform.position, liftHeight: 4.8f, holdDuration: 2.0f);
                }

                if (doTick)
                {
                    target.ApplyStun(0.4f);
                    Vector3 outDir = -toCenter;
                    if (outDir.sqrMagnitude < 0.01f) outDir = UnityEngine.Random.onUnitSphere;
                    outDir.y = 0f;
                    target.RecordDeathImpulse(outDir.normalized * 8f + Vector3.up * 28f, UnityEngine.Random.onUnitSphere * 24f);
                    float tickDmg = (_totalDamage / _duration) * tickDt * (isOwner ? _ownerDamageMultiplier : 1f);
                    target.Model.DealDamage(tickDmg, isOwner, _cfg, _cfg.flameColor, "TORNADO");
                    target.Model.ApplyBurning(_burnDps, _burnDuration, 1, isOwner);
                }
            }

            if (doTick)
            {
                // Continuously rocket & spin any dead ragdoll corpses caught inside the Fire Tornado!
                MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(transform.position, _radius + 1.5f, 7f, 16f, 22f);
                MageArena.World.PhysicalProp.ApplyAreaImpulse(transform.position, _radius + 1.6f, 70f, 160f, 26f);
            }

            if (finished)
            {
                Destroy(gameObject);
            }
        }
    }

    public class SpellWaterPlatform : MonoBehaviour
    {
        public static void Spawn(Vector3 position, float radius, float duration, Color color, ElementMatrixConfig cfg = null)
        {
            var go = new GameObject("Spell_WaterPlatform");
            go.layer = 0;
            go.transform.position = position - Vector3.up * 0.12f;

            // Clean invisible solid cylinder collider so player stands securely on top
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(radius * 1.85f, 0.22f, radius * 1.85f);

            var vfxPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Rmb_111_WaterPlatform");
            if (vfxPrefab != null)
            {
                var vfx = UnityEngine.Object.Instantiate(vfxPrefab, go.transform, false);
                float scaleFactor = Mathf.Max(0.6f, radius / 2.2f);
                vfx.transform.localScale = Vector3.one * scaleFactor;
            }
            else
            {
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                SpellVfxHelper.DisableAndDestroyCollider(disc);
                disc.transform.SetParent(go.transform, false);
                disc.transform.localScale = new Vector3(radius * 2f, 0.12f, radius * 2f);
                var r = disc.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = SpellVfxHelper.GetColorMaterial(color, true);
            }

            UnityEngine.Object.Destroy(go, duration);
        }
    }

    public class SelfTornadoVfxFollower : MonoBehaviour
    {
        private Transform _target;
        private float _baseGroundY;
        private float _remaining;

        public void Init(Transform target, float baseGroundY, float duration)
        {
            _target = target;
            _baseGroundY = baseGroundY;
            _remaining = Mathf.Max(0.25f, duration);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _remaining -= dt;
            if (_target != null)
            {
                Vector3 p = _target.position;
                // Keep tornado anchored right underneath the rising caster's feet & XZ
                float y = Mathf.Min(_baseGroundY, p.y);
                transform.position = new Vector3(p.x, y, p.z);
            }
            transform.Rotate(Vector3.up, 420f * dt, Space.World);
            if (_remaining <= 0f)
            {
                Destroy(gameObject);
            }
        }
    }
}
