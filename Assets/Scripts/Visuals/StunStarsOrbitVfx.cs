using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace MageArena.Visuals
{
    /// <summary>
    /// Displays glowing 3D 5-pointed golden-yellow stars orbiting smoothly above a stunned Mage's head.
    /// Automatically follows the head bone (or fallback head height) and toggles cleanly with stun state.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class StunStarsOrbitVfx : MonoBehaviour
    {
        private const int StarCount = 5;
        private const float OrbitRadius = 0.34f;
        private const float OrbitSpeedDeg = 210f;
        private const float StarScale = 0.095f;

        private static Mesh _cachedStarMesh;
        private static Material _cachedStarMaterial;

        private Transform _headBone;
        private Transform _fallbackRoot;
        private Transform _ringPivot;
        private readonly Transform[] _stars = new Transform[StarCount];
        private bool _isActive;
        private float _orbitAngle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cachedStarMesh = null;
            _cachedStarMaterial = null;
        }

        public void Initialize(Transform headBone, Transform fallbackRoot)
        {
            _headBone = headBone;
            _fallbackRoot = fallbackRoot;
            BuildStars();
            SetActive(false);
        }

        public void SetActive(bool active)
        {
            _isActive = active;
            if (_ringPivot != null && _ringPivot.gameObject.activeSelf != active)
            {
                _ringPivot.gameObject.SetActive(active);
            }
        }

        private void BuildStars()
        {
            if (_ringPivot != null) return;
            EnsureAssets();

            var pivotGo = new GameObject("StunStars_OrbitRing");
            pivotGo.transform.SetParent(transform, false);
            _ringPivot = pivotGo.transform;

            for (int i = 0; i < StarCount; i++)
            {
                var starGo = new GameObject($"StunStar_{i}");
                starGo.transform.SetParent(_ringPivot, false);
                var mf = starGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _cachedStarMesh;
                var mr = starGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _cachedStarMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                starGo.transform.localScale = Vector3.one * StarScale;
                _stars[i] = starGo.transform;
            }
        }

        private void LateUpdate()
        {
            if (!_isActive || _ringPivot == null) return;

            Vector3 anchor;
            if (_headBone != null)
            {
                anchor = _headBone.position + Vector3.up * 0.42f;
            }
            else if (_fallbackRoot != null)
            {
                anchor = _fallbackRoot.position + Vector3.up * 2.12f;
            }
            else
            {
                anchor = transform.position + Vector3.up * 2.12f;
            }

            _ringPivot.position = anchor;
            float tiltX = Mathf.Sin(Time.time * 3.8f) * 11f;
            float tiltZ = Mathf.Cos(Time.time * 3.1f) * 11f;
            _ringPivot.rotation = Quaternion.Euler(tiltX, 0f, tiltZ);

            _orbitAngle += OrbitSpeedDeg * Time.deltaTime;
            for (int i = 0; i < StarCount; i++)
            {
                if (_stars[i] == null) continue;
                float a = (_orbitAngle + (360f / StarCount) * i) * Mathf.Deg2Rad;
                float bob = Mathf.Sin(Time.time * 6.5f + i * 1.4f) * 0.045f;
                _stars[i].localPosition = new Vector3(Mathf.Cos(a) * OrbitRadius, bob, Mathf.Sin(a) * OrbitRadius);
                _stars[i].localRotation = Quaternion.Euler(
                    Mathf.Sin(Time.time * 4f + i) * 20f,
                    -_orbitAngle * 1.5f + i * 72f,
                    Mathf.Cos(Time.time * 5f + i) * 25f);
                float pulse = 0.88f + 0.18f * Mathf.Sin(Time.time * 8f + i * 1.1f);
                _stars[i].localScale = Vector3.one * (StarScale * pulse);
            }
        }

        private static void EnsureAssets()
        {
            if (_cachedStarMesh == null)
            {
                _cachedStarMesh = BuildFivePointStarMesh();
            }
            if (_cachedStarMaterial == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit");
                if (s == null) s = Shader.Find("Sprites/Default");
                _cachedStarMaterial = new Material(s);
                _cachedStarMaterial.name = "Mat_StunStars_Yellow";
                Color brightYellow = new Color(1.55f, 1.18f, 0.08f, 1f);
                if (_cachedStarMaterial.HasProperty("_BaseColor")) _cachedStarMaterial.SetColor("_BaseColor", brightYellow);
                if (_cachedStarMaterial.HasProperty("_Color")) _cachedStarMaterial.SetColor("_Color", brightYellow);
            }
        }

        private static Mesh BuildFivePointStarMesh()
        {
            const int points = 5;
            const int ringVerts = points * 2;
            const float outerR = 1.0f;
            const float innerR = 0.42f;
            const float halfDepth = 0.26f;

            var verts = new Vector3[ringVerts + 2];
            int frontCenter = ringVerts;
            int backCenter = ringVerts + 1;
            verts[frontCenter] = new Vector3(0f, 0f, halfDepth);
            verts[backCenter] = new Vector3(0f, 0f, -halfDepth);

            for (int i = 0; i < ringVerts; i++)
            {
                float angle = (Mathf.PI * 0.5f) + (i * Mathf.PI / points);
                float r = (i % 2 == 0) ? outerR : innerR;
                verts[i] = new Vector3(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r, 0f);
            }

            var tris = new int[ringVerts * 6];
            int t = 0;
            for (int i = 0; i < ringVerts; i++)
            {
                int next = (i + 1) % ringVerts;
                // Front face
                tris[t++] = frontCenter;
                tris[t++] = next;
                tris[t++] = i;
                // Back face
                tris[t++] = backCenter;
                tris[t++] = i;
                tris[t++] = next;
            }

            var mesh = new Mesh { name = "Mesh_StunStar3D" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
