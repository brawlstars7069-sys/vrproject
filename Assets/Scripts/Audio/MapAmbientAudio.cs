using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Scripting.LifecycleManagement;
using MageArena.Magic;
using MageArena.Movement;
using MageArena.UI;

namespace MageArena.Audio
{
    /// <summary>
    /// Atmospheric dark-fantasy map ambience controller:
    /// - Continuous subtle wind & distant foliage bed outdoors
    /// - Automatically crossfades into subtle stone-hall room tone when stepping inside buildings/castles
    /// - Plays occasional distant 3D spatial raven caws around the map perimeter
    /// Auto-initializes on gameplay scenes so every arena immediately has living ambience!
    /// </summary>
    [NoAutoStaticsCleanup]
    public class MapAmbientAudio : MonoBehaviour
    {
        private static MapAmbientAudio _instance;

        [Header("Volumes")]
        [SerializeField] private float outdoorWindVolume = 0.16f;
        [SerializeField] private float indoorHallVolume = 0.14f;
        [SerializeField] private float distantRavenVolume = 0.34f;
        [SerializeField] private float distantRavenMinInterval = 14f;
        [SerializeField] private float distantRavenMaxInterval = 28f;

        private AudioSource _windSource;
        private AudioSource _indoorSource;
        private AudioClip[] _ravenCaws;
        private MageFootstepAudio _localFootsteps;
        private float _indoorBlend;
        private float _distantCawTimer;
        private float _playerSearchTimer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrapOnGameplayScenes()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureForScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureForScene(scene);
        }

        private static void EnsureForScene(Scene scene)
        {
            if (!scene.IsValid()) return;
            if (scene.name == "MainMenu" || scene.name == "MainMenuScene" || scene.name == "AlchemyMenuScene") return;
            if (_instance != null) return;
            if (FindAnyObjectByType<MapAmbientAudio>() != null) return;

            var go = new GameObject("MapAmbientAudio");
            go.AddComponent<MapAmbientAudio>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            var windClip = Resources.Load<AudioClip>("Audio/Ambient/amb_dark_fantasy_wind");
            var indoorClip = Resources.Load<AudioClip>("Audio/Ambient/amb_indoor_stone_hum");
            _ravenCaws = new[]
            {
                Resources.Load<AudioClip>("Audio/Ravens/crow1"),
                Resources.Load<AudioClip>("Audio/Ravens/crow2"),
            };

            _windSource = gameObject.AddComponent<AudioSource>();
            _windSource.clip = windClip;
            _windSource.loop = true;
            _windSource.spatialBlend = 0f;
            _windSource.volume = outdoorWindVolume * GameSettings.AmbientVolume;
            if (windClip != null) _windSource.Play();

            _indoorSource = gameObject.AddComponent<AudioSource>();
            _indoorSource.clip = indoorClip;
            _indoorSource.loop = true;
            _indoorSource.spatialBlend = 0f;
            _indoorSource.volume = 0f;
            if (indoorClip != null) _indoorSource.Play();

            _distantCawTimer = Random.Range(6f, 14f);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            // Keep ambient loop volumes live even while paused so dragging the slider gives immediate feedback
            float ambMult = GameSettings.AmbientVolume;
            if (_windSource != null)
            {
                _windSource.volume = Mathf.Lerp(outdoorWindVolume, outdoorWindVolume * 0.28f, _indoorBlend) * ambMult;
            }
            if (_indoorSource != null)
            {
                _indoorSource.volume = indoorHallVolume * _indoorBlend * ambMult;
            }

            if (Time.timeScale <= 0.001f) return;

            _playerSearchTimer -= Time.deltaTime;
            if (_localFootsteps == null && _playerSearchTimer <= 0f)
            {
                _playerSearchTimer = 1.0f;
                // Find local active player's MageFootstepAudio (or attach one if missing on singleplayer Player!)
                var allMove = FindObjectsByType<MageMovementController>();
                foreach (var m in allMove)
                {
                    if (m != null && m.enabled && m.gameObject.activeInHierarchy)
                    {
                        _localFootsteps = m.GetComponent<MageFootstepAudio>();
                        if (_localFootsteps == null)
                        {
                            _localFootsteps = m.gameObject.AddComponent<MageFootstepAudio>();
                        }
                        break;
                    }
                }
            }

            bool indoors = _localFootsteps != null && _localFootsteps.IsIndoors;
            _indoorBlend = Mathf.Lerp(_indoorBlend, indoors ? 1f : 0f, Time.deltaTime * 2.8f);

            // Rare distant 3D spatial raven caw high above the arena perimeter
            _distantCawTimer -= Time.deltaTime;
            if (_distantCawTimer <= 0f)
            {
                _distantCawTimer = Random.Range(distantRavenMinInterval, distantRavenMaxInterval);
                PlayDistantSpatialRavenCaw();
            }
        }

        private void PlayDistantSpatialRavenCaw()
        {
            if (_ravenCaws == null || _ravenCaws.Length == 0) return;
            AudioClip caw = _ravenCaws[Random.Range(0, _ravenCaws.Length)];
            if (caw == null) return;

            Vector3 anchor = _localFootsteps != null ? _localFootsteps.transform.position : Vector3.zero;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float dist = Random.Range(16f, 32f);
            Vector3 pos = anchor + new Vector3(Mathf.Cos(angle) * dist, Random.Range(7f, 15f), Mathf.Sin(angle) * dist);

            SpellAudioPlayer.PlayAt(
                caw, pos,
                volume: distantRavenVolume,
                pitchMin: 0.86f, pitchMax: 1.06f,
                spatialBlend: 1.0f,
                minDistance: 6f, maxDistance: 60f,
                isAmbient: true);
        }
    }
}
