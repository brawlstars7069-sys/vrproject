using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using MageArena.Movement;
using MageArena.Multiplayer;
using MageArena.World;

namespace MageArena.UI
{
    public class PauseMenuController : MonoBehaviour
    {
        [Header("Navigation")]
        [SerializeField] private string mainMenuSceneName = "AlchemyMenuScene";
        [SerializeField] private MageMovementController movement;

        private Canvas _canvas;
        private GameObject _backdrop;
        private RectTransform _pauseCard;
        private RectTransform _settingsCard;

        private bool _isPaused;
        public bool IsPaused => _isPaused;
        public bool IsSettingsOpen => _settingsCard != null && _settingsCard.gameObject.activeSelf;

        private void Awake()
        {
            ResolveLocalMovement();

            MenuUiFactory.EnsureEventSystem();
            BuildUI();
            SetPaused(false);
        }

        private void OnDestroy()
        {
            if (movement != null) movement.AllowEscapeCursorToggle = true;
            Time.timeScale = 1f;
        }

        private void ResolveLocalMovement()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                var localObj = NetworkManager.Singleton.LocalClient?.PlayerObject;
                if (localObj != null)
                {
                    movement = localObj.GetComponent<MageMovementController>();
                    if (movement != null) movement.AllowEscapeCursorToggle = false;
                }
                return;
            }

            if (movement == null || !movement.gameObject.activeInHierarchy)
            {
                movement = FindAnyObjectByType<MageMovementController>();
            }
            if (movement != null) movement.AllowEscapeCursorToggle = false;
        }

        private void Update()
        {
            if (movement == null || !movement.gameObject.activeInHierarchy)
            {
                ResolveLocalMovement();
            }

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
            ResolveLocalMovement();
            bool isMultiplayer = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            bool isMatchOver = (LobbyAndMatchManager.Instance != null && LobbyAndMatchManager.Instance.Phase.Value == MatchPhase.MatchOver)
                || (ClubKothZone.Instance != null && ClubKothZone.Instance.IsSoloMatchOver);
            Time.timeScale = (paused && !isMultiplayer) ? 0f : 1f;

            if (_backdrop != null) _backdrop.SetActive(paused);
            if (_pauseCard != null) _pauseCard.gameObject.SetActive(paused);
            if (_settingsCard != null) _settingsCard.gameObject.SetActive(false);

            if (movement != null)
            {
                movement.AllowEscapeCursorToggle = false;
                bool keepCursorFree = paused || movement.IsDjing || isMatchOver;
                movement.SetCursorLocked(!keepCursorFree);
            }
            else
            {
                bool keepCursorFree = paused || isMatchOver;
                Cursor.lockState = keepCursorFree ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = keepCursorFree;
            }
        }

        public void ShowSettings(bool open)
        {
            if (!_isPaused) return;
            if (_pauseCard != null) _pauseCard.gameObject.SetActive(!open);
            if (_settingsCard != null) _settingsCard.gameObject.SetActive(open);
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
            _settingsCard = MenuUiFactory.CreateSettingsCard(_canvas.transform, () => ShowSettings(false));
            _settingsCard.anchorMin = new Vector2(0.5f, 0.5f);
            _settingsCard.anchorMax = new Vector2(0.5f, 0.5f);
            _settingsCard.pivot = new Vector2(0.5f, 0.5f);
            _settingsCard.anchoredPosition = Vector2.zero;
        }
    }
}
