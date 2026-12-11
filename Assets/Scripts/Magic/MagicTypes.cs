using UnityEngine;

namespace MageArena.Magic
{
    public enum ElementType
    {
        Water = 1,
        Storm = 2,
        Flame = 3
    }

    /// <summary>
    /// At most ONE primary elemental status can be active on a target at any time.
    /// </summary>
    public enum PrimaryStatusType
    {
        None = 0,
        Wet = 1,
        Burning = 2,
        Electrified = 3
    }

    public enum CombatMode
    {
        Magic = 0,
        Melee = 1
    }

    public enum SpellLmbBehavior
    {
        WaterBolt = 0,          // 1
        StormBolt = 1,          // 2
        Fireball = 2,           // 3
        TwinWaterStreams = 3,   // 11
        ShockingWater = 4,      // 12
        SteamStream = 5,        // 13 (channeled while holding LMB)
        ChainLightning = 6,     // 22
        PlasmaOrb = 7,          // 23
        FirestormOrb = 8,       // 33
        TsunamiWave = 9,        // 111
        ElectricWhirlpool = 10, // 112
        BoilingWater = 11,      // 113
        TripleLightning = 12,   // 122
        TrinityBolt = 13,       // 123
        LavaGrenade = 14,       // 133
        SkyWrathAoE = 15,       // 222
        FireTornado = 16,       // 223
        MagmaOrb = 17,          // 233
        IncinerateBlast = 18    // 333
    }

    public enum SpellRmbBehavior
    {
        SelfWater = 0,              // 1, 11
        SelfStorm = 1,              // 2, 22
        SelfFlame = 2,              // 3, 33
        SelfDashForward = 3,        // 12
        SelfSteamLaunch = 4,        // 13
        SelfDiagonalBurst = 5,      // 23
        SelfWaterPlatform = 6,      // 111
        SelfWhirlpool = 7,          // 112
        SelfGeyserLaunch = 8,       // 113
        SelfDirectStrike = 9,       // 122
        SelfHealKeepDebuffs = 10,   // 123
        SelfLavaPoolUnderFeet = 11, // 133
        SelfSkyCleanseStunAoE = 12, // 222
        SelfTornadoLift = 13,       // 223
        SelfRecoilBackLava = 14,    // 233
        SelfBurnCleanseAll = 15     // 333
    }

    public struct DamagePopupInfo
    {
        public float Amount;
        public Color Color;
        public string Tag;
        public bool IsHeal;
    }

    public struct ElementHitResolution
    {
        public float FinalDamage;
        public bool BlockedByWaterShield;
        public bool TriggeredReaction;
        public bool AppliedAimKick;
        public string ReactionLabel;
        public Color FeedbackColor;
    }
}
