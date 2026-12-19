using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using MageArena.Audio;
using MageArena.Combat;
using MageArena.Movement;
using MageArena.Multiplayer;
using MageArena.UI;

namespace MageArena.World
{
    /// <summary>
    /// King of the Hill (Царь горы) scoring zone & Solo fallback match timer for "Хижина Кобейна" (NightClubArenaScene):
    /// - Alive player standing inside the Club building interior earns +1 point per second.
    /// - Alive player standing at the DJ Booth earns +2 points per second (instead of +1).
    /// - Outside the club building (or while dead / on the roof) earns 0 points per second.
    /// - In Multiplayer, LobbyAndMatchManager calls this zone authoritatively on the Server.
    /// - In Offline Solo play, this component tracks the local timer & score so Solo KotH works end-to-end!
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class ClubKothZone : MonoBehaviour
    {
        public static ClubKothZone Instance { get; private set; }

        public const float ClubInteriorPointsPerSecond = 1.0f;
        public const float DjBoothPointsPerSecond = 2.0f;

        [Header("Club Building Interior Scoring Bounds (World Space)")]
        [SerializeField] private Vector3 clubInteriorCenterWorld = new Vector3(0f, 3.65f, 16.0f);
        [SerializeField] private Vector3 clubInteriorSize = new Vector3(19.7f, 8.1f, 19.7f);

        [Header("Solo Mode Match Duration (Seconds)")]
        [SerializeField] private float soloMatchDurationSeconds = 300f;

        private float _soloTimeRemaining;
        private float _soloScoreAccum;
        private bool _soloMatchOver;
        private MageMovementController _cachedSoloMove;
        private CombatTarget _cachedSoloTarget;

        public Bounds ClubInteriorBounds => new Bounds(clubInteriorCenterWorld, clubInteriorSize);
        public float SoloTimeRemaining => _soloTimeRemaining;
        public int SoloScore => Mathf.FloorToInt(_soloScoreAccum);
        public bool IsSoloMatchOver => _soloMatchOver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        public void ConfigureInEditor(Vector3 centerWorld, Vector3 sizeWorld, float soloDurationSec = 300f)
        {
            clubInteriorCenterWorld = centerWorld;
            clubInteriorSize = sizeWorld;
            soloMatchDurationSeconds = Mathf.Max(60f, soloDurationSec);
        }

        private void Awake()
        {
            Instance = this;
            _soloTimeRemaining = Mathf.Max(60f, soloMatchDurationSeconds);
            _soloScoreAccum = 0f;
            _soloMatchOver = false;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public bool IsPointInsideClub(Vector3 worldPos)
        {
            // Slightly lift sample point by 0.5m (waist height) so feet at Y=0.06 never miss the floor plane
            Vector3 probe = worldPos + Vector3.up * 0.5f;
            return ClubInteriorBounds.Contains(probe);
        }

        /// <summary>
        /// Pure KotH scoring rate rule:
        /// - Dead -> 0 pts/sec
        /// - Standing at DJ Booth -> 2 pts/sec
        /// - Inside Club Building -> 1 pt/sec
        /// - Outside Club Building -> 0 pts/sec
        /// </summary>
        public static float ComputeKothRatePerSecond(bool isAlive, bool isInsideClub, bool isDjing)
        {
            if (!isAlive) return 0f;
            if (isDjing) return DjBoothPointsPerSecond;
            if (isInsideClub) return ClubInteriorPointsPerSecond;
            return 0f;
        }

        /// <summary>
        /// Pure winner selection for King of the Hill results: highest Score -> highest Kills -> lowest Deaths.
        /// </summary>
        public static string SelectKothWinnerName(IReadOnlyList<NetworkPlayerData> players)
        {
            if (players == null || players.Count == 0) return "Ничья";

            int bestIdx = 0;
            bool tiedAtTop = false;
            for (int i = 1; i < players.Count; i++)
            {
                int cmp = CompareKothRank(players[i], players[bestIdx]);
                if (cmp < 0)
                {
                    bestIdx = i;
                    tiedAtTop = false;
                }
                else if (cmp == 0)
                {
                    tiedAtTop = true;
                }
            }

            if (tiedAtTop) return "Ничья";
            string name = players[bestIdx].PlayerName.ToString();
            return string.IsNullOrWhiteSpace(name) ? "Ничья" : name;
        }

        public static int CompareKothRank(NetworkPlayerData a, NetworkPlayerData b)
        {
            int s = b.Score.CompareTo(a.Score);
            if (s != 0) return s;
            int k = b.Kills.CompareTo(a.Kills);
            if (k != 0) return k;
            int d = a.Deaths.CompareTo(b.Deaths);
            if (d != 0) return d;
            return b.Assists.CompareTo(a.Assists);
        }

        /// <summary>
        /// Evaluates the local player's live KotH earning rate (0, 1, or 2 pts/sec) for HUD display in both MP & Solo.
        /// </summary>
        public float GetLocalPlayerCurrentRate()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                var localObj = NetworkManager.Singleton.LocalClient?.PlayerObject;
                var npc = localObj != null ? localObj.GetComponent<NetworkPlayerController>() : null;
                if (npc == null || npc.IsDead.Value) return 0f;

                bool isDj = npc.NetIsDjing.Value || (ClubAudioSystem.Instance != null && ClubAudioSystem.Instance.IsLocalPlayerActiveDj());
                bool inside = isDj || IsPointInsideClub(npc.transform.position);
                return ComputeKothRatePerSecond(isAlive: true, isInsideClub: inside, isDjing: isDj);
            }

            ResolveSoloPlayer();
            if (_cachedSoloMove == null) return 0f;
            bool soloAlive = _cachedSoloTarget == null || _cachedSoloTarget.Model == null || _cachedSoloTarget.Model.CurrentHp > 0f;
            bool soloDj = _cachedSoloMove.IsDjing || (ClubAudioSystem.Instance != null && ClubAudioSystem.Instance.IsLocalPlayerActiveDj());
            bool soloInside = soloDj || IsPointInsideClub(_cachedSoloMove.transform.position);
            return ComputeKothRatePerSecond(soloAlive, soloInside, soloDj);
        }

        private void Update()
        {
            // Multiplayer matches are scored strictly server-authoritatively inside LobbyAndMatchManager!
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) return;
            if (_soloMatchOver) return;

            if (MatchStartCountdownController.Instance != null && MatchStartCountdownController.Instance.IsCountdownActive)
                return;

            _soloTimeRemaining = Mathf.Max(0f, _soloTimeRemaining - Time.deltaTime);

            float rate = GetLocalPlayerCurrentRate();
            if (rate > 0f)
            {
                _soloScoreAccum += rate * Time.deltaTime;
            }

            if (_soloTimeRemaining <= 0f)
            {
                _soloMatchOver = true;
            }
        }

        private void ResolveSoloPlayer()
        {
            if (_cachedSoloMove != null && _cachedSoloMove.gameObject.activeInHierarchy) return;
            var moves = FindObjectsByType<MageMovementController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < moves.Length; i++)
            {
                if (moves[i] != null && moves[i].enabled && moves[i].gameObject.activeInHierarchy)
                {
                    _cachedSoloMove = moves[i];
                    _cachedSoloTarget = moves[i].GetComponent<CombatTarget>();
                    return;
                }
            }
        }
    }
}
