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
                        EditorUtility.SetDirty(anim);
                    }
                }
            }

            foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = r.gameObject.name;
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
