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
        private Image _nameplateHpFill;
        private MageRagdollCorpse _activeCorpse;
        private float _sendAccum;

        private const byte FlagGrounded = 1 << 0;
        private const byte FlagSliding = 1 << 1;
        private const byte FlagCrouching = 1 << 2;
        private const byte FlagMantling = 1 << 3;
        private const byte FlagStunned = 1 << 4;
        private const byte FlagChanneling = 1 << 5;

        public override void OnNetworkSpawn()
        {
            CacheReferences();

            if (combatTarget != null)
            {
                combatTarget.OwnerClientId = OwnerClientId;
                combatTarget.IsNetworkControlled = true;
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

            if (spellCaster != null)
            {
                spellCaster.OnNetworkSpellCast -= HandleLocalSpellCast;
                spellCaster.OnNetworkMeleeAttack -= HandleLocalMeleeAttack;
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
            }
            if (mainCamera != null) mainCamera.enabled = true;
            if (audioListener != null) audioListener.enabled = true;
            if (viewmodelCamera != null) viewmodelCamera.enabled = true;
            if (fpsArms != null) fpsArms.gameObject.SetActive(true);
            if (visualSync != null) visualSync.SetRemoteProxyMode(false);

            // Wire scene HUDs & PauseMenu to this local networked player!
            WireLocalHudAndPauseMenu();

            NetPosition.Value = transform.position;
            NetYaw.Value = transform.eulerAngles.y;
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

            if (IsOwner)
            {
                // Disable local controls while dead or match is over
                bool canAct = !IsDead.Value && !matchOver;
                if (movement != null && movement.enabled != canAct)
                {
                    movement.enabled = canAct;
                    if (!canAct && matchOver)
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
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
                }
            }
            else
            {
                // Smoothly interpolate remote player transform & drive 3rd-person animations
                transform.position = Vector3.Lerp(transform.position, NetPosition.Value, Mathf.Clamp01(Time.deltaTime * 16f));
                Quaternion targetRot = Quaternion.Euler(0f, NetYaw.Value, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Mathf.Clamp01(Time.deltaTime * 16f));

                if (visualSync != null)
                {
                    byte f = NetAnimFlags.Value;
                    visualSync.ApplyNetworkAnimState(
                        NetSpeed.Value,
                        (f & FlagGrounded) != 0,
                        (f & FlagSliding) != 0,
                        (f & FlagCrouching) != 0,
                        (f & FlagMantling) != 0,
                        (f & FlagStunned) != 0,
                        (f & FlagChanneling) != 0);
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
            }
            if (spellCaster != null && spellCaster.IsChannelingSteam) f |= FlagChanneling;
            return f;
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
                ulong killer = combatTarget.LastAttackerClientId != ulong.MaxValue
                    ? combatTarget.LastAttackerClientId
                    : OwnerClientId;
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
            if (_cc != null) _cc.enabled = false;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (_cc != null) _cc.enabled = true;

            if (IsOwner)
            {
                NetPosition.Value = pos;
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
            if (!dead)
            {
                DespawnCorpse();
            }
            if (visualSync != null) visualSync.gameObject.SetActive(!dead);
            if (fpsArms != null && IsOwner) fpsArms.gameObject.SetActive(!dead);
            if (_cc != null) _cc.enabled = !dead;
        }

        private void HandleLocalSpellCast(string canonicalCode, bool isSelfCast, Vector3 origin, Vector3 dir)
        {
            if (!IsOwner || !IsSpawned) return;
            CastSpellServerRpc(canonicalCode, isSelfCast, origin, dir);
        }

        private void HandleLocalMeleeAttack(Vector3 origin, Vector3 dir)
        {
            if (!IsOwner || !IsSpawned) return;
            MeleeAttackServerRpc(origin, dir);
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
        private void MeleeAttackServerRpc(Vector3 origin, Vector3 dir)
        {
            if (!IsOwner && spellCaster != null)
            {
                spellCaster.ExecuteRemoteMelee(origin, dir);
            }
            BroadcastMeleeClientRpc(origin, dir, OwnerClientId);
        }

        [Rpc(SendTo.Everyone)]
        private void BroadcastMeleeClientRpc(Vector3 origin, Vector3 dir, ulong casterClientId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == casterClientId) return;
            if (IsServer) return;
            if (spellCaster != null)
            {
                spellCaster.ExecuteRemoteMelee(origin, dir);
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

            if (_nameplateHpFill != null)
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
