using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using MageArena.Magic;
using MageArena.Multiplayer;

namespace MageArena.Tests
{
    public class MagicSystemTests
    {
        private ElementMatrixConfig _cfg;

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<ElementMatrixConfig>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_cfg != null) Object.DestroyImmediate(_cfg);
        }

        [Test]
        public void ComboBuffer_ProducesExactly19UniqueOrderIndependentCombos()
        {
            var unique = new HashSet<string>();
            var elements = new[] { ElementType.Water, ElementType.Storm, ElementType.Flame };

            // 1-element
            foreach (var a in elements)
            {
                var b = new ElementalComboBuffer();
                b.AddElement(a);
                unique.Add(b.GetCanonicalCode());
            }
            // 2-element
            foreach (var a in elements)
                foreach (var bEl in elements)
                {
                    var b = new ElementalComboBuffer();
                    b.AddElement(a);
                    b.AddElement(bEl);
                    unique.Add(b.GetCanonicalCode());
                }
            // 3-element
            foreach (var a in elements)
                foreach (var bEl in elements)
                    foreach (var c in elements)
                    {
                        var b = new ElementalComboBuffer();
                        b.AddElement(a);
                        b.AddElement(bEl);
                        b.AddElement(c);
                        unique.Add(b.GetCanonicalCode());
                    }

            Assert.AreEqual(19, unique.Count);
        }

        [Test]
        public void ComboBuffer_OrderIndependence_12Equals21_AndInvokerFifoShift()
        {
            var b1 = new ElementalComboBuffer();
            b1.AddElement(ElementType.Water);
            b1.AddElement(ElementType.Storm);

            var b2 = new ElementalComboBuffer();
            b2.AddElement(ElementType.Storm);
            b2.AddElement(ElementType.Water);

            Assert.AreEqual("12", b1.GetCanonicalCode());
            Assert.AreEqual(b1.GetCanonicalCode(), b2.GetCanonicalCode());

            // Invoker FIFO: [Water, Storm, Flame] + Water -> [Storm, Flame, Water] -> "123", + Water -> [Flame, Water, Water] -> "113"
            b1.AddElement(ElementType.Flame);
            Assert.AreEqual("123", b1.GetCanonicalCode());

            b1.AddElement(ElementType.Water);
            Assert.AreEqual(3, b1.Count);
            Assert.AreEqual(ElementType.Storm, b1.Slots[0]);
            Assert.AreEqual(ElementType.Flame, b1.Slots[1]);
            Assert.AreEqual(ElementType.Water, b1.Slots[2]);
            Assert.AreEqual("123", b1.GetCanonicalCode());

            b1.AddElement(ElementType.Water);
            Assert.AreEqual("113", b1.GetCanonicalCode());

            b1.Clear();
            Assert.AreEqual(0, b1.Count);
            Assert.AreEqual(string.Empty, b1.GetCanonicalCode());
        }

        [Test]
        public void StatusSystem_OnlyOnePrimaryStatusActiveAtATime()
        {
            var m = new ElementalStatusModel(100f);
            m.ApplyWet(4f);
            Assert.AreEqual(PrimaryStatusType.Wet, m.PrimaryStatus);

            m.ApplyBurning(6f, 3f);
            Assert.AreEqual(PrimaryStatusType.Burning, m.PrimaryStatus);
            Assert.IsFalse(m.HasWet);

            m.ApplyElectrified(2f);
            Assert.AreEqual(PrimaryStatusType.Electrified, m.PrimaryStatus);
            Assert.IsFalse(m.HasBurning);
        }

        [Test]
        public void Matrix_WaterHitsCleanBurningAndElectrified()
        {
            // Clean -> Wet
            var clean = new ElementalStatusModel(100f);
            var rClean = ElementalDamageResolver.ResolveElementHit(clean, _cfg, ElementType.Water, 12f, false);
            Assert.AreEqual(12f, rClean.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.Wet, clean.PrimaryStatus);

            // Burning -> Extinguishes Burning
            var burning = new ElementalStatusModel(100f);
            burning.ApplyBurning(6f, 3f);
            var rBurn = ElementalDamageResolver.ResolveElementHit(burning, _cfg, ElementType.Water, 12f, false);
            Assert.AreEqual(12f, rBurn.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.None, burning.PrimaryStatus);

            // Electrified -> +15 bonus damage (27 total), status NOT removed
            var elec = new ElementalStatusModel(100f);
            elec.ApplyElectrified(2f);
            var rElec = ElementalDamageResolver.ResolveElementHit(elec, _cfg, ElementType.Water, 12f, false);
            Assert.AreEqual(27f, rElec.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.Electrified, elec.PrimaryStatus);
        }

        [Test]
        public void Matrix_StormHitsCleanWetBurningElectrified_AndSymmetrySelfCast()
        {
            // Clean enemy -> 8 dmg + Electrified
            var clean = new ElementalStatusModel(100f);
            var rClean = ElementalDamageResolver.ResolveElementHit(clean, _cfg, ElementType.Storm, 15f, false);
            Assert.AreEqual(8f, rClean.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.Electrified, clean.PrimaryStatus);

            // Wet enemy -> 20 dmg + removes Wet
            var wet = new ElementalStatusModel(100f);
            wet.ApplyWet(4f);
            var rWet = ElementalDamageResolver.ResolveElementHit(wet, _cfg, ElementType.Storm, 15f, false);
            Assert.AreEqual(20f, rWet.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.None, wet.PrimaryStatus);

            // Burning enemy -> 20 dmg + removes Burning
            var burn = new ElementalStatusModel(100f);
            burn.ApplyBurning(6f, 3f);
            var rBurn = ElementalDamageResolver.ResolveElementHit(burn, _cfg, ElementType.Storm, 15f, false);
            Assert.AreEqual(20f, rBurn.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.None, burn.PrimaryStatus);

            // Electrified enemy -> 10 dmg + removes Electrified
            var elec = new ElementalStatusModel(100f);
            elec.ApplyElectrified(2f);
            var rElec = ElementalDamageResolver.ResolveElementHit(elec, _cfg, ElementType.Storm, 15f, false);
            Assert.AreEqual(10f, rElec.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.None, elec.PrimaryStatus);

            // Self-cast Storm on slowed & wet player -> 20 self dmg, removes Wet & all slows
            var self = new ElementalStatusModel(100f);
            self.ApplyWet(4f);
            self.ApplyExternalSlow(0.30f, 3f);
            var rSelf = ElementalDamageResolver.ResolveElementHit(self, _cfg, ElementType.Storm, 8f, true);
            Assert.AreEqual(20f, rSelf.FinalDamage);
            Assert.AreEqual(80f, self.CurrentHp);
            Assert.AreEqual(PrimaryStatusType.None, self.PrimaryStatus);
            Assert.AreEqual(0f, self.GetMaxSlowPercent(_cfg));
        }

        [Test]
        public void Matrix_FlameVsWetSteamAndFireShieldAndBurningFlash()
        {
            // Wet (no shield) -> +10 steam bonus (28), removes Wet, applies Burning
            var wet = new ElementalStatusModel(100f);
            wet.ApplyWet(4f, fireBlockCharges: 0);
            var rWet = ElementalDamageResolver.ResolveElementHit(wet, _cfg, ElementType.Flame, 18f, false);
            Assert.AreEqual(28f, rWet.FinalDamage);
            Assert.AreEqual(PrimaryStatusType.Burning, wet.PrimaryStatus);

            // Wet with 1 fire-block charge (from self-water 1) -> blocks fire hit completely!
            var shielded = new ElementalStatusModel(100f);
            shielded.ApplyWet(4f, fireBlockCharges: 1);
            var rShield = ElementalDamageResolver.ResolveElementHit(shielded, _cfg, ElementType.Flame, 18f, false);
            Assert.IsTrue(rShield.BlockedByWaterShield);
            Assert.AreEqual(0f, rShield.FinalDamage);
            Assert.AreEqual(100f, shielded.CurrentHp);

            // Burning -> +5 flash bonus (23) and extends burning by +3s
            var burning = new ElementalStatusModel(100f);
            burning.ApplyBurning(6f, 2f);
            var rBurn = ElementalDamageResolver.ResolveElementHit(burning, _cfg, ElementType.Flame, 18f, false);
            Assert.AreEqual(23f, rBurn.FinalDamage);
            Assert.AreEqual(5f, burning.PrimaryTimer, 0.01f);
        }

        [Test]
        public void SelfDamage_CanKillPlayerDownToZeroHp()
        {
            var player = new ElementalStatusModel(100f, isImmortal: false);
            player.DealDamage(95f, false, _cfg);
            Assert.AreEqual(5f, player.CurrentHp);

            // Self-cast 20 damage must now kill the player (0 HP, no 1 HP floor!)
            player.DealDamage(20f, true, _cfg);
            Assert.AreEqual(0f, player.CurrentHp);
        }

        [Test]
        public void Slows_DoNotStack_StrongestApplies()
        {
            var m = new ElementalStatusModel(100f);
            m.ApplyWet(4f); // 10%
            Assert.AreEqual(0.10f, m.GetMaxSlowPercent(_cfg), 0.001f);

            m.ApplyExternalSlow(0.30f, 3f); // 30%
            Assert.AreEqual(0.30f, m.GetMaxSlowPercent(_cfg), 0.001f);
            Assert.AreEqual(0.70f, m.GetSpeedMultiplier(_cfg), 0.001f);
        }

        [Test]
        public void Scald113_NotExtinguishedByWater_ClearedByFullCleanse()
        {
            var m = new ElementalStatusModel(100f);
            m.ApplyScald(8f, 3f);
            Assert.IsTrue(m.HasScald);

            // Water hit does NOT extinguish Scald
            ElementalDamageResolver.ResolveElementHit(m, _cfg, ElementType.Water, 12f, false);
            Assert.IsTrue(m.HasScald);

            // Full debuff cleanse (222/333 RMB) removes Scald
            m.RemoveAllDebuffs();
            Assert.IsFalse(m.HasScald);
        }

        [Test]
        public void Incinerate333_DetonatesRemainingBurnOrDealsExplosion()
        {
            var spell = ScriptableObject.CreateInstance<SpellDefinition>();
            spell.lmbBaseDamage = 40f;
            spell.lmbBonusVsWet = 10f;

            // Burning target (10 DPS * 3.5s = 35 remaining)
            var burning = new ElementalStatusModel(100f);
            burning.ApplyBurning(10f, 3.5f);
            var rBurn = ElementalDamageResolver.ResolveIncinerate333Lmb(burning, spell, _cfg);
            Assert.AreEqual(35f, rBurn.FinalDamage, 0.01f);
            Assert.AreEqual(PrimaryStatusType.None, burning.PrimaryStatus);

            // Wet target -> 40 + 10 = 50
            var wet = new ElementalStatusModel(100f);
            wet.ApplyWet(4f);
            var rWet = ElementalDamageResolver.ResolveIncinerate333Lmb(wet, spell, _cfg);
            Assert.AreEqual(50f, rWet.FinalDamage, 0.01f);
            Assert.AreEqual(PrimaryStatusType.None, wet.PrimaryStatus);

            Object.DestroyImmediate(spell);
        }

        [Test]
        public void DataDrivenConfig_ChangingMatrixValueChangesResultImmediately()
        {
            _cfg.waterVsElectrifiedBonus = 99f;
            var elec = new ElementalStatusModel(100f);
            elec.ApplyElectrified(2f);
            var res = ElementalDamageResolver.ResolveElementHit(elec, _cfg, ElementType.Water, 12f, false);
            Assert.AreEqual(111f, res.FinalDamage, 0.01f);

            // Also verify scaldExtinguishableByWater config toggle works immediately
            _cfg.scaldExtinguishableByWater = true;
            elec.ApplyScald(8f, 3f);
            Assert.IsTrue(elec.HasScald);
            ElementalDamageResolver.ResolveElementHit(elec, _cfg, ElementType.Water, 12f, false);
            Assert.IsFalse(elec.HasScald);
        }

        [Test]
        public void Slows_WeakerSlowDoesNotExtendStrongerSlowDuration()
        {
            var m = new ElementalStatusModel(100f);
            m.ApplyExternalSlow(0.30f, 0.5f);
            m.ApplyExternalSlow(0.10f, 5.0f);

            Assert.AreEqual(0.30f, m.GetMaxSlowPercent(_cfg), 0.001f);
            // After 0.6s the 30% slow must expire and drop back to 10%
            m.Tick(0.6f, _cfg);
            Assert.AreEqual(0.10f, m.GetMaxSlowPercent(_cfg), 0.001f);
        }

        [Test]
        public void Trinity123_LmbHealsAnyTarget_AndRmbSelfHealKeepsDebuffs()
        {
            var spell = ScriptableObject.CreateInstance<SpellDefinition>();
            spell.lmbHealAmount = 30f;
            spell.rmbSelfHeal = 20f;

            var target = new ElementalStatusModel(100f);
            target.DealDamage(60f, false, _cfg);
            target.ApplyBurning(6f, 3f);
            Assert.AreEqual(40f, target.CurrentHp, 0.01f);

            // 123 LMB now HEALS whichever player (ally OR enemy) it hits by +30 HP!
            float healed = ElementalDamageResolver.ResolveTrinity123Lmb(target, spell, _cfg);
            Assert.AreEqual(30f, healed, 0.01f);
            Assert.AreEqual(70f, target.CurrentHp, 0.01f);

            // 123 RMB heals +20 HP while keeping Burning intact
            target.Heal(20f, _cfg);
            Assert.AreEqual(90f, target.CurrentHp, 0.01f);
            Assert.AreEqual(PrimaryStatusType.Burning, target.PrimaryStatus);

            Object.DestroyImmediate(spell);
        }

        [Test]
        public void SpellChargeSystem_3IndependentCharges_ComplexityCooldowns_1s_175s_25s()
        {
            var charges = new SpellChargeSystem();
            Assert.AreEqual(3, charges.AvailableCharges);

            // Consume 1-element (1.0s), 2-element (1.75s), 3-element (2.5s)
            Assert.IsTrue(charges.TryConsumeCharge(1));
            Assert.IsTrue(charges.TryConsumeCharge(2));
            Assert.IsTrue(charges.TryConsumeCharge(3));
            Assert.AreEqual(0, charges.AvailableCharges);

            // 4th cast blocked while all 3 charges recover
            Assert.IsFalse(charges.TryConsumeCharge(1));

            // After 1.05s -> 1st charge ready, 2nd & 3rd still recharging
            charges.Tick(1.05f);
            Assert.AreEqual(1, charges.AvailableCharges);
            Assert.IsTrue(charges.GetSlot(0).IsReady);
            Assert.IsFalse(charges.GetSlot(1).IsReady);
            Assert.IsFalse(charges.GetSlot(2).IsReady);

            // After another 0.75s (1.80s total) -> 2nd charge ready
            charges.Tick(0.75f);
            Assert.AreEqual(2, charges.AvailableCharges);
            Assert.IsTrue(charges.GetSlot(1).IsReady);
            Assert.IsFalse(charges.GetSlot(2).IsReady);

            // After another 0.75s (2.55s total) -> all 3 charges ready!
            charges.Tick(0.75f);
            Assert.AreEqual(3, charges.AvailableCharges);
        }

        [Test]
        public void CtfRespawnCalculator_EscalatesAfter3rdDeathUpTo12s_AndLocksTo3sWhenFlagAway()
        {
            Assert.AreEqual(3f, CtfRespawnCalculator.ComputeRespawnSeconds(1, ownFlagAway: false));
            Assert.AreEqual(3f, CtfRespawnCalculator.ComputeRespawnSeconds(2, ownFlagAway: false));
            Assert.AreEqual(3f, CtfRespawnCalculator.ComputeRespawnSeconds(3, ownFlagAway: false));
            Assert.AreEqual(6f, CtfRespawnCalculator.ComputeRespawnSeconds(4, ownFlagAway: false));
            Assert.AreEqual(9f, CtfRespawnCalculator.ComputeRespawnSeconds(5, ownFlagAway: false));
            Assert.AreEqual(12f, CtfRespawnCalculator.ComputeRespawnSeconds(6, ownFlagAway: false));
            Assert.AreEqual(12f, CtfRespawnCalculator.ComputeRespawnSeconds(9, ownFlagAway: false));

            // When own flag is stolen/away, cooldown is immediately locked to 3s regardless of deaths!
            Assert.AreEqual(3f, CtfRespawnCalculator.ComputeRespawnSeconds(6, ownFlagAway: true));
            Assert.AreEqual(3f, CtfRespawnCalculator.ComputeRespawnSeconds(10, ownFlagAway: true));
        }

        [Test]
        public void Incinerate333_IncludesUnflushedBurnAccumAndRespectsWaterFireShield()
        {
            var spell = ScriptableObject.CreateInstance<SpellDefinition>();
            spell.lmbBaseDamage = 40f;
            spell.lmbBonusVsWet = 10f;

            // Tick 0.3s of 10 DPS burn (3 dmg accumulated, not flushed yet; 27 remaining -> total 30!)
            var burning = new ElementalStatusModel(100f);
            burning.ApplyBurning(10f, 3.0f);
            burning.Tick(0.3f, _cfg, 0.5f);
            var res = ElementalDamageResolver.ResolveIncinerate333Lmb(burning, spell, _cfg);
            Assert.AreEqual(30f, res.FinalDamage, 0.05f);
            Assert.AreEqual(PrimaryStatusType.None, burning.PrimaryStatus);

            // Shielded wet target blocks non-burning 333 blast
            var shielded = new ElementalStatusModel(100f);
            shielded.ApplyWet(4f, fireBlockCharges: 1);
            var blockRes = ElementalDamageResolver.ResolveIncinerate333Lmb(shielded, spell, _cfg);
            Assert.IsTrue(blockRes.BlockedByWaterShield);
            Assert.AreEqual(100f, shielded.CurrentHp, 0.01f);

            Object.DestroyImmediate(spell);
        }

        [Test]
        public void Water11Rmb_ExtinguishesTier2BurnAndAppliesWetWith2Shields_AndZeroSelfShock()
        {
            var self = new ElementalStatusModel(100f);
            self.ApplyBurning(10f, 4f, tier: 2);
            ElementalDamageResolver.ResolveElementHit(
                self, _cfg, ElementType.Water, 0f, true,
                customWetDuration: 6f, fireBlockCharges: 2,
                extinguishAnyBurnStrength: true, applyWetAfterExtinguish: true);

            Assert.AreEqual(PrimaryStatusType.Wet, self.PrimaryStatus);
            Assert.AreEqual(2, self.FireBlockCharges);
            Assert.AreEqual(100f, self.CurrentHp, 0.01f);

            // Self-water while Electrified deals 0 self-damage per spec table
            self.ApplyElectrified(2f);
            var elecRes = ElementalDamageResolver.ResolveElementHit(self, _cfg, ElementType.Water, 0f, true);
            Assert.AreEqual(0f, elecRes.FinalDamage, 0.01f);
            Assert.AreEqual(100f, self.CurrentHp, 0.01f);
        }

        [Test]
        public void ThermalShock133_CountsNegativeEffects_CleansesAndGrantsSpeedBuff()
        {
            var m = new ElementalStatusModel(100f);
            Assert.AreEqual(0, m.CountNegativeEffects());

            m.ApplyBurning(6f, 3f);
            Assert.AreEqual(1, m.CountNegativeEffects());

            m.ApplyScald(8f, 3f);
            m.ApplyExternalSlow(0.30f, 3f);
            Assert.AreEqual(3, m.CountNegativeEffects());

            // 35 base + 10 * 3 debuffs = 65 damage, then cleanse all debuffs
            m.DealDamage(35f + m.CountNegativeEffects() * 10f, false, _cfg);
            m.RemoveAllDebuffs();
            Assert.AreEqual(35f, m.CurrentHp, 0.01f);
            Assert.AreEqual(0, m.CountNegativeEffects());

            // RMB grants +20% speed buff for 3.0s
            m.ApplySpeedBuff(0.20f, 3.0f);
            Assert.IsTrue(m.HasSpeedBuff);
            Assert.AreEqual(1.20f, m.GetSpeedMultiplier(_cfg), 0.001f);

            // Expires cleanly after 3.1s
            m.Tick(3.1f, _cfg, 0.5f);
            Assert.IsFalse(m.HasSpeedBuff);
            Assert.AreEqual(1.0f, m.GetSpeedMultiplier(_cfg), 0.001f);
        }
    }
}
