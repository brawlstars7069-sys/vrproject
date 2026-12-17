using UnityEngine;
using UnityEngine.UI;
using Unity.Scripting.LifecycleManagement;
using MageArena.Combat;
using MageArena.Magic;

namespace MageArena.UI
{
    /// <summary>
    /// 1st-person screen-edge status effect overlay:
    /// - Wet: cool blue edge glow + realistic glossy water droplets sliding down the left & right edges
    /// - Burning: warm flickering crimson-orange edge glow + rising embers along the sides
    /// - Electrified: crackling violet-cyan edge glow + flashing electric sparks along the sides
    /// Automatically finds the active local player's CombatTarget in both singleplayer and multiplayer.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class StatusScreenOverlayUI : MonoBehaviour
    {
        private static StatusScreenOverlayUI _instance;

        private Canvas _canvas;
        private Image _vignetteImage;
        private RectTransform _effectsRoot;

        private Sprite _vignetteSprite;
        private Sprite _dropletSprite;
        private Sprite _emberSprite;
        private Sprite _arcSprite;

        private struct EdgeParticle
        {
            public RectTransform Rect;
            public Image Img;
            public float Side;      // -1 left, +1 right
            public float XNorm;     // distance from edge in px
            public float YPos;      // vertical pos in reference 1080p space (-540..540)
            public float Speed;
            public float WobblePhase;
            public float BaseScale;
            public float Life;
        }

        private const int ParticleCount = 24;
        private readonly EdgeParticle[] _particles = new EdgeParticle[ParticleCount];

        private CombatTarget _localTarget;
        private float _searchTimer;
        private float _wetAlpha;
        private float _burnAlpha;
        private float _elecAlpha;
        private float _scaldAlpha;
        private PrimaryStatusType _lastMode = PrimaryStatusType.None;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("StatusScreenOverlayUI");
            _instance = go.AddComponent<StatusScreenOverlayUI>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            BuildOverlay();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void BuildOverlay()
        {
            _vignetteSprite = CreateEdgeVignetteSprite(256);
            _dropletSprite = CreateWaterDropletSprite(64);
            _emberSprite = CreateSoftGlowSprite(48);
            _arcSprite = CreateElectricArcSprite(64);

            _canvas = MenuUiFactory.CreateOverlayCanvas("StatusOverlayCanvas", 5);
            _canvas.transform.SetParent(transform, false);
            var raycaster = _canvas.GetComponent<GraphicRaycaster>();
            if (raycaster != null) raycaster.enabled = false;

            var vigGo = new GameObject("EdgeVignette", typeof(RectTransform), typeof(Image));
            vigGo.transform.SetParent(_canvas.transform, false);
            var vRt = vigGo.GetComponent<RectTransform>();
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = Vector2.zero;
            vRt.offsetMax = Vector2.zero;
            _vignetteImage = vigGo.GetComponent<Image>();
            _vignetteImage.sprite = _vignetteSprite;
            _vignetteImage.color = new Color(1f, 1f, 1f, 0f);
            _vignetteImage.raycastTarget = false;

            var rootGo = new GameObject("EdgeParticles", typeof(RectTransform));
            rootGo.transform.SetParent(_canvas.transform, false);
            _effectsRoot = rootGo.GetComponent<RectTransform>();
            _effectsRoot.anchorMin = Vector2.zero;
            _effectsRoot.anchorMax = Vector2.one;
            _effectsRoot.offsetMin = Vector2.zero;
            _effectsRoot.offsetMax = Vector2.zero;

            for (int i = 0; i < ParticleCount; i++)
            {
                var pGo = new GameObject($"EdgeP_{i}", typeof(RectTransform), typeof(Image));
                pGo.transform.SetParent(_effectsRoot, false);
                var rt = pGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                var img = pGo.GetComponent<Image>();
                img.raycastTarget = false;
                img.color = new Color(1f, 1f, 1f, 0f);

                _particles[i] = new EdgeParticle
                {
                    Rect = rt,
                    Img = img,
                    Side = (i % 2 == 0) ? -1f : 1f,
                    XNorm = Random.Range(24f, 185f),
                    YPos = Random.Range(-500f, 500f),
                    Speed = Random.Range(65f, 165f),
                    WobblePhase = Random.Range(0f, Mathf.PI * 2f),
                    BaseScale = Random.Range(0.65f, 1.35f),
                    Life = Random.Range(0f, 1f)
                };
            }
        }

        private void Update()
        {
            FindLocalTargetIfNeeded();

            PrimaryStatusType status = PrimaryStatusType.None;
            bool hasScald = false;
            if (_localTarget != null && _localTarget.Model != null && _localTarget.Model.CurrentHp > 0f)
            {
                status = _localTarget.Model.PrimaryStatus;
                hasScald = _localTarget.Model.HasScald;
            }

            float dt = Time.unscaledDeltaTime;
            _wetAlpha = Mathf.MoveTowards(_wetAlpha, status == PrimaryStatusType.Wet ? 1f : 0f, dt * 3.2f);
            _burnAlpha = Mathf.MoveTowards(_burnAlpha, status == PrimaryStatusType.Burning ? 1f : 0f, dt * 3.8f);
            _elecAlpha = Mathf.MoveTowards(_elecAlpha, status == PrimaryStatusType.Electrified ? 1f : 0f, dt * 4.5f);
            _scaldAlpha = Mathf.MoveTowards(_scaldAlpha, (status == PrimaryStatusType.None && hasScald) ? 1f : 0f, dt * 3.0f);

            float maxAlpha = Mathf.Max(_wetAlpha, Mathf.Max(_burnAlpha, Mathf.Max(_elecAlpha, _scaldAlpha)));
            if (maxAlpha <= 0.002f)
            {
                if (_vignetteImage != null && _vignetteImage.color.a > 0f)
                {
                    _vignetteImage.color = new Color(1f, 1f, 1f, 0f);
                }
                if (_effectsRoot != null && _effectsRoot.gameObject.activeSelf)
                {
                    _effectsRoot.gameObject.SetActive(false);
                }
                return;
            }

            if (_effectsRoot != null && !_effectsRoot.gameObject.activeSelf)
            {
                _effectsRoot.gameObject.SetActive(true);
            }

            // Pick dominant status for particle rendering
            PrimaryStatusType dominant = PrimaryStatusType.None;
            if (_burnAlpha >= _wetAlpha && _burnAlpha >= _elecAlpha && _burnAlpha > 0.01f) dominant = PrimaryStatusType.Burning;
            else if (_elecAlpha >= _wetAlpha && _elecAlpha > 0.01f) dominant = PrimaryStatusType.Electrified;
            else if (_wetAlpha > 0.01f) dominant = PrimaryStatusType.Wet;

            // Update vignette tint & subtle organic pulse
            if (_vignetteImage != null)
            {
                float t = Time.unscaledTime;
                Color vigColor = Color.clear;
                if (dominant == PrimaryStatusType.Wet)
                {
                    float pulse = 0.88f + Mathf.Sin(t * 2.2f) * 0.12f;
                    vigColor = new Color(0.24f, 0.72f, 1.0f, _wetAlpha * 0.18f * pulse);
                }
                else if (dominant == PrimaryStatusType.Burning)
                {
                    float flicker = 0.84f + Mathf.Sin(t * 14f) * 0.09f + Mathf.Sin(t * 23f) * 0.07f;
                    vigColor = new Color(1.0f, 0.34f, 0.08f, _burnAlpha * 0.22f * flicker);
                }
                else if (dominant == PrimaryStatusType.Electrified)
                {
                    float zap = (Mathf.Sin(t * 38f) > 0.35f) ? 1.0f : 0.65f;
                    vigColor = new Color(0.62f, 0.36f, 1.0f, _elecAlpha * 0.20f * zap);
                }
                else if (_scaldAlpha > 0.01f)
                {
                    vigColor = new Color(0.95f, 0.68f, 0.45f, _scaldAlpha * 0.14f);
                }
                _vignetteImage.color = vigColor;
            }

            if (dominant != _lastMode)
            {
                _lastMode = dominant;
                ReconfigureParticlesFor(dominant);
            }

            UpdateEdgeParticles(dominant, dt);
        }

        private void ReconfigureParticlesFor(PrimaryStatusType mode)
        {
            for (int i = 0; i < ParticleCount; i++)
            {
                var p = _particles[i];
                if (mode == PrimaryStatusType.Wet)
                {
                    p.Img.sprite = _dropletSprite;
                    p.Rect.sizeDelta = new Vector2(18f, 30f) * p.BaseScale;
                    p.Rect.localRotation = Quaternion.identity;
                }
                else if (mode == PrimaryStatusType.Burning)
                {
                    p.Img.sprite = _emberSprite;
                    p.Rect.sizeDelta = new Vector2(14f, 20f) * p.BaseScale;
                    p.Rect.localRotation = Quaternion.identity;
                }
                else if (mode == PrimaryStatusType.Electrified)
                {
                    p.Img.sprite = _arcSprite;
                    p.Rect.sizeDelta = new Vector2(46f, 76f) * p.BaseScale;
                }
                _particles[i] = p;
            }
        }

        private void UpdateEdgeParticles(PrimaryStatusType mode, float dt)
        {
            float halfW = 960f;
            float t = Time.unscaledTime;

            for (int i = 0; i < ParticleCount; i++)
            {
                var p = _particles[i];
                if (mode == PrimaryStatusType.Wet)
                {
                    // Realistic water droplets sliding downward along left/right edges with subtle acceleration
                    p.YPos -= p.Speed * (0.65f + 0.55f * Mathf.Abs(Mathf.Sin(t * 0.9f + p.WobblePhase))) * dt;
                    if (p.YPos < -560f)
                    {
                        p.YPos = Random.Range(420f, 560f);
                        p.XNorm = Random.Range(18f, 175f);
                        p.Speed = Random.Range(70f, 180f);
                    }
                    float wobbleX = Mathf.Sin(p.YPos * 0.025f + p.WobblePhase) * 3.5f;
                    float x = p.Side * (halfW - p.XNorm) + wobbleX;
                    p.Rect.anchoredPosition = new Vector2(x, p.YPos);
                    float edgeFade = Mathf.Clamp01(1f - Mathf.Abs(p.YPos) / 545f);
                    p.Img.color = new Color(0.76f, 0.94f, 1.0f, _wetAlpha * 0.72f * Mathf.Max(0.25f, edgeFade));
                }
                else if (mode == PrimaryStatusType.Burning)
                {
                    // Glowing fire embers rising along both edges
                    p.YPos += (p.Speed * 1.45f) * dt;
                    if (p.YPos > 560f)
                    {
                        p.YPos = Random.Range(-560f, -380f);
                        p.XNorm = Random.Range(16f, 195f);
                        p.Speed = Random.Range(110f, 240f);
                    }
                    float sway = Mathf.Sin(t * 4.5f + p.WobblePhase) * 14f;
                    float x = p.Side * (halfW - p.XNorm) + sway;
                    p.Rect.anchoredPosition = new Vector2(x, p.YPos);
                    float flick = 0.65f + 0.35f * Mathf.Sin(t * 16f + p.WobblePhase);
                    p.Img.color = new Color(1.0f, Random.Range(0.45f, 0.78f), 0.16f, _burnAlpha * 0.82f * flick);
                }
                else if (mode == PrimaryStatusType.Electrified)
                {
                    // Snappy intermittent electric arcs flashing along screen borders
                    p.Life -= dt * 5.2f;
                    if (p.Life <= 0f)
                    {
                        p.Life = Random.Range(0.35f, 1.0f);
                        p.YPos = Random.Range(-470f, 470f);
                        p.XNorm = Random.Range(18f, 145f);
                        p.Rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-35f, 35f));
                    }
                    float x = p.Side * (halfW - p.XNorm);
                    p.Rect.anchoredPosition = new Vector2(x, p.YPos);
                    float flash = p.Life > 0.55f ? 0.85f : 0.12f;
                    p.Img.color = new Color(0.76f, 0.62f, 1.0f, _elecAlpha * flash);
                }
                else
                {
                    p.Img.color = new Color(1f, 1f, 1f, 0f);
                }
                _particles[i] = p;
            }
        }

        private void FindLocalTargetIfNeeded()
        {
            if (_localTarget != null && _localTarget.gameObject.activeInHierarchy) return;
            _searchTimer -= Time.unscaledDeltaTime;
            if (_searchTimer > 0f) return;
            _searchTimer = 0.5f;

            // Prefer multiplayer local owner if in a network session
            var netMgr = Unity.Netcode.NetworkManager.Singleton;
            if (netMgr != null && netMgr.IsListening && netMgr.LocalClient != null && netMgr.LocalClient.PlayerObject != null)
            {
                _localTarget = netMgr.LocalClient.PlayerObject.GetComponent<CombatTarget>();
                if (_localTarget != null) return;
            }

            foreach (var ct in FindObjectsByType<CombatTarget>())
            {
                if (ct != null && ct.IsPlayer && ct.gameObject.activeInHierarchy)
                {
                    _localTarget = ct;
                    break;
                }
            }
        }

        private static Sprite CreateEdgeVignetteSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    // Keep center 100% clear and confine glow softly to outer screen border
                    float sideDist = Mathf.Abs(nx);
                    float topBotDist = Mathf.Abs(ny);
                    float d = Mathf.Sqrt(nx * nx * 0.94f + ny * ny * 0.50f);
                    float edge = Mathf.Clamp01((d - 0.68f) / 0.32f);
                    float alpha = Mathf.Pow(edge, 1.85f);
                    alpha = Mathf.Max(alpha, Mathf.Pow(Mathf.Clamp01((sideDist - 0.80f) / 0.20f), 2.0f) * 0.72f);
                    alpha = Mathf.Max(alpha, Mathf.Pow(Mathf.Clamp01((topBotDist - 0.88f) / 0.12f), 2.2f) * 0.30f);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateWaterDropletSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f; // -1 bottom, +1 top
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    // Teardrop profile: wider bulb at bottom (ny < 0), tapered tip toward top (ny > 0)
                    float widthFactor = Mathf.Lerp(0.68f, 0.08f, Mathf.Clamp01((ny + 0.55f) / 1.45f));
                    float ex = nx / Mathf.Max(0.05f, widthFactor);
                    float ey = (ny + 0.12f) / 0.84f;
                    float dist = Mathf.Sqrt(ex * ex + ey * ey);
                    if (dist >= 1.0f)
                    {
                        px[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    float edgeSoft = Mathf.Clamp01((1.0f - dist) * 5.0f);
                    // Glossy rim + specular highlight dot near upper-left of bulb
                    float rim = Mathf.Pow(dist, 2.2f) * 0.65f + 0.22f;
                    float specDist = Mathf.Sqrt(Mathf.Pow(nx + 0.18f, 2f) + Mathf.Pow(ny + 0.18f, 2f));
                    float spec = Mathf.Clamp01(1f - specDist / 0.24f);
                    float bright = Mathf.Clamp01(0.72f + spec * 0.65f + rim * 0.25f);
                    float alpha = Mathf.Clamp01((rim + spec * 0.85f) * edgeSoft);
                    byte c = (byte)Mathf.RoundToInt(bright * 255f);
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    px[y * size + x] = new Color32(c, c, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateSoftGlowSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.9f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateElectricArcSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            // Zigzag bolt running vertically through center
            float[] zigX = { 0.50f, 0.34f, 0.64f, 0.38f, 0.60f, 0.46f };
            for (int y = 0; y < size; y++)
            {
                float fy = y / (float)(size - 1);
                float segF = fy * (zigX.Length - 1);
                int idx = Mathf.Clamp(Mathf.FloorToInt(segF), 0, zigX.Length - 2);
                float frac = segF - idx;
                float cx = Mathf.Lerp(zigX[idx], zigX[idx + 1], frac);
                float endFade = Mathf.Sin(fy * Mathf.PI);

                for (int x = 0; x < size; x++)
                {
                    float fx = x / (float)(size - 1);
                    float dist = Mathf.Abs(fx - cx);
                    float core = Mathf.Clamp01(1f - dist / 0.065f);
                    float glow = Mathf.Clamp01(1f - dist / 0.22f) * 0.45f;
                    float a = Mathf.Clamp01((core + glow) * endFade);
                    px[y * size + x] = new Color32(235, 240, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
