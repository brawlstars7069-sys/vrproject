using System.Collections.Generic;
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
    public static class MainMenuSetupMenu
    {
        private const string MainMenuScenePath = "Assets/Scenes/MainMenuScene.unity";
        private const string ArenaScenePath = "Assets/Scenes/NordicArenaScene.unity";
        private const string NightVolumePath = "Assets/Configs/MainMenuNightVolumeProfile.asset";
        private const string MatDir = "Assets/Materials/Nordic";
        private const string MagePrefabPath = "Assets/Models/Mage/Mage.fbx";
        private const string MageAnimatorPath = "Assets/Animations/MageAnimator.controller";

        private const string CastleDir = "Assets/Advance Studios/Medieval Castle/Prefabs";
        private const string DungeonDir = "Assets/DungeonModularPack/Prefabs";
        private const string NatureDir = "Assets/Idyllic Fantasy Nature/Prefabs";

        [MenuItem("MageArena/Setup Main Menu & Pause Menu")]
        public static void SetupAllMenus()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory("Assets/Configs");
            Directory.CreateDirectory(MatDir);

            // 1. Add PauseMenuController to NordicArenaScene first
            SetupPauseMenuInArena();

            // 2. Build nighttime MainMenuScene
            BuildMainMenuScene();

            // 3. Configure Build Settings so MainMenuScene is scene 0
            ConfigureBuildSettings();

            Debug.Log("MainMenuScene & PauseMenuController configured successfully!");
        }

        [MenuItem("MageArena/Setup Pause Menu in Active Arena")]
        public static void SetupPauseMenuInArena()
        {
            var scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            var existing = Object.FindAnyObjectByType<PauseMenuController>();
            if (existing == null)
            {
                var go = new GameObject("PauseMenuController");
                existing = go.AddComponent<PauseMenuController>();
            }
            var so = new SerializedObject(existing);
            so.FindProperty("mainMenuSceneName").stringValue = "MainMenuScene";
            var mov = Object.FindAnyObjectByType<MageArena.Movement.MageMovementController>();
            if (mov != null) so.FindProperty("movement").objectReferenceValue = mov;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            Debug.Log("PauseMenuController wired into " + ArenaScenePath);
        }

        [MenuItem("MageArena/Build Main Menu Scene")]
        public static void BuildMainMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Camera framed so the Mage stands heroically on the RIGHT and night ruins fill the LEFT-CENTER
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 260f;
            camGo.transform.position = new Vector3(0.05f, 1.48f, -4.35f);
            camGo.transform.LookAt(new Vector3(0.18f, 1.18f, 0.2f));
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            // 2. Nighttime atmosphere, moonlight, skybox & URP Volume
            SetupNightAtmosphereAndLights();

            // 3. Environment backdrop (Nordic ruins, cliffs, fir trees, stone floor)
            var env = new GameObject("NightBackdrop");
            BuildNightBackdrop(env.transform);

            // 4. Showcase Mage character on the RIGHT side in a spellcasting pose
            SpawnShowcaseMage(env.transform);

            // 5. Subtle floating night arcane embers / dust particles
            CreateNightAmbienceParticles(env.transform);

            // 6. Main Menu Controller (builds left-center UI at runtime)
            var menuGo = new GameObject("MainMenuController");
            var menuCtrl = menuGo.AddComponent<MainMenuController>();
            var so = new SerializedObject(menuCtrl);
            so.FindProperty("gameSceneName").stringValue = "NordicArenaScene";
            so.FindProperty("menuCamera").objectReferenceValue = cam;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
            Debug.Log("MainMenuScene saved to " + MainMenuScenePath);
        }

        [MenuItem("MageArena/Diagnostics/MainMenu - Show Settings")]
        public static void DiagShowMainMenuSettings()
        {
            var mc = Object.FindAnyObjectByType<MainMenuController>();
            if (mc != null) mc.ShowSettings(true);
        }

        [MenuItem("MageArena/Diagnostics/MainMenu - Hide Settings")]
        public static void DiagHideMainMenuSettings()
        {
            var mc = Object.FindAnyObjectByType<MainMenuController>();
            if (mc != null) mc.ShowSettings(false);
        }

        [MenuItem("MageArena/Diagnostics/PauseMenu - Toggle Pause")]
        public static void DiagTogglePause()
        {
            var pc = Object.FindAnyObjectByType<PauseMenuController>();
            if (pc != null) pc.SetPaused(!pc.IsPaused);
        }

        private static void SetupNightAtmosphereAndLights()
        {
            // Cool silver-blue moonlight from upper-back-left for crisp rim highlights & shadows
            var moonGo = new GameObject("Moonlight_Directional");
            var moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.56f, 0.70f, 0.96f);
            moon.intensity = 1.05f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.80f;
            moonGo.transform.rotation = Quaternion.Euler(34f, -142f, 0f);
            moonGo.AddComponent<UniversalAdditionalLightData>();

            // Subtle deep-indigo ambient fill so shadows keep rich texture instead of flat black
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.14f, 0.20f, 0.34f);
            RenderSettings.ambientEquatorColor = new Color(0.08f, 0.11f, 0.20f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.05f, 0.09f);

            // Deep midnight blue atmospheric fog
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.045f, 0.068f, 0.125f);
            RenderSettings.fogDensity = 0.018f;

            // Night procedural skybox with glowing moon disk
            var skyMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Nordic_NightSky.mat");
            if (skyMat == null)
            {
                var skyShader = Shader.Find("Skybox/Procedural");
                if (skyShader != null)
                {
                    skyMat = new Material(skyShader);
                    AssetDatabase.CreateAsset(skyMat, MatDir + "/Mat_Nordic_NightSky.mat");
                }
            }
            if (skyMat != null)
            {
                skyMat.SetFloat("_SunSize", 0.045f);
                skyMat.SetFloat("_SunSizeConvergence", 9f);
                skyMat.SetFloat("_AtmosphereThickness", 0.55f);
                skyMat.SetColor("_SkyTint", new Color(0.06f, 0.10f, 0.22f));
                skyMat.SetColor("_GroundColor", new Color(0.02f, 0.03f, 0.06f));
                skyMat.SetFloat("_Exposure", 0.62f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
            }

            // Soft moonlight key fill on the front-left of the mage so face/robe details stay crisp
            var keyFillGo = new GameObject("MenuMoonFillLight");
            var keyFill = keyFillGo.AddComponent<Light>();
            keyFill.type = LightType.Point;
            keyFill.color = new Color(0.55f, 0.72f, 1.0f);
            keyFill.intensity = 2.0f;
            keyFill.range = 8.5f;
            keyFill.shadows = LightShadows.None;
            keyFillGo.transform.position = new Vector3(-0.35f, 2.35f, -2.5f);
            keyFillGo.AddComponent<UniversalAdditionalLightData>();

            // Warm torch light placed directly at Torch_A brazier bowl
            var torchLightGo = new GameObject("MenuTorchLight");
            var torchLight = torchLightGo.AddComponent<Light>();
            torchLight.type = LightType.Point;
            torchLight.color = new Color(1.0f, 0.56f, 0.22f);
            torchLight.intensity = 4.2f;
            torchLight.range = 10.5f;
            torchLight.shadows = LightShadows.Soft;
            torchLight.shadowStrength = 0.65f;
            torchLightGo.transform.position = new Vector3(2.85f, 1.78f, 0.55f);
            torchLightGo.AddComponent<UniversalAdditionalLightData>();

            // Distant background torch accent inside the stone arch for visual depth
            var bgTorchGo = new GameObject("BgArchTorchLight");
            var bgTorch = bgTorchGo.AddComponent<Light>();
            bgTorch.type = LightType.Point;
            bgTorch.color = new Color(1.0f, 0.48f, 0.18f);
            bgTorch.intensity = 6.5f;
            bgTorch.range = 14f;
            bgTorch.shadows = LightShadows.None;
            bgTorchGo.transform.position = new Vector3(-2.4f, 2.2f, 8.8f);
            bgTorchGo.AddComponent<UniversalAdditionalLightData>();

            // URP Volume for crisp night grading, glowy torch/orb bloom, and subtle vignette
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightVolumePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, NightVolumePath);
            }
            profile.components.Clear();

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(0.28f);
            colorAdj.contrast.Override(18f);
            colorAdj.saturation.Override(-14f);
            colorAdj.colorFilter.Override(new Color(0.88f, 0.93f, 1.0f));

            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(-14f);
            wb.tint.Override(3f);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.68f);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.32f);
            vig.smoothness.Override(0.50f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volGo = new GameObject("NightMenu_GlobalVolume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        private static void BuildNightBackdrop(Transform parent)
        {
            var groundMat = GetOrCreateMat(MatDir + "/Mat_Nordic_NightGround.mat", new Color(0.14f, 0.16f, 0.20f), 0.14f);
            var stoneMat = GetOrCreateMat(MatDir + "/Mat_Nordic_NightStone.mat", new Color(0.20f, 0.22f, 0.26f), 0.22f);

            // Wide ground base
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "NightGround";
            floor.transform.SetParent(parent);
            floor.transform.position = new Vector3(0f, -0.5f, 18f);
            floor.transform.localScale = new Vector3(180f, 1f, 180f);
            floor.GetComponent<Renderer>().sharedMaterial = groundMat;

            // Smooth wide circular stone courtyard beneath mage (avoids sharp diagonal edge)
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            slab.name = "HeroCourtyardSlab";
            slab.transform.SetParent(parent);
            slab.transform.position = new Vector3(1.25f, -0.04f, 0.2f);
            slab.transform.localScale = new Vector3(22f, 0.06f, 22f);
            slab.GetComponent<Renderer>().sharedMaterial = stoneMat;

            // Dramatic ruined Arch framing the night sky behind-left of the mage
            SpawnGrounded(DungeonDir + "/Arch_A.prefab", parent, new Vector3(-2.1f, 0f, 9.2f), 14f, 5.2f);

            // Stone pillars flanking the mage and torch
            SpawnGrounded(DungeonDir + "/Pillar_A.prefab", parent, new Vector3(3.1f, 0f, 1.0f), -18f, 3.6f);
            SpawnGrounded(DungeonDir + "/Pillar_B.prefab", parent, new Vector3(-4.2f, 0f, 5.8f), 28f, 3.2f);
            var torchObj = SpawnGrounded(DungeonDir + "/Torch_A.prefab", parent, new Vector3(2.85f, 0f, 0.55f), 0f, 1.95f);

            // Realistic particle flame seated right inside the Torch_A brazier bowl
            Vector3 flamePos = new Vector3(2.85f, 1.62f, 0.55f);
            if (torchObj != null)
            {
                var tRends = torchObj.GetComponentsInChildren<Renderer>();
                if (tRends.Length > 0)
                {
                    Bounds tb = tRends[0].bounds;
                    for (int i = 1; i < tRends.Length; i++) tb.Encapsulate(tRends[i].bounds);
                    flamePos = new Vector3(tb.center.x, tb.max.y - 0.14f, tb.center.z);
                }
            }
            var torchLightGo = GameObject.Find("MenuTorchLight");
            if (torchLightGo != null) torchLightGo.transform.position = flamePos + Vector3.up * 0.22f;
            CreateTorchFlameParticles(parent, flamePos, "TorchFlameParticles");

            // Low ruined walls receding left/right
            var w1 = SpawnGrounded(CastleDir + "/Wall.prefab", parent, new Vector3(-6.2f, 0f, 11.2f), 16f, 2.5f);
            if (w1 != null) w1.transform.localScale = Vector3.Scale(w1.transform.localScale, new Vector3(1.8f, 1f, 1f));
            var w2 = SpawnGrounded(CastleDir + "/Wall.prefab", parent, new Vector3(5.6f, 0f, 9.8f), -22f, 2.5f);
            if (w2 != null) w2.transform.localScale = Vector3.Scale(w2.transform.localScale, new Vector3(1.8f, 1f, 1f));

            // Distant castle tower silhouette in the night mist
            SpawnGrounded(CastleDir + "/Tower A.prefab", parent, new Vector3(-11.5f, 0f, 28f), 25f, 15f);
            SpawnGrounded(CastleDir + "/Tower B.prefab", parent, new Vector3(13.5f, 0f, 30f), -35f, 14f);

            // Nordic fir trees framing both sides
            string[] firs = { "Fir_01.prefab", "Fir_02.prefab", "Fir_03.prefab", "Fir_04.prefab", "Fir_05.prefab" };
            (Vector3 pos, float h, float rot)[] treePlacements =
            {
                (new Vector3(-7.8f, 0f, 14.5f), 11f, 12f),
                (new Vector3(-5.0f, 0f, 19.5f), 13.5f, 84f),
                (new Vector3(0.4f, 0f, 22.0f), 10.5f, 145f),
                (new Vector3(6.4f, 0f, 15.0f), 12f, 210f),
                (new Vector3(9.2f, 0f, 19.5f), 14f, 52f),
                (new Vector3(-13.5f, 0f, 17.5f), 13f, 300f),
                (new Vector3(12.2f, 0f, 13.5f), 11.5f, 118f),
            };
            for (int i = 0; i < treePlacements.Length; i++)
            {
                var tp = treePlacements[i];
                SpawnGrounded(NatureDir + "/" + firs[i % firs.Length], parent, tp.pos, tp.rot, tp.h);
            }

            // Cliffs framing the distant mountain horizon
            SpawnGrounded(NatureDir + "/Cliff_01.prefab", parent, new Vector3(-28f, -2f, 54f), 20f, 28f);
            SpawnGrounded(NatureDir + "/Cliff_02.prefab", parent, new Vector3(2f, -2f, 64f), 160f, 32f);
            SpawnGrounded(NatureDir + "/Cliff_03.prefab", parent, new Vector3(32f, -2f, 52f), -30f, 26f);

            // Foreground/midground rocks
            SpawnGrounded(NatureDir + "/Rock_Big_01.prefab", parent, new Vector3(4.6f, -0.15f, 4.2f), 40f, 1.8f);
            SpawnGrounded(NatureDir + "/Rock_Medium_02.prefab", parent, new Vector3(-2.6f, -0.05f, 4.6f), 120f, 0.9f);
        }

        private static void SpawnShowcaseMage(Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MagePrefabPath);
            if (prefab == null)
            {
                Debug.LogError("Mage prefab not found at " + MagePrefabPath);
                return;
            }

            var mage = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            mage.name = "MenuMageShowcase";
            // Stand on the RIGHT side, turned heroically in 3/4 view toward the camera & left buttons
            mage.transform.position = new Vector3(1.22f, 0.02f, 0.10f);
            mage.transform.rotation = Quaternion.Euler(0f, 206f, 0f);
            mage.transform.localScale = Vector3.one * 1.02f;

            var anim = mage.GetComponent<Animator>();
            if (anim == null) anim = mage.AddComponent<Animator>();
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(MageAnimatorPath);
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.enabled = true;

            // Add heavy cloth physics so robe & sleeves breathe gently in the night breeze
            var cloth = mage.AddComponent<MageClothPhysics>();
            var soCloth = new SerializedObject(cloth);
            soCloth.FindProperty("animator").objectReferenceValue = anim;
            soCloth.FindProperty("windStrength").floatValue = 0.28f;
            soCloth.ApplyModifiedProperties();

            // Glowing soft-particle arcane wisp hovering above the mage's casting hand
            var orbGo = new GameObject("ArcaneShowcaseOrb");
            orbGo.transform.SetParent(mage.transform, false);
            orbGo.transform.localPosition = new Vector3(-0.36f, 1.38f, 0.44f);
            CreateArcaneWispParticles(orbGo.transform);

            var orbLightGo = new GameObject("ArcaneOrbLight");
            orbLightGo.transform.SetParent(orbGo.transform, false);
            orbLightGo.transform.localPosition = Vector3.zero;
            var orbLight = orbLightGo.AddComponent<Light>();
            orbLight.type = LightType.Point;
            orbLight.color = new Color(0.42f, 0.78f, 1.0f);
            orbLight.intensity = 1.9f;
            orbLight.range = 4.6f;
            orbLight.shadows = LightShadows.None;
            orbLightGo.AddComponent<UniversalAdditionalLightData>();

            var pose = mage.AddComponent<MainMenuMagePose>();
            var soPose = new SerializedObject(pose);
            soPose.FindProperty("animator").objectReferenceValue = anim;
            soPose.FindProperty("arcaneOrb").objectReferenceValue = orbGo.transform;
            soPose.FindProperty("arcaneLight").objectReferenceValue = orbLight;
            soPose.FindProperty("orbBaseIntensity").floatValue = 1.9f;
            soPose.ApplyModifiedProperties();
        }

        private static void CreateArcaneWispParticles(Transform parent)
        {
            var go = new GameObject("WispParticles");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 2f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.45f, 0.85f, 1.0f, 0.85f),
                new Color(0.25f, 0.52f, 1.0f, 0.65f));
            main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var emission = ps.emission;
            emission.rateOverTime = 24f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.055f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.5f), new Keyframe(0.4f, 1f), new Keyframe(1f, 0f)));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var softMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Mat_SoftParticle.mat");
            if (softMat != null) renderer.sharedMaterial = softMat;
            ps.Play();
        }

        private static void CreateTorchFlameParticles(Transform parent, Vector3 pos, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 2f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.86f, 0.42f, 0.92f),
                new Color(1.0f, 0.38f, 0.08f, 0.78f));
            main.maxParticles = 45;
            main.gravityModifier = -0.35f;

            var emission = ps.emission;
            emission.rateOverTime = 36f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 0.07f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.7f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0.1f)));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var softMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Mat_SoftParticle.mat");
            if (softMat != null) renderer.sharedMaterial = softMat;
            ps.Play();
        }

        private static void CreateNightAmbienceParticles(Transform parent)
        {
            var go = new GameObject("NightArcaneDust");
            go.transform.SetParent(parent);
            go.transform.position = new Vector3(0.4f, 0.8f, 2.2f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 8f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.startColor = new Color(0.55f, 0.80f, 1.0f, 0.65f);
            main.maxParticles = 60;
            main.gravityModifier = -0.02f;

            var emission = ps.emission;
            emission.rateOverTime = 8f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(7f, 3.2f, 5f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var softMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Mat_SoftParticle.mat");
            if (softMat != null) renderer.sharedMaterial = softMat;
            ps.Play();
        }

        private static void ConfigureBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(ArenaScenePath, true)
            };
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static GameObject SpawnGrounded(string prefabPath, Transform parent, Vector3 pos, float rotY, float targetHeight)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return null;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);

            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length > 0 && targetHeight > 0f)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                if (b.size.y > 0.01f)
                {
                    float scaleFactor = targetHeight / b.size.y;
                    go.transform.localScale *= scaleFactor;
                }
                b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                go.transform.position += new Vector3(0f, pos.y - b.min.y, 0f);
            }
            return go;
        }

        private static Material GetOrCreateMat(string path, Color baseColor, float smoothness)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateEmissiveMat(string path, Color baseColor, Color emissionColor)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", baseColor);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
