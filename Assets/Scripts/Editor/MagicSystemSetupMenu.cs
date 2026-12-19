using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using MageArena.Combat;
using MageArena.Magic;
using MageArena.Movement;

namespace MageArena.EditorTools
{
    public static class MagicSystemSetupMenu
    {
        private const string ConfigRoot = "Assets/Configs/Magic";
        private const string SpellsFolder = "Assets/Configs/Magic/Spells";
        private const string MatrixConfigPath = ConfigRoot + "/ElementMatrixConfig.asset";
        private const string DatabasePath = ConfigRoot + "/SpellDatabase.asset";

        [MenuItem("MageArena/Setup Stage 2 Magic System")]
        public static void SetupStage2()
        {
            Directory.CreateDirectory(ConfigRoot);
            Directory.CreateDirectory(SpellsFolder);

            var matrix = CreateOrLoadAsset<ElementMatrixConfig>(MatrixConfigPath);
            ConfigureMatrixDefaults(matrix);

            var spells = BuildAll19Spells(matrix);

            var db = CreateOrLoadAsset<SpellDatabase>(DatabasePath);
            db.matrixConfig = matrix;
            db.spells = spells;
            db.RebuildCache();
            EditorUtility.SetDirty(db);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            WirePlayer(db, matrix);
            CreateOrUpdateScarecrowDummy(matrix);
            SetupMagicHud();

            Debug.Log($"Stage 2 Magic System configured! Created {spells.Count} spell assets, ScarecrowDummy, and Magic HUD.");
        }

        /// <summary>
        /// Non-destructive scene wiring for arena builders (e.g. NightClubArenaBuilderMenu):
        /// Wires Player (CombatTarget, SpellCasterController) and MagicHudUI against existing
        /// ElementMatrixConfig &amp; SpellDatabase WITHOUT overwriting any Spell_*.asset files or spawning ScarecrowDummy.
        /// Also guarantees selfDamageMinHpFloor remains 0f so players can always self-kill across all modes.
        /// </summary>
        public static void WireScenePlayerAndHudOnly()
        {
            var matrix = AssetDatabase.LoadAssetAtPath<ElementMatrixConfig>(MatrixConfigPath);
            var db = AssetDatabase.LoadAssetAtPath<SpellDatabase>(DatabasePath);
            if (matrix == null || db == null)
            {
                SetupStage2();
                return;
            }

            if (matrix.selfDamageMinHpFloor != 0f)
            {
                matrix.selfDamageMinHpFloor = 0f;
                EditorUtility.SetDirty(matrix);
                AssetDatabase.SaveAssets();
            }

            WirePlayer(db, matrix);
            SetupMagicHud();
        }

        private static void ConfigureMatrixDefaults(ElementMatrixConfig m)
        {
            m.playerMaxHp = 100f;
            m.selfDamageMinHpFloor = 0f;
            m.selfHazardDamageMultiplier = 0.5f;
            m.meleeDamage = 20f;
            m.meleeRange = 2.4f;
            m.meleeCooldown = 0.45f;

            m.wetDefaultDuration = 4f;
            m.wetEnhancedDuration = 6f;
            m.wetSlowPercent = 0.10f;
            m.wetLightningDamageMultiplier = 1.5f;

            m.burningDefaultDps = 6f;
            m.burningDefaultDuration = 3f;
            m.burningEnhancedDps = 10f;
            m.burningEnhancedDuration = 4f;
            m.burningExtendDuration = 3f;

            m.electrifiedDefaultDuration = 2f;
            m.electrifiedSlowPercent = 0.10f;
            m.electrifiedAimKickDegrees = 2.5f;

            m.scaldDefaultDps = 8f;
            m.scaldDefaultDuration = 3f;
            m.scaldExtinguishableByWater = false;
            m.hazardSlowPercent = 0.30f;

            m.waterBaseDamage = 12f;
            m.waterVsElectrifiedBonus = 15f;

            m.stormBaseDamage = 15f;
            m.stormVsCleanDamage = 8f;
            m.stormVsWetOrBurningDamage = 20f;
            m.stormVsElectrifiedDamage = 10f;

            m.flameBaseDamage = 18f;
            m.flameVsWetSteamBonus = 10f;
            m.flameVsBurningFlashBonus = 5f;

            EditorUtility.SetDirty(m);
        }

        private static List<SpellDefinition> BuildAll19Spells(ElementMatrixConfig cfg)
        {
            var list = new List<SpellDefinition>(19);

            // 1: Water / Водяной болт
            list.Add(MakeSpell("1", "Водяной болт", cfg.waterColor, Color.white, s =>
            {
                s.lmbDescription = "Быстрый болт (12; 27 по электризованному). Тушит горение, мочит чистых.";
                s.rmbDescription = "Тушит горение; если чист — Мокрый 4с (блок 1 огня, -10% скор.).";
                s.lmbBehavior = SpellLmbBehavior.WaterBolt;
                s.lmbBaseDamage = 12f;
                s.lmbBonusVsElectrified = 15f;
                s.lmbProjectileSpeed = 36f;
                s.lmbWetDuration = 4f;
                s.lmbExtinguishEnhancedBurn = false;
                s.rmbBehavior = SpellRmbBehavior.SelfWater;
                s.rmbSelfDamage = 0f;
                s.rmbWetDuration = 4f;
                s.rmbFireBlockCharges = 1;
                s.rmbCleanseBurning = true;
                s.rmbExtinguishEnhancedBurn = false;
            }));

            // 2: Storm / Разряд
            list.Add(MakeSpell("2", "Разряд", cfg.stormColor, Color.white, s =>
            {
                s.lmbDescription = "Молния: 20 по мокрой/горящей (снятие), 8 чистой (+Электр.), 10 электр.";
                s.rmbDescription = "Удар по себе: 20 (мокр/горит), 8 (чист, сброс замедл.), 10 (электр.).";
                s.lmbBehavior = SpellLmbBehavior.StormBolt;
                s.lmbBaseDamage = 15f;
                s.lmbDamageVsCleanOverride = 8f;
                s.lmbDamageVsWetOrBurningOverride = 20f;
                s.lmbRange = 40f;
                s.rmbBehavior = SpellRmbBehavior.SelfStorm;
                s.rmbSelfDamage = 8f;
                s.rmbSelfDamageIfStatus = 20f;
                s.rmbSelfDamageIfElectrified = 10f;
                s.rmbCleanseSlows = true;
            }));

            // 3: Flame / Огненный шар
            list.Add(MakeSpell("3", "Огненный шар", cfg.flameColor, Color.yellow, s =>
            {
                s.lmbDescription = "Шар 18 + горение 6/с 3с (+10 паром по мокрой; +5 вспышка и +3с горящей).";
                s.rmbDescription = "Поджигает себя (6/с, 1.5с = 9 DoT), снимает мокрость (анти-мокрость).";
                s.lmbBehavior = SpellLmbBehavior.Fireball;
                s.lmbBaseDamage = 18f;
                s.lmbBonusVsWet = 10f;
                s.lmbBonusVsBurning = 5f;
                s.lmbProjectileSpeed = 28f;
                s.lmbBurnDps = 6f;
                s.lmbBurnDuration = 3f;
                s.lmbBurnTier = 1;
                s.rmbBehavior = SpellRmbBehavior.SelfFlame;
                s.rmbBurnDps = 6f;
                s.rmbBurnDuration = 1.5f;
                s.rmbBurnTier = 1;
                s.rmbCleanseWet = true;
            }));

            // 11: Вода+Вода / Двойные струи
            list.Add(MakeSpell("11", "Двойные струи", cfg.waterColor, new Color(0.5f, 0.9f, 1f), s =>
            {
                s.lmbDescription = "2 струи суммарно 24 (54 по электр.). Тушит горение ЛЮБОЙ силы.";
                s.rmbDescription = "Тушит любое своё горение. Мокрый 6с, защита от 2 огненных попаданий.";
                s.lmbBehavior = SpellLmbBehavior.TwinWaterStreams;
                s.lmbBaseDamage = 24f;
                s.lmbProjectileCount = 2;
                s.lmbProjectileSpeed = 38f;
                s.lmbWetDuration = 6f;
                s.lmbExtinguishEnhancedBurn = true;
                s.rmbBehavior = SpellRmbBehavior.SelfWater;
                s.rmbSelfDamage = 0f;
                s.rmbWetDuration = 6f;
                s.rmbFireBlockCharges = 2;
                s.rmbCleanseBurning = true;
                s.rmbExtinguishEnhancedBurn = true;
                s.rmbApplyWetAfterExtinguish = true;
            }));

            // 12: Вода+Шторм / Шокирующая вода
            list.Add(MakeSpell("12", "Шокирующая вода", new Color(0.35f, 0.72f, 1f), cfg.stormColor, s =>
            {
                s.lmbDescription = "Водяной болт + дуга: 27 мгновенного урона без статуса, снимает Мокрый.";
                s.rmbDescription = "Рывок на 6м по взгляду (работает в воздухе), 2 урона, тушит горение.";
                s.lmbBehavior = SpellLmbBehavior.ShockingWater;
                s.lmbBaseDamage = 27f;
                s.lmbProjectileSpeed = 38f;
                s.rmbBehavior = SpellRmbBehavior.SelfDashForward;
                s.rmbSelfDamage = 2f;
                s.rmbMobilityDistance = 6f;
                s.rmbMobilityDuration = 0.16f;
                s.rmbCleanseBurning = true;
            }));

            // 13: Вода+Пламя / Пар
            list.Add(MakeSpell("13", "Пар", cfg.steamColor, cfg.flameColor, s =>
            {
                s.lmbDescription = "Удерживайте ЛКМ: поток пара (20→2 урона/с по дистанции), тушит горение.";
                s.rmbDescription = "Паровой выброс под ногами: высокий вертикальный подброс, тушит горение.";
                s.lmbBehavior = SpellLmbBehavior.SteamStream;
                s.lmbIsChanneled = true;
                s.lmbBaseDamage = 20f;
                s.lmbMinFalloffDamage = 2f;
                s.lmbRange = 11f;
                s.lmbRadius = 0.75f;
                s.lmbTickInterval = 0.2f;
                s.rmbBehavior = SpellRmbBehavior.SelfSteamLaunch;
                s.rmbSelfDamage = 0f;
                s.rmbLaunchVelocity = 13.5f;
                s.rmbCleanseBurning = true;
            }));

            // 22: Шторм+Шторм / Гроза
            list.Add(MakeSpell("22", "Гроза", new Color(0.55f, 0.35f, 1f), Color.cyan, s =>
            {
                s.lmbDescription = "Цепная молния (до +2 целей): 40 по мокр./горящ. (снятие), 20 чистым (+Электр.).";
                s.rmbDescription = "Удар по себе: 35 (мокр/горит), 12 (чист), сброс замедл. + иммунитет 1с.";
                s.lmbBehavior = SpellLmbBehavior.ChainLightning;
                s.lmbBaseDamage = 40f;
                s.lmbDamageVsCleanOverride = 20f;
                s.lmbDamageVsWetOrBurningOverride = 40f;
                s.lmbDamageVsElectrifiedOverride = 20f;
                s.lmbRange = 42f;
                s.lmbChainTargets = 2;
                s.lmbChainRadius = 8f;
                s.rmbBehavior = SpellRmbBehavior.SelfStorm;
                s.rmbSelfDamage = 12f;
                s.rmbSelfDamageIfStatus = 35f;
                s.rmbSelfDamageIfElectrified = 18f;
                s.rmbStatusImmunityDuration = 1.0f;
                s.rmbCleanseSlows = true;
            }));

            // 23: Шторм+Пламя / Плазма
            list.Add(MakeSpell("23", "Плазма", new Color(1f, 0.25f, 0.65f), cfg.flameColor, s =>
            {
                s.lmbDescription = "Медленный сгусток 30 + горение 6/с 3с (+10 мокрой; +10 и 6с горящей).";
                s.rmbDescription = "Диагональный рывок-взрыв в направлении взгляда (0 урона).";
                s.lmbBehavior = SpellLmbBehavior.PlasmaOrb;
                s.lmbBaseDamage = 30f;
                s.lmbBonusVsWet = 10f;
                s.lmbBonusVsBurning = 10f;
                s.lmbProjectileSpeed = 16f;
                s.lmbBurnDps = 6f;
                s.lmbBurnDuration = 3f;
                s.lmbBurnExtendMax = 6f;
                s.lmbBurnTier = 1;
                s.rmbBehavior = SpellRmbBehavior.SelfDiagonalBurst;
                s.rmbSelfDamage = 0f;
                s.rmbMobilityDistance = 7f;
                s.rmbMobilityDuration = 0.18f;
            }));

            // 33: Пламя+Пламя / Огненный шторм
            list.Add(MakeSpell("33", "Огненный шторм", new Color(1f, 0.28f, 0.05f), Color.yellow, s =>
            {
                s.lmbDescription = "Большой шар 25 + усил. горение 10/с 4с (+20 мокрой; +10 и +3с горящей).";
                s.rmbDescription = "Поджигает себя (10/с, 2с = 20 DoT), снимает мокрость.";
                s.lmbBehavior = SpellLmbBehavior.FirestormOrb;
                s.lmbBaseDamage = 25f;
                s.lmbBonusVsWet = 20f;
                s.lmbBonusVsBurning = 10f;
                s.lmbProjectileSpeed = 24f;
                s.lmbBurnDps = 10f;
                s.lmbBurnDuration = 4f;
                s.lmbBurnTier = 2;
                s.rmbBehavior = SpellRmbBehavior.SelfFlame;
                s.rmbBurnDps = 10f;
                s.rmbBurnDuration = 2f;
                s.rmbBurnTier = 2;
                s.rmbCleanseWet = true;
            }));

            // 111: Вода×3 / Цунами
            list.Add(MakeSpell("111", "Цунами", new Color(0.12f, 0.55f, 0.98f), Color.white, s =>
            {
                s.lmbDescription = "Широкая волна (R=6м): 35 урона, тушит ВСЕХ горящих, НЕ накладывает Мокрый.";
                s.rmbDescription = "Большая физическая водяная платформа под ногами (7с) + тушение в R=4м.";
                s.lmbBehavior = SpellLmbBehavior.TsunamiWave;
                s.lmbBaseDamage = 35f;
                s.lmbRadius = 6f;
                s.lmbProjectileSpeed = 16f;
                s.lmbDuration = 1.6f;
                s.lmbNoWetOnHit = true;
                s.lmbExtinguishEnhancedBurn = true;
                s.rmbBehavior = SpellRmbBehavior.SelfWaterPlatform;
                s.rmbRadius = 4f;
                s.rmbDuration = 7f;
                s.rmbCleanseBurning = true;
                s.rmbExtinguishEnhancedBurn = true;
            }));

            // 112: Вода×2+Шторм / Электрический водоворот
            list.Add(MakeSpell("112", "Электрический водоворот", new Color(0.2f, 0.78f, 0.98f), cfg.stormColor, s =>
            {
                s.lmbDescription = "Водоворот: 40 урона за 2с, притягивает, оглушает мокрых (0.75с), мочит.";
                s.rmbDescription = "Водоворот вокруг игрока: притягивает, 25 урона за 2с, мочит, тушит.";
                s.lmbBehavior = SpellLmbBehavior.ElectricWhirlpool;
                s.lmbBaseDamage = 40f;
                s.lmbRange = 28f;
                s.lmbRadius = 4.2f;
                s.lmbDuration = 2f;
                s.lmbPullForce = 24f;
                s.lmbStunDuration = 0.75f;
                s.rmbBehavior = SpellRmbBehavior.SelfWhirlpool;
                s.rmbSelfDamage = 25f;
                s.rmbRadius = 4.2f;
                s.rmbDuration = 2f;
            }));

            // 113: Вода×2+Пламя / Кипяток
            list.Add(MakeSpell("113", "Кипяток", new Color(0.85f, 0.55f, 0.42f), cfg.steamColor, s =>
            {
                s.lmbDescription = "Струя кипятка: 38 + Ожог 8/с 3с (НЕ тушится водой), тушит обычн. горение.";
                s.rmbDescription = "Гейзер под ногами: мощный выброс вверх, 2 урона себе, тушит горение.";
                s.lmbBehavior = SpellLmbBehavior.BoilingWater;
                s.lmbBaseDamage = 38f;
                s.lmbRange = 14f;
                s.lmbScaldDps = 8f;
                s.lmbScaldDuration = 3f;
                s.lmbExtinguishEnhancedBurn = false;
                s.rmbBehavior = SpellRmbBehavior.SelfGeyserLaunch;
                s.rmbSelfDamage = 2f;
                s.rmbLaunchVelocity = 17.5f;
                s.rmbCleanseBurning = true;
            }));

            // 122: Вода+Шторм×2 / Разрядник
            list.Add(MakeSpell("122", "Разрядник", new Color(0.45f, 0.58f, 1f), Color.white, s =>
            {
                s.lmbDescription = "Сноп из 3 молний по 22 (до 66). Мокрых оглушает 0.75с, снимает статусы.";
                s.rmbDescription = "Заклинание бьёт владельца (33 урона себе).";
                s.lmbBehavior = SpellLmbBehavior.TripleLightning;
                s.lmbBaseDamage = 22f;
                s.lmbProjectileCount = 3;
                s.lmbRange = 36f;
                s.lmbChainRadius = 7f;
                s.lmbStunDuration = 0.75f;
                s.rmbBehavior = SpellRmbBehavior.SelfDirectStrike;
                s.rmbSelfDamage = 33f;
            }));

            // 123: Вода+Шторм+Пламя / Триединство
            list.Add(MakeSpell("123", "Триединство", new Color(0.95f, 0.8f, 0.35f), cfg.healColor, s =>
            {
                s.lmbDescription = "Исцеляющий снаряд: восстанавливает +30 HP любому игроку (союзнику или врагу).";
                s.rmbDescription = "Исцеляет игрока на +20 HP (негативные эффекты остаются).";
                s.lmbBehavior = SpellLmbBehavior.TrinityBolt;
                s.lmbBaseDamage = 45f;
                s.lmbHealAmount = 30f;
                s.lmbTrinityWaterDamage = 15f;
                s.lmbTrinityStormDamage = 20f;
                s.lmbTrinityFlameDamage = 10f;
                s.lmbProjectileSpeed = 30f;
                s.lmbBurnDps = 6f;
                s.lmbBurnDuration = 2f;
                s.lmbBurnTier = 1;
                s.rmbBehavior = SpellRmbBehavior.SelfHealKeepDebuffs;
                s.rmbSelfDamage = 0f;
                s.rmbSelfHeal = 20f;
            }));

            // 133: Вода+Пламя×2 / Термический шок
            list.Add(MakeSpell("133", "Термический шок", new Color(1f, 0.56f, 0.2f), new Color(0.86f, 0.92f, 0.98f), s =>
            {
                s.lmbDescription = "Мгновенный выброс перегретого пара вокруг игрока (R=3 м): 35 урона (+10 за каждый негативный эффект), снимает все эффекты с задетых целей.";
                s.rmbDescription = "Выброс пара (R=3 м, 35 + 10 за эффект врага), 15 урона себе, снимает все эффекты с себя и даёт +20% скорости на 3 сек.";
                s.lmbBehavior = SpellLmbBehavior.LavaGrenade;
                s.lmbBaseDamage = 35f;
                s.lmbRadius = 3f;
                s.lmbProjectileSpeed = 20f;
                s.lmbHazardDps = 10f;
                s.lmbHazardDuration = 6f;
                s.lmbHazardRadius = 2.5f;
                s.lmbSlowPercent = 0.30f;
                s.rmbBehavior = SpellRmbBehavior.SelfLavaPoolUnderFeet;
                s.rmbSelfDamage = 15f;
                s.rmbDuration = 3f;
                s.rmbRadius = 3f;
                s.rmbCleanseAllDebuffs = true;
                s.rmbHazardDps = 10f;
                s.rmbHazardDuration = 6f;
                s.rmbHazardRadius = 2.5f;
                s.rmbSelfHazardDamageMultiplier = 0.5f;
            }));

            // 222: Шторм×3 / Небесный гнев
            list.Add(MakeSpell("222", "Небесный гнев", new Color(0.72f, 0.52f, 1f), Color.white, s =>
            {
                s.lmbDescription = "Грозовой удар по области: 60 урона, полностью снимает Мокрый и Горение.";
                s.rmbDescription = "Молния в себя (30 урона): снимает ВСЕ дебаффы, оглушает врагов R=4м на 0.5с.";
                s.lmbBehavior = SpellLmbBehavior.SkyWrathAoE;
                s.lmbBaseDamage = 60f;
                s.lmbRange = 42f;
                s.lmbRadius = 4.5f;
                s.rmbBehavior = SpellRmbBehavior.SelfSkyCleanseStunAoE;
                s.rmbSelfDamage = 30f;
                s.rmbStunRadius = 4f;
                s.rmbStunDuration = 0.5f;
                s.rmbCleanseAllDebuffs = true;
            }));

            // 223: Шторм×2+Пламя / Огненный торнадо
            list.Add(MakeSpell("223", "Огненный торнадо", new Color(1f, 0.58f, 0.18f), cfg.stormColor, s =>
            {
                s.lmbDescription = "Подвижный торнадо (3с): 15 урона + горение 2/с, притягивает, подбрасывает, оглушает.";
                s.rmbDescription = "Поднимает себя на торнадо (2.5с): оглушён, но полностью НЕУЯЗВИМ.";
                s.lmbBehavior = SpellLmbBehavior.FireTornado;
                s.lmbBaseDamage = 15f;
                s.lmbBurnDps = 2f;
                s.lmbBurnDuration = 3f;
                s.lmbProjectileSpeed = 10f;
                s.lmbRadius = 2.8f;
                s.lmbDuration = 3f;
                s.lmbPullForce = 28f;
                s.lmbUpwardLaunch = 9f;
                s.rmbBehavior = SpellRmbBehavior.SelfTornadoLift;
                s.rmbSelfDamage = 0f;
                s.rmbDuration = 2.5f;
                s.rmbTornadoLiftHeight = 4.5f;
            }));

            // 233: Шторм+Пламя×2 / Магма
            list.Add(MakeSpell("233", "Магма", new Color(0.95f, 0.25f, 0.05f), new Color(1f, 0.65f, 0.15f), s =>
            {
                s.lmbDescription = "Медленный сгусток 45 урона + лавовая лужа при попадании (10/с, 4с).";
                s.rmbDescription = "Реактивный отброс назад на 6м + лавовая точка на старте (10/с, 4с).";
                s.lmbBehavior = SpellLmbBehavior.MagmaOrb;
                s.lmbBaseDamage = 45f;
                s.lmbProjectileSpeed = 15f;
                s.lmbBurnDps = 6f;
                s.lmbBurnDuration = 3f;
                s.lmbHazardDps = 10f;
                s.lmbHazardDuration = 4f;
                s.lmbHazardRadius = 2.2f;
                s.lmbSlowPercent = 0.30f;
                s.rmbBehavior = SpellRmbBehavior.SelfRecoilBackLava;
                s.rmbSelfDamage = 0f;
                s.rmbMobilityDistance = 6f;
                s.rmbMobilityDuration = 0.18f;
                s.rmbHazardDps = 10f;
                s.rmbHazardDuration = 4f;
                s.rmbHazardRadius = 1.8f;
            }));

            // 333: Пламя×3 / Испепеление
            list.Add(MakeSpell("333", "Испепеление", new Color(1f, 0.18f, 0.05f), Color.yellow, s =>
            {
                s.lmbDescription = "По горящей: мгновенно весь остаток DoT и гасит. По чистой: 40 (+10 мокрой).";
                s.rmbDescription = "Выжигание: снимает ВСЕ негативные эффекты любой силы. Цена — 20 HP.";
                s.lmbBehavior = SpellLmbBehavior.IncinerateBlast;
                s.lmbBaseDamage = 40f;
                s.lmbBonusVsWet = 10f;
                s.lmbRange = 32f;
                s.lmbRadius = 2.4f;
                s.rmbBehavior = SpellRmbBehavior.SelfBurnCleanseAll;
                s.rmbSelfDamage = 20f;
                s.rmbCleanseAllDebuffs = true;
            }));

            return list;
        }

        private static SpellDefinition MakeSpell(string code, string name, Color primary, Color secondary, System.Action<SpellDefinition> configure)
        {
            string path = $"{SpellsFolder}/Spell_{code}.asset";
            var asset = CreateOrLoadAsset<SpellDefinition>(path);
            asset.comboCode = code;
            asset.displayName = name;
            asset.primaryColor = primary;
            asset.secondaryColor = secondary;
            configure?.Invoke(asset);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static T CreateOrLoadAsset<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static void WirePlayer(SpellDatabase db, ElementMatrixConfig matrix)
        {
            var player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogWarning("Player not found in scene.");
                return;
            }

            var target = player.GetComponent<CombatTarget>();
            if (target == null) target = player.AddComponent<CombatTarget>();
            var tso = new SerializedObject(target);
            tso.FindProperty("matrixConfig").objectReferenceValue = matrix;
            tso.FindProperty("maxHp").floatValue = 100f;
            tso.FindProperty("isImmortal").boolValue = false;
            tso.FindProperty("isPlayer").boolValue = true;
            tso.ApplyModifiedProperties();

            var caster = player.GetComponent<SpellCasterController>();
            if (caster == null) caster = player.AddComponent<SpellCasterController>();
            var cso = new SerializedObject(caster);
            cso.FindProperty("spellDatabase").objectReferenceValue = db;
            cso.FindProperty("movement").objectReferenceValue = player.GetComponent<MageMovementController>();
            cso.FindProperty("selfTarget").objectReferenceValue = target;
            if (Camera.main != null)
            {
                cso.FindProperty("castOrigin").objectReferenceValue = Camera.main.transform;
            }
            cso.ApplyModifiedProperties();
        }

        private static void CreateOrUpdateScarecrowDummy(ElementMatrixConfig matrix)
        {
            var old = GameObject.Find("ScarecrowDummy");
            if (old != null) Object.DestroyImmediate(old);

            var root = new GameObject("ScarecrowDummy");
            root.transform.position = new Vector3(0f, 0f, 2f);
            root.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // Face player at z = -6

            // Capsule collider for reliable hit detection
            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.05f, 0f);
            col.radius = 0.55f;
            col.height = 2.15f;

            var visualRoot = new GameObject("Visual");
            visualRoot.transform.SetParent(root.transform, false);

            Directory.CreateDirectory("Assets/Materials");
            var woodMat = CreateSimpleUrpMat("Assets/Materials/Mat_Scarecrow_Wood.mat", new Color(0.42f, 0.27f, 0.15f));
            var strawMat = CreateSimpleUrpMat("Assets/Materials/Mat_Scarecrow_Straw.mat", new Color(0.84f, 0.72f, 0.36f));
            var clothMat = CreateSimpleUrpMat("Assets/Materials/Mat_Scarecrow_Cloth.mat", new Color(0.32f, 0.42f, 0.28f));
            var hatMat = CreateSimpleUrpMat("Assets/Materials/Mat_Scarecrow_Hat.mat", new Color(0.24f, 0.16f, 0.28f));

            // Wooden post
            MakePart("Post", PrimitiveType.Cylinder, visualRoot.transform, new Vector3(0f, 0.9f, 0f), new Vector3(0.14f, 0.9f, 0.14f), woodMat);
            // Crossbar arms
            MakePart("ArmsBar", PrimitiveType.Cube, visualRoot.transform, new Vector3(0f, 1.38f, 0f), new Vector3(1.65f, 0.12f, 0.12f), woodMat);
            // Torso (tunic + straw)
            MakePart("Torso", PrimitiveType.Cylinder, visualRoot.transform, new Vector3(0f, 1.15f, 0f), new Vector3(0.58f, 0.45f, 0.42f), clothMat);
            // Straw hands
            MakePart("StrawHand_L", PrimitiveType.Sphere, visualRoot.transform, new Vector3(-0.85f, 1.38f, 0f), new Vector3(0.24f, 0.18f, 0.18f), strawMat);
            MakePart("StrawHand_R", PrimitiveType.Sphere, visualRoot.transform, new Vector3(0.85f, 1.38f, 0f), new Vector3(0.24f, 0.18f, 0.18f), strawMat);
            // Burlap / pumpkin head
            MakePart("Head", PrimitiveType.Sphere, visualRoot.transform, new Vector3(0f, 1.78f, 0f), new Vector3(0.42f, 0.44f, 0.42f), strawMat);
            // Wizard / scarecrow hat brim + top
            MakePart("HatBrim", PrimitiveType.Cylinder, visualRoot.transform, new Vector3(0f, 2.0f, 0f), new Vector3(0.75f, 0.03f, 0.75f), hatMat);
            MakePart("HatTop", PrimitiveType.Cylinder, visualRoot.transform, new Vector3(0f, 2.22f, 0f), new Vector3(0.32f, 0.22f, 0.32f), hatMat);

            // Floating status orb above hat
            var orb = MakePart("StatusOrb", PrimitiveType.Sphere, root.transform, new Vector3(0f, 2.65f, 0f), new Vector3(0.22f, 0.22f, 0.22f), strawMat);

            // World-space TextMesh status indicator above scarecrow
            var labelGo = new GameObject("StatusLabel");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 2.98f, 0f);
            var tm = labelGo.AddComponent<TextMesh>();
            tm.text = "МАНЕКЕН (БЕССМЕРТНЫЙ)";
            tm.characterSize = 0.08f;
            tm.fontSize = 36;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;

            var target = root.AddComponent<CombatTarget>();
            var tso = new SerializedObject(target);
            tso.FindProperty("matrixConfig").objectReferenceValue = matrix;
            tso.FindProperty("maxHp").floatValue = 100f;
            tso.FindProperty("isImmortal").boolValue = true;
            tso.FindProperty("isPlayer").boolValue = false;
            tso.FindProperty("popupOffset").vector3Value = new Vector3(0f, 2.3f, 0f);
            tso.ApplyModifiedProperties();

            var vis = root.AddComponent<ScarecrowDummyVisual>();
            var vso = new SerializedObject(vis);
            vso.FindProperty("target").objectReferenceValue = target;
            vso.FindProperty("visualRoot").objectReferenceValue = visualRoot.transform;
            vso.FindProperty("statusLabel").objectReferenceValue = tm;
            vso.FindProperty("statusOrbRenderer").objectReferenceValue = orb.GetComponent<Renderer>();
            vso.ApplyModifiedProperties();
        }

        private static GameObject MakePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private static Material CreateSimpleUrpMat(string path, Color color)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void SetupMagicHud()
        {
            var canvasGo = GameObject.Find("MovementHUD");
            if (canvasGo == null)
            {
                Stage1SetupMenu.SetupHudAndWirePlayer();
                canvasGo = GameObject.Find("MovementHUD");
            }
            if (canvasGo == null) return;

            // Update top-left controls hint with Magic/Melee keys
            var hintPanel = canvasGo.transform.Find("ControlsHintPanel");
            if (hintPanel != null)
            {
                var rt = hintPanel.GetComponent<RectTransform>();
                if (rt != null) rt.sizeDelta = new Vector2(430, 235);
                var hintTextTr = hintPanel.Find("ControlsHintText");
                if (hintTextTr != null)
                {
                    var txt = hintTextTr.GetComponent<Text>();
                    if (txt != null)
                    {
                        txt.text =
                            "WASD — Движение | Shift — Бег (вкл/выкл)\n" +
                            "Ctrl / C — Присед (с бега — подкат)\n" +
                            "Space — Прыжок / Забраться (удерж.)\n" +
                            "Q — Режим: Магия / Ближний бой (20 ур.)\n" +
                            "1 — Вода | 2 — Шторм | 3 — Пламя | R — Сброс\n" +
                            "ЛКМ — Атака (13 удерж.) | ПКМ — На себя\n" +
                            "V — 1-е / 3-е лицо | Esc — Курсор";
                    }
                }
            }

            // Ensure FloatingDamageSpawner is attached
            var spawner = canvasGo.GetComponent<FloatingDamageSpawner>();
            if (spawner == null) spawner = canvasGo.AddComponent<FloatingDamageSpawner>();
            var sso = new SerializedObject(spawner);
            sso.FindProperty("targetCanvas").objectReferenceValue = canvasGo.GetComponent<Canvas>();
            sso.ApplyModifiedProperties();

            // Rebuild MagicHudPanel cleanly
            var oldMagicPanel = canvasGo.transform.Find("MagicHudPanel");
            if (oldMagicPanel != null) Object.DestroyImmediate(oldMagicPanel.gameObject);

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var panel = MakeRect("MagicHudPanel", canvasGo.transform);
            panel.anchorMin = new Vector2(0.5f, 0f);
            panel.anchorMax = new Vector2(0.5f, 0f);
            panel.pivot = new Vector2(0.5f, 0f);
            panel.anchoredPosition = new Vector2(0f, 18f);
            panel.sizeDelta = new Vector2(720f, 205f);
            panel.gameObject.AddComponent<Image>().color = new Color(0.07f, 0.09f, 0.13f, 0.80f);

            // Player Status Text (top of panel)
            var statusRect = MakeRect("PlayerStatusText", panel);
            statusRect.anchorMin = new Vector2(0f, 1f);
            statusRect.anchorMax = new Vector2(1f, 1f);
            statusRect.pivot = new Vector2(0.5f, 1f);
            statusRect.anchoredPosition = new Vector2(0f, -6f);
            statusRect.sizeDelta = new Vector2(-24f, 24f);
            var playerStatusText = statusRect.gameObject.AddComponent<Text>();
            playerStatusText.font = font;
            playerStatusText.fontSize = 16;
            playerStatusText.fontStyle = FontStyle.Bold;
            playerStatusText.alignment = TextAnchor.MiddleCenter;
            playerStatusText.text = "";

            // HP Bar
            var hpBg = MakeRect("HpBarBg", panel);
            hpBg.anchorMin = new Vector2(0.5f, 1f);
            hpBg.anchorMax = new Vector2(0.5f, 1f);
            hpBg.pivot = new Vector2(0.5f, 1f);
            hpBg.anchoredPosition = new Vector2(0f, -32f);
            hpBg.sizeDelta = new Vector2(460f, 26f);
            hpBg.gameObject.AddComponent<Image>().color = new Color(0.18f, 0.2f, 0.25f, 1f);

            var hpFillRect = MakeRect("HpBarFill", hpBg);
            hpFillRect.anchorMin = Vector2.zero;
            hpFillRect.anchorMax = Vector2.one;
            hpFillRect.offsetMin = new Vector2(2f, 2f);
            hpFillRect.offsetMax = new Vector2(-2f, -2f);
            var hpFillImg = hpFillRect.gameObject.AddComponent<Image>();
            hpFillImg.color = new Color(0.25f, 0.88f, 0.42f, 1f);
            hpFillImg.type = Image.Type.Filled;
            hpFillImg.fillMethod = Image.FillMethod.Horizontal;
            hpFillImg.fillAmount = 1f;

            var hpTextRect = MakeRect("HpText", hpBg);
            hpTextRect.anchorMin = Vector2.zero;
            hpTextRect.anchorMax = Vector2.one;
            hpTextRect.offsetMin = Vector2.zero;
            hpTextRect.offsetMax = Vector2.zero;
            var hpText = hpTextRect.gameObject.AddComponent<Text>();
            hpText.font = font;
            hpText.fontSize = 17;
            hpText.fontStyle = FontStyle.Bold;
            hpText.alignment = TextAnchor.MiddleCenter;
            hpText.color = Color.white;
            hpText.text = "100 / 100 HP";

            // Mode Text
            var modeRect = MakeRect("ModeText", panel);
            modeRect.anchorMin = new Vector2(0f, 1f);
            modeRect.anchorMax = new Vector2(1f, 1f);
            modeRect.pivot = new Vector2(0.5f, 1f);
            modeRect.anchoredPosition = new Vector2(0f, -62f);
            modeRect.sizeDelta = new Vector2(-24f, 22f);
            var modeText = modeRect.gameObject.AddComponent<Text>();
            modeText.font = font;
            modeText.fontSize = 15;
            modeText.fontStyle = FontStyle.Bold;
            modeText.alignment = TextAnchor.MiddleCenter;
            modeText.color = new Color(0.55f, 0.88f, 1f);
            modeText.text = "[Q] РЕЖИМ: МАГИЯ";

            // 3 Element Slots
            var slotBgs = new Image[3];
            var slotLabels = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                var slotRect = MakeRect($"ElementSlot_{i}", panel);
                slotRect.anchorMin = new Vector2(0.5f, 1f);
                slotRect.anchorMax = new Vector2(0.5f, 1f);
                slotRect.pivot = new Vector2(0.5f, 1f);
                slotRect.anchoredPosition = new Vector2((i - 1) * 90f, -88f);
                slotRect.sizeDelta = new Vector2(76f, 44f);
                slotBgs[i] = slotRect.gameObject.AddComponent<Image>();
                slotBgs[i].color = new Color(0.14f, 0.17f, 0.23f, 0.85f);

                var lblRect = MakeRect("Label", slotRect);
                lblRect.anchorMin = Vector2.zero;
                lblRect.anchorMax = Vector2.one;
                lblRect.offsetMin = Vector2.zero;
                lblRect.offsetMax = Vector2.zero;
                var lbl = lblRect.gameObject.AddComponent<Text>();
                lbl.font = font;
                lbl.fontSize = 14;
                lbl.fontStyle = FontStyle.Bold;
                lbl.alignment = TextAnchor.MiddleCenter;
                lbl.color = Color.white;
                lbl.text = "";
                slotLabels[i] = lbl;
            }

            // Spell Title + Hint
            var titleRect = MakeRect("SpellTitleText", panel);
            titleRect.anchorMin = new Vector2(0f, 0f);
            titleRect.anchorMax = new Vector2(1f, 0f);
            titleRect.pivot = new Vector2(0.5f, 0f);
            titleRect.anchoredPosition = new Vector2(0f, 46f);
            titleRect.sizeDelta = new Vector2(-24f, 24f);
            var spellTitleText = titleRect.gameObject.AddComponent<Text>();
            spellTitleText.font = font;
            spellTitleText.fontSize = 18;
            spellTitleText.fontStyle = FontStyle.Bold;
            spellTitleText.alignment = TextAnchor.MiddleCenter;
            spellTitleText.color = Color.white;

            var hintRect = MakeRect("SpellHintText", panel);
            hintRect.anchorMin = new Vector2(0f, 0f);
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 6f);
            hintRect.sizeDelta = new Vector2(-24f, 38f);
            var spellHintText = hintRect.gameObject.AddComponent<Text>();
            spellHintText.font = font;
            spellHintText.fontSize = 13;
            spellHintText.alignment = TextAnchor.MiddleCenter;
            spellHintText.color = new Color(0.84f, 0.88f, 0.94f, 1f);

            // Wire MagicHudUI
            var magicHud = canvasGo.GetComponent<MagicHudUI>();
            if (magicHud == null) magicHud = canvasGo.AddComponent<MagicHudUI>();

            var player = GameObject.Find("Player");
            var mso = new SerializedObject(magicHud);
            void SetObjProp(string propName, UnityEngine.Object val)
            {
                var p = mso.FindProperty(propName);
                if (p != null) p.objectReferenceValue = val;
            }

            if (player != null)
            {
                SetObjProp("caster", player.GetComponent<SpellCasterController>());
                SetObjProp("playerTarget", player.GetComponent<CombatTarget>());
            }
            SetObjProp("hpFillImage", hpFillImg);
            SetObjProp("hpText", hpText);
            SetObjProp("playerStatusText", playerStatusText);
            SetObjProp("modeText", modeText);
            SetObjProp("spellTitleText", spellTitleText);
            SetObjProp("spellHintText", spellHintText);

            var bgProp = mso.FindProperty("slotBackgrounds");
            if (bgProp != null)
            {
                bgProp.arraySize = 3;
                for (int i = 0; i < 3; i++) bgProp.GetArrayElementAtIndex(i).objectReferenceValue = slotBgs[i];
            }
            var lblProp = mso.FindProperty("slotLabels");
            if (lblProp != null)
            {
                lblProp.arraySize = 3;
                for (int i = 0; i < 3; i++) lblProp.GetArrayElementAtIndex(i).objectReferenceValue = slotLabels[i];
            }
            mso.ApplyModifiedProperties();
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.AddComponent<RectTransform>();
        }
    }
}
