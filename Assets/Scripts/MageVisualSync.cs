using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using MageArena.Movement;

namespace MageArena.Visuals
{
    public class MageVisualSync : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MageMovementController movement;
        [SerializeField] private Animator animator;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Renderer[] bodyRenderers;

        [Header("First / Third Person Toggle (V)")]
        [SerializeField] private bool thirdPersonView = false;
        [SerializeField] private Vector3 firstPersonCamLocalPos = new Vector3(0f, 1.7f, 0f);
        [SerializeField] private Vector3 thirdPersonCamOffset = new Vector3(0.45f, 1.85f, -3.2f);
        [SerializeField] private float cameraLerpSpeed = 12f;

        [Header("Robe Skirt Avoidance")]
        [SerializeField] private float skirtMaxPushAngle = 55f;
        [SerializeField] private float skirtSmoothSpeed = 16f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int IsSlidingHash = Animator.StringToHash("IsSliding");
        private static readonly int IsCrouchingHash = Animator.StringToHash("IsCrouching");
        private static readonly int IsMantlingHash = Animator.StringToHash("IsMantling");

        private Transform _hips;
        private Transform[] _legPoints;
        private readonly List<Transform> _skirtBones = new List<Transform>();
        private readonly List<Quaternion> _skirtBaseLocalRots = new List<Quaternion>();
        private float[] _skirtCurrentAngles;

        private void Awake()
        {
            if (movement == null) movement = GetComponentInParent<MageMovementController>();
            if (animator == null) animator = GetComponent<Animator>();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (bodyRenderers == null || bodyRenderers.Length == 0)
            {
                bodyRenderers = GetComponentsInChildren<Renderer>(true);
            }

            CacheSkirtAndLegBones();
            ApplyVisibilityMode();
        }

        private void CacheSkirtAndLegBones()
        {
            _skirtBones.Clear();
            _skirtBaseLocalRots.Clear();

            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("skirt.") && !t.name.StartsWith("skirt_tip"))
                {
                    _skirtBones.Add(t);
                    _skirtBaseLocalRots.Add(t.localRotation);
                }
            }
            _skirtCurrentAngles = new float[_skirtBones.Count];

            if (animator != null && animator.isHuman)
            {
                _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var pts = new List<Transform>();
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg));
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.RightLowerLeg));
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.LeftFoot));
                AddIfNotNull(pts, animator.GetBoneTransform(HumanBodyBones.RightFoot));
                _legPoints = pts.ToArray();
            }
        }

        private static void AddIfNotNull(List<Transform> list, Transform t)
        {
            if (t != null) list.Add(t);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame)
            {
                thirdPersonView = !thirdPersonView;
                ApplyVisibilityMode();
            }

            if (movement != null && animator != null && animator.runtimeAnimatorController != null && animator.enabled)
            {
                MovementState st = movement.CurrentState;
                animator.SetFloat(SpeedHash, movement.HorizontalSpeed, 0.08f, Time.deltaTime);
                animator.SetBool(IsGroundedHash, movement.IsGrounded);
                animator.SetBool(IsSlidingHash, st == MovementState.Slide);
                animator.SetBool(IsCrouchingHash, st == MovementState.Crouch);
                animator.SetBool(IsMantlingHash, st == MovementState.Mantle);
            }

            if (cameraTransform != null && thirdPersonView)
            {
                cameraTransform.localPosition = Vector3.Lerp(
                    cameraTransform.localPosition,
                    thirdPersonCamOffset,
                    cameraLerpSpeed * Time.deltaTime);
            }
        }

        private void LateUpdate()
        {
            if (_hips == null || _legPoints == null || _skirtBones.Count == 0) return;

            Vector3 hipsPos = _hips.position;
            float speedFactor = movement != null ? Mathf.Clamp01(movement.HorizontalSpeed / 10.5f) : 0f;

            for (int i = 0; i < _skirtBones.Count; i++)
            {
                Transform skirt = _skirtBones[i];
                if (skirt == null) continue;

                // Reset to base local rotation before calculating outward push
                skirt.localRotation = _skirtBaseLocalRots[i];

                Vector3 skirtDirXZ = skirt.position - hipsPos;
                skirtDirXZ.y = 0f;
                if (skirtDirXZ.sqrMagnitude < 0.0001f) continue;
                skirtDirXZ.Normalize();

                float targetAngle = speedFactor * 10f;

                for (int j = 0; j < _legPoints.Length; j++)
                {
                    Transform leg = _legPoints[j];
                    if (leg == null) continue;

                    Vector3 legOffset = leg.position - hipsPos;
                    Vector3 legXZ = new Vector3(legOffset.x, 0f, legOffset.z);
                    float radialDist = legXZ.magnitude;
                    if (radialDist < 0.08f) continue;

                    float alignment = Vector3.Dot(skirtDirXZ, legXZ / radialDist);
                    if (alignment > 0.25f)
                    {
                        float push = Mathf.Clamp((radialDist - 0.12f) * 145f * alignment, 0f, skirtMaxPushAngle);
                        if (push > targetAngle)
                        {
                            targetAngle = push;
                        }
                    }
                }

                _skirtCurrentAngles[i] = Mathf.Lerp(_skirtCurrentAngles[i], targetAngle, skirtSmoothSpeed * Time.deltaTime);

                if (_skirtCurrentAngles[i] > 0.5f)
                {
                    // Rotate outward around horizontal tangent perpendicular to skirtDirXZ
                    Vector3 pushAxis = Vector3.Cross(Vector3.up, skirtDirXZ).normalized;
                    skirt.Rotate(pushAxis, -_skirtCurrentAngles[i], Space.World);
                }
            }
        }

        private void ApplyVisibilityMode()
        {
            if (bodyRenderers == null) return;

            ShadowCastingMode mode = thirdPersonView ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (Renderer r in bodyRenderers)
            {
                if (r != null)
                {
                    r.shadowCastingMode = mode;
                }
            }

            if (cameraTransform != null && !thirdPersonView)
            {
                cameraTransform.localPosition = firstPersonCamLocalPos;
            }
        }
    }
}
