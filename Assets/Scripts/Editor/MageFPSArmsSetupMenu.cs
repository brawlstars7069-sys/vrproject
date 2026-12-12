using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.Magic;
using MageArena.Movement;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    public static class MageFPSArmsSetupMenu
    {
        private const string ModelPath = "Assets/Models/Mage/MageFPSArms.fbx";
        private const string TexDir = "Assets/Models/Mage/FPSArmsTextures";
        private const string MatDir = "Assets/Models/Mage/Materials";
        private const string HandsMatPath = MatDir + "/Mat_FPS_Hands.mat";
        private const string RobeMatPath = MatDir + "/Mat_Mage_Robe.mat";
        private const string PrefabDir = "Assets/Prefabs";
        private const string PrefabPath = PrefabDir + "/MageFPSArms.prefab";

        [MenuItem("MageArena/Setup FPS Hands + Sleeves Model")]
        public static void SetupFPSArms()
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(PrefabDir);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // 1. Mark normal map properly
            var normImp = AssetImporter.GetAtPath(TexDir + "/FPSHands_Normal.png") as TextureImporter;
            if (normImp != null && normImp.textureType != TextureImporterType.NormalMap)
            {
                normImp.textureType = TextureImporterType.NormalMap;
                normImp.SaveAndReimport();
            }

            // 2. Create realistic URP/Lit skin material for FPS hands
            var handsMat = CreateOrUpdateHandsMaterial();
            var robeMat = AssetDatabase.LoadAssetAtPath<Material>(RobeMatPath);
            if (robeMat != null)
            {
                robeMat.SetFloat("_Cull", 0f); // Double-sided so inside of bell sleeves looks solid in FPS view!
                EditorUtility.SetDirty(robeMat);
            }

            // 3. Configure MageFPSArms.fbx as Generic Rig with clean material remapping
            var imp = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (imp == null)
            {
                Debug.LogError("MageFPSArms.fbx not found at " + ModelPath);
                return;
            }

            imp.animationType = ModelImporterAnimationType.Generic;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.globalScale = 1.0f;
            imp.importNormals = ModelImporterNormals.Import;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;

            if (handsMat != null)
            {
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_FPS_Hands"), handsMat);
            }
            if (robeMat != null)
            {
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_Mage_Robe"), robeMat);
            }

            imp.SaveAndReimport();

            // 4. Create ready-to-use Prefab (updateWhenOffscreen = true, ShadowsOff for FPS viewmodel)
            var fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (fbxPrefab == null)
            {
                Debug.LogError("Could not load MageFPSArms FBX asset.");
                return;
            }

            var temp = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
            temp.name = "MageFPSArms";
            temp.transform.position = Vector3.zero;
            temp.transform.rotation = Quaternion.identity;
            temp.transform.localScale = Vector3.one;

            var smrs = temp.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            int totalBones = 0;
            foreach (var smr in smrs)
            {
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = ShadowCastingMode.Off;
                smr.receiveShadows = true;
                if (smr.bones != null && smr.bones.Length > totalBones) totalBones = smr.bones.Length;
            }

            var anim = temp.GetComponent<Animator>();
            if (anim != null)
            {
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.applyRootMotion = false;
            }

            PrefabUtility.SaveAsPrefabAsset(temp, PrefabPath);
            Object.DestroyImmediate(temp);
            AssetDatabase.SaveAssets();

            Debug.Log($"MageFPSArms ready! Prefab={PrefabPath}, SkinnedMeshes={smrs.Length}, MaxBones={totalBones}");
        }

        [MenuItem("MageArena/Attach FPS Arms to Player")]
        public static void AttachFpsArmsToPlayer()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/NordicArenaScene.unity", OpenSceneMode.Single);
            var player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogError("Player not found in NordicArenaScene.");
                return;
            }

            var movement = player.GetComponent<MageMovementController>();
            var caster = player.GetComponent<SpellCasterController>();
            var visualSync = player.GetComponentInChildren<MageVisualSync>(true);
            var mainCam = player.GetComponentInChildren<Camera>(true);
            if (mainCam == null)
            {
                Debug.LogError("Main Camera not found under Player.");
                return;
            }

            int vmLayer = LayerMask.NameToLayer("Viewmodel");
            if (vmLayer < 0)
            {
                Debug.LogError("Layer 'Viewmodel' is missing! Add it first.");
                return;
            }

            // Clean up any previous Viewmodel setup
            var oldArms = mainCam.transform.Find("MageFPSArms");
            if (oldArms != null) Object.DestroyImmediate(oldArms.gameObject);
            var oldVmCam = mainCam.transform.Find("ViewmodelCamera");
            if (oldVmCam != null) Object.DestroyImmediate(oldVmCam.gameObject);

            // Configure Base Main Camera to exclude Viewmodel layer
            mainCam.cullingMask &= ~(1 << vmLayer);
            var mainCamData = mainCam.GetUniversalAdditionalCameraData();
            mainCamData.renderType = CameraRenderType.Base;
            mainCamData.renderPostProcessing = true;
            mainCamData.cameraStack.RemoveAll(c => c == null || c.name == "ViewmodelCamera");

            // Create URP Overlay Camera for wall-clip-free FPS Viewmodel rendering at fixed 58° FOV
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

            // Instantiate MageFPSArms under Main Camera on Viewmodel layer
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("MageFPSArms prefab missing. Run Setup FPS Hands + Sleeves Model first.");
                return;
            }

            var arms = (GameObject)PrefabUtility.InstantiatePrefab(prefab, mainCam.transform);
            arms.name = "MageFPSArms";
            arms.transform.localPosition = new Vector3(0f, -0.315f, 0.035f);
            arms.transform.localRotation = Quaternion.Euler(3.8f, 0f, 0f);
            arms.transform.localScale = Vector3.one;
            SetLayerRecursively(arms, vmLayer);

            var ctrl = arms.AddComponent<MageFPSArmsController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("movement").objectReferenceValue = movement;
            so.FindProperty("spellCaster").objectReferenceValue = caster;
            so.FindProperty("visualSync").objectReferenceValue = visualSync;
            so.FindProperty("viewmodelCamera").objectReferenceValue = vmCam;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/NordicArenaScene.unity");
            Debug.Log("MageFPSArms + ViewmodelCamera URP Overlay Stack attached and saved in NordicArenaScene!");
        }

        [MenuItem("MageArena/Diagnostics/FPS Pose - Clear")] public static void FpsPoseClear() => SetFpsPose(null);
        [MenuItem("MageArena/Diagnostics/FPS Pose - MeleeIdle")] public static void FpsPoseMeleeIdle() => SetFpsPose("MeleeIdle");
        [MenuItem("MageArena/Diagnostics/FPS Pose - MeleePunch")] public static void FpsPoseMeleePunch() => SetFpsPose("MeleePunch");
        [MenuItem("MageArena/Diagnostics/FPS Pose - MagicIdleOrbs")] public static void FpsPoseMagicOrbs() => SetFpsPose("MagicIdleOrbs");
        [MenuItem("MageArena/Diagnostics/FPS Pose - Cast1H")] public static void FpsPoseCast1H() => SetFpsPose("Cast1H");
        [MenuItem("MageArena/Diagnostics/FPS Pose - Cast2H")] public static void FpsPoseCast2H() => SetFpsPose("Cast2H");
        [MenuItem("MageArena/Diagnostics/FPS Pose - CastCall")] public static void FpsPoseCastCall() => SetFpsPose("CastCall");
        [MenuItem("MageArena/Diagnostics/FPS Pose - CastChannel")] public static void FpsPoseCastChannel() => SetFpsPose("CastChannel");
        [MenuItem("MageArena/Diagnostics/FPS Pose - SelfCast")] public static void FpsPoseSelfCast() => SetFpsPose("SelfCast");
        [MenuItem("MageArena/Diagnostics/FPS Pose - Slide")] public static void FpsPoseSlide() => SetFpsPose("Slide");
        [MenuItem("MageArena/Diagnostics/FPS Pose - Sprint")] public static void FpsPoseSprint() => SetFpsPose("Sprint");
        [MenuItem("MageArena/Diagnostics/FPS Pose - Mantle")] public static void FpsPoseMantle() => SetFpsPose("Mantle");

        private static void SetFpsPose(string pose)
        {
            var ctrl = Object.FindAnyObjectByType<MageFPSArmsController>();
            if (ctrl != null) ctrl.SetDebugFpsPose(pose);
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
            {
                SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
            }
        }

        [MenuItem("MageArena/Diagnostics/Log FPS Arms Bone Axes")]
        public static void LogBoneAxes()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;

            string[] names =
            {
                "root", "upper_arm.L", "forearm.L", "forearm_twist.L", "hand.L",
                "thumb_01.L", "index_01.L", "index_02.L", "pinky_01.L", "sleeve_mid.L",
                "upper_arm.R", "forearm.R", "forearm_twist.R", "hand.R", "thumb_01.R", "index_01.R"
            };
            foreach (string n in names)
            {
                Transform t = FindChildRecursive(go.transform, n);
                if (t == null) continue;
                Debug.Log($"AXIS {n,-16} pos=({t.position.x:F2},{t.position.y:F2},{t.position.z:F2}) | +X=({t.right.x:F2},{t.right.y:F2},{t.right.z:F2}) | +Y=({t.up.x:F2},{t.up.y:F2},{t.up.z:F2}) | +Z=({t.forward.x:F2},{t.forward.y:F2},{t.forward.z:F2})");
            }
            Object.DestroyImmediate(go);
        }

        [MenuItem("MageArena/Diagnostics/Spawn FPS Arms Preview")]
        public static void SpawnPreview()
        {
            RemovePreview();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError("Run Setup FPS Hands + Sleeves Model first.");
                return;
            }

            var root = new GameObject("_FPSArmsPreview");
            root.transform.position = new Vector3(0f, 3.0f, 0f);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;

            // Add a soft neutral studio light so we can inspect skin, cuff trim, and anti-clipping clearly
            var lightGo = new GameObject("PreviewLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0.4f, 1.0f, 1.2f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = Color.white;
            l.intensity = 3.2f;
            l.range = 6f;

            // Also spawn a posed copy (arms raised in FPS spellcasting readiness) slightly to the side!
            var posed = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            posed.name = "MageFPSArms_PosedTest";
            posed.transform.localPosition = new Vector3(0f, -0.55f, 0f);

            PoseArmForFpsTest(posed.transform, ".L", +1f);
            PoseArmForFpsTest(posed.transform, ".R", -1f);

            Debug.Log("Spawned _FPSArmsPreview (T-pose + FPS posed rig test).");
        }

        [MenuItem("MageArena/Diagnostics/Remove FPS Arms Preview")]
        public static void RemovePreview()
        {
            var old = GameObject.Find("_FPSArmsPreview");
            if (old != null) Object.DestroyImmediate(old);
        }

        private static void PoseArmForFpsTest(Transform root, string side, float sign)
        {
            Transform ua = FindChildRecursive(root, "upper_arm" + side);
            Transform fa = FindChildRecursive(root, "forearm" + side);
            Transform hand = FindChildRecursive(root, "hand" + side);
            Transform thumb1 = FindChildRecursive(root, "thumb_01" + side);
            Transform idx1 = FindChildRecursive(root, "index_01" + side);
            Transform mid1 = FindChildRecursive(root, "middle_01" + side);
            Transform ring1 = FindChildRecursive(root, "ring_01" + side);
            Transform pnk1 = FindChildRecursive(root, "pinky_01" + side);

            // Bring arms forward into classic FPS ready stance to verify wrist attachment & sleeve bending!
            if (ua != null) ua.Rotate(Vector3.up, sign * 58f, Space.World);
            if (ua != null) ua.Rotate(Vector3.forward, sign * -22f, Space.World);
            if (fa != null) fa.Rotate(Vector3.up, sign * 28f, Space.World);
            if (fa != null) fa.Rotate(Vector3.right, -18f, Space.World);
            if (hand != null) hand.Rotate(Vector3.forward, sign * 20f, Space.World);
            if (idx1 != null) idx1.localRotation *= Quaternion.Euler(0f, 0f, -18f);
            if (mid1 != null) mid1.localRotation *= Quaternion.Euler(0f, 0f, -24f);
            if (ring1 != null) ring1.localRotation *= Quaternion.Euler(0f, 0f, -30f);
            if (pnk1 != null) pnk1.localRotation *= Quaternion.Euler(0f, 0f, -35f);
            if (thumb1 != null) thumb1.localRotation *= Quaternion.Euler(12f, 0f, -10f);
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChildRecursive(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private static Material CreateOrUpdateHandsMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            var mat = AssetDatabase.LoadAssetAtPath<Material>(HandsMatPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, HandsMatPath);
            }
            else
            {
                mat.shader = shader;
            }

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/FPSHands_Color.png");
            var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/FPSHands_Normal.png");
            var metSmoothTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/FPSHands_MetallicSmoothness.png");
            var aoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/FPSHands_AO.png");

            mat.SetColor("_BaseColor", Color.white);
            if (baseTex != null) mat.SetTexture("_BaseMap", baseTex);
            if (normTex != null)
            {
                mat.SetTexture("_BumpMap", normTex);
                mat.SetFloat("_BumpScale", 0.85f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (metSmoothTex != null)
            {
                mat.SetTexture("_MetallicGlossMap", metSmoothTex);
                mat.SetFloat("_Smoothness", 1.0f);
                mat.SetFloat("_Metallic", 1.0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else
            {
                mat.SetFloat("_Metallic", 0.0f);
                mat.SetFloat("_Smoothness", 0.28f);
            }
            if (aoTex != null)
            {
                mat.SetTexture("_OcclusionMap", aoTex);
                mat.SetFloat("_OcclusionStrength", 0.65f);
            }

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
