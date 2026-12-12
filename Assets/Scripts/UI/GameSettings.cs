using System;
using UnityEngine;

namespace MageArena.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class GameSettings
    {
        private const string VolumeKey = "MageArena.MasterVolume";
        private const string SensitivityKey = "MageArena.MouseSensitivity";

        public const float DefaultVolume = 0.80f;
        public const float DefaultSensitivity = 0.14f;
        public const float MinSensitivity = 0.04f;
        public const float MaxSensitivity = 0.45f;

        private static bool _loaded;
        private static float _volume = DefaultVolume;
        private static float _mouseSensitivity = DefaultSensitivity;

        public static event Action OnSettingsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false;
            _volume = DefaultVolume;
            _mouseSensitivity = DefaultSensitivity;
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

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            _volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume));
            _mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        }
    }
}
