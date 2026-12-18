using UnityEngine;

namespace MageArena.Visuals
{
    // Mage.fbx has one weighted joint per digit, unlike the three on MageFPSArms.
    // Cache the actual bind rotations before the humanoid writes its first idle frame.
    internal sealed class MageBodyEmotes
    {
        private readonly Transform _frame, _hips, _spine, _chest, _head;
        private readonly Limb _leftLeg, _rightLeg, _leftArm, _rightArm;
        private readonly Hand _left, _right;
        private readonly System.Collections.Generic.List<Transform> _bones = new System.Collections.Generic.List<Transform>(26);
        private readonly Quaternion[] _rotations;
        private Vector3 _hipPosition;
        private bool _applied;

        internal MageBodyEmotes(Animator animator, Transform frame)
        {
            _frame = frame;
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _leftLeg = new Limb(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            _rightLeg = new Limb(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            _leftArm = new Limb(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            _rightArm = new Limb(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            _left = new Hand(_leftArm.Tip, ".L");
            _right = new Hand(_rightArm.Tip, ".R");
            _bones.Add(_spine);
            if (_chest != null) _bones.Add(_chest);
            _bones.Add(_head);
            foreach (var limb in new[] { _leftArm, _rightArm, _leftLeg, _rightLeg })
            {
                _bones.Add(limb.Root);
                _bones.Add(limb.Joint);
                _bones.Add(limb.Tip);
            }
            _rotations = new Quaternion[_bones.Count];
        }

        // Restore before Animator evaluation, including when Unity culls the body
        // in first person or stops advancing the idle clip during a local pause.
        internal void Restore()
        {
            if (!_applied) return;
            _applied = false;
            if (_hips == null) return;
            _hips.localPosition = _hipPosition;
            for (int i = 0; i < _bones.Count; i++) _bones[i].localRotation = _rotations[i];
            _left.Restore();
            _right.Restore();
        }

        internal void Apply(EmotePose pose)
        {
            if (pose.Weight <= 0f) return;
            _applied = true;
            _hipPosition = _hips.localPosition;
            for (int i = 0; i < _bones.Count; i++) _rotations[i] = _bones[i].localRotation;
            if (pose.Ski > 0f)
            {
                var left = new Pose(_leftLeg.Tip.position, _leftLeg.Tip.rotation);
                var right = new Pose(_rightLeg.Tip.position, _rightLeg.Tip.rotation);
                float dip = pose.Dip, w = pose.Ski;
                _hips.position -= w * (_frame.up * (.036f + .071f * dip) + _frame.forward * (.045f + .059f * dip));
                _leftLeg.Plant(left, _frame.forward - .12f * _frame.right);
                _rightLeg.Plant(right, _frame.forward + .12f * _frame.right);
                _spine.Rotate(_frame.right, (8f + 6f * dip) * w, Space.World);
                if (_chest != null)
                {
                    _chest.Rotate(_frame.right, (6f + 4f * dip) * w, Space.World);
                    _chest.Rotate(_frame.up, pose.Twist * 7f * w, Space.World);
                }
                _head.Rotate(_frame.right, -(9f + 4f * dip) * w, Space.World);
                pose.Arm(_frame, _leftArm.Root, _leftArm.Joint, _leftArm.Tip, true, false);
                _left.Curl(w, 0f, 0f, w);
            }
            pose.Arm(_frame, _rightArm.Root, _rightArm.Joint, _rightArm.Tip, false, false);
            _right.Curl(pose.Weight, pose.Gesture - pose.Shaka, pose.Shaka, pose.Ski);
        }

        private readonly struct Limb
        {
            internal readonly Transform Root, Joint, Tip;

            internal Limb(Animator animator, HumanBodyBones root, HumanBodyBones joint, HumanBodyBones tip)
            {
                Root = animator.GetBoneTransform(root);
                Joint = animator.GetBoneTransform(joint);
                Tip = animator.GetBoneTransform(tip);
            }

            internal void Plant(Pose foot, Vector3 pole)
            {
                EmotePose.Solve(Root, Joint, Tip, foot.position, pole, 1f);
                Tip.rotation = foot.rotation;
            }
        }

        private sealed class Hand
        {
            private readonly Transform[] _digits = new Transform[5];
            private readonly Quaternion[] _bind = new Quaternion[5];
            private readonly Quaternion[] _before = new Quaternion[5];
            private readonly Vector3[] _scale = new Vector3[5];
            private bool _posed;
            private readonly float _side;

            internal Hand(Transform hand, string suffix)
            {
                _side = suffix == ".R" ? 1f : -1f;
                for (int i = 0; i < 5; ++i)
                {
                    var bone = hand.Find((i == 0 ? "thumb" : "finger" + (5 - i)) + suffix);
                    _digits[i] = bone;
                    if (bone != null) _bind[i] = bone.localRotation;
                }
            }

            internal void Restore()
            {
                if (!_posed) return;
                _posed = false;
                for (int i = 0; i < 5; i++)
                {
                    if (_digits[i] == null) continue;
                    _digits[i].localRotation = _before[i];
                    _digits[i].localScale = _scale[i];
                }
            }

            internal void Curl(float weight, float middle, float shaka, float ski)
            {
                _posed = true;
                float open = shaka / weight;
                for (int i = 0; i < 5; ++i)
                {
                    var digit = _digits[i];
                    if (digit == null) continue;
                    _before[i] = digit.localRotation;
                    _scale[i] = digit.localScale;
                    float straight = i == 2 ? middle / weight : i == 4 ? open : 0f;
                    Quaternion turn = i == 0
                        ? Quaternion.Slerp(Quaternion.Euler(-52f, _side * 18f, _side * 65f),
                            Quaternion.Euler(-8f, 0f, -_side * 27f), open)
                        : Quaternion.Euler(Mathf.Lerp(-126f + 14f * ski / weight, 0f, straight), 0f,
                            i == 4 ? _side * 23f * open : 0f);
                    // One joint replaces three phalanges. Match the projected length
                    // of a bent finger, leaving extended digits at their bind length.
                    if (i == 0)
                    {
                        Vector3 scale = _scale[i];
                        scale.y *= Mathf.Lerp(1f, .63f, weight - shaka);
                        digit.localScale = scale;
                    }
                    else
                    {
                        Vector3 scale = _scale[i];
                        scale.y *= Mathf.Lerp(1f, .44f, weight * (1f - straight));
                        digit.localScale = scale;
                    }
                    digit.localRotation = Quaternion.Slerp(digit.localRotation, turn * _bind[i], weight);
                }
            }
        }
    }
}
