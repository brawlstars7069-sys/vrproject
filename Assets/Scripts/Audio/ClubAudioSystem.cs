using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using MageArena.Multiplayer;
using MageArena.UI;
using MageArena.World;

namespace MageArena.Audio
{
    public enum ClubLightMode : byte
    {
        Normal = 0,
        Alternating = 1,
        FastStrobe = 2,
        BassSync = 3
    }

    /// <summary>
    /// Spatialized Night Club music engine & DJ booth network controller:
    /// - Plays all 8 club tracks spatially FROM the Left & Right PA Speaker Stacks with authentic Club Reverb
    ///   (AudioReverbFilter) and real-time 3-band Biquad EQ (ClubEqFilter: Bass/Mid/Treble).
    /// - Auto-advances through tracks in random non-repeating shuffle order.
    /// - Syncs selectable spotlight lighting modes (Normal, Alternating, FastStrobe, BassSync) across MP & Solo.
    /// - Works identically in LAN/Radmin Multiplayer (synced via scene NetworkObject + NetworkVariables/RPCs)
    ///   and in Offline Solo mode!
    /// - Manages single-occupant DJ Booth ownership and automatically frees the booth if the DJ dies or disconnects.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class ClubAudioSystem : NetworkBehaviour
    {
        public static ClubAudioSystem Instance { get; private set; }

        [System.Serializable]
        public struct ClubTrackEntry
        {
            public string displayTitle;
            public string resourcePath;
            public AudioClip clip;
        }

        [Header("Club Speaker Stack AudioSources (Left & Right PA Towers)")]
        [SerializeField] private AudioSource leftSpeakerSource;
        [SerializeField] private AudioSource rightSpeakerSource;

        [Header("Playlist Tracks")]
        [SerializeField] private ClubTrackEntry[] tracks;

        // Networked Club Playback & DJ State
        public readonly NetworkVariable<int> NetTrackIndex = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> NetIsPlaying = new NetworkVariable<bool>(true);
        public readonly NetworkVariable<float> NetSyncTrackTime = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<double> NetSyncServerTime = new NetworkVariable<double>(0.0);
        public readonly NetworkVariable<float> NetClubVolume = new NetworkVariable<float>(0.85f);
        public readonly NetworkVariable<float> NetEqBass = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<float> NetEqMid = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<float> NetEqTreble = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<ulong> NetActiveDjClientId = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<FixedString64Bytes> NetActiveDjName = new NetworkVariable<FixedString64Bytes>(default);
        public readonly NetworkVariable<byte> NetLightMode = new NetworkVariable<byte>((byte)ClubLightMode.Normal);

        // Local / Solo fallback state
        private int _localTrackIndex;
        private bool _localIsPlaying = true;
        private float _localClubVolume = 0.85f;
        private float _localEqBass;
        private float _localEqMid;
        private float _localEqTreble;
        private ulong _localDjClientId = ulong.MaxValue;
        private string _localDjName = "";
        private ClubLightMode _localLightMode = ClubLightMode.Normal;

        private ClubEqFilter _leftEq;
        private ClubEqFilter _rightEq;
        private readonly List<int> _shuffleBag = new List<int>();
        private readonly List<int> _history = new List<int>();
        private int _appliedTrackIndex = -1;
        private float _serverSyncAccum;
        private float _smoothBeatEnergy;
        private float _smoothRmsEnergy;
        private float _bassRollingBaseline = 0.22f;
        private float _smoothBassPunch;
        private bool _wasPausedByMatchOver;

        public const ulong SoloClientId = 999999UL;

        public bool IsNetworked => IsSpawned && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        public int TrackCount => tracks != null ? tracks.Length : 0;
        public int CurrentTrackIndex => IsNetworked ? NetTrackIndex.Value : _localTrackIndex;
        public bool IsPlaying => IsNetworked ? NetIsPlaying.Value : _localIsPlaying;
        public float ClubVolume => IsNetworked ? NetClubVolume.Value : _localClubVolume;
        public float EqBass => IsNetworked ? NetEqBass.Value : _localEqBass;
        public float EqMid => IsNetworked ? NetEqMid.Value : _localEqMid;
        public float EqTreble => IsNetworked ? NetEqTreble.Value : _localEqTreble;
        public ulong ActiveDjClientId => IsNetworked ? NetActiveDjClientId.Value : _localDjClientId;
        public string ActiveDjName => IsNetworked ? NetActiveDjName.Value.ToString() : _localDjName;
        public bool HasActiveDj => ActiveDjClientId != ulong.MaxValue;
        public ClubLightMode CurrentLightMode => IsNetworked ? (ClubLightMode)NetLightMode.Value : _localLightMode;
        public float CurrentBeatEnergy => _smoothBeatEnergy;
        public float CurrentBassPunch => _smoothBassPunch;
        public float CurrentRmsEnergy => _smoothRmsEnergy;

        public string CurrentTrackTitle
        {
            get
            {
                int idx = CurrentTrackIndex;
                if (tracks == null || idx < 0 || idx >= tracks.Length) return "Нет трека";
                return string.IsNullOrEmpty(tracks[idx].displayTitle) ? $"Трек #{idx + 1}" : tracks[idx].displayTitle;
            }
        }

        public float CurrentTrackLength
        {
            get
            {
                int idx = CurrentTrackIndex;
                if (tracks == null || idx < 0 || idx >= tracks.Length || tracks[idx].clip == null) return 1f;
                return Mathf.Max(0.1f, tracks[idx].clip.length);
            }
        }

        public float CurrentPlaybackTime
        {
            get
            {
                if (leftSpeakerSource != null && leftSpeakerSource.clip != null)
                {
                    return Mathf.Clamp(leftSpeakerSource.time, 0f, leftSpeakerSource.clip.length);
                }
                return 0f;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        public void ConfigureInEditor(AudioSource leftSpeaker, AudioSource rightSpeaker)
        {
            leftSpeakerSource = leftSpeaker;
            rightSpeakerSource = rightSpeaker;
        }

        private void Awake()
        {
            Instance = this;
            EnsureDefaultPlaylist();
            ConfigureSpeakerAudioComponents();
        }

        private void Start()
        {
            // Ensure tracks are loaded and begin playing a random track immediately ONLY in Offline Solo mode.
            // In Multiplayer (IsListening == true), wait strictly for OnNetworkSpawn so clients never start a wrong random track!
            EnsureDefaultPlaylist();
            ConfigureSpeakerAudioComponents();
            bool isMultiplayerSession = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!isMultiplayerSession && !IsNetworked && TrackCount > 0)
            {
                int first = DrawNextRandomTrack(-1);
                _localTrackIndex = first;
                _localIsPlaying = true;
                ApplyTrackToSpeakers(first, 0f, true);
            }
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            EnsureDefaultPlaylist();
            ConfigureSpeakerAudioComponents();

            if (IsServer)
            {
                int first = DrawNextRandomTrack(-1);
                NetTrackIndex.Value = first;
                NetIsPlaying.Value = true;
                NetSyncTrackTime.Value = 0f;
                NetSyncServerTime.Value = NetworkManager.ServerTime.Time;
                NetClubVolume.Value = 0.85f;
                NetEqBass.Value = 0f;
                NetEqMid.Value = 0f;
                NetEqTreble.Value = 0f;
                NetActiveDjClientId.Value = ulong.MaxValue;
                NetActiveDjName.Value = default;
                NetLightMode.Value = (byte)ClubLightMode.Normal;
            }

            NetTrackIndex.OnValueChanged += HandleNetTrackChanged;
            NetIsPlaying.OnValueChanged += HandleNetPlayingChanged;
            NetSyncTrackTime.OnValueChanged += HandleNetSeekChanged;
            NetEqBass.OnValueChanged += HandleNetEqChanged;
            NetEqMid.OnValueChanged += HandleNetEqChanged;
            NetEqTreble.OnValueChanged += HandleNetEqChanged;

            // Apply current authoritative club track immediately for host & late-joining clients!
            float targetTime = ComputeExpectedAuthoritativeTime();
            ApplyTrackToSpeakers(NetTrackIndex.Value, targetTime, NetIsPlaying.Value);
            ApplyEqToSpeakers(NetEqBass.Value, NetEqMid.Value, NetEqTreble.Value);
        }

        public override void OnNetworkDespawn()
        {
            NetTrackIndex.OnValueChanged -= HandleNetTrackChanged;
            NetIsPlaying.OnValueChanged -= HandleNetPlayingChanged;
            NetSyncTrackTime.OnValueChanged -= HandleNetSeekChanged;
            NetEqBass.OnValueChanged -= HandleNetEqChanged;
            NetEqMid.OnValueChanged -= HandleNetEqChanged;
            NetEqTreble.OnValueChanged -= HandleNetEqChanged;
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this) Instance = null;
        }

        private void EnsureDefaultPlaylist()
        {
            if (tracks == null || tracks.Length < 8)
            {
                tracks = new[]
                {
                    new ClubTrackEntry { displayTitle = "kizaru — Дежавю", resourcePath = "Audio/ClubMusic/ClubTrack_01" },
                    new ClubTrackEntry { displayTitle = "TERRY — Домофон", resourcePath = "Audio/ClubMusic/ClubTrack_02" },
                    new ClubTrackEntry { displayTitle = "LIRANOV — Гюрза", resourcePath = "Audio/ClubMusic/ClubTrack_03" },
                    new ClubTrackEntry { displayTitle = "DAGames — Get Out (Hello Neighbor)", resourcePath = "Audio/ClubMusic/ClubTrack_04" },
                    new ClubTrackEntry { displayTitle = "Платина & OG Buda — Групи", resourcePath = "Audio/ClubMusic/ClubTrack_05" },
                    new ClubTrackEntry { displayTitle = "GONE.Fludd — МАМБЛ", resourcePath = "Audio/ClubMusic/ClubTrack_06" },
                    new ClubTrackEntry { displayTitle = "ivanzolo2004 — Марабу", resourcePath = "Audio/ClubMusic/ClubTrack_07" },
                    new ClubTrackEntry { displayTitle = "FACE — БУРГЕР", resourcePath = "Audio/ClubMusic/ClubTrack_08" },
                };
            }

            for (int i = 0; i < tracks.Length; i++)
            {
                if (tracks[i].clip == null && !string.IsNullOrEmpty(tracks[i].resourcePath))
                {
                    tracks[i].clip = Resources.Load<AudioClip>(tracks[i].resourcePath);
                }
            }
        }

        private void ConfigureSpeakerAudioComponents()
        {
            if (leftSpeakerSource == null)
            {
                var lGo = GameObject.Find("ClubSpeakerAudio_Left");
                if (lGo != null) leftSpeakerSource = lGo.GetComponent<AudioSource>();
            }
            if (rightSpeakerSource == null)
            {
                var rGo = GameObject.Find("ClubSpeakerAudio_Right");
                if (rGo != null) rightSpeakerSource = rGo.GetComponent<AudioSource>();
            }

            SetupSingleSpeaker(leftSpeakerSource, ref _leftEq, pan: -0.18f);
            SetupSingleSpeaker(rightSpeakerSource, ref _rightEq, pan: +0.18f);
        }

        private static void SetupSingleSpeaker(AudioSource src, ref ClubEqFilter eq, float pan)
        {
            if (src == null) return;
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 1.0f; // 100% 3D spatialized sound coming directly FROM the club speakers!
            src.dopplerLevel = 0f;
            src.spread = 52f;
            src.panStereo = pan;
            src.minDistance = 5.5f;
            src.maxDistance = 58f;
            src.rolloffMode = AudioRolloffMode.Custom;

            // Realistic club indoor-to-outdoor attenuation curve: loud & punchy across the whole club (0..12m),
            // smoothly fading into deep muffled distant bass outside in the dark night forest (12..58m)!
            var curve = new AnimationCurve(
                new Keyframe(0.0f, 1.00f),
                new Keyframe(8.5f, 0.92f),
                new Keyframe(14.5f, 0.56f),
                new Keyframe(24.0f, 0.24f),
                new Keyframe(38.0f, 0.08f),
                new Keyframe(58.0f, 0.00f));
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);

            // Real-time 3-band Biquad EQ (placed BEFORE ReverbFilter so EQ shapes the tone going into club acoustics!)
            eq = src.GetComponent<ClubEqFilter>();
            if (eq == null) eq = src.gameObject.AddComponent<ClubEqFilter>();

            // Genuine Night Club Hall Reverb on every track!
            var rev = src.GetComponent<AudioReverbFilter>();
            if (rev == null) rev = src.gameObject.AddComponent<AudioReverbFilter>();
            rev.reverbPreset = AudioReverbPreset.User;
            rev.dryLevel = 0f;
            rev.room = -420f;
            rev.roomHF = -620f;
            rev.roomLF = -120f;
            rev.decayTime = 1.85f;
            rev.decayHFRatio = 0.62f;
            rev.reflectionsLevel = -850f;
            rev.reflectionsDelay = 0.018f;
            rev.reverbLevel = 260f;
            rev.reverbDelay = 0.032f;
            rev.hfReference = 5000f;
            rev.lfReference = 240f;
            rev.diffusion = 88f;
            rev.density = 92f;
        }

        private void Update()
        {
            if (TrackCount == 0 || leftSpeakerSource == null) return;

            bool isMatchOver = (LobbyAndMatchManager.Instance != null &&
                                LobbyAndMatchManager.Instance.Phase.Value == MatchPhase.MatchOver)
                            || (ClubKothZone.Instance != null && ClubKothZone.Instance.IsSoloMatchOver);

            // Compute live speaker volume respecting GameSettings.MusicVolume & MatchOver ducking
            float targetVol = isMatchOver ? 0f : Mathf.Clamp01(ClubVolume * GameSettings.MusicVolume * 0.92f);
            if (leftSpeakerSource != null) leftSpeakerSource.volume = targetVol;
            if (rightSpeakerSource != null) rightSpeakerSource.volume = targetVol;

            if (isMatchOver && !_wasPausedByMatchOver)
            {
                _wasPausedByMatchOver = true;
            }
            else if (!isMatchOver && _wasPausedByMatchOver)
            {
                _wasPausedByMatchOver = false;
            }

            // Keep left & right speaker towers sample-locked cleanly
            if (leftSpeakerSource != null && rightSpeakerSource != null && leftSpeakerSource.isPlaying && rightSpeakerSource.isPlaying)
            {
                if (Mathf.Abs(leftSpeakerSource.time - rightSpeakerSource.time) > 0.045f)
                {
                    rightSpeakerSource.time = Mathf.Clamp(leftSpeakerSource.time, 0f, Mathf.Max(0f, rightSpeakerSource.clip.length - 0.05f));
                }
            }

            // Track auto-advance in random order when current song ends (Server in MP, local in Solo)
            bool isAuthority = !IsNetworked || IsServer;
            if (isAuthority && IsPlaying && !isMatchOver)
            {
                var clip = leftSpeakerSource.clip;
                bool finished = clip != null && (!leftSpeakerSource.isPlaying || leftSpeakerSource.time >= clip.length - 0.12f);
                if (finished)
                {
                    AdvanceToRandomTrackAuthoritative();
                }

                // Periodic timestamp sync so clients never drift out of sync
                if (IsNetworked)
                {
                    _serverSyncAccum += Time.deltaTime;
                    if (_serverSyncAccum >= 3.0f)
                    {
                        _serverSyncAccum = 0f;
                        NetSyncTrackTime.Value = CurrentPlaybackTime;
                        NetSyncServerTime.Value = NetworkManager.ServerTime.Time;
                    }
                }
            }
            else if (IsNetworked && !IsServer && NetIsPlaying.Value && leftSpeakerSource.clip != null)
            {
                // Gentle client drift correction (>0.45s drift snaps smoothly)
                float expected = ComputeExpectedAuthoritativeTime();
                if (Mathf.Abs(leftSpeakerSource.time - expected) > 0.45f)
                {
                    SeekSpeakersLocal(expected);
                }
            }

            // Server monitors active DJ occupancy: if DJ dies or disconnects, immediately free the booth!
            if (IsNetworked && IsServer && NetActiveDjClientId.Value != ulong.MaxValue)
            {
                ulong djId = NetActiveDjClientId.Value;
                var djPlayer = FindNetworkPlayerByClientId(djId);
                if (djPlayer == null || !djPlayer.IsSpawned || djPlayer.IsDead.Value)
                {
                    NetActiveDjClientId.Value = ulong.MaxValue;
                    NetActiveDjName.Value = default;
                }
            }

            // Smooth live audio energy & adaptive kick/bass onset punch for dancefloor LEDs and BassSync spotlights!
            float rawBass = 0f;
            float rawRms = 0f;
            if (IsPlaying && !isMatchOver && targetVol > 0.005f)
            {
                if (_leftEq != null) { rawBass = Mathf.Max(rawBass, _leftEq.CurrentBassEnergy); rawRms = Mathf.Max(rawRms, _leftEq.CurrentRmsEnergy); }
                if (_rightEq != null) { rawBass = Mathf.Max(rawBass, _rightEq.CurrentBassEnergy); rawRms = Mathf.Max(rawRms, _rightEq.CurrentRmsEnergy); }
            }
            float beatRate = rawBass > _smoothBeatEnergy ? 34f : 12f;
            _smoothBeatEnergy = Mathf.Lerp(_smoothBeatEnergy, rawBass, Mathf.Clamp01(Time.deltaTime * beatRate));
            _smoothRmsEnergy = Mathf.Lerp(_smoothRmsEnergy, rawRms, Mathf.Clamp01(Time.deltaTime * 12f));

            // Adaptive baseline lets BassSync snap brightly on kicks/808 drops across tracks of any loudness!
            _bassRollingBaseline = Mathf.Lerp(_bassRollingBaseline, Mathf.Max(0.10f, rawBass * 0.72f), Mathf.Clamp01(Time.deltaTime * 2.2f));
            float rawPunch = IsPlaying && !isMatchOver && targetVol > 0.005f
                ? Mathf.Clamp01((rawBass - _bassRollingBaseline * 0.78f) * 2.65f + rawBass * 0.35f)
                : 0f;
            float punchRate = rawPunch > _smoothBassPunch ? 48f : 11f;
            _smoothBassPunch = Mathf.Lerp(_smoothBassPunch, rawPunch, Mathf.Clamp01(Time.deltaTime * punchRate));
        }

        private float ComputeExpectedAuthoritativeTime()
        {
            float baseT = NetSyncTrackTime.Value;
            if (NetIsPlaying.Value && NetworkManager.Singleton != null)
            {
                double elapsed = NetworkManager.Singleton.ServerTime.Time - NetSyncServerTime.Value;
                if (elapsed > 0.0 && elapsed < 600.0) baseT += (float)elapsed;
            }
            float len = CurrentTrackLength;
            return Mathf.Clamp(baseT, 0f, Mathf.Max(0f, len - 0.1f));
        }

        private int DrawNextRandomTrack(int excludeIdx)
        {
            if (TrackCount <= 1) return 0;
            if (_shuffleBag.Count == 0)
            {
                for (int i = 0; i < TrackCount; i++) _shuffleBag.Add(i);
                for (int i = _shuffleBag.Count - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    (_shuffleBag[i], _shuffleBag[j]) = (_shuffleBag[j], _shuffleBag[i]);
                }
                if (_shuffleBag.Count > 1 && _shuffleBag[_shuffleBag.Count - 1] == excludeIdx)
                {
                    (_shuffleBag[0], _shuffleBag[_shuffleBag.Count - 1]) = (_shuffleBag[_shuffleBag.Count - 1], _shuffleBag[0]);
                }
            }
            int next = _shuffleBag[_shuffleBag.Count - 1];
            _shuffleBag.RemoveAt(_shuffleBag.Count - 1);
            return next;
        }

        private void AdvanceToRandomTrackAuthoritative()
        {
            int cur = CurrentTrackIndex;
            if (cur >= 0) _history.Add(cur);
            if (_history.Count > 24) _history.RemoveAt(0);
            int next = DrawNextRandomTrack(cur);
            SetTrackAuthoritative(next, 0f, true);
        }

        private void SetTrackAuthoritative(int index, float startTime, bool play)
        {
            if (TrackCount == 0) return;
            index = ((index % TrackCount) + TrackCount) % TrackCount;
            if (IsNetworked)
            {
                if (!IsServer) return;
                NetTrackIndex.Value = index;
                NetIsPlaying.Value = play;
                NetSyncTrackTime.Value = startTime;
                NetSyncServerTime.Value = NetworkManager.ServerTime.Time;
                ApplyTrackToSpeakers(index, startTime, play);
            }
            else
            {
                _localTrackIndex = index;
                _localIsPlaying = play;
                ApplyTrackToSpeakers(index, startTime, play);
            }
        }

        private void ApplyTrackToSpeakers(int index, float startTime, bool shouldPlay)
        {
            if (tracks == null || index < 0 || index >= tracks.Length) return;
            EnsureDefaultPlaylist();
            var clip = tracks[index].clip;
            if (clip == null) return;

            bool clipChanged = _appliedTrackIndex != index || (leftSpeakerSource != null && leftSpeakerSource.clip != clip);
            _appliedTrackIndex = index;

            float safeTime = Mathf.Clamp(startTime, 0f, Mathf.Max(0f, clip.length - 0.08f));
            ApplyToSingleSpeaker(leftSpeakerSource, clip, clipChanged, safeTime, shouldPlay);
            ApplyToSingleSpeaker(rightSpeakerSource, clip, clipChanged, safeTime, shouldPlay);
        }

        private static void ApplyToSingleSpeaker(AudioSource src, AudioClip clip, bool clipChanged, float safeTime, bool shouldPlay)
        {
            if (src == null) return;
            if (clipChanged)
            {
                src.Stop();
                src.clip = clip;
            }
            src.time = safeTime;
            if (shouldPlay)
            {
                if (!src.isPlaying) src.Play();
            }
            else
            {
                if (src.isPlaying) src.Pause();
            }
        }

        private void SeekSpeakersLocal(float timeSec)
        {
            float maxLen = CurrentTrackLength;
            float t = Mathf.Clamp(timeSec, 0f, Mathf.Max(0f, maxLen - 0.08f));
            if (leftSpeakerSource != null && leftSpeakerSource.clip != null) leftSpeakerSource.time = t;
            if (rightSpeakerSource != null && rightSpeakerSource.clip != null) rightSpeakerSource.time = t;
        }

        private void ApplyEqToSpeakers(float bassDb, float midDb, float trebleDb)
        {
            _leftEq?.SetGains(bassDb, midDb, trebleDb);
            _rightEq?.SetGains(bassDb, midDb, trebleDb);
        }

        // =========================================================================
        // NETWORK VARIABLE CALLBACKS
        // =========================================================================
        private void HandleNetTrackChanged(int _, int newIdx)
        {
            ApplyTrackToSpeakers(newIdx, ComputeExpectedAuthoritativeTime(), NetIsPlaying.Value);
        }

        private void HandleNetPlayingChanged(bool _, bool nowPlaying)
        {
            ApplyTrackToSpeakers(NetTrackIndex.Value, ComputeExpectedAuthoritativeTime(), nowPlaying);
        }

        private void HandleNetSeekChanged(float _, float newTime)
        {
            if (!IsServer && leftSpeakerSource != null && leftSpeakerSource.clip != null)
            {
                float target = ComputeExpectedAuthoritativeTime();
                if (Mathf.Abs(leftSpeakerSource.time - target) > 0.25f)
                {
                    SeekSpeakersLocal(target);
                }
            }
        }

        private void HandleNetEqChanged(float _, float __)
        {
            ApplyEqToSpeakers(NetEqBass.Value, NetEqMid.Value, NetEqTreble.Value);
        }

        // =========================================================================
        // PUBLIC DJ COMMAND API (WORKS IN BOTH MULTIPLAYER & SOLO!)
        // =========================================================================
        public ulong GetLocalActorClientId()
        {
            if (IsNetworked && NetworkManager.Singleton != null)
                return NetworkManager.Singleton.LocalClientId;
            return SoloClientId;
        }

        public bool IsLocalPlayerActiveDj()
        {
            return ActiveDjClientId == GetLocalActorClientId();
        }

        public void RequestEnterDj(string playerName)
        {
            if (string.IsNullOrWhiteSpace(playerName)) playerName = GameSettings.PlayerName;
            if (IsNetworked)
            {
                EnterDjBoothServerRpc(new FixedString64Bytes(playerName));
            }
            else
            {
                if (_localDjClientId == ulong.MaxValue)
                {
                    _localDjClientId = SoloClientId;
                    _localDjName = playerName;
                }
            }
        }

        public void RequestExitDj()
        {
            if (IsNetworked)
            {
                ExitDjBoothServerRpc();
            }
            else
            {
                if (_localDjClientId == SoloClientId)
                {
                    _localDjClientId = ulong.MaxValue;
                    _localDjName = "";
                }
            }
        }

        public void TogglePlayPause()
        {
            if (IsNetworked) TogglePlayPauseServerRpc();
            else
            {
                _localIsPlaying = !_localIsPlaying;
                ApplyTrackToSpeakers(_localTrackIndex, CurrentPlaybackTime, _localIsPlaying);
            }
        }

        public void NextTrack()
        {
            if (IsNetworked) NextTrackServerRpc();
            else AdvanceToRandomTrackAuthoritative();
        }

        public void PreviousTrack()
        {
            if (IsNetworked) PrevTrackServerRpc();
            else
            {
                int prev = _history.Count > 0 ? _history[_history.Count - 1] : (_localTrackIndex - 1 + TrackCount) % Mathf.Max(1, TrackCount);
                if (_history.Count > 0) _history.RemoveAt(_history.Count - 1);
                SetTrackAuthoritative(prev, 0f, true);
            }
        }

        public void SeekToSeconds(float seconds)
        {
            float clamped = Mathf.Clamp(seconds, 0f, Mathf.Max(0f, CurrentTrackLength - 0.1f));
            if (IsNetworked) SeekTrackServerRpc(clamped);
            else SeekSpeakersLocal(clamped);
        }

        public void SetClubVolume(float vol01)
        {
            float v = Mathf.Clamp01(vol01);
            if (IsNetworked) SetClubVolumeServerRpc(v);
            else _localClubVolume = v;
        }

        public void SetEqualizer(float bassDb, float midDb, float trebleDb)
        {
            float b = Mathf.Clamp(bassDb, -12f, 12f);
            float m = Mathf.Clamp(midDb, -12f, 12f);
            float t = Mathf.Clamp(trebleDb, -12f, 12f);
            if (IsNetworked) SetEqualizerServerRpc(b, m, t);
            else
            {
                _localEqBass = b;
                _localEqMid = m;
                _localEqTreble = t;
                ApplyEqToSpeakers(b, m, t);
            }
        }

        public void SetLightMode(ClubLightMode mode)
        {
            byte val = (byte)Mathf.Clamp((int)mode, 0, 3);
            if (IsNetworked) SetLightModeServerRpc(val);
            else _localLightMode = (ClubLightMode)val;
        }

        // =========================================================================
        // SERVER RPCs (AUTHORITATIVE MULTIPLAYER DJ CONTROL)
        // =========================================================================
        public void ForceReleaseDjIfClientServer(ulong clientId)
        {
            if (!IsNetworked || !IsServer) return;
            if (NetActiveDjClientId.Value == clientId)
            {
                NetActiveDjClientId.Value = ulong.MaxValue;
                NetActiveDjName.Value = default;
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void EnterDjBoothServerRpc(FixedString64Bytes playerName, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (NetActiveDjClientId.Value != ulong.MaxValue && NetActiveDjClientId.Value != sender) return;

            var lobby = LobbyAndMatchManager.Instance;
            if (lobby != null && lobby.IsSpawned)
            {
                if (lobby.Phase.Value != MatchPhase.Playing || lobby.MatchCountdownRemaining.Value > 0.05f) return;
            }

            var player = FindNetworkPlayerByClientId(sender);
            if (player == null || !player.IsSpawned || player.IsDead.Value) return;

            var booth = FindAnyObjectByType<ClubDjBoothInteractable>();
            if (booth != null && Vector3.Distance(player.transform.position, booth.transform.position) > 5.5f) return;

            NetActiveDjClientId.Value = sender;
            string cleanName = playerName.ToString();
            if (lobby != null && lobby.TryGetPlayer(sender, out var pd))
            {
                cleanName = pd.PlayerName.ToString();
            }
            NetActiveDjName.Value = new FixedString64Bytes(string.IsNullOrWhiteSpace(cleanName) ? $"Mage_{sender}" : cleanName);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void ExitDjBoothServerRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (NetActiveDjClientId.Value == sender)
            {
                NetActiveDjClientId.Value = ulong.MaxValue;
                NetActiveDjName.Value = default;
                NetLightMode.Value = (byte)ClubLightMode.Normal;
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void TogglePlayPauseServerRpc(RpcParams rpcParams = default)
        {
            if (NetActiveDjClientId.Value != rpcParams.Receive.SenderClientId) return;
            float curTime = CurrentPlaybackTime;
            bool nextPlay = !NetIsPlaying.Value;
            NetSyncTrackTime.Value = curTime;
            NetSyncServerTime.Value = NetworkManager.ServerTime.Time;
            NetIsPlaying.Value = nextPlay;
            ApplyTrackToSpeakers(NetTrackIndex.Value, curTime, nextPlay);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void NextTrackServerRpc(RpcParams rpcParams = default)
        {
            if (NetActiveDjClientId.Value != rpcParams.Receive.SenderClientId) return;
            AdvanceToRandomTrackAuthoritative();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void PrevTrackServerRpc(RpcParams rpcParams = default)
        {
            if (NetActiveDjClientId.Value != rpcParams.Receive.SenderClientId) return;
            int prev = _history.Count > 0 ? _history[_history.Count - 1] : (NetTrackIndex.Value - 1 + TrackCount) % Mathf.Max(1, TrackCount);
            if (_history.Count > 0) _history.RemoveAt(_history.Count - 1);
            SetTrackAuthoritative(prev, 0f, true);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SeekTrackServerRpc(float seconds, RpcParams rpcParams = default)
        {
            if (NetActiveDjClientId.Value != rpcParams.Receive.SenderClientId) return;
            float t = Mathf.Clamp(seconds, 0f, Mathf.Max(0f, CurrentTrackLength - 0.1f));
            NetSyncTrackTime.Value = t;
            NetSyncServerTime.Value = NetworkManager.ServerTime.Time;
            SeekSpeakersLocal(t);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetClubVolumeServerRpc(float vol01, RpcParams rpcParams = default)
        {
            if (NetActiveDjClientId.Value != rpcParams.Receive.SenderClientId) return;
            NetClubVolume.Value = Mathf.Clamp01(vol01);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetEqualizerServerRpc(float bassDb, float midDb, float trebleDb, RpcParams rpcParams = default)
        {
            if (NetActiveDjClientId.Value != rpcParams.Receive.SenderClientId) return;
            NetEqBass.Value = Mathf.Clamp(bassDb, -12f, 12f);
            NetEqMid.Value = Mathf.Clamp(midDb, -12f, 12f);
            NetEqTreble.Value = Mathf.Clamp(trebleDb, -12f, 12f);
            ApplyEqToSpeakers(NetEqBass.Value, NetEqMid.Value, NetEqTreble.Value);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetLightModeServerRpc(byte modeByte, RpcParams rpcParams = default)
        {
            if (NetActiveDjClientId.Value != rpcParams.Receive.SenderClientId) return;
            NetLightMode.Value = (byte)Mathf.Clamp(modeByte, 0, 3);
        }

        private static NetworkPlayerController FindNetworkPlayerByClientId(ulong clientId)
        {
            var players = FindObjectsByType<NetworkPlayerController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null && players[i].OwnerClientId == clientId) return players[i];
            }
            return null;
        }
    }
}
