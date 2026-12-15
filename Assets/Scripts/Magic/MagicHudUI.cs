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

        // Procedurally built circular 3-charge UI rings with radial fill animation
        private RectTransform _chargeContainer;
        private readonly Image[] _chargeFillImages = new Image[SpellChargeSystem.MaxCharges];
        private readonly Image[] _chargeRingBorders = new Image[SpellChargeSystem.MaxCharges];
        private readonly Text[] _chargeTimerTexts = new Text[SpellChargeSystem.MaxCharges];
        private readonly float[] _chargePopTimers = new float[SpellChargeSystem.MaxCharges];
        private float _outOfChargeShakeTimer;
        private SpellCasterController _subscribedCaster;
        private Sprite _circleSprite;
        private Sprite _ringSprite;

        private void Start()
        {
            if (caster == null) caster = FindAnyObjectByType<SpellCasterController>();
            if (playerTarget == null && caster != null) playerTarget = caster.SelfTarget;
            EnsureChargeCirclesUI();
            BindCasterEvents();
        }

        private void OnDestroy()
        {
            UnbindCasterEvents();
        }

        private void BindCasterEvents()
        {
            if (_subscribedCaster == caster) return;
            UnbindCasterEvents();
            _subscribedCaster = caster;
            if (_subscribedCaster != null)
            {
                _subscribedCaster.Charges.OnChargeReady += HandleChargeReady;
                _subscribedCaster.OnOutOfCharges += HandleOutOfCharges;
            }
        }

        private void UnbindCasterEvents()
        {
            if (_subscribedCaster != null)
            {
                _subscribedCaster.Charges.OnChargeReady -= HandleChargeReady;
                _subscribedCaster.OnOutOfCharges -= HandleOutOfCharges;
                _subscribedCaster = null;
            }
        }

        private void HandleChargeReady(int index)
        {
            if (index >= 0 && index < _chargePopTimers.Length)
            {
                _chargePopTimers[index] = 0.28f;
            }
        }

        private void HandleOutOfCharges()
        {
            _outOfChargeShakeTimer = 0.30f;
        }

        private void Update()
        {
            BindCasterEvents();
            UpdateHealthAndStatus();
            UpdateModeAndCombo();
            UpdateChargeCirclesUI();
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
                if (caster.IsCarryingFlag)
                {
                    modeText.text = "НЕСЁТЕ ФЛАГ — АТАКИ И МАГИЯ ЗАБЛОКИРОВАНЫ ([F] Сбросить флаг)";
                    modeText.color = new Color(1f, 0.80f, 0.28f);
                }
                else if (caster.IsCombatBlocked)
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

        private void EnsureChargeCirclesUI()
        {
            if (_chargeContainer != null) return;
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;

            _circleSprite = CreateProceduralCircleSprite(128, ringOnly: false);
            _ringSprite = CreateProceduralCircleSprite(128, ringOnly: true);

            var rootGo = new GameObject("SpellChargesContainer", typeof(RectTransform));
            rootGo.transform.SetParent(canvas.transform, false);
            _chargeContainer = rootGo.GetComponent<RectTransform>();
            _chargeContainer.anchorMin = new Vector2(0.5f, 0f);
            _chargeContainer.anchorMax = new Vector2(0.5f, 0f);
            _chargeContainer.pivot = new Vector2(0.5f, 0f);
            _chargeContainer.anchoredPosition = new Vector2(0f, 178f);
            _chargeContainer.sizeDelta = new Vector2(184f, 52f);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            float spacing = 58f;
            for (int i = 0; i < SpellChargeSystem.MaxCharges; i++)
            {
                var slotGo = new GameObject($"ChargeOrb_{i}", typeof(RectTransform));
                slotGo.transform.SetParent(_chargeContainer, false);
                var slotRt = slotGo.GetComponent<RectTransform>();
                slotRt.anchorMin = new Vector2(0.5f, 0.5f);
                slotRt.anchorMax = new Vector2(0.5f, 0.5f);
                slotRt.pivot = new Vector2(0.5f, 0.5f);
                slotRt.anchoredPosition = new Vector2((i - 1) * spacing, 0f);
                slotRt.sizeDelta = new Vector2(44f, 44f);

                // Dark circular backdrop
                var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(slotRt, false);
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = Vector2.zero;
                bgRt.offsetMax = Vector2.zero;
                var bgImg = bgGo.GetComponent<Image>();
                bgImg.sprite = _circleSprite;
                bgImg.color = new Color(0.08f, 0.11f, 0.17f, 0.85f);

                // Animated radial fill disc (clockwise from top)
                var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(slotRt, false);
                var fillRt = fillGo.GetComponent<RectTransform>();
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = new Vector2(4f, 4f);
                fillRt.offsetMax = new Vector2(-4f, -4f);
                var fillImg = fillGo.GetComponent<Image>();
                fillImg.sprite = _circleSprite;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Radial360;
                fillImg.fillOrigin = (int)Image.Origin360.Top;
                fillImg.fillClockwise = true;
                fillImg.fillAmount = 1f;
                fillImg.color = new Color(0.28f, 0.86f, 1.0f, 0.95f);
                _chargeFillImages[i] = fillImg;

                // Crisp outer ring border
                var borderGo = new GameObject("Ring", typeof(RectTransform), typeof(Image));
                borderGo.transform.SetParent(slotRt, false);
                var borderRt = borderGo.GetComponent<RectTransform>();
                borderRt.anchorMin = Vector2.zero;
                borderRt.anchorMax = Vector2.one;
                borderRt.offsetMin = Vector2.zero;
                borderRt.offsetMax = Vector2.zero;
                var borderImg = borderGo.GetComponent<Image>();
                borderImg.sprite = _ringSprite;
                borderImg.color = new Color(0.85f, 0.92f, 1.0f, 0.90f);
                _chargeRingBorders[i] = borderImg;

                // Center cooldown countdown text (only shown while recovering)
                var txtGo = new GameObject("Timer", typeof(RectTransform), typeof(Text));
                txtGo.transform.SetParent(slotRt, false);
                var txtRt = txtGo.GetComponent<RectTransform>();
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = Vector2.zero;
                txtRt.offsetMax = Vector2.zero;
                var txt = txtGo.GetComponent<Text>();
                txt.font = font;
                txt.fontSize = 13;
                txt.fontStyle = FontStyle.Bold;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = Color.white;
                txt.text = "";
                _chargeTimerTexts[i] = txt;
            }
        }

        private void UpdateChargeCirclesUI()
        {
            if (_chargeContainer == null) EnsureChargeCirclesUI();
            if (_chargeContainer == null || caster == null) return;

            // Subtle shake when attempting to cast at 0 charges
            float shakeX = 0f;
            bool redFlash = false;
            if (_outOfChargeShakeTimer > 0f)
            {
                _outOfChargeShakeTimer = Mathf.Max(0f, _outOfChargeShakeTimer - Time.deltaTime);
                shakeX = Mathf.Sin(_outOfChargeShakeTimer * 52f) * 7f * (_outOfChargeShakeTimer / 0.30f);
                redFlash = true;
            }
            _chargeContainer.anchoredPosition = new Vector2(shakeX, 178f);

            var charges = caster.Charges;
            for (int i = 0; i < SpellChargeSystem.MaxCharges; i++)
            {
                var slot = charges.GetSlot(i);
                var fillImg = _chargeFillImages[i];
                var borderImg = _chargeRingBorders[i];
                var txt = _chargeTimerTexts[i];
                if (fillImg == null || borderImg == null) continue;

                fillImg.fillAmount = slot.FillProgress;

                if (slot.IsReady)
                {
                    fillImg.color = new Color(0.32f, 0.88f, 1.0f, 0.96f);
                    borderImg.color = new Color(0.95f, 0.88f, 0.56f, 0.95f);
                    if (txt != null) txt.text = "";
                }
                else
                {
                    fillImg.color = redFlash
                        ? new Color(1.0f, 0.30f, 0.25f, 0.88f)
                        : new Color(0.24f, 0.50f, 0.72f, 0.72f);
                    borderImg.color = redFlash
                        ? new Color(1.0f, 0.38f, 0.32f, 0.95f)
                        : new Color(0.45f, 0.54f, 0.68f, 0.65f);
                    if (txt != null) txt.text = $"{slot.Remaining:0.0}";
                }

                // Pop scale animation when a charge completes recovery
                float scale = 1f;
                if (_chargePopTimers[i] > 0f)
                {
                    _chargePopTimers[i] = Mathf.Max(0f, _chargePopTimers[i] - Time.deltaTime);
                    float t = _chargePopTimers[i] / 0.28f;
                    scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.22f;
                }
                fillImg.transform.parent.localScale = Vector3.one * scale;
            }
        }

        private static Sprite CreateProceduralCircleSprite(int size, bool ringOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            float outerR = half - 1.5f;
            float innerR = outerR - 4.2f;

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha;
                    if (ringOnly)
                    {
                        float outerA = Mathf.Clamp01(outerR + 1f - dist);
                        float innerA = Mathf.Clamp01(dist - (innerR - 1f));
                        alpha = outerA * innerA;
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(outerR + 1f - dist);
                    }
                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
