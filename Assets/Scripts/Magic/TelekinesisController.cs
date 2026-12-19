using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using MageArena.Combat;
using MageArena.Movement;
using MageArena.Visuals;
using MageArena.World;

namespace MageArena.Magic
{
    public enum TelekinesisTargetKind : byte
    {
        None = 0,
        PhysicalProp = 1,
        LivingPlayer = 2,
        RagdollCorpse = 3
    }

    public enum TelekinesisAnimAction : byte
    {
        None = 0,
        GrabHold = 1,
        ThrowLaunch = 2,
        ReleasePlayer = 3,
        SelfLevitate = 4,
        CounterBreak = 5
    }

    /// <summary>
    /// Complete controller for Spell 113 — Telekinesis («Телекинез»):
    /// - Highlights nearest valid LOS target to crosshair within 15m (PhysicalProp, Living Player, Ragdoll Corpse)
    /// - Hold LMB: pulls target rapidly to a collision-safe floating hold point in front of caster, levitating & spinning it
    /// - Release LMB: launches PhysicalProp / RagdollCorpse strictly forward at high speed (up to 100/50/20 dmg),
    ///   OR releases a living player gently in place without launching
    /// - Counter-Interrupt: if a held victim casts 113 via LMB or RMB, ONLY breaks the holder's grip & stuns holder for 2.0s!
    /// - RMB (when not held): chaotic random-direction, random-speed self-levitation for 3.5s (blocks movement & abilities)
    /// - Full anti-wall, anti-OOB, and LOS-break safeguards!
    /// </summary>
    public class TelekinesisController : MonoBehaviour
    {
        public const float MaxGrabRange = 15.0f;
        public const float AimConeMaxAngleDeg = 18.0f;
        public const float HoldDistanceProp = 3.25f;
        public const float HoldDistancePlayer = 3.45f;
        public const float MaxHoldDistanceBreak = 17.5f;
        public const float MaxHoldDuration = 12.0f;
        public const float CounterStunDuration = 2.0f;
        public const float SelfLevitationDuration = 3.5f;

        private SpellCasterController _caster;
        private MageMovementController _movement;
        private CombatTarget _selfTarget;
        private MageVisualSync _visualSync;
        private readonly TelekinesisOutlineHighlighter _highlighter = new TelekinesisOutlineHighlighter();

        // Currently aimed (hovered) candidate while 113 is prepared
        private TelekinesisTargetKind _aimKind = TelekinesisTargetKind.None;
        private PhysicalProp _aimProp;
        private CombatTarget _aimPlayer;
        private MageRagdollCorpse _aimCorpse;

        // Actively grabbed & held target
        private bool _isHolding;
        private TelekinesisTargetKind _heldKind = TelekinesisTargetKind.None;
        private PhysicalProp _heldProp;
        private CombatTarget _heldPlayer;
        private MageRagdollCorpse _heldCorpse;
        private float _holdElapsed;
        private float _losBlockedTimer;
        private float _netSyncAccum;
        private Vector3 _spinAxis = Vector3.up;
        private Vector3 _lastSafeHoldPos;

        // Telekinetic tether beam & floating arcane halo VFX
        private LineRenderer _tetherBeam;
        private GameObject _holdAuraRing;
        private AudioSource _holdHumAudio;
        private bool _remoteHoldVisualActive;
        private Vector3 _remoteHoldTargetPos;

        // Events for 1P/3P animations & LAN/Radmin networking
        public event Action<TelekinesisAnimAction> OnTelekinesisAnim;
        public event Action<int> OnNetGrabProp;
        public event Action<int, Vector3, Quaternion, Vector3, Vector3> OnNetSyncProp;
        public event Action<int, Vector3, Vector3, bool> OnNetLaunchProp;
        public event Action<int> OnNetDropProp;
        public event Action<ulong, Vector3> OnNetGrabPlayer;
        public event Action<ulong, Vector3> OnNetSteerPlayer;
        public event Action<ulong> OnNetReleasePlayer;
        public event Action<ulong> OnNetCounterBreak;
        public event Action<ulong> OnNetGrabCorpse;
        public event Action<ulong, Vector3> OnNetSteerCorpse;
        public event Action<ulong, Vector3, Vector3, bool> OnNetLaunchCorpse;
        public event Action<ulong> OnNetDropCorpse;
        public event Action OnNetSelfLevitate;

        public bool IsHolding => _isHolding;
        public TelekinesisTargetKind HeldKind => _heldKind;
        public bool HasAimTarget => _aimKind != TelekinesisTargetKind.None;

        private ulong LocalOwnerClientId => _selfTarget != null ? _selfTarget.OwnerClientId : ulong.MaxValue;

        public void Initialize(SpellCasterController caster, MageMovementController movement, CombatTarget selfTarget, MageVisualSync visualSync)
        {
            _caster = caster;
            _movement = movement;
            _selfTarget = selfTarget;
            _visualSync = visualSync;
        }

        private void Awake()
        {
            if (_caster == null) _caster = GetComponent<SpellCasterController>();
            if (_movement == null) _movement = GetComponent<MageMovementController>();
            if (_selfTarget == null) _selfTarget = GetComponent<CombatTarget>();
            if (_visualSync == null) _visualSync = GetComponentInChildren<MageVisualSync>(true);
        }

        private void OnDisable()
        {
            ForceDropWithoutLaunch();
            _highlighter.Clear();
            SetTetherVisualActive(false, Vector3.zero, Vector3.zero);
        }

        private void OnDestroy()
        {
            ForceDropWithoutLaunch();
            _highlighter.Dispose();
            if (_tetherBeam != null) Destroy(_tetherBeam.gameObject);
            if (_holdAuraRing != null) Destroy(_holdAuraRing);
        }

        public void TickAimHighlight(bool isTelekinesisPreparedAndLocal)
        {
            // Drive remote tether beam visual for non-owner proxies
            if (!isTelekinesisPreparedAndLocal && _remoteHoldVisualActive)
            {
                Vector3 handStart = transform.position + Vector3.up * 1.42f + transform.forward * 0.55f;
                SetTetherVisualActive(true, handStart, _remoteHoldTargetPos);
                return;
            }

            if (_isHolding)
            {
                return;
            }

            bool isHeldByEnemy = _movement != null && _movement.IsTelekinesisHeld;
            if (!isTelekinesisPreparedAndLocal || isHeldByEnemy)
            {
                ClearAimCandidate();
                _highlighter.Clear();
                if (!_remoteHoldVisualActive) SetTetherVisualActive(false, Vector3.zero, Vector3.zero);
                return;
            }

            FindBestAimTarget(out _aimKind, out _aimProp, out _aimPlayer, out _aimCorpse);
            GameObject targetRoot = GetCandidateRoot(_aimKind, _aimProp, _aimPlayer, _aimCorpse);
            _highlighter.SetTarget(targetRoot, isHeld: false);
        }

        public void SetRemoteHoldVisual(bool active, Vector3 targetPos)
        {
            _remoteHoldVisualActive = active;
            _remoteHoldTargetPos = targetPos;
            if (!active && !_isHolding)
            {
                SetTetherVisualActive(false, Vector3.zero, Vector3.zero);
            }
        }

        /// <summary>
        /// Called when the player presses LMB with combo 113 prepared.
        /// Returns true if a spell charge should be consumed (valid grab OR counter-break).
        /// </summary>
        public bool TryHandleLmbPressed(SpellDefinition spell)
        {
            // SPECIAL RULE: If currently held by an enemy's Telekinesis, 113 LMB ONLY breaks their hold & stuns them for 2s!
            if (_movement != null && _movement.IsTelekinesisHeld)
            {
                ExecuteCounterBreak(spell);
                return true;
            }

            // Refresh best aim target right on click so fast flicks feel ultra responsive
            FindBestAimTarget(out _aimKind, out _aimProp, out _aimPlayer, out _aimCorpse);
            if (_aimKind == TelekinesisTargetKind.None)
            {
                return false;
            }

            BeginHold(_aimKind, _aimProp, _aimPlayer, _aimCorpse, spell);
            return true;
        }

        /// <summary>
        /// Called when the player presses RMB with combo 113 prepared.
        /// Returns true (always consumes charge: either counter-breaks enemy or starts self-levitation).
        /// </summary>
        public bool TryHandleRmbPressed(SpellDefinition spell)
        {
            // SPECIAL RULE: If currently held by an enemy's Telekinesis, 113 RMB ONLY breaks their hold & stuns them for 2s!
            if (_movement != null && _movement.IsTelekinesisHeld)
            {
                ExecuteCounterBreak(spell);
                return true;
            }

            // Otherwise: start chaotic 3.5s self-levitation (blocks movement & abilities)!
            StartLocalSelfLevitation(spell);
            return true;
        }

        private void ExecuteCounterBreak(SpellDefinition spell)
        {
            ulong holderId = _movement != null ? _movement.TelekinesisHolderClientId : ulong.MaxValue;
            Vector3 burstPos = transform.position + Vector3.up * 1.15f;

            // Release self locally immediately for snappy responsiveness
            if (_movement != null)
            {
                _movement.SetTelekinesisHeld(false, ulong.MaxValue, transform.position);
            }

            // Burst VFX + SFX + animation
            SpellVfxHelper.SpawnRing(burstPos, 2.8f, new Color(1.0f, 0.85f, 0.25f), 0.42f);
            SpellVfxHelper.SpawnBurst(burstPos, new Color(0.68f, 0.45f, 1.0f), 1.3f, 0.35f);
            if (spell != null && spell.lmbHitSfx != null)
            {
                SpellAudioPlayer.PlayAt(spell.lmbHitSfx, burstPos, spell.sfxVolume);
            }

            OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.CounterBreak);

            bool isNet = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (isNet)
            {
                OnNetCounterBreak?.Invoke(holderId);
            }
            else
            {
                // Offline/local fallback: find any TelekinesisController holding us and stun them for 2s
                foreach (var tk in FindObjectsByType<TelekinesisController>(FindObjectsInactive.Exclude))
                {
                    if (tk != null && tk != this && tk._isHolding && tk._heldPlayer == _selfTarget)
                    {
                        tk.ForceInterruptAndStun(CounterStunDuration);
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Server/Local handler when a held victim triggers Counter-Break:
        /// Immediately cancels our hold (dropping victim cleanly) and stuns US for 2.0 seconds!
        /// </summary>
        public void ForceInterruptAndStun(float stunDuration = CounterStunDuration)
        {
            ForceDropWithoutLaunch();
            if (_selfTarget != null)
            {
                _selfTarget.ApplyStun(stunDuration);
            }
            else if (_movement != null)
            {
                _movement.ApplyStun(stunDuration);
            }
            SpellVfxHelper.SpawnBurst(transform.position + Vector3.up * 1.6f, new Color(1.0f, 0.88f, 0.2f), 1.1f, 0.35f);
        }

        private void StartLocalSelfLevitation(SpellDefinition spell)
        {
            if (_movement != null)
            {
                _movement.StartTelekinesisSelfLevitation(SelfLevitationDuration);
            }
            Vector3 pos = transform.position + Vector3.up * 0.9f;
            SpellVfxHelper.SpawnRing(transform.position, 2.0f, new Color(0.62f, 0.44f, 1.0f), 0.45f);
            SpellVfxHelper.SpawnBurst(pos, new Color(0.55f, 0.85f, 1.0f), 1.2f, 0.38f);
            if (spell != null && spell.rmbCastSfx != null)
            {
                SpellAudioPlayer.PlayAt(spell.rmbCastSfx, pos, spell.sfxVolume);
            }
            OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.SelfLevitate);
            OnNetSelfLevitate?.Invoke();
        }

        public void ExecuteRemoteSelfLevitateVfx()
        {
            Vector3 pos = transform.position + Vector3.up * 0.9f;
            SpellVfxHelper.SpawnRing(transform.position, 2.0f, new Color(0.62f, 0.44f, 1.0f), 0.45f);
            SpellVfxHelper.SpawnBurst(pos, new Color(0.55f, 0.85f, 1.0f), 1.2f, 0.38f);
            OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.SelfLevitate);
        }

        private void BeginHold(TelekinesisTargetKind kind, PhysicalProp prop, CombatTarget player, MageRagdollCorpse corpse, SpellDefinition spell)
        {
            _isHolding = true;
            _heldKind = kind;
            _heldProp = prop;
            _heldPlayer = player;
            _heldCorpse = corpse;
            _holdElapsed = 0f;
            _losBlockedTimer = 0f;
            _netSyncAccum = 0f;
            _spinAxis = new Vector3(UnityEngine.Random.Range(-0.45f, 0.45f), 1f, UnityEngine.Random.Range(-0.45f, 0.45f)).normalized;

            Vector3 targetPos = GetHeldTargetWorldCenter();
            _lastSafeHoldPos = ComputeSafeHoldPosition(GetHeldTargetRadius(), kind == TelekinesisTargetKind.LivingPlayer, targetPos);

            switch (kind)
            {
                case TelekinesisTargetKind.PhysicalProp:
                    if (prop != null)
                    {
                        prop.BeginTelekinesisHold(LocalOwnerClientId);
                        OnNetGrabProp?.Invoke(prop.PropId);
                    }
                    break;

                case TelekinesisTargetKind.LivingPlayer:
                    if (player != null)
                    {
                        var victimMv = player.GetComponent<MageMovementController>();
                        if (victimMv != null && victimMv.enabled)
                        {
                            victimMv.SetTelekinesisHeld(true, LocalOwnerClientId, _lastSafeHoldPos);
                        }
                        OnNetGrabPlayer?.Invoke(player.OwnerClientId, _lastSafeHoldPos);
                    }
                    break;

                case TelekinesisTargetKind.RagdollCorpse:
                    if (corpse != null)
                    {
                        corpse.BeginTelekinesisHold();
                        OnNetGrabCorpse?.Invoke(corpse.OwnerClientId);
                    }
                    break;
            }

            GameObject root = GetCandidateRoot(kind, prop, player, corpse);
            _highlighter.SetTarget(root, isHeld: true);

            if (spell != null && spell.lmbCastSfx != null)
            {
                SpellAudioPlayer.PlayAt(spell.lmbCastSfx, targetPos, spell.sfxVolume * 0.85f, 0.88f, 1.05f);
            }
            SpellVfxHelper.SpawnBurst(targetPos, new Color(0.62f, 0.44f, 1.0f), 0.7f, 0.25f);
            OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.GrabHold);
        }

        public void TickActiveHold(float dt, bool lmbStillPressed, bool rmbPressedThisFrame, SpellDefinition spell)
        {
            if (!_isHolding) return;

            _holdElapsed += dt;

            // Validate target still exists & is alive (if living player)
            bool targetValid = IsHeldTargetStillValid();
            bool casterInvalid = (_movement != null && (_movement.IsStunned || _movement.IsMantling || _movement.IsTelekinesisHeld))
                || (_selfTarget != null && _selfTarget.Model != null && (_selfTarget.Model.CurrentHp <= 0f || _selfTarget.Model.IsStunned));

            if (!targetValid || casterInvalid || _holdElapsed >= MaxHoldDuration)
            {
                ForceDropWithoutLaunch();
                return;
            }

            // RMB while holding a prop or corpse with LMB -> slam it straight INTO YOURSELF for self-damage!
            // Explicitly ignored when holding a living player!
            if (rmbPressedThisFrame && lmbStillPressed && _heldKind != TelekinesisTargetKind.LivingPlayer)
            {
                LaunchHeldTargetAtSelf(spell);
                return;
            }

            if (!lmbStillPressed)
            {
                ReleaseOrLaunchHeldTarget(spell);
                return;
            }

            // Compute wall-safe, bounds-clamped levitation position strictly in front of camera
            Vector3 curTargetPos = GetHeldTargetWorldCenter();
            float targetRadius = GetHeldTargetRadius();
            bool isPlayer = _heldKind == TelekinesisTargetKind.LivingPlayer;

            // Check distance & wall-LOS safety so targets can NEVER be dragged around corners through walls
            Transform aim = GetAimTransform();
            float distToTarget = Vector3.Distance(aim.position, curTargetPos);
            GameObject targetRoot = GetCandidateRoot(_heldKind, _heldProp, _heldPlayer, _heldCorpse);
            bool hasLos = HasClearLineOfSight(aim.position, curTargetPos, targetRoot);
            if (!hasLos) _losBlockedTimer += dt;
            else _losBlockedTimer = 0f;

            if (distToTarget > MaxHoldDistanceBreak || _losBlockedTimer > 0.48f)
            {
                ForceDropWithoutLaunch();
                return;
            }

            Vector3 desiredHoldPos = ComputeSafeHoldPosition(targetRadius, isPlayer, curTargetPos);
            // Gentle mystical bob
            desiredHoldPos.y += Mathf.Sin(_holdElapsed * 3.8f) * 0.08f;
            _lastSafeHoldPos = desiredHoldPos;

            // Steer living players in Update (CharacterController runs in Update); props & corpses also steer in FixedUpdate
            if (_heldKind == TelekinesisTargetKind.LivingPlayer && _heldPlayer != null)
            {
                var victimMv = _heldPlayer.GetComponent<MageMovementController>();
                if (victimMv != null && victimMv.enabled)
                {
                    victimMv.UpdateTelekinesisHoldTarget(desiredHoldPos);
                }
            }

            // Update tether beam & swirling halo VFX
            Vector3 handStart = transform.position + Vector3.up * 1.40f + aim.forward * 0.55f + aim.right * 0.14f;
            SetTetherVisualActive(true, handStart, curTargetPos);

            // Network sync at ~20 Hz
            _netSyncAccum += dt;
            if (_netSyncAccum >= 0.05f)
            {
                _netSyncAccum = 0f;
                if (_heldKind == TelekinesisTargetKind.PhysicalProp && _heldProp != null && _heldProp.Body != null)
                {
                    var rb = _heldProp.Body;
                    OnNetSyncProp?.Invoke(_heldProp.PropId, rb.position, rb.rotation, rb.linearVelocity, rb.angularVelocity);
                }
                else if (_heldKind == TelekinesisTargetKind.LivingPlayer && _heldPlayer != null)
                {
                    OnNetSteerPlayer?.Invoke(_heldPlayer.OwnerClientId, desiredHoldPos);
                }
                else if (_heldKind == TelekinesisTargetKind.RagdollCorpse && _heldCorpse != null)
                {
                    OnNetSteerCorpse?.Invoke(_heldCorpse.OwnerClientId, desiredHoldPos);
                }
            }
        }

        private void FixedUpdate()
        {
            if (!_isHolding) return;

            if (_heldKind == TelekinesisTargetKind.PhysicalProp && _heldProp != null)
            {
                _heldProp.SteerTelekinesisHold(_lastSafeHoldPos, _spinAxis, 2.4f);
            }
            else if (_heldKind == TelekinesisTargetKind.RagdollCorpse && _heldCorpse != null)
            {
                _heldCorpse.SteerTelekinesisHold(_lastSafeHoldPos, _spinAxis, 2.8f);
            }
        }

        private void LaunchHeldTargetAtSelf(SpellDefinition spell)
        {
            if (!_isHolding || _heldKind == TelekinesisTargetKind.LivingPlayer) return;

            Transform aim = GetAimTransform();
            Vector3 selfChest = _selfTarget != null
                ? (_selfTarget.CenterPosition + Vector3.up * 0.22f)
                : (transform.position + Vector3.up * 1.25f);

            switch (_heldKind)
            {
                case TelekinesisTargetKind.PhysicalProp:
                    if (_heldProp != null)
                    {
                        Vector3 propPos = _heldProp.Body != null ? _heldProp.Body.position : _heldProp.transform.position;
                        Vector3 toSelf = selfChest - _heldProp.CenterPosition;
                        Vector3 launchDir = toSelf.sqrMagnitude > 0.0025f ? toSelf.normalized : -aim.forward;

                        _heldProp.LaunchTelekinesis(launchDir, _selfTarget, LocalOwnerClientId, syncPos: null, allowSelfHit: true);
                        OnNetLaunchProp?.Invoke(_heldProp.PropId, propPos, launchDir, true);

                        SpellVfxHelper.SpawnBurst(_heldProp.CenterPosition, new Color(0.88f, 0.35f, 1.0f), 0.85f, 0.28f);
                        if (spell != null && spell.lmbHitSfx != null)
                        {
                            SpellAudioPlayer.PlayAt(spell.lmbHitSfx, _heldProp.CenterPosition, spell.sfxVolume);
                        }
                        if (_movement != null) _movement.ApplyAimKick(2.2f, 0f);
                        OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.CounterBreak);
                    }
                    break;

                case TelekinesisTargetKind.RagdollCorpse:
                    if (_heldCorpse != null)
                    {
                        Vector3 corpsePos = _heldCorpse.CenterPosition;
                        Vector3 toSelf = selfChest - corpsePos;
                        Vector3 launchDir = toSelf.sqrMagnitude > 0.0025f ? toSelf.normalized : -aim.forward;

                        _heldCorpse.LaunchTelekinesis(launchDir, _selfTarget, LocalOwnerClientId, syncPos: null, allowSelfHit: true);
                        OnNetLaunchCorpse?.Invoke(_heldCorpse.OwnerClientId, corpsePos, launchDir, true);

                        SpellVfxHelper.SpawnBurst(corpsePos, new Color(0.88f, 0.35f, 1.0f), 0.85f, 0.28f);
                        if (spell != null && spell.lmbHitSfx != null)
                        {
                            SpellAudioPlayer.PlayAt(spell.lmbHitSfx, corpsePos, spell.sfxVolume);
                        }
                        if (_movement != null) _movement.ApplyAimKick(2.0f, 0f);
                        OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.CounterBreak);
                    }
                    break;
            }

            ClearHoldState();
        }

        private void ReleaseOrLaunchHeldTarget(SpellDefinition spell)
        {
            if (!_isHolding) return;

            Transform aim = GetAimTransform();
            Vector3 forwardDir = aim.forward.normalized;

            switch (_heldKind)
            {
                case TelekinesisTargetKind.PhysicalProp:
                    if (_heldProp != null)
                    {
                        Vector3 propPos = _heldProp.Body != null ? _heldProp.Body.position : _heldProp.transform.position;
                        _heldProp.LaunchTelekinesis(forwardDir, _selfTarget, LocalOwnerClientId, syncPos: null, allowSelfHit: false);
                        OnNetLaunchProp?.Invoke(_heldProp.PropId, propPos, forwardDir, false);

                        SpellVfxHelper.SpawnBurst(_heldProp.CenterPosition, new Color(0.55f, 0.88f, 1.0f), 0.95f, 0.30f);
                        if (spell != null && spell.lmbHitSfx != null)
                        {
                            SpellAudioPlayer.PlayAt(spell.lmbHitSfx, _heldProp.CenterPosition, spell.sfxVolume);
                        }
                        if (_movement != null) _movement.ApplyAimKick(-1.6f, 0f);
                        OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.ThrowLaunch);
                    }
                    break;

                case TelekinesisTargetKind.RagdollCorpse:
                    if (_heldCorpse != null)
                    {
                        Vector3 corpsePos = _heldCorpse.CenterPosition;
                        _heldCorpse.LaunchTelekinesis(forwardDir, _selfTarget, LocalOwnerClientId, syncPos: null, allowSelfHit: false);
                        OnNetLaunchCorpse?.Invoke(_heldCorpse.OwnerClientId, corpsePos, forwardDir, false);

                        SpellVfxHelper.SpawnBurst(corpsePos, new Color(0.55f, 0.88f, 1.0f), 0.85f, 0.28f);
                        if (spell != null && spell.lmbHitSfx != null)
                        {
                            SpellAudioPlayer.PlayAt(spell.lmbHitSfx, corpsePos, spell.sfxVolume);
                        }
                        if (_movement != null) _movement.ApplyAimKick(-1.4f, 0f);
                        OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.ThrowLaunch);
                    }
                    break;

                case TelekinesisTargetKind.LivingPlayer:
                    // SPECIFICATION: Living player is NOT launched — released gently right in place!
                    if (_heldPlayer != null)
                    {
                        var victimMv = _heldPlayer.GetComponent<MageMovementController>();
                        if (victimMv != null && victimMv.enabled)
                        {
                            victimMv.SetTelekinesisHeld(false, ulong.MaxValue, _heldPlayer.transform.position);
                        }
                        OnNetReleasePlayer?.Invoke(_heldPlayer.OwnerClientId);
                        SpellVfxHelper.SpawnBurst(_heldPlayer.CenterPosition, new Color(0.65f, 0.55f, 1.0f), 0.7f, 0.25f);
                        OnTelekinesisAnim?.Invoke(TelekinesisAnimAction.ReleasePlayer);
                    }
                    break;
            }

            ClearHoldState();
        }

        public void ForceDropWithoutLaunch()
        {
            if (!_isHolding) return;

            switch (_heldKind)
            {
                case TelekinesisTargetKind.PhysicalProp:
                    if (_heldProp != null)
                    {
                        _heldProp.ReleaseTelekinesisDrop();
                        OnNetDropProp?.Invoke(_heldProp.PropId);
                    }
                    break;

                case TelekinesisTargetKind.LivingPlayer:
                    if (_heldPlayer != null)
                    {
                        var victimMv = _heldPlayer.GetComponent<MageMovementController>();
                        if (victimMv != null && victimMv.enabled)
                        {
                            victimMv.SetTelekinesisHeld(false, ulong.MaxValue, _heldPlayer.transform.position);
                        }
                        OnNetReleasePlayer?.Invoke(_heldPlayer.OwnerClientId);
                    }
                    break;

                case TelekinesisTargetKind.RagdollCorpse:
                    if (_heldCorpse != null)
                    {
                        _heldCorpse.ReleaseTelekinesisDrop();
                        OnNetDropCorpse?.Invoke(_heldCorpse.OwnerClientId);
                    }
                    break;
            }

            ClearHoldState();
        }

        private void ClearHoldState()
        {
            _isHolding = false;
            _heldKind = TelekinesisTargetKind.None;
            _heldProp = null;
            _heldPlayer = null;
            _heldCorpse = null;
            _holdElapsed = 0f;
            _losBlockedTimer = 0f;
            _highlighter.Clear();
            SetTetherVisualActive(false, Vector3.zero, Vector3.zero);
        }

        // =========================================================================
        // TARGET DISCOVERY & STRICT LINE-OF-SIGHT CHECK (15m RADIUS)
        // =========================================================================
        private void FindBestAimTarget(
            out TelekinesisTargetKind bestKind,
            out PhysicalProp bestProp,
            out CombatTarget bestPlayer,
            out MageRagdollCorpse bestCorpse)
        {
            bestKind = TelekinesisTargetKind.None;
            bestProp = null;
            bestPlayer = null;
            bestCorpse = null;

            Transform aim = GetAimTransform();
            Vector3 eyePos = aim.position;
            Vector3 aimFwd = aim.forward;
            float bestScore = float.MaxValue;

            // 1) Physical Props
            var props = PhysicalProp.AllProps;
            for (int i = 0; i < props.Count; i++)
            {
                var p = props[i];
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                Vector3 center = p.CenterPosition;
                if (!EvaluateCandidate(eyePos, aimFwd, center, p.gameObject, out float score)) continue;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestKind = TelekinesisTargetKind.PhysicalProp;
                    bestProp = p;
                    bestPlayer = null;
                    bestCorpse = null;
                }
            }

            // 2) Living Players (CombatTarget with IsPlayer, alive, not self)
            var targets = FindObjectsByType<CombatTarget>(FindObjectsInactive.Exclude);
            for (int i = 0; i < targets.Length; i++)
            {
                var t = targets[i];
                if (t == null || t == _selfTarget || !t.IsPlayer || !t.gameObject.activeInHierarchy) continue;
                if (t.Model != null && t.Model.CurrentHp <= 0f) continue;

                // Skip dead networked players
                var cc = t.GetComponent<CharacterController>();
                if (cc != null && !cc.enabled) continue;

                Vector3 center = t.CenterPosition;
                if (!EvaluateCandidate(eyePos, aimFwd, center, t.gameObject, out float score)) continue;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestKind = TelekinesisTargetKind.LivingPlayer;
                    bestProp = null;
                    bestPlayer = t;
                    bestCorpse = null;
                }
            }

            // 3) Dead Ragdoll Corpses
            var corpses = MageRagdollCorpse.AllCorpses;
            for (int i = 0; i < corpses.Count; i++)
            {
                var c = corpses[i];
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                Vector3 center = c.CenterPosition;
                if (!EvaluateCandidate(eyePos, aimFwd, center, c.gameObject, out float score)) continue;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestKind = TelekinesisTargetKind.RagdollCorpse;
                    bestProp = null;
                    bestPlayer = null;
                    bestCorpse = c;
                }
            }
        }

        private bool EvaluateCandidate(Vector3 eyePos, Vector3 aimFwd, Vector3 candidateCenter, GameObject candidateRoot, out float score)
        {
            score = float.MaxValue;
            Vector3 toTarget = candidateCenter - eyePos;
            float dist = toTarget.magnitude;
            if (dist < 0.65f || dist > MaxGrabRange) return false;

            float angle = Vector3.Angle(aimFwd, toTarget / dist);
            if (angle > AimConeMaxAngleDeg) return false;

            if (!HasClearLineOfSight(eyePos, candidateCenter, candidateRoot)) return false;

            // Prioritize closest to crosshair center, with small distance tie-breaker
            score = angle + dist * 0.14f;
            return true;
        }

        private bool HasClearLineOfSight(Vector3 eyePos, Vector3 targetPoint, GameObject targetRoot)
        {
            Vector3 delta = targetPoint - eyePos;
            float dist = delta.magnitude;
            if (dist <= 0.25f) return true;

            RaycastHit[] hits = Physics.RaycastAll(eyePos, delta / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return true;

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider == null) continue;
                Transform ht = h.collider.transform;
                // Ignore self
                if (ht.IsChildOf(transform)) continue;
                // Reached target cleanly!
                if (targetRoot != null && ht.IsChildOf(targetRoot.transform)) return true;
                // Blocked by a wall, pillar, floor, closed door, or invisible boundary!
                return false;
            }
            return true;
        }

        // =========================================================================
        // COLLISION-SAFE & BOUNDS-CLAMPED HOLD POSITION COMPUTATION
        // =========================================================================
        private Vector3 ComputeSafeHoldPosition(float targetRadius, bool isLivingPlayer, Vector3 fallbackCurrentPos)
        {
            Transform aim = GetAimTransform();
            Vector3 origin = aim.position;
            Vector3 dir = aim.forward.normalized;

            float desiredDist = isLivingPlayer ? HoldDistancePlayer : Mathf.Max(HoldDistanceProp, targetRadius + 2.25f);
            float probeRadius = isLivingPlayer ? 0.44f : Mathf.Clamp(targetRadius * 0.78f, 0.24f, 0.95f);
            float safeDist = desiredDist;

            GameObject targetRoot = GetCandidateRoot(_heldKind, _heldProp, _heldPlayer, _heldCorpse);
            RaycastHit[] hits = Physics.SphereCastAll(origin, probeRadius, dir, desiredDist + 0.35f, ~0, QueryTriggerInteraction.Ignore);
            if (hits != null && hits.Length > 0)
            {
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var h in hits)
                {
                    if (h.collider == null) continue;
                    Transform ht = h.collider.transform;
                    if (ht.IsChildOf(transform)) continue;
                    if (targetRoot != null && ht.IsChildOf(targetRoot.transform)) continue;
                    // Ignore tiny loose small props when sweeping for a living player
                    if (isLivingPlayer && h.collider.GetComponentInParent<PhysicalProp>() != null) continue;

                    safeDist = Mathf.Max(1.35f, h.distance - probeRadius - 0.16f);
                    break;
                }
            }

            Vector3 candidate = origin + dir * safeDist;
            if (isLivingPlayer)
            {
                // Offset down so player's center (~foot + 1.0m) aligns with hold point -> foot position = candidate - 1.0m
                candidate.y -= 0.92f;
            }

            // Clamp strictly inside playable map bounds (horizontal walls, floor & ceiling)
            var mapBounds = MapPlayableBounds.Instance;
            if (mapBounds != null)
            {
                float margin = isLivingPlayer ? 0.85f : Mathf.Clamp(targetRadius + 0.35f, 0.55f, 1.4f);
                float minAboveFloor = isLivingPlayer ? 0.45f : Mathf.Max(0.45f, targetRadius + 0.20f);
                candidate = mapBounds.ClampInsideBounds(candidate, margin, minAboveFloor, 9.5f);
            }

            // Final anti-clip capsule overlap check for living players: never force a player inside any solid collider!
            if (isLivingPlayer)
            {
                if (!IsCapsuleClearForPlayer(candidate, targetRoot))
                {
                    // Try stepping back toward caster along ray to find closest clear spot
                    bool foundClear = false;
                    for (float d = safeDist - 0.35f; d >= 1.35f; d -= 0.35f)
                    {
                        Vector3 test = origin + dir * d;
                        test.y -= 0.92f;
                        if (mapBounds != null) test = mapBounds.ClampInsideBounds(test, 0.85f, 0.45f, 9.5f);
                        if (IsCapsuleClearForPlayer(test, targetRoot))
                        {
                            candidate = test;
                            foundClear = true;
                            break;
                        }
                    }
                    if (!foundClear)
                    {
                        candidate = fallbackCurrentPos - Vector3.up * 0.92f;
                        if (mapBounds != null) candidate = mapBounds.ClampInsideBounds(candidate, 0.85f, 0.35f, 9.5f);
                    }
                }
            }

            return candidate;
        }

        private bool IsCapsuleClearForPlayer(Vector3 footPos, GameObject targetRoot)
        {
            const float radius = 0.42f;
            Vector3 p1 = footPos + Vector3.up * radius;
            Vector3 p2 = footPos + Vector3.up * (1.95f - radius);
            Collider[] cols = Physics.OverlapCapsule(p1, p2, radius, ~0, QueryTriggerInteraction.Ignore);
            foreach (var c in cols)
            {
                if (c == null) continue;
                Transform ct = c.transform;
                if (ct.IsChildOf(transform)) continue;
                if (targetRoot != null && ct.IsChildOf(targetRoot.transform)) continue;
                if (c.GetComponentInParent<PhysicalProp>() != null) continue;
                return false;
            }
            return true;
        }

        private bool IsHeldTargetStillValid()
        {
            switch (_heldKind)
            {
                case TelekinesisTargetKind.PhysicalProp:
                    return _heldProp != null && _heldProp.gameObject.activeInHierarchy;
                case TelekinesisTargetKind.LivingPlayer:
                    if (_heldPlayer == null || !_heldPlayer.gameObject.activeInHierarchy) return false;
                    if (_heldPlayer.Model != null && _heldPlayer.Model.CurrentHp <= 0f) return false;
                    var cc = _heldPlayer.GetComponent<CharacterController>();
                    return cc == null || cc.enabled;
                case TelekinesisTargetKind.RagdollCorpse:
                    return _heldCorpse != null && _heldCorpse.gameObject.activeInHierarchy;
                default:
                    return false;
            }
        }

        private Vector3 GetHeldTargetWorldCenter()
        {
            switch (_heldKind)
            {
                case TelekinesisTargetKind.PhysicalProp:
                    return _heldProp != null ? _heldProp.CenterPosition : transform.position + transform.forward * 3f;
                case TelekinesisTargetKind.LivingPlayer:
                    return _heldPlayer != null ? _heldPlayer.CenterPosition : transform.position + transform.forward * 3f;
                case TelekinesisTargetKind.RagdollCorpse:
                    return _heldCorpse != null ? _heldCorpse.CenterPosition : transform.position + transform.forward * 3f;
                default:
                    return transform.position + transform.forward * 3f;
            }
        }

        private float GetHeldTargetRadius()
        {
            switch (_heldKind)
            {
                case TelekinesisTargetKind.PhysicalProp:
                    return _heldProp != null ? _heldProp.BoundingRadius : 0.5f;
                case TelekinesisTargetKind.LivingPlayer:
                    return 0.55f;
                case TelekinesisTargetKind.RagdollCorpse:
                    return 0.65f;
                default:
                    return 0.5f;
            }
        }

        private static GameObject GetCandidateRoot(TelekinesisTargetKind kind, PhysicalProp prop, CombatTarget player, MageRagdollCorpse corpse)
        {
            switch (kind)
            {
                case TelekinesisTargetKind.PhysicalProp: return prop != null ? prop.gameObject : null;
                case TelekinesisTargetKind.LivingPlayer: return player != null ? player.gameObject : null;
                case TelekinesisTargetKind.RagdollCorpse: return corpse != null ? corpse.gameObject : null;
                default: return null;
            }
        }

        private void ClearAimCandidate()
        {
            _aimKind = TelekinesisTargetKind.None;
            _aimProp = null;
            _aimPlayer = null;
            _aimCorpse = null;
        }

        private Transform GetAimTransform()
        {
            if (_movement != null && _movement.PlayerCamera != null) return _movement.PlayerCamera.transform;
            return transform;
        }

        // =========================================================================
        // TELEKINETIC PSYCHIC TETHER BEAM & LEVITATION RING VFX
        // =========================================================================
        private void SetTetherVisualActive(bool active, Vector3 startPos, Vector3 endPos)
        {
            if (!active)
            {
                if (_tetherBeam != null && _tetherBeam.enabled) _tetherBeam.enabled = false;
                if (_holdAuraRing != null && _holdAuraRing.activeSelf) _holdAuraRing.SetActive(false);
                return;
            }

            EnsureTetherVisuals();
            _tetherBeam.enabled = true;
            const int segs = 14;
            if (_tetherBeam.positionCount != segs + 1) _tetherBeam.positionCount = segs + 1;

            Vector3 dir = endPos - startPos;
            Vector3 perpA = Vector3.Cross(dir.normalized, Vector3.up);
            if (perpA.sqrMagnitude < 0.01f) perpA = Vector3.right;
            perpA.Normalize();
            Vector3 perpB = Vector3.Cross(dir.normalized, perpA).normalized;

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                Vector3 p = Vector3.Lerp(startPos, endPos, t);
                float env = Mathf.Sin(t * Mathf.PI);
                float phase = Time.time * 9.5f - t * 8.5f;
                p += (perpA * Mathf.Sin(phase) + perpB * Mathf.Cos(phase)) * (0.09f * env);
                _tetherBeam.SetPosition(i, p);
            }

            if (_holdAuraRing != null)
            {
                _holdAuraRing.SetActive(true);
                _holdAuraRing.transform.position = endPos;
                _holdAuraRing.transform.Rotate(Vector3.up, 260f * Time.deltaTime, Space.World);
            }
        }

        private void EnsureTetherVisuals()
        {
            if (_tetherBeam == null)
            {
                var beamGo = new GameObject("Telekinesis_TetherBeam");
                _tetherBeam = beamGo.AddComponent<LineRenderer>();
                _tetherBeam.useWorldSpace = true;
                _tetherBeam.startWidth = 0.065f;
                _tetherBeam.endWidth = 0.14f;
                _tetherBeam.sharedMaterial = SpellVfxHelper.GetColorMaterial(new Color(0.62f, 0.48f, 1.0f), true);
                _tetherBeam.startColor = new Color(0.45f, 0.92f, 1.0f, 0.9f);
                _tetherBeam.endColor = new Color(0.78f, 0.35f, 1.0f, 0.9f);
            }

            if (_holdAuraRing == null)
            {
                _holdAuraRing = new GameObject("Telekinesis_HoldAura");
                SpellVfxHelper.SpawnTrailParticles(_holdAuraRing, new Color(0.65f, 0.42f, 1.0f), 0.24f, 28f);
            }
        }
    }
}
