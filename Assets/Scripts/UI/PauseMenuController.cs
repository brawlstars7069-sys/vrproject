using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using MageArena.Movement;

namespace MageArena.UI
{
    public class PauseMenuController : MonoBehaviour
    {
        [Header("Navigation")]
        [SerializeField] private string mainMenuSceneName = "MainMenuScene";
        [SerializeField] private MageMovementController movement;

        private Canvas _canvas;
        private GameObject _backdrop;
        private RectTransform _pauseCard;
        private RectTransform _settingsCard;
        private Slider _volumeSlider;
        private Text _volumeText;
        private Slider _sensSlider;
        private Text _sensText;

        private bool _isPaused;
        public bool IsPaused => _isPaused;
        public bool IsSettingsOpen => _settingsCard != null && _settingsCard.gameObject.activeSelf;

        private void Awake()
        {
            if (movement == null) movement = FindAnyObjectByType<MageMovementController>();
            if (movement != null) movement.AllowEscapeCursorToggle = false;

            MenuUiFactory.EnsureEventSystem();
            BuildUI();
            SyncSettingsUI();
            GameSettings.OnSettingsChanged += SyncSettingsUI;
            SetPaused(false);
        }

        private void OnDestroy()
        {
            GameSettings.OnSettingsChanged -= SyncSettingsUI;
            if (movement != null) movement.AllowEscapeCursorToggle = true;
            Time.timeScale = 1f;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (_isPaused && IsSettingsOpen)
                {
                    ShowSettings(false);
                }
                else
                {
                    SetPaused(!_isPaused);
                }
            }
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            bool isMultiplayer = Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening;
            Time.timeScale = (paused && !isMultiplayer) ? 0f : 1f;

            if (_backdrop != null) _backdrop.SetActive(paused);
            if (_pauseCard != null) _pauseCard.gameObject.SetActive(paused);
            if (_settingsCard != null) _settingsCard.gameObject.SetActive(false);

            if (movement != null)
            {
                movement.AllowEscapeCursorToggle = false;
                movement.SetCursorLocked(!paused);
            }
            else
            {
                Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = paused;
            }
        }

        public void ShowSettings(bool open)
        {
            if (!_isPaused) return;
            if (_pauseCard != null) _pauseCard.gameObject.SetActive(!open);
            if (_settingsCard != null) _settingsCard.gameObject.SetActive(open);
            if (open) SyncSettingsUI();
        }

        public void ReturnToMainMenu()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (MageArena.Multiplayer.NetworkGameManager.Instance != null && MageArena.Multiplayer.NetworkGameManager.Instance.IsInMultiplayerSession)
            {
                MageArena.Multiplayer.NetworkGameManager.Instance.LeaveSessionAndReturnToMenu();
                return;
            }
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void BuildUI()
        {
            _canvas = MenuUiFactory.CreateOverlayCanvas("PauseMenuCanvas", 100);

            // Dim fullscreen backdrop
            _backdrop = new GameObject("PauseBackdrop", typeof(RectTransform), typeof(Image));
            _backdrop.transform.SetParent(_canvas.transform, false);
            var bdRt = _backdrop.GetComponent<RectTransform>();
            bdRt.anchorMin = Vector2.zero;
            bdRt.anchorMax = Vector2.one;
            bdRt.offsetMin = Vector2.zero;
            bdRt.offsetMax = Vector2.zero;
            _backdrop.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.06f, 0.62f);

            // Centered pause card
            _pauseCard = MenuUiFactory.CreatePanel(_canvas.transform, "PauseCard", MenuUiFactory.PanelBg, withBorder: true);
            _pauseCard.anchorMin = new Vector2(0.5f, 0.5f);
            _pauseCard.anchorMax = new Vector2(0.5f, 0.5f);
            _pauseCard.pivot = new Vector2(0.5f, 0.5f);
            _pauseCard.sizeDelta = new Vector2(440f, 360f);

            var vlg = _pauseCard.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(36, 36, 30, 30);
            vlg.spacing = 16f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var title = MenuUiFactory.CreateText(_pauseCard, "PauseTitle", "ПАУЗА", 32, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            title.rectTransform.sizeDelta = new Vector2(0f, 44f);

            MenuUiFactory.CreateDivider(_pauseCard, "Divider", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.38f), 2f);

            var resumeBtn = MenuUiFactory.CreateMenuButton(_pauseCard, "ResumeButton", "Возобновить", interactable: true, primaryAccent: true);
            resumeBtn.onClick.AddListener(() => SetPaused(false));

            var settingsBtn = MenuUiFactory.CreateMenuButton(_pauseCard, "SettingsButton", "Настройки", interactable: true, primaryAccent: false);
            settingsBtn.onClick.AddListener(() => ShowSettings(true));

            var mainMenuBtn = MenuUiFactory.CreateMenuButton(_pauseCard, "MainMenuButton", "Выход в главное меню", interactable: true, primaryAccent: false);
            mainMenuBtn.onClick.AddListener(ReturnToMainMenu);

            // Centered settings card
            _settingsCard = MenuUiFactory.CreateSettingsCard(
                _canvas.transform,
                out _volumeSlider, out _volumeText,
                out _sensSlider, out _sensText,
                out Button resetBtn, out Button closeBtn);
            _settingsCard.anchorMin = new Vector2(0.5f, 0.5f);
            _settingsCard.anchorMax = new Vector2(0.5f, 0.5f);
            _settingsCard.pivot = new Vector2(0.5f, 0.5f);
            _settingsCard.anchoredPosition = Vector2.zero;

            _volumeSlider.onValueChanged.AddListener(v => GameSettings.Volume = v);
            _sensSlider.onValueChanged.AddListener(v => GameSettings.MouseSensitivity = v);
            resetBtn.onClick.AddListener(GameSettings.ResetToDefaults);
            closeBtn.onClick.AddListener(() => ShowSettings(false));
        }

        private void SyncSettingsUI()
        {
            if (_volumeSlider != null) _volumeSlider.SetValueWithoutNotify(GameSettings.Volume);
            if (_volumeText != null) _volumeText.text = $"{Mathf.RoundToInt(GameSettings.Volume * 100f)}%";
            if (_sensSlider != null) _sensSlider.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            if (_sensText != null) _sensText.text = $"{GameSettings.MouseSensitivity:F2}";
        }
    }
}
