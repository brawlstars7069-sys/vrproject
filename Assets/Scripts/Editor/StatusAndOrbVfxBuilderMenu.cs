using System.IO;
using UnityEditor;
using UnityEngine;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Builds AAA multi-layer URP 3rd-person Status VFX prefabs (Burning, Electrified, Wet)
    /// and custom glowing 3D Blender Element Orb prefabs (Storm, Water, Flame) with particle auras!
    /// </summary>
    public static class StatusAndOrbVfxBuilderMenu
    {
        private const string VfxMatDir = "Assets/VFX/Materials";
        private const string VfxTexDir = "Assets/VFX/Textures";
        private const string StatusPrefabDir = "Assets/Resources/VFX/Status";
        private const string OrbPrefabDir = "Assets/Resources/VFX/Orbs";
        private const string OrbModelDir = "Assets/Models/MagicOrbs";

        [MenuItem("MageArena/Build Status VFX & 3D Hand Orb Prefabs")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(StatusPrefabDir);
            Directory.CreateDirectory(OrbPrefabDir);
            Directory.CreateDirectory(VfxMatDir);
            Directory.CreateDirectory(VfxTexDir);

            // Ensure crisp translucent teardrop droplet texture & material for Wet VFX
            Material dropMat = EnsureWaterDropMaterial();
            Material flameMat = AssetDatabase.LoadAssetAtPath<Material>($"{VfxMatDir}/Mat_VFX_Flame_Add.mat");
            Material sparkMat = AssetDatabase.LoadAssetAtPath<Material>($"{VfxMatDir}/Mat_VFX_Spark_Add.mat");
            Material glowMat = AssetDatabase.LoadAssetAtPath<Material>($"{VfxMatDir}/Mat_VFX_Glow_Add.mat");
            Material smokeMat = AssetDatabase.LoadAssetAtPath<Material>($"{VfxMatDir}/Mat_VFX_Smoke_Alpha.mat");
            Material ringMat = AssetDatabase.LoadAssetAtPath<Material>($"{VfxMatDir}/Mat_VFX_Ring_Add.mat");

            // 1. Build 3rd-person Status VFX prefabs
            BuildBurningStatusPrefab(flameMat, glowMat, sparkMat, smokeMat);
            BuildElectrifiedStatusPrefab(sparkMat, glowMat);
            BuildWetStatusPrefab(dropMat, smokeMat, ringMat);

            // 2. Build 3D Blender Hand Orb prefabs (Storm, Water, Flame) matching Photo 1
            BuildElementOrbPrefab("Storm", $"{OrbModelDir}/Orb_Storm.fbx", $"{OrbModelDir}/Tex_Orb_Storm.png",
                new Color(0.76f, 0.20f, 1.0f), new Color(1.0f, 0.82f, 1.0f), glowMat, sparkMat, flameMat);
            BuildElementOrbPrefab("Water", $"{OrbModelDir}/Orb_Water.fbx", $"{OrbModelDir}/Tex_Orb_Water.png",
                new Color(0.08f, 0.62f, 1.0f), new Color(0.55f, 0.96f, 1.0f), glowMat, sparkMat, flameMat);
            BuildElementOrbPrefab("Flame", $"{OrbModelDir}/Orb_Flame.fbx", $"{OrbModelDir}/Tex_Orb_Flame.png",
                new Color(1.0f, 0.36f, 0.04f), new Color(1.0f, 0.86f, 0.16f), glowMat, sparkMat, flameMat);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("=== Built 3P Status VFX Prefabs (Burning, Electrified, Wet) & 3D Hand Orb Prefabs (Storm, Water, Flame)! ===");
        }

        private static Material EnsureWaterDropMaterial()
        {
            string texPath = $"{VfxTexDir}/VFX_WaterDroplet.png";
            if (!File.Exists(texPath))
            {
                const int sz = 128;
                var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                var px = new Color32[sz * sz];
                for (int y = 0; y < sz; y++)
                {
                    float ny = (y / (float)(sz - 1)) * 2f - 1f;
                    for (int x = 0; x < sz; x++)
                    {
                        float nx = (x / (float)(sz - 1)) * 2f - 1f;
                        float wf = Mathf.Lerp(0.62f, 0.08f, Mathf.Clamp01((ny + 0.52f) / 1.44f));
                        float ex = nx / Mathf.Max(0.05f, wf);
                        float ey = (ny + 0.12f) / 0.84f;
                        float d = Mathf.Sqrt(ex * ex + ey * ey);
                        if (d >= 1f)
                        {
                            px[y * sz + x] = new Color32(0, 0, 0, 0);
                            continue;
                        }
                        float edge = Mathf.Clamp01((1f - d) * 5.5f);
                        float specD = Mathf.Sqrt(Mathf.Pow(nx + 0.18f, 2f) + Mathf.Pow(ny + 0.18f, 2f));
                        float spec = Mathf.Clamp01(1f - specD / 0.24f);
                        float rim = Mathf.Pow(d, 2.0f) * 0.65f + 0.28f;
                        byte c = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.75f + spec * 0.55f) * 255f);
                        byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01((rim + spec * 0.85f) * edge) * 255f);
                        px[y * sz + x] = new Color32(c, c, 255, a);
                    }
                }
                tex.SetPixels32(px);
                tex.Apply();
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
                var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
                if (imp != null)
                {
                    imp.alphaIsTransparency = true;
                    imp.wrapMode = TextureWrapMode.Clamp;
                    imp.SaveAndReimport();
                }
            }

            string matPath = $"{VfxMatDir}/Mat_VFX_WaterDrop_Alpha.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                mat = new Material(shader);
                mat.SetFloat("_Surface", 1f); // Transparent
                mat.SetFloat("_Blend", 0f);   // Alpha
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
                mat.SetColor("_BaseColor", Color.white);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            return mat;
        }

        private static void BuildBurningStatusPrefab(Material flameMat, Material glowMat, Material sparkMat, Material smokeMat)
        {
            var root = new GameObject("VFX_Status_Burning");

            // 1. Turbulent flames wrapping around robe & shoulders
            var flames = AddPs(root.transform, "RobeFlames", flameMat,
                rate: 42f, lifeMin: 0.42f, lifeMax: 0.78f,
                speedMin: 0.75f, speedMax: 1.65f, sizeMin: 0.24f, sizeMax: 0.48f,
                gravity: -0.75f, shapeType: ParticleSystemShapeType.Cone, radius: 0.34f, scaleY: 1.1f,
                localPos: new Vector3(0f, -0.35f, 0f),
                colStart: new Color(1.0f, 0.85f, 0.28f, 0.95f),
                colMid: new Color(1.0f, 0.40f, 0.06f, 0.90f),
                colEnd: new Color(0.75f, 0.08f, 0.02f, 0f),
                noiseStrength: 0.48f, noiseFreq: 1.8f, stretched: false);
            var fShape = flames.shape; fShape.angle = 12f; fShape.rotation = new Vector3(-90f, 0f, 0f);

            // 2. Soft warm incandescent core glow around chest/shoulders
            AddPs(root.transform, "HeatCoreGlow", glowMat,
                rate: 10f, lifeMin: 0.45f, lifeMax: 0.75f,
                speedMin: 0.1f, speedMax: 0.35f, sizeMin: 0.65f, sizeMax: 1.05f,
                gravity: -0.2f, shapeType: ParticleSystemShapeType.Sphere, radius: 0.28f, scaleY: 1.35f,
                localPos: new Vector3(0f, 0.05f, 0f),
                colStart: new Color(1.0f, 0.52f, 0.12f, 0.32f),
                colMid: new Color(1.0f, 0.28f, 0.04f, 0.22f),
                colEnd: new Color(0.8f, 0.10f, 0.02f, 0f),
                noiseStrength: 0.15f, noiseFreq: 1.0f, stretched: false);

            // 3. Swirling rising embers/sparks
            AddPs(root.transform, "BurningEmbers", sparkMat,
                rate: 26f, lifeMin: 0.55f, lifeMax: 1.15f,
                speedMin: 1.1f, speedMax: 2.4f, sizeMin: 0.04f, sizeMax: 0.09f,
                gravity: -0.45f, shapeType: ParticleSystemShapeType.Sphere, radius: 0.36f, scaleY: 1.3f,
                localPos: new Vector3(0f, -0.1f, 0f),
                colStart: new Color(1.0f, 0.92f, 0.45f, 1.0f),
                colMid: new Color(1.0f, 0.48f, 0.10f, 0.95f),
                colEnd: new Color(0.9f, 0.15f, 0.02f, 0f),
                noiseStrength: 0.95f, noiseFreq: 2.2f, stretched: true, stretchVel: 0.18f);

            // 4. Subtle dark rising ash smoke off shoulders/hood
            AddPs(root.transform, "AshSmoke", smokeMat,
                rate: 12f, lifeMin: 0.85f, lifeMax: 1.45f,
                speedMin: 0.55f, speedMax: 1.05f, sizeMin: 0.38f, sizeMax: 0.72f,
                gravity: -0.35f, shapeType: ParticleSystemShapeType.Sphere, radius: 0.30f, scaleY: 0.8f,
                localPos: new Vector3(0f, 0.42f, 0f),
                colStart: new Color(0.18f, 0.14f, 0.12f, 0.0f),
                colMid: new Color(0.14f, 0.12f, 0.11f, 0.42f),
                colEnd: new Color(0.08f, 0.08f, 0.08f, 0.0f),
                noiseStrength: 0.35f, noiseFreq: 1.2f, stretched: false);

            PrefabUtility.SaveAsPrefabAsset(root, $"{StatusPrefabDir}/VFX_Status_Burning.prefab");
            Object.DestroyImmediate(root);
        }

        private static Material EnsureArcBeamMaterial()
        {
            string matPath = $"{VfxMatDir}/Mat_VFX_Arc_Add.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                mat = new Material(shader);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 2f); // Additive
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3050;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetColor("_BaseColor", Color.white * 2.2f);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            return mat;
        }

        private static void BuildElectrifiedStatusPrefab(Material sparkMat, Material glowMat)
        {
            var root = new GameObject("VFX_Status_Electrified");
            root.AddComponent<StatusLightningArcRig>();

            // 1. Four vivid live jagged 3D lightning arcs crackling across torso, shoulders & arms
            Material arcMat = EnsureArcBeamMaterial();
            for (int i = 0; i < 4; i++)
            {
                var arcGo = new GameObject($"BodyLightningArc_{i}");
                arcGo.transform.SetParent(root.transform, false);
                var lr = arcGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.sharedMaterial = arcMat;
                lr.startWidth = 0.052f;
                lr.endWidth = 0.022f;
                lr.numCapVertices = 2;
                lr.numCornerVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(0.72f, 0.35f, 1f), 0f), new GradientColorKey(Color.white, 0.5f), new GradientColorKey(new Color(0.35f, 0.90f, 1f), 1f) },
                    new[] { new GradientAlphaKey(0.92f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0.88f, 1f) });
                lr.colorGradient = grad;
            }

            // 2. High-energy stretched electric sparks snapping outward around the character
            AddPs(root.transform, "ElectricSparks", sparkMat,
                rate: 56f, lifeMin: 0.16f, lifeMax: 0.32f,
                speedMin: 1.4f, speedMax: 3.2f, sizeMin: 0.09f, sizeMax: 0.18f,
                gravity: 0f, shapeType: ParticleSystemShapeType.Sphere, radius: 0.42f, scaleY: 1.40f,
                localPos: Vector3.zero,
                colStart: new Color(0.96f, 0.88f, 1.0f, 1.0f),
                colMid: new Color(0.72f, 0.36f, 1.0f, 0.96f),
                colEnd: new Color(0.32f, 0.86f, 1.0f, 0f),
                noiseStrength: 1.5f, noiseFreq: 4.5f, stretched: true, stretchVel: 0.24f);

            // 3. Pulsing violet-cyan ion glow aura around body
            AddPs(root.transform, "StaticHalo", glowMat,
                rate: 16f, lifeMin: 0.24f, lifeMax: 0.44f,
                speedMin: 0.05f, speedMax: 0.2f, sizeMin: 0.65f, sizeMax: 1.05f,
                gravity: 0f, shapeType: ParticleSystemShapeType.Sphere, radius: 0.34f, scaleY: 1.35f,
                localPos: Vector3.zero,
                colStart: new Color(0.66f, 0.34f, 1.0f, 0.42f),
                colMid: new Color(0.42f, 0.80f, 1.0f, 0.30f),
                colEnd: new Color(0.40f, 0.55f, 1.0f, 0f),
                noiseStrength: 0.2f, noiseFreq: 2.0f, stretched: false);

            PrefabUtility.SaveAsPrefabAsset(root, $"{StatusPrefabDir}/VFX_Status_Electrified.prefab");
            Object.DestroyImmediate(root);
        }

        private static void BuildWetStatusPrefab(Material dropMat, Material smokeMat, Material ringMat)
        {
            var root = new GameObject("VFX_Status_Wet");

            // 1. Realistic non-stretched translucent teardrop water droplets falling off shoulders & robe
            AddPs(root.transform, "WaterDrips", dropMat,
                rate: 36f, lifeMin: 0.34f, lifeMax: 0.56f,
                speedMin: 0.04f, speedMax: 0.16f, sizeMin: 0.055f, sizeMax: 0.095f,
                gravity: 0.85f, shapeType: ParticleSystemShapeType.Sphere, radius: 0.36f, scaleY: 1.15f,
                localPos: new Vector3(0f, 0.14f, 0f),
                colStart: new Color(0.80f, 0.96f, 1.0f, 0.94f),
                colMid: new Color(0.48f, 0.86f, 1.0f, 0.86f),
                colEnd: new Color(0.32f, 0.74f, 1.0f, 0f),
                noiseStrength: 0.06f, noiseFreq: 1.4f, stretched: false);

            // 2. Delicate cool aqua mist clinging softly to soaked robe
            AddPs(root.transform, "CoolMist", smokeMat,
                rate: 10f, lifeMin: 0.65f, lifeMax: 1.15f,
                speedMin: 0.06f, speedMax: 0.18f, sizeMin: 0.40f, sizeMax: 0.70f,
                gravity: 0.06f, shapeType: ParticleSystemShapeType.Sphere, radius: 0.32f, scaleY: 1.1f,
                localPos: new Vector3(0f, -0.08f, 0f),
                colStart: new Color(0.55f, 0.86f, 1.0f, 0.0f),
                colMid: new Color(0.48f, 0.82f, 1.0f, 0.22f),
                colEnd: new Color(0.38f, 0.74f, 1.0f, 0.0f),
                noiseStrength: 0.22f, noiseFreq: 1.2f, stretched: false);

            // 3. Subtle expanding puddle ripples at feet where water drips hit the floor
            var ripples = AddPs(root.transform, "DripRipples", ringMat,
                rate: 9f, lifeMin: 0.42f, lifeMax: 0.68f,
                speedMin: 0f, speedMax: 0f, sizeMin: 0.16f, sizeMax: 0.30f,
                gravity: 0f, shapeType: ParticleSystemShapeType.Circle, radius: 0.36f, scaleY: 1f,
                localPos: new Vector3(0f, -0.90f, 0f),
                colStart: new Color(0.60f, 0.92f, 1.0f, 0.62f),
                colMid: new Color(0.38f, 0.82f, 1.0f, 0.36f),
                colEnd: new Color(0.25f, 0.65f, 1.0f, 0f),
                noiseStrength: 0f, noiseFreq: 1f, stretched: false);
            var rShape = ripples.shape; rShape.rotation = new Vector3(90f, 0f, 0f);
            var rRend = ripples.GetComponent<ParticleSystemRenderer>();
            rRend.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var rSol = ripples.sizeOverLifetime;
            rSol.enabled = true;
            rSol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(1f, 1.65f)));

            PrefabUtility.SaveAsPrefabAsset(root, $"{StatusPrefabDir}/VFX_Status_Wet.prefab");
            Object.DestroyImmediate(root);
        }

        private static void BuildElementOrbPrefab(
            string elementName, string fbxPath, string texPath,
            Color primaryColor, Color accentColor,
            Material glowMat, Material sparkMat, Material flameMat)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (fbx == null)
            {
                Debug.LogWarning($"Missing Blender orb FBX at {fbxPath}!");
                return;
            }

            // Use URP/Unlit with HDR radiance so the orbs glow evenly from EVERY angle like Photo 1 (zero dark shadow underside!)
            var unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
            string coreMatPath = $"{VfxMatDir}/Mat_HandOrb_{elementName}_Core.mat";
            string shellMatPath = $"{VfxMatDir}/Mat_HandOrb_{elementName}_Shell.mat";

            Material coreMat = CreateOrUpdateOrbMat(coreMatPath, unlitShader, tex, Color.white * 1.45f, Color.white * 2.2f, 0.85f);
            Material shellMat = CreateOrUpdateOrbMat(shellMatPath, unlitShader, null, accentColor * 1.75f, accentColor * 3.0f, 0.90f);

            var root = new GameObject($"OrbPrefab_{elementName}");
            var dyn = root.AddComponent<HandOrbDynamicVfx>();
            dyn.Configure(elementName == "Storm" ? HandOrbKind.Storm : (elementName == "Flame" ? HandOrbKind.Flame : HandOrbKind.Water));

            var meshInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            meshInst.name = "OrbMesh";
            meshInst.transform.localPosition = Vector3.zero;
            meshInst.transform.localRotation = Quaternion.identity;
            meshInst.transform.localScale = Vector3.one;

            foreach (var r in meshInst.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sharedMaterial = r.gameObject.name.Contains("Core") ? coreMat : shellMat;
            }

            PrefabUtility.SaveAsPrefabAsset(root, $"{OrbPrefabDir}/OrbPrefab_{elementName}.prefab");
            Object.DestroyImmediate(root);
        }

        private static Material CreateOrUpdateOrbMat(string path, Shader shader, Texture2D tex, Color baseCol, Color emissiveCol, float smoothness)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", baseCol);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTexture("_EmissionMap", tex);
            }
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissiveCol);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0.05f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static ParticleSystem AddPs(
            Transform parent, string name, Material mat,
            float rate, float lifeMin, float lifeMax,
            float speedMin, float speedMax, float sizeMin, float sizeMax,
            float gravity, ParticleSystemShapeType shapeType, float radius, float scaleY,
            Vector3 localPos, Color colStart, Color colMid, Color colEnd,
            float noiseStrength, float noiseFreq, bool stretched, float stretchVel = 0.2f, bool localSim = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = localSim ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.gravityModifier = gravity;
            main.maxParticles = 96;

            var em = ps.emission;
            em.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = shapeType;
            shape.radius = radius;
            shape.scale = new Vector3(1f, scaleY, 1f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(colStart, 0f), new GradientColorKey(colMid, 0.45f), new GradientColorKey(colEnd, 1f) },
                new[] { new GradientAlphaKey(colStart.a, 0f), new GradientAlphaKey(colMid.a, 0.45f), new GradientAlphaKey(colEnd.a, 1f) });
            col.color = g;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.25f, 1.0f),
                new Keyframe(1f, 0.12f)));

            if (noiseStrength > 0.001f)
            {
                var n = ps.noise;
                n.enabled = true;
                n.strength = noiseStrength;
                n.frequency = noiseFreq;
                n.scrollSpeed = 0.85f;
            }

            var rend = go.GetComponent<ParticleSystemRenderer>();
            if (mat != null) rend.sharedMaterial = mat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            rend.renderMode = stretched ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretched) rend.velocityScale = stretchVel;
            return ps;
        }
    }
}
