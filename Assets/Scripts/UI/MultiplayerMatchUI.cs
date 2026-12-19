using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using MageArena.Audio;
using MageArena.Multiplayer;
using MageArena.World;
using UnityEngine.SceneManagement;

namespace MageArena.UI
{
    /// <summary>
    /// In-match HUD overlay for BOTH FFA and Capture The Flag (multiplayer + offline solo CTF testing):
    /// - Top-center match timer + FFA leader OR CTF Red vs Blue flag score & live flag status badges
    /// - [F] Flag interaction prompt & CTF event announcements
    /// - Respawn countdown banner when local player is dead (shows exact CTF escalating/reset timer!)
    /// - Hold TAB scoreboard: Player Name (with team color & [ХОСТ]), K / D / A, and Ping (ms)
    /// - Match Over screen with winner announcement, final table, and return button
    /// </summary>
    public class MultiplayerMatchUI : MonoBehaviour
    {
        private Canvas _canvas;
        private Text _timerText;
        private Text _leaderText;
        private Text _sbTitleText;

        private GameObject _respawnBanner;
        private Text _respawnText;

        private GameObject _ctfPromptBanner;
        private Text _ctfPromptText;
        private GameObject _ctfAnnouncementBanner;
        private Text _ctfAnnouncementText;

        private RectTransform _scoreboardPanel;
        private Text _headerScoreText;
        private readonly List<ScoreRow> _scoreRows = new List<ScoreRow>();

        private GameObject _matchOverRoot;
        private Text _winnerText;
        private Text _matchOverSubText;

        private readonly List<NetworkPlayerData> _sortedBuffer = new List<NetworkPlayerData>(8);
        private float _refreshTimer;
        private bool _isNetworkSession;
        private bool _soloMatchOverShown;

        private struct ScoreRow
        {
            public GameObject Root;
            public Image Bg;
            public Text NameText;
            public Text ScoreText;
            public Text KillsText;
            public Text DeathsText;
            public Text AssistsText;
            public Text PingText;
        }

        private void Awake()
        {
            _isNetworkSession = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            bool hasCtf = FindAnyObjectByType<CtfFlagManager>() != null;
            bool hasKoth = FindAnyObjectByType<ClubKothZone>() != null;
            if (!_isNetworkSession && !hasCtf && !hasKoth)
            {
                enabled = false;
                return;
            }

            MenuUiFactory.EnsureEventSystem();
            BuildUI();
        }

        private void Update()
        {
            var ctf = CtfFlagManager.Instance;
            var koth = ClubKothZone.Instance;
            UpdateCtfPromptsAndAnnouncements(ctf);

            var lobby = LobbyAndMatchManager.Instance;
            if (!_isNetworkSession || lobby == null || !lobby.IsSpawned)
            {
                // Solo CTF HUD mode
                if (ctf != null)
                {
                    if (_timerText != null)
                    {
                        _timerText.text = $"КРАСНЫЕ  {ctf.SoloRedScore}  —  {ctf.SoloBlueScore}  СИНИЕ";
                    }
                    if (_leaderText != null)
                    {
                        _leaderText.text = $"Красный: {FormatFlagState(ctf.RedState)}   |   Синий: {FormatFlagState(ctf.BlueState)}   |   [F] Флаг";
                    }
                    return;
                }

                // Solo King of the Hill HUD mode ("Хижина Кобейна")
                if (koth != null)
                {
                    UpdateSoloKothUi(koth);
                }
                return;
            }

            bool isCtf = lobby.GameMode.Value == GameModeType.CaptureTheFlag;
            bool isKoth = lobby.GameMode.Value == GameModeType.KingOfTheHill;
            bool isMatchOver = lobby.Phase.Value == MatchPhase.MatchOver;
            bool tabHeld = Keyboard.current != null && Keyboard.current.tabKey.isPressed;

            SetScoreColumnVisible(isKoth);

            if (_scoreboardPanel != null)
            {
                _scoreboardPanel.gameObject.SetActive(tabHeld || isMatchOver);
            }

            if (_sbTitleText != null)
            {
                _sbTitleText.text = isCtf
                    ? $"ЗАХВАТ ФЛАГА  —  КРАСНЫЕ {lobby.RedScore.Value} : {lobby.BlueScore.Value} СИНИЕ"
                    : (isKoth
                        ? "ЦАРЬ ГОРЫ  —  ХИЖИНА КОБЕЙНА"
                        : "ТАБЛИЦА ИГРОКОВ  —  КАЖДЫЙ САМ ЗА СЕБЯ");
            }

            if (_matchOverRoot != null && _matchOverRoot.activeSelf != isMatchOver)
            {
                _matchOverRoot.SetActive(isMatchOver);
                if (isMatchOver)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    _winnerText.text = $"ПОБЕДИТЕЛЬ: {lobby.WinnerName.Value}";
                    _matchOverSubText.text = isCtf
                        ? $"Матч завершён  |  Счёт: Красные {lobby.RedScore.Value} : {lobby.BlueScore.Value} Синие (до {lobby.KillLimit.Value})"
                        : (isKoth
                            ? "Матч завершён  |  Хижина Кобейна — Царь горы"
                            : $"Матч завершён  |  Лимит убийств: {lobby.KillLimit.Value}");
                    GameMusicPlayer.PlayMatchOverMusic();
                }
            }

            // Update top match timer / CTF score
            float rem = Mathf.Max(0f, lobby.MatchTimeRemaining.Value);
            int mins = Mathf.FloorToInt(rem / 60f);
            int secs = Mathf.FloorToInt(rem % 60f);
            if (_timerText != null)
            {
                _timerText.text = isCtf
                    ? $"КРАСНЫЕ {lobby.RedScore.Value}   •   {mins:00}:{secs:00}   •   {lobby.BlueScore.Value} СИНИЕ"
                    : $"{mins:00}:{secs:00}";
            }

            if (isCtf && _leaderText != null && ctf != null)
            {
                _leaderText.text = $"Красный: {FormatFlagState(ctf.RedState)}   |   Синий: {FormatFlagState(ctf.BlueState)}   |   До {lobby.KillLimit.Value} фл.   |   [TAB] Счёт";
            }

            // Respawn banner for local player
            UpdateLocalRespawnBanner();

            // Refresh scoreboard & leader text at 4 Hz (or immediately while Tab is held)
            _refreshTimer += Time.deltaTime;
            if (_refreshTimer >= 0.25f || tabHeld || isMatchOver)
            {
                _refreshTimer = 0f;
                RefreshScoreboard(lobby, isCtf, isKoth, koth);
            }
        }

        private void UpdateSoloKothUi(ClubKothZone koth)
        {
            SetScoreColumnVisible(true);
            float rem = Mathf.Max(0f, koth.SoloTimeRemaining);
            int mins = Mathf.FloorToInt(rem / 60f);
            int secs = Mathf.FloorToInt(rem % 60f);
            float rate = koth.GetLocalPlayerCurrentRate();
            string zoneTag = FormatKothRateBadge(rate);

            if (_timerText != null) _timerText.text = $"{mins:00}:{secs:00}";
            if (_leaderText != null)
            {
                _leaderText.text = $"Очки: {koth.SoloScore}   |   {zoneTag}   |   [TAB] Счёт";
            }

            bool isOver = koth.IsSoloMatchOver;
            bool tabHeld = Keyboard.current != null && Keyboard.current.tabKey.isPressed;
            if (_scoreboardPanel != null) _scoreboardPanel.gameObject.SetActive(tabHeld || isOver);
            if (_sbTitleText != null) _sbTitleText.text = "ЦАРЬ ГОРЫ  —  ХИЖИНА КОБЕЙНА";

            if (_scoreRows.Count > 0)
            {
                var row = _scoreRows[0];
                row.Root.SetActive(true);
                row.Bg.color = new Color(0.24f, 0.17f, 0.12f, 0.88f);
                string djTag = ClubAudioSystem.Instance != null && ClubAudioSystem.Instance.IsLocalPlayerActiveDj() ? "[DJ] " : "";
                row.NameText.text = $"{djTag}{GameSettings.PlayerName}";
                if (row.ScoreText != null) row.ScoreText.text = koth.SoloScore.ToString();
                row.KillsText.text = "0";
                row.DeathsText.text = "0";
                row.AssistsText.text = "0";
                row.PingText.text = "СОЛО";
                row.PingText.color = MenuUiFactory.AccentGold;
                for (int i = 1; i < _scoreRows.Count; i++) _scoreRows[i].Root.SetActive(false);
            }

            if (isOver && !_soloMatchOverShown)
            {
                _soloMatchOverShown = true;
                if (_matchOverRoot != null) _matchOverRoot.SetActive(true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (_winnerText != null) _winnerText.text = $"ИТОГ: {koth.SoloScore} ОЧКОВ";
                if (_matchOverSubText != null) _matchOverSubText.text = "Матч завершён  |  Хижина Кобейна — Царь горы";
                GameMusicPlayer.PlayMatchOverMusic();
            }
        }

        private static string FormatKothRateBadge(float rate)
        {
            if (rate >= 1.9f) return "ЗА ПУЛЬТОМ (+2/с)";
            if (rate >= 0.9f) return "В КЛУБЕ (+1/с)";
            return "Вне клуба";
        }

        private void SetScoreColumnVisible(bool visible)
        {
            if (_headerScoreText != null && _headerScoreText.gameObject.activeSelf != visible)
                _headerScoreText.gameObject.SetActive(visible);
            for (int i = 0; i < _scoreRows.Count; i++)
            {
                if (_scoreRows[i].ScoreText != null && _scoreRows[i].ScoreText.gameObject.activeSelf != visible)
                    _scoreRows[i].ScoreText.gameObject.SetActive(visible);
            }
        }

        private void UpdateCtfPromptsAndAnnouncements(CtfFlagManager ctf)
        {
            if (_ctfPromptBanner != null)
            {
                bool showPrompt = ctf != null && !string.IsNullOrEmpty(ctf.CurrentPromptText);
                _ctfPromptBanner.SetActive(showPrompt);
                if (showPrompt && _ctfPromptText != null) _ctfPromptText.text = ctf.CurrentPromptText;
            }

            if (_ctfAnnouncementBanner != null)
            {
                bool showAnn = ctf != null && !string.IsNullOrEmpty(ctf.LastAnnouncement) && ctf.AnnouncementTimer > 0f;
                _ctfAnnouncementBanner.SetActive(showAnn);
                if (showAnn && _ctfAnnouncementText != null)
                {
                    _ctfAnnouncementText.text = ctf.LastAnnouncement;
                    _ctfAnnouncementText.color = ctf.LastAnnouncementColor;
                }
            }
        }

        private static string FormatFlagState(FlagState st)
        {
            switch (st)
            {
                case FlagState.Carried: return "УКРАДЕН!";
                case FlagState.Dropped: return "Сброшен";
                default: return "На базе";
            }
        }

        private void UpdateLocalRespawnBanner()
        {
            if (_respawnBanner == null || NetworkManager.Singleton == null) return;
            var localObj = NetworkManager.Singleton.LocalClient?.PlayerObject;
            var netPlayer = localObj != null ? localObj.GetComponent<NetworkPlayerController>() : null;
            bool show = netPlayer != null && netPlayer.IsDead.Value &&
                        (LobbyAndMatchManager.Instance == null || LobbyAndMatchManager.Instance.Phase.Value == MatchPhase.Playing);

            _respawnBanner.SetActive(show);
            if (show && _respawnText != null)
            {
                int sec = Mathf.CeilToInt(netPlayer.RespawnCountdown.Value);
                _respawnText.text = $"ВЫ ПОГИБЛИ  —  ВОЗРОЖДЕНИЕ ЧЕРЕЗ {Mathf.Max(1, sec)} С...";
            }
        }

        private void RefreshScoreboard(LobbyAndMatchManager lobby, bool isCtf, bool isKoth, ClubKothZone koth)
        {
            if (lobby.Players == null) return;
            _sortedBuffer.Clear();
            for (int i = 0; i < lobby.Players.Count; i++)
            {
                _sortedBuffer.Add(lobby.Players[i]);
            }
            _sortedBuffer.Sort((a, b) =>
            {
                if (isKoth)
                {
                    return ClubKothZone.CompareKothRank(a, b);
                }
                if (isCtf)
                {
                    int t = ((byte)a.Team).CompareTo((byte)b.Team);
                    if (t != 0) return t;
                }
                int k = b.Kills.CompareTo(a.Kills);
                if (k != 0) return k;
                int d = a.Deaths.CompareTo(b.Deaths);
                if (d != 0) return d;
                return b.Assists.CompareTo(a.Assists);
            });

            ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            ulong djId = ClubAudioSystem.Instance != null ? ClubAudioSystem.Instance.ActiveDjClientId : ulong.MaxValue;

            if (isKoth && _leaderText != null && _sortedBuffer.Count > 0)
            {
                var top = _sortedBuffer[0];
                int localScore = 0;
                if (lobby.TryGetPlayer(localId, out var lpd)) localScore = lpd.Score;
                string zoneTag = koth != null ? FormatKothRateBadge(koth.GetLocalPlayerCurrentRate()) : "";
                _leaderText.text = $"Лидер: {top.PlayerName} ({top.Score})  |  Вы: {localScore}  |  {zoneTag}  |  [TAB]";
            }
            else if (!isCtf && _leaderText != null && _sortedBuffer.Count > 0)
            {
                var top = _sortedBuffer[0];
                _leaderText.text = $"Лидер: {top.PlayerName} ({top.Kills} / {lobby.KillLimit.Value})   |   [TAB] Счёт";
            }

            for (int i = 0; i < _scoreRows.Count; i++)
            {
                if (i < _sortedBuffer.Count)
                {
                    var p = _sortedBuffer[i];
                    _scoreRows[i].Root.SetActive(true);
                    bool isLocal = p.ClientId == localId;

                    if (isCtf)
                    {
                        _scoreRows[i].Bg.color = p.Team == TeamId.Blue
                            ? (isLocal ? new Color(0.15f, 0.30f, 0.56f, 0.90f) : new Color(0.10f, 0.20f, 0.38f, 0.78f))
                            : (isLocal ? new Color(0.50f, 0.15f, 0.17f, 0.90f) : new Color(0.34f, 0.11f, 0.13f, 0.78f));
                    }
                    else if (isKoth)
                    {
                        _scoreRows[i].Bg.color = isLocal
                            ? new Color(0.28f, 0.19f, 0.12f, 0.90f)
                            : new Color(0.10f, 0.08f, 0.10f, 0.78f);
                    }
                    else
                    {
                        _scoreRows[i].Bg.color = isLocal
                            ? new Color(0.16f, 0.25f, 0.38f, 0.85f)
                            : new Color(0.08f, 0.11f, 0.17f, 0.72f);
                    }

                    string teamTag = isCtf ? (p.Team == TeamId.Blue ? "[СИНИЕ] " : "[КРАСНЫЕ] ") : "";
                    string djTag = (isKoth && p.ClientId == djId) ? "[DJ] " : "";
                    string hostTag = p.IsHost ? " [ХОСТ]" : "";
                    _scoreRows[i].NameText.text = $"{teamTag}{djTag}{p.PlayerName}{hostTag}";
                    if (_scoreRows[i].ScoreText != null) _scoreRows[i].ScoreText.text = p.Score.ToString();
                    _scoreRows[i].KillsText.text = p.Kills.ToString();
                    _scoreRows[i].DeathsText.text = p.Deaths.ToString();
                    _scoreRows[i].AssistsText.text = p.Assists.ToString();
                    _scoreRows[i].PingText.text = $"{p.PingMs} ms";
                    _scoreRows[i].PingText.color = p.PingMs < 60
                        ? new Color(0.42f, 0.92f, 0.56f, 1f)
                        : (p.PingMs < 130 ? MenuUiFactory.AccentGold : new Color(1f, 0.45f, 0.40f, 1f));
                }
                else
                {
                    _scoreRows[i].Root.SetActive(false);
                }
            }
        }

        private void BuildUI()
        {
            _canvas = MenuUiFactory.CreateOverlayCanvas("MultiplayerMatchCanvas", 60);

            // --- TOP-CENTER MATCH TIMER / CTF SCORE BAR ---
            var topBar = MenuUiFactory.CreatePanel(_canvas.transform, "TopMatchBar", new Color(0.065f, 0.048f, 0.042f, 0.84f), true);
            var topOutline = topBar.GetComponent<Outline>();
            if (topOutline != null) topOutline.effectColor = new Color(0.58f, 0.45f, 0.27f, 0.68f);
            topBar.anchorMin = new Vector2(0.5f, 1f);
            topBar.anchorMax = new Vector2(0.5f, 1f);
            topBar.pivot = new Vector2(0.5f, 1f);
            topBar.anchoredPosition = new Vector2(0f, -14f);
            topBar.sizeDelta = new Vector2(580f, 66f);

            var topVlg = topBar.gameObject.AddComponent<VerticalLayoutGroup>();
            topVlg.padding = new RectOffset(14, 14, 6, 6);
            topVlg.spacing = 2f;
            topVlg.childAlignment = TextAnchor.MiddleCenter;
            topVlg.childControlWidth = true;
            topVlg.childControlHeight = false;

            _timerText = MenuUiFactory.CreateText(topBar, "Timer", "05:00", 24, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _timerText.rectTransform.sizeDelta = new Vector2(0f, 30f);

            _leaderText = MenuUiFactory.CreateText(topBar, "Leader", "Захват флага  |  [TAB] Счёт", 14, MenuUiFactory.TextMuted, TextAnchor.MiddleCenter);
            _leaderText.rectTransform.sizeDelta = new Vector2(0f, 20f);

            // --- CTF EVENT ANNOUNCEMENT BANNER ---
            var annPanel = MenuUiFactory.CreatePanel(_canvas.transform, "CtfAnnouncementBanner", new Color(0.065f, 0.048f, 0.042f, 0.86f), true);
            var annOutline = annPanel.GetComponent<Outline>();
            if (annOutline != null) annOutline.effectColor = new Color(0.58f, 0.45f, 0.27f, 0.68f);
            annPanel.anchorMin = new Vector2(0.5f, 1f);
            annPanel.anchorMax = new Vector2(0.5f, 1f);
            annPanel.pivot = new Vector2(0.5f, 1f);
            annPanel.anchoredPosition = new Vector2(0f, -92f);
            annPanel.sizeDelta = new Vector2(640f, 44f);
            _ctfAnnouncementText = MenuUiFactory.CreateText(annPanel, "AnnText", "", 19, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _ctfAnnouncementText.rectTransform.anchorMin = Vector2.zero;
            _ctfAnnouncementText.rectTransform.anchorMax = Vector2.one;
            _ctfAnnouncementBanner = annPanel.gameObject;
            _ctfAnnouncementBanner.SetActive(false);

            // --- CTF [F] INTERACTION PROMPT ---
            var promptPanel = MenuUiFactory.CreatePanel(_canvas.transform, "CtfPromptBanner", new Color(0.065f, 0.048f, 0.042f, 0.86f), true);
            var promptOutline = promptPanel.GetComponent<Outline>();
            if (promptOutline != null) promptOutline.effectColor = new Color(0.58f, 0.45f, 0.27f, 0.68f);
            promptPanel.anchorMin = new Vector2(0.5f, 0.5f);
            promptPanel.anchorMax = new Vector2(0.5f, 0.5f);
            promptPanel.pivot = new Vector2(0.5f, 0.5f);
            promptPanel.anchoredPosition = new Vector2(0f, -110f);
            promptPanel.sizeDelta = new Vector2(460f, 44f);
            _ctfPromptText = MenuUiFactory.CreateText(promptPanel, "PromptText", "[F] Взять флаг", 18, new Color(1f, 0.90f, 0.45f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
            _ctfPromptText.rectTransform.anchorMin = Vector2.zero;
            _ctfPromptText.rectTransform.anchorMax = Vector2.one;
            _ctfPromptBanner = promptPanel.gameObject;
            _ctfPromptBanner.SetActive(false);

            // --- RESPAWN BANNER ---
            var respPanel = MenuUiFactory.CreatePanel(_canvas.transform, "RespawnBanner", new Color(0.28f, 0.06f, 0.08f, 0.84f), true);
            respPanel.anchorMin = new Vector2(0.5f, 0.5f);
            respPanel.anchorMax = new Vector2(0.5f, 0.5f);
            respPanel.pivot = new Vector2(0.5f, 0.5f);
            respPanel.anchoredPosition = new Vector2(0f, 95f);
            respPanel.sizeDelta = new Vector2(580f, 62f);
            _respawnText = MenuUiFactory.CreateText(respPanel, "RespawnText", "ВЫ ПОГИБЛИ", 24, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            _respawnText.rectTransform.anchorMin = Vector2.zero;
            _respawnText.rectTransform.anchorMax = Vector2.one;
            _respawnBanner = respPanel.gameObject;
            _respawnBanner.SetActive(false);

            // --- MATCH OVER HEADER + RETURN BUTTON ---
            _matchOverRoot = new GameObject("MatchOverRoot", typeof(RectTransform));
            _matchOverRoot.transform.SetParent(_canvas.transform, false);
            var moRt = _matchOverRoot.GetComponent<RectTransform>();
            moRt.anchorMin = Vector2.zero;
            moRt.anchorMax = Vector2.one;
            moRt.offsetMin = Vector2.zero;
            moRt.offsetMax = Vector2.zero;

            var winBanner = MenuUiFactory.CreatePanel(_matchOverRoot.transform, "WinnerBanner", new Color(0.06f, 0.09f, 0.14f, 0.90f), true);
            winBanner.anchorMin = new Vector2(0.5f, 0.5f);
            winBanner.anchorMax = new Vector2(0.5f, 0.5f);
            winBanner.pivot = new Vector2(0.5f, 0.5f);
            winBanner.anchoredPosition = new Vector2(0f, 265f);
            winBanner.sizeDelta = new Vector2(720f, 92f);

            _winnerText = MenuUiFactory.CreateText(winBanner, "Winner", "ПОБЕДИТЕЛЬ", 30, MenuUiFactory.AccentGold, TextAnchor.UpperCenter, FontStyle.Bold);
            _winnerText.rectTransform.anchorMin = new Vector2(0f, 0.42f);
            _winnerText.rectTransform.anchorMax = new Vector2(1f, 0.95f);

            _matchOverSubText = MenuUiFactory.CreateText(winBanner, "Sub", "", 17, MenuUiFactory.TextPrimary, TextAnchor.LowerCenter);
            _matchOverSubText.rectTransform.anchorMin = new Vector2(0f, 0.08f);
            _matchOverSubText.rectTransform.anchorMax = new Vector2(1f, 0.45f);

            var exitBtn = MenuUiFactory.CreateCompactButton(_matchOverRoot.transform, "ExitMatchBtn", "Выход в главное меню", primary: true);
            var exitRt = exitBtn.GetComponent<RectTransform>();
            exitRt.anchorMin = new Vector2(0.5f, 0.5f);
            exitRt.anchorMax = new Vector2(0.5f, 0.5f);
            exitRt.pivot = new Vector2(0.5f, 0.5f);
            exitRt.anchoredPosition = new Vector2(0f, -255f);
            exitRt.sizeDelta = new Vector2(300f, 54f);
            exitBtn.onClick.AddListener(() =>
            {
                GameMusicPlayer.StopMusic();
                if (NetworkGameManager.Instance != null && NetworkGameManager.Instance.IsInMultiplayerSession)
                {
                    NetworkGameManager.Instance.LeaveSessionAndReturnToMenu();
                }
                else
                {
                    Time.timeScale = 1f;
                    SceneManager.LoadScene("AlchemyMenuScene");
                }
            });
            _matchOverRoot.SetActive(false);

            // --- TAB SCOREBOARD PANEL ---
            _scoreboardPanel = MenuUiFactory.CreatePanel(_canvas.transform, "TabScoreboard", new Color(0.045f, 0.062f, 0.10f, 0.86f), true);
            _scoreboardPanel.anchorMin = new Vector2(0.5f, 0.5f);
            _scoreboardPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _scoreboardPanel.pivot = new Vector2(0.5f, 0.5f);
            _scoreboardPanel.sizeDelta = new Vector2(810f, 395f);

            var sbVlg = _scoreboardPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            sbVlg.padding = new RectOffset(24, 24, 18, 18);
            sbVlg.spacing = 8f;
            sbVlg.childControlWidth = true;
            sbVlg.childControlHeight = false;
            sbVlg.childForceExpandWidth = true;

            _sbTitleText = MenuUiFactory.CreateText(_scoreboardPanel, "SbTitle", "ТАБЛИЦА ИГРОКОВ", 21, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _sbTitleText.rectTransform.sizeDelta = new Vector2(0f, 32f);

            // Header row
            CreateScoreboardRowLayout(_scoreboardPanel, "Header", new Color(0.10f, 0.14f, 0.22f, 0.90f), 34f,
                out var hName, out _headerScoreText, out var hK, out var hD, out var hA, out var hPing);
            hName.text = "НИКНЕЙМ"; hName.color = MenuUiFactory.TextMuted;
            _headerScoreText.text = "ОЧКИ"; _headerScoreText.color = new Color(1.0f, 0.84f, 0.34f, 1f);
            _headerScoreText.gameObject.SetActive(false);
            hK.text = "K"; hK.color = MenuUiFactory.AccentGold;
            hD.text = "D"; hD.color = new Color(1f, 0.55f, 0.52f, 1f);
            hA.text = "A"; hA.color = MenuUiFactory.AccentArcane;
            hPing.text = "ПИНГ"; hPing.color = MenuUiFactory.TextMuted;

            _scoreRows.Clear();
            for (int i = 0; i < 6; i++)
            {
                var rowGo = CreateScoreboardRowLayout(_scoreboardPanel, $"Row_{i}", new Color(0.08f, 0.11f, 0.17f, 0.72f), 40f,
                    out var nTxt, out var sTxt, out var kTxt, out var dTxt, out var aTxt, out var pTxt);
                sTxt.gameObject.SetActive(false);
                rowGo.SetActive(false);
                _scoreRows.Add(new ScoreRow
                {
                    Root = rowGo,
                    Bg = rowGo.GetComponent<Image>(),
                    NameText = nTxt,
                    ScoreText = sTxt,
                    KillsText = kTxt,
                    DeathsText = dTxt,
                    AssistsText = aTxt,
                    PingText = pTxt
                });
            }

            _scoreboardPanel.gameObject.SetActive(false);
        }

        private static GameObject CreateScoreboardRowLayout(
            Transform parent, string name, Color bgColor, float height,
            out Text nameTxt, out Text scoreTxt, out Text kTxt, out Text dTxt, out Text aTxt, out Text pingTxt)
        {
            var panel = MenuUiFactory.CreatePanel(parent, name, bgColor, false);
            panel.sizeDelta = new Vector2(0f, height);
            var hlg = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(16, 16, 4, 4);
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            nameTxt = MenuUiFactory.CreateText(panel, "Name", "", 18, MenuUiFactory.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            nameTxt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            scoreTxt = MenuUiFactory.CreateText(panel, "Score", "0", 19, new Color(1.0f, 0.86f, 0.36f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
            scoreTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 82f;

            kTxt = MenuUiFactory.CreateText(panel, "K", "0", 18, MenuUiFactory.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            kTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 60f;

            dTxt = MenuUiFactory.CreateText(panel, "D", "0", 18, MenuUiFactory.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            dTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 60f;

            aTxt = MenuUiFactory.CreateText(panel, "A", "0", 18, MenuUiFactory.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            aTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 60f;

            pingTxt = MenuUiFactory.CreateText(panel, "Ping", "0 ms", 17, MenuUiFactory.TextPrimary, TextAnchor.MiddleRight, FontStyle.Bold);
            pingTxt.gameObject.AddComponent<LayoutElement>().preferredWidth = 90f;

            return panel.gameObject;
        }
    }
}
