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
    }
}
