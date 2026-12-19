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

            // 3b. Ensure Chest, Shoulders, Thumbs, and all 4 Fingers are explicitly mapped in Humanoid Avatar
            EnsureExplicitHumanoidBones(importer);

            // 4. Rebuild Full 2-Layer Animator Controller (Movement + Spellcasting)
            MageAnimatorFullSetupMenu.SetupFullAnimations();
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorPath);
            var idleClip = LoadClip(AnimRoot + "/Idles/HumanM@Idle01.fbx");
            var walkClip = LoadClip(AnimRoot + "/Movement/Walk/HumanM@Walk01_Forward.fbx");
            var sprintClip = LoadClip(AnimRoot + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx");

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
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            animator.enabled = idleClip != null;
            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr != null) smr.updateWhenOffscreen = true;
            }

            var sync = visual.AddComponent<MageVisualSync>();
            var so = new SerializedObject(sync);
            so.FindProperty("movement").objectReferenceValue = player.GetComponent<MageMovementController>();
            so.FindProperty("animator").objectReferenceValue = animator;
            if (Camera.main != null)
            {
                so.FindProperty("cameraTransform").objectReferenceValue = Camera.main.transform;
            }
            so.ApplyModifiedProperties();

            var cloth = visual.AddComponent<MageClothPhysics>();
            var soCloth = new SerializedObject(cloth);
            soCloth.FindProperty("animator").objectReferenceValue = animator;
            soCloth.FindProperty("movement").objectReferenceValue = player.GetComponent<MageMovementController>();
            soCloth.FindProperty("visualSync").objectReferenceValue = sync;
            soCloth.ApplyModifiedProperties();

            var renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                Debug.Log($"Mage configured! Bounds minY={b.min.y:F3}, maxY={b.max.y:F3}, height={b.size.y:F3}, clipsLoaded={(idleClip != null && walkClip != null && sprintClip != null)}");
            }
        }

        private static void EnsureExplicitHumanoidBones(ModelImporter importer)
        {
            var hd = importer.humanDescription;
            var map = hd.human.ToDictionary(h => h.humanName, h => h);

            var desired = new (string humanName, string boneName)[]
            {
                ("Hips", "hips"),
                ("Spine", "spine"),
                ("Chest", "chest"),
                ("Neck", "neck"),
                ("Head", "head"),
                ("LeftShoulder", "shoulder.L"),
                ("RightShoulder", "shoulder.R"),
                ("LeftUpperArm", "upper_arm.L"),
                ("RightUpperArm", "upper_arm.R"),
                ("LeftLowerArm", "forearm.L"),
                ("RightLowerArm", "forearm.R"),
                ("LeftHand", "hand.L"),
                ("RightHand", "hand.R"),
                ("Left Thumb Proximal", "thumb.L"),
                ("Right Thumb Proximal", "thumb.R"),
                ("Left Index Proximal", "finger4.L"),
                ("Left Middle Proximal", "finger3.L"),
                ("Left Ring Proximal", "finger2.L"),
                ("Left Little Proximal", "finger1.L"),
                ("Right Index Proximal", "finger4.R"),
                ("Right Middle Proximal", "finger3.R"),
                ("Right Ring Proximal", "finger2.R"),
                ("Right Little Proximal", "finger1.R"),
                ("LeftUpperLeg", "thigh.L"),
                ("RightUpperLeg", "thigh.R"),
                ("LeftLowerLeg", "shin.L"),
                ("RightLowerLeg", "shin.R"),
                ("LeftFoot", "foot.L"),
                ("RightFoot", "foot.R"),
            };

            var skelNames = new System.Collections.Generic.HashSet<string>(hd.skeleton.Select(s => s.name));
            foreach (var (hName, bName) in desired)
            {
                if (!skelNames.Contains(bName)) continue;
                var hb = map.TryGetValue(hName, out var existing) ? existing : new HumanBone();
                hb.humanName = hName;
                hb.boneName = bName;
                hb.limit.useDefaultValues = true;
                map[hName] = hb;
            }

            hd.human = map.Values.ToArray();
            importer.humanDescription = hd;
            importer.SaveAndReimport();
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
            if (matPath.Contains("Robe"))
            {
                mat.SetFloat("_Cull", 0f); // Render both sides so hood interior & wide sleeves are never see-through
            }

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
