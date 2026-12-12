using UnityEngine;

namespace MageArena.Magic
{
    [CreateAssetMenu(fileName = "ElementMatrixConfig", menuName = "MageArena/Magic/Element Matrix Config")]
    public class ElementMatrixConfig : ScriptableObject
    {
        [Header("Player & Melee Defaults")]
        public float playerMaxHp = 100f;
        public float selfDamageMinHpFloor = 1f;
        [Range(0f, 1f)] public float selfHazardDamageMultiplier = 0.5f;
        public float meleeDamage = 20f;
        public float meleeRange = 2.4f;
        public float meleeCooldown = 0.45f;

        [Header("Wet Status")]
        public float wetDefaultDuration = 4f;
        public float wetEnhancedDuration = 6f;
        [Range(0f, 0.9f)] public float wetSlowPercent = 0.10f;
        public float wetLightningDamageMultiplier = 1.5f;

        [Header("Burning Status")]
        public float burningDefaultDps = 6f;
        public float burningDefaultDuration = 3f;
        public float burningEnhancedDps = 10f;
        public float burningEnhancedDuration = 4f;
        public float burningExtendDuration = 3f;

        [Header("Electrified Status")]
        public float electrifiedDefaultDuration = 2f;
        [Range(0f, 0.9f)] public float electrifiedSlowPercent = 0.10f;
        public float electrifiedAimKickDegrees = 2.5f;

        [Header("Scald (Boiling Water 113) & Area Slows")]
        public float scaldDefaultDps = 8f;
        public float scaldDefaultDuration = 3f;
        public bool scaldExtinguishableByWater = false;
        [Range(0f, 0.9f)] public float hazardSlowPercent = 0.30f;

        [Header("Elemental Interaction Matrix")]
        public float waterBaseDamage = 12f;
        public float waterVsElectrifiedBonus = 15f;

        public float stormBaseDamage = 15f;
        public float stormVsCleanDamage = 8f;
        public float stormVsWetOrBurningDamage = 20f;
        public float stormVsElectrifiedDamage = 10f;

        public float flameBaseDamage = 18f;
        public float flameVsWetSteamBonus = 10f;
        public float flameVsBurningFlashBonus = 5f;

        [Header("Visual Colors")]
        public Color waterColor = new Color(0.22f, 0.68f, 1.0f);
        public Color stormColor = new Color(0.68f, 0.45f, 1.0f);
        public Color flameColor = new Color(1.0f, 0.42f, 0.14f);
        public Color steamColor = new Color(0.86f, 0.92f, 0.96f);
        public Color healColor = new Color(0.30f, 0.95f, 0.48f);
        public Color meleeColor = new Color(0.95f, 0.92f, 0.80f);

        [Header("Default Melee Audio & Particle Material")]
        public Material softParticleMaterial;
        public AudioClip meleeSwingSfx;
        public AudioClip meleeHitSfx;
        [Range(0f, 1f)] public float meleeSfxVolume = 0.75f;
    }
}
