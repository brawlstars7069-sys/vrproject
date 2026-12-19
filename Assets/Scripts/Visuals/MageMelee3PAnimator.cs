using UnityEngine;

namespace MageArena.Visuals
{
    /// <summary>
    /// Expressive 4-hit 3rd-person boxing combo animator for Mage.fbx:
    /// - Combo 0: Right Cross (snappy full-extension straight with torso torque + left chin guard)
    /// - Combo 1: Left Jab (crisp explosive lead straight + right chin guard)
    /// - Combo 2: Left Hook (wide horizontal elbow arc sweeping left-to-right across center)
    /// - Combo 3: Right Uppercut (loaded low dip exploding upward along a rising arc)
    /// Uses closed-form 2-link analytical IK (EmotePose.Solve) + full 5-digit fist clenching
    /// so every punch looks weighty, anatomical, and completely distinct from spellcasting!
    /// </summary>
    internal sealed class MageMelee3PAnimator
    {
        public const int ComboCount = 4;
        private const float PunchDuration = 0.46f;
        private const float GuardHoldDuration = 0.72f;

        private readonly Transform _frame;
        private readonly Transform _spine;
        private readonly Transform _chest;
        private readonly Transform _head;
        private readonly Transform _lUpper, _lLower, _lHand;
        private readonly Transform _rUpper, _rLower, _rHand;
        private readonly FistRig _leftFist;
        private readonly FistRig _rightFist;

        private int _comboStep;
        private float _punchElapsed = 99f;
        private float _guardHoldTimer;
        private float _guardWeight;
        private bool _isPunching;
        private int _debugFreezeStep = -1;
        private float _debugFreezeNormT;

        public bool IsActive => _isPunching || _guardWeight > 0.005f || _debugFreezeStep >= 0;

        public MageMelee3PAnimator(Animator animator, Transform frame)
        {
            _frame = frame;
            if (animator == null || !animator.isHuman) return;

            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            _lUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _lLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _rUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _rLower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            if (_lHand != null) _leftFist = new FistRig(_lHand, ".L");
            if (_rHand != null) _rightFist = new FistRig(_rHand, ".R");
        }

        public void TriggerPunch(int comboStep)
        {
            _debugFreezeStep = -1;
            _comboStep = ((comboStep % ComboCount) + ComboCount) % ComboCount;
            _punchElapsed = 0f;
            _isPunching = true;
            _guardHoldTimer = GuardHoldDuration;
        }

        public void SetDebugFreeze(int comboStep, float normalizedT)
        {
            _debugFreezeStep = comboStep;
            _debugFreezeNormT = Mathf.Clamp01(normalizedT);
            if (comboStep >= 0)
            {
                _comboStep = ((comboStep % ComboCount) + ComboCount) % ComboCount;
                _isPunching = true;
                _guardWeight = 1f;
            }
            else
            {
                _isPunching = false;
                _guardWeight = 0f;
            }
        }

        public void RestoreFingers()
        {
            _leftFist?.Restore();
            _rightFist?.Restore();
        }

        public void Apply(float dt, bool suppressedByOtherPose)
        {
            if (_frame == null || _lUpper == null || _rUpper == null) return;

            if (suppressedByOtherPose && _debugFreezeStep < 0)
            {
                _isPunching = false;
                _guardHoldTimer = 0f;
                _guardWeight = Mathf.Lerp(_guardWeight, 0f, Mathf.Clamp01(dt * 18f));
                return;
            }

            float u = 1f;
            if (_debugFreezeStep >= 0)
            {
                u = _debugFreezeNormT;
                _isPunching = true;
                _guardWeight = 1f;
            }
            else
            {
                if (_isPunching)
                {
                    _punchElapsed += dt;
                    u = Mathf.Clamp01(_punchElapsed / PunchDuration);
                    if (_punchElapsed >= PunchDuration)
                    {
                        _isPunching = false;
                    }
                }

                if (_guardHoldTimer > 0f)
                {
                    _guardHoldTimer = Mathf.Max(0f, _guardHoldTimer - dt);
                }

                bool wantGuard = _isPunching || _guardHoldTimer > 0f;
                float targetGuard = wantGuard ? 1f : 0f;
                float guardSpeed = _isPunching ? 26f : (wantGuard ? 14f : 7.5f);
                _guardWeight = Mathf.Lerp(_guardWeight, targetGuard, Mathf.Clamp01(dt * guardSpeed));
            }

            if (_guardWeight < 0.005f && !_isPunching) return;

            // Evaluate punch envelope:
            // [0.00 .. 0.19] Anticipation (wind-up)
            // [0.19 .. 0.44] Explosive Strike Extension
            // [0.44 .. 0.58] Crisp Impact Hold (makes the punch super readable in 3rd person!)
            // [0.58 .. 1.00] Snappy Elastic Recovery back into Boxer Guard
            float windup = 0f;
            float strike = 0f;
            float punchBlend = 0f;

            if (_isPunching)
            {
                if (u < 0.19f)
                {
                    float t = u / 0.19f;
                    windup = Smooth(t);
                    punchBlend = Smooth(Mathf.Clamp01(u / 0.10f));
                }
                else if (u < 0.44f)
                {
                    float t = (u - 0.19f) / 0.25f;
                    float snap = 1f - Mathf.Pow(1f - t, 3.2f);
                    windup = 1f - snap;
                    strike = snap;
                    punchBlend = 1f;
                }
                else if (u < 0.58f)
                {
                    strike = 1f;
                    punchBlend = 1f;
                }
                else
                {
                    float t = (u - 0.58f) / 0.42f;
                    float ret = Smooth(t);
                    strike = 1f - ret;
                    punchBlend = 1f - ret;
                }
            }

            float poseWeight = Mathf.Max(_guardWeight, punchBlend);

            // Base boxer guard (relative to shoulder positions in character frame space)
            float torsoYaw = 10f * _guardWeight;
            float torsoPitch = 5f * _guardWeight;
            float torsoRoll = 0f;

            Vector3 lGuardOff = new Vector3(0.02f, -0.04f, 0.34f);
            Vector3 rGuardOff = new Vector3(-0.01f, -0.03f, 0.29f);
            Vector3 lPoleLocal = new Vector3(-0.68f, -0.82f, -0.22f);
            Vector3 rPoleLocal = new Vector3(0.68f, -0.82f, -0.22f);

            Vector3 lTargetOff = lGuardOff;
            Vector3 rTargetOff = rGuardOff;
            float lPronation = 0.25f; // 0 = thumb-up vertical fist, 1 = knuckles-up pronated punch, -1 = palm-in uppercut
            float rPronation = 0.25f;

            if (punchBlend > 0.001f)
            {
                switch (_comboStep)
                {
                    case 0: // RIGHT CROSS: explosive straight right punch with strong torso snap
                    {
                        torsoYaw = Mathf.Lerp(torsoYaw, 26f * windup - 32f * strike, punchBlend);
                        torsoPitch = Mathf.Lerp(torsoPitch, -4f * windup + 13f * strike, punchBlend);
                        torsoRoll = Mathf.Lerp(0f, 5f * windup - 6f * strike, punchBlend);

                        Vector3 rWind = new Vector3(0.14f, -0.06f, 0.04f);
                        Vector3 rHit = new Vector3(-0.08f, 0.05f, 0.62f);
                        rTargetOff = BlendWindStrike(rGuardOff, rWind, rHit, windup, strike);
                        rPoleLocal = Vector3.Lerp(rPoleLocal, new Vector3(0.88f, -0.35f, -0.20f), strike);
                        rPronation = Mathf.Lerp(0.25f, 1.0f, strike);

                        // Left hand holds clean chin guard outside torso (zero robe clipping!)
                        Vector3 lProtect = new Vector3(0.02f, 0.02f, 0.29f);
                        lTargetOff = Vector3.Lerp(lGuardOff, lProtect, Mathf.Max(windup * 0.4f, strike));
                        break;
                    }

                    case 1: // LEFT JAB: quick snapping straight left punch + high right guard
                    {
                        torsoYaw = Mathf.Lerp(torsoYaw, -18f * windup + 24f * strike, punchBlend);
                        torsoPitch = Mathf.Lerp(torsoPitch, -3f * windup + 10f * strike, punchBlend);
                        torsoRoll = Mathf.Lerp(0f, -4f * windup + 5f * strike, punchBlend);

                        Vector3 lWind = new Vector3(-0.12f, -0.05f, 0.12f);
                        Vector3 lHit = new Vector3(0.06f, 0.05f, 0.60f);
                        lTargetOff = BlendWindStrike(lGuardOff, lWind, lHit, windup, strike);
                        lPoleLocal = Vector3.Lerp(lPoleLocal, new Vector3(-0.88f, -0.35f, -0.20f), strike);
                        lPronation = Mathf.Lerp(0.25f, 1.0f, strike);

                        Vector3 rProtect = new Vector3(-0.01f, 0.02f, 0.29f);
                        rTargetOff = Vector3.Lerp(rGuardOff, rProtect, Mathf.Max(windup * 0.4f, strike));
                        break;
                    }

                    case 2: // LEFT HOOK: wide horizontal elbow sweep left -> right through center!
                    {
                        torsoYaw = Mathf.Lerp(torsoYaw, -26f * windup + 32f * strike, punchBlend);
                        torsoPitch = Mathf.Lerp(torsoPitch, 4f * windup + 10f * strike, punchBlend);
                        torsoRoll = Mathf.Lerp(0f, -5f * windup + 7f * strike, punchBlend);

                        Vector3 lWind = new Vector3(-0.34f, 0.02f, 0.16f);
                        Vector3 lMidArc = new Vector3(-0.12f, 0.05f, 0.52f);
                        Vector3 lHit = new Vector3(0.24f, 0.05f, 0.48f);

                        if (strike > 0.001f)
                        {
                            // Curved horizontal boxing hook arc (quadratic Bezier from wind -> apex -> follow-through)
                            Vector3 p0 = Vector3.Lerp(lGuardOff, lWind, Mathf.Clamp01(windup + 0.65f));
                            float s = strike;
                            float omt = 1f - s;
                            lTargetOff = omt * omt * p0 + 2f * omt * s * lMidArc + s * s * lHit;
                        }
                        else
                        {
                            lTargetOff = Vector3.Lerp(lGuardOff, lWind, windup);
                        }

                        // Horizontal flared hook elbow!
                        lPoleLocal = Vector3.Lerp(lPoleLocal, new Vector3(-0.96f, 0.16f, -0.18f), Mathf.Max(windup * 0.85f, strike));
                        lPronation = Mathf.Lerp(0.25f, 0.85f, strike);

                        Vector3 rProtect = new Vector3(-0.01f, 0.03f, 0.28f);
                        rTargetOff = Vector3.Lerp(rGuardOff, rProtect, Mathf.Max(windup * 0.6f, strike));
                        break;
                    }

                    default: // RIGHT UPPERCUT: loaded drop at hip exploding upward into opponent's chin!
                    {
                        torsoYaw = Mathf.Lerp(torsoYaw, 24f * windup - 28f * strike, punchBlend);
                        torsoPitch = Mathf.Lerp(torsoPitch, 15f * windup - 9f * strike, punchBlend);
                        torsoRoll = Mathf.Lerp(0f, 10f * windup - 7f * strike, punchBlend);

                        Vector3 rWind = new Vector3(0.14f, -0.32f, 0.16f);
                        Vector3 rMidArc = new Vector3(0.06f, -0.04f, 0.50f);
                        Vector3 rHit = new Vector3(-0.02f, 0.22f, 0.52f);

                        if (strike > 0.001f)
                        {
                            Vector3 p0 = Vector3.Lerp(rGuardOff, rWind, Mathf.Clamp01(windup + 0.70f));
                            float s = strike;
                            float omt = 1f - s;
                            rTargetOff = omt * omt * p0 + 2f * omt * s * rMidArc + s * s * rHit;
                        }
                        else
                        {
                            rTargetOff = Vector3.Lerp(rGuardOff, rWind, windup);
                        }

                        // Low driving elbow pushing straight up under the punch
                        rPoleLocal = Vector3.Lerp(rPoleLocal, new Vector3(0.32f, -0.92f, 0.20f), Mathf.Max(windup, strike));
                        rPronation = Mathf.Lerp(0.25f, -0.85f, strike);

                        Vector3 lProtect = new Vector3(0.02f, 0.02f, 0.28f);
                        lTargetOff = Vector3.Lerp(lGuardOff, lProtect, Mathf.Max(windup * 0.5f, strike));
                        break;
                    }
                }
            }

            // 1. Dynamic torso rotation (spine + chest drive power; head counter-rotates to stay locked onto target!)
            if (_spine != null)
            {
                _spine.Rotate(_frame.up, torsoYaw * 0.42f, Space.World);
                _spine.Rotate(_frame.right, torsoPitch * 0.45f, Space.World);
                _spine.Rotate(_frame.forward, torsoRoll * 0.45f, Space.World);
            }
            if (_chest != null)
            {
                _chest.Rotate(_frame.up, torsoYaw * 0.58f, Space.World);
                _chest.Rotate(_frame.right, torsoPitch * 0.55f, Space.World);
                _chest.Rotate(_frame.forward, torsoRoll * 0.55f, Space.World);
            }
            if (_head != null)
            {
                // Keep eyes locked forward on opponent during torso twist!
                _head.Rotate(_frame.up, -torsoYaw * 0.78f, Space.World);
                _head.Rotate(_frame.right, -torsoPitch * 0.52f, Space.World);
            }

            // 2. Solve both arms in character-frame coordinates with exact 2-link analytical IK
            SolvePunchArm(_lUpper, _lLower, _lHand, lTargetOff, lPoleLocal, isLeft: true, lPronation, poseWeight);
            SolvePunchArm(_rUpper, _rLower, _rHand, rTargetOff, rPoleLocal, isLeft: false, rPronation, poseWeight);

            // 3. Clench both hands into tight anatomical fists!
            float fistWeight = Mathf.Clamp01(poseWeight * 1.15f);
            _leftFist?.Clench(fistWeight);
            _rightFist?.Clench(fistWeight);
        }

        private void SolvePunchArm(
            Transform upper, Transform lower, Transform hand,
            Vector3 shoulderLocalOffset, Vector3 poleLocalDir,
            bool isLeft, float pronation, float blend)
        {
            if (upper == null || lower == null || hand == null || blend <= 0.001f) return;

            Vector3 shoulderLocal = _frame.InverseTransformPoint(upper.position);
            Vector3 goalWorld = _frame.TransformPoint(shoulderLocal + shoulderLocalOffset);
            Vector3 poleWorld = _frame.TransformDirection(poleLocalDir.normalized);

            EmotePose.Solve(upper, lower, hand, goalWorld, poleWorld, blend);

            // Align wrist cleanly along forearm axis so knuckles point along punch direction with zero twist distortion!
            Vector3 foreDir = hand.position - lower.position;
            if (foreDir.sqrMagnitude > 0.0001f)
            {
                foreDir.Normalize();
                float side = isLeft ? -1f : 1f;
                // In Mage.fbx hand rest frame: +Y runs toward knuckles/fingers, -Z is palm face
                Vector3 palmTarget = Vector3.Lerp(
                    -_frame.right * side,                          // Vertical boxing fist (thumb up, palm inward)
                    pronation >= 0f ? -_frame.up : _frame.up,      // Pronated (+1: palm down) or Uppercut (-1: palm up/in)
                    Mathf.Abs(pronation));

                Vector3 orthoPalm = Vector3.ProjectOnPlane(palmTarget, foreDir);
                if (orthoPalm.sqrMagnitude < 0.001f) orthoPalm = Vector3.ProjectOnPlane(-_frame.up, foreDir);
                orthoPalm.Normalize();

                // Forward (+Z) of hand bone is back-of-hand (-palm), Up (+Y) is along fingers (foreDir)
                Quaternion targetHandRot = Quaternion.LookRotation(-orthoPalm, foreDir);
                hand.rotation = Quaternion.Slerp(hand.rotation, targetHandRot, blend);
            }
        }

        private static Vector3 BlendWindStrike(Vector3 guard, Vector3 wind, Vector3 hit, float windup, float strike)
        {
            if (strike > 0.001f)
            {
                return Vector3.Lerp(Vector3.Lerp(guard, wind, Mathf.Clamp01(windup + 0.5f)), hit, strike);
            }
            return Vector3.Lerp(guard, wind, windup);
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private sealed class FistRig
        {
            private readonly Transform[] _digits = new Transform[5];
            private readonly Quaternion[] _bind = new Quaternion[5];
            private readonly Quaternion[] _before = new Quaternion[5];
            private readonly Vector3[] _beforeScale = new Vector3[5];
            private readonly float _side;
            private bool _posed;

            public FistRig(Transform hand, string suffix)
            {
                _side = suffix == ".R" ? 1f : -1f;
                for (int i = 0; i < 5; i++)
                {
                    var bone = hand.Find((i == 0 ? "thumb" : "finger" + (5 - i)) + suffix);
                    _digits[i] = bone;
                    if (bone != null) _bind[i] = bone.localRotation;
                }
            }

            public void Restore()
            {
                if (!_posed) return;
                _posed = false;
                for (int i = 0; i < 5; i++)
                {
                    if (_digits[i] == null) continue;
                    _digits[i].localRotation = _before[i];
                    _digits[i].localScale = _beforeScale[i];
                }
            }

            public void Clench(float weight)
            {
                if (weight <= 0.005f) return;
                _posed = true;
                for (int i = 0; i < 5; i++)
                {
                    var d = _digits[i];
                    if (d == null) continue;
                    _before[i] = d.localRotation;
                    _beforeScale[i] = d.localScale;

                    Quaternion curl = i == 0
                        ? Quaternion.Euler(-58f, _side * 28f, _side * 78f)
                        : Quaternion.Euler(-142f, 0f, 0f);
                    d.localRotation = Quaternion.Slerp(_before[i], _bind[i] * curl, weight);

                    Vector3 sc = _beforeScale[i];
                    sc.y *= Mathf.Lerp(1f, i == 0 ? 0.56f : 0.34f, weight);
                    d.localScale = sc;
                }
            }
        }
    }
}
