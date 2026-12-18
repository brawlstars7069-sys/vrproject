using UnityEngine;

namespace MageArena
{
    // A single clock drives both rigs. Targets are relative to the camera in 1P and
    // the character in 3P. No changes to the controller, root motion or camera pitch.
    internal readonly struct EmotePose
    {
        internal readonly float Weight, Gesture, Shaka, Ski, Reach, Dip, Twist;

        internal EmotePose(Vector3 mix, float seconds)
        {
            Gesture = mix.x + mix.y;
            Shaka = mix.y;
            Ski = mix.z;
            Weight = Gesture + Ski;
            float phase = seconds * (2f * Mathf.PI / 1.24f);
            Reach = .5f + .5f * Mathf.Sin(phase);
            Dip = .5f - .5f * Mathf.Sin(phase - .55f);
            Twist = Mathf.Cos(phase);
        }

        internal void Arm(Transform frame, Transform upper, Transform elbow, Transform hand, bool left, bool fps)
        {
            if (upper == null || elbow == null || hand == null || Weight <= 0f) return;
            float side = left ? -1f : 1f;
            float blend = left && !fps ? Ski : Weight;
            if (blend <= 0f) return;
            float ski = Ski / blend;
            float shaka = Gesture > 0f ? Shaka / Gesture : 0f;
            Vector3 shoulder = frame.InverseTransformPoint(upper.position);
            Vector3 signal = fps
                ? Vector3.Lerp(new Vector3(.057f, -.118f, .405f), new Vector3(.091f, -.114f, .322f), shaka)
                : shoulder + Vector3.Lerp(new Vector3(.015f, .028f, .513f), new Vector3(.054f, -.035f, .345f), shaka);
            if (left) signal = shoulder + new Vector3(-.055f, -.464f, .104f);
            Vector3 poles = fps
                ? new Vector3(side * (.179f - .035f * Reach), -.101f + .046f * Reach - .019f * Twist, .272f + .17f * Reach)
                : shoulder + new Vector3(side * (.118f - .066f * Reach), -.415f + .353f * Reach - .045f * Twist, -.177f + .664f * Reach);
            Vector3 target = frame.TransformPoint(Vector3.Lerp(signal, poles, ski));
            Vector3 pole = frame.TransformDirection(new Vector3(side * (.48f + .36f * ski), -1f, -.31f));
            Solve(upper, elbow, hand, target, pole, blend);

            // In the FBX rest frames +Y runs to the fingertips and -Z is the palm.
            // The little finger fans left on screen, the thumb right, for shaka.
            Quaternion palm = Quaternion.Euler(8f, fps ? -8f : 7f, 5f + shaka * 17f);
            if (left) palm = Quaternion.Euler(118f, 0f, -8f);
            Quaternion grip = Quaternion.LookRotation(Vector3.right * side,
                new Vector3(0f, Mathf.Lerp(fps ? .06f : -.4f, .54f, Reach), 1f));
            Quaternion wrist = frame.rotation * Quaternion.Slerp(palm, grip, ski);
            if (!fps)
            {
                // Keep the radius aligned with the thumb, not the world up vector.
                // In a raised palm those two choices differ by almost a half turn.
                Vector3 axis = (hand.position - elbow.position).normalized;
                Quaternion roll = Quaternion.FromToRotation(wrist * Vector3.up, axis) * wrist;
                roll = Quaternion.AngleAxis(-side * 115f * (1f - ski), axis) * roll;
                elbow.rotation = Quaternion.Slerp(elbow.rotation, roll, blend);
            }
            hand.rotation = Quaternion.Slerp(hand.rotation, wrist, blend);
        }

        // Closed-form two-link IK. Rotate only: keep bone lengths, bind scales and
        // the twist joint between the FPS elbow and wrist intact.
        internal static void Solve(Transform root, Transform joint, Transform tip, Vector3 goal, Vector3 pole, float blend)
        {
            Vector3 origin = root.position;
            float a = Vector3.Distance(origin, joint.position);
            float b = Vector3.Distance(joint.position, tip.position);
            if (a < .001f || b < .001f) return;
            Vector3 axis = (goal - origin).normalized;
            float d = Mathf.Clamp(Vector3.Distance(origin, goal), Mathf.Abs(a - b) + .0001f, a + b - .0001f);
            float along = (a * a - b * b + d * d) / (2f * d);
            Vector3 bend = Vector3.ProjectOnPlane(pole, axis).normalized;
            Vector3 mid = origin + along * axis + Mathf.Sqrt(Mathf.Max(0f, a * a - along * along)) * bend;
            Quaternion r = root.localRotation, j = joint.localRotation;
            Aim(root, joint, mid - origin);
            Aim(joint, tip, origin + d * axis - mid);
            root.localRotation = Quaternion.Slerp(r, root.localRotation, blend);
            joint.localRotation = Quaternion.Slerp(j, joint.localRotation, blend);
        }

        internal static void Aim(Transform bone, Transform end, Vector3 direction)
        {
            bone.rotation = Quaternion.FromToRotation(end.position - bone.position, direction) * bone.rotation;
        }
    }
}
