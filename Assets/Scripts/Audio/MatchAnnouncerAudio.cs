using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using MageArena.UI;

namespace MageArena.Audio
{
    public enum AnnouncerLine : byte
    {
        None = 0,
        MatchStart = 1,       // "начало матча" (synced at 3s remaining!)
        MatchEnd = 2,         // "конец матча"
        FirstBlood = 3,       // "first blood"
        Kill1 = 4,            // "убийство1"
        Kill2 = 5,            // "убийство2"
        Kill3 = 6,            // "убийство3"
        Death1 = 7,           // "смерть1"
        Death2 = 8,           // "смерть2"
        Suicide = 9,          // "самоубийство"
        FriendlyFire = 10,    // "френдли фаер"
        FlagStolenEnemy = 11, // "-флаг" (enemy stole our flag)
        FlagTakenAlly = 12    // "+флаг" (our team took enemy flag)
    }

    /// <summary>
    /// Persistent sky-overhead Arena Announcer voice system:
    /// - Positions its AudioSource +26m directly above the active camera/listener with hybrid 3D spread
    /// - Runs a real-time DSP chain (HighPass + Canyon/Arena Reverb + subtle distant mountain Echo)
    ///   so every line sounds like an iconic disembodied announcer booming down from high above the map!
    /// - Handles priority & clean single-slot queueing so announcer lines never overlap chaotically.
    /// </summary>
    [NoAutoStaticsCleanup]
    public class MatchAnnouncerAudio : MonoBehaviour
    {
        private const float SkyElevationMeters = 26.0f;
        private const float BaseAnnouncerGain = 1.0f;

        private static MatchAnnouncerAudio _instance;
        private static readonly Dictionary<AnnouncerLine, AudioClip> ClipCache = new Dictionary<AnnouncerLine, AudioClip>();

        private static readonly Dictionary<AnnouncerLine, string> ResourcePaths = new Dictionary<AnnouncerLine, string>
        {
            { AnnouncerLine.MatchStart, "Audio/Announcer/announcer_match_start" },
            { AnnouncerLine.MatchEnd, "Audio/Announcer/announcer_match_end" },
            { AnnouncerLine.FirstBlood, "Audio/Announcer/announcer_first_blood" },
            { AnnouncerLine.Kill1, "Audio/Announcer/announcer_kill_1" },
            { AnnouncerLine.Kill2, "Audio/Announcer/announcer_kill_2" },
            { AnnouncerLine.Kill3, "Audio/Announcer/announcer_kill_3" },
            { AnnouncerLine.Death1, "Audio/Announcer/announcer_death_1" },
            { AnnouncerLine.Death2, "Audio/Announcer/announcer_death_2" },
            { AnnouncerLine.Suicide, "Audio/Announcer/announcer_suicide" },
            { AnnouncerLine.FriendlyFire, "Audio/Announcer/announcer_friendly_fire" },
            { AnnouncerLine.FlagStolenEnemy, "Audio/Announcer/announcer_flag_stolen_enemy" },
            { AnnouncerLine.FlagTakenAlly, "Audio/Announcer/announcer_flag_taken_ally" }
        };

        private AudioSource _source;
        private AnnouncerLine _currentLine = AnnouncerLine.None;
        private AnnouncerLine _queuedLine = AnnouncerLine.None;
        private float _queueAge;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            ClipCache.Clear();
        }

        private static MatchAnnouncerAudio EnsureInstance()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("MatchAnnouncer_SkyRig");
            _instance = go.AddComponent<MatchAnnouncerAudio>();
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
            SetupSkyAudioChain();
            GameSettings.OnSettingsChanged += ApplyVolume;
            ApplyVolume();
        }

        private void OnDestroy()
        {
            GameSettings.OnSettingsChanged -= ApplyVolume;
            if (_instance == this) _instance = null;
        }

        private void SetupSkyAudioChain()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            // Hybrid 3D overhead projection: unmistakably radiates from high above the map while remaining loud & clear!
            _source.spatialBlend = 0.42f;
            _source.spread = 118f;
            _source.dopplerLevel = 0f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 42f;
            _source.maxDistance = 260f;
            _source.priority = 16;

            // 1) Gentle high-pass trims close-mic boom so it projects like an open-air sky PA / colosseum announcer
            var hpf = gameObject.AddComponent<AudioHighPassFilter>();
            hpf.cutoffFrequency = 145f;
            hpf.highpassResonanceQ = 1.0f;

            // 2) Open-sky arena / castle valley reverb for booming overhead presence
            var rev = gameObject.AddComponent<AudioReverbFilter>();
            rev.reverbPreset = AudioReverbPreset.User;
            rev.dryLevel = 0f;
            rev.room = -680f;
            rev.roomHF = -540f;
            rev.roomLF = -320f;
            rev.decayTime = 1.92f;
            rev.decayHFRatio = 0.62f;
            rev.reflectionsLevel = -820f;
            rev.reflectionsDelay = 0.044f;
            rev.reverbLevel = -490f;
            rev.reverbDelay = 0.068f;
            rev.hfReference = 5000f;
            rev.lfReference = 250f;
            rev.diffusion = 88f;
            rev.density = 82f;

            // 3) Subtle distant stone-valley slapback echo (keeps every syllable crisp & readable!)
            var echo = gameObject.AddComponent<AudioEchoFilter>();
            echo.delay = 195f;
            echo.decayRatio = 0.16f;
            echo.wetMix = 0.14f;
            echo.dryMix = 1.0f;
        }

        private void ApplyVolume()
        {
            if (_source == null) return;
            float sfx = GameSettings.EffectsVolume;
            // Keep announcer punchy & clear whenever EffectsVolume is non-zero; mute cleanly if slider is 0
            _source.volume = sfx <= 0.001f ? 0f : Mathf.Clamp01(BaseAnnouncerGain * Mathf.Lerp(0.32f, 1.0f, sfx));
        }

        private void UpdateSkyAnchorPosition()
        {
            // Keep announcer source hovering +26m directly above the active camera/listener ("где-то сверху карты")
            Transform anchor = null;
            var cam = Camera.main;
            if (cam != null && cam.isActiveAndEnabled)
            {
                anchor = cam.transform;
            }
            else
            {
                var listener = FindAnyObjectByType<AudioListener>();
                if (listener != null) anchor = listener.transform;
            }

            if (anchor != null)
            {
                transform.position = anchor.position + Vector3.up * SkyElevationMeters;
            }
        }

        private void LateUpdate()
        {
            UpdateSkyAnchorPosition();

            // Advance single-slot queue smoothly when current line finishes
            if (_source != null && !_source.isPlaying)
            {
                _currentLine = AnnouncerLine.None;
                if (_queuedLine != AnnouncerLine.None)
                {
                    var next = _queuedLine;
                    _queuedLine = AnnouncerLine.None;
                    _queueAge = 0f;
                    PlayImmediate(next);
                }
            }
            else if (_queuedLine != AnnouncerLine.None)
            {
                _queueAge += Time.unscaledDeltaTime;
                if (_queueAge > 5.5f)
                {
                    _queuedLine = AnnouncerLine.None;
                    _queueAge = 0f;
                }
            }
        }

        private static int GetPriority(AnnouncerLine line)
        {
            switch (line)
            {
                case AnnouncerLine.MatchStart:
                case AnnouncerLine.MatchEnd:
                    return 100;
                case AnnouncerLine.FirstBlood:
                    return 90;
                case AnnouncerLine.FlagStolenEnemy:
                case AnnouncerLine.FlagTakenAlly:
                    return 80;
                case AnnouncerLine.Suicide:
                case AnnouncerLine.FriendlyFire:
                    return 70;
                case AnnouncerLine.Kill1:
                case AnnouncerLine.Kill2:
                case AnnouncerLine.Kill3:
                case AnnouncerLine.Death1:
                case AnnouncerLine.Death2:
                    return 40;
                default:
                    return 0;
            }
        }

        public static void Play(AnnouncerLine line)
        {
            if (line == AnnouncerLine.None) return;
            EnsureInstance().PlayInternal(line);
        }

        public static void PreloadAll()
        {
            EnsureInstance();
            foreach (var kv in ResourcePaths)
            {
                LoadClip(kv.Key);
            }
        }

        public static AudioClip LoadClip(AnnouncerLine line)
        {
            if (ClipCache.TryGetValue(line, out var cached) && cached != null) return cached;
            if (!ResourcePaths.TryGetValue(line, out string path)) return null;
            var clip = Resources.Load<AudioClip>(path);
            if (clip != null) ClipCache[line] = clip;
            return clip;
        }

        public static AnnouncerLine PickRandomKillLine(float roll01 = -1f)
        {
            int idx = roll01 >= 0f ? Mathf.Clamp(Mathf.FloorToInt(roll01 * 3f), 0, 2) : Random.Range(0, 3);
            return idx == 0 ? AnnouncerLine.Kill1 : (idx == 1 ? AnnouncerLine.Kill2 : AnnouncerLine.Kill3);
        }

        public static AnnouncerLine PickRandomDeathLine(float roll01 = -1f)
        {
            int idx = roll01 >= 0f ? Mathf.Clamp(Mathf.FloorToInt(roll01 * 2f), 0, 1) : Random.Range(0, 2);
            return idx == 0 ? AnnouncerLine.Death1 : AnnouncerLine.Death2;
        }

        private void PlayInternal(AnnouncerLine line)
        {
            if (_source == null) return;

            int newPrio = GetPriority(line);
            int curPrio = _source.isPlaying ? GetPriority(_currentLine) : -1;

            // Critical match start/end lines ALWAYS play immediately (exact countdown sync!)
            if (newPrio >= 100 || !_source.isPlaying)
            {
                _queuedLine = AnnouncerLine.None;
                _queueAge = 0f;
                PlayImmediate(line);
                return;
            }

            // High-priority event interrupting low-priority chatter (20% kill/death)
            if (newPrio > curPrio && curPrio <= 40)
            {
                _queuedLine = AnnouncerLine.None;
                _queueAge = 0f;
                PlayImmediate(line);
                return;
            }

            // If a high-priority line is already playing, queue another high-priority line (drop low-priority chatter)
            if (newPrio >= 70)
            {
                if (_queuedLine == AnnouncerLine.None || newPrio >= GetPriority(_queuedLine))
                {
                    _queuedLine = line;
                    _queueAge = 0f;
                }
            }
        }

        private void PlayImmediate(AnnouncerLine line)
        {
            var clip = LoadClip(line);
            if (clip == null)
            {
                Debug.LogWarning($"[MatchAnnouncerAudio] Missing announcer clip for {line}!");
                return;
            }

            UpdateSkyAnchorPosition();
            ApplyVolume();
            _currentLine = line;
            _source.Stop();
            _source.clip = clip;
            _source.pitch = 1.0f;
            _source.Play();
        }
    }
}
