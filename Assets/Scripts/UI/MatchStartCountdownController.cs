using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using MageArena.Audio;
using MageArena.Movement;
using MageArena.Multiplayer;

namespace MageArena.UI
{
    [Serializable]
    public struct MatchIntroCameraShot
    {
        public string label;
        public Vector3 startPos;
        public Vector3 endPos;
        public Vector3 lookAtStart;
        public Vector3 lookAtEnd;
        public float fov;
    }

    /// <summary>
    /// Cinematic 11-second Match Start animation for Capture The Flag (CTF.unity):
    /// - First 8 seconds (11..4): cycles smoothly through 4 curated unobstructed camera flythrough shots
    ///   across different areas of the map (Castle Approach, Red Street, Blue Street, High Castle Panorama)
    ///   with crisp brief cinematic cut transitions!
    /// - Final 3 seconds (3..2..1..0): switches directly onto the player's own FPS camera AND triggers
    ///   the Sky Announcer "начало матча" ("Три! Два! Один! Надерите им зад!") synchronized to the exact second!
    ///   Player remains unable to move or cast spells until countdown hits 0.
    /// - At 0: unlocks movement & combat seamlessly so the match begins identically to before!
    /// Works seamlessly in both LAN/Radmin Multiplayer (synced via LobbyAndMatchManager) and Solo CTF!
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class MatchStartCountdownController : MonoBehaviour
    {
        public static MatchStartCountdownController Instance { get; private set; }

        public const float TotalMatchStartSeconds = 11.0f;
        public const float PlayerCameraPhaseSeconds = 3.0f;

        [Header("Countdown Settings")]
        [SerializeField] private float countdownDuration = TotalMatchStartSeconds;
        [SerializeField] private float playerCameraSwitchThreshold = PlayerCameraPhaseSeconds;
        [SerializeField] private float shotDurationSeconds = 2.0f;
        [SerializeField] private float defaultCameraFov = 54f;
        [SerializeField] private bool enableAnnouncerVoice = true;

        [Header("Multi-Shot Map Flythroughs (Auto-computed by CTF setup)")]
        [SerializeField] private MatchIntroCameraShot[] flythroughShots;

        // Legacy fallback single-shot fields (kept serialized for backwards compatibility)
        [SerializeField] private Vector3 castleFocusPoint = new Vector3(0f, 8.5f, -11.3f);
        [SerializeField] private Vector3 cameraStartPos = new Vector3(-3.5f, 15.8f, 35.5f);
        [SerializeField] private Vector3 cameraEndPos = new Vector3(3.5f, 14.7f, 32.5f);

        private Camera _flythroughCam;
        private Canvas _countdownCanvas;
        private Text _digitText;
        private Text _subtitleText;
        private Image _cutFlashOverlay;
        private Outline _digitOutline;

        private bool _isActive;
        private bool _hasFinished;
        private bool _switchedToPlayerCamera;
        private bool _playedStartVoice;
        private float _soloRemaining;
        private int _lastShownDigit = -1;
        private int _lastShotIndex = -1;
        private float _digitPopTimer;
        private float _cutFlashAlpha;
        private float _elapsed;

        private readonly List<Canvas> _temporarilyHiddenCanvases = new List<Canvas>();
        private Camera _suspendedPlayerCam;
        private MageMovementController _lockedMovement;

        public bool IsCountdownActive => _isActive;
        public bool IsOnPlayerCameraPhase => _isActive && _switchedToPlayerCamera;
        public bool AnnouncerVoiceEnabled => enableAnnouncerVoice;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        public void ConfigureCameraInEditor(Vector3 focusPoint, Vector3 startPos, Vector3 endPos, MatchIntroCameraShot[] shots = null, bool enableAnnouncer = true)
        {
            castleFocusPoint = focusPoint;
            cameraStartPos = startPos;
            cameraEndPos = endPos;
            enableAnnouncerVoice = enableAnnouncer;
            if (shots != null && shots.Length > 0)
            {
                flythroughShots = shots;
            }
            countdownDuration = TotalMatchStartSeconds;
            playerCameraSwitchThreshold = PlayerCameraPhaseSeconds;
        }

        public MatchIntroCameraShot[] GetFlythroughShots()
        {
            EnsureFallbackShots();
            return flythroughShots;
        }

        private void EnsureFallbackShots()
        {
            if (flythroughShots != null && flythroughShots.Length > 0) return;
            flythroughShots = new[]
            {
                new MatchIntroCameraShot
                {
                    label = "ЦЕНТРАЛЬНЫЙ ЗАМОК",
                    startPos = cameraStartPos,
                    endPos = cameraEndPos,
                    lookAtStart = castleFocusPoint,
                    lookAtEnd = castleFocusPoint + Vector3.up * 0.5f,
                    fov = defaultCameraFov
                },
                new MatchIntroCameraShot
                {
                    label = "КРАСНАЯ СТОРОНА",
                    startPos = new Vector3(-3.5f, 15.4f, 80.0f),
                    endPos = new Vector3(3.2f, 14.2f, 54.0f),
                    lookAtStart = new Vector3(3.2f, 4.5f, 54.0f),
                    lookAtEnd = new Vector3(0.0f, 7.8f, 10.0f),
                    fov = 56f
                },
                new MatchIntroCameraShot
                {
                    label = "СИНЯЯ СТОРОНА",
                    startPos = new Vector3(-3.8f, 15.2f, -98.0f),
                    endPos = new Vector3(3.4f, 14.0f, -68.0f),
                    lookAtStart = new Vector3(0.0f, 3.8f, -68.0f),
                    lookAtEnd = new Vector3(0.0f, 8.0f, -26.0f),
                    fov = 56f
                },
                new MatchIntroCameraShot
                {
                    label = "ПОЛЕ БИТВЫ",
                    startPos = new Vector3(-5.0f, 22.0f, 16.0f),
                    endPos = new Vector3(6.5f, 20.5f, 8.0f),
                    lookAtStart = new Vector3(0f, 5.5f, -15.0f),
                    lookAtEnd = new Vector3(0f, 6.0f, -10.0f),
                    fov = 58f
                }
            };
        }

        private void Awake()
        {
            Instance = this;
            if (enableAnnouncerVoice)
            {
                MatchAnnouncerAudio.PreloadAll();
            }
        }

        private void Start()
        {
            BeginCountdown();
        }

        private void OnDestroy()
        {
            if (_isActive) EndCountdown();
            if (Instance == this) Instance = null;
        }

        private void BeginCountdown()
        {
            if (_hasFinished || _isActive) return;

            bool isNet = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            var lobby = LobbyAndMatchManager.Instance;
            if (isNet && lobby != null && lobby.IsSpawned)
            {
                if (lobby.Phase.Value != MatchPhase.Playing) return;
                if (lobby.MatchCountdownRemaining.Value <= 0.05f && Time.timeSinceLevelLoad > 5f) return;
            }

            EnsureFallbackShots();

            _isActive = true;
            _switchedToPlayerCamera = false;
            _playedStartVoice = false;
            _elapsed = 0f;
            _soloRemaining = Mathf.Max(4.0f, countdownDuration);
            _lastShownDigit = -1;
            _lastShotIndex = -1;
            _cutFlashAlpha = 0.85f;

            CreateFlythroughCamera();
            BuildCountdownUi();
            LockLocalPlayerAndHud();
        }

        private void CreateFlythroughCamera()
        {
            if (_flythroughCam != null) return;
            var camGo = new GameObject("MatchStart_FlythroughCamera");
            camGo.transform.SetParent(transform, false);

            var first = flythroughShots[0];
            camGo.transform.position = first.startPos;
            camGo.transform.LookAt(first.lookAtStart);

            _flythroughCam = camGo.AddComponent<Camera>();
            _flythroughCam.clearFlags = CameraClearFlags.Skybox;
            _flythroughCam.fieldOfView = first.fov > 10f ? first.fov : defaultCameraFov;
            _flythroughCam.nearClipPlane = 0.2f;
            _flythroughCam.farClipPlane = 550f;
            _flythroughCam.depth = 50f;

            var uac = camGo.AddComponent<UniversalAdditionalCameraData>();
            uac.renderType = CameraRenderType.Base;
            uac.renderPostProcessing = true;
            uac.volumeLayerMask = ~0;
        }

        private void BuildCountdownUi()
        {
            _countdownCanvas = MenuUiFactory.CreateOverlayCanvas("MatchStartCountdownCanvas", 500);
            var raycaster = _countdownCanvas.GetComponent<GraphicRaycaster>();
            if (raycaster != null) raycaster.enabled = false;

            // Smooth subtle dark cut-transition flash overlay between camera shots
            var flashGo = new GameObject("ShotCutFade", typeof(RectTransform), typeof(Image));
            flashGo.transform.SetParent(_countdownCanvas.transform, false);
            var frt = flashGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            _cutFlashOverlay = flashGo.GetComponent<Image>();
            _cutFlashOverlay.color = new Color(0f, 0f, 0f, 0f);
            _cutFlashOverlay.raycastTarget = false;

            // Top-center countdown digits banner
            var holder = new GameObject("CountdownTopCenter", typeof(RectTransform)).GetComponent<RectTransform>();
            holder.SetParent(_countdownCanvas.transform, false);
            holder.anchorMin = new Vector2(0.5f, 1f);
            holder.anchorMax = new Vector2(0.5f, 1f);
            holder.pivot = new Vector2(0.5f, 1f);
            holder.anchoredPosition = new Vector2(0f, -24f);
            holder.sizeDelta = new Vector2(520f, 192f);

            var bg = MenuUiFactory.CreatePanel(holder, "CrestBg", new Color(0.055f, 0.040f, 0.036f, 0.74f), true);
            bg.anchorMin = new Vector2(0.14f, 0.05f);
            bg.anchorMax = new Vector2(0.86f, 0.96f);
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;
            var bgOutline = bg.GetComponent<Outline>();
            if (bgOutline != null) bgOutline.effectColor = new Color(0.72f, 0.54f, 0.28f, 0.78f);

            _subtitleText = MenuUiFactory.CreateText(holder, "Subtitle", "НАЧАЛО МАТЧА", 22, new Color(0.86f, 0.76f, 0.56f, 0.95f), TextAnchor.UpperCenter, FontStyle.Bold);
            _subtitleText.rectTransform.anchorMin = new Vector2(0f, 0.70f);
            _subtitleText.rectTransform.anchorMax = new Vector2(1f, 0.95f);
            _subtitleText.rectTransform.offsetMin = Vector2.zero;
            _subtitleText.rectTransform.offsetMax = new Vector2(0f, -6f);

            _digitText = MenuUiFactory.CreateText(holder, "CountdownDigit", "11", 106, new Color(1.0f, 0.86f, 0.36f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
            _digitText.rectTransform.anchorMin = new Vector2(0f, 0.04f);
            _digitText.rectTransform.anchorMax = new Vector2(1f, 0.76f);
            _digitText.rectTransform.offsetMin = Vector2.zero;
            _digitText.rectTransform.offsetMax = Vector2.zero;
            _digitText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _digitText.verticalOverflow = VerticalWrapMode.Overflow;

            _digitOutline = _digitText.gameObject.AddComponent<Outline>();
            _digitOutline.effectColor = new Color(0.12f, 0.05f, 0.02f, 0.95f);
            _digitOutline.effectDistance = new Vector2(3f, -3f);

            var shadow = _digitText.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(4f, -6f);
        }

        private void LockLocalPlayerAndHud()
        {
            MageMovementController mv = FindLocalMovementController();
            if (mv != null)
            {
                _lockedMovement = mv;
                mv.IsMatchCountdownLocked = true;
                mv.AllowLookDuringCountdown = false;
                if (!_switchedToPlayerCamera && mv.PlayerCamera != null && mv.PlayerCamera.enabled)
                {
                    _suspendedPlayerCam = mv.PlayerCamera;
                    _suspendedPlayerCam.enabled = false;
                }
            }

            // Never clear _temporarilyHiddenCanvases when re-locking after late NetworkPlayer spawn!
            // Clearing here would drop MultiplayerMatchCanvas from the restore list permanently!
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
            {
                if (c == null || c == _countdownCanvas) continue;
                string n = c.gameObject.name;
                if (n.Contains("Hud") || n.Contains("HUD") || n.Contains("MultiplayerMatchCanvas"))
                {
                    if (c.enabled)
                    {
                        c.enabled = false;
                        if (!_temporarilyHiddenCanvases.Contains(c))
                        {
                            _temporarilyHiddenCanvases.Add(c);
                        }
                    }
                }
            }
        }

        private void SwitchToPlayerCameraForFinalThreeSeconds()
        {
            if (_switchedToPlayerCamera) return;
            _switchedToPlayerCamera = true;
            _cutFlashAlpha = 0.75f;

            // Destroy flythrough camera & hand view immediately to the player's own FPS camera!
            if (_flythroughCam != null)
            {
                _flythroughCam.enabled = false;
                Destroy(_flythroughCam.gameObject);
                _flythroughCam = null;
            }

            if (_suspendedPlayerCam != null)
            {
                _suspendedPlayerCam.enabled = true;
                _suspendedPlayerCam = null;
            }
            else
            {
                var mv = FindLocalMovementController();
                if (mv != null && mv.PlayerCamera != null) mv.PlayerCamera.enabled = true;
            }

            // Player can look around in anticipation, while movement & casting stay strictly locked until 0!
            var localMv = _lockedMovement != null ? _lockedMovement : FindLocalMovementController();
            if (localMv != null)
            {
                _lockedMovement = localMv;
                localMv.IsMatchCountdownLocked = true;
                localMv.AllowLookDuringCountdown = true;
                localMv.SetCursorLocked(true);
            }

            if (_subtitleText != null)
            {
                _subtitleText.text = "ПРИГОТОВИТЬСЯ К БОЮ!";
                _subtitleText.color = new Color(1.0f, 0.72f, 0.32f, 1f);
            }
        }

        private static MageMovementController FindLocalMovementController()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                var localObj = NetworkManager.Singleton.LocalClient?.PlayerObject;
                if (localObj != null) return localObj.GetComponent<MageMovementController>();
                return null;
            }
            foreach (var mv in FindObjectsByType<MageMovementController>(FindObjectsInactive.Exclude))
            {
                if (mv != null && mv.gameObject.activeInHierarchy) return mv;
            }
            return null;
        }

        private void Update()
        {
            if (!_isActive) return;

            if (_lockedMovement == null)
            {
                LockLocalPlayerAndHud();
            }
            else if (!_switchedToPlayerCamera && _suspendedPlayerCam != null && _suspendedPlayerCam.enabled)
            {
                _suspendedPlayerCam.enabled = false;
            }

            bool isNet = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            var lobby = LobbyAndMatchManager.Instance;

            float remaining;
            if (isNet && lobby != null && lobby.IsSpawned)
            {
                remaining = lobby.MatchCountdownRemaining.Value;
                if (remaining <= 0f && _elapsed < 0.35f)
                {
                    remaining = countdownDuration;
                }
            }
            else
            {
                _soloRemaining -= Time.deltaTime;
                remaining = _soloRemaining;
            }

            _elapsed += Time.deltaTime;

            // Fade shot-cut flash smoothly back to 0
            if (_cutFlashOverlay != null && _cutFlashAlpha > 0.001f)
            {
                _cutFlashAlpha = Mathf.MoveTowards(_cutFlashAlpha, 0f, Time.deltaTime * 3.8f);
                _cutFlashOverlay.color = new Color(0f, 0f, 0f, _cutFlashAlpha);
            }

            // Last 3 seconds: switch to player FPS camera + play synchronized "начало матча" ("Три! Два! Один! Надерите им зад!")
            if (remaining <= playerCameraSwitchThreshold + 0.03f)
            {
                if (!_switchedToPlayerCamera)
                {
                    SwitchToPlayerCameraForFinalThreeSeconds();
                }
                if (!_playedStartVoice)
                {
                    _playedStartVoice = true;
                    if (enableAnnouncerVoice)
                    {
                        MatchAnnouncerAudio.Play(AnnouncerLine.MatchStart);
                    }
                }
            }
            else if (_flythroughCam != null && flythroughShots != null && flythroughShots.Length > 0)
            {
                // Cycle through multiple cinematic map flythrough shots during the first 8 seconds!
                float flyElapsed = Mathf.Max(0f, countdownDuration - remaining);
                float perShot = Mathf.Max(1.0f, shotDurationSeconds);
                int shotIdx = Mathf.Clamp(Mathf.FloorToInt(flyElapsed / perShot), 0, flythroughShots.Length - 1);
                float shotT = Mathf.Clamp01((flyElapsed - shotIdx * perShot) / perShot);
                float smooth = shotT * shotT * (3f - 2f * shotT);

                if (shotIdx != _lastShotIndex)
                {
                    if (_lastShotIndex >= 0) _cutFlashAlpha = 0.65f;
                    _lastShotIndex = shotIdx;
                    if (_subtitleText != null)
                    {
                        string lbl = flythroughShots[shotIdx].label;
                        _subtitleText.text = string.IsNullOrEmpty(lbl) ? "НАЧАЛО МАТЧА" : lbl;
                    }
                }

                var s = flythroughShots[shotIdx];
                _flythroughCam.transform.position = Vector3.Lerp(s.startPos, s.endPos, smooth);
                Vector3 lookTarget = Vector3.Lerp(s.lookAtStart, s.lookAtEnd, smooth);
                _flythroughCam.transform.LookAt(lookTarget);
                _flythroughCam.fieldOfView = s.fov > 10f ? s.fov : defaultCameraFov;
            }

            // Update top-center countdown digits (11 -> 10 -> ... -> 3 -> 2 -> 1 -> 0)
            int digit = Mathf.CeilToInt(Mathf.Max(0f, remaining));
            if (digit != _lastShownDigit && digit > 0)
            {
                _lastShownDigit = digit;
                _digitPopTimer = 0f;
                if (_digitText != null)
                {
                    _digitText.text = digit.ToString();
                    _digitText.color = digit <= 3
                        ? new Color(1.0f, 0.56f, 0.20f, 1f)
                        : new Color(1.0f, 0.86f, 0.36f, 1f);
                }
            }

            _digitPopTimer += Time.deltaTime;
            if (_digitText != null)
            {
                float popT = Mathf.Clamp01(_digitPopTimer / 0.26f);
                float startScale = _lastShownDigit <= 3 ? 1.52f : 1.32f;
                float scale = Mathf.Lerp(startScale, 1.0f, 1f - Mathf.Pow(1f - popT, 3f));
                _digitText.rectTransform.localScale = Vector3.one * scale;
            }

            if (remaining <= 0f)
            {
                EndCountdown();
            }
        }

        private void EndCountdown()
        {
            if (!_isActive) return;
            _isActive = false;
            _hasFinished = true;

            if (_flythroughCam != null)
            {
                _flythroughCam.enabled = false;
                Destroy(_flythroughCam.gameObject);
                _flythroughCam = null;
            }

            if (_countdownCanvas != null)
            {
                Destroy(_countdownCanvas.gameObject);
                _countdownCanvas = null;
            }

            if (_suspendedPlayerCam != null)
            {
                _suspendedPlayerCam.enabled = true;
                _suspendedPlayerCam = null;
            }
            else
            {
                var mv = FindLocalMovementController();
                if (mv != null && mv.PlayerCamera != null) mv.PlayerCamera.enabled = true;
            }

            if (_lockedMovement != null)
            {
                _lockedMovement.IsMatchCountdownLocked = false;
                _lockedMovement.AllowLookDuringCountdown = false;
                _lockedMovement.SetCursorLocked(true);
                _lockedMovement = null;
            }
            else
            {
                var mv = FindLocalMovementController();
                if (mv != null)
                {
                    mv.IsMatchCountdownLocked = false;
                    mv.AllowLookDuringCountdown = false;
                    mv.SetCursorLocked(true);
                }
            }

            for (int i = 0; i < _temporarilyHiddenCanvases.Count; i++)
            {
                if (_temporarilyHiddenCanvases[i] != null)
                {
                    _temporarilyHiddenCanvases[i].enabled = true;
                }
            }
            _temporarilyHiddenCanvases.Clear();
        }
    }
}
