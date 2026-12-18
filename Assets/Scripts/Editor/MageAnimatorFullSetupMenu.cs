using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using MageArena.Movement;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    public static class MageAnimatorFullSetupMenu
    {
        private const string AnimatorPath = "Assets/Animations/MageAnimator.controller";
        private const string MaskPath = "Assets/Animations/UpperBodyMask.mask";
        private const string MageFbxPath = "Assets/Models/Mage/Mage.fbx";
        private const string MantleFbxPath = "Assets/Animations/Mage_Mantle_Climb.fbx";

        private const string KevinMale = "Assets/Kevin Iglesias/Human Animations/Animations/Male";
        private const string KevinSpell = KevinMale + "/Combat/Spellcasting";
        private const string BurakRoot = "Assets/Burak Uzun/BasicCharacterAnimations/Character Animations";

        [MenuItem("MageArena/Setup Matte Stylized Character Materials")]
        public static void SetupMatteStylizedMaterials()
        {
            // 1. Create / update pure pitch-black URP Unlit material for the hood interior void!
            const string matDir = "Assets/Models/Mage/Materials";
            Directory.CreateDirectory(matDir);
            const string hoodVoidMatPath = matDir + "/Mat_Mage_HoodVoid.mat";
            var hoodMat = AssetDatabase.LoadAssetAtPath<Material>(hoodVoidMatPath);
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlitShader == null) unlitShader = Shader.Find("Unlit/Color");
            if (hoodMat == null)
            {
                hoodMat = new Material(unlitShader);
                AssetDatabase.CreateAsset(hoodMat, hoodVoidMatPath);
            }
            else if (unlitShader != null && hoodMat.shader != unlitShader)
            {
                hoodMat.shader = unlitShader;
            }
            hoodMat.SetColor("_BaseColor", Color.black);
            hoodMat.SetColor("_Color", Color.black);
            if (hoodMat.HasProperty("_Surface")) hoodMat.SetFloat("_Surface", 0f);
            if (hoodMat.HasProperty("_Cull")) hoodMat.SetFloat("_Cull", 0f); // Double-sided pure pitch black!
            EditorUtility.SetDirty(hoodMat);

            // 2. Calibrate character & FPS hand materials: matte stylized dark-fantasy cloth/skin, ZERO glossy specular reflections,
            //    PLUS balanced albedo-mapped self-illumination so characters stay vividly readable under the Dark Fantasy camera filter (never pitch-black!).
            CalibrateMatteMaterial(matDir + "/Mat_Mage_Robe.mat", smoothness: 0.06f, bumpScale: 0.35f, stripMetallicMap: false,
                baseTint: new Color(1.12f, 1.05f, 1.05f, 1f), emissionTint: new Color(0.56f, 0.44f, 0.44f, 1f));
            CalibrateMatteMaterial("Assets/Resources/CTF/Mat_Mage_Robe_Blue.mat", smoothness: 0.06f, bumpScale: 0.35f, stripMetallicMap: false,
                baseTint: new Color(1.06f, 1.12f, 1.22f, 1f), emissionTint: new Color(0.42f, 0.50f, 0.64f, 1f));
            CalibrateMatteMaterial(matDir + "/Mat_Mage_Trousers.mat", smoothness: 0.05f, bumpScale: 0.25f, stripMetallicMap: false,
                baseTint: Color.white, emissionTint: new Color(0.48f, 0.48f, 0.52f, 1f), clearBaseMapForUniformCloth: true);
            CalibrateMatteMaterial(matDir + "/Mat_FPS_Hands.mat", smoothness: 0.07f, bumpScale: 0.32f, stripMetallicMap: true,
                baseTint: new Color(1.06f, 1.04f, 1.04f, 1f), emissionTint: new Color(0.32f, 0.28f, 0.26f, 1f));

            // 3. Remap Mage.fbx material slots cleanly (Material_0.002 -> Mat_Mage_Robe, Material_0.001 -> Mat_Mage_Trousers, Mat_Mage_HoodVoid -> Mat_Mage_HoodVoid)
            var mageImp = AssetImporter.GetAtPath(MageFbxPath) as ModelImporter;
            if (mageImp != null)
            {
                var robeMat = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/Mat_Mage_Robe.mat");
                var trouserMat = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/Mat_Mage_Trousers.mat");
                if (robeMat != null)
                    mageImp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material_0.002"), robeMat);
                if (trouserMat != null)
                    mageImp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material_0.001"), trouserMat);
                if (hoodMat != null)
                    mageImp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_Mage_HoodVoid"), hoodMat);
                mageImp.SaveAndReimport();
            }

            // 4. Remap MageFPSArms.fbx material slots cleanly
            var fpsImp = AssetImporter.GetAtPath("Assets/Models/Mage/MageFPSArms.fbx") as ModelImporter;
            if (fpsImp != null)
            {
                var robeMat = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/Mat_Mage_Robe.mat");
                var handsMat = AssetDatabase.LoadAssetAtPath<Material>(matDir + "/Mat_FPS_Hands.mat");
                if (robeMat != null)
                    fpsImp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_Mage_Robe"), robeMat);
                if (handsMat != null)
                    fpsImp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_FPS_Hands"), handsMat);
                fpsImp.SaveAndReimport();
            }

            AssetDatabase.SaveAssets();
            Debug.Log("Stylized Matte Character Materials & Pitch-Black Hood Void configured!");
        }

        private static void CalibrateMatteMaterial(
            string path, float smoothness, float bumpScale, bool stripMetallicMap,
            Color? baseTint = null, Color? emissionTint = null, bool clearBaseMapForUniformCloth = false)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) return;

            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            if (mat.HasProperty("_ScreenSpaceReflections")) mat.SetFloat("_ScreenSpaceReflections", 0f);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);

            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            mat.DisableKeyword("_SCREEN_SPACE_REFLECTIONS");

            if (clearBaseMapForUniformCloth)
            {
                // Uniform dark charcoal trousers with dark boots (zero uneven white gaps or blotches!)
                Texture2D cleanTrouserTex = EnsureCleanTrousersAndBootsTexture();
                if (cleanTrouserTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", cleanTrouserTex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", cleanTrouserTex);
                }
            }

            if (baseTint.HasValue && mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", baseTint.Value);
            }

            if (emissionTint.HasValue && mat.HasProperty("_EmissionColor"))
            {
                Texture baseTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
                if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", baseTex);
                mat.SetColor("_EmissionColor", emissionTint.Value);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            }

            if (stripMetallicMap)
            {
                if (mat.HasProperty("_MetallicGlossMap")) mat.SetTexture("_MetallicGlossMap", null);
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            }

            EditorUtility.SetDirty(mat);
        }

        private static Texture2D EnsureCleanTrousersAndBootsTexture()
        {
            const string texPath = "Assets/Models/Mage/Materials/Tex_Mage_Trousers_Uniform.png";
            const int sz = 256;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var px = new Color32[sz * sz];
            // Clean uniform dark charcoal fabric on upper/mid UV + deep dark leather for boots on lower region,
            // with zero white seams or uneven patches!
            for (int y = 0; y < sz; y++)
            {
                float v = y / (float)(sz - 1);
                // Bottom 28% darker leather for boots, rest uniform matte charcoal-slate trousers
                bool isBootBand = v < 0.28f;
                byte r = (byte)(isBootBand ? 28 : 54);
                byte g = (byte)(isBootBand ? 25 : 57);
                byte b = (byte)(isBootBand ? 24 : 66);
                for (int x = 0; x < sz; x++)
                {
                    px[y * sz + x] = new Color32(r, g, b, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        }

        [MenuItem("MageArena/Setup Full Mage Animations (Movement + Spellcasting)")]
        public static void SetupFullAnimations()
        {
            Directory.CreateDirectory("Assets/Animations");

            // Ensure Burak Uzun crouch & our custom Blender Humanoid Mantle Climb are imported cleanly!
            EnsureHumanoidClip(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx", loopClips: true, feetBasedY: true, copyAvatarFromMage: false);
            EnsureHumanoidClip(MantleFbxPath, loopClips: false, feetBasedY: true, copyAvatarFromMage: false);

            // Load Base Locomotion Clips (Full 2D Directional Walk/Run/Sprint!)
            var idleClip     = LoadClip(KevinMale + "/Idles/HumanM@Idle01.fbx");
            var walkF        = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_Forward.fbx");
            var walkB        = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_Backward.fbx");
            var walkL        = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_Left.fbx");
            var walkR        = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_Right.fbx");
            var walkFL       = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_ForwardLeft.fbx");
            var walkFR       = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_ForwardRight.fbx");
            var walkBL       = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_BackwardLeft.fbx");
            var walkBR       = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_BackwardRight.fbx");

            var runF         = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_Forward.fbx");
            var runB         = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_Backward.fbx");
            var runL         = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_Left.fbx");
            var runR         = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_Right.fbx");
            var runFL        = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_ForwardLeft.fbx");
            var runFR        = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_ForwardRight.fbx");
            var runBL        = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_BackwardLeft.fbx");
            var runBR        = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_BackwardRight.fbx");

            var sprintF      = LoadClip(KevinMale + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx");
            var sprintL      = LoadClip(KevinMale + "/Movement/Sprint/HumanM@Sprint01_Left.fbx");
            var sprintR      = LoadClip(KevinMale + "/Movement/Sprint/HumanM@Sprint01_Right.fbx");
            var sprintFL     = LoadClip(KevinMale + "/Movement/Sprint/HumanM@Sprint01_ForwardLeft.fbx");
            var sprintFR     = LoadClip(KevinMale + "/Movement/Sprint/HumanM@Sprint01_ForwardRight.fbx");

            var jumpBegin    = LoadClip(KevinMale + "/Movement/Jump/HumanM@Jump01 - Begin.fbx");
            var jumpApex     = LoadClip(KevinMale + "/Movement/Jump/HumanM@Jump01.fbx");
            var fallClip     = LoadClip(KevinMale + "/Movement/Jump/HumanM@Fall01.fbx");

            var crouchIdleClip = LoadClipByName(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx", "Crouch_Idle");
            var crouchWalkClip = LoadClipByName(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx", "Crouch_Walk");
            var crouchClip = crouchIdleClip != null ? crouchIdleClip : LoadClip(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx");
            var climbClip = LoadClip(MantleFbxPath);
            if (climbClip == null) climbClip = LoadClip(BurakRoot + "/Movement/Run&Climb/Run_Climb_RM.fbx");
            var stunClip = LoadClip(KevinSpell + "/HumanM@CastingDamage01.fbx");

            // Load Spellcasting Clips
            var cast1HR     = LoadClip(KevinSpell + "/MagicAttacks/Directional/HumanM@MagicAttackDirect1H01_R - Cast.fbx");
            var cast1HL     = LoadClip(KevinSpell + "/MagicAttacks/Directional/HumanM@MagicAttackDirect1H01_L - Cast.fbx");
            var cast2H      = LoadClip(KevinSpell + "/MagicAttacks/Directional/HumanM@MagicAttackDirect2H01 - Cast.fbx");
            var castCall    = LoadClip(KevinSpell + "/MagicAttacks/Call/HumanM@MagicAttackCall1H01_L - Cast.fbx");
            var castOmni    = LoadClip(KevinSpell + "/MagicAttacks/Omnidirectional/HumanM@MagicAttackOmni01 - Cast.fbx");
            var castChannel = LoadClip(KevinSpell + "/HumanM@CastingIdle01.fbx");

            var mask = CreateOrUpdateUpperBodyMask();

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorPath) != null)
            {
                AssetDatabase.DeleteAsset(AnimatorPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(AnimatorPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveY", AnimatorControllerParameterType.Float);
            controller.AddParameter("VerticalVelocity", AnimatorControllerParameterType.Float);
            controller.AddParameter("MantleProgress", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsSliding", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsMantling", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsStunned", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsChanneling", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Cast1H", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Cast2H", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CastCall", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CastOmni", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Melee", AnimatorControllerParameterType.Trigger);

            // ========== LAYER 0: BASE LOCOMOTION (2D Directional!) ==========
            var baseSm = controller.layers[0].stateMachine;

            var locoState = baseSm.AddState("Locomotion");
            baseSm.defaultState = locoState;
            var bt = new BlendTree
            {
                name = "Locomotion2D",
                blendType = BlendTreeType.FreeformCartesian2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveY",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(bt, controller);

            void Add2D(AnimationClip c, float x, float y)
            {
                if (c != null) bt.AddChild(c, new Vector2(x, y));
            }

            Add2D(idleClip, 0f, 0f);
            // Walk ring (3.6 m/s)
            Add2D(walkF,  0f, 3.6f);   Add2D(walkB,  0f, -3.6f);
            Add2D(walkL, -3.6f, 0f);   Add2D(walkR,  3.6f, 0f);
            Add2D(walkFL, -2.6f, 2.6f); Add2D(walkFR, 2.6f, 2.6f);
            Add2D(walkBL, -2.6f, -2.6f); Add2D(walkBR, 2.6f, -2.6f);
            // Run ring (6.5 m/s)
            Add2D(runF,  0f, 6.5f);    Add2D(runB,  0f, -6.5f);
            Add2D(runL, -6.5f, 0f);    Add2D(runR,  6.5f, 0f);
            Add2D(runFL, -4.6f, 4.6f); Add2D(runFR, 4.6f, 4.6f);
            Add2D(runBL, -4.6f, -4.6f); Add2D(runBR, 4.6f, -4.6f);
            // Sprint ring (10.5 m/s)
            Add2D(sprintF, 0f, 10.5f);
            Add2D(sprintL, -10.5f, 0f); Add2D(sprintR, 10.5f, 0f);
            Add2D(sprintFL, -7.4f, 7.4f); Add2D(sprintFR, 7.4f, 7.4f);
            locoState.motion = bt;

            var crouchState = baseSm.AddState("Crouch");
            if (crouchIdleClip != null && crouchWalkClip != null)
            {
                var crouchBt = new BlendTree
                {
                    name = "CrouchBlend",
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = "Speed",
                    useAutomaticThresholds = false
                };
                AssetDatabase.AddObjectToAsset(crouchBt, controller);
                crouchBt.AddChild(crouchIdleClip, 0.0f);
                crouchBt.AddChild(crouchWalkClip, 4.0f);
                crouchState.motion = crouchBt;
            }
            else
            {
                crouchState.motion = crouchClip != null ? crouchClip : idleClip;
            }

            var slideState = baseSm.AddState("Slide");
            slideState.motion = crouchIdleClip != null ? crouchIdleClip : (crouchClip != null ? crouchClip : idleClip);

            // Mantle state driven 1:1 by MantleProgress normalized Motion Time!
            var mantleState = baseSm.AddState("Mantle");
            mantleState.motion = climbClip != null ? climbClip : jumpApex;
            mantleState.timeParameterActive = true;
            mantleState.timeParameter = "MantleProgress";

            // Air state: dynamic Jump Rise -> Apex -> Fall blend driven by VerticalVelocity!
            var airState = baseSm.AddState("Air");
            if (jumpBegin != null && fallClip != null)
            {
                var airBt = new BlendTree
                {
                    name = "AirBlend",
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = "VerticalVelocity",
                    useAutomaticThresholds = false
                };
                AssetDatabase.AddObjectToAsset(airBt, controller);
                airBt.AddChild(fallClip, -5.5f);
                if (jumpApex != null) airBt.AddChild(jumpApex, 0.5f);
                airBt.AddChild(jumpBegin, 6.0f);
                airState.motion = airBt;
            }
            else
            {
                airState.motion = jumpApex != null ? jumpApex : idleClip;
            }

            var stunState = baseSm.AddState("Stun");
            stunState.motion = stunClip != null ? stunClip : idleClip;

            AddBoolTrans(locoState, crouchState, "IsCrouching", true, 0.12f);
            AddBoolTrans(crouchState, locoState, "IsCrouching", false, 0.12f);

            AddBoolTrans(locoState, slideState, "IsSliding", true, 0.07f);
            AddBoolTrans(crouchState, slideState, "IsSliding", true, 0.07f);
            AddBoolTrans(slideState, locoState, "IsSliding", false, 0.12f);

            AddBoolTrans(locoState, airState, "IsGrounded", false, 0.09f);
            AddBoolTrans(crouchState, airState, "IsGrounded", false, 0.09f);
            AddBoolTrans(slideState, airState, "IsGrounded", false, 0.09f);
            AddBoolTrans(airState, locoState, "IsGrounded", true, 0.10f);

            var toMantle = baseSm.AddAnyStateTransition(mantleState);
            toMantle.hasExitTime = false;
            toMantle.canTransitionToSelf = false;
            toMantle.duration = 0.06f;
            toMantle.AddCondition(AnimatorConditionMode.If, 0, "IsMantling");
            AddBoolTrans(mantleState, locoState, "IsMantling", false, 0.10f);

            var toStun = baseSm.AddAnyStateTransition(stunState);
            toStun.hasExitTime = false;
            toStun.canTransitionToSelf = false;
            toStun.duration = 0.08f;
            toStun.AddCondition(AnimatorConditionMode.If, 0, "IsStunned");
            AddBoolTrans(stunState, locoState, "IsStunned", false, 0.12f);

            // ========== LAYER 1: UPPER BODY (Cast & Melee while moving!) ==========
            controller.AddLayer("UpperBody");
            var layers = controller.layers;
            layers[1].avatarMask = mask;
            layers[1].defaultWeight = 1.0f;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;

            var upperSm = controller.layers[1].stateMachine;
            var emptyState = upperSm.AddState("Empty");
            upperSm.defaultState = emptyState;

            var stCast1H = upperSm.AddState("CastDirect1H");
            stCast1H.motion = cast1HR;
            stCast1H.speed = 1.32f;

            var stCast2H = upperSm.AddState("CastDirect2H");
            stCast2H.motion = cast2H;
            stCast2H.speed = 1.25f;

            var stCastCall = upperSm.AddState("CastCall");
            stCastCall.motion = castCall;
            stCastCall.speed = 1.25f;

            var stCastOmni = upperSm.AddState("CastOmni");
            stCastOmni.motion = castOmni;
            stCastOmni.speed = 1.30f;

            var stMelee = upperSm.AddState("MeleePunch");
            stMelee.motion = cast1HL != null ? cast1HL : cast1HR;
            stMelee.speed = 1.72f;

            var stChannel = upperSm.AddState("CastChannel");
            stChannel.motion = castChannel;

            AddTriggerFromAny(upperSm, stCast1H, "Cast1H", emptyState);
            AddTriggerFromAny(upperSm, stCast2H, "Cast2H", emptyState);
            AddTriggerFromAny(upperSm, stCastCall, "CastCall", emptyState);
            AddTriggerFromAny(upperSm, stCastOmni, "CastOmni", emptyState);
            AddTriggerFromAny(upperSm, stMelee, "Melee", emptyState);

            var toChannel = emptyState.AddTransition(stChannel);
            toChannel.hasExitTime = false;
            toChannel.duration = 0.08f;
            toChannel.AddCondition(AnimatorConditionMode.If, 0, "IsChanneling");

            var fromChannel = stChannel.AddTransition(emptyState);
            fromChannel.hasExitTime = false;
            fromChannel.duration = 0.12f;
            fromChannel.AddCondition(AnimatorConditionMode.IfNot, 0, "IsChanneling");

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            // Rebind MageVisual in active scene if present
            var mageVisual = GameObject.Find("MageVisual");
            if (mageVisual != null)
            {
                var anim = mageVisual.GetComponent<Animator>();
                if (anim != null)
                {
                    anim.runtimeAnimatorController = controller;
                    anim.enabled = true;
                    EditorUtility.SetDirty(anim);
                }
                var existingCloth = mageVisual.GetComponent<MageClothPhysics>();
                if (existingCloth != null) Object.DestroyImmediate(existingCloth);
                var cloth = mageVisual.AddComponent<MageClothPhysics>();
                var soCloth = new SerializedObject(cloth);
                soCloth.FindProperty("animator").objectReferenceValue = anim;
                soCloth.FindProperty("movement").objectReferenceValue = mageVisual.GetComponentInParent<MageMovementController>();
                soCloth.FindProperty("visualSync").objectReferenceValue = mageVisual.GetComponent<MageVisualSync>();
                soCloth.ApplyModifiedProperties();
                EditorUtility.SetDirty(cloth);
            }

            Debug.Log($"Full MageAnimator rebuilt (2D Directional + Custom Blender Mantle Climb + Jump/Fall Blend)! Climb={(climbClip != null ? climbClip.name : "NULL")}");
        }

        private static AvatarMask CreateOrUpdateUpperBodyMask()
        {
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, MaskPath);
            }

            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);

            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);

            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static void EnsureHumanoidClip(string path, bool loopClips, bool feetBasedY, bool copyAvatarFromMage)
        {
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) return;

            bool dirty = false;
            if (imp.animationType != ModelImporterAnimationType.Human)
            {
                imp.animationType = ModelImporterAnimationType.Human;
                dirty = true;
            }

            if (copyAvatarFromMage)
            {
                var mageAvatar = AssetDatabase.LoadAssetAtPath<Avatar>(MageFbxPath);
                if (mageAvatar != null && (imp.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || imp.sourceAvatar != mageAvatar))
                {
                    imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    imp.sourceAvatar = mageAvatar;
                    dirty = true;
                }
            }
            else if (imp.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                dirty = true;
            }

            var clips = imp.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = imp.defaultClipAnimations;
            }

            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    clips[i].loopTime = loopClips;
                    clips[i].lockRootRotation = true;
                    clips[i].keepOriginalOrientation = true;
                    clips[i].lockRootPositionXZ = true;
                    clips[i].keepOriginalPositionXZ = true;
                    clips[i].lockRootHeightY = true;
                    clips[i].keepOriginalPositionY = !feetBasedY;
                    clips[i].heightFromFeet = feetBasedY;
                }
                imp.clipAnimations = clips;
                dirty = true;
            }

            if (dirty)
            {
                imp.SaveAndReimport();
            }
        }

        private static AnimationClip LoadClipByName(string path, string containsName)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            if (assets == null) return null;
            return assets.OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__") && c.name.Contains(containsName));
        }

        private static AnimationClip LoadClip(string path)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            if (assets == null) return null;
            return assets.OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        private static void AddBoolTrans(AnimatorState from, AnimatorState to, string param, bool value, float duration)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = false;
            tr.duration = duration;
            tr.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, param);
        }

        private static void AddTriggerFromAny(AnimatorStateMachine sm, AnimatorState target, string trigger, AnimatorState returnTo)
        {
            var anyTr = sm.AddAnyStateTransition(target);
            anyTr.hasExitTime = false;
            anyTr.canTransitionToSelf = true;
            anyTr.duration = 0.06f;
            anyTr.AddCondition(AnimatorConditionMode.If, 0, trigger);

            var exitTr = target.AddTransition(returnTo);
            exitTr.hasExitTime = true;
            exitTr.exitTime = 0.88f;
            exitTr.duration = 0.12f;
        }
    }
}
