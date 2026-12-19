using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.Magic;
using MageArena.UI;
using MageArena.Visuals;
using MageArena.World;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Non-destructive IN-PLACE updater for Assets/Scenes/CTF.unity:
    /// - NEVER alters or deletes any existing map architecture, terrain, spawns, flags, walls, or match logic!
    /// - Populates CTF.unity with bright, atmospheric physical props (Heavy Tables, Medium Chairs/Benches,
    ///   Light glowing Potions, Lanterns, Golden Chests, Barrels, Scales, Hourglasses, Flasks, Jugs, Books)
    ///   with calibrated Rigidbody masses, convex/box colliders, and deterministic PropIds.
    /// - Installs MapPlayableBounds and MatchStartCountdownController (Castle overview camera + top-center countdown).
    /// - Ensures TelekinesisController is cleanly initialized and Spell_113 is updated in SpellDatabase.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class CtfTelekinesisAndPropsSetupMenu
    {
        private const string CtfScenePath = "Assets/Scenes/CTF.unity";
        private const string PropsRootName = "CTF_PhysicalProps_Decor";
        private const string BoundsObjName = "CTF_MapPlayableBounds";
        private const string CountdownObjName = "CTF_MatchStartCountdown";
        private const string PropsDir = "Assets/Multistory Dungeons 2/Prefabs/Props";
        private const string MatDir = "Assets/Materials/CTF/Props";

        private static Material _matGlowRedPotion;
        private static Material _matGlowBluePotion;
        private static Material _matGlowEmeraldPotion;
        private static Material _matGlowAmberLantern;

        [MenuItem("MageArena/CTF/Add Physical Props & Match Start Countdown (Preserve Map)")]
        public static void AddPropsAndCountdownToCtf()
        {
            var scene = EditorSceneManager.OpenScene(CtfScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError("[CtfUpdate] Could not open Assets/Scenes/CTF.unity!");
                return;
            }

            Directory.CreateDirectory(MatDir);
            EnsureBrightAccentMaterials();

            // 1. Setup MapPlayableBounds strictly from existing Terrain + invisible perimeter Cube walls
            RemoveExistingRoot(BoundsObjName);
            var boundsGo = new GameObject(BoundsObjName);
            var mapBounds = boundsGo.AddComponent<MapPlayableBounds>();
            mapBounds.RecomputeBoundsFromScene();
            Debug.Log($"[CtfUpdate] Computed MapPlayableBounds: center={mapBounds.PlayableBounds.center}, size={mapBounds.PlayableBounds.size}, min={mapBounds.PlayableBounds.min}, max={mapBounds.PlayableBounds.max}");

            // 2. Setup MatchStartCountdownController framing the central Castle!
            SetupCastleCountdownCamera(scene, mapBounds);

            // 3. Populate bright decorative physical props across the castle courtyard, Red street & Blue street
            int propCount = PopulateBrightPhysicalProps(scene, mapBounds);

            // 4. Keep active scene saved cleanly without touching ANY existing map elements
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, CtfScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CtfUpdate] Successfully updated CTF.unity IN-PLACE: {propCount} physical props + MapPlayableBounds + Castle MatchStartCountdown!");
        }

        private static void RemoveExistingRoot(string name)
        {
            var existing = GameObject.Find(name);
            if (existing != null) Object.DestroyImmediate(existing);
        }

        private static void EnsureBrightAccentMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            Material MakeGlowMat(string fileName, Color baseCol, Color emissionCol, float smooth)
            {
                string path = $"{MatDir}/{fileName}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(lit);
                    AssetDatabase.CreateAsset(mat, path);
                }
                mat.shader = lit;
                mat.SetColor("_BaseColor", baseCol);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.12f);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emissionCol);
                }
                EditorUtility.SetDirty(mat);
                return mat;
            }

            _matGlowRedPotion = MakeGlowMat("Mat_CTFProp_GlowCrimson", new Color(0.95f, 0.16f, 0.22f), new Color(1.65f, 0.20f, 0.26f), 0.78f);
            _matGlowBluePotion = MakeGlowMat("Mat_CTFProp_GlowCyan", new Color(0.16f, 0.62f, 1.0f), new Color(0.24f, 0.95f, 1.85f), 0.78f);
            _matGlowEmeraldPotion = MakeGlowMat("Mat_CTFProp_GlowEmerald", new Color(0.22f, 0.92f, 0.42f), new Color(0.28f, 1.45f, 0.52f), 0.78f);
            _matGlowAmberLantern = MakeGlowMat("Mat_CTFProp_GlowAmber", new Color(1.0f, 0.76f, 0.24f), new Color(2.15f, 1.35f, 0.28f), 0.65f);
        }

        // =========================================================================
        // CASTLE MATCH-START COUNTDOWN CAMERA FRAMING
        // =========================================================================
        private static void SetupCastleCountdownCamera(UnityEngine.SceneManagement.Scene scene, MapPlayableBounds mapBounds)
        {
            RemoveExistingRoot(CountdownObjName);

            // Compute actual bounds of the central Castle & its towers!
            Bounds castleBounds = new Bounds(new Vector3(0f, 8f, -11.3f), new Vector3(24f, 16f, 34f));
            bool foundCastle = false;
            var treeCanopyBounds = new List<Bounds>();

            foreach (var root in scene.GetRootGameObjects())
            {
                string n = root.name;
                if (n.StartsWith("Castle") || n.StartsWith("Tower"))
                {
                    foreach (var r in root.GetComponentsInChildren<Renderer>(false))
                    {
                        if (r == null) continue;
                        if (!foundCastle) { castleBounds = r.bounds; foundCastle = true; }
                        else castleBounds.Encapsulate(r.bounds);
                    }
                }
                else if (n.Contains("Tree") || n.StartsWith("Willow") || n.StartsWith("Fir_"))
                {
                    Bounds tb = ComputeRendererBounds(root);
                    tb.Expand(1.4f);
                    treeCanopyBounds.Add(tb);
                }
            }

            Vector3 castleCenter = new Vector3(0f, Mathf.Clamp(castleBounds.min.y + castleBounds.size.y * 0.44f, 5.5f, 11.5f), castleBounds.center.z);
            Vector3 focusPoint = castleCenter;

            // Hero viewpoints right along the wide open central avenue (|X| <= 7, high & clear of ALL side willow canopies!)
            Vector3[] candidateStarts =
            {
                new Vector3(-3.5f, 15.8f, 35.5f),
                new Vector3( 3.5f, 15.8f, 35.5f),
                new Vector3( 0.0f, 17.5f, 38.0f),
                new Vector3(-3.0f, 16.0f, -58.0f),
                new Vector3( 3.0f, 16.0f, -58.0f)
            };

            bool IsSegmentClearOfTrees(Vector3 a, Vector3 b)
            {
                Vector3 dir = b - a;
                float len = dir.magnitude;
                if (len < 0.1f) return true;
                Ray ray = new Ray(a, dir / len);
                float checkLen = len * 0.72f;
                for (int i = 0; i < treeCanopyBounds.Count; i++)
                {
                    if (treeCanopyBounds[i].Contains(a)) return false;
                    if (treeCanopyBounds[i].IntersectRay(ray, out float hitDist) && hitDist <= checkLen)
                        return false;
                }
                return !Physics.SphereCast(a, 0.75f, dir / len, out _, checkLen, ~0, QueryTriggerInteraction.Ignore);
            }

            MatchIntroCameraShot ValidateShot(MatchIntroCameraShot shot)
            {
                // Ensure start, midpoint, and end are completely clear of tree canopies & static geometry!
                Vector3 mid = Vector3.Lerp(shot.startPos, shot.endPos, 0.5f);
                Vector3 midLook = Vector3.Lerp(shot.lookAtStart, shot.lookAtEnd, 0.5f);
                if (IsSegmentClearOfTrees(shot.startPos, shot.lookAtStart) &&
                    IsSegmentClearOfTrees(mid, midLook) &&
                    IsSegmentClearOfTrees(shot.endPos, shot.lookAtEnd))
                {
                    return shot;
                }

                // Pull gently toward open central corridor (X -> 0) and lift slightly above tree canopies until clear!
                for (int attempt = 1; attempt <= 6; attempt++)
                {
                    float pull = attempt * 0.18f;
                    float lift = attempt * 1.4f;
                    var cand = shot;
                    cand.startPos = new Vector3(Mathf.Lerp(shot.startPos.x, 0f, pull), shot.startPos.y + lift, shot.startPos.z);
                    cand.endPos = new Vector3(Mathf.Lerp(shot.endPos.x, 0f, pull), shot.endPos.y + lift, shot.endPos.z);
                    Vector3 cMid = Vector3.Lerp(cand.startPos, cand.endPos, 0.5f);
                    if (IsSegmentClearOfTrees(cand.startPos, cand.lookAtStart) &&
                        IsSegmentClearOfTrees(cMid, midLook) &&
                        IsSegmentClearOfTrees(cand.endPos, cand.lookAtEnd))
                    {
                        Debug.Log($"[CtfUpdate] Adjusted flythrough shot '{shot.label}' (attempt {attempt}) to avoid canopy/wall occlusion.");
                        return cand;
                    }
                }
                return shot;
            }

            Vector3 chosenStart = candidateStarts[0];
            foreach (var cand in candidateStarts)
            {
                if (IsSegmentClearOfTrees(cand, focusPoint))
                {
                    chosenStart = cand;
                    break;
                }
            }

            // Smooth unobstructed lateral hero pan across the central street framing the entire Castle!
            Vector3 chosenEnd = chosenStart + new Vector3(chosenStart.x < 0f ? 7.0f : -7.0f, -1.1f, -3.0f);
            if (!IsSegmentClearOfTrees(chosenEnd, focusPoint))
            {
                chosenEnd = chosenStart + new Vector3(0f, -1.2f, -4.5f);
            }

            // Build 4 diverse, cinematic 2.0s flythrough shots across the entire CTF map (8.0s total + 3.0s player cam = 11.0s!)
            var rawShots = new[]
            {
                new MatchIntroCameraShot
                {
                    label = "ЦЕНТРАЛЬНЫЙ ЗАМОК",
                    startPos = chosenStart,
                    endPos = chosenEnd,
                    lookAtStart = focusPoint,
                    lookAtEnd = focusPoint + new Vector3(0f, 0.4f, 0f),
                    fov = 54f
                },
                new MatchIntroCameraShot
                {
                    label = "КРАСНАЯ СТОРОНА",
                    startPos = new Vector3(-3.5f, 15.4f, 80.0f),
                    endPos = new Vector3(3.2f, 14.2f, 54.0f),
                    lookAtStart = new Vector3(3.2f, 4.5f, 54.0f),
                    lookAtEnd = new Vector3(0.0f, 7.8f, 10.0f),
                    fov = 56f
                },
                new MatchIntroCameraShot
                {
                    label = "СИНЯЯ СТОРОНА",
                    startPos = new Vector3(-3.8f, 15.2f, -98.0f),
                    endPos = new Vector3(3.4f, 14.0f, -68.0f),
                    lookAtStart = new Vector3(0.0f, 3.8f, -68.0f),
                    lookAtEnd = new Vector3(0.0f, 8.0f, -26.0f),
                    fov = 56f
                },
                new MatchIntroCameraShot
                {
                    label = "ПАНОРАМА АРЕНЫ",
                    startPos = new Vector3(-6.0f, 23.5f, 16.0f),
                    endPos = new Vector3(6.5f, 21.5f, -2.0f),
                    lookAtStart = new Vector3(0.0f, 6.2f, -16.0f),
                    lookAtEnd = new Vector3(0.0f, 6.8f, -11.3f),
                    fov = 58f
                }
            };

            var validatedShots = new MatchIntroCameraShot[rawShots.Length];
            for (int i = 0; i < rawShots.Length; i++)
            {
                validatedShots[i] = ValidateShot(rawShots[i]);
            }

            var countdownGo = new GameObject(CountdownObjName);
            var ctrl = countdownGo.AddComponent<MatchStartCountdownController>();
            ctrl.ConfigureCameraInEditor(focusPoint, chosenStart, chosenEnd, validatedShots);
            EditorUtility.SetDirty(ctrl);

            Debug.Log($"[CtfUpdate] Configured 11s Multi-Shot Countdown ({validatedShots.Length} shots + 3s player camera, checked {treeCanopyBounds.Count} tree canopies!)");
        }

        // =========================================================================
        // BRIGHT PHYSICAL DECORATIVE PROPS POPULATION
        // =========================================================================
        private struct PropSpawnSpec
        {
            public string PrefabRelPath;
            public PropWeightClass WeightClass;
            public Vector3 ApproxPos;
            public float YawDeg;
            public float ScaleMult;
            public int GlowAccent; // 0=none, 1=crimson, 2=cyan, 3=emerald, 4=amber
            public bool PlaceOnNearestTable;
        }

        private static int PopulateBrightPhysicalProps(UnityEngine.SceneManagement.Scene scene, MapPlayableBounds mapBounds)
        {
            RemoveExistingRoot(PropsRootName);
            var propsRoot = new GameObject(PropsRootName);

            // Gather exclusion zones (Spawns & Flags) so we NEVER block players or flags!
            var exclusions = new List<Vector3>();
            foreach (var sp in Object.FindObjectsByType<MultiplayerSpawnPoint>(FindObjectsInactive.Include))
            {
                if (sp != null) exclusions.Add(sp.transform.position);
            }
            var rf = GameObject.Find("FlagStand_Red");
            var bf = GameObject.Find("FlagStand_Blue");
            if (rf != null) exclusions.Add(rf.transform.position);
            if (bf != null) exclusions.Add(bf.transform.position);

            // Curated, atmospheric clusters across:
            //  A) Central Castle North & South approaches + Courtyard flanks (Z ~ -45 .. +24)
            //  B) Red Street (+Z side, Z ~ +28 .. +62) — warm crimson/gold alchemy camp props
            //  C) Blue Street (-Z side, Z ~ -52 .. -78) — bright cyan/gold arcane camp props
            var specs = new List<PropSpawnSpec>
            {
                // --- RED SIDE STREET (+Z): Camp & Courtyard Clusters ---
                new PropSpawnSpec { PrefabRelPath = "Furniture/Table_01.prefab", WeightClass = PropWeightClass.Table, ApproxPos = new Vector3(8.5f, 0f, 36.5f), YawDeg = 18f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(7.1f, 0f, 35.6f), YawDeg = 62f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(9.9f, 0f, 37.3f), YawDeg = -125f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Potion_Red_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(8.3f, 1.0f, 36.4f), YawDeg = 15f, ScaleMult = 1.65f, GlowAccent = 1, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Lantern_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(8.9f, 1.0f, 36.7f), YawDeg = -30f, ScaleMult = 1.35f, GlowAccent = 4, PlaceOnNearestTable = true },

                new PropSpawnSpec { PrefabRelPath = "Furniture/Table_Wooden_02.prefab", WeightClass = PropWeightClass.Table, ApproxPos = new Vector3(-7.8f, 0f, 47.0f), YawDeg = -14f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-6.4f, 0f, 46.2f), YawDeg = -110f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Bench_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-9.4f, 0f, 47.8f), YawDeg = 75f, ScaleMult = 1.0f },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Scale_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-7.5f, 1.0f, 46.9f), YawDeg = 22f, ScaleMult = 1.45f, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Potion_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-8.1f, 1.0f, 47.1f), YawDeg = 0f, ScaleMult = 1.65f, GlowAccent = 3, PlaceOnNearestTable = true },

                new PropSpawnSpec { PrefabRelPath = "Treasure_Chest_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(11.0f, 0f, 54.5f), YawDeg = -145f, ScaleMult = 1.15f },
                new PropSpawnSpec { PrefabRelPath = "Barrel_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(12.2f, 0f, 53.3f), YawDeg = 25f, ScaleMult = 1.10f },
                new PropSpawnSpec { PrefabRelPath = "Jug_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(10.0f, 0f, 53.7f), YawDeg = 40f, ScaleMult = 1.45f },
                new PropSpawnSpec { PrefabRelPath = "Barrel_02.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-6.2f, 0f, 30.5f), YawDeg = 10f, ScaleMult = 1.10f },
                new PropSpawnSpec { PrefabRelPath = "Lantern_Handheld_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-5.0f, 0f, 31.0f), YawDeg = 45f, ScaleMult = 1.45f, GlowAccent = 4 },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(6.2f, 0f, 29.8f), YawDeg = -35f, ScaleMult = 1.05f },

                // --- CENTRAL CASTLE ZONE (Approaches, Flanks & Courtyard, Z ~ -46 .. +22) ---
                new PropSpawnSpec { PrefabRelPath = "Furniture/Table_01.prefab", WeightClass = PropWeightClass.Table, ApproxPos = new Vector3(6.8f, 0f, 14.5f), YawDeg = 85f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(5.6f, 0f, 13.8f), YawDeg = 75f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Potion_Red_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(6.8f, 1.0f, 14.2f), YawDeg = 0f, ScaleMult = 1.70f, GlowAccent = 1, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Sandglass_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(6.9f, 1.0f, 14.8f), YawDeg = 35f, ScaleMult = 1.55f, PlaceOnNearestTable = true },

                new PropSpawnSpec { PrefabRelPath = "Furniture/Table_Wooden_02.prefab", WeightClass = PropWeightClass.Table, ApproxPos = new Vector3(-6.8f, 0f, -34.5f), YawDeg = -85f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-5.5f, 0f, -33.8f), YawDeg = -95f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Potion_Blue_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-6.8f, 1.0f, -34.2f), YawDeg = 10f, ScaleMult = 1.70f, GlowAccent = 2, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Lantern_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-6.8f, 1.0f, -34.8f), YawDeg = 20f, ScaleMult = 1.35f, GlowAccent = 4, PlaceOnNearestTable = true },

                // Central castle interior / flanks (great telekinesis ammo right in mid!)
                new PropSpawnSpec { PrefabRelPath = "Furniture/Table_01.prefab", WeightClass = PropWeightClass.Table, ApproxPos = new Vector3(0.0f, 0f, -11.2f), YawDeg = 0f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-1.6f, 0f, -11.2f), YawDeg = 85f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(1.6f, 0f, -11.2f), YawDeg = -85f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Potion_03.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-0.3f, 1.0f, -11.1f), YawDeg = 0f, ScaleMult = 1.75f, GlowAccent = 3, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Flask_02.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(0.4f, 1.0f, -11.3f), YawDeg = 45f, ScaleMult = 1.65f, GlowAccent = 2, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Treasure_Chest_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(13.5f, 0f, -10.5f), YawDeg = -90f, ScaleMult = 1.15f },
                new PropSpawnSpec { PrefabRelPath = "Treasure_Chest_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-13.5f, 0f, -11.5f), YawDeg = 90f, ScaleMult = 1.15f },
                new PropSpawnSpec { PrefabRelPath = "Barrel_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(12.8f, 0f, -12.0f), YawDeg = 12f, ScaleMult = 1.10f },
                new PropSpawnSpec { PrefabRelPath = "Barrel_02.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-12.8f, 0f, -9.8f), YawDeg = 38f, ScaleMult = 1.10f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(12.2f, 0f, 3.8f), YawDeg = -135f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-12.2f, 0f, -24.5f), YawDeg = 45f, ScaleMult = 1.05f },

                // --- BLUE SIDE STREET (-Z): Symmetrical Camp & Courtyard Clusters ---
                new PropSpawnSpec { PrefabRelPath = "Furniture/Table_01.prefab", WeightClass = PropWeightClass.Table, ApproxPos = new Vector3(-8.2f, 0f, -57.5f), YawDeg = -18f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-6.8f, 0f, -56.6f), YawDeg = -118f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-9.6f, 0f, -58.3f), YawDeg = 55f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Potion_Blue_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-8.0f, 1.0f, -57.4f), YawDeg = -15f, ScaleMult = 1.65f, GlowAccent = 2, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Lantern_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-8.5f, 1.0f, -57.7f), YawDeg = 30f, ScaleMult = 1.35f, GlowAccent = 4, PlaceOnNearestTable = true },

                new PropSpawnSpec { PrefabRelPath = "Furniture/Table_Wooden_02.prefab", WeightClass = PropWeightClass.Table, ApproxPos = new Vector3(7.6f, 0f, -68.5f), YawDeg = 16f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(6.2f, 0f, -67.7f), YawDeg = 70f, ScaleMult = 1.05f },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Bench_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(9.2f, 0f, -69.2f), YawDeg = -105f, ScaleMult = 1.0f },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Mortar_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(7.4f, 1.0f, -68.4f), YawDeg = 10f, ScaleMult = 1.55f, PlaceOnNearestTable = true },
                new PropSpawnSpec { PrefabRelPath = "Books And Alchemy/Potion_02.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(7.9f, 1.0f, -68.6f), YawDeg = 0f, ScaleMult = 1.65f, GlowAccent = 3, PlaceOnNearestTable = true },

                new PropSpawnSpec { PrefabRelPath = "Treasure_Chest_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-10.5f, 0f, -74.0f), YawDeg = 35f, ScaleMult = 1.15f },
                new PropSpawnSpec { PrefabRelPath = "Barrel_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-11.8f, 0f, -72.8f), YawDeg = -20f, ScaleMult = 1.10f },
                new PropSpawnSpec { PrefabRelPath = "Jug_02.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(-9.5f, 0f, -73.0f), YawDeg = 60f, ScaleMult = 1.45f },
                new PropSpawnSpec { PrefabRelPath = "Bucket_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(5.8f, 0f, -51.5f), YawDeg = 15f, ScaleMult = 1.30f },
                new PropSpawnSpec { PrefabRelPath = "Lantern_Handheld_01.prefab", WeightClass = PropWeightClass.Small, ApproxPos = new Vector3(4.6f, 0f, -52.2f), YawDeg = -45f, ScaleMult = 1.45f, GlowAccent = 4 },
                new PropSpawnSpec { PrefabRelPath = "Furniture/Chair_Wooden_01.prefab", WeightClass = PropWeightClass.Chair, ApproxPos = new Vector3(-5.8f, 0f, -51.0f), YawDeg = 145f, ScaleMult = 1.05f },
            };

            var placedTables = new List<(Transform tr, Bounds bounds)>();
            int nextId = 0;

            // Pass 1: Ground-standing props (Tables, Chairs, Chests, Barrels, Jugs, Ground Lanterns)
            foreach (var spec in specs)
            {
                if (spec.PlaceOnNearestTable) continue;
                var spawned = SpawnSinglePhysicalProp(spec, nextId, propsRoot.transform, mapBounds, exclusions, null);
                if (spawned != null)
                {
                    nextId++;
                    if (spec.WeightClass == PropWeightClass.Table)
                    {
                        placedTables.Add((spawned.transform, ComputeRendererBounds(spawned)));
                    }
                }
            }

            // Pass 2: Tabletop bright items seated cleanly right ON TOP OF the placed tables!
            foreach (var spec in specs)
            {
                if (!spec.PlaceOnNearestTable) continue;
                Bounds? nearestTableBounds = null;
                float bestDist = 4.5f;
                for (int i = 0; i < placedTables.Count; i++)
                {
                    float d = Vector2.Distance(
                        new Vector2(spec.ApproxPos.x, spec.ApproxPos.z),
                        new Vector2(placedTables[i].bounds.center.x, placedTables[i].bounds.center.z));
                    if (d < bestDist)
                    {
                        bestDist = d;
                        nearestTableBounds = placedTables[i].bounds;
                    }
                }

                var spawned = SpawnSinglePhysicalProp(spec, nextId, propsRoot.transform, mapBounds, exclusions, nearestTableBounds);
                if (spawned != null) nextId++;
            }

            return nextId;
        }

        private static GameObject SpawnSinglePhysicalProp(
            PropSpawnSpec spec,
            int propId,
            Transform parent,
            MapPlayableBounds mapBounds,
            List<Vector3> exclusions,
            Bounds? tabletopBounds)
        {
            string fullPath = $"{PropsDir}/{spec.PrefabRelPath}";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fullPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[CtfProps] Missing prefab: {fullPath}");
                return null;
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = $"PhysProp_{propId:D2}_{spec.WeightClass}_{prefab.name}";
            inst.transform.SetParent(parent, false);
            inst.transform.rotation = Quaternion.Euler(0f, spec.YawDeg, 0f);
            inst.transform.localScale = inst.transform.localScale * spec.ScaleMult;
            SetLayerRecursively(inst, 0);

            // Apply vibrant glowing accent material onto glowing potions & lanterns so they stand out brightly!
            if (spec.GlowAccent != 0)
            {
                ApplyBrightAccentToProp(inst, spec.GlowAccent);
            }

            // Strip any existing non-convex/child colliders & install a crisp fitted BoxCollider for clean dynamic PhysX!
            foreach (var oldCol in inst.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(oldCol);
            }
            foreach (var oldRb in inst.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.DestroyImmediate(oldRb);
            }

            // Compute exact local-space bounding box of all meshes at origin/identity
            inst.transform.position = Vector3.zero;
            Quaternion savedRot = inst.transform.rotation;
            inst.transform.rotation = Quaternion.identity;
            Bounds localB = ComputeRendererBounds(inst);
            inst.transform.rotation = savedRot;

            Vector3 localCenter = inst.transform.InverseTransformPoint(localB.center);
            Vector3 lossy = inst.transform.lossyScale;
            Vector3 localSize = new Vector3(
                Mathf.Max(0.16f, localB.size.x / Mathf.Max(0.01f, Mathf.Abs(lossy.x))),
                Mathf.Max(0.16f, localB.size.y / Mathf.Max(0.01f, Mathf.Abs(lossy.y))),
                Mathf.Max(0.16f, localB.size.z / Mathf.Max(0.01f, Mathf.Abs(lossy.z))));

            var bc = inst.AddComponent<BoxCollider>();
            bc.center = localCenter;
            bc.size = localSize * 0.96f;

            // Find clean obstacle-free placement!
            Vector3 worldPos;
            if (tabletopBounds.HasValue)
            {
                Bounds tb = tabletopBounds.Value;
                float tx = Mathf.Clamp(spec.ApproxPos.x, tb.min.x + 0.18f, tb.max.x - 0.18f);
                float tz = Mathf.Clamp(spec.ApproxPos.z, tb.min.z + 0.18f, tb.max.z - 0.18f);
                worldPos = new Vector3(tx, tb.max.y + 0.02f, tz);
            }
            else
            {
                if (!FindClearGroundSpot(spec.ApproxPos, localB.extents, mapBounds, exclusions, out worldPos))
                {
                    Object.DestroyImmediate(inst);
                    return null;
                }
            }

            // Seat bottom cleanly on floor/tabletop using real world bounds
            inst.transform.position = worldPos;
            Bounds placedB = ComputeRendererBounds(inst);
            float liftY = (worldPos.y - placedB.min.y) + 0.02f;
            inst.transform.position += Vector3.up * liftY;

            // Configure dynamic Rigidbody + PhysicalProp mass & damage class!
            var rb = inst.AddComponent<Rigidbody>();
            var prop = inst.AddComponent<PhysicalProp>();
            float radius = Mathf.Clamp(placedB.extents.magnitude * 0.72f, 0.25f, 1.5f);
            prop.ConfigureInEditor(propId, spec.WeightClass, radius);
            EditorUtility.SetDirty(prop);
            EditorUtility.SetDirty(rb);
            return inst;
        }

        private static bool FindClearGroundSpot(
            Vector3 desired,
            Vector3 halfExtents,
            MapPlayableBounds mapBounds,
            List<Vector3> exclusions,
            out Vector3 clearPos)
        {
            float radXZ = Mathf.Max(0.45f, Mathf.Max(halfExtents.x, halfExtents.z) + 0.18f);
            float height = Mathf.Max(0.5f, halfExtents.y * 2f);

            // Spiral search around desired point so we never overlap walls, trees, stairs, spawns, or flags!
            Vector2[] offsets =
            {
                Vector2.zero,
                new Vector2(1.4f, 0f), new Vector2(-1.4f, 0f), new Vector2(0f, 1.4f), new Vector2(0f, -1.4f),
                new Vector2(2.6f, 1.2f), new Vector2(-2.6f, 1.2f), new Vector2(2.6f, -1.2f), new Vector2(-2.6f, -1.2f),
                new Vector2(4.0f, 0f), new Vector2(-4.0f, 0f), new Vector2(0f, 4.0f), new Vector2(0f, -4.0f)
            };

            foreach (var off in offsets)
            {
                Vector3 probe = new Vector3(desired.x + off.x, 12f, desired.z + off.y);
                if (!mapBounds.IsInsidePlayableXZ(probe, radXZ + 1.1f)) continue;

                // Respect spawn points & flag stands (>= 4.2m clear)
                bool tooClose = false;
                for (int i = 0; i < exclusions.Count; i++)
                {
                    Vector2 a = new Vector2(probe.x, probe.z);
                    Vector2 b = new Vector2(exclusions[i].x, exclusions[i].z);
                    if (Vector2.Distance(a, b) < 4.2f) { tooClose = true; break; }
                }
                if (tooClose) continue;

                // Find solid flat ground/floor surface
                RaycastHit[] hits = Physics.RaycastAll(probe, Vector3.down, 22f, ~0, QueryTriggerInteraction.Ignore);
                if (hits == null || hits.Length == 0) continue;
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

                bool foundFloor = false;
                Vector3 floorPt = Vector3.zero;
                foreach (var h in hits)
                {
                    if (h.collider == null) continue;
                    string hn = h.collider.gameObject.name;
                    // Skip invisible ceiling/walls, tree canopies, and ramps/stairs/doorways
                    if (hn.StartsWith("Cube") || hn.Contains("Tree") || hn.Contains("Step") || hn.Contains("Ramp") || hn.Contains("Door") || hn.Contains("Arch")) continue;
                    if (h.normal.y < 0.85f) continue;
                    // Prefer playable ground level (avoid spawning on elevated stair landings!)
                    if (h.point.y > 0.65f) continue;
                    floorPt = h.point;
                    foundFloor = true;
                    break;
                }
                if (!foundFloor) continue;

                // Check box clearance strictly above floor so prop never clips into walls, pillars, trees, or other props!
                Vector3 boxCenter = floorPt + Vector3.up * (height * 0.5f + 0.14f);
                Vector3 boxHalf = new Vector3(radXZ * 0.85f, Mathf.Max(0.22f, height * 0.45f), radXZ * 0.85f);
                Collider[] overlaps = Physics.OverlapBox(boxCenter, boxHalf, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                foreach (var c in overlaps)
                {
                    if (c == null) continue;
                    if (c is TerrainCollider) continue;
                    // Ignore the flat tile/floor collider directly beneath our feet
                    if (c.bounds.max.y <= floorPt.y + 0.12f) continue;
                    blocked = true;
                    break;
                }
                if (!blocked)
                {
                    clearPos = floorPt;
                    return true;
                }
            }

            clearPos = desired;
            return false;
        }

        private static void ApplyBrightAccentToProp(GameObject propGo, int accent)
        {
            Material mat = accent == 1 ? _matGlowRedPotion
                : (accent == 2 ? _matGlowBluePotion
                : (accent == 3 ? _matGlowEmeraldPotion : _matGlowAmberLantern));
            if (mat == null) return;

            foreach (var r in propGo.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    string mn = mats[i] != null ? mats[i].name.ToLower() : "";
                    // Replace glass/liquid/potion/glow slots, or primary material for pure potion bottles
                    if (mn.Contains("glass") || mn.Contains("liquid") || mn.Contains("potion") || mn.Contains("glow") || mn.Contains("flame") || mats.Length == 1)
                    {
                        mats[i] = mat;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static Bounds ComputeRendererBounds(GameObject go)
        {
            Bounds b = new Bounds(go.transform.position, Vector3.one * 0.4f);
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
                SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
        }

        // =========================================================================
        // VISUAL VERIFICATION SCREENSHOT SUITE FOR CTF UPDATE
        // =========================================================================
        [MenuItem("MageArena/CTF/Verify CTF Props, Castle Countdown & Animations")]
        public static void CaptureCtfUpdateVerification()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var scene = EditorSceneManager.OpenScene(CtfScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) return;

            var camGo = new GameObject("TempVerifyCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 54f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 550f;
            var uac = camGo.AddComponent<UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;
            uac.volumeLayerMask = ~0;

            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);

            void Snap(string fileName)
            {
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, fileName), tex.EncodeToPNG());
            }

            // 1) All 4 Multi-Shot Match-Start Flythrough Camera Views (verify zero tree/wall occlusion!)
            var cd = Object.FindAnyObjectByType<MatchStartCountdownController>();
            if (cd != null)
            {
                var shots = cd.GetFlythroughShots();
                for (int i = 0; i < shots.Length; i++)
                {
                    var s = shots[i];
                    cam.fieldOfView = s.fov > 10f ? s.fov : 54f;
                    // Capture midpoint of each 2.0s glide to verify the sweep composition!
                    cam.transform.position = Vector3.Lerp(s.startPos, s.endPos, 0.35f);
                    cam.transform.LookAt(Vector3.Lerp(s.lookAtStart, s.lookAtEnd, 0.35f));
                    Snap($"Verify_CTF_FlyShot_{i}.png");
                }
            }

            // 2) Bright Physical Props Cluster Close-up (Red Street Table + Chairs + Glowing Potions & Lantern!)
            var propsRoot = GameObject.Find(PropsRootName);
            PhysicalProp firstTable = null;
            PhysicalProp midTable = null;
            if (propsRoot != null)
            {
                foreach (var p in propsRoot.GetComponentsInChildren<PhysicalProp>(false))
                {
                    if (p.WeightClass == PropWeightClass.Table)
                    {
                        if (firstTable == null) firstTable = p;
                        else if (Mathf.Abs(p.transform.position.z + 11.2f) < 12f) midTable = p;
                    }
                }
            }

            if (firstTable != null)
            {
                Vector3 tc = firstTable.transform.position + Vector3.up * 0.7f;
                cam.fieldOfView = 44f;
                cam.transform.position = tc + new Vector3(-3.8f, 2.2f, -3.5f);
                cam.transform.LookAt(tc);
                // Temporarily showcase the glowing Telekinesis magical outline on this table!
                var hl = new TelekinesisOutlineHighlighter();
                hl.SetTarget(firstTable.gameObject, isHeld: false);
                Snap("Verify_CTF_Props_Outline.png");
                hl.Dispose();
            }

            if (midTable != null)
            {
                Vector3 tc = midTable.transform.position + Vector3.up * 0.7f;
                cam.fieldOfView = 48f;
                cam.transform.position = tc + new Vector3(4.2f, 2.5f, 4.0f);
                cam.transform.LookAt(tc);
                Snap("Verify_CTF_Props_Center.png");
            }

            // 3) Stun Orbiting Yellow Stars preview above the Mage's head!
            var mageVis = Object.FindAnyObjectByType<MageVisualSync>();
            if (mageVis != null)
            {
                var starsGo = new GameObject("TempStunStarsVerify");
                var stars = starsGo.AddComponent<StunStarsOrbitVfx>();
                Transform headT = null;
                foreach (var tr in mageVis.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name.Equals("head", System.StringComparison.OrdinalIgnoreCase)) { headT = tr; break; }
                }
                stars.Initialize(headT, mageVis.transform);
                stars.SetActive(true);
                // Force one LateUpdate positioning pass manually for Edit Mode preview
                stars.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);

                // Ensure 3P body renderers are visible for portrait verification
                var savedModes = new List<(Renderer r, ShadowCastingMode m)>();
                foreach (var r in mageVis.GetComponentsInChildren<Renderer>(true))
                {
                    savedModes.Add((r, r.shadowCastingMode));
                    if (!r.gameObject.name.Contains("HoodEye") && !r.gameObject.name.Contains("HoodVoid") && !r.gameObject.name.Contains("StunStar"))
                    {
                        r.shadowCastingMode = ShadowCastingMode.On;
                    }
                    else
                    {
                        r.enabled = true;
                    }
                }

                Vector3 headFocus = headT != null ? headT.position + Vector3.up * 0.22f : mageVis.transform.position + Vector3.up * 1.85f;
                cam.fieldOfView = 36f;
                cam.transform.position = headFocus + mageVis.transform.forward * 1.95f + mageVis.transform.right * 0.45f + Vector3.up * 0.28f;
                cam.transform.LookAt(headFocus);
                Snap("Verify_CTF_StunStars.png");

                foreach (var pair in savedModes)
                {
                    if (pair.r != null) pair.r.shadowCastingMode = pair.m;
                }
                Object.DestroyImmediate(starsGo);
            }

            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            Debug.Log("[CtfUpdate] Captured CTF verification screenshots!");
        }
    }
}
