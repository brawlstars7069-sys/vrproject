using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using MageArena.Audio;
using MageArena.Combat;
using MageArena.Magic;
using MageArena.Movement;
using MageArena.Multiplayer;
using MageArena.UI;
using MageArena.Visuals;

namespace MageArena.World
{
    /// <summary>
    /// Interactive Night Club DJ Booth controller & Dark-Fantasy DJ Mixing UI:
    /// - Approach the DJ booth and press [F] to step smoothly behind the decks facing out over the dancefloor.
    /// - Locks movement, combat, spells, and emotes until [F] is pressed again (or until the DJ is killed!).
    /// - Opens a cohesive Dark-Fantasy styled DJ Console panel (ckazka font + bronze-obsidian frame):
    ///     * Now-playing song title
    ///     * Play / Pause, Previous / Next / Random track
    ///     * Interactive track Seek/Scrub timeline + MM:SS timer
    ///     * Speaker Volume control
    ///     * Real-time 3-Band Equalizer (Bass / Mid / Treble sliders + animated live visualizer + Reset EQ)
    /// - While DJing, the character remains fully targetable & killable by other players; upon death the booth
    ///   instantly frees so any other player can take over!
    /// </summary>
    public class ClubDjBoothInteractable : MonoBehaviour
    {
        [Header("DJ Stand Placement")]
        [SerializeField] private Transform djStandPoint;
        [SerializeField] private float interactRadius = 3.25f;

        private Canvas _canvas;
        private GameObject _promptRoot;
        private Text _promptText;

        private RectTransform _djPanel;
        private Text _trackTitleText;
        private Text _timeText;
        private Button _playPauseBtn;
        private Text _playPauseLabel;
        private Slider _seekSlider;
        private Slider _volumeSlider;
        private Text _volumeValueText;
        private Slider _bassSlider;
        private Text _bassValueText;
        private Slider _midSlider;
        private Text _midValueText;
        private Slider _trebleSlider;
        private Text _trebleValueText;
        private Image[] _eqVisBars;
        private Image[] _lightModeBtnBgs;
        private Outline[] _lightModeBtnOutlines;
        private Text[] _lightModeBtnLabels;

        private bool _localInDjMode;
        private bool _boothSnapSettled;
        private Vector3 _settledBoothPos;
        private bool _waitingForServerExitAck;
        private float _exitAckTimeout;
        private float _enterRequestCooldown;
        private bool _suppressSliderEvents;
        private float _seekSendCooldown;

        private MageMovementController _localMove;
        private SpellCasterController _localCaster;
        private CombatTarget _localTarget;
        private NetworkPlayerController _localNetPlayer;
        private MageVisualSync _localVisualSync;
        private PauseMenuController _pauseMenu;

        public bool IsLocalPlayerDjing => _localInDjMode;

        public void ConfigureInEditor(Transform standPoint)
        {
            djStandPoint = standPoint;
        }

        private void Awake()
        {
            if (djStandPoint == null)
            {
                var sp = new GameObject("DJ_StandPoint");
                sp.transform.SetParent(transform, false);
                // Booth local rotY = 180 (front faces -Z dancefloor), so rear DJ stand spot is +1.16m behind center (clear of Col_DJ_Booth + player radius)!
                sp.transform.localPosition = new Vector3(0f, 0.08f, -1.16f);
                sp.transform.localRotation = Quaternion.identity;
                djStandPoint = sp.transform;
            }

            MenuUiFactory.EnsureEventSystem();
            BuildDjUi();
        }

        private void OnDestroy()
        {
            if (_localInDjMode)
            {
                ReleaseLocalDjState(notifyAudioSystem: true);
            }
            if (_canvas != null) Destroy(_canvas.gameObject);
        }

        private void Update()
        {
            var audioSys = ClubAudioSystem.Instance;
            if (audioSys == null) return;

            ResolveLocalPlayer();
            if (_localMove == null)
            {
                SetPromptVisible(false, "");
                if (_localInDjMode) ReleaseLocalDjState(notifyAudioSystem: true);
                return;
            }

            bool isDead = IsLocalPlayerDead();
            bool isPaused = _pauseMenu != null && _pauseMenu.IsPaused;
            bool inCountdown = _localMove.IsMatchCountdownLocked;
            bool matchOver = (LobbyAndMatchManager.Instance != null &&
                              LobbyAndMatchManager.Instance.Phase.Value == MatchPhase.MatchOver)
                          || (ClubKothZone.Instance != null && ClubKothZone.Instance.IsSoloMatchOver);

            // Check if server just granted or revoked our DJ slot (networked handshake!)
            bool audioSaysIAmDj = audioSys.IsLocalPlayerActiveDj();

            if (_enterRequestCooldown > 0f) _enterRequestCooldown -= Time.deltaTime;
            if (_waitingForServerExitAck)
            {
                _exitAckTimeout -= Time.deltaTime;
                if (!audioSaysIAmDj || _exitAckTimeout <= 0f)
                {
                    _waitingForServerExitAck = false;
                }
            }

            if (_localInDjMode)
            {
                // Auto-exit immediately if killed, match ended, or server revoked our slot!
                if (isDead || matchOver || !audioSaysIAmDj)
                {
                    ReleaseLocalDjState(notifyAudioSystem: isDead || matchOver);
                    SetPromptVisible(false, "");
                    return;
                }

                // Keep player snapped smoothly behind the DJ console facing out across the dancefloor
                AnchorLocalPlayerAtBooth();

                // Toggle DJ panel cleanly off when Esc PauseMenu is open, back on when resumed
                if (_djPanel != null) _djPanel.gameObject.SetActive(!isPaused);
                SetPromptVisible(false, "");

                if (!isPaused)
                {
                    // Ensure cursor stays free to operate sliders/buttons while DJing
                    if (_localMove.IsCursorLocked)
                    {
                        _localMove.SetCursorLocked(false);
                    }

                    // Press [F] again to leave the DJ booth!
                    var kb = Keyboard.current;
                    if (kb != null && kb.fKey.wasPressedThisFrame)
                    {
                        ReleaseLocalDjState(notifyAudioSystem: true);
                        return;
                    }

                    RefreshDjPanelReadouts(audioSys);
                }
                return;
            }

            // Not yet in local DJ mode: did server just approve our enter request?
            // Guarded by !_waitingForServerExitAck so a client pressing [F] to exit never teleports back during Radmin RTT!
            if (audioSaysIAmDj && !_waitingForServerExitAck && !isDead && !matchOver && !inCountdown)
            {
                EnterLocalDjState();
                return;
            }

            // Hide DJ panel when not DJing
            if (_djPanel != null && _djPanel.gameObject.activeSelf)
            {
                _djPanel.gameObject.SetActive(false);
            }

            if (isDead || isPaused || inCountdown || matchOver)
            {
                SetPromptVisible(false, "");
                return;
            }

            // Distance check to DJ stand point (or booth center)
            Vector3 standPos = djStandPoint != null ? djStandPoint.position : transform.position;
            Vector3 playerPos = _localMove.transform.position;
            float dist = Vector3.Distance(playerPos, standPos);
            float distCenter = Vector3.Distance(playerPos, transform.position);
            bool inRange = Mathf.Min(dist, distCenter) <= interactRadius;

            if (!inRange)
            {
                SetPromptVisible(false, "");
                return;
            }

            if (audioSys.HasActiveDj && !audioSaysIAmDj)
            {
                string djName = string.IsNullOrEmpty(audioSys.ActiveDjName) ? "Другой игрок" : audioSys.ActiveDjName;
                SetPromptVisible(true, $"За пультом: {djName}");
                return;
            }

            SetPromptVisible(true, "[F] Встать за диджейский пульт");

            var kbNow = Keyboard.current;
            if (kbNow != null && kbNow.fKey.wasPressedThisFrame && _localMove.IsCursorLocked && _enterRequestCooldown <= 0f && !_waitingForServerExitAck)
            {
                _enterRequestCooldown = 0.25f;
                audioSys.RequestEnterDj(GameSettings.PlayerName);
                // In offline solo mode, enter immediately on the same frame!
                if (!audioSys.IsNetworked && audioSys.IsLocalPlayerActiveDj())
                {
                    EnterLocalDjState();
                }
            }
        }

        private void EnterLocalDjState()
        {
            _localInDjMode = true;
            _boothSnapSettled = false;
            if (_localMove != null)
            {
                _localMove.IsDjing = true;
                _localMove.Emotes.Play(MageEmote.None);
                _localMove.SetCursorLocked(false);
            }
            if (_localCaster != null) _localCaster.IsDjing = true;
            if (_localVisualSync != null) _localVisualSync.SetLocalDjing(true);

            AnchorLocalPlayerAtBooth(snapImmediate: true);

            if (_djPanel != null) _djPanel.gameObject.SetActive(true);
            SetPromptVisible(false, "");

            var audioSys = ClubAudioSystem.Instance;
            if (audioSys != null) RefreshDjPanelReadouts(audioSys, forceSliders: true);
        }

        private void ReleaseLocalDjState(bool notifyAudioSystem)
        {
            _localInDjMode = false;
            _boothSnapSettled = false;
            if (_djPanel != null) _djPanel.gameObject.SetActive(false);

            if (_localMove != null)
            {
                _localMove.IsDjing = false;
                bool isPaused = _pauseMenu != null && _pauseMenu.IsPaused;
                bool isDead = IsLocalPlayerDead();
                if (!isPaused && !isDead)
                {
                    _localMove.SetCursorLocked(true);
                }
            }
            if (_localCaster != null) _localCaster.IsDjing = false;
            if (_localVisualSync != null) _localVisualSync.SetLocalDjing(false);

            if (notifyAudioSystem)
            {
                var sys = ClubAudioSystem.Instance;
                if (sys != null)
                {
                    if (sys.IsNetworked)
                    {
                        _waitingForServerExitAck = true;
                        _exitAckTimeout = 1.5f;
                    }
                    sys.RequestExitDj();
                }
            }
        }

        private void AnchorLocalPlayerAtBooth(bool snapImmediate = false)
        {
            if (_localMove == null || djStandPoint == null) return;

            var cc = _localMove.GetComponent<CharacterController>();
            float targetYaw = djStandPoint.eulerAngles.y;

            if (snapImmediate || !_boothSnapSettled)
            {
                _settledBoothPos = ComputeSafeStandPosition(cc);
                bool wasEn = cc != null && cc.enabled;
                if (cc != null) cc.enabled = false;
                _localMove.transform.position = _settledBoothPos;
                if (cc != null) cc.enabled = wasEn;
                _boothSnapSettled = true;
            }
            else
            {
                // Only re-anchor if something displaced the player far from the DJ stand (e.g. a knockback spell).
                // Never toggle CharacterController or pull into adjacent booth colliders every frame — prevents 60Hz camera jitter!
                Vector3 delta = _localMove.transform.position - _settledBoothPos;
                delta.y = 0f;
                if (delta.sqrMagnitude > 0.16f * 0.16f)
                {
                    bool wasEn = cc != null && cc.enabled;
                    if (cc != null) cc.enabled = false;
                    _localMove.transform.position = Vector3.MoveTowards(_localMove.transform.position, _settledBoothPos, 6f * Time.deltaTime);
                    if (cc != null) cc.enabled = wasEn;
                }
            }

            // Smoothly orient character & camera straight forward over the DJ console looking across the dancefloor!
            float curYaw = _localMove.transform.eulerAngles.y;
            float newYaw = snapImmediate ? targetYaw : Mathf.LerpAngle(curYaw, targetYaw, Mathf.Clamp01(Time.deltaTime * 12f));
            _localMove.SetDjCameraPose(newYaw, pitchDegrees: 9f);
        }

        private Vector3 ComputeSafeStandPosition(CharacterController cc)
        {
            Vector3 basePos = djStandPoint.position;
            Vector3 backDir = -djStandPoint.forward;
            backDir.y = 0f;
            if (backDir.sqrMagnitude < 0.001f) backDir = Vector3.forward;
            backDir.Normalize();

            float radius = cc != null ? cc.radius + cc.skinWidth + 0.04f : 0.52f;
            float height = cc != null ? Mathf.Max(1.6f, cc.height) : 2.0f;
            float skin = cc != null ? cc.skinWidth : 0.08f;
            int solidMask = ~(1 << 2); // Ignore Player layer (IgnoreRaycast / layer 2)

            // Snap Y cleanly to stage deck top + skinWidth so CharacterController never penetrates the deck below
            if (Physics.Raycast(basePos + Vector3.up * 1.1f, Vector3.down, out RaycastHit floorHit, 2.2f, solidMask, QueryTriggerInteraction.Ignore))
            {
                basePos.y = floorHit.point.y + skin;
            }

            // Ensure the player capsule has 100% clearance from Col_DJ_Booth (and any pushed physical props!)
            for (int step = 0; step <= 8; step++)
            {
                Vector3 candidate = basePos + backDir * (step * 0.08f);
                Vector3 p0 = candidate + Vector3.up * (radius + 0.08f);
                Vector3 p1 = candidate + Vector3.up * Mathf.Max(radius + 0.12f, height - radius);
                if (!Physics.CheckCapsule(p0, p1, radius, solidMask, QueryTriggerInteraction.Ignore))
                {
                    return candidate;
                }
            }

            return basePos;
        }

        private void ResolveLocalPlayer()
        {
            if (_pauseMenu == null) _pauseMenu = FindAnyObjectByType<PauseMenuController>();

            // Prefer local owned NetworkPlayerController in Multiplayer!
            if (_localNetPlayer != null && _localNetPlayer.IsSpawned && _localNetPlayer.IsOwner && _localMove != null)
                return;

            var netPlayers = FindObjectsByType<NetworkPlayerController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < netPlayers.Length; i++)
            {
                if (netPlayers[i] != null && netPlayers[i].IsSpawned && netPlayers[i].IsOwner)
                {
                    BindLocalPlayer(netPlayers[i].gameObject, netPlayers[i]);
                    return;
                }
            }

            if (_localMove != null && _localMove.gameObject.activeInHierarchy) return;

            // Offline Solo fallback
            var moves = FindObjectsByType<MageMovementController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < moves.Length; i++)
            {
                if (moves[i] != null && moves[i].enabled && moves[i].gameObject.activeInHierarchy)
                {
                    BindLocalPlayer(moves[i].gameObject, moves[i].GetComponent<NetworkPlayerController>());
                    return;
                }
            }
        }

        private void BindLocalPlayer(GameObject go, NetworkPlayerController netPlayer)
        {
            _localNetPlayer = netPlayer;
            _localMove = go.GetComponent<MageMovementController>();
            _localCaster = go.GetComponent<SpellCasterController>();
            _localTarget = go.GetComponent<CombatTarget>();
            _localVisualSync = go.GetComponentInChildren<MageVisualSync>(true);
        }

        private bool IsLocalPlayerDead()
        {
            if (_localNetPlayer != null && _localNetPlayer.IsSpawned)
                return _localNetPlayer.IsDead.Value;
            if (_localTarget != null && _localTarget.Model != null)
                return _localTarget.Model.CurrentHp <= 0f;
            return false;
        }

        private void SetPromptVisible(bool visible, string text)
        {
            if (_promptRoot != null && _promptRoot.activeSelf != visible)
                _promptRoot.SetActive(visible);
            if (visible && _promptText != null && _promptText.text != text)
                _promptText.text = text;
        }

        // =========================================================================
        // DARK-FANTASY DJ MIXER CONTROL PANEL UI (CKAZKA FONT + BRONZE OBSIDIAN)
        // =========================================================================
        private void BuildDjUi()
        {
            _canvas = MenuUiFactory.CreateOverlayCanvas("ClubDjBoothCanvas", 75);

            // 1. Floating [F] Interaction Prompt (Bottom-Center)
            var promptRt = MenuUiFactory.CreatePanel(_canvas.transform, "DjInteractPrompt", new Color(0.07f, 0.055f, 0.045f, 0.88f), withBorder: true);
            promptRt.anchorMin = new Vector2(0.5f, 0f);
            promptRt.anchorMax = new Vector2(0.5f, 0f);
            promptRt.pivot = new Vector2(0.5f, 0f);
            promptRt.anchoredPosition = new Vector2(0f, 152f);
            promptRt.sizeDelta = new Vector2(460f, 52f);
            _promptRoot = promptRt.gameObject;

            _promptText = MenuUiFactory.CreateText(promptRt, "PromptLabel", "[F] Встать за диджейский пульт", 22, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _promptText.rectTransform.anchorMin = Vector2.zero;
            _promptText.rectTransform.anchorMax = Vector2.one;
            _promptText.rectTransform.offsetMin = new Vector2(14f, 4f);
            _promptText.rectTransform.offsetMax = new Vector2(-14f, -4f);
            _promptRoot.SetActive(false);

            // 2. Interactive DJ Control Console Panel (Docked lower-right so dancefloor & enemies stay visible!)
            _djPanel = MenuUiFactory.CreatePanel(_canvas.transform, "DjConsolePanel", new Color(0.065f, 0.052f, 0.048f, 0.94f), withBorder: true);
            _djPanel.anchorMin = new Vector2(1f, 0.5f);
            _djPanel.anchorMax = new Vector2(1f, 0.5f);
            _djPanel.pivot = new Vector2(1f, 0.5f);
            _djPanel.anchoredPosition = new Vector2(-30f, -8f);
            _djPanel.sizeDelta = new Vector2(500f, 755f);

            var vlg = _djPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 16, 16);
            vlg.spacing = 8f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header Row: Title + Live Animated Mini Spectrum Bars
            var headerRow = new GameObject("HeaderRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            headerRow.transform.SetParent(_djPanel, false);
            headerRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 38f);
            var hlg = headerRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;

            var hdrTxt = MenuUiFactory.CreateText(headerRow.transform, "Title", "ДИДЖЕЙСКИЙ ПУЛЬТ", 24, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            hdrTxt.rectTransform.sizeDelta = new Vector2(310f, 36f);

            // Mini 7-bar spectrum visualizer
            var visRoot = new GameObject("EqVisualizer", typeof(RectTransform));
            visRoot.transform.SetParent(headerRow.transform, false);
            var visRt = visRoot.GetComponent<RectTransform>();
            visRt.sizeDelta = new Vector2(110f, 32f);
            _eqVisBars = new Image[7];
            Color[] barCols =
            {
                new Color(1.00f, 0.72f, 0.28f),
                new Color(0.95f, 0.45f, 0.78f),
                new Color(0.65f, 0.35f, 1.00f),
                new Color(0.24f, 0.80f, 1.00f),
                new Color(0.65f, 0.35f, 1.00f),
                new Color(0.95f, 0.45f, 0.78f),
                new Color(1.00f, 0.72f, 0.28f),
            };
            for (int i = 0; i < _eqVisBars.Length; i++)
            {
                var bGo = new GameObject($"Bar_{i}", typeof(RectTransform), typeof(Image));
                bGo.transform.SetParent(visRoot.transform, false);
                var bRt = bGo.GetComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0f, 0f);
                bRt.anchorMax = new Vector2(0f, 0f);
                bRt.pivot = new Vector2(0f, 0f);
                bRt.anchoredPosition = new Vector2(i * 15f, 2f);
                bRt.sizeDelta = new Vector2(10f, 10f);
                var img = bGo.GetComponent<Image>();
                img.color = barCols[i];
                img.raycastTarget = false;
                _eqVisBars[i] = img;
            }

            MenuUiFactory.CreateDivider(_djPanel, "Div1", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.40f), 2f);

            // Now Playing Display Box
            var nowBox = new GameObject("NowPlayingBox", typeof(RectTransform), typeof(Image));
            nowBox.transform.SetParent(_djPanel, false);
            nowBox.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 58f);
            nowBox.GetComponent<Image>().color = new Color(0.04f, 0.035f, 0.055f, 0.85f);
            var nowOut = nowBox.AddComponent<Outline>();
            nowOut.effectColor = new Color(0.75f, 0.56f, 0.30f, 0.45f);

            var npSub = MenuUiFactory.CreateText(nowBox.transform, "Sub", "СЕЙЧАС ИГРАЕТ", 13, MenuUiFactory.TextMuted, TextAnchor.UpperCenter, FontStyle.Normal);
            npSub.rectTransform.anchorMin = new Vector2(0f, 0.52f);
            npSub.rectTransform.anchorMax = new Vector2(1f, 1f);
            npSub.rectTransform.offsetMin = new Vector2(8f, 0f);
            npSub.rectTransform.offsetMax = new Vector2(-8f, -4f);

            _trackTitleText = MenuUiFactory.CreateText(nowBox.transform, "TrackName", "♫ Загрузка...", 20, MenuUiFactory.AccentGold, TextAnchor.LowerCenter, FontStyle.Bold);
            _trackTitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _trackTitleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            _trackTitleText.rectTransform.anchorMax = new Vector2(1f, 0.62f);
            _trackTitleText.rectTransform.offsetMin = new Vector2(10f, 5f);
            _trackTitleText.rectTransform.offsetMax = new Vector2(-10f, 0f);

            // Seek / Timeline Scrub Bar + MM:SS Timer
            CreateCompactSliderRow(_djPanel, "Перемотка трека", 0f, 1f, 0f, out _seekSlider, out _timeText, new Color(0.28f, 0.82f, 1.0f));
            _seekSlider.onValueChanged.AddListener(val =>
            {
                if (_suppressSliderEvents) return;
                var sys = ClubAudioSystem.Instance;
                if (sys == null) return;
                float sec = val * sys.CurrentTrackLength;
                if (_timeText != null) _timeText.text = $"{FormatTime(sec)} / {FormatTime(sys.CurrentTrackLength)}";
                if (_seekSendCooldown <= 0f)
                {
                    _seekSendCooldown = 0.06f;
                    sys.SeekToSeconds(sec);
                }
            });

            // Transport Buttons Row: [ ⏮ Пред. ] [ ❚❚ Пауза ] [ ⏭ След. ]
            var btnRow = new GameObject("TransportRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRow.transform.SetParent(_djPanel, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 48f);
            var thlg = btnRow.GetComponent<HorizontalLayoutGroup>();
            thlg.spacing = 10f;
            thlg.childControlWidth = true;
            thlg.childControlHeight = true;
            thlg.childForceExpandWidth = true;

            var prevBtn = CreateDjButton(btnRow.transform, "PrevBtn", "⏮  Пред.", false, out _);
            prevBtn.onClick.AddListener(() => ClubAudioSystem.Instance?.PreviousTrack());

            _playPauseBtn = CreateDjButton(btnRow.transform, "PlayPauseBtn", "❚❚  Пауза", true, out _playPauseLabel);
            _playPauseBtn.onClick.AddListener(() => ClubAudioSystem.Instance?.TogglePlayPause());

            var nextBtn = CreateDjButton(btnRow.transform, "NextBtn", "След.  ⏭", false, out _);
            nextBtn.onClick.AddListener(() => ClubAudioSystem.Instance?.NextTrack());

            MenuUiFactory.CreateDivider(_djPanel, "Div2", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.30f), 1.5f);

            // Speaker Volume Slider
            CreateCompactSliderRow(_djPanel, "Громкость колонок", 0f, 1f, 0.85f, out _volumeSlider, out _volumeValueText, MenuUiFactory.AccentGold);
            _volumeSlider.onValueChanged.AddListener(val =>
            {
                if (_suppressSliderEvents) return;
                if (_volumeValueText != null) _volumeValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                ClubAudioSystem.Instance?.SetClubVolume(val);
            });

            MenuUiFactory.CreateDivider(_djPanel, "Div3", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.30f), 1.5f);

            // 3-Band Real-Time Equalizer Section
            var eqHeader = MenuUiFactory.CreateText(_djPanel, "EqHeader", "ЭКВАЛАЙЗЕР (ЖИВОЙ ЗВУК)", 17, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            eqHeader.rectTransform.sizeDelta = new Vector2(0f, 24f);

            CreateCompactSliderRow(_djPanel, "Басы (LOW)", -12f, 12f, 0f, out _bassSlider, out _bassValueText, new Color(1.0f, 0.42f, 0.25f));
            CreateCompactSliderRow(_djPanel, "Средние (MID)", -12f, 12f, 0f, out _midSlider, out _midValueText, new Color(0.88f, 0.35f, 0.95f));
            CreateCompactSliderRow(_djPanel, "Высокие (HIGH)", -12f, 12f, 0f, out _trebleSlider, out _trebleValueText, new Color(0.26f, 0.84f, 1.0f));

            void PushEq()
            {
                if (_suppressSliderEvents) return;
                float b = _bassSlider.value;
                float m = _midSlider.value;
                float tr = _trebleSlider.value;
                _bassValueText.text = FormatDb(b);
                _midValueText.text = FormatDb(m);
                _trebleValueText.text = FormatDb(tr);
                ClubAudioSystem.Instance?.SetEqualizer(b, m, tr);
            }
            _bassSlider.onValueChanged.AddListener(_ => PushEq());
            _midSlider.onValueChanged.AddListener(_ => PushEq());
            _trebleSlider.onValueChanged.AddListener(_ => PushEq());

            MenuUiFactory.CreateDivider(_djPanel, "Div4", new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.30f), 1.5f);

            // Spotlight Lighting Mode Selector (4 Modes synced across MP & Solo!)
            var lightHeader = MenuUiFactory.CreateText(_djPanel, "LightModeHeader", "РЕЖИМ ПРОЖЕКТОРОВ", 16, MenuUiFactory.AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            lightHeader.rectTransform.sizeDelta = new Vector2(0f, 22f);

            _lightModeBtnBgs = new Image[4];
            _lightModeBtnOutlines = new Outline[4];
            _lightModeBtnLabels = new Text[4];
            string[] modeLabels = { "Обычный", "Попеременный", "Мерцание", "Под басс" };

            for (int rowIdx = 0; rowIdx < 2; rowIdx++)
            {
                var modeRow = new GameObject($"LightModeRow_{rowIdx}", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                modeRow.transform.SetParent(_djPanel, false);
                modeRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 38f);
                var mhlg = modeRow.GetComponent<HorizontalLayoutGroup>();
                mhlg.spacing = 8f;
                mhlg.childControlWidth = true;
                mhlg.childControlHeight = true;
                mhlg.childForceExpandWidth = true;

                for (int colIdx = 0; colIdx < 2; colIdx++)
                {
                    int mIdx = rowIdx * 2 + colIdx;
                    var modeEnum = (ClubLightMode)mIdx;
                    var mBtn = CreateDjButton(modeRow.transform, $"LightModeBtn_{mIdx}", modeLabels[mIdx], mIdx == 0, out var mLbl);
                    mLbl.fontSize = 16;
                    _lightModeBtnBgs[mIdx] = mBtn.GetComponent<Image>();
                    _lightModeBtnOutlines[mIdx] = mBtn.GetComponent<Outline>();
                    _lightModeBtnLabels[mIdx] = mLbl;
                    mBtn.onClick.AddListener(() =>
                    {
                        ClubAudioSystem.Instance?.SetLightMode(modeEnum);
                        UpdateLightModeButtonHighlights(modeEnum);
                    });
                }
            }

            // Bottom Row: Reset EQ + Exit Booth Button ([F])
            var bottomRow = new GameObject("BottomRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            bottomRow.transform.SetParent(_djPanel, false);
            bottomRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 44f);
            var bhlg = bottomRow.GetComponent<HorizontalLayoutGroup>();
            bhlg.spacing = 10f;
            bhlg.childControlWidth = true;
            bhlg.childControlHeight = true;
            bhlg.childForceExpandWidth = true;

            var resetEqBtn = CreateDjButton(bottomRow.transform, "ResetEqBtn", "Сброс EQ", false, out _);
            resetEqBtn.onClick.AddListener(() =>
            {
                ClubAudioSystem.Instance?.SetEqualizer(0f, 0f, 0f);
                RefreshDjPanelReadouts(ClubAudioSystem.Instance, forceSliders: true);
            });

            var exitBtn = CreateDjButton(bottomRow.transform, "ExitDjBtn", "[F] Отойти от пульта", false, out _);
            exitBtn.onClick.AddListener(() => ReleaseLocalDjState(notifyAudioSystem: true));

            _djPanel.gameObject.SetActive(false);
        }

        private void RefreshDjPanelReadouts(ClubAudioSystem sys, bool forceSliders = false)
        {
            if (sys == null) return;
            if (_seekSendCooldown > 0f) _seekSendCooldown -= Time.deltaTime;

            if (_trackTitleText != null) _trackTitleText.text = $"♫  {sys.CurrentTrackTitle}";
            if (_playPauseLabel != null) _playPauseLabel.text = sys.IsPlaying ? "❚❚  Пауза" : "▶  Играть";

            float cur = sys.CurrentPlaybackTime;
            float len = sys.CurrentTrackLength;
            if (_timeText != null) _timeText.text = $"{FormatTime(cur)} / {FormatTime(len)}";

            // Only update seek slider programmatically when user isn't actively dragging mouse on it
            bool draggingMouse = Mouse.current != null && Mouse.current.leftButton.isPressed;
            _suppressSliderEvents = true;
            if (_seekSlider != null && (!draggingMouse || forceSliders))
            {
                _seekSlider.value = len > 0.01f ? Mathf.Clamp01(cur / len) : 0f;
            }
            if (_volumeSlider != null && (!draggingMouse || forceSliders))
            {
                _volumeSlider.value = sys.ClubVolume;
                if (_volumeValueText != null) _volumeValueText.text = $"{Mathf.RoundToInt(sys.ClubVolume * 100f)}%";
            }
            if (_bassSlider != null && (!draggingMouse || forceSliders))
            {
                _bassSlider.value = sys.EqBass;
                _bassValueText.text = FormatDb(sys.EqBass);
            }
            if (_midSlider != null && (!draggingMouse || forceSliders))
            {
                _midSlider.value = sys.EqMid;
                _midValueText.text = FormatDb(sys.EqMid);
            }
            if (_trebleSlider != null && (!draggingMouse || forceSliders))
            {
                _trebleSlider.value = sys.EqTreble;
                _trebleValueText.text = FormatDb(sys.EqTreble);
            }
            _suppressSliderEvents = false;

            UpdateLightModeButtonHighlights(sys.CurrentLightMode);

            // Animate live mini EQ spectrum bars reacting to real audio + EQ gains!
            if (_eqVisBars != null)
            {
                float energy = sys.IsPlaying ? Mathf.Max(0.18f, sys.CurrentBeatEnergy * 0.85f + sys.CurrentRmsEnergy * 0.55f) : 0.06f;
                float t = Time.time;
                for (int i = 0; i < _eqVisBars.Length; i++)
                {
                    if (_eqVisBars[i] == null) continue;
                    float bandBoost = i <= 1 ? (1f + sys.EqBass / 24f)
                        : (i <= 4 ? (1f + sys.EqMid / 24f) : (1f + sys.EqTreble / 24f));
                    float wave = sys.IsPlaying
                        ? (0.45f + 0.55f * Mathf.Abs(Mathf.Sin(t * (7.2f + i * 1.4f) + i * 0.9f)))
                        : 0.15f;
                    float h = Mathf.Clamp(4f + energy * wave * bandBoost * 26f, 4f, 30f);
                    var rt = _eqVisBars[i].rectTransform;
                    rt.sizeDelta = new Vector2(10f, h);
                }
            }
        }

        private void UpdateLightModeButtonHighlights(ClubLightMode activeMode)
        {
            if (_lightModeBtnBgs == null) return;
            int activeIdx = (int)activeMode;
            for (int i = 0; i < _lightModeBtnBgs.Length; i++)
            {
                bool active = i == activeIdx;
                if (_lightModeBtnBgs[i] != null)
                {
                    _lightModeBtnBgs[i].color = active
                        ? new Color(0.50f, 0.34f, 0.14f, 0.98f)
                        : new Color(0.14f, 0.115f, 0.105f, 0.94f);
                }
                if (_lightModeBtnOutlines != null && _lightModeBtnOutlines[i] != null)
                {
                    _lightModeBtnOutlines[i].effectColor = active ? MenuUiFactory.AccentGold : MenuUiFactory.PanelBorder;
                }
                if (_lightModeBtnLabels != null && _lightModeBtnLabels[i] != null)
                {
                    _lightModeBtnLabels[i].color = active ? MenuUiFactory.AccentGold : MenuUiFactory.TextPrimary;
                }
            }
        }

        private static void CreateCompactSliderRow(
            Transform parent, string label, float min, float max, float initial,
            out Slider slider, out Text valueText, Color fillColor)
        {
            var block = new GameObject($"Row_{label}", typeof(RectTransform), typeof(VerticalLayoutGroup));
            block.transform.SetParent(parent, false);
            block.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 48f);
            var bv = block.GetComponent<VerticalLayoutGroup>();
            bv.spacing = 4f;
            bv.childControlWidth = true;
            bv.childControlHeight = false;
            bv.childForceExpandWidth = true;

            var top = new GameObject("Top", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            top.transform.SetParent(block.transform, false);
            top.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 20f);
            var th = top.GetComponent<HorizontalLayoutGroup>();
            th.childControlWidth = true;
            th.childControlHeight = true;
            th.childForceExpandWidth = true;

            MenuUiFactory.CreateText(top.transform, "Lbl", label, 16, MenuUiFactory.TextPrimary, TextAnchor.MiddleLeft);
            valueText = MenuUiFactory.CreateText(top.transform, "Val", "", 16, MenuUiFactory.AccentGold, TextAnchor.MiddleRight, FontStyle.Bold);

            var sGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sGo.transform.SetParent(block.transform, false);
            sGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 22f);

            var bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(sGo.transform, false);
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.30f);
            bgRt.anchorMax = new Vector2(1f, 0.70f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bg.GetComponent<Image>().color = new Color(0.16f, 0.13f, 0.12f, 0.95f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(sGo.transform, false);
            var faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.30f);
            faRt.anchorMax = new Vector2(1f, 0.70f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(fillArea.transform, false);
            var fRt = fill.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            fill.GetComponent<Image>().color = fillColor;

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(sGo.transform, false);
            var haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(8f, 0f);
            haRt.offsetMax = new Vector2(-8f, 0f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(handleArea.transform, false);
            handle.GetComponent<RectTransform>().sizeDelta = new Vector2(16f, 22f);
            handle.GetComponent<Image>().color = MenuUiFactory.TextPrimary;

            slider = sGo.GetComponent<Slider>();
            slider.fillRect = fRt;
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = initial;
        }

        private static Button CreateDjButton(Transform parent, string name, string label, bool accent, out Text labelText)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = accent ? new Color(0.45f, 0.31f, 0.14f, 0.96f) : new Color(0.16f, 0.13f, 0.12f, 0.94f);
            var outline = go.AddComponent<Outline>();
            outline.effectColor = accent ? MenuUiFactory.AccentGold : MenuUiFactory.PanelBorder;
            outline.effectDistance = new Vector2(1.2f, -1.2f);

            var btn = go.GetComponent<Button>();
            var cols = btn.colors;
            cols.normalColor = Color.white;
            cols.highlightedColor = new Color(1.18f, 1.12f, 1.04f, 1f);
            cols.pressedColor = new Color(0.76f, 0.72f, 0.68f, 1f);
            btn.colors = cols;
            btn.targetGraphic = img;

            labelText = MenuUiFactory.CreateText(go.transform, "Lbl", label, 18, accent ? MenuUiFactory.AccentGold : MenuUiFactory.TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            labelText.rectTransform.anchorMin = Vector2.zero;
            labelText.rectTransform.anchorMax = Vector2.one;
            labelText.rectTransform.offsetMin = new Vector2(6f, 0f);
            labelText.rectTransform.offsetMax = new Vector2(-6f, 0f);
            return btn;
        }

        private static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{s / 60:00}:{s % 60:00}";
        }

        private static string FormatDb(float db)
        {
            int v = Mathf.RoundToInt(db);
            return v > 0 ? $"+{v} дБ" : $"{v} дБ";
        }
    }
}
