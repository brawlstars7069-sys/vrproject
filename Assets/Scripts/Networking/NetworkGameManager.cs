using System;
using System.Collections;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using MageArena.Audio;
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
        private int _pendingFfaMapIndex = 0;
        private int _pendingDurationSec = 300;
        private int _pendingKillLimit = 15;
        private int _pendingMaxPlayers = 6;
        private ushort _pendingPort = 7777;
        private Coroutine _connectTimeoutRoutine;
        private Coroutine _deferredStartRoutine;
        private bool _isConnectingClient;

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

        /// <summary>
        /// Parses raw user input into a valid IPv4 address & optional port (supports "26.x.x.x", "26.x.x.x:7777", "localhost").
        /// </summary>
        public static bool TryParseEndpointInput(string rawIp, ushort fallbackPort, out string cleanIp, out ushort finalPort)
        {
            finalPort = fallbackPort < 1024 ? (ushort)7777 : fallbackPort;
            string s = string.IsNullOrWhiteSpace(rawIp) ? "127.0.0.1" : rawIp.Trim();

            int colonIdx = s.LastIndexOf(':');
            if (colonIdx > 0 && colonIdx < s.Length - 1)
            {
                string portPart = s.Substring(colonIdx + 1).Trim();
                if (ushort.TryParse(portPart, out ushort parsedPort) && parsedPort >= 1024)
                {
                    finalPort = parsedPort;
                }
                s = s.Substring(0, colonIdx).Trim();
            }

            if (string.Equals(s, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                cleanIp = "127.0.0.1";
                return true;
            }

            if (IPAddress.TryParse(s, out var addr) && addr.AddressFamily == AddressFamily.InterNetwork)
            {
                cleanIp = addr.ToString();
                return true;
            }

            cleanIp = "127.0.0.1";
            return false;
        }

        private static void ApplyReliableRadminTransportConfig(NetworkManager nm, UnityTransport utp)
        {
            if (utp != null)
            {
                // Generous Radmin VPN / LAN tolerances so slower PCs never time out during CTF scene load or spell bursts
                utp.ConnectTimeoutMS = 1500;
                utp.MaxConnectAttempts = 8;
                utp.DisconnectTimeoutMS = 60000;
                utp.HeartbeatTimeoutMS = 500;
                utp.MaxPacketQueueSize = 512;
                utp.MaxPayloadSize = 6144;
            }
            if (nm != null && nm.NetworkConfig != null)
            {
                nm.NetworkConfig.EnableSceneManagement = true;
                nm.NetworkConfig.ConnectionApproval = true;
                nm.NetworkConfig.LoadSceneTimeOut = 120;
            }
        }

        private void CancelPendingRoutines()
        {
            if (_connectTimeoutRoutine != null) { StopCoroutine(_connectTimeoutRoutine); _connectTimeoutRoutine = null; }
            if (_deferredStartRoutine != null) { StopCoroutine(_deferredStartRoutine); _deferredStartRoutine = null; }
            _isConnectingClient = false;
        }

        public bool StartHostLobby(int durationMinutes, int scoreLimit, int maxPlayers, ushort port, GameModeType mode = GameModeType.FreeForAll, int ffaMapIndex = 0)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                OnStatusMessage?.Invoke("Ошибка: NetworkManager не найден на сцене!");
                return false;
            }
            if (lobbyManagerPrefab == null || networkPlayerPrefab == null)
            {
                OnStatusMessage?.Invoke("Ошибка: сетевые префабы не настроены в NetworkGameManager!");
                return false;
            }

            CancelPendingRoutines();

            _pendingMode = mode;
            _pendingFfaMapIndex = Mathf.Clamp(ffaMapIndex, 0, 1);
            _pendingDurationSec = Mathf.Clamp(durationMinutes, 1, 30) * 60;
            _pendingKillLimit = mode == GameModeType.CaptureTheFlag ? Mathf.Clamp(scoreLimit, 1, 20) : Mathf.Clamp(scoreLimit, 1, 100);
            _pendingMaxPlayers = Mathf.Clamp(maxPlayers, 2, 6);
            _pendingPort = port < 1024 ? (ushort)7777 : port;
            GameSettings.LastPort = _pendingPort;

            if (nm.IsListening || nm.ShutdownInProgress)
            {
                if (nm.IsListening) nm.Shutdown();
                OnStatusMessage?.Invoke("Перезапуск сетевой сессии...");
                _deferredStartRoutine = StartCoroutine(DeferredStartHostAfterShutdown());
                return true;
            }

            return StartHostImmediate(nm);
        }

        private IEnumerator DeferredStartHostAfterShutdown()
        {
            var nm = NetworkManager.Singleton;
            float waited = 0f;
            while (nm != null && (nm.IsListening || nm.ShutdownInProgress) && waited < 3.0f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            _deferredStartRoutine = null;
            if (nm != null) StartHostImmediate(nm);
        }

        private bool StartHostImmediate(NetworkManager nm)
        {
            var utp = nm.NetworkConfig.NetworkTransport as UnityTransport;
            ApplyReliableRadminTransportConfig(nm, utp);
            if (utp != null)
            {
                // Official UnityTransport Host config: local connect = 127.0.0.1, server listen = 0.0.0.0 (accepts Radmin 26.x.x.x + LAN + localhost!)
                utp.SetConnectionData("127.0.0.1", _pendingPort, "0.0.0.0");
            }

            nm.ConnectionApprovalCallback -= ApprovalCheck;
            nm.ConnectionApprovalCallback += ApprovalCheck;
            nm.OnClientDisconnectCallback -= HandleDisconnect;
            nm.OnClientDisconnectCallback += HandleDisconnect;

            if (!nm.StartHost())
            {
                OnStatusMessage?.Invoke($"Не удалось создать сервер на порту {_pendingPort}. Возможно, порт занят.");
                return false;
            }

            var lobbyGo = Instantiate(lobbyManagerPrefab);
            var lobby = lobbyGo.GetComponent<LobbyAndMatchManager>();
            lobby.SetNetworkPlayerPrefab(networkPlayerPrefab);
            lobbyGo.GetComponent<NetworkObject>().Spawn();
            lobby.ConfigureLobbyOnServer(_pendingMode, _pendingDurationSec, _pendingKillLimit, _pendingMaxPlayers, GetBestHostIp(), _pendingPort, _pendingFfaMapIndex);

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

            if (!TryParseEndpointInput(ipAddress, port, out string ip, out ushort p))
            {
                OnStatusMessage?.Invoke("Ошибка: неверный IP-адрес! Введите IPv4 из Radmin VPN (например 26.x.x.x).");
                return false;
            }

            CancelPendingRoutines();
            GameSettings.LastJoinIp = ip;
            GameSettings.LastPort = p;

            if (nm.IsListening || nm.ShutdownInProgress)
            {
                if (nm.IsListening) nm.Shutdown();
                OnStatusMessage?.Invoke($"Подключение к {ip}:{p}...");
                _deferredStartRoutine = StartCoroutine(DeferredStartClientAfterShutdown(ip, p));
                return true;
            }

            return StartClientImmediate(nm, ip, p);
        }

        private IEnumerator DeferredStartClientAfterShutdown(string ip, ushort port)
        {
            var nm = NetworkManager.Singleton;
            float waited = 0f;
            while (nm != null && (nm.IsListening || nm.ShutdownInProgress) && waited < 3.0f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            _deferredStartRoutine = null;
            if (nm != null) StartClientImmediate(nm, ip, port);
        }

        private bool StartClientImmediate(NetworkManager nm, string ip, ushort p)
        {
            var utp = nm.NetworkConfig.NetworkTransport as UnityTransport;
            ApplyReliableRadminTransportConfig(nm, utp);
            if (utp != null)
            {
                utp.SetConnectionData(ip, p);
            }

            nm.OnClientConnectedCallback -= HandleConnected;
            nm.OnClientConnectedCallback += HandleConnected;
            nm.OnClientDisconnectCallback -= HandleDisconnect;
            nm.OnClientDisconnectCallback += HandleDisconnect;

            if (!nm.StartClient())
            {
                OnStatusMessage?.Invoke($"Не удалось подключиться к {ip}:{p}");
                return false;
            }

            _isConnectingClient = true;
            _connectTimeoutRoutine = StartCoroutine(ClientConnectTimeoutWatchdog(ip, p));
            OnStatusMessage?.Invoke($"Подключение к {ip}:{p}...");
            return true;
        }

        private IEnumerator ClientConnectTimeoutWatchdog(string ip, ushort port)
        {
            yield return new WaitForSecondsRealtime(12.5f);
            _connectTimeoutRoutine = null;
            if (!_isConnectingClient) yield break;

            _isConnectingClient = false;
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && !nm.IsConnectedClient)
            {
                nm.Shutdown();
                OnStatusMessage?.Invoke($"Ошибка: нет ответа от {ip}:{port}. Проверьте Radmin VPN, порт и брандмауэр Windows.");
            }
        }

        public void LeaveSessionAndReturnToMenu(string message = null)
        {
            CancelPendingRoutines();
            LastDisconnectMessage = message;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            string activeScene = SceneManager.GetActiveScene().name;
            bool alreadyInMenu = activeScene == "AlchemyMenuScene" || activeScene == "MainMenuScene" || activeScene == "MainMenu";
            if (!alreadyInMenu)
            {
                GameMusicPlayer.StopMusic();
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                NetworkManager.Singleton.Shutdown();
            }

            if (LobbyAndMatchManager.Instance != null)
            {
                Destroy(LobbyAndMatchManager.Instance.gameObject);
            }

            OnSessionEnded?.Invoke();

            if (!alreadyInMenu)
            {
                SceneManager.LoadScene("AlchemyMenuScene");
            }
            else if (!StartupIntroController.IsIntroActive)
            {
                GameMusicPlayer.PlayMainMenuMusic();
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
                _isConnectingClient = false;
                if (_connectTimeoutRoutine != null) { StopCoroutine(_connectTimeoutRoutine); _connectTimeoutRoutine = null; }
                OnStatusMessage?.Invoke("Подключено к лобби!");
            }
        }

        private void HandleDisconnect(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;

            if (!nm.IsHost && clientId == nm.LocalClientId)
            {
                bool wasConnecting = _isConnectingClient;
                CancelPendingRoutines();
                string reason = string.IsNullOrEmpty(nm.DisconnectReason)
                    ? (wasConnecting ? "Ошибка: не удалось подключиться к хосту." : "Соединение с хостом потеряно.")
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
