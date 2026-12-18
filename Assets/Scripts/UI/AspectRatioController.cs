using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Unity.Scripting.LifecycleManagement;

namespace MageArena.UI
{
    /// <summary>
    /// Persistent runtime controller that enforces the user's chosen Aspect Ratio (16:9, 16:10, 4:3)
    /// and Stretch vs Black-Bars mode across all scenes and URP Base + Viewmodel Overlay cameras.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class AspectRatioController : MonoBehaviour
    {
        private static AspectRatioController _instance;
        private Camera _blackBarCamera;
        private int _lastWidth = -1;
        private int _lastHeight = -1;
        private AspectRatioMode _lastAspect = AspectRatioMode.Ratio16x9;
        private bool _lastStretch;
        private float _recheckTimer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("AspectRatioController");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<AspectRatioController>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            CreateBlackBarCamera();
            GameSettings.OnSettingsChanged += ForceApply;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            ForceApply();
        }

        private void OnDestroy()
        {
            GameSettings.OnSettingsChanged -= ForceApply;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (_instance == this) _instance = null;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ForceApply();
        }

        private void CreateBlackBarCamera()
        {
            var camGo = new GameObject("BlackBarClearCamera");
            camGo.transform.SetParent(transform, false);
            _blackBarCamera = camGo.AddComponent<Camera>();
            _blackBarCamera.depth = -100f;
            _blackBarCamera.cullingMask = 0;
            _blackBarCamera.clearFlags = CameraClearFlags.SolidColor;
            _blackBarCamera.backgroundColor = Color.black;
            _blackBarCamera.allowHDR = false;
            _blackBarCamera.allowMSAA = false;

            var urp = _blackBarCamera.GetUniversalAdditionalCameraData();
            if (urp != null)
            {
                urp.renderType = CameraRenderType.Base;
                urp.renderPostProcessing = false;
                urp.requiresColorOption = CameraOverrideOption.Off;
                urp.requiresDepthOption = CameraOverrideOption.Off;
            }
            _blackBarCamera.enabled = false;
        }

        public void ForceApply()
        {
            _lastWidth = -1;
            ApplyNow();
        }

        private void LateUpdate()
        {
            _recheckTimer += Time.unscaledDeltaTime;
            bool changed =
                Screen.width != _lastWidth ||
                Screen.height != _lastHeight ||
                GameSettings.AspectRatio != _lastAspect ||
                GameSettings.StretchAspect != _lastStretch;

            if (changed || _recheckTimer >= 0.5f)
            {
                _recheckTimer = 0f;
                ApplyNow();
            }
        }

        private void ApplyNow()
        {
            _lastWidth = Screen.width;
            _lastHeight = Screen.height;
            _lastAspect = GameSettings.AspectRatio;
            _lastStretch = GameSettings.StretchAspect;

            if (_lastWidth <= 0 || _lastHeight <= 0) return;

            float screenAspect = (float)_lastWidth / _lastHeight;
            float targetAspect = GameSettings.GetTargetAspectValue(_lastAspect);

            Rect viewportRect = new Rect(0f, 0f, 1f, 1f);
            bool needBlackBars = false;

            if (!_lastStretch)
            {
                float scaleHeight = screenAspect / targetAspect;
                if (scaleHeight < 0.998f)
                {
                    // Letterbox (top & bottom black bars)
                    viewportRect = new Rect(0f, (1f - scaleHeight) * 0.5f, 1f, scaleHeight);
                    needBlackBars = true;
                }
                else if (scaleHeight > 1.002f)
                {
                    // Pillarbox (left & right black bars)
                    float scaleWidth = 1f / scaleHeight;
                    viewportRect = new Rect((1f - scaleWidth) * 0.5f, 0f, scaleWidth, 1f);
                    needBlackBars = true;
                }
            }

            if (_blackBarCamera != null)
            {
                _blackBarCamera.enabled = needBlackBars;
            }

            var cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                var cam = cameras[i];
                if (cam == null || cam == _blackBarCamera) continue;
                if (cam.targetTexture != null) continue;

                var urp = cam.GetUniversalAdditionalCameraData();
                bool isOverlay = urp != null && urp.renderType == CameraRenderType.Overlay;

                if (_lastStretch)
                {
                    if (!isOverlay) cam.rect = new Rect(0f, 0f, 1f, 1f);
                    cam.aspect = targetAspect;
                }
                else
                {
                    if (!isOverlay) cam.rect = viewportRect;
                    cam.ResetAspect();
                }
            }
        }
    }
}
