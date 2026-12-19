using System;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.Audio;
using MageArena.Movement;
using MageArena.Multiplayer;
using MageArena.UI;
using MageArena.Visuals;
using MageArena.World;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Builds the upgraded Dark-Fantasy Night Cabin / Modern Club 6-Player Arena (Assets/Scenes/NightClubArenaScene.unity):
    /// - Deep, high-contrast nocturnal dark-fantasy atmosphere (darker night sky/ambient, crisp ACES shadow contrast,
    ///   subtle film grain, dark alpine mist & moonlit shadows cohesive with the rest of the game!)
    /// - Central building: Old weathered rustic wooden & stone cabin with pitched wooden shingle roof, mossy stone
    ///   foundation, chimney smoke, weathered timber porch & side door awnings on the OUTSIDE (zero CLUB sign!);
    ///   sleek, textured modern night club on the INSIDE with 3 entrances (Main Porch Corridor + West/East Emergency Exits).
    /// - High-resolution procedural PBR textures (Albedo + Normal + Emission) across all 18 upgraded Blender models.
    /// - All outdoor lights use medieval lanterns from "Laterns and candles" with warm flickering candlelight & soft shadows.
    /// - Zero training dummy, zero flight cases, zero cocktail tables.
    /// - Diffused realistic volumetric stage spotlight cones + soft penumbra URP SpotLights + shadow-casting stage key light.
    /// - Realistic frosted-glass LED dancefloor tiles switching briskly across 9 ON/OFF dynamic patterns and driving a
    ///   3x3 grid of real colored URP PointLights directly matching the active lit tiles!
    /// - Spatialized 3D Club Music playing from Left & Right PA Speaker Stacks with Club Reverb (AudioReverbFilter),
    ///   live 3-band Biquad EQ (ClubEqFilter), random shuffle playlist (4 user tracks), and interactive [F] DJ Booth!
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NightClubArenaBuilderMenu
    {
        private const string ScenePath = "Assets/Scenes/NightClubArenaScene.unity";
        private const string AlchemyMenuScenePath = "Assets/Scenes/AlchemyMenuScene.unity";
        private const string VolumeProfilePath = "Assets/Configs/NightClubVolumeProfile.asset";
        private const string TerrainDataPath = "Assets/Configs/NightClubTerrainData.asset";
        private const string TerrainLayerDir = "Assets/Configs/TerrainLayers";
        private const string MatDir = "Assets/Materials/NightClub";
        private const string TexDir = "Assets/Textures/NightClub";

        private const string ModDir = "Assets/Models/NightClub/Modular";
        private const string PropDir = "Assets/Models/NightClub/Props";
        private const string NatureDir = "Assets/Idyllic Fantasy Nature/Prefabs";
        private const string NatureTexDir = "Assets/Idyllic Fantasy Nature/Textures/Ground";
        private const string LanternPrefabDir = "Assets/Laterns and candles/Prefabs";
        private const string DungeonPropsDir = "Assets/Multistory Dungeons 2/Prefabs/Props";
        private const string DungeonAlchemyDir = "Assets/Multistory Dungeons 2/Prefabs/Props/Books And Alchemy";
        private const string DungeonFurnitureDir = "Assets/Multistory Dungeons 2/Prefabs/Props/Furniture";
        private const string CrowPrefabPath = "Assets/living birds/resources/lb_crowHQ.prefab";
        private const string RavenControllerPath = "Assets/Animations/RavenAnimator.controller";

        private const float TerrainSize = 260f;
        private const float TerrainHeight = 56f;
        private const float PlayableBoundaryRadius = 53.5f;

        // Cabin/Club center shifted closer to North side of the playable arena
        private static readonly Vector3 ClubWorldOrigin = new Vector3(0f, 0f, 16.0f);
        private const float ClubFloorTop = 0.06f;

        private static Terrain _terrain;
        private static int _nextPhysicalPropId;
        private static Dictionary<string, Material> _clubMats;
        private static Material _matTileOff;
        private static Material _matTileAmber;
        private static Material _matTileCyan;
        private static Material _matTileMagenta;
        private static Material _matTileViolet;
        private static Material _matFloorConcrete;
        private static Material _matSoftParticle;
        private static Material _matHazeParticle;
        private static Material _matDenseClubFogLit;
        private static Material _matDenseClubFogBase;
        private static Material _matSparkleDot;
        private static Material _matVolConeVioletCore;
        private static Material _matVolConeVioletHalo;
        private static Material _matVolConeMagentaCore;
        private static Material _matVolConeMagentaHalo;
        private static Material _matVolConeCyanCore;
        private static Material _matVolConeCyanHalo;
        private static Material _matVolConeAmberCore;
        private static Material _matVolConeAmberHalo;
        private static Material _matVolConeWhiteCore;

        [MenuItem("MageArena/Build Night Club Forest Arena")]
        public static void BuildNightClubArena()
        {
            _nextPhysicalPropId = 0;
            Directory.CreateDirectory("Assets/Configs");
            Directory.CreateDirectory(TerrainLayerDir);
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory("Assets/Scenes");

            // 1. Configure texture import settings (Normal maps, Clamp modes) & build textured PBR URP materials
            ConfigureGeneratedTextureImports();
            CreateAllClubMaterials();

            // 2. Fresh empty scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 3. Dark High-Contrast Nocturnal Dark-Fantasy Lighting, Moonlight Shadows, Fog & URP Volume
            SetupNightAtmosphereAndLighting();

            // 4. Sculpted 260x260m Night Mountain Basin Terrain with paths to all 3 cabin entrances & 6 spawns
            var envRoot = new GameObject("NightClubEnvironment");
            _terrain = BuildTerrainBasin(envRoot.transform);

            // 5. Assemble the Rustic Cabin Exterior / Modern Night Club Interior + Audio Speakers + Interactive DJ Booth
            var clubRoot = new GameObject("NightClub_Building");
            clubRoot.transform.SetParent(envRoot.transform, false);
            clubRoot.transform.position = ClubWorldOrigin;

            var ravenPerches = new List<Vector3>();
            BuildModularNightClub(clubRoot.transform, ravenPerches, out AudioSource leftSpkAudio, out AudioSource rightSpkAudio);

            // 6. Scene-Root Networked ClubMusicSystem (3D Speakers + Club Reverb + 3-Band EQ + Random 8-Track Playlist!)
            BuildClubMusicSystemRoot(leftSpkAudio, rightSpkAudio);

            // 6b. King of the Hill (Царь горы) Scoring Zone + Match-Start Multi-Shot Camera Flythrough (NO Announcer!)
            BuildKothZoneAndMatchStartFlythrough();

            // 7. 6 Balanced Edge MultiplayerSpawnPoints with gothic "Laterns and candles" lamps & natural boulders
            var spawnsRoot = new GameObject("Multiplayer_SpawnPoints");
            spawnsRoot.transform.SetParent(envRoot.transform, false);
            var spawnPositions = BuildSixDecoratedEdgeSpawns(spawnsRoot.transform, ravenPerches);

            // 8. 360-degree Dramatic Background Mountains + Invisible Anti-Escape Perimeter Ring + MapPlayableBounds
            var natureRoot = new GameObject("NightForest_And_Mountains");
            natureRoot.transform.SetParent(envRoot.transform, false);
            BuildMountainBackdropAndBoundary(natureRoot.transform);

            // 9. Tall Nocturnal Pine & Fantasy Tree Forest + Rocks, Bushes & "Laterns and candles" Trail Posts
            BuildTallNightForest(natureRoot.transform, spawnPositions, ravenPerches);

            // 9b. Atmospheric Outdoor Medieval Props from "Multistory Dungeons 2" (Barrels, Benches, Chests, Jugs, Ladder)
            var outdoorDungeonRoot = new GameObject("Outdoor_MultistoryDungeons_Props");
            outdoorDungeonRoot.transform.SetParent(envRoot.transform, false);
            BuildOutdoorDungeonProps(outdoorDungeonRoot.transform, spawnPositions);

            // 10. Atmospheric Night FX (Drifting Low Mist, Subtle Fireflies, Cabin Chimney Smoke)
            var fxRoot = new GameObject("NightAtmosphere_FX");
            fxRoot.transform.SetParent(envRoot.transform, false);
            BuildOutdoorNightFX(fxRoot.transform);

            // 11. Nocturnal Ravens (perched on cabin roof ridge, lantern posts & boulders + soaring over dark pines)
            BuildRavens(ravenPerches);

            // 12. Full Gameplay Wiring (Player + Mage + FPS Arms + HUD + PauseMenu + MultiplayerMatchUI — NO ScarecrowDummy!)
            SetupPlayerAndGameplay(spawnPositions[0]);

            // 13. Save Scene & ensure BuildSettings preserves AlchemyMenuScene at index 0
            EditorSceneManager.SaveScene(scene, ScenePath);
            EnsureSceneInBuildSettings();

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log("[NightClubArena] Built & saved upgraded Dark Cabin / Night Club Arena to " + ScenePath);
        }

        // =========================================================================
        // 1. PBR TEXTURE IMPORTS & HIGH-QUALITY URP MATERIALS
        // =========================================================================
        private static void ConfigureGeneratedTextureImports()
        {
            if (!Directory.Exists(TexDir)) return;
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            foreach (string file in Directory.GetFiles(TexDir, "*.png"))
            {
                string assetPath = file.Replace("\\", "/");
                var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (ti == null) continue;

                bool changed = false;
                bool isNormal = assetPath.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase);
                bool isClamp = assetPath.Contains("LedTileDiffuser") || assetPath.Contains("DjConsole") || assetPath.Contains("VolumetricBeam");
                bool isAlpha = assetPath.Contains("VolumetricBeam");

                if (isNormal && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
                if (isClamp && ti.wrapMode != TextureWrapMode.Clamp)
                {
                    ti.wrapMode = TextureWrapMode.Clamp;
                    changed = true;
                }
                else if (!isClamp && ti.wrapMode != TextureWrapMode.Repeat)
                {
                    ti.wrapMode = TextureWrapMode.Repeat;
                    changed = true;
                }
                if (isAlpha && !ti.alphaIsTransparency)
                {
                    ti.alphaIsTransparency = true;
                    changed = true;
                }
                if (ti.anisoLevel < 4)
                {
                    ti.anisoLevel = 4;
                    changed = true;
                }
                if (changed) ti.SaveAndReimport();
            }
        }

        private static Texture2D LoadTex(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{name}.png");
        }

        private static Texture2D EnsureClubFogPuffTexture()
        {
            Directory.CreateDirectory(TexDir);
            string assetPath = $"{TexDir}/Tex_ClubFogPuff.png";
            if (!File.Exists(assetPath))
            {
                const int sz = 256;
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                var cols = new Color32[sz * sz];
                for (int y = 0; y < sz; y++)
                {
                    float fy = (y / (float)(sz - 1)) * 2f - 1f;
                    for (int x = 0; x < sz; x++)
                    {
                        float fx = (x / (float)(sz - 1)) * 2f - 1f;
                        float r = Mathf.Sqrt(fx * fx + fy * fy);
                        // Smooth radial envelope reaching EXACT 0.0 well before the texture border (r >= 0.88 -> 0)
                        float radial = Mathf.Clamp01(1f - Mathf.SmoothStep(0.08f, 0.88f, r));
                        radial = radial * radial * (3f - 2f * radial);
                        // Subtle organic billowing cloud fBM noise inside the puff
                        float n1 = Mathf.PerlinNoise(x * 0.032f + 11.7f, y * 0.032f + 23.1f);
                        float n2 = Mathf.PerlinNoise(x * 0.070f + 41.3f, y * 0.070f + 7.9f);
                        float cloud = 0.62f + 0.38f * (n1 * 0.68f + n2 * 0.32f);
                        byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(radial * cloud * 255f), 0, 255);
                        cols[y * sz + x] = new Color32(255, 255, 255, a);
                    }
                }
                tex.SetPixels32(cols);
                tex.Apply();
                File.WriteAllBytes(assetPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            }

            var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null && (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp))
            {
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static void CreateAllClubMaterials()
        {
            _clubMats = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            // --- RUSTIC OLD CABIN EXTERIOR MATERIALS (PBR ALBEDO + NORMAL!) ---
            _clubMats["Mat_Cabin_Wood"] = MakeTexturedLit("Mat_Cabin_Wood", new Color(1.08f, 1.02f, 0.96f), 0.16f, 0.0f,
                LoadTex("Tex_CabinWood_Albedo"), LoadTex("Tex_CabinWood_Normal"), normalScale: 1.25f);
            _clubMats["Mat_Cabin_Stone"] = MakeTexturedLit("Mat_Cabin_Stone", new Color(0.95f, 0.96f, 1.00f), 0.14f, 0.0f,
                LoadTex("Tex_CabinStone_Albedo"), LoadTex("Tex_CabinStone_Normal"), normalScale: 1.35f);
            _clubMats["Mat_Cabin_Shingles"] = MakeTexturedLit("Mat_Cabin_Shingles", new Color(1.12f, 1.06f, 1.00f), 0.16f, 0.0f,
                LoadTex("Tex_CabinShingles_Albedo"), LoadTex("Tex_CabinShingles_Normal"), normalScale: 1.35f);
            _clubMats["Mat_Cabin_Iron"] = MakeTexturedLit("Mat_Cabin_Iron", new Color(0.55f, 0.56f, 0.60f), 0.42f, 0.82f,
                LoadTex("Tex_ClubMetal_Albedo"), LoadTex("Tex_ClubMetal_Normal"), normalScale: 0.9f);
            _clubMats["Mat_Cabin_WindowGlow"] = MakeEmissiveLit("Mat_Cabin_WindowGlow",
                new Color(0.65f, 0.40f, 0.18f), new Color(1.0f, 0.52f, 0.14f) * 1.15f, 0.30f, 0.0f);

            // --- MODERN NIGHT CLUB INTERIOR MATERIALS (DEEPER DARK CHARCOAL SO LIGHT COMES STRICTLY FROM FLOOR & SPOTLIGHTS!) ---
            _clubMats["Mat_Club_WallInt"] = MakeTexturedLit("Mat_Club_WallInt", new Color(0.46f, 0.46f, 0.52f), 0.22f, 0.08f,
                LoadTex("Tex_ClubFloor_Albedo"), LoadTex("Tex_ClubFloor_Normal"), normalScale: 0.75f);
            _clubMats["Mat_Club_Acoustic"] = MakeTexturedLit("Mat_Club_Acoustic", new Color(0.50f, 0.50f, 0.55f), 0.14f, 0.0f,
                LoadTex("Tex_ClubAcoustic_Albedo"), LoadTex("Tex_ClubAcoustic_Normal"), normalScale: 1.35f);
            _clubMats["Mat_Club_MetalDark"] = MakeTexturedLit("Mat_Club_MetalDark", new Color(0.62f, 0.64f, 0.68f), 0.58f, 0.82f,
                LoadTex("Tex_ClubMetal_Albedo"), LoadTex("Tex_ClubMetal_Normal"), normalScale: 0.95f);
            _clubMats["Mat_Club_TrussAlu"] = MakeTexturedLit("Mat_Club_TrussAlu", new Color(0.76f, 0.78f, 0.84f), 0.74f, 0.90f,
                LoadTex("Tex_TrussAlu_Albedo"), LoadTex("Tex_TrussAlu_Normal"), normalScale: 0.70f);
            _clubMats["Mat_Club_DiscoMirror"] = MakeTexturedLit("Mat_Club_DiscoMirror", new Color(0.96f, 0.98f, 1.0f), 0.96f, 0.98f,
                LoadTex("Tex_DiscoMirror_Albedo"), LoadTex("Tex_DiscoMirror_Normal"), normalScale: 1.15f);
            _clubMats["Mat_Club_SpeakerBox"] = MakeTexturedLit("Mat_Club_SpeakerBox", new Color(0.58f, 0.58f, 0.62f), 0.26f, 0.10f,
                LoadTex("Tex_SpeakerBox_Albedo"), LoadTex("Tex_SpeakerBox_Normal"), normalScale: 1.25f);
            _clubMats["Mat_Club_SpeakerGrill"] = MakeTexturedLit("Mat_Club_SpeakerGrill", new Color(0.68f, 0.68f, 0.74f), 0.56f, 0.78f,
                LoadTex("Tex_SpeakerGrill_Albedo"), LoadTex("Tex_SpeakerGrill_Normal"), normalScale: 1.50f);
            _clubMats["Mat_Club_SpeakerCone"] = MakeTexturedLit("Mat_Club_SpeakerCone", new Color(0.72f, 0.72f, 0.76f), 0.44f, 0.22f,
                LoadTex("Tex_SpeakerCone_Albedo"), LoadTex("Tex_SpeakerCone_Normal"), normalScale: 1.25f);
            _clubMats["Mat_Club_WoodBar"] = MakeTexturedLit("Mat_Club_WoodBar", new Color(0.68f, 0.64f, 0.60f), 0.54f, 0.04f,
                LoadTex("Tex_WoodBar_Albedo"), LoadTex("Tex_WoodBar_Normal"), normalScale: 0.95f);
            _clubMats["Mat_Club_StageDeck"] = MakeTexturedLit("Mat_Club_StageDeck", new Color(0.52f, 0.52f, 0.58f), 0.44f, 0.16f,
                LoadTex("Tex_ClubFloor_Albedo"), LoadTex("Tex_ClubFloor_Normal"), normalScale: 0.95f);
            _clubMats["Mat_Club_Carpet"] = MakeTexturedLit("Mat_Club_Carpet", new Color(0.92f, 0.88f, 0.88f), 0.10f, 0.0f,
                LoadTex("Tex_ClubCarpet_Albedo"), LoadTex("Tex_ClubCarpet_Normal"), normalScale: 1.0f);
            _clubMats["Mat_Club_VelvetRope"] = MakeLit("Mat_Club_VelvetRope", new Color(0.54f, 0.055f, 0.11f), 0.24f, 0.0f);
            _clubMats["Mat_Club_Brass"] = MakeTexturedLit("Mat_Club_Brass", new Color(0.84f, 0.66f, 0.28f), 0.72f, 0.88f,
                LoadTex("Tex_TrussAlu_Albedo"), LoadTex("Tex_TrussAlu_Normal"), normalScale: 0.45f);

            // Detailed UV-Mapped DJ Console Plate (Albedo + Emissive CDJ rings, waveforms & VU bars!)
            var djCon = MakeTexturedLit("Mat_Club_DJConsole", Color.white, 0.52f, 0.48f,
                LoadTex("Tex_DjConsole_Albedo"), null, 0f);
            var djConEm = LoadTex("Tex_DjConsole_Emission");
            if (djConEm != null)
            {
                djCon.EnableKeyword("_EMISSION");
                djCon.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
                djCon.SetTexture("_EmissionMap", djConEm);
                djCon.SetColor("_EmissionColor", Color.white * 2.4f);
                EditorUtility.SetDirty(djCon);
            }
            _clubMats["Mat_Club_DJConsole"] = djCon;

            // Hero glowing DJ booth frosted panels & subtle accents
            var tileAl = LoadTex("Tex_LedTileDiffuser_Albedo");
            var tileNm = LoadTex("Tex_LedTileDiffuser_Normal");
            var tileEm = LoadTex("Tex_LedTileDiffuser_Emission");

            var djGlow = MakeLedTileMat("Mat_Club_DJGlow", new Color(0.82f, 0.72f, 0.58f), new Color(1.0f, 0.72f, 0.36f) * 2.15f, tileAl, tileNm, tileEm, emit: true, glassGloss: 0.25f);
            _clubMats["Mat_Club_DJGlow"] = djGlow;

            // Realistic Frosted-Acrylic LED Dancefloor Tile Materials (Custom MageArena/ClubLedTile shader!)
            _clubMats["Mat_Club_TileGlow"] = MakeLedTileMat("Mat_Club_TileGlow", new Color(0.24f, 0.25f, 0.28f), new Color(0.95f, 0.95f, 1.0f) * 2.8f, tileAl, tileNm, tileEm);
            _matTileOff = MakeLedTileMat("Mat_Club_TileOff", new Color(0.18f, 0.19f, 0.23f), Color.black, tileAl, tileNm, tileEm, emit: false);
            _matTileAmber = MakeLedTileMat("Mat_Club_TileAmber", new Color(0.28f, 0.24f, 0.18f), new Color(1.00f, 0.72f, 0.24f) * 3.1f, tileAl, tileNm, tileEm);
            _matTileCyan = MakeLedTileMat("Mat_Club_TileCyan", new Color(0.16f, 0.26f, 0.30f), new Color(0.16f, 0.80f, 1.00f) * 3.1f, tileAl, tileNm, tileEm);
            _matTileMagenta = MakeLedTileMat("Mat_Club_TileMagenta", new Color(0.30f, 0.16f, 0.26f), new Color(1.00f, 0.20f, 0.76f) * 3.1f, tileAl, tileNm, tileEm);
            _matTileViolet = MakeLedTileMat("Mat_Club_TileViolet", new Color(0.24f, 0.16f, 0.30f), new Color(0.62f, 0.26f, 1.00f) * 3.1f, tileAl, tileNm, tileEm);

            _clubMats["Mat_Club_NeonPink"] = MakeEmissiveLit("Mat_Club_NeonPink",
                new Color(1.0f, 0.24f, 0.78f), new Color(1.0f, 0.18f, 0.74f) * 3.6f, 0.80f, 0.0f);
            _clubMats["Mat_Club_NeonCyan"] = MakeEmissiveLit("Mat_Club_NeonCyan",
                new Color(0.20f, 0.84f, 1.0f), new Color(0.16f, 0.80f, 1.0f) * 3.6f, 0.80f, 0.0f);
            _clubMats["Mat_Club_NeonAmber"] = MakeEmissiveLit("Mat_Club_NeonAmber",
                new Color(1.0f, 0.72f, 0.26f), new Color(1.0f, 0.64f, 0.18f) * 3.0f, 0.80f, 0.0f);
            _clubMats["Mat_Club_NeonExit"] = MakeEmissiveLit("Mat_Club_NeonExit",
                new Color(0.20f, 1.0f, 0.45f), new Color(0.15f, 1.0f, 0.40f) * 3.6f, 0.80f, 0.0f);
            _clubMats["Mat_Club_LedLens"] = MakeEmissiveLit("Mat_Club_LedLens",
                new Color(0.90f, 0.82f, 1.0f), new Color(0.80f, 0.54f, 1.0f) * 5.0f, 0.90f, 0.0f);
            _clubMats["Mat_Club_LaptopScreen"] = MakeEmissiveLit("Mat_Club_LaptopScreen",
                new Color(0.55f, 0.84f, 1.0f), new Color(0.38f, 0.74f, 1.0f) * 2.5f, 0.85f, 0.0f);

            // Polished textured dark club floor slab
            _matFloorConcrete = MakeTexturedLit("Mat_Club_FloorConcrete", new Color(0.56f, 0.56f, 0.62f), 0.66f, 0.14f,
                LoadTex("Tex_ClubFloor_Albedo"), LoadTex("Tex_ClubFloor_Normal"), normalScale: 0.95f);
            _matFloorConcrete.SetTextureScale("_BaseMap", new Vector2(5f, 5f));
            _matFloorConcrete.SetTextureScale("_BumpMap", new Vector2(5f, 5f));
            EditorUtility.SetDirty(_matFloorConcrete);

            // Soft particle, outdoor haze & dense dark indoor club smoke fog materials
            var partShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var partLitShader = Shader.Find("Universal Render Pipeline/Particles/Lit");
            var softTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/VFX/SoftParticle.png");
            var fogPuffTex = EnsureClubFogPuffTexture();
            _matSoftParticle = MakeParticleMat("Mat_Club_SoftParticle", partShader, softTex, additive: true, Color.white);
            _matHazeParticle = MakeParticleMat("Mat_Club_HazeParticle", partShader, fogPuffTex != null ? fogPuffTex : softTex, additive: false, new Color(0.70f, 0.76f, 0.92f, 0.28f));

            // 1) REAL-LIT Dense Club Fog (Custom MageArena/ClubDenseFog shader) — ZERO square edges, ZERO skybox specular leak,
            //    dark unlit corners, and silky soft depth-faded clouds lit STRICTLY by LED dancefloor & overhead spotlights!
            var denseFogShader = Shader.Find("MageArena/ClubDenseFog");
            if (denseFogShader != null)
            {
                string fogPath = $"{MatDir}/Mat_Club_DenseFogLit.mat";
                _matDenseClubFogLit = AssetDatabase.LoadAssetAtPath<Material>(fogPath);
                if (_matDenseClubFogLit == null)
                {
                    _matDenseClubFogLit = new Material(denseFogShader);
                    AssetDatabase.CreateAsset(_matDenseClubFogLit, fogPath);
                }
                else
                {
                    _matDenseClubFogLit.shader = denseFogShader;
                }
                _matDenseClubFogLit.SetTexture("_BaseMap", fogPuffTex != null ? fogPuffTex : softTex);
                _matDenseClubFogLit.SetColor("_BaseColor", new Color(0.86f, 0.88f, 0.96f, 1.0f));
                _matDenseClubFogLit.SetColor("_AmbientFog", new Color(0.055f, 0.060f, 0.095f, 1.0f));
                _matDenseClubFogLit.SetFloat("_LightScatter", 0.72f);
                _matDenseClubFogLit.SetFloat("_MaxLightClamp", 0.65f);
                _matDenseClubFogLit.SetFloat("_SoftFadeDist", 1.55f);
                _matDenseClubFogLit.renderQueue = 3045;
                EditorUtility.SetDirty(_matDenseClubFogLit);
            }
            else
            {
                _matDenseClubFogLit = MakeParticleMat("Mat_Club_DenseFogLit", partShader, fogPuffTex != null ? fogPuffTex : softTex, additive: false, new Color(0.28f, 0.30f, 0.38f, 1.00f));
            }

            // 2) Visible smoky atmospheric base fog (Unlit + soft particles + organic cloud puff texture!)
            _matDenseClubFogBase = MakeParticleMat("Mat_Club_DenseFogBase", partShader, fogPuffTex != null ? fogPuffTex : softTex, additive: false, Color.white);
            _matDenseClubFogBase.SetFloat("_SoftParticlesEnabled", 1f);
            _matDenseClubFogBase.EnableKeyword("_SOFTPARTICLES_ON");
            _matDenseClubFogBase.SetVector("_SoftParticleFadeParams", new Vector4(0.0f, 1.45f, 0f, 0f));
            _matDenseClubFogBase.renderQueue = 3035;
            EditorUtility.SetDirty(_matDenseClubFogBase);

            _matSparkleDot = MakeParticleMat("Mat_Club_DiscoSparkleDot", partShader, softTex, additive: true, new Color(0.96f, 0.97f, 1.0f, 0.52f));

            // True View-Dependent Fresnel-Softened Diffused Volumetric Spotlight Beam Materials (vivid cutting through dense club fog!)
            _matVolConeVioletCore = MakeVolumetricConeMat("Mat_Club_VolConeVioletCore", null, new Color(0.68f, 0.36f, 1.00f, 0.34f), fresnelPower: 1.95f);
            _matVolConeVioletHalo = MakeVolumetricConeMat("Mat_Club_VolConeVioletHalo", null, new Color(0.56f, 0.30f, 1.00f, 0.17f), fresnelPower: 2.75f);
            _matVolConeMagentaCore = MakeVolumetricConeMat("Mat_Club_VolConeMagentaCore", null, new Color(1.00f, 0.24f, 0.80f, 0.32f), fresnelPower: 1.95f);
            _matVolConeMagentaHalo = MakeVolumetricConeMat("Mat_Club_VolConeMagentaHalo", null, new Color(1.00f, 0.20f, 0.76f, 0.16f), fresnelPower: 2.75f);
            _matVolConeCyanCore = MakeVolumetricConeMat("Mat_Club_VolConeCyanCore", null, new Color(0.22f, 0.84f, 1.00f, 0.32f), fresnelPower: 1.95f);
            _matVolConeCyanHalo = MakeVolumetricConeMat("Mat_Club_VolConeCyanHalo", null, new Color(0.18f, 0.76f, 1.00f, 0.16f), fresnelPower: 2.75f);
            _matVolConeAmberCore = MakeVolumetricConeMat("Mat_Club_VolConeAmberCore", null, new Color(1.00f, 0.72f, 0.30f, 0.35f), fresnelPower: 1.95f);
            _matVolConeAmberHalo = MakeVolumetricConeMat("Mat_Club_VolConeAmberHalo", null, new Color(1.00f, 0.64f, 0.24f, 0.17f), fresnelPower: 2.75f);
            _matVolConeWhiteCore = MakeVolumetricConeMat("Mat_Club_VolConeWhiteCore", null, new Color(0.95f, 0.97f, 1.00f, 0.22f), fresnelPower: 2.25f);

            AssetDatabase.SaveAssets();
        }

        private static Material MakeLit(string name, Color baseColor, float smoothness, float metallic)
        {
            string path = $"{MatDir}/{name}.mat";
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
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.SetTexture("_BaseMap", null);
            mat.SetTexture("_BumpMap", null);
            mat.SetTexture("_EmissionMap", null);
            mat.DisableKeyword("_NORMALMAP");
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeTexturedLit(string name, Color tint, float smoothness, float metallic, Texture2D albedo, Texture2D normal, float normalScale)
        {
            var mat = MakeLit(name, tint, smoothness, metallic);
            if (albedo != null) mat.SetTexture("_BaseMap", albedo);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", normalScale);
                mat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeLedTileMat(string name, Color baseColor, Color hdrEmission, Texture2D albedo, Texture2D normal, Texture2D emMask, bool emit = true, float glassGloss = 0.58f)
        {
            string path = $"{MatDir}/{name}.mat";
            var tileShader = Shader.Find("MageArena/ClubLedTile");
            if (tileShader == null)
            {
                var fb = MakeTexturedLit(name, baseColor, 0.86f, 0.05f, albedo, normal, 0.9f);
                fb.EnableKeyword("_EMISSION");
                fb.SetColor("_EmissionColor", emit ? hdrEmission : Color.black);
                EditorUtility.SetDirty(fb);
                return fb;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(tileShader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = tileShader;
            }
            if (albedo != null) mat.SetTexture("_BaseMap", albedo);
            if (emMask != null) mat.SetTexture("_EmissionMap", emMask);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_EmissionColor", emit ? hdrEmission : Color.black);
            mat.SetFloat("_GlassGloss", glassGloss);
            mat.SetFloat("_CoreHotness", 0.26f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeEmissiveLit(string name, Color baseColor, Color hdrEmission, float smoothness, float metallic)
        {
            var mat = MakeLit(name, baseColor, smoothness, metallic);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            mat.SetColor("_EmissionColor", hdrEmission);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeParticleMat(string name, Shader shader, Texture2D tex, bool additive, Color color)
        {
            string path = $"{MatDir}/{name}.mat";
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
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_ReceiveFog", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_SrcBlendAlpha", 1);
            mat.SetInt("_DstBlendAlpha", additive ? 1 : (int)BlendMode.OneMinusSrcAlpha);
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.SetShaderPassEnabled("SHADOWCASTER", false);
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_Color", color);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTexture("_MainTex", tex);
            }
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeVolumetricConeMat(string name, Texture2D gradientTex, Color color, float fresnelPower = 2.4f)
        {
            string path = $"{MatDir}/{name}.mat";
            var beamShader = Shader.Find("MageArena/ClubVolumetricBeam");
            if (beamShader == null)
            {
                var fallback = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                var fm = MakeParticleMat(name, fallback, gradientTex, additive: true, color);
                fm.renderQueue = 3100;
                EditorUtility.SetDirty(fm);
                return fm;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(beamShader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = beamShader;
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_FresnelPower", fresnelPower);
            mat.SetFloat("_VerticalPower", 1.95f);
            mat.SetFloat("_TopFade", 0.12f);
            mat.SetFloat("_HazeSpeed", 0.35f);
            mat.renderQueue = 3100;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void RemapClubMaterials(GameObject go)
        {
            if (go == null || _clubMats == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    string mName = shared[i].name;
                    foreach (var kv in _clubMats)
                    {
                        if (mName.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase))
                        {
                            shared[i] = kv.Value;
                            changed = true;
                            break;
                        }
                    }
                }
                if (changed) r.sharedMaterials = shared;
            }
        }

        // =========================================================================
        // 2. DARK HIGH-CONTRAST NIGHT ATMOSPHERE, MOONLIGHT SHADOWS & DARK-FANTASY GRADE
        // =========================================================================
        private static void SetupNightAtmosphereAndLighting()
        {
            // Bright crisp cool silver moonlight illuminating the entire outdoor forest, cabin exterior & props cleanly,
            // while TwoSided cabin roof & walls block 100% of moonlight from entering the dark club interior!
            var moonLightGo = new GameObject("Moonlight_DirectionalLight");
            moonLightGo.transform.rotation = Quaternion.Euler(34f, -148f, 0f);
            var moonLight = moonLightGo.AddComponent<Light>();
            moonLight.type = LightType.Directional;
            moonLight.color = new Color(0.66f, 0.80f, 1.00f);
            moonLight.intensity = 1.28f;
            moonLight.shadows = LightShadows.Soft;
            moonLight.shadowStrength = 0.96f;
            moonLight.shadowBias = 0.03f;
            moonLight.shadowNormalBias = 0.25f;
            RenderSettings.sun = moonLight;

            // Keep ambient identical & low so inside the enclosed club stays 100% dark outside floor & spotlights!
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.048f, 0.065f, 0.120f);
            RenderSettings.ambientEquatorColor = new Color(0.026f, 0.032f, 0.060f);
            RenderSettings.ambientGroundColor = new Color(0.011f, 0.013f, 0.022f);
            RenderSettings.reflectionIntensity = 0.44f;

            // Crisp atmospheric midnight outdoor fog (clear enough to read the forest, yard & props cleanly; misty around distant peaks!)
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.026f, 0.042f, 0.080f);
            RenderSettings.fogDensity = 0.0066f;

            // Dedicated Starry Night Skybox with crisp twinkling stars, subtle Milky Way nebula & soft lunar halo!
            var starryShader = Shader.Find("MageArena/NightStarrySkybox");
            if (starryShader != null)
            {
                string skyPath = MatDir + "/Mat_NightClub_StarrySky.mat";
                var skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
                if (skyMat == null)
                {
                    skyMat = new Material(starryShader);
                    AssetDatabase.CreateAsset(skyMat, skyPath);
                }
                else
                {
                    skyMat.shader = starryShader;
                }
                skyMat.SetColor("_ZenithColor", new Color(0.008f, 0.016f, 0.046f, 1f));
                skyMat.SetColor("_MidSkyColor", new Color(0.020f, 0.036f, 0.086f, 1f));
                skyMat.SetColor("_HorizonColor", new Color(0.048f, 0.078f, 0.155f, 1f));
                skyMat.SetColor("_GroundColor", new Color(0.010f, 0.015f, 0.028f, 1f));
                skyMat.SetFloat("_StarIntensity", 3.15f);
                skyMat.SetFloat("_TwinkleSpeed", 1.75f);
                skyMat.SetFloat("_MilkyWayIntensity", 0.65f);
                Vector3 moonDir = new Vector3(-28f, 78f, 220f).normalized;
                skyMat.SetVector("_MoonDir", new Vector4(moonDir.x, moonDir.y, moonDir.z, 0f));
                skyMat.SetColor("_MoonHaloColor", new Color(0.36f, 0.52f, 0.88f, 1f));
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }
            else
            {
                var fallbackSkyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/AlchemyMenu/Mat_AlchemyMenu_NightSky.mat");
                if (fallbackSkyMat != null) RenderSettings.skybox = fallbackSkyMat;
            }

            // Luminous Full Moon framed cleanly above the northern mountain peaks
            var moonMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/AlchemyMenu/Mat_AlchemyMenu_Moon.mat");
            var moonDisc = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            moonDisc.name = "FullMoon_Sky";
            UnityEngine.Object.DestroyImmediate(moonDisc.GetComponent<Collider>());
            moonDisc.transform.position = new Vector3(-28f, 78f, 220f);
            moonDisc.transform.localScale = Vector3.one * 22.0f;
            var moonRend = moonDisc.GetComponent<Renderer>();
            moonRend.sharedMaterial = moonMat != null
                ? moonMat
                : MakeEmissiveLit("Mat_Club_MoonFallback", new Color(0.92f, 0.96f, 1.0f), new Color(0.85f, 0.92f, 1.0f) * 3.0f, 0.1f, 0f);
            moonRend.shadowCastingMode = ShadowCastingMode.Off;
            moonRend.receiveShadows = false;

            // URP Global Volume: Dark-Fantasy Filmic ACES Grading + High Shadow Contrast + Moody Bloom + Subtle Grain
            // CRITICAL: Recreate cleanly & call AssetDatabase.AddObjectToAsset for EVERY VolumeComponent so Unity
            // actually serializes them to disk (otherwise Unity saves {fileID: 0} nulls and all post-processing vanishes on 2nd load!).
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) != null)
            {
                AssetDatabase.DeleteAsset(VolumeProfilePath);
            }
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);

            T AddPersistedVolumeComp<T>() where T : VolumeComponent
            {
                var comp = profile.Add<T>(true);
                comp.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(comp, profile);
                EditorUtility.SetDirty(comp);
                return comp;
            }

            var tone = AddPersistedVolumeComp<Tonemapping>();
            tone.mode.Override(TonemappingMode.ACES);

            var colorAdj = AddPersistedVolumeComp<ColorAdjustments>();
            colorAdj.postExposure.Override(0.35f); // Darker nocturnal mood while keeping cabin roof, forest & club lights crisp!
            colorAdj.contrast.Override(25f);       // Deep dark-fantasy contrast with dramatic pools of light!
            colorAdj.saturation.Override(5f);
            colorAdj.colorFilter.Override(new Color(0.95f, 0.96f, 1.00f));

            var smh = AddPersistedVolumeComp<ShadowsMidtonesHighlights>();
            smh.shadows.Override(new Vector4(0.90f, 0.92f, 0.98f, -0.07f));
            smh.midtones.Override(new Vector4(0.98f, 0.98f, 1.01f, 0.00f));
            smh.highlights.Override(new Vector4(1.05f, 1.02f, 0.98f, 0.06f));

            var wb = AddPersistedVolumeComp<WhiteBalance>();
            wb.temperature.Override(-7f);
            wb.tint.Override(2f);

            var bloom = AddPersistedVolumeComp<Bloom>();
            bloom.threshold.Override(0.76f);
            bloom.intensity.Override(0.68f);
            bloom.scatter.Override(0.76f);

            var vig = AddPersistedVolumeComp<Vignette>();
            vig.intensity.Override(0.34f);
            vig.smoothness.Override(0.50f);

            var grain = AddPersistedVolumeComp<FilmGrain>();
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.14f);
            grain.response.Override(0.8f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(VolumeProfilePath, ImportAssetOptions.ForceUpdate);
            profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

            var volGo = new GameObject("NightClub_GlobalVolume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        // =========================================================================
        // 3. SCULPTED 260x260m TERRAIN MOUNTAIN BASIN + NIGHT FOREST PATHS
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

            var lGrass = LoadOrCreateTerrainLayer("Layer_Grass", "Grass/Grass_Albedo.png", "Grass/Grass_Normal.png", new Vector2(10f, 10f));
            var lForest = LoadOrCreateTerrainLayer("Layer_Forest", "Forest/Forest_Albedo.png", "Forest/Forest_Normal.png", new Vector2(12f, 12f));
            var lCobble = LoadOrCreateTerrainLayer("Layer_Cobble", "Cobblestone/Cobblestone_Albedo.png", "Cobblestone/Cobblestone_Normal.png", new Vector2(6f, 6f));
            var lDirtStone = LoadOrCreateTerrainLayer("Layer_DirtStone", "Dirt & Stone/Dirt_Stone_Albedo.png", "Dirt & Stone/Dirt_Stone_Normal.png", new Vector2(8f, 8f));
            var lRock = LoadOrCreateTerrainLayer("Layer_Rock", "Rock/Rock_Albedo.png", "Rock/Rock_Normal.png", new Vector2(16f, 16f));
            tData.terrainLayers = new[] { lGrass, lForest, lCobble, lDirtStone, lRock };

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
                    if (r > 47.5f && r <= 59f)
                    {
                        float ht = Mathf.SmoothStep(0f, 1f, (r - 47.5f) / 11.5f);
                        float roll = (Mathf.PerlinNoise(wx * 0.05f + 19f, wz * 0.05f + 43f) - 0.35f) * 1.8f;
                        h = Mathf.Max(0f, roll * ht + ht * 1.6f);
                    }
                    else if (r > 59f)
                    {
                        float ht = Mathf.Clamp01((r - 59f) / 54f);
                        float baseRim = Mathf.Pow(ht, 1.32f) * 38f + 1.6f;
                        float n1 = Mathf.PerlinNoise(wx * 0.030f + 11.4f, wz * 0.030f + 23.7f);
                        float n2 = Mathf.PerlinNoise(wx * 0.080f + 37.9f, wz * 0.080f + 9.2f);
                        float ridge = Mathf.Abs(n1 - 0.5f) * 2.0f;
                        h = baseRim + (ridge * 14f + n2 * 6.0f) * Mathf.Clamp01((r - 57f) / 20f);
                    }
                    heights[z, x] = Mathf.Clamp01(h / TerrainHeight);
                }
            }
            tData.SetHeights(0, 0, heights);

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

                    float forestNoise = Mathf.PerlinNoise(wx * 0.055f + 4.1f, wz * 0.055f + 12.6f);
                    float wForest = 0.68f + forestNoise * 0.32f;
                    float wGrass = 0.32f * (1f - forestNoise * 0.5f);
                    float wCobble = 0f;
                    float wDirt = 0f;
                    float wRock = 0f;

                    // Rustic dirt/stone cabin clearing & worn forest trails to all 3 cabin entrances
                    float dxClub = Mathf.Max(0f, Mathf.Abs(wx) - 12.5f);
                    float dzClub = wz < -4f ? (-4f - wz) : (wz > 28f ? (wz - 28f) : 0f);
                    float clubApronDist = Mathf.Sqrt(dxClub * dxClub + dzClub * dzClub);
                    float clubApron = 1f - Mathf.Clamp01(clubApronDist / 5.5f);
                    wDirt = Mathf.Max(wDirt, clubApron * 0.72f);
                    wCobble = Mathf.Max(wCobble, clubApron * 0.38f);

                    float frontPath = (Mathf.Abs(wx) < 4.5f && wz < 2f && wz > -36f)
                        ? (1f - Mathf.Clamp01((Mathf.Abs(wx) - 2.4f) / 2.1f)) * (1f - Mathf.Clamp01((-wz - 28f) / 8f))
                        : 0f;
                    wDirt = Mathf.Max(wDirt, frontPath * 0.85f);
                    wCobble = Mathf.Max(wCobble, frontPath * 0.32f);

                    float sideExitPath = (Mathf.Abs(wz - 12.0f) < 3.4f && Mathf.Abs(wx) > 10f && Mathf.Abs(wx) < 44f)
                        ? (1f - Mathf.Clamp01((Mathf.Abs(wz - 12.0f) - 1.8f) / 1.6f))
                        : 0f;
                    wDirt = Mathf.Max(wDirt, sideExitPath * 0.90f);

                    float ringTrail = 1f - Mathf.Clamp01((Mathf.Abs(r - 39.5f) - 1.6f) / 2.4f);
                    wDirt = Mathf.Max(wDirt, ringTrail * 0.80f);

                    float diagSW = DistToSegment(new Vector2(wx, wz), new Vector2(-27f, -35f), new Vector2(-4f, -8f));
                    float diagSE = DistToSegment(new Vector2(wx, wz), new Vector2(27f, -35f), new Vector2(4f, -8f));
                    wDirt = Mathf.Max(wDirt, (1f - Mathf.Clamp01((Mathf.Min(diagSW, diagSE) - 1.6f) / 2.2f)) * 0.85f);

                    if (slope > 15f || r > 64f)
                    {
                        float bySlope = Mathf.Clamp01((slope - 14f) / 14f);
                        float byDist = Mathf.Clamp01((r - 62f) / 18f);
                        wRock = Mathf.Max(bySlope, byDist);
                        wCobble *= (1f - wRock);
                        wDirt *= (1f - wRock * 0.85f);
                        wGrass *= (1f - wRock);
                        wForest *= (1f - wRock * 0.72f);
                    }

                    float pathOverride = Mathf.Clamp01(wCobble + wDirt * 0.85f);
                    wForest *= (1f - pathOverride * 0.86f);
                    wGrass *= (1f - pathOverride * 0.86f);

                    float total = wGrass + wForest + wCobble + wDirt + wRock;
                    if (total < 0.0001f) { wForest = 1f; total = 1f; }
                    alpha[z, x, 0] = wGrass / total;
                    alpha[z, x, 1] = wForest / total;
                    alpha[z, x, 2] = wCobble / total;
                    alpha[z, x, 3] = wDirt / total;
                    alpha[z, x, 4] = wRock / total;
                }
            }
            tData.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(tData);
            AssetDatabase.SaveAssets();

            var tGo = Terrain.CreateTerrainGameObject(tData);
            tGo.name = "Terrain";
            tGo.transform.SetParent(parent, false);
            tGo.transform.position = new Vector3(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);
            var terrain = tGo.GetComponent<Terrain>();
            terrain.detailObjectDistance = 80f;
            terrain.treeDistance = 220f;
            terrain.heightmapPixelError = 4f;
            return terrain;
        }

        private static TerrainLayer LoadOrCreateTerrainLayer(string layerName, string albedoRel, string normalRel, Vector2 tileSize)
        {
            string path = $"{TerrainLayerDir}/{layerName}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer != null) return layer;

            layer = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{NatureTexDir}/{albedoRel}"),
                normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{NatureTexDir}/{normalRel}"),
                tileSize = tileSize,
                normalScale = 0.85f,
                smoothness = 0.12f,
                metallic = 0f
            };
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        // =========================================================================
        // 4. RUSTIC OLD CABIN EXTERIOR + UPGRADED MODERN NIGHT CLUB INTERIOR
        // =========================================================================
        private static void BuildModularNightClub(
            Transform clubRoot,
            List<Vector3> ravenPerches,
            out AudioSource leftSpeakerAudio,
            out AudioSource rightSpeakerAudio)
        {
            var shellRoot = new GameObject("Club_Architecture");
            shellRoot.transform.SetParent(clubRoot, false);

            var floorSlab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorSlab.name = "Club_FloorSlab";
            floorSlab.transform.SetParent(shellRoot.transform, false);
            floorSlab.transform.localPosition = new Vector3(0f, ClubFloorTop - 0.12f, 0f);
            floorSlab.transform.localScale = new Vector3(20.8f, 0.24f, 20.8f);
            floorSlab.GetComponent<Renderer>().sharedMaterial = _matFloorConcrete;

            // Smooth tiny ramp thresholds at Main Porch Entrance & Both Side Exits
            AddInvisibleColliderBox("Threshold_Ramp_South", shellRoot.transform, new Vector3(0f, 0.02f, -15.85f), new Vector3(4.6f, 0.08f, 0.6f), Quaternion.Euler(8f, 0f, 0f));
            AddInvisibleColliderBox("Threshold_Ramp_West", shellRoot.transform, new Vector3(-10.45f, 0.02f, -4.0f), new Vector3(0.7f, 0.08f, 3.2f), Quaternion.Euler(0f, 0f, -8f));
            AddInvisibleColliderBox("Threshold_Ramp_East", shellRoot.transform, new Vector3(+10.45f, 0.02f, -4.0f), new Vector3(0.7f, 0.08f, 3.2f), Quaternion.Euler(0f, 0f, 8f));

            // --- A. PERIMETER WALLS (RUSTIC TIMBER & STONE CABIN OUTSIDE, MODERN CLUB INSIDE!) ---
            // South Front Wall (local Z = -10.0, rotY = 180 -> exterior -Z, interior +Z)
            SpawnClubFbx($"{ModDir}/Club_Wall_MainArch_6m.fbx", shellRoot.transform, "Wall_South_MainArch", new Vector3(0f, 0f, -10.0f), 180f, Vector3.one);
            float[] southFlankX = { -8.25f, -4.75f, 4.75f, 8.25f };
            for (int i = 0; i < southFlankX.Length; i++)
            {
                SpawnClubFbx($"{ModDir}/Club_Wall_Solid_4m.fbx", shellRoot.transform, $"Wall_South_Solid_{i}",
                    new Vector3(southFlankX[i], 0f, -10.0f), 180f, new Vector3(0.875f, 1f, 1f));
            }
            AddInvisibleColliderBox("Col_Wall_South_L", shellRoot.transform, new Vector3(-6.05f, 3.8f, -10.0f), new Vector3(7.9f, 7.6f, 0.72f));
            AddInvisibleColliderBox("Col_Wall_South_R", shellRoot.transform, new Vector3(+6.05f, 3.8f, -10.0f), new Vector3(7.9f, 7.6f, 0.72f));
            AddInvisibleColliderBox("Col_Wall_South_Header", shellRoot.transform, new Vector3(0f, 5.65f, -10.0f), new Vector3(4.3f, 3.9f, 0.72f));

            // Rustic Wooden Cabin Porch & Entryway Corridor (NO CLUB SIGN!)
            SpawnClubFbx($"{ModDir}/Club_Entrance_Corridor.fbx", shellRoot.transform, "Club_MainEntrance_Corridor",
                new Vector3(0f, 0f, -10.0f), 180f, Vector3.one);
            AddInvisibleColliderBox("Col_Corridor_Floor", shellRoot.transform, new Vector3(0f, 0.01f, -12.9f), new Vector3(5.4f, 0.10f, 6.2f));
            AddInvisibleColliderBox("Col_Corridor_WallL", shellRoot.transform, new Vector3(-2.50f, 2.0f, -12.9f), new Vector3(0.48f, 4.0f, 5.8f));
            AddInvisibleColliderBox("Col_Corridor_WallR", shellRoot.transform, new Vector3(+2.50f, 2.0f, -12.9f), new Vector3(0.48f, 4.0f, 5.8f));
            AddInvisibleColliderBox("Col_Corridor_Roof", shellRoot.transform, new Vector3(0f, 4.15f, -13.6f), new Vector3(6.2f, 0.65f, 7.8f));

            // North Rear Wall (behind stage: local Z = +10.0, rotY = 0)
            float[] fiveGrid = { -8f, -4f, 0f, 4f, 8f };
            for (int i = 0; i < fiveGrid.Length; i++)
            {
                SpawnClubFbx($"{ModDir}/Club_Wall_Solid_4m.fbx", shellRoot.transform, $"Wall_North_Solid_{i}",
                    new Vector3(fiveGrid[i], 0f, 10.0f), 0f, Vector3.one);
            }
            AddInvisibleColliderBox("Col_Wall_North", shellRoot.transform, new Vector3(0f, 3.8f, 10.0f), new Vector3(20.4f, 7.6f, 0.72f));

            // West Wall (Emergency Exit #1 at Z = -4.0!)
            for (int i = 0; i < fiveGrid.Length; i++)
            {
                float z = fiveGrid[i];
                bool isExit = Mathf.Approximately(z, -4f);
                string fbx = isExit ? $"{ModDir}/Club_Wall_Doorway_4m.fbx" : $"{ModDir}/Club_Wall_Solid_4m.fbx";
                SpawnClubFbx(fbx, shellRoot.transform, isExit ? "Wall_West_EmergencyExit" : $"Wall_West_Solid_{i}",
                    new Vector3(-10.0f, 0f, z), -90f, Vector3.one);
            }
            AddInvisibleColliderBox("Col_Wall_West_SouthSeg", shellRoot.transform, new Vector3(-10.0f, 3.8f, -7.80f), new Vector3(0.72f, 7.6f, 4.45f));
            AddInvisibleColliderBox("Col_Wall_West_NorthSeg", shellRoot.transform, new Vector3(-10.0f, 3.8f, +3.80f), new Vector3(0.72f, 7.6f, 12.45f));
            AddInvisibleColliderBox("Col_Wall_West_ExitHeader", shellRoot.transform, new Vector3(-10.0f, 5.45f, -4.0f), new Vector3(0.72f, 4.35f, 3.2f));

            // East Wall (Emergency Exit #2 at Z = -4.0!)
            for (int i = 0; i < fiveGrid.Length; i++)
            {
                float z = fiveGrid[i];
                bool isExit = Mathf.Approximately(z, -4f);
                string fbx = isExit ? $"{ModDir}/Club_Wall_Doorway_4m.fbx" : $"{ModDir}/Club_Wall_Solid_4m.fbx";
                SpawnClubFbx(fbx, shellRoot.transform, isExit ? "Wall_East_EmergencyExit" : $"Wall_East_Solid_{i}",
                    new Vector3(+10.0f, 0f, z), 90f, Vector3.one);
            }
            AddInvisibleColliderBox("Col_Wall_East_SouthSeg", shellRoot.transform, new Vector3(+10.0f, 3.8f, -7.80f), new Vector3(0.72f, 7.6f, 4.45f));
            AddInvisibleColliderBox("Col_Wall_East_NorthSeg", shellRoot.transform, new Vector3(+10.0f, 3.8f, +3.80f), new Vector3(0.72f, 7.6f, 12.45f));
            AddInvisibleColliderBox("Col_Wall_East_ExitHeader", shellRoot.transform, new Vector3(+10.0f, 5.45f, -4.0f), new Vector3(0.72f, 4.35f, 3.2f));

            // 4 Interlocking Rough-Hewn Cabin Timber Corner Posts
            SpawnClubFbx($"{ModDir}/Club_Corner_Pillar.fbx", shellRoot.transform, "Corner_SW", new Vector3(-10.0f, 0f, -10.0f), 0f, Vector3.one);
            SpawnClubFbx($"{ModDir}/Club_Corner_Pillar.fbx", shellRoot.transform, "Corner_SE", new Vector3(+10.0f, 0f, -10.0f), 90f, Vector3.one);
            SpawnClubFbx($"{ModDir}/Club_Corner_Pillar.fbx", shellRoot.transform, "Corner_NW", new Vector3(-10.0f, 0f, +10.0f), -90f, Vector3.one);
            SpawnClubFbx($"{ModDir}/Club_Corner_Pillar.fbx", shellRoot.transform, "Corner_NE", new Vector3(+10.0f, 0f, +10.0f), 180f, Vector3.one);

            // Coffered Modern Acoustic Club Ceiling INSIDE + Full Pitched Weathered Rustic Shingle Cabin Roof OUTSIDE!
            var ceilingRoot = new GameObject("Club_Ceiling_And_CabinRoof");
            ceilingRoot.transform.SetParent(shellRoot.transform, false);
            for (int iz = 0; iz < fiveGrid.Length; iz++)
            {
                for (int ix = 0; ix < fiveGrid.Length; ix++)
                {
                    SpawnClubFbx($"{ModDir}/Club_Ceiling_Panel.fbx", ceilingRoot.transform, $"Ceiling_{ix}_{iz}",
                        new Vector3(fiveGrid[ix], 7.60f, fiveGrid[iz]), 0f, Vector3.one);
                }
            }
            AddInvisibleColliderBox("Col_Ceiling_Slab", ceilingRoot.transform, new Vector3(0f, 7.82f, 0f), new Vector3(20.8f, 0.50f, 20.8f));

            // Full Pitched Rustic Wooden Shingle Roof + Gable End-Walls + Stone Chimney!
            SpawnClubFbx($"{ModDir}/Club_Cabin_Roof.fbx", ceilingRoot.transform, "Cabin_PitchedShingle_Roof",
                new Vector3(0f, 7.55f, 0f), 180f, Vector3.one);
            AddInvisibleColliderBox("Col_CabinRoof_SlopeL", ceilingRoot.transform, new Vector3(-5.5f, 10.4f, 0f), new Vector3(12.2f, 0.6f, 22.8f), Quaternion.Euler(0f, 0f, 25.5f));
            AddInvisibleColliderBox("Col_CabinRoof_SlopeR", ceilingRoot.transform, new Vector3(+5.5f, 10.4f, 0f), new Vector3(12.2f, 0.6f, 22.8f), Quaternion.Euler(0f, 0f, -25.5f));

            // Enforce TwoSided shadow casting on ALL cabin shell walls, ceiling & roof so bright outdoor moonlight NEVER leaks inside the dark club!
            foreach (var r in shellRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r.shadowCastingMode == ShadowCastingMode.On)
                {
                    r.shadowCastingMode = ShadowCastingMode.TwoSided;
                }
            }

            // Raven perches along cabin roof ridge & porch peak!
            ravenPerches.Add(ClubWorldOrigin + new Vector3(0f, 13.65f, -7.5f));
            ravenPerches.Add(ClubWorldOrigin + new Vector3(0f, 13.65f, +4.5f));
            ravenPerches.Add(ClubWorldOrigin + new Vector3(-10.8f, 7.85f, -8.0f));
            ravenPerches.Add(ClubWorldOrigin + new Vector3(+10.8f, 7.85f, +6.0f));
            ravenPerches.Add(ClubWorldOrigin + new Vector3(0f, 5.75f, -16.8f));

            // Side Wall Dark Walnut Drink Bar Rails inside the club
            float[] barZ = { -7.9f, 0.1f, 4.1f };
            for (int i = 0; i < barZ.Length; i++)
            {
                SpawnClubFbx($"{ModDir}/Club_SideBar_Rail.fbx", shellRoot.transform, $"SideBar_West_{i}",
                    new Vector3(-9.68f, ClubFloorTop, barZ[i]), -90f, Vector3.one);
                AddInvisibleColliderBox($"Col_SideBar_West_{i}", shellRoot.transform,
                    new Vector3(-9.42f, ClubFloorTop + 0.58f, barZ[i]), new Vector3(0.52f, 1.16f, 4.0f));

                SpawnClubFbx($"{ModDir}/Club_SideBar_Rail.fbx", shellRoot.transform, $"SideBar_East_{i}",
                    new Vector3(+9.68f, ClubFloorTop, barZ[i]), 90f, Vector3.one);
                AddInvisibleColliderBox($"Col_SideBar_East_{i}", shellRoot.transform,
                    new Vector3(+9.42f, ClubFloorTop + 0.58f, barZ[i]), new Vector3(0.52f, 1.16f, 4.0f));
            }

            // --- B. MODERN CLUB INTERIOR HERO ELEMENTS ---
            var interiorRoot = new GameObject("Club_Interior_Hero");
            interiorRoot.transform.SetParent(clubRoot, false);

            // 1. Elevated DJ Stage Platform with illuminated dual staircases & smooth sloped ramp colliders
            SpawnClubFbx($"{PropDir}/Club_Stage_Platform.fbx", interiorRoot.transform, "Club_DJ_Stage",
                new Vector3(0f, ClubFloorTop, 6.50f), 180f, Vector3.one);
            AddInvisibleColliderBox("Col_Stage_MainDeck", interiorRoot.transform, new Vector3(0f, ClubFloorTop + 0.36f, 6.50f), new Vector3(5.42f, 0.72f, 4.42f));
            AddInvisibleColliderBox("Col_Stage_WingL", interiorRoot.transform, new Vector3(-4.55f, ClubFloorTop + 0.36f, 6.95f), new Vector3(3.70f, 0.72f, 3.50f));
            AddInvisibleColliderBox("Col_Stage_WingR", interiorRoot.transform, new Vector3(+4.55f, ClubFloorTop + 0.36f, 6.95f), new Vector3(3.70f, 0.72f, 3.50f));
            AddInvisibleColliderBox("Col_Stage_StairRamp_L", interiorRoot.transform, new Vector3(-3.60f, ClubFloorTop + 0.22f, 4.92f), new Vector3(1.80f, 0.22f, 1.68f), Quaternion.Euler(-25.5f, 0f, 0f));
            AddInvisibleColliderBox("Col_Stage_StairRamp_R", interiorRoot.transform, new Vector3(+3.60f, ClubFloorTop + 0.22f, 4.92f), new Vector3(1.80f, 0.22f, 1.68f), Quaternion.Euler(-25.5f, 0f, 0f));

            // 2. Upgraded Interactive Hexagonal DJ Booth (rotY=180 -> glowing front faces -Z dancefloor!)
            var djBoothGo = SpawnClubFbx($"{PropDir}/Club_DJ_Booth.fbx", interiorRoot.transform, "Club_DJ_Booth",
                new Vector3(0f, ClubFloorTop + 0.72f, 5.55f), 180f, Vector3.one);
            AddInvisibleColliderBox("Col_DJ_Booth", interiorRoot.transform, new Vector3(0f, ClubFloorTop + 0.72f + 0.58f, 5.55f), new Vector3(2.80f, 1.16f, 0.94f));

            // DJ Stand Point behind the decks: localZ = -1.16 -> world Z = 5.55 + 1.16 = 6.71 (0.69m behind Col_DJ_Booth back face 6.02m,
            // giving >20cm clean clearance beyond CharacterController radius+skinWidth=0.48m — ZERO forward/backward camera shake!)
            var djStandGo = new GameObject("DJ_StandPoint");
            djStandGo.transform.SetParent(djBoothGo.transform, false);
            djStandGo.transform.localPosition = new Vector3(0f, 0.08f, -1.16f);
            djStandGo.transform.localRotation = Quaternion.identity;

            var djInteract = djBoothGo.AddComponent<ClubDjBoothInteractable>();
            djInteract.ConfigureInEditor(djStandGo.transform);

            SpawnClubFbx($"{PropDir}/Club_Stage_Monitor.fbx", interiorRoot.transform, "StageMonitor_L",
                new Vector3(-2.15f, ClubFloorTop + 0.72f, 4.88f), 202f, Vector3.one);
            SpawnClubFbx($"{PropDir}/Club_Stage_Monitor.fbx", interiorRoot.transform, "StageMonitor_R",
                new Vector3(+2.15f, ClubFloorTop + 0.72f, 4.88f), 158f, Vector3.one);
            SpawnClubFbx($"{PropDir}/Club_Stage_Monitor.fbx", interiorRoot.transform, "StageMonitor_FloorR",
                new Vector3(+3.05f, ClubFloorTop, 4.05f), 145f, Vector3.one);

            // 3. Massive Twin 3-Tier Concert PA Speaker Stacks WITH 3D SPATIAL AUDIO + CLUB REVERB + 3-BAND EQ!
            leftSpeakerAudio = BuildSpeakerTowerStack(interiorRoot.transform, "SpeakerStack_Left", -1f);
            rightSpeakerAudio = BuildSpeakerTowerStack(interiorRoot.transform, "SpeakerStack_Right", +1f);

            foreach (float side in new[] { -1f, +1f })
            {
                string tag = side < 0 ? "L" : "R";
                var flySpk = SpawnClubFbx($"{PropDir}/Club_Speaker_Top.fbx", interiorRoot.transform, $"FlyingSpeaker_{tag}",
                    new Vector3(side * 4.55f, 4.10f, 2.20f), 180f + side * -12f, Vector3.one * 0.96f);
                flySpk.transform.localRotation = Quaternion.Euler(7f, 180f + side * -12f, 0f);
                CreateMetalRod($"FlyRigRod_{tag}1", interiorRoot.transform, new Vector3(side * 4.30f, 5.95f, 2.20f), 0.025f, 1.05f);
                CreateMetalRod($"FlyRigRod_{tag}2", interiorRoot.transform, new Vector3(side * 4.80f, 5.95f, 2.20f), 0.025f, 1.05f);
            }

            // 4. Realistic Frosted-Glass ON/OFF LED Dancefloor (7x6 = 42 tiles) + 3x3 Real Colored Floor Emitter Lights!
            var dancefloorRoot = new GameObject("Club_LED_Dancefloor");
            dancefloorRoot.transform.SetParent(interiorRoot.transform, false);

            const int cols = 7;
            const int rows = 6;
            const float tilePitch = 1.60f;
            float startX = -((cols - 1) * tilePitch) * 0.5f;
            float startZ = -6.05f;
            Material[] litPaletteMats = { _matTileAmber, _matTileCyan, _matTileMagenta, _matTileViolet };
            Color[] litPaletteCols =
            {
                new Color(1.00f, 0.70f, 0.22f),
                new Color(0.16f, 0.78f, 1.00f),
                new Color(1.00f, 0.18f, 0.74f),
                new Color(0.60f, 0.24f, 1.00f),
            };
            var tileRenderers = new List<Renderer>(cols * rows);

            // Track initial EditMode ON/OFF preview colors per 2x2 light zone (4 wide emitters -> stays 100% within URP 8-light per-object budget!)
            Vector3[] initZoneCol = new Vector3[4];
            float[] initZoneW = new float[4];
            int[] initZoneCnt = new int[4];

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    float tx = startX + c * tilePitch;
                    float tz = startZ + r * tilePitch;
                    var tile = SpawnClubFbx($"{PropDir}/Club_DanceFloor_Tile.fbx", dancefloorRoot.transform, $"LED_Tile_{c}_{r}",
                        new Vector3(tx, ClubFloorTop + 0.004f, tz), 0f, Vector3.one);

                    // Preview crisp ON/OFF checkerboard contrast right in EditMode (half blazing bright, half dark smoked glass!)
                    bool litPreview = ((c + r) & 1) == 0;
                    int colorIdx = ((c / 2) + (r / 2) + (c % 2)) & 3;

                    var rend = tile.GetComponentInChildren<Renderer>();
                    if (rend != null)
                    {
                        var mats = rend.sharedMaterials;
                        Material chosen = litPreview ? litPaletteMats[colorIdx] : _matTileOff;
                        if (mats.Length > 1) mats[1] = chosen;
                        else if (mats.Length == 1) mats[0] = chosen;
                        rend.sharedMaterials = mats;
                        tileRenderers.Add(rend);
                    }

                    int zx = Mathf.Clamp((c * 2) / cols, 0, 1);
                    int zz = Mathf.Clamp((r * 2) / rows, 0, 1);
                    int zIdx = zz * 2 + zx;
                    initZoneCnt[zIdx]++;
                    if (litPreview)
                    {
                        Color pc = litPaletteCols[colorIdx];
                        initZoneCol[zIdx] += new Vector3(pc.r, pc.g, pc.b);
                        initZoneW[zIdx] += 1f;
                    }
                }
            }

            // 2x2 Grid of 4 Real URP Floor Emission PointLights (lighting inside comes STRICTLY from floor & overhead spotlights!)
            var floorLightsRoot = new GameObject("Dancefloor_ColoredLightEmitters");
            floorLightsRoot.transform.SetParent(dancefloorRoot.transform, false);
            var floorZoneLights = new Light[4];
            float[] zoneX = { -3.1f, +3.1f };
            float[] zoneZ = { -4.1f, +0.2f };
            for (int zz = 0; zz < 2; zz++)
            {
                for (int zx = 0; zx < 2; zx++)
                {
                    int zIdx = zz * 2 + zx;
                    Color initC = initZoneW[zIdx] > 0.01f
                        ? new Color(initZoneCol[zIdx].x / initZoneW[zIdx], initZoneCol[zIdx].y / initZoneW[zIdx], initZoneCol[zIdx].z / initZoneW[zIdx])
                        : Color.black;
                    float frac = initZoneW[zIdx] / Mathf.Max(1, initZoneCnt[zIdx]);
                    floorZoneLights[zIdx] = CreateClubPointLight(floorLightsRoot.transform, $"FloorEmitLight_{zx}_{zz}",
                        new Vector3(zoneX[zx], ClubFloorTop + 0.58f, zoneZ[zz]),
                        initC, intensity: frac * 16.0f, range: 11.2f);
                }
            }

            // 5. Giant Faceted Mirror Disco Ball + Realtime ReflectionProbe + Ceiling/Wall Sparkle Dots
            var discoBall = SpawnClubFbx($"{PropDir}/Club_DiscoBall.fbx", interiorRoot.transform, "Club_Hero_DiscoBall",
                new Vector3(0f, 5.42f, -0.35f), 0f, Vector3.one * 1.08f);

            var probeGo = new GameObject("DiscoBall_ReflectionProbe");
            probeGo.transform.SetParent(interiorRoot.transform, false);
            probeGo.transform.localPosition = new Vector3(0f, 5.42f, -0.35f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 256;
            probe.size = new Vector3(22f, 10f, 22f);
            probe.boxProjection = true;
            probe.intensity = 0.92f;
            probe.cullingMask = ~(1 << LayerMask.NameToLayer("Viewmodel"));

            var sparkleRig = BuildDiscoSparkleRig(interiorRoot.transform, new Vector3(0f, 5.42f, -0.35f));

            // 6. Overhead Aluminum Concert Trusses + Realistic Diffused Dual-Cone Stage Spotlights!
            var trussesRoot = new GameObject("Club_Trusses_And_Lights");
            trussesRoot.transform.SetParent(interiorRoot.transform, false);
            var sweepingCones = new List<Transform>();
            var pulseLights = new List<Light>();
            var fixtureRenderers = new List<Renderer>();
            var fixtureColors = new List<Color>();

            float[] trussX = { -6.80f, -3.55f, +3.55f, +6.80f };
            float[] trussSegZ = { -6.0f, -2.0f, +2.0f, +6.0f };
            foreach (float tx in trussX)
            {
                for (int s = 0; s < trussSegZ.Length; s++)
                {
                    SpawnClubFbx($"{PropDir}/Club_Truss_Segment.fbx", trussesRoot.transform, $"Truss_Long_{tx:F0}_{s}",
                        new Vector3(tx, 6.38f, trussSegZ[s]), 90f, Vector3.one);
                }
                CreateMetalRod($"TrussHanger_{tx:F0}_S", trussesRoot.transform, new Vector3(tx, 7.02f, -6.5f), 0.03f, 1.25f);
                CreateMetalRod($"TrussHanger_{tx:F0}_M", trussesRoot.transform, new Vector3(tx, 7.02f, 0.0f), 0.03f, 1.25f);
                CreateMetalRod($"TrussHanger_{tx:F0}_N", trussesRoot.transform, new Vector3(tx, 7.02f, +6.5f), 0.03f, 1.25f);
            }

            foreach (float cx in new[] { -4.0f, 0f, +4.0f })
            {
                SpawnClubFbx($"{PropDir}/Club_Truss_Segment.fbx", trussesRoot.transform, $"Truss_StageCross_{cx:F0}",
                    new Vector3(cx, 5.95f, 7.45f), 0f, Vector3.one);
                SpawnClubFbx($"{PropDir}/Club_Truss_Segment.fbx", trussesRoot.transform, $"Truss_FrontCross_{cx:F0}",
                    new Vector3(cx, 6.55f, -6.60f), 0f, Vector3.one);
            }

            Material[] coneCoreMats = { _matVolConeVioletCore, _matVolConeCyanCore, _matVolConeMagentaCore, _matVolConeAmberCore };
            Material[] coneHaloMats = { _matVolConeVioletHalo, _matVolConeCyanHalo, _matVolConeMagentaHalo, _matVolConeAmberHalo };
            Color[] lensColors =
            {
                new Color(0.62f, 0.34f, 1.00f),
                new Color(0.20f, 0.78f, 1.00f),
                new Color(1.00f, 0.22f, 0.78f),
                new Color(1.00f, 0.70f, 0.24f),
            };

            float[] fixtureZ = { -5.4f, -2.0f, +1.4f, +4.8f };
            int lightIdx = 0;
            foreach (float tx in trussX)
            {
                bool isOuter = Mathf.Abs(tx) > 5f;
                for (int i = 0; i < fixtureZ.Length; i++)
                {
                    float fz = fixtureZ[i];
                    int cIdx = (lightIdx + (isOuter ? 0 : 1)) & 3;
                    float yawInward = tx < 0 ? 18f : -18f;
                    var fix = SpawnClubFbx($"{PropDir}/Club_StageLight.fbx", trussesRoot.transform, $"StageLight_{lightIdx}",
                        new Vector3(tx, 6.18f, fz), 180f + yawInward, Vector3.one);
                    TintFixtureLens(fix, lensColors[cIdx]);
                    var fixRend = fix.GetComponentInChildren<Renderer>();
                    if (fixRend != null) { fixtureRenderers.Add(fixRend); fixtureColors.Add(lensColors[cIdx]); }

                    // Dual-layered ultra-soft diffused light scattering cone!
                    if (i % 2 == 0 || !isOuter)
                    {
                        var coneRig = CreateDiffusedSpotlightRig(
                            trussesRoot.transform, $"DiffusedBeam_{lightIdx}",
                            new Vector3(tx, 5.84f, fz),
                            Quaternion.Euler(14f + (i % 2) * 8f, yawInward * 2.2f, tx < 0 ? 15f : -15f),
                            length: 6.8f, topRadius: 0.14f, bottomRadius: 1.85f,
                            coneCoreMats[cIdx], coneHaloMats[cIdx]);
                        sweepingCones.Add(coneRig.transform);
                    }
                    lightIdx++;
                }
            }

            // Backstage Warm Amber + Violet Diffused Backlights behind DJ Booth
            float[] backX = { -3.6f, -1.35f, +1.35f, +3.6f };
            for (int i = 0; i < backX.Length; i++)
            {
                bool isAmber = i == 0 || i == 3;
                int cIdx = isAmber ? 3 : 0;
                var fix = SpawnClubFbx($"{PropDir}/Club_StageLight.fbx", trussesRoot.transform, $"BackStageLight_{i}",
                    new Vector3(backX[i], 5.75f, 7.35f), 180f, Vector3.one * 1.05f);
                TintFixtureLens(fix, lensColors[cIdx]);
                var bFixRend = fix.GetComponentInChildren<Renderer>();
                if (bFixRend != null) { fixtureRenderers.Add(bFixRend); fixtureColors.Add(lensColors[cIdx]); }

                var coneRig = CreateDiffusedSpotlightRig(
                    trussesRoot.transform, $"BackStageBeam_{i}",
                    new Vector3(backX[i], 5.40f, 7.20f),
                    Quaternion.Euler(-22f, 0f, backX[i] * -2.8f),
                    length: 6.2f, topRadius: 0.16f, bottomRadius: 2.15f,
                    isAmber ? _matVolConeAmberCore : _matVolConeVioletCore,
                    isAmber ? _matVolConeAmberHalo : _matVolConeVioletHalo);
                sweepingCones.Add(coneRig.transform);
            }

            // Soft White Diffused Pinspots aimed at Giant Mirror Disco Ball
            CreateVolumetricLightCone(trussesRoot.transform, "DiscoPinspotCone_L",
                new Vector3(-3.55f, 6.00f, -2.5f),
                Quaternion.LookRotation((new Vector3(0f, 5.42f, -0.35f) - new Vector3(-3.55f, 6.00f, -2.5f)).normalized) * Quaternion.Euler(90f, 0f, 0f),
                length: 4.1f, topRadius: 0.10f, bottomRadius: 1.15f, _matVolConeWhiteCore);
            CreateVolumetricLightCone(trussesRoot.transform, "DiscoPinspotCone_R",
                new Vector3(+3.55f, 6.00f, -2.5f),
                Quaternion.LookRotation((new Vector3(0f, 5.42f, -0.35f) - new Vector3(+3.55f, 6.00f, -2.5f)).normalized) * Quaternion.Euler(90f, 0f, 0f),
                length: 4.1f, topRadius: 0.10f, bottomRadius: 1.15f, _matVolConeWhiteCore);

            // --- C. STRICTLY FLOOR + OVERHEAD SPOTLIGHT INTERIOR LIGHTING (DARKER CLUB, ZERO AMBIENT FILL WASH!) ---
            // 4 FloorZoneLights + 4 Overhead SpotLights = 8 URP lights total (ZERO culling, ALL 4 spots respond to DJ light modes!)
            // [0] Group A: Shadow-Casting Warm Amber Stage Key SpotLight
            pulseLights.Add(CreateClubSpotLight(trussesRoot.transform, "Spot_StageKey_A",
                new Vector3(-1.8f, 6.45f, 1.15f), new Vector3(0.4f, 1.30f, 5.95f),
                new Color(1.0f, 0.78f, 0.44f), intensity: 72f, range: 19f, spotAngle: 82f, innerRatio: 0.24f, castShadows: true));

            // [1] Group B: Electric Violet Backstage SpotLight
            pulseLights.Add(CreateClubSpotLight(trussesRoot.transform, "Spot_StageWash_B",
                new Vector3(+2.0f, 6.50f, 7.10f), new Vector3(-0.5f, 1.20f, 3.60f),
                new Color(0.68f, 0.30f, 1.0f), intensity: 64f, range: 19f, spotAngle: 88f, innerRatio: 0.24f));

            // [2] Group A: Electric Cyan Side/Floor SpotLight illuminating West dancefloor & West potion tables!
            pulseLights.Add(CreateClubSpotLight(trussesRoot.transform, "Spot_FloorWest_A",
                new Vector3(-5.2f, 6.18f, -1.6f), new Vector3(-6.4f, 0.65f, +0.2f),
                new Color(0.18f, 0.80f, 1.0f), intensity: 46f, range: 15f, spotAngle: 76f, innerRatio: 0.24f));

            // [3] Group B: Hot Magenta Side/Floor SpotLight illuminating East dancefloor & East potion tables!
            pulseLights.Add(CreateClubSpotLight(trussesRoot.transform, "Spot_FloorEast_B",
                new Vector3(+5.2f, 6.18f, -1.6f), new Vector3(+6.4f, 0.65f, +0.2f),
                new Color(1.0f, 0.22f, 0.76f), intensity: 46f, range: 15f, spotAngle: 76f, innerRatio: 0.24f));

            // Dim moody warm porch corridor light (separate entryway volume outside main hall)
            CreateClubPointLight(trussesRoot.transform, "Light_Corridor_Warm",
                new Vector3(0f, 3.1f, -12.6f), new Color(1.0f, 0.58f, 0.22f), intensity: 5.5f, range: 8.5f);

            // --- C2. DENSE MULTI-LAYERED INDOOR CLUB FOG (CUSTOM CLUBDENSEFOG SHADER — ZERO QUAD EDGES, DARK & THICK!) ---
            // Layer 1..3: Real-lit seamless billowing club smoke filling floor, mid-air & stage — catches exact floor & spotlight colors!
            CreateDenseClubFogParticles(interiorRoot.transform, "Club_DenseLitFloorFog", new Vector3(0f, 1.15f, -0.4f), new Vector3(17.6f, 2.0f, 17.2f),
                new Color(0.92f, 0.94f, 1.00f, 0.42f), maxParticles: 125, sizeMin: 3.4f, sizeMax: 5.8f, useLitFog: true);
            CreateDenseClubFogParticles(interiorRoot.transform, "Club_DenseLitMidFog", new Vector3(0f, 3.15f, 0.4f), new Vector3(17.8f, 3.0f, 17.0f),
                new Color(0.88f, 0.90f, 1.00f, 0.36f), maxParticles: 125, sizeMin: 3.6f, sizeMax: 6.2f, useLitFog: true);
            CreateDenseClubFogParticles(interiorRoot.transform, "Club_DenseLitStageFog", new Vector3(0f, 2.55f, 5.2f), new Vector3(14.5f, 3.4f, 6.8f),
                new Color(0.95f, 0.88f, 1.00f, 0.42f), maxParticles: 100, sizeMin: 3.2f, sizeMax: 5.6f, useLitFog: true);

            // Layer 4: Subtle upper moody smoke haze near trusses & disco ball
            CreateDenseClubFogParticles(interiorRoot.transform, "Club_DenseLitUpperFog", new Vector3(0f, 5.00f, 0.4f), new Vector3(16.5f, 2.2f, 16.5f),
                new Color(0.85f, 0.88f, 1.00f, 0.28f), maxParticles: 80, sizeMin: 3.6f, sizeMax: 6.0f, useLitFog: true);

            // --- C3. CLUB INTERIOR SIDE TABLES WITH VARIOUS POTIONS ("Multistory Dungeons 2") ---
            BuildClubInteriorPotionTables(interiorRoot.transform);

            // --- D. RUSTIC CABIN EXTERIOR ENTRANCE ("Laterns and candles" LANTERNS, ZERO BOXES/TABLES!) ---
            var entranceExt = new GameObject("Cabin_Entrance_Lanterns_And_Decor");
            entranceExt.transform.SetParent(clubRoot, false);

            // VIP velvet ropes tucked neatly inside the porch entry carpet (physical & knockable!)
            Physics.SyncTransforms();
            foreach (float sx in new[] { -1.86f, +1.86f })
            {
                var rope = SpawnClubFbx($"{PropDir}/Club_VelvetRope_Barrier.fbx", entranceExt.transform, $"VelvetRope_{(sx < 0f ? "L" : "R")}",
                    new Vector3(sx, 0.08f, -12.9f), 90f, Vector3.one);
                if (rope != null)
                {
                    float porchTopY = clubRoot.TransformPoint(new Vector3(0f, 0.06f, 0f)).y;
                    ConvertToPhysicalProp(rope, PropWeightClass.Small, porchTopY + 0.02f);
                }
            }

            // Two Bright Medieval Double Lantern Posts from "Laterns and candles" flanking the Cabin Front Porch!
            // (Range tuned to 18m so front yard glows warmly while keeping the enclosed club hall dark!)
            SpawnMedievalLanternPost(entranceExt.transform, "Cabin_PorchPost_L",
                ClubWorldOrigin + new Vector3(-4.6f, 0f, -18.2f), 195f, useDouble: true, castShadows: false, customIntensity: 32f, customRange: 18f);
            SpawnMedievalLanternPost(entranceExt.transform, "Cabin_PorchPost_R",
                ClubWorldOrigin + new Vector3(+4.6f, 0f, -18.2f), 165f, useDouble: true, castShadows: false, customIntensity: 32f, customRange: 18f);

            // Two Bright Warm Hanging Medieval Lanterns suspended right from the Cabin Porch Front Beam Hooks!
            SpawnHangingMedievalLantern(entranceExt.transform, "Cabin_PorchHangingLantern_L",
                new Vector3(-2.55f, 3.05f, -17.35f), "Latern1.prefab", lightIntensity: 18f, lightRange: 17f);
            SpawnHangingMedievalLantern(entranceExt.transform, "Cabin_PorchHangingLantern_R",
                new Vector3(+2.55f, 3.05f, -17.35f), "Latern1.prefab", lightIntensity: 18f, lightRange: 17f);

            // Bright Warm Hanging Medieval Lanterns under both West & East Cabin Side Door Awnings (range kept to 11.5m so ZERO bleed across interior!)
            SpawnHangingMedievalLantern(entranceExt.transform, "Cabin_WestExitLantern",
                new Vector3(-11.45f, 2.98f, -4.0f), "Latern4.prefab", lightIntensity: 17f, lightRange: 11.8f);
            SpawnHangingMedievalLantern(entranceExt.transform, "Cabin_EastExitLantern",
                new Vector3(+11.45f, 2.98f, -4.0f), "Latern4.prefab", lightIntensity: 17f, lightRange: 11.8f);

            // Natural mossy rocks & forest ferns nestled organically around the rustic cabin stone foundation!
            Vector3[] foundationRocks =
            {
                new Vector3(-7.5f, 0f, -11.3f), new Vector3(+7.8f, 0f, -11.2f),
                new Vector3(-11.4f, 0f, +2.5f), new Vector3(+11.4f, 0f, +3.2f),
                new Vector3(-6.2f, 0f, +11.4f), new Vector3(+6.8f, 0f, +11.4f),
            };
            for (int i = 0; i < foundationRocks.Length; i++)
            {
                Vector3 wp = ClubWorldOrigin + foundationRocks[i];
                SpawnGroundedPrefab($"{NatureDir}/Rock_Medium_0{(i % 3) + 1}.prefab", entranceExt.transform, wp, i * 67f, 1.35f, 0.16f, addCollider: true);
                SpawnGroundedPrefab($"{NatureDir}/Bush_0{(i % 3) + 1}_01.prefab", entranceExt.transform,
                    wp + new Vector3(i % 2 == 0 ? -1.1f : 1.1f, 0f, -0.6f), i * 43f, 1.25f, 0.08f, addCollider: false);
            }

            // --- E. WIRE UPGRADED RUNTIME CLUB ATMOSPHERE CONTROLLER ---
            var clubCtrl = clubRoot.gameObject.AddComponent<ClubAtmosphereController>();
            clubCtrl.ConfigureInEditor(
                discoBall.transform,
                sparkleRig.transform,
                tileRenderers.ToArray(),
                floorZoneLights,
                cols,
                rows,
                sweepingCones.ToArray(),
                pulseLights.ToArray(),
                fixtureRenderers.ToArray(),
                fixtureColors.ToArray());
        }

        private static AudioSource BuildSpeakerTowerStack(Transform parent, string name, float sideSign)
        {
            var stack = new GameObject(name);
            stack.transform.SetParent(parent, false);
            float baseX = sideSign * 5.25f;
            float baseZ = 6.10f;
            float yaw = 180f + sideSign * -6f;

            SpawnClubFbx($"{PropDir}/Club_Speaker_Subwoofer.fbx", stack.transform, "Sub_B1", new Vector3(baseX - 0.62f, ClubFloorTop, baseZ), yaw, Vector3.one * 1.06f);
            SpawnClubFbx($"{PropDir}/Club_Speaker_Subwoofer.fbx", stack.transform, "Sub_B2", new Vector3(baseX + 0.62f, ClubFloorTop, baseZ), yaw, Vector3.one * 1.06f);
            SpawnClubFbx($"{PropDir}/Club_Speaker_Subwoofer.fbx", stack.transform, "Sub_M1", new Vector3(baseX - 0.58f, ClubFloorTop + 1.00f, baseZ + 0.04f), yaw, Vector3.one * 0.98f);
            SpawnClubFbx($"{PropDir}/Club_Speaker_Subwoofer.fbx", stack.transform, "Sub_M2", new Vector3(baseX + 0.58f, ClubFloorTop + 1.00f, baseZ + 0.04f), yaw, Vector3.one * 0.98f);
            SpawnClubFbx($"{PropDir}/Club_Speaker_Top.fbx", stack.transform, "Top_1", new Vector3(baseX - 0.44f, ClubFloorTop + 1.93f, baseZ + 0.06f), yaw, Vector3.one * 1.08f);
            SpawnClubFbx($"{PropDir}/Club_Speaker_Top.fbx", stack.transform, "Top_2", new Vector3(baseX + 0.44f, ClubFloorTop + 1.93f, baseZ + 0.06f), yaw, Vector3.one * 1.08f);
            SpawnClubFbx($"{PropDir}/Club_Speaker_Top.fbx", stack.transform, "RearFill", new Vector3(sideSign * 3.15f, ClubFloorTop + 0.56f, 7.65f), 180f + sideSign * -14f, Vector3.one * 0.88f);

            AddInvisibleColliderBox($"Col_{name}", stack.transform, new Vector3(baseX, ClubFloorTop + 1.85f, baseZ), new Vector3(2.45f, 3.70f, 1.05f));

            // 3D Spatial Audio Emitter positioned squarely on the PA Speaker Stack!
            var spkAudioGo = new GameObject(sideSign < 0 ? "ClubSpeakerAudio_Left" : "ClubSpeakerAudio_Right");
            spkAudioGo.transform.SetParent(stack.transform, false);
            spkAudioGo.transform.localPosition = new Vector3(baseX, ClubFloorTop + 2.15f, baseZ - 0.55f);
            var audioSrc = spkAudioGo.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 1.0f;
            audioSrc.dopplerLevel = 0f;
            audioSrc.minDistance = 5.5f;
            audioSrc.maxDistance = 58f;
            spkAudioGo.AddComponent<ClubEqFilter>();
            var rev = spkAudioGo.AddComponent<AudioReverbFilter>();
            rev.reverbPreset = AudioReverbPreset.User;
            return audioSrc;
        }

        private static void BuildClubMusicSystemRoot(AudioSource leftSpk, AudioSource rightSpk)
        {
            var go = new GameObject("ClubMusicSystem");
            go.AddComponent<NetworkObject>();
            var sys = go.AddComponent<ClubAudioSystem>();
            sys.ConfigureInEditor(leftSpk, rightSpk);
        }

        private static void BuildKothZoneAndMatchStartFlythrough()
        {
            // 1. King of the Hill (Царь горы) interior zone for "Хижина Кобейна"
            var kothGo = new GameObject("ClubKothZone");
            var koth = kothGo.AddComponent<ClubKothZone>();
            koth.ConfigureInEditor(
                centerWorld: ClubWorldOrigin + new Vector3(0f, 3.65f, 0f),
                sizeWorld: new Vector3(19.7f, 8.1f, 19.7f),
                soloDurationSec: 300f);

            // 2. 11-second Match-Start Countdown & Multi-Angle Camera Flythrough (WITHOUT Announcer Voice!)
            var cdGo = new GameObject("MatchStart_CountdownController");
            var cd = cdGo.AddComponent<MatchStartCountdownController>();
            var shots = new[]
            {
                new MatchIntroCameraShot
                {
                    label = "ХИЖИНА КОБЕЙНА",
                    startPos = new Vector3(-7.4f, 4.4f, -21.0f),
                    endPos = new Vector3(+7.4f, 6.2f, -14.5f),
                    lookAtStart = ClubWorldOrigin + new Vector3(0f, 4.8f, -3.0f),
                    lookAtEnd = ClubWorldOrigin + new Vector3(0f, 4.5f, -1.5f),
                    fov = 58f
                },
                new MatchIntroCameraShot
                {
                    label = "ТАНЦПОЛ (+1 ОЧКО/СЕК)",
                    startPos = ClubWorldOrigin + new Vector3(-6.2f, 3.5f, -7.6f),
                    endPos = ClubWorldOrigin + new Vector3(+5.6f, 2.7f, -5.2f),
                    lookAtStart = ClubWorldOrigin + new Vector3(0f, 2.8f, +4.2f),
                    lookAtEnd = ClubWorldOrigin + new Vector3(0f, 3.2f, +2.0f),
                    fov = 62f
                },
                new MatchIntroCameraShot
                {
                    label = "ДИДЖЕЙСКИЙ ПУЛЬТ (+2 ОЧКА/СЕК)",
                    startPos = ClubWorldOrigin + new Vector3(-4.6f, 2.5f, +1.0f),
                    endPos = ClubWorldOrigin + new Vector3(+4.6f, 2.9f, +1.6f),
                    lookAtStart = ClubWorldOrigin + new Vector3(0f, 1.9f, +5.8f),
                    lookAtEnd = ClubWorldOrigin + new Vector3(0f, 2.2f, +5.6f),
                    fov = 56f
                },
                new MatchIntroCameraShot
                {
                    label = "ЦАРЬ ГОРЫ",
                    startPos = new Vector3(-24.0f, 16.0f, -14.0f),
                    endPos = new Vector3(+20.0f, 14.5f, -8.0f),
                    lookAtStart = ClubWorldOrigin + new Vector3(0f, 3.8f, 0f),
                    lookAtEnd = ClubWorldOrigin + new Vector3(0f, 4.2f, 0f),
                    fov = 60f
                }
            };
            cd.ConfigureCameraInEditor(
                focusPoint: ClubWorldOrigin + new Vector3(0f, 4.5f, 0f),
                startPos: shots[0].startPos,
                endPos: shots[0].endPos,
                shots: shots,
                enableAnnouncer: false);
        }

        private static void BuildClubInteriorPotionTables(Transform interiorRoot)
        {
            Physics.SyncTransforms();
            var tablesRoot = new GameObject("Club_Interior_PotionTables");
            tablesRoot.transform.SetParent(interiorRoot, false);

            // 4 medieval wooden tables along West & East club sides (completely clear of dancefloor X∈[-5.6,+5.6] and side exits Z∈[-5.8,-2.2]!)
            var tablePlacements = new (string name, string prefab, Vector3 localPos, float rotY, int seed)[]
            {
                ("PotionTable_West_North", $"{DungeonFurnitureDir}/Table_Wooden_02.prefab", new Vector3(-7.75f, ClubFloorTop, +0.95f),  90f, 101),
                ("PotionTable_West_South", $"{DungeonFurnitureDir}/Table_01.prefab",        new Vector3(-7.55f, ClubFloorTop, -7.65f),  90f, 202),
                ("PotionTable_East_North", $"{DungeonFurnitureDir}/Table_Wooden_02.prefab", new Vector3(+7.75f, ClubFloorTop, +0.95f), -90f, 303),
                ("PotionTable_East_South", $"{DungeonFurnitureDir}/Table_01.prefab",        new Vector3(+7.55f, ClubFloorTop, -7.65f), -90f, 404),
            };

            string[] potionPrefabs =
            {
                $"{DungeonAlchemyDir}/Potion_Blue_01.prefab",
                $"{DungeonAlchemyDir}/Potion_Red_01.prefab",
                $"{DungeonAlchemyDir}/Potion_01.prefab",
                $"{DungeonAlchemyDir}/Potion_02.prefab",
                $"{DungeonAlchemyDir}/Potion_03.prefab",
                $"{DungeonAlchemyDir}/Potion_04.prefab",
                $"{DungeonAlchemyDir}/Flask_01.prefab",
                $"{DungeonAlchemyDir}/Flask_02.prefab",
                $"{DungeonAlchemyDir}/Flask_03.prefab",
                $"{DungeonAlchemyDir}/Flask_04.prefab",
                $"{DungeonAlchemyDir}/Flask_05.prefab",
                $"{DungeonAlchemyDir}/Bottle_01.prefab",
                $"{DungeonAlchemyDir}/Bottle_02.prefab",
                $"{DungeonAlchemyDir}/Bottle_03.prefab",
                $"{DungeonAlchemyDir}/Glass_Jar_01.prefab",
                $"{DungeonAlchemyDir}/Retort_Preset_01.prefab",
                $"{DungeonAlchemyDir}/Cup_01.prefab",
                $"{DungeonAlchemyDir}/Sandglass_01.prefab",
            };

            float floorWorldY = interiorRoot.TransformPoint(new Vector3(0f, ClubFloorTop, 0f)).y;

            foreach (var tp in tablePlacements)
            {
                var tblPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(tp.prefab);
                if (tblPrefab == null) continue;

                var tbl = (GameObject)PrefabUtility.InstantiatePrefab(tblPrefab, tablesRoot.transform);
                tbl.name = $"PhysProp_{_nextPhysicalPropId:D2}_Table_{tp.name}";
                tbl.transform.localPosition = tp.localPos;
                tbl.transform.localRotation = Quaternion.Euler(0f, tp.rotY, 0f);
                tbl.transform.localScale = Vector3.one * 1.05f;

                // Convert table into a heavy dynamic PhysicalProp (65 kg, up to 100 Telekinesis dmg) cleanly above floor!
                ConvertToPhysicalProp(tbl, PropWeightClass.Table, floorWorldY + 0.015f);
                Physics.SyncTransforms();

                Bounds tb = ComputeBounds(tbl);

                // Place 6 varied dynamic physical potions/flasks/retorts cleanly on the tabletop as SIBLINGS (never child Rigidbodies!)
                var rng = new System.Random(tp.seed);
                float usableX = Mathf.Max(0.20f, tb.extents.x * 0.62f);
                float usableZ = Mathf.Max(0.42f, tb.extents.z * 0.72f);
                const int colsGrid = 2;
                const int rowsGrid = 3;
                for (int b = 0; b < colsGrid * rowsGrid; b++)
                {
                    int col = b % colsGrid;
                    int row = b / colsGrid;
                    float nx = (col == 0 ? -0.58f : +0.58f) * usableX + (float)(rng.NextDouble() - 0.5) * 0.05f;
                    float nz = ((row - 1) * 0.76f) * usableZ + (float)(rng.NextDouble() - 0.5) * 0.05f;
                    Vector3 bottleWorld = new Vector3(tb.center.x + nx, tb.max.y + 0.025f, tb.center.z + nz);

                    string pPath = potionPrefabs[(tp.seed + b * 3 + rng.Next(potionPrefabs.Length)) % potionPrefabs.Length];
                    var bPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(pPath);
                    if (bPrefab == null) continue;

                    var bottle = (GameObject)PrefabUtility.InstantiatePrefab(bPrefab, tablesRoot.transform);
                    bottle.name = $"PhysProp_{_nextPhysicalPropId:D2}_Small_{tp.name}_Potion_{b}";
                    bottle.transform.position = bottleWorld;
                    bottle.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    float bScale = pPath.Contains("Retort") ? 1.0f : (1.28f + (float)rng.NextDouble() * 0.22f);
                    bottle.transform.localScale = Vector3.one * bScale;

                    ApplySubtlePotionGlowIfAvailable(bottle, (tp.seed + b) % 4);
                    ConvertToPhysicalProp(bottle, PropWeightClass.Small, tb.max.y + 0.025f);
                }

                // Tuck a physical medieval wooden chair cleanly next to each table (with 30cm+ gap from table bounds!)
                var chairPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{DungeonFurnitureDir}/Chair_Wooden_01.prefab");
                if (chairPrefab != null)
                {
                    float sideSign = tp.localPos.x < 0f ? 1f : -1f;
                    var chair = (GameObject)PrefabUtility.InstantiatePrefab(chairPrefab, tablesRoot.transform);
                    chair.name = $"PhysProp_{_nextPhysicalPropId:D2}_Chair_{tp.name}_Chair";
                    chair.transform.localPosition = tp.localPos + new Vector3(sideSign * 1.18f, 0f, -0.35f);
                    chair.transform.localRotation = Quaternion.Euler(0f, tp.rotY + 165f, 0f);
                    chair.transform.localScale = Vector3.one * 1.05f;
                    ConvertToPhysicalProp(chair, PropWeightClass.Chair, floorWorldY + 0.015f);
                }
            }
            Physics.SyncTransforms();
        }

        private static void BuildOutdoorDungeonProps(Transform parent, List<Vector3> spawnPositions)
        {
            Physics.SyncTransforms();
            var mapBounds = UnityEngine.Object.FindAnyObjectByType<MapPlayableBounds>();

            // 1. Curated cabin-yard medieval physical props (barrels, benches, chests, buckets, jugs, cupboard & ladder — doorways 100% clear!)
            var cabinYardProps = new (string prefab, Vector3 worldPos, float rotY, float scale)[]
            {
                // Flanking cabin front porch steps (well outside corridor doors!)
                ($"{DungeonPropsDir}/Barrels_Preset_01.prefab",     ClubWorldOrigin + new Vector3(-6.2f, 0f, -12.0f),  24f, 1.08f),
                ($"{DungeonPropsDir}/Barrels_Preset_02.prefab",     ClubWorldOrigin + new Vector3(+6.4f, 0f, -11.9f), -32f, 1.08f),
                ($"{DungeonFurnitureDir}/Bench_Wooden_01.prefab",   ClubWorldOrigin + new Vector3(-8.4f, 0f, -13.2f),  15f, 1.08f),
                ($"{DungeonFurnitureDir}/Bench_Wooden_01.prefab",   ClubWorldOrigin + new Vector3(+8.4f, 0f, -13.2f), -18f, 1.08f),
                ($"{DungeonPropsDir}/Bucket_01.prefab",            ClubWorldOrigin + new Vector3(-4.2f, 0f, -11.8f),  40f, 1.18f),
                ($"{DungeonPropsDir}/Jugs_Preset_02.prefab",       ClubWorldOrigin + new Vector3(+4.3f, 0f, -11.7f), -55f, 1.15f),

                // Rustic wooden props around West/East/North cabin walls (kept cleanly outside wall & foundation rock colliders!)
                ($"{DungeonFurnitureDir}/Ladder_01.prefab",        ClubWorldOrigin + new Vector3(-11.75f, 0f, +1.0f),  90f, 1.05f),
                ($"{DungeonPropsDir}/Barrels_Preset_03.prefab",     ClubWorldOrigin + new Vector3(-12.0f, 0f, -8.2f),  110f, 1.08f),
                ($"{DungeonPropsDir}/Treasure_Chest_01.prefab",    ClubWorldOrigin + new Vector3(-11.8f, 0f, +6.8f),   82f, 1.12f),
                ($"{DungeonPropsDir}/Barrels_Preset_04.prefab",     ClubWorldOrigin + new Vector3(+12.0f, 0f, +0.8f),  -95f, 1.08f),
                ($"{DungeonFurnitureDir}/Bench_01.prefab",         ClubWorldOrigin + new Vector3(+12.0f, 0f, -8.2f),  -85f, 1.08f),
                ($"{DungeonPropsDir}/Jugs_Preset_01.prefab",       ClubWorldOrigin + new Vector3(+11.8f, 0f, +6.4f),  -68f, 1.14f),
                ($"{DungeonPropsDir}/Barrels_Preset_02.prefab",     ClubWorldOrigin + new Vector3(-4.2f, 0f, +12.0f),  185f, 1.10f),
                ($"{DungeonFurnitureDir}/Cupboard_01.prefab",      ClubWorldOrigin + new Vector3(+3.6f, 0f, +11.8f),  180f, 1.05f),
            };

            foreach (var p in cabinYardProps)
            {
                SpawnPhysicalOutdoorProp(p.prefab, parent, p.worldPos, p.rotY, p.scale, spawnPositions, mapBounds);
            }

            // 2. Outdoor heavy wooden tables (with dynamic glowing tabletop alchemy items!) + forest trailside cover clusters
            var outdoorTables = new (Vector3 worldPos, float rotY, int seed)[]
            {
                (new Vector3(-12.8f, 0f, -18.2f),  28f, 501),
                (new Vector3(+12.8f, 0f, -18.2f), -26f, 602),
            };
            foreach (var ot in outdoorTables)
            {
                var tbl = SpawnPhysicalOutdoorProp($"{DungeonFurnitureDir}/Table_Wooden_02.prefab", parent, ot.worldPos, ot.rotY, 1.05f, spawnPositions, mapBounds);
                if (tbl != null)
                {
                    Bounds tb = ComputeBounds(tbl);
                    string[] topItems =
                    {
                        $"{DungeonAlchemyDir}/Potion_Blue_01.prefab",
                        $"{DungeonPropsDir}/Lantern_01.prefab",
                        $"{DungeonAlchemyDir}/Potion_Red_01.prefab",
                        $"{DungeonPropsDir}/Jug_02.prefab"
                    };
                    for (int k = 0; k < 2; k++)
                    {
                        string itemPath = topItems[(ot.seed + k) % topItems.Length];
                        var itemPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(itemPath);
                        if (itemPrefab == null) continue;
                        var item = (GameObject)PrefabUtility.InstantiatePrefab(itemPrefab, parent);
                        item.name = $"PhysProp_{_nextPhysicalPropId:D2}_Small_OutdoorTop_{ot.seed}_{k}";
                        float offset = k == 0 ? -0.38f : +0.38f;
                        Vector3 sideAxis = tbl.transform.right;
                        item.transform.position = new Vector3(tb.center.x, tb.max.y + 0.025f, tb.center.z) + sideAxis * offset;
                        item.transform.rotation = Quaternion.Euler(0f, ot.rotY + k * 55f, 0f);
                        item.transform.localScale = Vector3.one * 1.42f;
                        ApplySubtlePotionGlowIfAvailable(item, (ot.seed + k) % 4);
                        ConvertToPhysicalProp(item, PropWeightClass.Small, tb.max.y + 0.025f);
                    }
                    Physics.SyncTransforms();
                }
            }

            var outdoorClusters = new (string prefab, Vector3 worldPos, float rotY, float scale)[]
            {
                ($"{DungeonPropsDir}/Barrels_Preset_01.prefab",      new Vector3(-15.5f, 0f, -21.2f),  48f, 1.10f),
                ($"{DungeonPropsDir}/Treasure_Chest_Base_02.prefab", new Vector3(+15.6f, 0f, -21.0f), -35f, 1.12f),
                ($"{DungeonFurnitureDir}/Bench_Wooden_01.prefab",    new Vector3(-10.5f, 0f, -15.8f),  72f, 1.08f),
                ($"{DungeonFurnitureDir}/Chair_Wooden_01.prefab",    new Vector3(+10.5f, 0f, -15.4f), -65f, 1.10f),
                ($"{DungeonPropsDir}/Barrel_01.prefab",              new Vector3(-24.0f, 0f,  -2.2f),  15f, 1.12f),
                ($"{DungeonPropsDir}/Barrel_02.prefab",              new Vector3(-25.3f, 0f,  -1.0f), 115f, 1.12f),
                ($"{DungeonPropsDir}/Barrels_Preset_03.prefab",      new Vector3(+24.2f, 0f,  -2.4f), -52f, 1.10f),
                ($"{DungeonPropsDir}/Jugs_Preset_03.prefab",         new Vector3(+25.4f, 0f,  -5.5f),  28f, 1.15f),
                ($"{DungeonPropsDir}/Barrels_Preset_04.prefab",      new Vector3(-20.4f, 0f, +24.5f), 135f, 1.10f),
                ($"{DungeonPropsDir}/Treasure_Chest_01.prefab",      new Vector3(+20.6f, 0f, +24.8f), -125f, 1.12f),
                ($"{DungeonFurnitureDir}/Bench_01.prefab",           new Vector3( -2.8f, 0f, -26.5f),  12f, 1.08f),
                ($"{DungeonPropsDir}/Bucket_01.prefab",              new Vector3( +2.4f, 0f, -27.2f), -80f, 1.15f),
                ($"{DungeonPropsDir}/Barrels_Preset_02.prefab",      new Vector3( -2.2f, 0f, +34.5f), 165f, 1.10f),
                ($"{DungeonFurnitureDir}/Chair_01.prefab",           new Vector3( +2.6f, 0f, +34.8f), -145f, 1.08f),
            };

            foreach (var c in outdoorClusters)
            {
                SpawnPhysicalOutdoorProp(c.prefab, parent, c.worldPos, c.rotY, c.scale, spawnPositions, mapBounds);
            }

            // 3. Atmospheric camp physical props tucked cleanly around the perimeter of all 6 edge spawns (4.2m+ away from spawn center!)
            string[] spawnCampPrefabs =
            {
                $"{DungeonPropsDir}/Barrels_Preset_01.prefab",
                $"{DungeonFurnitureDir}/Bench_Wooden_01.prefab",
                $"{DungeonPropsDir}/Treasure_Chest_01.prefab",
                $"{DungeonPropsDir}/Barrels_Preset_03.prefab",
                $"{DungeonFurnitureDir}/Chair_Wooden_01.prefab",
                $"{DungeonPropsDir}/Jugs_Preset_01.prefab",
            };

            for (int i = 0; i < spawnPositions.Count; i++)
            {
                Vector3 sp = spawnPositions[i];
                Vector3 toCenter = (ClubWorldOrigin - sp);
                toCenter.y = 0f;
                Vector3 fwd = toCenter.normalized;
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

                Vector3 p1 = sp - fwd * 4.4f - right * 2.2f;
                Vector3 p2 = sp - fwd * 3.4f + right * 4.1f;
                float baseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;

                SpawnPhysicalOutdoorProp(spawnCampPrefabs[i % spawnCampPrefabs.Length], parent, p1, baseYaw + 22f, 1.08f, spawnPositions, mapBounds);
                SpawnPhysicalOutdoorProp(spawnCampPrefabs[(i + 2) % spawnCampPrefabs.Length], parent, p2, baseYaw - 34f, 1.08f, spawnPositions, mapBounds);
            }

            Debug.Log($"[NightClubArena] Configured {_nextPhysicalPropId} networked PhysicalProps (Tables, Chairs/Benches, Barrels, Potions, Chests, Jugs) across indoor & outdoor zones.");
        }

        private static PropWeightClass DeterminePropWeightClass(string prefabPath)
        {
            if (string.IsNullOrEmpty(prefabPath)) return PropWeightClass.Small;
            if (prefabPath.Contains("Table_") || prefabPath.Contains("Cupboard_"))
                return PropWeightClass.Table;
            if (prefabPath.Contains("Chair_") || prefabPath.Contains("Bench_") || prefabPath.Contains("Barrels_Preset_") || prefabPath.Contains("Ladder_"))
                return PropWeightClass.Chair;
            return PropWeightClass.Small;
        }

        private static GameObject SpawnPhysicalOutdoorProp(
            string prefabPath,
            Transform parent,
            Vector3 desiredWorldPos,
            float rotY,
            float uniformScale,
            List<Vector3> spawnPositions,
            MapPlayableBounds mapBounds)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return null;

            PropWeightClass wc = DeterminePropWeightClass(prefabPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = $"PhysProp_{_nextPhysicalPropId:D2}_{wc}_{prefab.name}";
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
            go.transform.localScale = Vector3.one * uniformScale;

            Bounds approxB = ComputeBounds(go);
            if (!FindClearOutdoorGroundSpot(desiredWorldPos, approxB.extents, spawnPositions, mapBounds, out Vector3 clearPos))
            {
                UnityEngine.Object.DestroyImmediate(go);
                return null;
            }

            go.transform.position = clearPos;
            ConvertToPhysicalProp(go, wc, clearPos.y + 0.02f);
            Physics.SyncTransforms();
            return go;
        }

        private static void ConvertToPhysicalProp(GameObject go, PropWeightClass wc, float surfaceWorldY)
        {
            SetLayerRecursively(go, 0);

            // Strip any existing concave/child colliders or stale Rigidbodies so dynamic PhysX never throws warnings!
            foreach (var oldCol in go.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.DestroyImmediate(oldCol);
            }
            foreach (var oldRb in go.GetComponentsInChildren<Rigidbody>(true))
            {
                UnityEngine.Object.DestroyImmediate(oldRb);
            }

            // Measure exact axis-aligned local mesh bounds at origin/identity BEFORE restoring rotation so off-center pivots stay exact!
            Vector3 savedPos = go.transform.position;
            Quaternion savedRot = go.transform.rotation;
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            Bounds localB = ComputeBounds(go);
            Vector3 localCenter = go.transform.InverseTransformPoint(localB.center);
            Vector3 lossy = go.transform.lossyScale;
            Vector3 localSize = new Vector3(
                Mathf.Max(0.16f, localB.size.x / Mathf.Max(0.01f, Mathf.Abs(lossy.x))),
                Mathf.Max(0.16f, localB.size.y / Mathf.Max(0.01f, Mathf.Abs(lossy.y))),
                Mathf.Max(0.16f, localB.size.z / Mathf.Max(0.01f, Mathf.Abs(lossy.z))));
            go.transform.position = savedPos;
            go.transform.rotation = savedRot;

            var bc = go.AddComponent<BoxCollider>();
            bc.center = localCenter;
            bc.size = localSize * 0.96f;

            // Seat bottom strictly ABOVE the floor/tabletop surface so PhysX never pushes/launches props on frame 1!
            Bounds placedB = ComputeBounds(go);
            float liftY = surfaceWorldY - placedB.min.y;
            go.transform.position += Vector3.up * liftY;

            var rb = go.AddComponent<Rigidbody>();
            var prop = go.AddComponent<PhysicalProp>();
            float radius = Mathf.Clamp(placedB.extents.magnitude * 0.72f, 0.25f, 1.5f);
            prop.ConfigureInEditor(_nextPhysicalPropId++, wc, radius);
            EditorUtility.SetDirty(prop);
            EditorUtility.SetDirty(rb);
        }

        private static bool FindClearOutdoorGroundSpot(
            Vector3 desired,
            Vector3 halfExtents,
            List<Vector3> spawnPositions,
            MapPlayableBounds mapBounds,
            out Vector3 clearPos)
        {
            float radXZ = Mathf.Max(0.45f, Mathf.Max(halfExtents.x, halfExtents.z) + 0.16f);
            float height = Mathf.Max(0.5f, halfExtents.y * 2f);

            Vector2[] offsets =
            {
                Vector2.zero,
                new Vector2(1.2f, 0f), new Vector2(-1.2f, 0f), new Vector2(0f, 1.2f), new Vector2(0f, -1.2f),
                new Vector2(2.4f, 1.0f), new Vector2(-2.4f, 1.0f), new Vector2(2.4f, -1.0f), new Vector2(-2.4f, -1.0f),
                new Vector2(3.6f, 0f), new Vector2(-3.6f, 0f), new Vector2(0f, 3.6f), new Vector2(0f, -3.6f)
            };

            foreach (var off in offsets)
            {
                Vector3 candidateXZ = new Vector3(desired.x + off.x, 0f, desired.z + off.y);
                if (mapBounds != null && !mapBounds.IsInsidePlayableXZ(candidateXZ, radXZ + 1.2f)) continue;
                if (candidateXZ.x * candidateXZ.x + candidateXZ.z * candidateXZ.z > (PlayableBoundaryRadius - 2.2f) * (PlayableBoundaryRadius - 2.2f)) continue;

                // Keep all 6 player spawns cleanly clear (>= 3.4m)
                bool tooCloseSpawn = false;
                if (spawnPositions != null)
                {
                    for (int i = 0; i < spawnPositions.Count; i++)
                    {
                        Vector2 a = new Vector2(candidateXZ.x, candidateXZ.z);
                        Vector2 b = new Vector2(spawnPositions[i].x, spawnPositions[i].z);
                        if (Vector2.Distance(a, b) < 3.4f) { tooCloseSpawn = true; break; }
                    }
                }
                if (tooCloseSpawn) continue;

                // Keep all 3 cabin doorways completely unobstructed!
                Vector3 localToClub = candidateXZ - ClubWorldOrigin;
                if (Mathf.Abs(localToClub.x) < 3.6f && localToClub.z < -9.5f && localToClub.z > -19.0f) continue; // Front porch entry
                if (Mathf.Abs(localToClub.z + 4.0f) < 2.6f && Mathf.Abs(localToClub.x) > 8.5f && Mathf.Abs(localToClub.x) < 13.8f) continue; // Side exits

                float groundY = SampleY(candidateXZ);
                Vector3 boxCenter = new Vector3(candidateXZ.x, groundY + height * 0.5f + 0.14f, candidateXZ.z);
                Vector3 boxHalf = new Vector3(radXZ * 0.88f, Mathf.Max(0.22f, height * 0.45f), radXZ * 0.88f);
                Collider[] overlaps = Physics.OverlapBox(boxCenter, boxHalf, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);

                bool blocked = false;
                foreach (var c in overlaps)
                {
                    if (c == null || c is TerrainCollider) continue;
                    if (c.bounds.max.y <= groundY + 0.10f) continue;
                    blocked = true;
                    break;
                }
                if (!blocked)
                {
                    clearPos = new Vector3(candidateXZ.x, groundY, candidateXZ.z);
                    return true;
                }
            }

            clearPos = desired;
            return false;
        }

        private static void ApplySubtlePotionGlowIfAvailable(GameObject propGo, int variant)
        {
            string[] glowMatPaths =
            {
                "Assets/Materials/CTF/Props/Mat_CTFProp_GlowCrimson.mat",
                "Assets/Materials/CTF/Props/Mat_CTFProp_GlowCyan.mat",
                "Assets/Materials/CTF/Props/Mat_CTFProp_GlowEmerald.mat",
                "Assets/Materials/CTF/Props/Mat_CTFProp_GlowAmber.mat"
            };
            var mat = AssetDatabase.LoadAssetAtPath<Material>(glowMatPaths[Mathf.Abs(variant) % glowMatPaths.Length]);
            if (mat == null) return;

            foreach (var r in propGo.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    string mn = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                    if (mn.Contains("glass") || mn.Contains("liquid") || mn.Contains("potion") || mn.Contains("glow") || mn.Contains("flame"))
                    {
                        mats[i] = mat;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static void CreateDenseClubFogParticles(Transform parent, string name, Vector3 localPos, Vector3 boxSize, Color color, int maxParticles, float sizeMin, float sizeMax, bool useLitFog)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 11.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.28f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = maxParticles / 7.5f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = boxSize;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.22f;
            noise.frequency = 0.35f;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.22f), new GradientAlphaKey(1f, 0.78f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = useLitFog ? _matDenseClubFogLit : _matDenseClubFogBase;
            rend.sortingOrder = useLitFog ? 2 : 1;
        }

        private static GameObject BuildDiscoSparkleRig(Transform parent, Vector3 discoLocalCenter)
        {
            var rig = new GameObject("DiscoSparkleRig");
            rig.transform.SetParent(parent, false);
            rig.transform.localPosition = discoLocalCenter;

            var rng = new System.Random(2026);
            for (int i = 0; i < 65; i++)
            {
                float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                float dist = 1.8f + (float)rng.NextDouble() * 7.8f;
                float x = Mathf.Cos(angle) * dist;
                float z = Mathf.Sin(angle) * dist;
                if (Mathf.Abs(x) > 9.3f || Mathf.Abs(z + discoLocalCenter.z) > 9.3f) continue;

                var dot = GameObject.CreatePrimitive(PrimitiveType.Quad);
                dot.name = $"CeilDot_{i}";
                UnityEngine.Object.DestroyImmediate(dot.GetComponent<Collider>());
                dot.transform.SetParent(rig.transform, false);
                dot.transform.localPosition = new Vector3(x, 7.45f - discoLocalCenter.y, z);
                dot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                float sz = 0.08f + (float)rng.NextDouble() * 0.09f;
                dot.transform.localScale = new Vector3(sz, sz, 1f);
                var r = dot.GetComponent<Renderer>();
                r.sharedMaterial = _matSparkleDot;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            for (int i = 0; i < 60; i++)
            {
                float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                float rad = 8.95f;
                float wx = Mathf.Cos(angle) * rad;
                float wz = Mathf.Sin(angle) * rad;
                float wy = -2.2f + (float)rng.NextDouble() * 3.8f;

                var dot = GameObject.CreatePrimitive(PrimitiveType.Quad);
                dot.name = $"WallDot_{i}";
                UnityEngine.Object.DestroyImmediate(dot.GetComponent<Collider>());
                dot.transform.SetParent(rig.transform, false);
                dot.transform.localPosition = new Vector3(wx, wy, wz);
                dot.transform.localRotation = Quaternion.LookRotation(new Vector3(wx, 0f, wz).normalized, Vector3.up);
                float sz = 0.08f + (float)rng.NextDouble() * 0.11f;
                dot.transform.localScale = new Vector3(sz, sz, 1f);
                var r = dot.GetComponent<Renderer>();
                r.sharedMaterial = _matSparkleDot;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            return rig;
        }

        private static GameObject CreateDiffusedSpotlightRig(
            Transform parent, string name, Vector3 localPos, Quaternion localRot,
            float length, float topRadius, float bottomRadius, Material coreMat, Material haloMat)
        {
            var pivot = new GameObject(name);
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = localPos;
            pivot.transform.localRotation = localRot;

            // Inner softer luminous core beam
            CreateVolumetricLightCone(pivot.transform, "Core", Vector3.zero, Quaternion.identity,
                length * 0.94f, topRadius, bottomRadius * 0.72f, coreMat);
            // Wide whisper-soft outer atmospheric scatter halo (makes spotlight look genuinely diffused in smoky club air!)
            CreateVolumetricLightCone(pivot.transform, "Halo", Vector3.zero, Quaternion.identity,
                length * 1.06f, topRadius * 1.45f, bottomRadius * 1.38f, haloMat);
            return pivot;
        }

        private static GameObject CreateVolumetricLightCone(Transform parent, string name, Vector3 localPos, Quaternion localRot, float length, float topRadius, float bottomRadius, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = BuildTruncatedConeMesh(length, topRadius, bottomRadius, 22);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static Mesh BuildTruncatedConeMesh(float length, float topRadius, float bottomRadius, int segments)
        {
            var mesh = new Mesh { name = "VolumetricBeamCone" };
            var verts = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[(segments + 1) * 2];
            var tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float ang = u * Mathf.PI * 2f;
                float c = Mathf.Cos(ang);
                float s = Mathf.Sin(ang);

                verts[i * 2] = new Vector3(c * topRadius, 0f, s * topRadius);
                uvs[i * 2] = new Vector2(u, 1f);

                verts[i * 2 + 1] = new Vector3(c * bottomRadius, -length, s * bottomRadius);
                uvs[i * 2 + 1] = new Vector2(u, 0f);
            }

            int ti = 0;
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2;
                int b = a + 1;
                int c = a + 2;
                int d = a + 3;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = c; tris[ti++] = d; tris[ti++] = b;
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void TintFixtureLens(GameObject fixture, Color col)
        {
            var r = fixture.GetComponentInChildren<Renderer>();
            if (r == null) return;
            var mpb = new MaterialPropertyBlock();
            int lensIdx = r.sharedMaterials.Length > 2 ? 2 : r.sharedMaterials.Length - 1;
            mpb.SetColor("_BaseColor", Color.Lerp(col, Color.white, 0.35f));
            mpb.SetColor("_EmissionColor", col * 5.0f);
            r.SetPropertyBlock(mpb, lensIdx);
        }

        private static Light CreateClubPointLight(Transform parent, string name, Vector3 localPos, Color color, float intensity, float range, bool castShadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            if (castShadows)
            {
                l.shadowStrength = 0.85f;
                l.shadowBias = 0.04f;
            }
            return l;
        }

        private static Light CreateClubSpotLight(
            Transform parent, string name, Vector3 localPos, Vector3 lookAtLocal,
            Color color, float intensity, float range, float spotAngle, float innerRatio = 0.30f, bool castShadows = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.LookRotation((lookAtLocal - localPos).normalized, Vector3.up);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = spotAngle;
            l.innerSpotAngle = spotAngle * Mathf.Clamp(innerRatio, 0.08f, 0.85f);
            l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            if (castShadows)
            {
                l.shadowStrength = 0.86f;
                l.shadowBias = 0.035f;
            }
            return l;
        }

        private static void CreateMetalRod(string name, Transform parent, Vector3 localPos, float radius, float height)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            go.GetComponent<Renderer>().sharedMaterial = _clubMats["Mat_Club_MetalDark"];
        }

        // =========================================================================
        // 5. "LATERNS AND CANDLES" MEDIEVAL OUTDOOR LANTERN SPAWNERS
        // =========================================================================
        private static void SpawnMedievalLanternPost(Transform parent, string name, Vector3 worldPos, float rotY, bool useDouble, bool castShadows, float customIntensity = -1f, float customRange = -1f)
        {
            string prefabPath = useDouble
                ? $"{LanternPrefabDir}/CarvedPost2_double.prefab"
                : $"{LanternPrefabDir}/CarvedPost2.prefab";

            var go = SpawnGroundedPrefab(prefabPath, parent, worldPos, rotY, targetHeight: 4.15f, sinkDepth: 0.06f, addCollider: false);
            if (go == null)
            {
                prefabPath = $"{LanternPrefabDir}/LampPost_double.prefab";
                go = SpawnGroundedPrefab(prefabPath, parent, worldPos, rotY, targetHeight: 4.15f, sinkDepth: 0.06f, addCollider: false);
            }
            if (go == null) return;

            go.name = name;

            // Slim post collider so players don't clip through the iron lamp post
            Bounds b = ComputeBounds(go);
            var colGo = new GameObject("PostCollider");
            colGo.transform.SetParent(go.transform, false);
            colGo.transform.position = new Vector3(b.center.x, b.min.y + b.size.y * 0.5f, b.center.z);
            var bc = colGo.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.45f, b.size.y, 0.45f);

            // Ensure any lantern glass glows warmly in the dark night
            BoostLanternGlassGlow(go);

            // Bright warm dark-fantasy lantern light positioned near the upper lantern head!
            var lGo = new GameObject("LanternFlameLight");
            lGo.transform.SetParent(go.transform, false);
            lGo.transform.position = new Vector3(b.center.x, b.max.y - 0.52f, b.center.z);
            var l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.00f, 0.68f, 0.28f);
            l.intensity = customIntensity > 0f ? customIntensity : (useDouble ? 34f : 28f);
            l.range = customRange > 0f ? customRange : (useDouble ? 28f : 25f);
            l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            if (castShadows)
            {
                l.shadowStrength = 0.85f;
                l.shadowBias = 0.05f;
            }
            lGo.AddComponent<TorchFlameFlicker>();
        }

        private static void SpawnHangingMedievalLantern(Transform parent, string name, Vector3 localPos, string prefabFile, float lightIntensity, float lightRange)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{LanternPrefabDir}/{prefabFile}");
            if (prefab == null) return;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            Bounds b = ComputeBounds(go);
            if (b.size.y > 0.01f)
            {
                go.transform.localScale *= (0.62f / b.size.y);
            }

            BoostLanternGlassGlow(go);

            var lGo = new GameObject("HangingLanternLight");
            lGo.transform.SetParent(go.transform, false);
            lGo.transform.localPosition = Vector3.zero;
            var l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.00f, 0.62f, 0.22f);
            l.intensity = lightIntensity;
            l.range = lightRange;
            l.shadows = LightShadows.None;
            lGo.AddComponent<TorchFlameFlicker>();
        }

        private static void BoostLanternGlassGlow(GameObject lanternRoot)
        {
            foreach (var r in lanternRoot.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    string mn = m.name.ToLowerInvariant();
                    if (mn.Contains("glass") || mn.Contains("flame") || mn.Contains("candle"))
                    {
                        var mpb = new MaterialPropertyBlock();
                        mpb.SetColor("_EmissionColor", new Color(1.0f, 0.74f, 0.30f) * 5.8f);
                        r.SetPropertyBlock(mpb, i);
                    }
                }
            }
        }

        // =========================================================================
        // 6. SIX DECORATED EDGE SPAWN POINTS (CLEAN NATURAL ROCKS + MEDIEVAL LANTERNS, ZERO CRATES/TABLES!)
        // =========================================================================
        private static List<Vector3> BuildSixDecoratedEdgeSpawns(Transform parent, List<Vector3> ravenPerches)
        {
            var spawnDefs = new (Vector3 pos, string label)[]
            {
                (new Vector3(-27.0f, 0f, -35.5f), "South-West Forest Clearing"),
                (new Vector3(+27.0f, 0f, -35.5f), "South-East Pine Clearing"),
                (new Vector3(-43.5f, 0f,  -4.0f), "West Forest Trailhead"),
                (new Vector3(+43.5f, 0f,  -4.0f), "East Forest Trailhead"),
                (new Vector3(-34.0f, 0f, +32.5f), "North-West Cabin Woods"),
                (new Vector3(+34.0f, 0f, +32.5f), "North-East Alpine Woods"),
            };

            var results = new List<Vector3>(6);
            for (int i = 0; i < spawnDefs.Length; i++)
            {
                var def = spawnDefs[i];
                Vector3 wp = def.pos;
                wp.y = SampleY(wp);
                results.Add(wp);

                Vector3 toClub = ClubWorldOrigin - wp;
                toClub.y = 0f;
                Quaternion lookClub = Quaternion.LookRotation(toClub.normalized, Vector3.up);
                Vector3 right = Vector3.Cross(Vector3.up, toClub.normalized).normalized;
                Vector3 back = -toClub.normalized;

                var spGo = new GameObject($"SpawnPoint_{i + 1}_{def.label.Replace(" ", "")}");
                spGo.transform.SetParent(parent, false);
                spGo.transform.position = wp + Vector3.up * 0.08f;
                spGo.transform.rotation = lookClub;
                var sp = spGo.AddComponent<MultiplayerSpawnPoint>();
                sp.Configure(i + 1, def.label, team: 0);

                var decor = new GameObject($"SpawnDecor_{i + 1}");
                decor.transform.SetParent(parent, false);

                // Medieval Lantern Post from "Laterns and candles" illuminating each spawn clearing!
                Vector3 lampPos = wp + back * 3.8f - right * 3.2f;
                lampPos.y = SampleY(lampPos);
                float lampYaw = Mathf.Atan2(toClub.x, toClub.z) * Mathf.Rad2Deg;
                SpawnMedievalLanternPost(decor.transform, $"SpawnLantern_{i + 1}", lampPos, lampYaw, useDouble: (i % 2 == 0), castShadows: false);
                ravenPerches.Add(lampPos + Vector3.up * 4.25f);

                // Natural dark-fantasy boulders, mossy stones, bushes & fallen branches (ZERO flight cases, ZERO tables!)
                string bigRock = $"{NatureDir}/Rock_Big_0{(i % 3) + 1}.prefab";
                string medRock = $"{NatureDir}/Rock_Medium_0{((i + 1) % 3) + 1}.prefab";
                SpawnGroundedPrefab(bigRock, decor.transform, wp + back * 4.8f + right * 2.8f, i * 57f, 2.4f, 0.25f);
                SpawnGroundedPrefab(medRock, decor.transform, wp + back * 5.2f - right * 1.4f, i * 113f, 1.50f, 0.16f);
                SpawnGroundedPrefab(medRock, decor.transform, wp + right * 4.3f + back * 0.9f, i * 37f, 1.35f, 0.14f);

                string bushPath = $"{NatureDir}/Bush_0{(i % 3) + 1}_01.prefab";
                SpawnGroundedPrefab(bushPath, decor.transform, wp + back * 3.2f + right * 4.4f, i * 73f, 1.45f, 0.08f, addCollider: false);
                SpawnGroundedPrefab($"{NatureDir}/Branch_0{(i % 6) + 1}.prefab", decor.transform, wp + back * 3.6f - right * 4.6f, i * 41f, 0.70f, 0.05f, addCollider: false);
            }
            return results;
        }

        // =========================================================================
        // 7. 360-DEGREE BACKGROUND MOUNTAINS + ANTI-ESCAPE BOUNDARY + PLAYABLE BOUNDS
        // =========================================================================
        private static void BuildMountainBackdropAndBoundary(Transform parent)
        {
            var mtnsRoot = new GameObject("Mountain_Backdrop_360");
            mtnsRoot.transform.SetParent(parent, false);

            var rng = new System.Random(7731);
            const int outerPeakCount = 24;
            for (int i = 0; i < outerPeakCount; i++)
            {
                float ang = (i / (float)outerPeakCount) * Mathf.PI * 2f + 0.13f;
                float dist = 108f + (float)rng.NextDouble() * 14f;
                Vector3 pos = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                pos.y = SampleY(pos);
                string cliffPath = $"{NatureDir}/Cliff_0{((i + 2) % 5) + 1}.prefab";
                float targetH = 38f + (float)rng.NextDouble() * 18f;
                var peak = SpawnGroundedPrefab(cliffPath, mtnsRoot.transform, pos, ang * Mathf.Rad2Deg + 180f, targetH, 12.0f, addCollider: false);
                if (peak != null) peak.name = $"AlpineMountainPeak_{i}";
            }

            const int cliffCount = 26;
            for (int i = 0; i < cliffCount; i++)
            {
                float ang = (i / (float)cliffCount) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.08f;
                float dist = 86f + (float)rng.NextDouble() * 16f;
                Vector3 pos = new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                pos.y = SampleY(pos);
                string cliffPath = $"{NatureDir}/Cliff_0{(i % 5) + 1}.prefab";
                float targetH = 22f + (float)rng.NextDouble() * 12f;
                var cliff = SpawnGroundedPrefab(cliffPath, mtnsRoot.transform, pos, ang * Mathf.Rad2Deg + 90f, targetH, 9.0f, addCollider: false);
                if (cliff != null) cliff.name = $"MountainCliff_{i}";
            }

            var barrierRoot = new GameObject("InvisibleBoundaryRing");
            barrierRoot.transform.SetParent(parent, false);
            const int segs = 36;
            float segWidth = (2f * Mathf.PI * PlayableBoundaryRadius / segs) + 1.8f;
            for (int i = 0; i < segs; i++)
            {
                float ang = (i / (float)segs) * Mathf.PI * 2f;
                Vector3 p = new Vector3(Mathf.Cos(ang) * PlayableBoundaryRadius, 12f, Mathf.Sin(ang) * PlayableBoundaryRadius);
                var wall = new GameObject($"BoundaryWall_{i}");
                wall.transform.SetParent(barrierRoot.transform, false);
                wall.transform.position = p;
                wall.transform.rotation = Quaternion.LookRotation(new Vector3(-p.x, 0f, -p.z).normalized, Vector3.up);
                var bc = wall.AddComponent<BoxCollider>();
                bc.size = new Vector3(segWidth, 28f, 2.2f);
            }

            var boundsGo = new GameObject("MapPlayableBounds");
            var mpb = boundsGo.AddComponent<MapPlayableBounds>();
            var bso = new SerializedObject(mpb);
            bso.FindProperty("hasManualBounds").boolValue = true;
            bso.FindProperty("playableBounds").boundsValue = new Bounds(new Vector3(0f, 12f, 0f), new Vector3(104f, 26f, 104f));
            bso.FindProperty("minFloorY").floatValue = -0.25f;
            bso.FindProperty("maxCeilingY").floatValue = 24f;
            bso.ApplyModifiedProperties();
        }

        // =========================================================================
        // 8. TALL NOCTURNAL FOREST + TRAIL MEDIEVAL LANTERN POSTS
        // =========================================================================
        private static void BuildTallNightForest(Transform parent, List<Vector3> spawnPositions, List<Vector3> ravenPerches)
        {
            var forestRoot = new GameObject("TallNightForest");
            forestRoot.transform.SetParent(parent, false);

            var rng = new System.Random(4242);
            var placedTrees = new List<Vector2>();

            string[] firPrefabs =
            {
                $"{NatureDir}/Fir_01.prefab", $"{NatureDir}/Fir_02.prefab", $"{NatureDir}/Fir_03.prefab",
                $"{NatureDir}/Fir_04.prefab", $"{NatureDir}/Fir_05.prefab"
            };
            string[] nightLeafPrefabs =
            {
                $"{NatureDir}/BroadleafTree_01_Blue.prefab", $"{NatureDir}/BroadleafTree_02_Purple.prefab",
                $"{NatureDir}/BroadleafTree_03_Blue.prefab", $"{NatureDir}/BroadleafTree_04_Purple.prefab",
                $"{NatureDir}/WillowTree_01_Blue.prefab", $"{NatureDir}/WillowTree_02_Purple.prefab",
            };

            bool IsClearForTree(float wx, float wz, float minTreeDist, bool allowInsidePlayable)
            {
                if (wx > -17.5f && wx < 17.5f && wz > -9.5f && wz < 31.0f) return false;
                if (Mathf.Abs(wx) < 9.5f && wz > -34f && wz < 2f) return false;
                if (Mathf.Abs(wz - 12.0f) < 5.0f && Mathf.Abs(wx) < 44f) return false;

                foreach (var sp in spawnPositions)
                {
                    float dx = wx - sp.x;
                    float dz = wz - sp.z;
                    if (dx * dx + dz * dz < 7.2f * 7.2f) return false;
                }
                if (!allowInsidePlayable && (wx * wx + wz * wz < 48f * 48f)) return false;

                foreach (var pt in placedTrees)
                {
                    float dx = wx - pt.x;
                    float dz = wz - pt.y;
                    if (dx * dx + dz * dz < minTreeDist * minTreeDist) return false;
                }
                return true;
            }

            for (int attempt = 0; attempt < 420 && placedTrees.Count < 68; attempt++)
            {
                float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                float r = 18f + (float)Math.Pow(rng.NextDouble(), 0.72) * 32.5f;
                float wx = Mathf.Cos(ang) * r;
                float wz = Mathf.Sin(ang) * r;
                if (!IsClearForTree(wx, wz, 6.4f, true)) continue;

                bool useFir = rng.NextDouble() < 0.78;
                string prefab = useFir ? firPrefabs[rng.Next(firPrefabs.Length)] : nightLeafPrefabs[rng.Next(nightLeafPrefabs.Length)];
                float targetH = useFir ? (21f + (float)rng.NextDouble() * 11f) : (15f + (float)rng.NextDouble() * 7f);

                var tree = SpawnGroundedPrefab(prefab, forestRoot.transform, new Vector3(wx, 0f, wz), (float)rng.NextDouble() * 360f, targetH, 0.30f, addCollider: false);
                if (tree != null)
                {
                    EnsureCleanTrunkCollider(tree, trunkRadius: useFir ? 0.55f : 0.68f);
                    placedTrees.Add(new Vector2(wx, wz));
                }
            }

            int outerCount = 0;
            for (int attempt = 0; attempt < 550 && outerCount < 110; attempt++)
            {
                float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                float r = 50f + (float)rng.NextDouble() * 36f;
                float wx = Mathf.Cos(ang) * r;
                float wz = Mathf.Sin(ang) * r;
                if (!IsClearForTree(wx, wz, 5.5f, false)) continue;

                bool useFir = rng.NextDouble() < 0.88;
                string prefab = useFir ? firPrefabs[rng.Next(firPrefabs.Length)] : nightLeafPrefabs[rng.Next(nightLeafPrefabs.Length)];
                float targetH = useFir ? (26f + (float)rng.NextDouble() * 13f) : (18f + (float)rng.NextDouble() * 8f);

                var tree = SpawnGroundedPrefab(prefab, forestRoot.transform, new Vector3(wx, 0f, wz), (float)rng.NextDouble() * 360f, targetH, 0.45f, addCollider: false);
                if (tree != null)
                {
                    placedTrees.Add(new Vector2(wx, wz));
                    outerCount++;
                }
            }

            var yardRoot = new GameObject("Forest_Cover_And_Lanterns");
            yardRoot.transform.SetParent(parent, false);

            // 8 Bright Atmospheric Medieval Lantern Posts from "Laterns and candles" guiding players across ALL dark forest trails & cabin approaches!
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_South_L", new Vector3(-8.5f, 0f, -18f), 90f, useDouble: true, castShadows: false);
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_South_R", new Vector3(+8.5f, 0f, -18f), -90f, useDouble: true, castShadows: false);
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_WestExit", new Vector3(-24.0f, 0f, 12f), 0f, useDouble: true, castShadows: false);
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_EastExit", new Vector3(+24.0f, 0f, 12f), 180f, useDouble: true, castShadows: false);
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_MidSW", new Vector3(-19.5f, 0f, -8.5f), 45f, useDouble: false, castShadows: false);
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_MidSE", new Vector3(+19.5f, 0f, -8.5f), -45f, useDouble: false, castShadows: false);
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_NorthW", new Vector3(-16.5f, 0f, +33.0f), 140f, useDouble: false, castShadows: false);
            SpawnMedievalLanternPost(yardRoot.transform, "TrailLantern_NorthE", new Vector3(+16.5f, 0f, +33.0f), -140f, useDouble: false, castShadows: false);

            Vector3[] midRocks =
            {
                new Vector3(-16f, 0f, -22f), new Vector3(+16f, 0f, -22f),
                new Vector3(-26f, 0f,  -4f), new Vector3(+26f, 0f,  -4f),
                new Vector3(-22f, 0f, +26f), new Vector3(+22f, 0f, +26f),
                new Vector3(  0f, 0f, -28f), new Vector3(  0f, 0f, +36f),
            };
            for (int i = 0; i < midRocks.Length; i++)
            {
                Vector3 rp = midRocks[i];
                var rBig = SpawnGroundedPrefab($"{NatureDir}/Rock_Big_0{(i % 3) + 1}.prefab", yardRoot.transform, rp, i * 47f, 2.2f + (i % 2) * 0.6f, 0.25f, addCollider: true);
                if (rBig != null)
                {
                    Bounds b = ComputeBounds(rBig);
                    ravenPerches.Add(new Vector3(b.center.x, b.max.y + 0.04f, b.center.z));
                }
                SpawnGroundedPrefab($"{NatureDir}/Rock_Medium_0{((i + 1) % 3) + 1}.prefab", yardRoot.transform,
                    rp + new Vector3((i % 2 == 0 ? 2.1f : -2.1f), 0f, 1.3f), i * 83f, 1.25f, 0.14f, addCollider: true);
                SpawnGroundedPrefab($"{NatureDir}/Bush_0{(i % 3) + 1}_02.prefab", yardRoot.transform,
                    rp + new Vector3(0.5f, 0f, -1.9f), i * 31f, 1.35f, 0.08f, addCollider: false);
            }

            string[] foliagePrefabs =
            {
                $"{NatureDir}/Bush_01_01.prefab", $"{NatureDir}/Bush_02_01.prefab", $"{NatureDir}/Bush_03_02.prefab",
                $"{NatureDir}/Plant_01.prefab", $"{NatureDir}/Plant_03.prefab", $"{NatureDir}/Plant_05.prefab",
                $"{NatureDir}/Grass_01.prefab", $"{NatureDir}/Grass_02.prefab",
                $"{NatureDir}/FlowerMeadow_BluePurple.prefab", $"{NatureDir}/FlowerMeadow_Purple.prefab"
            };
            for (int i = 0; i < 85; i++)
            {
                float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                float r = 13f + (float)rng.NextDouble() * 37f;
                float wx = Mathf.Cos(ang) * r;
                float wz = Mathf.Sin(ang) * r;
                if (wx > -14f && wx < 14f && wz > -4f && wz < 28f) continue;
                if (Mathf.Abs(wx) < 5.5f && wz > -32f && wz < 2f) continue;
                string fp = foliagePrefabs[rng.Next(foliagePrefabs.Length)];
                float h = fp.Contains("Bush") ? 1.15f + (float)rng.NextDouble() * 0.65f : 0.65f + (float)rng.NextDouble() * 0.45f;
                SpawnGroundedPrefab(fp, yardRoot.transform, new Vector3(wx, 0f, wz), (float)rng.NextDouble() * 360f, h, 0.05f, addCollider: false);
            }
        }

        private static void EnsureCleanTrunkCollider(GameObject tree, float trunkRadius)
        {
            foreach (var col in tree.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(col);
            var cap = tree.AddComponent<CapsuleCollider>();
            Bounds b = ComputeBounds(tree);
            float hLocal = Mathf.Max(4f, b.size.y / Mathf.Max(0.01f, tree.transform.lossyScale.y));
            cap.radius = trunkRadius / Mathf.Max(0.01f, tree.transform.lossyScale.x);
            cap.height = hLocal * 0.6f;
            cap.center = new Vector3(0f, cap.height * 0.45f, 0f);
        }

        // =========================================================================
        // 9. OUTDOOR DARK-FANTASY NIGHT FX (LOW MIST, FIREFLIES & CABIN CHIMNEY SMOKE!)
        // =========================================================================
        private static void BuildOutdoorNightFX(Transform parent)
        {
            CreateSoftHazeParticles(parent, "NightForest_LowMist_South", new Vector3(0f, 1.35f, -22f), new Vector3(72f, 2.2f, 36f),
                new Color(0.20f, 0.28f, 0.48f, 0.13f), maxParticles: 42, sizeMin: 5.5f, sizeMax: 10.5f);
            CreateSoftHazeParticles(parent, "NightForest_LowMist_West", new Vector3(-34f, 1.55f, 10f), new Vector3(28f, 2.5f, 64f),
                new Color(0.18f, 0.26f, 0.46f, 0.13f), maxParticles: 30, sizeMin: 5.5f, sizeMax: 9.5f);
            CreateSoftHazeParticles(parent, "NightForest_LowMist_East", new Vector3(+34f, 1.55f, 10f), new Vector3(28f, 2.5f, 64f),
                new Color(0.18f, 0.26f, 0.46f, 0.13f), maxParticles: 30, sizeMin: 5.5f, sizeMax: 9.5f);

            // Subtle warm & moonlit dark-fantasy fireflies
            CreateFireflies(parent, "Fireflies_WarmLantern", new Vector3(0f, 2.8f, 2f), new Vector3(84f, 5.5f, 78f),
                new Color(1.0f, 0.72f, 0.28f, 0.85f), maxParticles: 75, size: 0.11f);
            CreateFireflies(parent, "Fireflies_MoonWisp", new Vector3(0f, 3.2f, -14f), new Vector3(76f, 6.5f, 62f),
                new Color(0.45f, 0.78f, 1.0f, 0.72f), maxParticles: 65, size: 0.10f);

            // Gentle curling dark chimney smoke rising from the rustic cabin stone chimney!
            // Cabin Roof placed at rotY=180 -> Blender (+5.4, +4.6) -> Unity (-5.4, +4.6) at Y = 7.55 + 8.3 = 15.85m!
            var smokeGo = new GameObject("Cabin_ChimneySmoke");
            smokeGo.transform.SetParent(parent, false);
            smokeGo.transform.position = ClubWorldOrigin + new Vector3(-5.4f, 15.85f, +4.6f);
            var ps = smokeGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.0f, 9.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.4f);
            main.startColor = new Color(0.32f, 0.36f, 0.46f, 0.22f);
            main.maxParticles = 28;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 3.5f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 14f;
            sh.radius = 0.55f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 2.2f)));
            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;
            var rend = smokeGo.GetComponent<ParticleSystemRenderer>();
            if (_matHazeParticle != null) rend.sharedMaterial = _matHazeParticle;
        }

        private static void CreateSoftHazeParticles(Transform parent, string name, Vector3 localPos, Vector3 boxSize, Color color, int maxParticles, float sizeMin, float sizeMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7.0f, 12.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = maxParticles / 9.0f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = boxSize;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = grad;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (_matHazeParticle != null) rend.sharedMaterial = _matHazeParticle;
        }

        private static void CreateFireflies(Transform parent, string name, Vector3 pos, Vector3 boxSize, Color color, int maxParticles, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.0f, 7.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.42f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size * 1.3f);
            main.startColor = color;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var em = ps.emission;
            em.rateOverTime = maxParticles / 5.5f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = boxSize;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.45f;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (_matSoftParticle != null) rend.sharedMaterial = _matSoftParticle;
        }

        // =========================================================================
        // 10. INTERACTIVE NOCTURNAL RAVENS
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
            mso.FindProperty("flockCenter").vector3Value = new Vector3(0f, 20f, 6f);
            mso.FindProperty("minOrbitRadius").floatValue = 16f;
            mso.FindProperty("maxOrbitRadius").floatValue = 40f;
            mso.ApplyModifiedProperties();

            int perchedCount = Mathf.Min(8, perchTransforms.Count);
            for (int i = 0; i < perchedCount; i++)
            {
                var crow = (GameObject)PrefabUtility.InstantiatePrefab(crowPrefab, group.transform);
                crow.name = $"Raven_Perched_{i}";
                crow.transform.position = perchTransforms[i].position;
                crow.transform.rotation = Quaternion.Euler(0f, i * 53f, 0f);
                SetupRavenActor(crow, controller, mgr, startFlying: false, perchTransforms[i]);
            }

            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                var crow = (GameObject)PrefabUtility.InstantiatePrefab(crowPrefab, group.transform);
                crow.name = $"Raven_Soaring_{i}";
                crow.transform.position = new Vector3(Mathf.Cos(ang) * 28f, 23f + i * 2.5f, Mathf.Sin(ang) * 28f);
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
        // 11. PLAYER, MAGE, FPS ARMS, PAUSE MENU & MULTIPLAYER SUPPORT (ZERO MANNEQUIN!)
        // =========================================================================
        private static void SetupPlayerAndGameplay(Vector3 firstSpawnPos)
        {
            var player = new GameObject("Player");
            player.tag = "Player";
            player.layer = 2;
            player.transform.position = firstSpawnPos + Vector3.up * 0.15f;
            Vector3 lookToClub = new Vector3(ClubWorldOrigin.x - firstSpawnPos.x, 0f, ClubWorldOrigin.z - firstSpawnPos.z).normalized;
            player.transform.rotation = Quaternion.LookRotation(lookToClub, Vector3.up);

            player.AddComponent<SinglePlayerFallbackGuard>();

            var cc = player.AddComponent<CharacterController>();
            cc.height = 2.0f;
            cc.center = new Vector3(0f, 1.0f, 0f);
            cc.radius = 0.4f;
            cc.stepOffset = 0.38f;

            var movement = player.AddComponent<MageMovementController>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(player.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.52f, 0f);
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
            var standCamY = mso.FindProperty("standingCameraY");
            if (standCamY != null) standCamY.floatValue = 1.52f;
            mso.ApplyModifiedProperties();

            MageSetupMenu.SetupMage();
            Stage1SetupMenu.SetupHudAndWirePlayer();
            MagicSystemSetupMenu.WireScenePlayerAndHudOnly();

            // Explicitly REMOVE the training mannequin (ScarecrowDummy) as requested!
            var dummy = GameObject.Find("ScarecrowDummy");
            if (dummy != null) UnityEngine.Object.DestroyImmediate(dummy);

            AttachFpsArmsToCurrentScene();

            var pauseGo = new GameObject("PauseMenu");
            var pauseCtrl = pauseGo.AddComponent<PauseMenuController>();
            var pso = new SerializedObject(pauseCtrl);
            var menuSceneProp = pso.FindProperty("mainMenuSceneName");
            if (menuSceneProp != null) menuSceneProp.stringValue = "AlchemyMenuScene";
            pso.ApplyModifiedProperties();

            var matchUiGo = new GameObject("MultiplayerMatchUI");
            matchUiGo.AddComponent<MultiplayerMatchUI>();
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

            var ctrl = arms.AddComponent<MageFPSArmsController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("movement").objectReferenceValue = player.GetComponent<MageMovementController>();
            so.FindProperty("spellCaster").objectReferenceValue = player.GetComponent<Magic.SpellCasterController>();
            so.FindProperty("visualSync").objectReferenceValue = player.GetComponentInChildren<MageVisualSync>(true);
            so.FindProperty("viewmodelCamera").objectReferenceValue = vmCam;
            so.ApplyModifiedProperties();
        }

        private static void EnsureSceneInBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool hasNightClub = false;
            foreach (var s in list)
            {
                if (s.path == ScenePath)
                {
                    s.enabled = true;
                    hasNightClub = true;
                }
            }
            if (!hasNightClub) list.Add(new EditorBuildSettingsScene(ScenePath, true));

            int menuIdx = list.FindIndex(s => s.path == AlchemyMenuScenePath);
            if (menuIdx > 0)
            {
                var menuEntry = list[menuIdx];
                list.RemoveAt(menuIdx);
                list.Insert(0, menuEntry);
            }
            EditorBuildSettings.scenes = list.ToArray();
        }

        // =========================================================================
        // 12. VERIFICATION SCREENSHOTS (CABIN EXTERIOR, INTERIOR HERO, EXITS & DJ POSE!)
        // =========================================================================
        [MenuItem("MageArena/Verify Night Club Arena Views")]
        public static void CaptureVerificationViews()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ScenePath)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            // Simulate chimney smoke & haze forward slightly so particles appear cleanly in EditMode captures
            foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude))
            {
                ps.Simulate(5.0f, true, true);
            }

            // 1. Exterior Moonlit Night Cabin Front + Bright Outdoor Lanterns + Starry Night Sky + Outdoor Props!
            CaptureView(outDir + "/Verify_Club_Exterior_Front.png",
                new Vector3(-5.8f, 3.8f, -15.2f),
                new Vector3(0f, 6.4f, +14.0f),
                fov: 68f);

            // 2. Exterior Side Yard + Forest Trail + Bright Lanterns (clear West side-exit path!)
            CaptureView(outDir + "/Verify_Club_SideExit_Spawn.png",
                new Vector3(-23.5f, 3.2f, +12.0f),
                new Vector3(-9.0f, 4.2f, +12.8f),
                fov: 68f);

            // 3. Verify Club Interior stayed 100% dark, foggy & untouched by outdoor moonlight/lantern boosts!
            CaptureView(outDir + "/Verify_Club_Interior_Hero.png",
                ClubWorldOrigin + new Vector3(0f, 2.25f, -8.4f),
                ClubWorldOrigin + new Vector3(0f, 2.55f, +4.8f),
                fov: 68f);

            // 4. Unobstructed Upward Starry Night Sky + Full Moon + Pine Canopy + Cabin Roof Silhouette!
            CaptureView(outDir + "/Verify_Club_StarrySky.png",
                new Vector3(0.0f, 3.6f, -19.0f),
                new Vector3(-4.0f, 22.0f, +26.0f),
                fov: 72f);

            Debug.Log("[NightClubArena] Captured all 4 upgraded KotH verification screenshots in " + outDir);
        }

        private static void CaptureView(string path, Vector3 pos, Vector3 lookAt, float fov)
        {
            var camGo = new GameObject("TempVerifyCam");
            camGo.transform.position = pos;
            camGo.transform.rotation = Quaternion.LookRotation((lookAt - pos).normalized, Vector3.up);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 500f;
            int vmLayer = LayerMask.NameToLayer("Viewmodel");
            if (vmLayer >= 0) cam.cullingMask &= ~(1 << vmLayer);
            var uac = camGo.AddComponent<UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;

            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;

            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        // =========================================================================
        // HELPERS
        // =========================================================================
        private static GameObject SpawnClubFbx(string fbxPath, Transform parent, string name, Vector3 pos, float rotY, Vector3 scale, bool worldSpace = false)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject go;
            if (prefab != null)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            }
            else
            {
                Debug.LogWarning("[NightClubArena] Missing FBX asset: " + fbxPath);
                go = new GameObject(name);
                go.transform.SetParent(parent, false);
            }
            go.name = name;
            if (worldSpace)
            {
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
            }
            else
            {
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            }
            go.transform.localScale = scale;
            RemapClubMaterials(go);
            return go;
        }

        private static void AddInvisibleColliderBox(string name, Transform parent, Vector3 localCenter, Vector3 size, Quaternion? localRot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCenter;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
        }

        private static GameObject SpawnGroundedPrefab(string prefabPath, Transform parent, Vector3 pos, float rotY, float targetHeight, float sinkDepth = 0.05f, bool addCollider = true)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
            go.transform.localScale = Vector3.one;

            Bounds b = ComputeBounds(go);
            if (targetHeight > 0.05f && b.size.y > 0.01f)
            {
                go.transform.localScale *= (targetHeight / b.size.y);
                b = ComputeBounds(go);
            }

            float groundY = SampleY(pos);
            go.transform.position += new Vector3(0f, (groundY - sinkDepth) - b.min.y, 0f);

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

        private static float SampleY(Vector3 worldPos)
        {
            return _terrain != null ? _terrain.SampleHeight(worldPos) + _terrain.transform.position.y : 0f;
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-4f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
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
