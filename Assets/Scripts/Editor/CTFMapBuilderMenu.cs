using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using MageArena.Movement;
using MageArena.Multiplayer;
using MageArena.UI;
using MageArena.World;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Transforms and enriches the user-built Assets/Scenes/CTF.unity map:
    /// 1. Uniformly scales the entire playable map down by 4.5x (0.2222f) around (0,0,0), including TerrainData clone.
    /// 2. Converts the 4+4 marker cubes into Red/Blue MultiplayerSpawnPoints and the 2 spheres into Red/Blue FlagStands.
    /// 3. Fixes negative BoxCollider scales on invisible walls & adds smooth ramp colliders on Step_A stairs.
    /// 4. Adds realistic flame + ember ParticleSystems & warm flickering PointLights to every Torch_A/Torch_B.
    /// 5. Spawns 14 interactive Ravens (10 perched + 4 soaring) with clean URP setup.
    /// 6. Configures realistic misty highland fog (softly obscuring vision past ~half the map) + drifting mist + Volume.
    /// 7. Builds a lower Background Vista Terrain (~3x wider, ~2x longer) surrounded by huge alpine mountains,
    ///    dense mixed forest, and occasional distant medieval houses — strictly outside the playable field.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class CTFMapBuilderMenu
    {
        private const string ScenePath = "Assets/Scenes/CTF.unity";
        private const string ScaledTerrainDataPath = "Assets/Configs/CTF_ScaledTerrainData.asset";
        private const string BgTerrainDataPath = "Assets/Configs/CTF_BackgroundTerrainData.asset";
        private const string VolumeProfilePath = "Assets/Configs/CTF_VolumeProfile.asset";
        private const string TerrainLayerDir = "Assets/Configs/TerrainLayers";
        private const string MatDir = "Assets/Materials/CTF";

        private const string CastleDir = "Assets/Advance Studios/Medieval Castle/Prefabs";
        private const string NatureDir = "Assets/Idyllic Fantasy Nature/Prefabs";
        private const string CrowPrefabPath = "Assets/living birds/resources/lb_crowHQ.prefab";
        private const string RavenControllerPath = "Assets/Animations/RavenAnimator.controller";

        private const float ScaleFactor = 1f / 4.5f; // ~0.22222f (right in the middle of 4-5x!)

        private static Material _matAdditiveSoft;
        private static Material _matMistSoft;
        private static Material _matRedFlag;
        private static Material _matBlueFlag;
        private static Material _matStonePedestal;
        private static Material _matWoodPole;

        [MenuItem("MageArena/CTF/Build & Beautify CTF Map")]
        public static void BuildAndBeautifyCtf()
        {
            Directory.CreateDirectory("Assets/Configs");
            Directory.CreateDirectory(MatDir);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // Clean up any previous generated groups BEFORE looking up mainTerrain!
            DestroyIfExists("CTF_Spawns_And_Flags");
            DestroyIfExists("CTF_TorchFX");
            DestroyIfExists("CTF_MistFX");
            DestroyIfExists("CTF_GlobalVolume");
            DestroyIfExists("RavensFlock");
            DestroyIfExists("CTF_Background_Vista");

            var mainTerrainGo = GameObject.Find("Terrain");
            var mainTerrain = mainTerrainGo != null ? mainTerrainGo.GetComponent<Terrain>() : UnityEngine.Object.FindAnyObjectByType<Terrain>();
            if (mainTerrain == null || mainTerrain.terrainData == null)
            {
                Debug.LogError("[CTFBuilder] Main Terrain not found in CTF.unity!");
                return;
            }

            CreateMaterials();

            // 1. Scale entire existing playable map by 1/4.5 ONLY if still unscaled (Terrain length > 400m)
            bool needsScale = mainTerrain.terrainData.size.z > 400f;
            if (needsScale)
            {
                ScaleEntireExistingMap(scene, mainTerrain);
            }
            else
            {
                Debug.Log($"[CTFBuilder] Map already scaled (Terrain size={mainTerrain.terrainData.size}), skipping rescale.");
            }

            // 2. Fix negative BoxCollider scales on invisible walls & add smooth ramp colliders on Step_A
            FixInvisibleWallsAndStairs(scene);

            // 3. Convert 4+4 spawn marker cubes & 2 flag spheres into Red (+Z) and Blue (-Z) spawns & flag stands
            BuildSpawnsAndFlags(scene, mainTerrain);

            // 4. Add realistic fire + ember particles & warm flickering lights to every Torch_A / Torch_B
            BuildTorchFireEffects(scene);

            // 5. Add 14 interactive ravens (10 perched on towers/arches/walls + 4 soaring)
            BuildRavens(scene, mainTerrain);

            // 6. Configure realistic atmospheric mist/fog (obscures past ~half map) + drifting mist + Volume + Sun
            SetupAtmosphereAndMist(mainTerrain);

            // 7. Build lower Background Vista Layer (~3x wider, ~2x longer) with huge mountains, forest & houses
            BuildBackgroundVistaLayer(mainTerrain);

            // 8. Reset SceneView to Perspective (fixes accidental Iso zoom!)
            var sv = SceneView.lastActiveSceneView;
            if (sv != null)
            {
                sv.orthographic = false;
                sv.cameraSettings.fieldOfView = 60f;
                sv.LookAt(new Vector3(0f, 4f, 0f), Quaternion.Euler(30f, 35f, 0f), 65f);
                sv.Repaint();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[CTFBuilder] CTF map scaled (4.5x), enriched with spawns/flags/torches/ravens/mist & background mountains!");
        }

        [MenuItem("MageArena/CTF/Wire Playable Player & Build Settings")]
        public static void WirePlayerAndBuildSettings()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // Remove bare default Main Camera if not inside Player
            foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                if (cam.name == "Main Camera" && cam.transform.parent == null)
                {
                    UnityEngine.Object.DestroyImmediate(cam.gameObject);
                }
            }

            // Remove old Player / HUD / PauseMenu / MatchUI so re-running is idempotent
            DestroyIfExists("Player");
            DestroyIfExists("MovementHudCanvas");
            DestroyIfExists("MagicHudCanvas");
            DestroyIfExists("PauseMenu");
            DestroyIfExists("MultiplayerMatchUI");
            DestroyIfExists("ScarecrowDummy");

            // Find RedSpawn_1 or fallback position
            Vector3 spawnPos = new Vector3(-11f, 0.5f, 68f);
            Quaternion spawnRot = Quaternion.LookRotation(new Vector3(0f, 0f, -1f));
            var redSpawn = GameObject.Find("RedSpawn_1");
            if (redSpawn != null)
            {
                spawnPos = redSpawn.transform.position + Vector3.up * 0.15f;
                spawnRot = redSpawn.transform.rotation;
            }

            var player = new GameObject("Player");
            player.tag = "Player";
            player.layer = 2; // Ignore Raycast
            player.transform.position = spawnPos;
            player.transform.rotation = spawnRot;

            var cc = player.AddComponent<CharacterController>();
            cc.height = 2.0f;
            cc.center = new Vector3(0f, 1.0f, 0f);
            cc.radius = 0.4f;
            cc.stepOffset = 0.35f;

            var movement = player.AddComponent<MageMovementController>();
            player.AddComponent<SinglePlayerFallbackGuard>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(player.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.7f, 0f);
            camGo.transform.localRotation = Quaternion.identity;
            var camComp = camGo.AddComponent<Camera>();
            camComp.clearFlags = CameraClearFlags.Skybox;
            camComp.nearClipPlane = 0.1f;
            camComp.farClipPlane = 500f;
            camComp.fieldOfView = 68f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();

            var mso = new SerializedObject(movement);
            mso.FindProperty("cameraPivot").objectReferenceValue = camGo.transform;
            mso.FindProperty("playerCamera").objectReferenceValue = camComp;
            mso.FindProperty("obstacleMask").intValue = ~(1 << 2);
            mso.ApplyModifiedProperties();

            // Wire 3D Mage rig, Stage 1 HUD, Stage 2 Magic System & FPS Arms
            MageSetupMenu.SetupMage();
            Stage1SetupMenu.SetupHudAndWirePlayer();
            MagicSystemSetupMenu.SetupStage2();

            // Attach FPS Arms + ViewmodelCamera
            int vmLayer = LayerMask.NameToLayer("Viewmodel");
            if (vmLayer >= 0)
            {
                camComp.cullingMask &= ~(1 << vmLayer);
                var mainCamData = camComp.GetUniversalAdditionalCameraData();
                mainCamData.renderType = CameraRenderType.Base;
                mainCamData.renderPostProcessing = true;
                mainCamData.cameraStack.RemoveAll(c => c == null || c.name == "ViewmodelCamera");

                var vmCamGo = new GameObject("ViewmodelCamera");
                vmCamGo.transform.SetParent(camGo.transform, false);
                vmCamGo.transform.localPosition = Vector3.zero;
                vmCamGo.transform.localRotation = Quaternion.identity;
                var vmCam = vmCamGo.AddComponent<Camera>();
                vmCam.cullingMask = 1 << vmLayer;
                vmCam.fieldOfView = 58f;
                vmCam.nearClipPlane = 0.02f;
                vmCam.farClipPlane = 6f;
                vmCam.depth = camComp.depth + 1;
                var vmCamData = vmCam.GetUniversalAdditionalCameraData();
                vmCamData.renderType = CameraRenderType.Overlay;
                vmCamData.renderPostProcessing = true;
                mainCamData.cameraStack.Add(vmCam);

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MageFPSArms.prefab");
                if (prefab != null)
                {
                    var arms = (GameObject)PrefabUtility.InstantiatePrefab(prefab, camGo.transform);
                    arms.name = "MageFPSArms";
                    arms.transform.localPosition = new Vector3(0f, -0.315f, 0.035f);
                    arms.transform.localRotation = Quaternion.Euler(3.8f, 0f, 0f);
                    arms.transform.localScale = Vector3.one;
                    SetLayerRecursively(arms, vmLayer);

                    var ctrl = arms.AddComponent<Visuals.MageFPSArmsController>();
                    var so = new SerializedObject(ctrl);
                    so.FindProperty("movement").objectReferenceValue = movement;
                    so.FindProperty("spellCaster").objectReferenceValue = player.GetComponent<Magic.SpellCasterController>();
                    so.FindProperty("visualSync").objectReferenceValue = player.GetComponentInChildren<Visuals.MageVisualSync>(true);
                    so.FindProperty("viewmodelCamera").objectReferenceValue = vmCam;
                    so.ApplyModifiedProperties();
                }
            }

            // Pause Menu & Multiplayer Match UI
            var pauseGo = new GameObject("PauseMenu");
            pauseGo.AddComponent<PauseMenuController>();
            var matchUiGo = new GameObject("MultiplayerMatchUI");
            matchUiGo.AddComponent<MultiplayerMatchUI>();

            // Remove ScarecrowDummy if MagicSystemSetupMenu spawned it at (0,0,0) inside architecture
            DestroyIfExists("ScarecrowDummy");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            // Ensure CTF is in EditorBuildSettings
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Scenes/MainMenuScene.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/NordicFortressScene.unity", true),
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene("Assets/Scenes/NordicArenaScene.unity", true),
            };

            AssetDatabase.SaveAssets();
            Debug.Log("[CTFBuilder] Wired playable Player, HUD, PauseMenu, FPS Arms, and added CTF to Build Settings!");
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++) SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
        }

        [MenuItem("MageArena/CTF/Log CTF Symmetry & Collider Diagnostics")]
        public static void LogCtfRepairDiagnostics()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var mainTerrain = GameObject.Find("Terrain")?.GetComponent<Terrain>();
            if (mainTerrain == null) { Debug.LogError("[CTFRepairDiag] No Terrain!"); return; }

            Vector3 tPos = mainTerrain.transform.position;
            Vector3 tSize = mainTerrain.terrainData.size;
            Debug.Log($"[CTFRepairDiag] MainTerrain Z=[{tPos.z:F2}, {tPos.z + tSize.z:F2}], X=[{tPos.x:F2}, {tPos.x + tSize.x:F2}], size={tSize}");

            float castleMinZ = float.MaxValue, castleMaxZ = float.MinValue;
            int missingCol = 0, invWalls = 0, stepCount = 0, treeCount = 0;
            float treeAvgH = 0f;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "CTF_Background_Vista" || root.name == "Player" || root.name == "RavensFlock"
                    || root.name == "CTF_TorchFX" || root.name == "CTF_MistFX" || root.name == "CTF_Spawns_And_Flags"
                    || root.name == "CTF_GlobalVolume" || root.name == "Terrain" || root.name == "Directional Light"
                    || root.name.Contains("Canvas") || root.name == "PauseMenu" || root.name == "MultiplayerMatchUI")
                    continue;

                string n = root.name;
                if (n.StartsWith("Cube"))
                {
                    var mr = root.GetComponent<MeshRenderer>();
                    if (mr != null && !mr.enabled) { invWalls++; continue; }
                }

                Bounds b = ComputeBounds(root);
                bool isTree = n.Contains("Tree") || n.StartsWith("Fir_");
                bool isFoliage = n.StartsWith("Grass_") || n.StartsWith("Flower") || n.StartsWith("Bush_") || n.StartsWith("Plant") || n.StartsWith("Reeds") || n.StartsWith("Lily");
                bool isCastle = n.StartsWith("Wall") || n.StartsWith("Tower") || n.StartsWith("Bridge") || n.StartsWith("Arch_")
                    || n.StartsWith("Tile_") || n.StartsWith("Pillar_") || n.StartsWith("Handrail_") || n.StartsWith("Step_")
                    || n.StartsWith("Castle") || n.StartsWith("Column") || n.StartsWith("House") || n.StartsWith("Door");

                if (isCastle)
                {
                    castleMinZ = Mathf.Min(castleMinZ, b.min.z);
                    castleMaxZ = Mathf.Max(castleMaxZ, b.max.z);
                }

                if (isTree)
                {
                    treeCount++;
                    treeAvgH += b.size.y;
                }

                if (!isFoliage && !IsStairObject(n) && root.GetComponentInChildren<Collider>(true) == null)
                {
                    missingCol++;
                    if (missingCol <= 25)
                    {
                        var mfs = root.GetComponentsInChildren<MeshFilter>(true);
                        Debug.Log($"  [MissingCol #{missingCol}] '{n}' pos={root.transform.position} meshFilters={mfs.Length}");
                    }
                }

                if (n.StartsWith("Step_A"))
                {
                    stepCount++;
                    if (stepCount <= 4)
                    {
                        var mf = root.GetComponentInChildren<MeshFilter>();
                        var meshB = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds();
                        Debug.Log($"  STEP[{stepCount}] '{n}' pos={root.transform.position} rotY={root.transform.eulerAngles.y:F1} scale={root.transform.lossyScale} worldBoundsMin={b.min} worldBoundsMax={b.max} meshLocalBounds=({meshB.min}..{meshB.max})");
                    }
                }
            }

            if (treeCount > 0) treeAvgH /= treeCount;
            float blueStreet = castleMinZ - tPos.z;
            float redStreet = (tPos.z + tSize.z) - castleMaxZ;
            Debug.Log($"[CTFRepairDiag] CastleZ=[{castleMinZ:F2}, {castleMaxZ:F2}] (len={castleMaxZ - castleMinZ:F2}) | BlueStreet(-Z)={blueStreet:F2}m | RedStreet(+Z)={redStreet:F2}m | NeededBlueDelta={redStreet - blueStreet:F2}m | Ratio={redStreet / Mathf.Max(1f, blueStreet):F3}");
            Debug.Log($"[CTFRepairDiag] MissingColliders={missingCol}, InvisibleWalls={invWalls}, Steps={stepCount}, PlayableTrees={treeCount} (avgH={treeAvgH:F2}m)");

            var redFlag = GameObject.Find("FlagStand_Red");
            var blueFlag = GameObject.Find("FlagStand_Blue");
            var redSp = GameObject.Find("RedSpawn_1");
            var blueSp = GameObject.Find("BlueSpawn_1");
            Debug.Log($"[CTFRepairDiag] RedFlag={redFlag?.transform.position}, BlueFlag={blueFlag?.transform.position}, RedSp1={redSp?.transform.position}, BlueSp1={blueSp?.transform.position}");

            // Inspect Tower A and any castle prefabs for collider anomalies
            int loggedTowers = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name.StartsWith("Tower") || root.name.StartsWith("Castle") || root.name.StartsWith("Bridge") || root.name.StartsWith("Wall"))
                {
                    var cols = root.GetComponentsInChildren<Collider>(true);
                    var mfs = root.GetComponentsInChildren<MeshFilter>(true);
                    bool anyProblem = cols.Length == 0 || cols.Length < mfs.Length;
                    foreach (var c in cols)
                    {
                        if (!c.enabled || c.isTrigger || (c is MeshCollider mc && mc.sharedMesh == null)) anyProblem = true;
                        Vector3 ls = c.transform.lossyScale;
                        if (ls.x < 0 || ls.y < 0 || ls.z < 0) anyProblem = true;
                    }
                    if (root.name.StartsWith("Tower A") && loggedTowers < 4 || (anyProblem && loggedTowers < 12))
                    {
                        loggedTowers++;
                        string colInfo = "";
                        foreach (var c in cols)
                        {
                            string extra = c is MeshCollider mc ? $"mesh={(mc.sharedMesh != null ? mc.sharedMesh.name : "NULL")},convex={mc.convex}" : (c is BoxCollider bc ? $"size={bc.size}" : c.GetType().Name);
                            colInfo += $"[{c.gameObject.name}:{c.GetType().Name} en={c.enabled} trig={c.isTrigger} layer={c.gameObject.layer} scale={c.transform.lossyScale} {extra}] ";
                        }
                        Debug.Log($"  [ArchDiag] '{root.name}' layer={root.layer} scale={root.transform.lossyScale} mfs={mfs.Length} cols={cols.Length} -> {colInfo}");
                    }
                }
            }
        }

        // =========================================================================
        // 8. FULL CTF REPAIR PASS (BLUE SYMMETRY, TREES 2.6x, COLLIDERS, STAIR RAMPS, NO INV-WALLS)
        // =========================================================================
        [MenuItem("MageArena/CTF/Apply CTF Full Repair Pass")]
        public static void ApplyCtfFullRepairPass()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var mainTerrain = GameObject.Find("Terrain")?.GetComponent<Terrain>();
            if (mainTerrain == null || mainTerrain.terrainData == null)
            {
                Debug.LogError("[CTFRepair] Main Terrain not found!");
                return;
            }

            CreateMaterials();

            // -----------------------------------------------------------------
            // A. REMOVE ALL INVISIBLE WALLS (User will place new ones manually)
            // -----------------------------------------------------------------
            int removedInvWalls = 0;
            var toDestroy = new List<GameObject>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (IsSystemRoot(root)) continue;
                string n = root.name;
                if (n.StartsWith("Cube") || n.IndexOf("InvisibleWall", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var mr = root.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled)
                    {
                        toDestroy.Add(root);
                    }
                }
            }
            foreach (var go in toDestroy)
            {
                UnityEngine.Object.DestroyImmediate(go);
                removedInvWalls++;
            }

            // -----------------------------------------------------------------
            // B. PROPORTIONALLY EXTEND ONLY BLUE (-Z) STREET TO MATCH RED (+Z)
            //    Central Castle & Red (+Z) side remain 100% untouched!
            // -----------------------------------------------------------------
            float castleMinZ = float.MaxValue, castleMaxZ = float.MinValue;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (IsSystemRoot(root)) continue;
                if (IsCastlePiece(root.name))
                {
                    Bounds b = ComputeBounds(root);
                    castleMinZ = Mathf.Min(castleMinZ, b.min.z);
                    castleMaxZ = Mathf.Max(castleMaxZ, b.max.z);
                }
            }

            Vector3 oldTPos = mainTerrain.transform.position;
            Vector3 oldTSize = mainTerrain.terrainData.size;
            float blueStreet = castleMinZ - oldTPos.z;
            float redStreet = (oldTPos.z + oldTSize.z) - castleMaxZ;
            float deltaZ = redStreet - blueStreet;
            int shiftedBlueObjs = 0;
            bool stretchedBlue = false;

            if (castleMinZ < float.MaxValue && deltaZ > 0.5f && blueStreet > 1f)
            {
                float ratio = redStreet / blueStreet;
                stretchedBlue = true;

                // Record pre-stretch terrain Y for all Blue-side root objects (strictly outside castle)
                var blueShiftTargets = new List<(Transform tr, float oldZ, float oldTerrY)>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (IsSystemRoot(root)) continue;
                    if (IsCastlePiece(root.name)) continue;
                    if (root.transform.position.z < castleMinZ)
                    {
                        float oldTy = SampleTerrainY(mainTerrain, root.transform.position);
                        blueShiftTargets.Add((root.transform, root.transform.position.z, oldTy));
                    }
                }

                // Also collect Blue spawns & Blue flag inside CTF_Spawns_And_Flags
                var blueFlagOrSpawns = new List<(Transform tr, float oldZ, bool isFlag)>();
                var spawnsRoot = GameObject.Find("CTF_Spawns_And_Flags");
                if (spawnsRoot != null)
                {
                    for (int i = 0; i < spawnsRoot.transform.childCount; i++)
                    {
                        var child = spawnsRoot.transform.GetChild(i);
                        if (child.position.z < castleMinZ)
                        {
                            blueFlagOrSpawns.Add((child, child.position.z, child.name.Contains("Flag")));
                        }
                    }
                }

                // Piecewise-linear resample of mainTerrain heightmap & alphamap:
                // worldZ >= castleMinZ -> IDENTICAL (central castle + Red side untouched!)
                // worldZ <  castleMinZ -> smoothly stretched by ratio to match Red street length!
                var td = mainTerrain.terrainData;
                int hRes = td.heightmapResolution;
                int aRes = td.alphamapResolution;
                int aLayers = td.alphamapLayers;

                float[,] oldHeights = td.GetHeights(0, 0, hRes, hRes);
                float[,,] oldAlphas = aLayers > 0 ? td.GetAlphamaps(0, 0, aRes, aRes) : null;

                float newMinZ = oldTPos.z - deltaZ;
                float newSizeZ = oldTSize.z + deltaZ;

                float[,] newHeights = new float[hRes, hRes];
                for (int iz = 0; iz < hRes; iz++)
                {
                    float newWz = newMinZ + (iz / (float)(hRes - 1)) * newSizeZ;
                    float oldWz = newWz >= castleMinZ ? newWz : castleMinZ - (castleMinZ - newWz) / ratio;
                    float oldFz = Mathf.Clamp01((oldWz - oldTPos.z) / oldTSize.z) * (hRes - 1);
                    int z0 = Mathf.FloorToInt(oldFz);
                    int z1 = Mathf.Min(hRes - 1, z0 + 1);
                    float tz = oldFz - z0;
                    for (int ix = 0; ix < hRes; ix++)
                    {
                        newHeights[iz, ix] = Mathf.Lerp(oldHeights[z0, ix], oldHeights[z1, ix], tz);
                    }
                }

                float[,,] newAlphas = aLayers > 0 ? new float[aRes, aRes, aLayers] : null;
                if (aLayers > 0)
                {
                    for (int iz = 0; iz < aRes; iz++)
                    {
                        float newWz = newMinZ + (iz / (float)(aRes - 1)) * newSizeZ;
                        float oldWz = newWz >= castleMinZ ? newWz : castleMinZ - (castleMinZ - newWz) / ratio;
                        float oldFz = Mathf.Clamp01((oldWz - oldTPos.z) / oldTSize.z) * (aRes - 1);
                        int z0 = Mathf.FloorToInt(oldFz);
                        int z1 = Mathf.Min(aRes - 1, z0 + 1);
                        float tz = oldFz - z0;
                        for (int ix = 0; ix < aRes; ix++)
                        {
                            for (int l = 0; l < aLayers; l++)
                            {
                                newAlphas[iz, ix, l] = Mathf.Lerp(oldAlphas[z0, ix, l], oldAlphas[z1, ix, l], tz);
                            }
                        }
                    }
                }

                td.size = new Vector3(oldTSize.x, oldTSize.y, newSizeZ);
                mainTerrain.transform.position = new Vector3(oldTPos.x, oldTPos.y, newMinZ);
                td.SetHeights(0, 0, newHeights);
                if (aLayers > 0) td.SetAlphamaps(0, 0, newAlphas);
                EditorUtility.SetDirty(td);
                mainTerrain.Flush();

                var tc = mainTerrain.GetComponent<TerrainCollider>();
                if (tc != null) tc.terrainData = td;

                // Shift Blue-side root objects proportionally in Z & keep exact offset above new terrain
                foreach (var item in blueShiftTargets)
                {
                    Vector3 p = item.tr.position;
                    float newZ = castleMinZ - (castleMinZ - item.oldZ) * ratio;
                    p.z = newZ;
                    float newTy = SampleTerrainY(mainTerrain, p);
                    p.y += (newTy - item.oldTerrY);
                    item.tr.position = p;
                    shiftedBlueObjs++;
                }

                // Shift Blue spawns & Blue flag stand proportionally and ground cleanly
                foreach (var item in blueFlagOrSpawns)
                {
                    Vector3 p = item.tr.position;
                    p.z = castleMinZ - (castleMinZ - item.oldZ) * ratio;
                    float gy = SampleTerrainY(mainTerrain, p);
                    if (item.isFlag)
                    {
                        item.tr.position = new Vector3(p.x, gy, p.z);
                        Bounds fb = ComputeBounds(item.tr.gameObject);
                        item.tr.position += new Vector3(0f, (gy - 0.08f) - fb.min.y, 0f);
                    }
                    else
                    {
                        item.tr.position = new Vector3(p.x, gy + 0.05f, p.z);
                    }
                }

                Debug.Log($"[CTFRepair] Extended Blue street (-Z) by +{deltaZ:F2}m (ratio={ratio:F3}) to match Red street ({redStreet:F2}m). Shifted {shiftedBlueObjs} Blue-side objects & resampled terrain.");
            }
            else
            {
                Debug.Log($"[CTFRepair] Streets already symmetric (Blue={blueStreet:F2}m, Red={redStreet:F2}m), skipping stretch.");
            }

            // -----------------------------------------------------------------
            // C. SCALE ALL PLAYABLE TREES ON BOTH SIDES UP BY 2.6x + GROUND + TRUNK COLLIDER
            // -----------------------------------------------------------------
            var playableTrees = new List<GameObject>();
            float sumTreeH = 0f;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (IsSystemRoot(root)) continue;
                if (IsTree(root.name))
                {
                    playableTrees.Add(root);
                    sumTreeH += ComputeBounds(root).size.y;
                }
            }

            float avgTreeH = playableTrees.Count > 0 ? sumTreeH / playableTrees.Count : 0f;
            bool scaledTrees = false;
            const float TreeScaleMultiplier = 2.6f;
            if (playableTrees.Count > 0 && avgTreeH < 4.2f)
            {
                scaledTrees = true;
                foreach (var tree in playableTrees)
                {
                    tree.transform.localScale *= TreeScaleMultiplier;
                }
            }

            int treeCollidersAdded = 0;
            float newSumTreeH = 0f;
            foreach (var tree in playableTrees)
            {
                Bounds b = ComputeBounds(tree);
                float gy = SampleTerrainY(mainTerrain, tree.transform.position);
                tree.transform.position += new Vector3(0f, (gy - 0.25f) - b.min.y, 0f);
                b = ComputeBounds(tree);
                newSumTreeH += b.size.y;

                // Ensure every playable tree has a clean trunk CapsuleCollider (no oversized canopy MeshCollider)
                if (tree.GetComponentInChildren<Collider>(true) == null)
                {
                    var cap = tree.AddComponent<CapsuleCollider>();
                    Vector3 ls = tree.transform.lossyScale;
                    float sx = Mathf.Max(0.05f, Mathf.Abs(ls.x));
                    float sy = Mathf.Max(0.05f, Mathf.Abs(ls.y));
                    float sz = Mathf.Max(0.05f, Mathf.Abs(ls.z));
                    float avgXZ = (sx + sz) * 0.5f;

                    float worldRadius = Mathf.Clamp(b.size.y * 0.052f, 0.22f, 0.45f);
                    float worldHeight = Mathf.Max(2.2f, b.size.y * 0.65f);
                    Vector3 localBase = tree.transform.InverseTransformPoint(new Vector3(b.center.x, b.min.y, b.center.z));

                    cap.radius = worldRadius / avgXZ;
                    cap.height = worldHeight / sy;
                    cap.center = new Vector3(localBase.x, localBase.y + (worldHeight * 0.5f) / sy, localBase.z);
                    cap.direction = 1; // Y-axis
                    treeCollidersAdded++;
                }
            }
            float finalAvgTreeH = playableTrees.Count > 0 ? newSumTreeH / playableTrees.Count : 0f;

            // -----------------------------------------------------------------
            // D. REPLACE EVERY STAIRCASE COLLIDER WITH AN EXACT SMOOTH SLOPED BOX RAMP
            // -----------------------------------------------------------------
            DestroyIfExists("CTF_StairRamps");
            var rampsRoot = new GameObject("CTF_StairRamps");
            rampsRoot.transform.position = Vector3.zero;
            rampsRoot.transform.rotation = Quaternion.identity;
            rampsRoot.transform.localScale = Vector3.one;

            int stairRampsBuilt = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (IsSystemRoot(root)) continue;
                if (!IsStairObject(root.name)) continue;

                // Remove any legacy child SmoothStairRamp
                var oldRamp = root.transform.Find("SmoothStairRamp");
                if (oldRamp != null) UnityEngine.Object.DestroyImmediate(oldRamp.gameObject);

                // Disable/remove stepped colliders on the stair mesh itself so player never bounces on treads!
                foreach (var col in root.GetComponentsInChildren<Collider>(true))
                {
                    col.enabled = false;
                }

                var mf = root.GetComponentInChildren<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                if (BuildExactStairRamp(root.name, mf, rampsRoot.transform, stairRampsBuilt < 4))
                {
                    stairRampsBuilt++;
                }
            }

            // -----------------------------------------------------------------
            // E. ADD MESH COLLIDERS TO ALL SOLID PLAYABLE OBJECTS LACKING COLLIDERS
            // -----------------------------------------------------------------
            int addedMeshColliders = 0;
            int solidObjectsFixed = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (IsSystemRoot(root)) continue;
                if (IsNonSolidFoliage(root.name)) continue;
                if (IsTree(root.name)) continue;
                if (IsStairObject(root.name)) continue;

                int addedOnThisRoot = EnsureSolidCollidersOnHierarchy(root);
                if (addedOnThisRoot > 0)
                {
                    addedMeshColliders += addedOnThisRoot;
                    solidObjectsFixed++;
                }
            }

            // -----------------------------------------------------------------
            // F. REBUILD TORCH FX, MIST, RAVENS & BACKGROUND VISTA AROUND EXTENDED TERRAIN
            // -----------------------------------------------------------------
            if (stretchedBlue)
            {
                DestroyIfExists("CTF_TorchFX");
                DestroyIfExists("CTF_MistFX");
                DestroyIfExists("CTF_GlobalVolume");
                DestroyIfExists("RavensFlock");
                DestroyIfExists("CTF_Background_Vista");

                BuildTorchFireEffects(scene);
                BuildRavens(scene, mainTerrain);
                SetupAtmosphereAndMist(mainTerrain);
                BuildBackgroundVistaLayer(mainTerrain);
            }

            // Re-ground Player cleanly onto RedSpawn_1 if present
            var player = GameObject.Find("Player");
            var redSp1 = GameObject.Find("RedSpawn_1");
            if (player != null && redSp1 != null)
            {
                player.transform.position = redSp1.transform.position + Vector3.up * 0.15f;
                player.transform.rotation = redSp1.transform.rotation;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[CTFRepair] DONE! InvWallsRemoved={removedInvWalls} | BlueExtended={stretchedBlue} (+{Mathf.Max(0f, deltaZ):F2}m) | Trees={playableTrees.Count} (scaled={scaledTrees}, avgH={finalAvgTreeH:F2}m, trunkColsAdded={treeCollidersAdded}) | StairRamps={stairRampsBuilt} | SolidObjsFixed={solidObjectsFixed} (+{addedMeshColliders} MeshColliders)");
        }

        private static bool IsSystemRoot(GameObject root)
        {
            if (root == null) return true;
            string n = root.name;
            return n == "CTF_Background_Vista" || n == "Player" || n == "RavensFlock"
                || n == "CTF_TorchFX" || n == "CTF_MistFX" || n == "CTF_Spawns_And_Flags"
                || n == "CTF_GlobalVolume" || n == "Terrain" || n == "Directional Light"
                || n == "PauseMenu" || n == "MultiplayerMatchUI" || n == "CTF_StairRamps"
                || n.Contains("Canvas") || root.GetComponent<Canvas>() != null;
        }

        private static bool IsCastlePiece(string n)
        {
            return n.StartsWith("Wall") || n.StartsWith("Tower") || n.StartsWith("Bridge") || n.StartsWith("Arch_")
                || n.StartsWith("Tile_") || n.StartsWith("Pillar_") || n.StartsWith("Handrail_") || n.StartsWith("Step_")
                || n.StartsWith("Stair") || n.StartsWith("Castle") || n.StartsWith("Column") || n.StartsWith("House")
                || n.StartsWith("Door");
        }

        private static bool IsTree(string n)
        {
            return n.Contains("Tree") || n.StartsWith("Fir_");
        }

        private static bool IsStairObject(string n)
        {
            return n.StartsWith("Step_") || n.IndexOf("Stair", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsNonSolidFoliage(string n)
        {
            return n.StartsWith("Grass_") || n.StartsWith("Flower") || n.StartsWith("Bush_")
                || n.StartsWith("Plant") || n.StartsWith("Reeds") || n.StartsWith("Lily")
                || n.StartsWith("Fern") || n.StartsWith("Mushroom") || n.StartsWith("Butterfly");
        }

        private const string StairWedgeMeshPath = "Assets/Configs/CTF_StairWedge.asset";
        private const string DarkFantasyVolumePath = "Assets/Configs/DarkFantasy_VolumeProfile.asset";

        private static Mesh GetOrCreateUnitStairWedgeMesh()
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(StairWedgeMeshPath);
            if (mesh != null && mesh.vertexCount == 6 && mesh.triangles.Length == 24)
                return mesh;

            mesh = new Mesh { name = "CTF_UnitStairWedge" };
            // Unit solid triangular wedge:
            // X in [-0.5, +0.5] (width)
            // Y in [0, 1]       (height)
            // Z in [-0.5, +0.5] (-0.5 = bottom front nose at Y=0, +0.5 = top back edge at Y=1)
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), // 0: bot-front-left
                new Vector3( 0.5f, 0f, -0.5f), // 1: bot-front-right
                new Vector3(-0.5f, 0f,  0.5f), // 2: bot-back-left
                new Vector3( 0.5f, 0f,  0.5f), // 3: bot-back-right
                new Vector3(-0.5f, 1f,  0.5f), // 4: top-back-left
                new Vector3( 0.5f, 1f,  0.5f), // 5: top-back-right
            };
            mesh.triangles = new[]
            {
                // Top smooth slope (outward: +Y, -Z)
                0, 4, 5,  0, 5, 1,
                // Back solid vertical wall (+Z)
                2, 3, 5,  2, 5, 4,
                // Bottom solid flat face (-Y)
                0, 1, 3,  0, 3, 2,
                // Left solid triangular wall (-X)
                0, 2, 4,
                // Right solid triangular wall (+X)
                1, 5, 3
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            Directory.CreateDirectory("Assets/Configs");
            if (AssetDatabase.LoadAssetAtPath<Mesh>(StairWedgeMeshPath) != null)
                AssetDatabase.DeleteAsset(StairWedgeMeshPath);
            AssetDatabase.CreateAsset(mesh, StairWedgeMeshPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        private static bool BuildExactStairRamp(string stairName, MeshFilter mf, Transform rampsParent, bool logDetail)
        {
            var mesh = mf.sharedMesh;
            var verts = mesh.vertices;
            if (verts == null || verts.Length < 4) return false;

            Bounds mb = mesh.bounds;
            float bandX = Mathf.Max(0.05f, mb.size.x * 0.18f);
            float bandZ = Mathf.Max(0.05f, mb.size.z * 0.18f);

            float maxYNegZ = float.MinValue, maxYPosZ = float.MinValue;
            float maxYNegX = float.MinValue, maxYPosX = float.MinValue;

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = verts[i];
                if (v.z <= mb.min.z + bandZ && v.y > maxYNegZ) maxYNegZ = v.y;
                if (v.z >= mb.max.z - bandZ && v.y > maxYPosZ) maxYPosZ = v.y;
                if (v.x <= mb.min.x + bandX && v.y > maxYNegX) maxYNegX = v.y;
                if (v.x >= mb.max.x - bandX && v.y > maxYPosX) maxYPosX = v.y;
            }

            float diffZ = Mathf.Abs(maxYPosZ - maxYNegZ);
            float diffX = Mathf.Abs(maxYPosX - maxYNegX);

            Vector3 localBot, localTop, localLeft, localRight;
            string axisLabel;
            if (diffZ >= diffX)
            {
                if (maxYNegZ > maxYPosZ)
                {
                    localBot = new Vector3(mb.center.x, mb.min.y, mb.max.z);
                    localTop = new Vector3(mb.center.x, mb.max.y, mb.min.z);
                    axisLabel = "-Z";
                }
                else
                {
                    localBot = new Vector3(mb.center.x, mb.min.y, mb.min.z);
                    localTop = new Vector3(mb.center.x, mb.max.y, mb.max.z);
                    axisLabel = "+Z";
                }
                localLeft = new Vector3(mb.min.x, mb.center.y, mb.center.z);
                localRight = new Vector3(mb.max.x, mb.center.y, mb.center.z);
            }
            else
            {
                if (maxYNegX > maxYPosX)
                {
                    localBot = new Vector3(mb.max.x, mb.min.y, mb.center.z);
                    localTop = new Vector3(mb.min.x, mb.max.y, mb.center.z);
                    axisLabel = "-X";
                }
                else
                {
                    localBot = new Vector3(mb.min.x, mb.min.y, mb.center.z);
                    localTop = new Vector3(mb.max.x, mb.max.y, mb.center.z);
                    axisLabel = "+X";
                }
                localLeft = new Vector3(mb.center.x, mb.center.y, mb.min.z);
                localRight = new Vector3(mb.center.x, mb.center.y, mb.max.z);
            }

            Transform t = mf.transform;
            Vector3 wBot = t.TransformPoint(localBot);
            Vector3 wTop = t.TransformPoint(localTop);
            Vector3 wLeft = t.TransformPoint(localLeft);
            Vector3 wRight = t.TransformPoint(localRight);

            Vector3 horizVec = new Vector3(wTop.x - wBot.x, 0f, wTop.z - wBot.z);
            float depth = horizVec.magnitude;
            float height = Mathf.Abs(wTop.y - wBot.y);
            float width = (wRight - wLeft).magnitude;
            if (depth < 0.05f || height < 0.05f || width < 0.05f) return false;

            Vector3 horizFwd = horizVec / depth;
            float baseY = Mathf.Min(wBot.y, wTop.y);

            // Solid convex 6-vertex wedge MeshCollider:
            // - 100% smooth flat ramp from wBot to wTop (zero stair-step bouncing)
            // - 100% solid left/right triangular side walls & back wall (impossible to walk inside from the sides!)
            var wedgeMesh = GetOrCreateUnitStairWedgeMesh();
            var rampGo = new GameObject($"Ramp_{stairName}");
            rampGo.transform.SetParent(rampsParent, false);
            rampGo.transform.position = new Vector3((wBot.x + wTop.x) * 0.5f, baseY, (wBot.z + wTop.z) * 0.5f);
            rampGo.transform.rotation = Quaternion.LookRotation(horizFwd, Vector3.up);
            rampGo.transform.localScale = new Vector3(width, height, depth);

            var mc = rampGo.AddComponent<MeshCollider>();
            mc.sharedMesh = wedgeMesh;
            mc.convex = true;

            if (logDetail)
            {
                float angle = Mathf.Atan2(height, depth) * Mathf.Rad2Deg;
                Debug.Log($"[CTFRepair] SolidStairWedge '{stairName}' axis={axisLabel} slope={angle:F1}° bot={wBot} top={wTop} W={width:F2}m H={height:F2}m D={depth:F2}m");
            }
            return true;
        }

        private static int EnsureSolidCollidersOnHierarchy(GameObject root)
        {
            int fixedCount = 0;

            // 1. Repair ANY existing broken MeshCollider with sharedMesh == null (e.g. Advance Studios Tower A!)
            foreach (var existingMc in root.GetComponentsInChildren<MeshCollider>(true))
            {
                if (existingMc.sharedMesh == null)
                {
                    var mf = existingMc.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        existingMc.sharedMesh = mf.sharedMesh;
                        existingMc.enabled = true;
                        existingMc.isTrigger = false;
                        fixedCount++;
                    }
                    else
                    {
                        // MeshCollider on empty holder with no MeshFilter -> remove broken component
                        UnityEngine.Object.DestroyImmediate(existingMc);
                        fixedCount++;
                    }
                }
            }

            // 2. Ensure every active solid MeshFilter (respecting LOD0) has a valid enabled collider
            var lodGroup = root.GetComponentInChildren<LODGroup>(true);
            if (lodGroup != null)
            {
                var lods = lodGroup.GetLODs();
                if (lods.Length > 0 && lods[0].renderers != null)
                {
                    foreach (var r in lods[0].renderers)
                    {
                        if (r == null || !r.enabled) continue;
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        if (HasValidCollider(r.gameObject)) continue;
                        var mc = r.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        fixedCount++;
                    }
                    return fixedCount;
                }
            }

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                string childName = mf.gameObject.name;
                if (childName.Contains("LOD1") || childName.Contains("LOD2") || childName.Contains("LOD3") || childName.Contains("Shadow"))
                    continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                if (HasValidCollider(mf.gameObject)) continue;

                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                fixedCount++;
            }
            return fixedCount;
        }

        private static bool HasValidCollider(GameObject go)
        {
            var cols = go.GetComponents<Collider>();
            foreach (var c in cols)
            {
                if (!c.enabled || c.isTrigger) continue;
                if (c is MeshCollider mc && mc.sharedMesh == null) continue;
                return true;
            }
            return false;
        }

        [MenuItem("MageArena/CTF/Fix Colliders & Apply Dark Fantasy Style")]
        public static void FixCollidersAndApplyDarkFantasy()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var mainTerrain = GameObject.Find("Terrain")?.GetComponent<Terrain>();
            if (mainTerrain == null)
            {
                Debug.LogError("[CTFStyle] Main Terrain not found!");
                return;
            }

            // 1. Repair ALL broken null-mesh MeshColliders (Tower A, etc.) & missing child colliders
            int repairedObjects = 0;
            int repairedColliders = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (IsSystemRoot(root)) continue;
                if (IsNonSolidFoliage(root.name)) continue;
                if (IsTree(root.name)) continue;
                if (IsStairObject(root.name)) continue;

                int c = EnsureSolidCollidersOnHierarchy(root);
                if (c > 0)
                {
                    repairedObjects++;
                    repairedColliders += c;
                }
            }

            // 2. Rebuild ALL Step_A staircases with solid convex 6-vertex wedge MeshColliders (solid sides + back + smooth slope!)
            DestroyIfExists("CTF_StairRamps");
            var rampsRoot = new GameObject("CTF_StairRamps");
            rampsRoot.transform.position = Vector3.zero;
            rampsRoot.transform.rotation = Quaternion.identity;
            rampsRoot.transform.localScale = Vector3.one;

            int stairWedges = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (IsSystemRoot(root)) continue;
                if (!IsStairObject(root.name)) continue;

                foreach (var col in root.GetComponentsInChildren<Collider>(true))
                    col.enabled = false;

                var mf = root.GetComponentInChildren<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    if (BuildExactStairRamp(root.name, mf, rampsRoot.transform, stairWedges < 4))
                        stairWedges++;
                }
            }

            // 3. Upgrade URP SSAO on PC_Renderer.asset for rich old-school dark fantasy crevice shadows
            ConfigureDarkFantasySSAO();

            // 4. Create unified Dark Fantasy VolumeProfile (Skyrim/Dark Souls cold overcast Nordic filmic look)
            var darkProfile = BuildOrUpdateDarkFantasyVolumeProfile();

            // 5. Switch CTF lighting / time-of-day to gloomy overcast Nordic late afternoon + bind Dark Fantasy filter
            ApplyDarkFantasyAtmosphereToCtf(darkProfile);

            // 6. Verify physics raycasts against Tower A and Step_A side wall right now!
            Physics.SyncTransforms();
            VerifyTowerAndStairPhysics();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            // 7. Also apply the unified Dark Fantasy VolumeProfile to NordicFortressScene so the whole game shares one style
            const string fortressPath = "Assets/Scenes/NordicFortressScene.unity";
            if (File.Exists(fortressPath))
            {
                var fortScene = EditorSceneManager.OpenScene(fortressPath, OpenSceneMode.Single);
                bool updatedVol = false;
                foreach (var vol in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Include))
                {
                    if (vol.isGlobal)
                    {
                        vol.sharedProfile = darkProfile;
                        updatedVol = true;
                    }
                }
                if (!updatedVol)
                {
                    var vg = new GameObject("DarkFantasy_GlobalVolume");
                    var v = vg.AddComponent<Volume>();
                    v.isGlobal = true;
                    v.priority = 10f;
                    v.sharedProfile = darkProfile;
                }
                EditorSceneManager.MarkSceneDirty(fortScene);
                EditorSceneManager.SaveScene(fortScene, fortressPath);
                // Re-open CTF.unity as active scene
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[CTFStyle] COMPLETE! RepairedObjects={repairedObjects} (+{repairedColliders} fixed/added colliders, incl. all Tower A), SolidStairWedges={stairWedges}, DarkFantasy Volume + Overcast Nordic lighting + SSAO applied to CTF & NordicFortress!");
        }

        private static void ConfigureDarkFantasySSAO()
        {
            const string rendererPath = "Assets/Settings/PC_Renderer.asset";
            var assets = AssetDatabase.LoadAllAssetsAtPath(rendererPath);
            foreach (var obj in assets)
            {
                if (obj == null) continue;
                if (obj.GetType().Name.Contains("ScreenSpaceAmbientOcclusion"))
                {
                    var so = new SerializedObject(obj);
                    var activeProp = so.FindProperty("m_Active");
                    if (activeProp != null) activeProp.boolValue = true;
                    var settings = so.FindProperty("m_Settings");
                    if (settings != null)
                    {
                        var intensity = settings.FindPropertyRelative("Intensity");
                        var direct = settings.FindPropertyRelative("DirectLightingStrength");
                        var radius = settings.FindPropertyRelative("Radius");
                        if (intensity != null) intensity.floatValue = 0.58f;
                        if (direct != null) direct.floatValue = 0.30f;
                        if (radius != null) radius.floatValue = 0.48f;
                    }
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(obj);
                    Debug.Log("[CTFStyle] Tuned PC_Renderer SSAO (Intensity=0.58, Direct=0.30, Radius=0.48) for crisp crevices without crushing interiors.");
                }
            }
        }

        private static T AddPersistentVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var comp = profile.Add<T>(true);
            comp.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(comp, profile);
            EditorUtility.SetDirty(comp);
            return comp;
        }

        private static VolumeProfile BuildOrUpdateDarkFantasyVolumeProfile()
        {
            Directory.CreateDirectory("Assets/Configs");
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(DarkFantasyVolumePath) != null)
            {
                AssetDatabase.DeleteAsset(DarkFantasyVolumePath);
            }

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, DarkFantasyVolumePath);

            // 1. Filmic ACES tonemapping (kills modern plastic highlights, adds gritty weight)
            var tone = AddPersistentVolumeComponent<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.ACES);

            // 2. Balanced Dark Fantasy color grading: richer & brighter than black-and-white,
            //    yet noticeably darker, moodier & more cohesive than the original bright cartoon look!
            var ca = AddPersistentVolumeComponent<ColorAdjustments>(profile);
            ca.postExposure.Override(0.22f);
            ca.contrast.Override(13f);
            ca.saturation.Override(-24f);
            ca.colorFilter.Override(new Color(0.95f, 0.98f, 0.96f));

            // 3. Gentle ChannelMixer to keep lush moss-emerald foliage without neon lime pop
            var cm = AddPersistentVolumeComponent<ChannelMixer>(profile);
            cm.greenOutRedIn.Override(5f);
            cm.greenOutGreenIn.Override(94f);
            cm.greenOutBlueIn.Override(2f);

            // 4. Cool overcast slate shadows & misty pale-warm highlights
            var st = AddPersistentVolumeComponent<SplitToning>(profile);
            st.shadows.Override(new Color(0.42f, 0.48f, 0.54f));
            st.highlights.Override(new Color(0.90f, 0.91f, 0.86f));
            st.balance.Override(-6f);

            // 5. Lift crushed shadows so castle interiors stay comfortably readable in PvP!
            var smh = AddPersistentVolumeComponent<ShadowsMidtonesHighlights>(profile);
            smh.shadows.Override(new Vector4(0.96f, 0.98f, 1.00f, 0.08f));
            smh.midtones.Override(new Vector4(0.97f, 0.98f, 0.97f, 0.02f));
            smh.highlights.Override(new Vector4(1.00f, 1.00f, 0.98f, 0.0f));

            // 6. Subtle cool overcast temperature shift
            var wb = AddPersistentVolumeComponent<WhiteBalance>(profile);
            wb.temperature.Override(-6f);
            wb.tint.Override(2f);

            // 7. Subtle dark fantasy film grain (unifies assets cleanly without muddying details)
            var grain = AddPersistentVolumeComponent<FilmGrain>(profile);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.14f);
            grain.response.Override(0.75f);

            // 8. Soft atmospheric vignette
            var vig = AddPersistentVolumeComponent<Vignette>(profile);
            vig.color.Override(new Color(0.05f, 0.06f, 0.08f));
            vig.intensity.Override(0.20f);
            vig.smoothness.Override(0.50f);

            // 9. Atmospheric bloom for torches & elemental spells
            var bloom = AddPersistentVolumeComponent<Bloom>(profile);
            bloom.threshold.Override(0.92f);
            bloom.intensity.Override(0.45f);
            bloom.scatter.Override(0.66f);
            bloom.tint.Override(new Color(0.95f, 0.97f, 1.0f));

            // 10. Very subtle edge chromatic aberration
            var chrom = AddPersistentVolumeComponent<ChromaticAberration>(profile);
            chrom.intensity.Override(0.04f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(DarkFantasyVolumePath);
            return AssetDatabase.LoadAssetAtPath<VolumeProfile>(DarkFantasyVolumePath);
        }

        private static void ApplyDarkFantasyAtmosphereToCtf(VolumeProfile darkProfile)
        {
            // Moody overcast Nordic daylight (darker than original, clear readable shadows indoors!)
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l.type == LightType.Directional)
                {
                    l.color = new Color(0.88f, 0.92f, 0.93f);
                    l.intensity = 1.30f;
                    l.shadows = LightShadows.Soft;
                    l.shadowStrength = 0.48f;
                    l.transform.rotation = Quaternion.Euler(34f, -42f, 0f);
                }
            }

            // Generous overcast bounce ambient so castle rooms & shaded arches are clearly visible!
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.64f, 0.70f, 0.71f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.67f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.39f, 0.38f);

            // Misty overcast mountain fog
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.62f, 0.68f, 0.68f);
            RenderSettings.fogDensity = 0.011f;

            // Pale overcast cloudy skybox
            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                var skyMat = CreateOrLoadMat(MatDir + "/Mat_CTF_MistySky.mat", skyShader);
                skyMat.SetFloat("_SunSize", 0.018f);
                skyMat.SetFloat("_AtmosphereThickness", 0.58f);
                skyMat.SetColor("_SkyTint", new Color(0.68f, 0.75f, 0.76f));
                skyMat.SetColor("_GroundColor", new Color(0.40f, 0.44f, 0.43f));
                skyMat.SetFloat("_Exposure", 1.48f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }

            // Bind DarkFantasy_VolumeProfile to CTF_GlobalVolume
            var volGo = GameObject.Find("CTF_GlobalVolume");
            if (volGo == null)
            {
                volGo = new GameObject("CTF_GlobalVolume");
                var v = volGo.AddComponent<Volume>();
                v.isGlobal = true;
                v.priority = 10f;
            }
            var vol = volGo.GetComponent<Volume>();
            vol.sharedProfile = darkProfile;
            vol.priority = 10f;

            // Ensure Main Camera (and any scene cameras) have Post-Processing enabled!
            foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                var uacd = cam.GetUniversalAdditionalCameraData();
                if (uacd != null) uacd.renderPostProcessing = true;
            }

            // Warm torches with generous reach (18m) so castle corridors & rooms feel atmospheric AND readable!
            var torchFx = GameObject.Find("CTF_TorchFX");
            if (torchFx != null)
            {
                foreach (var flick in torchFx.GetComponentsInChildren<TorchFlameFlicker>(true))
                {
                    var tl = flick.GetComponent<Light>();
                    if (tl != null)
                    {
                        tl.color = new Color(1.0f, 0.58f, 0.22f);
                        tl.intensity = 6.2f;
                        tl.range = 18f;
                    }
                    var so = new SerializedObject(flick);
                    so.FindProperty("baseIntensity").floatValue = 6.2f;
                    so.FindProperty("intensityVariance").floatValue = 0.85f;
                    so.ApplyModifiedProperties();
                }
            }
        }

        private static void VerifyTowerAndStairPhysics()
        {
            // 1. Verify Tower A (1) blocks horizontal raycast at player chest height
            var tower = GameObject.Find("Tower A (1)");
            if (tower != null)
            {
                Bounds tb = ComputeBounds(tower);
                Vector3 origin = new Vector3(tb.center.x, tb.min.y + 1.2f, tb.min.z - 6f);
                bool hit = Physics.Raycast(origin, Vector3.forward, out var hitInfo, 12f);
                Debug.Log($"[CTFPhysicsVerify] Tower A (1) chest-height raycast hit={hit} obj='{(hit ? hitInfo.collider.name : "NONE")}' dist={(hit ? hitInfo.distance : -1f):F2}m");
            }

            // 2. Verify Step_A blocks BOTH a top-down raycast on the slope AND a sideways raycast into its triangular side!
            var step = GameObject.Find("Step_A");
            if (step != null)
            {
                Bounds sb = ComputeBounds(step);
                Vector3 sideOrigin = new Vector3(sb.min.x - 3f, sb.min.y + 0.55f, sb.center.z + 0.4f);
                bool sideHit = Physics.Raycast(sideOrigin, Vector3.right, out var sideInfo, 6f);
                Vector3 topOrigin = new Vector3(sb.center.x, sb.max.y + 2f, sb.center.z);
                bool topHit = Physics.Raycast(topOrigin, Vector3.down, out var topInfo, 5f);
                Debug.Log($"[CTFPhysicsVerify] Step_A side-wall raycast hit={sideHit} obj='{(sideHit ? sideInfo.collider.name : "NONE")}' | top-slope raycast hit={topHit} obj='{(topHit ? topInfo.collider.name : "NONE")}'");
            }
        }

        [MenuItem("MageArena/CTF/Capture CTF Repair Verification Shots")]
        public static void CaptureRepairVerificationShots()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var mainTerrain = GameObject.Find("Terrain")?.GetComponent<Terrain>();
            if (mainTerrain == null) return;

            Directory.CreateDirectory("Assets/Screenshots");
            Vector3 tPos = mainTerrain.transform.position;
            Vector3 tSize = mainTerrain.terrainData.size;

            // 1. Blue side ground-level view looking toward castle & mountains
            var blueFlag = GameObject.Find("FlagStand_Blue");
            Vector3 bfPos = blueFlag != null ? blueFlag.transform.position : new Vector3(0f, 1f, tPos.z + 25f);
            CaptureShot("Assets/Screenshots/ctf_darkfantasy_blue.png",
                bfPos + new Vector3(-6f, 2.3f, -10f),
                new Vector3(0f, 3.8f, -45f), 62f);

            // 2. Red side ground-level view looking toward castle & mountains
            var redFlag = GameObject.Find("FlagStand_Red");
            Vector3 rfPos = redFlag != null ? redFlag.transform.position : new Vector3(0f, 1f, tPos.z + tSize.z - 25f);
            CaptureShot("Assets/Screenshots/ctf_darkfantasy_red.png",
                rfPos + new Vector3(4f, 2.3f, 10f),
                new Vector3(0f, 3.8f, 22f), 62f);

            // 3. Close-up on Blue entrance staircase (Step_A) & glowing torches
            var step = GameObject.Find("Step_A");
            if (step != null)
            {
                Bounds sb = ComputeBounds(step);
                CaptureShot("Assets/Screenshots/ctf_darkfantasy_stairs.png",
                    sb.center + new Vector3(5.5f, 2.4f, -6.5f),
                    sb.center + new Vector3(0f, 1.0f, 1f), 58f);

                // 4. Inside the castle hall right past Step_A to verify indoor visibility!
                CaptureShot("Assets/Screenshots/ctf_darkfantasy_interior.png",
                    sb.center + new Vector3(0f, 2.2f, 4.5f),
                    sb.center + new Vector3(0f, 2.0f, 18f), 64f);
            }

            Debug.Log("[CTFRepair] Saved 4 Dark Fantasy verification screenshots to Assets/Screenshots/.");
        }

        private static void CaptureShot(string outPath, Vector3 camPos, Vector3 lookAt, float fov)
        {
            var camGo = new GameObject("TempVerifyCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 700f;
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask = ~0;
            camGo.transform.position = camPos;
            camGo.transform.LookAt(lookAt);
            VolumeManager.instance.Update(camGo.transform, ~0);

            int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();

            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        private static void DestroyIfExists(string name)
        {
            var go = GameObject.Find(name);
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }

        private static void CreateMaterials()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var partUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var softTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/VFX/SoftParticle.png");

            _matAdditiveSoft = CreateOrLoadMat(MatDir + "/Mat_CTF_FlameParticle.mat", partUnlit);
            _matAdditiveSoft.SetFloat("_Surface", 1f);
            _matAdditiveSoft.SetFloat("_Blend", 1f); // Additive
            _matAdditiveSoft.SetColor("_BaseColor", Color.white);
            if (softTex != null) _matAdditiveSoft.SetTexture("_BaseMap", softTex);
            EditorUtility.SetDirty(_matAdditiveSoft);

            _matMistSoft = CreateOrLoadMat(MatDir + "/Mat_CTF_MistParticle.mat", partUnlit);
            _matMistSoft.SetFloat("_Surface", 1f);
            _matMistSoft.SetFloat("_Blend", 0f); // Alpha blend for realistic soft mist
            _matMistSoft.SetColor("_BaseColor", new Color(0.78f, 0.84f, 0.90f, 0.14f));
            if (softTex != null) _matMistSoft.SetTexture("_BaseMap", softTex);
            EditorUtility.SetDirty(_matMistSoft);

            _matRedFlag = CreateOrLoadMat(MatDir + "/Mat_CTF_RedFlag.mat", lit);
            _matRedFlag.SetColor("_BaseColor", new Color(0.86f, 0.14f, 0.16f));
            _matRedFlag.EnableKeyword("_EMISSION");
            _matRedFlag.SetColor("_EmissionColor", new Color(0.95f, 0.18f, 0.14f) * 1.4f);
            _matRedFlag.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(_matRedFlag);

            _matBlueFlag = CreateOrLoadMat(MatDir + "/Mat_CTF_BlueFlag.mat", lit);
            _matBlueFlag.SetColor("_BaseColor", new Color(0.16f, 0.44f, 0.94f));
            _matBlueFlag.EnableKeyword("_EMISSION");
            _matBlueFlag.SetColor("_EmissionColor", new Color(0.20f, 0.52f, 1.0f) * 1.4f);
            _matBlueFlag.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(_matBlueFlag);

            _matStonePedestal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Fortress/Mat_Fortress_TrimDark.mat");
            if (_matStonePedestal == null)
            {
                _matStonePedestal = CreateOrLoadMat(MatDir + "/Mat_CTF_Pedestal.mat", lit);
                _matStonePedestal.SetColor("_BaseColor", new Color(0.32f, 0.35f, 0.40f));
                _matStonePedestal.SetFloat("_Smoothness", 0.2f);
                EditorUtility.SetDirty(_matStonePedestal);
            }

            _matWoodPole = CreateOrLoadMat(MatDir + "/Mat_CTF_WoodPole.mat", lit);
            _matWoodPole.SetColor("_BaseColor", new Color(0.28f, 0.20f, 0.14f));
            _matWoodPole.SetFloat("_Smoothness", 0.18f);
            EditorUtility.SetDirty(_matWoodPole);
        }

        private static Material CreateOrLoadMat(string path, Shader shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (shader != null)
            {
                m.shader = shader;
            }
            return m;
        }

        // =========================================================================
        // 1. UNIFORM 4.5x MAP SCALE (TERRAIN + ALL SCENE OBJECTS)
        // =========================================================================
        private static void ScaleEntireExistingMap(Scene scene, Terrain mainTerrain)
        {
            // Copy TerrainData asset on disk so 100% of painted splatmap alpha textures are preserved!
            var srcTd = mainTerrain.terrainData;
            string srcPath = AssetDatabase.GetAssetPath(srcTd);
            if (AssetDatabase.LoadAssetAtPath<TerrainData>(ScaledTerrainDataPath) != null)
            {
                AssetDatabase.DeleteAsset(ScaledTerrainDataPath);
            }
            TerrainData clonedTd;
            if (!string.IsNullOrEmpty(srcPath) && AssetDatabase.CopyAsset(srcPath, ScaledTerrainDataPath))
            {
                AssetDatabase.Refresh();
                clonedTd = AssetDatabase.LoadAssetAtPath<TerrainData>(ScaledTerrainDataPath);
                clonedTd.size = srcTd.size * ScaleFactor;
                EditorUtility.SetDirty(clonedTd);
            }
            else
            {
                clonedTd = UnityEngine.Object.Instantiate(srcTd);
                clonedTd.size = srcTd.size * ScaleFactor;
                AssetDatabase.CreateAsset(clonedTd, ScaledTerrainDataPath);
            }

            mainTerrain.terrainData = clonedTd;
            var tc = mainTerrain.GetComponent<TerrainCollider>();
            if (tc != null) tc.terrainData = clonedTd;

            mainTerrain.transform.position = mainTerrain.transform.position * ScaleFactor;
            mainTerrain.transform.localScale = Vector3.one;

            // Uniformly scale every root object's position & scale around world (0,0,0)
            var roots = scene.GetRootGameObjects();
            foreach (var root in roots)
            {
                if (root == mainTerrain.gameObject) continue;
                if (root.GetComponent<Light>() != null && root.GetComponent<Light>().type == LightType.Directional) continue;

                root.transform.position *= ScaleFactor;
                if (root.GetComponent<Camera>() == null)
                {
                    root.transform.localScale *= ScaleFactor;
                }
            }

            Debug.Log($"[CTFBuilder] Scaled Terrain to size={clonedTd.size}, pos={mainTerrain.transform.position} and {roots.Length} root objects by {ScaleFactor:F4}.");
        }

        // =========================================================================
        // 2. FIX NEGATIVE COLLIDER SCALES & ADD SMOOTH STAIR RAMPS
        // =========================================================================
        private static void FixInvisibleWallsAndStairs(Scene scene)
        {
            int fixedWalls = 0;
            int smoothStairs = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                // Normalize negative scales on invisible wall Cubes (mrEnabled == false)
                if (root.name.StartsWith("Cube"))
                {
                    var mr = root.GetComponent<MeshRenderer>();
                    if (mr != null && !mr.enabled)
                    {
                        Vector3 s = root.transform.localScale;
                        if (s.x < 0f || s.y < 0f || s.z < 0f)
                        {
                            root.transform.localScale = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                            fixedWalls++;
                        }
                    }
                }

                // Add smooth invisible ramp collider over Step_A staircases so CharacterController glides smoothly
                if (root.name.StartsWith("Step_A"))
                {
                    var existing = root.transform.Find("SmoothStairRamp");
                    if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

                    var mr = root.GetComponentInChildren<MeshRenderer>();
                    if (mr != null)
                    {
                        Bounds b = mr.bounds;
                        // Ensure step has a collider or add clean ramp matching its slope
                        var ramp = new GameObject("SmoothStairRamp");
                        ramp.transform.SetParent(root.transform, true);
                        ramp.transform.position = new Vector3(b.center.x, b.center.y - 0.06f, b.center.z);
                        // Step_A local bounds: 4 wide, 2 high, 4 deep -> slope = atan2(height, depth)
                        float horiz = Mathf.Max(0.2f, b.size.z);
                        float slopeDeg = Mathf.Atan2(b.size.y, horiz) * Mathf.Rad2Deg;
                        ramp.transform.rotation = root.transform.rotation * Quaternion.Euler(slopeDeg, 0f, 0f);
                        var bc = ramp.AddComponent<BoxCollider>();
                        float diag = Mathf.Sqrt(horiz * horiz + b.size.y * b.size.y);
                        // Convert world box into local scale cleanly
                        ramp.transform.localScale = Vector3.one;
                        Vector3 ls = root.transform.lossyScale;
                        bc.size = new Vector3(
                            b.size.x / Mathf.Max(0.01f, Mathf.Abs(ls.x)),
                            0.18f / Mathf.Max(0.01f, Mathf.Abs(ls.y)),
                            diag / Mathf.Max(0.01f, Mathf.Abs(ls.z)));
                        smoothStairs++;
                    }
                }
            }

            Debug.Log($"[CTFBuilder] Fixed {fixedWalls} negative-scale invisible walls, added {smoothStairs} smooth stair ramps.");
        }

        // =========================================================================
        // 3. SPAWN POINTS (4 RED + 4 BLUE) & FLAG STANDS (RED +Z, BLUE -Z)
        // =========================================================================
        private static void BuildSpawnsAndFlags(Scene scene, Terrain mainTerrain)
        {
            var container = new GameObject("CTF_Spawns_And_Flags");
            var redSpawns = new List<GameObject>();
            var blueSpawns = new List<GameObject>();
            GameObject redSphere = null;
            GameObject blueSphere = null;

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith("Cube"))
                    {
                        var mr = t.GetComponent<MeshRenderer>();
                        // User's 4+4 spawn marker cubes have MeshRenderer enabled!
                        if (mr != null && mr.enabled)
                        {
                            if (t.position.z >= 0f) redSpawns.Add(t.gameObject);
                            else blueSpawns.Add(t.gameObject);
                        }
                    }
                    else if (t.name.StartsWith("Sphere"))
                    {
                        if (t.position.z >= 0f) redSphere = t.gameObject;
                        else blueSphere = t.gameObject;
                    }
                }
            }

            if (redSpawns.Count > 0 || blueSpawns.Count > 0)
            {
                int idx = 1;
                foreach (var c in redSpawns)
                {
                    CreateSpawnAt(c.transform.position, container.transform, $"RedSpawn_{idx}", idx, "Red Team", mainTerrain, _matRedFlag);
                    UnityEngine.Object.DestroyImmediate(c);
                    idx++;
                }
                int bIdx = 1;
                foreach (var c in blueSpawns)
                {
                    CreateSpawnAt(c.transform.position, container.transform, $"BlueSpawn_{bIdx}", idx, "Blue Team", mainTerrain, _matBlueFlag);
                    UnityEngine.Object.DestroyImmediate(c);
                    idx++;
                    bIdx++;
                }
            }
            else
            {
                // Exact user-placed cube coordinates scaled by 1/4.5
                Vector3[] redPts =
                {
                    new Vector3(-64.15f, 0f, 306.94f) * ScaleFactor,
                    new Vector3(-55.40f, 0f, 315.30f) * ScaleFactor,
                    new Vector3(-42.59f, 0f, 304.80f) * ScaleFactor,
                    new Vector3(-42.80f, 0f, 325.50f) * ScaleFactor
                };
                Vector3[] bluePts =
                {
                    new Vector3(68.62f, 0f, -320.57f) * ScaleFactor,
                    new Vector3(53.99f, 0f, -331.98f) * ScaleFactor,
                    new Vector3(43.39f, 0f, -320.89f) * ScaleFactor,
                    new Vector3(42.68f, 0f, -341.21f) * ScaleFactor
                };
                for (int i = 0; i < redPts.Length; i++)
                {
                    CreateSpawnAt(redPts[i], container.transform, $"RedSpawn_{i + 1}", i + 1, "Red Team", mainTerrain, _matRedFlag);
                }
                for (int i = 0; i < bluePts.Length; i++)
                {
                    CreateSpawnAt(bluePts[i], container.transform, $"BlueSpawn_{i + 1}", i + 1, "Blue Team", mainTerrain, _matBlueFlag);
                }
            }

            Vector3 redFlagPos = redSphere != null ? redSphere.transform.position : new Vector3(39.78f, 0f, 309.90f) * ScaleFactor;
            Vector3 blueFlagPos = blueSphere != null ? blueSphere.transform.position : new Vector3(0.90f, 0f, -322.80f) * ScaleFactor;
            CreateFlagStandAt(redFlagPos, container.transform, "FlagStand_Red", mainTerrain, _matRedFlag, new Color(1f, 0.25f, 0.20f));
            CreateFlagStandAt(blueFlagPos, container.transform, "FlagStand_Blue", mainTerrain, _matBlueFlag, new Color(0.24f, 0.56f, 1f));
            if (redSphere != null) UnityEngine.Object.DestroyImmediate(redSphere);
            if (blueSphere != null) UnityEngine.Object.DestroyImmediate(blueSphere);

            Debug.Log("[CTFBuilder] Configured 4 Red spawns (+Z), 4 Blue spawns (-Z), FlagStand_Red & FlagStand_Blue!");
        }

        private static void CreateSpawnAt(Vector3 rawPos, Transform parent, string name, int spawnIndex, string teamLabel, Terrain terrain, Material teamMat)
        {
            Vector3 p = rawPos;
            p.y = SampleTerrainY(terrain, p);

            var spGo = new GameObject(name);
            spGo.transform.SetParent(parent, false);
            spGo.transform.position = p + Vector3.up * 0.12f;
            Vector3 lookDir = new Vector3(-p.x, 0f, -p.z);
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude < 0.01f) lookDir = Vector3.forward;
            spGo.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);

            var sp = spGo.AddComponent<MultiplayerSpawnPoint>();
            sp.Configure(Mathf.Clamp(spawnIndex, 1, 6), teamLabel);

            // Subtle flush stone spawn pad with thin team ring
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pad.name = "SpawnPad";
            pad.transform.SetParent(spGo.transform, false);
            pad.transform.localPosition = new Vector3(0f, -0.09f, 0f);
            pad.transform.localScale = new Vector3(1.8f, 0.04f, 1.8f);
            pad.GetComponent<Renderer>().sharedMaterial = _matStonePedestal;
            UnityEngine.Object.DestroyImmediate(pad.GetComponent<Collider>());

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "TeamRing";
            ring.transform.SetParent(spGo.transform, false);
            ring.transform.localPosition = new Vector3(0f, -0.045f, 0f);
            ring.transform.localScale = new Vector3(1.35f, 0.01f, 1.35f);
            ring.GetComponent<Renderer>().sharedMaterial = teamMat;
            UnityEngine.Object.DestroyImmediate(ring.GetComponent<Collider>());
        }

        private static void CreateFlagStandAt(Vector3 rawPos, Transform parent, string name, Terrain terrain, Material flagMat, Color lightCol)
        {
            Vector3 p = rawPos;
            p.y = SampleTerrainY(terrain, p);

            var stand = new GameObject(name);
            stand.transform.SetParent(parent, false);
            stand.transform.position = p;

            // Stone dais
            var dais = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            dais.name = "Pedestal";
            dais.transform.SetParent(stand.transform, false);
            dais.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            dais.transform.localScale = new Vector3(2.4f, 0.14f, 2.4f);
            dais.GetComponent<Renderer>().sharedMaterial = _matStonePedestal;

            // Flagpole
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            pole.transform.SetParent(stand.transform, false);
            pole.transform.localPosition = new Vector3(0f, 2.1f, 0f);
            pole.transform.localScale = new Vector3(0.11f, 2.0f, 0.11f);
            pole.GetComponent<Renderer>().sharedMaterial = _matWoodPole;

            // Team Banner cloth
            var banner = GameObject.CreatePrimitive(PrimitiveType.Cube);
            banner.name = "Banner";
            banner.transform.SetParent(stand.transform, false);
            banner.transform.localPosition = new Vector3(0.68f, 3.35f, 0f);
            banner.transform.localScale = new Vector3(1.25f, 0.78f, 0.06f);
            banner.GetComponent<Renderer>().sharedMaterial = flagMat;
            UnityEngine.Object.DestroyImmediate(banner.GetComponent<Collider>());

            // Glowing finial orb
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "Finial";
            orb.transform.SetParent(stand.transform, false);
            orb.transform.localPosition = new Vector3(0f, 4.18f, 0f);
            orb.transform.localScale = Vector3.one * 0.30f;
            orb.GetComponent<Renderer>().sharedMaterial = flagMat;
            UnityEngine.Object.DestroyImmediate(orb.GetComponent<Collider>());

            // Team beacon light
            var lGo = new GameObject("FlagLight");
            lGo.transform.SetParent(stand.transform, false);
            lGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = lightCol;
            l.intensity = 4.5f;
            l.range = 14f;
            l.shadows = LightShadows.None;
        }

        // =========================================================================
        // 4. TORCH FIRE VFX + WARM FLICKERING LIGHTS ON EVERY TORCH
        // =========================================================================
        private static void BuildTorchFireEffects(Scene scene)
        {
            var fxRoot = new GameObject("CTF_TorchFX");
            int count = 0;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.name.StartsWith("Torch_A") && !root.name.StartsWith("Torch_B")) continue;

                Bounds b = ComputeBounds(root);
                Vector3 flamePos = new Vector3(b.center.x, b.max.y - 0.05f, b.center.z);

                var holder = new GameObject($"TorchFire_{count}");
                holder.transform.SetParent(fxRoot.transform, false);
                holder.transform.position = flamePos;

                // Main fire flame particle system
                var flameGo = new GameObject("Flame");
                flameGo.transform.SetParent(holder.transform, false);
                flameGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                var ps = flameGo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.playOnAwake = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.44f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.78f, 0.22f, 0.92f), new Color(1f, 0.36f, 0.06f, 0.85f));
                main.maxParticles = 24;

                var em = ps.emission;
                em.rateOverTime = 26f;

                var sh = ps.shape;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 12f;
                sh.radius = 0.07f;

                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.75f, 1f, 0.08f));

                var col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.86f, 0.35f), 0f), new GradientColorKey(new Color(1f, 0.42f, 0.08f), 0.55f), new GradientColorKey(new Color(0.55f, 0.10f, 0.02f), 1f) },
                    new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.75f, 0.6f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;

                var rend = flameGo.GetComponent<ParticleSystemRenderer>();
                rend.sharedMaterial = _matAdditiveSoft;

                // Subtle rising sparks/embers
                var emberGo = new GameObject("Embers");
                emberGo.transform.SetParent(holder.transform, false);
                emberGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                var eps = emberGo.AddComponent<ParticleSystem>();
                var emain = eps.main;
                emain.loop = true;
                emain.playOnAwake = true;
                emain.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
                emain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
                emain.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
                emain.startColor = new Color(1f, 0.65f, 0.18f, 0.9f);
                emain.maxParticles = 10;
                var eem = eps.emission;
                eem.rateOverTime = 5f;
                var esh = eps.shape;
                esh.shapeType = ParticleSystemShapeType.Cone;
                esh.angle = 22f;
                esh.radius = 0.10f;
                emberGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = _matAdditiveSoft;

                // Warm flickering PointLight (shadows None so URP shadow atlas stays crisp!)
                var lGo = new GameObject("TorchLight");
                lGo.transform.SetParent(holder.transform, false);
                lGo.transform.localPosition = Vector3.up * 0.25f;
                var l = lGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.58f, 0.20f);
                l.intensity = 3.8f;
                l.range = 12f;
                l.shadows = LightShadows.None;

                var flick = lGo.AddComponent<TorchFlameFlicker>();
                var so = new SerializedObject(flick);
                so.FindProperty("baseIntensity").floatValue = 3.8f;
                so.FindProperty("intensityVariance").floatValue = 0.65f;
                so.ApplyModifiedProperties();

                count++;
            }

            Debug.Log($"[CTFBuilder] Added fire particles + warm flickering lights to {count} torches.");
        }

        // =========================================================================
        // 5. INTERACTIVE RAVENS (10 PERCHED + 4 SOARING, ZERO MISSING SCRIPTS)
        // =========================================================================
        private static void BuildRavens(Scene scene, Terrain mainTerrain)
        {
            var crowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrowPrefabPath);
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(RavenControllerPath);
            if (crowPrefab == null || controller == null)
            {
                Debug.LogWarning("[CTFBuilder] Crow prefab or RavenAnimator.controller missing; skipping ravens.");
                return;
            }

            // Collect elevated landmark perches from Towers, Arches, Pillars, Walls
            var perches = new List<Vector3>();
            foreach (var root in scene.GetRootGameObjects())
            {
                string n = root.name;
                if (n.StartsWith("Tower") || n.StartsWith("Arch_") || n.StartsWith("Pillar_") || n.StartsWith("Bridge"))
                {
                    Bounds b = ComputeBounds(root);
                    if (b.size.y > 1.5f && b.size.y < 30f)
                    {
                        Vector3 candidate = new Vector3(b.center.x, b.max.y + 0.04f, b.center.z);
                        bool tooClose = false;
                        foreach (var ex in perches)
                        {
                            if (Vector3.Distance(ex, candidate) < 6f) { tooClose = true; break; }
                        }
                        if (!tooClose) perches.Add(candidate);
                    }
                }
            }

            if (perches.Count < 8)
            {
                // Add fallback perches around the center
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    Vector3 p = new Vector3(Mathf.Cos(a) * 18f, 0f, Mathf.Sin(a) * 35f);
                    p.y = SampleTerrainY(mainTerrain, p) + 0.05f;
                    perches.Add(p);
                }
            }

            var group = new GameObject("RavensFlock");
            var mgr = group.AddComponent<RavenFlockManager>();
            var perchesParent = new GameObject("Perches");
            perchesParent.transform.SetParent(group.transform, false);

            var perchTransforms = new List<Transform>();
            int maxPerches = Mathf.Min(16, perches.Count);
            for (int i = 0; i < maxPerches; i++)
            {
                var pGo = new GameObject($"Perch_{i}");
                pGo.transform.SetParent(perchesParent.transform, false);
                pGo.transform.position = perches[i];
                perchTransforms.Add(pGo.transform);
            }

            var mso = new SerializedObject(mgr);
            var pList = mso.FindProperty("perches");
            pList.arraySize = perchTransforms.Count;
            for (int i = 0; i < perchTransforms.Count; i++) pList.GetArrayElementAtIndex(i).objectReferenceValue = perchTransforms[i];
            Vector3 tCenter = mainTerrain != null
                ? mainTerrain.transform.position + new Vector3(mainTerrain.terrainData.size.x * 0.5f, 0f, mainTerrain.terrainData.size.z * 0.5f)
                : Vector3.zero;
            mso.FindProperty("flockCenter").vector3Value = new Vector3(tCenter.x, 16f, tCenter.z);
            mso.FindProperty("minOrbitRadius").floatValue = 14f;
            mso.FindProperty("maxOrbitRadius").floatValue = 48f;
            mso.ApplyModifiedProperties();

            int perchedCount = Mathf.Min(10, perchTransforms.Count);
            for (int i = 0; i < perchedCount; i++)
            {
                var crow = (GameObject)PrefabUtility.InstantiatePrefab(crowPrefab, group.transform);
                crow.name = $"Raven_Perched_{i}";
                crow.transform.position = perchTransforms[i].position;
                crow.transform.rotation = Quaternion.Euler(0f, i * 43f, 0f);
                SetupRaven(crow, controller, mgr, false, perchTransforms[i]);
            }

            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                var crow = (GameObject)PrefabUtility.InstantiatePrefab(crowPrefab, group.transform);
                crow.name = $"Raven_Soaring_{i}";
                crow.transform.position = new Vector3(tCenter.x + Mathf.Cos(ang) * 24f, 18f + i * 2.5f, tCenter.z + Mathf.Sin(ang) * 44f);
                crow.transform.rotation = Quaternion.Euler(0f, i * 90f + 90f, 0f);
                SetupRaven(crow, controller, mgr, true, null);
            }

            Debug.Log($"[CTFBuilder] Spawned {perchedCount} perched + 4 soaring ravens.");
        }

        private static void SetupRaven(GameObject crow, RuntimeAnimatorController controller, RavenFlockManager mgr, bool soarOnly, Transform perch)
        {
            // Strip legacy Unity-4 missing scripts from crow prefab cleanly
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(crow);
            foreach (Transform t in crow.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            }

            var anim = crow.GetComponent<Animator>() ?? crow.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;

            var ai = crow.GetComponent<RavenAI>() ?? crow.AddComponent<RavenAI>();
            var so = new SerializedObject(ai);
            so.FindProperty("soarOnly").boolValue = soarOnly;
            so.FindProperty("startingPerch").objectReferenceValue = perch;
            so.FindProperty("flock").objectReferenceValue = mgr;
            so.ApplyModifiedProperties();
        }

        // =========================================================================
        // 6. REALISTIC ATMOSPHERIC MIST / FOG (OBSCURES PAST ~HALF MAP)
        // =========================================================================
        private static void SetupAtmosphereAndMist(Terrain mainTerrain)
        {
            // Soft cool overcast-misty highland directional sun
            var sun = UnityEngine.Object.FindAnyObjectByType<Light>();
            if (sun != null && sun.type == LightType.Directional)
            {
                sun.color = new Color(0.92f, 0.94f, 0.97f);
                sun.intensity = 1.25f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.58f;
                sun.transform.rotation = Quaternion.Euler(36f, -38f, 0f);
            }

            // Soft misty mountain sky ambient
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.63f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.58f, 0.64f, 0.68f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.27f, 0.25f);

            // Smooth ExponentialSquared atmospheric fog:
            // Clear 0-40m, softly obscures beyond ~half map (70-90m), blends into misty horizon & mountains!
            Color mistColor = new Color(0.62f, 0.69f, 0.75f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = mistColor;
            RenderSettings.fogDensity = 0.0115f;

            // Matching misty overcast procedural skybox
            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                var skyMat = CreateOrLoadMat(MatDir + "/Mat_CTF_MistySky.mat", skyShader);
                skyMat.SetFloat("_SunSize", 0.03f);
                skyMat.SetFloat("_AtmosphereThickness", 1.35f);
                skyMat.SetColor("_SkyTint", new Color(0.56f, 0.64f, 0.72f));
                skyMat.SetColor("_GroundColor", new Color(0.42f, 0.48f, 0.52f));
                skyMat.SetFloat("_Exposure", 0.98f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }

            // Cohesive URP Global Volume (crisp warm torch bloom + subtle misty atmosphere)
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }
            profile.components.Clear();

            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.05f);
            ca.contrast.Override(12f);
            ca.saturation.Override(-14f);
            ca.colorFilter.Override(new Color(0.95f, 0.98f, 1.0f));

            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(-6f);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.42f);
            bloom.scatter.Override(0.66f);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.18f);
            vig.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);

            var volGo = new GameObject("CTF_GlobalVolume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;

            // Subtle drifting low-lying valley mist puffs centered dynamically on mainTerrain
            var mistRoot = new GameObject("CTF_MistFX");
            Vector3 mCenter = mainTerrain != null
                ? mainTerrain.transform.position + new Vector3(mainTerrain.terrainData.size.x * 0.5f, 0f, mainTerrain.terrainData.size.z * 0.5f)
                : Vector3.zero;
            float halfLen = mainTerrain != null ? mainTerrain.terrainData.size.z * 0.5f : 90f;
            Vector3[] mistSpots =
            {
                new Vector3(mCenter.x, 1.5f, mCenter.z),
                new Vector3(mCenter.x - 16f, 1.2f, mCenter.z - halfLen * 0.30f),
                new Vector3(mCenter.x + 16f, 1.2f, mCenter.z + halfLen * 0.30f),
                new Vector3(mCenter.x, 1.5f, mCenter.z - halfLen * 0.65f),
                new Vector3(mCenter.x, 1.5f, mCenter.z + halfLen * 0.65f)
            };
            for (int i = 0; i < mistSpots.Length; i++)
            {
                var mg = new GameObject($"ValleyMist_{i}");
                mg.transform.SetParent(mistRoot.transform, false);
                mg.transform.position = mistSpots[i];
                var ps = mg.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.playOnAwake = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
                main.startSize = new ParticleSystem.MinMaxCurve(12f, 22f);
                main.startColor = new Color(0.75f, 0.82f, 0.88f, 0.08f);
                main.maxParticles = 14;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var em = ps.emission;
                em.rateOverTime = 1.0f;

                var sh = ps.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(26f, 2.2f, 26f);

                var col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.3f), new GradientAlphaKey(0.85f, 0.7f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;

                mg.GetComponent<ParticleSystemRenderer>().sharedMaterial = _matMistSoft;
            }
        }

        // =========================================================================
        // 7. LOWER BACKGROUND VISTA TERRAIN (3x WIDER, 2x LONGER) + MOUNTAINS + FOREST + HOUSES
        // =========================================================================
        private static void BuildBackgroundVistaLayer(Terrain mainTerrain)
        {
            var bgRoot = new GameObject("CTF_Background_Vista");

            Vector3 mainSize = mainTerrain.terrainData.size;
            Vector3 mainMin = mainTerrain.transform.position;
            Vector3 mainCenter = mainMin + new Vector3(mainSize.x * 0.5f, 0f, mainSize.z * 0.5f);
            float mainHalfX = mainSize.x * 0.5f;
            float mainHalfZ = mainSize.z * 0.5f;

            // ~3x wider and ~2x longer than main playable terrain, seated cleanly below (y = -2.2m)
            float bgWidth = Mathf.Max(220f, mainSize.x * 3.2f);
            float bgLength = Mathf.Max(360f, mainSize.z * 2.15f);
            float bgMaxH = 82f;
            float bgBaseY = -2.2f;

            var bgTd = AssetDatabase.LoadAssetAtPath<TerrainData>(BgTerrainDataPath);
            if (bgTd == null)
            {
                bgTd = new TerrainData();
                AssetDatabase.CreateAsset(bgTd, BgTerrainDataPath);
            }
            bgTd.heightmapResolution = 257;
            bgTd.alphamapResolution = 256;
            bgTd.size = new Vector3(bgWidth, bgMaxH, bgLength);

            // Reuse existing TerrainLayers from Assets/Configs/TerrainLayers/
            var lGrass = AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainLayerDir + "/Layer_Grass.terrainlayer");
            var lForest = AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainLayerDir + "/Layer_Forest.terrainlayer");
            var lRock = AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainLayerDir + "/Layer_Rock.terrainlayer");
            var layers = new List<TerrainLayer>();
            if (lGrass != null) layers.Add(lGrass);
            if (lForest != null) layers.Add(lForest);
            if (lRock != null) layers.Add(lRock);
            if (layers.Count > 0) bgTd.terrainLayers = layers.ToArray();

            float bgHalfX = bgWidth * 0.5f;
            float bgHalfZ = bgLength * 0.5f;

            // Sculpt heights: completely flat at 0 inside playable rectangle so it NEVER pokes through mainTerrain,
            // gentle rolling forested valley between main terrain and edges, HUGE alpine mountain ring along perimeter!
            int hRes = bgTd.heightmapResolution;
            float[,] heights = new float[hRes, hRes];
            for (int z = 0; z < hRes; z++)
            {
                float wz = mainCenter.z - bgHalfZ + (z / (float)(hRes - 1)) * bgLength;
                for (int x = 0; x < hRes; x++)
                {
                    float wx = mainCenter.x - bgHalfX + (x / (float)(hRes - 1)) * bgWidth;

                    float dx = Mathf.Abs(wx - mainCenter.x);
                    float dz = Mathf.Abs(wz - mainCenter.z);

                    // Safe exclusion zone under main playable terrain (+3m margin)
                    if (dx <= mainHalfX + 3f && dz <= mainHalfZ + 3f)
                    {
                        heights[z, x] = 0f;
                        continue;
                    }

                    // Normalized distance toward outer mountain rim (0 at valley inner edge -> 1 at outer border)
                    float nx = Mathf.Clamp01((dx - (mainHalfX + 3f)) / Mathf.Max(1f, bgHalfX - (mainHalfX + 3f)));
                    float nz = Mathf.Clamp01((dz - (mainHalfZ + 3f)) / Mathf.Max(1f, bgHalfZ - (mainHalfZ + 3f)));
                    float edgeT = Mathf.Max(nx, nz);

                    // Gentle rolling wooded valley in the middle band (0..0.52), soaring mountains near perimeter (0.48..1.0)
                    float nLow = Mathf.PerlinNoise(wx * 0.018f + 11.3f, wz * 0.018f + 27.1f);
                    float nRidge = 1f - Mathf.Abs(Mathf.PerlinNoise(wx * 0.025f + 4.7f, wz * 0.025f + 19.2f) * 2f - 1f);
                    float nDetail = Mathf.PerlinNoise(wx * 0.065f + 33.1f, wz * 0.065f + 7.9f);

                    float valleyH = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeT / 0.35f)) * (1.8f + nLow * 4.5f);
                    float mountainT = Mathf.Clamp01((edgeT - 0.44f) / 0.56f);
                    float mountainH = Mathf.Pow(mountainT, 1.55f) * (38f + nRidge * 28f + nDetail * 10f);

                    heights[z, x] = Mathf.Clamp01((valleyH + mountainH) / bgMaxH);
                }
            }
            bgTd.SetHeights(0, 0, heights);

            // Paint splatmap (Grass / Forest / Rock on steep mountain slopes)
            if (layers.Count == 3)
            {
                int aRes = bgTd.alphamapResolution;
                float[,,] alpha = new float[aRes, aRes, 3];
                for (int z = 0; z < aRes; z++)
                {
                    float nz = z / (float)(aRes - 1);
                    for (int x = 0; x < aRes; x++)
                    {
                        float nx = x / (float)(aRes - 1);
                        float slope = bgTd.GetSteepness(nx, nz);
                        float hNorm = bgTd.GetInterpolatedHeight(nx, nz) / bgMaxH;
                        float fn = Mathf.PerlinNoise(nx * 14f + 2.1f, nz * 14f + 8.3f);

                        float wRock = Mathf.Clamp01((slope - 18f) / 14f);
                        wRock = Mathf.Max(wRock, Mathf.Clamp01((hNorm - 0.32f) / 0.25f));
                        float wForest = (1f - wRock) * Mathf.Clamp01(fn * 1.15f);
                        float wGrass = Mathf.Max(0.05f, 1f - wRock - wForest);
                        float sum = wGrass + wForest + wRock;
                        alpha[z, x, 0] = wGrass / sum;
                        alpha[z, x, 1] = wForest / sum;
                        alpha[z, x, 2] = wRock / sum;
                    }
                }
                bgTd.SetAlphamaps(0, 0, alpha);
            }

            EditorUtility.SetDirty(bgTd);

            var bgTerrainGo = Terrain.CreateTerrainGameObject(bgTd);
            bgTerrainGo.name = "Background_Vista_Terrain";
            bgTerrainGo.transform.SetParent(bgRoot.transform, false);
            bgTerrainGo.transform.position = new Vector3(mainCenter.x - bgHalfX, bgBaseY, mainCenter.z - bgHalfZ);
            var bgTerrain = bgTerrainGo.GetComponent<Terrain>();
            bgTerrain.heightmapPixelError = 6f;
            bgTerrain.basemapDistance = 450f;
            bgTerrain.drawInstanced = true;

            // Populate outer mountain Cliffs + valley Forest + rare distant Medieval Houses
            var rng = new System.Random(4242);
            string[] cliffs =
            {
                NatureDir + "/Cliff_01.prefab", NatureDir + "/Cliff_02.prefab",
                NatureDir + "/Cliff_03.prefab", NatureDir + "/Cliff_04.prefab",
                NatureDir + "/Cliff_05.prefab"
            };
            string[] trees =
            {
                NatureDir + "/Fir_01.prefab", NatureDir + "/Fir_02.prefab", NatureDir + "/Fir_03.prefab",
                NatureDir + "/Fir_04.prefab", NatureDir + "/Fir_05.prefab",
                NatureDir + "/BroadleafTree_01_Green.prefab", NatureDir + "/BroadleafTree_02_Green.prefab",
                NatureDir + "/WillowTree_01_Green.prefab"
            };
            string[] houses =
            {
                CastleDir + "/House A.prefab", CastleDir + "/House B.prefab",
                CastleDir + "/Tower A.prefab", CastleDir + "/Tower B.prefab"
            };

            // A. Sculpted Background_Vista_Terrain already forms seamless natural alpine peaks around the entire 360° horizon
            //    (no floating boulder cliffs on steep slopes!). Keep rocky outcrops low in the valley floor only.
            var rocksParent = new GameObject("Background_ValleyRocks");
            rocksParent.transform.SetParent(bgRoot.transform, false);
            int rockCount = 24;
            for (int i = 0; i < rockCount; i++)
            {
                float ang = (i / (float)rockCount) * Mathf.PI * 2f;
                float rx = mainHalfX + 26f + (float)rng.NextDouble() * 24f;
                float rz = mainHalfZ + 28f + (float)rng.NextDouble() * 28f;
                Vector3 p = new Vector3(mainCenter.x + Mathf.Cos(ang) * rx, 0f, mainCenter.z + Mathf.Sin(ang) * rz);
                p.y = SampleTerrainY(bgTerrain, p);
                SpawnGroundedOnTerrain(NatureDir + $"/Rock_Big_0{(i % 3) + 1}.prefab", rocksParent.transform, p, (float)rng.NextDouble() * 360f, 3.2f + (float)rng.NextDouble() * 3.5f, bgTerrain, sinkDepth: 1.2f);
            }

            // B. Varied forest strictly between the main playable Terrain and outer mountains
            var treesParent = new GameObject("Background_Forest");
            treesParent.transform.SetParent(bgRoot.transform, false);
            int treesPlaced = 0;
            for (int i = 0; i < 420 && treesPlaced < 190; i++)
            {
                float wx = mainCenter.x + ((float)rng.NextDouble() * 2f - 1f) * (bgHalfX * 0.82f);
                float wz = mainCenter.z + ((float)rng.NextDouble() * 2f - 1f) * (bgHalfZ * 0.84f);

                float dx = Mathf.Abs(wx - mainCenter.x);
                float dz = Mathf.Abs(wz - mainCenter.z);
                // Strictly outside main playable terrain (+6m buffer so zero branches poke inside!)
                if (dx < mainHalfX + 6f && dz < mainHalfZ + 6f) continue;

                Vector3 p = new Vector3(wx, 0f, wz);
                float y = SampleTerrainY(bgTerrain, p);
                if (y > 24f) continue; // Keep high rocky peaks treeless

                float h = 8.5f + (float)rng.NextDouble() * 11f;
                SpawnGroundedOnTerrain(trees[rng.Next(trees.Length)], treesParent.transform, p, (float)rng.NextDouble() * 360f, h, bgTerrain, sinkDepth: 0.6f);
                treesPlaced++;
            }

            // C. Rare picturesque medieval houses & watchtowers nestled in the surrounding valley
            var housesParent = new GameObject("Background_Houses");
            housesParent.transform.SetParent(bgRoot.transform, false);
            Vector2[] houseOffsets =
            {
                new Vector2(-(mainHalfX + 26f), -62f),
                new Vector2(-(mainHalfX + 34f),  10f),
                new Vector2(-(mainHalfX + 24f),  72f),
                new Vector2(+(mainHalfX + 28f), -70f),
                new Vector2(+(mainHalfX + 32f), -8f),
                new Vector2(+(mainHalfX + 26f),  66f),
                new Vector2(-22f, -(mainHalfZ + 32f)),
                new Vector2(+24f, +(mainHalfZ + 32f))
            };
            for (int i = 0; i < houseOffsets.Length; i++)
            {
                Vector3 p = new Vector3(mainCenter.x + houseOffsets[i].x, 0f, mainCenter.z + houseOffsets[i].y);
                string prefab = houses[i % houses.Length];
                float targetH = prefab.Contains("Tower") ? 13.5f : 7.8f;
                SpawnGroundedOnTerrain(prefab, housesParent.transform, p, (float)rng.NextDouble() * 360f, targetH, bgTerrain, sinkDepth: 0.6f);
            }

            Debug.Log($"[CTFBuilder] Built Background Vista Terrain ({bgWidth:F0}x{bgLength:F0}m at y={bgBaseY}), {rockCount} valley rocks, {treesPlaced} trees, {houseOffsets.Length} houses.");
        }

        private static float SampleTerrainY(Terrain t, Vector3 worldPos)
        {
            if (t == null) return 0f;
            return t.SampleHeight(worldPos) + t.transform.position.y;
        }

        private static GameObject SpawnGroundedOnTerrain(string prefabPath, Transform parent, Vector3 pos, float rotY, float targetHeight, Terrain terrain, float sinkDepth)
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

            float gy = SampleTerrainY(terrain, pos);
            go.transform.position += new Vector3(0f, (gy - sinkDepth) - b.min.y, 0f);
            return go;
        }

        private static void ClampHorizontalSpan(GameObject go, float maxSpan, float targetMinY)
        {
            if (go == null) return;
            Bounds b = ComputeBounds(go);
            float maxXZ = Mathf.Max(b.size.x, b.size.z);
            if (maxXZ > maxSpan && maxXZ > 0.01f)
            {
                go.transform.localScale *= (maxSpan / maxXZ);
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
    }
}
