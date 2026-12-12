using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using MageArena.UI;
using MageArena.World;

namespace MageArena.Multiplayer
{
    /// <summary>
    /// Server-authoritative persistent session controller for Lobby readiness,
    /// Free-For-All (FFA) match rules (timer + kill limit), K/D/A tracking,
    /// live RTT ping updates, and player spawning across all 6 MultiplayerSpawnPoints.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class LobbyAndMatchManager : NetworkBehaviour
    {
        public static LobbyAndMatchManager Instance { get; private set; }

        [Header("Scene & Prefabs")]
        [SerializeField] private string arenaSceneName = "NordicFortressScene";
        [SerializeField] private GameObject networkPlayerPrefab;

        public readonly NetworkVariable<int> MatchDurationSeconds = new NetworkVariable<int>(300);
        public readonly NetworkVariable<int> KillLimit = new NetworkVariable<int>(15);
        public readonly NetworkVariable<int> MaxPlayers = new NetworkVariable<int>(6);
        public readonly NetworkVariable<MatchPhase> Phase = new NetworkVariable<MatchPhase>(MatchPhase.Lobby);
        public readonly NetworkVariable<float> MatchTimeRemaining = new NetworkVariable<float>(300f);
        public readonly NetworkVariable<FixedString32Bytes> WinnerName = new NetworkVariable<FixedString32Bytes>(new FixedString32Bytes(""));
        public readonly NetworkVariable<FixedString32Bytes> HostIpDisplay = new NetworkVariable<FixedString32Bytes>(new FixedString32Bytes("127.0.0.1"));
        public readonly NetworkVariable<ushort> HostPort = new NetworkVariable<ushort>(7777);

        public NetworkList<NetworkPlayerData> Players { get; private set; }

        public event Action OnRosterChanged;
        public event Action OnMatchStateChanged;

        // Server-side assist tracker: victimClientId -> (attackerClientId -> lastHitTime)
        private readonly Dictionary<ulong, Dictionary<ulong, float>> _recentAttackers = new Dictionary<ulong, Dictionary<ulong, float>>();
        private const float AssistWindowSeconds = 8.0f;
        private float _pingUpdateTimer;
        private bool _spawnedPlayersForScene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            Players = new NetworkList<NetworkPlayerData>();
            DontDestroyOnLoad(gameObject);
        }

        public void SetNetworkPlayerPrefab(GameObject prefab)
        {
            networkPlayerPrefab = prefab;
        }

        public void ConfigureLobbyOnServer(int durationSeconds, int killLimit, int maxPlayers, string hostIp, ushort port)
        {
            MatchDurationSeconds.Value = Mathf.Clamp(durationSeconds, 60, 1800);
            KillLimit.Value = Mathf.Clamp(killLimit, 1, 100);
            MaxPlayers.Value = Mathf.Clamp(maxPlayers, 2, 6);
            MatchTimeRemaining.Value = MatchDurationSeconds.Value;
            Phase.Value = MatchPhase.Lobby;
            WinnerName.Value = new FixedString32Bytes("");
            HostIpDisplay.Value = new FixedString32Bytes(string.IsNullOrEmpty(hostIp) ? "127.0.0.1" : hostIp);
            HostPort.Value = port;
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            Players.OnListChanged += HandlePlayersListChanged;
            Phase.OnValueChanged += HandlePhaseChanged;
            MatchDurationSeconds.OnValueChanged += HandleConfigChanged;
            KillLimit.OnValueChanged += HandleConfigChanged;
            MaxPlayers.OnValueChanged += HandleConfigChanged;

            if (IsServer)
            {
                NetworkManager.OnClientConnectedCallback += HandleClientConnectedServer;
                NetworkManager.OnClientDisconnectCallback += HandleClientDisconnectedServer;
                NetworkManager.SceneManager.OnLoadEventCompleted += HandleSceneLoadCompleted;

                // Register host immediately
                RegisterOrUpdatePlayer(NetworkManager.ServerClientId, GameSettings.PlayerName, isHost: true);
            }
            else if (IsClient)
            {
                SubmitPlayerNameServerRpc(new FixedString32Bytes(GameSettings.PlayerName));
            }

            OnRosterChanged?.Invoke();
            OnMatchStateChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            if (Players != null) Players.OnListChanged -= HandlePlayersListChanged;
            Phase.OnValueChanged -= HandlePhaseChanged;
            MatchDurationSeconds.OnValueChanged -= HandleConfigChanged;
            KillLimit.OnValueChanged -= HandleConfigChanged;
            MaxPlayers.OnValueChanged -= HandleConfigChanged;

            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= HandleClientConnectedServer;
                NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnectedServer;
                if (NetworkManager.SceneManager != null)
                {
                    NetworkManager.SceneManager.OnLoadEventCompleted -= HandleSceneLoadCompleted;
                }
            }

            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer) return;

            // Update real RTT ping every 1.0s
            _pingUpdateTimer += Time.deltaTime;
            if (_pingUpdateTimer >= 1.0f)
            {
                _pingUpdateTimer = 0f;
                UpdateAllPingsServer();
            }

            // Countdown match timer during active match
            if (Phase.Value == MatchPhase.Playing)
            {
                float next = Mathf.Max(0f, MatchTimeRemaining.Value - Time.deltaTime);
                MatchTimeRemaining.Value = next;
                if (next <= 0f)
                {
                    FinishMatchServer();
                }
            }
        }

        private void HandlePlayersListChanged(NetworkListEvent<NetworkPlayerData> _)
        {
            OnRosterChanged?.Invoke();
        }

        private void HandlePhaseChanged(MatchPhase _, MatchPhase __)
        {
            OnMatchStateChanged?.Invoke();
        }

        private void HandleConfigChanged(int _, int __)
        {
            OnMatchStateChanged?.Invoke();
        }

        private void HandleClientConnectedServer(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return;
            RegisterOrUpdatePlayer(clientId, $"Mage_{clientId}", isHost: false);
        }

        private void HandleClientDisconnectedServer(ulong clientId)
        {
            for (int i = Players.Count - 1; i >= 0; i--)
            {
                if (Players[i].ClientId == clientId)
                {
                    Players.RemoveAt(i);
                    break;
                }
            }
            _recentAttackers.Remove(clientId);
        }

        private void RegisterOrUpdatePlayer(ulong clientId, string rawName, bool isHost)
        {
            string cleanName = GameSettings.SanitizeName(rawName);
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].ClientId == clientId)
                {
                    var p = Players[i];
                    p.PlayerName = new FixedString32Bytes(cleanName);
                    Players[i] = p;
                    return;
                }
            }

            int slot = FindLowestFreeSlot();
            Players.Add(new NetworkPlayerData
            {
                ClientId = clientId,
                PlayerName = new FixedString32Bytes(cleanName),
                IsHost = isHost,
                IsReady = false,
                Kills = 0,
                Deaths = 0,
                Assists = 0,
                PingMs = 0,
                SpawnSlot = slot
            });
        }

        private int FindLowestFreeSlot()
        {
            for (int s = 0; s < 6; s++)
            {
                bool used = false;
                for (int i = 0; i < Players.Count; i++)
                {
                    if (Players[i].SpawnSlot == s) { used = true; break; }
                }
                if (!used) return s;
            }
            return Players.Count % 6;
        }

        private void UpdateAllPingsServer()
        {
            var utp = NetworkManager.Singleton != null
                ? NetworkManager.Singleton.NetworkConfig.NetworkTransport as UnityTransport
                : null;
            if (utp == null) return;

            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                int rtt = p.ClientId == NetworkManager.ServerClientId
                    ? 0
                    : Mathf.Clamp((int)utp.GetCurrentRtt(p.ClientId), 0, 999);
                if (p.PingMs != rtt)
                {
                    p.PingMs = rtt;
                    Players[i] = p;
                }
            }
        }

        public bool AreAllPlayersReady()
        {
            if (Players == null || Players.Count == 0) return false;
            for (int i = 0; i < Players.Count; i++)
            {
                if (!Players[i].IsReady) return false;
            }
            return true;
        }

        public bool TryGetPlayer(ulong clientId, out NetworkPlayerData data)
        {
            if (Players != null)
            {
                for (int i = 0; i < Players.Count; i++)
                {
                    if (Players[i].ClientId == clientId)
                    {
                        data = Players[i];
                        return true;
                    }
                }
            }
            data = default;
            return false;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitPlayerNameServerRpc(FixedString32Bytes playerName, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            RegisterOrUpdatePlayer(sender, playerName.ToString(), isHost: sender == NetworkManager.ServerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ToggleReadyServerRpc(RpcParams rpcParams = default)
        {
            if (Phase.Value != MatchPhase.Lobby) return;
            ulong sender = rpcParams.Receive.SenderClientId;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].ClientId == sender)
                {
                    var p = Players[i];
                    p.IsReady = !p.IsReady;
                    Players[i] = p;
                    return;
                }
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void StartMatchServerRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            if (Phase.Value != MatchPhase.Lobby || !AreAllPlayersReady()) return;

            _recentAttackers.Clear();
            _spawnedPlayersForScene = false;
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                p.Kills = 0;
                p.Deaths = 0;
                p.Assists = 0;
                Players[i] = p;
            }

            MatchTimeRemaining.Value = MatchDurationSeconds.Value;
            WinnerName.Value = new FixedString32Bytes("");
            Phase.Value = MatchPhase.Playing;

            NetworkManager.SceneManager.LoadScene(arenaSceneName, LoadSceneMode.Single);
        }

        private void HandleSceneLoadCompleted(string sceneName, LoadSceneMode loadSceneMode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
        {
            if (!IsServer || sceneName != arenaSceneName || _spawnedPlayersForScene) return;
            _spawnedPlayersForScene = true;

            SpawnAllMatchPlayersServer();
        }

        private void SpawnAllMatchPlayersServer()
        {
            if (networkPlayerPrefab == null)
            {
                networkPlayerPrefab = NetworkGameManager.Instance != null ? NetworkGameManager.Instance.NetworkPlayerPrefab : null;
            }
            if (networkPlayerPrefab == null)
            {
                Debug.LogError("[LobbyAndMatchManager] NetworkPlayerPrefab is null! Run MageArena/Setup Multiplayer.");
                return;
            }

            var spawnPoints = FindObjectsByType<MultiplayerSpawnPoint>();
            Array.Sort(spawnPoints, (a, b) => a.SpawnIndex.CompareTo(b.SpawnIndex));

            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                GetSpawnTransform(spawnPoints, p.SpawnSlot, out Vector3 spawnPos, out Quaternion spawnRot);
                var go = Instantiate(networkPlayerPrefab, spawnPos, spawnRot);
                go.name = $"NetPlayer_{p.ClientId}_{p.PlayerName}";
                var no = go.GetComponent<NetworkObject>();
                no.SpawnAsPlayerObject(p.ClientId, destroyWithScene: true);
            }
        }

        public void GetBestRespawnPoint(ulong victimClientId, out Vector3 pos, out Quaternion rot)
        {
            var spawnPoints = FindObjectsByType<MultiplayerSpawnPoint>();
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                pos = new Vector3(0f, 1.2f, -20f);
                rot = Quaternion.identity;
                return;
            }

            // Pick spawn point farthest from living opponents
            var allPlayers = FindObjectsByType<NetworkPlayerController>();
            MultiplayerSpawnPoint best = spawnPoints[0];
            float bestMinDist = -1f;

            foreach (var sp in spawnPoints)
            {
                float minDist = float.MaxValue;
                foreach (var pl in allPlayers)
                {
                    if (pl.OwnerClientId == victimClientId || pl.IsDead.Value) continue;
                    float d = Vector3.Distance(sp.transform.position, pl.transform.position);
                    if (d < minDist) minDist = d;
                }
                if (minDist > bestMinDist)
                {
                    bestMinDist = minDist;
                    best = sp;
                }
            }

            pos = best.transform.position + Vector3.up * 0.15f;
            rot = best.transform.rotation;
        }

        private static void GetSpawnTransform(MultiplayerSpawnPoint[] spawnPoints, int slot, out Vector3 pos, out Quaternion rot)
        {
            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                var sp = spawnPoints[Mathf.Abs(slot) % spawnPoints.Length];
                pos = sp.transform.position + Vector3.up * 0.15f;
                rot = sp.transform.rotation;
                return;
            }
            float ang = (slot % 6) * 60f * Mathf.Deg2Rad;
            pos = new Vector3(Mathf.Cos(ang) * 36f, 0.5f, Mathf.Sin(ang) * 36f);
            rot = Quaternion.LookRotation(-pos.normalized, Vector3.up);
        }

        /// <summary>
        /// Server records damage for assist credit (8s window).
        /// </summary>
        public void RecordDamageServer(ulong victimClientId, ulong attackerClientId)
        {
            if (!IsServer || victimClientId == attackerClientId) return;
            if (!_recentAttackers.TryGetValue(victimClientId, out var map))
            {
                map = new Dictionary<ulong, float>();
                _recentAttackers[victimClientId] = map;
            }
            map[attackerClientId] = Time.time;
        }

        /// <summary>
        /// Server records a kill, increments victim deaths & recent assisters, and checks kill limit victory.
        /// </summary>
        public void RecordKillServer(ulong victimClientId, ulong killerClientId)
        {
            if (!IsServer || Phase.Value != MatchPhase.Playing) return;

            float now = Time.time;
            var assisters = new HashSet<ulong>();
            if (_recentAttackers.TryGetValue(victimClientId, out var map))
            {
                foreach (var kv in map)
                {
                    if (kv.Key != killerClientId && kv.Key != victimClientId && (now - kv.Value) <= AssistWindowSeconds)
                    {
                        assisters.Add(kv.Key);
                    }
                }
                map.Clear();
            }

            bool hitKillLimit = false;
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                bool dirty = false;
                if (p.ClientId == victimClientId)
                {
                    p.Deaths++;
                    dirty = true;
                }
                if (p.ClientId == killerClientId && killerClientId != victimClientId)
                {
                    p.Kills++;
                    dirty = true;
                    if (p.Kills >= KillLimit.Value) hitKillLimit = true;
                }
                if (assisters.Contains(p.ClientId))
                {
                    p.Assists++;
                    dirty = true;
                }
                if (dirty) Players[i] = p;
            }

            if (hitKillLimit)
            {
                FinishMatchServer();
            }
        }

        private void FinishMatchServer()
        {
            if (Phase.Value == MatchPhase.MatchOver) return;

            string winner = "Ничья";
            int bestKills = -1;
            int bestDeaths = int.MaxValue;
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                if (p.Kills > bestKills || (p.Kills == bestKills && p.Deaths < bestDeaths))
                {
                    bestKills = p.Kills;
                    bestDeaths = p.Deaths;
                    winner = p.PlayerName.ToString();
                }
            }

            WinnerName.Value = new FixedString32Bytes(winner);
            Phase.Value = MatchPhase.MatchOver;
        }
    }
}
