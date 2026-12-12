using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace MageArena.Magic
{
    [NoAutoStaticsCleanup]
    public class SpellAudioPlayer : MonoBehaviour
    {
        private static SpellAudioPlayer _instance;
        private readonly List<AudioSource> _pool = new List<AudioSource>();
        private const int InitialPoolSize = 12;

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
            src.spatialBlend = 0.85f;
            src.minDistance = 2f;
            src.maxDistance = 35f;
            src.rolloffMode = AudioRolloffMode.Linear;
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

        public static void PlayAt(AudioClip clip, Vector3 position, float volume = 0.75f, float pitchMin = 0.93f, float pitchMax = 1.07f, float spatialBlend = 0.85f)
        {
            if (clip == null) return;
            var inst = EnsureInstance();
            var src = inst.GetFreeSource();
            src.transform.position = position;
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.pitch = Random.Range(pitchMin, pitchMax);
            src.spatialBlend = spatialBlend;
            src.loop = false;
            src.Play();
        }

        public static AudioSource AttachLoop(GameObject host, AudioClip clip, float volume = 0.55f, float maxDistance = 28f)
        {
            if (host == null || clip == null) return null;
            var src = host.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume);
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0.9f;
            src.minDistance = 2f;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.Play();
            return src;
        }
    }
}
