using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.Movement;

namespace MageArena.EditorTools
{
    public static class NordicArenaSetupMenu
    {
        private const string ScenePath = "Assets/Scenes/NordicArenaScene.unity";
        private const string VolumeProfilePath = "Assets/Configs/NordicVolumeProfile.asset";
        private const string MatDir = "Assets/Materials/Nordic";

        private const string CastleDir = "Assets/Advance Studios/Medieval Castle/Prefabs";
        private const string DungeonDir = "Assets/DungeonModularPack/Prefabs";
        private const string NatureDir = "Assets/Idyllic Fantasy Nature/Prefabs";

        [MenuItem("MageArena/Build Nordic Arena Scene")]
        public static void BuildNordicArena()
        {
            Directory.CreateDirectory("Assets/Configs");
            Directory.CreateDirectory(MatDir);

            // 1. Convert Built-in RP materials in Medieval Castle to URP/Lit and tint toward weathered Nordic grey
            ConvertBuiltInCastleMaterialsToUrp();

            // 2. Create new clean scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 3. Atmosphere, Sky, Fog, Light, Post-Processing Volume (Skyrim overcast Nordic style)
            SetupAtmosphereAndLighting();

            // 4. Ground planes
            var envRoot = new GameObject("NordicEnvironment");
            var groundMat = CreateNordicMat(MatDir + "/Mat_Nordic_Ground.mat", new Color(0.28f, 0.31f, 0.25f), 0.12f);
            var highlandMat = CreateNordicMat(MatDir + "/Mat_Nordic_Highland.mat", new Color(0.22f, 0.25f, 0.23f), 0.08f);
            var stoneFloorMat = CreateNordicMat(MatDir + "/Mat_Nordic_CourtyardStone.mat", new Color(0.32f, 0.34f, 0.35f), 0.16f);

            var outerGround = GameObject.CreatePrimitive(PrimitiveType.Cube);
            outerGround.name = "Highland_Base";
            outerGround.transform.SetParent(envRoot.transform);
            outerGround.transform.position = new Vector3(0f, -0.75f, 0f);
            outerGround.transform.localScale = new Vector3(340f, 1f, 340f);
            outerGround.GetComponent<Renderer>().sharedMaterial = highlandMat;

            var arenaGround = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arenaGround.name = "Arena_Ground";
            arenaGround.transform.SetParent(envRoot.transform);
            arenaGround.transform.position = new Vector3(0f, -0.5f, 0f);
            arenaGround.transform.localScale = new Vector3(90f, 1f, 90f);
            arenaGround.GetComponent<Renderer>().sharedMaterial = groundMat;

            // Central stone courtyard slab
            var courtyard = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            courtyard.name = "Courtyard_StoneFloor";
            Object.DestroyImmediate(courtyard.GetComponent<Collider>());
            courtyard.AddComponent<MeshCollider>().convex = true;
            courtyard.transform.SetParent(envRoot.transform);
            courtyard.transform.position = new Vector3(0f, -0.02f, 2f);
            courtyard.transform.localScale = new Vector3(36f, 0.08f, 36f);
            courtyard.GetComponent<Renderer>().sharedMaterial = stoneFloorMat;

            // 5. Ruins, Walls, Towers, Arches, Torches
            var ruinsRoot = new GameObject("Ruins_And_Structures");
            ruinsRoot.transform.SetParent(envRoot.transform);
            BuildRuinsAndArena(ruinsRoot.transform);

            // 6. Nordic Nature: Fir Trees, Rocks, Grass, Distant Cliffs
            var natureRoot = new GameObject("Nordic_Nature");
            natureRoot.transform.SetParent(envRoot.transform);
            BuildNatureAndMountains(natureRoot.transform);

            // 7. Player + Camera + Mage + Magic System + Scarecrow + HUD
            SetupPlayerAndGameplay();

            // 8. Save scene
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("NordicArenaScene built and saved to " + ScenePath);
        }

        private static void ConvertBuiltInCastleMaterialsToUrp()
        {
            string castleMats = "Assets/Advance Studios/Medieval Castle";
            if (!Directory.Exists(castleMats)) return;

            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { castleMats });
            int converted = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                // Convert Built-in Standard or missing shader to URP/Lit
                if (mat.shader == null || mat.shader.name == "Standard" || mat.shader.name == "Hidden/InternalErrorShader")
                {
                    Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                    Texture bumpMap = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                    Color col = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;

                    mat.shader = urpLit;
                    // Cool weathered Nordic stone tint
                    Color nordicTint = new Color(col.r * 0.78f, col.g * 0.80f, col.b * 0.83f, 1f);
                    mat.SetColor("_BaseColor", nordicTint);
                    if (mainTex != null) mat.SetTexture("_BaseMap", mainTex);
                    if (bumpMap != null)
                    {
                        mat.SetTexture("_BumpMap", bumpMap);
                        mat.EnableKeyword("_NORMALMAP");
                    }
                    mat.SetFloat("_Smoothness", 0.14f);
                    mat.SetFloat("_Metallic", 0.0f);
                    EditorUtility.SetDirty(mat);
                    converted++;
                }
            }
            if (converted > 0)
            {
                AssetDatabase.SaveAssets();
                Debug.Log($"Converted {converted} Medieval Castle materials to URP/Lit with weathered Nordic tint.");
            }
        }

        private static void SetupAtmosphereAndLighting()
        {
            // Overcast Skyrim grey-slate directional light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.79f, 0.84f, 0.86f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.65f;
            lightGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            lightGo.AddComponent<UniversalAdditionalLightData>();

            // Cool overcast ambient fill
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.50f, 0.52f);

            // Heavy cool atmospheric fog (fades distant cliffs nicely while keeping courtyard crisp)
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.66f, 0.71f, 0.72f);
            RenderSettings.fogDensity = 0.0068f;

            // Overcast procedural skybox
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Nordic_Sky.mat");
            if (skyMat == null)
            {
                var skyShader = Shader.Find("Skybox/Procedural");
                if (skyShader != null)
                {
                    skyMat = new Material(skyShader);
                    skyMat.SetFloat("_SunSize", 0.025f);
                    skyMat.SetFloat("_AtmosphereThickness", 1.35f);
                    skyMat.SetColor("_SkyTint", new Color(0.58f, 0.63f, 0.64f));
                    skyMat.SetColor("_GroundColor", new Color(0.32f, 0.36f, 0.37f));
                    skyMat.SetFloat("_Exposure", 0.92f);
                    AssetDatabase.CreateAsset(skyMat, MatDir + "/Mat_Nordic_Sky.mat");
                }
            }
            if (skyMat != null)
            {
                RenderSettings.skybox = skyMat;
            }

            // URP Global Volume for cohesive Nordic color grading + spell bloom
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }
            profile.components.Clear();

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(0.1f);
            colorAdj.contrast.Override(16f);
            colorAdj.saturation.Override(-36f);
            colorAdj.colorFilter.Override(new Color(0.93f, 0.97f, 1.0f));

            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(-10f);
            wb.tint.Override(2f);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.38f);
            bloom.scatter.Override(0.65f);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volGo = new GameObject("Nordic_GlobalVolume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        private static void BuildRuinsAndArena(Transform parent)
        {
            // Framing Castle Towers on the North horizon
            SpawnGrounded(CastleDir + "/Tower A.prefab", parent, new Vector3(-22f, 0f, 24f), 0f, 1.0f, 14f);
            SpawnGrounded(CastleDir + "/Tower B.prefab", parent, new Vector3(22f, 0f, 24f), 180f, 1.0f, 14f);

            // Low ruined perimeter stone wall ring (continuous courtyard border like the Skyrim reference photo)
            int wallSegments = 20;
            float wallRadius = 21.5f;
            for (int i = 0; i < wallSegments; i++)
            {
                // Leave a wide open vista gap directly North behind the central arch so mountains are framed cleanly
                float angleDeg = (i / (float)wallSegments) * 360f;
                float angleRad = angleDeg * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Sin(angleRad) * wallRadius, 0f, Mathf.Cos(angleRad) * wallRadius);
                float rotY = angleDeg;
                var w = SpawnGrounded(CastleDir + "/Wall.prefab", parent, pos, rotY, 1.0f, 2.0f);
                if (w != null)
                {
                    // Stretch slightly wider so segments join neatly into a ruined low stone wall
                    Vector3 sc = w.transform.localScale;
                    w.transform.localScale = new Vector3(sc.x * 2.2f, sc.y, sc.z);
                }
            }

            // House ruin on the west side
            SpawnGrounded(CastleDir + "/House A.prefab", parent, new Vector3(-30f, 0f, -1f), 90f, 1.0f, 7.5f);

            // Ruined stone arches inside the arena (parkour / cover / sliding sightlines)
            SpawnGrounded(DungeonDir + "/Arch_A.prefab", parent, new Vector3(-8f, 0f, 8f), 25f, 1.0f, 4.8f);
            SpawnGrounded(DungeonDir + "/Arch_A.prefab", parent, new Vector3(8f, 0f, 8f), -25f, 1.0f, 4.8f);
            SpawnGrounded(DungeonDir + "/Arch_A.prefab", parent, new Vector3(0f, 0f, 19f), 0f, 1.0f, 5.2f);

            // Pillars for mantle / cover
            Vector3[] pillarPos =
            {
                new Vector3(-12f, 0f, -4f), new Vector3(12f, 0f, -4f),
                new Vector3(-6f, 0f, 14f),  new Vector3(6f, 0f, 14f)
            };
            foreach (var p in pillarPos)
            {
                SpawnGrounded(DungeonDir + "/Pillar_A.prefab", parent, p, 0f, 1.0f, 3.8f);
            }

            // Elevated Bridge connecting west-east center-back flank
            SpawnGrounded(CastleDir + "/Bridge.prefab", parent, new Vector3(0f, 0f, 28f), 90f, 1.0f, 5.2f);

            // Climbable boxes/ruin steps for movement testing
            SpawnGrounded(DungeonDir + "/Step_A.prefab", parent, new Vector3(7f, 0f, -4f), 0f, 1.0f, 1.15f);
            SpawnGrounded(DungeonDir + "/Step_A.prefab", parent, new Vector3(9.5f, 0f, -2f), 0f, 1.0f, 2.0f);

            // Warm torches for Skyrim warm-vs-cool contrast
            Vector3[] torchPositions =
            {
                new Vector3(-5.5f, 1.8f, 19f), new Vector3(5.5f, 1.8f, 19f),
                new Vector3(-12f, 2.0f, -3.2f), new Vector3(12f, 2.0f, -3.2f)
            };
            foreach (var tp in torchPositions)
            {
                var torch = SpawnRaw(DungeonDir + "/Torch_A.prefab", parent, tp, 0f, 1.2f);
                var glowGo = new GameObject("TorchLight");
                glowGo.transform.SetParent(torch != null ? torch.transform : parent, false);
                glowGo.transform.position = tp + Vector3.up * 0.45f;
                var l = glowGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.58f, 0.22f);
                l.intensity = 4.5f;
                l.range = 13f;
            }
        }

        private static void BuildNatureAndMountains(Transform parent)
        {
            var rng = new System.Random(101);

            string[] firs =
            {
                NatureDir + "/Fir_01.prefab",
                NatureDir + "/Fir_02.prefab",
                NatureDir + "/Fir_03.prefab",
                NatureDir + "/Fir_04.prefab",
                NatureDir + "/Fir_05.prefab"
            };
            string[] cliffs =
            {
                NatureDir + "/Cliff_01.prefab",
                NatureDir + "/Cliff_02.prefab",
                NatureDir + "/Cliff_03.prefab",
                NatureDir + "/Cliff_04.prefab",
                NatureDir + "/Cliff_05.prefab"
            };
            string[] rocks =
            {
                NatureDir + "/Rock_Medium_01.prefab",
                NatureDir + "/Rock_Medium_02.prefab",
                NatureDir + "/Rock_Medium_03.prefab",
                NatureDir + "/Stone_Big_01.prefab",
                NatureDir + "/Stone_Big_02.prefab",
                NatureDir + "/Stone_Big_03.prefab"
            };
            string[] grasses =
            {
                NatureDir + "/Grass_01.prefab",
                NatureDir + "/Grass_02.prefab",
                NatureDir + "/Grass_03.prefab"
            };

            // 1. Hero mountain peaks framed far on the North horizon + open 360° mountain ring
            SpawnGrounded(cliffs[0], parent, new Vector3(0f, -3f, 195f), 15f, 1.0f, 68f);
            SpawnGrounded(cliffs[2], parent, new Vector3(-68f, -3f, 178f), 110f, 1.0f, 56f);
            SpawnGrounded(cliffs[3], parent, new Vector3(72f, -3f, 182f), 220f, 1.0f, 54f);

            int cliffCount = 14;
            for (int i = 0; i < cliffCount; i++)
            {
                float angle = (i / (float)cliffCount) * Mathf.PI * 2f;
                float dist = 175f + (float)rng.NextDouble() * 45f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * dist, -3f, Mathf.Sin(angle) * dist);
                string prefab = cliffs[rng.Next(cliffs.Length)];
                float targetH = 38f + (float)rng.NextDouble() * 30f;
                SpawnGrounded(prefab, parent, pos, (float)rng.NextDouble() * 360f, 1.0f, targetH);
            }

            // 2. Dense Nordic Fir forest ring outside the ruined stone walls
            int firCount = 52;
            for (int i = 0; i < firCount; i++)
            {
                float angle = (i / (float)firCount) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.12f;
                float dist = 28f + (float)rng.NextDouble() * 48f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                string prefab = firs[rng.Next(firs.Length)];
                float targetH = 10f + (float)rng.NextDouble() * 11f;
                SpawnGrounded(prefab, parent, pos, (float)rng.NextDouble() * 360f, 1.0f, targetH);
            }

            // 3. Rocks & boulders for courtyard cover and perimeter blending
            Vector3[] innerRocks =
            {
                new Vector3(-14f, 0f, 12f), new Vector3(15f, 0f, 13f),
                new Vector3(-16f, 0f, -10f), new Vector3(16f, 0f, -10f),
                new Vector3(-4.5f, 0f, -12f), new Vector3(10f, 0f, 3f),
                new Vector3(-10.5f, 0f, 2f)
            };
            for (int i = 0; i < innerRocks.Length; i++)
            {
                string prefab = rocks[i % rocks.Length];
                SpawnGrounded(prefab, parent, innerRocks[i], (float)rng.NextDouble() * 360f, 1.0f, 1.6f + (float)rng.NextDouble() * 1.4f);
            }

            // 4. Tufted Nordic grass around the walls and rocks
            for (int i = 0; i < 42; i++)
            {
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = 9f + (float)rng.NextDouble() * 20f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                string prefab = grasses[rng.Next(grasses.Length)];
                SpawnGrounded(prefab, parent, pos, (float)rng.NextDouble() * 360f, 1.0f, 0.7f + (float)rng.NextDouble() * 0.55f);
            }
        }

        private static void SetupPlayerAndGameplay()
        {
            var player = new GameObject("Player");
            player.tag = "Player";
            player.layer = 2; // Ignore Raycast
            player.transform.position = new Vector3(0f, 0.1f, -10f);
            player.transform.rotation = Quaternion.identity; // Faces North (+Z) toward scarecrow, ruins, towers & mountain peak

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
            cam.farClipPlane = 450f;
            cam.fieldOfView = 68f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();

            var mso = new SerializedObject(movement);
            mso.FindProperty("cameraPivot").objectReferenceValue = camGo.transform;
            mso.FindProperty("playerCamera").objectReferenceValue = cam;
            mso.FindProperty("obstacleMask").intValue = ~(1 << 2);
            mso.ApplyModifiedProperties();

            // Reuse our existing proven setup helpers for Mage, Stage 1 HUD, Stage 2 Magic & Scarecrow
            MageSetupMenu.SetupMage();
            Stage1SetupMenu.SetupHudAndWirePlayer();
            MagicSystemSetupMenu.SetupStage2();

            // Place scarecrow nicely in the courtyard center facing the player
            var dummy = GameObject.Find("ScarecrowDummy");
            if (dummy != null)
            {
                dummy.transform.position = new Vector3(0f, 0f, 2f);
            }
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

        private static GameObject SpawnGrounded(string prefabPath, Transform parent, Vector3 pos, float rotY, float baseScale, float targetHeight = 0f)
        {
            var go = SpawnRaw(prefabPath, parent, pos, rotY, baseScale);
            if (go == null) return null;

            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

                if (targetHeight > 0.05f && b.size.y > 0.01f)
                {
                    float factor = targetHeight / b.size.y;
                    go.transform.localScale *= factor;

                    // Recompute bounds after scaling so base sits flush at pos.y
                    b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                }

                float shiftY = pos.y - b.min.y;
                go.transform.position += new Vector3(0f, shiftY, 0f);
            }

            // Ensure non-grass solid obstacles have colliders
            if (!prefabPath.Contains("Grass_") && go.GetComponentInChildren<Collider>() == null)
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

        private static Material CreateNordicMat(string path, Color color, float smoothness)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null)
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
