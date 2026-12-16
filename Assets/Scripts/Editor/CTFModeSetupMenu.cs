using System.IO;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using MageArena.Multiplayer;
using MageArena.UI;
using MageArena.Visuals;
using MageArena.World;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Generates all CTF assets (Blue Mage Robe skin, Flag.shadergraph waving Red/Blue flags)
    /// and wires CtfFlagManager, team-tagged spawns, realistic waving world flags, and Lobby prefab
    /// WITHOUT disturbing the user's invisible walls or map geometry!
    /// </summary>
    public static class CTFModeSetupMenu
    {
        private const string CtfScenePath = "Assets/Scenes/CTF.unity";
        private const string ResDir = "Assets/Resources/CTF";
        private const string FlagShaderMatSrc = "Assets/Plugins/Flag Rainbow Shaders/Artwork/Materials/Flag.mat";
        private const string RobeTexSrc = "Assets/Models/Mage/Textures/Mage_Robe_BaseColor.png";
        private const string RobeMatSrc = "Assets/Models/Mage/Materials/Mat_Mage_Robe.mat";
        private const string LobbyPrefabPath = "Assets/Prefabs/LobbyAndMatchManager.prefab";

        [MenuItem("MageArena/CTF/Setup Full PvP CTF Mode & Assets")]
        public static void SetupFullCtfMode()
        {
            Directory.CreateDirectory(ResDir);

            // 1. Generate Blue Team Mage Robe texture & material (preserves gold trim & dark hood!)
            BuildBlueMageRobeAssets();

            // 2. Generate weathered heraldic Red & Blue flag textures + Flag.shadergraph waving materials
            var redFlagMat = BuildWavingFlagMaterial("Red", new Color(0.76f, 0.11f, 0.13f), new Color(0.95f, 0.78f, 0.34f));
            var blueFlagMat = BuildWavingFlagMaterial("Blue", new Color(0.11f, 0.30f, 0.78f), new Color(0.84f, 0.90f, 0.98f));
            var poleMat = CreateSimpleLitMat(ResDir + "/Mat_CTF_FlagPole.mat", new Color(0.20f, 0.15f, 0.11f), 0.18f, 0.25f);
            var spearMat = CreateSimpleLitMat(ResDir + "/Mat_CTF_FlagSpear.mat", new Color(0.68f, 0.71f, 0.76f), 0.65f, 0.75f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 3. Open CTF.unity and wire team spawns, waving world flags, and CtfFlagManager
            var scene = EditorSceneManager.OpenScene(CtfScenePath, OpenSceneMode.Single);

            // Tag RedSpawn_1..4 (teamId=1) and BlueSpawn_1..4 (teamId=2)
            int redSpawns = 0, blueSpawns = 0;
            foreach (var sp in Object.FindObjectsByType<MultiplayerSpawnPoint>(FindObjectsInactive.Include))
            {
                if (sp.name.StartsWith("RedSpawn"))
                {
                    sp.Configure(sp.SpawnIndex, sp.ZoneLabel, team: 1);
                    EditorUtility.SetDirty(sp);
                    redSpawns++;
                }
                else if (sp.name.StartsWith("BlueSpawn"))
                {
                    sp.Configure(sp.SpawnIndex, sp.ZoneLabel, team: 2);
                    EditorUtility.SetDirty(sp);
                    blueSpawns++;
                }
            }

            // Replace old rigid cube banners on FlagStand_Red & FlagStand_Blue with pedestals + waving WorldFlag_Red / WorldFlag_Blue
            var redStand = GameObject.Find("FlagStand_Red");
            var blueStand = GameObject.Find("FlagStand_Blue");

            StripOldStaticFlagParts(redStand);
            StripOldStaticFlagParts(blueStand);

            DestroyIfExists("WorldFlag_Red");
            DestroyIfExists("WorldFlag_Blue");

            Transform wfRed = null, wfBlue = null;
            if (redStand != null)
            {
                wfRed = BuildWorldWavingFlag("WorldFlag_Red", redStand.transform.position, redFlagMat, poleMat, spearMat, new Color(1f, 0.24f, 0.18f));
            }
            if (blueStand != null)
            {
                wfBlue = BuildWorldWavingFlag("WorldFlag_Blue", blueStand.transform.position, blueFlagMat, poleMat, spearMat, new Color(0.22f, 0.56f, 1f));
            }

            // Ensure CtfFlagManager scene NetworkObject exists and is wired
            var existingMgr = Object.FindAnyObjectByType<CtfFlagManager>();
            GameObject mgrGo = existingMgr != null ? existingMgr.gameObject : new GameObject("CtfFlagManager");
            if (mgrGo.GetComponent<NetworkObject>() == null) mgrGo.AddComponent<NetworkObject>();
            var mgr = mgrGo.GetComponent<CtfFlagManager>() ?? mgrGo.AddComponent<CtfFlagManager>();

            var mso = new SerializedObject(mgr);
            mso.FindProperty("redBaseStand").objectReferenceValue = redStand != null ? redStand.transform : null;
            mso.FindProperty("blueBaseStand").objectReferenceValue = blueStand != null ? blueStand.transform : null;
            mso.FindProperty("worldFlagRed").objectReferenceValue = wfRed;
            mso.FindProperty("worldFlagBlue").objectReferenceValue = wfBlue;
            mso.ApplyModifiedProperties();

            // Ensure MultiplayerMatchUI exists on CTF.unity
            if (Object.FindAnyObjectByType<MultiplayerMatchUI>() == null)
            {
                var uiGo = new GameObject("MultiplayerMatchUI");
                uiGo.AddComponent<MultiplayerMatchUI>();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, CtfScenePath);

            // 4. Update LobbyAndMatchManager.prefab to ensure ctfSceneName = "CTF"
            var lobbyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LobbyPrefabPath);
            if (lobbyPrefab != null)
            {
                var lc = lobbyPrefab.GetComponent<LobbyAndMatchManager>();
                if (lc != null)
                {
                    var lso = new SerializedObject(lc);
                    var ctfProp = lso.FindProperty("ctfSceneName");
                    if (ctfProp != null) ctfProp.stringValue = "CTF";
                    lso.ApplyModifiedProperties();
                    EditorUtility.SetDirty(lobbyPrefab);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[CTFModeSetup] Full PvP CTF setup complete! RedSpawns={redSpawns}, BlueSpawns={blueSpawns}, WavingFlags=2 (Flag.shadergraph), BlueMageRobe ready, CtfFlagManager wired.");
        }

        [MenuItem("MageArena/CTF/Fix Foliage Wind & Player Camera Height")]
        public static void FixFoliageWindAndPlayerCamera()
        {
            // 1. Calm down ALL Idyllic Fantasy Nature vegetation materials & WindControl prefab
            const float calmWindSpeed = 0.14f;
            const float calmWindStrength = 0.18f;
            const float calmWaveScale = 0.45f;
            const float calmWindVariation = 0.25f;

            int fixedMats = 0;
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/Idyllic Fantasy Nature/Materials" });
            foreach (string guid in matGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;
                if (!mat.HasProperty("_Wind_Speed")) continue;

                float curSpeed = mat.GetFloat("_Wind_Speed");
                // Keep ultra-calm water plants (<= 0.07) untouched; slow down all frantic trees/bushes/grass/reeds!
                if (curSpeed > 0.07f)
                {
                    mat.SetFloat("_Wind_Speed", calmWindSpeed);
                    if (mat.HasProperty("_WindSpeed")) mat.SetFloat("_WindSpeed", calmWindSpeed);
                    if (mat.HasProperty("_Wind_Strength")) mat.SetFloat("_Wind_Strength", calmWindStrength);
                    if (mat.HasProperty("_WindStrength")) mat.SetFloat("_WindStrength", calmWindStrength);
                    if (mat.HasProperty("_Wave_Scale")) mat.SetFloat("_Wave_Scale", calmWaveScale);
                    if (mat.HasProperty("_Wind_Variation")) mat.SetFloat("_Wind_Variation", calmWindVariation);
                    EditorUtility.SetDirty(mat);
                    fixedMats++;
                }
            }

            // Update WindControl.prefab so its OnValidate never overwrites materials back to 1.0!
            const string windPrefabPath = "Assets/Idyllic Fantasy Nature/Prefabs/Code Related/WindControl.prefab";
            var windPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(windPrefabPath);
            if (windPrefab != null)
            {
                foreach (var comp in windPrefab.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (comp == null || comp.GetType().Name != "WindControl") continue;
                    var wso = new SerializedObject(comp);
                    var sp = wso.FindProperty("_windSpeed"); if (sp != null) sp.floatValue = calmWindSpeed;
                    var st = wso.FindProperty("_windStrength"); if (st != null) st.floatValue = calmWindStrength;
                    var ws = wso.FindProperty("_waveScale"); if (ws != null) ws.floatValue = calmWaveScale;
                    var wv = wso.FindProperty("_windVariation"); if (wv != null) wv.floatValue = calmWindVariation;
                    wso.ApplyModifiedProperties();
                    EditorUtility.SetDirty(comp);
                    EditorUtility.SetDirty(windPrefab);
                }
            }

            // 2. Measure exact Mage Head bone Y in CTF.unity so camera sits cleanly at eye level (not above hood!)
            var ctfScene = EditorSceneManager.OpenScene(CtfScenePath, OpenSceneMode.Single);
            float targetEyeY = 1.52f;
            var ctfPlayer = GameObject.Find("Player");
            if (ctfPlayer != null)
            {
                var anim = ctfPlayer.GetComponentInChildren<Animator>(true);
                float headLocalY = -1f;
                if (anim != null && anim.isHuman)
                {
                    var head = anim.GetBoneTransform(HumanBodyBones.Head);
                    if (head != null)
                    {
                        headLocalY = head.position.y - ctfPlayer.transform.position.y;
                    }
                }
                var rends = ctfPlayer.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                float meshTopY = -1f;
                foreach (var r in rends)
                {
                    if (r.gameObject.layer == LayerMask.NameToLayer("Viewmodel")) continue;
                    meshTopY = Mathf.Max(meshTopY, r.bounds.max.y - ctfPlayer.transform.position.y);
                }
                if (headLocalY > 0.8f)
                {
                    // Eyes sit right around head bone + 0.04m (well inside the head, below hood peak!)
                    targetEyeY = Mathf.Clamp(headLocalY + 0.04f, 1.44f, 1.56f);
                }
                Debug.Log($"[WindAndCamFix] Measured Mage headBoneLocalY={headLocalY:F3}m, meshTopLocalY={meshTopY:F3}m -> setting exact eye camera Y={targetEyeY:F3}m (was 1.700m).");
            }

            // 3. Apply exact eye camera height across ALL playable scenes + NetworkMagePlayer.prefab
            string[] scenesToFix =
            {
                "Assets/Scenes/CTF.unity",
                "Assets/Scenes/NordicFortressScene.unity",
                "Assets/Scenes/NordicArenaScene.unity"
            };
            int scenesUpdated = 0;
            foreach (string sPath in scenesToFix)
            {
                if (!File.Exists(sPath)) continue;
                var sc = EditorSceneManager.OpenScene(sPath, OpenSceneMode.Single);
                bool dirty = false;

                // Update any WindControl placed in the scene
                foreach (var comp in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                {
                    if (comp == null || comp.GetType().Name != "WindControl") continue;
                    var wso = new SerializedObject(comp);
                    var sp = wso.FindProperty("_windSpeed"); if (sp != null) sp.floatValue = calmWindSpeed;
                    var st = wso.FindProperty("_windStrength"); if (st != null) st.floatValue = calmWindStrength;
                    var ws = wso.FindProperty("_waveScale"); if (ws != null) ws.floatValue = calmWaveScale;
                    var wv = wso.FindProperty("_windVariation"); if (wv != null) wv.floatValue = calmWindVariation;
                    wso.ApplyModifiedProperties();
                    dirty = true;
                }

                var player = GameObject.Find("Player");
                if (player != null && ApplyCameraHeightToPlayer(player, targetEyeY))
                {
                    dirty = true;
                }

                if (dirty)
                {
                    EditorSceneManager.MarkSceneDirty(sc);
                    EditorSceneManager.SaveScene(sc, sPath);
                    scenesUpdated++;
                }
            }

            // Also update NetworkMagePlayer.prefab!
            const string netPlayerPath = "Assets/Prefabs/NetworkMagePlayer.prefab";
            var netPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(netPlayerPath);
            if (netPrefab != null)
            {
                var prefabRoot = PrefabUtility.LoadPrefabContents(netPlayerPath);
                if (ApplyCameraHeightToPlayer(prefabRoot, targetEyeY))
                {
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, netPlayerPath);
                }
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            // Re-open CTF.unity as active scene
            EditorSceneManager.OpenScene(CtfScenePath, OpenSceneMode.Single);
            AssetDatabase.SaveAssets();
            Debug.Log($"[WindAndCamFix] COMPLETE! Fixed {fixedMats} foliage materials + WindControl.prefab (speed={calmWindSpeed}, strength={calmWindStrength}, waveScale={calmWaveScale}) and lowered camera Y to {targetEyeY:F2}m in {scenesUpdated} scenes + NetworkMagePlayer.prefab.");
        }

        [MenuItem("MageArena/CTF/Inspect & Fix BlossomTree_03 LODs and Colliders")]
        public static void InspectAndFixBlossomTree03()
        {
            const string prefabPath = "Assets/Idyllic Fantasy Nature/Prefabs/BlossomTree_03.prefab";
            var prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
            if (prefabRoot == null)
            {
                Debug.LogError("[BlossomFix] BlossomTree_03.prefab not found!");
                return;
            }

            Debug.Log($"[BlossomFix] Inspecting '{prefabRoot.name}' children={prefabRoot.transform.childCount}:");
            Transform lod0 = null;
            for (int i = 0; i < prefabRoot.transform.childCount; i++)
            {
                var c = prefabRoot.transform.GetChild(i);
                var mf = c.GetComponent<MeshFilter>();
                var mr = c.GetComponent<MeshRenderer>();
                var col = c.GetComponent<Collider>();
                string bStr = mr != null ? $"boundsCenter={mr.bounds.center} size={mr.bounds.size}" : "noMR";
                Debug.Log($"  child[{i}] '{c.name}' localPos={c.localPosition} localRot={c.localEulerAngles} localScale={c.localScale} mesh={(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "null")} col={(col != null ? col.GetType().Name : "none")} {bStr}");
                if (c.name.Contains("LOD0")) lod0 = c;
            }

            if (lod0 != null)
            {
                Vector3 targetPos = lod0.localPosition;
                Quaternion targetRot = lod0.localRotation;
                Vector3 targetScale = lod0.localScale;
                bool changed = false;

                for (int i = 0; i < prefabRoot.transform.childCount; i++)
                {
                    var c = prefabRoot.transform.GetChild(i);
                    if (c == lod0) continue;
                    if (c.name.Contains("LOD"))
                    {
                        if (c.localPosition != targetPos || c.localRotation != targetRot || c.localScale != targetScale)
                        {
                            Debug.Log($"[BlossomFix] Aligning '{c.name}' from pos={c.localPosition} rot={c.localEulerAngles} scale={c.localScale} -> pos={targetPos} rot={targetRot.eulerAngles} scale={targetScale}");
                            c.localPosition = targetPos;
                            c.localRotation = targetRot;
                            c.localScale = targetScale;
                            changed = true;
                        }
                    }
                }

                // Compute TRUE trunk XZ center from LOD0's lowest vertices (y in [minY, minY + 1.5m])
                Vector3 trunkLocalCenter = Vector3.zero;
                var mf0 = lod0.GetComponent<MeshFilter>();
                if (mf0 != null && mf0.sharedMesh != null)
                {
                    var verts = mf0.sharedMesh.vertices;
                    Bounds mb = mf0.sharedMesh.bounds;
                    Vector3 sum = Vector3.zero;
                    int cnt = 0;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        if (verts[i].y <= mb.min.y + 1.5f)
                        {
                            sum += verts[i];
                            cnt++;
                        }
                    }
                    if (cnt > 0)
                    {
                        Vector3 localInLod0 = sum / cnt;
                        trunkLocalCenter = prefabRoot.transform.InverseTransformPoint(lod0.TransformPoint(localInLod0));
                    }
                    Debug.Log($"[BlossomFix] LOD0 true trunk local XZ=({trunkLocalCenter.x:F3}, {trunkLocalCenter.z:F3}) vs canopyBoundsCenter=({mb.center.x:F3}, {mb.center.z:F3})");
                }

                // Deduplicate CapsuleColliders & snap single trunk CapsuleCollider to true LOD0 trunk base
                var rootCaps = prefabRoot.GetComponents<CapsuleCollider>();
                for (int i = 1; i < rootCaps.Length; i++)
                {
                    Object.DestroyImmediate(rootCaps[i]);
                    changed = true;
                }
                var mainCap = rootCaps.Length > 0 ? rootCaps[0] : prefabRoot.AddComponent<CapsuleCollider>();
                mainCap.radius = 0.28f;
                mainCap.height = 4.6f;
                mainCap.direction = 1;
                mainCap.center = new Vector3(trunkLocalCenter.x, 2.3f, trunkLocalCenter.z);
                changed = true;

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
                    Debug.Log("[BlossomFix] Saved aligned BlossomTree_03.prefab!");
                }
            }
            PrefabUtility.UnloadPrefabContents(prefabRoot);

            // Also check & fix any scene instances of BlossomTree_03 in CTF.unity
            var scene = EditorSceneManager.OpenScene(CtfScenePath, OpenSceneMode.Single);
            int sceneFixed = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.name.Contains("BlossomTree_03")) continue;
                Transform sLod0 = null;
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    if (root.transform.GetChild(i).name.Contains("LOD0")) { sLod0 = root.transform.GetChild(i); break; }
                }
                if (sLod0 != null)
                {
                    for (int i = 0; i < root.transform.childCount; i++)
                    {
                        var c = root.transform.GetChild(i);
                        if (c != sLod0 && c.name.Contains("LOD"))
                        {
                            c.localPosition = sLod0.localPosition;
                            c.localRotation = sLod0.localRotation;
                            c.localScale = sLod0.localScale;
                        }
                    }

                    // Compute trunk base in root-local space INCLUDING sLod0's localPosition offset!
                    Vector3 trunkRootLocal = sLod0.localPosition;
                    var mf0 = sLod0.GetComponent<MeshFilter>();
                    if (mf0 != null && mf0.sharedMesh != null)
                    {
                        var verts = mf0.sharedMesh.vertices;
                        Bounds mb = mf0.sharedMesh.bounds;
                        Vector3 sum = Vector3.zero;
                        int cnt = 0;
                        for (int i = 0; i < verts.Length; i++)
                        {
                            if (verts[i].y <= mb.min.y + 1.5f) { sum += verts[i]; cnt++; }
                        }
                        if (cnt > 0)
                        {
                            Vector3 inLod0 = sum / cnt;
                            trunkRootLocal = root.transform.InverseTransformPoint(sLod0.TransformPoint(inLod0));
                        }
                    }

                    var caps = root.GetComponents<CapsuleCollider>();
                    for (int i = 1; i < caps.Length; i++) Object.DestroyImmediate(caps[i]);
                    var cap = caps.Length > 0 ? caps[0] : root.AddComponent<CapsuleCollider>();
                    cap.radius = 0.28f;
                    cap.height = 4.6f;
                    cap.direction = 1;
                    cap.center = new Vector3(trunkRootLocal.x, sLod0.localPosition.y + 2.3f, trunkRootLocal.z);
                    EditorUtility.SetDirty(cap);
                    EditorUtility.SetDirty(root);
                    sceneFixed++;
                    Debug.Log($"[BlossomFix] Fixed '{root.name}': CapsuleCollider worldCenter={cap.bounds.center} (LOD0 worldMRCenter={sLod0.GetComponent<MeshRenderer>()?.bounds.center})");
                }
            }

            if (sceneFixed > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, CtfScenePath);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[BlossomFix] Scene instances fixed: {sceneFixed}");
        }

        private static bool ApplyCameraHeightToPlayer(GameObject player, float eyeY)
        {
            if (player == null) return false;
            bool changed = false;

            var mv = player.GetComponent<MageArena.Movement.MageMovementController>();
            if (mv != null)
            {
                var so = new SerializedObject(mv);
                var standProp = so.FindProperty("standingCameraY");
                var crouchProp = so.FindProperty("crouchCameraY");
                if (standProp != null) standProp.floatValue = eyeY;
                if (crouchProp != null) crouchProp.floatValue = 0.74f;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(mv);
                changed = true;
            }

            var vis = player.GetComponentInChildren<MageVisualSync>(true);
            if (vis != null)
            {
                var vso = new SerializedObject(vis);
                var fpProp = vso.FindProperty("firstPersonCamLocalPos");
                if (fpProp != null) fpProp.vector3Value = new Vector3(0f, eyeY, 0f);
                vso.ApplyModifiedProperties();
                EditorUtility.SetDirty(vis);
                changed = true;
            }

            foreach (var cam in player.GetComponentsInChildren<Camera>(true))
            {
                if (cam.name == "Main Camera")
                {
                    var lp = cam.transform.localPosition;
                    cam.transform.localPosition = new Vector3(lp.x, eyeY, lp.z);
                    EditorUtility.SetDirty(cam.transform);
                    changed = true;
                }
            }
            return changed;
        }

        private static void BuildBlueMageRobeAssets()
        {
            string blueTexPath = ResDir + "/Tex_Mage_Robe_Blue.png";
            string blueMatPath = ResDir + "/Mat_Mage_Robe_Blue.mat";

            if (File.Exists(RobeTexSrc))
            {
                byte[] rawBytes = File.ReadAllBytes(RobeTexSrc);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.LoadImage(rawBytes);

                var pixels = tex.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color32 p = pixels[i];
                    float r = p.r / 255f;
                    float g = p.g / 255f;
                    float b = p.b / 255f;

                    // Shift crimson/red robe cloth cleanly into deep Royal Arcane Blue while preserving
                    // gold trim (high R + high G) and dark neutral hood/belt (low chroma)!
                    float max = Mathf.Max(r, Mathf.Max(g, b));
                    float min = Mathf.Min(r, Mathf.Min(g, b));
                    float chroma = max - min;

                    if (chroma > 0.04f && r > g * 1.12f && r > b * 1.10f)
                    {
                        float strength = Mathf.Clamp01((r - Mathf.Max(g, b)) / 0.24f);
                        // Map crimson & dark burgundy lining brightness into rich deep royal blue
                        float targetR = Mathf.Lerp(r, b * 0.62f + g * 0.22f, strength);
                        float targetG = Mathf.Lerp(g, g * 0.90f + r * 0.22f, strength);
                        float targetB = Mathf.Lerp(b, Mathf.Clamp01(r * 1.20f + 0.05f), strength);

                        pixels[i] = new Color32(
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(targetR) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(targetG) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(targetB) * 255f),
                            p.a);
                    }
                }
                tex.SetPixels32(pixels);
                tex.Apply();
                File.WriteAllBytes(blueTexPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(blueTexPath, ImportAssetOptions.ForceUpdate);
            }

            if (AssetDatabase.LoadAssetAtPath<Material>(blueMatPath) != null)
            {
                AssetDatabase.DeleteAsset(blueMatPath);
            }

            Material blueMat = null;
            if (AssetDatabase.CopyAsset(RobeMatSrc, blueMatPath))
            {
                AssetDatabase.ImportAsset(blueMatPath, ImportAssetOptions.ForceUpdate);
                blueMat = AssetDatabase.LoadAssetAtPath<Material>(blueMatPath);
            }
            else
            {
                blueMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(blueMat, blueMatPath);
            }

            var blueTex = AssetDatabase.LoadAssetAtPath<Texture2D>(blueTexPath);
            if (blueMat != null)
            {
                if (blueTex != null)
                {
                    if (blueMat.HasProperty("_BaseMap")) blueMat.SetTexture("_BaseMap", blueTex);
                    if (blueMat.HasProperty("_MainTex")) blueMat.SetTexture("_MainTex", blueTex);
                }
                if (blueMat.HasProperty("_BaseColor")) blueMat.SetColor("_BaseColor", Color.white);
                EditorUtility.SetDirty(blueMat);
            }
        }

        private static Material BuildWavingFlagMaterial(string teamSuffix, Color baseColor, Color trimColor)
        {
            string texPath = $"{ResDir}/Tex_Flag_{teamSuffix}.png";
            string matPath = $"{ResDir}/Mat_CTF_WaveFlag_{teamSuffix}.mat";

            // Generate crisp 512x256 weathered heraldic dark-fantasy flag texture
            int w = 512, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    // Woven linen cloth micro-texture + subtle aged grime near edges
                    float weave = (Mathf.Sin(x * 0.9f) * Mathf.Cos(y * 0.9f)) * 0.035f;
                    float grime = Mathf.PerlinNoise(u * 8f + 1.3f, v * 5f + 4.7f) * 0.14f - 0.07f;
                    float edgeDark = 1f - 0.18f * Mathf.Pow(Mathf.Abs(v - 0.5f) * 2f, 2f);

                    Color c = baseColor * (edgeDark + weave + grime);

                    // Ornate medieval horizontal border stripes near top & bottom
                    bool topBotStripe = (v > 0.06f && v < 0.115f) || (v > 0.885f && v < 0.94f);
                    // Hoist trim near pole (left side)
                    bool hoistStripe = u > 0.03f && u < 0.07f;

                    // Crisp central heraldic diamond + inner rune ring emblem
                    float dx = (u - 0.50f) * 2.0f; // aspect-corrected
                    float dy = (v - 0.50f) * 1.0f;
                    float manhattan = Mathf.Abs(dx) + Mathf.Abs(dy);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    bool emblemBorder = (manhattan > 0.25f && manhattan < 0.30f) || (dist > 0.11f && dist < 0.145f);
                    bool emblemCore = dist < 0.06f;

                    if (topBotStripe || hoistStripe || emblemBorder || emblemCore)
                    {
                        c = Color.Lerp(c, trimColor * (0.94f + weave), 0.92f);
                    }

                    c.a = 1f;
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);

            var loadedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            if (AssetDatabase.LoadAssetAtPath<Material>(matPath) != null)
            {
                AssetDatabase.DeleteAsset(matPath);
            }

            Material mat = null;
            if (AssetDatabase.CopyAsset(FlagShaderMatSrc, matPath))
            {
                AssetDatabase.ImportAsset(matPath, ImportAssetOptions.ForceUpdate);
                mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            }
            else
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }

            if (mat != null)
            {
                if (loadedTex != null && mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", loadedTex);
                if (mat.HasProperty("_Intensity")) mat.SetFloat("_Intensity", 0.35f);
                if (mat.HasProperty("_WaveIntensity")) mat.SetFloat("_WaveIntensity", 0.28f);
                if (mat.HasProperty("_WaveSpeed")) mat.SetFloat("_WaveSpeed", 5.5f);
                if (mat.HasProperty("_WindIntensity")) mat.SetFloat("_WindIntensity", 1.15f);
                if (mat.HasProperty("_Speed")) mat.SetFloat("_Speed", 4.0f);
                if (mat.HasProperty("_PinRight")) mat.SetFloat("_PinRight", 0f);
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }

        private static Material CreateSimpleLitMat(string path, Color color, float smoothness, float metallic)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void StripOldStaticFlagParts(GameObject stand)
        {
            if (stand == null) return;
            string[] oldParts = { "Pole", "Banner", "Finial", "BeaconLight" };
            foreach (var part in oldParts)
            {
                var tr = stand.transform.Find(part);
                if (tr != null) Object.DestroyImmediate(tr.gameObject);
            }
        }

        private static Transform BuildWorldWavingFlag(string name, Vector3 basePos, Material flagMat, Material poleMat, Material spearMat, Color glowColor)
        {
            var root = new GameObject(name);
            root.transform.position = basePos;

            // Tall 3.35m dark ironwood flagpole
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            Object.DestroyImmediate(pole.GetComponent<Collider>());
            pole.transform.SetParent(root.transform, false);
            pole.transform.localPosition = new Vector3(0f, 1.72f, 0f);
            pole.transform.localScale = new Vector3(0.085f, 1.68f, 0.085f);
            pole.GetComponent<Renderer>().sharedMaterial = poleMat;

            // Steel-gold finial sphere at top
            var finial = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            finial.name = "Finial";
            Object.DestroyImmediate(finial.GetComponent<Collider>());
            finial.transform.SetParent(root.transform, false);
            finial.transform.localPosition = new Vector3(0f, 3.44f, 0f);
            finial.transform.localScale = Vector3.one * 0.22f;
            finial.GetComponent<Renderer>().sharedMaterial = spearMat;

            // Subdivided Unity Plane (10x10 vertices) waving via double-sided Flag.shadergraph
            // localScale.y = 0.14 matches X/Z scale so cloth waves gently & realistically in wind!
            var clothFront = GameObject.CreatePrimitive(PrimitiveType.Plane);
            clothFront.name = "WaveCloth";
            Object.DestroyImmediate(clothFront.GetComponent<Collider>());
            clothFront.transform.SetParent(root.transform, false);
            clothFront.transform.localPosition = new Vector3(0f, 2.86f, 0.86f);
            clothFront.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            clothFront.transform.localScale = new Vector3(0.098f, 0.14f, 0.17f);
            clothFront.GetComponent<Renderer>().sharedMaterial = flagMat;

            // Subtle team beacon point light so dropped/base flags read dramatically in Dark Fantasy mist!
            var lGo = new GameObject("FlagGlowLight");
            lGo.transform.SetParent(root.transform, false);
            lGo.transform.localPosition = new Vector3(0f, 2.6f, 0f);
            var l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = glowColor;
            l.intensity = 3.2f;
            l.range = 8.5f;
            l.shadows = LightShadows.None;

            return root.transform;
        }

        private static void DestroyIfExists(string name)
        {
            var go = GameObject.Find(name);
            if (go != null) Object.DestroyImmediate(go);
        }

        [MenuItem("MageArena/CTF/Capture CTF Flag & Blue Robe Verification Shots")]
        public static void CaptureCtfFlagAndPoseShots()
        {
            var scene = EditorSceneManager.OpenScene(CtfScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("Assets/Screenshots");

            var redFlag = GameObject.Find("WorldFlag_Red");
            var blueFlag = GameObject.Find("WorldFlag_Blue");

            if (redFlag != null)
            {
                CaptureShot("Assets/Screenshots/ctf_waving_flag_red.png",
                    redFlag.transform.position + new Vector3(3.2f, 2.5f, 2.4f),
                    redFlag.transform.position + new Vector3(0f, 2.4f, 0.5f), 55f);
            }

            if (blueFlag != null)
            {
                CaptureShot("Assets/Screenshots/ctf_waving_flag_blue.png",
                    blueFlag.transform.position + new Vector3(-3.2f, 2.5f, -2.4f),
                    blueFlag.transform.position + new Vector3(0f, 2.4f, 0.5f), 55f);
            }

            // Temporarily preview Blue Mage Robe + 3rd-person Flag Carry Pose on the scene Player!
            var player = GameObject.Find("Player");
            if (player != null)
            {
                var vis = player.GetComponentInChildren<MageVisualSync>(true);
                if (vis != null)
                {
                    vis.SetRemoteProxyMode(true);
                    vis.SetTeamRobeBlue(true);
                    vis.SetCarryingFlag(true, 1); // Blue Mage carrying Red Flag!
                    // Trigger pose update for screenshot
                    vis.SendMessage("ApplyFlagCarryPose3P", SendMessageOptions.DontRequireReceiver);

                    Vector3 p = player.transform.position;
                    Vector3 f = player.transform.forward;
                    Vector3 r = player.transform.right;
                    CaptureShot("Assets/Screenshots/ctf_blue_mage_carry3p.png",
                        p + f * 2.4f + r * 1.4f + Vector3.up * 1.5f,
                        p + Vector3.up * 1.25f, 52f);

                    // Restore clean local player state
                    vis.SetCarryingFlag(false, 0);
                    vis.SetTeamRobeBlue(false);
                    vis.SetRemoteProxyMode(false);
                }
            }

            Debug.Log("[CTFModeSetup] Captured 3 verification screenshots in Assets/Screenshots/.");
        }

        private static void CaptureShot(string outPath, Vector3 camPos, Vector3 lookAt, float fov)
        {
            var camGo = new GameObject("TempCtfVerifyCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            int vmLayer = LayerMask.NameToLayer("Viewmodel");
            if (vmLayer >= 0) cam.cullingMask &= ~(1 << vmLayer);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 600f;
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask = ~0;
            camGo.transform.position = camPos;
            camGo.transform.LookAt(lookAt);
            VolumeManager.instance.Update(camGo.transform, ~0);

            int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();

            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
        }
    }
}
