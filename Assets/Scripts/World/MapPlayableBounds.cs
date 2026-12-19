using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace MageArena.World
{
    /// <summary>
    /// Computes and caches the safe playable 3D boundary box for the current arena/CTF map
    /// using the main playable Terrain and any invisible perimeter BoxCollider walls.
    /// Used by Telekinesis, PhysicalProp, and self-levitation to guarantee NO player or prop
    /// can ever be dragged into perimeter walls, below ground, or outside the map.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class MapPlayableBounds : MonoBehaviour
    {
        private static MapPlayableBounds _instance;

        [Header("Computed Playable Bounds")]
        [SerializeField] private bool hasManualBounds;
        [SerializeField] private Bounds playableBounds = new Bounds(new Vector3(0f, 12f, -11f), new Vector3(62f, 28f, 194f));
        [SerializeField] private float minFloorY = -0.25f;
        [SerializeField] private float maxCeilingY = 26f;

        private Terrain _mainTerrain;

        public static MapPlayableBounds Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<MapPlayableBounds>();
                    if (_instance == null)
                    {
                        var go = new GameObject("MapPlayableBounds");
                        _instance = go.AddComponent<MapPlayableBounds>();
                    }
                }
                return _instance;
            }
        }

        public Bounds PlayableBounds => playableBounds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            if (!hasManualBounds)
            {
                RecomputeBoundsFromScene();
            }
            else
            {
                FindMainTerrain();
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void FindMainTerrain()
        {
            var named = GameObject.Find("Terrain");
            if (named != null)
            {
                _mainTerrain = named.GetComponent<Terrain>();
            }
            if (_mainTerrain == null)
            {
                foreach (var t in FindObjectsByType<Terrain>(FindObjectsInactive.Exclude))
                {
                    if (t != null && !t.name.Contains("Background"))
                    {
                        _mainTerrain = t;
                        break;
                    }
                }
            }
        }

        public void RecomputeBoundsFromScene()
        {
            FindMainTerrain();

            float minX = -32f, maxX = 32f, minZ = -110f, maxZ = 88f;
            float baseMinY = -0.35f;
            float baseMaxY = 26f;

            if (_mainTerrain != null && _mainTerrain.terrainData != null)
            {
                Vector3 tp = _mainTerrain.transform.position;
                Vector3 ts = _mainTerrain.terrainData.size;
                // Inset slightly inside terrain edges so nothing sits right on the precipice
                minX = tp.x + 1.25f;
                maxX = tp.x + ts.x - 1.25f;
                minZ = tp.z + 1.25f;
                maxZ = tp.z + ts.z - 1.25f;
                baseMinY = tp.y - 0.35f;
                baseMaxY = tp.y + Mathf.Max(22f, ts.y + 14f);
            }
            else
            {
                // Fallback for non-terrain arenas: encapsulate spawns + flags with safe margin
                var spawns = FindObjectsByType<MultiplayerSpawnPoint>(FindObjectsInactive.Include);
                if (spawns != null && spawns.Length > 0)
                {
                    Bounds sb = new Bounds(spawns[0].transform.position, Vector3.one * 10f);
                    for (int i = 1; i < spawns.Length; i++) sb.Encapsulate(spawns[i].transform.position);
                    sb.Expand(new Vector3(30f, 24f, 30f));
                    minX = sb.min.x; maxX = sb.max.x;
                    minZ = sb.min.z; maxZ = sb.max.z;
                    baseMinY = sb.min.y - 1f;
                    baseMaxY = sb.max.y + 16f;
                }
            }

            // Refine inward against invisible perimeter walls (disabled MeshRenderer + tall BoxCollider)
            Vector3 centerApprox = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
            foreach (var bc in FindObjectsByType<BoxCollider>(FindObjectsInactive.Exclude))
            {
                if (bc == null || bc.isTrigger || !bc.enabled) continue;
                var mr = bc.GetComponent<MeshRenderer>();
                bool isInvisibleWall = (mr == null || !mr.enabled)
                    && (bc.gameObject.name.StartsWith("Cube") || bc.gameObject.name.Contains("Wall") || bc.gameObject.name.Contains("Boundary"))
                    && bc.bounds.size.y >= 3.0f
                    && (bc.bounds.size.x >= 6.0f || bc.bounds.size.z >= 6.0f);
                if (!isInvisibleWall) continue;

                Bounds wb = bc.bounds;
                // Only tighten perimeter walls that form the outer envelope (not interior dividers)
                if (wb.size.z > wb.size.x * 2.2f)
                {
                    // Runs along Z -> bounds X side
                    if (wb.center.x < centerApprox.x - 10f && wb.max.x < centerApprox.x - 8f)
                        minX = Mathf.Max(minX, wb.max.x + 0.35f);
                    else if (wb.center.x > centerApprox.x + 10f && wb.min.x > centerApprox.x + 8f)
                        maxX = Mathf.Min(maxX, wb.min.x - 0.35f);
                }
                else if (wb.size.x > wb.size.z * 2.2f)
                {
                    // Runs along X -> bounds Z end
                    if (wb.center.z < centerApprox.z - 20f && wb.max.z < centerApprox.z - 15f)
                        minZ = Mathf.Max(minZ, wb.max.z + 0.35f);
                    else if (wb.center.z > centerApprox.z + 20f && wb.min.z > centerApprox.z + 15f)
                        maxZ = Mathf.Min(maxZ, wb.min.z - 0.35f);
                }
            }

            // Guarantee non-degenerate volume
            if (maxX - minX < 10f) { minX = -25f; maxX = 25f; }
            if (maxZ - minZ < 10f) { minZ = -80f; maxZ = 80f; }

            minFloorY = baseMinY;
            maxCeilingY = baseMaxY;
            Vector3 c = new Vector3((minX + maxX) * 0.5f, (minFloorY + maxCeilingY) * 0.5f, (minZ + maxZ) * 0.5f);
            Vector3 s = new Vector3(maxX - minX, maxCeilingY - minFloorY, maxZ - minZ);
            playableBounds = new Bounds(c, s);
        }

        public float SampleFloorY(Vector3 worldPos)
        {
            float floorY = minFloorY + 0.35f;
            if (_mainTerrain != null)
            {
                floorY = _mainTerrain.SampleHeight(worldPos) + _mainTerrain.transform.position.y;
            }

            RaycastHit[] hits = Physics.RaycastAll(
                new Vector3(worldPos.x, Mathf.Max(worldPos.y + 1.5f, floorY + 2.5f), worldPos.z),
                Vector3.down,
                32f,
                ~0,
                QueryTriggerInteraction.Ignore);

            if (hits != null && hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var h in hits)
                {
                    if (h.collider == null) continue;
                    if (h.collider.GetComponentInParent<MageArena.Combat.CombatTarget>() != null) continue;
                    if (h.collider.GetComponentInParent<PhysicalProp>() != null) continue;
                    if (h.collider.GetComponentInParent<MageArena.Visuals.MageRagdollCorpse>() != null) continue;
                    if (h.normal.y < 0.45f) continue;
                    if (h.point.y <= worldPos.y + 1.2f)
                    {
                        return Mathf.Max(floorY, h.point.y);
                    }
                }
            }
            return floorY;
        }

        public bool IsInsidePlayableXZ(Vector3 worldPos, float margin = 0.5f)
        {
            Vector3 min = playableBounds.min;
            Vector3 max = playableBounds.max;
            return worldPos.x >= min.x + margin && worldPos.x <= max.x - margin
                && worldPos.z >= min.z + margin && worldPos.z <= max.z - margin;
        }

        public bool IsInsidePlayable(Vector3 worldPos, float margin = 0.5f)
        {
            Vector3 min = playableBounds.min;
            Vector3 max = playableBounds.max;
            return worldPos.x >= min.x + margin && worldPos.x <= max.x - margin
                && worldPos.z >= min.z + margin && worldPos.z <= max.z - margin
                && worldPos.y >= minFloorY - 0.5f && worldPos.y <= maxCeilingY;
        }

        public Vector3 ClampInsideBounds(Vector3 worldPos, float horizontalMargin = 0.65f, float minAboveFloor = 0.15f, float maxHeightAboveFloor = 14f)
        {
            Vector3 min = playableBounds.min;
            Vector3 max = playableBounds.max;

            float x = Mathf.Clamp(worldPos.x, min.x + horizontalMargin, max.x - horizontalMargin);
            float z = Mathf.Clamp(worldPos.z, min.z + horizontalMargin, max.z - horizontalMargin);
            float floorY = SampleFloorY(new Vector3(x, worldPos.y, z));
            float y = Mathf.Clamp(worldPos.y, floorY + minAboveFloor, Mathf.Min(maxCeilingY - 0.5f, floorY + maxHeightAboveFloor));
            return new Vector3(x, y, z);
        }

        /// <summary>
        /// Pure math bounds clamping helper for unit tests and runtime safety.
        /// </summary>
        public static Vector3 ClampPointToBounds(Vector3 point, Bounds bounds, float margin)
        {
            float m = Mathf.Max(0f, margin);
            Vector3 min = bounds.min + new Vector3(m, 0f, m);
            Vector3 max = bounds.max - new Vector3(m, 0f, m);
            if (min.x > max.x) { float mid = bounds.center.x; min.x = max.x = mid; }
            if (min.z > max.z) { float mid = bounds.center.z; min.z = max.z = mid; }
            return new Vector3(
                Mathf.Clamp(point.x, min.x, max.x),
                Mathf.Clamp(point.y, min.y, max.y),
                Mathf.Clamp(point.z, min.z, max.z));
        }
    }
}
