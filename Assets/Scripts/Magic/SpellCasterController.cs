using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using MageArena.Combat;
using MageArena.Movement;

namespace MageArena.Magic
{
    public class SpellCasterController : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private SpellDatabase spellDatabase;
        [SerializeField] private MageMovementController movement;
        [SerializeField] private CombatTarget selfTarget;
        [SerializeField] private Transform castOrigin;
        [SerializeField] private MageArena.Visuals.MageVisualSync visualSync;

        private readonly ElementalComboBuffer _comboBuffer = new ElementalComboBuffer();
        private readonly SpellChargeSystem _charges = new SpellChargeSystem();
        private CombatMode _currentMode = CombatMode.Melee;
        private float _meleeCooldownTimer;
        private int _meleeComboStep;
        private float _meleeComboResetTimer;

        // Channeled 13 (Steam) state (local + networked remote)
        private bool _isChannelingSteam;
        private bool _isRemoteSteamActive;
        private bool _remoteSteamSimulatesDamage;
        private Vector3 _remoteSteamOrigin;
        private Vector3 _remoteSteamDir;
        private float _steamNetSyncAccum;
        private SpellDefinition _activeSteamSpell;
        private float _steamTickAccum;
        private GameObject _steamVisualCone;
        private AudioSource _steamLoopAudio;

        // Telekinesis (113) controller
        private TelekinesisController _telekinesis;
        private SpellDefinition _activeTelekinesisSpell;

        public CombatMode CurrentMode => _currentMode;
        public ElementalComboBuffer ComboBuffer => _comboBuffer;
        public SpellChargeSystem Charges => _charges;
        public SpellDatabase Database => spellDatabase;
        public CombatTarget SelfTarget => selfTarget;
        public TelekinesisController Telekinesis => _telekinesis;
        public bool IsChannelingSteam => _isChannelingSteam;
        public bool IsHoldingTelekinesis => _telekinesis != null && _telekinesis.IsHolding;
        public bool IsCarryingFlag { get; set; }
        public bool IsDjing { get; set; }

        public event Action<ElementType> OnElementAdded;
        public event Action<SpellDefinition, bool> OnSpellCast;
        public event Action<string, bool, Vector3, Vector3> OnNetworkSpellCast;
        public event Action<Vector3, Vector3, byte> OnNetworkMeleeAttack;
        public event Action<bool, Vector3, Vector3> OnNetworkSteamChannelChanged;
        public event Action OnMeleeAttack;
        public event Action OnComboCleared;
        public event Action OnOutOfCharges;
        public bool AcceptLocalInput { get; set; } = true;
        public bool IsCombatBlocked =>
            IsCarryingFlag ||
            IsDjing ||
            (movement != null && (movement.IsMantling || movement.IsStunned || movement.IsTelekinesisSelfLevitating || movement.IsMatchCountdownLocked || movement.IsDjing)) ||
            (selfTarget != null && selfTarget.Model != null && selfTarget.Model.IsStunned);

        public void ResetCharges()
        {
            _charges.ResetAll();
        }

        public SpellDefinition CurrentPreparedSpell =>
            spellDatabase != null && _comboBuffer.HasCombo
                ? spellDatabase.GetSpell(_comboBuffer.GetCanonicalCode())
                : null;

        private void Awake()
        {
            if (movement == null) movement = GetComponent<MageMovementController>();
            if (selfTarget == null) selfTarget = GetComponent<CombatTarget>();
            if (visualSync == null) visualSync = GetComponentInChildren<MageArena.Visuals.MageVisualSync>();
            if (castOrigin == null && movement != null && movement.PlayerCamera != null)
            {
                castOrigin = movement.PlayerCamera.transform;
            }
            if (spellDatabase != null && selfTarget != null && selfTarget.MatrixConfig == null)
            {
                selfTarget.SetConfig(spellDatabase.matrixConfig);
            }
            if (spellDatabase != null && spellDatabase.matrixConfig != null)
            {
                SpellVfxHelper.SetParticleMaterial(spellDatabase.matrixConfig.softParticleMaterial);
            }

            _telekinesis = GetComponent<TelekinesisController>();
            if (_telekinesis == null) _telekinesis = gameObject.AddComponent<TelekinesisController>();
            _telekinesis.Initialize(this, movement, selfTarget, visualSync);
        }

        private void OnDestroy()
        {
            if (_steamVisualCone != null)
            {
                Destroy(_steamVisualCone);
                _steamVisualCone = null;
            }
        }

        private void Update()
        {
            _charges.Tick(Time.deltaTime);

            if (_meleeCooldownTimer > 0f)
            {
                _meleeCooldownTimer -= Time.deltaTime;
            }
            if (_meleeComboResetTimer > 0f)
            {
                _meleeComboResetTimer -= Time.deltaTime;
                if (_meleeComboResetTimer <= 0f) _meleeComboStep = 0;
            }

            // Drive remote networked Steam 13 VFX/SFX (and Server-authoritative damage ticks for non-host casters!)
            if (_isRemoteSteamActive)
            {
                UpdateRemoteSteamChannel(Time.deltaTime);
            }

            if (!AcceptLocalInput)
            {
                if (_isChannelingSteam) StopSteamChannel(true);
                if (_telekinesis != null)
                {
                    if (_telekinesis.IsHolding) { _telekinesis.ForceDropWithoutLaunch(); _comboBuffer.Clear(); }
                    _telekinesis.TickAimHighlight(false);
                }
                return;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            // Block casting & melee attacks during Mantle, Stun, 113 RMB Self-Levitation, or Match Countdown
            if (IsCombatBlocked)
            {
                if (_isChannelingSteam) StopSteamChannel(true);
                if (_telekinesis != null)
                {
                    if (_telekinesis.IsHolding) { _telekinesis.ForceDropWithoutLaunch(); _comboBuffer.Clear(); }
                    _telekinesis.TickAimHighlight(false);
                }
                return;
            }

            // Don't accept combat inputs when cursor is unlocked (paused / UI)
            if (movement != null && !movement.IsCursorLocked)
            {
                if (_isChannelingSteam) StopSteamChannel(true);
                if (_telekinesis != null)
                {
                    if (_telekinesis.IsHolding) { _telekinesis.ForceDropWithoutLaunch(); _comboBuffer.Clear(); }
                    _telekinesis.TickAimHighlight(false);
                }
                return;
            }

            // Q toggles Magic / Melee mode
            if (kb.qKey.wasPressedThisFrame)
            {
                StopSteamChannel(true);
                if (_telekinesis != null && _telekinesis.IsHolding)
                {
                    _telekinesis.ForceDropWithoutLaunch();
                    _comboBuffer.Clear();
                }
                _currentMode = _currentMode == CombatMode.Magic ? CombatMode.Melee : CombatMode.Magic;
            }

            // R clears current elemental combo
            if (kb.rKey.wasPressedThisFrame && _currentMode == CombatMode.Magic)
            {
                StopSteamChannel(false);
                if (_telekinesis != null && _telekinesis.IsHolding) _telekinesis.ForceDropWithoutLaunch();
                _comboBuffer.Clear();
                OnComboCleared?.Invoke();
            }

            if (_currentMode == CombatMode.Melee)
            {
                if (_telekinesis != null) _telekinesis.TickAimHighlight(false);
                if (mouse.leftButton.wasPressedThisFrame && _meleeCooldownTimer <= 0f)
                {
                    PerformMeleePunch();
                }
                return;
            }

            // Active Telekinesis (113) hold while holding LMB (press RMB to slam held prop/corpse straight into self!)
            if (_telekinesis != null && _telekinesis.IsHolding)
            {
                _telekinesis.TickActiveHold(Time.deltaTime, mouse.leftButton.isPressed, mouse.rightButton.wasPressedThisFrame, _activeTelekinesisSpell);
                if (!_telekinesis.IsHolding)
                {
                    _activeTelekinesisSpell = null;
                    _comboBuffer.Clear();
                }
                return;
            }

            // Magic Mode: 1 = Water, 2 = Storm, 3 = Flame (Invoker FIFO 3 slots)
            if (!_isChannelingSteam)
            {
                if (kb.digit1Key.wasPressedThisFrame) { _comboBuffer.AddElement(ElementType.Water); OnElementAdded?.Invoke(ElementType.Water); }
                if (kb.digit2Key.wasPressedThisFrame) { _comboBuffer.AddElement(ElementType.Storm); OnElementAdded?.Invoke(ElementType.Storm); }
                if (kb.digit3Key.wasPressedThisFrame) { _comboBuffer.AddElement(ElementType.Flame); OnElementAdded?.Invoke(ElementType.Flame); }
            }

            // Update glowing magical outline on nearest LOS target within 15m when combo 113 is prepared!
            var preparedNow = CurrentPreparedSpell;
            bool is113Prepared = preparedNow != null && (preparedNow.comboCode == "113" || preparedNow.lmbBehavior == SpellLmbBehavior.BoilingWater);
            if (_telekinesis != null)
            {
                _telekinesis.TickAimHighlight(is113Prepared && !_isChannelingSteam);
            }

            // Active channeled Steam (13) while holding LMB
            if (_isChannelingSteam)
            {
                if (mouse.leftButton.isPressed)
                {
                    UpdateSteamChannel(Time.deltaTime);
                }
                else
                {
                    StopSteamChannel(true);
                }
                return;
            }

            // LMB — Attack / Targeted Heal / Telekinesis Grab (consumes 1 spell charge!)
            if (mouse.leftButton.wasPressedThisFrame && _comboBuffer.HasCombo)
            {
                var spell = CurrentPreparedSpell;
                if (spell != null)
                {
                    int elementCount = Mathf.Clamp(_comboBuffer.Count, 1, 3);
                    if (spell.comboCode == "113" || spell.lmbBehavior == SpellLmbBehavior.BoilingWater)
                    {
                        if (_charges.AvailableCharges <= 0)
                        {
                            OnOutOfCharges?.Invoke();
                        }
                        else if (_telekinesis != null && _telekinesis.TryHandleLmbPressed(spell))
                        {
                            _charges.TryConsumeCharge(elementCount);
                            _activeTelekinesisSpell = spell;
                            MageArena.World.RavenFlockManager.Instance?.AlertArea(transform.position, 14f);
                            // If Counter-Break (not holding), clear combo immediately; if holding, clears on release
                            if (!_telekinesis.IsHolding)
                            {
                                _activeTelekinesisSpell = null;
                                _comboBuffer.Clear();
                            }
                        }
                    }
                    else if (!_charges.TryConsumeCharge(elementCount))
                    {
                        OnOutOfCharges?.Invoke();
                    }
                    else if (spell.lmbIsChanneled && spell.lmbBehavior == SpellLmbBehavior.SteamStream)
                    {
                        StartSteamChannel(spell);
                        Vector3 stOrig = GetMuzzleOrigin();
                        Vector3 stDir = GetAimDirectionFromMuzzle(stOrig, spell.lmbRange);
                        OnNetworkSteamChannelChanged?.Invoke(true, stOrig, stDir);
                        _steamNetSyncAccum = 0f;
                        OnSpellCast?.Invoke(spell, false);
                        MageArena.World.RavenFlockManager.Instance?.AlertArea(transform.position, 16f);
                    }
                    else
                    {
                        CastLmbSpell(spell);
                        OnSpellCast?.Invoke(spell, false);
                        MageArena.World.RavenFlockManager.Instance?.AlertArea(transform.position, 18f);
                        _comboBuffer.Clear();
                    }
                }
            }
            // RMB — Self cast / Telekinesis Self-Levitation / Counter-Break (consumes 1 spell charge!)
            else if (mouse.rightButton.wasPressedThisFrame && _comboBuffer.HasCombo)
            {
                var spell = CurrentPreparedSpell;
                if (spell != null)
                {
                    int elementCount = Mathf.Clamp(_comboBuffer.Count, 1, 3);
                    if (!_charges.TryConsumeCharge(elementCount))
                    {
                        OnOutOfCharges?.Invoke();
                    }
                    else if (spell.comboCode == "113" || spell.rmbBehavior == SpellRmbBehavior.SelfGeyserLaunch)
                    {
                        if (_telekinesis != null) _telekinesis.TryHandleRmbPressed(spell);
                        MageArena.World.RavenFlockManager.Instance?.AlertArea(transform.position, 12f);
                        _comboBuffer.Clear();
                    }
                    else
                    {
                        OnNetworkSpellCast?.Invoke(spell.comboCode, true, transform.position + Vector3.up, transform.forward);
                        CastRmbSpell(spell);
                        OnSpellCast?.Invoke(spell, true);
                        MageArena.World.RavenFlockManager.Instance?.AlertArea(transform.position, 12f);
                        _comboBuffer.Clear();
                    }
                }
            }
        }

        private void PerformMeleePunch()
        {
            var cfg = spellDatabase != null ? spellDatabase.matrixConfig : null;
            float range = cfg != null ? cfg.meleeRange : 2.4f;
            float cd = cfg != null ? cfg.meleeCooldown : 0.45f;
            _meleeCooldownTimer = cd;

            byte combo = (byte)(_meleeComboStep % 4);
            _meleeComboStep = (_meleeComboStep + 1) % 4;
            _meleeComboResetTimer = 1.35f;

            Vector3 origin = GetMuzzleOrigin();
            Vector3 dir = GetAimDirectionFromMuzzle(origin, range + 4f);
            OnNetworkMeleeAttack?.Invoke(origin, dir, combo);
            ExecuteMeleeInternal(origin, dir, isLocal: true, comboStep: combo);
        }

        public void ExecuteRemoteMelee(Vector3 origin, Vector3 dir, byte comboStep = 0)
        {
            ExecuteMeleeInternal(origin, dir, isLocal: false, comboStep: comboStep);
        }

        private void ExecuteMeleeInternal(Vector3 origin, Vector3 dir, bool isLocal, byte comboStep)
        {
            var cfg = spellDatabase != null ? spellDatabase.matrixConfig : null;
            float dmg = cfg != null ? cfg.meleeDamage : 20f;
            float range = cfg != null ? cfg.meleeRange : 2.4f;

            if (isLocal && movement != null) movement.ApplyAimKick(-1.2f, comboStep % 2 == 0 ? 0.8f : -0.8f);
            if (visualSync != null) visualSync.TriggerMelee(comboStep);
            if (isLocal) OnMeleeAttack?.Invoke();
            if (cfg != null && cfg.meleeSwingSfx != null)
            {
                SpellAudioPlayer.PlayAt(cfg.meleeSwingSfx, origin, cfg.meleeSfxVolume * 0.7f, 0.92f, 1.12f);
            }

            if (SphereCastIgnoringOwner(origin, 0.35f, dir, range, out RaycastHit hit))
            {
                var target = hit.collider.GetComponentInParent<CombatTarget>();
                if (target != null && target != selfTarget)
                {
                    if (selfTarget != null) target.LastAttackerClientId = selfTarget.OwnerClientId;
                    target.RecordDeathImpulse(dir.normalized * 13.5f + Vector3.up * 6.5f, UnityEngine.Random.onUnitSphere * 11f);
                    Color color = cfg != null ? cfg.meleeColor : Color.white;
                    target.Model.DealDamage(dmg, false, cfg, color, "MELEE");
                    SpawnMeleeHitVfx(hit.point, hit.normal, isTarget: true, color, cfg);
                    if (cfg != null && cfg.meleeHitSfx != null)
                    {
                        SpellAudioPlayer.PlayAt(cfg.meleeHitSfx, hit.point, cfg.meleeSfxVolume);
                    }
                }
                else
                {
                    var prop = hit.collider.GetComponentInParent<MageArena.World.PhysicalProp>();
                    if (prop != null)
                    {
                        prop.ApplyMeleePunch(hit.point, dir);
                        if (cfg != null && cfg.meleeHitSfx != null)
                        {
                            SpellAudioPlayer.PlayAt(cfg.meleeHitSfx, hit.point, cfg.meleeSfxVolume * 0.85f);
                        }
                    }
                    SpawnMeleeHitVfx(hit.point, hit.normal, isTarget: false, Color.gray, cfg);
                }
                MageArena.Visuals.MageRagdollCorpse.ApplyDirectionalImpulseToCorpses(hit.point, 1.6f, dir.normalized * 14f + Vector3.up * 6.5f, 12f);
            }
        }

        private static void SpawnMeleeHitVfx(Vector3 pos, Vector3 normal, bool isTarget, Color fallbackColor, ElementMatrixConfig cfg)
        {
            string resPath = isTarget ? "VFX/Spells/VFX_Melee_HitFlesh" : "VFX/Spells/VFX_Melee_HitSurface";
            var prefab = Resources.Load<GameObject>(resPath);
            if (prefab != null)
            {
                Quaternion rot = normal.sqrMagnitude > 0.01f ? Quaternion.LookRotation(normal) : Quaternion.identity;
                var inst = UnityEngine.Object.Instantiate(prefab, pos + normal * 0.03f, rot);
                UnityEngine.Object.Destroy(inst, 1.2f);
                return;
            }
            SpellVfxHelper.SpawnBurst(pos, fallbackColor, isTarget ? 0.35f : 0.22f, 0.18f, cfg);
        }

        public void ExecuteRemoteSpell(string canonicalCode, bool isSelfCast, Vector3 origin, Vector3 dir)
        {
            if (spellDatabase == null || string.IsNullOrEmpty(canonicalCode)) return;
            var spell = spellDatabase.GetSpell(canonicalCode);
            if (spell == null) return;
            if (isSelfCast) CastRmbSpell(spell);
            else CastLmbSpellInternal(spell, origin, dir);
        }

        private void CastLmbSpell(SpellDefinition spell)
        {
            Vector3 origin = GetMuzzleOrigin();
            Vector3 dir = GetAimDirectionFromMuzzle(origin, Mathf.Max(20f, spell.lmbRange));
            OnNetworkSpellCast?.Invoke(spell.comboCode, false, origin, dir);
            CastLmbSpellInternal(spell, origin, dir);
        }

        private void CastLmbSpellInternal(SpellDefinition spell, Vector3 origin, Vector3 dir)
        {
            var cfg = spellDatabase.matrixConfig;
            Transform aim = GetAimTransform();

            // Only spawn custom cast VFX prefab if explicitly assigned (avoids white sphere blocking center of screen)
            if (spell.lmbCastVfxPrefab != null)
            {
                SpellVfxHelper.SpawnPrefabOrBurst(spell.lmbCastVfxPrefab, origin, spell.primaryColor, 0.35f, 0.22f, cfg);
            }
            if (spell.lmbCastSfx != null && spell.comboCode != "133")
            {
                SpellAudioPlayer.PlayAt(spell.lmbCastSfx, origin, spell.sfxVolume);
            }
            if (visualSync != null) visualSync.TriggerCast(spell, false);

            switch (spell.lmbBehavior)
            {
                case SpellLmbBehavior.WaterBolt: // 1
                    SpellProjectile.Spawn(origin, dir * spell.lmbProjectileSpeed, 0.28f, 0.22f, 0f, 3f, spell.primaryColor, selfTarget, (pos, target) =>
                    {
                        if (target != null)
                        {
                            ElementalDamageResolver.ResolveElementHit(
                                target.Model, cfg, ElementType.Water, spell.lmbBaseDamage, false,
                                customWetDuration: spell.lmbWetDuration,
                                customWaterVsElectrifiedBonus: spell.lmbBonusVsElectrified > 0f ? spell.lmbBonusVsElectrified : -1f,
                                extinguishAnyBurnStrength: spell.lmbExtinguishEnhancedBurn);
                        }
                    }, spell.lmbProjectileVfxPrefab, spell.lmbHitVfxPrefab, spell.lmbHitSfx, spell.sfxVolume, cfg);
                    break;

                case SpellLmbBehavior.TwinWaterStreams: // 11
                    int streamCount = Mathf.Max(1, spell.lmbProjectileCount);
                    float perStreamDmg = spell.lmbBaseDamage / streamCount;
                    for (int i = 0; i < streamCount; i++)
                    {
                        float spreadOffset = streamCount > 1 ? Mathf.Lerp(-0.22f, 0.22f, i / (float)(streamCount - 1)) : 0f;
                        Vector3 sideOffset = aim.right * spreadOffset;
                        SpellProjectile.Spawn(origin + sideOffset, dir * spell.lmbProjectileSpeed, 0.24f, 0.22f, 0f, 3f, spell.primaryColor, selfTarget, (pos, target) =>
                        {
                            if (target != null)
                            {
                                ElementalDamageResolver.ResolveElementHit(
                                    target.Model, cfg, ElementType.Water, perStreamDmg, false,
                                    customWetDuration: spell.lmbWetDuration,
                                    customWaterVsElectrifiedBonus: spell.lmbBonusVsElectrified > 0f ? spell.lmbBonusVsElectrified : -1f,
                                    extinguishAnyBurnStrength: spell.lmbExtinguishEnhancedBurn);
                            }
                        }, spell.lmbProjectileVfxPrefab, spell.lmbHitVfxPrefab, spell.lmbHitSfx, spell.sfxVolume * 0.7f, cfg);
                    }
                    break;

                case SpellLmbBehavior.StormBolt: // 2
                    FireLightningHitscan(origin, dir, spell, cfg, false);
                    break;

                case SpellLmbBehavior.ChainLightning: // 22
                    FireLightningHitscan(origin, dir, spell, cfg, true);
                    break;

                case SpellLmbBehavior.Fireball: // 3
                case SpellLmbBehavior.FirestormOrb: // 33
                case SpellLmbBehavior.PlasmaOrb: // 23
                    float orbSize = spell.lmbBehavior == SpellLmbBehavior.Fireball ? 0.35f : 0.55f;
                    SpellProjectile.Spawn(origin, dir * spell.lmbProjectileSpeed, orbSize, orbSize * 0.6f, 0f, 4f, spell.primaryColor, selfTarget, (pos, target) =>
                    {
                        if (target != null)
                        {
                            ElementalDamageResolver.ResolveElementHit(
                                target.Model, cfg, ElementType.Flame, spell.lmbBaseDamage, false,
                                customBurnDps: spell.lmbBurnDps,
                                customBurnDuration: spell.lmbBurnDuration,
                                customBurnExtendMax: spell.lmbBurnExtendMax,
                                burnTier: spell.lmbBurnTier,
                                customSteamBonus: spell.lmbBonusVsWet,
                                customBurningFlashBonus: spell.lmbBonusVsBurning);
                        }
                    }, spell.lmbProjectileVfxPrefab, spell.lmbHitVfxPrefab, spell.lmbHitSfx, spell.sfxVolume, cfg);
                    break;

                case SpellLmbBehavior.ShockingWater: // 12
                    SpellProjectile.Spawn(origin, dir * spell.lmbProjectileSpeed, 0.34f, 0.25f, 0f, 3f, spell.primaryColor, selfTarget, (pos, target) =>
                    {
                        SpellVfxHelper.SpawnLightningArc(origin, pos, spell.secondaryColor, 0.09f, 0.16f);
                        if (target != null)
                        {
                            target.Model.RemoveWet();
                            target.Model.DealDamage(spell.lmbBaseDamage, false, cfg, spell.primaryColor, "SHOCK WATER");
                        }
                    }, spell.lmbProjectileVfxPrefab, spell.lmbHitVfxPrefab, spell.lmbHitSfx, spell.sfxVolume, cfg);
                    break;

                case SpellLmbBehavior.TsunamiWave: // 111
                    Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
                    if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
                    SpellAreaHazard.SpawnTsunamiWave(
                        transform.position + flatDir.normalized * 1.4f,
                        flatDir.normalized,
                        spell.lmbRadius,
                        spell.lmbProjectileSpeed,
                        spell.lmbDuration,
                        spell.lmbBaseDamage,
                        selfTarget,
                        cfg);
                    break;

                case SpellLmbBehavior.ElectricWhirlpool: // 112
                    Vector3 whirlPos = FindTargetGroundPoint(aim, spell.lmbRange);
                    float whirlOwnerDmg = spell.rmbSelfDamage > 0f ? spell.rmbSelfDamage : spell.lmbBaseDamage * cfg.selfHazardDamageMultiplier;
                    SpellAreaHazard.SpawnWhirlpool(
                        whirlPos,
                        spell.lmbRadius,
                        spell.lmbDuration,
                        spell.lmbBaseDamage,
                        spell.lmbPullForce,
                        spell.lmbStunDuration,
                        true,
                        whirlOwnerDmg,
                        selfTarget,
                        cfg,
                        spell.lmbLoopSfx,
                        spell.sfxVolume);
                    break;

                case SpellLmbBehavior.BoilingWater: // 113
                    FireBoilingWaterJet(origin, dir, spell, cfg);
                    break;

                case SpellLmbBehavior.TripleLightning: // 122
                    FireTripleLightningBurst(origin, dir, spell, cfg);
                    break;

                case SpellLmbBehavior.TrinityBolt: // 123 — Targeted Heal Bolt (heals ANY hit player: ally or enemy!)
                    Color healCol = cfg != null ? cfg.healColor : new Color(0.30f, 0.95f, 0.48f);
                    SpellProjectile.Spawn(origin, dir * spell.lmbProjectileSpeed, 0.40f, 0.34f, 0f, 3.5f, healCol, selfTarget, (pos, target) =>
                    {
                        if (target != null)
                        {
                            ElementalDamageResolver.ResolveTrinity123Lmb(target.Model, spell, cfg);
                        }
                    }, spell.lmbProjectileVfxPrefab, spell.lmbHitVfxPrefab, spell.rmbCastSfx != null ? spell.rmbCastSfx : spell.lmbHitSfx, spell.sfxVolume, cfg);
                    break;

                case SpellLmbBehavior.LavaGrenade: // 133 — Reworked: «ТЕРМИЧЕСКИЙ ШОК» (instant 3m AoE around player!)
                    CastThermalShock133(spell, isRmb: false);
                    break;

                case SpellLmbBehavior.SkyWrathAoE: // 222
                    Vector3 strikePoint = FindTargetGroundPoint(aim, spell.lmbRange);
                    SpellVfxHelper.SpawnLightningArc(strikePoint + Vector3.up * 18f, strikePoint, spell.primaryColor, 0.42f, 0.36f);
                    SpellVfxHelper.SpawnLightningArc(strikePoint + new Vector3(2.2f, 16f, -1.5f), strikePoint + new Vector3(0.4f, 0f, -0.3f), spell.secondaryColor, 0.22f, 0.30f);
                    SpellVfxHelper.SpawnLightningArc(strikePoint + new Vector3(-2.0f, 15f, 1.8f), strikePoint + new Vector3(-0.3f, 0f, 0.4f), spell.primaryColor, 0.20f, 0.28f);
                    SpellVfxHelper.SpawnPrefabOrBurst(spell.lmbHitVfxPrefab, strikePoint, spell.primaryColor, spell.lmbRadius, 0.65f, cfg);
                    Collider[] skyCols = Physics.OverlapSphere(strikePoint, spell.lmbRadius, ~0, QueryTriggerInteraction.Ignore);
                    var hitSky = new HashSet<CombatTarget>();
                    foreach (var col in skyCols)
                    {
                        var t = col.GetComponentInParent<CombatTarget>();
                        if (t == null || !hitSky.Add(t)) continue;
                        bool isSelf = t == selfTarget;
                        t.Model.RemoveWet();
                        t.Model.RemoveBurning(true, cfg);
                        float skyDmg = isSelf ? spell.lmbBaseDamage * cfg.selfHazardDamageMultiplier : spell.lmbBaseDamage;
                        Vector3 skyAway = (t.CenterPosition - strikePoint);
                        skyAway.y = 0f;
                        if (skyAway.sqrMagnitude < 0.01f) skyAway = UnityEngine.Random.onUnitSphere;
                        skyAway.y = 0f;
                        t.RecordDeathImpulse(skyAway.normalized * 16f + Vector3.up * 22f, UnityEngine.Random.onUnitSphere * 20f);
                        t.Model.DealDamage(skyDmg, isSelf, cfg, spell.primaryColor, "SKY WRATH");
                        t.ApplyAimKick();
                    }
                    MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(strikePoint, spell.lmbRadius + 1.5f, 16f, 22f, 20f);
                    MageArena.World.PhysicalProp.ApplyAreaImpulse(strikePoint, spell.lmbRadius + 1.8f, 210f, 150f, 24f);
                    break;

                case SpellLmbBehavior.FireTornado: // 223
                    Vector3 flatTornadoDir = new Vector3(dir.x, 0f, dir.z);
                    if (flatTornadoDir.sqrMagnitude < 0.001f) flatTornadoDir = transform.forward;
                    SpellFireTornado.Spawn(
                        SnapToGround(transform.position + flatTornadoDir.normalized * 1.6f),
                        flatTornadoDir.normalized,
                        spell.lmbProjectileSpeed,
                        spell.lmbRadius,
                        spell.lmbDuration,
                        spell.lmbBaseDamage,
                        spell.lmbBurnDps,
                        spell.lmbBurnDuration,
                        spell.lmbPullForce,
                        spell.lmbUpwardLaunch,
                        selfTarget,
                        cfg,
                        spell.lmbLoopSfx,
                        spell.sfxVolume);
                    break;

                case SpellLmbBehavior.MagmaOrb: // 233
                    SpellProjectile.Spawn(origin, dir * spell.lmbProjectileSpeed, 0.58f, 0.38f, -2.5f, 5f, spell.primaryColor, selfTarget, (pos, target) =>
                    {
                        if (target != null)
                        {
                            if (target.Model.HasWet && target.Model.FireBlockCharges > 0)
                            {
                                target.Model.ConsumeFireBlockCharge();
                            }
                            else
                            {
                                target.Model.RemoveWet();
                                target.Model.ApplyBurning(spell.lmbBurnDps, spell.lmbBurnDuration, 1, false);
                                target.Model.DealDamage(spell.lmbBaseDamage, false, cfg, spell.primaryColor, "MAGMA");
                            }
                        }
                        SpellAreaHazard.SpawnLavaPool(
                            SnapToGround(pos),
                            spell.lmbHazardRadius,
                            spell.lmbHazardDuration,
                            spell.lmbHazardDps,
                            spell.lmbSlowPercent,
                            cfg.selfHazardDamageMultiplier,
                            selfTarget,
                            cfg,
                            0f,
                            spell.lmbLoopSfx,
                            spell.sfxVolume);
                    }, spell.lmbProjectileVfxPrefab, spell.lmbHitVfxPrefab, spell.lmbHitSfx, spell.sfxVolume, cfg);
                    break;

                case SpellLmbBehavior.IncinerateBlast: // 333
                    Vector3 blastEnd = origin + dir * spell.lmbRange;
                    if (SphereCastIgnoringOwner(origin, 0.45f, dir, spell.lmbRange, out RaycastHit incHit))
                    {
                        blastEnd = incHit.point;
                        var target = incHit.collider.GetComponentInParent<CombatTarget>();
                        if (target != null && target != selfTarget)
                        {
                            target.RecordDeathImpulse(dir.normalized * 26f + Vector3.up * 16f, UnityEngine.Random.onUnitSphere * 22f);
                            ElementalDamageResolver.ResolveIncinerate333Lmb(target.Model, spell, cfg);
                        }
                    }
                    MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(blastEnd, spell.lmbRadius + 1.8f, 22f, 16f, 20f);
                    MageArena.World.PhysicalProp.ApplyAreaImpulse(blastEnd, spell.lmbRadius + 2.0f, 260f, 165f, 25f);
                    SpellVfxHelper.SpawnBeamJet(origin, blastEnd, spell.primaryColor, new Color(1f, 0.92f, 0.55f), 0.22f, 0.26f, cfg);
                    SpellVfxHelper.SpawnPrefabOrBurst(spell.lmbHitVfxPrefab, blastEnd, spell.primaryColor, spell.lmbRadius, 0.55f, cfg);
                    break;
            }
        }

        private void CastRmbSpell(SpellDefinition spell)
        {
            if (selfTarget == null || spellDatabase == null) return;
            var cfg = spellDatabase.matrixConfig;
            Transform aim = GetAimTransform();

            bool isThermalShock = spell.rmbBehavior == SpellRmbBehavior.SelfLavaPoolUnderFeet;
            if (!isThermalShock && spell.rmbCastSfx != null)
            {
                SpellAudioPlayer.PlayAt(spell.rmbCastSfx, transform.position + Vector3.up, spell.sfxVolume);
            }
            if (visualSync != null) visualSync.TriggerCast(spell, true);
            if (!isThermalShock && spell.rmbCastVfxPrefab != null)
            {
                SpellVfxHelper.SpawnPrefabOrBurst(spell.rmbCastVfxPrefab, transform.position + Vector3.up * 0.45f, spell.primaryColor, 1.0f, 0.65f, cfg);
            }

            switch (spell.rmbBehavior)
            {
                case SpellRmbBehavior.SelfWater: // 1, 11
                    ElementalDamageResolver.ResolveElementHit(
                        selfTarget.Model, cfg, ElementType.Water, spell.rmbSelfDamage, true,
                        customWetDuration: spell.rmbWetDuration,
                        fireBlockCharges: spell.rmbFireBlockCharges,
                        extinguishAnyBurnStrength: spell.rmbExtinguishEnhancedBurn,
                        applyWetAfterExtinguish: spell.rmbApplyWetAfterExtinguish);
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnBurst(transform.position + Vector3.up, spell.primaryColor, 1.1f, 0.25f, cfg);
                    break;

                case SpellRmbBehavior.SelfStorm: // 2, 22
                    var stormRes = ElementalDamageResolver.ResolveElementHit(
                        selfTarget.Model, cfg, ElementType.Storm, spell.rmbSelfDamage, true,
                        customStormVsClean: spell.rmbSelfDamage,
                        customStormVsWetOrBurn: spell.rmbSelfDamageIfStatus,
                        customStormVsElectrified: spell.rmbSelfDamageIfElectrified > 0f ? spell.rmbSelfDamageIfElectrified : cfg.stormVsElectrifiedDamage);
                    if (spell.rmbStatusImmunityDuration > 0f)
                    {
                        selfTarget.Model.ApplyStatusImmunity(spell.rmbStatusImmunityDuration);
                    }
                    if (stormRes.AppliedAimKick) selfTarget.ApplyAimKick();
                    SpellVfxHelper.SpawnLightningArc(transform.position + Vector3.up * 6f, transform.position + Vector3.up, spell.primaryColor, 0.16f, 0.2f);
                    break;

                case SpellRmbBehavior.SelfFlame: // 3, 33
                    ElementalDamageResolver.ResolveElementHit(
                        selfTarget.Model, cfg, ElementType.Flame, 0f, true,
                        customBurnDps: spell.rmbBurnDps,
                        customBurnDuration: spell.rmbBurnDuration,
                        burnTier: spell.rmbBurnTier);
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnBurst(transform.position + Vector3.up, spell.primaryColor, 1.1f, 0.25f, cfg);
                    break;

                case SpellRmbBehavior.SelfDashForward: // 12
                    selfTarget.Model.RemoveBurning(true, cfg);
                    if (spell.rmbSelfDamage > 0f)
                    {
                        selfTarget.Model.DealDamage(spell.rmbSelfDamage, true, cfg, spell.primaryColor, "DASH");
                    }
                    Vector3 startPos = transform.position + Vector3.up;
                    if (movement != null)
                    {
                        movement.ApplyDash(aim.forward, spell.rmbMobilityDistance, spell.rmbMobilityDuration);
                    }
                    SpellVfxHelper.SpawnLightningArc(startPos, startPos + aim.forward * spell.rmbMobilityDistance, spell.secondaryColor, 0.14f, 0.28f);
                    break;

                case SpellRmbBehavior.SelfSteamLaunch: // 13
                    selfTarget.Model.RemoveBurning(true, cfg);
                    if (movement != null) movement.ApplyVerticalLaunch(spell.rmbLaunchVelocity);
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnBurst(transform.position, spell.primaryColor, 1.4f, 0.3f, cfg);
                    break;

                case SpellRmbBehavior.SelfDiagonalBurst: // 23
                    if (movement != null)
                    {
                        movement.ApplyDash(aim.forward, spell.rmbMobilityDistance, spell.rmbMobilityDuration);
                    }
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnBurst(transform.position + Vector3.up * 0.5f, spell.primaryColor, 1.3f, 0.25f, cfg);
                    break;

                case SpellRmbBehavior.SelfWaterPlatform: // 111
                    selfTarget.Model.RemoveBurning(true, cfg);
                    SpellWaterPlatform.Spawn(transform.position, spell.rmbRadius, spell.rmbDuration, spell.primaryColor);
                    Collider[] extCols = Physics.OverlapSphere(transform.position, spell.rmbRadius, ~0, QueryTriggerInteraction.Ignore);
                    foreach (var col in extCols)
                    {
                        var t = col.GetComponentInParent<CombatTarget>();
                        if (t != null) t.Model.RemoveBurning(true, cfg);
                    }
                    break;

                case SpellRmbBehavior.SelfWhirlpool: // 112
                    SpellAreaHazard.SpawnWhirlpool(
                        SnapToGround(transform.position),
                        spell.rmbRadius,
                        spell.rmbDuration,
                        spell.lmbBaseDamage,
                        spell.lmbPullForce,
                        spell.lmbStunDuration,
                        true,
                        spell.rmbSelfDamage,
                        selfTarget,
                        cfg);
                    break;

                case SpellRmbBehavior.SelfGeyserLaunch: // 113
                    selfTarget.Model.RemoveBurning(true, cfg);
                    if (spell.rmbSelfDamage > 0f)
                    {
                        selfTarget.Model.DealDamage(spell.rmbSelfDamage, true, cfg, spell.primaryColor, "GEYSER");
                    }
                    if (movement != null) movement.ApplyVerticalLaunch(spell.rmbLaunchVelocity);
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnBurst(transform.position, spell.primaryColor, 1.6f, 0.35f, cfg);
                    break;

                case SpellRmbBehavior.SelfDirectStrike: // 122
                    selfTarget.Model.DealDamage(spell.rmbSelfDamage, true, cfg, spell.primaryColor, "SELF SHOCK");
                    selfTarget.ApplyAimKick();
                    SpellVfxHelper.SpawnLightningArc(transform.position + Vector3.up * 7f, transform.position + Vector3.up, spell.primaryColor, 0.2f, 0.22f);
                    break;

                case SpellRmbBehavior.SelfHealKeepDebuffs: // 123
                    selfTarget.Model.Heal(spell.rmbSelfHeal, cfg);
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnBurst(transform.position + Vector3.up, cfg.healColor, 1.2f, 0.3f, cfg);
                    break;

                case SpellRmbBehavior.SelfLavaPoolUnderFeet: // 133 — Reworked: «ТЕРМИЧЕСКИЙ ШОК» (RMB on self!)
                    CastThermalShock133(spell, isRmb: true);
                    break;

                case SpellRmbBehavior.SelfSkyCleanseStunAoE: // 222
                    selfTarget.Model.DealDamage(spell.rmbSelfDamage, true, cfg, spell.primaryColor, "SKY CLEANSE");
                    selfTarget.Model.RemoveAllDebuffs();
                    SpellVfxHelper.SpawnLightningArc(transform.position + Vector3.up * 16f, transform.position, spell.primaryColor, 0.4f, 0.32f);
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnRing(transform.position, spell.rmbStunRadius, spell.primaryColor, 0.4f);

                    Collider[] stunCols = Physics.OverlapSphere(transform.position, spell.rmbStunRadius, ~0, QueryTriggerInteraction.Ignore);
                    var stunnedSet = new HashSet<CombatTarget>();
                    foreach (var col in stunCols)
                    {
                        var t = col.GetComponentInParent<CombatTarget>();
                        if (t == null || t == selfTarget || !stunnedSet.Add(t)) continue;
                        t.ApplyStun(spell.rmbStunDuration);
                    }
                    break;

                case SpellRmbBehavior.SelfTornadoLift: // 223
                    selfTarget.Model.ApplyInvulnerability(spell.rmbDuration);
                    selfTarget.Model.ApplyStun(spell.rmbDuration);
                    if (movement != null)
                    {
                        movement.StartSelfTornadoLift(spell.rmbDuration, spell.rmbTornadoLiftHeight);
                    }
                    SpawnSelfTornadoVfx(spell);
                    break;

                case SpellRmbBehavior.SelfRecoilBackLava: // 233
                    SpellAreaHazard.SpawnLavaPool(
                        SnapToGround(transform.position),
                        spell.rmbHazardRadius,
                        spell.rmbHazardDuration,
                        spell.rmbHazardDps,
                        spell.lmbSlowPercent,
                        cfg.selfHazardDamageMultiplier,
                        selfTarget,
                        cfg,
                        ownerGraceSeconds: 0.35f);
                    if (movement != null)
                    {
                        Vector3 backDir = -aim.forward;
                        backDir.y = Mathf.Clamp(backDir.y + 0.25f, 0.1f, 0.55f);
                        movement.ApplyDash(backDir.normalized, spell.rmbMobilityDistance, spell.rmbMobilityDuration);
                    }
                    break;

                case SpellRmbBehavior.SelfBurnCleanseAll: // 333
                    selfTarget.Model.DealDamage(spell.rmbSelfDamage, true, cfg, spell.primaryColor, "PURGE");
                    selfTarget.Model.RemoveAllDebuffs();
                    if (spell.rmbCastVfxPrefab == null) SpellVfxHelper.SpawnBurst(transform.position + Vector3.up, spell.primaryColor, 1.8f, 0.35f, cfg);
                    break;
            }
        }

        /// <summary>
        /// Reworked 133 «ТЕРМИЧЕСКИЙ ШОК»:
        /// - Instant 3.0m circular AoE centered on the caster: 35 base damage + 10 per negative effect on each hit enemy,
        ///   then cleanses ALL negative effects from hit enemies + light screen shake + superheated steam burst VFX/SFX.
        /// - RMB additionally: 15 self-damage, cleanses ALL negative effects from owner, +20% speed buff for 3.0s,
        ///   and attaches a speedline trail VFX + acceleration whoosh SFX!
        /// </summary>
        private void CastThermalShock133(SpellDefinition spell, bool isRmb)
        {
            var cfg = spellDatabase != null ? spellDatabase.matrixConfig : null;
            float radius = spell.lmbRadius > 0.5f ? spell.lmbRadius : 3.0f;
            float baseDmg = spell.lmbBaseDamage > 0f ? spell.lmbBaseDamage : 35f;
            const float bonusPerDebuff = 10f;
            Vector3 center = transform.position + Vector3.up * 0.9f;

            // Superheated steam shockwave burst VFX around player
            var burstPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Shock_133_ThermalBurst") ?? spell.lmbHitVfxPrefab;
            SpellVfxHelper.SpawnPrefabOrBurst(burstPrefab, center, spell.primaryColor, radius, 0.75f, cfg);

            var hissClip = Resources.Load<AudioClip>("Audio/SFX/sfx_133_thermal_hiss") ?? spell.lmbHitSfx;
            if (hissClip != null) SpellAudioPlayer.PlayAt(hissClip, center, spell.sfxVolume);

            Collider[] cols = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore);
            var hitSet = new HashSet<CombatTarget>();
            foreach (var col in cols)
            {
                var target = col.GetComponentInParent<CombatTarget>();
                if (target == null || target == selfTarget || !hitSet.Add(target)) continue;

                if (selfTarget != null) target.LastAttackerClientId = selfTarget.OwnerClientId;

                int debuffs = target.Model.CountNegativeEffects();
                float totalDmg = baseDmg + debuffs * bonusPerDebuff;

                Vector3 away = target.CenterPosition - center;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = transform.forward;
                target.RecordDeathImpulse(away.normalized * 21f + Vector3.up * 13f, UnityEngine.Random.onUnitSphere * 18f);

                string tag = debuffs > 0 ? $"SHOCK +{debuffs * 10}" : "SHOCK";
                target.Model.DealDamage(totalDmg, false, cfg, spell.primaryColor, tag);
                target.Model.RemoveAllDebuffs();
                target.ApplyScreenShake(0.24f, 0.30f);
            }

            // Toss any ragdoll corpses & physical props caught in the 3m superheated shockwave
            MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(center, radius + 1.0f, 19f, 12f, 18f);
            MageArena.World.PhysicalProp.ApplyAreaImpulse(center, radius + 1.2f, 220f, 125f, 20f);

            if (isRmb && selfTarget != null)
            {
                float selfDmg = spell.rmbSelfDamage > 0f ? spell.rmbSelfDamage : 15f;
                selfTarget.Model.DealDamage(selfDmg, true, cfg, spell.primaryColor, "THERMAL");
                selfTarget.Model.RemoveAllDebuffs();
                selfTarget.Model.ApplySpeedBuff(0.20f, 3.0f);

                var whooshClip = Resources.Load<AudioClip>("Audio/SFX/sfx_133_speed_whoosh");
                if (whooshClip != null) SpellAudioPlayer.PlayAt(whooshClip, center, spell.sfxVolume * 0.85f);

                var speedPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Buff_133_SpeedTrail");
                if (speedPrefab != null)
                {
                    var trail = Instantiate(speedPrefab, transform, false);
                    trail.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                    Destroy(trail, 3.15f);
                }
            }
        }

        private void SpawnSelfTornadoVfx(SpellDefinition spell)
        {
            float dur = Mathf.Max(0.5f, spell != null ? spell.rmbDuration : 2.0f);
            Vector3 groundPos = SnapToGround(transform.position);

            var root = new GameObject("SpellVFX_SelfFireTornado");
            root.transform.position = groundPos;

            var vfxPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Hazard_223_FireTornado");
            if (vfxPrefab != null)
            {
                var inst = Instantiate(vfxPrefab, root.transform, false);
                inst.transform.localScale = Vector3.one * 0.90f;
            }
            else
            {
                SpellVfxHelper.SpawnRing(groundPos, 1.6f, spell != null ? spell.primaryColor : new Color(1f, 0.5f, 0.1f), dur);
            }

            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.15f);
            light.intensity = 4.2f;
            light.range = 10f;

            if (spell != null && spell.lmbLoopSfx != null)
            {
                SpellAudioPlayer.AttachLoop(root, spell.lmbLoopSfx, spell.sfxVolume * 0.72f, 34f);
            }

            var follower = root.AddComponent<SelfTornadoVfxFollower>();
            follower.Init(transform, groundPos.y, dur);
        }

        private void FireLightningHitscan(Vector3 origin, Vector3 dir, SpellDefinition spell, ElementMatrixConfig cfg, bool chain)
        {
            Vector3 endPos = origin + dir * spell.lmbRange;
            CombatTarget primaryTarget = null;

            if (SphereCastIgnoringOwner(origin, 0.28f, dir, spell.lmbRange, out RaycastHit hit))
            {
                endPos = hit.point;
                var t = hit.collider.GetComponentInParent<CombatTarget>();
                if (t != null && t != selfTarget) primaryTarget = t;
            }

            SpellVfxHelper.SpawnLightningArc(origin, endPos, spell.primaryColor, chain ? 0.18f : 0.11f, 0.2f);
            SpellVfxHelper.SpawnPrefabOrBurst(spell.lmbHitVfxPrefab, endPos, spell.primaryColor, 0.75f, 0.30f, cfg);
            if (primaryTarget == null) return;

            float cleanDmg = spell.lmbDamageVsCleanOverride > 0f ? spell.lmbDamageVsCleanOverride : cfg.stormVsCleanDamage;
            float reactDmg = spell.lmbDamageVsWetOrBurningOverride > 0f ? spell.lmbDamageVsWetOrBurningOverride : cfg.stormVsWetOrBurningDamage;
            float elecDmg = spell.lmbDamageVsElectrifiedOverride > 0f ? spell.lmbDamageVsElectrifiedOverride : cfg.stormVsElectrifiedDamage;

            var res = ElementalDamageResolver.ResolveElementHit(
                primaryTarget.Model, cfg, ElementType.Storm, spell.lmbBaseDamage, false,
                customStormVsClean: cleanDmg,
                customStormVsWetOrBurn: reactDmg,
                customStormVsElectrified: elecDmg);
            if (res.AppliedAimKick) primaryTarget.ApplyAimKick();

            if (chain && spell.lmbChainTargets > 0)
            {
                var hitSet = new HashSet<CombatTarget> { selfTarget, primaryTarget };
                Collider[] nearby = Physics.OverlapSphere(primaryTarget.CenterPosition, spell.lmbChainRadius, ~0, QueryTriggerInteraction.Ignore);
                int chained = 0;
                foreach (var col in nearby)
                {
                    if (chained >= spell.lmbChainTargets) break;
                    var nt = col.GetComponentInParent<CombatTarget>();
                    if (nt == null || !hitSet.Add(nt)) continue;
                    chained++;
                    SpellVfxHelper.SpawnLightningArc(primaryTarget.CenterPosition, nt.CenterPosition, spell.primaryColor, 0.14f, 0.2f);
                    SpellVfxHelper.SpawnPrefabOrBurst(spell.lmbHitVfxPrefab, nt.CenterPosition, spell.primaryColor, 0.65f, 0.28f, cfg);
                    var cRes = ElementalDamageResolver.ResolveElementHit(
                        nt.Model, cfg, ElementType.Storm, spell.lmbBaseDamage, false,
                        customStormVsClean: cleanDmg,
                        customStormVsWetOrBurn: reactDmg,
                        customStormVsElectrified: elecDmg);
                    if (cRes.AppliedAimKick) nt.ApplyAimKick();
                }
            }
        }

        private void FireBoilingWaterJet(Vector3 origin, Vector3 dir, SpellDefinition spell, ElementMatrixConfig cfg)
        {
            Vector3 endPos = origin + dir * spell.lmbRange;
            if (SphereCastIgnoringOwner(origin, 0.35f, dir, spell.lmbRange, out RaycastHit hit))
            {
                endPos = hit.point;
                var t = hit.collider.GetComponentInParent<CombatTarget>();
                if (t != null && t != selfTarget)
                {
                    // 113 Boiling Water: extinguishes normal burning (controlled by lmbExtinguishEnhancedBurn = false), applies Scald
                    t.RecordDeathImpulse(dir.normalized * 17f + Vector3.up * 10f, UnityEngine.Random.onUnitSphere * 12f);
                    t.Model.RemoveBurning(spell.lmbExtinguishEnhancedBurn, cfg);
                    t.Model.DealDamage(spell.lmbBaseDamage, false, cfg, spell.primaryColor, "BOIL");
                    t.Model.ApplyScald(spell.lmbScaldDps, spell.lmbScaldDuration);
                }
            }
            MageArena.Visuals.MageRagdollCorpse.ApplyDirectionalImpulseToCorpses(endPos, 1.8f, dir.normalized * 16f + Vector3.up * 8f, 12f);
            SpellVfxHelper.SpawnBeamJet(origin, endPos, spell.primaryColor, new Color(0.92f, 0.96f, 1.0f), 0.24f, 0.28f, cfg);
            SpellVfxHelper.SpawnPrefabOrBurst(spell.lmbHitVfxPrefab, endPos, spell.secondaryColor, 0.95f, 0.38f, cfg);
        }

        private void FireTripleLightningBurst(Vector3 origin, Vector3 dir, SpellDefinition spell, ElementMatrixConfig cfg)
        {
            int count = Mathf.Max(1, spell.lmbProjectileCount);
            var candidates = new List<CombatTarget>();

            if (SphereCastIgnoringOwner(origin, 0.45f, dir, spell.lmbRange, out RaycastHit mainHit))
            {
                var primary = mainHit.collider.GetComponentInParent<CombatTarget>();
                if (primary != null && primary != selfTarget)
                {
                    candidates.Add(primary);
                }

                Collider[] nearby = Physics.OverlapSphere(mainHit.point, spell.lmbChainRadius, ~0, QueryTriggerInteraction.Ignore);
                foreach (var col in nearby)
                {
                    var t = col.GetComponentInParent<CombatTarget>();
                    if (t != null && t != selfTarget && !candidates.Contains(t))
                    {
                        candidates.Add(t);
                    }
                }
            }

            if (candidates.Count == 0)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 spread = (dir + UnityEngine.Random.insideUnitSphere * 0.05f).normalized;
                    SpellVfxHelper.SpawnLightningArc(origin, origin + spread * spell.lmbRange, spell.primaryColor, 0.12f, 0.22f);
                }
                return;
            }

            // Sort candidates by distance from caster so index 0 is ALWAYS the nearest opponent!
            candidates.Sort((a, b) =>
                (a.CenterPosition - transform.position).sqrMagnitude.CompareTo(
                (b.CenterPosition - transform.position).sqrMagnitude));

            // Rebalanced 122 LMB:
            // - 1 opponent  -> strikes x2 (instead of x3)
            // - 2 opponents -> strikes x2 on closest (index 0) and x1 on second (index 1)
            // - 3+ opponents -> strikes 1 bolt on each of the 3 closest opponents
            int totalBolts = candidates.Count == 1 ? 2 : Mathf.Min(count, 3);
            for (int i = 0; i < totalBolts; i++)
            {
                CombatTarget t;
                if (candidates.Count == 1) t = candidates[0];
                else if (candidates.Count == 2) t = (i == 1) ? candidates[1] : candidates[0];
                else t = candidates[i];

                if (selfTarget != null) t.LastAttackerClientId = selfTarget.OwnerClientId;
                Vector3 hitPt = t.CenterPosition + UnityEngine.Random.insideUnitSphere * 0.2f;
                SpellVfxHelper.SpawnLightningArc(origin, hitPt, spell.primaryColor, 0.14f, 0.24f);
                SpellVfxHelper.SpawnPrefabOrBurst(spell.lmbHitVfxPrefab, hitPt, spell.primaryColor, 0.75f, 0.30f, cfg);
                if (t.Model.HasWet && spell.lmbStunDuration > 0f)
                {
                    t.ApplyStun(spell.lmbStunDuration);
                }
                t.RecordDeathImpulse(dir.normalized * 16f + Vector3.up * 18f, UnityEngine.Random.onUnitSphere * 20f);
                t.Model.RemoveWet();
                t.Model.RemoveBurning(true, cfg);
                t.Model.DealDamage(spell.lmbBaseDamage, false, cfg, spell.primaryColor, "BOLT");
                t.ApplyAimKick();
            }
            MageArena.Visuals.MageRagdollCorpse.ApplyAreaImpulseToCorpses(origin + dir * Mathf.Min(spell.lmbRange, 10f), spell.lmbChainRadius + 2f, 14f, 16f, 18f);
        }

        private void StartSteamChannel(SpellDefinition spell)
        {
            _isChannelingSteam = true;
            _activeSteamSpell = spell;
            _steamTickAccum = Mathf.Max(0.1f, spell.lmbTickInterval);

            if (_steamVisualCone == null)
            {
                var steamPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Stream_13_Steam");
                if (steamPrefab != null)
                {
                    _steamVisualCone = UnityEngine.Object.Instantiate(steamPrefab);
                    _steamVisualCone.name = "SpellVFX_SteamJet";
                }
                else
                {
                    _steamVisualCone = new GameObject("SpellVFX_SteamJet");
                    SpellVfxHelper.SpawnTrailParticles(_steamVisualCone, spell.primaryColor, 0.55f, 65f, spellDatabase != null ? spellDatabase.matrixConfig : null);
                }
            }

            UpdateSteamVisualTransform(spell.lmbRange);
            // Activate BEFORE attaching/playing AudioSource to avoid "Can not play a disabled audio source"
            _steamVisualCone.SetActive(true);
            foreach (var ps in _steamVisualCone.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!ps.isPlaying) ps.Play();
            }

            if (spell.lmbLoopSfx != null)
            {
                if (_steamLoopAudio == null) _steamLoopAudio = SpellAudioPlayer.AttachLoop(_steamVisualCone, spell.lmbLoopSfx, spell.sfxVolume * 0.7f, 22f);
                else if (!_steamLoopAudio.isPlaying) _steamLoopAudio.Play();
            }

            UpdateSteamChannel(0f);
            if (visualSync != null) visualSync.SetChanneling(true);
        }

        private void UpdateSteamChannel(float dt)
        {
            if (_activeSteamSpell == null) return;
            var cfg = spellDatabase.matrixConfig;
            Vector3 origin = GetMuzzleOrigin();
            Vector3 dir = GetAimDirectionFromMuzzle(origin, _activeSteamSpell.lmbRange);
            float effectiveRange = _activeSteamSpell.lmbRange;

            // Cap steam range at solid walls so it doesn't penetrate cover
            if (RaycastIgnoringOwner(origin, dir, effectiveRange, out RaycastHit wallHit))
            {
                if (wallHit.collider.GetComponentInParent<CombatTarget>() == null)
                {
                    effectiveRange = Mathf.Max(0.5f, wallHit.distance);
                }
            }

            UpdateSteamVisualTransform(effectiveRange, origin, dir);

            // Sync live steam aim direction at ~15 Hz so opponents see/hear our stream AND Server damages host accurately!
            _steamNetSyncAccum += dt;
            if (_steamNetSyncAccum >= 0.066f)
            {
                _steamNetSyncAccum = 0f;
                OnNetworkSteamChannelChanged?.Invoke(true, origin, dir);
            }

            _steamTickAccum += dt;
            float interval = Mathf.Max(0.1f, _activeSteamSpell.lmbTickInterval);
            if (_steamTickAccum < interval) return;

            float step = _steamTickAccum;
            _steamTickAccum = 0f;

            ApplySteamDamageTick(origin, dir, effectiveRange, step, _activeSteamSpell, cfg);
        }

        public void SetRemoteSteamChannel(bool active, Vector3 origin, Vector3 dir, bool simulateDamage)
        {
            if (spellDatabase == null) return;
            var steamSpell = spellDatabase.GetSpell("13");
            if (steamSpell == null) return;

            _remoteSteamOrigin = origin;
            _remoteSteamDir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
            _remoteSteamSimulatesDamage = simulateDamage;

            if (active && !_isRemoteSteamActive)
            {
                _isRemoteSteamActive = true;
                _activeSteamSpell = steamSpell;
                _steamTickAccum = Mathf.Max(0.1f, steamSpell.lmbTickInterval);
                EnsureSteamVisualAndAudio(steamSpell, _remoteSteamOrigin, _remoteSteamDir);
                if (visualSync != null) visualSync.SetChanneling(true);
            }
            else if (!active && _isRemoteSteamActive)
            {
                _isRemoteSteamActive = false;
                _remoteSteamSimulatesDamage = false;
                _activeSteamSpell = null;
                if (_steamLoopAudio != null && _steamLoopAudio.isPlaying) _steamLoopAudio.Stop();
                if (_steamVisualCone != null) _steamVisualCone.SetActive(false);
                if (visualSync != null) visualSync.SetChanneling(false);
            }
        }

        private void EnsureSteamVisualAndAudio(SpellDefinition spell, Vector3 origin, Vector3 dir)
        {
            if (_steamVisualCone == null)
            {
                var steamPrefab = Resources.Load<GameObject>("VFX/Spells/VFX_Stream_13_Steam");
                if (steamPrefab != null)
                {
                    _steamVisualCone = UnityEngine.Object.Instantiate(steamPrefab);
                    _steamVisualCone.name = "SpellVFX_SteamJet";
                }
                else
                {
                    _steamVisualCone = new GameObject("SpellVFX_SteamJet");
                    SpellVfxHelper.SpawnTrailParticles(_steamVisualCone, spell.primaryColor, 0.55f, 65f, spellDatabase != null ? spellDatabase.matrixConfig : null);
                }
            }

            UpdateSteamVisualTransform(spell.lmbRange, origin, dir);
            _steamVisualCone.SetActive(true);
            foreach (var ps in _steamVisualCone.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!ps.isPlaying) ps.Play();
            }

            if (spell.lmbLoopSfx != null)
            {
                if (_steamLoopAudio == null) _steamLoopAudio = SpellAudioPlayer.AttachLoop(_steamVisualCone, spell.lmbLoopSfx, spell.sfxVolume * 0.7f, 22f);
                else if (!_steamLoopAudio.isPlaying) _steamLoopAudio.Play();
            }
        }

        private void UpdateRemoteSteamChannel(float dt)
        {
            if (_activeSteamSpell == null) return;
            var cfg = spellDatabase.matrixConfig;
            float effectiveRange = _activeSteamSpell.lmbRange;

            if (RaycastIgnoringOwner(_remoteSteamOrigin, _remoteSteamDir, effectiveRange, out RaycastHit wallHit))
            {
                if (wallHit.collider.GetComponentInParent<CombatTarget>() == null)
                {
                    effectiveRange = Mathf.Max(0.5f, wallHit.distance);
                }
            }

            UpdateSteamVisualTransform(effectiveRange, _remoteSteamOrigin, _remoteSteamDir);

            if (!_remoteSteamSimulatesDamage) return;

            _steamTickAccum += dt;
            float interval = Mathf.Max(0.1f, _activeSteamSpell.lmbTickInterval);
            if (_steamTickAccum < interval) return;

            float step = _steamTickAccum;
            _steamTickAccum = 0f;
            ApplySteamDamageTick(_remoteSteamOrigin, _remoteSteamDir, effectiveRange, step, _activeSteamSpell, cfg);
        }

        private void ApplySteamDamageTick(Vector3 origin, Vector3 dir, float effectiveRange, float step, SpellDefinition spell, ElementMatrixConfig cfg)
        {
            RaycastHit[] hits = Physics.SphereCastAll(origin, spell.lmbRadius, dir, effectiveRange, ~0, QueryTriggerInteraction.Ignore);
            var processed = new HashSet<CombatTarget>();
            foreach (var h in hits)
            {
                var target = h.collider.GetComponentInParent<CombatTarget>();
                if (target == null || target == selfTarget || !processed.Add(target)) continue;

                if (selfTarget != null) target.LastAttackerClientId = selfTarget.OwnerClientId;
                float distRatio = Mathf.Clamp01(h.distance / Mathf.Max(0.1f, spell.lmbRange));
                float dps = Mathf.Lerp(spell.lmbBaseDamage, spell.lmbMinFalloffDamage, distRatio);
                target.RecordDeathImpulse(dir.normalized * 15f + Vector3.up * 8f, UnityEngine.Random.onUnitSphere * 11f);
                target.Model.RemoveBurning(true, cfg);
                target.Model.DealDamage(dps * step, false, cfg, cfg.steamColor, "STEAM");
            }
            MageArena.Visuals.MageRagdollCorpse.ApplyDirectionalImpulseToCorpses(origin + dir * Mathf.Min(effectiveRange, 5f), 2.2f, dir * 10f + Vector3.up * 5f, 10f);
            MageArena.World.PhysicalProp.ApplyDirectionalImpulse(origin + dir * Mathf.Min(effectiveRange, 5f), 2.6f, dir * 115f + Vector3.up * 35f, 12f);
        }

        private void UpdateSteamVisualTransform(float range, Vector3? explicitOrigin = null, Vector3? explicitDir = null)
        {
            if (_steamVisualCone == null) return;
            Vector3 origin = explicitOrigin ?? GetMuzzleOrigin();
            Vector3 dir = explicitDir ?? GetAimDirectionFromMuzzle(origin, range);
            _steamVisualCone.transform.position = origin;
            _steamVisualCone.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            float scaleZ = Mathf.Clamp(range / 8f, 0.35f, 1.8f);
            _steamVisualCone.transform.localScale = new Vector3(1f, 1f, scaleZ);
        }

        private void StopSteamChannel(bool clearCombo)
        {
            if (!_isChannelingSteam) return;
            _isChannelingSteam = false;
            _activeSteamSpell = null;
            OnNetworkSteamChannelChanged?.Invoke(false, transform.position + Vector3.up, transform.forward);
            if (_steamLoopAudio != null && _steamLoopAudio.isPlaying)
            {
                _steamLoopAudio.Stop();
            }
            if (_steamVisualCone != null)
            {
                _steamVisualCone.SetActive(false);
            }
            if (clearCombo)
            {
                _comboBuffer.Clear();
            }
            if (visualSync != null) visualSync.SetChanneling(false);
        }

        private Transform GetAimTransform()
        {
            if (castOrigin != null) return castOrigin;
            if (movement != null && movement.PlayerCamera != null) return movement.PlayerCamera.transform;
            return transform;
        }

        private Vector3 GetMuzzleOrigin()
        {
            Transform aim = GetAimTransform();
            // Spawn slightly in front of player's upper torso so both 1st-person and 3rd-person aim accurately without hitting player back
            return transform.position + Vector3.up * 1.45f + aim.forward * 0.65f;
        }

        private Vector3 GetAimDirectionFromMuzzle(Vector3 muzzleOrigin, float maxRange)
        {
            Transform aim = GetAimTransform();
            Vector3 aimPoint = aim.position + aim.forward * maxRange;
            if (RaycastIgnoringOwner(aim.position, aim.forward, maxRange, out RaycastHit hit))
            {
                if (hit.distance > 0.8f)
                {
                    aimPoint = hit.point;
                }
            }
            Vector3 dir = aimPoint - muzzleOrigin;
            return dir.sqrMagnitude > 0.001f ? dir.normalized : aim.forward;
        }

        private bool SphereCastIgnoringOwner(Vector3 origin, float radius, Vector3 dir, float maxDist, out RaycastHit nearestHit)
        {
            nearestHit = default;
            RaycastHit[] hits = Physics.SphereCastAll(origin, radius, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return false;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                var t = h.collider.GetComponentInParent<CombatTarget>();
                if (t != null && t == selfTarget) continue;
                nearestHit = h;
                return true;
            }
            return false;
        }

        private bool RaycastIgnoringOwner(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit nearestHit)
        {
            nearestHit = default;
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
            if (hits.Length == 0) return false;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                var t = h.collider.GetComponentInParent<CombatTarget>();
                if (t != null && t == selfTarget) continue;
                nearestHit = h;
                return true;
            }
            return false;
        }

        private Vector3 FindTargetGroundPoint(Transform aim, float maxRange)
        {
            if (RaycastIgnoringOwner(aim.position, aim.forward, maxRange, out RaycastHit hit))
            {
                return SnapToGround(hit.point);
            }
            Vector3 far = aim.position + aim.forward * (maxRange * 0.7f);
            return SnapToGround(far);
        }

        private Vector3 SnapToGround(Vector3 point)
        {
            RaycastHit[] hits = Physics.RaycastAll(point + Vector3.up * 1.0f, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<CombatTarget>() != null) continue;
                return h.point;
            }
            return new Vector3(point.x, 0f, point.z);
        }
    }
}
