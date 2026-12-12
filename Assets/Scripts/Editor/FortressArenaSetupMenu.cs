using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.Movement;
using MageArena.UI;
using MageArena.World;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Generates the full 6-player multiplayer map "Highland Citadel" (Assets/Scenes/NordicFortressScene.unity):
    /// - 260x260m sculpted Terrain mountain basin with 5 painted layers (Grass, Forest, Cobblestone, Dirt_Stone, Rock)
    /// - 360° overlapping Cliff mountain rim + invisible anti-escape boundary ring (zero holes, zero exit)
    /// - Exact mathematically-seamed central Fortress (24x24m) with vaulted hall, 4 grand arched entrances,
    ///   4 exterior stone staircases with smooth ramp colliders & balustrades, 4 corner turrets,
    ///   4 interior columns, 8 rooftop columns, crenellated battlements, and central arcane altars
    /// - 6 balanced hexagonal SpawnPoints with safe flanking cover, 6 Medieval village houses, arches, walls, rocks
    /// - Pine forest, bushes, grass, flowers, ambient drifting leaves, god rays, butterflies, hearth embers, arcane motes
    /// - 14 interactive ravens (10 perched + 4 soaring)
    /// - Cohesive sunlit Nordic atmosphere, warm flickering braziers/torches, URP Global Volume
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class FortressArenaSetupMenu
    {
        private const string ScenePath = "Assets/Scenes/NordicFortressScene.unity";
        private const string MainMenuScenePath = "Assets/Scenes/MainMenuScene.unity";
        private const string VolumeProfilePath = "Assets/Configs/FortressVolumeProfile.asset";
        private const string TerrainDataPath = "Assets/Configs/FortressTerrainData.asset";
        private const string TerrainLayerDir = "Assets/Configs/TerrainLayers";
        private const string MatDir = "Assets/Materials/Fortress";

        private const string CastleDir = "Assets/Advance Studios/Medieval Castle/Prefabs";
        private const string DungeonDir = "Assets/DungeonModularPack/Prefabs";
        private const string DungeonTexDir = "Assets/DungeonModularPack/Textures";
        private const string NatureDir = "Assets/Idyllic Fantasy Nature/Prefabs";
        private const string NatureTexDir = "Assets/Idyllic Fantasy Nature/Textures/Ground";
        private const string CrowPrefabPath = "Assets/living birds/resources/lb_crowHQ.prefab";
        private const string RavenControllerPath = "Assets/Animations/RavenAnimator.controller";

        private const float TerrainSize = 260f;
        private const float TerrainHeight = 52f;
        private const float PlayableBoundaryRadius = 53.5f;

        // Fortress exact dimensions
        private const float KeepHalf = 12f;          // 24x24m footprint
        private const float GroundFloorTop = 0.25f;
        private const float RoofBottom = 5.30f;
        private const float RoofTop = 5.75f;
        private const float WallThick = 1.0f;
        private const float DoorHalfWidth = 3.0f;    // 6.0m wide entrances
        private const float DoorHeight = 4.65f;
        private const float StairWidth = 4.8f;
        private const float LandingLength = 3.6f;    // from r=12.0 to r=15.6
        private const float StairRun = 10.56f;       // 24 steps * 0.44m tread = 10.56m
        private const int StairSteps = 24;

        private static Terrain _terrain;
        private static Material _matWall;
        private static Material _matFloorTile;
        private static Material _matPillar;
        private static Material _matStep;
        private static Material _matTrimDark;
        private static Material _matIron;
        private static Material _matEmber;
        private static Material _matArcaneRune;
        private static Material _matParticleSoft;

        [MenuItem("MageArena/Build 6-Player Fortress Arena")]
        public static void BuildFortressArena()
        {
            Directory.CreateDirectory("Assets/Configs");
            Directory.CreateDirectory(TerrainLayerDir);
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory("Assets/Scenes");

            // 1. Convert & harmonize Medieval Castle materials to URP/Lit
            ConvertCastleMaterialsToUrp();

            // 2. Create unified stylized Nordic fortress materials from DungeonModularPack PBR textures
            CreateFortressMaterials();

            // 3. Fresh clean scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 4. Cohesive Golden-Overcast Nordic Atmosphere, Lighting & Post-Processing
            SetupAtmosphereAndLighting();

            // 5. Sculpted 260x260m Terrain mountain basin with 5 painted layers
            var envRoot = new GameObject("FortressEnvironment");
            _terrain = BuildTerrainBasin(envRoot.transform);

            // 6. Central Citadel Fortress (exact seam-free geometry + 4 stairs + interior/rooftop columns)
            var fortressRoot = new GameObject("Central_Citadel");
            fortressRoot.transform.SetParent(envRoot.transform);
            var ravenPerches = new List<Vector3>();
            var firePositions = new List<Vector3>();
            BuildCentralFortress(fortressRoot.transform, ravenPerches, firePositions);

            // 7. Balanced 6-Player Hexagonal Spawn Zones + Cover
            var spawnsRoot = new GameObject("Multiplayer_SpawnPoints");
            spawnsRoot.transform.SetParent(envRoot.transform);
            var spawnPositions = BuildSixSpawnPoints(spawnsRoot.transform, firePositions);

            // 8. Surrounding Village Houses, Arches, Ruined Walls & Mid-Ring Cover
            var villageRoot = new GameObject("Village_And_Cover");
            villageRoot.transform.SetParent(envRoot.transform);
            BuildVillageAndCover(villageRoot.transform, spawnPositions, ravenPerches, firePositions);

            // 9. 360° Overlapping Mountain Cliffs + Invisible Anti-Escape Barrier + Forest/Flora
            var natureRoot = new GameObject("Nordic_Nature_And_Mountains");
            natureRoot.transform.SetParent(envRoot.transform);
            BuildMountainRimAndBoundary(natureRoot.transform);
            BuildForestAndFlora(natureRoot.transform, spawnPositions);

            // 10. Ambient Particles (drifting leaves, embers, arcane motes, god rays, butterflies)
            var fxRoot = new GameObject("Ambient_FX");
            fxRoot.transform.SetParent(envRoot.transform);
            BuildAmbientParticles(fxRoot.transform, firePositions);

            // 11. Interactive Ravens (10 perched + 4 soaring)
            BuildRavens(ravenPerches);

            // 12. Player + Mage Rig + FPS Arms + Magic System + Scarecrow + HUD + Pause Menu
            SetupPlayerAndGameplay(spawnPositions[0]);

            // 13. Save Fortress Scene
            EditorSceneManager.SaveScene(scene, ScenePath);

            // 14. Update Build Settings & Main Menu Play button to load NordicFortressScene
            UpdateBuildSettingsAndMainMenu();

            // Re-open Fortress scene so user lands directly in the new map
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log("[FortressArena] 6-Player Highland Citadel built & saved to " + ScenePath);
        }

        // =========================================================================
        // 1 & 2. MATERIALS & UNIFIED NORDIC PALETTE
        // =========================================================================
        private static void ConvertCastleMaterialsToUrp()
        {
            string castleDir = "Assets/Advance Studios/Medieval Castle";
            if (!Directory.Exists(castleDir)) return;
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { castleDir });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : (mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null);
                Texture bumpMap = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                Color col = mat.HasProperty("_Color") ? mat.GetColor("_Color") : (mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white);

                mat.shader = urpLit;
                // Lift Medieval Castle dark stone/slate textures cleanly into sunlit Nordic grey
                Color tint = Color.white;
                mat.SetColor("_BaseColor", tint);
                if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
                if (bumpMap != null)
                {
                    mat.SetTexture("_BumpMap", bumpMap);
                    mat.EnableKeyword("_NORMALMAP");
                }
                mat.SetFloat("_Smoothness", 0.20f);
                mat.SetFloat("_Metallic", 0f);
                EditorUtility.SetDirty(mat);
            }
            AssetDatabase.SaveAssets();
        }

        private static void CreateFortressMaterials()
        {
            _matWall = CreateTexturedUrpMat(MatDir + "/Mat_Fortress_Wall.mat",
                DungeonTexDir + "/T_Wall_C.tga", DungeonTexDir + "/T_Wall_N.tga",
                new Color(0.84f, 0.87f, 0.92f), 0.16f, 0f);

            _matFloorTile = CreateTexturedUrpMat(MatDir + "/Mat_Fortress_Tile.mat",
                DungeonTexDir + "/T_Tile_C.tga", DungeonTexDir + "/T_Tile_N.tga",
                new Color(0.80f, 0.83f, 0.88f), 0.20f, 0f);

            _matPillar = CreateTexturedUrpMat(MatDir + "/Mat_Fortress_Pillar.mat",
                DungeonTexDir + "/T_Pillar_C.tga", DungeonTexDir + "/T_Pillar_N.tga",
                new Color(0.88f, 0.90f, 0.94f), 0.18f, 0f);

            _matStep = CreateTexturedUrpMat(MatDir + "/Mat_Fortress_Step.mat",
                DungeonTexDir + "/T_Step_C.tga", DungeonTexDir + "/T_Step_N.tga",
                new Color(0.82f, 0.85f, 0.90f), 0.18f, 0f);

            _matTrimDark = CreateTexturedUrpMat(MatDir + "/Mat_Fortress_TrimDark.mat",
                DungeonTexDir + "/T_Wall_C.tga", DungeonTexDir + "/T_Wall_N.tga",
                new Color(0.55f, 0.59f, 0.65f), 0.22f, 0.05f);

            _matIron = CreateSolidUrpMat(MatDir + "/Mat_Fortress_Iron.mat", new Color(0.18f, 0.20f, 0.23f), 0.45f, 0.78f);

            _matEmber = CreateEmissiveUrpMat(MatDir + "/Mat_Fortress_Ember.mat",
                new Color(1.0f, 0.52f, 0.12f), new Color(1.0f, 0.48f, 0.08f) * 3.8f);

            _matArcaneRune = CreateEmissiveUrpMat(MatDir + "/Mat_Fortress_ArcaneRune.mat",
                new Color(0.28f, 0.78f, 1.0f), new Color(0.25f, 0.74f, 1.0f) * 2.4f);

            _matParticleSoft = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Fortress_SoftParticle.mat");
            var partShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var softTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/VFX/SoftParticle.png");
            if (_matParticleSoft == null && partShader != null)
            {
                _matParticleSoft = new Material(partShader);
                _matParticleSoft.SetFloat("_Surface", 1f);
                _matParticleSoft.SetFloat("_Blend", 1f); // Additive
                _matParticleSoft.SetColor("_BaseColor", Color.white);
                if (softTex != null) _matParticleSoft.SetTexture("_BaseMap", softTex);
                AssetDatabase.CreateAsset(_matParticleSoft, MatDir + "/Mat_Fortress_SoftParticle.mat");
            }
            AssetDatabase.SaveAssets();
        }

        private static Material CreateTexturedUrpMat(string path, string albedoPath, string normalPath, Color tint, float smoothness, float metallic)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", tint);
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            if (albedo != null) mat.SetTexture("_BaseMap", albedo);
            var norm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (norm != null)
            {
                mat.SetTexture("_BumpMap", norm);
                mat.SetFloat("_BumpScale", 0.9f);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateSolidUrpMat(string path, Color color, float smoothness, float metallic)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateEmissiveUrpMat(string path, Color baseColor, Color emission)
        {
            var mat = CreateSolidUrpMat(path, baseColor, 0.5f, 0.1f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =========================================================================
        // 3. ATMOSPHERE, LIGHTING & POST-PROCESSING
        // =========================================================================
        private static void SetupAtmosphereAndLighting()
        {
            // Golden-overcast Nordic afternoon sun (dramatic depth + clear PvP readability)
            var sunGo = new GameObject("Directional Light");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.93f, 0.82f);
            sun.intensity = 1.65f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.68f;
            sunGo.transform.rotation = Quaternion.Euler(34f, -42f, 0f);
            sunGo.AddComponent<UniversalAdditionalLightData>();

            // Cool mountain sky vs warm mossy ground Trilight ambient
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.54f, 0.66f, 0.78f);
            RenderSettings.ambientEquatorColor = new Color(0.56f, 0.60f, 0.60f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.27f, 0.22f);

            // Soft atmospheric perspective fog (mountain silhouettes fade beautifully without hiding arena)
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.68f, 0.75f, 0.80f);
            RenderSettings.fogDensity = 0.0044f;

            // Procedural Nordic daylight skybox
            string skyPath = MatDir + "/Mat_Fortress_Sky.mat";
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyMat == null && skyShader != null)
            {
                skyMat = new Material(skyShader);
                AssetDatabase.CreateAsset(skyMat, skyPath);
            }
            if (skyMat != null)
            {
                skyMat.shader = skyShader;
                skyMat.SetFloat("_SunSize", 0.035f);
                skyMat.SetFloat("_AtmosphereThickness", 1.15f);
                skyMat.SetColor("_SkyTint", new Color(0.52f, 0.68f, 0.84f));
                skyMat.SetColor("_GroundColor", new Color(0.32f, 0.36f, 0.35f));
                skyMat.SetFloat("_Exposure", 1.05f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }

            // URP Global Volume (vibrant yet cohesive fantasy Nordic grading + crisp spell bloom)
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }
            profile.components.Clear();

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(0.08f);
            colorAdj.contrast.Override(14f);
            colorAdj.saturation.Override(-8f);
            colorAdj.colorFilter.Override(new Color(0.98f, 0.99f, 1.0f));

            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(-3f);
            wb.tint.Override(1f);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.34f);
            bloom.scatter.Override(0.62f);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.18f);
            vig.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volGo = new GameObject("Fortress_GlobalVolume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        // =========================================================================
        // 4. SCULPTED TERRAIN MOUNTAIN BASIN + 5 PAINTED LAYERS
        // =========================================================================
        private static Terrain BuildTerrainBasin(Transform parent)
        {
            var tData = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
            if (tData == null)
            {
                tData = new TerrainData();
                AssetDatabase.CreateAsset(tData, TerrainDataPath);
            }

            tData.heightmapResolution = 257;
            tData.alphamapResolution = 256;
            tData.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);

            // Create 5 TerrainLayers from Idyllic Fantasy Nature textures
            var lGrass = CreateTerrainLayer("Layer_Grass", "Grass/Grass_Albedo.png", "Grass/Grass_Normal.png", new Vector2(10f, 10f));
            var lForest = CreateTerrainLayer("Layer_Forest", "Forest/Forest_Albedo.png", "Forest/Forest_Normal.png", new Vector2(12f, 12f));
            var lCobble = CreateTerrainLayer("Layer_Cobble", "Cobblestone/Cobblestone_Albedo.png", "Cobblestone/Cobblestone_Normal.png", new Vector2(6f, 6f));
            var lDirtStone = CreateTerrainLayer("Layer_DirtStone", "Dirt & Stone/Dirt_Stone_Albedo.png", "Dirt & Stone/Dirt_Stone_Normal.png", new Vector2(8f, 8f));
            var lRock = CreateTerrainLayer("Layer_Rock", "Rock/Rock_Albedo.png", "Rock/Rock_Normal.png", new Vector2(16f, 16f));
            tData.terrainLayers = new[] { lGrass, lForest, lCobble, lDirtStone, lRock };

            // Sculpt heights: completely flat valley inside r=44m (zero gap under fortress/roads),
            // gentle rolling hillocks r=44..56m, dramatic mountain basin rim rising to 26..42m outside r=56m!
            int hRes = tData.heightmapResolution;
            float[,] heights = new float[hRes, hRes];
            for (int z = 0; z < hRes; z++)
            {
                float wz = (z / (float)(hRes - 1)) * TerrainSize - TerrainSize * 0.5f;
                for (int x = 0; x < hRes; x++)
                {
                    float wx = (x / (float)(hRes - 1)) * TerrainSize - TerrainSize * 0.5f;
                    float r = Mathf.Sqrt(wx * wx + wz * wz);

                    float h = 0f;
                    if (r > 43f && r <= 56f)
                    {
                        float ht = Mathf.SmoothStep(0f, 1f, (r - 43f) / 13f);
                        float roll = (Mathf.PerlinNoise(wx * 0.045f + 12f, wz * 0.045f + 31f) - 0.35f) * 1.6f;
                        h = Mathf.Max(0f, roll * ht + ht * 1.35f);
                    }
                    else if (r > 56f)
                    {
                        float ht = Mathf.Clamp01((r - 56f) / 56f);
                        float baseRim = Mathf.Pow(ht, 1.35f) * 34f + 1.35f;
                        float n1 = Mathf.PerlinNoise(wx * 0.032f + 7.1f, wz * 0.032f + 19.3f);
                        float n2 = Mathf.PerlinNoise(wx * 0.085f + 41.2f, wz * 0.085f + 5.7f);
                        float ridge = Mathf.Abs(n1 - 0.5f) * 2.0f;
                        h = baseRim + (ridge * 12f + n2 * 5.5f) * Mathf.Clamp01((r - 54f) / 22f);
                    }
                    heights[z, x] = Mathf.Clamp01(h / TerrainHeight);
                }
            }
            tData.SetHeights(0, 0, heights);

            // Paint cohesive splatmap across all 5 layers
            int aRes = tData.alphamapResolution;
            float[,,] alpha = new float[aRes, aRes, 5];
            for (int z = 0; z < aRes; z++)
            {
                float nz = z / (float)(aRes - 1);
                float wz = nz * TerrainSize - TerrainSize * 0.5f;
                for (int x = 0; x < aRes; x++)
                {
                    float nx = x / (float)(aRes - 1);
                    float wx = nx * TerrainSize - TerrainSize * 0.5f;
                    float r = Mathf.Sqrt(wx * wx + wz * wz);
                    float slope = tData.GetSteepness(nx, nz);

                    float wGrass = 0.85f;
                    float wForest = 0f;
                    float wCobble = 0f;
                    float wDirt = 0f;
                    float wRock = 0f;

                    // Subtle organic meadow/forest variation
                    float meadowNoise = Mathf.PerlinNoise(wx * 0.06f + 3.4f, wz * 0.06f + 8.9f);
                    if (r > 30f && r < 66f)
                    {
                        wForest = Mathf.Clamp01((meadowNoise - 0.35f) * 1.6f) * Mathf.Clamp01((r - 30f) / 14f);
                    }

                    // Fortress cobblestone apron (r=12..25m)
                    float apron = 1f - Mathf.Clamp01((Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz)) - 19.5f) / 6.5f);
                    wCobble = Mathf.Max(wCobble, apron);

                    // 4 cardinal cobblestone roads leading out from the 4 staircases (width ~5.5m)
                    float roadN = (Mathf.Abs(wx) < 3.4f && wz > 12f && wz < 46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wx) - 2.0f) / 1.4f) : 0f;
                    float roadS = (Mathf.Abs(wx) < 3.4f && wz < -12f && wz > -46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wx) - 2.0f) / 1.4f) : 0f;
                    float roadE = (Mathf.Abs(wz) < 3.4f && wx > 12f && wx < 46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wz) - 2.0f) / 1.4f) : 0f;
                    float roadW = (Mathf.Abs(wz) < 3.4f && wx < -12f && wx > -46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wz) - 2.0f) / 1.4f) : 0f;
                    float cardRoad = Mathf.Max(Mathf.Max(roadN, roadS), Mathf.Max(roadE, roadW));
                    float roadEndFade = 1f - Mathf.Clamp01((r - 38f) / 8f);
                    wCobble = Mathf.Max(wCobble, cardRoad * roadEndFade);

                    // Outer dirt ring road connecting all 6 spawn zones & houses (r=33..38m)
                    float ringDist = Mathf.Abs(r - 35.5f);
                    float ringRoad = 1f - Mathf.Clamp01((ringDist - 1.6f) / 2.2f);
                    wDirt = Mathf.Max(wDirt, ringRoad * 0.85f);

                    // Worn dirt/stone shoulders alongside cardinal roads
                    float shN = (Mathf.Abs(wx) < 5.0f && wz > 14f && wz < 46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wx) - 3.0f) / 2.0f) : 0f;
                    float shS = (Mathf.Abs(wx) < 5.0f && wz < -14f && wz > -46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wx) - 3.0f) / 2.0f) : 0f;
                    float shE = (Mathf.Abs(wz) < 5.0f && wx > 14f && wx < 46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wz) - 3.0f) / 2.0f) : 0f;
                    float shW = (Mathf.Abs(wz) < 5.0f && wx < -14f && wx > -46f) ? 1f - Mathf.Clamp01((Mathf.Abs(wz) - 3.0f) / 2.0f) : 0f;
                    wDirt = Mathf.Max(wDirt, Mathf.Max(Mathf.Max(shN, shS), Mathf.Max(shE, shW)) * 0.7f);

                    // Steep mountain slopes -> rock!
                    if (slope > 16f || r > 63f)
                    {
                        float bySlope = Mathf.Clamp01((slope - 15f) / 14f);
                        float byDist = Mathf.Clamp01((r - 61f) / 18f);
                        wRock = Mathf.Max(bySlope, byDist);
                        wCobble *= (1f - wRock);
                        wDirt *= (1f - wRock * 0.85f);
                        wGrass *= (1f - wRock);
                        wForest *= (1f - wRock * 0.7f);
                    }

                    // Cobble wins near center
                    wGrass *= (1f - wCobble * 0.92f);
                    wForest *= (1f - wCobble * 0.92f);
                    wDirt *= (1f - wCobble * 0.55f);

                    float sum = wGrass + wForest + wCobble + wDirt + wRock;
                    if (sum < 0.001f) { wGrass = 1f; sum = 1f; }
                    alpha[z, x, 0] = wGrass / sum;
                    alpha[z, x, 1] = wForest / sum;
                    alpha[z, x, 2] = wCobble / sum;
                    alpha[z, x, 3] = wDirt / sum;
                    alpha[z, x, 4] = wRock / sum;
                }
            }
            tData.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(tData);
            AssetDatabase.SaveAssets();

            var tGo = Terrain.CreateTerrainGameObject(tData);
            tGo.name = "Highland_Terrain";
            tGo.transform.SetParent(parent);
            tGo.transform.position = new Vector3(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);
            var t = tGo.GetComponent<Terrain>();
            t.heightmapPixelError = 4f;
            t.basemapDistance = 280f;
            t.drawInstanced = true;
            return t;
        }

        private static TerrainLayer CreateTerrainLayer(string name, string albedoRel, string normalRel, Vector2 tileSize)
        {
            string path = $"{TerrainLayerDir}/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{NatureTexDir}/{albedoRel}");
            layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{NatureTexDir}/{normalRel}");
            layer.tileSize = tileSize;
            layer.normalScale = 0.8f;
            layer.smoothness = 0.12f;
            layer.metallic = 0f;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        // =========================================================================
        // 5. CENTRAL FORTRESS ("THE CITADEL") — EXACT GEOMETRY, ZERO GAPS!
        // =========================================================================
        private static void BuildCentralFortress(Transform root, List<Vector3> ravenPerches, List<Vector3> firePositions)
        {
            // A. Solid foundation & ground floor slab (extends from y=-1.5m to y=0.25m — zero gaps underneath!)
            CreateTiledBox("Citadel_Foundation", root,
                new Vector3(0f, -0.625f, 0f), new Vector3(KeepHalf * 2f + 0.6f, 1.75f, KeepHalf * 2f + 0.6f),
                _matFloorTile, 4.2f);

            // B. Interior central arcane hearth dais
            CreateTiledCylinder("Citadel_InteriorAltar", root,
                new Vector3(0f, GroundFloorTop + 0.18f, 0f), new Vector3(3.4f, 0.18f, 3.4f), _matTrimDark);
            var innerRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            innerRing.name = "Citadel_InteriorRuneRing";
            innerRing.transform.SetParent(root, false);
            innerRing.transform.position = new Vector3(0f, GroundFloorTop + 0.365f, 0f);
            innerRing.transform.localScale = new Vector3(2.2f, 0.015f, 2.2f);
            innerRing.GetComponent<Renderer>().sharedMaterial = _matArcaneRune;
            UnityEngine.Object.DestroyImmediate(innerRing.GetComponent<Collider>());
            SpawnBrazier("Interior_AltarBrazier", root, new Vector3(0f, GroundFloorTop + 0.37f, 0f), 1.35f, firePositions, intensity: 5.5f, range: 18f);

            // C. 4 Outer Walls with wide 6.0m arched entrances centered on N, S, E, W
            float wallHeight = RoofBottom - GroundFloorTop; // 5.05m
            float sideWallLen = KeepHalf - DoorHalfWidth;   // 9.0m per side wing
            float sideWallCenter = DoorHalfWidth + sideWallLen * 0.5f; // 7.5m
            float lintelHeight = RoofBottom - DoorHeight;   // 0.65m

            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            for (int i = 0; i < 4; i++)
            {
                float yaw = i switch { 0 => 0f, 1 => 180f, 2 => 90f, _ => -90f };
                var wallGroup = new GameObject($"Citadel_Wall_{i}");
                wallGroup.transform.SetParent(root, false);
                wallGroup.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                // Left & right thick masonry wings
                CreateTiledBox($"Wall_Left", wallGroup.transform,
                    new Vector3(-sideWallCenter, GroundFloorTop + wallHeight * 0.5f, KeepHalf - WallThick * 0.5f),
                    new Vector3(sideWallLen, wallHeight, WallThick), _matWall, 3.6f);

                CreateTiledBox($"Wall_Right", wallGroup.transform,
                    new Vector3(+sideWallCenter, GroundFloorTop + wallHeight * 0.5f, KeepHalf - WallThick * 0.5f),
                    new Vector3(sideWallLen, wallHeight, WallThick), _matWall, 3.6f);

                // Header lintel above doorway flush into roof slab
                CreateTiledBox($"Wall_Lintel", wallGroup.transform,
                    new Vector3(0f, DoorHeight + lintelHeight * 0.5f + 0.05f, KeepHalf - WallThick * 0.5f),
                    new Vector3(DoorHalfWidth * 2f + 0.2f, lintelHeight + 0.1f, WallThick), _matWall, 3.6f);

                // Doorway stone frame piers + decorative arch trim
                CreateTiledBox("DoorPier_L", wallGroup.transform,
                    new Vector3(-DoorHalfWidth - 0.15f, GroundFloorTop + DoorHeight * 0.5f, KeepHalf - WallThick * 0.5f),
                    new Vector3(0.55f, DoorHeight, WallThick + 0.35f), _matTrimDark, 3.0f);
                CreateTiledBox("DoorPier_R", wallGroup.transform,
                    new Vector3(+DoorHalfWidth + 0.15f, GroundFloorTop + DoorHeight * 0.5f, KeepHalf - WallThick * 0.5f),
                    new Vector3(0.55f, DoorHeight, WallThick + 0.35f), _matTrimDark, 3.0f);
                CreateTiledBox("DoorKeystone", wallGroup.transform,
                    new Vector3(0f, DoorHeight + 0.18f, KeepHalf - WallThick * 0.5f),
                    new Vector3(DoorHalfWidth * 2f + 0.9f, 0.42f, WallThick + 0.40f), _matTrimDark, 3.0f);

                // D. GRAND STAIRCASE ON EACH OF THE 4 SIDES (landing bridge + 24 steps + smooth ramp + balustrades!)
                BuildStaircaseFlight(wallGroup.transform, i, ravenPerches, firePositions);
            }

            // E. Solid Roof Deck (y = 5.30m to y = 5.75m — 24.4 x 24.4m overhanging cleanly!)
            CreateTiledBox("Citadel_RoofDeck", root,
                new Vector3(0f, (RoofBottom + RoofTop) * 0.5f, 0f),
                new Vector3(KeepHalf * 2f + 0.5f, RoofTop - RoofBottom, KeepHalf * 2f + 0.5f),
                _matFloorTile, 4.0f);

            // F. Roof Crenellated Battlements around all 4 sides (with exact 4.8m wide stair openings!)
            float parapetW = KeepHalf - StairWidth * 0.5f; // 9.6m per side segment
            float parapetCenter = StairWidth * 0.5f + parapetW * 0.5f; // 7.2m
            for (int i = 0; i < 4; i++)
            {
                float yaw = i switch { 0 => 0f, 1 => 180f, 2 => 90f, _ => -90f };
                var pg = new GameObject($"Citadel_Parapet_{i}");
                pg.transform.SetParent(root, false);
                pg.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                // Low solid chest-high battlements on left & right of staircase opening
                CreateTiledBox("Parapet_L", pg.transform,
                    new Vector3(-parapetCenter, RoofTop + 0.50f, KeepHalf - 0.30f),
                    new Vector3(parapetW, 1.0f, 0.65f), _matWall, 3.2f);
                CreateTiledBox("Parapet_R", pg.transform,
                    new Vector3(+parapetCenter, RoofTop + 0.50f, KeepHalf - 0.30f),
                    new Vector3(parapetW, 1.0f, 0.65f), _matWall, 3.2f);

                // Merlons (castle tooth crenellations)
                for (int m = 0; m < 3; m++)
                {
                    float mx = StairWidth * 0.5f + 1.6f + m * 2.9f;
                    CreateTiledBox($"Merlon_L_{m}", pg.transform,
                        new Vector3(-mx, RoofTop + 1.26f, KeepHalf - 0.30f),
                        new Vector3(1.15f, 0.52f, 0.68f), _matTrimDark, 2.5f);
                    CreateTiledBox($"Merlon_R_{m}", pg.transform,
                        new Vector3(+mx, RoofTop + 1.26f, KeepHalf - 0.30f),
                        new Vector3(1.15f, 0.52f, 0.68f), _matTrimDark, 2.5f);
                }

                // Flanking brazier pedestals at each rooftop stair entry
                float stairTopX = StairWidth * 0.5f + 0.42f;
                SpawnBrazier($"RoofStair_BrazierL_{i}", root,
                    Quaternion.Euler(0f, yaw, 0f) * new Vector3(-stairTopX, RoofTop, KeepHalf - 0.25f),
                    0.85f, firePositions, intensity: 4.0f, range: 14f);
                SpawnBrazier($"RoofStair_BrazierR_{i}", root,
                    Quaternion.Euler(0f, yaw, 0f) * new Vector3(+stairTopX, RoofTop, KeepHalf - 0.25f),
                    0.85f, firePositions, intensity: 4.0f, range: 14f);
            }

            // G. 4 Corner Turrets (strong medieval silhouette framing all 4 corners!)
            Vector3[] corners =
            {
                new Vector3(-KeepHalf, 0f, -KeepHalf),
                new Vector3(+KeepHalf, 0f, -KeepHalf),
                new Vector3(-KeepHalf, 0f, +KeepHalf),
                new Vector3(+KeepHalf, 0f, +KeepHalf)
            };
            for (int c = 0; c < corners.Length; c++)
            {
                Vector3 cp = corners[c];
                CreateTiledBox($"CornerBastion_{c}", root,
                    new Vector3(cp.x, (RoofTop + 2.6f - 1.2f) * 0.5f, cp.z),
                    new Vector3(3.6f, RoofTop + 2.6f + 1.2f, 3.6f), _matWall, 3.2f);
                CreateTiledBox($"CornerBastionCap_{c}", root,
                    new Vector3(cp.x, RoofTop + 2.75f, cp.z),
                    new Vector3(4.1f, 0.42f, 4.1f), _matTrimDark, 3.0f);

                // Turret corner merlons
                float mh = RoofTop + 3.26f;
                foreach (var ox in new[] { -1.45f, 1.45f })
                {
                    foreach (var oz in new[] { -1.45f, 1.45f })
                    {
                        CreateTiledBox($"TurretMerlon_{c}", root,
                            new Vector3(cp.x + ox, mh, cp.z + oz),
                            new Vector3(0.95f, 0.62f, 0.95f), _matTrimDark, 2.2f);
                    }
                }
                // Tall warm corner beacon braziers on roof turrets
                SpawnBrazier($"TurretBeacon_{c}", root, new Vector3(cp.x, RoofTop + 2.96f, cp.z), 1.15f, firePositions, intensity: 5.2f, range: 20f);
                ravenPerches.Add(new Vector3(cp.x + (cp.x > 0 ? -1.4f : 1.4f), mh + 0.35f, cp.z + (cp.z > 0 ? -1.4f : 1.4f)));
            }

            // H. 4 INTERIOR COLUMNS (flush from GroundFloorTop y=0.25 to RoofBottom y=5.30!)
            float interiorColH = RoofBottom - GroundFloorTop;
            Vector2[] innerCols =
            {
                new Vector2(-5.5f, -5.5f), new Vector2(+5.5f, -5.5f),
                new Vector2(-5.5f, +5.5f), new Vector2(+5.5f, +5.5f)
            };
            for (int i = 0; i < innerCols.Length; i++)
            {
                BuildFortressColumn($"InteriorColumn_{i}", root,
                    new Vector3(innerCols[i].x, GroundFloorTop, innerCols[i].y), interiorColH, 0.72f);
            }

            // I. 8 ROOFTOP COLUMNS (4 inner continuations + 4 outer corner tactical cover columns!)
            for (int i = 0; i < innerCols.Length; i++)
            {
                BuildFortressColumn($"RoofColumn_Inner_{i}", root,
                    new Vector3(innerCols[i].x, RoofTop, innerCols[i].y), 3.7f, 0.64f);
                ravenPerches.Add(new Vector3(innerCols[i].x, RoofTop + 3.98f, innerCols[i].y));
            }
            Vector2[] outerRoofCols =
            {
                new Vector2(-9.0f, -9.0f), new Vector2(+9.0f, -9.0f),
                new Vector2(-9.0f, +9.0f), new Vector2(+9.0f, +9.0f)
            };
            for (int i = 0; i < outerRoofCols.Length; i++)
            {
                BuildFortressColumn($"RoofColumn_Outer_{i}", root,
                    new Vector3(outerRoofCols[i].x, RoofTop, outerRoofCols[i].y), 2.8f, 0.56f);
            }

            // J. Central Rooftop Arcane Dais (memorable king-of-the-hill focal point!)
            CreateTiledCylinder("Roof_ArcaneDais", root,
                new Vector3(0f, RoofTop + 0.16f, 0f), new Vector3(3.6f, 0.16f, 3.6f), _matTrimDark);
            var roofRune = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            roofRune.name = "Roof_ArcaneRuneRing";
            roofRune.transform.SetParent(root, false);
            roofRune.transform.position = new Vector3(0f, RoofTop + 0.33f, 0f);
            roofRune.transform.localScale = new Vector3(2.4f, 0.015f, 2.4f);
            roofRune.GetComponent<Renderer>().sharedMaterial = _matArcaneRune;
            UnityEngine.Object.DestroyImmediate(roofRune.GetComponent<Collider>());
        }

        private static void BuildStaircaseFlight(Transform wallGroup, int sideIndex, List<Vector3> ravenPerches, List<Vector3> firePositions)
        {
            float halfW = StairWidth * 0.5f;
            float landingStartZ = KeepHalf;
            float landingEndZ = KeepHalf + LandingLength; // 15.6m
            float landingCenterZ = (landingStartZ + landingEndZ) * 0.5f;
            float slabThick = RoofTop - RoofBottom;

            // Elevated flat landing bridge flush with the roof deck
            CreateTiledBox($"StairLanding_{sideIndex}", wallGroup,
                new Vector3(0f, (RoofBottom + RoofTop) * 0.5f, landingCenterZ),
                new Vector3(StairWidth + 0.5f, slabThick, LandingLength + 0.3f), _matFloorTile, 3.5f);

            // Sturdy left/right landing support piers (leave open walkthrough under landing!)
            CreateTiledBox($"LandingPierL_{sideIndex}", wallGroup,
                new Vector3(-(halfW + 0.12f), RoofBottom * 0.5f - 0.25f, landingEndZ - 0.45f),
                new Vector3(0.75f, RoofBottom + 0.5f, 0.75f), _matTrimDark, 3.0f);
            CreateTiledBox($"LandingPierR_{sideIndex}", wallGroup,
                new Vector3(+(halfW + 0.12f), RoofBottom * 0.5f - 0.25f, landingEndZ - 0.45f),
                new Vector3(0.75f, RoofBottom + 0.5f, 0.75f), _matTrimDark, 3.0f);

            // Side balustrades on landing
            CreateTiledBox($"LandingRailL_{sideIndex}", wallGroup,
                new Vector3(-(halfW + 0.22f), RoofTop + 0.46f, landingCenterZ),
                new Vector3(0.46f, 0.92f, LandingLength + 0.2f), _matWall, 3.0f);
            CreateTiledBox($"LandingRailR_{sideIndex}", wallGroup,
                new Vector3(+(halfW + 0.22f), RoofTop + 0.46f, landingCenterZ),
                new Vector3(0.46f, 0.92f, LandingLength + 0.2f), _matWall, 3.0f);

            // 24 exact stone steps descending straight outward from z=15.6 (y=5.75) to z=26.16 (y=0.0)
            float stepRise = RoofTop / StairSteps;
            float stepTread = StairRun / StairSteps;
            for (int s = 0; s < StairSteps; s++)
            {
                float topY = RoofTop - s * stepRise;
                float zFront = landingEndZ + (s + 1) * stepTread;
                float zCenter = zFront - stepTread * 0.5f;
                // Clean step block seated flush on the sloped masonry stringer (no sawtooth hanging underneath!)
                float blockH = 0.28f;
                var step = CreateTiledBox($"Step_{sideIndex}_{s}", wallGroup,
                    new Vector3(0f, topY - blockH * 0.5f, zCenter),
                    new Vector3(StairWidth, blockH, stepTread + 0.08f), _matStep, 3.0f);
                // Disable per-step collider because we place one buttery-smooth invisible ramp collider over the whole flight!
                var bc = step.GetComponent<BoxCollider>();
                if (bc != null) UnityEngine.Object.DestroyImmediate(bc);
            }

            // Smooth invisible ramp collider aligned flush across all 24 step noses (zero CharacterController jitter!)
            float rampLen = Mathf.Sqrt(StairRun * StairRun + RoofTop * RoofTop);
            float rampAngleDeg = Mathf.Atan2(RoofTop, StairRun) * Mathf.Rad2Deg;
            var ramp = new GameObject($"StairRampCollider_{sideIndex}");
            ramp.transform.SetParent(wallGroup, false);
            ramp.transform.localPosition = new Vector3(0f, RoofTop * 0.5f - 0.14f, landingEndZ + StairRun * 0.5f);
            ramp.transform.localRotation = Quaternion.Euler(rampAngleDeg, 0f, 0f);
            var rbc = ramp.AddComponent<BoxCollider>();
            rbc.size = new Vector3(StairWidth, 0.28f, rampLen + 0.25f);

            // Sloped solid masonry stringer underneath the steps so the side/underneath view looks solid & architectural
            var stringer = CreateTiledBox($"StairStringer_{sideIndex}", wallGroup,
                new Vector3(0f, RoofTop * 0.5f - 0.34f, landingEndZ + StairRun * 0.5f),
                new Vector3(StairWidth + 0.16f, 0.56f, rampLen + 0.35f), _matTrimDark, 3.2f);
            stringer.transform.localRotation = Quaternion.Euler(rampAngleDeg, 0f, 0f);

            // Sloped solid side balustrades flanking the staircase
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                var rail = CreateTiledBox($"StairRail_{sideIndex}_{sgn}", wallGroup,
                    new Vector3(sgn * (halfW + 0.22f), RoofTop * 0.5f + 0.25f, landingEndZ + StairRun * 0.5f),
                    new Vector3(0.46f, 1.05f, rampLen + 0.4f), _matWall, 3.2f);
                rail.transform.localRotation = Quaternion.Euler(rampAngleDeg, 0f, 0f);

                // Support pillar halfway down each stair flight (keeps open arcade look underneath!)
                CreateTiledBox($"StairMidPier_{sideIndex}_{sgn}", wallGroup,
                    new Vector3(sgn * (halfW + 0.18f), RoofTop * 0.25f - 0.2f, landingEndZ + StairRun * 0.5f),
                    new Vector3(0.62f, RoofTop * 0.5f + 0.4f, 0.62f), _matTrimDark, 3.0f);

                // Bottom entry stone plinth + warm torch brazier!
                float footZ = landingEndZ + StairRun + 0.1f;
                CreateTiledBox($"StairFootPillar_{sideIndex}_{sgn}", wallGroup,
                    new Vector3(sgn * (halfW + 0.30f), 0.72f, footZ),
                    new Vector3(0.76f, 1.54f, 0.76f), _matTrimDark, 2.8f);
            }

            // World-space foot brazier lights
            float footWorldZ = landingEndZ + StairRun + 0.1f;
            Vector3 bL = wallGroup.rotation * new Vector3(-(halfW + 0.30f), 1.49f, footWorldZ);
            Vector3 bR = wallGroup.rotation * new Vector3(+(halfW + 0.30f), 1.49f, footWorldZ);
            SpawnBrazier($"StairFootBrazierL_{sideIndex}", wallGroup.parent, bL, 0.78f, firePositions, intensity: 3.6f, range: 13f);
            SpawnBrazier($"StairFootBrazierR_{sideIndex}", wallGroup.parent, bR, 0.78f, firePositions, intensity: 3.6f, range: 13f);

            if (sideIndex == 0 || sideIndex == 2)
            {
                ravenPerches.Add(wallGroup.rotation * new Vector3(halfW + 0.22f, RoofTop + 0.96f, landingCenterZ));
            }
        }

        private static void BuildFortressColumn(string name, Transform parent, Vector3 basePos, float height, float radius)
        {
            var colGo = new GameObject(name);
            colGo.transform.SetParent(parent, false);
            colGo.transform.position = basePos;

            // Local positions relative to colGo (NOT basePos + ...!) so columns sit flush on floor/roof!
            CreateTiledBox("Plinth", colGo.transform, Vector3.up * 0.20f, new Vector3(radius * 2.25f, 0.40f, radius * 2.25f), _matTrimDark, 2.5f);
            CreateTiledCylinder("Shaft", colGo.transform, Vector3.up * (height * 0.5f), new Vector3(radius * 1.75f, height * 0.5f, radius * 1.75f), _matPillar);
            CreateTiledBox("Capital", colGo.transform, Vector3.up * (height - 0.18f), new Vector3(radius * 2.25f, 0.36f, radius * 2.25f), _matTrimDark, 2.5f);
        }

        private static void SpawnBrazier(string name, Transform parent, Vector3 pos, float scale, List<Vector3> firePositions, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            // Iron bowl
            var bowl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bowl.name = "Bowl";
            bowl.transform.SetParent(go.transform, false);
            bowl.transform.localPosition = new Vector3(0f, 0.14f * scale, 0f);
            bowl.transform.localScale = new Vector3(0.62f * scale, 0.14f * scale, 0.62f * scale);
            bowl.GetComponent<Renderer>().sharedMaterial = _matIron;

            // Glowing coal/fire mound
            var ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ember.name = "EmberCore";
            ember.transform.SetParent(go.transform, false);
            ember.transform.localPosition = new Vector3(0f, 0.26f * scale, 0f);
            ember.transform.localScale = new Vector3(0.40f * scale, 0.24f * scale, 0.40f * scale);
            ember.GetComponent<Renderer>().sharedMaterial = _matEmber;
            UnityEngine.Object.DestroyImmediate(ember.GetComponent<Collider>());

            // Warm flickering firelight
            var lightGo = new GameObject("FlameLight");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.65f * scale, 0f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.0f, 0.58f, 0.20f);
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            var flicker = lightGo.AddComponent<TorchFlameFlicker>();
            var so = new SerializedObject(flicker);
            so.FindProperty("baseIntensity").floatValue = intensity;
            so.FindProperty("intensityVariance").floatValue = intensity * 0.16f;
            so.ApplyModifiedProperties();

            firePositions.Add(pos + Vector3.up * (0.30f * scale));
        }

        // =========================================================================
        // 6. BALANCED 6-PLAYER SPAWN POINTS
        // =========================================================================
        private static List<Vector3> BuildSixSpawnPoints(Transform parent, List<Vector3> firePositions)
        {
            var result = new List<Vector3>();
            string[] labels =
            {
                "South-West Approach", "South-East Approach",
                "East Courtyard", "North-East Village",
                "North-West Village", "West Courtyard"
            };
            // Offset 30° from cardinal staircases so nobody spawns directly under someone's nose on the road
            float[] anglesDeg = { -150f, -30f, 30f, 90f, 150f, -90f };
            float[] radii = { 41.0f, 41.0f, 41.5f, 41.0f, 41.0f, 41.5f };

            for (int i = 0; i < 6; i++)
            {
                // Keep exact 60° symmetry around the citadel!
                float hexDeg = 210f + i * 60f;
                float hexRad = hexDeg * Mathf.Deg2Rad;
                float x = Mathf.Cos(hexRad) * radii[i];
                float z = Mathf.Sin(hexRad) * radii[i];
                float y = _terrain != null ? _terrain.SampleHeight(new Vector3(x, 0f, z)) : 0f;
                Vector3 pos = new Vector3(x, y, z);

                var spGo = new GameObject($"SpawnPoint_{i + 1}");
                spGo.transform.SetParent(parent, false);
                spGo.transform.position = pos + Vector3.up * 0.08f;
                Vector3 lookDir = new Vector3(-x, 0f, -z).normalized;
                spGo.transform.rotation = Quaternion.LookRotation(lookDir, Vector3.up);
                var sp = spGo.AddComponent<MultiplayerSpawnPoint>();
                sp.Configure(i + 1, labels[i]);

                // Subtle ancient stone spawn pad flush with terrain so players clearly recognize spawn zones
                var pad = CreateTiledCylinder($"SpawnPad_{i + 1}", parent, pos + Vector3.up * 0.02f, new Vector3(3.2f, 0.06f, 3.2f), _matTrimDark);
                var padRune = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                padRune.name = $"SpawnRune_{i + 1}";
                padRune.transform.SetParent(parent, false);
                padRune.transform.position = pos + Vector3.up * 0.085f;
                padRune.transform.localScale = new Vector3(2.3f, 0.01f, 2.3f);
                padRune.GetComponent<Renderer>().sharedMaterial = _matArcaneRune;
                UnityEngine.Object.DestroyImmediate(padRune.GetComponent<Collider>());

                // Safe flanking cover boulder slightly ahead-right of each spawn (no instant spawn-to-spawn sniping!)
                Vector3 right = Vector3.Cross(Vector3.up, lookDir);
                Vector3 rockPos = pos + lookDir * 5.2f + right * 3.4f;
                SpawnGrounded(NatureDir + $"/Rock_Big_0{(i % 3) + 1}.prefab", parent, rockPos, i * 57f, 2.4f, sinkDepth: 0.35f);

                // Warm lantern brazier beside spawn pad for clear orientation
                Vector3 brPos = pos - right * 2.4f + Vector3.up * 0.02f;
                SpawnBrazier($"SpawnBrazier_{i + 1}", parent, brPos, 0.72f, firePositions, intensity: 3.0f, range: 10f);

                result.Add(pos);
            }
            return result;
        }

        // =========================================================================
        // 7. VILLAGE HOUSES, ARCHES, RUINED WALLS & TACTICAL COVER
        // =========================================================================
        private static void BuildVillageAndCover(Transform parent, List<Vector3> spawnPositions, List<Vector3> ravenPerches, List<Vector3> firePositions)
        {
            // 6 Medieval Nordic houses arranged harmoniously in the outer village ring (clear of roads & spawns!)
            (string prefab, float deg, float dist, float targetH, float yawOffset)[] houses =
            {
                (CastleDir + "/House A.prefab",  22f, 36.5f, 8.2f, 90f),
                (CastleDir + "/House B.prefab",  68f, 38.0f, 8.8f, 180f),
                (CastleDir + "/House A.prefab", 118f, 37.0f, 8.4f, -90f),
                (CastleDir + "/House B.prefab", 162f, 39.0f, 8.6f, 0f),
                (CastleDir + "/House A.prefab", 248f, 37.5f, 8.2f, 90f),
                (CastleDir + "/House B.prefab", 312f, 36.8f, 8.7f, -45f),
            };
            for (int i = 0; i < houses.Length; i++)
            {
                var h = houses[i];
                float rad = h.deg * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Cos(rad) * h.dist, 0f, Mathf.Sin(rad) * h.dist);
                var hGo = SpawnGrounded(h.prefab, parent, p, h.deg + h.yawOffset, h.targetH, sinkDepth: 0.25f);
                if (hGo != null)
                {
                    var b = ComputeBounds(hGo);
                    ravenPerches.Add(new Vector3(b.center.x, b.max.y + 0.08f, b.center.z));

                    // Warm porch brazier near each house facing the citadel
                    Vector3 toCenter = new Vector3(-p.x, 0f, -p.z).normalized;
                    Vector3 brP = p + toCenter * 5.2f;
                    brP.y = SampleY(brP);
                    SpawnBrazier($"HouseBrazier_{i}", parent, brP, 0.72f, firePositions, intensity: 3.2f, range: 12f);
                }
            }

            // 4 Diagonal Ruined Stone Arches at mid-ring (r = 25.5m) framing diagonal lanes & parkour sightlines
            float[] diagDegs = { 45f, 135f, 225f, 315f };
            for (int i = 0; i < diagDegs.Length; i++)
            {
                float rad = diagDegs[i] * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Cos(rad) * 25.5f, 0f, Mathf.Sin(rad) * 25.5f);
                var arch = SpawnGrounded(DungeonDir + "/Arch_A.prefab", parent, p, -diagDegs[i] + 90f, 5.2f, sinkDepth: 0.15f);
                if (arch != null)
                {
                    var b = ComputeBounds(arch);
                    ravenPerches.Add(new Vector3(b.center.x, b.max.y + 0.05f, b.center.z));
                }

                // Flanking mantleable stone steps & broken cover walls
                Vector3 tangent = new Vector3(-Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                Vector3 wallL = p + tangent * 6.8f;
                Vector3 wallR = p - tangent * 6.8f;
                SpawnGrounded(CastleDir + "/Wall.prefab", parent, wallL, -diagDegs[i] + 90f, 2.2f, sinkDepth: 0.18f);
                SpawnGrounded(CastleDir + "/Wall.prefab", parent, wallR, -diagDegs[i] + 90f, 2.2f, sinkDepth: 0.18f);

                // Mantleable low step stones for dynamic movement/parkour
                Vector3 stepPos = p + tangent * 4.2f - new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * 2.8f;
                SpawnGrounded(DungeonDir + "/Step_A.prefab", parent, stepPos, diagDegs[i], 1.15f, sinkDepth: 0.08f);
            }

            // 4 Distant Framing Watchtowers tucked along the outer meadow rim for rich skyline depth
            (string prefab, float deg, float dist, float h)[] towers =
            {
                (CastleDir + "/Tower A.prefab",  52f, 47.5f, 15.5f),
                (CastleDir + "/Tower B.prefab", 128f, 47.5f, 15.0f),
                (CastleDir + "/Tower A.prefab", 232f, 47.5f, 15.2f),
                (CastleDir + "/Tower B.prefab", 308f, 47.5f, 15.6f),
            };
            foreach (var tw in towers)
            {
                float rad = tw.deg * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Mathf.Cos(rad) * tw.dist, 0f, Mathf.Sin(rad) * tw.dist);
                var tGo = SpawnGrounded(tw.prefab, parent, p, tw.deg + 90f, tw.h, sinkDepth: 0.4f);
                if (tGo != null)
                {
                    var b = ComputeBounds(tGo);
                    ravenPerches.Add(new Vector3(b.center.x, b.max.y + 0.08f, b.center.z));
                }
            }
        }

        // =========================================================================
        // 8. 360° MOUNTAIN CLIFF RIM, INVISIBLE ANTI-ESCAPE BOUNDARY & FLORA
        // =========================================================================
        private static void BuildMountainRimAndBoundary(Transform parent)
        {
            var rng = new System.Random(2026);
            string[] cliffs =
            {
                NatureDir + "/Cliff_01.prefab", NatureDir + "/Cliff_02.prefab",
                NatureDir + "/Cliff_03.prefab", NatureDir + "/Cliff_04.prefab",
                NatureDir + "/Cliff_05.prefab"
            };

            // Inner overlapping mountain cliff buttresses deeply embedded into the terrain slope (zero floating undersides!)
            int innerCliffs = 30;
            for (int i = 0; i < innerCliffs; i++)
            {
                float ang = (i / (float)innerCliffs) * Mathf.PI * 2f;
                float dist = 78f + (float)rng.NextDouble() * 10f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                string prefab = cliffs[rng.Next(cliffs.Length)];
                float targetH = 26f + (float)rng.NextDouble() * 16f;
                var cl = SpawnGrounded(prefab, parent, p, (float)rng.NextDouble() * 360f, targetH, sinkDepth: 11.5f);
                ClampMaxHorizontalSpan(cl, 36f, SampleY(p) - 11.5f);
            }

            // Outer monumental alpine peaks deeply rooted in the high ridge
            int outerCliffs = 22;
            for (int i = 0; i < outerCliffs; i++)
            {
                float ang = (i / (float)outerCliffs) * Mathf.PI * 2f + 0.14f;
                float dist = 108f + (float)rng.NextDouble() * 12f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                string prefab = cliffs[rng.Next(cliffs.Length)];
                float targetH = 38f + (float)rng.NextDouble() * 22f;
                var cl = SpawnGrounded(prefab, parent, p, (float)rng.NextDouble() * 360f, targetH, sinkDepth: 16.0f);
                ClampMaxHorizontalSpan(cl, 48f, SampleY(p) - 16.0f);
            }

            // Seamless 32-segment invisible anti-escape boundary ring at r = 53.5m (players can NEVER leave the map!)
            var boundRoot = new GameObject("Arena_InvisibleBoundary");
            boundRoot.transform.SetParent(parent, false);
            const int segs = 32;
            float segWidth = 2f * Mathf.PI * PlayableBoundaryRadius / segs + 1.5f;
            for (int i = 0; i < segs; i++)
            {
                float ang = (i / (float)segs) * Mathf.PI * 2f;
                var seg = new GameObject($"Boundary_{i}");
                seg.transform.SetParent(boundRoot.transform, false);
                seg.transform.position = new Vector3(Mathf.Cos(ang) * PlayableBoundaryRadius, 18f, Mathf.Sin(ang) * PlayableBoundaryRadius);
                seg.transform.rotation = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg + 90f, 0f);
                var bc = seg.AddComponent<BoxCollider>();
                bc.size = new Vector3(segWidth, 40f, 2.0f);
            }
        }

        private static void BuildForestAndFlora(Transform parent, List<Vector3> spawnPositions)
        {
            var rng = new System.Random(777);
            string[] firs =
            {
                NatureDir + "/Fir_01.prefab", NatureDir + "/Fir_02.prefab",
                NatureDir + "/Fir_03.prefab", NatureDir + "/Fir_04.prefab",
                NatureDir + "/Fir_05.prefab"
            };
            string[] broadGreen =
            {
                NatureDir + "/BroadleafTree_01_Green.prefab",
                NatureDir + "/BroadleafTree_02_Green.prefab",
                NatureDir + "/BroadleafTree_03_Green.prefab"
            };
            string[] bushes =
            {
                NatureDir + "/Bush_01_01.prefab", NatureDir + "/Bush_02_01.prefab", NatureDir + "/Bush_03_01.prefab"
            };
            string[] rocks =
            {
                NatureDir + "/Rock_Medium_01.prefab", NatureDir + "/Rock_Medium_02.prefab",
                NatureDir + "/Rock_Medium_03.prefab", NatureDir + "/Stone_Big_01.prefab",
                NatureDir + "/Stone_Big_02.prefab"
            };
            string[] grasses =
            {
                NatureDir + "/Grass_01.prefab", NatureDir + "/Grass_02.prefab", NatureDir + "/Grass_03.prefab"
            };
            string[] flowers =
            {
                NatureDir + "/FlowerMeadow_White.prefab", NatureDir + "/FlowerMeadow_Blue.prefab",
                NatureDir + "/FlowerMeadow_Orange.prefab"
            };

            bool IsClearSpot(Vector3 p, float minSpawnDist)
            {
                // Keep central citadel + apron + 4 cardinal roads totally clean!
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < 21.5f) return false;
                if (Mathf.Abs(p.x) < 4.8f && Mathf.Abs(p.z) < 47f) return false;
                if (Mathf.Abs(p.z) < 4.8f && Mathf.Abs(p.x) < 47f) return false;
                foreach (var sp in spawnPositions)
                {
                    if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(sp.x, sp.z)) < minSpawnDist) return false;
                }
                return true;
            }

            // Dense evergreen pine forest ring framing the arena & climbing foothills
            int firPlaced = 0;
            for (int i = 0; i < 160 && firPlaced < 108; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 30f + (float)rng.NextDouble() * 44f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                if (!IsClearSpot(p, 9.8f)) continue;
                string prefab = firs[rng.Next(firs.Length)];
                float h = 10.5f + (float)rng.NextDouble() * 11.5f;
                SpawnGrounded(prefab, parent, p, (float)rng.NextDouble() * 360f, h, sinkDepth: 0.45f);
                firPlaced++;
            }

            // Hero broadleaf green accent trees for rich silhouette variety
            for (int i = 0; i < 12; i++)
            {
                float ang = (i / 12f) * Mathf.PI * 2f + 0.25f;
                float dist = 31.5f + (float)rng.NextDouble() * 10f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                if (!IsClearSpot(p, 9.0f)) continue;
                SpawnGrounded(broadGreen[rng.Next(broadGreen.Length)], parent, p, (float)rng.NextDouble() * 360f, 9.0f + (float)rng.NextDouble() * 3.5f, sinkDepth: 0.35f);
            }

            // Natural cover boulders & stone clusters across mid/outer field
            for (int i = 0; i < 34; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 22f + (float)rng.NextDouble() * 29f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                if (!IsClearSpot(p, 6.2f)) continue;
                SpawnGrounded(rocks[rng.Next(rocks.Length)], parent, p, (float)rng.NextDouble() * 360f, 1.3f + (float)rng.NextDouble() * 1.8f, sinkDepth: 0.28f);
            }

            // Bushes tucked organically around the forest rim & cover
            for (int i = 0; i < 52; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 20f + (float)rng.NextDouble() * 32f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                if (!IsClearSpot(p, 4.5f)) continue;
                SpawnGrounded(bushes[rng.Next(bushes.Length)], parent, p, (float)rng.NextDouble() * 360f, 1.1f + (float)rng.NextDouble() * 1.0f, sinkDepth: 0.12f, addCollider: false);
            }

            // Grass tufts & wildflowers across meadow
            for (int i = 0; i < 110; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 19f + (float)rng.NextDouble() * 34f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < 17.5f) continue;
                string prefab = (i % 5 == 0) ? flowers[rng.Next(flowers.Length)] : grasses[rng.Next(grasses.Length)];
                SpawnGrounded(prefab, parent, p, (float)rng.NextDouble() * 360f, 0.65f + (float)rng.NextDouble() * 0.65f, sinkDepth: 0.04f, addCollider: false);
            }
        }

        // =========================================================================
        // 9. AMBIENT PARTICLES (LEAVES, EMBERS, ARCANE MOTES, GOD RAYS, BUTTERFLIES)
        // =========================================================================
        private static void BuildAmbientParticles(Transform parent, List<Vector3> firePositions)
        {
            // Drifting leaves across courtyard & village groves
            SpawnRaw(NatureDir + "/FloatingLeafs_Green.prefab", parent, new Vector3(0f, 8f, 0f), 0f, 1.4f);
            SpawnRaw(NatureDir + "/FloatingLeafs_Yellow.prefab", parent, new Vector3(22f, 6f, 20f), 0f, 1.2f);
            SpawnRaw(NatureDir + "/FloatingLeafs_Green.prefab", parent, new Vector3(-22f, 6f, -20f), 0f, 1.2f);
            SpawnRaw(NatureDir + "/GodRays.prefab", parent, new Vector3(0f, 18f, 0f), -42f, 1.3f);
            SpawnRaw(NatureDir + "/ButterflySpawnArea.prefab", parent, new Vector3(26f, 1.2f, -18f), 0f, 1.0f);
            SpawnRaw(NatureDir + "/ButterflySpawnArea.prefab", parent, new Vector3(-26f, 1.2f, 18f), 0f, 1.0f);

            // Arcane drifting dust motes inside the central hall & above rooftop altar
            CreateFloatingMotes("Hall_ArcaneMotes", parent, new Vector3(0f, 2.8f, 0f), new Vector3(14f, 3.6f, 14f),
                new Color(0.55f, 0.85f, 1.0f, 0.55f), 26, 0.14f);
            CreateFloatingMotes("Roof_ArcaneMotes", parent, new Vector3(0f, RoofTop + 2.2f, 0f), new Vector3(6.5f, 3.2f, 6.5f),
                new Color(1.0f, 0.82f, 0.45f, 0.65f), 22, 0.16f);

            // Rising warm ember sparks over every brazier
            foreach (var fp in firePositions)
            {
                CreateEmberSystem(parent, fp);
            }
        }

        private static void CreateFloatingMotes(string name, Transform parent, Vector3 pos, Vector3 boxSize, Color color, int maxParticles, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = 4.5f;
            main.startSpeed = 0.18f;
            main.startSize = size;
            main.startColor = color;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = maxParticles / 4.5f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = boxSize;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (_matParticleSoft != null) rend.sharedMaterial = _matParticleSoft;
        }

        private static void CreateEmberSystem(Transform parent, Vector3 pos)
        {
            var go = new GameObject("BrazierEmbers");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = 1.4f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
            main.startColor = new Color(1.0f, 0.56f, 0.16f, 0.90f);
            main.gravityModifier = -0.18f;
            main.maxParticles = 16;

            var em = ps.emission;
            em.rateOverTime = 8f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 18f;
            sh.radius = 0.22f;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (_matParticleSoft != null) rend.sharedMaterial = _matParticleSoft;
        }

        // =========================================================================
        // 10. INTERACTIVE RAVENS
        // =========================================================================
        private static void BuildRavens(List<Vector3> perchCandidates)
        {
            var crowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrowPrefabPath);
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(RavenControllerPath);
            if (crowPrefab == null || controller == null) return;

            var group = new GameObject("RavensFlock");
            var mgr = group.AddComponent<RavenFlockManager>();
            var perchesParent = new GameObject("Perches");
            perchesParent.transform.SetParent(group.transform, false);

            var perchTransforms = new List<Transform>();
            for (int i = 0; i < perchCandidates.Count; i++)
            {
                var pGo = new GameObject($"Perch_{i}");
                pGo.transform.SetParent(perchesParent.transform, false);
                pGo.transform.position = perchCandidates[i];
                perchTransforms.Add(pGo.transform);
            }

            var mso = new SerializedObject(mgr);
            var pList = mso.FindProperty("perches");
            pList.arraySize = perchTransforms.Count;
            for (int i = 0; i < perchTransforms.Count; i++) pList.GetArrayElementAtIndex(i).objectReferenceValue = perchTransforms[i];
            mso.FindProperty("flockCenter").vector3Value = new Vector3(0f, 16f, 0f);
            mso.FindProperty("minOrbitRadius").floatValue = 16f;
            mso.FindProperty("maxOrbitRadius").floatValue = 38f;
            mso.ApplyModifiedProperties();

            // 10 perched ravens + 4 soaring overhead
            int perchedCount = Mathf.Min(10, perchTransforms.Count);
            for (int i = 0; i < perchedCount; i++)
            {
                var crow = (GameObject)PrefabUtility.InstantiatePrefab(crowPrefab, group.transform);
                crow.name = $"Raven_Perched_{i}";
                crow.transform.position = perchTransforms[i].position;
                crow.transform.rotation = Quaternion.Euler(0f, i * 47f, 0f);
                SetupRavenActor(crow, controller, mgr, startFlying: false, perchTransforms[i]);
            }

            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                var crow = (GameObject)PrefabUtility.InstantiatePrefab(crowPrefab, group.transform);
                crow.name = $"Raven_Soaring_{i}";
                crow.transform.position = new Vector3(Mathf.Cos(ang) * 26f, 19f + i * 2.5f, Mathf.Sin(ang) * 26f);
                crow.transform.rotation = Quaternion.Euler(0f, i * 90f + 90f, 0f);
                SetupRavenActor(crow, controller, mgr, startFlying: true, null);
            }
        }

        private static void SetupRavenActor(GameObject crow, RuntimeAnimatorController controller, RavenFlockManager mgr, bool startFlying, Transform initialPerch)
        {
            var anim = crow.GetComponent<Animator>() ?? crow.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            var ai = crow.GetComponent<RavenAI>() ?? crow.AddComponent<RavenAI>();
            var so = new SerializedObject(ai);
            var soarProp = so.FindProperty("soarOnly");
            if (soarProp != null) soarProp.boolValue = startFlying;
            var perchProp = so.FindProperty("startingPerch");
            if (perchProp != null) perchProp.objectReferenceValue = initialPerch;
            var flockProp = so.FindProperty("flock");
            if (flockProp != null) flockProp.objectReferenceValue = mgr;
            so.ApplyModifiedProperties();
        }

        // =========================================================================
        // 11. PLAYER, MAGE, FPS ARMS, MAGIC, SCARECROW & BUILD SETTINGS
        // =========================================================================
        private static void SetupPlayerAndGameplay(Vector3 firstSpawnPos)
        {
            var player = new GameObject("Player");
            player.tag = "Player";
            player.layer = 2; // Ignore Raycast
            player.transform.position = firstSpawnPos + Vector3.up * 0.15f;
            Vector3 lookToCitadel = new Vector3(-firstSpawnPos.x, 0f, -firstSpawnPos.z).normalized;
            player.transform.rotation = Quaternion.LookRotation(lookToCitadel, Vector3.up);

            var cc = player.AddComponent<CharacterController>();
            cc.height = 2.0f;
            cc.center = new Vector3(0f, 1.0f, 0f);
            cc.radius = 0.4f;
            cc.stepOffset = 0.35f;

            var movement = player.AddComponent<MageMovementController>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(player.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.7f, 0f);
            camGo.transform.localRotation = Quaternion.identity;
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 500f;
            cam.fieldOfView = 68f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();

            var mso = new SerializedObject(movement);
            mso.FindProperty("cameraPivot").objectReferenceValue = camGo.transform;
            mso.FindProperty("playerCamera").objectReferenceValue = cam;
            mso.FindProperty("obstacleMask").intValue = ~(1 << 2);
            mso.ApplyModifiedProperties();

            // Reuse existing tested player setup pipelines
            MageSetupMenu.SetupMage();
            Stage1SetupMenu.SetupHudAndWirePlayer();
            MagicSystemSetupMenu.SetupStage2();

            // Attach FPS Viewmodel Arms + URP Overlay Camera directly in this scene
            AttachFpsArmsToCurrentScene();

            // Attach Esc Pause Menu
            var pauseGo = new GameObject("PauseMenu");
            pauseGo.AddComponent<PauseMenuController>();

            // Place immortal training scarecrow cleanly right outside South-West stairs (visible from Spawn 1!)
            var dummy = GameObject.Find("ScarecrowDummy");
            if (dummy != null)
            {
                Vector3 dPos = new Vector3(-20f, 0f, -15f);
                dPos.y = SampleY(dPos);
                dummy.transform.position = dPos;
            }
        }

        private static void AttachFpsArmsToCurrentScene()
        {
            var player = GameObject.Find("Player");
            if (player == null) return;
            var mainCam = player.GetComponentInChildren<Camera>(true);
            int vmLayer = LayerMask.NameToLayer("Viewmodel");
            if (mainCam == null || vmLayer < 0) return;

            mainCam.cullingMask &= ~(1 << vmLayer);
            var mainCamData = mainCam.GetUniversalAdditionalCameraData();
            mainCamData.renderType = CameraRenderType.Base;
            mainCamData.renderPostProcessing = true;
            mainCamData.cameraStack.RemoveAll(c => c == null || c.name == "ViewmodelCamera");

            var vmCamGo = new GameObject("ViewmodelCamera");
            vmCamGo.transform.SetParent(mainCam.transform, false);
            vmCamGo.transform.localPosition = Vector3.zero;
            vmCamGo.transform.localRotation = Quaternion.identity;
            var vmCam = vmCamGo.AddComponent<Camera>();
            vmCam.cullingMask = 1 << vmLayer;
            vmCam.fieldOfView = 58f;
            vmCam.nearClipPlane = 0.02f;
            vmCam.farClipPlane = 6f;
            vmCam.depth = mainCam.depth + 1;
            var vmCamData = vmCam.GetUniversalAdditionalCameraData();
            vmCamData.renderType = CameraRenderType.Overlay;
            vmCamData.renderPostProcessing = true;
            mainCamData.cameraStack.Add(vmCam);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MageFPSArms.prefab");
            if (prefab == null) return;

            var arms = (GameObject)PrefabUtility.InstantiatePrefab(prefab, mainCam.transform);
            arms.name = "MageFPSArms";
            arms.transform.localPosition = new Vector3(0f, -0.315f, 0.035f);
            arms.transform.localRotation = Quaternion.Euler(3.8f, 0f, 0f);
            arms.transform.localScale = Vector3.one;
            SetLayerRecursively(arms, vmLayer);

            var ctrl = arms.AddComponent<Visuals.MageFPSArmsController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("movement").objectReferenceValue = player.GetComponent<MageMovementController>();
            so.FindProperty("spellCaster").objectReferenceValue = player.GetComponent<Magic.SpellCasterController>();
            so.FindProperty("visualSync").objectReferenceValue = player.GetComponentInChildren<Visuals.MageVisualSync>(true);
            so.FindProperty("viewmodelCamera").objectReferenceValue = vmCam;
            so.ApplyModifiedProperties();
        }

        private static void UpdateBuildSettingsAndMainMenu()
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene("Assets/Scenes/NordicArenaScene.unity", true),
            };
            EditorBuildSettings.scenes = scenes.ToArray();

            if (File.Exists(MainMenuScenePath))
            {
                var menuScene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
                var menuCtrl = UnityEngine.Object.FindAnyObjectByType<MainMenuController>();
                if (menuCtrl != null)
                {
                    var so = new SerializedObject(menuCtrl);
                    so.FindProperty("gameSceneName").stringValue = "NordicFortressScene";
                    so.ApplyModifiedProperties();
                    EditorSceneManager.MarkSceneDirty(menuScene);
                    EditorSceneManager.SaveScene(menuScene, MainMenuScenePath);
                }
            }
        }

        // =========================================================================
        // HELPERS (TILED UVS, TERRAIN GROUNDING, BOUNDS)
        // =========================================================================
        private static float SampleY(Vector3 worldPos)
        {
            return _terrain != null ? _terrain.SampleHeight(worldPos) + _terrain.transform.position.y : 0f;
        }

        private static GameObject CreateTiledBox(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, float metersPerTile)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;

            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var mesh = UnityEngine.Object.Instantiate(mf.sharedMesh);
                Vector3[] v = mesh.vertices;
                Vector3[] n = mesh.normals;
                Vector2[] uv = new Vector2[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 an = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                    if (an.y > 0.6f)
                        uv[i] = new Vector2(v[i].x * size.x / metersPerTile, v[i].z * size.z / metersPerTile);
                    else if (an.x > 0.6f)
                        uv[i] = new Vector2(v[i].z * size.z / metersPerTile, v[i].y * size.y / metersPerTile);
                    else
                        uv[i] = new Vector2(v[i].x * size.x / metersPerTile, v[i].y * size.y / metersPerTile);
                }
                mesh.uv = uv;
                mf.sharedMesh = mesh;
            }
            return go;
        }

        private static GameObject CreateTiledCylinder(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;

            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var mesh = UnityEngine.Object.Instantiate(mf.sharedMesh);
                Vector3[] v = mesh.vertices;
                Vector3[] n = mesh.normals;
                Vector2[] uv = new Vector2[v.Length];
                float circ = Mathf.PI * Mathf.Max(0.2f, scale.x);
                float h = Mathf.Max(0.2f, scale.y * 2f);
                for (int i = 0; i < v.Length; i++)
                {
                    if (Mathf.Abs(n[i].y) > 0.7f)
                        uv[i] = new Vector2(v[i].x * scale.x / 2.2f + 0.5f, v[i].z * scale.z / 2.2f + 0.5f);
                    else
                        uv[i] = new Vector2((Mathf.Atan2(v[i].z, v[i].x) / (Mathf.PI * 2f) + 0.5f) * (circ / 2.6f), (v[i].y + 1f) * 0.5f * (h / 2.6f));
                }
                mesh.uv = uv;
                mf.sharedMesh = mesh;
            }
            return go;
        }

        private static GameObject SpawnRaw(string prefabPath, Transform parent, Vector3 pos, float rotY, float scale)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

        private static GameObject SpawnGrounded(string prefabPath, Transform parent, Vector3 pos, float rotY, float targetHeight, float sinkDepth = 0.05f, bool addCollider = true)
        {
            var go = SpawnRaw(prefabPath, parent, pos, rotY, 1f);
            if (go == null) return null;

            Bounds b = ComputeBounds(go);
            if (targetHeight > 0.05f && b.size.y > 0.01f)
            {
                go.transform.localScale *= (targetHeight / b.size.y);
                b = ComputeBounds(go);
            }

            float groundY = SampleY(pos);
            float shiftY = (groundY - sinkDepth) - b.min.y;
            go.transform.position += new Vector3(0f, shiftY, 0f);

            if (addCollider && go.GetComponentInChildren<Collider>() == null)
            {
                var mf = go.GetComponentInChildren<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
            }
            return go;
        }

        private static void ClampMaxHorizontalSpan(GameObject go, float maxSpan, float targetMinY)
        {
            if (go == null) return;
            Bounds b = ComputeBounds(go);
            float maxXZ = Mathf.Max(b.size.x, b.size.z);
            if (maxXZ > maxSpan && maxXZ > 0.01f)
            {
                float ratio = maxSpan / maxXZ;
                go.transform.localScale *= ratio;
                b = ComputeBounds(go);
                go.transform.position += new Vector3(0f, targetMinY - b.min.y, 0f);
            }
        }

        private static Bounds ComputeBounds(GameObject go)
        {
            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return b;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++) SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
        }
    }
}
