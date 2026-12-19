using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using MageArena.Audio;

namespace MageArena.UI
{
    public class MainMenuController : MonoBehaviour
    {
        [Header("Scene Navigation")]
        [SerializeField] private string gameSceneName = "NordicArenaScene";

        [Header("Camera Subtle Breathing Sway & Cursor Look")]
        [SerializeField] private Camera menuCamera;
        [SerializeField] private float swayAmountX = 0.06f;
        [SerializeField] private float swayAmountY = 0.03f;
        [SerializeField] private float swaySpeed = 0.35f;
        [SerializeField] private float cursorLookYawDeg = 2.4f;
        [SerializeField] private float cursorLookPitchDeg = 1.35f;
        [SerializeField] private float cursorParallaxX = 0.09f;
        [SerializeField] private float cursorParallaxY = 0.05f;
        [SerializeField] private float cursorSmoothSpeed = 4.2f;

        private Canvas _canvas;
        private RectTransform _mainPanel;
        private RectTransform _mapSelectPanel;
        private RectTransform _settingsPanel;
        private InputField _nicknameInput;
        private MultiplayerMenuUI _multiplayerUi;

        private Vector3 _camBasePos;
        private Quaternion _camBaseRot;
        private Vector2 _smoothedCursorNorm;

        public bool IsSettingsOpen => _settingsPanel != null && _settingsPanel.gameObject.activeSelf;
        public bool IsMapSelectOpen => _mapSelectPanel != null && _mapSelectPanel.gameObject.activeSelf;

        private void Awake()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (menuCamera == null) menuCamera = Camera.main;
            if (menuCamera != null)
            {
                _camBasePos = menuCamera.transform.position;
                _camBaseRot = menuCamera.transform.rotation;
            }

            MenuUiFactory.EnsureEventSystem();
            BuildUI();
            if (!StartupIntroController.IsIntroActive)
            {
                GameMusicPlayer.PlayMainMenuMusic();
            }
        }

        private void OnDestroy()
        {
        }

        private void Update()
        {
            // Subtle cinematic camera breathing + gentle cursor look tracking (preserving Dutch tilt roll!)
            if (menuCamera != null)
            {
                float dt = Time.unscaledDeltaTime;
                Vector2 targetCursor = Vector2.zero;
                var mouse = Mouse.current;
                if (mouse != null && Screen.width > 0 && Screen.height > 0)
                {
                    Vector2 mp = mouse.position.ReadValue();
                    float nx = Mathf.Clamp((mp.x / Screen.width - 0.5f) * 2f, -1f, 1f);
                    float ny = Mathf.Clamp((mp.y / Screen.height - 0.5f) * 2f, -1f, 1f);
                    targetCursor = new Vector2(nx, ny);
                }

                float blend = 1f - Mathf.Exp(-cursorSmoothSpeed * Mathf.Max(0.0001f, dt));
                _smoothedCursorNorm = Vector2.Lerp(_smoothedCursorNorm, targetCursor, blend);

                float t = Time.time * swaySpeed;
                Vector3 breathOffset = new Vector3(
                    Mathf.Sin(t) * swayAmountX,
                    Mathf.Sin(t * 0.7f + 0.8f) * swayAmountY,
                    0f);
                Vector3 cursorOffset =
                    (_camBaseRot * Vector3.right) * (_smoothedCursorNorm.x * cursorParallaxX) +
                    (_camBaseRot * Vector3.up) * (_smoothedCursorNorm.y * cursorParallaxY);

                Quaternion lookOffset = Quaternion.Euler(
                    -_smoothedCursorNorm.y * cursorLookPitchDeg,
                    _smoothedCursorNorm.x * cursorLookYawDeg,
                    0f);

                menuCamera.transform.position = _camBasePos + breathOffset + cursorOffset;
                menuCamera.transform.rotation = _camBaseRot * lookOffset;
            }

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (IsSettingsOpen) ShowSettings(false);
                else if (IsMapSelectOpen) ShowMapSelect(false);
            }
        }

        public void ShowSettings(bool open)
        {
            if (_mainPanel != null) _mainPanel.gameObject.SetActive(!open);
            if (_settingsPanel != null) _settingsPanel.gameObject.SetActive(open);
            if (_mapSelectPanel != null && open) _mapSelectPanel.gameObject.SetActive(false);
        }

        public void ShowMapSelect(bool open)
        {
            if (_mainPanel != null) _mainPanel.gameObject.SetActive(!open);
            if (_mapSelectPanel != null) _mapSelectPanel.gameObject.SetActive(open);
            if (_settingsPanel != null && open) _settingsPanel.gameObject.SetActive(false);
        }

        public void OnPlayClicked()
        {
            ShowMapSelect(true);
        }

        public void LoadSoloMap(string sceneName)
        {
            Time.timeScale = 1f;
            GameMusicPlayer.StopMusic();
            SceneManager.LoadScene(string.IsNullOrEmpty(sceneName) ? gameSceneName : sceneName);
        }

        public void OnQuitClicked()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void BuildUI()
        {
            _canvas = MenuUiFactory.CreateOverlayCanvas("MainMenuCanvas", 10);

            // Smooth horizontal gradient scrim on the left so buttons pop without any hard vertical seam
            var scrimGo = new GameObject("LeftScrim", typeof(RectTransform), typeof(Image));
            scrimGo.transform.SetParent(_canvas.transform, false);
            var scrimRt = scrimGo.GetComponent<RectTransform>();
            scrimRt.anchorMin = new Vector2(0f, 0f);
            scrimRt.anchorMax = new Vector2(0.55f, 1f);
            scrimRt.offsetMin = Vector2.zero;
            scrimRt.offsetMax = Vector2.zero;
            var scrimImg = scrimGo.GetComponent<Image>();
            scrimImg.sprite = CreateHorizontalScrimSprite();
            scrimImg.color = Color.white;
            scrimImg.raycastTarget = false;

            // --- Left-center main menu panel ---
            _mainPanel = new GameObject("MainMenuPanel", typeof(RectTransform), typeof(VerticalLayoutGroup)).GetComponent<RectTransform>();
            _mainPanel.SetParent(_canvas.transform, false);
            _mainPanel.anchorMin = new Vector2(0f, 0.5f);
            _mainPanel.anchorMax = new Vector2(0f, 0.5f);
            _mainPanel.pivot = new Vector2(0f, 0.5f);
            _mainPanel.anchoredPosition = new Vector2(115f, 0f);
            _mainPanel.sizeDelta = new Vector2(390f, 520f);

            var vlg = _mainPanel.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 16f;
            vlg.childAlignment = TextAnchor.MiddleLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Game Title
            var title = MenuUiFactory.CreateText(_mainPanel, "GameTitle", "ARCANE ARENA", 54, MenuUiFactory.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.sizeDelta = new Vector2(0f, 66f);
            var titleShadow = title.gameObject.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 0f, 0f, 0.72f);
            titleShadow.effectDistance = new Vector2(2f, -3f);

            var subtitle = MenuUiFactory.CreateText(_mainPanel, "Subtitle", "МАГИЧЕСКАЯ АРЕНА", 19, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            subtitle.rectTransform.sizeDelta = new Vector2(0f, 28f);

            MenuUiFactory.CreateDivider(_mainPanel, "TitleDivider", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.50f), 2f);

            var gap = new GameObject("Gap", typeof(RectTransform));
            gap.transform.SetParent(_mainPanel, false);
            gap.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 16f);

            // Buttons (exact order requested by user)
            var playBtn = MenuUiFactory.CreateMenuButton(_mainPanel, "PlayButton", "Играть", interactable: true, primaryAccent: true);
            playBtn.onClick.AddListener(OnPlayClicked);

            var serverBtn = MenuUiFactory.CreateMenuButton(_mainPanel, "ServerButton", "Выбор сервера", interactable: true, primaryAccent: false);
            serverBtn.onClick.AddListener(() =>
            {
                ShowSettings(false);
                _multiplayerUi?.OpenServerSelect();
            });

            var settingsBtn = MenuUiFactory.CreateMenuButton(_mainPanel, "SettingsButton", "Настройки", interactable: true, primaryAccent: false);
            settingsBtn.onClick.AddListener(() => ShowSettings(true));

            var quitBtn = MenuUiFactory.CreateMenuButton(_mainPanel, "QuitButton", "Выход", interactable: true, primaryAccent: false);
            quitBtn.onClick.AddListener(OnQuitClicked);

            // --- Left-center settings card ---
            _settingsPanel = MenuUiFactory.CreateSettingsCard(_canvas.transform, () => ShowSettings(false));
            _settingsPanel.anchorMin = new Vector2(0f, 0.5f);
            _settingsPanel.anchorMax = new Vector2(0f, 0.5f);
            _settingsPanel.pivot = new Vector2(0f, 0.5f);
            _settingsPanel.anchoredPosition = new Vector2(115f, 0f);
            _settingsPanel.gameObject.SetActive(false);

            // --- Left-center Map Selection Card (opened by "Играть") ---
            _mapSelectPanel = MenuUiFactory.CreatePanel(_canvas.transform, "MapSelectPanel", MenuUiFactory.PanelBg, withBorder: true);
            _mapSelectPanel.anchorMin = new Vector2(0f, 0.5f);
            _mapSelectPanel.anchorMax = new Vector2(0f, 0.5f);
            _mapSelectPanel.pivot = new Vector2(0f, 0.5f);
            _mapSelectPanel.anchoredPosition = new Vector2(115f, 0f);
            _mapSelectPanel.sizeDelta = new Vector2(450f, 430f);

            var mVlg = _mapSelectPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            mVlg.padding = new RectOffset(28, 28, 24, 24);
            mVlg.spacing = 14f;
            mVlg.childControlWidth = true;
            mVlg.childControlHeight = false;
            mVlg.childForceExpandWidth = true;

            var mTitle = MenuUiFactory.CreateText(_mapSelectPanel, "MapTitle", "ВЫБОР КАРТЫ", 26, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            mTitle.rectTransform.sizeDelta = new Vector2(0f, 34f);
            MenuUiFactory.CreateDivider(_mapSelectPanel, "MapDiv", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.35f), 2f);

            var map1Btn = MenuUiFactory.CreateMenuButton(_mapSelectPanel, "Map_FortressBtn", "Цитадель в горах", interactable: true, primaryAccent: true, badge: "FFA");
            map1Btn.onClick.AddListener(() => LoadSoloMap("NordicFortressScene"));

            var mapClubBtn = MenuUiFactory.CreateMenuButton(_mapSelectPanel, "Map_NightClubBtn", "Хижина Кобейна", interactable: true, primaryAccent: false, badge: "KotH");
            mapClubBtn.onClick.AddListener(() => LoadSoloMap("NightClubArenaScene"));

            var map2Btn = MenuUiFactory.CreateMenuButton(_mapSelectPanel, "Map_CtfBtn", "Захват флага", interactable: true, primaryAccent: false, badge: "CTF");
            map2Btn.onClick.AddListener(() => LoadSoloMap("CTF"));

            var backMapBtn = MenuUiFactory.CreateCompactButton(_mapSelectPanel, "MapBackBtn", "Назад", primary: false);
            backMapBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 46f);
            backMapBtn.onClick.AddListener(() => ShowMapSelect(false));

            _mapSelectPanel.gameObject.SetActive(false);

            // Bottom-right Nickname Input Card (for multiplayer display)
            var nickCard = MenuUiFactory.CreatePanel(_canvas.transform, "NicknameCard", MenuUiFactory.PanelBg, withBorder: true);
            nickCard.anchorMin = new Vector2(1f, 0f);
            nickCard.anchorMax = new Vector2(1f, 0f);
            nickCard.pivot = new Vector2(1f, 0f);
            nickCard.anchoredPosition = new Vector2(-36f, 26f);
            nickCard.sizeDelta = new Vector2(310f, 94f);

            var nVlg = nickCard.gameObject.AddComponent<VerticalLayoutGroup>();
            nVlg.padding = new RectOffset(16, 16, 10, 12);
            nVlg.spacing = 6f;
            nVlg.childControlWidth = true;
            nVlg.childControlHeight = false;
            nVlg.childForceExpandWidth = true;

            var nLbl = MenuUiFactory.CreateText(nickCard, "NickLabel", "НИКНЕЙМ В СЕТИ", 14, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            nLbl.rectTransform.sizeDelta = new Vector2(0f, 20f);

            _nicknameInput = MenuUiFactory.CreateInputField(nickCard, "NicknameInput", "Введите никнейм...", GameSettings.PlayerName, characterLimit: 16);
            _nicknameInput.onValueChanged.AddListener(val =>
            {
                if (!string.IsNullOrWhiteSpace(val))
                {
                    GameSettings.PlayerName = val;
                }
            });
            _nicknameInput.onEndEdit.AddListener(val =>
            {
                GameSettings.PlayerName = val;
                _nicknameInput.SetTextWithoutNotify(GameSettings.PlayerName);
            });

            // Multiplayer Server Select & Lobby Overlay
            _multiplayerUi = gameObject.GetComponent<MultiplayerMenuUI>() ?? gameObject.AddComponent<MultiplayerMenuUI>();
            _multiplayerUi.Initialize(_canvas);

            // Subtle version tag bottom-left
            var version = MenuUiFactory.CreateText(_canvas.transform, "VersionTag", "ALPHA v0.4 — LAN / RADMIN", 15, new Color(0.58f, 0.65f, 0.76f, 0.52f), TextAnchor.LowerLeft);
            version.rectTransform.anchorMin = new Vector2(0f, 0f);
            version.rectTransform.anchorMax = new Vector2(0f, 0f);
            version.rectTransform.pivot = new Vector2(0f, 0f);
            version.rectTransform.anchoredPosition = new Vector2(36f, 24f);
            version.rectTransform.sizeDelta = new Vector2(220f, 30f);
        }

        private static Sprite CreateHorizontalScrimSprite()
        {
            const int w = 128;
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                // Smooth ease-out curve from rich dark obsidian-brown on the left to fully transparent
                float a = Mathf.Pow(1f - t, 1.85f) * 0.72f;
                tex.SetPixel(x, 0, new Color(0.045f, 0.028f, 0.022f, a));
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f));
        }
    }
}
