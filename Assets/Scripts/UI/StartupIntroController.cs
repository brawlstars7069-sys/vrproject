using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;
using Unity.Scripting.LifecycleManagement;
using MageArena.Audio;

namespace MageArena.UI
{
    /// <summary>
    /// Plays the launch splash intro video once on game startup, then transitions smoothly
    /// via a cinematic fade-in from black ("выход из затемнения") into the Main Menu.
    /// Automatically pauses menu music until the fade-in begins so audio never overlaps.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    [NoAutoStaticsCleanup]
    public class StartupIntroController : MonoBehaviour
    {
        [Header("Intro Video")]
        [SerializeField] private VideoClip introClip;
        [SerializeField] private float fadeFromBlackIntoVideoDuration = 0.22f;
        [SerializeField] private float fadeToBlackAfterVideoDuration = 0.35f;
        [SerializeField] private float holdBlackDuration = 0.22f;
        [SerializeField] private float fadeInMenuDuration = 1.65f;
        [SerializeField] private bool allowSkipWithKey = true;
        [SerializeField] private float minSecondsBeforeSkip = 0.85f;

        private static bool _hasPlayedThisLaunch;
        public static bool IsIntroActive { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _hasPlayedThisLaunch = false;
            IsIntroActive = false;
        }

        private enum IntroPhase
        {
            None,
            Preparing,
            Playing,
            FadeToBlack,
            HoldBlack,
            FadeInMenu,
            Finished
        }

        private IntroPhase _phase = IntroPhase.None;
        private float _phaseTimer;
        private float _playElapsed;
        private float _videoDuration = 12f;

        private Canvas _overlayCanvas;
        private CanvasGroup _overlayGroup;
        private Image _blackBackdrop;
        private RawImage _videoDisplay;
        private AspectRatioFitter _aspectFitter;
        private Image _fadeCurtain;

        private VideoPlayer _videoPlayer;
        private AudioSource _videoAudio;
        private RenderTexture _renderTex;

        private void Awake()
        {
            if (_hasPlayedThisLaunch || introClip == null)
            {
                IsIntroActive = false;
                return;
            }

            _hasPlayedThisLaunch = true;
            IsIntroActive = true;
            BuildOverlayAndStartVideo();
        }

        private void BuildOverlayAndStartVideo()
        {
            // Topmost fullscreen overlay above MainMenuCanvas (sortingOrder 10)
            var canvasGo = new GameObject("StartupIntroCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            canvasGo.transform.SetParent(transform, false);
            _overlayCanvas = canvasGo.GetComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = 9999;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _overlayGroup = canvasGo.GetComponent<CanvasGroup>();
            _overlayGroup.alpha = 1f;
            _overlayGroup.blocksRaycasts = true;
            _overlayGroup.interactable = true;

            // 1) Pure black backdrop behind the video (letterboxing + pre-roll)
            _blackBackdrop = CreateFullScreenImage(canvasGo.transform, "BlackBackdrop", Color.black);
            _blackBackdrop.raycastTarget = true;

            // 2) Aspect-preserved video frame
            var videoGo = new GameObject("VideoDisplay", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            videoGo.transform.SetParent(canvasGo.transform, false);
            var vrt = videoGo.GetComponent<RectTransform>();
            vrt.anchorMin = Vector2.zero;
            vrt.anchorMax = Vector2.one;
            vrt.offsetMin = Vector2.zero;
            vrt.offsetMax = Vector2.zero;

            _videoDisplay = videoGo.GetComponent<RawImage>();
            _videoDisplay.color = Color.white;
            _videoDisplay.raycastTarget = false;
            _videoDisplay.enabled = false;

            _aspectFitter = videoGo.GetComponent<AspectRatioFitter>();
            _aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            float w = introClip.width > 0 ? introClip.width : 1920f;
            float h = introClip.height > 0 ? introClip.height : 1080f;
            _aspectFitter.aspectRatio = w / Mathf.Max(1f, h);

            // 3) Top black fade curtain for smooth "выход из затемнения"
            _fadeCurtain = CreateFullScreenImage(canvasGo.transform, "FadeCurtain", Color.black);
            _fadeCurtain.raycastTarget = false;

            int texW = Mathf.Clamp((int)w, 320, 3840);
            int texH = Mathf.Clamp((int)h, 180, 2160);
            _renderTex = new RenderTexture(texW, texH, 0, RenderTextureFormat.ARGB32);
            _renderTex.Create();
            _videoDisplay.texture = _renderTex;

            _videoAudio = gameObject.AddComponent<AudioSource>();
            _videoAudio.playOnAwake = false;
            _videoAudio.spatialBlend = 0f;
            _videoAudio.volume = 1f;

            _videoPlayer = gameObject.AddComponent<VideoPlayer>();
            _videoPlayer.playOnAwake = false;
            _videoPlayer.isLooping = false;
            _videoPlayer.clip = introClip;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.targetTexture = _renderTex;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _videoPlayer.SetTargetAudioSource(0, _videoAudio);
            _videoPlayer.skipOnDrop = true;
            _videoPlayer.prepareCompleted += OnVideoPrepared;
            _videoPlayer.loopPointReached += OnVideoFinished;
            _videoPlayer.errorReceived += OnVideoError;

            _videoDuration = introClip.length > 0.1 ? (float)introClip.length : 12f;
            _phase = IntroPhase.Preparing;
            _phaseTimer = 0f;
            _playElapsed = 0f;

            GameMusicPlayer.StopMusic();
            _videoPlayer.Prepare();
        }

        private static Image CreateFullScreenImage(Transform parent, string name, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = col;
            return img;
        }

        private void OnVideoPrepared(VideoPlayer vp)
        {
            if (_phase != IntroPhase.Preparing) return;

            if (vp.width > 0 && vp.height > 0 && _aspectFitter != null)
            {
                _aspectFitter.aspectRatio = (float)vp.width / vp.height;
            }

            _videoDisplay.enabled = true;
            _phase = IntroPhase.Playing;
            _phaseTimer = 0f;
            _playElapsed = 0f;
            vp.Play();
        }

        private void OnVideoFinished(VideoPlayer vp)
        {
            if (_phase == IntroPhase.Playing || _phase == IntroPhase.Preparing)
            {
                BeginFadeToBlack();
            }
        }

        private void OnVideoError(VideoPlayer vp, string message)
        {
            Debug.LogWarning($"[StartupIntro] VideoPlayer error: {message}. Falling back to menu fade-in.");
            BeginFadeToBlack();
        }

        private void BeginFadeToBlack()
        {
            if (_phase == IntroPhase.FadeToBlack || _phase == IntroPhase.HoldBlack || _phase == IntroPhase.FadeInMenu || _phase == IntroPhase.Finished)
                return;

            _phase = IntroPhase.FadeToBlack;
            _phaseTimer = 0f;
        }

        private void Update()
        {
            if (_phase == IntroPhase.None || _phase == IntroPhase.Finished) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _phaseTimer += dt;

            switch (_phase)
            {
                case IntroPhase.Preparing:
                    // Safety timeout in case video decoding stalls on an unsupported system
                    if (_phaseTimer > 4.0f)
                    {
                        BeginFadeToBlack();
                    }
                    break;

                case IntroPhase.Playing:
                    _playElapsed += dt;

                    // Quick fade-in from black at the start of the video so there's zero pop
                    if (_fadeCurtain != null)
                    {
                        float startAlpha = 1f - Mathf.Clamp01(_playElapsed / Mathf.Max(0.01f, fadeFromBlackIntoVideoDuration));
                        _fadeCurtain.color = new Color(0f, 0f, 0f, startAlpha);
                    }

                    // Optional skip with Escape or Space after brief minimum watch window
                    if (allowSkipWithKey && _playElapsed >= minSecondsBeforeSkip)
                    {
                        var kb = Keyboard.current;
                        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                        {
                            BeginFadeToBlack();
                            return;
                        }
                    }

                    // Safety net in case loopPointReached doesn't fire on edge codecs
                    if (_playElapsed >= _videoDuration + 0.6f)
                    {
                        BeginFadeToBlack();
                    }
                    break;

                case IntroPhase.FadeToBlack:
                {
                    float u = Mathf.Clamp01(_phaseTimer / Mathf.Max(0.01f, fadeToBlackAfterVideoDuration));
                    if (_fadeCurtain != null) _fadeCurtain.color = new Color(0f, 0f, 0f, u);
                    if (_videoAudio != null) _videoAudio.volume = 1f - u;

                    if (u >= 1f)
                    {
                        StopAndReleaseVideo();
                        // Remove video & backdrop so live Main Menu sits directly behind the pure-black curtain!
                        if (_videoDisplay != null) _videoDisplay.enabled = false;
                        if (_blackBackdrop != null) _blackBackdrop.enabled = false;

                        _phase = IntroPhase.HoldBlack;
                        _phaseTimer = 0f;
                    }
                    break;
                }

                case IntroPhase.HoldBlack:
                    if (_phaseTimer >= holdBlackDuration)
                    {
                        // Start Main Menu music cleanly right as we begin fading out of darkness!
                        GameMusicPlayer.PlayMainMenuMusic();
                        _phase = IntroPhase.FadeInMenu;
                        _phaseTimer = 0f;
                    }
                    break;

                case IntroPhase.FadeInMenu:
                {
                    // Silky smooth "выход из затемнения" revealing the dark-fantasy Alchemy Hall & UI!
                    float u = Mathf.Clamp01(_phaseTimer / Mathf.Max(0.05f, fadeInMenuDuration));
                    float smooth = u * u * (3f - 2f * u);
                    float alpha = 1f - smooth;

                    if (_fadeCurtain != null) _fadeCurtain.color = new Color(0f, 0f, 0f, alpha);
                    if (_overlayGroup != null && alpha < 0.35f)
                    {
                        _overlayGroup.blocksRaycasts = false;
                        _overlayGroup.interactable = false;
                    }

                    if (u >= 1f)
                    {
                        FinishIntro();
                    }
                    break;
                }
            }
        }

        private void StopAndReleaseVideo()
        {
            if (_videoPlayer != null)
            {
                _videoPlayer.prepareCompleted -= OnVideoPrepared;
                _videoPlayer.loopPointReached -= OnVideoFinished;
                _videoPlayer.errorReceived -= OnVideoError;
                if (_videoPlayer.isPlaying) _videoPlayer.Stop();
                _videoPlayer.targetTexture = null;
            }
            if (_renderTex != null)
            {
                _renderTex.Release();
                Destroy(_renderTex);
                _renderTex = null;
            }
        }

        private void FinishIntro()
        {
            _phase = IntroPhase.Finished;
            IsIntroActive = false;
            StopAndReleaseVideo();
            if (_overlayCanvas != null)
            {
                Destroy(_overlayCanvas.gameObject);
                _overlayCanvas = null;
            }
        }

        private void OnDestroy()
        {
            if (IsIntroActive) IsIntroActive = false;
            StopAndReleaseVideo();
        }
    }
}
