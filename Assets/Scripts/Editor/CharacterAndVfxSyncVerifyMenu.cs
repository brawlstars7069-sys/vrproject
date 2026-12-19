using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    public static class CharacterAndVfxSyncVerifyMenu
    {
        private const string MatDir = "Assets/Models/Mage/Materials";

        [MenuItem("MageArena/Verify/Capture Playtest Fix Showcase")]
        public static void CapturePlaytestFixesShowcase()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NetworkMagePlayer.prefab");
            var blueRobe = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/CTF/Mat_Mage_Robe_Blue.mat");
            var darkProfile = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>("Assets/Configs/DarkFantasy_VolumeProfile.asset");

            var stage = new GameObject("_TempPlaytestVerifyStage");
            stage.transform.position = new Vector3(0f, 300f, 0f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.SetParent(stage.transform, false);
            floor.transform.localScale = new Vector3(2f, 1f, 2f);

            var volGo = new GameObject("TempDarkVolume");
            volGo.transform.SetParent(stage.transform, false);
            var vol = volGo.AddComponent<UnityEngine.Rendering.Volume>();
            vol.isGlobal = true;
            vol.priority = 500f;
            vol.sharedProfile = darkProfile;

            var sunGo = new GameObject("TempSun");
            sunGo.transform.SetParent(stage.transform, false);
            sunGo.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.0f;
            sun.color = new Color(0.88f, 0.90f, 1.0f);

            var redFront = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            redFront.transform.SetParent(stage.transform, false);
            redFront.transform.localPosition = new Vector3(-1.35f, 0f, 0f);
            redFront.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var redBack = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            redBack.transform.SetParent(stage.transform, false);
            redBack.transform.localPosition = new Vector3(0f, 0f, 0.25f);
            redBack.transform.localRotation = Quaternion.Euler(0f, 20f, 0f);

            var blueFront = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            blueFront.transform.SetParent(stage.transform, false);
            blueFront.transform.localPosition = new Vector3(1.35f, 0f, 0f);
            blueFront.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // Apply exact runtime SetTeamRobeBlue rule (excluding Trousers!)
            foreach (var r in blueFront.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && !mats[i].name.Contains("Trousers") && !r.gameObject.name.Contains("Trousers") &&
                        (mats[i].name.Contains("Robe") || mats[i].name.Contains("Mage") || mats[i].name.Contains("Sleeve")))
                    {
                        mats[i] = blueRobe;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }

            foreach (var c in stage.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (var r in stage.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name.Contains("FPS") || r.gameObject.name.Contains("Arms") || r.gameObject.name.Contains("Hands"))
                    r.enabled = false;
            }

            var camGo = new GameObject("TempVerifyCam");
            camGo.transform.SetParent(stage.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.11f, 0.13f, 0.17f, 1f);
            cam.fieldOfView = 36f;
            var urp = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.volumeLayerMask = ~0;

            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;

            void Snap(string fileName, Vector3 localCamPos, Vector3 localLookTarget)
            {
                camGo.transform.localPosition = localCamPos;
                camGo.transform.LookAt(stage.transform.position + localLookTarget);
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, fileName), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }

            Snap("Verify_Mages_Filter_Legs.png", new Vector3(0f, 1.15f, -4.6f), new Vector3(0f, 0.95f, 0f));
            Snap("Verify_Blue_Legs_Closeup.png", new Vector3(1.35f, 0.48f, -1.65f), new Vector3(1.35f, 0.35f, 0f));

            redFront.SetActive(false); redBack.SetActive(false); blueFront.SetActive(false);
            var shockPref = Resources.Load<GameObject>("VFX/Spells/VFX_Shock_133_ThermalBurst");
            var meleePref = Resources.Load<GameObject>("VFX/Spells/VFX_Melee_HitSurface");
            var sInst = Object.Instantiate(shockPref, stage.transform.position + new Vector3(-1.4f, 0.9f, 0f), Quaternion.identity, stage.transform);
            var mInst = Object.Instantiate(meleePref, stage.transform.position + new Vector3(1.8f, 0.9f, 0f), Quaternion.identity, stage.transform);
            foreach (var ps in sInst.GetComponentsInChildren<ParticleSystem>(true)) ps.Simulate(0.16f, true, true);
            foreach (var ps in mInst.GetComponentsInChildren<ParticleSystem>(true)) ps.Simulate(0.12f, true, true);

            Snap("Verify_VFX_133_Melee.png", new Vector3(0.2f, 2.2f, -5.8f), new Vector3(0.2f, 0.9f, 0f));

            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(stage);
            Debug.Log("[MageArena] Captured 3 playtest-fix verification screenshots!");
        }

        [MenuItem("MageArena/Run Full Overhaul Pipeline (Materials + Animator + VFX + Prefab Sync)")]
        public static void RunFullOverhaulPipeline()
        {
            // 1. Calibrate matte dark-fantasy character materials + pitch-black HoodVoid & remap FBXs
            MageAnimatorFullSetupMenu.SetupMatteStylizedMaterials();

            // 2. Rebuild 3P Animator Controller (2D Directional + Custom Blender Mantle Climb + Jump/Fall Blend)
            MageAnimatorFullSetupMenu.SetupFullAnimations();

            // 3. Build complete 19-spell multi-layer ParticleSystem VFX suite & wire all Spell_*.asset files
            SpellVfxSuiteBuilderMenu.BuildFullSpellVfxSuite();

            // 4. Sync updated materials & Animator onto NetworkMagePlayer.prefab, MageFPSArms.prefab & all playable scenes!
            SyncPrefabsAndActiveScene();

            Debug.Log("=== FULL CHARACTER, ANIMATION & VFX OVERHAUL PIPELINE COMPLETE! ===");
        }

        private static void SyncPrefabsAndActiveScene()
        {
            var ctrl       = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/MageAnimator.controller");
            var robeMat    = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_Robe.mat");
            var hoodMat    = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_HoodVoid.mat");
            var trouserMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_Trousers.mat");
            var handsMat   = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_FPS_Hands.mat");

            // Ensure MageFPSArms.prefab is refreshed directly from updated MageFPSArms.fbx (preserving sculpted sleeves!)
            const string fpsPrefabPath = "Assets/Prefabs/MageFPSArms.prefab";
            var fpsFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Mage/MageFPSArms.fbx");
            if (fpsFbx != null)
            {
                var temp = (GameObject)PrefabUtility.InstantiatePrefab(fpsFbx);
                temp.name = "MageFPSArms";
                ApplyMageMaterialsAndAnim(temp, null, robeMat, hoodMat, trouserMat, handsMat);
                foreach (var smr in temp.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    smr.updateWhenOffscreen = true;
                    smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    smr.receiveShadows = true;
                }
                var anim = temp.GetComponent<Animator>();
                if (anim != null) { anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.applyRootMotion = false; }
                PrefabUtility.SaveAsPrefabAsset(temp, fpsPrefabPath);
                Object.DestroyImmediate(temp);
            }

            // Sync NetworkMagePlayer.prefab
            const string netPrefabPath = "Assets/Prefabs/NetworkMagePlayer.prefab";
            if (File.Exists(netPrefabPath))
            {
                using (var edit = new PrefabUtility.EditPrefabContentsScope(netPrefabPath))
                {
                    ApplyMageMaterialsAndAnim(edit.prefabContentsRoot, ctrl, robeMat, hoodMat, trouserMat, handsMat);
                    if (edit.prefabContentsRoot.GetComponent<MageArena.Audio.MageFootstepAudio>() == null)
                    {
                        edit.prefabContentsRoot.AddComponent<MageArena.Audio.MageFootstepAudio>();
                    }
                }
            }

            // Sync active scene Player
            var player = GameObject.Find("Player");
            if (player != null)
            {
                ApplyMageMaterialsAndAnim(player, ctrl, robeMat, hoodMat, trouserMat, handsMat);
                if (player.GetComponent<MageArena.Audio.MageFootstepAudio>() == null)
                {
                    player.AddComponent<MageArena.Audio.MageFootstepAudio>();
                }
                EditorUtility.SetDirty(player);
            }

            AssetDatabase.SaveAssets();
            var activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isDirty)
            {
                EditorSceneManager.SaveScene(activeScene);
            }
        }

        private static void ApplyMageMaterialsAndAnim(
            GameObject root, RuntimeAnimatorController ctrl,
            Material robeMat, Material hoodMat, Material trouserMat, Material handsMat)
        {
            if (ctrl != null)
            {
                foreach (var anim in root.GetComponentsInChildren<Animator>(true))
                {
                    if ((anim.gameObject.name.Contains("MageVisual") || anim.gameObject.name.Contains("Mage"))
                        && !anim.gameObject.name.Contains("FPSArms"))
                    {
                        anim.runtimeAnimatorController = ctrl;
                        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                        anim.applyRootMotion = false;
                        EditorUtility.SetDirty(anim);
                    }
                }
            }

            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = r.gameObject.name;
                r.updateWhenOffscreen = true;
                if (n.Contains("Mage robe") && robeMat != null && hoodMat != null)
                {
                    r.sharedMaterials = new[] { robeMat, hoodMat };
                    EditorUtility.SetDirty(r);
                }
                else if (n.Contains("Trousers") && trouserMat != null)
                {
                    r.sharedMaterials = new[] { trouserMat };
                    EditorUtility.SetDirty(r);
                }
                else if (n.Contains("FPS_MageSleeves") && robeMat != null)
                {
                    r.sharedMaterials = new[] { robeMat };
                    EditorUtility.SetDirty(r);
                }
                else if (n.Contains("FPS_Hands") && handsMat != null)
                {
                    r.sharedMaterials = new[] { handsMat };
                    EditorUtility.SetDirty(r);
                }
            }
        }

        [MenuItem("MageArena/Sync Footstep Audio Defaults")]
        public static void SyncFootstepAudioDefaults()
        {
            const string netPrefabPath = "Assets/Prefabs/NetworkMagePlayer.prefab";
            if (File.Exists(netPrefabPath))
            {
                using (var edit = new PrefabUtility.EditPrefabContentsScope(netPrefabPath))
                {
                    var fs = edit.prefabContentsRoot.GetComponent<MageArena.Audio.MageFootstepAudio>();
                    if (fs == null) fs = edit.prefabContentsRoot.AddComponent<MageArena.Audio.MageFootstepAudio>();
                    ApplyFootstepDefaults(fs);
                }
            }

            foreach (var fs in Object.FindObjectsByType<MageArena.Audio.MageFootstepAudio>(FindObjectsInactive.Include))
            {
                ApplyFootstepDefaults(fs);
            }

            AssetDatabase.SaveAssets();
            var activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isDirty)
            {
                EditorSceneManager.SaveScene(activeScene);
            }
            Debug.Log("Synced MageFootstepAudio cadence & volume defaults across prefab and active scene!");
        }

        private static void ApplyFootstepDefaults(MageArena.Audio.MageFootstepAudio fs)
        {
            if (fs == null) return;
            var so = new SerializedObject(fs);
            so.FindProperty("walkStrideDist").floatValue = 2.85f;
            so.FindProperty("sprintStrideDist").floatValue = 3.15f;
            so.FindProperty("crouchStrideDist").floatValue = 2.40f;
            so.FindProperty("walkVolume").floatValue = 0.16f;
            so.FindProperty("sprintVolume").floatValue = 0.25f;
            so.FindProperty("crouchVolume").floatValue = 0.09f;
            so.FindProperty("landVolume").floatValue = 0.24f;
            so.FindProperty("slideVolume").floatValue = 0.18f;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fs);
        }

        [MenuItem("MageArena/Capture Overhaul Verification Screenshots")]
        public static void CaptureVerificationScreenshots()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var camGo = new GameObject("__OverhaulVerifyCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.11f, 0.13f, 0.16f, 1f);
            cam.fieldOfView = 34f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;

            var keyLightGo = new GameObject("__OverhaulVerifyLight");
            var keyLight = keyLightGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.intensity = 1.6f;
            keyLight.color = new Color(1f, 0.96f, 0.90f);
            keyLightGo.transform.rotation = Quaternion.Euler(35f, -35f, 0f);

            var magePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Mage/Mage.fbx");
            var robeMat    = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_Robe.mat");
            var blueMat    = Resources.Load<Material>("CTF/Mat_Mage_Robe_Blue");
            var hoodMat    = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_HoodVoid.mat");
            var trouserMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_Trousers.mat");

            Vector3 stageOrigin = new Vector3(0f, 350f, 0f);
            GameObject stageRoot = new GameObject("__OverhaulStage");
            stageRoot.transform.position = stageOrigin;

            try
            {
                // 1. 3rd-Person Mage Front & 3/4 (Red & Blue side by side via wrapper empties so SampleAnimation preserves spacing!)
                if (magePrefab != null)
                {
                    var wrapRed = new GameObject("WrapRed");
                    wrapRed.transform.SetParent(stageRoot.transform, false);
                    wrapRed.transform.localPosition = new Vector3(-0.72f, 0f, 0f);
                    wrapRed.transform.localRotation = Quaternion.Euler(0f, 162f, 0f);
                    var mageRed = (GameObject)PrefabUtility.InstantiatePrefab(magePrefab, wrapRed.transform);
                    ApplyMageMaterialsAndAnim(mageRed, null, robeMat, hoodMat, trouserMat, null);

                    var wrapBlue = new GameObject("WrapBlue");
                    wrapBlue.transform.SetParent(stageRoot.transform, false);
                    wrapBlue.transform.localPosition = new Vector3(0.72f, 0f, 0f);
                    wrapBlue.transform.localRotation = Quaternion.Euler(0f, -158f, 0f);
                    var mageBlue = (GameObject)PrefabUtility.InstantiatePrefab(magePrefab, wrapBlue.transform);
                    ApplyMageMaterialsAndAnim(mageBlue, null, blueMat != null ? blueMat : robeMat, hoodMat, trouserMat, null);

                    AnimationClip idle = LoadFirstClip("Assets/Kevin Iglesias/Human Animations/Animations/Male/Idles/HumanM@Idle01.fbx");
                    if (idle != null)
                    {
                        idle.SampleAnimation(mageRed, 0.2f);
                        idle.SampleAnimation(mageBlue, 0.6f);
                    }

                    cam.transform.position = stageOrigin + new Vector3(0f, 1.12f, -3.55f);
                    cam.transform.LookAt(stageOrigin + new Vector3(0f, 1.02f, 0f));
                    RenderCamToPng(cam, $"{outDir}/Verify_01_Mage3P_RedBlue_Idle.png", 1280, 720);

                    // 2. Close-up of Hood Void + Matte Robe texture!
                    cam.transform.position = stageOrigin + new Vector3(-0.72f, 1.66f, -1.02f);
                    cam.transform.LookAt(stageOrigin + new Vector3(-0.72f, 1.63f, 0f));
                    RenderCamToPng(cam, $"{outDir}/Verify_02_Mage3P_HoodVoid_Close.png", 1024, 768);

                    // 3. Mantle Climb mid-pull-up & crest frames!
                    AnimationClip climb = LoadFirstClip("Assets/Animations/Mage_Mantle_Climb.fbx");
                    if (climb != null)
                    {
                        climb.SampleAnimation(mageRed, climb.length * 0.43f);
                        climb.SampleAnimation(mageBlue, climb.length * 0.65f);
                        wrapRed.transform.localRotation = Quaternion.Euler(0f, 118f, 0f);
                        wrapBlue.transform.localRotation = Quaternion.Euler(0f, 128f, 0f);
                        cam.transform.position = stageOrigin + new Vector3(0f, 1.15f, -3.65f);
                        cam.transform.LookAt(stageOrigin + new Vector3(0f, 1.05f, 0f));
                        RenderCamToPng(cam, $"{outDir}/Verify_03_Mage3P_MantleClimb.png", 1280, 720);
                    }
                    else
                    {
                        Debug.LogWarning("Mage_Mantle_Climb.fbx clip was null!");
                    }

                    Object.DestroyImmediate(wrapRed);
                    Object.DestroyImmediate(wrapBlue);
                }

                // 4-6. 1st-Person FPS Arms Showcase (Brand-new Sculpted Wizard Sleeves + Matte Hands + New Cast Anims!)
                var fpsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MageFPSArms.prefab");
                if (fpsPrefab != null)
                {
                    var fpsCamGo = new GameObject("__FpsVerifyCam");
                    fpsCamGo.transform.SetParent(stageRoot.transform, false);
                    fpsCamGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                    var fcam = fpsCamGo.AddComponent<Camera>();
                    fcam.clearFlags = CameraClearFlags.SolidColor;
                    fcam.backgroundColor = new Color(0.10f, 0.12f, 0.15f, 1f);
                    fcam.fieldOfView = 62f;
                    fcam.nearClipPlane = 0.02f;
                    fcam.cullingMask = ~0;

                    var arms = (GameObject)PrefabUtility.InstantiatePrefab(fpsPrefab, fpsCamGo.transform);
                    foreach (var s in arms.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        s.forceMatrixRecalculationPerRender = true;
                        s.updateWhenOffscreen = true;
                    }
                    var ctrlArms = arms.GetComponent<MageFPSArmsController>();
                    if (ctrlArms == null) ctrlArms = arms.AddComponent<MageFPSArmsController>();

                    var awakeMi = typeof(MageFPSArmsController).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    awakeMi?.Invoke(ctrlArms, null);

                    ctrlArms.SetDebugFpsPose("MagicIdleOrbs");
                    RenderCamToPng(fcam, $"{outDir}/Verify_04_FPS_MagicIdle_Sleeves.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("MagicThumbTwitch");
                    RenderCamToPng(fcam, $"{outDir}/Verify_13_FPS_MagicThumbTwitch.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("CastIncinerateClap");
                    RenderCamToPng(fcam, $"{outDir}/Verify_05_FPS_CastIncinerateClap.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("CastHealBlessing");
                    RenderCamToPng(fcam, $"{outDir}/Verify_06_FPS_CastHealBlessing.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("MeleeIdle");
                    RenderCamToPng(fcam, $"{outDir}/Verify_08_FPS_MeleeIdle.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("MeleeJab");
                    RenderCamToPng(fcam, $"{outDir}/Verify_09_FPS_MeleeJab.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("MeleePunch");
                    RenderCamToPng(fcam, $"{outDir}/Verify_10_FPS_MeleeCross.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("MeleeHook");
                    RenderCamToPng(fcam, $"{outDir}/Verify_11_FPS_MeleeHook.png", 1280, 720);

                    ctrlArms.SetDebugFpsPose("FlagCarry");
                    RenderCamToPng(fcam, $"{outDir}/Verify_12_FPS_FlagCarry.png", 1280, 720);

                    Object.DestroyImmediate(fpsCamGo);
                }
            }
            finally
            {
                Object.DestroyImmediate(stageRoot);
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(keyLightGo);
            }

            Debug.Log("Captured verification screenshots cleanly!");
        }

        [MenuItem("MageArena/Capture HUD Verification Screenshot")]
        public static void CaptureHudVerificationScreenshot()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var camGo = new GameObject("__HudVerifyCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.14f, 0.16f, 0.18f, 1f);
            cam.orthographic = true;

            var canvasGo = new GameObject("__HudVerifyCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var hud = canvasGo.AddComponent<MageArena.Magic.MagicHudUI>();
            var t = typeof(MageArena.Magic.MagicHudUI);
            var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            t.GetMethod("LoadHudSprites", bf)?.Invoke(hud, null);
            t.GetMethod("BuildDarkFantasyHud", bf)?.Invoke(hud, null);

            // Populate Storm, Water, Flame orbs + 78% HP + Status + Spell Name for visual inspection
            var icons = (UnityEngine.UI.Image[])t.GetField("_comboOrbIcons", bf)?.GetValue(hud);
            var frames = (UnityEngine.UI.Image[])t.GetField("_comboOrbFrames", bf)?.GetValue(hud);
            var storm = (Sprite)t.GetField("_stormOrbSprite", bf)?.GetValue(hud);
            var water = (Sprite)t.GetField("_waterOrbSprite", bf)?.GetValue(hud);
            var flame = (Sprite)t.GetField("_flameOrbSprite", bf)?.GetValue(hud);
            Sprite[] orbs = { storm, water, flame };
            for (int i = 0; i < 3; i++)
            {
                if (icons != null && icons[i] != null && orbs[i] != null)
                {
                    icons[i].sprite = orbs[i];
                    icons[i].enabled = true;
                }
                if (frames != null && frames[i] != null) frames[i].color = new Color(0.84f, 0.72f, 0.52f, 0.96f);
            }
            var hpFill = (UnityEngine.UI.Image)t.GetField("hpFillImage", bf)?.GetValue(hud);
            if (hpFill != null) hpFill.fillAmount = 0.78f;
            var hpTxt = (UnityEngine.UI.Text)t.GetField("hpText", bf)?.GetValue(hud);
            if (hpTxt != null) hpTxt.text = "78 / 100";
            var stTxt = (UnityEngine.UI.Text)t.GetField("playerStatusText", bf)?.GetValue(hud);
            if (stTxt != null) { stTxt.text = "ГОРЕНИЕ 5/с (3.2с)"; stTxt.color = new Color(1f, 0.45f, 0.25f); }
            var spTxt = (UnityEngine.UI.Text)t.GetField("spellTitleText", bf)?.GetValue(hud);
            if (spTxt != null) spTxt.text = "Поток плазмы";

            try
            {
                RenderCamToPng(cam, $"{outDir}/Verify_HUD_1080p.png", 1920, 1080);
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
                Object.DestroyImmediate(camGo);
            }
            Debug.Log("Captured HUD verification screenshot!");
        }

        [MenuItem("MageArena/Diagnose Audio State")]
        public static void DiagnoseAudioState()
        {
            Debug.Log($"[AUDIO_DIAG] EditorMasterMute={EditorUtility.audioMasterMute} | AudioListener.volume={AudioListener.volume:F2} | AudioListener.pause={AudioListener.pause} | Master={MageArena.UI.GameSettings.Volume:F2} | Effects={MageArena.UI.GameSettings.EffectsVolume:F2} | Ambient={MageArena.UI.GameSettings.AmbientVolume:F2} | Music={MageArena.UI.GameSettings.MusicVolume:F2}");
        }

        [MenuItem("MageArena/Capture 3P Status & 3D Orbs Showcase")]
        public static void CaptureStatusAndOrbsShowcase()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            Vector3 origin = new Vector3(0f, 380f, 0f);
            var root = new GameObject("__StatusOrbStage");
            root.transform.position = origin;

            var camGo = new GameObject("__ShowCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 1f);
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.02f;

            var lightGo = new GameObject("__ShowLight");
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.15f;
            lightGo.transform.rotation = Quaternion.Euler(35f, -35f, 0f);

            try
            {
                // 1. Showcase 3 custom Blender orbs close-up (Storm left, Water center, Flame right)
                string[] orbPaths = { "VFX/Orbs/OrbPrefab_Storm", "VFX/Orbs/OrbPrefab_Water", "VFX/Orbs/OrbPrefab_Flame" };
                var spawnedOrbs = new System.Collections.Generic.List<GameObject>();
                for (int i = 0; i < 3; i++)
                {
                    var p = Resources.Load<GameObject>(orbPaths[i]);
                    if (p == null) continue;
                    var inst = Object.Instantiate(p, root.transform);
                    inst.transform.localPosition = new Vector3((i - 1) * 1.45f, 0f, 0f);
                    inst.transform.localScale = Vector3.one * 0.9f;
                    foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        ps.Simulate(0.35f, true, true);
                    }
                    spawnedOrbs.Add(inst);
                }
                cam.transform.position = origin + new Vector3(0f, 0.25f, -3.6f);
                cam.transform.LookAt(origin);
                RenderCamToPng(cam, $"{outDir}/Verify_Orbs_CloseUp.png", 1280, 720);
                foreach (var o in spawnedOrbs) Object.DestroyImmediate(o);

                // 2. Showcase 3P Mage with Wet, Electrified, Burning Status VFX prefabs side by side!
                var magePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Mage/Mage.fbx");
                var robeMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_Robe.mat");
                var hoodMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_HoodVoid.mat");
                var trouserMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_Mage_Trousers.mat");
                AnimationClip idle = LoadFirstClip("Assets/Kevin Iglesias/Human Animations/Animations/Male/Idles/HumanM@Idle01.fbx");

                string[] statusPaths = { "VFX/Status/VFX_Status_Wet", "VFX/Status/VFX_Status_Electrified", "VFX/Status/VFX_Status_Burning" };
                for (int i = 0; i < 3; i++)
                {
                    var wrap = new GameObject($"MageStatus_{i}");
                    wrap.transform.SetParent(root.transform, false);
                    wrap.transform.localPosition = new Vector3((i - 1) * 1.75f, 0f, 0f);
                    wrap.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    if (magePrefab != null)
                    {
                        var m = (GameObject)PrefabUtility.InstantiatePrefab(magePrefab, wrap.transform);
                        ApplyMageMaterialsAndAnim(m, null, robeMat, hoodMat, trouserMat, null);
                        if (idle != null) idle.SampleAnimation(m, 0.3f + i * 0.2f);
                    }
                    var sp = Resources.Load<GameObject>(statusPaths[i]);
                    if (sp != null)
                    {
                        var vfx = Object.Instantiate(sp, wrap.transform);
                        vfx.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                        var rig = vfx.GetComponent<MageArena.Visuals.StatusLightningArcRig>();
                        if (rig != null)
                        {
                            typeof(MageArena.Visuals.StatusLightningArcRig).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(rig, null);
                            typeof(MageArena.Visuals.StatusLightningArcRig).GetMethod("ReseedArcs", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(rig, null);
                        }
                        foreach (var ps in vfx.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            ps.Simulate(0.6f, true, true);
                        }
                    }
                }
                cam.transform.position = origin + new Vector3(0f, 1.15f, -4.6f);
                cam.transform.LookAt(origin + new Vector3(0f, 1.0f, 0f));
                RenderCamToPng(cam, $"{outDir}/Verify_3P_StatusVFX.png", 1280, 720);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(lightGo);
            }
            Debug.Log("Captured 3P Status VFX & 3D Orbs Showcase!");
        }

        private static AnimationClip LoadFirstClip(string path)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            if (assets == null) return null;
            foreach (var o in assets)
            {
                if (o is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
            }
            return null;
        }

        private static void RenderCamToPng(Camera cam, string filePath, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            File.WriteAllBytes(filePath, tex.EncodeToPNG());
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }
}
