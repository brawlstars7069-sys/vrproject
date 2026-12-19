using System.Collections.Generic;
using UnityEngine;

namespace MageArena.Visuals
{
    /// <summary>
    /// Dynamically applies and cleanly restores a glowing magical outline material
    /// onto any valid Telekinesis target (PhysicalProp, living player, or ragdoll corpse).
    /// Works seamlessly on both static MeshRenderers and animated SkinnedMeshRenderers.
    /// </summary>
    public class TelekinesisOutlineHighlighter
    {
        private static readonly Color AimOutlineColor = new Color(0.28f, 0.78f, 2.65f, 0.96f);
        private static readonly Color HeldOutlineColor = new Color(1.65f, 0.35f, 2.85f, 0.98f);
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

        private Material _outlineMaterial;
        private GameObject _currentRoot;
        private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();

        private void EnsureMaterial()
        {
            if (_outlineMaterial != null) return;
            Shader s = Shader.Find("Custom/MageArena/TelekinesisOutline");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");

            _outlineMaterial = new Material(s);
            _outlineMaterial.name = "Mat_TelekinesisOutline_Runtime";
            if (_outlineMaterial.HasProperty(OutlineColorId)) _outlineMaterial.SetColor(OutlineColorId, AimOutlineColor);
            if (_outlineMaterial.HasProperty(OutlineWidthId)) _outlineMaterial.SetFloat(OutlineWidthId, 0.024f);
            if (_outlineMaterial.HasProperty("_BaseColor")) _outlineMaterial.SetColor("_BaseColor", AimOutlineColor);
        }

        public void SetTarget(GameObject targetRoot, bool isHeld)
        {
            if (targetRoot == null)
            {
                Clear();
                return;
            }

            EnsureMaterial();
            if (_outlineMaterial != null && _outlineMaterial.HasProperty(OutlineColorId))
            {
                _outlineMaterial.SetColor(OutlineColorId, isHeld ? HeldOutlineColor : AimOutlineColor);
                _outlineMaterial.SetFloat(OutlineWidthId, isHeld ? 0.028f : 0.022f);
            }

            if (_currentRoot == targetRoot && _originalMaterials.Count > 0)
            {
                return;
            }

            Clear();
            _currentRoot = targetRoot;

            var renderers = targetRoot.GetComponentsInChildren<Renderer>(false);
            foreach (var r in renderers)
            {
                if (!ShouldOutlineRenderer(r)) continue;
                var orig = r.sharedMaterials;
                if (orig == null || orig.Length == 0) continue;

                _originalMaterials[r] = orig;
                var extended = new Material[orig.Length + 1];
                for (int i = 0; i < orig.Length; i++) extended[i] = orig[i];
                extended[orig.Length] = _outlineMaterial;
                r.sharedMaterials = extended;
            }
        }

        private static bool ShouldOutlineRenderer(Renderer r)
        {
            if (r == null || !r.enabled) return false;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) return false;
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) return false;

            string n = r.gameObject.name;
            if (n.Contains("HoodEye") || n.Contains("HoodVoid") || n.Contains("StunStar") || n.Contains("Nameplate") || n.Contains("VFX"))
                return false;
            return true;
        }

        public void Clear()
        {
            foreach (var kv in _originalMaterials)
            {
                if (kv.Key != null && kv.Value != null)
                {
                    kv.Key.sharedMaterials = kv.Value;
                }
            }
            _originalMaterials.Clear();
            _currentRoot = null;
        }

        public void Dispose()
        {
            Clear();
            if (_outlineMaterial != null)
            {
                Object.Destroy(_outlineMaterial);
                _outlineMaterial = null;
            }
        }
    }
}
