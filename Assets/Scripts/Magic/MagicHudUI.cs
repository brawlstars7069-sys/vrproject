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

        [Header("Legacy / Optional References")]
        [SerializeField] private Image hpFillImage;
        [SerializeField] private Text hpText;
        [SerializeField] private Text playerStatusText;
        [SerializeField] private Text spellTitleText;

        // Dark Fantasy HUD containers & elements
        private RectTransform _hpContainer;
        private RectTransform _comboContainer;
        private RectTransform _chargeContainer;

        private readonly Image[] _comboOrbIcons = new Image[3];
        private readonly Image[] _comboOrbFrames = new Image[3];
        private readonly Image[] _chargeFillImages = new Image[SpellChargeSystem.MaxCharges];
        private readonly Image[] _chargeRingBorders = new Image[SpellChargeSystem.MaxCharges];
        private readonly Text[] _chargeTimerTexts = new Text[SpellChargeSystem.MaxCharges];
        private readonly float[] _chargePopTimers = new float[SpellChargeSystem.MaxCharges];

        private float _outOfChargeShakeTimer;
        private SpellCasterController _subscribedCaster;

        private Sprite _circleSprite;
        private Sprite _orbFrameSprite;
        private Sprite _hpBgSprite;
        private Sprite _hpFillSprite;
        private Sprite _stormOrbSprite;
        private Sprite _waterOrbSprite;
        private Sprite _flameOrbSprite;

        private static readonly Color BronzeTint = new Color(0.84f, 0.72f, 0.52f, 0.96f);
        private static readonly Color BronzeDimTint = new Color(0.46f, 0.38f, 0.28f, 0.72f);
        private static readonly Color ObsidianSlotTint = new Color(0.06f, 0.045f, 0.04f, 0.88f);
        private static readonly Color GoldTextTint = new Color(0.95f, 0.85f, 0.62f, 1f);

        private void Start()
        {
            if (caster == null) caster = FindAnyObjectByType<SpellCasterController>();
            if (playerTarget == null && caster != null) playerTarget = caster.SelfTarget;

            LoadHudSprites();
            CleanupLegacyHudPanels();
            BuildDarkFantasyHud();
            BindCasterEvents();
        }

        private void OnDestroy()
        {
            UnbindCasterEvents();
        }

        private void LoadHudSprites()
        {
            _circleSprite = CreateProceduralCircleSprite(128);
            _orbFrameSprite = LoadSpriteOrTexture("UI/HUD/HUD_OrbFrame");
            _hpBgSprite = LoadSpriteOrTexture("UI/HUD/HUD_HpBarBg");
            _hpFillSprite = LoadSpriteOrTexture("UI/HUD/HUD_HpBarFill");
            _stormOrbSprite = LoadSpriteOrTexture("UI/HUD/Orb_Storm");
            _waterOrbSprite = LoadSpriteOrTexture("UI/HUD/Orb_Water");
            _flameOrbSprite = LoadSpriteOrTexture("UI/HUD/Orb_Flame");
        }

        private static Sprite LoadSpriteOrTexture(string resourcePath)
        {
            var s = Resources.Load<Sprite>(resourcePath);
            if (s != null) return s;
            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private void CleanupLegacyHudPanels()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;

            // Remove controls hints, movement state/speed panels, and old bulky MagicHudPanel
            string[] legacyNames =
            {
                "ControlsHintPanel", "ControlsHint", "HintsPanel",
                "MovementHudPanel", "MovementPanel", "StatePanel", "StatusPanel", "SpeedPanel", "SlidePanel",
                "MagicHudPanel", "SpellChargesContainer"
            };
            foreach (var n in legacyNames)
            {
                var tr = canvas.transform.Find(n);
                if (tr != null) Destroy(tr.gameObject);
            }

            // Disable any legacy MovementHudUI on this canvas
            var moveHud = canvas.GetComponent<MageArena.UI.MovementHudUI>();
            if (moveHud != null) moveHud.enabled = false;

            // Clear old serialized references so we never update destroyed objects
            hpFillImage = null;
            hpText = null;
            playerStatusText = null;
            spellTitleText = null;
        }

        private void BuildDarkFantasyHud()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            Font font = MageArena.UI.MenuUiFactory.DefaultFont;

            // 1. BOTTOM-LEFT: Dark Fantasy HP Bar + Status Effect Line (above bar, never overlapping)
            var hpRootGo = new GameObject("DarkFantasyHpContainer", typeof(RectTransform));
            hpRootGo.transform.SetParent(canvas.transform, false);
            _hpContainer = hpRootGo.GetComponent<RectTransform>();
            _hpContainer.anchorMin = new Vector2(0f, 0f);
            _hpContainer.anchorMax = new Vector2(0f, 0f);
            _hpContainer.pivot = new Vector2(0f, 0f);
            _hpContainer.anchoredPosition = new Vector2(28f, 26f);
            _hpContainer.sizeDelta = new Vector2(400f, 80f);

            // Status effects text sits cleanly ABOVE the HP bar (y = 50..76)
            var statusGo = new GameObject("StatusText", typeof(RectTransform), typeof(Text));
            statusGo.transform.SetParent(_hpContainer, false);
            var statusRt = statusGo.GetComponent<RectTransform>();
            statusRt.anchorMin = new Vector2(0f, 1f);
            statusRt.anchorMax = new Vector2(1f, 1f);
            statusRt.pivot = new Vector2(0f, 1f);
            statusRt.anchoredPosition = new Vector2(14f, 0f);
            statusRt.sizeDelta = new Vector2(-14f, 26f);
            playerStatusText = statusGo.GetComponent<Text>();
            playerStatusText.font = font;
            playerStatusText.fontSize = 15;
            playerStatusText.fontStyle = FontStyle.Bold;
            playerStatusText.alignment = TextAnchor.LowerLeft;
            playerStatusText.raycastTarget = false;
            AddDropShadow(statusGo);

            // Pointed dark-bronze HP bar frame (bottom, y = 0..46)
            var hpBarGo = new GameObject("HpBarFrame", typeof(RectTransform), typeof(Image));
            hpBarGo.transform.SetParent(_hpContainer, false);
            var hpBarRt = hpBarGo.GetComponent<RectTransform>();
            hpBarRt.anchorMin = new Vector2(0f, 0f);
            hpBarRt.anchorMax = new Vector2(0f, 0f);
            hpBarRt.pivot = new Vector2(0f, 0f);
            hpBarRt.anchoredPosition = Vector2.zero;
            hpBarRt.sizeDelta = new Vector2(396f, 46f);
            var hpBgImg = hpBarGo.GetComponent<Image>();
            hpBgImg.sprite = _hpBgSprite;
            hpBgImg.color = Color.white;
            hpBgImg.preserveAspect = false;
            hpBgImg.raycastTarget = false;

            // Crimson liquid fill inside the bronze frame
            var hpFillGo = new GameObject("HpBarFill", typeof(RectTransform), typeof(Image));
            hpFillGo.transform.SetParent(hpBarRt, false);
            var hpFillRt = hpFillGo.GetComponent<RectTransform>();
            hpFillRt.anchorMin = Vector2.zero;
            hpFillRt.anchorMax = Vector2.one;
            hpFillRt.offsetMin = Vector2.zero;
            hpFillRt.offsetMax = Vector2.zero;
            hpFillImage = hpFillGo.GetComponent<Image>();
            hpFillImage.sprite = _hpFillSprite;
            hpFillImage.type = Image.Type.Filled;
            hpFillImage.fillMethod = Image.FillMethod.Horizontal;
            hpFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            hpFillImage.fillAmount = 1f;
            hpFillImage.color = Color.white;
            hpFillImage.raycastTarget = false;

            // Crisp HP numeric readout centered on bar
            var hpTxtGo = new GameObject("HpText", typeof(RectTransform), typeof(Text));
            hpTxtGo.transform.SetParent(hpBarRt, false);
            var hpTxtRt = hpTxtGo.GetComponent<RectTransform>();
            hpTxtRt.anchorMin = Vector2.zero;
            hpTxtRt.anchorMax = Vector2.one;
            hpTxtRt.offsetMin = Vector2.zero;
            hpTxtRt.offsetMax = Vector2.zero;
            hpText = hpTxtGo.GetComponent<Text>();
            hpText.font = font;
            hpText.fontSize = 16;
            hpText.fontStyle = FontStyle.Bold;
            hpText.alignment = TextAnchor.MiddleCenter;
            hpText.color = GoldTextTint;
            hpText.text = "100 / 100";
            hpText.raycastTarget = false;
            AddDropShadow(hpTxtGo);

            // 2. BOTTOM-CENTER: 3 Circular Combo Element Orbs + Spell Name (NO mode text, NO hints)
            var comboGo = new GameObject("DarkFantasyComboContainer", typeof(RectTransform));
            comboGo.transform.SetParent(canvas.transform, false);
            _comboContainer = comboGo.GetComponent<RectTransform>();
            _comboContainer.anchorMin = new Vector2(0.5f, 0f);
            _comboContainer.anchorMax = new Vector2(0.5f, 0f);
            _comboContainer.pivot = new Vector2(0.5f, 0f);
            _comboContainer.anchoredPosition = new Vector2(0f, 18f);
            _comboContainer.sizeDelta = new Vector2(280f, 108f);

            float orbSpacing = 84f;
            for (int i = 0; i < 3; i++)
            {
                var slotGo = new GameObject($"ComboOrb_{i}", typeof(RectTransform));
                slotGo.transform.SetParent(_comboContainer, false);
                var slotRt = slotGo.GetComponent<RectTransform>();
                slotRt.anchorMin = new Vector2(0.5f, 1f);
                slotRt.anchorMax = new Vector2(0.5f, 1f);
                slotRt.pivot = new Vector2(0.5f, 1f);
                slotRt.anchoredPosition = new Vector2((i - 1) * orbSpacing, -2f);
                slotRt.sizeDelta = new Vector2(68f, 68f);

                // Dark smoky circular socket backdrop
                var bgGo = new GameObject("SocketBg", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(slotRt, false);
                StretchFull(bgGo.GetComponent<RectTransform>(), 7f);
                var bgImg = bgGo.GetComponent<Image>();
                bgImg.sprite = _circleSprite;
                bgImg.color = ObsidianSlotTint;
                bgImg.raycastTarget = false;

                // Element Orb icon (Storm / Water / Flame from Photo 1)
                var iconGo = new GameObject("OrbIcon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotRt, false);
                StretchFull(iconGo.GetComponent<RectTransform>(), 7f);
                var iconImg = iconGo.GetComponent<Image>();
                iconImg.preserveAspect = true;
                iconImg.enabled = false;
                iconImg.raycastTarget = false;
                _comboOrbIcons[i] = iconImg;

                // Ornate Dark Bronze circular frame on top
                var frameGo = new GameObject("BronzeFrame", typeof(RectTransform), typeof(Image));
                frameGo.transform.SetParent(slotRt, false);
                StretchFull(frameGo.GetComponent<RectTransform>(), 0f);
                var frameImg = frameGo.GetComponent<Image>();
                frameImg.sprite = _orbFrameSprite;
                frameImg.color = BronzeDimTint;
                frameImg.raycastTarget = false;
                _comboOrbFrames[i] = frameImg;
            }

            // Concise prepared spell title cleanly below the 3 combo orbs (y = 0..26)
            var titleGo = new GameObject("SpellTitleText", typeof(RectTransform), typeof(Text));
            titleGo.transform.SetParent(_comboContainer, false);
            var titleRt = titleGo.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0f, 0f);
            titleRt.anchorMax = new Vector2(1f, 0f);
            titleRt.pivot = new Vector2(0.5f, 0f);
            titleRt.anchoredPosition = new Vector2(0f, 2f);
            titleRt.sizeDelta = new Vector2(80f, 26f);
            spellTitleText = titleGo.GetComponent<Text>();
            spellTitleText.font = font;
            spellTitleText.fontSize = 17;
            spellTitleText.fontStyle = FontStyle.Bold;
            spellTitleText.alignment = TextAnchor.MiddleCenter;
            spellTitleText.color = GoldTextTint;
            spellTitleText.text = "";
            spellTitleText.raycastTarget = false;
            AddDropShadow(titleGo);

            // 3. BOTTOM-CENTER (Cleanly ABOVE combo orbs at y = 136..178): 3 Circular Spell Charge Rings
            var chargeRootGo = new GameObject("SpellChargesContainer", typeof(RectTransform));
            chargeRootGo.transform.SetParent(canvas.transform, false);
            _chargeContainer = chargeRootGo.GetComponent<RectTransform>();
            _chargeContainer.anchorMin = new Vector2(0.5f, 0f);
            _chargeContainer.anchorMax = new Vector2(0.5f, 0f);
            _chargeContainer.pivot = new Vector2(0.5f, 0f);
            _chargeContainer.anchoredPosition = new Vector2(0f, 136f);
            _chargeContainer.sizeDelta = new Vector2(170f, 44f);

            float chargeSpacing = 52f;
            for (int i = 0; i < SpellChargeSystem.MaxCharges; i++)
            {
                var slotGo = new GameObject($"ChargeOrb_{i}", typeof(RectTransform));
                slotGo.transform.SetParent(_chargeContainer, false);
                var slotRt = slotGo.GetComponent<RectTransform>();
                slotRt.anchorMin = new Vector2(0.5f, 0.5f);
                slotRt.anchorMax = new Vector2(0.5f, 0.5f);
                slotRt.pivot = new Vector2(0.5f, 0.5f);
                slotRt.anchoredPosition = new Vector2((i - 1) * chargeSpacing, 0f);
                slotRt.sizeDelta = new Vector2(40f, 40f);

                var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(slotRt, false);
                StretchFull(bgGo.GetComponent<RectTransform>(), 4f);
                var bgImg = bgGo.GetComponent<Image>();
                bgImg.sprite = _circleSprite;
                bgImg.color = ObsidianSlotTint;
                bgImg.raycastTarget = false;

                var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(slotRt, false);
                StretchFull(fillGo.GetComponent<RectTransform>(), 5f);
                var fillImg = fillGo.GetComponent<Image>();
                fillImg.sprite = _circleSprite;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Radial360;
                fillImg.fillOrigin = (int)Image.Origin360.Top;
                fillImg.fillClockwise = true;
                fillImg.fillAmount = 1f;
                fillImg.color = new Color(0.84f, 0.62f, 0.24f, 0.94f);
                fillImg.raycastTarget = false;
                _chargeFillImages[i] = fillImg;

                var borderGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
                borderGo.transform.SetParent(slotRt, false);
                StretchFull(borderGo.GetComponent<RectTransform>(), 0f);
                var borderImg = borderGo.GetComponent<Image>();
                borderImg.sprite = _orbFrameSprite;
                borderImg.color = BronzeTint;
                borderImg.raycastTarget = false;
                _chargeRingBorders[i] = borderImg;

                var txtGo = new GameObject("Timer", typeof(RectTransform), typeof(Text));
                txtGo.transform.SetParent(slotRt, false);
                StretchFull(txtGo.GetComponent<RectTransform>(), 0f);
                var txt = txtGo.GetComponent<Text>();
                txt.font = font;
                txt.fontSize = 12;
                txt.fontStyle = FontStyle.Bold;
                txt.alignment = TextAnchor.MiddleCenter;
                txt.color = GoldTextTint;
                txt.text = "";
                txt.raycastTarget = false;
                AddDropShadow(txtGo);
                _chargeTimerTexts[i] = txt;
            }
        }

        private static void StretchFull(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        private static void AddDropShadow(GameObject go)
        {
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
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
            UpdateComboOrbs();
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
                hpFillImage.color = Color.Lerp(new Color(0.55f, 0.14f, 0.14f, 1f), Color.white, Mathf.Clamp01(ratio * 1.4f));
            }

            if (hpText != null)
            {
                hpText.text = $"{Mathf.CeilToInt(m.CurrentHp)} / {Mathf.RoundToInt(m.MaxHp)}";
            }

            if (playerStatusText != null)
            {
                var sb = new StringBuilder();
                Color c = GoldTextTint;

                if (m.IsInvulnerable)
                {
                    sb.Append($"НЕУЯЗВИМ ({m.InvulnerableTimer:0.0}с) ");
                    c = new Color(1f, 0.85f, 0.35f);
                }

                switch (m.PrimaryStatus)
                {
                    case PrimaryStatusType.Wet:
                        sb.Append($"МОКРЫЙ ({m.PrimaryTimer:0.0}с)");
                        if (m.FireBlockCharges > 0) sb.Append($" [Щит огня: {m.FireBlockCharges}]");
                        c = cfg != null ? cfg.waterColor : new Color(0.45f, 0.86f, 1f);
                        break;
                    case PrimaryStatusType.Burning:
                        sb.Append($"ГОРЕНИЕ {m.BurnDps:0}/с ({m.PrimaryTimer:0.0}с)");
                        c = cfg != null ? cfg.flameColor : new Color(1f, 0.45f, 0.25f);
                        break;
                    case PrimaryStatusType.Electrified:
                        sb.Append($"ЭЛЕКТРИЗОВАН ({m.PrimaryTimer:0.0}с)");
                        c = cfg != null ? cfg.stormColor : new Color(0.86f, 0.52f, 1f);
                        break;
                }

                if (m.HasScald)
                {
                    if (sb.Length > 0) sb.Append("  •  ");
                    sb.Append($"ОЖОГ ({m.ScaldTimer:0.0}с)");
                }
                if (m.IsStatusImmune)
                {
                    if (sb.Length > 0) sb.Append("  •  ");
                    sb.Append($"ИММУНИТЕТ ({m.StatusImmunityTimer:0.0}с)");
                }
                if (m.IsStunned)
                {
                    if (sb.Length > 0) sb.Append("  •  ");
                    sb.Append($"ОГЛУШЁН ({m.StunTimer:0.0}с)");
                }

                float maxSlow = m.GetMaxSlowPercent(cfg);
                if (maxSlow > 0.001f)
                {
                    if (sb.Length > 0) sb.Append("  •  ");
                    sb.Append($"-{(maxSlow * 100f):0}% скор.");
                }

                playerStatusText.text = sb.ToString();
                playerStatusText.color = c;
            }
        }

        private void UpdateComboOrbs()
        {
            if (caster == null) return;

            bool isMagic = caster.CurrentMode == CombatMode.Magic && !caster.IsCarryingFlag;
            if (_comboContainer != null && _comboContainer.gameObject.activeSelf != isMagic)
            {
                _comboContainer.gameObject.SetActive(isMagic);
            }
            if (!isMagic) return;

            var slots = caster.ComboBuffer.Slots;
            for (int i = 0; i < 3; i++)
            {
                var icon = _comboOrbIcons[i];
                var frame = _comboOrbFrames[i];
                if (icon == null || frame == null) continue;

                if (i < slots.Count)
                {
                    ElementType el = slots[i];
                    Sprite orbSpr = el == ElementType.Storm
                        ? _stormOrbSprite
                        : (el == ElementType.Water ? _waterOrbSprite : _flameOrbSprite);
                    icon.sprite = orbSpr;
                    icon.color = Color.white;
                    icon.enabled = orbSpr != null;
                    frame.color = BronzeTint;
                }
                else
                {
                    icon.enabled = false;
                    frame.color = BronzeDimTint;
                }
            }

            if (spellTitleText != null)
            {
                var spell = caster.CurrentPreparedSpell;
                if (spell != null)
                {
                    spellTitleText.text = spell.displayName;
                    spellTitleText.color = Color.Lerp(spell.primaryColor, GoldTextTint, 0.35f);
                }
                else
                {
                    spellTitleText.text = "";
                }
            }
        }

        private void UpdateChargeCirclesUI()
        {
            if (_chargeContainer == null || caster == null) return;

            bool showCharges = caster.CurrentMode == CombatMode.Magic && !caster.IsCarryingFlag;
            if (_chargeContainer.gameObject.activeSelf != showCharges)
            {
                _chargeContainer.gameObject.SetActive(showCharges);
            }
            if (!showCharges) return;

            float shakeX = 0f;
            bool redFlash = false;
            if (_outOfChargeShakeTimer > 0f)
            {
                _outOfChargeShakeTimer = Mathf.Max(0f, _outOfChargeShakeTimer - Time.deltaTime);
                shakeX = Mathf.Sin(_outOfChargeShakeTimer * 52f) * 7f * (_outOfChargeShakeTimer / 0.30f);
                redFlash = true;
            }
            _chargeContainer.anchoredPosition = new Vector2(shakeX, 136f);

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
                    fillImg.color = new Color(0.86f, 0.64f, 0.24f, 0.94f);
                    borderImg.color = BronzeTint;
                    if (txt != null) txt.text = "";
                }
                else
                {
                    fillImg.color = redFlash
                        ? new Color(0.95f, 0.24f, 0.20f, 0.90f)
                        : new Color(0.42f, 0.30f, 0.16f, 0.72f);
                    borderImg.color = redFlash
                        ? new Color(1.0f, 0.38f, 0.30f, 0.95f)
                        : BronzeDimTint;
                    if (txt != null) txt.text = $"{slot.Remaining:0.0}";
                }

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

        private static Sprite CreateProceduralCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = (size - 1) * 0.5f;
            float outerR = half - 1.5f;

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(outerR + 1f - dist);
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
