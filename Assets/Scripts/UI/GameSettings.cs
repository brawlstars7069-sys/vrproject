using System;
using System.Collections.Generic;
using UnityEngine;

namespace MageArena.UI
{
    public enum AspectRatioMode
    {
        Ratio16x9 = 0,
        Ratio16x10 = 1,
        Ratio4x3 = 2
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class GameSettings
    {
        private const string VolumeKey = "MageArena.MasterVolume";
        private const string EffectsVolumeKey = "MageArena.EffectsVolume";
        private const string AmbientVolumeKey = "MageArena.AmbientVolume";
        private const string MusicVolumeKey = "MageArena.MusicVolume";
        private const string SensitivityKey = "MageArena.MouseSensitivity";
        private const string ResWidthKey = "MageArena.ResWidth";
        private const string ResHeightKey = "MageArena.ResHeight";
        private const string ScreenModeKey = "MageArena.ScreenMode";
        private const string AspectRatioKey = "MageArena.AspectRatio";
        private const string StretchAspectKey = "MageArena.StretchAspect";
        private const string FpsLimitKey = "MageArena.FpsLimit";
        private const string ShowFpsKey = "MageArena.ShowFps";
        private const string PlayerNameKey = "MageArena.PlayerName";
        private const string LastIpKey = "MageArena.LastJoinIp";
        private const string LastPortKey = "MageArena.LastPort";

        public const float DefaultVolume = 0.80f;
        public const float DefaultEffectsVolume = 1.00f;
        public const float DefaultAmbientVolume = 1.00f;
        public const float DefaultMusicVolume = 0.70f;
        public const float DefaultSensitivity = 0.14f;
        public const int DefaultFpsLimit = -1; // Unlimited
        public const FullScreenMode DefaultScreenMode = FullScreenMode.FullScreenWindow;
        public const AspectRatioMode DefaultAspectRatio = AspectRatioMode.Ratio16x9;
        public const bool DefaultStretchAspect = false;
        public const bool DefaultShowFps = false;
        public const float MinSensitivity = 0.04f;
        public const float MaxSensitivity = 0.45f;
        public const string DefaultPlayerName = "Mage";
        public const string DefaultJoinIp = "127.0.0.1";
        public const ushort DefaultPort = 7777;

        private static bool _loaded;
        private static float _volume = DefaultVolume;
        private static float _effectsVolume = DefaultEffectsVolume;
        private static float _ambientVolume = DefaultAmbientVolume;
        private static float _musicVolume = DefaultMusicVolume;
        private static float _mouseSensitivity = DefaultSensitivity;
        private static int _resWidth;
        private static int _resHeight;
        private static FullScreenMode _screenMode = DefaultScreenMode;
        private static AspectRatioMode _aspectRatio = DefaultAspectRatio;
        private static bool _stretchAspect = DefaultStretchAspect;
        private static int _fpsLimit = DefaultFpsLimit;
        private static bool _showFps = DefaultShowFps;
        private static string _playerName = DefaultPlayerName;
        private static string _lastJoinIp = DefaultJoinIp;
        private static ushort _lastPort = DefaultPort;

        public static event Action OnSettingsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            _volume = DefaultVolume;
            _effectsVolume = DefaultEffectsVolume;
            _ambientVolume = DefaultAmbientVolume;
            _musicVolume = DefaultMusicVolume;
            _mouseSensitivity = DefaultSensitivity;
            _resWidth = 0;
            _resHeight = 0;
            _screenMode = DefaultScreenMode;
            _aspectRatio = DefaultAspectRatio;
            _stretchAspect = DefaultStretchAspect;
            _fpsLimit = DefaultFpsLimit;
            _showFps = DefaultShowFps;
            _playerName = DefaultPlayerName;
            _lastJoinIp = DefaultJoinIp;
            _lastPort = DefaultPort;
            OnSettingsChanged = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeOnLaunch()
        {
            EnsureLoaded();
            AudioListener.volume = _volume;
            ApplyFpsLimit();
            if (_resWidth > 0 && _resHeight > 0 && (_resWidth != Screen.width || _resHeight != Screen.height || Screen.fullScreenMode != _screenMode))
            {
                Screen.SetResolution(_resWidth, _resHeight, _screenMode);
            }
            else if (Screen.fullScreenMode != _screenMode)
            {
                Screen.fullScreenMode = _screenMode;
            }
        }

        public static float Volume
        {
            get
            {
                EnsureLoaded();
                return _volume;
            }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(_volume, clamped)) return;
                _volume = clamped;
                AudioListener.volume = _volume;
                PlayerPrefs.SetFloat(VolumeKey, _volume);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static float EffectsVolume
        {
            get
            {
                EnsureLoaded();
                return _effectsVolume;
            }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(_effectsVolume, clamped)) return;
                _effectsVolume = clamped;
                PlayerPrefs.SetFloat(EffectsVolumeKey, _effectsVolume);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static float AmbientVolume
        {
            get
            {
                EnsureLoaded();
                return _ambientVolume;
            }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(_ambientVolume, clamped)) return;
                _ambientVolume = clamped;
                PlayerPrefs.SetFloat(AmbientVolumeKey, _ambientVolume);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static float MusicVolume
        {
            get
            {
                EnsureLoaded();
                return _musicVolume;
            }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(_musicVolume, clamped)) return;
                _musicVolume = clamped;
                PlayerPrefs.SetFloat(MusicVolumeKey, _musicVolume);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static float MouseSensitivity
        {
            get
            {
                EnsureLoaded();
                return _mouseSensitivity;
            }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
                if (Mathf.Approximately(_mouseSensitivity, clamped)) return;
                _mouseSensitivity = clamped;
                PlayerPrefs.SetFloat(SensitivityKey, _mouseSensitivity);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static int ResolutionWidth
        {
            get { EnsureLoaded(); return _resWidth > 0 ? _resWidth : Screen.width; }
        }

        public static int ResolutionHeight
        {
            get { EnsureLoaded(); return _resHeight > 0 ? _resHeight : Screen.height; }
        }

        public static FullScreenMode ScreenMode
        {
            get { EnsureLoaded(); return _screenMode; }
            set
            {
                EnsureLoaded();
                if (_screenMode == value) return;
                _screenMode = value;
                PlayerPrefs.SetInt(ScreenModeKey, (int)_screenMode);
                PlayerPrefs.Save();
                int w = _resWidth > 0 ? _resWidth : Screen.width;
                int h = _resHeight > 0 ? _resHeight : Screen.height;
                Screen.SetResolution(w, h, _screenMode);
                OnSettingsChanged?.Invoke();
            }
        }

        public static void SetResolution(int width, int height)
        {
            EnsureLoaded();
            if (width < 640 || height < 480) return;
            _resWidth = width;
            _resHeight = height;
            PlayerPrefs.SetInt(ResWidthKey, _resWidth);
            PlayerPrefs.SetInt(ResHeightKey, _resHeight);
            PlayerPrefs.Save();
            Screen.SetResolution(_resWidth, _resHeight, _screenMode);
            OnSettingsChanged?.Invoke();
        }

        public static List<Vector2Int> GetAvailableResolutions()
        {
            var list = new List<Vector2Int>();
            var seen = new HashSet<long>();

            void AddUnique(int w, int h)
            {
                if (w < 1024 || h < 600) return;
                long key = ((long)w << 16) | (uint)h;
                if (seen.Add(key)) list.Add(new Vector2Int(w, h));
            }

            foreach (var r in Screen.resolutions)
            {
                AddUnique(r.width, r.height);
            }

            AddUnique(1280, 720);
            AddUnique(1600, 900);
            AddUnique(1920, 1080);
            AddUnique(2560, 1440);
            AddUnique(Screen.currentResolution.width, Screen.currentResolution.height);

            list.Sort((a, b) =>
            {
                int cmp = a.x.CompareTo(b.x);
                return cmp != 0 ? cmp : a.y.CompareTo(b.y);
            });
            return list;
        }

        public static AspectRatioMode AspectRatio
        {
            get { EnsureLoaded(); return _aspectRatio; }
            set
            {
                EnsureLoaded();
                if (_aspectRatio == value) return;
                _aspectRatio = value;
                PlayerPrefs.SetInt(AspectRatioKey, (int)_aspectRatio);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static bool StretchAspect
        {
            get { EnsureLoaded(); return _stretchAspect; }
            set
            {
                EnsureLoaded();
                if (_stretchAspect == value) return;
                _stretchAspect = value;
                PlayerPrefs.SetInt(StretchAspectKey, _stretchAspect ? 1 : 0);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static float GetTargetAspectValue(AspectRatioMode mode)
        {
            return mode switch
            {
                AspectRatioMode.Ratio4x3 => 4f / 3f,
                AspectRatioMode.Ratio16x10 => 16f / 10f,
                _ => 16f / 9f
            };
        }

        public static int FpsLimit
        {
            get { EnsureLoaded(); return _fpsLimit; }
            set
            {
                EnsureLoaded();
                int norm = value <= 0 ? -1 : Mathf.Clamp(value, 30, 360);
                if (_fpsLimit == norm) return;
                _fpsLimit = norm;
                PlayerPrefs.SetInt(FpsLimitKey, _fpsLimit);
                PlayerPrefs.Save();
                ApplyFpsLimit();
                OnSettingsChanged?.Invoke();
            }
        }

        public static bool ShowFps
        {
            get { EnsureLoaded(); return _showFps; }
            set
            {
                EnsureLoaded();
                if (_showFps == value) return;
                _showFps = value;
                PlayerPrefs.SetInt(ShowFpsKey, _showFps ? 1 : 0);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        private static void ApplyFpsLimit()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = _fpsLimit <= 0 ? -1 : _fpsLimit;
        }

        public static void ResetToDefaults()
        {
            _loaded = true;
            _volume = DefaultVolume;
            _effectsVolume = DefaultEffectsVolume;
            _ambientVolume = DefaultAmbientVolume;
            _musicVolume = DefaultMusicVolume;
            _mouseSensitivity = DefaultSensitivity;
            _resWidth = Screen.currentResolution.width;
            _resHeight = Screen.currentResolution.height;
            _screenMode = DefaultScreenMode;
            _aspectRatio = DefaultAspectRatio;
            _stretchAspect = DefaultStretchAspect;
            _fpsLimit = DefaultFpsLimit;
            _showFps = DefaultShowFps;

            AudioListener.volume = _volume;
            ApplyFpsLimit();
            if (_resWidth >= 640 && _resHeight >= 480)
            {
                Screen.SetResolution(_resWidth, _resHeight, _screenMode);
            }

            PlayerPrefs.SetFloat(VolumeKey, _volume);
            PlayerPrefs.SetFloat(EffectsVolumeKey, _effectsVolume);
            PlayerPrefs.SetFloat(AmbientVolumeKey, _ambientVolume);
            PlayerPrefs.SetFloat(MusicVolumeKey, _musicVolume);
            PlayerPrefs.SetFloat(SensitivityKey, _mouseSensitivity);
            PlayerPrefs.SetInt(ResWidthKey, _resWidth);
            PlayerPrefs.SetInt(ResHeightKey, _resHeight);
            PlayerPrefs.SetInt(ScreenModeKey, (int)_screenMode);
            PlayerPrefs.SetInt(AspectRatioKey, (int)_aspectRatio);
            PlayerPrefs.SetInt(StretchAspectKey, 0);
            PlayerPrefs.SetInt(FpsLimitKey, _fpsLimit);
            PlayerPrefs.SetInt(ShowFpsKey, 0);
            PlayerPrefs.Save();
            OnSettingsChanged?.Invoke();
        }

        public static string PlayerName
        {
            get
            {
                EnsureLoaded();
                return _playerName;
            }
            set
            {
                EnsureLoaded();
                string cleaned = SanitizeName(value);
                if (_playerName == cleaned) return;
                _playerName = cleaned;
                PlayerPrefs.SetString(PlayerNameKey, _playerName);
                PlayerPrefs.Save();
                OnSettingsChanged?.Invoke();
            }
        }

        public static string LastJoinIp
        {
            get
            {
                EnsureLoaded();
                return _lastJoinIp;
            }
            set
            {
                EnsureLoaded();
                string cleaned = string.IsNullOrWhiteSpace(value) ? DefaultJoinIp : value.Trim();
                if (_lastJoinIp == cleaned) return;
                _lastJoinIp = cleaned;
                PlayerPrefs.SetString(LastIpKey, _lastJoinIp);
                PlayerPrefs.Save();
            }
        }

        public static ushort LastPort
        {
            get
            {
                EnsureLoaded();
                return _lastPort;
            }
            set
            {
                EnsureLoaded();
                ushort clamped = value < 1024 ? DefaultPort : value;
                if (_lastPort == clamped) return;
                _lastPort = clamped;
                PlayerPrefs.SetInt(LastPortKey, _lastPort);
                PlayerPrefs.Save();
            }
        }

        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return DefaultPlayerName;
            string s = raw.Trim();
            if (s.Length > 16) s = s.Substring(0, 16);
            return s;
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            _volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume));
            _effectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsVolumeKey, DefaultEffectsVolume));
            _ambientVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(AmbientVolumeKey, DefaultAmbientVolume));
            _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, DefaultMusicVolume));
            _mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
            _resWidth = PlayerPrefs.GetInt(ResWidthKey, 0);
            _resHeight = PlayerPrefs.GetInt(ResHeightKey, 0);
            _screenMode = (FullScreenMode)PlayerPrefs.GetInt(ScreenModeKey, (int)DefaultScreenMode);
            int savedAspect = PlayerPrefs.GetInt(AspectRatioKey, (int)DefaultAspectRatio);
            _aspectRatio = Enum.IsDefined(typeof(AspectRatioMode), savedAspect) ? (AspectRatioMode)savedAspect : DefaultAspectRatio;
            _stretchAspect = PlayerPrefs.GetInt(StretchAspectKey, DefaultStretchAspect ? 1 : 0) == 1;
            _fpsLimit = PlayerPrefs.GetInt(FpsLimitKey, DefaultFpsLimit);
            _showFps = PlayerPrefs.GetInt(ShowFpsKey, DefaultShowFps ? 1 : 0) == 1;
            _playerName = SanitizeName(PlayerPrefs.GetString(PlayerNameKey, DefaultPlayerName));
            _lastJoinIp = PlayerPrefs.GetString(LastIpKey, DefaultJoinIp);
            if (string.IsNullOrWhiteSpace(_lastJoinIp)) _lastJoinIp = DefaultJoinIp;
            int savedPort = PlayerPrefs.GetInt(LastPortKey, DefaultPort);
            _lastPort = (savedPort >= 1024 && savedPort <= 65535) ? (ushort)savedPort : DefaultPort;
        }
    }
}
