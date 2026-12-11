using UnityEngine;

namespace MageArena.Magic
{
    /// <summary>
    /// Data-driven elemental interaction resolver.
    /// Every numeric rule is read from ElementMatrixConfig and SpellDefinition (no hardcoded magic numbers).
    /// Applies symmetrically to enemy hits (LMB) and self-casts (RMB).
    /// </summary>
    public static class ElementalDamageResolver
    {
        public static ElementHitResolution ResolveElementHit(
            ElementalStatusModel target,
            ElementMatrixConfig cfg,
            ElementType element,
            float baseDamage,
            bool isSelfCast,
            float customBurnDps = -1f,
            float customBurnDuration = -1f,
            float customBurnExtendMax = 0f,
            int burnTier = 1,
            float customWetDuration = -1f,
            int fireBlockCharges = 0,
            float customSteamBonus = -1f,
            float customBurningFlashBonus = -1f,
            float customWaterVsElectrifiedBonus = -1f,
            float customStormVsClean = -1f,
            float customStormVsWetOrBurn = -1f,
            float customStormVsElectrified = -1f,
            bool extinguishAnyBurnStrength = true,
            bool applyWetOnClean = true,
            bool applyWetAfterExtinguish = false,
            bool applyBurnOnHit = true)
        {
            var res = new ElementHitResolution
            {
                FinalDamage = baseDamage,
                FeedbackColor = GetElementColor(cfg, element)
            };

            if (target == null || cfg == null) return res;
            if (target.IsInvulnerable)
            {
                res.FinalDamage = 0f;
                res.ReactionLabel = "IMMUNE";
                return res;
            }

            float burnDps = customBurnDps >= 0f ? customBurnDps : cfg.burningDefaultDps;
            float burnDur = customBurnDuration >= 0f ? customBurnDuration : cfg.burningDefaultDuration;
            float wetDur = customWetDuration >= 0f ? customWetDuration : cfg.wetDefaultDuration;
            float steamBonus = customSteamBonus >= 0f ? customSteamBonus : cfg.flameVsWetSteamBonus;
            float flashBonus = customBurningFlashBonus >= 0f ? customBurningFlashBonus : cfg.flameVsBurningFlashBonus;
            float waterShockBonus = customWaterVsElectrifiedBonus >= 0f ? customWaterVsElectrifiedBonus : cfg.waterVsElectrifiedBonus;

            float stormClean = customStormVsClean >= 0f ? customStormVsClean : cfg.stormVsCleanDamage;
            float stormReaction = customStormVsWetOrBurn >= 0f ? customStormVsWetOrBurn : cfg.stormVsWetOrBurningDamage;
            float stormElec = customStormVsElectrified >= 0f ? customStormVsElectrified : cfg.stormVsElectrifiedDamage;

            switch (element)
            {
                case ElementType.Water:
                    if (cfg.scaldExtinguishableByWater)
                    {
                        target.RemoveScald();
                    }

                    if (target.HasBurning)
                    {
                        bool extinguished = target.RemoveBurning(extinguishAnyBurnStrength, cfg);
                        res.TriggeredReaction = true;
                        res.ReactionLabel = "EXTINGUISH";
                        res.FeedbackColor = cfg.steamColor;
                        if (extinguished && applyWetAfterExtinguish && applyWetOnClean)
                        {
                            target.ApplyWet(wetDur, fireBlockCharges);
                        }
                    }
                    else if (target.HasElectrified && !isSelfCast)
                    {
                        res.FinalDamage += waterShockBonus;
                        res.TriggeredReaction = true;
                        res.ReactionLabel = "SHOCK";
                        res.FeedbackColor = cfg.stormColor;
                    }
                    else if (target.HasElectrified && isSelfCast)
                    {
                        // Self-water (1 / 11 RMB) deals 0 self damage per spec table; leaves Electrified untouched unless applying Wet
                        res.FinalDamage = baseDamage;
                    }
                    else if (target.IsClean || target.HasWet)
                    {
                        if (applyWetOnClean)
                        {
                            target.ApplyWet(wetDur, fireBlockCharges);
                        }
                    }
                    break;

                case ElementType.Storm:
                    if (isSelfCast)
                    {
                        target.RemoveAllSlows();
                    }

                    if (target.HasWet)
                    {
                        float wetDmg = stormReaction > 0f
                            ? stormReaction
                            : baseDamage * cfg.wetLightningDamageMultiplier;
                        res.FinalDamage = wetDmg;
                        target.ClearPrimaryStatus();
                        res.TriggeredReaction = true;
                        res.ReactionLabel = "OVERLOAD";
                        res.FeedbackColor = cfg.stormColor;
                        res.AppliedAimKick = true;
                    }
                    else if (target.HasBurning)
                    {
                        res.FinalDamage = stormReaction;
                        target.ClearPrimaryStatus();
                        res.TriggeredReaction = true;
                        res.ReactionLabel = "OVERLOAD";
                        res.FeedbackColor = cfg.stormColor;
                        res.AppliedAimKick = true;
                    }
                    else if (target.HasElectrified)
                    {
                        res.FinalDamage = stormElec;
                        target.RemoveElectrified();
                        res.TriggeredReaction = true;
                        res.ReactionLabel = "DISCHARGE";
                        res.FeedbackColor = cfg.stormColor;
                        res.AppliedAimKick = true;
                    }
                    else
                    {
                        res.FinalDamage = stormClean;
                        if (!isSelfCast)
                        {
                            target.ApplyElectrified(cfg.electrifiedDefaultDuration);
                            res.AppliedAimKick = true;
                        }
                    }
                    break;

                case ElementType.Flame:
                    if (!isSelfCast && target.HasWet && target.FireBlockCharges > 0)
                    {
                        target.ConsumeFireBlockCharge();
                        res.FinalDamage = 0f;
                        res.BlockedByWaterShield = true;
                        res.TriggeredReaction = true;
                        res.ReactionLabel = "BLOCKED";
                        res.FeedbackColor = cfg.waterColor;
                        return res;
                    }

                    if (target.HasWet)
                    {
                        res.FinalDamage += isSelfCast ? 0f : steamBonus;
                        target.RemoveWet();
                        res.TriggeredReaction = true;
                        res.ReactionLabel = "STEAM";
                        res.FeedbackColor = cfg.steamColor;
                        if (applyBurnOnHit && burnDur > 0f)
                        {
                            target.ApplyBurning(burnDps, burnDur, burnTier, isSelfCast);
                        }
                    }
                    else if (target.HasBurning)
                    {
                        if (!isSelfCast)
                        {
                            res.FinalDamage += flashBonus;
                            res.TriggeredReaction = true;
                            res.ReactionLabel = "FLARE";
                            if (customBurnExtendMax > 0f)
                            {
                                target.ApplyBurning(burnDps, customBurnExtendMax, burnTier, false);
                            }
                            else
                            {
                                target.ExtendBurning(cfg.burningExtendDuration);
                                if (burnDps > target.BurnDps)
                                {
                                    target.ApplyBurning(burnDps, target.PrimaryTimer, burnTier, false);
                                }
                            }
                        }
                        else if (applyBurnOnHit && burnDur > 0f)
                        {
                            target.ApplyBurning(burnDps, burnDur, burnTier, true);
                        }
                    }
                    else
                    {
                        if (applyBurnOnHit && burnDur > 0f)
                        {
                            target.ApplyBurning(burnDps, burnDur, burnTier, isSelfCast);
                        }
                    }
                    break;
            }

            if (res.FinalDamage > 0f)
            {
                target.DealDamage(res.FinalDamage, isSelfCast, cfg, res.FeedbackColor, res.ReactionLabel);
            }

            return res;
        }

        /// <summary>
        /// 123 LMB: Trinity cycle — Water (15) -> Storm on Wet (20, removes Wet) -> Flame (10) + Burn (6/s, 2s).
        /// Fully data-driven from SpellDefinition.
        /// </summary>
        public static float ResolveTrinity123Lmb(ElementalStatusModel target, SpellDefinition spell, ElementMatrixConfig cfg)
        {
            if (target == null || spell == null || cfg == null || target.IsInvulnerable) return 0f;

            target.RemoveWet();
            float total = 0f;
            total += target.DealDamage(spell.lmbTrinityWaterDamage, false, cfg, cfg.waterColor, "WATER");
            total += target.DealDamage(spell.lmbTrinityStormDamage, false, cfg, cfg.stormColor, "STORM");
            total += target.DealDamage(spell.lmbTrinityFlameDamage, false, cfg, cfg.flameColor, "FLAME");
            target.ApplyBurning(spell.lmbBurnDps, spell.lmbBurnDuration, spell.lmbBurnTier, false);
            return total;
        }

        /// <summary>
        /// 333 LMB: Incinerate — If Burning, deals entire remaining Burn DoT instantly and extinguishes it.
        /// If not Burning, respects water fire-block shield; else deals base explosion damage (40), plus steam bonus (+10) if Wet.
        /// </summary>
        public static ElementHitResolution ResolveIncinerate333Lmb(ElementalStatusModel target, SpellDefinition spell, ElementMatrixConfig cfg)
        {
            var res = new ElementHitResolution { FeedbackColor = cfg != null ? cfg.flameColor : Color.red };
            if (target == null || spell == null || cfg == null || target.IsInvulnerable) return res;

            if (target.HasBurning)
            {
                float remaining = target.RemainingBurnDamage;
                res.FinalDamage = remaining;
                res.TriggeredReaction = true;
                res.ReactionLabel = "INCINERATE";
                target.ClearPrimaryStatus();
                target.DealDamage(res.FinalDamage, false, cfg, cfg.flameColor, res.ReactionLabel);
                return res;
            }

            if (target.HasWet && target.FireBlockCharges > 0)
            {
                target.ConsumeFireBlockCharge();
                res.FinalDamage = 0f;
                res.BlockedByWaterShield = true;
                res.TriggeredReaction = true;
                res.ReactionLabel = "BLOCKED";
                res.FeedbackColor = cfg.waterColor;
                return res;
            }

            res.FinalDamage = spell.lmbBaseDamage;
            if (target.HasWet)
            {
                res.FinalDamage += spell.lmbBonusVsWet > 0f ? spell.lmbBonusVsWet : cfg.flameVsWetSteamBonus;
                target.RemoveWet();
                res.TriggeredReaction = true;
                res.ReactionLabel = "STEAM BLAST";
                res.FeedbackColor = cfg.steamColor;
            }
            target.DealDamage(res.FinalDamage, false, cfg, res.FeedbackColor, res.ReactionLabel);
            return res;
        }

        public static Color GetElementColor(ElementMatrixConfig cfg, ElementType element)
        {
            if (cfg == null) return Color.white;
            switch (element)
            {
                case ElementType.Water: return cfg.waterColor;
                case ElementType.Storm: return cfg.stormColor;
                case ElementType.Flame: return cfg.flameColor;
                default: return Color.white;
            }
        }
    }
}
