using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using MageArena.Audio;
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
        [SerializeField] private string nightClubSceneName = "NightClubArenaScene";
        [SerializeField] private string ctfSceneName = "CTF";
        [SerializeField] private GameObject networkPlayerPrefab;

        public readonly NetworkVariable<GameModeType> GameMode = new NetworkVariable<GameModeType>(GameModeType.FreeForAll);
        public readonly NetworkVariable<int> FfaMapIndex = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> MatchDurationSeconds = new NetworkVariable<int>(300);
        public readonly NetworkVariable<int> KillLimit = new NetworkVariable<int>(15);
        public readonly NetworkVariable<int> MaxPlayers = new NetworkVariable<int>(6);
        public readonly NetworkVariable<MatchPhase> Phase = new NetworkVariable<MatchPhase>(MatchPhase.Lobby);
        public readonly NetworkVariable<float> MatchCountdownRemaining = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<float> MatchTimeRemaining = new NetworkVariable<float>(300f);
        public readonly NetworkVariable<int> RedScore = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> BlueScore = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> RedFlagAway = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<bool> BlueFlagAway = new NetworkVariable<bool>(false);
        public readonly NetworkVariable<FixedString32Bytes> WinnerName = new NetworkVariable<FixedString32Bytes>(new FixedString32Bytes(""));
        public readonly NetworkVariable<FixedString32Bytes> HostIpDisplay = new NetworkVariable<FixedString32Bytes>(new FixedString32Bytes("127.0.0.1"));
        public readonly NetworkVariable<ushort> HostPort = new NetworkVariable<ushort>(7777);

        public NetworkList<NetworkPlayerData> Players { get; private set; }

        public event Action OnRosterChanged;
        public event Action OnMatchStateChanged;

        // Server-side assist tracker: victimClientId -> (attackerClientId -> lastHitTime)
        private readonly Dictionary<ulong, Dictionary<ulong, float>> _recentAttackers = new Dictionary<ulong, Dictionary<ulong, float>>();
        // Server-side CTF death escalation counter per player (resets when own flag is stolen or any team scores)
        private readonly Dictionary<ulong, int> _ctfDeathsSinceReset = new Dictionary<ulong, int>();
        // Server-side King of the Hill fractional point accumulators per player
        private readonly Dictionary<ulong, float> _kothScoreAccum = new Dictionary<ulong, float>();
        private const float AssistWindowSeconds = 8.0f;
        private const float FlagVoiceCooldownSeconds = 3.5f;
        private float _pingUpdateTimer;
        private bool _spawnedPlayersForScene;
        private bool _firstBloodAnnounced;
        private float _lastRedFlagVoiceTime = -99f;
        private float _lastBlueFlagVoiceTime = -99f;

        private const byte AudienceEveryone = 0;
        private const byte AudienceSingleClient = 1;
        private const byte AudienceTeam = 2;

        public string ActiveTargetSceneName
        {
            get
            {
                string clubScene = string.IsNullOrEmpty(nightClubSceneName) ? "NightClubArenaScene" : nightClubSceneName;
                string ffaScene = string.IsNullOrEmpty(arenaSceneName) ? "NordicFortressScene" : arenaSceneName;
                string ctfScene = string.IsNullOrEmpty(ctfSceneName) ? "CTF" : ctfSceneName;
                if (GameMode.Value == GameModeType.CaptureTheFlag) return ctfScene;
                if (GameMode.Value == GameModeType.KingOfTheHill) return clubScene;
                return FfaMapIndex.Value == 1 ? clubScene : ffaScene;
            }
        }

        public bool ShouldUseMatchStartCountdown =>
            GameMode.Value == GameModeType.CaptureTheFlag || GameMode.Value == GameModeType.KingOfTheHill;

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

        public void ConfigureLobbyOnServer(GameModeType mode, int durationSeconds, int scoreLimit, int maxPlayers, string hostIp, ushort port, int ffaMapIndex = 0)
        {
            GameMode.Value = mode;
            FfaMapIndex.Value = Mathf.Clamp(ffaMapIndex, 0, 1);
            MatchDurationSeconds.Value = Mathf.Clamp(durationSeconds, 60, 1800);
            KillLimit.Value = mode == GameModeType.CaptureTheFlag ? Mathf.Clamp(scoreLimit, 1, 20) : Mathf.Clamp(scoreLimit, 1, 100);
            MaxPlayers.Value = Mathf.Clamp(maxPlayers, 2, 6);
            MatchTimeRemaining.Value = MatchDurationSeconds.Value;
            RedScore.Value = 0;
            BlueScore.Value = 0;
            RedFlagAway.Value = false;
            BlueFlagAway.Value = false;
            _firstBloodAnnounced = false;
            _lastRedFlagVoiceTime = -99f;
            _lastBlueFlagVoiceTime = -99f;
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
            GameMode.OnValueChanged += HandleGameModeChanged;
            FfaMapIndex.OnValueChanged += HandleConfigChanged;
            MatchDurationSeconds.OnValueChanged += HandleConfigChanged;
            KillLimit.OnValueChanged += HandleConfigChanged;
            MaxPlayers.OnValueChanged += HandleConfigChanged;
            RedScore.OnValueChanged += HandleConfigChanged;
            BlueScore.OnValueChanged += HandleConfigChanged;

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
                StartCoroutine(ResubmitNameAfterConnect());
            }

            OnRosterChanged?.Invoke();
            OnMatchStateChanged?.Invoke();
        }

        public override void OnNetworkDespawn()
        {
            if (Players != null) Players.OnListChanged -= HandlePlayersListChanged;
            Phase.OnValueChanged -= HandlePhaseChanged;
            GameMode.OnValueChanged -= HandleGameModeChanged;
            FfaMapIndex.OnValueChanged -= HandleConfigChanged;
            MatchDurationSeconds.OnValueChanged -= HandleConfigChanged;
            KillLimit.OnValueChanged -= HandleConfigChanged;
            MaxPlayers.OnValueChanged -= HandleConfigChanged;
            RedScore.OnValueChanged -= HandleConfigChanged;
            BlueScore.OnValueChanged -= HandleConfigChanged;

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

            // Countdown pre-match flythrough timer first (only after scene finished loading!), then tick live match clock
            if (Phase.Value == MatchPhase.Playing && _spawnedPlayersForScene)
            {
                if (MatchCountdownRemaining.Value > 0f)
                {
                    MatchCountdownRemaining.Value = Mathf.Max(0f, MatchCountdownRemaining.Value - Time.deltaTime);
                    return;
                }

                if (GameMode.Value == GameModeType.KingOfTheHill)
                {
                    TickKothScoringServer(Time.deltaTime);
                }

                float next = Mathf.Max(0f, MatchTimeRemaining.Value - Time.deltaTime);
                MatchTimeRemaining.Value = next;
                if (next <= 0f)
                {
                    FinishMatchServer();
                }
            }
        }

        private void TickKothScoringServer(float dt)
        {
            if (Players == null || Players.Count == 0 || dt <= 0f) return;

            var zone = ClubKothZone.Instance;
            var clubAudio = ClubAudioSystem.Instance;
            var netPlayers = FindObjectsByType<NetworkPlayerController>(FindObjectsInactive.Exclude);

            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                NetworkPlayerController npc = null;
                for (int j = 0; j < netPlayers.Length; j++)
                {
                    if (netPlayers[j] != null && netPlayers[j].IsSpawned && netPlayers[j].OwnerClientId == p.ClientId)
                    {
                        npc = netPlayers[j];
                        break;
                    }
                }

                bool isAlive = npc != null && !npc.IsDead.Value;
                bool isDj = isAlive && ((clubAudio != null && clubAudio.ActiveDjClientId == p.ClientId) || npc.NetIsDjing.Value);
                bool isInsideClub = isAlive && (isDj || (zone != null && zone.IsPointInsideClub(npc.transform.position)));

                float rate = ClubKothZone.ComputeKothRatePerSecond(isAlive, isInsideClub, isDj);
                if (rate <= 0f) continue;

                _kothScoreAccum.TryGetValue(p.ClientId, out float accum);
                accum += rate * dt;
                _kothScoreAccum[p.ClientId] = accum;

                int whole = Mathf.FloorToInt(accum);
                if (whole != p.Score)
                {
                    p.Score = whole;
                    Players[i] = p;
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

        private void HandleGameModeChanged(GameModeType _, GameModeType __)
        {
            OnMatchStateChanged?.Invoke();
        }

        private void HandleConfigChanged(int _, int __)
        {
            OnMatchStateChanged?.Invoke();
        }

        private System.Collections.IEnumerator ResubmitNameAfterConnect()
        {
            yield return new WaitForSeconds(0.25f);
            if (IsSpawned && IsClient && !IsServer)
            {
                SubmitPlayerNameServerRpc(new FixedString32Bytes(GameSettings.PlayerName));
            }
        }

        private void HandleClientConnectedServer(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return;
            // Never overwrite a real nickname if SubmitPlayerNameServerRpc already arrived first!
            if (!TryGetPlayer(clientId, out _))
            {
                RegisterOrUpdatePlayer(clientId, $"Mage_{clientId}", isHost: false);
            }
        }

        private void HandleClientDisconnectedServer(ulong clientId)
        {
            ClubAudioSystem.Instance?.ForceReleaseDjIfClientServer(clientId);

            if (CtfFlagManager.Instance != null)
            {
                Vector3 dropPos = Vector3.zero;
                foreach (var pl in FindObjectsByType<NetworkPlayerController>(FindObjectsInactive.Exclude))
                {
                    if (pl.OwnerClientId == clientId) { dropPos = pl.transform.position; break; }
                }
                CtfFlagManager.Instance.DropFlagOnDeathServer(clientId, dropPos);
            }

            // Release any living player who was being held via Telekinesis by the disconnected client
            foreach (var pl in FindObjectsByType<NetworkPlayerController>(FindObjectsInactive.Exclude))
            {
                if (pl != null && pl.OwnerClientId != clientId)
                {
                    pl.ForceReleaseTelekinesisIfHeldByServer(clientId);
                }
            }

            for (int i = Players.Count - 1; i >= 0; i--)
            {
                if (Players[i].ClientId == clientId)
                {
                    Players.RemoveAt(i);
                    break;
                }
            }
            _recentAttackers.Remove(clientId);
            _ctfDeathsSinceReset.Remove(clientId);
            _kothScoreAccum.Remove(clientId);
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
            TeamId autoTeam = PickBalancedTeam();
            Players.Add(new NetworkPlayerData
            {
                ClientId = clientId,
                PlayerName = new FixedString32Bytes(cleanName),
                IsHost = isHost,
                IsReady = false,
                Kills = 0,
                Deaths = 0,
                Assists = 0,
                Score = 0,
                PingMs = 0,
                SpawnSlot = slot,
                Team = autoTeam
            });
        }

        private TeamId PickBalancedTeam()
        {
            int red = 0, blue = 0;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].Team == TeamId.Red) red++;
                else if (Players[i].Team == TeamId.Blue) blue++;
            }
            return red <= blue ? TeamId.Red : TeamId.Blue;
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
        public void SelectTeamServerRpc(TeamId desiredTeam, RpcParams rpcParams = default)
        {
            if (Phase.Value != MatchPhase.Lobby || GameMode.Value != GameModeType.CaptureTheFlag) return;
            if (desiredTeam != TeamId.Red && desiredTeam != TeamId.Blue) return;
            ulong sender = rpcParams.Receive.SenderClientId;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].ClientId == sender)
                {
                    var p = Players[i];
                    p.Team = desiredTeam;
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
            _ctfDeathsSinceReset.Clear();
            _kothScoreAccum.Clear();
            _spawnedPlayersForScene = false;
            _firstBloodAnnounced = false;
            _lastRedFlagVoiceTime = -99f;
            _lastBlueFlagVoiceTime = -99f;
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                p.Kills = 0;
                p.Deaths = 0;
                p.Assists = 0;
                p.Score = 0;
                if (GameMode.Value == GameModeType.CaptureTheFlag && p.Team == TeamId.None)
                {
                    p.Team = PickBalancedTeam();
                }
                Players[i] = p;
            }

            RedScore.Value = 0;
            BlueScore.Value = 0;
            RedFlagAway.Value = false;
            BlueFlagAway.Value = false;
            MatchCountdownRemaining.Value = ShouldUseMatchStartCountdown
                ? MatchStartCountdownController.TotalMatchStartSeconds
                : 0f;
            MatchTimeRemaining.Value = MatchDurationSeconds.Value;
            WinnerName.Value = new FixedString32Bytes("");
            Phase.Value = MatchPhase.Playing;

            NetworkManager.SceneManager.LoadScene(ActiveTargetSceneName, LoadSceneMode.Single);
        }

        private void HandleSceneLoadCompleted(string sceneName, LoadSceneMode loadSceneMode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
        {
            if (!IsServer || sceneName != ActiveTargetSceneName || _spawnedPlayersForScene) return;
            _spawnedPlayersForScene = true;

            if (ShouldUseMatchStartCountdown)
            {
                // Start the full 11.0s multi-shot map flythrough + final-3s player camera countdown cleanly once every player has loaded the map!
                MatchCountdownRemaining.Value = MatchStartCountdownController.TotalMatchStartSeconds;
            }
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
            Array.Sort(spawnPoints, (a, b) =>
            {
                int idxCmp = a.SpawnIndex.CompareTo(b.SpawnIndex);
                return idxCmp != 0 ? idxCmp : string.CompareOrdinal(a.name, b.name);
            });

            int redSlot = 0, blueSlot = 0;
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                Vector3 spawnPos;
                Quaternion spawnRot;
                if (GameMode.Value == GameModeType.CaptureTheFlag)
                {
                    int teamSlot = p.Team == TeamId.Blue ? blueSlot++ : redSlot++;
                    GetTeamSpawnTransform(spawnPoints, p.Team, teamSlot, out spawnPos, out spawnRot);
                }
                else
                {
                    GetSpawnTransform(spawnPoints, i, out spawnPos, out spawnRot);
                }

                spawnPos = SnapSpawnToGround(spawnPos);

                var go = Instantiate(networkPlayerPrefab, spawnPos, spawnRot);
                go.name = $"NetPlayer_{p.ClientId}_{p.PlayerName}";
                var npc = go.GetComponent<NetworkPlayerController>();
                var no = go.GetComponent<NetworkObject>();
                no.SpawnAsPlayerObject(p.ClientId, destroyWithScene: true);
                if (npc != null)
                {
                    npc.SetTeamServer(GameMode.Value == GameModeType.CaptureTheFlag ? p.Team : TeamId.None);
                    npc.SetAuthoritativeSpawnServer(spawnPos, spawnRot.eulerAngles.y);
                }
            }
        }

        public void GetBestRespawnPoint(ulong victimClientId, out Vector3 pos, out Quaternion rot)
        {
            var allSpawns = FindObjectsByType<MultiplayerSpawnPoint>();
            var filtered = new List<MultiplayerSpawnPoint>();

            if (GameMode.Value == GameModeType.CaptureTheFlag && TryGetPlayer(victimClientId, out var pd) && pd.Team != TeamId.None)
            {
                int targetTeamInt = (int)pd.Team;
                foreach (var sp in allSpawns)
                {
                    if (sp.TeamId == targetTeamInt) filtered.Add(sp);
                }
            }
            if (filtered.Count == 0 && allSpawns != null)
            {
                filtered.AddRange(allSpawns);
            }

            if (filtered.Count == 0)
            {
                pos = new Vector3(0f, 1.2f, -20f);
                rot = Quaternion.identity;
                return;
            }

            // Pick spawn point farthest from living opponents while avoiding stacking on teammates (< 2.5m)
            var allPlayers = FindObjectsByType<NetworkPlayerController>();
            MultiplayerSpawnPoint best = filtered[0];
            float bestScore = float.NegativeInfinity;

            foreach (var sp in filtered)
            {
                float minEnemyDist = float.MaxValue;
                float minAnyDist = float.MaxValue;
                foreach (var pl in allPlayers)
                {
                    if (pl.OwnerClientId == victimClientId || pl.IsDead.Value) continue;
                    float d = Vector3.Distance(sp.transform.position, pl.transform.position);
                    if (d < minAnyDist) minAnyDist = d;
                    bool isAlly = GameMode.Value == GameModeType.CaptureTheFlag && TryGetPlayer(victimClientId, out var vpd) && vpd.Team != TeamId.None && pl.Team == vpd.Team;
                    if (!isAlly && d < minEnemyDist) minEnemyDist = d;
                }
                // Heavily penalize spots currently occupied by another player so teammates never spawn inside each other
                float score = (minEnemyDist < float.MaxValue ? minEnemyDist : 100f) - (minAnyDist < 2.6f ? 1000f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = sp;
                }
            }

            pos = SnapSpawnToGround(best.transform.position);
            rot = best.transform.rotation;
        }

        private static Vector3 SnapSpawnToGround(Vector3 rawPos)
        {
            Vector3 probeStart = rawPos + Vector3.up * 4.5f;
            RaycastHit[] hits = Physics.RaycastAll(probeStart, Vector3.down, 24f, ~0, QueryTriggerInteraction.Ignore);
            if (hits != null && hits.Length > 0)
            {
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var h in hits)
                {
                    if (h.collider == null) continue;
                    if (h.collider.GetComponentInParent<NetworkPlayerController>() != null) continue;
                    if (h.collider.GetComponentInParent<MageArena.Combat.CombatTarget>() != null) continue;
                    return new Vector3(rawPos.x, h.point.y + 0.20f, rawPos.z);
                }
            }
            return new Vector3(rawPos.x, Mathf.Max(rawPos.y + 0.25f, 1.0f), rawPos.z);
        }

        private static void GetTeamSpawnTransform(MultiplayerSpawnPoint[] allSpawns, TeamId team, int teamSlot, out Vector3 pos, out Quaternion rot)
        {
            var teamList = new List<MultiplayerSpawnPoint>();
            int tInt = (int)team;
            if (allSpawns != null)
            {
                foreach (var sp in allSpawns)
                {
                    if (sp.TeamId == tInt) teamList.Add(sp);
                }
            }
            if (teamList.Count > 0)
            {
                teamList.Sort((a, b) =>
                {
                    int c = a.SpawnIndex.CompareTo(b.SpawnIndex);
                    return c != 0 ? c : string.CompareOrdinal(a.name, b.name);
                });
                var sp = teamList[Mathf.Abs(teamSlot) % teamList.Count];
                // If more players than spawn points, add a clean 2.2m lateral offset so players never overlap
                int wrapCount = Mathf.Abs(teamSlot) / teamList.Count;
                Vector3 offset = wrapCount > 0 ? sp.transform.right * (wrapCount * 2.2f * (wrapCount % 2 == 0 ? -1f : 1f)) : Vector3.zero;
                pos = sp.transform.position + offset + Vector3.up * 0.20f;
                rot = sp.transform.rotation;
                return;
            }
            GetSpawnTransform(allSpawns, teamSlot, out pos, out rot);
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
        /// Computes authoritative respawn duration for a newly killed player.
        /// In CTF: 3s for first 3 deaths, then +3s per death up to 12s, OR 3s while own flag is away!
        /// </summary>
        public float ComputeRespawnDurationServer(ulong victimClientId)
        {
            if (GameMode.Value != GameModeType.CaptureTheFlag)
            {
                return CtfRespawnCalculator.BaseRespawnSeconds;
            }

            bool ownFlagAway = false;
            if (TryGetPlayer(victimClientId, out var pd))
            {
                if (pd.Team == TeamId.Red) ownFlagAway = RedFlagAway.Value;
                else if (pd.Team == TeamId.Blue) ownFlagAway = BlueFlagAway.Value;
            }

            if (ownFlagAway)
            {
                _ctfDeathsSinceReset[victimClientId] = 0;
                return CtfRespawnCalculator.BaseRespawnSeconds;
            }

            _ctfDeathsSinceReset.TryGetValue(victimClientId, out int deaths);
            deaths++;
            _ctfDeathsSinceReset[victimClientId] = deaths;
            return CtfRespawnCalculator.ComputeRespawnSeconds(deaths, ownFlagAway: false);
        }

        /// <summary>
        /// Called whenever a player picks up the enemy team's flag (from base OR dropped on the ground):
        /// - Marks stolenTeam's flag away (granting +10% team speed buff & 3s respawn reset!).
        /// - Broadcasts "-флаг" to the robbed team and "+флаг" to the taking team!
        /// </summary>
        public void OnTeamFlagPickedUpServer(TeamId takingTeam, TeamId stolenTeam, bool wasAtBase)
        {
            if (!IsServer) return;

            if (wasAtBase)
            {
                OnTeamFlagStolenServer(stolenTeam);
            }
            else
            {
                if (stolenTeam == TeamId.Red) RedFlagAway.Value = true;
                else if (stolenTeam == TeamId.Blue) BlueFlagAway.Value = true;
            }

            float now = Time.time;
            float lastTime = stolenTeam == TeamId.Red ? _lastRedFlagVoiceTime : _lastBlueFlagVoiceTime;
            if (wasAtBase || (now - lastTime) >= FlagVoiceCooldownSeconds)
            {
                if (stolenTeam == TeamId.Red) _lastRedFlagVoiceTime = now;
                else if (stolenTeam == TeamId.Blue) _lastBlueFlagVoiceTime = now;

                // Rule 8: "-флаг" to the entire team whose flag was taken
                PlayAnnouncerLineClientRpc((byte)AnnouncerLine.FlagStolenEnemy, AudienceTeam, 0, (byte)stolenTeam);
                // Rule 9: "+флаг" to the entire team that picked up the enemy flag
                PlayAnnouncerLineClientRpc((byte)AnnouncerLine.FlagTakenAlly, AudienceTeam, 0, (byte)takingTeam);
            }
        }

        /// <summary>
        /// Called when a team's flag is stolen from its base:
        /// Immediately resets that team's respawn cooldowns to 3s (including currently dead players!)
        /// and enables the +10% movement speed bonus for all members of stolenTeam.
        /// </summary>
        public void OnTeamFlagStolenServer(TeamId stolenTeam)
        {
            if (!IsServer) return;
            if (stolenTeam == TeamId.Red) RedFlagAway.Value = true;
            else if (stolenTeam == TeamId.Blue) BlueFlagAway.Value = true;

            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].Team == stolenTeam)
                {
                    _ctfDeathsSinceReset[Players[i].ClientId] = 0;
                }
            }

            foreach (var pl in FindObjectsByType<NetworkPlayerController>())
            {
                if (pl.Team == stolenTeam)
                {
                    pl.ClampRespawnTimerServer(CtfRespawnCalculator.BaseRespawnSeconds);
                }
            }
        }

        public void OnTeamFlagReturnedToBaseServer(TeamId team)
        {
            if (!IsServer) return;
            if (team == TeamId.Red) RedFlagAway.Value = false;
            else if (team == TeamId.Blue) BlueFlagAway.Value = false;
        }

        /// <summary>
        /// Called when a team captures the enemy flag on their own base:
        /// +1 point, resets respawn cooldowns for ALL players on the map, checks FlagLimit win!
        /// </summary>
        public void OnTeamScoredCtfServer(TeamId scoringTeam)
        {
            if (!IsServer || Phase.Value != MatchPhase.Playing) return;

            if (scoringTeam == TeamId.Red)
            {
                RedScore.Value++;
                BlueFlagAway.Value = false;
            }
            else if (scoringTeam == TeamId.Blue)
            {
                BlueScore.Value++;
                RedFlagAway.Value = false;
            }

            // Reset respawn escalation for EVERY player on the map!
            _ctfDeathsSinceReset.Clear();
            foreach (var pl in FindObjectsByType<NetworkPlayerController>())
            {
                pl.ClampRespawnTimerServer(CtfRespawnCalculator.BaseRespawnSeconds);
            }

            if (RedScore.Value >= KillLimit.Value || BlueScore.Value >= KillLimit.Value)
            {
                FinishMatchServer();
            }
        }

        /// <summary>
        /// Server records a kill, increments victim deaths & recent assisters, and checks kill limit victory (FFA).
        /// Friendly fire is explicitly allowed in CTF!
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
                    if (GameMode.Value == GameModeType.FreeForAll && p.Kills >= KillLimit.Value)
                    {
                        hitKillLimit = true;
                    }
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
                return;
            }

            // Do not play announcer voice lines on "Хижина Кобейна" (King of the Hill)!
            if (GameMode.Value != GameModeType.KingOfTheHill)
            {
                DispatchKillAnnouncerServer(victimClientId, killerClientId);
            }
        }

        private void DispatchKillAnnouncerServer(ulong victimClientId, ulong killerClientId)
        {
            // Rule 6: Suicide -> plays "самоубийство" ONLY for the player who killed themselves
            if (killerClientId == victimClientId)
            {
                PlayAnnouncerLineClientRpc((byte)AnnouncerLine.Suicide, AudienceSingleClient, victimClientId, 0);
                return;
            }

            TeamId victimTeam = TryGetPlayer(victimClientId, out var vData) ? vData.Team : TeamId.None;
            TeamId killerTeam = TryGetPlayer(killerClientId, out var kData) ? kData.Team : TeamId.None;
            bool isFriendlyFire = GameMode.Value == GameModeType.CaptureTheFlag
                && killerTeam != TeamId.None
                && killerTeam == victimTeam;

            // Rule 7: Friendly Fire -> plays "френдли фаер" ONLY for the killer (+ 20% death roll for victim)
            if (isFriendlyFire)
            {
                PlayAnnouncerLineClientRpc((byte)AnnouncerLine.FriendlyFire, AudienceSingleClient, killerClientId, 0);
                if (UnityEngine.Random.value < 0.20f)
                {
                    var deathLine = MatchAnnouncerAudio.PickRandomDeathLine();
                    PlayAnnouncerLineClientRpc((byte)deathLine, AudienceSingleClient, victimClientId, 0);
                }
                return;
            }

            // Rule 3: First Blood -> plays "first blood" for ALL players on the first enemy kill of the match
            if (!_firstBloodAnnounced)
            {
                _firstBloodAnnounced = true;
                PlayAnnouncerLineClientRpc((byte)AnnouncerLine.FirstBlood, AudienceEveryone, 0, 0);
                return;
            }

            // Rule 4: Enemy Kill (excluding First Blood) -> 20% chance for killer's team (or killer in FFA)
            if (UnityEngine.Random.value < 0.20f)
            {
                var killLine = MatchAnnouncerAudio.PickRandomKillLine();
                if (GameMode.Value == GameModeType.CaptureTheFlag && killerTeam != TeamId.None)
                {
                    PlayAnnouncerLineClientRpc((byte)killLine, AudienceTeam, 0, (byte)killerTeam);
                }
                else
                {
                    PlayAnnouncerLineClientRpc((byte)killLine, AudienceSingleClient, killerClientId, 0);
                }
            }

            // Rule 5: Player Death -> 20% chance ONLY for the dying player
            if (UnityEngine.Random.value < 0.20f)
            {
                var deathLine = MatchAnnouncerAudio.PickRandomDeathLine();
                PlayAnnouncerLineClientRpc((byte)deathLine, AudienceSingleClient, victimClientId, 0);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void PlayAnnouncerLineClientRpc(byte lineByte, byte audienceMode, ulong targetClientId, byte targetTeamByte)
        {
            var line = (AnnouncerLine)lineByte;
            if (line == AnnouncerLine.None) return;

            if (audienceMode == AudienceSingleClient)
            {
                if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId != targetClientId) return;
            }
            else if (audienceMode == AudienceTeam)
            {
                TeamId requiredTeam = (TeamId)targetTeamByte;
                if (requiredTeam == TeamId.None) return;

                TeamId localTeam = TeamId.None;
                ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
                if (TryGetPlayer(localId, out var localData))
                {
                    localTeam = localData.Team;
                }
                else
                {
                    var localObj = NetworkManager.Singleton?.LocalClient?.PlayerObject;
                    var localPlayer = localObj != null ? localObj.GetComponent<NetworkPlayerController>() : null;
                    if (localPlayer != null) localTeam = localPlayer.Team;
                }

                if (localTeam != requiredTeam) return;
            }

            MatchAnnouncerAudio.Play(line);
        }

        private void FinishMatchServer()
        {
            if (Phase.Value == MatchPhase.MatchOver) return;

            string winner = "Ничья";
            if (GameMode.Value == GameModeType.CaptureTheFlag)
            {
                if (RedScore.Value > BlueScore.Value) winner = "КРАСНАЯ КОМАНДА";
                else if (BlueScore.Value > RedScore.Value) winner = "СИНЯЯ КОМАНДА";
                else winner = "Ничья";
            }
            else if (GameMode.Value == GameModeType.KingOfTheHill)
            {
                var kothSnapshot = new List<NetworkPlayerData>(Players.Count);
                for (int i = 0; i < Players.Count; i++) kothSnapshot.Add(Players[i]);
                winner = ClubKothZone.SelectKothWinnerName(kothSnapshot);
            }
            else
            {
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
            }

            WinnerName.Value = new FixedString32Bytes(winner);
            Phase.Value = MatchPhase.MatchOver;

            // Rule 2: Match End -> plays "конец матча" for ALL players (disabled on KotH / Хижина Кобейна!)
            if (GameMode.Value != GameModeType.KingOfTheHill)
            {
                PlayAnnouncerLineClientRpc((byte)AnnouncerLine.MatchEnd, AudienceEveryone, 0, 0);
            }
        }
    }
}
