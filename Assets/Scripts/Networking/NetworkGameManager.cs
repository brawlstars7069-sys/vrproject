using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using MageArena.UI;

namespace MageArena.Multiplayer
{
    /// <summary>
    /// Persistent LAN / Radmin VPN session manager wrapping Unity Netcode for GameObjects + UnityTransport.
    /// Handles Hosting (0.0.0.0:port), Joining (IP:port), Connection Approval (MaxPlayers / Lobby check),
    /// Radmin IP auto-detection (26.x.x.x), and clean session teardown back to MainMenuScene.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class NetworkGameManager : MonoBehaviour
    {
        public static NetworkGameManager Instance { get; private set; }
        public static string LastDisconnectMessage { get; set; }

        [Header("Network Prefabs")]
        [SerializeField] private GameObject lobbyManagerPrefab;
        [SerializeField] private GameObject networkPlayerPrefab;

        private GameModeType _pendingMode = GameModeType.FreeForAll;
        private int _pendingDurationSec = 300;
        private int _pendingKillLimit = 15;
        private int _pendingMaxPlayers = 6;
        private ushort _pendingPort = 7777;

        public GameObject NetworkPlayerPrefab => networkPlayerPrefab;
        public bool IsInMultiplayerSession => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        public bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;

        public event Action<string> OnStatusMessage;
        public event Action OnSessionEnded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            LastDisconnectMessage = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.ConnectionApprovalCallback -= ApprovalCheck;
                NetworkManager.Singleton.OnClientDisconnectCallback -= HandleDisconnect;
                NetworkManager.Singleton.OnClientConnectedCallback -= HandleConnected;
            }
            if (Instance == this) Instance = null;
        }

        public bool StartHostLobby(int durationMinutes, int scoreLimit, int maxPlayers, ushort port, GameModeType mode = GameModeType.FreeForAll)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                OnStatusMessage?.Invoke("Ошибка: NetworkManager не найден на сцене!");
                return false;
            }

            if (nm.IsListening) nm.Shutdown();

            _pendingMode = mode;
            _pendingDurationSec = Mathf.Clamp(durationMinutes, 1, 30) * 60;
            _pendingKillLimit = mode == GameModeType.CaptureTheFlag ? Mathf.Clamp(scoreLimit, 1, 20) : Mathf.Clamp(scoreLimit, 1, 100);
            _pendingMaxPlayers = Mathf.Clamp(maxPlayers, 2, 6);
            _pendingPort = port < 1024 ? (ushort)7777 : port;
            GameSettings.LastPort = _pendingPort;

            var utp = nm.NetworkConfig.NetworkTransport as UnityTransport;
            if (utp != null)
            {
                // Bind to 0.0.0.0 so both Radmin VPN (26.x.x.x) and local 127.0.0.1 connections are accepted!
                utp.SetConnectionData("0.0.0.0", _pendingPort, "0.0.0.0");
            }

            nm.NetworkConfig.ConnectionApproval = true;
            nm.ConnectionApprovalCallback -= ApprovalCheck;
            nm.ConnectionApprovalCallback += ApprovalCheck;
            nm.OnClientDisconnectCallback -= HandleDisconnect;
            nm.OnClientDisconnectCallback += HandleDisconnect;

            if (!nm.StartHost())
            {
                OnStatusMessage?.Invoke($"Не удалось создать сервер на порту {_pendingPort}. Возможно, порт занят.");
                return false;
            }

            if (lobbyManagerPrefab != null)
            {
                var lobbyGo = Instantiate(lobbyManagerPrefab);
                var lobby = lobbyGo.GetComponent<LobbyAndMatchManager>();
                lobby.SetNetworkPlayerPrefab(networkPlayerPrefab);
                lobbyGo.GetComponent<NetworkObject>().Spawn();
                lobby.ConfigureLobbyOnServer(_pendingMode, _pendingDurationSec, _pendingKillLimit, _pendingMaxPlayers, GetBestHostIp(), _pendingPort);
            }

            OnStatusMessage?.Invoke("Лобби создано!");
            return true;
        }

        public bool StartClientJoin(string ipAddress, ushort port)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                OnStatusMessage?.Invoke("Ошибка: NetworkManager не найден!");
                return false;
            }

            if (nm.IsListening) nm.Shutdown();

            string ip = string.IsNullOrWhiteSpace(ipAddress) ? "127.0.0.1" : ipAddress.Trim();
            ushort p = port < 1024 ? (ushort)7777 : port;
            GameSettings.LastJoinIp = ip;
            GameSettings.LastPort = p;

            var utp = nm.NetworkConfig.NetworkTransport as UnityTransport;
            if (utp != null)
            {
                utp.SetConnectionData(ip, p);
            }

            nm.NetworkConfig.ConnectionApproval = true;
            nm.OnClientConnectedCallback -= HandleConnected;
            nm.OnClientConnectedCallback += HandleConnected;
            nm.OnClientDisconnectCallback -= HandleDisconnect;
            nm.OnClientDisconnectCallback += HandleDisconnect;

            if (!nm.StartClient())
            {
                OnStatusMessage?.Invoke($"Не удалось подключиться к {ip}:{p}");
                return false;
            }

            OnStatusMessage?.Invoke($"Подключение к {ip}:{p}...");
            return true;
        }

        public void LeaveSessionAndReturnToMenu(string message = null)
        {
            LastDisconnectMessage = message;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.Shutdown();
            }

            if (LobbyAndMatchManager.Instance != null)
            {
                Destroy(LobbyAndMatchManager.Instance.gameObject);
            }

            OnSessionEnded?.Invoke();

            if (SceneManager.GetActiveScene().name != "AlchemyMenuScene")
            {
                SceneManager.LoadScene("AlchemyMenuScene");
            }
        }

        private void ApprovalCheck(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            // Never auto-spawn player in MainMenuScene — LobbyAndMatchManager spawns players in NordicFortressScene!
            response.CreatePlayerObject = false;

            if (request.ClientNetworkId == NetworkManager.Singleton.LocalClientId)
            {
                response.Approved = true;
                return;
            }

            var lobby = LobbyAndMatchManager.Instance;
            if (lobby != null)
            {
                if (lobby.Phase.Value != MatchPhase.Lobby)
                {
                    response.Approved = false;
                    response.Reason = "Матч уже начался";
                    return;
                }
                if (lobby.Players != null && lobby.Players.Count >= lobby.MaxPlayers.Value)
                {
                    response.Approved = false;
                    response.Reason = "Лобби заполнено";
                    return;
                }
            }
            response.Approved = true;
        }

        private void HandleConnected(ulong clientId)
        {
            if (NetworkManager.Singleton != null && clientId == NetworkManager.Singleton.LocalClientId)
            {
                OnStatusMessage?.Invoke("Подключено к лобби!");
            }
        }

        private void HandleDisconnect(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;

            if (!nm.IsHost && clientId == nm.LocalClientId)
            {
                string reason = string.IsNullOrEmpty(nm.DisconnectReason)
                    ? "Соединение с хостом потеряно."
                    : nm.DisconnectReason;
                LeaveSessionAndReturnToMenu(reason);
            }
        }

        /// <summary>
        /// Auto-detects Radmin VPN IPv4 (26.x.x.x) first, then LAN IPv4, falling back to 127.0.0.1.
        /// </summary>
        public static string GetBestHostIp()
        {
            string fallbackLan = "127.0.0.1";
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("26.")) return ip; // Radmin VPN virtual LAN range!
                        if (!IPAddress.IsLoopback(ua.Address) && fallbackLan == "127.0.0.1")
                        {
                            fallbackLan = ip;
                        }
                    }
                }
            }
            catch
            {
                // Ignore network interface query failures
            }
            return fallbackLan;
        }
    }
}
