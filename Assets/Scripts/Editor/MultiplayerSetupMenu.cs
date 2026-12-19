using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using MageArena.Multiplayer;
using MageArena.UI;

namespace MageArena.EditorTools
{
    public static class MultiplayerSetupMenu
    {
        private const string MainMenuScenePath = "Assets/Scenes/MainMenuScene.unity";
        private const string ArenaScenePath = "Assets/Scenes/NordicFortressScene.unity";
        private const string LobbyPrefabPath = "Assets/Prefabs/LobbyAndMatchManager.prefab";
        private const string NetPlayerPrefabPath = "Assets/Prefabs/NetworkMagePlayer.prefab";
        private const string PrefabsListPath = "Assets/Configs/MageNetworkPrefabs.asset";

        [MenuItem("MageArena/Setup LAN Multiplayer (Radmin)")]
        public static void SetupLanMultiplayer()
        {
            Directory.CreateDirectory("Assets/Prefabs");
            Directory.CreateDirectory("Assets/Configs");

            // 1. Open NordicFortressScene to clone the complete Player into NetworkMagePlayer.prefab
            //    and attach SinglePlayerFallbackGuard + MultiplayerMatchUI
            var arenaScene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            var scenePlayer = GameObject.Find("Player");
            if (scenePlayer == null)
            {
                Debug.LogError("[MultiplayerSetup] Player not found in NordicFortressScene!");
                return;
            }

            if (scenePlayer.GetComponent<SinglePlayerFallbackGuard>() == null)
            {
                scenePlayer.AddComponent<SinglePlayerFallbackGuard>();
            }

            // Build NetworkMagePlayer.prefab from the exact configured Player hierarchy
            var tempPlayer = Object.Instantiate(scenePlayer);
            tempPlayer.name = "NetworkMagePlayer";
            var guard = tempPlayer.GetComponent<SinglePlayerFallbackGuard>();
            if (guard != null) Object.DestroyImmediate(guard);

            // Ensure NetworkObject + NetworkPlayerController
            if (tempPlayer.GetComponent<NetworkObject>() == null) tempPlayer.AddComponent<NetworkObject>();
            if (tempPlayer.GetComponent<NetworkPlayerController>() == null) tempPlayer.AddComponent<NetworkPlayerController>();

            // Add a clean hit capsule for remote spell/melee raycasts (CharacterController also collides, this ensures uniform hit detection)
            var netPlayerPrefab = PrefabUtility.SaveAsPrefabAsset(tempPlayer, NetPlayerPrefabPath);
            Object.DestroyImmediate(tempPlayer);

            // Ensure MultiplayerMatchUI exists on NordicFortressScene
            if (Object.FindAnyObjectByType<MultiplayerMatchUI>() == null)
            {
                var matchUiGo = new GameObject("MultiplayerMatchUI");
                matchUiGo.AddComponent<MultiplayerMatchUI>();
            }

            EditorSceneManager.MarkSceneDirty(arenaScene);
            EditorSceneManager.SaveScene(arenaScene, ArenaScenePath);

            // 2. Build LobbyAndMatchManager.prefab
            var tempLobby = new GameObject("LobbyAndMatchManager");
            tempLobby.AddComponent<NetworkObject>();
            var lobbyComp = tempLobby.AddComponent<LobbyAndMatchManager>();
            var lso = new SerializedObject(lobbyComp);
            lso.FindProperty("arenaSceneName").stringValue = "NordicFortressScene";
            lso.FindProperty("networkPlayerPrefab").objectReferenceValue = netPlayerPrefab;
            lso.ApplyModifiedProperties();

            var lobbyPrefab = PrefabUtility.SaveAsPrefabAsset(tempLobby, LobbyPrefabPath);
            Object.DestroyImmediate(tempLobby);

            // 3. Create / update NetworkPrefabsList asset
            var prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListPath);
            if (prefabsList == null)
            {
                prefabsList = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(prefabsList, PrefabsListPath);
            }
            var existing = new System.Collections.Generic.List<NetworkPrefab>(prefabsList.PrefabList);
            foreach (var p in existing) prefabsList.Remove(p);
            prefabsList.Add(new NetworkPrefab { Prefab = lobbyPrefab });
            prefabsList.Add(new NetworkPrefab { Prefab = netPlayerPrefab });
            EditorUtility.SetDirty(prefabsList);
            AssetDatabase.SaveAssets();

            // 4. Open MainMenuScene and wire persistent NetworkManager + UnityTransport + NetworkGameManager
            var menuScene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);

            var oldNm = Object.FindAnyObjectByType<NetworkManager>();
            if (oldNm != null) Object.DestroyImmediate(oldNm.gameObject);

            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            var utp = nmGo.AddComponent<UnityTransport>();
            utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");

            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = utp,
                EnableSceneManagement = true,
                ConnectionApproval = true,
                TickRate = 30
            };
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabsList);

            var ngm = nmGo.AddComponent<NetworkGameManager>();
            var nso = new SerializedObject(ngm);
            nso.FindProperty("lobbyManagerPrefab").objectReferenceValue = lobbyPrefab;
            nso.FindProperty("networkPlayerPrefab").objectReferenceValue = netPlayerPrefab;
            nso.ApplyModifiedProperties();

            // Ensure MainMenuController targets NordicFortressScene
            var menuCtrl = Object.FindAnyObjectByType<MainMenuController>();
            if (menuCtrl != null)
            {
                var mso = new SerializedObject(menuCtrl);
                mso.FindProperty("gameSceneName").stringValue = "NordicFortressScene";
                mso.ApplyModifiedProperties();
            }

            EditorSceneManager.MarkSceneDirty(menuScene);
            EditorSceneManager.SaveScene(menuScene, MainMenuScenePath);

            // Ensure Build Settings starts in MainMenuScene (index 0)
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(ArenaScenePath, true),
                new EditorBuildSettingsScene("Assets/Scenes/NordicArenaScene.unity", true),
            };

            AssetDatabase.SaveAssets();
            Debug.Log("[MultiplayerSetup] LAN / Radmin Multiplayer wired cleanly in MainMenuScene & NordicFortressScene!");
        }

        [MenuItem("MageArena/Multiplayer/Repair & Audit Networking (AlchemyMenu + CTF + Prefabs)")]
        public static void RepairAndAuditNetworking()
        {
            const string alchemyMenuPath = "Assets/Scenes/AlchemyMenuScene.unity";
            const string ctfScenePath = "Assets/Scenes/CTF.unity";
            int issues = 0;

            var lobbyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LobbyPrefabPath);
            var netPlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetPlayerPrefabPath);
            var prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListPath);

            if (lobbyPrefab == null) { Debug.LogError($"[NetAudit] Missing {LobbyPrefabPath}"); issues++; }
            if (netPlayerPrefab == null) { Debug.LogError($"[NetAudit] Missing {NetPlayerPrefabPath}"); issues++; }
            if (prefabsList == null) { Debug.LogError($"[NetAudit] Missing {PrefabsListPath}"); issues++; }

            // 1. Validate MageNetworkPrefabs.asset contains BOTH LobbyAndMatchManager & NetworkMagePlayer (zero nulls)
            if (prefabsList != null && lobbyPrefab != null && netPlayerPrefab != null)
            {
                var cur = new System.Collections.Generic.List<NetworkPrefab>(prefabsList.PrefabList);
                bool hasLobby = false, hasPlayer = false, hasNull = false;
                foreach (var entry in cur)
                {
                    if (entry.Prefab == null) hasNull = true;
                    else if (entry.Prefab == lobbyPrefab) hasLobby = true;
                    else if (entry.Prefab == netPlayerPrefab) hasPlayer = true;
                }
                if (!hasLobby || !hasPlayer || hasNull)
                {
                    foreach (var p in cur) prefabsList.Remove(p);
                    prefabsList.Add(new NetworkPrefab { Prefab = lobbyPrefab });
                    prefabsList.Add(new NetworkPrefab { Prefab = netPlayerPrefab });
                    EditorUtility.SetDirty(prefabsList);
                    Debug.Log("[NetAudit] Rebuilt MageNetworkPrefabs.asset with LobbyAndMatchManager + NetworkMagePlayer.");
                }
            }

            // 2. Validate LobbyAndMatchManager.prefab scene names & player prefab reference
            if (lobbyPrefab != null)
            {
                var lc = lobbyPrefab.GetComponent<LobbyAndMatchManager>();
                if (lc != null)
                {
                    var lso = new SerializedObject(lc);
                    lso.FindProperty("arenaSceneName").stringValue = "NordicFortressScene";
                    lso.FindProperty("nightClubSceneName").stringValue = "NightClubArenaScene";
                    lso.FindProperty("ctfSceneName").stringValue = "CTF";
                    lso.FindProperty("networkPlayerPrefab").objectReferenceValue = netPlayerPrefab;
                    lso.ApplyModifiedProperties();
                    EditorUtility.SetDirty(lobbyPrefab);
                }
                else { Debug.LogError("[NetAudit] LobbyAndMatchManager component missing on prefab!"); issues++; }
            }

            // 3. Repair & Validate NetworkMagePlayer.prefab required components, Animator culling & serialized refs!
            if (netPlayerPrefab != null)
            {
                using (var scope = new PrefabUtility.EditPrefabContentsScope(NetPlayerPrefabPath))
                {
                    var root = scope.prefabContentsRoot;
                    var no = root.GetComponent<NetworkObject>();
                    if (no != null)
                    {
                        var noSo = new SerializedObject(no);
                        var inSceneProp = noSo.FindProperty("m_InScenePlaced");
                        if (inSceneProp != null && inSceneProp.boolValue)
                        {
                            inSceneProp.boolValue = false;
                            noSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                    }

                    var mv = root.transform.Find("MageVisual");
                    if (mv != null)
                    {
                        var anim = mv.GetComponent<Animator>();
                        if (anim != null)
                        {
                            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                            anim.applyRootMotion = false;
                            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/MageAnimator.controller");
                            if (ctrl != null && anim.runtimeAnimatorController == null) anim.runtimeAnimatorController = ctrl;
                        }
                        foreach (var smr in mv.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            if (smr != null) smr.updateWhenOffscreen = true;
                        }
                    }

                    var npc = root.GetComponent<NetworkPlayerController>();
                    if (npc != null)
                    {
                        var npcSo = new SerializedObject(npc);
                        npcSo.FindProperty("movement").objectReferenceValue = root.GetComponent<MageArena.Movement.MageMovementController>();
                        npcSo.FindProperty("spellCaster").objectReferenceValue = root.GetComponent<MageArena.Magic.SpellCasterController>();
                        npcSo.FindProperty("combatTarget").objectReferenceValue = root.GetComponent<MageArena.Combat.CombatTarget>();
                        npcSo.FindProperty("visualSync").objectReferenceValue = root.GetComponentInChildren<MageArena.Visuals.MageVisualSync>(true);
                        Camera mainCam = null, vmCam = null;
                        foreach (var c in root.GetComponentsInChildren<Camera>(true))
                        {
                            if (c.name == "Main Camera") mainCam = c;
                            else if (c.name == "ViewmodelCamera") vmCam = c;
                        }
                        npcSo.FindProperty("mainCamera").objectReferenceValue = mainCam;
                        npcSo.FindProperty("audioListener").objectReferenceValue = mainCam != null ? mainCam.GetComponent<AudioListener>() : null;
                        npcSo.FindProperty("viewmodelCamera").objectReferenceValue = vmCam;
                        npcSo.FindProperty("fpsArms").objectReferenceValue = root.GetComponentInChildren<MageArena.Visuals.MageFPSArmsController>(true);
                        npcSo.ApplyModifiedPropertiesWithoutUndo();
                    }

                    var scEdit = root.GetComponent<MageArena.Magic.SpellCasterController>();
                    if (scEdit != null)
                    {
                        var scSo = new SerializedObject(scEdit);
                        var vsProp = scSo.FindProperty("visualSync");
                        if (vsProp != null)
                        {
                            vsProp.objectReferenceValue = root.GetComponentInChildren<MageArena.Visuals.MageVisualSync>(true);
                            scSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                    }
                }
                AssetDatabase.SaveAssets();
                netPlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetPlayerPrefabPath);

                if (netPlayerPrefab.GetComponent<NetworkObject>() == null) { Debug.LogError("[NetAudit] NetworkMagePlayer missing NetworkObject!"); issues++; }
                if (netPlayerPrefab.GetComponent<NetworkPlayerController>() == null) { Debug.LogError("[NetAudit] NetworkMagePlayer missing NetworkPlayerController!"); issues++; }
                var sc = netPlayerPrefab.GetComponent<MageArena.Magic.SpellCasterController>();
                if (sc == null || sc.Database == null) { Debug.LogError("[NetAudit] NetworkMagePlayer missing SpellCasterController or SpellDatabase!"); issues++; }
                var vsCheck = netPlayerPrefab.GetComponentInChildren<MageArena.Visuals.MageVisualSync>(true);
                if (vsCheck == null) { Debug.LogError("[NetAudit] NetworkMagePlayer missing MageVisualSync!"); issues++; }
                else
                {
                    var animCheck = vsCheck.GetComponent<Animator>();
                    if (animCheck == null || animCheck.cullingMode != AnimatorCullingMode.AlwaysAnimate || animCheck.runtimeAnimatorController == null || animCheck.avatar == null || !animCheck.avatar.isHuman)
                    {
                        Debug.LogError("[NetAudit] NetworkMagePlayer Animator invalid or not AlwaysAnimate!");
                        issues++;
                    }
                }
            }

            // 4. Open AlchemyMenuScene.unity IN-PLACE and install/verify NetworkManager + UnityTransport + NetworkGameManager!
            var menuScene = EditorSceneManager.OpenScene(alchemyMenuPath, OpenSceneMode.Single);
            if (!menuScene.IsValid())
            {
                Debug.LogError($"[NetAudit] Could not open {alchemyMenuPath}!");
                return;
            }

            // Re-load assets AFTER OpenScene(..., Single) because OpenScene unloads unreferenced ScriptableObjects!
            lobbyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LobbyPrefabPath);
            netPlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetPlayerPrefabPath);
            prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListPath);

            foreach (var oldNm in Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include))
            {
                if (oldNm != null) Object.DestroyImmediate(oldNm.gameObject);
            }
            foreach (var oldNgm in Object.FindObjectsByType<NetworkGameManager>(FindObjectsInactive.Include))
            {
                if (oldNgm != null) Object.DestroyImmediate(oldNgm.gameObject);
            }

            if (lobbyPrefab != null && netPlayerPrefab != null && prefabsList != null)
            {
                var nmGo = new GameObject("NetworkManager");
                var nm = nmGo.AddComponent<NetworkManager>();
                var utp = nmGo.AddComponent<UnityTransport>();
                utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
                utp.ConnectTimeoutMS = 1500;
                utp.MaxConnectAttempts = 8;
                utp.DisconnectTimeoutMS = 60000;
                utp.HeartbeatTimeoutMS = 500;
                utp.MaxPacketQueueSize = 512;
                utp.MaxPayloadSize = 6144;

                nm.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = utp,
                    EnableSceneManagement = true,
                    ConnectionApproval = true,
                    LoadSceneTimeOut = 120,
                    TickRate = 30
                };
                nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabsList);

                var ngm = nmGo.AddComponent<NetworkGameManager>();
                var nso = new SerializedObject(ngm);
                nso.FindProperty("lobbyManagerPrefab").objectReferenceValue = lobbyPrefab;
                nso.FindProperty("networkPlayerPrefab").objectReferenceValue = netPlayerPrefab;
                nso.ApplyModifiedProperties();

                EditorSceneManager.MarkSceneDirty(menuScene);
                bool savedOk = EditorSceneManager.SaveScene(menuScene, alchemyMenuPath);
                if (!savedOk) { Debug.LogError("[NetAudit] Failed to save AlchemyMenuScene.unity!"); issues++; }
                else Debug.Log("[NetAudit] Installed & saved NetworkManager + UnityTransport (Radmin 60s timeout, 512 queue) + NetworkGameManager in AlchemyMenuScene.unity!");
            }
            else
            {
                Debug.LogError($"[NetAudit] Missing network assets after OpenScene! lobby={lobbyPrefab}, player={netPlayerPrefab}, list={prefabsList}");
                issues++;
            }

            // 5. Audit BuildSettings (AlchemyMenuScene at 0, plus NordicFortressScene, NordicArenaScene, CTF, NightClubArenaScene)
            const string nightClubScenePath = "Assets/Scenes/NightClubArenaScene.unity";
            var requiredScenes = new[] { alchemyMenuPath, ArenaScenePath, "Assets/Scenes/NordicArenaScene.unity", ctfScenePath, nightClubScenePath };
            foreach (var req in requiredScenes)
            {
                bool found = false;
                foreach (var bs in EditorBuildSettings.scenes)
                {
                    if (bs.enabled && bs.path == req) { found = true; break; }
                }
                if (!found) { Debug.LogError($"[NetAudit] Scene missing or disabled in BuildSettings: {req}"); issues++; }
            }
            if (EditorBuildSettings.scenes.Length == 0 || EditorBuildSettings.scenes[0].path != alchemyMenuPath)
            {
                Debug.LogError("[NetAudit] AlchemyMenuScene is NOT index 0 in BuildSettings!");
                issues++;
            }

            // 6. Open CTF.unity and audit all multiplayer & physical prop objects (read-only audit!)
            var ctfScene = EditorSceneManager.OpenScene(ctfScenePath, OpenSceneMode.Single);
            var flagMgr = Object.FindAnyObjectByType<CtfFlagManager>();
            if (flagMgr == null || flagMgr.GetComponent<NetworkObject>() == null) { Debug.LogError("[NetAudit] CTF missing CtfFlagManager/NetworkObject!"); issues++; }
            if (Object.FindAnyObjectByType<MultiplayerMatchUI>() == null) { Debug.LogError("[NetAudit] CTF missing MultiplayerMatchUI!"); issues++; }
            if (Object.FindAnyObjectByType<MatchStartCountdownController>() == null) { Debug.LogError("[NetAudit] CTF missing MatchStartCountdownController!"); issues++; }
            if (Object.FindAnyObjectByType<MageArena.World.MapPlayableBounds>() == null) { Debug.LogError("[NetAudit] CTF missing MapPlayableBounds!"); issues++; }
            var soloPlayer = GameObject.Find("Player");
            if (soloPlayer != null && soloPlayer.GetComponent<SinglePlayerFallbackGuard>() == null) { Debug.LogError("[NetAudit] CTF solo Player missing SinglePlayerFallbackGuard!"); issues++; }

            var propIds = new System.Collections.Generic.HashSet<int>();
            int propCount = 0;
            foreach (var prop in Object.FindObjectsByType<MageArena.World.PhysicalProp>(FindObjectsInactive.Exclude))
            {
                propCount++;
                if (prop.PropId < 0 || !propIds.Add(prop.PropId))
                {
                    Debug.LogError($"[NetAudit] Duplicate or invalid PhysicalProp ID={prop.PropId} on {prop.name}!");
                    issues++;
                }
            }

            int redSpawns = 0, blueSpawns = 0;
            foreach (var sp in Object.FindObjectsByType<MageArena.World.MultiplayerSpawnPoint>(FindObjectsInactive.Include))
            {
                if (sp.TeamId == 1) redSpawns++;
                else if (sp.TeamId == 2) blueSpawns++;
            }
            if (redSpawns < 1 || blueSpawns < 1) { Debug.LogError($"[NetAudit] CTF missing team spawns! Red={redSpawns}, Blue={blueSpawns}"); issues++; }

            // 7. Audit NightClubArenaScene.unity ("Хижина Кобейна" KotH + ClubMusicSystem NetworkObject + 6 spawns + Countdown w/o Announcer!)
            var clubScene = EditorSceneManager.OpenScene(nightClubScenePath, OpenSceneMode.Single);
            var clubAudio = Object.FindAnyObjectByType<MageArena.Audio.ClubAudioSystem>();
            if (clubAudio == null || clubAudio.GetComponent<NetworkObject>() == null) { Debug.LogError("[NetAudit] NightClub missing ClubAudioSystem/NetworkObject!"); issues++; }
            if (clubAudio != null && clubAudio.transform.parent != null) { Debug.LogError("[NetAudit] ClubMusicSystem NetworkObject must be at scene root!"); issues++; }
            if (Object.FindAnyObjectByType<MageArena.World.ClubKothZone>() == null) { Debug.LogError("[NetAudit] NightClub missing ClubKothZone!"); issues++; }
            if (Object.FindAnyObjectByType<MageArena.World.ClubDjBoothInteractable>() == null) { Debug.LogError("[NetAudit] NightClub missing ClubDjBoothInteractable!"); issues++; }
            if (Object.FindAnyObjectByType<MultiplayerMatchUI>() == null) { Debug.LogError("[NetAudit] NightClub missing MultiplayerMatchUI!"); issues++; }
            var clubCd = Object.FindAnyObjectByType<MatchStartCountdownController>();
            if (clubCd == null) { Debug.LogError("[NetAudit] NightClub missing MatchStartCountdownController!"); issues++; }
            else if (clubCd.AnnouncerVoiceEnabled) { Debug.LogError("[NetAudit] NightClub MatchStartCountdownController should have announcer disabled!"); issues++; }
            if (Object.FindAnyObjectByType<MageArena.World.MapPlayableBounds>() == null) { Debug.LogError("[NetAudit] NightClub missing MapPlayableBounds!"); issues++; }
            var clubSoloPlayer = GameObject.Find("Player");
            if (clubSoloPlayer != null && clubSoloPlayer.GetComponent<SinglePlayerFallbackGuard>() == null) { Debug.LogError("[NetAudit] NightClub solo Player missing SinglePlayerFallbackGuard!"); issues++; }
            int clubSpawns = Object.FindObjectsByType<MageArena.World.MultiplayerSpawnPoint>(FindObjectsInactive.Include).Length;
            if (clubSpawns < 6) { Debug.LogError($"[NetAudit] NightClub has only {clubSpawns} spawn points (expected 6)!"); issues++; }
            var clubVol = GameObject.Find("NightClub_GlobalVolume")?.GetComponent<UnityEngine.Rendering.Volume>();
            if (clubVol == null || clubVol.sharedProfile == null || clubVol.sharedProfile.components.Count < 5 || clubVol.sharedProfile.components.Exists(c => c == null))
            {
                Debug.LogError("[NetAudit] NightClub_GlobalVolume missing or VolumeProfile has missing/null sub-assets!");
                issues++;
            }

            // Audit NightClub PhysicalProps (unique deterministic PropIds + dynamic non-kinematic Rigidbody + BoxCollider)
            var clubPropIds = new System.Collections.Generic.HashSet<int>();
            int clubPropCount = 0;
            foreach (var prop in Object.FindObjectsByType<MageArena.World.PhysicalProp>(FindObjectsInactive.Exclude))
            {
                clubPropCount++;
                if (prop.PropId < 0 || !clubPropIds.Add(prop.PropId))
                {
                    Debug.LogError($"[NetAudit] NightClub duplicate or invalid PhysicalProp ID={prop.PropId} on {prop.name}!");
                    issues++;
                }
                var prb = prop.GetComponent<Rigidbody>();
                if (prb == null || prb.isKinematic)
                {
                    Debug.LogError($"[NetAudit] NightClub PhysicalProp {prop.name} missing dynamic Rigidbody!");
                    issues++;
                }
            }
            if (clubPropCount < 20)
            {
                Debug.LogError($"[NetAudit] NightClub has only {clubPropCount} PhysicalProps (expected >= 20)!");
                issues++;
            }

            // Audit ElementMatrixConfig allows self-kill across all modes
            var matrixCfg = AssetDatabase.LoadAssetAtPath<MageArena.Magic.ElementMatrixConfig>("Assets/Configs/Magic/ElementMatrixConfig.asset");
            if (matrixCfg == null || matrixCfg.selfDamageMinHpFloor > 0f)
            {
                Debug.LogError($"[NetAudit] ElementMatrixConfig missing or blocks self-kill (selfDamageMinHpFloor={matrixCfg?.selfDamageMinHpFloor})!");
                issues++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[NetAudit] COMPLETE! Issues={issues}, CTF Props={propCount}, NightClub Props={clubPropCount}, RedSpawns={redSpawns}, BlueSpawns={blueSpawns}, NightClubSpawns={clubSpawns}, BuildScenes={EditorBuildSettings.scenes.Length}");
        }

        [MenuItem("MageArena/Verify 3P Boxing Melee Animations")]
        public static void Verify3PMeleeAnimations()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var scene = EditorSceneManager.OpenScene("Assets/Scenes/CTF.unity", OpenSceneMode.Single);
            if (!scene.IsValid()) return;

            var mageVis = Object.FindAnyObjectByType<MageArena.Visuals.MageVisualSync>();
            if (mageVis == null)
            {
                Debug.LogError("[Melee3PVerify] MageVisualSync not found in CTF.unity!");
                return;
            }

            // Temporarily make 3P body visible & force EditMode SkinnedMeshRenderer matrix updates per Render()!
            var savedModes = new System.Collections.Generic.List<(Renderer r, UnityEngine.Rendering.ShadowCastingMode m)>();
            var smrs = mageVis.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var savedForce = new bool[smrs.Length];
            var savedOffscreen = new bool[smrs.Length];
            for (int i = 0; i < smrs.Length; i++)
            {
                savedForce[i] = smrs[i].forceMatrixRecalculationPerRender;
                savedOffscreen[i] = smrs[i].updateWhenOffscreen;
                smrs[i].forceMatrixRecalculationPerRender = true;
                smrs[i].updateWhenOffscreen = true;
            }
            foreach (var r in mageVis.GetComponentsInChildren<Renderer>(true))
            {
                savedModes.Add((r, r.shadowCastingMode));
                if (!r.gameObject.name.Contains("HoodEye") && !r.gameObject.name.Contains("HoodVoid") && !r.gameObject.name.Contains("StunStar"))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                else if (!r.gameObject.name.Contains("StunStar"))
                {
                    r.enabled = true;
                }
            }

            var anim = mageVis.GetComponent<Animator>();
            AnimatorCullingMode savedCull = anim != null ? anim.cullingMode : AnimatorCullingMode.AlwaysAnimate;
            if (anim != null) anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var camGo = new GameObject("TempMelee3PCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.fieldOfView = 42f;
            int vmLayer = LayerMask.NameToLayer("Viewmodel");
            if (vmLayer >= 0) cam.cullingMask &= ~(1 << vmLayer);
            var uac = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            uac.renderPostProcessing = true;
            uac.volumeLayerMask = ~0;

            var rt = new RenderTexture(1280, 960, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var tex = new Texture2D(1280, 960, TextureFormat.RGB24, false);

            Vector3 basePos = mageVis.transform.position + Vector3.up * 1.18f;
            Vector3 fwd = mageVis.transform.forward;
            Vector3 right = mageVis.transform.right;
            // 3/4 dynamic boxing angle showing torso twist, punching arm extension, guard arm, and clenched fists!
            cam.transform.position = basePos + fwd * 2.55f + right * 1.25f + Vector3.up * 0.28f;
            cam.transform.LookAt(basePos + fwd * 0.20f);

            for (int step = 0; step < 4; step++)
            {
                mageVis.SetDebugPoseOverride($"Melee{step}");
                // Force Unity 6 EditMode SkinnedMeshRenderer bounds & skinning matrix refresh before cam.Render()
                for (int i = 0; i < smrs.Length; i++)
                {
                    smrs[i].enabled = false;
                    smrs[i].enabled = true;
                }
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 960), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, $"Verify_3P_Melee_{step}.png"), tex.EncodeToPNG());
            }

            mageVis.SetDebugPoseOverride(null);
            if (anim != null) anim.cullingMode = savedCull;
            for (int i = 0; i < smrs.Length; i++)
            {
                smrs[i].forceMatrixRecalculationPerRender = savedForce[i];
                smrs[i].updateWhenOffscreen = savedOffscreen[i];
            }
            foreach (var pair in savedModes)
            {
                if (pair.r != null) pair.r.shadowCastingMode = pair.m;
            }

            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            Debug.Log("[Melee3PVerify] Captured Verify_3P_Melee_0..3.png!");
        }
    }
}
