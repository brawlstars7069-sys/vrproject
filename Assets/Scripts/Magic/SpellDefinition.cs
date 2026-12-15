using UnityEngine;

namespace MageArena.Magic
{
    [CreateAssetMenu(fileName = "Spell_", menuName = "MageArena/Magic/Spell Definition")]
    public class SpellDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string comboCode = "1";
        public string displayName = "Водяной болт";
        [TextArea(2, 4)] public string lmbDescription;
        [TextArea(2, 4)] public string rmbDescription;
        public Color primaryColor = Color.cyan;
        public Color secondaryColor = Color.white;

        [Header("LMB — Offensive Cast")]
        public SpellLmbBehavior lmbBehavior = SpellLmbBehavior.WaterBolt;
        public bool lmbIsChanneled = false;
        public float lmbBaseDamage = 12f;
        public float lmbMinFalloffDamage = 2f;
        public float lmbBonusVsWet = 0f;
        public float lmbBonusVsBurning = 0f;
        public float lmbBonusVsElectrified = 0f;
        public float lmbDamageVsWetOrBurningOverride = 0f;
        public float lmbDamageVsCleanOverride = 0f;
        public float lmbDamageVsElectrifiedOverride = 0f;
        public float lmbTrinityWaterDamage = 15f;
        public float lmbTrinityStormDamage = 20f;
        public float lmbTrinityFlameDamage = 10f;
        public float lmbHealAmount = 30f;
        public float lmbProjectileSpeed = 32f;
        public float lmbRange = 35f;
        public float lmbRadius = 1.0f;
        public float lmbDuration = 0f;
        public float lmbTickInterval = 0.25f;
        public int lmbProjectileCount = 1;
        public int lmbChainTargets = 0;
        public float lmbChainRadius = 7f;
        public float lmbPullForce = 0f;
        public float lmbUpwardLaunch = 0f;
        public float lmbStunDuration = 0f;
        public float lmbSlowPercent = 0f;
        public float lmbSlowDuration = 0f;
        public float lmbBurnDps = 0f;
        public float lmbBurnDuration = 0f;
        public float lmbBurnExtendMax = 0f;
        public int lmbBurnTier = 1;
        public float lmbScaldDps = 0f;
        public float lmbScaldDuration = 0f;
        public float lmbWetDuration = 4f;
        public bool lmbExtinguishEnhancedBurn = false;
        public bool lmbNoWetOnHit = false;
        public float lmbHazardDps = 0f;
        public float lmbHazardDuration = 0f;
        public float lmbHazardRadius = 2.5f;

        [Header("RMB — Self Cast")]
        public SpellRmbBehavior rmbBehavior = SpellRmbBehavior.SelfWater;
        public float rmbSelfDamage = 0f;
        public float rmbSelfDamageIfStatus = 0f;
        public float rmbSelfDamageIfElectrified = 0f;
        public float rmbSelfHeal = 0f;
        public float rmbWetDuration = 4f;
        public int rmbFireBlockCharges = 0;
        public float rmbBurnDps = 0f;
        public float rmbBurnDuration = 0f;
        public int rmbBurnTier = 1;
        public float rmbMobilityDistance = 6f;
        public float rmbMobilityDuration = 0.16f;
        public float rmbLaunchVelocity = 12f;
        public float rmbTornadoLiftHeight = 4.5f;
        public float rmbDuration = 0f;
        public float rmbRadius = 4f;
        public bool rmbApplyWetAfterExtinguish = false;
        public float rmbStunRadius = 4f;
        public float rmbStunDuration = 0.5f;
        public float rmbStatusImmunityDuration = 0f;
        public float rmbSelfHazardDamageMultiplier = 1f;
        public float rmbHazardDps = 0f;
        public float rmbHazardDuration = 0f;
        public float rmbHazardRadius = 2.5f;
        public bool rmbCleanseAllDebuffs = false;
        public bool rmbCleanseBurning = false;
        public bool rmbExtinguishEnhancedBurn = false;
        public bool rmbCleanseWet = false;
        public bool rmbCleanseSlows = false;

        [Header("VFX & Audio (Optional — swap anytime in Inspector)")]
        public GameObject lmbCastVfxPrefab;
        public GameObject lmbProjectileVfxPrefab;
        public GameObject lmbHitVfxPrefab;
        public GameObject rmbCastVfxPrefab;
        public AudioClip lmbCastSfx;
        public AudioClip lmbHitSfx;
        public AudioClip lmbLoopSfx;
        public AudioClip rmbCastSfx;
        [Range(0f, 1f)] public float sfxVolume = 0.75f;
    }
}
