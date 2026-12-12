using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using MageArena.Multiplayer;

namespace MageArena.UI
{
    /// <summary>
    /// Semi-transparent Main Menu overlays for:
    /// 1) Server Browser / Create Lobby (Match Duration, Kill Limit, Max Players, Host Port) & Join by IP:Port
    /// 2) Lobby Roster Window (connected players, [HOST] tag, Ready toggle, Host Start Match button)
    /// </summary>
    public class MultiplayerMenuUI : MonoBehaviour
    {
        private static readonly int[] DurationOptionsMin = { 3, 5, 7, 10, 15 };
        private static readonly int[] KillLimitOptions = { 5, 10, 15, 20, 30 };

        private int _durationIndex = 1; // 5 min
        private int _killLimitIndex = 2; // 15 kills
        private int _maxPlayers = 6;

        private Canvas _canvas;
        private GameObject _backdrop;
        private RectTransform _serverSelectCard;
        private RectTransform _lobbyCard;

        // Server Select controls
        private Text _durationValText;
        private Text _killLimitValText;
        private Text _maxPlayersValText;
        private InputField _hostPortInput;
        private InputField _joinIpInput;
        private InputField _joinPortInput;
        private Text _statusText;

        // Lobby controls
        private Text _lobbyInfoText;
        private Text _lobbyAddressText;
        private readonly List<LobbyRowWidgets> _rows = new List<LobbyRowWidgets>();
        private Button _readyButton;
        private Text _readyButtonLabel;
        private Button _startMatchButton;
        private Text _startHintText;

        private LobbyAndMatchManager _boundLobby;
        private bool _wasInLobby;

        private struct LobbyRowWidgets
        {
            public GameObject Root;
            public Image Bg;
            public Text NameText;
            public Text RoleText;
            public Text ReadyText;
        }

        public bool IsAnyWindowOpen =>
            (_serverSelectCard != null && _serverSelectCard.gameObject.activeSelf) ||
            (_lobbyCard != null && _lobbyCard.gameObject.activeSelf);

        public void Initialize(Canvas parentCanvas)
        {
            _canvas = parentCanvas;
            BuildOverlays();

            if (!string.IsNullOrEmpty(NetworkGameManager.LastDisconnectMessage))
            {
                OpenServerSelect();
                SetStatus(NetworkGameManager.LastDisconnectMessage, isError: true);
                NetworkGameManager.LastDisconnectMessage = null;
            }
            else
            {
                CloseAll();
            }

            if (NetworkGameManager.Instance != null)
            {
                NetworkGameManager.Instance.OnStatusMessage += HandleStatus;
                NetworkGameManager.Instance.OnSessionEnded += HandleSessionEnded;
            }
        }

        private void OnDestroy()
        {
            UnbindLobby();
            if (NetworkGameManager.Instance != null)
            {
                NetworkGameManager.Instance.OnStatusMessage -= HandleStatus;
                NetworkGameManager.Instance.OnSessionEnded -= HandleSessionEnded;
            }
        }

        private void Update()
        {
            var lobby = LobbyAndMatchManager.Instance;
            if (lobby != null && lobby.IsSpawned && lobby.Phase.Value == MatchPhase.Lobby)
            {
                if (_boundLobby != lobby)
                {
                    BindLobby(lobby);
                }
                if (!_wasInLobby)
                {
                    _wasInLobby = true;
                    ShowLobbyWindow();
                    RefreshLobbyUI();
                }
            }
            else if (_wasInLobby)
            {
                _wasInLobby = false;
                UnbindLobby();
                if (_lobbyCard != null && _lobbyCard.gameObject.activeSelf)
                {
                    CloseAll();
                }
            }

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (_serverSelectCard != null && _serverSelectCard.gameObject.activeSelf)
                {
                    CloseAll();
                }
            }
        }

        public void OpenServerSelect()
        {
            if (_backdrop != null) _backdrop.SetActive(true);
            if (_serverSelectCard != null) _serverSelectCard.gameObject.SetActive(true);
            if (_lobbyCard != null) _lobbyCard.gameObject.SetActive(false);
            if (_joinIpInput != null) _joinIpInput.text = GameSettings.LastJoinIp;
            if (_joinPortInput != null) _joinPortInput.text = GameSettings.LastPort.ToString();
            if (_hostPortInput != null) _hostPortInput.text = GameSettings.LastPort.ToString();
            SetStatus($"Ваш IP (Radmin / LAN): {NetworkGameManager.GetBestHostIp()}", isError: false);
        }

        public void ShowLobbyWindow()
        {
            if (_backdrop != null) _backdrop.SetActive(true);
            if (_serverSelectCard != null) _serverSelectCard.gameObject.SetActive(false);
            if (_lobbyCard != null) _lobbyCard.gameObject.SetActive(true);
            RefreshLobbyUI();
        }

        public void CloseAll()
        {
            if (_backdrop != null) _backdrop.SetActive(false);
            if (_serverSelectCard != null) _serverSelectCard.gameObject.SetActive(false);
            if (_lobbyCard != null) _lobbyCard.gameObject.SetActive(false);
        }

        private void BindLobby(LobbyAndMatchManager lobby)
        {
            UnbindLobby();
            _boundLobby = lobby;
            _boundLobby.OnRosterChanged += RefreshLobbyUI;
            _boundLobby.OnMatchStateChanged += RefreshLobbyUI;
        }

        private void UnbindLobby()
        {
            if (_boundLobby != null)
            {
                _boundLobby.OnRosterChanged -= RefreshLobbyUI;
                _boundLobby.OnMatchStateChanged -= RefreshLobbyUI;
                _boundLobby = null;
            }
        }

        private void HandleStatus(string msg)
        {
            bool err = msg.Contains("Ошибка") || msg.Contains("Не удалось") || msg.Contains("потеряно");
            SetStatus(msg, err);
        }

        private void HandleSessionEnded()
        {
            _wasInLobby = false;
            UnbindLobby();
            if (!string.IsNullOrEmpty(NetworkGameManager.LastDisconnectMessage))
            {
                OpenServerSelect();
                SetStatus(NetworkGameManager.LastDisconnectMessage, isError: true);
                NetworkGameManager.LastDisconnectMessage = null;
            }
            else
            {
                CloseAll();
            }
        }

        private void SetStatus(string msg, bool isError)
        {
            if (_statusText == null) return;
            _statusText.text = msg;
            _statusText.color = isError ? new Color(1f, 0.45f, 0.42f, 1f) : MenuUiFactory.AccentArcane;
        }

        private void OnCreateLobbyClicked()
        {
            ushort port = ParsePort(_hostPortInput != null ? _hostPortInput.text : "7777");
            int minutes = DurationOptionsMin[_durationIndex];
            int kills = KillLimitOptions[_killLimitIndex];
            if (NetworkGameManager.Instance != null)
            {
                NetworkGameManager.Instance.StartHostLobby(minutes, kills, _maxPlayers, port);
            }
            else
            {
                SetStatus("Ошибка: NetworkGameManager отсутствует на сцене!", isError: true);
            }
        }

        private void OnJoinServerClicked()
        {
            string ip = _joinIpInput != null ? _joinIpInput.text.Trim() : "127.0.0.1";
            ushort port = ParsePort(_joinPortInput != null ? _joinPortInput.text : "7777");
            if (NetworkGameManager.Instance != null)
            {
                NetworkGameManager.Instance.StartClientJoin(ip, port);
            }
            else
            {
                SetStatus("Ошибка: NetworkGameManager отсутствует на сцене!", isError: true);
            }
        }

        private static ushort ParsePort(string raw)
        {
            if (ushort.TryParse(raw, out ushort p) && p >= 1024) return p;
            return GameSettings.DefaultPort;
        }

        private void RefreshLobbyUI()
        {
            var lobby = LobbyAndMatchManager.Instance;
            if (lobby == null || !lobby.IsSpawned || lobby.Players == null) return;

            int mins = Mathf.Max(1, lobby.MatchDurationSeconds.Value / 60);
            _lobbyInfoText.text = $"Режим: Каждый сам за себя   |   Время: {mins} мин   |   До {lobby.KillLimit.Value} убийств   |   Игроки: {lobby.Players.Count}/{lobby.MaxPlayers.Value}";
            _lobbyAddressText.text = $"Адрес сервера (Radmin / LAN):  {lobby.HostIpDisplay.Value} : {lobby.HostPort.Value}";

            ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            bool localReady = false;

            for (int i = 0; i < _rows.Count; i++)
            {
                if (i < lobby.Players.Count)
                {
                    var p = lobby.Players[i];
                    _rows[i].Root.SetActive(true);
                    bool isLocal = p.ClientId == localId;
                    if (isLocal) localReady = p.IsReady;

                    _rows[i].Bg.color = isLocal
                        ? new Color(0.14f, 0.22f, 0.34f, 0.78f)
                        : new Color(0.08f, 0.11f, 0.17f, 0.68f);
                    _rows[i].NameText.text = isLocal ? $"{p.PlayerName} (Вы)" : p.PlayerName.ToString();
                    _rows[i].RoleText.text = p.IsHost ? "[ХОСТ]" : "";
                    _rows[i].ReadyText.text = p.IsReady ? "ГОТОВ" : "НЕ ГОТОВ";
                    _rows[i].ReadyText.color = p.IsReady
                        ? new Color(0.38f, 0.92f, 0.52f, 1f)
                        : MenuUiFactory.TextMuted;
                }
                else
                {
                    _rows[i].Root.SetActive(false);
                }
            }

            if (_readyButtonLabel != null)
            {
                _readyButtonLabel.text = localReady ? "Отменить готовность" : "Готов";
            }

            bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
            if (_startMatchButton != null)
            {
                _startMatchButton.gameObject.SetActive(isHost);
                bool allReady = lobby.AreAllPlayersReady();
                _startMatchButton.interactable = allReady;
                if (_startHintText != null)
                {
                    _startHintText.text = !isHost
                        ? "Ожидание запуска матча хостом..."
                        : (allReady ? "Все игроки готовы — можно запускать матч!" : "Чтобы запустить матч, все игроки должны нажать «Готов».");
                }
            }
        }

        private void BuildOverlays()
        {
            // Shared dark semi-transparent backdrop
            _backdrop = new GameObject("MultiplayerBackdrop", typeof(RectTransform), typeof(Image));
            _backdrop.transform.SetParent(_canvas.transform, false);
            var bdRt = _backdrop.GetComponent<RectTransform>();
            bdRt.anchorMin = Vector2.zero;
            bdRt.anchorMax = Vector2.one;
            bdRt.offsetMin = Vector2.zero;
            bdRt.offsetMax = Vector2.zero;
            _backdrop.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.06f, 0.56f);

            BuildServerSelectWindow();
            BuildLobbyWindow();
        }

        private void BuildServerSelectWindow()
        {
            _serverSelectCard = MenuUiFactory.CreatePanel(_canvas.transform, "ServerSelectPanel", new Color(0.055f, 0.072f, 0.115f, 0.86f), withBorder: true);
            _serverSelectCard.anchorMin = new Vector2(0.5f, 0.5f);
            _serverSelectCard.anchorMax = new Vector2(0.5f, 0.5f);
            _serverSelectCard.pivot = new Vector2(0.5f, 0.5f);
            _serverSelectCard.sizeDelta = new Vector2(880f, 560f);

            var rootVlg = _serverSelectCard.gameObject.AddComponent<VerticalLayoutGroup>();
            rootVlg.padding = new RectOffset(32, 32, 26, 24);
            rootVlg.spacing = 14f;
            rootVlg.childControlWidth = true;
            rootVlg.childControlHeight = false;
            rootVlg.childForceExpandWidth = true;

            var title = MenuUiFactory.CreateText(_serverSelectCard, "Title", "СЕТЕВАЯ ИГРА  (RADMIN VPN / LAN)", 26, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.sizeDelta = new Vector2(0f, 36f);
            MenuUiFactory.CreateDivider(_serverSelectCard, "Div", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.35f), 2f);

            // Two columns: Left = Create Lobby, Right = Join by IP:Port
            var cols = new GameObject("Columns", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            cols.transform.SetParent(_serverSelectCard, false);
            cols.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 365f);
            var hlg = cols.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 24f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            // --- LEFT COLUMN: CREATE LOBBY ---
            var hostBox = MenuUiFactory.CreatePanel(cols.transform, "HostColumn", new Color(0.08f, 0.11f, 0.17f, 0.72f), true);
            var hostVlg = hostBox.gameObject.AddComponent<VerticalLayoutGroup>();
            hostVlg.padding = new RectOffset(20, 20, 16, 16);
            hostVlg.spacing = 11f;
            hostVlg.childControlWidth = true;
            hostVlg.childControlHeight = false;
            hostVlg.childForceExpandWidth = true;

            var hTitle = MenuUiFactory.CreateText(hostBox, "HTitle", "СОЗДАТЬ ЛОББИ", 20, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            hTitle.rectTransform.sizeDelta = new Vector2(0f, 28f);

            CreateStepperRow(hostBox, "Время матча:", () => $"{DurationOptionsMin[_durationIndex]} мин",
                () => { _durationIndex = (_durationIndex + DurationOptionsMin.Length - 1) % DurationOptionsMin.Length; _durationValText.text = $"{DurationOptionsMin[_durationIndex]} мин"; },
                () => { _durationIndex = (_durationIndex + 1) % DurationOptionsMin.Length; _durationValText.text = $"{DurationOptionsMin[_durationIndex]} мин"; },
                out _durationValText);

            CreateStepperRow(hostBox, "Убийств для победы:", () => $"{KillLimitOptions[_killLimitIndex]}",
                () => { _killLimitIndex = (_killLimitIndex + KillLimitOptions.Length - 1) % KillLimitOptions.Length; _killLimitValText.text = $"{KillLimitOptions[_killLimitIndex]}"; },
                () => { _killLimitIndex = (_killLimitIndex + 1) % KillLimitOptions.Length; _killLimitValText.text = $"{KillLimitOptions[_killLimitIndex]}"; },
                out _killLimitValText);

            CreateStepperRow(hostBox, "Макс. игроков:", () => $"{_maxPlayers}",
                () => { _maxPlayers = Mathf.Max(2, _maxPlayers - 1); _maxPlayersValText.text = $"{_maxPlayers}"; },
                () => { _maxPlayers = Mathf.Min(6, _maxPlayers + 1); _maxPlayersValText.text = $"{_maxPlayers}"; },
                out _maxPlayersValText);

            var hpLbl = MenuUiFactory.CreateText(hostBox, "HPortLbl", "Порт сервера (по умолчанию 7777):", 16, MenuUiFactory.TextMuted);
            hpLbl.rectTransform.sizeDelta = new Vector2(0f, 22f);
            _hostPortInput = MenuUiFactory.CreateInputField(hostBox, "HostPortInput", "7777", GameSettings.LastPort.ToString(), 5, InputField.ContentType.IntegerNumber);

            var createBtn = MenuUiFactory.CreateCompactButton(hostBox, "CreateLobbyBtn", "Создать лобби", primary: true);
            createBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 50f);
            createBtn.onClick.AddListener(OnCreateLobbyClicked);

            // --- RIGHT COLUMN: JOIN SERVER ---
            var joinBox = MenuUiFactory.CreatePanel(cols.transform, "JoinColumn", new Color(0.08f, 0.11f, 0.17f, 0.72f), true);
            var joinVlg = joinBox.gameObject.AddComponent<VerticalLayoutGroup>();
            joinVlg.padding = new RectOffset(20, 20, 16, 16);
            joinVlg.spacing = 12f;
            joinVlg.childControlWidth = true;
            joinVlg.childControlHeight = false;
            joinVlg.childForceExpandWidth = true;

            var jTitle = MenuUiFactory.CreateText(joinBox, "JTitle", "ПОДКЛЮЧИТЬСЯ К СЕРВЕРУ", 20, MenuUiFactory.AccentArcane, TextAnchor.MiddleLeft, FontStyle.Bold);
            jTitle.rectTransform.sizeDelta = new Vector2(0f, 28f);

            var ipLbl = MenuUiFactory.CreateText(joinBox, "IpLbl", "IP-адрес хоста из Radmin VPN (26.x.x.x):", 16, MenuUiFactory.TextMuted);
            ipLbl.rectTransform.sizeDelta = new Vector2(0f, 22f);
            _joinIpInput = MenuUiFactory.CreateInputField(joinBox, "JoinIpInput", "26.x.x.x или 127.0.0.1", GameSettings.LastJoinIp, 32);

            var jpLbl = MenuUiFactory.CreateText(joinBox, "PortLbl", "Порт сервера:", 16, MenuUiFactory.TextMuted);
            jpLbl.rectTransform.sizeDelta = new Vector2(0f, 22f);
            _joinPortInput = MenuUiFactory.CreateInputField(joinBox, "JoinPortInput", "7777", GameSettings.LastPort.ToString(), 5, InputField.ContentType.IntegerNumber);

            var hint = MenuUiFactory.CreateText(joinBox, "RadminHint", "Для игры с друзьями все должны быть\nв одной сети Radmin VPN.", 15, new Color(0.62f, 0.70f, 0.82f, 0.85f));
            hint.rectTransform.sizeDelta = new Vector2(0f, 52f);

            var joinBtn = MenuUiFactory.CreateCompactButton(joinBox, "JoinServerBtn", "Подключиться", primary: true);
            joinBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 50f);
            joinBtn.onClick.AddListener(OnJoinServerClicked);

            // Bottom status + Close row
            var footer = new GameObject("Footer", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            footer.transform.SetParent(_serverSelectCard, false);
            footer.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 46f);
            var fhlg = footer.GetComponent<HorizontalLayoutGroup>();
            fhlg.spacing = 16f;
            fhlg.childControlWidth = true;
            fhlg.childControlHeight = true;
            fhlg.childForceExpandWidth = false;

            _statusText = MenuUiFactory.CreateText(footer.transform, "StatusText", "", 16, MenuUiFactory.AccentArcane, TextAnchor.MiddleLeft);
            var stLe = _statusText.gameObject.AddComponent<LayoutElement>();
            stLe.flexibleWidth = 1f;

            var closeBtn = MenuUiFactory.CreateCompactButton(footer.transform, "CloseBtn", "Назад", primary: false);
            var cLe = closeBtn.gameObject.AddComponent<LayoutElement>();
            cLe.preferredWidth = 160f;
            closeBtn.onClick.AddListener(CloseAll);
        }

        private void CreateStepperRow(Transform parent, string label, System.Func<string> getVal, System.Action onDec, System.Action onInc, out Text valText)
        {
            var row = new GameObject("StepRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(parent, false);
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 38f);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            var lbl = MenuUiFactory.CreateText(row.transform, "Label", label, 17, MenuUiFactory.TextPrimary);
            var lLe = lbl.gameObject.AddComponent<LayoutElement>();
            lLe.flexibleWidth = 1f;

            var decBtn = MenuUiFactory.CreateCompactButton(row.transform, "Dec", "−", false);
            decBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 40f;
            decBtn.onClick.AddListener(() => onDec());

            valText = MenuUiFactory.CreateText(row.transform, "Value", getVal(), 18, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            valText.gameObject.AddComponent<LayoutElement>().preferredWidth = 82f;

            var incBtn = MenuUiFactory.CreateCompactButton(row.transform, "Inc", "+", false);
            incBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 40f;
            incBtn.onClick.AddListener(() => onInc());
        }

        private void BuildLobbyWindow()
        {
            _lobbyCard = MenuUiFactory.CreatePanel(_canvas.transform, "LobbyPanel", new Color(0.055f, 0.072f, 0.115f, 0.88f), withBorder: true);
            _lobbyCard.anchorMin = new Vector2(0.5f, 0.5f);
            _lobbyCard.anchorMax = new Vector2(0.5f, 0.5f);
            _lobbyCard.pivot = new Vector2(0.5f, 0.5f);
            _lobbyCard.sizeDelta = new Vector2(780f, 580f);

            var vlg = _lobbyCard.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 24, 24);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var title = MenuUiFactory.CreateText(_lobbyCard, "Title", "ЛОББИ МАТЧА", 28, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.sizeDelta = new Vector2(0f, 36f);

            _lobbyInfoText = MenuUiFactory.CreateText(_lobbyCard, "Info", "Режим: Каждый сам за себя", 17, MenuUiFactory.TextPrimary);
            _lobbyInfoText.rectTransform.sizeDelta = new Vector2(0f, 24f);

            _lobbyAddressText = MenuUiFactory.CreateText(_lobbyCard, "Addr", "Адрес сервера: 127.0.0.1 : 7777", 16, MenuUiFactory.AccentArcane, TextAnchor.MiddleLeft, FontStyle.Bold);
            _lobbyAddressText.rectTransform.sizeDelta = new Vector2(0f, 24f);

            MenuUiFactory.CreateDivider(_lobbyCard, "Div", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.35f), 2f);

            // Player roster container (6 slots)
            var listBox = new GameObject("PlayerList", typeof(RectTransform), typeof(VerticalLayoutGroup));
            listBox.transform.SetParent(_lobbyCard, false);
            listBox.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 300f);
            var listVlg = listBox.GetComponent<VerticalLayoutGroup>();
            listVlg.spacing = 8f;
            listVlg.childControlWidth = true;
            listVlg.childControlHeight = false;
            listVlg.childForceExpandWidth = true;

            _rows.Clear();
            for (int i = 0; i < 6; i++)
            {
                var rowPanel = MenuUiFactory.CreatePanel(listBox.transform, $"PlayerRow_{i}", new Color(0.08f, 0.11f, 0.17f, 0.70f), true);
                rowPanel.sizeDelta = new Vector2(0f, 42f);
                var rHlg = rowPanel.gameObject.AddComponent<HorizontalLayoutGroup>();
                rHlg.padding = new RectOffset(16, 16, 4, 4);
                rHlg.spacing = 12f;
                rHlg.childControlWidth = true;
                rHlg.childControlHeight = true;
                rHlg.childForceExpandWidth = false;

                var nameTxt = MenuUiFactory.CreateText(rowPanel, "Name", "", 19, MenuUiFactory.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
                nameTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

                var roleTxt = MenuUiFactory.CreateText(rowPanel, "Role", "", 16, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
                roleTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 110f;

                var readyTxt = MenuUiFactory.CreateText(rowPanel, "Ready", "", 17, MenuUiFactory.TextMuted, TextAnchor.MiddleRight, FontStyle.Bold);
                readyTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 130f;

                rowPanel.gameObject.SetActive(false);
                _rows.Add(new LobbyRowWidgets
                {
                    Root = rowPanel.gameObject,
                    Bg = rowPanel.GetComponent<Image>(),
                    NameText = nameTxt,
                    RoleText = roleTxt,
                    ReadyText = readyTxt
                });
            }

            _startHintText = MenuUiFactory.CreateText(_lobbyCard, "StartHint", "", 15, MenuUiFactory.TextMuted, TextAnchor.MiddleCenter);
            _startHintText.rectTransform.sizeDelta = new Vector2(0f, 24f);

            // Bottom Action Row: Ready | Start Match (Host) | Leave Lobby
            var btnRow = new GameObject("LobbyButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRow.transform.SetParent(_lobbyCard, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 52f);
            var bHlg = btnRow.GetComponent<HorizontalLayoutGroup>();
            bHlg.spacing = 14f;
            bHlg.childControlWidth = true;
            bHlg.childControlHeight = true;
            bHlg.childForceExpandWidth = true;

            _readyButton = MenuUiFactory.CreateCompactButton(btnRow.transform, "ReadyBtn", "Готов", primary: false);
            _readyButtonLabel = _readyButton.GetComponentInChildren<Text>();
            _readyButton.onClick.AddListener(() => LobbyAndMatchManager.Instance?.ToggleReadyServerRpc());

            _startMatchButton = MenuUiFactory.CreateCompactButton(btnRow.transform, "StartMatchBtn", "Запустить матч", primary: true);
            _startMatchButton.onClick.AddListener(() => LobbyAndMatchManager.Instance?.StartMatchServerRpc());

            var leaveBtn = MenuUiFactory.CreateCompactButton(btnRow.transform, "LeaveLobbyBtn", "Выйти", primary: false);
            leaveBtn.onClick.AddListener(() => NetworkGameManager.Instance?.LeaveSessionAndReturnToMenu());
        }
    }
}
