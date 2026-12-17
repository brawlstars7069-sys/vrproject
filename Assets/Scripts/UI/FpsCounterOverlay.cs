using UnityEngine;
using UnityEngine.UI;

namespace MageArena.UI
{
    /// <summary>
    /// Lightweight persistent FPS counter overlay controlled by GameSettings.ShowFps.
    /// Auto-bootstraps at runtime and updates cleanly across Main Menu and all gameplay scenes.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class FpsCounterOverlay : MonoBehaviour
    {
        private static FpsCounterOverlay _instance;

        private Canvas _canvas;
        private GameObject _badgeRoot;
        private Text _fpsText;
        private float _accumTime;
        private int _frameCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("FpsCounterOverlay");
            _instance = go.AddComponent<FpsCounterOverlay>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            BuildBadge();
            GameSettings.OnSettingsChanged += RefreshVisibility;
            RefreshVisibility();
        }

        private void OnDestroy()
        {
            GameSettings.OnSettingsChanged -= RefreshVisibility;
            if (_instance == this) _instance = null;
        }

        private void BuildBadge()
        {
            _canvas = MenuUiFactory.CreateOverlayCanvas("FpsOverlayCanvas", 200);
            _canvas.transform.SetParent(transform, false);

            var panel = MenuUiFactory.CreatePanel(_canvas.transform, "FpsBadge", new Color(0.065f, 0.048f, 0.042f, 0.82f), withBorder: true);
            var outline = panel.GetComponent<Outline>();
            if (outline != null) outline.effectColor = new Color(0.58f, 0.45f, 0.27f, 0.68f);
            panel.anchorMin = new Vector2(1f, 1f);
            panel.anchorMax = new Vector2(1f, 1f);
            panel.pivot = new Vector2(1f, 1f);
            panel.anchoredPosition = new Vector2(-18f, -14f);
            panel.sizeDelta = new Vector2(116f, 34f);

            _fpsText = MenuUiFactory.CreateText(panel, "FpsText", "FPS: --", 16, MenuUiFactory.AccentGold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _fpsText.rectTransform.anchorMin = Vector2.zero;
            _fpsText.rectTransform.anchorMax = Vector2.one;
            _fpsText.rectTransform.offsetMin = Vector2.zero;
            _fpsText.rectTransform.offsetMax = Vector2.zero;

            _badgeRoot = panel.gameObject;
        }

        private void RefreshVisibility()
        {
            bool show = GameSettings.ShowFps;
            if (_badgeRoot != null)
            {
                _badgeRoot.SetActive(show);
            }
        }

        private void Update()
        {
            if (_badgeRoot == null || !_badgeRoot.activeSelf) return;

            _accumTime += Time.unscaledDeltaTime;
            _frameCount++;

            if (_accumTime >= 0.25f)
            {
                int fps = Mathf.RoundToInt(_frameCount / _accumTime);
                if (_fpsText != null)
                {
                    _fpsText.text = $"FPS: {fps}";
                    _fpsText.color = fps >= 55
                        ? new Color(0.45f, 0.94f, 0.58f, 1f)
                        : (fps >= 30 ? MenuUiFactory.AccentGold : new Color(1f, 0.45f, 0.40f, 1f));
                }
                _accumTime = 0f;
                _frameCount = 0;
            }
        }
    }
}
