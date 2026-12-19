using System;
using System.Collections.Generic;
using UnityEngine;

namespace MageArena.Magic
{
    /// <summary>
    /// Pure C# combat & status model shared between runtime targets and NUnit unit tests.
    /// Guarantees:
    /// - At most 1 primary elemental status (Wet, Burning, Electrified) at a time.
    /// - Scald (from 113 Boiling Water) is separate and controlled by config.scaldExtinguishableByWater.
    /// - Slows do not stack: only the strongest active slow applies, and weaker slows never extend stronger ones.
    /// - Self-damage can kill the player when config.selfDamageMinHpFloor is 0.
    /// </summary>
    public class ElementalStatusModel
    {
        private struct SlowEntry
        {
            public float Percent;
            public float Remaining;
        }

        public float MaxHp { get; private set; }
        public float CurrentHp { get; private set; }
        public bool IsImmortal { get; set; }

        public void ForceSetHp(float hp)
        {
            CurrentHp = Mathf.Clamp(hp, 0f, MaxHp);
        }

        public PrimaryStatusType PrimaryStatus { get; private set; } = PrimaryStatusType.None;
        public float PrimaryTimer { get; private set; }

        // Wet specifics
        public int FireBlockCharges { get; private set; }

        // Burning specifics
        public float BurnDps { get; private set; }
        public int BurnTier { get; private set; } // 1 = normal, 2 = enhanced (from 33)
        public bool IsBurnSelfInflicted { get; private set; }

        // Scald specifics (113 Boiling Water)
        public bool HasScald => ScaldTimer > 0f;
        public float ScaldTimer { get; private set; }
        public float ScaldDps { get; private set; }

        // External slows (from lava pools / tornado) tracked independently so weaker slows never extend stronger ones
        private readonly List<SlowEntry> _externalSlows = new List<SlowEntry>();
        public float ExternalSlowPercent
        {
            get
            {
                float max = 0f;
                for (int i = 0; i < _externalSlows.Count; i++)
                {
                    if (_externalSlows[i].Remaining > 0f && _externalSlows[i].Percent > max)
                        max = _externalSlows[i].Percent;
                }
                return max;
            }
        }
        public float ExternalSlowTimer
        {
            get
            {
                float max = 0f;
                for (int i = 0; i < _externalSlows.Count; i++)
                {
                    if (_externalSlows[i].Remaining > max) max = _externalSlows[i].Remaining;
                }
                return max;
            }
        }

        // Control, protection & speed buffs
        public float StatusImmunityTimer { get; private set; }
        public float StunTimer { get; private set; }
        public float InvulnerableTimer { get; private set; }
        public float SpeedBuffPercent { get; private set; }
        public float SpeedBuffTimer { get; private set; }

        public bool IsClean => PrimaryStatus == PrimaryStatusType.None;
        public bool HasWet => PrimaryStatus == PrimaryStatusType.Wet;
        public bool HasBurning => PrimaryStatus == PrimaryStatusType.Burning;
        public bool HasElectrified => PrimaryStatus == PrimaryStatusType.Electrified;
        public bool IsStatusImmune => StatusImmunityTimer > 0f;
        public bool IsStunned => StunTimer > 0f;
        public bool IsInvulnerable => InvulnerableTimer > 0f;
        public bool HasSpeedBuff => SpeedBuffTimer > 0f && SpeedBuffPercent > 0f;
        public bool LastDamageWasSelf { get; private set; }
        public float RemainingBurnDamage => HasBurning ? Mathf.Max(0f, BurnDps * PrimaryTimer + _burnTickAccum) : 0f;

        private float _burnTickAccum;
        private float _scaldTickAccum;

        public event Action<DamagePopupInfo> OnPopup;

        public ElementalStatusModel(float maxHp = 100f, bool isImmortal = false)
        {
            MaxHp = Mathf.Max(1f, maxHp);
            CurrentHp = MaxHp;
            IsImmortal = isImmortal;
        }

        public void ResetHealth()
        {
            CurrentHp = MaxHp;
            LastDamageWasSelf = false;
        }

        public void ApplyWet(float duration, int fireBlockCharges = 0, bool ignoreImmunity = false)
        {
            if (!ignoreImmunity && IsStatusImmune) return;

            if (PrimaryStatus == PrimaryStatusType.Wet)
            {
                PrimaryTimer = Mathf.Max(PrimaryTimer, duration);
                FireBlockCharges = Mathf.Max(FireBlockCharges, fireBlockCharges);
                return;
            }

            ClearPrimaryStatus();
            PrimaryStatus = PrimaryStatusType.Wet;
            PrimaryTimer = Mathf.Max(0.1f, duration);
            FireBlockCharges = Mathf.Max(0, fireBlockCharges);
        }

        public void ApplyBurning(float dps, float duration, int tier = 1, bool isSelfInflicted = false, bool ignoreImmunity = false)
        {
            if (!ignoreImmunity && IsStatusImmune) return;

            if (PrimaryStatus == PrimaryStatusType.Burning)
            {
                BurnDps = Mathf.Max(BurnDps, dps);
                BurnTier = Mathf.Max(BurnTier, tier);
                PrimaryTimer = Mathf.Max(PrimaryTimer, duration);
                IsBurnSelfInflicted = IsBurnSelfInflicted && isSelfInflicted;
                return;
            }

            ClearPrimaryStatus();
            PrimaryStatus = PrimaryStatusType.Burning;
            BurnDps = Mathf.Max(0f, dps);
            BurnTier = Mathf.Max(1, tier);
            PrimaryTimer = Mathf.Max(0.1f, duration);
            IsBurnSelfInflicted = isSelfInflicted;
            _burnTickAccum = 0f;
        }

        public void ExtendBurning(float extraSeconds, float maxDurationCap = 0f)
        {
            if (!HasBurning) return;
            PrimaryTimer += extraSeconds;
            if (maxDurationCap > 0f)
            {
                PrimaryTimer = Mathf.Min(PrimaryTimer, maxDurationCap);
            }
        }

        public void ApplyElectrified(float duration, bool ignoreImmunity = false)
        {
            if (!ignoreImmunity && IsStatusImmune) return;

            if (PrimaryStatus == PrimaryStatusType.Electrified)
            {
                PrimaryTimer = Mathf.Max(PrimaryTimer, duration);
                return;
            }

            ClearPrimaryStatus();
            PrimaryStatus = PrimaryStatusType.Electrified;
            PrimaryTimer = Mathf.Max(0.1f, duration);
        }

        public void ApplyScald(float dps, float duration, bool ignoreImmunity = false)
        {
            if (!ignoreImmunity && IsStatusImmune) return;
            ScaldDps = Mathf.Max(ScaldDps, dps);
            ScaldTimer = Mathf.Max(ScaldTimer, duration);
        }

        public bool RemoveScald()
        {
            if (!HasScald) return false;
            ScaldTimer = 0f;
            ScaldDps = 0f;
            _scaldTickAccum = 0f;
            return true;
        }

        public void ApplyExternalSlow(float slowPercent, float duration)
        {
            if (IsStatusImmune || slowPercent <= 0f || duration <= 0f) return;
            float clamped = Mathf.Clamp(slowPercent, 0f, 0.9f);
            for (int i = 0; i < _externalSlows.Count; i++)
            {
                if (Mathf.Abs(_externalSlows[i].Percent - clamped) < 0.001f)
                {
                    var e = _externalSlows[i];
                    e.Remaining = Mathf.Max(e.Remaining, duration);
                    _externalSlows[i] = e;
                    return;
                }
            }
            _externalSlows.Add(new SlowEntry { Percent = clamped, Remaining = duration });
        }

        public void ApplyStun(float duration)
        {
            if (duration <= 0f) return;
            StunTimer = Mathf.Max(StunTimer, duration);
        }

        public void ApplyStatusImmunity(float duration)
        {
            if (duration <= 0f) return;
            StatusImmunityTimer = Mathf.Max(StatusImmunityTimer, duration);
        }

        public void ApplyInvulnerability(float duration)
        {
            if (duration <= 0f) return;
            InvulnerableTimer = Mathf.Max(InvulnerableTimer, duration);
        }

        public void ApplySpeedBuff(float bonusPercent, float duration)
        {
            if (bonusPercent <= 0f || duration <= 0f) return;
            SpeedBuffPercent = Mathf.Max(SpeedBuffPercent, bonusPercent);
            SpeedBuffTimer = Mathf.Max(SpeedBuffTimer, duration);
        }

        /// <summary>
        /// Counts distinct active negative status effects on this target (used by 133 Thermal Shock bonus damage).
        /// </summary>
        public int CountNegativeEffects()
        {
            int count = 0;
            if (PrimaryStatus != PrimaryStatusType.None) count++;
            if (HasScald) count++;
            if (IsStunned) count++;
            if (ExternalSlowPercent > 0.001f) count++;
            return count;
        }

        public bool ConsumeFireBlockCharge()
        {
            if (HasWet && FireBlockCharges > 0)
            {
                FireBlockCharges--;
                if (FireBlockCharges <= 0)
                {
                    ClearPrimaryStatus();
                }
                return true;
            }
            return false;
        }

        public bool RemoveBurning(bool canExtinguishEnhanced = true, ElementMatrixConfig cfg = null)
        {
            if (!HasBurning) return false;
            if (BurnTier > 1 && !canExtinguishEnhanced)
            {
                // Downgrade enhanced burn to normal tier using config defaults
                float normalDps = cfg != null ? cfg.burningDefaultDps : 6f;
                float halfDur = cfg != null ? cfg.burningDefaultDuration * 0.5f : 1.5f;
                BurnTier = 1;
                BurnDps = Mathf.Min(BurnDps, normalDps);
                PrimaryTimer = Mathf.Min(PrimaryTimer, halfDur);
                return false;
            }
            ClearPrimaryStatus();
            return true;
        }

        public bool RemoveWet()
        {
            if (!HasWet) return false;
            ClearPrimaryStatus();
            return true;
        }

        public bool RemoveElectrified()
        {
            if (!HasElectrified) return false;
            ClearPrimaryStatus();
            return true;
        }

        public void RemoveAllSlows()
        {
            _externalSlows.Clear();
        }

        public void RemoveAllDebuffs()
        {
            ClearPrimaryStatus();
            RemoveScald();
            RemoveAllSlows();
            StunTimer = 0f;
        }

        public void ClearPrimaryStatus()
        {
            PrimaryStatus = PrimaryStatusType.None;
            PrimaryTimer = 0f;
            FireBlockCharges = 0;
            BurnDps = 0f;
            BurnTier = 1;
            IsBurnSelfInflicted = false;
            _burnTickAccum = 0f;
        }

        /// <summary>
        /// Slows do not stack: returns only the strongest active slow percentage.
        /// </summary>
        public float GetMaxSlowPercent(ElementMatrixConfig cfg)
        {
            float statusSlow = 0f;
            if (cfg != null)
            {
                if (HasWet) statusSlow = cfg.wetSlowPercent;
                else if (HasElectrified) statusSlow = cfg.electrifiedSlowPercent;
            }

            return Mathf.Max(statusSlow, ExternalSlowPercent);
        }

        public float GetSpeedMultiplier(ElementMatrixConfig cfg)
        {
            float slowMult = Mathf.Clamp(1f - GetMaxSlowPercent(cfg), 0.1f, 1f);
            float buffMult = HasSpeedBuff ? (1f + SpeedBuffPercent) : 1f;
            return Mathf.Clamp(slowMult * buffMult, 0.1f, 2.0f);
        }

        public float DealDamage(float amount, bool isSelfDamage, ElementMatrixConfig cfg, Color? popupColor = null, string tag = null)
        {
            if (amount <= 0f || IsInvulnerable) return 0f;

            float minFloor = isSelfDamage ? (cfg != null ? cfg.selfDamageMinHpFloor : 0f) : 0f;

            if (IsImmortal)
            {
                OnPopup?.Invoke(new DamagePopupInfo
                {
                    Amount = amount,
                    Color = popupColor ?? Color.white,
                    Tag = tag,
                    IsHeal = false
                });
                return amount;
            }

            float nextHp = CurrentHp - amount;
            if (isSelfDamage && nextHp < minFloor)
            {
                nextHp = Mathf.Min(CurrentHp, minFloor);
            }
            else if (nextHp < 0f)
            {
                nextHp = 0f;
            }

            float applied = Mathf.Max(0f, CurrentHp - nextHp);
            CurrentHp = nextHp;

            if (applied > 0f)
            {
                LastDamageWasSelf = isSelfDamage;
                OnPopup?.Invoke(new DamagePopupInfo
                {
                    Amount = applied,
                    Color = popupColor ?? Color.white,
                    Tag = tag,
                    IsHeal = false
                });
            }
            return applied;
        }

        public float Heal(float amount, ElementMatrixConfig cfg)
        {
            if (amount <= 0f) return 0f;
            float before = CurrentHp;
            CurrentHp = Mathf.Min(MaxHp, CurrentHp + amount);
            float healed = CurrentHp - before;
            OnPopup?.Invoke(new DamagePopupInfo
            {
                Amount = amount,
                Color = cfg != null ? cfg.healColor : Color.green,
                Tag = "HEAL",
                IsHeal = true
            });
            return healed;
        }

        public float Tick(float dt, ElementMatrixConfig cfg, float dotPopupInterval = 0.5f)
        {
            if (dt <= 0f) return 0f;

            float totalDot = 0f;

            if (StatusImmunityTimer > 0f) StatusImmunityTimer = Mathf.Max(0f, StatusImmunityTimer - dt);
            if (StunTimer > 0f) StunTimer = Mathf.Max(0f, StunTimer - dt);
            if (InvulnerableTimer > 0f) InvulnerableTimer = Mathf.Max(0f, InvulnerableTimer - dt);
            if (SpeedBuffTimer > 0f)
            {
                SpeedBuffTimer = Mathf.Max(0f, SpeedBuffTimer - dt);
                if (SpeedBuffTimer <= 0f) SpeedBuffPercent = 0f;
            }

            for (int i = _externalSlows.Count - 1; i >= 0; i--)
            {
                var s = _externalSlows[i];
                s.Remaining -= dt;
                if (s.Remaining <= 0f) _externalSlows.RemoveAt(i);
                else _externalSlows[i] = s;
            }

            if (PrimaryStatus != PrimaryStatusType.None)
            {
                float step = Mathf.Min(dt, PrimaryTimer);
                if (PrimaryStatus == PrimaryStatusType.Burning && BurnDps > 0f)
                {
                    float burnDmg = BurnDps * step;
                    _burnTickAccum += burnDmg;
                    if (_burnTickAccum >= BurnDps * dotPopupInterval || PrimaryTimer - step <= 0.0001f)
                    {
                        float toDeal = _burnTickAccum;
                        _burnTickAccum = 0f;
                        totalDot += DealDamage(toDeal, IsBurnSelfInflicted, cfg, cfg != null ? cfg.flameColor : new Color(1f, 0.45f, 0.1f), "BURN");
                    }
                }

                PrimaryTimer -= dt;
                if (PrimaryTimer <= 0f)
                {
                    ClearPrimaryStatus();
                }
            }

            if (ScaldTimer > 0f)
            {
                float step = Mathf.Min(dt, ScaldTimer);
                float scaldDmg = ScaldDps * step;
                _scaldTickAccum += scaldDmg;
                if (_scaldTickAccum >= ScaldDps * dotPopupInterval || ScaldTimer - step <= 0.0001f)
                {
                    float toDeal = _scaldTickAccum;
                    _scaldTickAccum = 0f;
                    totalDot += DealDamage(toDeal, false, cfg, new Color(1f, 0.6f, 0.35f), "SCALD");
                }

                ScaldTimer -= dt;
                if (ScaldTimer <= 0f)
                {
                    RemoveScald();
                }
            }

            return totalDot;
        }
    }
}
