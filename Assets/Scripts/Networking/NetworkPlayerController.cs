using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using MageArena.Combat;
using MageArena.Magic;
using MageArena.Movement;
using MageArena.UI;
using MageArena.Visuals;

namespace MageArena.Multiplayer
{
    /// <summary>
    /// Synchronizes a networked mage player across LAN/Radmin:
    /// - Owner runs full local FPS movement, camera, viewmodel arms, spells, and HUD.
    /// - Remote proxies smoothly interpolate position/yaw, drive 3rd-person MageVisualSync animations,
    ///   render floating nickname + HP bar, and replay all 19 spells & melee attacks.
    /// - Server owns authoritative HP, death, K/D/A + assists, and 3s respawn at safest MultiplayerSpawnPoint.
    /// </summary>
    public class NetworkPlayerController : NetworkBehaviour
    {
        [Header("Player Components")]
        [SerializeField] private MageMovementController movement;
        [SerializeField] private SpellCasterController spellCaster;
        [SerializeField] private CombatTarget combatTarget;
        [SerializeField] private MageVisualSync visualSync;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private AudioListener audioListener;
        [SerializeField] private Camera viewmodelCamera;
        [SerializeField] private MageFPSArmsController fpsArms;

        // Owner-written compact transform & anim state for zero-latency local feel + silky remote interpolation
        public readonly NetworkVariable<Vector3> NetPosition = new NetworkVariable<Vector3>(
            Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<float> NetYaw = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<float> NetSpeed = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> NetAnimFlags = new NetworkVariable<byte>(
            1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> NetTelekinesisState = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> NetIsDjing = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> NetPoseSynced = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // Server-authoritative combat, life, team & CTF flag state
        public readonly NetworkVariable<float> NetHp = new NetworkVariable<float>(
            100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<byte> NetPrimaryStatus = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<bool> IsDead = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<float> RespawnCountdown = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<byte> NetTeam = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<byte> NetCarriedFlagTeam = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<Vector3> NetSpawnPos = new NetworkVariable<Vector3>(
            Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<float> NetSpawnYaw = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<bool> HasAuthoritativeSpawn = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public TeamId Team => (TeamId)NetTeam.Value;
        public byte CarriedFlagTeam => NetCarriedFlagTeam.Value;

        public void SetTeamServer(TeamId team)
        {
            if (IsServer) NetTeam.Value = (byte)team;
        }

        public void SetCarriedFlagServer(byte flagTeam)
        {
            if (IsServer) NetCarriedFlagTeam.Value = flagTeam;
        }

        public void SetAuthoritativeSpawnServer(Vector3 pos, float yaw)
        {
            if (!IsServer) return;
            NetSpawnPos.Value = pos;
            NetSpawnYaw.Value = yaw;
            HasAuthoritativeSpawn.Value = true;
            TeleportAfterRespawnClientRpc(pos, yaw);
        }

        public void ClampRespawnTimerServer(float maxSeconds)
        {
            if (!IsServer || !IsDead.Value) return;
            if (_serverRespawnTimer > maxSeconds)
            {
                _serverRespawnTimer = maxSeconds;
                RespawnCountdown.Value = maxSeconds;
            }
        }

        private CharacterController _cc;
        private float _serverLastHp = 100f;
        private float _serverRespawnTimer;
        private Canvas _nameplateCanvas;
        private Text _nameplateText;
        private GameObject _nameplateHpBarRoot;
        private Image _nameplateHpFill;
        private MageRagdollCorpse _activeCorpse;
        private float _sendAccum;
        private Vector3 _remotePrevPos;
        private bool _remotePrevPosInit;
        private Vector3 _remoteSmoothedVel;

        private const byte FlagGrounded = 1 << 0;
        private const byte FlagSliding = 1 << 1;
        private const byte FlagCrouching = 1 << 2;
        private const byte FlagMantling = 1 << 3;
        private const byte FlagStunned = 1 << 4;
        private const byte FlagChanneling = 1 << 5;
        private const int EmoteShift = 6;

        public override void OnNetworkSpawn()
        {
            CacheReferences();

            if (combatTarget != null)
            {
                combatTarget.OwnerClientId = OwnerClientId;
                combatTarget.IsNetworkControlled = true;
                if (IsServer)
                {
                    combatTarget.OnTornadoTrapped += HandleTornadoTrappedServer;
                    combatTarget.OnScreenShakeRequested += HandleScreenShakeServer;
                    combatTarget.OnStunApplied += HandleStunAppliedServer;
                }
            }

            if (IsServer)
            {
                NetHp.Value = combatTarget != null && combatTarget.Model != null ? combatTarget.Model.MaxHp : 100f;
                _serverLastHp = NetHp.Value;
                IsDead.Value = false;
                RespawnCountdown.Value = 0f;
            }

            NetHp.OnValueChanged += HandleNetHpChanged;
            NetPrimaryStatus.OnValueChanged += HandleNetStatusChanged;
            IsDead.OnValueChanged += HandleIsDeadChanged;
            NetTeam.OnValueChanged += HandleNetTeamChanged;
            NetCarriedFlagTeam.OnValueChanged += HandleCarriedFlagChanged;

            if (IsOwner)
            {
                ConfigureLocalOwner();
            }
            else
            {
                ConfigureRemoteProxy();
            }

            ApplyTeamRobeVisual((TeamId)NetTeam.Value);
            ApplyCarriedFlagVisual(NetCarriedFlagTeam.Value);
        }

        public override void OnNetworkDespawn()
        {
            NetHp.OnValueChanged -= HandleNetHpChanged;
            NetPrimaryStatus.OnValueChanged -= HandleNetStatusChanged;
            IsDead.OnValueChanged -= HandleIsDeadChanged;
            NetTeam.OnValueChanged -= HandleNetTeamChanged;
            NetCarriedFlagTeam.OnValueChanged -= HandleCarriedFlagChanged;

            if (combatTarget != null)
            {
                combatTarget.OnTornadoTrapped -= HandleTornadoTrappedServer;
                combatTarget.OnScreenShakeRequested -= HandleScreenShakeServer;
                combatTarget.OnStunApplied -= HandleStunAppliedServer;
            }
            if (spellCaster != null)
            {
                spellCaster.OnNetworkSpellCast -= HandleLocalSpellCast;
                spellCaster.OnNetworkMeleeAttack -= HandleLocalMeleeAttack;
                spellCaster.OnNetworkSteamChannelChanged -= HandleLocalSteamChannel;
                UnbindTelekinesisEvents();
            }
            DespawnCorpse();
        }

        private void CacheReferences()
        {
            if (movement == null) movement = GetComponent<MageMovementController>();
            if (spellCaster == null) spellCaster = GetComponent<SpellCasterController>();
            if (combatTarget == null) combatTarget = GetComponent<CombatTarget>();
            if (visualSync == null) visualSync = GetComponentInChildren<MageVisualSync>(true);
            if (_cc == null) _cc = GetComponent<CharacterController>();
            if (mainCamera == null)
            {
                foreach (var c in GetComponentsInChildren<Camera>(true))
                {
                    if (c.name == "Main Camera") { mainCamera = c; break; }
                }
            }
            if (audioListener == null && mainCamera != null) audioListener = mainCamera.GetComponent<AudioListener>();
            if (viewmodelCamera == null)
            {
                foreach (var c in GetComponentsInChildren<Camera>(true))
                {
                    if (c.name == "ViewmodelCamera") { viewmodelCamera = c; break; }
                }
            }
            if (fpsArms == null) fpsArms = GetComponentInChildren<MageFPSArmsController>(true);
            if (GetComponent<MageArena.Audio.MageFootstepAudio>() == null)
            {
                gameObject.AddComponent<MageArena.Audio.MageFootstepAudio>();
            }
        }

        private void ConfigureLocalOwner()
        {
            gameObject.layer = 2; // Ignore Raycast for own camera/casts
            if (movement != null) movement.enabled = true;
            if (spellCaster != null)
            {
                spellCaster.enabled = true;
                spellCaster.AcceptLocalInput = true;
                spellCaster.OnNetworkSpellCast += HandleLocalSpellCast;
                spellCaster.OnNetworkMeleeAttack += HandleLocalMeleeAttack;
                spellCaster.OnNetworkSteamChannelChanged += HandleLocalSteamChannel;
                BindTelekinesisEvents();
            }
            if (mainCamera != null) mainCamera.enabled = true;
            if (audioListener != null) audioListener.enabled = true;
            if (viewmodelCamera != null) viewmodelCamera.enabled = true;
            if (fpsArms != null) fpsArms.gameObject.SetActive(true);
            if (visualSync != null) visualSync.SetRemoteProxyMode(false);

            // Wire scene HUDs & PauseMenu to this local networked player!
            WireLocalHudAndPauseMenu();

            // Guarantee client lands cleanly ON TOP of the authoritative spawn point (never under terrain!)
            Vector3 safePos = HasAuthoritativeSpawn.Value ? NetSpawnPos.Value : transform.position;
            float safeYaw = HasAuthoritativeSpawn.Value ? NetSpawnYaw.Value : transform.eulerAngles.y;
            ApplySafeTeleport(safePos, safeYaw);
            NetPosition.Value = transform.position;
            NetYaw.Value = transform.eulerAngles.y;
            NetPoseSynced.Value = true;
        }

        private void ApplySafeTeleport(Vector3 pos, float yaw)
        {
            // Safety ground probe on client so even before physics settles we never land below ground
            RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 4f, Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore);
            if (hits != null && hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var h in hits)
                {
                    if (h.collider == null) continue;
                    if (h.collider.GetComponentInParent<NetworkPlayerController>() != null) continue;
                    if (h.collider.GetComponentInParent<CombatTarget>() != null) continue;
                    if (pos.y < h.point.y + 0.12f) pos.y = h.point.y + 0.22f;
                    break;
                }
            }

            if (_cc != null) _cc.enabled = false;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (movement != null) movement.ResetVelocityAndYaw(yaw);
            if (_cc != null) _cc.enabled = true;
        }

        private void ConfigureRemoteProxy()
        {
            gameObject.layer = 0; // Default layer so local rays/spells hit remote players cleanly!
            if (movement != null) movement.enabled = false;
            if (spellCaster != null)
            {
                spellCaster.AcceptLocalInput = false;
            }
            if (mainCamera != null) mainCamera.enabled = false;
            if (audioListener != null) audioListener.enabled = false;
            if (viewmodelCamera != null) viewmodelCamera.enabled = false;
            if (fpsArms != null) fpsArms.gameObject.SetActive(false);
            if (visualSync != null) visualSync.SetRemoteProxyMode(true);

            // Smoothly snap remote proxy to authoritative spawn initially so it never lerps to Vector3.zero before Owner syncs!
            if (HasAuthoritativeSpawn.Value)
            {
                ApplySafeTeleport(NetSpawnPos.Value, NetSpawnYaw.Value);
            }
            _remotePrevPos = transform.position;
            _remotePrevPosInit = true;
            _remoteSmoothedVel = Vector3.zero;

            // Add clean floating world-space Nameplate + HP bar above head
            BuildRemoteNameplate();
        }

        private void WireLocalHudAndPauseMenu()
        {
            var moveHud = FindAnyObjectByType<MovementHudUI>();
            if (moveHud != null)
            {
                var field = typeof(MovementHudUI).GetField("controller", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                field?.SetValue(moveHud, movement);
            }

            var magicHud = FindAnyObjectByType<MagicHudUI>();
            if (magicHud != null)
            {
                var t = typeof(MagicHudUI);
                var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                t.GetField("caster", bf)?.SetValue(magicHud, spellCaster);
                t.GetField("playerTarget", bf)?.SetValue(magicHud, combatTarget);
            }

            var pause = FindAnyObjectByType<PauseMenuController>();
            if (pause != null)
            {
                var f = typeof(PauseMenuController).GetField("movement", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                f?.SetValue(pause, movement);
                if (movement != null) movement.AllowEscapeCursorToggle = false;
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;

            bool matchOver = LobbyAndMatchManager.Instance != null && LobbyAndMatchManager.Instance.Phase.Value == MatchPhase.MatchOver;
            bool inCountdown = (LobbyAndMatchManager.Instance != null && LobbyAndMatchManager.Instance.MatchCountdownRemaining.Value > 0f)
                || (MatchStartCountdownController.Instance != null && MatchStartCountdownController.Instance.IsCountdownActive);

            if (IsOwner)
            {
                // Disable local controls while dead, match is over, or pre-match Castle Countdown is playing
                bool canAct = !IsDead.Value && !matchOver && !inCountdown;
                if (movement != null)
                {
                    movement.IsMatchCountdownLocked = inCountdown;

                    // CTF Team Speed Buff: +10% movement speed for ALL players of the team whose flag was stolen!
                    bool ownFlagStolen = false;
                    var lobby = LobbyAndMatchManager.Instance;
                    if (lobby != null && lobby.GameMode.Value == GameModeType.CaptureTheFlag)
                    {
                        if (Team == TeamId.Red) ownFlagStolen = lobby.RedFlagAway.Value;
                        else if (Team == TeamId.Blue) ownFlagStolen = lobby.BlueFlagAway.Value;
                    }
                    movement.TeamBuffSpeedMultiplier = CtfRespawnCalculator.ComputeStolenFlagSpeedMultiplier(ownFlagStolen);

                    if (movement.enabled != (!IsDead.Value && !matchOver))
                    {
                        movement.enabled = !IsDead.Value && !matchOver;
                        if (!canAct && matchOver)
                        {
                            Cursor.lockState = CursorLockMode.None;
                            Cursor.visible = true;
                        }
                    }
                }
                if (spellCaster != null) spellCaster.AcceptLocalInput = canAct;

                // Push compact transform & anim state at 30 Hz
                _sendAccum += Time.deltaTime;
                if (_sendAccum >= 0.033f)
                {
                    _sendAccum = 0f;
                    NetPosition.Value = transform.position;
                    NetYaw.Value = transform.eulerAngles.y;
                    NetSpeed.Value = movement != null ? movement.HorizontalSpeed : 0f;
                    NetAnimFlags.Value = PackAnimFlags();
                    NetTelekinesisState.Value = PackTelekinesisState();
                    NetIsDjing.Value = movement != null && movement.IsDjing && !IsDead.Value;
                    if (!NetPoseSynced.Value) NetPoseSynced.Value = true;
                }
            }
            else
            {
                // Smoothly interpolate remote player transform & drive 3rd-person animations
                Vector3 desiredPos = NetPoseSynced.Value
                    ? NetPosition.Value
                    : (HasAuthoritativeSpawn.Value ? NetSpawnPos.Value : transform.position);
                float desiredYaw = NetPoseSynced.Value
                    ? NetYaw.Value
                    : (HasAuthoritativeSpawn.Value ? NetSpawnYaw.Value : transform.eulerAngles.y);

                // Teleport snap if > 6m jump (e.g. first sync or respawn) so remote proxy never drags across the arena
                if ((desiredPos - transform.position).sqrMagnitude > 36f)
                {
                    transform.position = desiredPos;
                    _remotePrevPos = desiredPos;
                    _remoteSmoothedVel = Vector3.zero;
                }
                else
                {
                    transform.position = Vector3.Lerp(transform.position, desiredPos, Mathf.Clamp01(Time.deltaTime * 16f));
                }
                Quaternion targetRot = Quaternion.Euler(0f, desiredYaw, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Mathf.Clamp01(Time.deltaTime * 16f));

                float dt = Mathf.Max(0.001f, Time.deltaTime);
                if (!_remotePrevPosInit)
                {
                    _remotePrevPos = transform.position;
                    _remotePrevPosInit = true;
                }
                Vector3 instantVel = (transform.position - _remotePrevPos) / dt;
                _remotePrevPos = transform.position;
                _remoteSmoothedVel = Vector3.Lerp(_remoteSmoothedVel, instantVel, Mathf.Clamp01(dt * 12f));

                if (visualSync != null)
                {
                    byte f = NetAnimFlags.Value;
                    if (movement != null)
                        movement.Emotes.Play(IsDead.Value || matchOver ? MageEmote.None : (MageEmote)(f >> EmoteShift));
                    visualSync.SetNetworkTelekinesisState(NetTelekinesisState.Value);
                    visualSync.SetNetworkDjing(NetIsDjing.Value && !IsDead.Value);

                    bool grounded = (f & FlagGrounded) != 0;
                    float netSpd = NetSpeed.Value;
                    Vector3 horizVel = new Vector3(_remoteSmoothedVel.x, 0f, _remoteSmoothedVel.z);
                    float localMoveX = 0f;
                    float localMoveY = netSpd;
                    if (netSpd > 0.2f && horizVel.sqrMagnitude > 0.04f)
                    {
                        Vector3 dirXZ = horizVel.normalized;
                        localMoveX = Vector3.Dot(dirXZ, transform.right) * netSpd;
                        localMoveY = Vector3.Dot(dirXZ, transform.forward) * netSpd;
                    }
                    float verticalVel = grounded ? 0f : Mathf.Clamp(_remoteSmoothedVel.y, -8f, 8f);

                    visualSync.ApplyNetworkAnimState(
                        netSpd,
                        grounded,
                        (f & FlagSliding) != 0,
                        (f & FlagCrouching) != 0,
                        (f & FlagMantling) != 0,
                        (f & FlagStunned) != 0,
                        (f & FlagChanneling) != 0,
                        localMoveX,
                        localMoveY,
                        verticalVel);
                }

                UpdateRemoteNameplate();
            }

            // Server authoritative HP, assist tracking, kill & respawn handling
            if (IsServer)
            {
                TickServerCombat();
            }
        }

        private byte PackAnimFlags()
        {
            byte f = 0;
            if (movement != null)
            {
                if (movement.IsGrounded) f |= FlagGrounded;
                if (movement.CurrentState == MovementState.Slide) f |= FlagSliding;
                if (movement.CurrentState == MovementState.Crouch) f |= FlagCrouching;
                if (movement.CurrentState == MovementState.Mantle) f |= FlagMantling;
                if (movement.IsStunned) f |= FlagStunned;
                f |= (byte)((int)movement.Emotes.Active << EmoteShift);
            }
            if (spellCaster != null && spellCaster.IsChannelingSteam) f |= FlagChanneling;
            return f;
        }

        private byte PackTelekinesisState()
        {
            if (movement != null)
            {
                if (movement.IsTelekinesisSelfLevitating) return 3;
                if (movement.IsTelekinesisHeld) return 2;
            }
            if (spellCaster != null && spellCaster.IsHoldingTelekinesis) return 1;
            return 0;
        }

        private void TickServerCombat()
        {
            if (combatTarget == null || combatTarget.Model == null) return;

            if (IsDead.Value)
            {
                _serverRespawnTimer -= Time.deltaTime;
                RespawnCountdown.Value = Mathf.Max(0f, _serverRespawnTimer);
                if (_serverRespawnTimer <= 0f)
                {
                    RespawnPlayerServer();
                }
                return;
            }

            float curHp = combatTarget.Model.CurrentHp;
            if (curHp < _serverLastHp - 0.01f)
            {
                ulong attacker = combatTarget.LastAttackerClientId;
                if (attacker != ulong.MaxValue && attacker != OwnerClientId)
                {
                    LobbyAndMatchManager.Instance?.RecordDamageServer(OwnerClientId, attacker);
                }
            }
            _serverLastHp = curHp;

            if (!Mathf.Approximately(NetHp.Value, curHp))
            {
                NetHp.Value = curHp;
            }
            byte stByte = (byte)combatTarget.Model.PrimaryStatus;
            if (NetPrimaryStatus.Value != stByte)
            {
                NetPrimaryStatus.Value = stByte;
            }

            if (curHp <= 0f)
            {
                // Release any active telekinesis hold or channeled steam immediately when this player dies!
                spellCaster?.Telekinesis?.ForceDropWithoutLaunch();
                if (spellCaster != null) spellCaster.SetRemoteSteamChannel(false, transform.position, transform.forward, false);

                SpawnDeathRagdollClientRpc(combatTarget.LastHitImpulse, combatTarget.LastHitTorque);
                IsDead.Value = true;
                if (NetCarriedFlagTeam.Value != 0)
                {
                    CtfFlagManager.Instance?.DropFlagOnDeathServer(OwnerClientId, transform.position);
                    NetCarriedFlagTeam.Value = 0;
                }

                float respawnSec = LobbyAndMatchManager.Instance != null
                    ? LobbyAndMatchManager.Instance.ComputeRespawnDurationServer(OwnerClientId)
                    : CtfRespawnCalculator.BaseRespawnSeconds;

                _serverRespawnTimer = respawnSec;
                RespawnCountdown.Value = respawnSec;
                ulong killer = combatTarget.Model.LastDamageWasSelf
                    ? OwnerClientId
                    : (combatTarget.LastAttackerClientId != ulong.MaxValue ? combatTarget.LastAttackerClientId : OwnerClientId);
                LobbyAndMatchManager.Instance?.RecordKillServer(OwnerClientId, killer);
            }
        }

        private void RespawnPlayerServer()
        {
            Vector3 pos = new Vector3(0f, 1.2f, -20f);
            Quaternion rot = Quaternion.identity;
            if (LobbyAndMatchManager.Instance != null)
            {
                LobbyAndMatchManager.Instance.GetBestRespawnPoint(OwnerClientId, out pos, out rot);
            }

            combatTarget.Model.ResetHealth();
            combatTarget.Model.RemoveAllDebuffs();
            combatTarget.LastAttackerClientId = ulong.MaxValue;
            _serverLastHp = combatTarget.Model.CurrentHp;
            NetHp.Value = _serverLastHp;
            IsDead.Value = false;
            RespawnCountdown.Value = 0f;

            TeleportAfterRespawnClientRpc(pos, rot.eulerAngles.y);
        }

        [Rpc(SendTo.Everyone)]
        private void TeleportAfterRespawnClientRpc(Vector3 pos, float yaw)
        {
            ApplySafeTeleport(pos, yaw);

            if (IsOwner)
            {
                NetPosition.Value = transform.position;
                NetYaw.Value = yaw;
                if (combatTarget != null && combatTarget.Model != null)
                {
                    combatTarget.Model.ResetHealth();
                    combatTarget.Model.RemoveAllDebuffs();
                }
                if (spellCaster != null)
                {
                    spellCaster.ResetCharges();
                }
            }
        }

        private void HandleNetTeamChanged(byte _, byte newTeam)
        {
            ApplyTeamRobeVisual((TeamId)newTeam);
        }

        private void HandleCarriedFlagChanged(byte _, byte newFlagTeam)
        {
            ApplyCarriedFlagVisual(newFlagTeam);
        }

        private void ApplyTeamRobeVisual(TeamId team)
        {
            bool isBlue = team == TeamId.Blue;
            if (visualSync != null) visualSync.SetTeamRobeBlue(isBlue);
            if (fpsArms != null) fpsArms.SetTeamRobeBlue(isBlue);
        }

        private void ApplyCarriedFlagVisual(byte flagTeam)
        {
            bool carrying = flagTeam != 0;
            if (spellCaster != null) spellCaster.IsCarryingFlag = carrying;
            if (visualSync != null) visualSync.SetCarryingFlag(carrying, flagTeam);
            if (fpsArms != null) fpsArms.SetCarryingFlag(carrying, flagTeam);
        }

        private void HandleNetHpChanged(float _, float newHp)
        {
            if (!IsServer && combatTarget != null)
            {
                combatTarget.SyncHpFromServer(newHp);
            }
        }

        private void HandleNetStatusChanged(byte _, byte newStatus)
        {
            if (IsServer || combatTarget == null || combatTarget.Model == null) return;
            var st = (PrimaryStatusType)newStatus;
            if (st == PrimaryStatusType.None)
            {
                combatTarget.Model.RemoveAllDebuffs();
            }
            else if (st == PrimaryStatusType.Wet)
            {
                combatTarget.Model.ApplyWet(6f, 0);
            }
            else if (st == PrimaryStatusType.Burning)
            {
                combatTarget.Model.ApplyBurning(5f, 5f, 1, false);
            }
            else if (st == PrimaryStatusType.Electrified)
            {
                combatTarget.Model.ApplyElectrified(5f);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void SpawnDeathRagdollClientRpc(Vector3 impulse, Vector3 torque)
        {
            DespawnCorpse();
            _activeCorpse = MageRagdollCorpse.SpawnFromVisual(visualSync, impulse, torque);
            if (_activeCorpse != null) _activeCorpse.OwnerClientId = OwnerClientId;
        }

        private void DespawnCorpse()
        {
            if (_activeCorpse != null)
            {
                Destroy(_activeCorpse.gameObject);
                _activeCorpse = null;
            }
        }

        private void HandleIsDeadChanged(bool _, bool dead)
        {
            if (dead)
            {
                spellCaster?.Telekinesis?.ForceDropWithoutLaunch();
                spellCaster?.Telekinesis?.SetRemoteHoldVisual(false, Vector3.zero);
                if (IsOwner && movement != null)
                {
                    movement.SetTelekinesisHeld(false, ulong.MaxValue, transform.position);
                    movement.CancelTelekinesisSelfLevitation();
                    movement.IsDjing = false;
                    NetIsDjing.Value = false;
                }
                if (IsOwner && spellCaster != null) spellCaster.IsDjing = false;
                if (IsOwner && visualSync != null) visualSync.SetLocalDjing(false);
            }
            else
            {
                DespawnCorpse();
                if (IsOwner && movement != null && !movement.IsDjing)
                {
                    var pauseMenu = FindAnyObjectByType<PauseMenuController>();
                    bool isPaused = pauseMenu != null && pauseMenu.IsPaused;
                    bool isMatchOver = LobbyAndMatchManager.Instance != null && LobbyAndMatchManager.Instance.Phase.Value == MatchPhase.MatchOver;
                    if (!isPaused && !isMatchOver)
                    {
                        movement.SetCursorLocked(true);
                    }
                }
            }
            if (visualSync != null)
            {
                visualSync.gameObject.SetActive(!dead);
                if (!dead)
                {
                    visualSync.ResetVisualAfterRespawn();
                }
            }
            if (fpsArms != null && IsOwner) fpsArms.gameObject.SetActive(!dead);
            if (_cc != null) _cc.enabled = !dead;
        }

        private void HandleLocalSpellCast(string canonicalCode, bool isSelfCast, Vector3 origin, Vector3 dir)
        {
            if (!IsOwner || !IsSpawned) return;
            CastSpellServerRpc(canonicalCode, isSelfCast, origin, dir);
        }

        private void HandleLocalMeleeAttack(Vector3 origin, Vector3 dir, byte comboStep)
        {
            if (!IsOwner || !IsSpawned) return;
            MeleeAttackServerRpc(origin, dir, comboStep);
        }

        private void HandleLocalSteamChannel(bool active, Vector3 origin, Vector3 dir)
        {
            if (!IsOwner || !IsSpawned) return;
            SetSteamChannelServerRpc(active, origin, dir);
        }

        private void HandleTornadoTrappedServer(Vector3 center, float liftHeight, float holdDuration)
        {
            if (!IsServer || !IsSpawned) return;
            ApplyTornadoTrapClientRpc(center, liftHeight, holdDuration);
        }

        private void HandleScreenShakeServer(float intensity, float duration)
        {
            if (!IsServer || !IsSpawned) return;
            ApplyScreenShakeClientRpc(intensity, duration);
        }

        private void HandleStunAppliedServer(float duration)
        {
            if (!IsServer || !IsSpawned) return;
            ApplyStunClientRpc(duration);
        }

        [Rpc(SendTo.Owner)]
        private void ApplyStunClientRpc(float duration)
        {
            if (combatTarget != null && combatTarget.Model != null) combatTarget.Model.ApplyStun(duration);
            if (movement != null && movement.enabled) movement.ApplyStun(duration);
        }

        // =========================================================================
        // TELEKINESIS (113) MULTIPLAYER SYNCHRONIZATION
        // =========================================================================
        private void BindTelekinesisEvents()
        {
            var tk = spellCaster != null ? spellCaster.Telekinesis : null;
            if (tk == null) return;
            UnbindTelekinesisEvents();
            tk.OnNetGrabProp += HandleTkGrabProp;
            tk.OnNetSyncProp += HandleTkSyncProp;
            tk.OnNetLaunchProp += HandleTkLaunchProp;
            tk.OnNetDropProp += HandleTkDropProp;
            tk.OnNetGrabPlayer += HandleTkGrabPlayer;
            tk.OnNetSteerPlayer += HandleTkSteerPlayer;
            tk.OnNetReleasePlayer += HandleTkReleasePlayer;
            tk.OnNetCounterBreak += HandleTkCounterBreak;
            tk.OnNetGrabCorpse += HandleTkGrabCorpse;
            tk.OnNetSteerCorpse += HandleTkSteerCorpse;
            tk.OnNetLaunchCorpse += HandleTkLaunchCorpse;
            tk.OnNetDropCorpse += HandleTkDropCorpse;
            tk.OnNetSelfLevitate += HandleTkSelfLevitate;
        }

        private void UnbindTelekinesisEvents()
        {
            var tk = spellCaster != null ? spellCaster.Telekinesis : null;
            if (tk == null) return;
            tk.OnNetGrabProp -= HandleTkGrabProp;
            tk.OnNetSyncProp -= HandleTkSyncProp;
            tk.OnNetLaunchProp -= HandleTkLaunchProp;
            tk.OnNetDropProp -= HandleTkDropProp;
            tk.OnNetGrabPlayer -= HandleTkGrabPlayer;
            tk.OnNetSteerPlayer -= HandleTkSteerPlayer;
            tk.OnNetReleasePlayer -= HandleTkReleasePlayer;
            tk.OnNetCounterBreak -= HandleTkCounterBreak;
            tk.OnNetGrabCorpse -= HandleTkGrabCorpse;
            tk.OnNetSteerCorpse -= HandleTkSteerCorpse;
            tk.OnNetLaunchCorpse -= HandleTkLaunchCorpse;
            tk.OnNetDropCorpse -= HandleTkDropCorpse;
            tk.OnNetSelfLevitate -= HandleTkSelfLevitate;
        }

        private void HandleTkGrabProp(int propId) { if (IsOwner && IsSpawned) TkGrabPropServerRpc(propId); }
        private void HandleTkSyncProp(int propId, Vector3 p, Quaternion r, Vector3 v, Vector3 av) { if (IsOwner && IsSpawned) TkSyncPropServerRpc(propId, p, r, v, av); }
        private void HandleTkLaunchProp(int propId, Vector3 p, Vector3 dir, bool allowSelfHit) { if (IsOwner && IsSpawned) TkLaunchPropServerRpc(propId, p, dir, allowSelfHit); }
        private void HandleTkDropProp(int propId) { if (IsOwner && IsSpawned) TkDropPropServerRpc(propId); }
        private void HandleTkGrabPlayer(ulong targetId, Vector3 holdPos) { if (IsOwner && IsSpawned) TkGrabPlayerServerRpc(targetId, holdPos); }
        private void HandleTkSteerPlayer(ulong targetId, Vector3 holdPos) { if (IsOwner && IsSpawned) TkSteerPlayerServerRpc(targetId, holdPos); }
        private void HandleTkReleasePlayer(ulong targetId) { if (IsOwner && IsSpawned) TkReleasePlayerServerRpc(targetId); }
        private void HandleTkCounterBreak(ulong holderId) { if (IsOwner && IsSpawned) TkCounterBreakServerRpc(holderId); }
        private void HandleTkGrabCorpse(ulong corpseOwnerId) { if (IsOwner && IsSpawned) TkGrabCorpseServerRpc(corpseOwnerId); }
        private void HandleTkSteerCorpse(ulong corpseOwnerId, Vector3 holdPos) { if (IsOwner && IsSpawned) TkSteerCorpseServerRpc(corpseOwnerId, holdPos); }
        private void HandleTkLaunchCorpse(ulong corpseOwnerId, Vector3 pos, Vector3 dir, bool allowSelfHit) { if (IsOwner && IsSpawned) TkLaunchCorpseServerRpc(corpseOwnerId, pos, dir, allowSelfHit); }
        private void HandleTkDropCorpse(ulong corpseOwnerId) { if (IsOwner && IsSpawned) TkDropCorpseServerRpc(corpseOwnerId); }
        private void HandleTkSelfLevitate() { if (IsOwner && IsSpawned) TkSelfLevitateServerRpc(); }

        private static NetworkPlayerController FindPlayerByClientId(ulong clientId)
        {
            foreach (var pl in FindObjectsByType<NetworkPlayerController>(FindObjectsInactive.Exclude))
            {
                if (pl != null && pl.OwnerClientId == clientId) return pl;
            }
            return null;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkGrabPropServerRpc(int propId)
        {
            TkGrabPropClientRpc(propId, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void TkGrabPropClientRpc(int propId, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var prop = MageArena.World.PhysicalProp.FindById(propId);
            if (prop != null)
            {
                prop.BeginTelekinesisHold(holderId);
                spellCaster?.Telekinesis?.SetRemoteHoldVisual(true, prop.CenterPosition);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkSyncPropServerRpc(int propId, Vector3 pos, Quaternion rot, Vector3 vel, Vector3 angVel)
        {
            TkSyncPropClientRpc(propId, pos, rot, vel, angVel, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void TkSyncPropClientRpc(int propId, Vector3 pos, Quaternion rot, Vector3 vel, Vector3 angVel, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var prop = MageArena.World.PhysicalProp.FindById(propId);
            if (prop != null)
            {
                prop.SyncNetworkPose(pos, rot, vel, angVel);
                spellCaster?.Telekinesis?.SetRemoteHoldVisual(true, prop.CenterPosition);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkLaunchPropServerRpc(int propId, Vector3 pos, Vector3 launchDir, bool allowSelfHit)
        {
            Vector3 finalDir = launchDir;
            if (allowSelfHit && combatTarget != null)
            {
                // Re-aim directly toward server's authoritative caster position so RMB self-slam hits reliably even while moving!
                Vector3 toSelf = (combatTarget.CenterPosition + Vector3.up * 0.22f) - pos;
                if (toSelf.sqrMagnitude > 0.0025f) finalDir = toSelf.normalized;
            }
            TkLaunchPropClientRpc(propId, pos, finalDir, allowSelfHit, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void TkLaunchPropClientRpc(int propId, Vector3 pos, Vector3 launchDir, bool allowSelfHit, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var prop = MageArena.World.PhysicalProp.FindById(propId);
            if (prop != null)
            {
                prop.LaunchTelekinesis(launchDir, combatTarget, holderId, pos, allowSelfHit);
            }
            spellCaster?.Telekinesis?.SetRemoteHoldVisual(false, Vector3.zero);
            visualSync?.TriggerTelekinesisAction(allowSelfHit ? TelekinesisAnimAction.CounterBreak : TelekinesisAnimAction.ThrowLaunch);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkDropPropServerRpc(int propId)
        {
            TkDropPropClientRpc(propId, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void TkDropPropClientRpc(int propId, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var prop = MageArena.World.PhysicalProp.FindById(propId);
            if (prop != null) prop.ReleaseTelekinesisDrop();
            spellCaster?.Telekinesis?.SetRemoteHoldVisual(false, Vector3.zero);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkGrabPlayerServerRpc(ulong targetClientId, Vector3 holdPos)
        {
            var victim = FindPlayerByClientId(targetClientId);
            if (victim == null || victim.IsDead.Value) return;
            Vector3 clamped = MageArena.World.MapPlayableBounds.Instance != null
                ? MageArena.World.MapPlayableBounds.Instance.ClampInsideBounds(holdPos, 0.85f, 0.35f, 10f)
                : holdPos;
            victim.SetTelekinesisHeldClientRpc(true, OwnerClientId, clamped);
            TkRemoteTetherClientRpc(true, clamped + Vector3.up * 0.95f, OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkSteerPlayerServerRpc(ulong targetClientId, Vector3 holdPos)
        {
            var victim = FindPlayerByClientId(targetClientId);
            if (victim == null || victim.IsDead.Value) return;
            Vector3 clamped = MageArena.World.MapPlayableBounds.Instance != null
                ? MageArena.World.MapPlayableBounds.Instance.ClampInsideBounds(holdPos, 0.85f, 0.35f, 10f)
                : holdPos;
            victim.UpdateTelekinesisHoldClientRpc(clamped);
            TkRemoteTetherClientRpc(true, clamped + Vector3.up * 0.95f, OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkReleasePlayerServerRpc(ulong targetClientId)
        {
            var victim = FindPlayerByClientId(targetClientId);
            if (victim != null) victim.SetTelekinesisHeldClientRpc(false, ulong.MaxValue, victim.transform.position);
            TkRemoteTetherClientRpc(false, Vector3.zero, OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkCounterBreakServerRpc(ulong holderClientId)
        {
            // Release self cleanly & immediately interrupt + stun the holding enemy for 2.0s!
            SetTelekinesisHeldClientRpc(false, ulong.MaxValue, transform.position);
            var holder = FindPlayerByClientId(holderClientId);
            if (holder != null)
            {
                holder.ForceInterruptTelekinesisAndStunClientRpc(TelekinesisController.CounterStunDuration);
                if (holder.combatTarget != null) holder.combatTarget.ApplyStun(TelekinesisController.CounterStunDuration);
            }
            TkBroadcastActionClientRpc((byte)TelekinesisAnimAction.CounterBreak, OwnerClientId);
        }

        [Rpc(SendTo.Owner)]
        private void SetTelekinesisHeldClientRpc(bool held, ulong holderClientId, Vector3 holdPos)
        {
            if (movement != null && movement.enabled)
            {
                movement.SetTelekinesisHeld(held, holderClientId, holdPos);
            }
        }

        [Rpc(SendTo.Owner)]
        private void UpdateTelekinesisHoldClientRpc(Vector3 holdPos)
        {
            if (movement != null && movement.enabled)
            {
                movement.UpdateTelekinesisHoldTarget(holdPos);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void ForceInterruptTelekinesisAndStunClientRpc(float stunDuration)
        {
            spellCaster?.Telekinesis?.ForceInterruptAndStun(stunDuration);
            spellCaster?.Telekinesis?.SetRemoteHoldVisual(false, Vector3.zero);
        }

        [Rpc(SendTo.Everyone)]
        private void TkRemoteTetherClientRpc(bool active, Vector3 targetPos, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            spellCaster?.Telekinesis?.SetRemoteHoldVisual(active, targetPos);
            if (!active) visualSync?.TriggerTelekinesisAction(TelekinesisAnimAction.ReleasePlayer);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkGrabCorpseServerRpc(ulong corpseOwnerId) { TkGrabCorpseClientRpc(corpseOwnerId, OwnerClientId); }

        [Rpc(SendTo.Everyone)]
        private void TkGrabCorpseClientRpc(ulong corpseOwnerId, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var c = MageRagdollCorpse.FindByOwnerClientId(corpseOwnerId);
            if (c != null) { c.BeginTelekinesisHold(); spellCaster?.Telekinesis?.SetRemoteHoldVisual(true, c.CenterPosition); }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkSteerCorpseServerRpc(ulong corpseOwnerId, Vector3 holdPos) { TkSteerCorpseClientRpc(corpseOwnerId, holdPos, OwnerClientId); }

        [Rpc(SendTo.Everyone)]
        private void TkSteerCorpseClientRpc(ulong corpseOwnerId, Vector3 holdPos, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var c = MageRagdollCorpse.FindByOwnerClientId(corpseOwnerId);
            if (c != null) { c.SteerTelekinesisHold(holdPos, Vector3.up, 2.8f); spellCaster?.Telekinesis?.SetRemoteHoldVisual(true, c.CenterPosition); }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkLaunchCorpseServerRpc(ulong corpseOwnerId, Vector3 pos, Vector3 dir, bool allowSelfHit)
        {
            Vector3 finalDir = dir;
            if (allowSelfHit && combatTarget != null)
            {
                Vector3 toSelf = (combatTarget.CenterPosition + Vector3.up * 0.22f) - pos;
                if (toSelf.sqrMagnitude > 0.0025f) finalDir = toSelf.normalized;
            }
            TkLaunchCorpseClientRpc(corpseOwnerId, pos, finalDir, allowSelfHit, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void TkLaunchCorpseClientRpc(ulong corpseOwnerId, Vector3 pos, Vector3 dir, bool allowSelfHit, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var c = MageRagdollCorpse.FindByOwnerClientId(corpseOwnerId);
            if (c != null) c.LaunchTelekinesis(dir, combatTarget, holderId, pos, allowSelfHit);
            spellCaster?.Telekinesis?.SetRemoteHoldVisual(false, Vector3.zero);
            visualSync?.TriggerTelekinesisAction(allowSelfHit ? TelekinesisAnimAction.CounterBreak : TelekinesisAnimAction.ThrowLaunch);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkDropCorpseServerRpc(ulong corpseOwnerId) { TkDropCorpseClientRpc(corpseOwnerId, OwnerClientId); }

        [Rpc(SendTo.Everyone)]
        private void TkDropCorpseClientRpc(ulong corpseOwnerId, ulong holderId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == holderId) return;
            var c = MageRagdollCorpse.FindByOwnerClientId(corpseOwnerId);
            if (c != null) c.ReleaseTelekinesisDrop();
            spellCaster?.Telekinesis?.SetRemoteHoldVisual(false, Vector3.zero);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void TkSelfLevitateServerRpc()
        {
            TkBroadcastActionClientRpc((byte)TelekinesisAnimAction.SelfLevitate, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void TkBroadcastActionClientRpc(byte actionByte, ulong casterId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == casterId) return;
            var action = (TelekinesisAnimAction)actionByte;
            if (action == TelekinesisAnimAction.SelfLevitate)
            {
                spellCaster?.Telekinesis?.ExecuteRemoteSelfLevitateVfx();
            }
            visualSync?.TriggerTelekinesisAction(action);
        }

        [Rpc(SendTo.Owner)]
        private void ApplyTornadoTrapClientRpc(Vector3 center, float liftHeight, float holdDuration)
        {
            if (movement != null && movement.enabled)
            {
                movement.StartEnemyTornadoTrap(center, liftHeight, holdDuration);
            }
        }

        [Rpc(SendTo.Owner)]
        private void ApplyScreenShakeClientRpc(float intensity, float duration)
        {
            if (movement != null && movement.enabled)
            {
                movement.ApplyScreenShake(intensity, duration);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SetSteamChannelServerRpc(bool active, Vector3 origin, Vector3 dir)
        {
            // Non-host client's Steam 13 must run on Server to deal authoritative damage to Host & others!
            if (!IsOwner && spellCaster != null)
            {
                spellCaster.SetRemoteSteamChannel(active, origin, dir, simulateDamage: true);
            }
            BroadcastSteamChannelClientRpc(active, origin, dir, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastSteamChannelClientRpc(bool active, Vector3 origin, Vector3 dir, ulong casterClientId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == casterClientId) return;
            if (IsServer) return;
            if (spellCaster != null)
            {
                spellCaster.SetRemoteSteamChannel(active, origin, dir, simulateDamage: false);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void CastSpellServerRpc(string canonicalCode, bool isSelfCast, Vector3 origin, Vector3 dir)
        {
            // Host already executed the spell locally; non-host clients need the Server to execute it authoritatively!
            if (!IsOwner && spellCaster != null)
            {
                spellCaster.ExecuteRemoteSpell(canonicalCode, isSelfCast, origin, dir);
            }
            BroadcastSpellClientRpc(canonicalCode, isSelfCast, origin, dir, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastSpellClientRpc(string canonicalCode, bool isSelfCast, Vector3 origin, Vector3 dir, ulong casterClientId)
        {
            // Skip owner (already cast locally) and skip server (already executed above!)
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == casterClientId) return;
            if (IsServer) return;
            if (spellCaster != null)
            {
                spellCaster.ExecuteRemoteSpell(canonicalCode, isSelfCast, origin, dir);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void MeleeAttackServerRpc(Vector3 origin, Vector3 dir, byte comboStep)
        {
            if (!IsOwner && spellCaster != null)
            {
                spellCaster.ExecuteRemoteMelee(origin, dir, comboStep);
            }
            BroadcastMeleeClientRpc(origin, dir, comboStep, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastMeleeClientRpc(Vector3 origin, Vector3 dir, byte comboStep, ulong casterClientId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == casterClientId) return;
            if (IsServer) return;
            if (spellCaster != null)
            {
                spellCaster.ExecuteRemoteMelee(origin, dir, comboStep);
            }
        }

        public void ForceReleaseTelekinesisIfHeldByServer(ulong disconnectedHolderId)
        {
            if (!IsServer || !IsSpawned) return;
            ForceReleaseIfHeldByClientRpc(disconnectedHolderId);
        }

        [Rpc(SendTo.Owner)]
        private void ForceReleaseIfHeldByClientRpc(ulong disconnectedHolderId)
        {
            if (movement != null && movement.IsTelekinesisHeld && movement.TelekinesisHolderClientId == disconnectedHolderId)
            {
                movement.SetTelekinesisHeld(false, ulong.MaxValue, transform.position);
            }
        }

        private void BuildRemoteNameplate()
        {
            var go = new GameObject("RemoteNameplate");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 2.35f, 0f);

            _nameplateCanvas = go.AddComponent<Canvas>();
            _nameplateCanvas.renderMode = RenderMode.WorldSpace;
            var rt = _nameplateCanvas.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(220f, 52f);
            rt.localScale = Vector3.one * 0.0085f;

            var bg = MenuUiFactory.CreatePanel(go.transform, "Bg", new Color(0.05f, 0.07f, 0.12f, 0.72f), false);
            bg.anchorMin = Vector2.zero;
            bg.anchorMax = Vector2.one;
            bg.offsetMin = Vector2.zero;
            bg.offsetMax = Vector2.zero;

            _nameplateText = MenuUiFactory.CreateText(go.transform, "Name", "Mage", 22, MenuUiFactory.TextPrimary, TextAnchor.UpperCenter, FontStyle.Bold);
            _nameplateText.rectTransform.anchorMin = new Vector2(0f, 0.35f);
            _nameplateText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _nameplateText.rectTransform.offsetMin = Vector2.zero;
            _nameplateText.rectTransform.offsetMax = new Vector2(0f, -2f);

            var barBg = new GameObject("HpBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(go.transform, false);
            var barBgRt = barBg.GetComponent<RectTransform>();
            barBgRt.anchorMin = new Vector2(0.08f, 0.10f);
            barBgRt.anchorMax = new Vector2(0.92f, 0.28f);
            barBgRt.offsetMin = Vector2.zero;
            barBgRt.offsetMax = Vector2.zero;
            barBg.GetComponent<Image>().color = new Color(0.15f, 0.16f, 0.20f, 0.9f);
            _nameplateHpBarRoot = barBg;

            var fillGo = new GameObject("HpFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBg.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            _nameplateHpFill = fillGo.GetComponent<Image>();
            _nameplateHpFill.color = new Color(0.90f, 0.25f, 0.25f, 1f);
        }

        private void UpdateRemoteNameplate()
        {
            if (_nameplateCanvas == null) return;
            _nameplateCanvas.gameObject.SetActive(!IsDead.Value);
            if (IsDead.Value) return;

            var cam = Camera.main;
            if (cam != null)
            {
                _nameplateCanvas.transform.rotation = Quaternion.LookRotation(_nameplateCanvas.transform.position - cam.transform.position);
            }

            if (_nameplateText != null && LobbyAndMatchManager.Instance != null && LobbyAndMatchManager.Instance.TryGetPlayer(OwnerClientId, out var pd))
            {
                _nameplateText.text = pd.PlayerName.ToString();
                if (LobbyAndMatchManager.Instance.GameMode.Value == GameModeType.CaptureTheFlag)
                {
                    _nameplateText.color = pd.Team == TeamId.Blue
                        ? new Color(0.45f, 0.74f, 1.0f, 1f)
                        : new Color(1.0f, 0.45f, 0.42f, 1f);
                }
            }

            bool isAlly = false;
            var lobby = LobbyAndMatchManager.Instance;
            if (lobby != null && lobby.GameMode.Value == GameModeType.CaptureTheFlag && NetworkManager.Singleton != null)
            {
                if (lobby.TryGetPlayer(NetworkManager.Singleton.LocalClientId, out var localPd)
                    && localPd.Team != TeamId.None && localPd.Team == Team)
                {
                    isAlly = true;
                }
            }

            if (_nameplateHpBarRoot != null && _nameplateHpBarRoot.activeSelf != isAlly)
            {
                _nameplateHpBarRoot.SetActive(isAlly);
            }

            if (_nameplateText != null)
            {
                if (isAlly)
                {
                    _nameplateText.alignment = TextAnchor.UpperCenter;
                    _nameplateText.rectTransform.anchorMin = new Vector2(0f, 0.35f);
                    _nameplateText.rectTransform.anchorMax = new Vector2(1f, 1f);
                }
                else
                {
                    // Enemy: show ONLY nickname centered cleanly without HP bar!
                    _nameplateText.alignment = TextAnchor.MiddleCenter;
                    _nameplateText.rectTransform.anchorMin = Vector2.zero;
                    _nameplateText.rectTransform.anchorMax = Vector2.one;
                }
            }

            if (isAlly && _nameplateHpFill != null)
            {
                float maxHp = combatTarget != null && combatTarget.Model != null ? Mathf.Max(1f, combatTarget.Model.MaxHp) : 100f;
                float pct = Mathf.Clamp01(NetHp.Value / maxHp);
                _nameplateHpFill.rectTransform.anchorMax = new Vector2(pct, 1f);
                if (Team == TeamId.Blue) _nameplateHpFill.color = new Color(0.24f, 0.56f, 0.98f, 1f);
                else _nameplateHpFill.color = new Color(0.90f, 0.25f, 0.25f, 1f);
            }
        }
    }
}
