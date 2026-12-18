using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MageArena.UI
{
    /// <summary>
    /// Reusable tabbed Settings panel controller shared by Main Menu and Pause Menu.
    /// Tab 1 ("Звук и управление"): Master, Effects, Ambient, Music volume sliders + Mouse sensitivity.
    /// Tab 2 ("Графика"): Screen Resolution selector, FPS Limit selector, Show FPS toggle.
    /// </summary>
    public class SettingsPanelController : MonoBehaviour
    {
        private static readonly int[] FpsPresets = { 60, 120, 144, 240, -1 };
        private static readonly FullScreenMode[] ScreenModePresets =
        {
            FullScreenMode.ExclusiveFullScreen,
            FullScreenMode.FullScreenWindow,
            FullScreenMode.Windowed
        };
        private static readonly AspectRatioMode[] AspectPresets =
        {
            AspectRatioMode.Ratio16x9,
            AspectRatioMode.Ratio16x10,
            AspectRatioMode.Ratio4x3
        };

        private Button _audioTabBtn;
        private Button _graphicsTabBtn;
        private GameObject _audioPage;
        private GameObject _graphicsPage;

        private Slider _volumeSlider;
        private Text _volumeText;
        private Slider _effectsSlider;
        private Text _effectsText;
        private Slider _ambientSlider;
        private Text _ambientText;
        private Slider _musicSlider;
        private Text _musicText;
        private Slider _sensSlider;
        private Text _sensText;

        private Text _screenModeValueText;
        private Text _resValueText;
        private Text _aspectValueText;
        private Text _stretchBtnText;
        private Image _stretchBtnImg;
        private Text _fpsLimitValueText;
        private Text _showFpsBtnText;
        private Image _showFpsBtnImg;

        private List<Vector2Int> _resolutions;
        private int _screenModeIndex;
        private int _resIndex;
        private int _aspectIndex;
        private int _fpsIndex;

        public void Initialize(
            Button audioTabBtn, Button graphicsTabBtn,
            GameObject audioPage, GameObject graphicsPage,
            Slider volumeSlider, Text volumeText,
            Slider effectsSlider, Text effectsText,
            Slider ambientSlider, Text ambientText,
            Slider musicSlider, Text musicText,
            Slider sensSlider, Text sensText,
            Button screenModePrevBtn, Button screenModeNextBtn, Text screenModeValueText,
            Button resPrevBtn, Button resNextBtn, Text resValueText,
            Button aspectPrevBtn, Button aspectNextBtn, Text aspectValueText,
            Button stretchToggleBtn, Text stretchBtnText, Image stretchBtnImg,
            Button fpsPrevBtn, Button fpsNextBtn, Text fpsLimitValueText,
            Button showFpsToggleBtn, Text showFpsBtnText, Image showFpsBtnImg,
            Button resetBtn, Button closeBtn, Action onClose)
        {
            _audioTabBtn = audioTabBtn;
            _graphicsTabBtn = graphicsTabBtn;
            _audioPage = audioPage;
            _graphicsPage = graphicsPage;

            _volumeSlider = volumeSlider;
            _volumeText = volumeText;
            _effectsSlider = effectsSlider;
            _effectsText = effectsText;
            _ambientSlider = ambientSlider;
            _ambientText = ambientText;
            _musicSlider = musicSlider;
            _musicText = musicText;
            _sensSlider = sensSlider;
            _sensText = sensText;

            _screenModeValueText = screenModeValueText;
            _resValueText = resValueText;
            _aspectValueText = aspectValueText;
            _stretchBtnText = stretchBtnText;
            _stretchBtnImg = stretchBtnImg;
            _fpsLimitValueText = fpsLimitValueText;
            _showFpsBtnText = showFpsBtnText;
            _showFpsBtnImg = showFpsBtnImg;

            _resolutions = GameSettings.GetAvailableResolutions();

            _audioTabBtn.onClick.AddListener(() => SelectTab(graphics: false));
            _graphicsTabBtn.onClick.AddListener(() => SelectTab(graphics: true));

            _volumeSlider.onValueChanged.AddListener(v => GameSettings.Volume = v);
            _effectsSlider.onValueChanged.AddListener(v => GameSettings.EffectsVolume = v);
            _ambientSlider.onValueChanged.AddListener(v => GameSettings.AmbientVolume = v);
            _musicSlider.onValueChanged.AddListener(v => GameSettings.MusicVolume = v);
            _sensSlider.onValueChanged.AddListener(v => GameSettings.MouseSensitivity = v);

            screenModePrevBtn.onClick.AddListener(() => StepScreenMode(-1));
            screenModeNextBtn.onClick.AddListener(() => StepScreenMode(1));
            resPrevBtn.onClick.AddListener(() => StepResolution(-1));
            resNextBtn.onClick.AddListener(() => StepResolution(1));
            aspectPrevBtn.onClick.AddListener(() => StepAspect(-1));
            aspectNextBtn.onClick.AddListener(() => StepAspect(1));
            stretchToggleBtn.onClick.AddListener(() => GameSettings.StretchAspect = !GameSettings.StretchAspect);
            fpsPrevBtn.onClick.AddListener(() => StepFpsLimit(-1));
            fpsNextBtn.onClick.AddListener(() => StepFpsLimit(1));
            showFpsToggleBtn.onClick.AddListener(() => GameSettings.ShowFps = !GameSettings.ShowFps);

            resetBtn.onClick.AddListener(GameSettings.ResetToDefaults);
            closeBtn.onClick.AddListener(() => onClose?.Invoke());

            GameSettings.OnSettingsChanged += SyncUI;
            SelectTab(graphics: false);
            SyncUI();
        }

        private void OnEnable()
        {
            SyncUI();
        }

        private void OnDestroy()
        {
            GameSettings.OnSettingsChanged -= SyncUI;
        }

        public void SelectTab(bool graphics)
        {
            if (_audioPage != null) _audioPage.SetActive(!graphics);
            if (_graphicsPage != null) _graphicsPage.SetActive(graphics);
            StyleTabButton(_audioTabBtn, active: !graphics);
            StyleTabButton(_graphicsTabBtn, active: graphics);
        }

        private static void StyleTabButton(Button btn, bool active)
        {
            if (btn == null) return;
            var colors = btn.colors;
            colors.normalColor = active ? new Color(1.0f, 0.88f, 0.76f, 0.98f) : MenuUiFactory.BtnNormal;
            colors.highlightedColor = active ? new Color(1.0f, 0.94f, 0.84f, 1f) : MenuUiFactory.BtnHover;
            colors.selectedColor = colors.normalColor;
            btn.colors = colors;

            var outline = btn.GetComponent<Outline>();
            if (outline != null)
            {
                outline.effectColor = active
                    ? new Color(MenuUiFactory.AccentGold.r, MenuUiFactory.AccentGold.g, MenuUiFactory.AccentGold.b, 0.85f)
                    : MenuUiFactory.PanelBorder;
            }
            var lbl = btn.GetComponentInChildren<Text>();
            if (lbl != null)
            {
                lbl.color = active ? MenuUiFactory.AccentGold : MenuUiFactory.TextPrimary;
            }
        }

        private void StepScreenMode(int delta)
        {
            _screenModeIndex = (_screenModeIndex + delta + ScreenModePresets.Length) % ScreenModePresets.Length;
            GameSettings.ScreenMode = ScreenModePresets[_screenModeIndex];
        }

        private void StepResolution(int delta)
        {
            if (_resolutions == null || _resolutions.Count == 0) return;
            _resIndex = (_resIndex + delta + _resolutions.Count) % _resolutions.Count;
            var r = _resolutions[_resIndex];
            GameSettings.SetResolution(r.x, r.y);
        }

        private void StepAspect(int delta)
        {
            _aspectIndex = (_aspectIndex + delta + AspectPresets.Length) % AspectPresets.Length;
            GameSettings.AspectRatio = AspectPresets[_aspectIndex];
        }

        private void StepFpsLimit(int delta)
        {
            _fpsIndex = (_fpsIndex + delta + FpsPresets.Length) % FpsPresets.Length;
            GameSettings.FpsLimit = FpsPresets[_fpsIndex];
        }

        public void SyncUI()
        {
            if (_volumeSlider != null) _volumeSlider.SetValueWithoutNotify(GameSettings.Volume);
            if (_volumeText != null) _volumeText.text = $"{Mathf.RoundToInt(GameSettings.Volume * 100f)}%";
            if (_effectsSlider != null) _effectsSlider.SetValueWithoutNotify(GameSettings.EffectsVolume);
            if (_effectsText != null) _effectsText.text = $"{Mathf.RoundToInt(GameSettings.EffectsVolume * 100f)}%";
            if (_ambientSlider != null) _ambientSlider.SetValueWithoutNotify(GameSettings.AmbientVolume);
            if (_ambientText != null) _ambientText.text = $"{Mathf.RoundToInt(GameSettings.AmbientVolume * 100f)}%";
            if (_musicSlider != null) _musicSlider.SetValueWithoutNotify(GameSettings.MusicVolume);
            if (_musicText != null) _musicText.text = $"{Mathf.RoundToInt(GameSettings.MusicVolume * 100f)}%";
            if (_sensSlider != null) _sensSlider.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            if (_sensText != null) _sensText.text = $"{GameSettings.MouseSensitivity:F2}";

            // Sync Screen Mode index & label
            var curMode = GameSettings.ScreenMode;
            int foundMode = Array.IndexOf(ScreenModePresets, curMode);
            _screenModeIndex = foundMode >= 0 ? foundMode : 1;
            if (_screenModeValueText != null)
            {
                _screenModeValueText.text = curMode == FullScreenMode.ExclusiveFullScreen
                    ? "Полный экран"
                    : (curMode == FullScreenMode.Windowed ? "В окне" : "Без рамок");
            }

            // Sync Resolution index & label
            int curW = GameSettings.ResolutionWidth;
            int curH = GameSettings.ResolutionHeight;
            if (_resolutions != null && _resolutions.Count > 0)
            {
                int found = _resolutions.FindIndex(r => r.x == curW && r.y == curH);
                _resIndex = found >= 0 ? found : _resolutions.Count - 1;
            }
            if (_resValueText != null)
            {
                _resValueText.text = $"{curW} × {curH}";
            }

            // Sync Aspect Ratio index & label
            var curAspect = GameSettings.AspectRatio;
            int foundAspect = Array.IndexOf(AspectPresets, curAspect);
            _aspectIndex = foundAspect >= 0 ? foundAspect : 0;
            if (_aspectValueText != null)
            {
                _aspectValueText.text = curAspect == AspectRatioMode.Ratio4x3
                    ? "4:3"
                    : (curAspect == AspectRatioMode.Ratio16x10 ? "16:10" : "16:9");
            }

            // Sync Stretch Aspect checkbox toggle
            bool stretch = GameSettings.StretchAspect;
            if (_stretchBtnText != null)
            {
                _stretchBtnText.text = stretch ? "✓ Растягивать" : "Полосы";
                _stretchBtnText.color = stretch ? MenuUiFactory.AccentGold : MenuUiFactory.TextMuted;
            }
            if (_stretchBtnImg != null)
            {
                _stretchBtnImg.color = stretch
                    ? new Color(1.0f, 0.86f, 0.74f, 0.98f)
                    : new Color(0.75f, 0.70f, 0.66f, 0.90f);
            }

            // Sync FPS Limit index & label
            int curFps = GameSettings.FpsLimit;
            int foundFps = Array.IndexOf(FpsPresets, curFps);
            _fpsIndex = foundFps >= 0 ? foundFps : FpsPresets.Length - 1;
            if (_fpsLimitValueText != null)
            {
                _fpsLimitValueText.text = curFps <= 0 ? "Без лимита" : $"{curFps} FPS";
            }

            // Sync Show FPS toggle
            bool showFps = GameSettings.ShowFps;
            if (_showFpsBtnText != null)
            {
                _showFpsBtnText.text = showFps ? "Вкл" : "Выкл";
                _showFpsBtnText.color = showFps ? MenuUiFactory.AccentGold : MenuUiFactory.TextMuted;
            }
            if (_showFpsBtnImg != null)
            {
                _showFpsBtnImg.color = showFps
                    ? new Color(1.0f, 0.86f, 0.74f, 0.98f)
                    : new Color(0.75f, 0.70f, 0.66f, 0.90f);
            }
        }
    }
}
