using UnityEngine;
using UnityEngine.Rendering;

namespace MageArena.Visuals
{
    /// <summary>
    /// Builds realistic dark-fantasy waving flags using the project's Flag.shadergraph
    /// (loaded from Resources/CTF/Mat_CTF_WaveFlag_Red & Mat_CTF_WaveFlag_Blue) for:
    /// - World base / dropped flags (tall 3.2m pole)
    /// - 3rd-person carried flag (2.35m diagonal spear-pole matching the Halo reference pose)
    /// - 1st-person carried flag (compact Viewmodel-layer pole gripped by FPS hands)
    /// </summary>
    public static class CtfFlagVisualBuilder
    {
        public static GameObject CreateCarriedFlagProp(Transform parent, string name, float poleLength, float clothWidth, float clothHeight, int layer, out Renderer[] clothRenderers)
        {
            var root = new GameObject(name);
            root.layer = layer;
            root.transform.SetParent(parent, false);

            var poleMat = Resources.Load<Material>("CTF/Mat_CTF_FlagPole") ?? CreateFallbackMat(new Color(0.18f, 0.14f, 0.11f));
            var spearMat = Resources.Load<Material>("CTF/Mat_CTF_FlagSpear") ?? CreateFallbackMat(new Color(0.62f, 0.65f, 0.70f));

            // Pole extends along local +Z from -poleLength*0.38 (bottom spear end) to +poleLength*0.62 (top flag end)
            float botZ = -poleLength * 0.38f;
            float topZ = poleLength * 0.62f;
            float midZ = (botZ + topZ) * 0.5f;

            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            pole.layer = layer;
            RemoveCollider(pole);
            pole.transform.SetParent(root.transform, false);
            pole.transform.localPosition = new Vector3(0f, 0f, midZ);
            pole.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pole.transform.localScale = new Vector3(poleLength * 0.018f, poleLength * 0.5f, poleLength * 0.018f);
            pole.GetComponent<Renderer>().sharedMaterial = poleMat;

            // Metallic spear pommel at bottom-front end (just like reference image!)
            var spear = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            spear.name = "SpearTip";
            spear.layer = layer;
            RemoveCollider(spear);
            spear.transform.SetParent(root.transform, false);
            spear.transform.localPosition = new Vector3(0f, 0f, botZ - poleLength * 0.03f);
            spear.transform.localScale = new Vector3(poleLength * 0.036f, poleLength * 0.036f, poleLength * 0.095f);
            spear.GetComponent<Renderer>().sharedMaterial = spearMat;

            // Ornate finial orb at top end
            var finial = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            finial.name = "TopFinial";
            finial.layer = layer;
            RemoveCollider(finial);
            finial.transform.SetParent(root.transform, false);
            finial.transform.localPosition = new Vector3(0f, 0f, topZ + poleLength * 0.02f);
            finial.transform.localScale = Vector3.one * (poleLength * 0.048f);
            finial.GetComponent<Renderer>().sharedMaterial = spearMat;

            // Waving Flag cloth attached along the top of the pole:
            // Scale localScale.y proportionally to cloth size so Flag.shadergraph object-space wave ripples are silky & natural!
            float waveScaleY = Mathf.Clamp(clothHeight * 0.14f, 0.05f, 0.18f);
            var clothHolder = new GameObject("FlagClothHolder");
            clothHolder.layer = layer;
            clothHolder.transform.SetParent(root.transform, false);
            clothHolder.transform.localPosition = new Vector3(0f, -clothWidth * 0.50f, topZ - clothHeight * 0.52f);

            var front = GameObject.CreatePrimitive(PrimitiveType.Plane);
            front.name = "ClothFront";
            front.layer = layer;
            RemoveCollider(front);
            front.transform.SetParent(clothHolder.transform, false);
            front.transform.localPosition = Vector3.zero;
            front.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            front.transform.localScale = new Vector3(clothWidth * 0.1f, waveScaleY, clothHeight * 0.1f);

            clothRenderers = new[] { front.GetComponent<Renderer>() };
            foreach (var r in clothRenderers)
            {
                r.receiveShadows = false;
                if (layer == LayerMask.NameToLayer("Viewmodel"))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            if (layer == LayerMask.NameToLayer("Viewmodel"))
            {
                pole.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                spear.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                finial.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            ApplyFlagTeamMaterial(clothRenderers, teamId: 1);
            return root;
        }

        public static void ApplyFlagTeamMaterial(Renderer[] clothRenderers, int teamId)
        {
            if (clothRenderers == null) return;
            string resPath = teamId == 2 ? "CTF/Mat_CTF_WaveFlag_Blue" : "CTF/Mat_CTF_WaveFlag_Red";
            var mat = Resources.Load<Material>(resPath);
            if (mat == null)
            {
                mat = CreateFallbackMat(teamId == 2 ? new Color(0.16f, 0.44f, 0.94f) : new Color(0.86f, 0.14f, 0.16f));
            }
            for (int i = 0; i < clothRenderers.Length; i++)
            {
                if (clothRenderers[i] != null) clothRenderers[i].sharedMaterial = mat;
            }
        }

        private static void RemoveCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            if (Application.isPlaying) Object.Destroy(col);
            else Object.DestroyImmediate(col);
        }

        private static Material CreateFallbackMat(Color col)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            var m = new Material(shader);
            m.SetColor("_BaseColor", col);
            return m;
        }
    }
}
