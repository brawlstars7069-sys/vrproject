using System.IO;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using MageArena.Magic;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Builds a complete, cohesive, multi-layered custom URP ParticleSystem VFX suite
    /// for ALL 19 spells in MageArena:
    /// - 6 procedural high-res 256x256 stylized particle textures (Glow, SparkStreak, SmokeWispy, ShockRing, FlameWisp, HealSparkle)
    /// - Dedicated Additive & AlphaBlend URP Particle materials
    /// - Bespoke multi-layer Projectile, Hit/Detonation, Hazard, Stream, and Self-Cast prefabs for all 19 combos
    /// - Wires every prefab cleanly into Assets/Configs/Magic/Spells/Spell_*.asset (with lmbCastVfxPrefab = null so center-screen never flashes!)
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class SpellVfxSuiteBuilderMenu
    {
        private const string TexRoot = "Assets/VFX/Textures";
        private const string MatRoot = "Assets/VFX/Materials";
        private const string PrefabRoot = "Assets/Resources/VFX/Spells";
        private const string SpellsRoot = "Assets/Configs/Magic/Spells";

        private static Material _matGlowAdd;
        private static Material _matSparkAdd;
        private static Material _matSmokeAlpha;
        private static Material _matRingAdd;
        private static Material _matFlameAdd;
        private static Material _matHealAdd;

        [MenuItem("MageArena/Build Custom VFX Suite (All 19 Spells)")]
        public static void BuildFullSpellVfxSuite()
        {
            Directory.CreateDirectory(TexRoot);
            Directory.CreateDirectory(MatRoot);
            Directory.CreateDirectory(PrefabRoot);

            GenerateTexturesAndMaterials();

            // Palette (dark-fantasy stylized elemental colors)
            Color waterCore   = new Color(0.24f, 0.85f, 1.00f);
            Color waterDeep   = new Color(0.06f, 0.36f, 0.72f);
            Color foamWhite   = new Color(0.84f, 0.96f, 1.00f);
            Color stormCore   = new Color(0.66f, 0.86f, 1.00f);
            Color stormViolet = new Color(0.55f, 0.35f, 1.00f);
            Color flameHot    = new Color(1.00f, 0.88f, 0.32f);
            Color flameCore   = new Color(1.00f, 0.42f, 0.06f);
            Color flameDeep   = new Color(0.75f, 0.12f, 0.02f);
            Color ashSmoke    = new Color(0.14f, 0.11f, 0.10f, 0.72f);
            Color steamWhite  = new Color(0.84f, 0.88f, 0.92f, 0.56f);
            Color plasmaCore  = new Color(1.00f, 0.38f, 0.92f);
            Color plasmaEdge  = new Color(0.45f, 0.25f, 1.00f);
            Color magmaCore   = new Color(1.00f, 0.56f, 0.08f);
            Color lavaCrust   = new Color(0.28f, 0.06f, 0.02f, 0.85f);
            Color healGreen   = new Color(0.32f, 0.98f, 0.56f);
            Color healGold    = new Color(1.00f, 0.92f, 0.48f);

            // =========================================================================
            // 1 — WATER BOLT
            // =========================================================================
            var p1    = BuildProjectile("VFX_Proj_1_WaterBolt", waterCore, waterDeep, foamWhite, 0.26f, useFlame: false, useSpark: false, useSmoke: false, useHeal: false, lightIntensity: 2.2f);
            var h1    = BuildImpact("VFX_Hit_1_WaterSplash", waterCore, foamWhite, 0.85f, ringCount: 1, sparkCount: 22, smokeColor: new Color(0.65f, 0.90f, 1f, 0.42f), useFlame: false, useHeal: false);
            var rmb1  = BuildSelfAura("VFX_Rmb_1_SelfWater", waterCore, foamWhite, 1.05f, isUpwardLaunch: false, isHeal: false, isCleanse: false);
            AssignSpell("1", p1, h1, rmb1);

            // =========================================================================
            // 2 — STORM BOLT
            // =========================================================================
            var h2    = BuildImpact("VFX_Hit_2_StormHit", stormCore, stormViolet, 0.80f, ringCount: 1, sparkCount: 28, smokeColor: Color.clear, useFlame: false, useHeal: false);
            var rmb2  = BuildSelfAura("VFX_Rmb_2_SelfStorm", stormCore, stormViolet, 1.0f, isUpwardLaunch: false, isHeal: false, isCleanse: false);
            AssignSpell("2", null, h2, rmb2);

            // =========================================================================
            // 3 — FIREBALL
            // =========================================================================
            var p3    = BuildProjectile("VFX_Proj_3_Fireball", flameHot, flameCore, ashSmoke, 0.34f, useFlame: true, useSpark: true, useSmoke: true, useHeal: false, lightIntensity: 3.4f);
            var h3    = BuildImpact("VFX_Hit_3_FireballBoom", flameCore, flameHot, 1.25f, ringCount: 1, sparkCount: 30, smokeColor: ashSmoke, useFlame: true, useHeal: false);
            var rmb3  = BuildSelfAura("VFX_Rmb_3_SelfFlame", flameCore, flameHot, 1.05f, isUpwardLaunch: false, isHeal: false, isCleanse: false);
            AssignSpell("3", p3, h3, rmb3);

            // =========================================================================
            // 11 — TWIN WATER STREAMS
            // =========================================================================
            var p11   = BuildProjectile("VFX_Proj_11_WaterStream", foamWhite, waterCore, waterDeep, 0.22f, useFlame: false, useSpark: true, useSmoke: false, useHeal: false, lightIntensity: 1.8f);
            var h11   = BuildImpact("VFX_Hit_11_WaterBurst", waterCore, foamWhite, 0.95f, ringCount: 1, sparkCount: 26, smokeColor: new Color(0.75f, 0.94f, 1f, 0.45f), useFlame: false, useHeal: false);
            var rmb11 = BuildSelfAura("VFX_Rmb_11_WaterShield", waterCore, foamWhite, 1.25f, isUpwardLaunch: false, isHeal: false, isCleanse: true);
            AssignSpell("11", p11, h11, rmb11);

            // =========================================================================
            // 12 — SHOCKING WATER
            // =========================================================================
            var p12   = BuildProjectile("VFX_Proj_12_ShockWater", waterCore, stormViolet, stormCore, 0.30f, useFlame: false, useSpark: true, useSmoke: false, useHeal: false, lightIntensity: 2.8f);
            var h12   = BuildImpact("VFX_Hit_12_ShockSplash", stormCore, waterCore, 1.15f, ringCount: 2, sparkCount: 34, smokeColor: new Color(0.5f, 0.85f, 1f, 0.35f), useFlame: false, useHeal: false);
            var rmb12 = BuildSelfAura("VFX_Rmb_12_StormDash", stormCore, waterCore, 1.2f, isUpwardLaunch: true, isHeal: false, isCleanse: false);
            AssignSpell("12", p12, h12, rmb12);

            // =========================================================================
            // 13 — STEAM STREAM (Channeled billowing cloud cone + RMB launch)
            // =========================================================================
            BuildSteamStreamPrefab("VFX_Stream_13_Steam", steamWhite, new Color(1f, 0.72f, 0.42f, 0.35f));
            var rmb13 = BuildSelfAura("VFX_Rmb_13_SteamLaunch", steamWhite, flameHot, 1.45f, isUpwardLaunch: true, isHeal: false, isCleanse: false);
            AssignSpell("13", null, null, rmb13);

            // =========================================================================
            // 22 — CHAIN LIGHTNING
            // =========================================================================
            var h22   = BuildImpact("VFX_Hit_22_ChainZap", stormCore, stormViolet, 1.05f, ringCount: 2, sparkCount: 36, smokeColor: Color.clear, useFlame: false, useHeal: false);
            var rmb22 = BuildSelfAura("VFX_Rmb_22_StormImmunity", stormCore, stormViolet, 1.25f, isUpwardLaunch: false, isHeal: false, isCleanse: true);
            AssignSpell("22", null, h22, rmb22);

            // =========================================================================
            // 23 — PLASMA ORB
            // =========================================================================
            var p23   = BuildProjectile("VFX_Proj_23_PlasmaOrb", plasmaCore, plasmaEdge, flameHot, 0.46f, useFlame: true, useSpark: true, useSmoke: false, useHeal: false, lightIntensity: 4.0f);
            var h23   = BuildImpact("VFX_Hit_23_PlasmaDetonation", plasmaCore, plasmaEdge, 1.55f, ringCount: 2, sparkCount: 44, smokeColor: new Color(0.22f, 0.08f, 0.30f, 0.50f), useFlame: true, useHeal: false);
            var rmb23 = BuildSelfAura("VFX_Rmb_23_PlasmaDash", plasmaCore, flameHot, 1.30f, isUpwardLaunch: true, isHeal: false, isCleanse: false);
            AssignSpell("23", p23, h23, rmb23);

            // =========================================================================
            // 33 — FIRESTORM ORB
            // =========================================================================
            var p33   = BuildProjectile("VFX_Proj_33_FirestormOrb", flameHot, flameDeep, ashSmoke, 0.52f, useFlame: true, useSpark: true, useSmoke: true, useHeal: false, lightIntensity: 4.5f);
            var h33   = BuildImpact("VFX_Hit_33_FirestormBlast", flameCore, flameHot, 1.85f, ringCount: 2, sparkCount: 48, smokeColor: ashSmoke, useFlame: true, useHeal: false);
            var rmb33 = BuildSelfAura("VFX_Rmb_33_FlameAura", flameCore, flameHot, 1.25f, isUpwardLaunch: false, isHeal: false, isCleanse: false);
            AssignSpell("33", p33, h33, rmb33);

            // =========================================================================
            // 111 — TSUNAMI WAVE + WATER PLATFORM
            // =========================================================================
            BuildTsunamiPrefab("VFX_Hazard_111_Tsunami", waterDeep, waterCore, foamWhite);
            BuildWaterPlatformPrefab("VFX_Rmb_111_WaterPlatform", waterCore, foamWhite);
            var h111  = BuildImpact("VFX_Hit_111_TsunamiCrash", waterCore, foamWhite, 1.50f, ringCount: 2, sparkCount: 38, smokeColor: new Color(0.75f, 0.94f, 1f, 0.52f), useFlame: false, useHeal: false);
            var rmb111 = BuildSelfAura("VFX_Rmb_111_WaterPlatformCast", waterCore, foamWhite, 1.45f, isUpwardLaunch: false, isHeal: false, isCleanse: true);
            AssignSpell("111", null, h111, rmb111);

            // =========================================================================
            // 112 — ELECTRIC WHIRLPOOL
            // =========================================================================
            BuildWhirlpoolPrefab("VFX_Hazard_112_Whirlpool", waterDeep, waterCore, stormViolet);
            var h112  = BuildImpact("VFX_Hit_112_VortexShock", stormCore, waterCore, 1.25f, ringCount: 2, sparkCount: 34, smokeColor: Color.clear, useFlame: false, useHeal: false);
            var rmb112 = BuildSelfAura("VFX_Rmb_112_WhirlpoolCast", stormCore, waterCore, 1.45f, isUpwardLaunch: false, isHeal: false, isCleanse: false);
            AssignSpell("112", null, h112, rmb112);

            // =========================================================================
            // 113 — BOILING WATER JET + GEYSER LAUNCH
            // =========================================================================
            var h113  = BuildImpact("VFX_Hit_113_BoilingSplash", foamWhite, waterCore, 1.15f, ringCount: 1, sparkCount: 28, smokeColor: steamWhite, useFlame: false, useHeal: false);
            var rmb113= BuildSelfAura("VFX_Rmb_113_GeyserLaunch", foamWhite, waterCore, 1.55f, isUpwardLaunch: true, isHeal: false, isCleanse: false);
            AssignSpell("113", null, h113, rmb113);

            // =========================================================================
            // 122 — TRIPLE LIGHTNING
            // =========================================================================
            var h122  = BuildImpact("VFX_Hit_122_TripleShock", stormCore, new Color(0.85f, 0.65f, 1f), 1.15f, ringCount: 2, sparkCount: 40, smokeColor: Color.clear, useFlame: false, useHeal: false);
            var rmb122= BuildSelfAura("VFX_Rmb_122_SelfShock", stormCore, stormViolet, 1.15f, isUpwardLaunch: false, isHeal: false, isCleanse: false);
            AssignSpell("122", null, h122, rmb122);

            // =========================================================================
            // 123 — TARGETED HEAL BOLT & SELF HEAL
            // =========================================================================
            var p123  = BuildProjectile("VFX_Proj_123_HealBolt", healGold, healGreen, healGreen, 0.34f, useFlame: false, useSpark: false, useSmoke: false, useHeal: true, lightIntensity: 3.2f);
            var h123  = BuildImpact("VFX_Hit_123_HealBloom", healGreen, healGold, 1.25f, ringCount: 2, sparkCount: 26, smokeColor: Color.clear, useFlame: false, useHeal: true);
            var rmb123= BuildSelfAura("VFX_Rmb_123_SelfHeal", healGreen, healGold, 1.25f, isUpwardLaunch: false, isHeal: true, isCleanse: false);
            AssignSpell("123", p123, h123, rmb123);

            // =========================================================================
            // 133 — THERMAL SHOCK (Reworked Water + Flame x2)
            // =========================================================================
            BuildLavaPoolPrefab("VFX_Hazard_133_LavaPool", magmaCore, flameDeep, lavaCrust, ashSmoke);
            var shock133 = BuildThermalShockBurstPrefab("VFX_Shock_133_ThermalBurst", steamWhite, flameHot, flameCore);
            BuildSpeedTrailPrefab("VFX_Buff_133_SpeedTrail", foamWhite, flameHot);
            AssignSpell("133", null, shock133, shock133);
            ConfigureThermalShock133Asset(shock133);

            // =========================================================================
            // 222 — SKY WRATH AOE & SKY CLEANSE
            // =========================================================================
            var h222  = BuildImpact("VFX_Hit_222_SkyWrathCrater", stormCore, stormViolet, 2.30f, ringCount: 3, sparkCount: 60, smokeColor: new Color(0.28f, 0.34f, 0.52f, 0.45f), useFlame: false, useHeal: false);
            var rmb222= BuildSelfAura("VFX_Rmb_222_SkyCleanse", stormCore, Color.white, 1.65f, isUpwardLaunch: false, isHeal: false, isCleanse: true);
            AssignSpell("222", null, h222, rmb222);

            // =========================================================================
            // 223 — FIRE TORNADO & SELF TORNADO LIFT
            // =========================================================================
            BuildFireTornadoPrefab("VFX_Hazard_223_FireTornado", flameHot, flameCore, ashSmoke);
            var rmb223= BuildSelfAura("VFX_Rmb_223_TornadoLift", flameCore, flameHot, 1.55f, isUpwardLaunch: true, isHeal: false, isCleanse: false);
            AssignSpell("223", null, null, rmb223);

            // =========================================================================
            // 233 — MAGMA ORB & RECOIL LAVA
            // =========================================================================
            var p233  = BuildProjectile("VFX_Proj_233_MagmaOrb", flameHot, magmaCore, ashSmoke, 0.56f, useFlame: true, useSpark: true, useSmoke: true, useHeal: false, lightIntensity: 4.5f);
            var h233  = BuildImpact("VFX_Hit_233_MagmaImpact", magmaCore, flameHot, 1.90f, ringCount: 2, sparkCount: 48, smokeColor: ashSmoke, useFlame: true, useHeal: false);
            var rmb233= BuildSelfAura("VFX_Rmb_233_MagmaRecoil", magmaCore, flameHot, 1.40f, isUpwardLaunch: true, isHeal: false, isCleanse: false);
            AssignSpell("233", p233, h233, rmb233);

            // =========================================================================
            // 333 — INCINERATE BLAST & PURGE CLEANSE
            // =========================================================================
            var h333  = BuildImpact("VFX_Hit_333_Incinerate", flameHot, flameCore, 2.40f, ringCount: 3, sparkCount: 64, smokeColor: ashSmoke, useFlame: true, useHeal: false);
            var rmb333= BuildSelfAura("VFX_Rmb_333_PurgeCleanse", flameHot, flameCore, 1.60f, isUpwardLaunch: false, isHeal: false, isCleanse: true);
            AssignSpell("333", null, h333, rmb333);

            // Melee surface & flesh impact VFX (zero primitive white spheres!)
            BuildMeleeSurfaceHitPrefab("VFX_Melee_HitSurface");
            BuildMeleeFleshHitPrefab("VFX_Melee_HitFlesh");

            // Also update ElementMatrixConfig softParticleMaterial to our crisp _matGlowAdd
            var matrix = AssetDatabase.LoadAssetAtPath<ElementMatrixConfig>("Assets/Configs/Magic/ElementMatrixConfig.asset");
            if (matrix != null && _matGlowAdd != null)
            {
                matrix.softParticleMaterial = _matGlowAdd;
                EditorUtility.SetDirty(matrix);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Custom Multi-Layer Spell VFX Suite built and wired for ALL 19 spells + Thermal Shock 133 + Melee VFX!");
        }

        [MenuItem("MageArena/Update Thermal Shock 133, RMB & Melee VFX")]
        public static void UpdateThermalShockAndMeleeVfx()
        {
            Directory.CreateDirectory(TexRoot);
            Directory.CreateDirectory(MatRoot);
            Directory.CreateDirectory(PrefabRoot);
            GenerateTexturesAndMaterials();

            Color waterCore   = new Color(0.24f, 0.85f, 1.00f);
            Color foamWhite   = new Color(0.84f, 0.96f, 1.00f);
            Color stormCore   = new Color(0.66f, 0.86f, 1.00f);
            Color flameHot    = new Color(1.00f, 0.88f, 0.32f);
            Color flameCore   = new Color(1.00f, 0.42f, 0.06f);
            Color steamWhite  = new Color(0.86f, 0.90f, 0.94f, 0.62f);

            // Ensure 111 & 112 also have dedicated RMB cast VFX
            var rmb111 = BuildSelfAura("VFX_Rmb_111_WaterPlatformCast", waterCore, foamWhite, 1.45f, isUpwardLaunch: false, isHeal: false, isCleanse: true);
            var spell111 = AssetDatabase.LoadAssetAtPath<SpellDefinition>($"{SpellsRoot}/Spell_111.asset");
            if (spell111 != null) { spell111.rmbCastVfxPrefab = rmb111; EditorUtility.SetDirty(spell111); }

            var rmb112 = BuildSelfAura("VFX_Rmb_112_WhirlpoolCast", stormCore, waterCore, 1.45f, isUpwardLaunch: false, isHeal: false, isCleanse: false);
            var spell112 = AssetDatabase.LoadAssetAtPath<SpellDefinition>($"{SpellsRoot}/Spell_112.asset");
            if (spell112 != null) { spell112.rmbCastVfxPrefab = rmb112; EditorUtility.SetDirty(spell112); }

            // Reworked 133 Thermal Shock VFX + Asset config
            var shock133 = BuildThermalShockBurstPrefab("VFX_Shock_133_ThermalBurst", steamWhite, flameHot, flameCore);
            BuildSpeedTrailPrefab("VFX_Buff_133_SpeedTrail", foamWhite, flameHot);
            ConfigureThermalShock133Asset(shock133);

            // Melee punch surface & flesh impact VFX
            BuildMeleeSurfaceHitPrefab("VFX_Melee_HitSurface");
            BuildMeleeFleshHitPrefab("VFX_Melee_HitFlesh");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[MageArena] Updated Thermal Shock 133, 111/112 RMB VFX, and Melee Impact VFX!");
        }

        // -------------------------------------------------------------------------
        // PROCEDURAL PARTICLE TEXTURES & URP MATERIALS
        // -------------------------------------------------------------------------
        private static void GenerateTexturesAndMaterials()
        {
            var tGlow   = CreateProceduralTexture("VFX_SoftGlow.png",    TexKind.SoftGlow);
            var tSpark  = CreateProceduralTexture("VFX_SparkStreak.png", TexKind.SparkStreak);
            var tSmoke  = CreateProceduralTexture("VFX_SmokeWispy.png",  TexKind.SmokeWispy);
            var tRing   = CreateProceduralTexture("VFX_ShockRing.png",   TexKind.ShockRing);
            var tFlame  = CreateProceduralTexture("VFX_FlameWisp.png",   TexKind.FlameWisp);
            var tHeal   = CreateProceduralTexture("VFX_HealSparkle.png", TexKind.HealSparkle);

            _matGlowAdd    = CreateParticleMaterial("Mat_VFX_Glow_Add.mat",    tGlow,  additive: true);
            _matSparkAdd   = CreateParticleMaterial("Mat_VFX_Spark_Add.mat",   tSpark, additive: true);
            _matSmokeAlpha = CreateParticleMaterial("Mat_VFX_Smoke_Alpha.mat", tSmoke, additive: false);
            _matRingAdd    = CreateParticleMaterial("Mat_VFX_Ring_Add.mat",    tRing,  additive: true);
            _matFlameAdd   = CreateParticleMaterial("Mat_VFX_Flame_Add.mat",   tFlame, additive: true);
            _matHealAdd    = CreateParticleMaterial("Mat_VFX_Heal_Add.mat",    tHeal,  additive: true);
        }

        private enum TexKind { SoftGlow, SparkStreak, SmokeWispy, ShockRing, FlameWisp, HealSparkle }

        private static Texture2D CreateProceduralTexture(string fileName, TexKind kind)
        {
            const int S = 256;
            string fullPath = $"{TexRoot}/{fileName}";
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var cols = new Color[S * S];

            for (int y = 0; y < S; y++)
            {
                float v = (y / (float)(S - 1)) * 2f - 1f; // -1..1
                for (int x = 0; x < S; x++)
                {
                    float u = (x / (float)(S - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = 0f;

                    switch (kind)
                    {
                        case TexKind.SoftGlow:
                            a = Mathf.Clamp01(Mathf.Exp(-r * r * 4.2f) * Mathf.Clamp01(1f - r));
                            break;

                        case TexKind.SparkStreak:
                            // Sharp bright diamond/streak along vertical V axis
                            float dx = Mathf.Abs(u) * 4.5f;
                            float dy = Mathf.Abs(v) * 1.15f;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            a = Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1f - d), 1.9f));
                            break;

                        case TexKind.SmokeWispy:
                            float n1 = Mathf.PerlinNoise(u * 2.4f + 5.1f, v * 2.4f + 3.7f);
                            float n2 = Mathf.PerlinNoise(u * 5.2f + 11.3f, v * 5.2f + 7.9f) * 0.5f;
                            float noise = Mathf.Clamp01((n1 + n2) * 0.72f);
                            float radial = Mathf.Clamp01(1f - r);
                            a = Mathf.Pow(radial, 1.5f) * (0.45f + 0.55f * noise);
                            break;

                        case TexKind.ShockRing:
                            // Crisp glowing ring at radius ~0.72 with soft inner & outer falloff
                            float ringDist = Mathf.Abs(r - 0.72f) / 0.16f;
                            float ring = Mathf.Exp(-ringDist * ringDist * 2.4f);
                            float edgeFade = Mathf.Clamp01((1f - r) * 5f);
                            a = Mathf.Clamp01(ring * edgeFade);
                            break;

                        case TexKind.FlameWisp:
                            // Roaring flame teardrop: fat warm base at v=-0.35, tapered dancing tip toward v=+0.95
                            float fy = (v + 0.35f) / 1.35f; // 0..1
                            float width = Mathf.Lerp(0.55f, 0.04f, Mathf.Clamp01(fy));
                            float wave = Mathf.Sin(v * 6.5f) * 0.07f * Mathf.Clamp01(fy);
                            float nx = (u - wave) / Mathf.Max(0.04f, width);
                            float ny = (v + 0.25f) / 1.05f;
                            float fd = Mathf.Sqrt(nx * nx + ny * ny);
                            float fNoise = 0.72f + 0.28f * Mathf.PerlinNoise(u * 4.5f + 2f, v * 4.5f + 8f);
                            a = Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1f - fd), 1.45f) * fNoise);
                            break;

                        case TexKind.HealSparkle:
                            // Radiant 4-point arcane star + soft center glow
                            float starX = Mathf.Exp(-Mathf.Abs(u) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(v));
                            float starY = Mathf.Exp(-Mathf.Abs(v) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(u));
                            float core = Mathf.Exp(-r * r * 9.5f);
                            a = Mathf.Clamp01(Mathf.Max(core, (starX + starY) * 0.9f) * Mathf.Clamp01(1f - r));
                            break;
                    }

                    cols[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(cols);
            tex.Apply();
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(fullPath, ImportAssetOptions.ForceUpdate);
            var imp = AssetImporter.GetAtPath(fullPath) as TextureImporter;
            if (imp != null)
            {
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.mipmapEnabled = true;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(fullPath);
        }

        private static Material CreateParticleMaterial(string fileName, Texture2D tex, bool additive)
        {
            string path = $"{MatRoot}/{fileName}";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (sh != null && mat.shader != sh)
            {
                mat.shader = sh;
            }

            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // -------------------------------------------------------------------------
        // MULTI-LAYER PREFAB BUILDERS
        // -------------------------------------------------------------------------
        private static GameObject BuildProjectile(
            string name, Color coreCol, Color midCol, Color trailCol, float scale,
            bool useFlame, bool useSpark, bool useSmoke, bool useHeal, float lightIntensity)
        {
            var root = new GameObject(name);

            // Layer 1: Luminous pulsing core aura (NO primitive sphere!)
            var corePs = AddPs(root, "CoreGlow", _matGlowAdd, loop: true);
            var cm = corePs.main;
            cm.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.22f);
            cm.startSpeed = 0.05f;
            cm.startSize = new ParticleSystem.MinMaxCurve(scale * 1.6f, scale * 2.2f);
            cm.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(coreCol, Color.white, 0.35f), coreCol);
            cm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var ce = corePs.emission; ce.rateOverTime = 26f;
            var cs = corePs.shape; cs.shapeType = ParticleSystemShapeType.Sphere; cs.radius = scale * 0.14f;
            AddSizeFade(corePs, 1.0f, 0.55f);

            // Layer 2: Elemental trail (Flame wisps / Heal sparkles / Water droplets)
            Material trailMat = useFlame ? _matFlameAdd : (useHeal ? _matHealAdd : _matGlowAdd);
            var trailPs = AddPs(root, "ElementTrail", trailMat, loop: true);
            var tm = trailPs.main;
            tm.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.44f);
            tm.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
            tm.startSize = new ParticleSystem.MinMaxCurve(scale * 0.75f, scale * 1.45f);
            tm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            tm.startColor = new ParticleSystem.MinMaxGradient(coreCol, midCol);
            tm.simulationSpace = ParticleSystemSimulationSpace.World;
            var te = trailPs.emission; te.rateOverTime = 52f;
            var ts = trailPs.shape; ts.shapeType = ParticleSystemShapeType.Sphere; ts.radius = scale * 0.36f;
            AddSizeFade(trailPs, 1.0f, 0.0f);
            AddColorFade(trailPs, coreCol, midCol);

            // Layer 3: Sharp directional sparks / streaks
            if (useSpark || useHeal)
            {
                var spPs = AddPs(root, "Sparks", useHeal ? _matHealAdd : _matSparkAdd, loop: true, stretched: !useHeal);
                var sm = spPs.main;
                sm.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.42f);
                sm.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
                sm.startSize = new ParticleSystem.MinMaxCurve(scale * 0.28f, scale * 0.55f);
                sm.startColor = new ParticleSystem.MinMaxGradient(Color.white, coreCol);
                sm.simulationSpace = ParticleSystemSimulationSpace.World;
                var se = spPs.emission; se.rateOverTime = 36f;
                var ss = spPs.shape; ss.shapeType = ParticleSystemShapeType.Sphere; ss.radius = scale * 0.32f;
                AddSizeFade(spPs, 1.0f, 0.0f);
            }

            // Layer 4: Dark volcanic / combustion smoke tail (for Fireball, Firestorm, Lava, Magma)
            if (useSmoke)
            {
                var smkPs = AddPs(root, "SmokeTrail", _matSmokeAlpha, loop: true);
                var mm = smkPs.main;
                mm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                mm.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
                mm.startSize = new ParticleSystem.MinMaxCurve(scale * 1.1f, scale * 2.1f);
                mm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                mm.startColor = trailCol;
                mm.simulationSpace = ParticleSystemSimulationSpace.World;
                mm.gravityModifier = -0.18f;
                var me = smkPs.emission; me.rateOverTime = 24f;
                var ms = smkPs.shape; ms.shapeType = ParticleSystemShapeType.Sphere; ms.radius = scale * 0.35f;
                AddSizeGrowFade(smkPs, 0.5f, 1.5f);
                AddAlphaFade(smkPs, 0.55f);
            }

            // Dynamic projectile light
            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = coreCol;
            light.intensity = lightIntensity;
            light.range = Mathf.Clamp(scale * 16f, 4.5f, 10f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildImpact(
            string name, Color colA, Color colB, float radius,
            int ringCount, int sparkCount, Color smokeColor, bool useFlame, bool useHeal)
        {
            var root = new GameObject(name);

            // Layer 1: Expanding luminous shockwave ring(s)
            if (ringCount > 0)
            {
                var ringPs = AddPs(root, "ShockRing", _matRingAdd, loop: false);
                var rm = ringPs.main;
                rm.duration = 0.5f;
                rm.startLifetime = new ParticleSystem.MinMaxCurve(0.26f, 0.42f);
                rm.startSpeed = 0f;
                rm.startSize = new ParticleSystem.MinMaxCurve(radius * 1.4f, radius * 2.4f);
                rm.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
                var re = ringPs.emission; re.rateOverTime = 0f;
                re.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)ringCount) });
                var rs = ringPs.shape; rs.shapeType = ParticleSystemShapeType.Sphere; rs.radius = 0.02f;
                AddSizeGrowFade(ringPs, 0.18f, 1.25f);
                AddColorFade(ringPs, Color.Lerp(colA, Color.white, 0.3f), colB);
            }

            // Layer 2: Central elemental burst flash
            Material burstMat = useFlame ? _matFlameAdd : (useHeal ? _matHealAdd : _matGlowAdd);
            var burstPs = AddPs(root, "CoreBurst", burstMat, loop: false);
            var bm = burstPs.main;
            bm.duration = 0.6f;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.52f);
            bm.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.4f, radius * 4.2f);
            bm.startSize = new ParticleSystem.MinMaxCurve(radius * 0.45f, radius * 0.95f);
            bm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            bm.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            bm.gravityModifier = useFlame ? -0.35f : (useHeal ? -0.45f : 0.25f);
            var be = burstPs.emission; be.rateOverTime = 0f;
            be.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(sparkCount / 2, 10, 28)) });
            var bs = burstPs.shape; bs.shapeType = ParticleSystemShapeType.Sphere; bs.radius = radius * 0.22f;
            AddSizeFade(burstPs, 1.0f, 0.0f);
            AddColorFade(burstPs, colA, colB);

            // Layer 3: Sharp radial sparks / droplets / heal stars
            var spPs = AddPs(root, "ImpactSparks", useHeal ? _matHealAdd : _matSparkAdd, loop: false, stretched: !useHeal);
            var sm = spPs.main;
            sm.duration = 0.7f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(radius * 2.8f, radius * 7.2f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.14f, Mathf.Clamp(radius * 0.34f, 0.20f, 0.52f));
            sm.startColor = new ParticleSystem.MinMaxGradient(Color.white, colA);
            sm.gravityModifier = useHeal ? -0.30f : 0.55f;
            var se = spPs.emission; se.rateOverTime = 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)sparkCount) });
            var ss = spPs.shape; ss.shapeType = ParticleSystemShapeType.Sphere; ss.radius = radius * 0.18f;
            AddSizeFade(spPs, 1.0f, 0.0f);

            // Layer 4: Optional billowing smoke / mist plume
            if (smokeColor.a > 0.05f)
            {
                var smkPs = AddPs(root, "ImpactSmoke", _matSmokeAlpha, loop: false);
                var mm = smkPs.main;
                mm.duration = 1.0f;
                mm.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
                mm.startSpeed = new ParticleSystem.MinMaxCurve(radius * 0.6f, radius * 2.2f);
                mm.startSize = new ParticleSystem.MinMaxCurve(radius * 0.65f, radius * 1.35f);
                mm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                mm.startColor = smokeColor;
                mm.gravityModifier = -0.25f;
                var me = smkPs.emission; me.rateOverTime = 0f;
                me.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(Mathf.RoundToInt(10 + radius * 6), 10, 26)) });
                var ms = smkPs.shape; ms.shapeType = ParticleSystemShapeType.Sphere; ms.radius = radius * 0.28f;
                AddSizeGrowFade(smkPs, 0.55f, 1.55f);
                AddAlphaFade(smkPs, smokeColor.a);
            }

            // Dynamic flash light with clean auto-fade
            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = colA;
            light.intensity = Mathf.Clamp(3.5f + radius * 2.2f, 3.5f, 10f);
            light.range = Mathf.Clamp(radius * 5f, 4.5f, 14f);
            root.AddComponent<LightFadeOut>().Init(0.32f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildSelfAura(string name, Color colA, Color colB, float radius, bool isUpwardLaunch, bool isHeal, bool isCleanse)
        {
            var root = new GameObject(name);

            // Horizontal expanding halo ring around caster
            var ringPs = AddPs(root, "AuraRing", _matRingAdd, loop: false);
            var rm = ringPs.main;
            rm.duration = 0.55f;
            rm.startLifetime = 0.48f;
            rm.startSpeed = 0f;
            rm.startSize = radius * 2.2f;
            rm.startColor = colA;
            var rps = ringPs.GetComponent<ParticleSystemRenderer>();
            rps.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var re = ringPs.emission; re.rateOverTime = 0f;
            re.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(isCleanse ? 2 : 1)) });
            AddSizeGrowFade(ringPs, 0.25f, 1.35f);
            AddColorFade(ringPs, colA, colB);

            // Rising elemental motes / sparkles / updraft stream
            Material moteMat = isHeal ? _matHealAdd : (isUpwardLaunch ? _matSmokeAlpha : _matSparkAdd);
            var upPs = AddPs(root, "RisingAura", moteMat, loop: false, stretched: !isHeal && !isUpwardLaunch);
            var um = upPs.main;
            um.duration = 0.7f;
            um.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.78f);
            um.startSpeed = new ParticleSystem.MinMaxCurve(isUpwardLaunch ? 3.5f : 1.5f, isUpwardLaunch ? 7.5f : 3.4f);
            um.startSize = new ParticleSystem.MinMaxCurve(isUpwardLaunch ? 0.55f : 0.20f, isUpwardLaunch ? 1.15f : 0.42f);
            um.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
            var ue = upPs.emission; ue.rateOverTime = 0f;
            ue.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(isCleanse ? 36 : 24)) });
            var us = upPs.shape;
            us.shapeType = ParticleSystemShapeType.Circle;
            us.radius = radius * 0.65f;
            us.rotation = new Vector3(-90f, 0f, 0f);
            AddSizeFade(upPs, 1.0f, 0.0f);

            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = colA;
            light.intensity = 4.2f;
            light.range = 6.5f;
            root.AddComponent<LightFadeOut>().Init(0.42f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildSteamStreamPrefab(string name, Color steamCol, Color heatCol)
        {
            var root = new GameObject(name);

            // Pressurized billowing white steam cone shooting forward (+Z)
            var steamPs = AddPs(root, "SteamClouds", _matSmokeAlpha, loop: true);
            var sm = steamPs.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.72f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(10.5f, 14.5f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.95f);
            sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            sm.startColor = steamCol;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            var se = steamPs.emission; se.rateOverTime = 75f;
            var ss = steamPs.shape; ss.shapeType = ParticleSystemShapeType.Cone; ss.angle = 11f; ss.radius = 0.16f;
            AddSizeGrowFade(steamPs, 0.45f, 2.2f);
            AddAlphaFade(steamPs, 0.58f);

            // Subtle scalding heat shimmer sparks inside core
            var heatPs = AddPs(root, "ScaldSparks", _matGlowAdd, loop: true);
            var hm = heatPs.main;
            hm.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            hm.startSpeed = new ParticleSystem.MinMaxCurve(12f, 16f);
            hm.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.44f);
            hm.startColor = heatCol;
            hm.simulationSpace = ParticleSystemSimulationSpace.World;
            var he = heatPs.emission; he.rateOverTime = 26f;
            var hs = heatPs.shape; hs.shapeType = ParticleSystemShapeType.Cone; hs.angle = 7f; hs.radius = 0.12f;
            AddSizeFade(heatPs, 0.9f, 0.0f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildTsunamiPrefab(string name, Color deepBlue, Color aqua, Color foam)
        {
            var root = new GameObject(name);

            // Surging ocean body wall (layered translucent aqua billows)
            var bodyPs = AddPs(root, "WaveBody", _matSmokeAlpha, loop: true);
            var bm = bodyPs.main;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.58f);
            bm.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            bm.startSize = new ParticleSystem.MinMaxCurve(1.15f, 1.85f);
            bm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            bm.startColor = new ParticleSystem.MinMaxGradient(new Color(deepBlue.r, deepBlue.g, deepBlue.b, 0.80f), new Color(aqua.r, aqua.g, aqua.b, 0.72f));
            bm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var be = bodyPs.emission; be.rateOverTime = 85f;
            var bs = bodyPs.shape; bs.shapeType = ParticleSystemShapeType.Box; bs.scale = new Vector3(4.6f, 1.6f, 0.7f);
            AddSizeGrowFade(bodyPs, 0.7f, 1.25f);
            AddAlphaFade(bodyPs, 0.78f);

            // Crashing frothy white foam crest along the top lip
            var crestPs = AddPs(root, "WaveCrestFoam", _matGlowAdd, loop: true);
            crestPs.transform.localPosition = new Vector3(0f, 0.95f, 0.35f);
            var cm = crestPs.main;
            cm.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
            cm.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.5f);
            cm.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.72f);
            cm.startColor = foam;
            cm.gravityModifier = 0.85f;
            cm.simulationSpace = ParticleSystemSimulationSpace.World;
            var ce = crestPs.emission; ce.rateOverTime = 95f;
            var cs = crestPs.shape; cs.shapeType = ParticleSystemShapeType.Box; cs.scale = new Vector3(4.8f, 0.35f, 0.45f);
            AddSizeFade(crestPs, 1.0f, 0.1f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildWhirlpoolPrefab(string name, Color deepBlue, Color aqua, Color stormViolet)
        {
            var root = new GameObject(name);

            // Swirling water funnel (orbital velocity pulls & spirals droplets!)
            var waterPs = AddPs(root, "SwirlWater", _matGlowAdd, loop: true);
            var wm = waterPs.main;
            wm.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
            wm.startSpeed = 0.2f;
            wm.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.88f);
            wm.startColor = new ParticleSystem.MinMaxGradient(aqua, deepBlue);
            wm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var we = waterPs.emission; we.rateOverTime = 85f;
            var ws = waterPs.shape; ws.shapeType = ParticleSystemShapeType.Circle; ws.radius = 2.8f; ws.rotation = new Vector3(-90f, 0f, 0f);
            var wv = waterPs.velocityOverLifetime; wv.enabled = true; wv.orbitalY = 5.2f; wv.radial = -2.2f; wv.y = 0.85f;
            AddSizeFade(waterPs, 0.9f, 0.1f);

            // Crackling violet-cyan electric sparks orbiting the vortex
            var zapPs = AddPs(root, "VortexSparks", _matSparkAdd, loop: true, stretched: true);
            var zm = zapPs.main;
            zm.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            zm.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            zm.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.46f);
            zm.startColor = new ParticleSystem.MinMaxGradient(Color.white, stormViolet);
            zm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var ze = zapPs.emission; ze.rateOverTime = 45f;
            var zs = zapPs.shape; zs.shapeType = ParticleSystemShapeType.Circle; zs.radius = 2.4f; zs.rotation = new Vector3(-90f, 0f, 0f);
            var zv = zapPs.velocityOverLifetime; zv.enabled = true; zv.orbitalY = 7.5f; zv.y = 1.6f;
            AddSizeFade(zapPs, 1.0f, 0.0f);

            // Ground vortex ring shimmer
            var ringPs = AddPs(root, "VortexRing", _matRingAdd, loop: true);
            var rm = ringPs.main;
            rm.startLifetime = 0.9f;
            rm.startSpeed = 0f;
            rm.startSize = 5.6f;
            rm.startColor = new Color(aqua.r, aqua.g, aqua.b, 0.65f);
            ringPs.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var re = ringPs.emission; re.rateOverTime = 2.2f;
            AddSizeGrowFade(ringPs, 1.15f, 0.18f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildLavaPoolPrefab(string name, Color magmaCore, Color flameDeep, Color lavaCrust, Color ashSmoke)
        {
            var root = new GameObject(name);

            // Glowing molten lava bed (horizontal overlapping molten blotches — NO plastic cylinder!)
            var bedPs = AddPs(root, "MoltenBed", _matGlowAdd, loop: true);
            var bm = bedPs.main;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.5f);
            bm.startSpeed = 0f;
            bm.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.3f);
            bm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            bm.startColor = new ParticleSystem.MinMaxGradient(magmaCore, flameDeep);
            bedPs.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var be = bedPs.emission; be.rateOverTime = 22f;
            var bs = bedPs.shape; bs.shapeType = ParticleSystemShapeType.Circle; bs.radius = 1.85f; bs.rotation = new Vector3(-90f, 0f, 0f);
            AddAlphaFade(bedPs, 0.85f);

            // Rising crackling embers & magma bubbles
            var emberPs = AddPs(root, "LavaEmbers", _matFlameAdd, loop: true);
            var em = emberPs.main;
            em.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
            em.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
            em.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
            em.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.25f), magmaCore);
            em.simulationSpace = ParticleSystemSimulationSpace.World;
            var ee = emberPs.emission; ee.rateOverTime = 38f;
            var es = emberPs.shape; es.shapeType = ParticleSystemShapeType.Circle; es.radius = 2.1f; es.rotation = new Vector3(-90f, 0f, 0f);
            AddSizeFade(emberPs, 1.0f, 0.0f);

            // Dark volcanic heat smoke curling off the pool
            var smkPs = AddPs(root, "VolcanicSmoke", _matSmokeAlpha, loop: true);
            var sm = smkPs.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.7f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.4f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
            sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            sm.startColor = ashSmoke;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            var se = smkPs.emission; se.rateOverTime = 16f;
            var ss = smkPs.shape; ss.shapeType = ParticleSystemShapeType.Circle; ss.radius = 2.0f; ss.rotation = new Vector3(-90f, 0f, 0f);
            AddSizeGrowFade(smkPs, 0.6f, 1.6f);
            AddAlphaFade(smkPs, 0.52f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildFireTornadoPrefab(string name, Color flameHot, Color flameCore, Color ashSmoke)
        {
            var root = new GameObject(name);

            // Towering helical fire funnel (FlameWisps orbiting rapidly upward in expanding cone!)
            var firePs = AddPs(root, "FlameHelix", _matFlameAdd, loop: true);
            var fm = firePs.main;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(0.95f, 1.45f);
            fm.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            fm.startSize = new ParticleSystem.MinMaxCurve(0.75f, 1.45f);
            fm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            fm.startColor = new ParticleSystem.MinMaxGradient(flameHot, flameCore);
            fm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var fe = firePs.emission; fe.rateOverTime = 95f;
            var fs = firePs.shape; fs.shapeType = ParticleSystemShapeType.Cone; fs.angle = 20f; fs.radius = 0.65f; fs.rotation = new Vector3(-90f, 0f, 0f);
            var fv = firePs.velocityOverLifetime; fv.enabled = true; fv.orbitalY = 8.2f; fv.y = 3.8f; fv.radial = 0.85f;
            AddSizeGrowFade(firePs, 0.65f, 1.35f);
            AddColorFade(firePs, flameHot, flameCore);

            // Swirling embers spinning outward
            var spPs = AddPs(root, "TornadoEmbers", _matSparkAdd, loop: true, stretched: true);
            var spm = spPs.main;
            spm.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            spm.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.5f);
            spm.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
            spm.startColor = new ParticleSystem.MinMaxGradient(Color.white, flameHot);
            spm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var spe = spPs.emission; spe.rateOverTime = 55f;
            var sps = spPs.shape; sps.shapeType = ParticleSystemShapeType.Cone; sps.angle = 24f; sps.radius = 0.8f; sps.rotation = new Vector3(-90f, 0f, 0f);
            var spv = spPs.velocityOverLifetime; spv.enabled = true; spv.orbitalY = 10.5f; spv.y = 4.5f; spv.radial = 1.2f;
            AddSizeFade(spPs, 1.0f, 0.0f);

            // Dark swirling ash crown at top
            var smkPs = AddPs(root, "AshVortex", _matSmokeAlpha, loop: true);
            smkPs.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var sm = smkPs.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.5f);
            sm.startSpeed = 0.5f;
            sm.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            sm.startColor = ashSmoke;
            sm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var se = smkPs.emission; se.rateOverTime = 28f;
            var ss = smkPs.shape; ss.shapeType = ParticleSystemShapeType.Cone; ss.angle = 28f; ss.radius = 1.1f; ss.rotation = new Vector3(-90f, 0f, 0f);
            var sv = smkPs.velocityOverLifetime; sv.enabled = true; sv.orbitalY = 6.2f; sv.y = 2.6f;
            AddAlphaFade(smkPs, 0.55f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildWaterPlatformPrefab(string name, Color aqua, Color foam)
        {
            var root = new GameObject(name);

            // Glowing horizontal arcane water disc
            var discPs = AddPs(root, "WaterDisc", _matRingAdd, loop: true);
            var dm = discPs.main;
            dm.startLifetime = 1.4f;
            dm.startSpeed = 0f;
            dm.startSize = 4.2f;
            dm.startColor = aqua;
            discPs.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var de = discPs.emission; de.rateOverTime = 2.4f;
            AddAlphaFade(discPs, 0.78f);

            // Gently rising cool aqua mist
            var mistPs = AddPs(root, "PlatformMist", _matSmokeAlpha, loop: true);
            var mm = mistPs.main;
            mm.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            mm.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            mm.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            mm.startColor = new Color(foam.r, foam.g, foam.b, 0.40f);
            var me = mistPs.emission; me.rateOverTime = 24f;
            var ms = mistPs.shape; ms.shapeType = ParticleSystemShapeType.Circle; ms.radius = 1.9f; ms.rotation = new Vector3(-90f, 0f, 0f);
            AddAlphaFade(mistPs, 0.42f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildThermalShockBurstPrefab(string name, Color steamWhite, Color flameHot, Color flameCore)
        {
            var root = new GameObject(name);

            // Layer 1: Wide horizontal superheated pressure shockwave ring expanding to 3m radius (6m diameter)
            var ringPs = AddPs(root, "ThermalShockRing", _matRingAdd, loop: false);
            var rm = ringPs.main;
            rm.duration = 0.55f;
            rm.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.42f);
            rm.startSpeed = 0f;
            rm.startSize = new ParticleSystem.MinMaxCurve(5.6f, 6.4f);
            rm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.90f, 0.65f, 0.95f), flameCore);
            ringPs.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var re = ringPs.emission; re.rateOverTime = 0f;
            re.SetBursts(new[] { new ParticleSystem.Burst(0f, 2), new ParticleSystem.Burst(0.06f, 1) });
            AddSizeGrowFade(ringPs, 0.12f, 1.05f);
            AddColorFade(ringPs, Color.white, flameCore);

            // Layer 2: Dense radial superheated boiling steam cloud blasting outward to 3.0m
            var steamPs = AddPs(root, "SuperheatedSteam", _matSmokeAlpha, loop: false);
            var sm = steamPs.main;
            sm.duration = 0.85f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(4.2f, 7.2f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
            sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            sm.startColor = new ParticleSystem.MinMaxGradient(steamWhite, new Color(1.0f, 0.82f, 0.66f, 0.52f));
            sm.gravityModifier = -0.35f;
            var se = steamPs.emission; se.rateOverTime = 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });
            var ss = steamPs.shape; ss.shapeType = ParticleSystemShapeType.Circle; ss.radius = 0.45f; ss.rotation = new Vector3(-90f, 0f, 0f);
            var sLim = steamPs.limitVelocityOverLifetime; sLim.enabled = true; sLim.dampen = 0.24f; sLim.limit = 0.8f;
            AddSizeGrowFade(steamPs, 0.55f, 1.75f);
            AddAlphaFade(steamPs, 0.66f);

            // Layer 3: Blazing inner thermal vapor flash
            var flashPs = AddPs(root, "ThermalCoreFlash", _matFlameAdd, loop: false);
            var fm = flashPs.main;
            fm.duration = 0.45f;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
            fm.startSpeed = new ParticleSystem.MinMaxCurve(3.0f, 6.5f);
            fm.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            fm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            fm.startColor = new ParticleSystem.MinMaxGradient(flameHot, flameCore);
            var fe = flashPs.emission; fe.rateOverTime = 0f;
            fe.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
            var fs = flashPs.shape; fs.shapeType = ParticleSystemShapeType.Sphere; fs.radius = 0.4f;
            AddSizeFade(flashPs, 1.1f, 0f);
            AddColorFade(flashPs, Color.white, flameCore);

            // Layer 4: Razor-sharp superheated steam & ember streaks
            var spPs = AddPs(root, "BoilingSparks", _matSparkAdd, loop: false, stretched: true);
            var spm = spPs.main;
            spm.duration = 0.5f;
            spm.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.44f);
            spm.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 12.5f);
            spm.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
            spm.startColor = new ParticleSystem.MinMaxGradient(Color.white, flameHot);
            var spe = spPs.emission; spe.rateOverTime = 0f;
            spe.SetBursts(new[] { new ParticleSystem.Burst(0f, 38) });
            var sps = spPs.shape; sps.shapeType = ParticleSystemShapeType.Sphere; sps.radius = 0.35f;
            AddSizeFade(spPs, 1.0f, 0f);

            var light = root.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1.0f, 0.72f, 0.35f);
            light.intensity = 6.5f;
            light.range = 8.5f;
            var fade = root.AddComponent<LightFadeOut>();
            fade.Init(0.36f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildSpeedTrailPrefab(string name, Color aquaWhite, Color flameGold)
        {
            var root = new GameObject(name);

            // Layer 1: Crisp stretched wind/speedlines trailing in world space
            var streakPs = AddPs(root, "SpeedLines", _matSparkAdd, loop: true, stretched: true);
            var sm = streakPs.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.36f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            sm.startColor = new ParticleSystem.MinMaxGradient(aquaWhite, flameGold);
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            var se = streakPs.emission; se.rateOverTime = 42f;
            var ss = streakPs.shape; ss.shapeType = ParticleSystemShapeType.Sphere; ss.radius = 0.55f;
            AddSizeFade(streakPs, 1.0f, 0f);
            AddColorFade(streakPs, aquaWhite, flameGold);

            // Layer 2: Soft glowing slipstream vapor wisps
            var wispPs = AddPs(root, "SlipstreamMist", _matSmokeAlpha, loop: true);
            var wm = wispPs.main;
            wm.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            wm.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            wm.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.78f);
            wm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            wm.startColor = new Color(0.88f, 0.95f, 1.0f, 0.35f);
            wm.simulationSpace = ParticleSystemSimulationSpace.World;
            var we = wispPs.emission; we.rateOverTime = 24f;
            var ws = wispPs.shape; ws.shapeType = ParticleSystemShapeType.Sphere; ws.radius = 0.45f;
            AddSizeGrowFade(wispPs, 0.6f, 1.3f);
            AddAlphaFade(wispPs, 0.38f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildMeleeSurfaceHitPrefab(string name)
        {
            var root = new GameObject(name);

            // Layer 1: Realistic stone/wood impact dust puff
            var dustPs = AddPs(root, "ImpactDust", _matSmokeAlpha, loop: false);
            var dm = dustPs.main;
            dm.duration = 0.55f;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.56f);
            dm.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 2.8f);
            dm.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
            dm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            dm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.76f, 0.72f, 0.66f, 0.68f), new Color(0.52f, 0.49f, 0.45f, 0.55f));
            dm.gravityModifier = 0.18f;
            var de = dustPs.emission; de.rateOverTime = 0f;
            de.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
            var ds = dustPs.shape; ds.shapeType = ParticleSystemShapeType.Hemisphere; ds.radius = 0.08f;
            AddSizeGrowFade(dustPs, 0.45f, 1.45f);
            AddAlphaFade(dustPs, 0.65f);

            // Layer 2: Crisp kinetic spark/debris flecks flying off the surface
            var chipPs = AddPs(root, "ImpactChips", _matSparkAdd, loop: false, stretched: true);
            var cm = chipPs.main;
            cm.duration = 0.35f;
            cm.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);
            cm.startSpeed = new ParticleSystem.MinMaxCurve(2.6f, 6.2f);
            cm.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
            cm.startColor = new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.90f, 0.70f), new Color(0.92f, 0.72f, 0.45f));
            cm.gravityModifier = 0.85f;
            var ce = chipPs.emission; ce.rateOverTime = 0f;
            ce.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });
            var cs = chipPs.shape; cs.shapeType = ParticleSystemShapeType.Hemisphere; cs.radius = 0.05f;
            AddSizeFade(chipPs, 1.0f, 0f);

            // Layer 3: Subtle kinetic shock ring (small, crisp — NOT a white ball!)
            var ringPs = AddPs(root, "ImpactRing", _matRingAdd, loop: false);
            var rm = ringPs.main;
            rm.duration = 0.25f;
            rm.startLifetime = 0.18f;
            rm.startSpeed = 0f;
            rm.startSize = 0.48f;
            rm.startColor = new Color(0.95f, 0.88f, 0.76f, 0.65f);
            var re = ringPs.emission; re.rateOverTime = 0f;
            re.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            AddSizeGrowFade(ringPs, 0.2f, 1.1f);
            AddAlphaFade(ringPs, 0.6f);

            return SaveAsPrefab(root, name);
        }

        private static GameObject BuildMeleeFleshHitPrefab(string name)
        {
            var root = new GameObject(name);

            // Layer 1: Crisp impact flash ring
            var ringPs = AddPs(root, "HitRing", _matRingAdd, loop: false);
            var rm = ringPs.main;
            rm.duration = 0.25f;
            rm.startLifetime = 0.20f;
            rm.startSpeed = 0f;
            rm.startSize = 0.68f;
            rm.startColor = new Color(1.0f, 0.80f, 0.38f, 0.90f);
            var re = ringPs.emission; re.rateOverTime = 0f;
            re.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            AddSizeGrowFade(ringPs, 0.25f, 1.15f);
            AddColorFade(ringPs, Color.white, new Color(1f, 0.42f, 0.16f));

            // Layer 2: Punchy golden-crimson sparks
            var spPs = AddPs(root, "HitSparks", _matSparkAdd, loop: false, stretched: true);
            var sm = spPs.main;
            sm.duration = 0.32f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(3.4f, 7.8f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.18f);
            sm.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.94f, 0.68f), new Color(1f, 0.34f, 0.18f));
            sm.gravityModifier = 0.45f;
            var se = spPs.emission; se.rateOverTime = 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
            var ss = spPs.shape; ss.shapeType = ParticleSystemShapeType.Sphere; ss.radius = 0.08f;
            AddSizeFade(spPs, 1.0f, 0f);

            return SaveAsPrefab(root, name);
        }

        private static void ConfigureThermalShock133Asset(GameObject shockPrefab)
        {
            var spell = AssetDatabase.LoadAssetAtPath<SpellDefinition>($"{SpellsRoot}/Spell_133.asset");
            if (spell == null) return;

            spell.displayName = "Термический шок";
            spell.lmbDescription = "Мгновенный выброс перегретого пара вокруг игрока (R=3 м): 35 урона (+10 за каждый негативный эффект), снимает все эффекты с задетых целей.";
            spell.rmbDescription = "Выброс пара (R=3 м, 35 + 10 за эффект врага), 15 урона себе, снимает все эффекты с себя и даёт +20% скорости на 3 сек.";
            spell.primaryColor = new Color(1.0f, 0.56f, 0.20f, 1f);
            spell.secondaryColor = new Color(0.86f, 0.92f, 0.98f, 1f);

            spell.lmbBaseDamage = 35f;
            spell.lmbRadius = 3.0f;
            spell.rmbSelfDamage = 15f;
            spell.rmbRadius = 3.0f;
            spell.rmbDuration = 3.0f;
            spell.rmbCleanseAllDebuffs = true;

            spell.lmbCastVfxPrefab = null;
            spell.lmbProjectileVfxPrefab = null;
            spell.lmbHitVfxPrefab = shockPrefab;
            spell.rmbCastVfxPrefab = shockPrefab;

            var hissClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Resources/Audio/SFX/sfx_133_thermal_hiss.wav");
            spell.lmbCastSfx = null;
            spell.lmbHitSfx = hissClip;
            spell.lmbLoopSfx = null;
            spell.rmbCastSfx = hissClip;
            spell.sfxVolume = 0.78f;

            EditorUtility.SetDirty(spell);
        }
        // -------------------------------------------------------------------------
        private static ParticleSystem AddPs(GameObject parent, string childName, Material mat, bool loop, bool stretched = false)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(parent.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = loop;
            main.duration = loop ? 2.0f : 1.0f;
            main.maxParticles = 300;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                if (stretched)
                {
                    r.renderMode = ParticleSystemRenderMode.Stretch;
                    r.velocityScale = 0.08f;
                    r.lengthScale = 2.0f;
                }
            }
            return ps;
        }

        private static void AddSizeFade(ParticleSystem ps, float startScale, float endScale)
        {
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, startScale, 1f, endScale));
        }

        private static void AddSizeGrowFade(ParticleSystem ps, float startScale, float endScale)
        {
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, startScale, 1f, endScale));
        }

        private static void AddColorFade(ParticleSystem ps, Color startCol, Color endCol)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 0.6f), new GradientColorKey(endCol * 0.5f, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.80f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        private static void AddAlphaFade(ParticleSystem ps, float peakAlpha)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peakAlpha, 0.18f), new GradientAlphaKey(peakAlpha * 0.7f, 0.65f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        private static GameObject SaveAsPrefab(GameObject root, string prefabName)
        {
            string path = $"{PrefabRoot}/{prefabName}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void AssignSpell(string code, GameObject projPrefab, GameObject hitPrefab, GameObject rmbPrefab)
        {
            var spell = AssetDatabase.LoadAssetAtPath<SpellDefinition>($"{SpellsRoot}/Spell_{code}.asset");
            if (spell == null) return;
            // Always keep lmbCastVfxPrefab null so no center-screen circle blocks the crosshair!
            spell.lmbCastVfxPrefab = null;
            spell.lmbProjectileVfxPrefab = projPrefab;
            spell.lmbHitVfxPrefab = hitPrefab;
            spell.rmbCastVfxPrefab = rmbPrefab;
            EditorUtility.SetDirty(spell);
        }
    }
}
