using System.Collections.Generic;
using UnityEngine;

namespace MageArena.World
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class RavenFlockManager : MonoBehaviour
    {
        public static RavenFlockManager Instance { get; private set; }

        [Header("Flock Area")]
        [SerializeField] private Vector3 flockCenter = new Vector3(0f, 11f, 6f);
        [SerializeField] private float minOrbitRadius = 9f;
        [SerializeField] private float maxOrbitRadius = 21f;
        [SerializeField] private Transform[] perches;
        [SerializeField] private Transform playerTransform;

        private readonly List<RavenAI> _ravens = new List<RavenAI>();
        private readonly HashSet<Transform> _occupiedPerches = new HashSet<Transform>();

        public Vector3 FlockCenter => flockCenter;
        public float MinOrbitRadius => minOrbitRadius;
        public float MaxOrbitRadius => maxOrbitRadius;
        public Transform PlayerTransform => playerTransform;
        public IReadOnlyList<RavenAI> Ravens => _ravens;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private float _playerRefreshTimer;
        private readonly List<Transform> _trackedPlayers = new List<Transform>();

        public Transform GetClosestPlayerTransform(Vector3 fromPos)
        {
            _playerRefreshTimer -= Time.deltaTime;
            if (_playerRefreshTimer <= 0f || _trackedPlayers.Count == 0)
            {
                _playerRefreshTimer = 1.0f;
                _trackedPlayers.Clear();
                if (playerTransform != null && playerTransform.gameObject.activeInHierarchy)
                {
                    _trackedPlayers.Add(playerTransform);
                }
                foreach (var m in FindObjectsByType<MageArena.Movement.MageMovementController>())
                {
                    if (m != null && m.gameObject.activeInHierarchy && !_trackedPlayers.Contains(m.transform))
                    {
                        _trackedPlayers.Add(m.transform);
                    }
                }
            }

            Transform best = playerTransform;
            float bestDistSq = best != null ? (best.position - fromPos).sqrMagnitude : float.MaxValue;
            for (int i = 0; i < _trackedPlayers.Count; i++)
            {
                Transform t = _trackedPlayers[i];
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                float dSq = (t.position - fromPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = t;
                }
            }
            return best;
        }

        private void Awake()
        {
            Instance = this;
            if (playerTransform == null)
            {
                var p = GameObject.Find("Player");
                if (p != null) playerTransform = p.transform;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void RegisterRaven(RavenAI raven)
        {
            if (raven != null && !_ravens.Contains(raven))
            {
                _ravens.Add(raven);
            }
        }

        public void ClaimPerch(Transform perch)
        {
            if (perch != null) _occupiedPerches.Add(perch);
        }

        public void ReleasePerch(Transform perch)
        {
            if (perch != null) _occupiedPerches.Remove(perch);
        }

        public Transform FindFreePerchAwayFrom(Vector3 avoidPos, float minAvoidDist = 8.5f)
        {
            if (perches == null || perches.Length == 0) return null;

            Transform best = null;
            float bestScore = float.MinValue;

            for (int i = 0; i < perches.Length; i++)
            {
                Transform p = perches[i];
                if (p == null || _occupiedPerches.Contains(p)) continue;

                float dist = Vector3.Distance(p.position, avoidPos);
                if (dist < minAvoidDist) continue;

                // Favor free perches with a slight random jitter so ravens rotate naturally
                float score = dist * 0.25f + Random.Range(0f, 8f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }

            return best;
        }

        public void AlertArea(Vector3 origin, float radius)
        {
            float rSq = radius * radius;
            for (int i = 0; i < _ravens.Count; i++)
            {
                RavenAI raven = _ravens[i];
                if (raven == null) continue;
                if ((raven.transform.position - origin).sqrMagnitude <= rSq)
                {
                    raven.Startle(origin, propagateToNeighbors: false);
                }
            }
        }

        public void AlertAll(Vector3 origin)
        {
            for (int i = 0; i < _ravens.Count; i++)
            {
                if (_ravens[i] != null) _ravens[i].Startle(origin, propagateToNeighbors: false);
            }
        }

        public void SetPerches(Transform[] newPerches)
        {
            perches = newPerches;
        }
    }
}
