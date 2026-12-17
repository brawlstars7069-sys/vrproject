using UnityEngine;
using MageArena.Combat;
using MageArena.Magic;

namespace MageArena.Visuals
{
    /// <summary>
    /// Animates live jagged 3D lightning arcs crackling across an electrified character's body.
    /// Attached to VFX_Status_Electrified.prefab so 3rd-person Electrified looks truly electric & dynamic!
    /// </summary>
    public class StatusLightningArcRig : MonoBehaviour
    {
        private LineRenderer[] _arcs;
        private float _reseedTimer;
        private const int PointsPerArc = 7;

        private void Awake()
        {
            _arcs = GetComponentsInChildren<LineRenderer>(true);
        }

        private void OnEnable()
        {
            _reseedTimer = 0f;
            ReseedArcs();
        }

        private void Update()
        {
            _reseedTimer -= Time.deltaTime;
            if (_reseedTimer <= 0f)
            {
                _reseedTimer = Random.Range(0.055f, 0.11f);
                ReseedArcs();
            }
        }

        private void ReseedArcs()
        {
            if (_arcs == null) return;
            for (int a = 0; a < _arcs.Length; a++)
            {
                var lr = _arcs[a];
                if (lr == null) continue;
                lr.positionCount = PointsPerArc;

                // Pick random start & end points along the character's torso/shoulders/arms/robe silhouette
                float ang0 = Random.Range(0f, Mathf.PI * 2f);
                float ang1 = ang0 + Random.Range(1.2f, 3.2f);
                float y0 = Random.Range(-0.55f, 0.65f);
                float y1 = Random.Range(-0.55f, 0.72f);
                float r0 = Random.Range(0.24f, 0.38f);
                float r1 = Random.Range(0.24f, 0.40f);

                Vector3 p0 = new Vector3(Mathf.Cos(ang0) * r0, y0, Mathf.Sin(ang0) * r0);
                Vector3 p1 = new Vector3(Mathf.Cos(ang1) * r1, y1, Mathf.Sin(ang1) * r1);

                for (int i = 0; i < PointsPerArc; i++)
                {
                    float t = i / (float)(PointsPerArc - 1);
                    Vector3 basePt = Vector3.Lerp(p0, p1, t);
                    // Wrap slightly outside the torso cylinder + jagged electric offset
                    float jAmp = Mathf.Sin(t * Mathf.PI) * 0.14f;
                    Vector3 radial = new Vector3(basePt.x, 0f, basePt.z);
                    if (radial.sqrMagnitude < 0.02f) radial = Vector3.forward;
                    radial = radial.normalized * Mathf.Max(radial.magnitude, 0.28f);
                    Vector3 pt = new Vector3(radial.x, basePt.y, radial.z) + Random.insideUnitSphere * jAmp;
                    lr.SetPosition(i, pt);
                }
            }
        }
    }

    /// <summary>
    /// 3rd-person character status VFX controller using custom multi-layered URP prefabs:
    /// - Wet: glossy damp robe sheen + realistic falling water droplets + subtle mist + floor drip ripples
    /// - Electrified: crackling 3D jagged lightning arcs + orbiting electric sparks + static glow light
    /// - Burning: turbulent flames licking along the robe + rising embers + ash smoke + warm flickering fire light
    /// </summary>
    public class StatusBodyVfxController : MonoBehaviour
    {
        private CombatTarget _target;
        private MageVisualSync _visualSync;

        private GameObject _wetVfxRoot;
        private GameObject _burnVfxRoot;
        private GameObject _elecVfxRoot;
        private ParticleSystem[] _wetPs;
        private ParticleSystem[] _burnPs;
        private ParticleSystem[] _elecPs;
        private Light _statusLight;

        private Renderer[] _robeRenderers;
        private MaterialPropertyBlock _mpb;
        private PrimaryStatusType _currentParticlesStatus = PrimaryStatusType.None;
        private float _wetSheenBlend;

        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _target = GetComponent<CombatTarget>();
            _visualSync = GetComponentInChildren<MageVisualSync>(true);
            _mpb = new MaterialPropertyBlock();
            _robeRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            BuildBodyVfx();
        }

        private void BuildBodyVfx()
        {
            var root = new GameObject("StatusBodyVFX");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(0f, 0.95f, 0f);

            _wetVfxRoot = SpawnStatusPrefab("VFX/Status/VFX_Status_Wet", root.transform, out _wetPs);
            _burnVfxRoot = SpawnStatusPrefab("VFX/Status/VFX_Status_Burning", root.transform, out _burnPs);
            _elecVfxRoot = SpawnStatusPrefab("VFX/Status/VFX_Status_Electrified", root.transform, out _elecPs);

            var lightGo = new GameObject("StatusBodyLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.20f, 0f);
            _statusLight = lightGo.AddComponent<Light>();
            _statusLight.type = LightType.Point;
            _statusLight.range = 6.8f;
            _statusLight.intensity = 0f;
            _statusLight.shadows = LightShadows.None;
            _statusLight.enabled = false;
        }

        private static GameObject SpawnStatusPrefab(string resPath, Transform parent, out ParticleSystem[] systems)
        {
            var prefab = Resources.Load<GameObject>(resPath);
            if (prefab == null)
            {
                systems = System.Array.Empty<ParticleSystem>();
                return null;
            }
            var inst = Instantiate(prefab, parent, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            systems = inst.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var ps in systems)
            {
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            inst.SetActive(false);
            return inst;
        }

        private void Update()
        {
            PrimaryStatusType next = PrimaryStatusType.None;
            if (_target != null && _target.Model != null && _target.Model.CurrentHp > 0f)
            {
                next = _target.Model.PrimaryStatus;
            }

            // Hide 3P body particles ONLY when viewing self in 1st-person (so they never block the camera),
            // while keeping the warm burning light visible on nearby walls!
            bool isLocalFirstPerson = _visualSync != null && !_visualSync.IsRemoteProxy && !_visualSync.IsThirdPerson;
            PrimaryStatusType visualStatus = isLocalFirstPerson ? PrimaryStatusType.None : next;

            if (visualStatus != _currentParticlesStatus)
            {
                _currentParticlesStatus = visualStatus;
                ToggleVfx(_wetVfxRoot, _wetPs, visualStatus == PrimaryStatusType.Wet);
                ToggleVfx(_burnVfxRoot, _burnPs, visualStatus == PrimaryStatusType.Burning);
                ToggleVfx(_elecVfxRoot, _elecPs, visualStatus == PrimaryStatusType.Electrified);
            }

            // Realistic damp wet sheen on the mage's robe when Wet
            float targetWet = (next == PrimaryStatusType.Wet) ? 1f : 0f;
            if (!Mathf.Approximately(_wetSheenBlend, targetWet))
            {
                _wetSheenBlend = Mathf.MoveTowards(_wetSheenBlend, targetWet, Time.deltaTime * 3.5f);
                ApplyWetSheen(_wetSheenBlend);
            }

            // Dynamic flickering light when Burning (or subtle electric pulse when Electrified)
            if (_statusLight != null)
            {
                if (next == PrimaryStatusType.Burning)
                {
                    _statusLight.enabled = true;
                    _statusLight.color = new Color(1.0f, 0.44f, 0.10f);
                    float flicker = Mathf.Sin(Time.time * 17f) * 0.40f + Mathf.Sin(Time.time * 28f) * 0.25f;
                    _statusLight.intensity = 3.2f + flicker;
                    _statusLight.range = 7.0f;
                }
                else if (next == PrimaryStatusType.Electrified)
                {
                    _statusLight.enabled = true;
                    _statusLight.color = new Color(0.65f, 0.42f, 1.0f);
                    _statusLight.intensity = (Mathf.Sin(Time.time * 36f) > 0.25f) ? 2.4f : 0.65f;
                    _statusLight.range = 5.0f;
                }
                else if (_statusLight.enabled)
                {
                    _statusLight.enabled = false;
                }
            }
        }

        private void ApplyWetSheen(float blend)
        {
            if (_robeRenderers == null) return;
            for (int i = 0; i < _robeRenderers.Length; i++)
            {
                var r = _robeRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                if (blend > 0.01f)
                {
                    _mpb.SetFloat(SmoothnessId, Mathf.Lerp(0.14f, 0.72f, blend));
                }
                else
                {
                    _mpb.Clear();
                }
                r.SetPropertyBlock(_mpb);
            }
        }

        private static void ToggleVfx(GameObject root, ParticleSystem[] systems, bool active)
        {
            if (root == null) return;
            if (active)
            {
                if (!root.activeSelf) root.SetActive(true);
                if (systems != null)
                {
                    foreach (var ps in systems)
                    {
                        if (ps != null && !ps.isPlaying) ps.Play();
                    }
                }
            }
            else if (root.activeSelf)
            {
                if (systems != null)
                {
                    foreach (var ps in systems)
                    {
                        if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }
                }
                root.SetActive(false);
            }
        }
    }
}
