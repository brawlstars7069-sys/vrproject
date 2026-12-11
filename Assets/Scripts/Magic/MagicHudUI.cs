using System.Text;
using UnityEngine;
using UnityEngine.UI;
using MageArena.Combat;

namespace MageArena.Magic
{
    public class MagicHudUI : MonoBehaviour
    {
        [Header("Targets")]
        [SerializeField] private SpellCasterController caster;
        [SerializeField] private CombatTarget playerTarget;

        [Header("Health UI")]
        [SerializeField] private Image hpFillImage;
        [SerializeField] private Text hpText;
        [SerializeField] private Text playerStatusText;

        [Header("Mode & Combo UI")]
        [SerializeField] private Text modeText;
        [SerializeField] private Image[] slotBackgrounds;
        [SerializeField] private Text[] slotLabels;
        [SerializeField] private Text spellTitleText;
        [SerializeField] private Text spellHintText;

        private void Start()
        {
            if (caster == null) caster = FindAnyObjectByType<SpellCasterController>();
            if (playerTarget == null && caster != null) playerTarget = caster.SelfTarget;
        }

        private void Update()
        {
            UpdateHealthAndStatus();
            UpdateModeAndCombo();
        }

        private void UpdateHealthAndStatus()
        {
            if (playerTarget == null || playerTarget.Model == null) return;
            var m = playerTarget.Model;
            var cfg = playerTarget.MatrixConfig;

            float ratio = m.MaxHp > 0f ? Mathf.Clamp01(m.CurrentHp / m.MaxHp) : 0f;
            if (hpFillImage != null)
            {
                hpFillImage.fillAmount = ratio;
                hpFillImage.rectTransform.anchorMax = new Vector2(ratio, 1f);
                hpFillImage.color = Color.Lerp(new Color(0.95f, 0.22f, 0.2f), new Color(0.25f, 0.88f, 0.42f), ratio);
            }

            if (hpText != null)
            {
                hpText.text = $"{Mathf.CeilToInt(m.CurrentHp)} / {Mathf.RoundToInt(m.MaxHp)} HP";
            }

            if (playerStatusText != null)
            {
                var sb = new StringBuilder();
                Color c = Color.white;

                if (m.IsInvulnerable)
                {
                    sb.Append($"НЕУЯЗВИМ ({m.InvulnerableTimer:0.0}с) ");
                    c = new Color(1f, 0.85f, 0.3f);
                }

                switch (m.PrimaryStatus)
                {
                    case PrimaryStatusType.Wet:
                        sb.Append($"МОКРЫЙ ({m.PrimaryTimer:0.0}с)");
                        if (m.FireBlockCharges > 0) sb.Append($" [Щит огня: {m.FireBlockCharges}]");
                        c = cfg != null ? cfg.waterColor : Color.cyan;
                        break;
                    case PrimaryStatusType.Burning:
                        sb.Append($"ГОРЕНИЕ {m.BurnDps:0}/с ({m.PrimaryTimer:0.0}с)");
                        c = cfg != null ? cfg.flameColor : Color.red;
                        break;
                    case PrimaryStatusType.Electrified:
                        sb.Append($"ЭЛЕКТРИЗОВАН ({m.PrimaryTimer:0.0}с)");
                        c = cfg != null ? cfg.stormColor : Color.magenta;
                        break;
                }

                if (m.HasScald)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"ОЖОГ ({m.ScaldTimer:0.0}с)");
                }
                if (m.IsStatusImmune)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"ИММУНИТЕТ ({m.StatusImmunityTimer:0.0}с)");
                }
                if (m.IsStunned)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"ОГЛУШЁН ({m.StunTimer:0.0}с)");
                }

                float maxSlow = m.GetMaxSlowPercent(cfg);
                if (maxSlow > 0.001f)
                {
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append($"-{(maxSlow * 100f):0}% скор.");
                }

                playerStatusText.text = sb.ToString();
                playerStatusText.color = c;
            }
        }

        private void UpdateModeAndCombo()
        {
            if (caster == null) return;
            var cfg = caster.Database != null ? caster.Database.matrixConfig : null;

            if (modeText != null)
            {
                if (caster.IsCombatBlocked)
                {
                    modeText.text = "КАРАБКАНЬЕ / ОГЛУШЕНИЕ (БОЙ ЗАБЛОКИРОВАН)";
                    modeText.color = new Color(1f, 0.45f, 0.45f);
                }
                else if (caster.CurrentMode == CombatMode.Melee)
                {
                    float meleeDmg = cfg != null ? cfg.meleeDamage : 20f;
                    modeText.text = $"[Q] РЕЖИМ: БЛИЖНИЙ БОЙ (ЛКМ — кулак {meleeDmg:0} урона)";
                    modeText.color = new Color(1f, 0.85f, 0.45f);
                }
                else
                {
                    modeText.text = "[Q] РЕЖИМ: МАГИЯ (1-Вода | 2-Шторм | 3-Пламя | R-Сброс)";
                    modeText.color = new Color(0.55f, 0.88f, 1f);
                }
            }

            var slots = caster.ComboBuffer.Slots;
            if (slotBackgrounds != null && slotLabels != null)
            {
                for (int i = 0; i < slotBackgrounds.Length && i < slotLabels.Length; i++)
                {
                    if (caster.CurrentMode == CombatMode.Melee)
                    {
                        slotBackgrounds[i].color = new Color(0.16f, 0.16f, 0.2f, 0.45f);
                        slotLabels[i].text = "-";
                        continue;
                    }

                    if (i < slots.Count)
                    {
                        ElementType el = slots[i];
                        slotBackgrounds[i].color = ElementalDamageResolver.GetElementColor(cfg, el);
                        slotLabels[i].text = el == ElementType.Water ? "1\nВОДА" : el == ElementType.Storm ? "2\nШТОРМ" : "3\nПЛАМЯ";
                    }
                    else
                    {
                        slotBackgrounds[i].color = new Color(0.14f, 0.17f, 0.23f, 0.8f);
                        slotLabels[i].text = "";
                    }
                }
            }

            if (caster.CurrentMode == CombatMode.Melee)
            {
                float meleeDmg = cfg != null ? cfg.meleeDamage : 20f;
                if (spellTitleText != null) spellTitleText.text = "Кулачный бой";
                if (spellHintText != null) spellHintText.text = $"ЛКМ — удар ({meleeDmg:0} урона)";
                return;
            }

            var spell = caster.CurrentPreparedSpell;
            if (spell != null)
            {
                if (spellTitleText != null)
                {
                    spellTitleText.text = $"[{spell.comboCode}] {spell.displayName}";
                    spellTitleText.color = spell.primaryColor;
                }
                if (spellHintText != null)
                {
                    spellHintText.text = $"ЛКМ: {spell.lmbDescription}\nПКМ: {spell.rmbDescription}";
                }
            }
            else
            {
                if (spellTitleText != null)
                {
                    spellTitleText.text = "Нажмите 1, 2 или 3 (до 3 элементов)";
                    spellTitleText.color = new Color(0.75f, 0.8f, 0.88f);
                }
                if (spellHintText != null)
                {
                    spellHintText.text = "";
                }
            }
        }
    }
}
