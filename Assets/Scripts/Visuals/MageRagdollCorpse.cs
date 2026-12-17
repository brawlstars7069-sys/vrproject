using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;
using MageArena.Magic;

namespace MageArena.Visuals
{
    /// <summary>
    /// Helper tag attached to each ragdoll limb collider so living players (CharacterController)
    /// and spells can kick, punt, or launch individual limbs cleanly.
    /// </summary>
    public class MageRagdollLimb : MonoBehaviour
    {
        public MageRagdollCorpse Corpse { get; set; }
        public Rigidbody Body { get; set; }
    }

    /// <summary>
    /// Full Humanoid ragdoll corpse spawned at the exact pose of a dying Mage.
    /// - Persists until the owning player respawns (or disconnects).
    /// - Exaggerates the killing spell's directional/vertical/spin impulse (e.g. Fire Tornado rockets the body sky-high!).
    /// - Reacts physically to ongoing spells, explosions, tornadoes, melee hits, and kicks from living players.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class MageRagdollCorpse : MonoBehaviour
    {
        private const string DeathSfxResourcePath = "Audio/SFX/death_goldaaa";
        private static readonly List<MageRagdollCorpse> ActiveCorpses = new List<MageRagdollCorpse>();
        private static AudioClip _cachedDeathClip;

        private readonly List<Rigidbody> _bodies = new List<Rigidbody>(12);
        private readonly List<Collider> _colliders = new List<Collider>(12);
        private Rigidbody _hipsBody;
        private float _lastKickTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveCorpses.Clear();
            _cachedDeathClip = null;
        }

        private void OnEnable()
        {
            if (!ActiveCorpses.Contains(this)) ActiveCorpses.Add(this);
        }

        private void OnDisable()
        {
            ActiveCorpses.Remove(this);
        }

        private void OnDestroy()
        {
            ActiveCorpses.Remove(this);
        }

        public Vector3 CenterPosition => _hipsBody != null ? _hipsBody.worldCenterOfMass : transform.position + Vector3.up * 0.8f;

        public static void PlayDeathSoundAt(Vector3 position)
        {
            if (_cachedDeathClip == null)
            {
                _cachedDeathClip = Resources.Load<AudioClip>(DeathSfxResourcePath);
            }
            if (_cachedDeathClip != null)
            {
                SpellAudioPlayer.PlayAt(
                    _cachedDeathClip,
                    position + Vector3.up * 1.2f,
                    volume: 0.88f,
                    pitchMin: 0.96f,
                    pitchMax: 1.04f,
                    spatialBlend: 0.85f,
                    minDistance: 4.5f,
                    maxDistance: 54f);
            }
        }

        /// <summary>
        /// Spawns a ragdoll clone matching the live MageVisualSync's exact world pose and team robe material,
        /// then blasts it with the exaggerated killing-spell impulse and plays the death sound.
        /// </summary>
        public static MageRagdollCorpse SpawnFromVisual(MageVisualSync sourceVisual, Vector3 deathImpulse, Vector3 deathTorque)
        {
            if (sourceVisual == null) return null;

            Vector3 spawnPos = sourceVisual.transform.position;
            Quaternion spawnRot = sourceVisual.transform.rotation;
            PlayDeathSoundAt(spawnPos);

            GameObject clone = Instantiate(sourceVisual.gameObject, spawnPos, spawnRot);
            clone.name = $"{sourceVisual.gameObject.name}_RagdollCorpse";
            clone.transform.localScale = sourceVisual.transform.lossyScale;
            clone.SetActive(true);

            // Strip live gameplay/animation-sync components from the corpse clone
            foreach (var vs in clone.GetComponentsInChildren<MageVisualSync>(true)) DestroyImmediate(vs);
            foreach (var cp in clone.GetComponentsInChildren<MageClothPhysics>(true)) DestroyImmediate(cp);
            foreach (var cc in clone.GetComponentsInChildren<CharacterController>(true)) DestroyImmediate(cc);
            foreach (var col in clone.GetComponentsInChildren<Collider>(true)) DestroyImmediate(col);
            foreach (var rb in clone.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);

            // Ensure all skinned meshes are visible in 3D (even if local player died in 1st-person ShadowsOnly mode!)
            foreach (var smr in clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.shadowCastingMode = ShadowCastingMode.On;
                smr.updateWhenOffscreen = true;
            }
            foreach (var mr in clone.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.shadowCastingMode = ShadowCastingMode.On;
            }

            var corpse = clone.AddComponent<MageRagdollCorpse>();
            corpse.BuildHumanoidRagdoll(clone.GetComponentInChildren<Animator>(true));

            // Apply exaggerated initial death impulse so killing spells send the body flying dramatically!
            corpse.ApplyImpulse(deathImpulse, deathTorque);
            return corpse;
        }

        private void BuildHumanoidRagdoll(Animator anim)
        {
            if (anim == null || !anim.isHuman)
            {
                // Fallback single-body ragdoll if non-humanoid
                var rootRb = gameObject.AddComponent<Rigidbody>();
                rootRb.mass = 45f;
                var cap = gameObject.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, 0.9f, 0f);
                cap.radius = 0.32f;
                cap.height = 1.7f;
                RegisterLimb(gameObject, rootRb, cap);
                _hipsBody = rootRb;
                if (anim != null) anim.enabled = false;
                return;
            }

            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            Transform lUpArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lLoArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Transform rUpArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform rLoArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform lUpLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform lLoLeg = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            Transform rUpLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform rLoLeg = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);

            // Disable Animator now that we've cached all bone transforms in their exact death pose
            anim.enabled = false;

            if (hips == null) return;

            // Root Hips
            _hipsBody = AddBoxLimb(hips, null, mass: 14f, size: new Vector3(0.32f, 0.22f, 0.24f), continuous: true);

            // Torso (Chest or Spine)
            Transform torsoBone = chest != null ? chest : spine;
            Rigidbody torsoRb = _hipsBody;
            if (torsoBone != null)
            {
                torsoRb = AddBoxLimb(torsoBone, _hipsBody, mass: 16f, size: new Vector3(0.34f, 0.34f, 0.24f), continuous: true,
                    lowTwist: -25f, highTwist: 25f, swing1: 30f, swing2: 25f);
            }

            // Head
            if (head != null)
            {
                AddSphereLimb(head, torsoRb, mass: 4.5f, radius: 0.14f,
                    lowTwist: -35f, highTwist: 35f, swing1: 35f, swing2: 30f);
            }

            // Arms
            if (lUpArm != null)
            {
                var lua = AddCapsuleLimb(lUpArm, torsoRb, lLoArm, mass: 3f, radius: 0.075f, defaultLen: 0.28f,
                    lowTwist: -55f, highTwist: 55f, swing1: 75f, swing2: 65f);
                if (lLoArm != null)
                    AddCapsuleLimb(lLoArm, lua, null, mass: 2f, radius: 0.065f, defaultLen: 0.26f,
                        lowTwist: -10f, highTwist: 95f, swing1: 15f, swing2: 15f);
            }

            if (rUpArm != null)
            {
                var rua = AddCapsuleLimb(rUpArm, torsoRb, rLoArm, mass: 3f, radius: 0.075f, defaultLen: 0.28f,
                    lowTwist: -55f, highTwist: 55f, swing1: 75f, swing2: 65f);
                if (rLoArm != null)
                    AddCapsuleLimb(rLoArm, rua, null, mass: 2f, radius: 0.065f, defaultLen: 0.26f,
                        lowTwist: -10f, highTwist: 95f, swing1: 15f, swing2: 15f);
            }

            // Legs
            if (lUpLeg != null)
            {
                var lul = AddCapsuleLimb(lUpLeg, _hipsBody, lLoLeg, mass: 6f, radius: 0.095f, defaultLen: 0.42f,
                    lowTwist: -25f, highTwist: 70f, swing1: 45f, swing2: 30f);
                if (lLoLeg != null)
                    AddCapsuleLimb(lLoLeg, lul, null, mass: 4f, radius: 0.08f, defaultLen: 0.40f,
                        lowTwist: -95f, highTwist: 5f, swing1: 12f, swing2: 12f);
            }

            if (rUpLeg != null)
            {
                var rul = AddCapsuleLimb(rUpLeg, _hipsBody, rLoLeg, mass: 6f, radius: 0.095f, defaultLen: 0.42f,
                    lowTwist: -25f, highTwist: 70f, swing1: 45f, swing2: 30f);
                if (rLoLeg != null)
                    AddCapsuleLimb(rLoLeg, rul, null, mass: 4f, radius: 0.08f, defaultLen: 0.40f,
                        lowTwist: -95f, highTwist: 5f, swing1: 12f, swing2: 12f);
            }

            // Ignore self-collisions between limbs of the same ragdoll so it settles smoothly without jitter
            for (int i = 0; i < _colliders.Count; i++)
            {
                for (int j = i + 1; j < _colliders.Count; j++)
                {
                    Physics.IgnoreCollision(_colliders[i], _colliders[j], true);
                }
            }
        }

        private Rigidbody AddBoxLimb(
            Transform bone, Rigidbody connectedBody, float mass, Vector3 size, bool continuous = false,
            float lowTwist = -20f, float highTwist = 20f, float swing1 = 25f, float swing2 = 25f)
        {
            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.55f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = continuous ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;

            var col = bone.gameObject.AddComponent<BoxCollider>();
            col.size = size;
            col.center = Vector3.zero;

            if (connectedBody != null)
            {
                AttachJoint(bone.gameObject, connectedBody, lowTwist, highTwist, swing1, swing2);
            }
            RegisterLimb(bone.gameObject, rb, col);
            return rb;
        }

        private Rigidbody AddSphereLimb(
            Transform bone, Rigidbody connectedBody, float mass, float radius,
            float lowTwist, float highTwist, float swing1, float swing2)
        {
            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var col = bone.gameObject.AddComponent<SphereCollider>();
            col.radius = radius;
            col.center = new Vector3(0f, radius * 0.5f, 0f);

            if (connectedBody != null)
            {
                AttachJoint(bone.gameObject, connectedBody, lowTwist, highTwist, swing1, swing2);
            }
            RegisterLimb(bone.gameObject, rb, col);
            return rb;
        }

        private Rigidbody AddCapsuleLimb(
            Transform bone, Rigidbody connectedBody, Transform childBone, float mass, float radius, float defaultLen,
            float lowTwist, float highTwist, float swing1, float swing2)
        {
            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.55f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var col = bone.gameObject.AddComponent<CapsuleCollider>();
            col.radius = radius;

            Vector3 localDir = Vector3.up;
            float len = defaultLen;
            if (childBone != null)
            {
                Vector3 toChild = bone.InverseTransformPoint(childBone.position);
                if (toChild.magnitude > 0.05f)
                {
                    len = Mathf.Clamp(toChild.magnitude, radius * 2f + 0.02f, 0.55f);
                    localDir = toChild.normalized;
                }
            }

            // Align capsule direction to dominant local axis
            float ax = Mathf.Abs(localDir.x);
            float ay = Mathf.Abs(localDir.y);
            float az = Mathf.Abs(localDir.z);
            if (ax >= ay && ax >= az) col.direction = 0;
            else if (ay >= ax && ay >= az) col.direction = 1;
            else col.direction = 2;

            col.height = len;
            col.center = localDir * (len * 0.5f);

            if (connectedBody != null)
            {
                AttachJoint(bone.gameObject, connectedBody, lowTwist, highTwist, swing1, swing2);
            }
            RegisterLimb(bone.gameObject, rb, col);
            return rb;
        }

        private static void AttachJoint(GameObject go, Rigidbody connectedBody, float lowTwist, float highTwist, float swing1, float swing2)
        {
            var j = go.AddComponent<CharacterJoint>();
            j.connectedBody = connectedBody;
            j.enableProjection = true;
            j.projectionDistance = 0.05f;
            j.projectionAngle = 15f;
            j.lowTwistLimit = new SoftJointLimit { limit = lowTwist };
            j.highTwistLimit = new SoftJointLimit { limit = highTwist };
            j.swing1Limit = new SoftJointLimit { limit = swing1 };
            j.swing2Limit = new SoftJointLimit { limit = swing2 };
        }

        private void RegisterLimb(GameObject go, Rigidbody rb, Collider col)
        {
            var tag = go.AddComponent<MageRagdollLimb>();
            tag.Corpse = this;
            tag.Body = rb;
            _bodies.Add(rb);
            _colliders.Add(col);
        }

        /// <summary>
        /// Applies an exaggerated velocity impulse & dramatic spin across all ragdoll bones.
        /// </summary>
        public void ApplyImpulse(Vector3 velocityImpulse, Vector3 angularTorque)
        {
            if (velocityImpulse.sqrMagnitude < 0.01f)
            {
                velocityImpulse = Vector3.up * 4.5f + Random.onUnitSphere * 3.0f;
            }
            if (angularTorque.sqrMagnitude < 0.01f)
            {
                angularTorque = Random.onUnitSphere * 9f;
            }

            for (int i = 0; i < _bodies.Count; i++)
            {
                var rb = _bodies[i];
                if (rb == null) continue;
                rb.AddForce(velocityImpulse, ForceMode.VelocityChange);
                rb.AddTorque(angularTorque, ForceMode.VelocityChange);
            }
        }

        /// <summary>
        /// Called when a living player runs, sprints, or slides into a ragdoll limb so they can kick/punt the corpse!
        /// </summary>
        public void ApplyPlayerKick(Rigidbody hitLimb, Vector3 kickVelocity)
        {
            if (Time.time - _lastKickTime < 0.14f) return;
            _lastKickTime = Time.time;

            Vector3 kick = kickVelocity + Vector3.up * Mathf.Clamp(kickVelocity.magnitude * 0.42f, 2.2f, 6.5f);
            if (hitLimb != null)
            {
                hitLimb.AddForce(kick * 1.45f, ForceMode.VelocityChange);
                hitLimb.AddTorque(Random.onUnitSphere * 8f, ForceMode.VelocityChange);
            }
            if (_hipsBody != null && _hipsBody != hitLimb)
            {
                _hipsBody.AddForce(kick * 0.75f, ForceMode.VelocityChange);
            }
        }

        /// <summary>
        /// Broadcasts an area spell blast / explosion / vortex impulse to all active ragdoll corpses within radius!
        /// </summary>
        public static void ApplyAreaImpulseToCorpses(Vector3 origin, float radius, float radialSpeed, float upwardSpeed, float spinSpeed = 12f)
        {
            if (ActiveCorpses.Count == 0) return;
            float rSq = radius * radius;
            for (int i = ActiveCorpses.Count - 1; i >= 0; i--)
            {
                var corpse = ActiveCorpses[i];
                if (corpse == null) { ActiveCorpses.RemoveAt(i); continue; }
                Vector3 delta = corpse.CenterPosition - origin;
                float distSq = delta.sqrMagnitude;
                if (distSq > rSq) continue;

                float dist = Mathf.Sqrt(distSq);
                float falloff = Mathf.Clamp01(1f - (dist / Mathf.Max(0.5f, radius)) * 0.45f);
                Vector3 flatDir = new Vector3(delta.x, 0f, delta.z);
                if (flatDir.sqrMagnitude < 0.01f) flatDir = Random.onUnitSphere;
                flatDir.y = 0f;
                flatDir.Normalize();

                Vector3 imp = (flatDir * radialSpeed + Vector3.up * upwardSpeed) * falloff;
                corpse.ApplyImpulse(imp, Random.onUnitSphere * (spinSpeed * falloff));
            }
        }

        /// <summary>
        /// Applies a directional spell/melee impulse to any active ragdoll corpse near hitPoint.
        /// </summary>
        public static void ApplyDirectionalImpulseToCorpses(Vector3 hitPoint, float radius, Vector3 impulse, float spinSpeed = 12f)
        {
            if (ActiveCorpses.Count == 0) return;
            float rSq = radius * radius;
            for (int i = ActiveCorpses.Count - 1; i >= 0; i--)
            {
                var corpse = ActiveCorpses[i];
                if (corpse == null) { ActiveCorpses.RemoveAt(i); continue; }
                if ((corpse.CenterPosition - hitPoint).sqrMagnitude <= rSq)
                {
                    corpse.ApplyImpulse(impulse, Random.onUnitSphere * spinSpeed);
                }
            }
        }
    }
}
