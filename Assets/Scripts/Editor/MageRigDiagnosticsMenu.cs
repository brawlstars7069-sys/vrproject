using UnityEditor;
using UnityEngine;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    public static class MageRigDiagnosticsMenu
    {
        [MenuItem("MageArena/Diagnostics/Enable Third Person View")]
        public static void EnableThirdPerson()
        {
            SetThirdPerson(true);
        }

        [MenuItem("MageArena/Diagnostics/Disable Third Person View")]
        public static void DisableThirdPerson()
        {
            SetThirdPerson(false);
        }

        private static void SetThirdPerson(bool enabled)
        {
            var visual = GameObject.Find("MageVisual");
            if (visual == null) return;
            var sync = visual.GetComponent<MageVisualSync>();
            if (sync == null) return;
            var so = new SerializedObject(sync);
            so.FindProperty("thirdPersonView").boolValue = enabled;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(sync);
            Debug.Log($"MageVisualSync.thirdPersonView = {enabled}");
        }

        [MenuItem("MageArena/Diagnostics/PlayMode - Pose Idle")]
        public static void PoseIdle() => ApplyPlayModePose("Idle");

        [MenuItem("MageArena/Diagnostics/PlayMode - Pose CastChannel")]
        public static void PoseCastChannel() => ApplyPlayModePose("CastChannel");

        [MenuItem("MageArena/Diagnostics/PlayMode - Pose Cast2H")]
        public static void PoseCast2H() => ApplyPlayModePose("Cast2H");

        [MenuItem("MageArena/Diagnostics/PlayMode - Pose Crouch")]
        public static void PoseCrouch() => ApplyPlayModePose("Crouch");

        [MenuItem("MageArena/Diagnostics/PlayMode - Pose Slide")]
        public static void PoseSlide() => ApplyPlayModePose("Slide");

        [MenuItem("MageArena/Diagnostics/PlayMode - Pose Sprint")]
        public static void PoseSprint() => ApplyPlayModePose("Sprint");

        [MenuItem("MageArena/Diagnostics/PlayMode - Test Cloth Idle & 180 Turn")]
        public static void TestClothIdleAndTurn()
        {
            if (!Application.isPlaying) return;
            var player = GameObject.Find("Player");
            var visual = GameObject.Find("MageVisual");
            if (player == null || visual == null) return;
            var cloth = visual.GetComponent<MageClothPhysics>();
            var sync = visual.GetComponent<MageVisualSync>();
            if (cloth == null) return;

            if (sync != null) sync.SetDebugPoseOverride("Idle");
            cloth.ResetSimulationToCurrentPose();
            cloth.SimulateImmediateSteps(60, 0.016f);
            float idleTilt = cloth.GetMaxSkirtTiltDeg();
            float idleMinY = cloth.GetLowestSkirtTipY();

            // Simulate a snappy 180-degree turn over 6 frames (30 deg/frame)
            float maxTurnTilt = 0f;
            Quaternion origRot = player.transform.rotation;
            for (int f = 0; f < 6; f++)
            {
                player.transform.Rotate(0f, 30f, 0f, Space.World);
                cloth.SimulateImmediateSteps(1, 0.016f);
                float t = cloth.GetMaxSkirtTiltDeg();
                if (t > maxTurnTilt) maxTurnTilt = t;
            }
            // Settle for 20 frames after turn
            cloth.SimulateImmediateSteps(20, 0.016f);
            float settledTilt = cloth.GetMaxSkirtTiltDeg();
            player.transform.rotation = origRot;
            cloth.ResetSimulationToCurrentPose();
            cloth.SimulateImmediateSteps(30, 0.016f);

            Debug.Log($"CLOTH_STABILITY idleMaxTilt={idleTilt:F1}deg (minTipY={idleMinY:F3}) | peak180TurnTilt={maxTurnTilt:F1}deg | postTurnSettledTilt={settledTilt:F1}deg");
        }

        [MenuItem("MageArena/Diagnostics/PlayMode - Log Ground & Bone Metrics")]
        public static void LogMetrics()
        {
            var player = GameObject.Find("Player");
            var visual = GameObject.Find("MageVisual");
            if (player == null || visual == null)
            {
                Debug.LogWarning("Player or MageVisual not found.");
                return;
            }

            var anim = visual.GetComponent<Animator>();
            float py = player.transform.position.y;
            float lfY = anim != null && anim.GetBoneTransform(HumanBodyBones.LeftFoot) != null
                ? anim.GetBoneTransform(HumanBodyBones.LeftFoot).position.y - py : -99f;
            float rfY = anim != null && anim.GetBoneTransform(HumanBodyBones.RightFoot) != null
                ? anim.GetBoneTransform(HumanBodyBones.RightFoot).position.y - py : -99f;
            float hipsY = anim != null && anim.GetBoneTransform(HumanBodyBones.Hips) != null
                ? anim.GetBoneTransform(HumanBodyBones.Hips).position.y - py : -99f;
            float headY = anim != null && anim.GetBoneTransform(HumanBodyBones.Head) != null
                ? anim.GetBoneTransform(HumanBodyBones.Head).position.y - py : -99f;
            float lHandY = anim != null && anim.GetBoneTransform(HumanBodyBones.LeftHand) != null
                ? anim.GetBoneTransform(HumanBodyBones.LeftHand).position.y - py : -99f;
            float lKneeY = anim != null && anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg) != null
                ? anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position.y - py : -99f;

            string clip0 = "none";
            string clip1 = "none";
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                var c0 = anim.GetCurrentAnimatorClipInfo(0);
                if (c0.Length > 0 && c0[0].clip != null) clip0 = c0[0].clip.name;
                if (anim.layerCount > 1)
                {
                    var c1 = anim.GetCurrentAnimatorClipInfo(1);
                    if (c1.Length > 0 && c1[0].clip != null) clip1 = c1[0].clip.name;
                }
            }

            var cloth = visual.GetComponent<MageClothPhysics>();
            string clothInfo = cloth != null
                ? $"cloth(skirts={cloth.SkirtChainCount},sleeves={cloth.SleeveChainCount},minTipY={cloth.GetLowestSkirtTipY():F3})"
                : "cloth=NONE";

            Debug.Log($"METRICS playerY={py:F3} | visualLocalY={visual.transform.localPosition.y:F3} | relFootL={lfY:F3} relFootR={rfY:F3} | relKneeL={lKneeY:F3} relHips={hipsY:F3} relHead={headY:F3} relHandL={lHandY:F3} | L0={clip0} L1={clip1} | {clothInfo}");
        }

        private static void ApplyPlayModePose(string pose)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Enter Play Mode first to preview poses.");
                return;
            }

            var visual = GameObject.Find("MageVisual");
            if (visual == null) return;
            var sync = visual.GetComponent<MageVisualSync>();
            var anim = visual.GetComponent<Animator>();
            if (anim == null) return;

            if (sync != null)
            {
                sync.SetDebugPoseOverride(pose);
            }

            var cloth = visual.GetComponent<MageClothPhysics>();
            if (cloth != null)
            {
                cloth.SimulateImmediateSteps(35, 0.016f);
            }

            LogMetrics();
        }
    }
}
