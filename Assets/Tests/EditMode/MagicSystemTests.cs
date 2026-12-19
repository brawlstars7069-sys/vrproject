using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using MageArena.Audio;
using MageArena.Magic;
using MageArena.Multiplayer;
using MageArena.UI;
using MageArena.Visuals;
using MageArena.World;
using Unity.Collections;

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

        [Test]
        public void Telekinesis113_PropDamageScalesBySpeedAndCapsAt100Table_50Chair_20Small()
        {
            // Gentle push below 5 m/s -> 0 damage for all prop classes
            Assert.AreEqual(0f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Table, 4.2f), 0.001f);
            Assert.AreEqual(0f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Chair, 4.9f), 0.001f);
            Assert.AreEqual(0f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Small, 3.0f), 0.001f);

            // Mid-speed hit scales proportionally between 20% and 100% of cap
            float midTable = MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Table, 14f);
            Assert.Greater(midTable, 40f);
            Assert.Less(midTable, 85f);

            // Max / excessive speed strictly capped at Table=100, Chair=50, Small=20
            Assert.AreEqual(100f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Table, 24f), 0.01f);
            Assert.AreEqual(100f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Table, 99f), 0.01f);
            Assert.AreEqual(50f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Chair, 29f), 0.01f);
            Assert.AreEqual(50f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Chair, 99f), 0.01f);
            Assert.AreEqual(20f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Small, 34f), 0.01f);
            Assert.AreEqual(20f, MageArena.World.PhysicalProp.ComputeImpactDamage(MageArena.World.PropWeightClass.Small, 99f), 0.01f);

            // Tables heavier than chairs, chairs heavier than small props
            Assert.Greater(MageArena.World.PhysicalProp.GetDefaultMassForClass(MageArena.World.PropWeightClass.Table),
                MageArena.World.PhysicalProp.GetDefaultMassForClass(MageArena.World.PropWeightClass.Chair));
            Assert.Greater(MageArena.World.PhysicalProp.GetDefaultMassForClass(MageArena.World.PropWeightClass.Chair),
                MageArena.World.PhysicalProp.GetDefaultMassForClass(MageArena.World.PropWeightClass.Small));
        }

        [Test]
        public void MapPlayableBounds_ClampsOutOfBoundsCoordinatesSafelyInsideArena()
        {
            var bounds = new Bounds(new Vector3(0f, 10f, -10f), new Vector3(60f, 20f, 180f));
            Vector3 clamped = MageArena.World.MapPlayableBounds.ClampPointToBounds(new Vector3(120f, -50f, -300f), bounds, 1.0f);
            Assert.AreEqual(29f, clamped.x, 0.01f);
            Assert.AreEqual(0f, clamped.y, 0.01f);
            Assert.AreEqual(-99f, clamped.z, 0.01f);
        }

        [Test]
        public void CtfStolenFlagSpeedBuff_GrantsExactlyPlus10PercentWhenFlagStolen()
        {
            Assert.AreEqual(1.00f, CtfRespawnCalculator.ComputeStolenFlagSpeedMultiplier(false), 0.0001f);
            Assert.AreEqual(1.10f, CtfRespawnCalculator.ComputeStolenFlagSpeedMultiplier(true), 0.0001f);
        }

        [Test]
        public void MatchStartCountdown_ConstantsMatch11sTotalAnd3sPlayerPhase()
        {
            Assert.AreEqual(11.0f, MatchStartCountdownController.TotalMatchStartSeconds, 0.001f);
            Assert.AreEqual(3.0f, MatchStartCountdownController.PlayerCameraPhaseSeconds, 0.001f);
        }

        [Test]
        public void MatchAnnouncerAudio_All12VoiceClipsLoadCleanly_AndRandomPickersStayInBounds()
        {
            var allLines = new[]
            {
                AnnouncerLine.MatchStart,
                AnnouncerLine.MatchEnd,
                AnnouncerLine.FirstBlood,
                AnnouncerLine.Kill1,
                AnnouncerLine.Kill2,
                AnnouncerLine.Kill3,
                AnnouncerLine.Death1,
                AnnouncerLine.Death2,
                AnnouncerLine.Suicide,
                AnnouncerLine.FriendlyFire,
                AnnouncerLine.FlagStolenEnemy,
                AnnouncerLine.FlagTakenAlly
            };

            foreach (var line in allLines)
            {
                var clip = MatchAnnouncerAudio.LoadClip(line);
                Assert.IsNotNull(clip, $"Announcer clip for {line} failed to load from Resources/Audio/Announcer!");
                Assert.Greater(clip.length, 0.5f, $"Announcer clip for {line} has unexpectedly short duration!");
            }

            Assert.AreEqual(AnnouncerLine.Kill1, MatchAnnouncerAudio.PickRandomKillLine(0.05f));
            Assert.AreEqual(AnnouncerLine.Kill2, MatchAnnouncerAudio.PickRandomKillLine(0.50f));
            Assert.AreEqual(AnnouncerLine.Kill3, MatchAnnouncerAudio.PickRandomKillLine(0.95f));
            Assert.AreEqual(AnnouncerLine.Death1, MatchAnnouncerAudio.PickRandomDeathLine(0.10f));
            Assert.AreEqual(AnnouncerLine.Death2, MatchAnnouncerAudio.PickRandomDeathLine(0.85f));
        }

        [Test]
        public void Telekinesis113_LaunchedCorpseDealsSpeedScaledDamageUpTo50()
        {
            Assert.AreEqual(0f, MageArena.Visuals.MageRagdollCorpse.ComputeImpactDamage(4.5f), 0.001f);
            float mid = MageArena.Visuals.MageRagdollCorpse.ComputeImpactDamage(16f);
            Assert.Greater(mid, 20f);
            Assert.Less(mid, 45f);
            Assert.AreEqual(50f, MageArena.Visuals.MageRagdollCorpse.ComputeImpactDamage(30f), 0.01f);
            Assert.AreEqual(50f, MageArena.Visuals.MageRagdollCorpse.ComputeImpactDamage(80f), 0.01f);
        }

        [Test]
        public void ElementalStatusModel_TracksLastDamageWasSelf_ForAccurateSuicideDetection()
        {
            var m = new ElementalStatusModel(100f);
            // Enemy deals 90 damage first
            m.DealDamage(90f, isSelfDamage: false, _cfg);
            Assert.IsFalse(m.LastDamageWasSelf);
            Assert.AreEqual(10f, m.CurrentHp, 0.01f);

            // Player then slams a prop into themselves via 113 RMB (20 self damage) -> dies by suicide!
            m.DealDamage(20f, isSelfDamage: true, _cfg);
            Assert.IsTrue(m.LastDamageWasSelf);
            Assert.AreEqual(0f, m.CurrentHp, 0.01f);

            m.ResetHealth();
            Assert.IsFalse(m.LastDamageWasSelf);
        }

        [Test]
        public void NetworkGameManager_ParsesRadminIpAndOptionalPortCleanly()
        {
            Assert.IsTrue(NetworkGameManager.TryParseEndpointInput("26.45.120.8", 7777, out string ip1, out ushort port1));
            Assert.AreEqual("26.45.120.8", ip1);
            Assert.AreEqual(7777, port1);

            Assert.IsTrue(NetworkGameManager.TryParseEndpointInput(" 26.45.120.8:8888 ", 7777, out string ip2, out ushort port2));
            Assert.AreEqual("26.45.120.8", ip2);
            Assert.AreEqual(8888, port2);

            Assert.IsTrue(NetworkGameManager.TryParseEndpointInput("localhost", 7777, out string ip3, out ushort port3));
            Assert.AreEqual("127.0.0.1", ip3);
            Assert.AreEqual(7777, port3);

            Assert.IsFalse(NetworkGameManager.TryParseEndpointInput("not_an_ip", 7777, out _, out _));
        }

        [Test]
        public void ClubKothZone_Awards1PerSecInsideClub_2PerSecAtDjBooth_And0OutsideOrDead()
        {
            Assert.AreEqual(0f, ClubKothZone.ComputeKothRatePerSecond(isAlive: false, isInsideClub: true, isDjing: false), 0.001f);
            Assert.AreEqual(0f, ClubKothZone.ComputeKothRatePerSecond(isAlive: false, isInsideClub: true, isDjing: true), 0.001f);
            Assert.AreEqual(0f, ClubKothZone.ComputeKothRatePerSecond(isAlive: true, isInsideClub: false, isDjing: false), 0.001f);
            Assert.AreEqual(1.0f, ClubKothZone.ComputeKothRatePerSecond(isAlive: true, isInsideClub: true, isDjing: false), 0.001f);
            Assert.AreEqual(2.0f, ClubKothZone.ComputeKothRatePerSecond(isAlive: true, isInsideClub: true, isDjing: true), 0.001f);
            Assert.AreEqual(2.0f, ClubKothZone.ComputeKothRatePerSecond(isAlive: true, isInsideClub: false, isDjing: true), 0.001f);
        }

        [Test]
        public void ClubKothZone_SelectsWinnerByScoreThenKillsAndDetectsTies()
        {
            var roster = new List<NetworkPlayerData>
            {
                new NetworkPlayerData { ClientId = 1, PlayerName = new FixedString32Bytes("Alice"), Score = 45, Kills = 2, Deaths = 3 },
                new NetworkPlayerData { ClientId = 2, PlayerName = new FixedString32Bytes("Cobain"), Score = 88, Kills = 1, Deaths = 4 },
                new NetworkPlayerData { ClientId = 3, PlayerName = new FixedString32Bytes("Bob"), Score = 88, Kills = 0, Deaths = 1 }
            };
            Assert.AreEqual("Cobain", ClubKothZone.SelectKothWinnerName(roster));

            var tied = new List<NetworkPlayerData>
            {
                new NetworkPlayerData { ClientId = 1, PlayerName = new FixedString32Bytes("A"), Score = 50, Kills = 3, Deaths = 2 },
                new NetworkPlayerData { ClientId = 2, PlayerName = new FixedString32Bytes("B"), Score = 50, Kills = 3, Deaths = 2 }
            };
            Assert.AreEqual("Ничья", ClubKothZone.SelectKothWinnerName(tied));
        }

        [Test]
        public void ClubAtmosphere_EvaluatesAll4SpotlightModesCleanly()
        {
            // Mode 0: Normal — steady lit intensity
            float n0 = ClubAtmosphereController.EvaluateSpotlightIntensity(ClubLightMode.Normal, 0, 0, 1.0f, 0.5f, 0.5f, true);
            Assert.Greater(n0, 0.7f);

            // Mode 1: Alternating — opposite groups must have one strictly ON and one strictly OFF!
            float a0 = ClubAtmosphereController.EvaluateSpotlightIntensity(ClubLightMode.Alternating, 0, 0, 0.1f, 0.4f, 0.4f, true);
            float a1 = ClubAtmosphereController.EvaluateSpotlightIntensity(ClubLightMode.Alternating, 1, 1, 0.1f, 0.4f, 0.4f, true);
            Assert.Greater(a0, 1.0f);
            Assert.AreEqual(0f, a1, 0.001f);

            // Mode 2: FastStrobe — rapid high/low contrast
            float sHi = ClubAtmosphereController.EvaluateSpotlightIntensity(ClubLightMode.FastStrobe, 0, 0, 0.0f, 0.5f, 0.5f, true);
            float sLo = ClubAtmosphereController.EvaluateSpotlightIntensity(ClubLightMode.FastStrobe, 0, 0, 0.07f, 0.5f, 0.5f, true);
            Assert.Greater(sHi, 1.2f);
            Assert.Less(sLo, 0.1f);

            // Mode 3: BassSync — dim at low bass, bright explosion on heavy bass hit!
            float bQuiet = ClubAtmosphereController.EvaluateSpotlightIntensity(ClubLightMode.BassSync, 0, 0, 1.0f, 0.05f, 0.0f, true);
            float bDrop = ClubAtmosphereController.EvaluateSpotlightIntensity(ClubLightMode.BassSync, 0, 0, 1.0f, 0.95f, 1.0f, true);
            Assert.Less(bQuiet, 0.15f);
            Assert.Greater(bDrop, 1.7f);
        }

        [Test]
        public void VolumeProfiles_HavePersistedNonNullSubAssetsOnDisk()
        {
            void AssertProfilePersisted(string assetPath, int minComponents, params string[] requiredTypeNames)
            {
                var main = UnityEditor.AssetDatabase.LoadMainAssetAtPath(assetPath);
                Assert.IsNotNull(main, $"{assetPath} missing!");

                var so = new UnityEditor.SerializedObject(main);
                var compsProp = so.FindProperty("components");
                Assert.IsNotNull(compsProp, $"{assetPath} missing 'components' property!");
                Assert.GreaterOrEqual(compsProp.arraySize, minComponents, $"{assetPath} lost its serialized VolumeComponents!");

                var foundTypes = new System.Collections.Generic.HashSet<string>();
                for (int i = 0; i < compsProp.arraySize; i++)
                {
                    var obj = compsProp.GetArrayElementAtIndex(i).objectReferenceValue;
                    Assert.IsNotNull(obj, $"Null VolumeComponent sub-asset at index {i} in {assetPath}!");
                    foundTypes.Add(obj.GetType().Name);
                }

                foreach (string req in requiredTypeNames)
                {
                    Assert.IsTrue(foundTypes.Contains(req), $"{assetPath} missing required VolumeComponent '{req}'!");
                }
            }

            AssertProfilePersisted("Assets/Configs/NightClubVolumeProfile.asset", 7,
                "Tonemapping", "ColorAdjustments", "ShadowsMidtonesHighlights", "WhiteBalance", "Bloom", "Vignette", "FilmGrain");
            AssertProfilePersisted("Assets/Configs/DarkFantasy_VolumeProfile.asset", 5,
                "Tonemapping", "ColorAdjustments");
            AssertProfilePersisted("Assets/Configs/AlchemyMenu_VolumeProfile.asset", 5,
                "Tonemapping", "ColorAdjustments");
        }

        [Test]
        public void NetworkMagePlayerPrefab_AlwaysAnimatesAndNeverStaysInTPose()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NetworkMagePlayer.prefab");
            Assert.IsNotNull(prefab, "NetworkMagePlayer.prefab missing!");

            var inst = Object.Instantiate(prefab);
            try
            {
                var mv = inst.transform.Find("MageVisual");
                Assert.IsNotNull(mv, "MageVisual missing on NetworkMagePlayer!");
                var anim = mv.GetComponent<Animator>();
                Assert.IsNotNull(anim);
                Assert.AreEqual(AnimatorCullingMode.AlwaysAnimate, anim.cullingMode, "Animator must use AlwaysAnimate so offscreen/1P players never freeze in T-pose!");
                Assert.IsFalse(anim.applyRootMotion);
                Assert.IsNotNull(anim.avatar);
                Assert.IsTrue(anim.avatar.isValid && anim.isHuman);
                Assert.IsNotNull(anim.runtimeAnimatorController);

                foreach (var smr in mv.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Assert.IsTrue(smr.updateWhenOffscreen, $"SMR '{smr.name}' must have updateWhenOffscreen=true!");
                }

                // Evaluate Idle and verify arms drop out of T-pose (Y < -0.55)
                anim.SetBool("IsGrounded", true);
                anim.SetFloat("Speed", 0f);
                anim.SetFloat("MoveX", 0f);
                anim.SetFloat("MoveY", 0f);
                anim.Update(0.05f);
                anim.Update(0.05f);

                var lArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                var lFore = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                var rArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                var rFore = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Vector3 lDir = (lFore.position - lArm.position).normalized;
                Vector3 rDir = (rFore.position - rArm.position).normalized;
                Assert.Less(lDir.y, -0.55f, $"Left arm remained near T-pose: {lDir}");
                Assert.Less(rDir.y, -0.55f, $"Right arm remained near T-pose: {rDir}");
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        [Test]
        public void ElementMatrixConfigAsset_AllowsSelfKillToZeroHp_AndKeepsCurrentSpells()
        {
            var cfg = UnityEditor.AssetDatabase.LoadAssetAtPath<ElementMatrixConfig>("Assets/Configs/Magic/ElementMatrixConfig.asset");
            Assert.IsNotNull(cfg, "ElementMatrixConfig.asset missing!");
            Assert.AreEqual(0f, cfg.selfDamageMinHpFloor, 0.001f, "selfDamageMinHpFloor must be 0 so players can kill themselves in all modes!");

            var model = new ElementalStatusModel(cfg.playerMaxHp, false);
            model.DealDamage(cfg.playerMaxHp + 20f, isSelfDamage: true, cfg, Color.red, "SELF");
            Assert.AreEqual(0f, model.CurrentHp, 0.001f, "Lethal self-damage must drop player HP all the way to 0!");

            var sp133 = UnityEditor.AssetDatabase.LoadAssetAtPath<SpellDefinition>("Assets/Configs/Magic/Spells/Spell_133.asset");
            Assert.IsNotNull(sp133);
            Assert.AreEqual("Термический шок", sp133.displayName, "Spell_133 must remain Термический шок!");
            var sp123 = UnityEditor.AssetDatabase.LoadAssetAtPath<SpellDefinition>("Assets/Configs/Magic/Spells/Spell_123.asset");
            Assert.IsNotNull(sp123);
            Assert.AreEqual(30f, sp123.lmbHealAmount, 0.01f);
        }

        [Test]
        public void NightClubArena_DjStandPoint_ClearOfBoothColliderAndHasPhysicalProps()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
                "Assets/Scenes/NightClubArenaScene.unity",
                UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                Assert.IsTrue(scene.IsValid(), "Failed to open NightClubArenaScene.unity!");

                // 1. Verify DJ_StandPoint has clean clearance behind Col_DJ_Booth (no 60Hz CharacterController overlap/shake!)
                BoxCollider boothCol = null;
                Transform standTr = null;
                var props = new List<PhysicalProp>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var bc in root.GetComponentsInChildren<BoxCollider>(true))
                    {
                        if (bc.gameObject.name == "Col_DJ_Booth") boothCol = bc;
                    }
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name == "DJ_StandPoint") standTr = t;
                    }
                    props.AddRange(root.GetComponentsInChildren<PhysicalProp>(true));
                }

                Assert.IsNotNull(boothCol, "Col_DJ_Booth missing in NightClubArenaScene!");
                Assert.IsNotNull(standTr, "DJ_StandPoint missing in NightClubArenaScene!");
                Physics.SyncTransforms();
                float zClearance = standTr.position.z - boothCol.bounds.max.z;
                Assert.GreaterOrEqual(zClearance, 0.55f,
                    $"DJ_StandPoint Z clearance behind Col_DJ_Booth is only {zClearance:F3}m (must be >= 0.55m for player radius+skinWidth 0.48m)!");

                // 2. Verify all interactive NightClub props are dynamic networked PhysicalProps across Table/Chair/Small classes
                Assert.GreaterOrEqual(props.Count, 35, $"Expected >= 35 PhysicalProps in NightClubArenaScene, found {props.Count}!");
                var ids = new HashSet<int>();
                int tables = 0, chairs = 0, smalls = 0;
                foreach (var p in props)
                {
                    Assert.GreaterOrEqual(p.PropId, 0, $"Invalid negative PropId on {p.name}");
                    Assert.IsTrue(ids.Add(p.PropId), $"Duplicate PropId {p.PropId} on {p.name}");

                    var rb = p.GetComponent<Rigidbody>();
                    Assert.IsNotNull(rb, $"Missing Rigidbody on {p.name}");
                    Assert.IsFalse(rb.isKinematic, $"Rigidbody must be dynamic (non-kinematic) on {p.name}");
                    Assert.AreEqual(PhysicalProp.GetDefaultMassForClass(p.WeightClass), rb.mass, 0.01f, $"Mass mismatch on {p.name}");

                    // Ensure NO nested Rigidbody parent (prevents PhysX freeze/explosion!)
                    var parentRb = p.transform.parent != null ? p.transform.parent.GetComponentInParent<Rigidbody>() : null;
                    Assert.IsNull(parentRb, $"PhysicalProp {p.name} must NOT be parented under another Rigidbody ({parentRb?.name})!");

                    var col = p.GetComponent<BoxCollider>();
                    Assert.IsNotNull(col, $"PhysicalProp {p.name} must have a clean fitted BoxCollider!");
                    Assert.IsFalse(col.isTrigger, $"PhysicalProp {p.name} BoxCollider must not be a trigger!");

                    if (p.WeightClass == PropWeightClass.Table) tables++;
                    else if (p.WeightClass == PropWeightClass.Chair) chairs++;
                    else smalls++;
                }

                Assert.GreaterOrEqual(tables, 5, "Expected heavy Table props both indoors and outdoors!");
                Assert.GreaterOrEqual(chairs, 10, "Expected medium Chair/Bench/BarrelCluster props!");
                Assert.GreaterOrEqual(smalls, 20, "Expected light Small props (potions, jugs, chests, buckets, etc.)!");
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
