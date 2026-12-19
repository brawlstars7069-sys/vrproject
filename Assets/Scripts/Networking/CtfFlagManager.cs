using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using MageArena.Audio;
using MageArena.Combat;
using MageArena.Magic;
using MageArena.Movement;
using MageArena.UI;
using MageArena.Visuals;

namespace MageArena.Multiplayer
{
    public enum FlagState : byte
    {
        AtBase = 0,
        Carried = 1,
        Dropped = 2
    }

    /// <summary>
    /// Authoritative Capture The Flag controller for CTF.unity.
    /// Works seamlessly in BOTH LAN/Radmin Multiplayer (via NGO NetworkVariables & RPCs)
    /// AND Offline Solo Mode (so the user can test flag pickup/drop/capture/animations locally!).
    ///
    /// Rules implemented:
    /// - Approach enemy flag (at base or dropped) & press [F] to pick up.
    /// - While carrying a flag, melee & spells are blocked; press [F] to drop flag at feet & regain combat.
    /// - Bring enemy flag to own team's base stand -> +1 point, enemy flag respawns at enemy base,
    ///   all respawn cooldowns on the map reset to 3s.
    /// - Dying while carrying drops the flag upright at death spot (never despawns until picked up).
    /// - Pressing [F] on own team's dropped flag instantly teleports it back to own base.
    /// - Stealing a team's flag immediately resets that team's respawn cooldown to 3s until returned or captured.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class CtfFlagManager : NetworkBehaviour
    {
        public static CtfFlagManager Instance { get; private set; }

        [Header("Interaction & Capture Radii")]
        [SerializeField] private float pickupRange = 3.6f;
        [SerializeField] private float captureRange = 3.2f;

        [Header("Scene References (Auto-found if null)")]
        [SerializeField] private Transform redBaseStand;
        [SerializeField] private Transform blueBaseStand;
        [SerializeField] private Transform worldFlagRed;
        [SerializeField] private Transform worldFlagBlue;

        // Network-replicated flag states
        public readonly NetworkVariable<FlagState> NetRedFlagState = new NetworkVariable<FlagState>(FlagState.AtBase);
        public readonly NetworkVariable<Vector3> NetRedFlagPos = new NetworkVariable<Vector3>(Vector3.zero);
        public readonly NetworkVariable<ulong> NetRedCarrierId = new NetworkVariable<ulong>(ulong.MaxValue);

        public readonly NetworkVariable<FlagState> NetBlueFlagState = new NetworkVariable<FlagState>(FlagState.AtBase);
        public readonly NetworkVariable<Vector3> NetBlueFlagPos = new NetworkVariable<Vector3>(Vector3.zero);
        public readonly NetworkVariable<ulong> NetBlueCarrierId = new NetworkVariable<ulong>(ulong.MaxValue);

        // Offline solo fallback state
        private FlagState _soloRedState = FlagState.AtBase;
        private Vector3 _soloRedPos;
        private bool _soloCarryingRed;
        private FlagState _soloBlueState = FlagState.AtBase;
        private Vector3 _soloBluePos;
        private bool _soloCarryingBlue;
        private int _soloRedScore;
        private int _soloBlueScore;
        private bool _soloWasDead;

        // UI telemetry read by MultiplayerMatchUI
        public string CurrentPromptText { get; private set; } = "";
        public string LastAnnouncement { get; private set; } = "";
        public Color LastAnnouncementColor { get; private set; } = Color.white;
        public float AnnouncementTimer { get; private set; }

        public bool IsNetworked => IsSpawned && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        public FlagState RedState => IsNetworked ? NetRedFlagState.Value : _soloRedState;
        public FlagState BlueState => IsNetworked ? NetBlueFlagState.Value : _soloBlueState;
        public Vector3 RedPos => IsNetworked ? NetRedFlagPos.Value : _soloRedPos;
        public Vector3 BluePos => IsNetworked ? NetBlueFlagPos.Value : _soloBluePos;
        public int SoloRedScore => _soloRedScore;
        public int SoloBlueScore => _soloBlueScore;

        private Vector3 _redBasePos;
        private Vector3 _blueBasePos;
        private bool _initializedBases;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            EnsureSceneReferences();
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            EnsureSceneReferences();
            if (IsServer)
            {
                NetRedFlagState.Value = FlagState.AtBase;
                NetRedFlagPos.Value = _redBasePos;
                NetRedCarrierId.Value = ulong.MaxValue;

                NetBlueFlagState.Value = FlagState.AtBase;
                NetBlueFlagPos.Value = _blueBasePos;
                NetBlueCarrierId.Value = ulong.MaxValue;
            }
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this) Instance = null;
        }

        private void EnsureSceneReferences()
        {
            if (redBaseStand == null)
            {
                var go = GameObject.Find("FlagStand_Red");
                if (go != null) redBaseStand = go.transform;
            }
            if (blueBaseStand == null)
            {
                var go = GameObject.Find("FlagStand_Blue");
                if (go != null) blueBaseStand = go.transform;
            }
            if (worldFlagRed == null)
            {
                var go = GameObject.Find("WorldFlag_Red");
                if (go != null) worldFlagRed = go.transform;
            }
            if (worldFlagBlue == null)
            {
                var go = GameObject.Find("WorldFlag_Blue");
                if (go != null) worldFlagBlue = go.transform;
            }

            if (!_initializedBases)
            {
                _redBasePos = redBaseStand != null ? redBaseStand.position : new Vector3(8.84f, 0f, 68.87f);
                _blueBasePos = blueBaseStand != null ? blueBaseStand.position : new Vector3(0.20f, 0f, -84.59f);
                _soloRedPos = _redBasePos;
                _soloBluePos = _blueBasePos;
                _initializedBases = true;
            }
        }

        private void Update()
        {
            EnsureSceneReferences();

            if (AnnouncementTimer > 0f)
            {
                AnnouncementTimer = Mathf.Max(0f, AnnouncementTimer - Time.deltaTime);
                if (AnnouncementTimer <= 0f) LastAnnouncement = "";
            }

            if (IsNetworked)
            {
                UpdateLocalNetworkPromptAndInput();
                if (IsServer)
                {
                    TickServerCaptureAndCarriers();
                }
            }
            else
            {
                UpdateSoloMode();
            }

            SyncWorldFlagVisuals();
        }

        // =========================================================================
        // NETWORKED MULTIPLAYER PATH
        // =========================================================================
        private void UpdateLocalNetworkPromptAndInput()
        {
            CurrentPromptText = "";
            var lobby = LobbyAndMatchManager.Instance;
            if (lobby == null || lobby.Phase.Value != MatchPhase.Playing || lobby.MatchCountdownRemaining.Value > 0f) return;
            if (MatchStartCountdownController.Instance != null && MatchStartCountdownController.Instance.IsCountdownActive) return;

            var localObj = NetworkManager.Singleton?.LocalClient?.PlayerObject;
            var localPlayer = localObj != null ? localObj.GetComponent<NetworkPlayerController>() : null;
            if (localPlayer == null || localPlayer.IsDead.Value) return;

            ulong localId = NetworkManager.Singleton.LocalClientId;
            TeamId myTeam = GetPlayerTeam(localId);
            if (myTeam == TeamId.None) return;

            bool carryingAny = NetRedCarrierId.Value == localId || NetBlueCarrierId.Value == localId;
            Vector3 myPos = localPlayer.transform.position;

            if (carryingAny)
            {
                CurrentPromptText = "[F] Сбросить флаг (донести до своей базы для очка)";
            }
            else
            {
                // Enemy flag pickup?
                TeamId enemyTeam = myTeam == TeamId.Red ? TeamId.Blue : TeamId.Red;
                FlagState enemyState = enemyTeam == TeamId.Red ? NetRedFlagState.Value : NetBlueFlagState.Value;
                Vector3 enemyPos = enemyTeam == TeamId.Red ? NetRedFlagPos.Value : NetBlueFlagPos.Value;

                FlagState ownState = myTeam == TeamId.Red ? NetRedFlagState.Value : NetBlueFlagState.Value;
                Vector3 ownPos = myTeam == TeamId.Red ? NetRedFlagPos.Value : NetBlueFlagPos.Value;

                if (enemyState != FlagState.Carried && HorizontalDist(myPos, enemyPos) <= pickupRange)
                {
                    string colName = enemyTeam == TeamId.Red ? "красный" : "синий";
                    CurrentPromptText = $"[F] Взять {colName} флаг";
                }
                else if (ownState == FlagState.Dropped && HorizontalDist(myPos, ownPos) <= pickupRange)
                {
                    CurrentPromptText = "[F] Вернуть свой флаг на базу";
                }
            }

            var kb = Keyboard.current;
            var mv = localPlayer.GetComponent<MageMovementController>();
            if (kb != null && kb.fKey.wasPressedThisFrame && (mv == null || mv.IsCursorLocked))
            {
                TryInteractFlagServerRpc();
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void TryInteractFlagServerRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            TryInteractFlagServer(sender);
        }

        private void TryInteractFlagServer(ulong clientId)
        {
            var lobby = LobbyAndMatchManager.Instance;
            if (lobby == null || lobby.Phase.Value != MatchPhase.Playing || lobby.MatchCountdownRemaining.Value > 0f) return;

            var player = FindNetworkPlayer(clientId);
            if (player == null || player.IsDead.Value) return;

            TeamId myTeam = GetPlayerTeam(clientId);
            if (myTeam == TeamId.None) return;

            string pName = lobby.TryGetPlayer(clientId, out var pd) ? pd.PlayerName.ToString() : $"Mage_{clientId}";
            Vector3 pPos = player.transform.position;

            // 1. Already carrying a flag -> DROP it at current position!
            if (NetRedCarrierId.Value == clientId)
            {
                DropSpecificFlagServer(TeamId.Red, SnapToGround(pPos), $"{pName} сбросил Красный флаг!");
                player.SetCarriedFlagServer(0);
                return;
            }
            if (NetBlueCarrierId.Value == clientId)
            {
                DropSpecificFlagServer(TeamId.Blue, SnapToGround(pPos), $"{pName} сбросил Синий флаг!");
                player.SetCarriedFlagServer(0);
                return;
            }

            // 2. Pick up ENEMY flag if within range
            TeamId enemyTeam = myTeam == TeamId.Red ? TeamId.Blue : TeamId.Red;
            FlagState enemyState = enemyTeam == TeamId.Red ? NetRedFlagState.Value : NetBlueFlagState.Value;
            Vector3 enemyPos = enemyTeam == TeamId.Red ? NetRedFlagPos.Value : NetBlueFlagPos.Value;

            if (enemyState != FlagState.Carried && HorizontalDist(pPos, enemyPos) <= pickupRange + 0.6f)
            {
                bool wasAtBase = enemyState == FlagState.AtBase;
                if (enemyTeam == TeamId.Red)
                {
                    NetRedFlagState.Value = FlagState.Carried;
                    NetRedCarrierId.Value = clientId;
                }
                else
                {
                    NetBlueFlagState.Value = FlagState.Carried;
                    NetBlueCarrierId.Value = clientId;
                }

                player.SetCarriedFlagServer((byte)enemyTeam);

                // Reset defending team's respawn to 3s, enable their +10% speed buff, and announce "+флаг" / "-флаг"!
                lobby.OnTeamFlagPickedUpServer(myTeam, enemyTeam, wasAtBase);

                string flagLabel = enemyTeam == TeamId.Red ? "Красный" : "Синий";
                BroadcastAnnouncementClientRpc($"{pName} подобрал {flagLabel} флаг!", (byte)myTeam);
                return;
            }

            // 3. Return OWN dropped flag immediately back to base
            FlagState ownState = myTeam == TeamId.Red ? NetRedFlagState.Value : NetBlueFlagState.Value;
            Vector3 ownPos = myTeam == TeamId.Red ? NetRedFlagPos.Value : NetBlueFlagPos.Value;
            if (ownState == FlagState.Dropped && HorizontalDist(pPos, ownPos) <= pickupRange + 0.6f)
            {
                ReturnFlagToBaseServer(myTeam);
                lobby.OnTeamFlagReturnedToBaseServer(myTeam);
                string flagLabel = myTeam == TeamId.Red ? "Красный" : "Синий";
                BroadcastAnnouncementClientRpc($"{pName} вернул {flagLabel} флаг на базу!", (byte)myTeam);
            }
        }

        private void TickServerCaptureAndCarriers()
        {
            var lobby = LobbyAndMatchManager.Instance;
            if (lobby == null || lobby.Phase.Value != MatchPhase.Playing) return;

            // Blue player carrying Red flag -> check arrival at Blue base
            if (NetRedFlagState.Value == FlagState.Carried && NetRedCarrierId.Value != ulong.MaxValue)
            {
                var carrier = FindNetworkPlayer(NetRedCarrierId.Value);
                if (carrier == null || carrier.IsDead.Value)
                {
                    DropSpecificFlagServer(TeamId.Red, carrier != null ? SnapToGround(carrier.transform.position) : NetRedFlagPos.Value, "Красный флаг упал!");
                    if (carrier != null) carrier.SetCarriedFlagServer(0);
                }
                else
                {
                    NetRedFlagPos.Value = carrier.transform.position;
                    if (HorizontalDist(carrier.transform.position, _blueBasePos) <= captureRange)
                    {
                        carrier.SetCarriedFlagServer(0);
                        ReturnFlagToBaseServer(TeamId.Red);
                        lobby.OnTeamScoredCtfServer(TeamId.Blue);
                        BroadcastAnnouncementClientRpc("СИНЯЯ КОМАНДА ЗАХВАТИЛА ФЛАГ! (+1 ОЧКО)", (byte)TeamId.Blue);
                    }
                }
            }

            // Red player carrying Blue flag -> check arrival at Red base
            if (NetBlueFlagState.Value == FlagState.Carried && NetBlueCarrierId.Value != ulong.MaxValue)
            {
                var carrier = FindNetworkPlayer(NetBlueCarrierId.Value);
                if (carrier == null || carrier.IsDead.Value)
                {
                    DropSpecificFlagServer(TeamId.Blue, carrier != null ? SnapToGround(carrier.transform.position) : NetBlueFlagPos.Value, "Синий флаг упал!");
                    if (carrier != null) carrier.SetCarriedFlagServer(0);
                }
                else
                {
                    NetBlueFlagPos.Value = carrier.transform.position;
                    if (HorizontalDist(carrier.transform.position, _redBasePos) <= captureRange)
                    {
                        carrier.SetCarriedFlagServer(0);
                        ReturnFlagToBaseServer(TeamId.Blue);
                        lobby.OnTeamScoredCtfServer(TeamId.Red);
                        BroadcastAnnouncementClientRpc("КРАСНАЯ КОМАНДА ЗАХВАТИЛА ФЛАГ! (+1 ОЧКО)", (byte)TeamId.Red);
                    }
                }
            }
        }

        public void DropFlagOnDeathServer(ulong clientId, Vector3 deathPos)
        {
            if (!IsNetworked || !IsServer) return;
            Vector3 grounded = SnapToGround(deathPos);

            if (NetRedFlagState.Value == FlagState.Carried && NetRedCarrierId.Value == clientId)
            {
                DropSpecificFlagServer(TeamId.Red, grounded, "Носитель убит — Красный флаг остался на земле!");
            }
            if (NetBlueFlagState.Value == FlagState.Carried && NetBlueCarrierId.Value == clientId)
            {
                DropSpecificFlagServer(TeamId.Blue, grounded, "Носитель убит — Синий флаг остался на земле!");
            }
        }

        private void DropSpecificFlagServer(TeamId flagTeam, Vector3 pos, string msg)
        {
            if (flagTeam == TeamId.Red)
            {
                NetRedFlagState.Value = FlagState.Dropped;
                NetRedFlagPos.Value = pos;
                NetRedCarrierId.Value = ulong.MaxValue;
            }
            else if (flagTeam == TeamId.Blue)
            {
                NetBlueFlagState.Value = FlagState.Dropped;
                NetBlueFlagPos.Value = pos;
                NetBlueCarrierId.Value = ulong.MaxValue;
            }
            BroadcastAnnouncementClientRpc(msg, (byte)flagTeam);
        }

        private void ReturnFlagToBaseServer(TeamId flagTeam)
        {
            if (flagTeam == TeamId.Red)
            {
                NetRedFlagState.Value = FlagState.AtBase;
                NetRedFlagPos.Value = _redBasePos;
                NetRedCarrierId.Value = ulong.MaxValue;
            }
            else if (flagTeam == TeamId.Blue)
            {
                NetBlueFlagState.Value = FlagState.AtBase;
                NetBlueFlagPos.Value = _blueBasePos;
                NetBlueCarrierId.Value = ulong.MaxValue;
            }
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastAnnouncementClientRpc(FixedString128Bytes message, byte teamColorByte)
        {
            ShowLocalAnnouncement(message.ToString(), (TeamId)teamColorByte);
        }

        private void ShowLocalAnnouncement(string message, TeamId teamColor)
        {
            LastAnnouncement = message;
            AnnouncementTimer = 4.0f;
            LastAnnouncementColor = teamColor == TeamId.Red
                ? new Color(1.0f, 0.36f, 0.32f, 1f)
                : (teamColor == TeamId.Blue ? new Color(0.36f, 0.68f, 1.0f, 1f) : new Color(0.95f, 0.85f, 0.45f, 1f));
        }

        // =========================================================================
        // OFFLINE SOLO TEST PATH (Player plays as Red Team so all mechanics are testable locally!)
        // =========================================================================
        private void UpdateSoloMode()
        {
            CurrentPromptText = "";
            var playerGo = GameObject.FindWithTag("Player");
            if (playerGo == null) return;

            var ct = playerGo.GetComponent<CombatTarget>();
            var caster = playerGo.GetComponent<SpellCasterController>();
            var mv = playerGo.GetComponent<MageMovementController>();
            var vis = playerGo.GetComponentInChildren<MageVisualSync>(true);
            var arms = playerGo.GetComponentInChildren<MageFPSArmsController>(true);

            bool isDead = ct != null && ct.Model != null && ct.Model.CurrentHp <= 0f;
            if (isDead && !_soloWasDead)
            {
                _soloWasDead = true;
                if (_soloCarryingBlue)
                {
                    _soloCarryingBlue = false;
                    _soloBlueState = FlagState.Dropped;
                    _soloBluePos = SnapToGround(playerGo.transform.position);
                    ShowLocalAnnouncement("Вы погибли — Синий флаг остался на месте смерти!", TeamId.Blue);
                }
                if (_soloCarryingRed)
                {
                    _soloCarryingRed = false;
                    _soloRedState = FlagState.Dropped;
                    _soloRedPos = SnapToGround(playerGo.transform.position);
                }
            }
            else if (!isDead && _soloWasDead)
            {
                _soloWasDead = false;
                if (caster != null) caster.ResetCharges();
            }

            Vector3 pPos = playerGo.transform.position;
            bool carrying = _soloCarryingBlue || _soloCarryingRed;
            int carriedTeam = _soloCarryingBlue ? (int)TeamId.Blue : (_soloCarryingRed ? (int)TeamId.Red : 0);

            if (caster != null) caster.IsCarryingFlag = carrying;
            if (mv != null) mv.TeamBuffSpeedMultiplier = CtfRespawnCalculator.ComputeStolenFlagSpeedMultiplier(_soloRedState != FlagState.AtBase);
            if (vis != null) vis.SetCarryingFlag(carrying, carriedTeam);
            if (arms != null) arms.SetCarryingFlag(carrying, carriedTeam);

            if (isDead || (MatchStartCountdownController.Instance != null && MatchStartCountdownController.Instance.IsCountdownActive)) return;

            if (carrying)
            {
                CurrentPromptText = "[F] Сбросить флаг (донести до Красной базы для очка)";
                if (_soloCarryingBlue)
                {
                    _soloBluePos = pPos;
                    if (HorizontalDist(pPos, _redBasePos) <= captureRange)
                    {
                        _soloCarryingBlue = false;
                        _soloBlueState = FlagState.AtBase;
                        _soloBluePos = _blueBasePos;
                        _soloRedScore++;
                        ShowLocalAnnouncement($"КРАСНАЯ КОМАНДА ЗАХВАТИЛА ФЛАГ! (Счёт: {_soloRedScore})", TeamId.Red);
                    }
                }
            }
            else
            {
                if (_soloBlueState != FlagState.Carried && HorizontalDist(pPos, _blueBasePos) <= pickupRange && _soloBlueState == FlagState.AtBase)
                {
                    CurrentPromptText = "[F] Взять синий флаг";
                }
                else if (_soloBlueState == FlagState.Dropped && HorizontalDist(pPos, _soloBluePos) <= pickupRange)
                {
                    CurrentPromptText = "[F] Взять синий флаг";
                }
                else if (_soloRedState == FlagState.Dropped && HorizontalDist(pPos, _soloRedPos) <= pickupRange)
                {
                    CurrentPromptText = "[F] Вернуть свой флаг на базу";
                }
            }

            var kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame && (mv == null || mv.IsCursorLocked))
            {
                if (_soloCarryingBlue)
                {
                    _soloCarryingBlue = false;
                    _soloBlueState = FlagState.Dropped;
                    _soloBluePos = SnapToGround(pPos);
                    ShowLocalAnnouncement("Синий флаг сброшен — можно сражаться!", TeamId.Blue);
                }
                else if (_soloBlueState != FlagState.Carried && HorizontalDist(pPos, _soloBluePos) <= pickupRange)
                {
                    _soloCarryingBlue = true;
                    _soloBlueState = FlagState.Carried;
                    ShowLocalAnnouncement("Вы подняли Синий флаг! Несите его на Красную базу!", TeamId.Red);
                    MatchAnnouncerAudio.Play(AnnouncerLine.FlagTakenAlly);
                }
                else if (_soloRedState == FlagState.Dropped && HorizontalDist(pPos, _soloRedPos) <= pickupRange)
                {
                    _soloRedState = FlagState.AtBase;
                    _soloRedPos = _redBasePos;
                    ShowLocalAnnouncement("Красный флаг возвращён на базу!", TeamId.Red);
                }
            }
        }

        private void SyncWorldFlagVisuals()
        {
            if (worldFlagRed != null)
            {
                FlagState st = RedState;
                bool visible = st != FlagState.Carried;
                if (worldFlagRed.gameObject.activeSelf != visible) worldFlagRed.gameObject.SetActive(visible);
                if (visible)
                {
                    worldFlagRed.position = st == FlagState.AtBase ? _redBasePos : RedPos;
                }
            }

            if (worldFlagBlue != null)
            {
                FlagState st = BlueState;
                bool visible = st != FlagState.Carried;
                if (worldFlagBlue.gameObject.activeSelf != visible) worldFlagBlue.gameObject.SetActive(visible);
                if (visible)
                {
                    worldFlagBlue.position = st == FlagState.AtBase ? _blueBasePos : BluePos;
                }
            }
        }

        private static TeamId GetPlayerTeam(ulong clientId)
        {
            var lobby = LobbyAndMatchManager.Instance;
            if (lobby != null && lobby.TryGetPlayer(clientId, out var pd))
            {
                return pd.Team;
            }
            return TeamId.Red;
        }

        private static NetworkPlayerController FindNetworkPlayer(ulong clientId)
        {
            foreach (var p in FindObjectsByType<NetworkPlayerController>())
            {
                if (p.OwnerClientId == clientId) return p;
            }
            return null;
        }

        private static float HorizontalDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static Vector3 SnapToGround(Vector3 pos)
        {
            if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 12f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }
            return pos;
        }
    }
}
