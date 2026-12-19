using Unity.Netcode;
using UnityEngine;
using MageArena.Audio;

namespace MageArena.Visuals
{
    /// <summary>
    /// Drives the upgraded living nightlife atmosphere inside the Night Club cabin:
    /// - Spins the giant overhead faceted mirror disco ball & rotating sparkle reflections
    /// - Drives 9 fast, dynamic ON/OFF LED dancefloor light patterns where lit tiles blaze in realistic
    ///   frosted-acrylic club colors while inactive tiles switch completely OFF (dark smoked glass!)
    /// - Drives a 3x3 grid of real URP PointLights directly from the live colors & brightness of the active
    ///   LED tiles beneath each zone so players, speaker stacks, and walls genuinely glow with the active floor colors!
    /// - Gently sweeps diffused overhead volumetric light beams & syncs beat energy to ClubAudioSystem!
    /// </summary>
    public class ClubAtmosphereController : MonoBehaviour
    {
        [Header("Hero Club References")]
        [SerializeField] private Transform discoBallTransform;
        [SerializeField] private Transform discoSparkleRig;
        [SerializeField] private float discoSpinDegPerSec = 17f;

        [Header("LED Dancefloor Grid (ON/OFF Dynamic Patterns + Colored Light Emission)")]
        [SerializeField] private Renderer[] dancefloorTileRenderers;
        [SerializeField] private Light[] floorZoneLights; // 2x2 = 4 wide URP PointLights (stays cleanly within URP 8-light budget!)
        [SerializeField] private int gridCols = 7;
        [SerializeField] private int gridRows = 6;
        [SerializeField] private float patternSwitchInterval = 2.65f;
        [SerializeField] private float baseStepRate = 4.2f;
        [SerializeField] private float maxFloorZoneLightIntensity = 16.0f;

        [Header("Sweeping Diffused Volumetric Cones & Stage Lights")]
        [SerializeField] private Transform[] sweepingCones;
        [SerializeField] private Light[] pulseLights;
        [SerializeField] private Renderer[] spotlightFixtureRenderers;
        [SerializeField] private Color[] spotlightFixtureColors;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private const int PatternCount = 9;

        // Rich high-contrast dark-fantasy-club palette
        private static readonly Color[] Palette =
        {
            new Color(1.00f, 0.70f, 0.22f), // Warm Amber Gold
            new Color(0.16f, 0.78f, 1.00f), // Electric Cyan
            new Color(1.00f, 0.18f, 0.74f), // Hot Club Magenta
            new Color(0.60f, 0.24f, 1.00f), // Royal Violet
            new Color(1.00f, 0.26f, 0.28f), // Arcane Crimson
        };

        private static readonly Color OffBaseColor = new Color(0.11f, 0.12f, 0.15f, 1f);
        private static readonly Color LensOffColor = new Color(0.06f, 0.06f, 0.08f, 1f);

        private MaterialPropertyBlock _mpb;
        private Quaternion[] _coneBaseRots;
        private Renderer[][] _coneRenderers;
        private Color[][] _coneBaseColors;
        private float[] _coneSmoothBrightness;
        private float[] _lightBaseIntensities;
        private float[] _lightSmoothMult;
        private float[] _fixtureSmoothBrightness;
        private float[] _tileBrightness;
        private Color[] _tileColor;

        private int _currentPattern;
        private float _patternTimer;
        private float _stepAccum;
        private int _stepIndex;

        public void ConfigureInEditor(
            Transform discoBall,
            Transform sparkleRig,
            Renderer[] tileRenderers,
            Light[] zoneLights,
            int cols,
            int rows,
            Transform[] cones,
            Light[] lights,
            Renderer[] fixtureRenderers = null,
            Color[] fixtureColors = null)
        {
            discoBallTransform = discoBall;
            discoSparkleRig = sparkleRig;
            dancefloorTileRenderers = tileRenderers;
            floorZoneLights = zoneLights;
            gridCols = cols;
            gridRows = rows;
            sweepingCones = cones;
            pulseLights = lights;
            spotlightFixtureRenderers = fixtureRenderers;
            spotlightFixtureColors = fixtureColors;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            InitTileBuffers();

            if (sweepingCones != null)
            {
                _coneBaseRots = new Quaternion[sweepingCones.Length];
                _coneRenderers = new Renderer[sweepingCones.Length][];
                _coneBaseColors = new Color[sweepingCones.Length][];
                _coneSmoothBrightness = new float[sweepingCones.Length];
                for (int i = 0; i < sweepingCones.Length; i++)
                {
                    _coneSmoothBrightness[i] = 1f;
                    if (sweepingCones[i] == null) continue;
                    _coneBaseRots[i] = sweepingCones[i].localRotation;
                    var rends = sweepingCones[i].GetComponentsInChildren<Renderer>(true);
                    _coneRenderers[i] = rends;
                    _coneBaseColors[i] = new Color[rends.Length];
                    for (int r = 0; r < rends.Length; r++)
                    {
                        var mat = rends[r] != null ? rends[r].sharedMaterial : null;
                        _coneBaseColors[i][r] = (mat != null && mat.HasProperty(BaseColorId))
                            ? mat.GetColor(BaseColorId)
                            : new Color(0.65f, 0.45f, 1.0f, 0.22f);
                    }
                }
            }

            if (pulseLights != null)
            {
                _lightBaseIntensities = new float[pulseLights.Length];
                _lightSmoothMult = new float[pulseLights.Length];
                for (int i = 0; i < pulseLights.Length; i++)
                {
                    _lightSmoothMult[i] = 1f;
                    if (pulseLights[i] != null) _lightBaseIntensities[i] = pulseLights[i].intensity;
                }
            }

            if (spotlightFixtureRenderers != null)
            {
                _fixtureSmoothBrightness = new float[spotlightFixtureRenderers.Length];
                for (int i = 0; i < _fixtureSmoothBrightness.Length; i++) _fixtureSmoothBrightness[i] = 1f;
            }
        }

        private void Start()
        {
            // Guarantee 100% deterministic nocturnal lighting & ambient probes across repeated scene reloads
            // (prevents Unity from retaining bright menu/daylight ambient probes when transitioning scenes!)
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.048f, 0.065f, 0.120f);
            RenderSettings.ambientEquatorColor = new Color(0.026f, 0.032f, 0.060f);
            RenderSettings.ambientGroundColor = new Color(0.011f, 0.013f, 0.022f);
            RenderSettings.reflectionIntensity = 0.44f;
            DynamicGI.UpdateEnvironment();
        }

        private void InitTileBuffers()
        {
            int count = dancefloorTileRenderers != null ? dancefloorTileRenderers.Length : 0;
            if (count > 0 && (_tileBrightness == null || _tileBrightness.Length != count))
            {
                _tileBrightness = new float[count];
                _tileColor = new Color[count];
                for (int i = 0; i < count; i++) _tileColor[i] = Palette[i % Palette.Length];
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // Use Netcode ServerTime in multiplayer so Alternating & FastStrobe spotlight modes flash in lockstep for every player!
            float t = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                ? (float)NetworkManager.Singleton.ServerTime.Time
                : Time.time;

            var audioSys = ClubAudioSystem.Instance;
            bool musicPlaying = audioSys == null || audioSys.IsPlaying;
            float beatEnergy = audioSys != null ? audioSys.CurrentBeatEnergy : (0.35f + 0.30f * Mathf.Abs(Mathf.Sin(t * 4.2f)));
            float bassPunch = audioSys != null ? audioSys.CurrentBassPunch : beatEnergy;
            ClubLightMode lightMode = audioSys != null ? audioSys.CurrentLightMode : ClubLightMode.Normal;

            // 1. Spin the giant faceted mirror disco ball & rotating ceiling/wall sparkle reflections
            float spinMult = musicPlaying ? (1.0f + beatEnergy * 0.45f) : 0.25f;
            if (discoBallTransform != null)
            {
                discoBallTransform.Rotate(Vector3.up, discoSpinDegPerSec * spinMult * dt, Space.World);
            }
            if (discoSparkleRig != null)
            {
                discoSparkleRig.Rotate(Vector3.up, -discoSpinDegPerSec * 0.85f * spinMult * dt, Space.World);
            }

            // 2. Dynamic fast-switching ON/OFF LED Dancefloor Patterns + Real Colored Floor Zone Light Emission!
            UpdateDancefloorAndLights(dt, t, musicPlaying, beatEnergy);

            // 3. Overhead Spotlight Cones, Fixture Lenses & Real URP SpotLights (4 DJ-Selectable Modes!)
            UpdateSpotlightModes(dt, t, lightMode, musicPlaying, beatEnergy, bassPunch);
        }

        /// <summary>
        /// Pure deterministic evaluator for all 4 DJ-selectable club spotlight lighting modes:
        /// 0 = Normal (steady sweeping glow)
        /// 1 = Alternating (group 0 ON while group 1 OFF, swapping briskly)
        /// 2 = FastStrobe (rapid club strobe flicker)
        /// 3 = BassSync (brightness synchronized directly to live bass energy/punch of the playing song)
        /// </summary>
        public static float EvaluateSpotlightIntensity(
            ClubLightMode mode, int index, int group, float time, float beatEnergy, float bassPunch, bool musicPlaying)
        {
            switch (mode)
            {
                case ClubLightMode.Alternating:
                {
                    // Crisp rhythmic alternation: half of spotlights blazing bright while the other half go completely OFF!
                    float switchHz = musicPlaying ? 1.85f : 0.85f;
                    int activeGroup = Mathf.FloorToInt(time * switchHz) & 1;
                    bool isOn = (group & 1) == activeGroup;
                    return isOn ? (musicPlaying ? 1.38f + beatEnergy * 0.25f : 1.05f) : 0.0f;
                }
                case ClubLightMode.FastStrobe:
                {
                    // Rapid high-energy club strobe (~16 Hz square-wave burst alternating slightly across groups!)
                    int tick = Mathf.FloorToInt(time * 16.0f);
                    bool flashOn = ((tick + (group & 1)) & 1) == 0;
                    // Brief 2-tick strobe cadence with high contrast ON/OFF
                    return flashOn ? 1.65f : 0.02f;
                }
                case ClubLightMode.BassSync:
                {
                    if (!musicPlaying) return 0.04f;
                    // Dim atmospheric ember between beats -> dramatic bright blast on every bass kick / 808 hit!
                    float shaped = Mathf.Pow(Mathf.Clamp01(bassPunch), 1.35f);
                    return 0.06f + shaped * 1.92f;
                }
                default: // ClubLightMode.Normal
                {
                    if (!musicPlaying) return 0.62f;
                    return 0.90f + beatEnergy * 0.24f + 0.10f * Mathf.Sin(time * 2.8f + index * 1.15f);
                }
            }
        }

        private void UpdateSpotlightModes(float dt, float t, ClubLightMode mode, bool musicPlaying, float beatEnergy, float bassPunch)
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            // Faster smoothing for strobe/bass so flashes snap sharply instead of mushing together
            float smoothRate = mode == ClubLightMode.FastStrobe ? 90f
                : (mode == ClubLightMode.BassSync ? 38f
                : (mode == ClubLightMode.Alternating ? 26f : 10f));
            float lerpFactor = Mathf.Clamp01(dt * smoothRate);

            // A. Sweeping Diffused Volumetric Cones
            if (sweepingCones != null && _coneBaseRots != null)
            {
                float speedScale = musicPlaying ? (mode == ClubLightMode.FastStrobe ? 1.45f : 1.0f) : 0.35f;
                for (int i = 0; i < sweepingCones.Length; i++)
                {
                    var cone = sweepingCones[i];
                    if (cone == null) continue;
                    float sway = Mathf.Sin(t * (0.72f + (i % 3) * 0.16f) * speedScale + i * 1.35f) * 10.5f;
                    float pitch = Mathf.Cos(t * (0.58f + (i % 2) * 0.20f) * speedScale + i * 0.9f) * 5.5f;
                    cone.localRotation = _coneBaseRots[i] * Quaternion.Euler(pitch, 0f, sway);

                    int group = i & 1;
                    float target = EvaluateSpotlightIntensity(mode, i, group, t, beatEnergy, bassPunch, musicPlaying);
                    _coneSmoothBrightness[i] = Mathf.Lerp(_coneSmoothBrightness[i], target, lerpFactor);
                    float mult = _coneSmoothBrightness[i];

                    var rends = _coneRenderers != null ? _coneRenderers[i] : null;
                    var cols = _coneBaseColors != null ? _coneBaseColors[i] : null;
                    if (rends != null && cols != null)
                    {
                        for (int r = 0; r < rends.Length; r++)
                        {
                            var mr = rends[r];
                            if (mr == null) continue;
                            bool visible = mult > 0.015f;
                            if (mr.enabled != visible) mr.enabled = visible;
                            if (!visible) continue;

                            Color baseC = cols[r];
                            Color outC = new Color(baseC.r, baseC.g, baseC.b, Mathf.Clamp01(baseC.a * mult));
                            _mpb.Clear();
                            _mpb.SetColor(BaseColorId, outC);
                            mr.SetPropertyBlock(_mpb);
                        }
                    }
                }
            }

            // B. Overhead Spotlight Fixture LED Lenses (visually flicker / switch ON & OFF with their beams!)
            if (spotlightFixtureRenderers != null && _fixtureSmoothBrightness != null)
            {
                for (int i = 0; i < spotlightFixtureRenderers.Length; i++)
                {
                    var r = spotlightFixtureRenderers[i];
                    if (r == null) continue;
                    int group = i & 1;
                    float target = EvaluateSpotlightIntensity(mode, i, group, t, beatEnergy, bassPunch, musicPlaying);
                    _fixtureSmoothBrightness[i] = Mathf.Lerp(_fixtureSmoothBrightness[i], target, lerpFactor);
                    float mult = _fixtureSmoothBrightness[i];

                    Color lensCol = (spotlightFixtureColors != null && i < spotlightFixtureColors.Length)
                        ? spotlightFixtureColors[i]
                        : Palette[i % Palette.Length];
                    int lensIdx = r.sharedMaterials != null && r.sharedMaterials.Length > 2
                        ? 2
                        : (r.sharedMaterials != null && r.sharedMaterials.Length > 0 ? r.sharedMaterials.Length - 1 : 0);

                    _mpb.Clear();
                    if (mult > 0.02f)
                    {
                        _mpb.SetColor(BaseColorId, Color.Lerp(LensOffColor, Color.Lerp(lensCol, Color.white, 0.35f), Mathf.Clamp01(mult)));
                        _mpb.SetColor(EmissionColorId, lensCol * (4.6f * mult));
                    }
                    else
                    {
                        _mpb.SetColor(BaseColorId, LensOffColor);
                        _mpb.SetColor(EmissionColorId, Color.black);
                    }
                    r.SetPropertyBlock(_mpb, lensIdx);
                }
            }

            // C. Real URP Overhead Stage & Floor SpotLights (primary real light sources alongside LED dancefloor!)
            if (pulseLights != null && _lightBaseIntensities != null)
            {
                for (int i = 0; i < pulseLights.Length; i++)
                {
                    var l = pulseLights[i];
                    if (l == null) continue;
                    int group = i & 1;
                    float target = EvaluateSpotlightIntensity(mode, i, group, t, beatEnergy, bassPunch, musicPlaying);
                    _lightSmoothMult[i] = Mathf.Lerp(_lightSmoothMult[i], target, lerpFactor);
                    l.intensity = _lightBaseIntensities[i] * _lightSmoothMult[i];
                }
            }
        }

        private void UpdateDancefloorAndLights(float dt, float t, bool musicPlaying, float beatEnergy)
        {
            if (dancefloorTileRenderers == null || dancefloorTileRenderers.Length == 0) return;
            InitTileBuffers();
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            int cols = Mathf.Max(1, gridCols);
            int rows = Mathf.Max(1, gridRows);

            // Advance pattern timer & crisp step clock briskly!
            float pace = musicPlaying ? (baseStepRate + beatEnergy * 2.2f) : (baseStepRate * 0.35f);
            _patternTimer += dt * (musicPlaying ? 1.0f : 0.35f);
            if (_patternTimer >= patternSwitchInterval)
            {
                _patternTimer = 0f;
                // Jump cleanly to a fresh distinct pattern every ~2.65 seconds!
                _currentPattern = (_currentPattern + 1 + ((_stepIndex / 7) % 2)) % PatternCount;
            }

            _stepAccum += dt * pace;
            while (_stepAccum >= 1f)
            {
                _stepAccum -= 1f;
                _stepIndex++;
            }

            // Accumulators for the 3x3 real URP PointLights directly above the LED tiles
            int zoneCount = floorZoneLights != null ? floorZoneLights.Length : 0;
            Vector3[] zoneColSum = zoneCount > 0 ? new Vector3[zoneCount] : null;
            float[] zoneWeightSum = zoneCount > 0 ? new float[zoneCount] : null;
            int[] zoneTileCount = zoneCount > 0 ? new int[zoneCount] : null;

            float beatGlowBoost = musicPlaying ? (1.0f + beatEnergy * 0.48f) : 0.55f;

            for (int i = 0; i < dancefloorTileRenderers.Length; i++)
            {
                var r = dancefloorTileRenderers[i];
                if (r == null) continue;

                int cx = i % cols;
                int cz = i / cols;

                EvaluatePatternTile(_currentPattern, _stepIndex, cx, cz, cols, rows, beatEnergy, out bool isLit, out Color targetCol);

                // Snappy fast attack when switching ON, crisp club decay when switching OFF!
                float targetBright = isLit ? (musicPlaying ? 1.0f : 0.45f) : 0.0f;
                float rate = targetBright > _tileBrightness[i] ? 32f : 12.5f;
                _tileBrightness[i] = Mathf.MoveTowards(_tileBrightness[i], targetBright, dt * rate);

                if (isLit)
                {
                    _tileColor[i] = Color.Lerp(_tileColor[i], targetCol, Mathf.Clamp01(dt * 24f));
                }

                float b = _tileBrightness[i];
                Color activeCol = _tileColor[i];

                // Material index 1 on Club_DanceFloor_Tile is Mat_Club_TileGlow (index 0 = brushed steel bezel, 2 = corner screws)
                int matIndex = r.sharedMaterials != null && r.sharedMaterials.Length > 1 ? 1 : 0;
                _mpb.Clear();
                if (b > 0.01f)
                {
                    Color litBase = Color.Lerp(OffBaseColor, Color.Lerp(activeCol, Color.white, 0.30f), b);
                    _mpb.SetColor(BaseColorId, litBase);
                    _mpb.SetColor(EmissionColorId, activeCol * (3.25f * b * beatGlowBoost));
                }
                else
                {
                    // Completely OFF: realistic dark smoked frosted glass reflecting overhead club spotlights!
                    _mpb.SetColor(BaseColorId, OffBaseColor);
                    _mpb.SetColor(EmissionColorId, Color.black);
                }
                r.SetPropertyBlock(_mpb, matIndex);

                // Feed each tile's exact emitted color & brightness into its 2x2 (4) or 3x3 (9) real URP PointLight zone!
                if (zoneCount == 4 || zoneCount == 9)
                {
                    int zDim = zoneCount == 4 ? 2 : 3;
                    int zx = Mathf.Clamp((cx * zDim) / cols, 0, zDim - 1);
                    int zz = Mathf.Clamp((cz * zDim) / rows, 0, zDim - 1);
                    int zIdx = zz * zDim + zx;
                    zoneColSum[zIdx] += new Vector3(activeCol.r, activeCol.g, activeCol.b) * b;
                    zoneWeightSum[zIdx] += b;
                    zoneTileCount[zIdx]++;
                }
            }

            // Update the real colored URP floor emission PointLights!
            if (zoneCount == 4 || zoneCount == 9)
            {
                for (int z = 0; z < zoneCount; z++)
                {
                    var light = floorZoneLights[z];
                    if (light == null) continue;
                    float wSum = zoneWeightSum[z];
                    int cnt = Mathf.Max(1, zoneTileCount[z]);
                    float fillFraction = Mathf.Clamp01(wSum / cnt);

                    if (wSum > 0.02f)
                    {
                        Vector3 avgRgb = zoneColSum[z] / wSum;
                        Color targetLightCol = new Color(avgRgb.x, avgRgb.y, avgRgb.z, 1f);
                        light.color = Color.Lerp(light.color, targetLightCol, Mathf.Clamp01(dt * 18f));
                    }

                    float targetIntensity = fillFraction * maxFloorZoneLightIntensity * beatGlowBoost;
                    light.intensity = Mathf.Lerp(light.intensity, targetIntensity, Mathf.Clamp01(dt * 18f));
                }
            }
        }

        /// <summary>
        /// Evaluates 9 crisp, fast-switching ON/OFF geometric club patterns (used both at runtime and for EditMode preview!).
        /// </summary>
        public static void EvaluatePatternTile(
            int pattern, int step, int cx, int cz, int cols, int rows, float beatEnergy,
            out bool isLit, out Color col)
        {
            int palShift = (step / 2) % Palette.Length;
            isLit = false;
            col = Palette[(cx + cz + palShift) % Palette.Length];

            switch (pattern % PatternCount)
            {
                case 0: // Crisp Checkerboard Flip (half ON, half completely OFF, alternating every beat!)
                {
                    isLit = ((cx + cz + step) & 1) == 0;
                    int cIdx = (((cx / 2) + (cz / 2) + palShift) % Palette.Length + Palette.Length) % Palette.Length;
                    col = Palette[cIdx];
                    break;
                }
                case 1: // Expanding Hollow Diamond Rings pulsing outward from floor center!
                {
                    float dx = Mathf.Abs(cx - (cols - 1) * 0.5f);
                    float dz = Mathf.Abs(cz - (rows - 1) * 0.5f);
                    int manhattan = Mathf.RoundToInt(dx + dz);
                    int ring = step % 6;
                    isLit = (manhattan == ring) || (manhattan == (ring + 3) % 6);
                    col = Palette[(manhattan + palShift) % Palette.Length];
                    break;
                }
                case 2: // Rapid Sweeping Vertical Neon Columns (2 active bars sweeping across dark floor!)
                {
                    int barA = step % cols;
                    int barB = (barA + 3) % cols;
                    isLit = cx == barA || cx == barB;
                    col = cx == barA ? Palette[palShift % Palette.Length] : Palette[(palShift + 2) % Palette.Length];
                    break;
                }
                case 3: // Rapid Horizontal Rush Waves toward the DJ stage!
                {
                    int rowA = step % rows;
                    int rowB = (rowA + 3) % rows;
                    isLit = cz == rowA || cz == rowB;
                    col = cz == rowA ? Palette[(palShift + 1) % Palette.Length] : Palette[(palShift + 3) % Palette.Length];
                    break;
                }
                case 4: // Sharp Alternating '+' Cross and 'X' Strobe!
                {
                    int midX = cols / 2;
                    int midZ = rows / 2;
                    if ((step & 1) == 0)
                    {
                        isLit = (cx == midX) || (cz == midZ) || (cz == midZ - 1);
                        col = Palette[palShift % Palette.Length];
                    }
                    else
                    {
                        int d1 = Mathf.Abs((cx - midX) - (cz - midZ));
                        int d2 = Mathf.Abs((cx - midX) + (cz - midZ));
                        isLit = d1 <= 0 || d2 <= 0;
                        col = Palette[(palShift + 2) % Palette.Length];
                    }
                    break;
                }
                case 5: // Audio-Reactive Equalizer Bars jumping up across all 7 columns!
                {
                    float wave = 0.5f + 0.5f * Mathf.Sin(step * 0.95f + cx * 1.15f);
                    float boost = Mathf.Clamp01(wave * 0.72f + beatEnergy * 0.55f);
                    int barHeight = Mathf.Clamp(Mathf.RoundToInt(boost * rows), 1, rows);
                    isLit = cz < barHeight;
                    col = cz >= rows - 2 ? Palette[4] : (cz >= rows - 4 ? Palette[2] : Palette[1]);
                    break;
                }
                case 6: // Racing Diagonal Laser Stripes!
                {
                    int stripe = (cx + cz + step) % 3;
                    isLit = stripe == 0;
                    col = Palette[((cx + cz) / 3 + palShift) % Palette.Length];
                    break;
                }
                case 7: // Rotating Opposite Quadrants Chase!
                {
                    int qx = cx < cols / 2 ? 0 : 1;
                    int qz = cz < rows / 2 ? 0 : 1;
                    int qId = qz * 2 + qx; // 0, 1, 2, 3
                    int activeA = step % 4;
                    int activeB = (activeA + 2) % 4;
                    isLit = (qId == activeA || qId == activeB) && !(cx == cols / 2);
                    col = qId == activeA ? Palette[(palShift + 1) % Palette.Length] : Palette[(palShift + 0) % Palette.Length];
                    break;
                }
                default: // High-Energy Disco Sparkle Clusters (~35% tiles flashing dynamically!)
                {
                    int hash = ((cx * 73856093) ^ (cz * 19349663) ^ (step * 83492791)) & 0x7fffffff;
                    isLit = (hash % 100) < 38;
                    col = Palette[hash % Palette.Length];
                    break;
                }
            }
        }
    }
}
