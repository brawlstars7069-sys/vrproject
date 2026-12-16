using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using MageArena.UI;

namespace MageArena.Magic
{
    [NoAutoStaticsCleanup]
    public class SpellAudioPlayer : MonoBehaviour
    {
        private static SpellAudioPlayer _instance;
        private readonly List<AudioSource> _pool = new List<AudioSource>();
        private const int InitialPoolSize = 24;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private static SpellAudioPlayer EnsureInstance()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("SpellAudioPlayer");
            _instance = go.AddComponent<SpellAudioPlayer>();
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
            for (int i = 0; i < InitialPoolSize; i++)
            {
                _pool.Add(CreatePooledSource(i));
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private AudioSource CreatePooledSource(int index)
        {
            var child = new GameObject($"SpellSfx_{index}");
            child.transform.SetParent(transform, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1.0f;
            src.minDistance = 2.8f;
            src.maxDistance = 48f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.dopplerLevel = 0.25f;
            src.spread = 18f;
            return src;
        }

        private AudioSource GetFreeSource()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i] != null && !_pool[i].isPlaying)
                {
                    return _pool[i];
                }
            }
            var extra = CreatePooledSource(_pool.Count);
            _pool.Add(extra);
            return extra;
        }

        public static void PlayAt(
            AudioClip clip,
            Vector3 position,
            float volume = 0.75f,
            float pitchMin = 0.93f,
            float pitchMax = 1.07f,
            float spatialBlend = 1.0f,
            float minDistance = 2.8f,
            float maxDistance = 48f,
            bool isAmbient = false)
        {
            if (clip == null) return;
            float catVol = isAmbient ? GameSettings.AmbientVolume : GameSettings.EffectsVolume;
            float finalVol = Mathf.Clamp01(volume * catVol);
            if (finalVol <= 0.0005f) return;

            var inst = EnsureInstance();
            var src = inst.GetFreeSource();
            src.transform.position = position;
            src.clip = clip;
            src.volume = finalVol;
            src.pitch = Random.Range(pitchMin, pitchMax);
            src.spatialBlend = Mathf.Clamp01(spatialBlend);
            src.minDistance = Mathf.Max(0.5f, minDistance);
            src.maxDistance = Mathf.Max(minDistance + 2f, maxDistance);
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.dopplerLevel = 0.25f;
            src.spread = 18f;
            src.loop = false;
            src.Play();
        }

        public static AudioSource AttachLoop(GameObject host, AudioClip clip, float volume = 0.55f, float maxDistance = 36f, bool isAmbient = false)
        {
            if (host == null || clip == null) return null;
            var src = host.AddComponent<AudioSource>();
            src.clip = clip;
            float catVol = isAmbient ? GameSettings.AmbientVolume : GameSettings.EffectsVolume;
            src.volume = Mathf.Clamp01(volume * catVol);
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 1.0f;
            src.minDistance = 3.0f;
            src.maxDistance = Mathf.Max(12f, maxDistance);
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.dopplerLevel = 0.25f;
            src.spread = 22f;
            src.Play();

            var scaler = host.AddComponent<ScaledLoopVolume>();
            scaler.Bind(src, volume, isAmbient);
            return src;
        }
    }

    /// <summary>
    /// Keeps looping spatial AudioSources synchronized live with Effects/Ambient volume sliders.
    /// </summary>
    public class ScaledLoopVolume : MonoBehaviour
    {
        private AudioSource _src;
        private float _baseVolume;
        private bool _isAmbient;

        public void Bind(AudioSource src, float baseVolume, bool isAmbient)
        {
            _src = src;
            _baseVolume = baseVolume;
            _isAmbient = isAmbient;
            Apply();
        }

        private void OnEnable()
        {
            GameSettings.OnSettingsChanged += Apply;
            Apply();
        }

        private void OnDisable()
        {
            GameSettings.OnSettingsChanged -= Apply;
        }

        private void Apply()
        {
            if (_src == null) return;
            float mult = _isAmbient ? GameSettings.AmbientVolume : GameSettings.EffectsVolume;
            _src.volume = Mathf.Clamp01(_baseVolume * mult);
        }
    }
}
