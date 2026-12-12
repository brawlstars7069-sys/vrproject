using System;
using UnityEngine;

namespace MageArena.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class GameSettings
    {
        private const string VolumeKey = "MageArena.MasterVolume";
        private const string SensitivityKey = "MageArena.MouseSensitivity";
        private const string PlayerNameKey = "MageArena.PlayerName";
        private const string LastIpKey = "MageArena.LastJoinIp";
        private const string LastPortKey = "MageArena.LastPort";

        public const float DefaultVolume = 0.80f;
        public const float DefaultSensitivity = 0.14f;
        public const float MinSensitivity = 0.04f;
        public const float MaxSensitivity = 0.45f;
        public const string DefaultPlayerName = "Mage";
        public const string DefaultJoinIp = "127.0.0.1";
        public const ushort DefaultPort = 7777;

        private static bool _loaded;
        private static float _volume = DefaultVolume;
        private static float _mouseSensitivity = DefaultSensitivity;
        private static string _playerName = DefaultPlayerName;
        private static string _lastJoinIp = DefaultJoinIp;
        private static ushort _lastPort = DefaultPort;

        public static event Action OnSettingsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            _volume = DefaultVolume;
            _mouseSensitivity = DefaultSensitivity;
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

        public static void ResetToDefaults()
        {
            _loaded = true;
            _volume = DefaultVolume;
            _mouseSensitivity = DefaultSensitivity;
            AudioListener.volume = _volume;
            PlayerPrefs.SetFloat(VolumeKey, _volume);
            PlayerPrefs.SetFloat(SensitivityKey, _mouseSensitivity);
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
            _mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
            _playerName = SanitizeName(PlayerPrefs.GetString(PlayerNameKey, DefaultPlayerName));
            _lastJoinIp = PlayerPrefs.GetString(LastIpKey, DefaultJoinIp);
            if (string.IsNullOrWhiteSpace(_lastJoinIp)) _lastJoinIp = DefaultJoinIp;
            int savedPort = PlayerPrefs.GetInt(LastPortKey, DefaultPort);
            _lastPort = (savedPort >= 1024 && savedPort <= 65535) ? (ushort)savedPort : DefaultPort;
        }
    }
}
