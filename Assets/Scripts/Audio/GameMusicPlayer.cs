using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Scripting.LifecycleManagement;
using MageArena.UI;

namespace MageArena.Audio
{
    /// <summary>
    /// Persistent 2D music player for Main Menu and Post-Match summary screens.
    /// Volume scales live with GameSettings.MusicVolume (and AudioListener.volume master slider).
    /// </summary>
    [NoAutoStaticsCleanup]
    public class GameMusicPlayer : MonoBehaviour
    {
        private const string MainMenuResourcePath = "Audio/Music/MainMenuMusic";
        private const string MatchOverResourcePath = "Audio/Music/MatchOverMusic";

        private static GameMusicPlayer _instance;
        private AudioSource _source;
        private float _baseVolume = 0.45f;
        private string _currentTrackPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private static GameMusicPlayer EnsureInstance()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("GameMusicPlayer");
            _instance = go.AddComponent<GameMusicPlayer>();
            DontDestroyOnLoad(go);
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.loop = true;

            GameSettings.OnSettingsChanged += ApplyVolume;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            ApplyVolume();
        }

        private void OnDestroy()
        {
            GameSettings.OnSettingsChanged -= ApplyVolume;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (_instance == this) _instance = null;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!scene.IsValid()) return;
            // Automatically stop menu/match-end music when entering an active gameplay map
            if (scene.name != "MainMenu" && scene.name != "MainMenuScene" && scene.name != "AlchemyMenuScene")
            {
                StopInternal();
            }
        }

        private void ApplyVolume()
        {
            if (_source != null)
            {
                _source.volume = Mathf.Clamp01(_baseVolume * GameSettings.MusicVolume);
            }
        }

        public static void PlayMainMenuMusic()
        {
            EnsureInstance().PlayTrack(MainMenuResourcePath, baseVolume: 0.42f, loop: true);
        }

        public static void PlayMatchOverMusic()
        {
            EnsureInstance().PlayTrack(MatchOverResourcePath, baseVolume: 0.50f, loop: false);
        }

        public static void StopMusic()
        {
            if (_instance != null) _instance.StopInternal();
        }

        private void PlayTrack(string resourcePath, float baseVolume, bool loop)
        {
            if (_source == null) return;
            if (_currentTrackPath == resourcePath && _source.isPlaying)
            {
                _baseVolume = baseVolume;
                ApplyVolume();
                return;
            }

            AudioClip clip = Resources.Load<AudioClip>(resourcePath);
            if (clip == null)
            {
                return;
            }

            _currentTrackPath = resourcePath;
            _baseVolume = baseVolume;
            _source.clip = clip;
            _source.loop = loop;
            ApplyVolume();
            _source.Play();
        }

        private void StopInternal()
        {
            _currentTrackPath = null;
            if (_source != null && _source.isPlaying)
            {
                _source.Stop();
            }
        }
    }
}
