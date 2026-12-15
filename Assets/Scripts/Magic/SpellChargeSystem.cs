using System;
using UnityEngine;

namespace MageArena.Magic
{
    /// <summary>
    /// Pure C# 3-charge spell resource model (shared by runtime & EditMode tests).
    /// - Player starts with 3 independent charges (1 charge = 1 cast of any spell, LMB or RMB).
    /// - Each consumed charge immediately begins recharging independently based on spell complexity:
    ///     1 element  -> 1.00s
    ///     2 elements -> 1.75s
    ///     3 elements -> 2.50s
    /// </summary>
    public class SpellChargeSystem
    {
        public const int MaxCharges = 3;
        public const float Cooldown1Element = 1.0f;
        public const float Cooldown2Elements = 1.75f;
        public const float Cooldown3Elements = 2.5f;

        public struct ChargeSlot
        {
            public float Remaining;
            public float Duration;

            public bool IsReady => Remaining <= 0f;
            public float FillProgress => IsReady ? 1f : (Duration > 0.0001f ? Mathf.Clamp01(1f - Remaining / Duration) : 1f);
        }

        private readonly ChargeSlot[] _slots = new ChargeSlot[MaxCharges];

        public event Action<int> OnChargeConsumed;
        public event Action<int> OnChargeReady;

        public int AvailableCharges
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxCharges; i++)
                {
                    if (_slots[i].IsReady) count++;
                }
                return count;
            }
        }

        public bool HasAvailableCharge => AvailableCharges > 0;

        public ChargeSlot GetSlot(int index)
        {
            if (index < 0 || index >= MaxCharges) return default;
            return _slots[index];
        }

        public static float GetCooldownForElementCount(int elementCount)
        {
            if (elementCount <= 1) return Cooldown1Element;
            if (elementCount == 2) return Cooldown2Elements;
            return Cooldown3Elements;
        }

        public bool TryConsumeCharge(int elementCount)
        {
            float cd = GetCooldownForElementCount(elementCount);
            for (int i = 0; i < MaxCharges; i++)
            {
                if (_slots[i].IsReady)
                {
                    _slots[i].Duration = cd;
                    _slots[i].Remaining = cd;
                    OnChargeConsumed?.Invoke(i);
                    return true;
                }
            }
            return false;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < MaxCharges; i++)
            {
                if (_slots[i].Remaining > 0f)
                {
                    _slots[i].Remaining = Mathf.Max(0f, _slots[i].Remaining - dt);
                    if (_slots[i].Remaining <= 0f)
                    {
                        _slots[i].Duration = 0f;
                        OnChargeReady?.Invoke(i);
                    }
                }
            }
        }

        public void ResetAll()
        {
            for (int i = 0; i < MaxCharges; i++)
            {
                _slots[i].Remaining = 0f;
                _slots[i].Duration = 0f;
            }
        }
    }
}
