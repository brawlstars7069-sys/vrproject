using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.UI;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Builds the cinematic Gothic Alchemy Hall Main Menu scene (Assets/Scenes/AlchemyMenuScene.unity):
    /// - Deep vaulted stone laboratory hall lined with Alchemy Lab Props, Lanterns & Candles, and Cobwebs
    /// - Left 35% kept moody & dark for clean Main Menu UI readability (zero focal props hidden behind buttons)
    /// - Open lit right-center foreground stage ("CharacterStage_Spot") reserved for future character poses
    /// - Massive explosive blast breach in the far wall (Blender sculpted BreachedStoneWall + protruding bricks + BlastRubblePile + toppled furniture/books/potions)
    /// - Mysterious, romantic night mountain vista & Idyllic Fantasy Nature pine forest seen through the breach with layered rolling mist, glowing moon & moonlight shafts
    /// </summary>
    public static class AlchemyMenuSceneBuilderMenu
    {
        private const string ScenePath = "Assets/Scenes/AlchemyMenuScene.unity";
        private const string VolumeProfilePath = "Assets/Configs/AlchemyMenu_VolumeProfile.asset";
        private const string MatOutDir = "Assets/Materials/AlchemyMenu";

        private const string DungeonDir = "Assets/DungeonModularPack/Prefabs";
        private const string AlchemyPropsDir = "Assets/Multistory Dungeons 2/Prefabs/Props";
        private const string AlchemyFurnDir = "Assets/Multistory Dungeons 2/Prefabs/Props/Furniture";
        private const string AlchemyItemsDir = "Assets/Multistory Dungeons 2/Prefabs/Props/Books And Alchemy";
        private const string AlchemyVfxDir = "Assets/Multistory Dungeons 2/Prefabs/VFX";
        private const string LanternsDir = "Assets/Laterns and candles/Prefabs";
        private const string CobwebsDir = "Assets/PolyOne/Cobwebs Pack/Prefabs";
        private const string NatureDir = "Assets/Idyllic Fantasy Nature/Prefabs";
        private const string BlenderDir = "Assets/Models/AlchemyMenu";

        [MenuItem("MageArena/Build Alchemy Main Menu Scene")]
        public static void BuildAlchemyMainMenuScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory("Assets/Configs");
            Directory.CreateDirectory(MatOutDir);

            // 1. Convert Built-in Standard materials in Laterns and candles to URP Lit so nothing renders magenta
            UpgradeLanternMaterialsToUrp();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 2. Cinematic Main Camera looking ALONG the long gothic hall toward the blown-out mountain breach
            // Left ~34% frames moody shadowed stone wall/arches for Main Menu buttons;
            // Center-right showcases open CharacterStage_Spot + candlelit alchemist lab + giant explosive breach & moonlit mountain vista!
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 320f;
            camGo.transform.position = new Vector3(-0.85f, 1.92f, 0.35f);
            camGo.transform.LookAt(new Vector3(0.68f, 2.08f, 16.0f));
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.volumeLayerMask = ~0;

            var worldRoot = new GameObject("AlchemyMenuWorld");

            // 3. Shared materials
            var dungeonWallMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/DungeonModularPack/Materials/M_Wall.mat");
            var mountainMat = CreateOrUpdateMountainMaterial();
            var moonMat = CreateOrUpdateMoonMaterial();
            var scorchMat = CreateOrUpdateScorchMaterial();
            var godRayMat = CreateOrUpdateGodRayMaterial();

            // 4. Architecture: Grand vaulted gothic alchemy hall + giant blasted rear wall breach
            var archRoot = new GameObject("01_HallArchitecture");
            archRoot.transform.SetParent(worldRoot.transform, false);
            BuildHallArchitecture(archRoot.transform, dungeonWallMat, scorchMat);

            // 5. Reserved empty Character Stage Marker (right-center foreground/midground, open floor!)
            var stageSpot = new GameObject("CharacterStage_Spot");
            stageSpot.transform.SetParent(worldRoot.transform, false);
            stageSpot.transform.position = new Vector3(1.55f, 0.0f, 5.15f);
            stageSpot.transform.rotation = Quaternion.Euler(0f, -158f, 0f);

            // 6. Furnish Alchemy Lab Props (Left moody backdrop, Right hero lab, Explosion aftermath near breach)
            var propsRoot = new GameObject("02_AlchemyLabProps");
            propsRoot.transform.SetParent(worldRoot.transform, false);
            FurnishAlchemyLaboratory(propsRoot.transform);

            // 7. Lanterns, hanging chains, glowing candles & cobwebs
            var decorRoot = new GameObject("03_LanternsCandlesCobwebs");
            decorRoot.transform.SetParent(worldRoot.transform, false);
            PlaceLanternsCandlesAndCobwebs(decorRoot.transform);

            // 8. Mysterious romantic night mountains, cliffs & Idyllic Fantasy Nature pine forest outside the breach
            var vistaRoot = new GameObject("04_NightMountainForestVista");
            vistaRoot.transform.SetParent(worldRoot.transform, false);
            BuildNightMountainForestVista(vistaRoot.transform, mountainMat, moonMat);

            // 9. Atmospheric fog layers, breach drifting mist, arcane dust motes & moonlight shafts
            var fxRoot = new GameObject("05_AtmosphereAndFogVFX");
            fxRoot.transform.SetParent(worldRoot.transform, false);
            BuildAtmosphereAndFogVfx(fxRoot.transform, godRayMat);

            // 10. Cinematic Lighting, Night Skybox, Exponential Fog & URP Post-Processing Volume
            var lightRoot = new GameObject("06_CinematicLighting");
            lightRoot.transform.SetParent(worldRoot.transform, false);
            SetupCinematicLightingAndVolume(lightRoot.transform);

            // 11. Wire MainMenuController (exact same working Main Menu UI on the left!)
            var menuGo = new GameObject("MainMenuController");
            var menuCtrl = menuGo.AddComponent<MainMenuController>();
            var so = new SerializedObject(menuCtrl);
            so.FindProperty("gameSceneName").stringValue = "NordicArenaScene";
            so.FindProperty("menuCamera").objectReferenceValue = cam;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[MageArena] Built cinematic Alchemy Menu Scene at " + ScenePath);
        }

        [MenuItem("MageArena/Verify/Capture Alchemy Menu Screenshots")]
        public static void CaptureVerificationScreenshots()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var cam = Camera.main;
            if (cam == null)
            {
                Debug.LogError("No Main Camera found in AlchemyMenuScene!");
                return;
            }

            // Simulate particle systems forward so valley mist, breach fog & dust motes are clearly visible in Edit Mode!
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude))
            {
                ps.Simulate(6.0f, true, true);
            }

            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var prevRt = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "AlchemyMenu_MainCamera.png"), tex.EncodeToPNG());

            // Also render a second version with a translucent left-side UI guide overlay showing where Main Menu buttons sit
            var uiPreview = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            var pixels = tex.GetPixels32();
            // MainMenu buttons occupy approx x: 6%..29%, y: 24%..76% on 1920x1080
            int bx0 = Mathf.RoundToInt(1920 * 0.055f);
            int bx1 = Mathf.RoundToInt(1920 * 0.285f);
            int by0 = Mathf.RoundToInt(1080 * 0.24f);
            int by1 = Mathf.RoundToInt(1080 * 0.76f);
            for (int y = by0; y < by1; y++)
            {
                for (int x = bx0; x < bx1; x++)
                {
                    int idx = y * 1920 + x;
                    bool border = (x - bx0 < 3) || (bx1 - x <= 3) || (y - by0 < 3) || (by1 - y <= 3);
                    if (border)
                    {
                        pixels[idx] = new Color32(235, 190, 95, 255);
                    }
                    else
                    {
                        var c = pixels[idx];
                        pixels[idx] = new Color32((byte)(c.r * 0.65f), (byte)(c.g * 0.65f), (byte)(c.b * 0.68f), 255);
                    }
                }
            }
            uiPreview.SetPixels32(pixels);
            uiPreview.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "AlchemyMenu_WithUIGuide.png"), uiPreview.EncodeToPNG());

            // Third shot: Closer angle looking directly through the blown-out breach at the mountains & rubble
            Vector3 savedPos = cam.transform.position;
            Quaternion savedRot = cam.transform.rotation;
            cam.transform.position = new Vector3(0.15f, 2.25f, 8.2f);
            cam.transform.LookAt(new Vector3(0.55f, 2.55f, 20.0f));
            cam.Render();
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "AlchemyMenu_BreachCloseup.png"), tex.EncodeToPNG());

            cam.transform.position = savedPos;
            cam.transform.rotation = savedRot;
            cam.targetTexture = prevRt;
            RenderTexture.active = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(uiPreview);

            Debug.Log("[MageArena] Captured 3 AlchemyMenuScene verification screenshots!");
        }

        // =========================================================================
        // 1. UPGRADE LANTERNS & CANDLES MATERIALS FROM BUILT-IN TO URP LIT
        // =========================================================================
        private static void UpgradeLanternMaterialsToUrp()
        {
            string matDir = "Assets/Laterns and candles/Materials";
            if (!Directory.Exists(matDir)) return;

            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            var urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (urpLit == null) return;

            var guids = AssetDatabase.FindAssets("t:Material", new[] { matDir });
            int upgraded = 0;
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;
                if (mat.shader.name.Contains("Universal Render Pipeline")) continue;

                Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                Texture bumpTex = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                Texture emisTex = mat.HasProperty("_EmissionMap") ? mat.GetTexture("_EmissionMap") : null;
                Color baseCol = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                Color emisCol = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
                bool isFlame = mat.name.ToLowerInvariant().Contains("flame");
                bool isGlass = mat.name.ToLowerInvariant().Contains("glass");

                mat.shader = isFlame && urpUnlit != null ? urpUnlit : urpLit;
                if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", isGlass ? new Color(baseCol.r, baseCol.g, baseCol.b, 0.35f) : baseCol);
                if (bumpTex != null && mat.HasProperty("_BumpMap"))
                {
                    mat.SetTexture("_BumpMap", bumpTex);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (emisTex != null && mat.HasProperty("_EmissionMap"))
                {
                    mat.SetTexture("_EmissionMap", emisTex);
                    mat.SetColor("_EmissionColor", emisCol.maxColorComponent > 0.05f ? emisCol * 1.4f : new Color(1.0f, 0.7f, 0.3f));
                    mat.EnableKeyword("_EMISSION");
                }
                else if (mat.name.ToLowerInvariant().Contains("emission") && mat.HasProperty("_EmissionColor"))
                {
                    mat.SetColor("_EmissionColor", emisCol.maxColorComponent > 0.05f ? emisCol * 1.4f : new Color(1.0f, 0.72f, 0.32f));
                    mat.EnableKeyword("_EMISSION");
                }

                if (isGlass || isFlame)
                {
                    if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                    if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", isFlame ? 2f : 0f);
                    mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)(isFlame ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                    mat.SetInt("_ZWrite", 0);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else if (mat.HasProperty("_Smoothness"))
                {
                    mat.SetFloat("_Smoothness", 0.25f);
                }

                EditorUtility.SetDirty(mat);
                upgraded++;
            }
            if (upgraded > 0) AssetDatabase.SaveAssets();
        }

        // =========================================================================
        // 2. HALL ARCHITECTURE + SCULPTED BREACHED STONE WALL & BLAST RUBBLE
        // =========================================================================
        private static void BuildHallArchitecture(Transform parent, Material dungeonWallMat, Material scorchMat)
        {
            var tileA = LoadPrefab(DungeonDir + "/Tile_A.prefab");
            var tileB = LoadPrefab(DungeonDir + "/Tile_B.prefab");
            var wallA = LoadPrefab(DungeonDir + "/Wall_A.prefab");
            var wallB = LoadPrefab(DungeonDir + "/Wall_B.prefab");
            var wallC = LoadPrefab(DungeonDir + "/Wall_C.prefab");
            var pillarA = LoadPrefab(DungeonDir + "/Pillar_A.prefab");
            var pillarB = LoadPrefab(DungeonDir + "/Pillar_B.prefab");
            var archA = LoadPrefab(DungeonDir + "/Arch_A.prefab");

            var floorMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/DungeonModularPack/Materials/M_Tile.mat");

            // Log measured native sizes once for exact layout verification
            Debug.Log($"[AlchemySizes] TileA={MeasurePrefabSize(tileA, Vector3.zero)} WallA={MeasurePrefabSize(wallA, Vector3.zero)} PillarA={MeasurePrefabSize(pillarA, Vector3.zero)} ArchA={MeasurePrefabSize(archA, Vector3.zero)}");

            // Measure tile & wall sizes so tiling is 100% seamless
            Vector3 tileSize = MeasurePrefabSize(tileA, new Vector3(4f, 0.4f, 4f));
            float stepX = Mathf.Max(2.0f, tileSize.x);
            float stepZ = Mathf.Max(2.0f, tileSize.z);

            // Solid dark stone sub-floor slab underneath flagstones so ZERO sky leaks through seams
            var subFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            subFloor.name = "StoneSubFloor";
            subFloor.transform.SetParent(parent, false);
            subFloor.transform.position = new Vector3(0f, -0.32f, 6.2f);
            subFloor.transform.localScale = new Vector3(13.0f, 0.50f, 20.5f);
            if (floorMat != null) subFloor.GetComponent<Renderer>().sharedMaterial = floorMat;

            // Stone flagstone floor tiles (X: -6..+6, Z: -3..+16)
            int cols = Mathf.CeilToInt(12.2f / stepX);
            int rows = Mathf.CeilToInt(20.0f / stepZ);
            for (int r = 0; r < rows; r++)
            {
                float z = -2.5f + r * stepZ;
                if (z > 16.2f) break;
                for (int c = 0; c < cols; c++)
                {
                    float x = -((cols - 1) * stepX * 0.5f) + c * stepX;
                    var pref = ((r + c) % 3 == 0 && tileB != null) ? tileB : tileA;
                    if (pref == null) continue;
                    var t = PlaceTopFlush(pref, parent, $"FloorTile_{r}_{c}", new Vector3(x, 0.0f, z), ((r * 7 + c * 3) % 4) * 90f, Vector3.one);
                }
            }

            // Ceiling slab + stone vaulted ceiling tiles at Y = 6.25 (stopped cleanly at Z=15.6 so outer breach rim is crisp)
            var ceilMat = dungeonWallMat != null ? dungeonWallMat : floorMat;
            var ceilSlab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ceilSlab.name = "VaultCeilingCap";
            ceilSlab.transform.SetParent(parent, false);
            ceilSlab.transform.position = new Vector3(0f, 6.55f, 6.0f);
            ceilSlab.transform.localScale = new Vector3(12.8f, 0.55f, 19.6f);
            if (ceilMat != null) ceilSlab.GetComponent<Renderer>().sharedMaterial = ceilMat;

            // Dark heavy timber ceiling beams running across X every 3.6m for rich gothic silhouette
            var beamMat = CreateOrUpdateDarkWoodMaterial();
            for (float z = 1.6f; z <= 14.8f; z += 3.3f)
            {
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
                beam.name = $"CeilingBeam_{z:F1}";
                beam.transform.SetParent(parent, false);
                beam.transform.position = new Vector3(0f, 5.88f, z);
                beam.transform.localScale = new Vector3(11.4f, 0.42f, 0.44f);
                beam.GetComponent<Renderer>().sharedMaterial = beamMat;

                // Angled knee braces supporting each beam on left & right walls
                for (int side = -1; side <= 1; side += 2)
                {
                    var brace = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    brace.name = $"BeamBrace_{z:F1}_{(side < 0 ? "L" : "R")}";
                    brace.transform.SetParent(parent, false);
                    brace.transform.position = new Vector3(side * 4.75f, 5.25f, z);
                    brace.transform.rotation = Quaternion.Euler(0f, 0f, side * 38f);
                    brace.transform.localScale = new Vector3(1.65f, 0.28f, 0.34f);
                    brace.GetComponent<Renderer>().sharedMaterial = beamMat;
                }
            }

            // Side Walls (Left X = -5.45, Right X = +5.45) using DungeonModularPack Wall_A/B/C stacked 2 tiers high
            Vector3 wallSize = MeasurePrefabSize(wallA, new Vector3(4f, 3.6f, 0.6f));
            float wLen = Mathf.Max(2.2f, Mathf.Max(wallSize.x, wallSize.z));
            bool wallRunsAlongX = wallSize.x >= wallSize.z;
            float leftWallYaw = wallRunsAlongX ? 90f : 0f;
            float rightWallYaw = wallRunsAlongX ? -90f : 180f;

            // Solid outer backing slabs behind modular side walls so ZERO light cracks appear
            for (int side = -1; side <= 1; side += 2)
            {
                var backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                backWall.name = side < 0 ? "LeftWallBacking" : "RightWallBacking";
                backWall.transform.SetParent(parent, false);
                backWall.transform.position = new Vector3(side * 5.85f, 3.3f, 6.2f);
                backWall.transform.localScale = new Vector3(0.55f, 7.2f, 20.6f);
                if (dungeonWallMat != null) backWall.GetComponent<Renderer>().sharedMaterial = dungeonWallMat;
            }
            // Rear solid wall behind camera (Z = -3.4)
            var behindCamWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            behindCamWall.name = "BehindCameraWall";
            behindCamWall.transform.SetParent(parent, false);
            behindCamWall.transform.position = new Vector3(0f, 3.3f, -3.6f);
            behindCamWall.transform.localScale = new Vector3(12.6f, 7.2f, 0.6f);
            if (dungeonWallMat != null) behindCamWall.GetComponent<Renderer>().sharedMaterial = dungeonWallMat;

            // Place modular gothic stone walls along both sides (2 tiers for 6.2m gothic height)
            int wCount = Mathf.CeilToInt(19.5f / wLen);
            for (int i = 0; i < wCount; i++)
            {
                float z = -2.2f + i * wLen;
                if (z > 16.0f) break;
                var prefL = (i % 3 == 1 && wallB != null) ? wallB : ((i % 3 == 2 && wallC != null) ? wallC : wallA);
                var prefR = (i % 3 == 2 && wallB != null) ? wallB : ((i % 3 == 0 && wallC != null) ? wallC : wallA);
                if (prefL != null)
                {
                    PlaceGrounded(prefL, parent, $"LeftWall_Lo_{i}", new Vector3(-5.35f, 0f, z), leftWallYaw, new Vector3(1.04f, 1.05f, 1.04f));
                    PlaceGrounded(prefL, parent, $"LeftWall_Hi_{i}", new Vector3(-5.35f, 3.25f, z), leftWallYaw, new Vector3(1.04f, 1.05f, 1.04f));
                }
                if (prefR != null)
                {
                    PlaceGrounded(prefR, parent, $"RightWall_Lo_{i}", new Vector3(5.35f, 0f, z), rightWallYaw, new Vector3(1.04f, 1.05f, 1.04f));
                    PlaceGrounded(prefR, parent, $"RightWall_Hi_{i}", new Vector3(5.35f, 3.25f, z), rightWallYaw, new Vector3(1.04f, 1.05f, 1.04f));
                }
            }

            // Grand Gothic Stone Pillars lining the hall every 3.6m (strong cinematic leading lines!)
            Vector3 pSize = MeasurePrefabSize(pillarA, new Vector3(1f, 3.5f, 1f));
            float pScaleY = pSize.y > 0.1f ? (6.15f / pSize.y) : 1.5f;
            float pScaleXZ = pSize.x > 0.1f ? (0.85f / Mathf.Max(pSize.x, pSize.z)) : 1.0f;
            float[] pillarZs = { 1.8f, 5.4f, 9.0f, 12.6f, 15.2f };
            for (int i = 0; i < pillarZs.Length; i++)
            {
                float pz = pillarZs[i];
                var pPref = (i % 2 == 0 || pillarB == null) ? pillarA : pillarB;
                if (pPref == null) continue;
                PlaceGrounded(pPref, parent, $"Pillar_L_{i}", new Vector3(-5.05f, 0f, pz), 0f, new Vector3(pScaleXZ, pScaleY, pScaleXZ));
                PlaceGrounded(pPref, parent, $"Pillar_R_{i}", new Vector3(5.05f, 0f, pz), 180f, new Vector3(pScaleXZ, pScaleY, pScaleXZ));
            }

            // =========================================================================
            // FAR BLOWN-OUT WALL BREACH (Blender BreachedStoneWall.fbx at Z = 16.0!)
            // Wrapped in parent container so FBX native -90° X import rotation is preserved!
            // =========================================================================
            var breachedWallFbx = AssetDatabase.LoadAssetAtPath<GameObject>(BlenderDir + "/BreachedStoneWall.fbx");
            if (breachedWallFbx != null)
            {
                var bw = InstantiateFbxPreservingImport(breachedWallFbx, parent, "BreachedStoneWall_Far",
                    new Vector3(0f, 0f, 16.0f), Vector3.zero, Vector3.one, dungeonWallMat);
                Debug.Log($"[AlchemyBounds] BreachedWall={CalculateWorldBounds(bw, out _)}");
            }

            // Blast Rubble Piles & scattered masonry radiating inward from the breach!
            var rubbleFbx = AssetDatabase.LoadAssetAtPath<GameObject>(BlenderDir + "/BlastRubblePile.fbx");
            if (rubbleFbx != null)
            {
                var rubblePlacements = new (Vector3 pos, float rotY, Vector3 scale)[]
                {
                    (new Vector3(0.55f, 0.0f, 15.1f),   12f, new Vector3(1.12f, 0.92f, 1.05f)),
                    (new Vector3(-1.95f, 0.0f, 14.8f), 118f, new Vector3(0.95f, 0.85f, 0.92f)),
                    (new Vector3(2.95f, 0.0f, 14.6f),  235f, new Vector3(1.02f, 0.88f, 0.94f)),
                    (new Vector3(0.20f, 0.0f, 12.6f),   65f, new Vector3(0.72f, 0.42f, 0.75f)),
                    (new Vector3(2.15f, 0.0f, 11.4f),  175f, new Vector3(0.58f, 0.34f, 0.62f)),
                    (new Vector3(-0.95f, 0.0f, 10.8f), 290f, new Vector3(0.52f, 0.30f, 0.54f)),
                };
                for (int i = 0; i < rubblePlacements.Length; i++)
                {
                    var rp = rubblePlacements[i];
                    InstantiateFbxPreservingImport(rubbleFbx, parent, $"BlastRubblePile_{i}",
                        rp.pos, new Vector3(0f, rp.rotY, 0f), rp.scale, dungeonWallMat);
                }
            }

            // Subtle blackened blast scorch mark across the flagstones right below the breach
            var scorch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            scorch.name = "BlastScorchFloorMark";
            Object.DestroyImmediate(scorch.GetComponent<Collider>());
            scorch.transform.SetParent(parent, false);
            scorch.transform.position = new Vector3(0.55f, 0.025f, 14.2f);
            scorch.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            scorch.transform.localScale = new Vector3(7.2f, 6.2f, 1f);
            scorch.GetComponent<Renderer>().sharedMaterial = scorchMat;
        }

        // =========================================================================
        // 3. FURNISH ALCHEMY LAB PROPS (ORDERLY WORKSTATIONS + BLAST AFTERMATH)
        // =========================================================================
        private static void FurnishAlchemyLaboratory(Transform parent)
        {
            // --- A. LEFT WALL (Dark, atmospheric, uncluttered behind Main Menu buttons) ---
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Cupboard_Big_Preset_01.prefab"), parent, "Left_CupboardBig_1", new Vector3(-4.62f, 0f, 3.2f), 90f, Vector3.one * 1.10f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Cupboard_Preset_03.prefab"),     parent, "Left_Cupboard_2",    new Vector3(-4.62f, 0f, 6.8f), 90f, Vector3.one * 1.08f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Cupboard_Preset_07.prefab"),     parent, "Left_Cupboard_3",    new Vector3(-4.62f, 0f, 10.4f), 90f, Vector3.one * 1.08f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Ladder_01.prefab"),              parent, "Left_Ladder",        new Vector3(-3.88f, 0f, 4.45f), 78f, Vector3.one * 1.05f);
            PlaceGrounded(LoadPrefab(AlchemyPropsDir + "/Barrels_Preset_02.prefab"),     parent, "Left_Barrels_1",     new Vector3(-3.85f, 0f, 8.6f), 25f, Vector3.one * 1.05f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Bench_Wooden_01.prefab"),        parent, "Left_Bench",         new Vector3(-3.70f, 0f, 2.2f), 85f, Vector3.one * 1.0f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Shelf_Preset_02.prefab"),        parent, "Left_WallShelf_1",   new Vector3(-4.82f, 2.55f, 8.7f), 90f, Vector3.one * 1.15f);

            // --- B. RIGHT WALL & FOREGROUND-RIGHT HERO ALCHEMIST WORKBENCH ---
            // Keep CharacterStage_Spot at (1.40, 0, 5.15) WIDE OPEN!
            // Pull the foreground-right hero workbench cleanly into view (Z = 4.0..7.2, flush along right side X = 3.75)
            // and push the massive tall cupboard deeper back along the wall so it NEVER blocks the alchemy apparatus!
            var heroTable = PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Table_Preset_01.prefab"), parent, "Right_HeroAlchTable", new Vector3(3.75f, 0f, 6.25f), -96f, Vector3.one * 1.12f);
            float heroTopY = GetTopY(heroTable, 0.92f);

            // Rich alchemical apparatus atop hero workbench clearly visible in camera frame!
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Retort_Preset_01.prefab"),  parent, "Hero_Retort",      new Vector3(3.52f, heroTopY, 5.85f), -130f, Vector3.one * 1.22f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Gas_Burner_01.prefab"),     parent, "Hero_GasBurner",   new Vector3(3.78f, heroTopY, 6.32f), -70f,  Vector3.one * 1.20f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Potion_Blue_01.prefab"),    parent, "Hero_PotionBlue",  new Vector3(3.38f, heroTopY, 6.42f), 25f,   Vector3.one * 1.35f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Potion_Red_01.prefab"),     parent, "Hero_PotionRed",   new Vector3(3.48f, heroTopY, 6.72f), -40f,  Vector3.one * 1.32f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Mortar_01.prefab"),         parent, "Hero_Mortar",      new Vector3(3.42f, heroTopY, 5.45f), 15f,   Vector3.one * 1.22f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Scale_01.prefab"),          parent, "Hero_Scale",       new Vector3(3.88f, heroTopY, 5.55f), -110f, Vector3.one * 1.18f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Sandglass_01.prefab"),      parent, "Hero_Sandglass",   new Vector3(3.44f, heroTopY, 6.10f), 10f,   Vector3.one * 1.25f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Books_Preset_02.prefab"),   parent, "Hero_Books",       new Vector3(3.92f, heroTopY, 6.85f), -80f,  Vector3.one * 1.12f);
            PlaceGrounded(LoadPrefab(AlchemyItemsDir + "/Scroll_01.prefab"),         parent, "Hero_Scroll",      new Vector3(3.36f, heroTopY, 6.95f), 32f,   Vector3.one * 1.20f);

            // Alchemist Lectern/Rostrum right in the right-foreground corner + chair beside workbench
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Rostrum_Preset_01.prefab"),  parent, "Right_Rostrum",    new Vector3(3.15f, 0f, 3.65f), -128f, Vector3.one * 1.08f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Chair_01.prefab"),           parent, "Right_Chair_1",    new Vector3(2.92f, 0f, 6.15f), 62f,   Vector3.one * 1.04f);

            // Midground-right towering apothecary shelves rotated so its stocked front faces the room & camera!
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Cupboard_Big_Preset_02.prefab"), parent, "Right_CupboardBig_1", new Vector3(4.55f, 0f, 9.55f), 58f, Vector3.one * 1.10f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Table_Preset_04.prefab"),        parent, "Right_MidTable",      new Vector3(3.95f, 0f, 11.15f), -92f, Vector3.one * 1.06f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Drawer_Preset_01.prefab"),       parent, "Right_Drawer",        new Vector3(4.75f, 0f, 4.45f), -90f, Vector3.one * 1.04f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Shelf_Preset_01.prefab"),        parent, "Right_WallShelf_1",   new Vector3(4.92f, 2.45f, 6.25f), -90f, Vector3.one * 1.20f);
            PlaceGrounded(LoadPrefab(AlchemyFurnDir + "/Shelf_Preset_03.prefab"),        parent, "Right_WallShelf_2",   new Vector3(4.92f, 2.50f, 11.10f), -90f, Vector3.one * 1.18f);
            PlaceGrounded(LoadPrefab(AlchemyPropsDir + "/Treasure_Chest_01.prefab"),     parent, "Right_Chest",         new Vector3(4.05f, 0f, 1.85f), -122f, Vector3.one * 1.05f);
            PlaceGrounded(LoadPrefab(AlchemyPropsDir + "/Jugs_Preset_01.prefab"),        parent, "Right_Jugs",          new Vector3(3.95f, 0f, 7.85f), -35f,  Vector3.one * 1.10f);
            PlaceGrounded(LoadPrefab(AlchemyPropsDir + "/Barrels_Preset_01.prefab"),     parent, "Right_Barrels",       new Vector3(4.30f, 0f, 12.65f), -20f,  Vector3.one * 1.06f);

            // --- C. EXPLOSION AFTERMATH ZONE (Z = 10.5..15.2) — TOPPLED FURNITURE FLANKING THE BREACH (KEEPING CENTER VIEW CLEAR!) ---
            // Tipped wooden alchemy table blown sideways onto the right-side blast rubble
            PlaceTilted(LoadPrefab(AlchemyFurnDir + "/Table_Wooden_02.prefab"), parent, "Blast_ToppledTable",
                new Vector3(3.15f, 0.35f, 13.15f), new Vector3(34f, -122f, 16f), Vector3.one * 1.04f);

            // Knocked-over wooden cupboard fallen onto the left-side blast rubble (lies low & natural on rubble!)
            PlaceTilted(LoadPrefab(AlchemyFurnDir + "/Cupboard_02.prefab"), parent, "Blast_FallenCupboard",
                new Vector3(-3.15f, 0.25f, 13.55f), new Vector3(84f, 38f, -10f), Vector3.one * 0.96f);

            // Toppled wooden chair thrown halfway down the hall by the shockwave
            PlaceTilted(LoadPrefab(AlchemyFurnDir + "/Chair_Wooden_01.prefab"), parent, "Blast_ToppledChair",
                new Vector3(-1.25f, 0.24f, 10.85f), new Vector3(84f, 145f, 12f), Vector3.one * 1.04f);

            // Rolled barrels knocked on their sides
            PlaceTilted(LoadPrefab(AlchemyPropsDir + "/Barrel_01.prefab"), parent, "Blast_RolledBarrel_1",
                new Vector3(3.15f, 0.36f, 13.65f), new Vector3(88f, -42f, 0f), Vector3.one * 1.05f);
            PlaceTilted(LoadPrefab(AlchemyPropsDir + "/Barrel_02.prefab"), parent, "Blast_RolledBarrel_2",
                new Vector3(-2.95f, 0.35f, 11.65f), new Vector3(90f, 34f, 0f), Vector3.one * 1.02f);

            // Scattered blown-out books, scrolls, parchments & spilled potion flasks radiating from the blast hole
            var scatterItems = new (string path, Vector3 pos, Vector3 rot, float scale)[]
            {
                (AlchemyItemsDir + "/Book_01.prefab",       new Vector3(0.45f, 0.04f, 11.2f),  new Vector3(0f, 38f, 0f),   1.2f),
                (AlchemyItemsDir + "/Book_03.prefab",       new Vector3(1.25f, 0.05f, 10.4f),  new Vector3(12f, 142f, 8f), 1.2f),
                (AlchemyItemsDir + "/Book_05.prefab",       new Vector3(-0.35f, 0.06f, 12.1f), new Vector3(-8f, -55f, 0f), 1.25f),
                (AlchemyItemsDir + "/Paper_01.prefab",      new Vector3(0.85f, 0.03f, 9.6f),   new Vector3(0f, 22f, 0f),   1.3f),
                (AlchemyItemsDir + "/Paper_03.prefab",      new Vector3(-0.55f, 0.03f, 9.1f),  new Vector3(0f, 118f, 0f),  1.3f),
                (AlchemyItemsDir + "/Paper_04.prefab",      new Vector3(1.85f, 0.03f, 11.6f),  new Vector3(0f, -72f, 0f),  1.3f),
                (AlchemyItemsDir + "/Paper_05.prefab",      new Vector3(0.10f, 0.03f, 8.2f),   new Vector3(0f, 64f, 0f),   1.25f),
                (AlchemyItemsDir + "/Scroll_01.prefab",     new Vector3(1.55f, 0.06f, 12.8f),  new Vector3(4f, 85f, 0f),   1.25f),
                (AlchemyItemsDir + "/Flask_02.prefab",      new Vector3(1.10f, 0.11f, 11.8f),  new Vector3(84f, 28f, 0f),  1.25f),
                (AlchemyItemsDir + "/Flask_04.prefab",      new Vector3(-0.75f, 0.10f, 12.8f), new Vector3(86f, -64f, 0f), 1.22f),
                (AlchemyItemsDir + "/Potion_Blue_01.prefab",new Vector3(0.95f, 0.10f, 13.4f),  new Vector3(82f, 115f, 0f), 1.35f),
                (AlchemyItemsDir + "/Potion_Red_01.prefab", new Vector3(-1.35f, 0.10f, 11.4f), new Vector3(85f, -20f, 0f), 1.32f),
                (AlchemyItemsDir + "/Bottle_01.prefab",     new Vector3(2.65f, 0.09f, 10.8f),  new Vector3(88f, 52f, 0f),  1.25f),
                (AlchemyItemsDir + "/Glass_Jar_01.prefab",  new Vector3(-1.85f, 0.14f, 12.3f), new Vector3(78f, 165f, 0f), 1.20f),
                (AlchemyItemsDir + "/Stand_01.prefab",      new Vector3(1.70f, 0.12f, 13.1f),  new Vector3(75f, 44f, 22f), 1.15f),
            };
            for (int i = 0; i < scatterItems.Length; i++)
            {
                var sc = scatterItems[i];
                PlaceTilted(LoadPrefab(sc.path), parent, $"BlastDebris_{i}", sc.pos, sc.rot, Vector3.one * sc.scale);
            }
        }

        // =========================================================================
        // 4. LANTERNS, HANGING CHAINS, DRIPPING CANDLES & COBWEBS
        // =========================================================================
        private static void PlaceLanternsCandlesAndCobwebs(Transform parent)
        {
            var chainPref = LoadPrefab(LanternsDir + "/ceiling chain.prefab");
            var lantern1 = LoadPrefab(LanternsDir + "/Latern1.prefab");
            var lantern3 = LoadPrefab(LanternsDir + "/Latern3.prefab");
            var lantern5 = LoadPrefab(LanternsDir + "/Latern5.prefab");
            var candle1 = LoadPrefab(LanternsDir + "/Candle1.prefab");
            var candle2 = LoadPrefab(LanternsDir + "/Candle2.prefab");
            var floorCandelabra1 = LoadPrefab(AlchemyPropsDir + "/Candlestick_Floor_01_Lit.prefab");
            var floorCandelabra2 = LoadPrefab(AlchemyPropsDir + "/Candlestick_Floor_02_Lit.prefab");
            var candlesCluster1 = LoadPrefab(AlchemyPropsDir + "/Candles_01.prefab");
            var candlesCluster3 = LoadPrefab(AlchemyPropsDir + "/Candles_03.prefab");
            var candleFireFx = LoadPrefab(AlchemyVfxDir + "/Candle_Fire_FX_02.prefab");

            // Hanging Wrought-Iron Lanterns on Chains from the vaulted ceiling beams
            var hangingSpots = new (Vector3 pos, GameObject lanternPref, float tiltZ)[]
            {
                (new Vector3(2.75f, 3.65f, 4.9f),  lantern1,  0f),
                (new Vector3(-2.65f, 3.85f, 6.2f), lantern3,  0f),
                (new Vector3(2.45f, 3.70f, 9.6f),  lantern5,  4f),
                (new Vector3(-2.15f, 3.90f, 11.4f),lantern1, -7f), // Slightly skewed near blast zone!
            };
            for (int i = 0; i < hangingSpots.Length; i++)
            {
                var hs = hangingSpots[i];
                if (chainPref != null)
                {
                    var ch = PlaceSimple(chainPref, parent, $"HangingChain_{i}", hs.pos + Vector3.up * 0.65f, new Vector3(0f, i * 45f, hs.tiltZ), new Vector3(1.0f, 1.35f, 1.0f));
                }
                if (hs.lanternPref != null)
                {
                    PlaceSimple(hs.lanternPref, parent, $"HangingLantern_{i}", hs.pos, new Vector3(0f, i * 35f, hs.tiltZ), Vector3.one * 1.15f);
                }
            }

            // Floor standing lit candelabras framing the right-side alchemist zone & CharacterStage_Spot!
            PlaceGrounded(floorCandelabra1, parent, "FloorCandelabra_RightFG", new Vector3(2.92f, 0f, 4.65f), -35f, Vector3.one * 1.15f);
            PlaceGrounded(floorCandelabra2, parent, "FloorCandelabra_RightMid", new Vector3(3.15f, 0f, 8.35f), 25f, Vector3.one * 1.15f);
            PlaceGrounded(floorCandelabra1, parent, "FloorCandelabra_LeftDeep", new Vector3(-3.35f, 0f, 9.55f), 55f, Vector3.one * 1.08f);

            // Candle clusters on the foreground-right alchemy workbench & rostrum
            PlaceGrounded(candlesCluster1, parent, "WorkbenchCandles_1", new Vector3(3.38f, 0.92f, 5.65f), 15f, Vector3.one * 1.22f);
            PlaceGrounded(candlesCluster3, parent, "WorkbenchCandles_2", new Vector3(3.75f, 0.92f, 7.05f), -40f, Vector3.one * 1.18f);
            PlaceGrounded(candle1, parent, "LanternPackCandle_1", new Vector3(3.35f, 0.92f, 6.55f), 0f, Vector3.one * 1.25f);
            PlaceGrounded(candle2, parent, "LanternPackCandle_2", new Vector3(3.48f, 0.92f, 6.62f), 45f, Vector3.one * 1.15f);

            if (candleFireFx != null)
            {
                PlaceSimple(candleFireFx, parent, "CandleFlame_FG1", new Vector3(3.38f, 1.24f, 5.65f), Vector3.zero, Vector3.one * 1.1f);
                PlaceSimple(candleFireFx, parent, "CandleFlame_FG2", new Vector3(3.75f, 1.24f, 7.05f), Vector3.zero, Vector3.one * 1.1f);
            }

            // Delicate Cobwebs (PolyOne) tucked into upper gothic arches, beams, bookshelves & corners
            var cobwebSpecs = new (int idx, Vector3 pos, Vector3 rot, float scale)[]
            {
                (1,  new Vector3(-4.55f, 5.15f, 2.6f),  new Vector3(0f, 42f, 0f),   1.35f),
                (2,  new Vector3(-4.65f, 4.65f, 6.2f),  new Vector3(0f, 88f, 0f),   1.55f),
                (4,  new Vector3(4.55f,  5.10f, 3.1f),  new Vector3(0f, -45f, 0f),  1.30f),
                (6,  new Vector3(4.65f,  4.85f, 7.6f),  new Vector3(0f, -92f, 0f),  1.50f),
                (7,  new Vector3(-4.45f, 3.10f, 4.5f),  new Vector3(0f, 75f, 0f),   1.10f),
                (9,  new Vector3(4.45f,  3.25f, 8.9f),  new Vector3(0f, -80f, 0f),  1.15f),
                (11, new Vector3(-3.35f, 5.70f, 12.1f), new Vector3(0f, 35f, 0f),   1.55f),
                (12, new Vector3(3.65f,  5.60f, 12.1f), new Vector3(0f, -35f, 0f),  1.55f),
                (14, new Vector3(-4.55f, 5.05f, 14.8f), new Vector3(0f, 60f, 0f),   1.45f),
                (15, new Vector3(4.55f,  4.95f, 14.9f), new Vector3(0f, -58f, 0f),  1.45f),
            };
            foreach (var cw in cobwebSpecs)
            {
                var pref = LoadPrefab($"{CobwebsDir}/SM_Cobwebs_{cw.idx:00}.prefab");
                if (pref != null)
                {
                    PlaceSimple(pref, parent, $"Cobweb_{cw.idx:00}", cw.pos, cw.rot, Vector3.one * cw.scale);
                }
            }
        }

        // =========================================================================
        // 5. MYSTERIOUS ROMANTIC NIGHT MOUNTAINS & IDYLLIC FANTASY NATURE FOREST
        // =========================================================================
        private static void BuildNightMountainForestVista(Transform parent, Material mountainMat, Material moonMat)
        {
            // Cliffside rocky drop-off right outside the blown-out wall breach (feels perched HIGH in the mountains!)
            var cliff1 = LoadPrefab(NatureDir + "/Cliff_01.prefab");
            var cliff2 = LoadPrefab(NatureDir + "/Cliff_02.prefab");
            var cliff3 = LoadPrefab(NatureDir + "/Cliff_03.prefab");
            var cliff4 = LoadPrefab(NatureDir + "/Cliff_04.prefab");
            var rockBig1 = LoadPrefab(NatureDir + "/Rock_Big_01.prefab");
            var rockBig2 = LoadPrefab(NatureDir + "/Rock_Big_02.prefab");
            var firSample = LoadPrefab(NatureDir + "/Fir_01.prefab");
            Debug.Log($"[AlchemySizes] Cliff1={MeasurePrefabSize(cliff1, Vector3.zero)} RockBig1={MeasurePrefabSize(rockBig1, Vector3.zero)} Fir1={MeasurePrefabSize(firSample, Vector3.zero)}");

            // Normalize cliff & rock scales from their actual measured bounds so they NEVER intrude into Z < 17.5!
            Vector3 c1Sz = MeasurePrefabSize(cliff1, new Vector3(10f, 8f, 10f));
            float cliffNorm = 10.0f / Mathf.Max(4f, Mathf.Max(c1Sz.x, c1Sz.z));
            Vector3 r1Sz = MeasurePrefabSize(rockBig1, new Vector3(3f, 2f, 3f));
            float rockNorm = 2.6f / Mathf.Max(1f, Mathf.Max(r1Sz.x, r1Sz.z));

            // Helper: place cliff/rock outside Z >= minZ with its top flush at targetTopY
            void PlaceExteriorCliff(GameObject pref, string name, float x, float targetTopY, float minZ, float rotY, float mult)
            {
                if (pref == null) return;
                var go = PlaceSimple(pref, parent, name, new Vector3(x, targetTopY, minZ + 6f), new Vector3(0f, rotY, 0f), Vector3.one * (cliffNorm * mult));
                Bounds b = CalculateWorldBounds(go, out bool ok);
                if (ok)
                {
                    float dy = targetTopY - b.max.y;
                    float dz = b.min.z < minZ ? (minZ - b.min.z) : 0f;
                    go.transform.position += new Vector3(0f, dy, dz);
                }
            }

            // Immediate rocky cliff precipice dropping steeply BELOW the room floor (Y <= -0.5) right outside Z >= 17.6!
            PlaceExteriorCliff(cliff1, "MountainCliff_LedgeL", -6.5f, -0.6f, 17.8f,  18f, 1.35f);
            PlaceExteriorCliff(cliff2, "MountainCliff_LedgeC",  1.5f, -1.8f, 18.6f, -25f, 1.45f);
            PlaceExteriorCliff(cliff3, "MountainCliff_LedgeR",  9.0f, -0.5f, 18.0f, 140f, 1.45f);

            // Steep dramatic flanking crags framing the misty valley further out (Z >= 32)
            PlaceExteriorCliff(cliff4, "MountainCliff_FlankL", -17.5f, 5.5f, 32.0f,  65f, 2.3f);
            PlaceExteriorCliff(cliff3, "MountainCliff_FlankR",  19.5f, 6.5f, 34.0f, -48f, 2.5f);
            PlaceExteriorCliff(cliff1, "MountainCliff_MidL",   -24.0f, 9.0f, 48.0f,  15f, 2.8f);
            PlaceExteriorCliff(cliff2, "MountainCliff_MidR",    26.0f,10.5f, 50.0f, -62f, 3.0f);

            // Small jagged boulders clinging right to the exterior stone ledge outside the breach
            if (rockBig1 != null)
            {
                var rk1 = PlaceSimple(rockBig1, parent, "ExteriorRock_L", new Vector3(-2.6f, -0.4f, 18.0f), new Vector3(0f, 40f, 0f), Vector3.one * (rockNorm * 0.9f));
                Bounds b1 = CalculateWorldBounds(rk1, out bool ok1);
                if (ok1) rk1.transform.position += new Vector3(0f, -0.35f - b1.max.y, Mathf.Max(0f, 17.3f - b1.min.z));
            }
            if (rockBig2 != null)
            {
                var rk2 = PlaceSimple(rockBig2, parent, "ExteriorRock_R", new Vector3(3.8f, -0.4f, 18.2f), new Vector3(0f, 125f, 0f), Vector3.one * (rockNorm * 1.0f));
                Bounds b2 = CalculateWorldBounds(rk2, out bool ok2);
                if (ok2) rk2.transform.position += new Vector3(0f, -0.30f - b2.max.y, Mathf.Max(0f, 17.3f - b2.min.z));
            }

            // Lush Idyllic Fantasy Nature Pine & Mystical Forest cascading across the mountain valley outside the breach!
            GameObject[] firs =
            {
                LoadPrefab(NatureDir + "/Fir_01.prefab"),
                LoadPrefab(NatureDir + "/Fir_02.prefab"),
                LoadPrefab(NatureDir + "/Fir_03.prefab"),
                LoadPrefab(NatureDir + "/Fir_04.prefab"),
                LoadPrefab(NatureDir + "/Fir_05.prefab"),
            };
            GameObject[] mysticTrees =
            {
                LoadPrefab(NatureDir + "/BroadleafTree_01_Blue.prefab"),
                LoadPrefab(NatureDir + "/BroadleafTree_02_Purple.prefab"),
                LoadPrefab(NatureDir + "/BroadleafTree_03_Blue.prefab"),
                LoadPrefab(NatureDir + "/WillowTree_01_Blue.prefab"),
            };

            Vector3 firSz = MeasurePrefabSize(firSample, new Vector3(4f, 10f, 4f));
            float firNorm = 11.5f / Mathf.Max(3f, firSz.y);

            var rng = new System.Random(7733);
            int treeIdx = 0;

            // Near valley evergreens rising up from the rocky mountainside so treetops frame the lower third of the blast breach!
            for (int i = 0; i < 38; i++)
            {
                float z = 22.5f + (float)rng.NextDouble() * 34.0f;
                float spread = Mathf.Lerp(14f, 38f, (z - 22.5f) / 34.0f);
                float x = ((float)rng.NextDouble() * 2f - 1f) * spread + 1.2f;

                // Valley dip right along the center sightline so distant alpine peaks & full moon shine unobstructed!
                float centerFactor = Mathf.Clamp01(Mathf.Abs(x - 1.5f) / 10.5f);
                float targetTopY = Mathf.Lerp(1.2f, 5.8f, centerFactor) + (float)rng.NextDouble() * 1.8f;

                // Use mostly tall alpine Firs so the mountain forest silhouette looks majestic and moody;
                // sprinkle subtle blue/purple broadleaf accents along the outer flanks only!
                bool useMystic = (i % 7 == 0 && centerFactor > 0.55f);
                GameObject pref = useMystic
                    ? mysticTrees[rng.Next(mysticTrees.Length)]
                    : firs[rng.Next(firs.Length)];
                if (pref == null) pref = firs[0];
                if (pref == null) continue;

                float sc = firNorm * (0.85f + (float)rng.NextDouble() * 0.60f);
                var tr = PlaceSimple(pref, parent, $"ForestTree_{treeIdx++}",
                    new Vector3(x, -6f, z),
                    new Vector3(0f, (float)rng.NextDouble() * 360f, 0f),
                    Vector3.one * sc);
                Bounds tb = CalculateWorldBounds(tr, out bool tok);
                if (tok)
                {
                    tr.transform.position += new Vector3(0f, targetTopY - tb.max.y, 0f);
                }
            }

            // Distant deep forest canopy silhouette along the mountain base (Z = 52..74)
            for (int i = 0; i < 24; i++)
            {
                float z = 52.0f + (float)rng.NextDouble() * 22.0f;
                float x = ((float)rng.NextDouble() * 2f - 1f) * 52f + 2f;
                var pref = firs[rng.Next(firs.Length)];
                if (pref == null) continue;
                float sc = firNorm * (1.25f + (float)rng.NextDouble() * 0.85f);
                var tr = PlaceSimple(pref, parent, $"FarForestFir_{treeIdx++}",
                    new Vector3(x, -8f, z),
                    new Vector3(0f, (float)rng.NextDouble() * 360f, 0f),
                    Vector3.one * sc);
                Bounds tb = CalculateWorldBounds(tr, out bool tok);
                if (tok)
                {
                    float farTopY = 2.5f + (float)rng.NextDouble() * 4.5f;
                    tr.transform.position += new Vector3(0f, farTopY - tb.max.y, 0f);
                }
            }

            // Blender Sculpted Towering Layered Alpine Night Mountain Range (rotY = 180 so Blender +Y near->far ridges go along Unity +Z!)
            var mtnFbx = AssetDatabase.LoadAssetAtPath<GameObject>(BlenderDir + "/NightMountainRange.fbx");
            if (mtnFbx != null)
            {
                var mtn = InstantiateFbxPreservingImport(mtnFbx, parent, "NightMountainRange_Vista",
                    new Vector3(2.5f, 0.0f, 64.0f), new Vector3(0f, 180f, 0f), new Vector3(1.15f, 1.05f, 1.10f), mountainMat);
                Bounds mb = CalculateWorldBounds(mtn, out bool mok);
                if (mok && mb.min.z < 52.0f)
                {
                    mtn.transform.position += new Vector3(0f, 0f, 52.0f - mb.min.z);
                }
                Debug.Log($"[AlchemyBounds] Mountains={CalculateWorldBounds(mtn, out _)}");
            }

            // Glowing Romantic Full Moon framed cleanly in the clear sky gap between the alpine peaks!
            var moonGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            moonGo.name = "FullMoon_Luminous";
            Object.DestroyImmediate(moonGo.GetComponent<Collider>());
            moonGo.transform.SetParent(parent, false);
            moonGo.transform.position = new Vector3(-2.5f, 23.2f, 140.0f);
            moonGo.transform.localScale = Vector3.one * 6.8f;
            moonGo.GetComponent<Renderer>().sharedMaterial = moonMat;

            // Soft additive moon halo glow right around the moon disc
            var haloMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/Mat_VFX_Glow_Add.mat");
            if (haloMat != null)
            {
                var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                halo.name = "FullMoon_Halo";
                Object.DestroyImmediate(halo.GetComponent<Collider>());
                halo.transform.SetParent(moonGo.transform, false);
                halo.transform.localPosition = new Vector3(0f, 0f, -0.6f);
                halo.transform.localScale = Vector3.one * 4.2f;
                halo.GetComponent<Renderer>().sharedMaterial = haloMat;
            }
        }

        // =========================================================================
        // 6. MYSTERIOUS ROMANTIC ATMOSPHERIC FOG, DRIFTING MIST & MOONLIGHT SHAFTS
        // =========================================================================
        private static void BuildAtmosphereAndFogVfx(Transform parent, Material godRayMat)
        {
            var smokeMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/Mat_VFX_Smoke_Alpha.mat");
            var glowMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/Mat_VFX_Glow_Add.mat");

            // Layer 1: Rolling Mysterious Mountain Valley Mist hovering over the pine forest outside the breach
            if (smokeMat != null)
            {
                var valleyMist = new GameObject("VFX_MountainValleyMist");
                valleyMist.transform.SetParent(parent, false);
                valleyMist.transform.position = new Vector3(2.0f, -1.5f, 36.0f);
                var ps = valleyMist.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.prewarm = true;
                main.maxParticles = 90;
                main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
                main.startSize = new ParticleSystem.MinMaxCurve(14f, 26f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.42f, 0.58f, 0.78f, 0.20f),
                    new Color(0.56f, 0.70f, 0.88f, 0.14f));
                var em = ps.emission; em.rateOverTime = 6.5f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(44f, 6f, 26f);
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.x = new ParticleSystem.MinMaxCurve(0.45f, 1.15f); vel.y = new ParticleSystem.MinMaxCurve(0.05f, 0.20f);
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0.80f, 0.75f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                valleyMist.GetComponent<ParticleSystemRenderer>().sharedMaterial = smokeMat;

                // Layer 2: Wispy Cold Mountain Fog drifting IN through the blown-out stone breach across the rubble!
                var breachFog = new GameObject("VFX_BreachDriftingFog");
                breachFog.transform.SetParent(parent, false);
                breachFog.transform.position = new Vector3(0.55f, 1.05f, 14.8f);
                var bps = breachFog.AddComponent<ParticleSystem>();
                var bm = bps.main;
                bm.loop = true;
                bm.prewarm = true;
                bm.maxParticles = 55;
                bm.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 9.5f);
                bm.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
                bm.startSize = new ParticleSystem.MinMaxCurve(2.8f, 5.2f);
                bm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                bm.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.50f, 0.68f, 0.90f, 0.14f),
                    new Color(0.68f, 0.80f, 0.96f, 0.10f));
                var bem = bps.emission; bem.rateOverTime = 6.0f;
                var bsh = bps.shape; bsh.shapeType = ParticleSystemShapeType.Box; bsh.scale = new Vector3(5.6f, 2.2f, 2.6f);
                var bvel = bps.velocityOverLifetime; bvel.enabled = true;
                bvel.z = new ParticleSystem.MinMaxCurve(-0.95f, -0.35f);
                bvel.y = new ParticleSystem.MinMaxCurve(-0.08f, 0.12f);
                var bcol = bps.colorOverLifetime; bcol.enabled = true; bcol.color = g;
                breachFog.GetComponent<ParticleSystemRenderer>().sharedMaterial = smokeMat;
            }

            // Layer 3: Floating Warm Candlelit Dust Motes & Faint Arcane Sparkles inside the hall
            if (glowMat != null)
            {
                var dustGo = new GameObject("VFX_HallDustMotes");
                dustGo.transform.SetParent(parent, false);
                dustGo.transform.position = new Vector3(0.8f, 2.4f, 7.5f);
                var dps = dustGo.AddComponent<ParticleSystem>();
                var dm = dps.main;
                dm.loop = true;
                dm.prewarm = true;
                dm.maxParticles = 140;
                dm.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
                dm.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.22f);
                dm.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.085f);
                dm.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(1.0f, 0.82f, 0.52f, 0.65f),
                    new Color(0.62f, 0.84f, 1.0f, 0.55f));
                var dem = dps.emission; dem.rateOverTime = 16f;
                var dsh = dps.shape; dsh.shapeType = ParticleSystemShapeType.Box; dsh.scale = new Vector3(9.5f, 4.4f, 13.5f);
                var dnoise = dps.noise; dnoise.enabled = true; dnoise.strength = 0.22f; dnoise.frequency = 0.35f;
                var dcol = dps.colorOverLifetime; dcol.enabled = true;
                var dg = new Gradient();
                dg.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.3f), new GradientAlphaKey(0f, 1f) });
                dcol.color = dg;
                dustGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = glowMat;

                // Subtle Starfield in the night sky visible through the breach
                var starsGo = new GameObject("VFX_NightStars");
                starsGo.transform.SetParent(parent, false);
                starsGo.transform.position = new Vector3(4f, 24f, 145f);
                var sps = starsGo.AddComponent<ParticleSystem>();
                var sm = sps.main;
                sm.loop = true;
                sm.prewarm = true;
                sm.maxParticles = 85;
                sm.startLifetime = 20f;
                sm.startSpeed = 0f;
                sm.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
                sm.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.85f, 0.92f, 1.0f, 0.85f),
                    new Color(1.0f, 0.95f, 0.82f, 0.75f));
                var sem = sps.emission; sem.rateOverTime = 5f;
                var ssh = sps.shape; ssh.shapeType = ParticleSystemShapeType.Box; ssh.scale = new Vector3(95f, 28f, 8f);
                starsGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = glowMat;
            }

            // Layer 4: Subtle Painterly Volumetric-Style Moonlight Shafts slanting from the breach into the hall
            for (int i = 0; i < 2; i++)
            {
                var shaft = GameObject.CreatePrimitive(PrimitiveType.Quad);
                shaft.name = $"MoonlightShaft_{i}";
                Object.DestroyImmediate(shaft.GetComponent<Collider>());
                shaft.transform.SetParent(parent, false);
                shaft.transform.position = i == 0
                    ? new Vector3(0.45f, 2.35f, 13.0f)
                    : new Vector3(1.65f, 2.15f, 11.4f);
                shaft.transform.rotation = Quaternion.Euler(18f, i == 0 ? -12f : 14f, i == 0 ? 18f : 12f);
                shaft.transform.localScale = i == 0 ? new Vector3(4.6f, 6.2f, 1f) : new Vector3(3.6f, 5.4f, 1f);
                shaft.GetComponent<Renderer>().sharedMaterial = godRayMat;
            }
        }

        // =========================================================================
        // 7. CINEMATIC LIGHTING, MYSTIC SKYBOX, EXPONENTIAL FOG & URP VOLUME
        // =========================================================================
        private static void SetupCinematicLightingAndVolume(Transform parent)
        {
            // Ambient lighting: deep moody midnight blue-slate so shadows stay rich, never flat grey
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.14f, 0.21f, 0.34f);
            RenderSettings.ambientEquatorColor = new Color(0.08f, 0.11f, 0.18f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.045f, 0.06f);
            RenderSettings.reflectionIntensity = 0.45f;

            // Mysterious romantic night fog creating rich layered depth between forest & mountain ridges
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.062f, 0.098f, 0.165f);
            RenderSettings.fogDensity = 0.0115f;

            // Night skybox with deep indigo zenith and misty teal-blue horizon
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>(MatOutDir + "/Mat_AlchemyMenu_NightSky.mat");
            if (skyMat == null)
            {
                var skyShader = Shader.Find("Skybox/Procedural");
                if (skyShader != null)
                {
                    skyMat = new Material(skyShader);
                    AssetDatabase.CreateAsset(skyMat, MatOutDir + "/Mat_AlchemyMenu_NightSky.mat");
                }
            }
            if (skyMat != null)
            {
                skyMat.SetFloat("_SunSize", 0.0f);
                skyMat.SetFloat("_AtmosphereThickness", 0.65f);
                skyMat.SetColor("_SkyTint", new Color(0.09f, 0.16f, 0.32f));
                skyMat.SetColor("_GroundColor", new Color(0.03f, 0.05f, 0.09f));
                skyMat.SetFloat("_Exposure", 0.72f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }

            // 1. Directional Moonlight pouring IN through the far breach toward the camera!
            var moonLightGo = new GameObject("Moonlight_Directional");
            moonLightGo.transform.SetParent(parent, false);
            moonLightGo.transform.rotation = Quaternion.Euler(21f, 194f, 0f);
            var moonDir = moonLightGo.AddComponent<Light>();
            moonDir.type = LightType.Directional;
            moonDir.color = new Color(0.56f, 0.74f, 1.0f);
            moonDir.intensity = 1.65f;
            moonDir.shadows = LightShadows.Soft;
            moonDir.shadowStrength = 0.78f;
            moonDir.shadowBias = 0.04f;
            moonDir.shadowNormalBias = 0.35f;
            moonLightGo.AddComponent<UniversalAdditionalLightData>();
            RenderSettings.sun = moonDir;

            // 2. Crisp Moonlight Rim Spot shining directly through the jagged blast breach onto rubble & CharacterStage_Spot!
            var breachSpotGo = new GameObject("BreachMoonlight_Spot");
            breachSpotGo.transform.SetParent(parent, false);
            breachSpotGo.transform.position = new Vector3(1.1f, 4.2f, 18.8f);
            breachSpotGo.transform.LookAt(new Vector3(1.15f, 0.8f, 6.2f));
            var breachSpot = breachSpotGo.AddComponent<Light>();
            breachSpot.type = LightType.Spot;
            breachSpot.color = new Color(0.58f, 0.78f, 1.0f);
            breachSpot.intensity = 45f;
            breachSpot.range = 24f;
            breachSpot.spotAngle = 64f;
            breachSpot.innerSpotAngle = 28f;
            breachSpot.shadows = LightShadows.None;
            breachSpotGo.AddComponent<UniversalAdditionalLightData>();

            // 3. Warm Flickering Candlelight over Foreground-Right Alchemist Workbench (creates iconic warm-vs-cold contrast!)
            AddFlickerPointLight(parent, "WarmLight_HeroWorkbench", new Vector3(3.15f, 2.05f, 6.15f),
                new Color(1.0f, 0.62f, 0.26f), intensity: 7.4f, range: 10.5f, shadows: true, flickerAmp: 0.45f, speed: 5.0f, phase: 0.2f);

            // 4. Subtle Emerald Arcane Potion Glow right over the hero flasks & retort
            AddFlickerPointLight(parent, "ArcaneGlow_Potions", new Vector3(3.45f, 1.42f, 6.25f),
                new Color(0.24f, 0.95f, 0.72f), intensity: 2.8f, range: 4.0f, shadows: false, flickerAmp: 0.25f, speed: 2.2f, phase: 1.7f);

            // 5. Warm Hanging Lantern Glow illuminating the Mid-Right apothecary shelves & spilling softly toward CharacterStage_Spot
            AddFlickerPointLight(parent, "WarmLight_MidRightLantern", new Vector3(2.45f, 3.35f, 8.85f),
                new Color(1.0f, 0.64f, 0.28f), intensity: 7.5f, range: 11.5f, shadows: false, flickerAmp: 0.35f, speed: 3.4f, phase: 2.4f);

            // 6. Soft Subdued Amber Accent on the Left Corridor (keeps left UI background atmospheric without blowing out text!)
            AddFlickerPointLight(parent, "SubduedLight_LeftCorridor", new Vector3(-2.65f, 3.25f, 7.6f),
                new Color(0.95f, 0.56f, 0.24f), intensity: 3.4f, range: 8.5f, shadows: false, flickerAmp: 0.22f, speed: 3.1f, phase: 4.1f);

            // 7. Gentle Key Fill ready for CharacterStage_Spot so future mage poses have crisp form without looking flat
            var stageFillGo = new GameObject("CharacterStage_SoftRimFill");
            stageFillGo.transform.SetParent(parent, false);
            stageFillGo.transform.position = new Vector3(0.45f, 2.55f, 3.35f);
            var stageFill = stageFillGo.AddComponent<Light>();
            stageFill.type = LightType.Point;
            stageFill.color = new Color(0.72f, 0.80f, 0.96f);
            stageFill.intensity = 2.1f;
            stageFill.range = 6.5f;
            stageFill.shadows = LightShadows.None;
            stageFillGo.AddComponent<UniversalAdditionalLightData>();

            // 8. Distant Moonlight Uplight on the Alpine Mountain Peaks so craggy silhouettes gleam romantically in the mist
            var mtnRimGo = new GameObject("MountainVista_MoonRim");
            mtnRimGo.transform.SetParent(parent, false);
            mtnRimGo.transform.position = new Vector3(18f, 34f, 92f);
            var mtnRim = mtnRimGo.AddComponent<Light>();
            mtnRim.type = LightType.Point;
            mtnRim.color = new Color(0.56f, 0.78f, 1.0f);
            mtnRim.intensity = 420f;
            mtnRim.range = 135f;
            mtnRim.shadows = LightShadows.None;
            mtnRimGo.AddComponent<UniversalAdditionalLightData>();

            // 9. Dedicated Cinematic URP Post-Processing Volume
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }
            profile.components.Clear();

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(0.24f);
            colorAdj.contrast.Override(16f);
            colorAdj.saturation.Override(-4f);
            colorAdj.colorFilter.Override(new Color(0.95f, 0.97f, 1.0f));

            var split = profile.Add<SplitToning>(true);
            split.shadows.Override(new Color(0.32f, 0.44f, 0.62f));
            split.highlights.Override(new Color(1.0f, 0.88f, 0.70f));
            split.balance.Override(-10f);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.92f);
            bloom.intensity.Override(0.62f);
            bloom.scatter.Override(0.72f);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.32f);
            vig.smoothness.Override(0.52f);
            vig.color.Override(new Color(0.02f, 0.03f, 0.06f));

            EditorUtility.SetDirty(profile);

            var volGo = new GameObject("AlchemyMenu_GlobalVolume");
            volGo.transform.SetParent(parent, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 50f;
            vol.sharedProfile = profile;
        }

        private static void AddFlickerPointLight(
            Transform parent, string name, Vector3 pos, Color col,
            float intensity, float range, bool shadows, float flickerAmp, float speed, float phase)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            if (shadows) l.shadowStrength = 0.65f;
            go.AddComponent<UniversalAdditionalLightData>();
            var flick = go.AddComponent<AlchemyMenuLightFlicker>();
            flick.Configure(l, intensity, flickerAmp, speed, phase);
        }

        // =========================================================================
        // 8. PROCEDURAL SUPPORT MATERIALS (MOUNTAIN, MOON, SCORCH, GOD-RAYS, WOOD)
        // =========================================================================
        private static Material CreateOrUpdateMountainMaterial()
        {
            string path = MatOutDir + "/Mat_AlchemyMenu_Mountain.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", new Color(0.14f, 0.19f, 0.28f, 1f));
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateMoonMaterial()
        {
            string path = MatOutDir + "/Mat_AlchemyMenu_Moon.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            // High HDR emissive unlit value cuts cleanly through distance fog and blooms into a romantic silver-blue moon!
            mat.shader = Shader.Find("Universal Render Pipeline/Unlit");
            mat.SetColor("_BaseColor", new Color(8.5f, 10.2f, 13.5f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateDarkWoodMaterial()
        {
            string path = MatOutDir + "/Mat_AlchemyMenu_DarkWood.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", new Color(0.14f, 0.10f, 0.075f, 1f));
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateScorchMaterial()
        {
            string texPath = MatOutDir + "/Tex_BlastScorch.png";
            var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            for (int y = 0; y < 256; y++)
            {
                for (int x = 0; x < 256; x++)
                {
                    float u = (x / 255f) * 2f - 1f;
                    float v = (y / 255f) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Atan2(v, u);
                    float rays = 0.85f + 0.15f * Mathf.Sin(ang * 7f) * Mathf.Cos(ang * 13f);
                    float a = Mathf.Clamp01(1f - r / rays);
                    a = a * a * 0.78f;
                    tex.SetPixel(x, y, new Color(0.03f, 0.025f, 0.025f, a));
                }
            }
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            string path = MatOutDir + "/Mat_BlastScorch.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", imported);
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateGodRayMaterial()
        {
            string texPath = MatOutDir + "/Tex_MoonlightShaft.png";
            var tex = new Texture2D(128, 256, TextureFormat.RGBA32, false);
            for (int y = 0; y < 256; y++)
            {
                float vf = y / 255f; // 0 = bottom, 1 = top
                float vertFade = Mathf.Sin(vf * Mathf.PI) * Mathf.Lerp(0.35f, 1.0f, vf);
                for (int x = 0; x < 128; x++)
                {
                    float uf = (x / 127f) * 2f - 1f;
                    float horizFade = Mathf.Clamp01(1f - Mathf.Abs(uf));
                    horizFade = horizFade * horizFade;
                    float streak = 0.78f + 0.22f * Mathf.Sin(uf * 9f);
                    float a = vertFade * horizFade * streak * 0.13f;
                    tex.SetPixel(x, y, new Color(0.62f, 0.80f, 1.0f, a));
                }
            }
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            string path = MatOutDir + "/Mat_MoonlightShaft.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", imported);
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_Cull", (int)CullMode.Off);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent + 10;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =========================================================================
        // 9. EXACT BOUNDS-GROUNDED PREFAB PLACEMENT HELPERS
        // =========================================================================
        private static GameObject InstantiateFbxPreservingImport(
            GameObject fbxPrefab, Transform parent, string name,
            Vector3 worldPos, Vector3 worldEuler, Vector3 worldScale, Material overrideMat = null)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.position = worldPos;
            holder.transform.rotation = Quaternion.Euler(worldEuler);
            holder.transform.localScale = worldScale;

            var child = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
            child.transform.SetParent(holder.transform, false);
            if (overrideMat != null)
            {
                foreach (var r in child.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterial = overrideMat;
                }
            }
            return holder;
        }

        private static GameObject LoadPrefab(string path)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static Vector3 MeasurePrefabSize(GameObject prefab, Vector3 fallback)
        {
            if (prefab == null) return fallback;
            var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            temp.transform.position = Vector3.zero;
            temp.transform.rotation = Quaternion.identity;
            temp.transform.localScale = Vector3.one;
            Bounds b = CalculateWorldBounds(temp, out bool hasBounds);
            Object.DestroyImmediate(temp);
            return hasBounds ? b.size : fallback;
        }

        private static GameObject PlaceGrounded(GameObject prefab, Transform parent, string name, Vector3 targetPos, float rotY, Vector3 scale)
        {
            if (prefab == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = targetPos;
            inst.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
            inst.transform.localScale = scale;
            Bounds b = CalculateWorldBounds(inst, out bool hasBounds);
            if (hasBounds)
            {
                float dy = targetPos.y - b.min.y;
                inst.transform.position += new Vector3(0f, dy, 0f);
            }
            return inst;
        }

        private static GameObject PlaceTopFlush(GameObject prefab, Transform parent, string name, Vector3 targetPos, float rotY, Vector3 scale)
        {
            if (prefab == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = targetPos;
            inst.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
            inst.transform.localScale = scale;
            Bounds b = CalculateWorldBounds(inst, out bool hasBounds);
            if (hasBounds)
            {
                float dy = targetPos.y - b.max.y;
                inst.transform.position += new Vector3(0f, dy, 0f);
            }
            return inst;
        }

        private static GameObject PlaceTilted(GameObject prefab, Transform parent, string name, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            if (prefab == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = pos;
            inst.transform.rotation = Quaternion.Euler(euler);
            inst.transform.localScale = scale;
            Bounds b = CalculateWorldBounds(inst, out bool hasBounds);
            if (hasBounds && b.min.y < 0.0f)
            {
                inst.transform.position += new Vector3(0f, -b.min.y, 0f);
            }
            return inst;
        }

        private static GameObject PlaceSimple(GameObject prefab, Transform parent, string name, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            if (prefab == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = pos;
            inst.transform.rotation = Quaternion.Euler(euler);
            inst.transform.localScale = scale;
            return inst;
        }

        private static float GetTopY(GameObject go, float fallback)
        {
            if (go == null) return fallback;
            Bounds b = CalculateWorldBounds(go, out bool hasBounds);
            return hasBounds ? b.max.y : fallback;
        }

        private static Bounds CalculateWorldBounds(GameObject go, out bool hasBounds)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            hasBounds = false;
            Bounds total = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rends)
            {
                if (r is ParticleSystemRenderer) continue;
                if (!hasBounds)
                {
                    total = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    total.Encapsulate(r.bounds);
                }
            }
            return total;
        }
    }
}
