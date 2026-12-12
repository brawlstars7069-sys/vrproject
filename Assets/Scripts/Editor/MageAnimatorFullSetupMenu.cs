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

        private const string KevinMale = "Assets/Kevin Iglesias/Human Animations/Animations/Male";
        private const string KevinSpell = KevinMale + "/Combat/Spellcasting";
        private const string BurakRoot = "Assets/Burak Uzun/BasicCharacterAnimations/Character Animations";

        [MenuItem("MageArena/Setup Full Mage Animations (Movement + Spellcasting)")]
        public static void SetupFullAnimations()
        {
            Directory.CreateDirectory("Assets/Animations");

            // Ensure Burak Uzun clips are imported as Humanoid with Feet-based Y grounding (no levitating/sinking!)
            EnsureHumanoidClip(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx", loopClips: true, feetBasedY: true);
            EnsureHumanoidClip(BurakRoot + "/Movement/Run&Climb/Run_Climb_RM.fbx", loopClips: false, feetBasedY: true);

            // Load Base Locomotion Clips
            var idleClip = LoadClip(KevinMale + "/Idles/HumanM@Idle01.fbx");
            var walkClip = LoadClip(KevinMale + "/Movement/Walk/HumanM@Walk01_Forward.fbx");
            var runClip = LoadClip(KevinMale + "/Movement/Run/HumanM@Run01_Forward.fbx");
            var sprintClip = LoadClip(KevinMale + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx");
            var jumpClip = LoadClip(KevinMale + "/Movement/Jump/HumanM@Jump01.fbx");
            var crouchIdleClip = LoadClipByName(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx", "Crouch_Idle");
            var crouchWalkClip = LoadClipByName(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx", "Crouch_Walk");
            var crouchClip = crouchIdleClip != null ? crouchIdleClip : LoadClip(BurakRoot + "/Movement/Crouch/Crouch_InPlace.fbx");
            var climbClip = LoadClip(BurakRoot + "/Movement/Run&Climb/Run_Climb_RM.fbx");
            var stunClip = LoadClip(KevinSpell + "/HumanM@CastingDamage01.fbx");

            // Load Spellcasting Clips
            var cast1HR = LoadClip(KevinSpell + "/MagicAttacks/Directional/HumanM@MagicAttackDirect1H01_R - Cast.fbx");
            var cast1HL = LoadClip(KevinSpell + "/MagicAttacks/Directional/HumanM@MagicAttackDirect1H01_L - Cast.fbx");
            var cast2H = LoadClip(KevinSpell + "/MagicAttacks/Directional/HumanM@MagicAttackDirect2H01 - Cast.fbx");
            var castCall = LoadClip(KevinSpell + "/MagicAttacks/Call/HumanM@MagicAttackCall1H01_L - Cast.fbx");
            var castOmni = LoadClip(KevinSpell + "/MagicAttacks/Omnidirectional/HumanM@MagicAttackOmni01 - Cast.fbx");
            var castChannel = LoadClip(KevinSpell + "/HumanM@CastingIdle01.fbx");

            // Create UpperBody AvatarMask
            var mask = CreateOrUpdateUpperBodyMask();

            // Rebuild Controller cleanly
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(AnimatorPath) != null)
            {
                AssetDatabase.DeleteAsset(AnimatorPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(AnimatorPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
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

            // ========== LAYER 0: BASE LOCOMOTION ==========
            var baseSm = controller.layers[0].stateMachine;

            var locoState = baseSm.AddState("Locomotion");
            baseSm.defaultState = locoState;
            var bt = new BlendTree
            {
                name = "LocomotionBlend",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(bt, controller);
            if (idleClip != null) bt.AddChild(idleClip, 0.0f);
            if (walkClip != null) bt.AddChild(walkClip, 3.8f);
            if (runClip != null) bt.AddChild(runClip, 6.5f);
            if (sprintClip != null) bt.AddChild(sprintClip, 10.5f);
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

            var mantleState = baseSm.AddState("Mantle");
            mantleState.motion = climbClip != null ? climbClip : jumpClip;

            var airState = baseSm.AddState("Air");
            airState.motion = jumpClip != null ? jumpClip : idleClip;

            var stunState = baseSm.AddState("Stun");
            stunState.motion = stunClip != null ? stunClip : idleClip;

            // Transitions from Locomotion
            AddBoolTrans(locoState, crouchState, "IsCrouching", true, 0.12f);
            AddBoolTrans(crouchState, locoState, "IsCrouching", false, 0.12f);

            AddBoolTrans(locoState, slideState, "IsSliding", true, 0.08f);
            AddBoolTrans(crouchState, slideState, "IsSliding", true, 0.08f);
            AddBoolTrans(slideState, locoState, "IsSliding", false, 0.12f);

            AddBoolTrans(locoState, airState, "IsGrounded", false, 0.10f);
            AddBoolTrans(crouchState, airState, "IsGrounded", false, 0.10f);
            AddBoolTrans(slideState, airState, "IsGrounded", false, 0.10f);
            AddBoolTrans(airState, locoState, "IsGrounded", true, 0.12f);

            // AnyState transitions for Mantle & Stun (highest priority)
            var toMantle = baseSm.AddAnyStateTransition(mantleState);
            toMantle.hasExitTime = false;
            toMantle.canTransitionToSelf = false;
            toMantle.duration = 0.08f;
            toMantle.AddCondition(AnimatorConditionMode.If, 0, "IsMantling");
            AddBoolTrans(mantleState, locoState, "IsMantling", false, 0.12f);

            var toStun = baseSm.AddAnyStateTransition(stunState);
            toStun.hasExitTime = false;
            toStun.canTransitionToSelf = false;
            toStun.duration = 0.08f;
            toStun.AddCondition(AnimatorConditionMode.If, 0, "IsStunned");
            AddBoolTrans(stunState, locoState, "IsStunned", false, 0.12f);

            // ========== LAYER 1: UPPER BODY (Cast & Melee while running!) ==========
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
            stCast1H.speed = 1.25f;

            var stCast2H = upperSm.AddState("CastDirect2H");
            stCast2H.motion = cast2H;
            stCast2H.speed = 1.2f;

            var stCastCall = upperSm.AddState("CastCall");
            stCastCall.motion = castCall;
            stCastCall.speed = 1.2f;

            var stCastOmni = upperSm.AddState("CastOmni");
            stCastOmni.motion = castOmni;
            stCastOmni.speed = 1.25f;

            var stMelee = upperSm.AddState("MeleePunch");
            stMelee.motion = cast1HL != null ? cast1HL : cast1HR;
            stMelee.speed = 1.65f;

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

            Debug.Log($"Full MageAnimator rebuilt! Crouch={(crouchClip != null)}, Climb={(climbClip != null)}, Cast1H={(cast1HR != null)}, Cast2H={(cast2H != null)}, Call={(castCall != null)}, Omni={(castOmni != null)}, Channel={(castChannel != null)}, Stun={(stunClip != null)}");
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

        private static void EnsureHumanoidClip(string path, bool loopClips, bool feetBasedY)
        {
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) return;

            bool dirty = false;
            if (imp.animationType != ModelImporterAnimationType.Human)
            {
                imp.animationType = ModelImporterAnimationType.Human;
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
