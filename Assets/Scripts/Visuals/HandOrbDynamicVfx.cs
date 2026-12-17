using System.Collections.Generic;
using UnityEngine;

namespace MageArena.Visuals
{
    public enum HandOrbKind
    {
        Storm,
        Water,
        Flame
    }

    /// <summary>
    /// Animates the sculpted 3D filaments, wave crests, floating droplets, flame tongues, and orbiting
    /// particles on each hand-cast Element Orb so every sphere feels dynamically alive rather than rigid!
    /// </summary>
    public class HandOrbDynamicVfx : MonoBehaviour
    {
        [SerializeField] private HandOrbKind kind = HandOrbKind.Water;

        private Transform _core;
        private readonly List<Transform> _satellites = new List<Transform>();
        private readonly List<Vector3> _basePositions = new List<Vector3>();
        private readonly List<Quaternion> _baseRotations = new List<Quaternion>();
        private readonly List<Vector3> _baseScales = new List<Vector3>();
        private readonly List<float> _phases = new List<float>();
        private readonly List<float> _snapTimers = new List<float>();

        private ParticleSystem[] _particles;
        private bool _initialized;

        public void Configure(HandOrbKind orbKind)
        {
            kind = orbKind;
        }

        public void BindSimulationSpace(Transform customSpace)
        {
            if (_particles == null) _particles = GetComponentsInChildren<ParticleSystem>(true);
            if (_particles == null || customSpace == null) return;
            foreach (var ps in _particles)
            {
                if (ps == null) continue;
                // Keep OrbAura centered on the orb itself; let element sparks/embers/droplets trail in palm-ring space!
                if (ps.gameObject.name.Contains("Aura")) continue;
                var main = ps.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
                main.customSimulationSpace = customSpace;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _particles = GetComponentsInChildren<ParticleSystem>(true);
            var meshRoot = transform.Find("OrbMesh");
            if (meshRoot == null) return;

            for (int i = 0; i < meshRoot.childCount; i++)
            {
                Transform c = meshRoot.GetChild(i);
                if (c.name.Contains("Core"))
                {
                    _core = c;
                    continue;
                }
                _satellites.Add(c);
                _basePositions.Add(c.localPosition);
                _baseRotations.Add(c.localRotation);
                _baseScales.Add(c.localScale);
                _phases.Add(Random.Range(0f, Mathf.PI * 2f));
                _snapTimers.Add(Random.Range(0f, 0.08f));
            }
        }

        private void Update()
        {
            EnsureInitialized();
            float t = Time.time;
            float dt = Time.deltaTime;

            // Core spins organically on its own axis
            if (_core != null)
            {
                float coreSpeed = kind == HandOrbKind.Storm ? 140f : (kind == HandOrbKind.Flame ? 95f : 65f);
                _core.localRotation = Quaternion.Euler(t * (coreSpeed * 0.55f), t * coreSpeed, t * (coreSpeed * 0.35f));
                float breathe = 1f + Mathf.Sin(t * (kind == HandOrbKind.Flame ? 9f : 5.5f)) * 0.055f;
                _core.localScale = Vector3.one * breathe;
            }

            // Animate each satellite piece independently according to its element!
            for (int i = 0; i < _satellites.Count; i++)
            {
                Transform sat = _satellites[i];
                if (sat == null) continue;
                float ph = _phases[i];

                if (kind == HandOrbKind.Storm)
                {
                    // Jagged lightning arcs snap to fresh crackling angles & flicker rapidly!
                    _snapTimers[i] -= dt;
                    if (_snapTimers[i] <= 0f)
                    {
                        _snapTimers[i] = Random.Range(0.045f, 0.11f);
                        sat.localRotation = Random.rotation;
                        bool visible = Random.value > 0.18f;
                        float s = visible ? Random.Range(0.86f, 1.18f) : 0.01f;
                        sat.localScale = _baseScales[i] * s;
                    }
                }
                else if (kind == HandOrbKind.Water)
                {
                    if (sat.name.Contains("Drop"))
                    {
                        // Orbiting liquid droplets bob & weave independently around the sphere
                        float orbitAng = t * (1.6f + (i % 3) * 0.55f) + ph;
                        Vector3 bp = _basePositions[i];
                        float r = new Vector2(bp.x, bp.z).magnitude;
                        if (r < 0.25f) r = 0.62f;
                        float yWave = Mathf.Sin(t * 3.8f + ph) * 0.14f;
                        sat.localPosition = new Vector3(Mathf.Cos(orbitAng) * r, bp.y * 0.65f + yWave, Mathf.Sin(orbitAng) * r);
                        float dropPulse = 0.82f + Mathf.Sin(t * 5.2f + ph) * 0.24f;
                        sat.localScale = _baseScales[i] * dropPulse;
                    }
                    else
                    {
                        // Graceful fluid water crests counter-rotating on tilted orbital planes
                        float dir = (i % 2 == 0) ? 1f : -1f;
                        float speed = 95f + i * 38f;
                        sat.localRotation = _baseRotations[i] * Quaternion.Euler(
                            Mathf.Sin(t * 2.2f + ph) * 18f,
                            t * speed * dir,
                            Mathf.Cos(t * 1.9f + ph) * 14f);
                        float swell = 0.94f + Mathf.Sin(t * 4.0f + ph) * 0.08f;
                        sat.localScale = _baseScales[i] * swell;
                    }
                }
                else // Flame
                {
                    // Dancing solar flame tongues curling, fluttering & pulsing outward!
                    float swirl = t * (135f + i * 24f) * ((i % 2 == 0) ? 1f : -1f);
                    float flutterX = Mathf.Sin(t * 11f + ph) * 14f;
                    float flutterZ = Mathf.Cos(t * 9.5f + ph * 1.3f) * 14f;
                    sat.localRotation = _baseRotations[i] * Quaternion.Euler(flutterX, swirl, flutterZ);
                    float flameFlick = 0.78f + Mathf.Sin(t * 14f + ph) * 0.18f + Mathf.Sin(t * 23f + ph) * 0.10f;
                    sat.localScale = _baseScales[i] * flameFlick;
                }
            }
        }
    }
}
