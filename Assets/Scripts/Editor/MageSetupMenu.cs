using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using MageArena.Movement;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    public static class MageSetupMenu
    {
        private const string ModelPath = "Assets/Models/Mage/Mage.fbx";
        private const string TexturesFolder = "Assets/Models/Mage/Textures";
        private const string MaterialsFolder = "Assets/Models/Mage/Materials";
        private const string AnimatorPath = "Assets/Animations/MageAnimator.controller";

        private const string AnimRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Male";

        [MenuItem("MageArena/Diagnose Mage Rig")]
        public static void DiagnoseMageRig()
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) return;
            var hd = importer.humanDescription;
            Debug.Log($"Human bones mapped: {hd.human.Length}, skeleton bones: {hd.skeleton.Length}");
            foreach (var hb in hd.human)
            {
                Debug.Log($"  Human: {hb.humanName} -> {hb.boneName}");
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (prefab != null)
            {
                var anim = prefab.GetComponent<Animator>();
                Debug.Log($"Prefab avatar valid={(anim != null && anim.avatar != null && anim.avatar.isValid)}, isHuman={(anim != null && anim.avatar != null && anim.avatar.isHuman)}");
            }
        }

        [MenuItem("MageArena/Setup Mage Model & Animator")]
        public static void SetupMage()
        {
            Directory.CreateDirectory(TexturesFolder);
            Directory.CreateDirectory(MaterialsFolder);
            Directory.CreateDirectory("Assets/Animations");

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // 1. Mark normal maps properly
            ConfigureNormalMap(TexturesFolder + "/Mage_Robe_Normal.png");
            ConfigureNormalMap(TexturesFolder + "/Mage_Trousers_Normal.png");

            // 2. Create URP Lit materials with extracted textures
            var robeMat = CreateOrUpdateUrpMaterial(
                MaterialsFolder + "/Mat_Mage_Robe.mat",
                TexturesFolder + "/Mage_Robe_BaseColor.png",
                TexturesFolder + "/Mage_Robe_Normal.png",
                0.25f);

            var trousersMat = CreateOrUpdateUrpMaterial(
                MaterialsFolder + "/Mat_Mage_Trousers.mat",
                TexturesFolder + "/Mage_Trousers_BaseColor.png",
                TexturesFolder + "/Mage_Trousers_Normal.png",
                0.2f);

            // 3. Configure FBX Humanoid Rig cleanly (reset avatar first to avoid bone length mismatch)
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("Mage.fbx not found at " + ModelPath);
                return;
            }

            importer.animationType = ModelImporterAnimationType.None;
            importer.SaveAndReimport();

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.globalScale = 1.0f;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

            if (robeMat != null)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material_0.002"), robeMat);
            }
            if (trousersMat != null)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material_0.001"), trousersMat);
            }

            importer.SaveAndReimport();

            // 4. Rebuild Animator Controller with Kevin Iglesias clips
            var idleClip = LoadClip(AnimRoot + "/Idles/HumanM@Idle01.fbx");
            var walkClip = LoadClip(AnimRoot + "/Movement/Walk/HumanM@Walk01_Forward.fbx");
            var runClip = LoadClip(AnimRoot + "/Movement/Run/HumanM@Run01_Forward.fbx");
            var sprintClip = LoadClip(AnimRoot + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx");
            var jumpClip = LoadClip(AnimRoot + "/Movement/Jump/HumanM@Jump01.fbx");
            var fallClip = LoadClip(AnimRoot + "/Movement/Jump/HumanM@Fall01.fbx");

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorPath) != null)
            {
                AssetDatabase.DeleteAsset(AnimatorPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(AnimatorPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsSliding", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsMantling", AnimatorControllerParameterType.Bool);

            var sm = controller.layers[0].stateMachine;

            // Locomotion BlendTree (Idle -> Walk -> Run -> Sprint)
            var locoState = sm.AddState("Locomotion");
            sm.defaultState = locoState;

            var blendTree = new BlendTree
            {
                name = "LocomotionBlend",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(blendTree, controller);

            if (idleClip != null) blendTree.AddChild(idleClip, 0.0f);
            if (walkClip != null) blendTree.AddChild(walkClip, 3.8f);
            if (runClip != null) blendTree.AddChild(runClip, 6.5f);
            if (sprintClip != null) blendTree.AddChild(sprintClip, 10.5f);
            locoState.motion = blendTree;

            // Air / Jump state (prefer Jump01 over Fall01 so legs stay natural inside the robe)
            var airState = sm.AddState("Air");
            airState.motion = jumpClip != null ? jumpClip : fallClip;

            var toAir = locoState.AddTransition(airState);
            toAir.hasExitTime = false;
            toAir.duration = 0.1f;
            toAir.AddCondition(AnimatorConditionMode.IfNot, 0, "IsGrounded");

            var toGround = airState.AddTransition(locoState);
            toGround.hasExitTime = false;
            toGround.duration = 0.12f;
            toGround.AddCondition(AnimatorConditionMode.If, 0, "IsGrounded");

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            // 5. Attach MageVisual to Player (rotated 180 Y so it faces forward, scaled 1.08 so head matches camera)
            var player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogWarning("Player GameObject not found in active scene.");
                return;
            }

            var existingVisual = player.transform.Find("MageVisual");
            if (existingVisual != null)
            {
                Object.DestroyImmediate(existingVisual.gameObject);
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (prefab == null)
            {
                Debug.LogError("Could not load Mage prefab at " + ModelPath);
                return;
            }

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, player.transform);
            visual.name = "MageVisual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            SetLayerRecursively(visual, LayerMask.NameToLayer("Ignore Raycast"));

            var animator = visual.GetComponent<Animator>();
            if (animator == null) animator = visual.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.enabled = idleClip != null;

            var sync = visual.AddComponent<MageVisualSync>();
            var so = new SerializedObject(sync);
            so.FindProperty("movement").objectReferenceValue = player.GetComponent<MageMovementController>();
            so.FindProperty("animator").objectReferenceValue = animator;
            if (Camera.main != null)
            {
                so.FindProperty("cameraTransform").objectReferenceValue = Camera.main.transform;
            }
            so.ApplyModifiedProperties();

            var renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                Debug.Log($"Mage configured! Bounds minY={b.min.y:F3}, maxY={b.max.y:F3}, height={b.size.y:F3}, clipsLoaded={(idleClip != null && walkClip != null && sprintClip != null)}");
            }
        }

        private static AnimationClip LoadClip(string fbxPath)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            if (assets == null) return null;
            return assets.OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        private static void ConfigureNormalMap(string path)
        {
            var texImporter = AssetImporter.GetAtPath(path) as TextureImporter;
            if (texImporter != null && texImporter.textureType != TextureImporterType.NormalMap)
            {
                texImporter.textureType = TextureImporterType.NormalMap;
                texImporter.SaveAndReimport();
            }
        }

        private static Material CreateOrUpdateUrpMaterial(string matPath, string baseTexPath, string normalTexPath, float smoothness)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = shader;
            }

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseTexPath);
            var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalTexPath);

            mat.SetColor("_BaseColor", Color.white);
            if (baseTex != null) mat.SetTexture("_BaseMap", baseTex);
            if (normalTex != null)
            {
                mat.SetTexture("_BumpMap", normalTex);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", smoothness);

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            if (layer < 0) return;
            go.layer = layer;
            foreach (Transform child in go.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }
    }
}
