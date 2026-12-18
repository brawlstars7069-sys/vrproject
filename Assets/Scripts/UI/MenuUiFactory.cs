using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MageArena.UI
{
    /// <summary>
    /// Shared procedural UI styling helper for the Nordic Arcane Main Menu and Pause Menu.
    /// Produces crisp, cohesive dark-obsidian panels with subtle steel-blue borders and warm gold/arcane accents.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class MenuUiFactory
    {
        public static readonly Color PanelBg = new Color(0.085f, 0.062f, 0.052f, 0.92f);
        public static readonly Color PanelBorder = new Color(0.62f, 0.48f, 0.29f, 0.72f);
        public static readonly Color AccentGold = new Color(0.93f, 0.78f, 0.46f, 1.0f);
        public static readonly Color AccentArcane = new Color(0.84f, 0.68f, 0.40f, 1.0f);
        public static readonly Color TextPrimary = new Color(0.95f, 0.91f, 0.84f, 1.0f);
        public static readonly Color TextMuted = new Color(0.66f, 0.59f, 0.50f, 0.92f);
        public static readonly Color BtnNormal = new Color(0.88f, 0.84f, 0.80f, 0.96f);
        public static readonly Color BtnHover = new Color(1.0f, 0.95f, 0.88f, 1.0f);
        public static readonly Color BtnPressed = new Color(0.72f, 0.66f, 0.60f, 1.0f);
        public static readonly Color BtnDisabled = new Color(0.35f, 0.30f, 0.28f, 0.55f);

        private static Font _cachedFont;
        private static Sprite _panelFrameSprite;
        private static Sprite _buttonFrameSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cachedFont = null;
            _panelFrameSprite = null;
            _buttonFrameSprite = null;
        }

        public static Font DefaultFont
        {
            get
            {
                if (_cachedFont == null)
                {
                    _cachedFont = Resources.Load<Font>("Fonts/ckazka-Regular");
                    if (_cachedFont == null)
                    {
                        _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    }
                    if (_cachedFont == null)
                    {
                        _cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
                    }
                }
                return _cachedFont;
            }
        }

        private static Sprite PanelFrameSprite
        {
            get
            {
                if (_panelFrameSprite == null) _panelFrameSprite = LoadSlicedSprite("UI/HUD/HUD_PanelFrame", 16f);
                return _panelFrameSprite;
            }
        }

        private static Sprite ButtonFrameSprite
        {
            get
            {
                if (_buttonFrameSprite == null) _buttonFrameSprite = LoadSlicedSprite("UI/HUD/HUD_ButtonFrame", 16f);
                return _buttonFrameSprite;
            }
        }

        private static Sprite LoadSlicedSprite(string resourcePath, float border)
        {
            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return null;
            return Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }

        public static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        public static Canvas CreateOverlayCanvas(string name, int sortOrder)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform CreatePanel(Transform parent, string name, Color bgColor, bool withBorder = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();

            if (withBorder && PanelFrameSprite != null)
            {
                img.sprite = PanelFrameSprite;
                img.type = Image.Type.Sliced;
                // Keep dark-fantasy bronze frame crisp while allowing subtle dark tint
                img.color = new Color(0.94f, 0.90f, 0.88f, Mathf.Clamp(bgColor.a, 0.86f, 0.98f));
            }
            else
            {
                img.color = bgColor;
                if (withBorder)
                {
                    var outline = go.AddComponent<Outline>();
                    outline.effectColor = PanelBorder;
                    outline.effectDistance = new Vector2(1.5f, -1.5f);
                }
            }

            return go.GetComponent<RectTransform>();
        }

        public static RectTransform CreateDivider(Transform parent, string name, Color color, float height = 2f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, height);
            return rt;
        }

        public static Text CreateText(
            Transform parent, string name, string content, int fontSize, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            txt.font = DefaultFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.fontStyle = style;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        public static Button CreateMenuButton(
            Transform parent, string name, string label, bool interactable = true,
            bool primaryAccent = false, string badge = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(360f, 64f);

            var img = go.GetComponent<Image>();
            if (ButtonFrameSprite != null)
            {
                img.sprite = ButtonFrameSprite;
                img.type = Image.Type.Sliced;
            }
            img.color = Color.white;

            var btn = go.GetComponent<Button>();
            btn.interactable = interactable;
            var colors = btn.colors;
            colors.normalColor = primaryAccent ? new Color(1.0f, 0.86f, 0.78f, 0.98f) : BtnNormal;
            colors.highlightedColor = primaryAccent ? new Color(1.0f, 0.94f, 0.84f, 1.0f) : BtnHover;
            colors.pressedColor = BtnPressed;
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = BtnDisabled;
            colors.fadeDuration = 0.10f;
            btn.colors = colors;
            btn.targetGraphic = img;

            // Thin left accent bar for crisp visual hierarchy
            var barGo = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(go.transform, false);
            var barRt = barGo.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 0f);
            barRt.anchorMax = new Vector2(0f, 1f);
            barRt.pivot = new Vector2(0f, 0.5f);
            barRt.sizeDelta = new Vector2(4f, -16f);
            barRt.anchoredPosition = new Vector2(8f, 0f);
            var barImg = barGo.GetComponent<Image>();
            barImg.color = !interactable ? new Color(0.4f, 0.45f, 0.55f, 0.25f) : (primaryAccent ? AccentGold : AccentArcane);
            barImg.raycastTarget = false;

            // Main button label
            var txt = CreateText(
                go.transform, "Label", label, 24,
                interactable ? TextPrimary : TextMuted,
                TextAnchor.MiddleLeft, FontStyle.Bold);
            var txtRt = txt.rectTransform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(26f, 0f);
            txtRt.offsetMax = new Vector2(-24f, 0f);

            if (!string.IsNullOrEmpty(badge))
            {
                var badgeTxt = CreateText(
                    go.transform, "Badge", badge, 15,
                    new Color(0.62f, 0.68f, 0.78f, 0.65f),
                    TextAnchor.MiddleRight, FontStyle.Italic);
                var bRt = badgeTxt.rectTransform;
                bRt.anchorMin = Vector2.zero;
                bRt.anchorMax = Vector2.one;
                bRt.offsetMin = new Vector2(20f, 0f);
                bRt.offsetMax = new Vector2(-20f, 0f);
            }

            return btn;
        }

        public static RectTransform CreateSettingsCard(Transform parent, System.Action onClose)
        {
            var card = CreatePanel(parent, "SettingsPanel", PanelBg, withBorder: true);
            card.sizeDelta = new Vector2(510f, 650f);

            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(30, 30, 22, 22);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var title = CreateText(card, "Title", "НАСТРОЙКИ", 26, AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.sizeDelta = new Vector2(0f, 34f);

            // Tabs Row: Звук и управление | Графика
            var tabRow = new GameObject("TabRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabRow.transform.SetParent(card, false);
            tabRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 40f);
            var tabHlg = tabRow.GetComponent<HorizontalLayoutGroup>();
            tabHlg.spacing = 10f;
            tabHlg.childControlWidth = true;
            tabHlg.childControlHeight = true;
            tabHlg.childForceExpandWidth = true;

            var audioTabBtn = CreateCompactButton(tabRow.transform, "AudioTabBtn", "Звук и управление", true);
            var graphicsTabBtn = CreateCompactButton(tabRow.transform, "GraphicsTabBtn", "Графика", false);

            CreateDivider(card, "Divider", new Color(AccentGold.r, AccentGold.g, AccentGold.b, 0.35f), 2f);

            // --- Page 1: Audio & Controls ---
            var audioPage = CreateSettingsPage(card, "AudioPage", 430f);
            CreateSliderRow(audioPage.transform, "Общая громкость", 0f, 1f, GameSettings.Volume, out var volumeSlider, out var volumeText);
            CreateSliderRow(audioPage.transform, "Громкость эффектов", 0f, 1f, GameSettings.EffectsVolume, out var effectsSlider, out var effectsText);
            CreateSliderRow(audioPage.transform, "Громкость фона", 0f, 1f, GameSettings.AmbientVolume, out var ambientSlider, out var ambientText);
            CreateSliderRow(audioPage.transform, "Громкость музыки", 0f, 1f, GameSettings.MusicVolume, out var musicSlider, out var musicText);
            CreateSliderRow(audioPage.transform, "Чувствительность мыши", GameSettings.MinSensitivity, GameSettings.MaxSensitivity, GameSettings.MouseSensitivity, out var sensSlider, out var sensText);

            // --- Page 2: Graphics ---
            var graphicsPage = CreateSettingsPage(card, "GraphicsPage", 430f);
            CreateSelectorRow(graphicsPage.transform, "Режим экрана", out var screenModePrevBtn, out var screenModeNextBtn, out var screenModeValueText);
            CreateSelectorRow(graphicsPage.transform, "Разрешение экрана", out var resPrevBtn, out var resNextBtn, out var resValueText);
            CreateSelectorRow(graphicsPage.transform, "Соотношение сторон", out var aspectPrevBtn, out var aspectNextBtn, out var aspectValueText);
            CreateToggleRow(graphicsPage.transform, "Растягивать по экрану", out var stretchToggleBtn, out var stretchBtnText, out var stretchBtnImg);
            CreateSelectorRow(graphicsPage.transform, "Ограничение FPS", out var fpsPrevBtn, out var fpsNextBtn, out var fpsLimitValueText);
            CreateToggleRow(graphicsPage.transform, "Показывать FPS", out var showFpsToggleBtn, out var showFpsBtnText, out var showFpsBtnImg);

            // Bottom buttons row
            var btnRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRow.transform.SetParent(card, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 48f);
            var hlg = btnRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 14f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;

            var resetBtn = CreateCompactButton(btnRow.transform, "ResetButton", "Сбросить", false);
            var closeBtn = CreateCompactButton(btnRow.transform, "CloseButton", "Назад", true);

            var ctrl = card.gameObject.AddComponent<SettingsPanelController>();
            ctrl.Initialize(
                audioTabBtn, graphicsTabBtn,
                audioPage, graphicsPage,
                volumeSlider, volumeText,
                effectsSlider, effectsText,
                ambientSlider, ambientText,
                musicSlider, musicText,
                sensSlider, sensText,
                screenModePrevBtn, screenModeNextBtn, screenModeValueText,
                resPrevBtn, resNextBtn, resValueText,
                aspectPrevBtn, aspectNextBtn, aspectValueText,
                stretchToggleBtn, stretchBtnText, stretchBtnImg,
                fpsPrevBtn, fpsNextBtn, fpsLimitValueText,
                showFpsToggleBtn, showFpsBtnText, showFpsBtnImg,
                resetBtn, closeBtn, onClose);

            return card;
        }

        private static GameObject CreateSettingsPage(Transform parent, string name, float height)
        {
            var page = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            page.transform.SetParent(parent, false);
            page.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            var vlg = page.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 7f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return page;
        }

        private static void CreateSelectorRow(
            Transform parent, string labelText,
            out Button prevBtn, out Button nextBtn, out Text valueText)
        {
            var container = new GameObject(labelText + "_Row", typeof(RectTransform), typeof(VerticalLayoutGroup));
            container.transform.SetParent(parent, false);
            container.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 64f);
            var vlg = container.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var lbl = CreateText(container.transform, "Label", labelText, 18, TextPrimary, TextAnchor.MiddleLeft);
            lbl.rectTransform.sizeDelta = new Vector2(0f, 22f);

            var row = new GameObject("Controls", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(container.transform, false);
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 36f);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            prevBtn = CreateCompactButton(row.transform, "PrevBtn", "<", false);
            prevBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 52f;

            var valBox = CreatePanel(row.transform, "ValueBox", new Color(0.08f, 0.11f, 0.17f, 0.92f), true);
            valBox.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            valueText = CreateText(valBox, "Value", "", 18, AccentArcane, TextAnchor.MiddleCenter, FontStyle.Bold);
            valueText.rectTransform.anchorMin = Vector2.zero;
            valueText.rectTransform.anchorMax = Vector2.one;

            nextBtn = CreateCompactButton(row.transform, "NextBtn", ">", false);
            nextBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 52f;
        }

        private static void CreateToggleRow(
            Transform parent, string labelText,
            out Button toggleBtn, out Text btnText, out Image btnImg)
        {
            var row = new GameObject(labelText + "_Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(parent, false);
            row.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 42f);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            var lbl = CreateText(row.transform, "Label", labelText, 18, TextPrimary, TextAnchor.MiddleLeft);
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            toggleBtn = CreateCompactButton(row.transform, "ToggleBtn", "Выкл", false);
            toggleBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 165f;
            btnText = toggleBtn.GetComponentInChildren<Text>();
            btnImg = toggleBtn.GetComponent<Image>();
        }

        private static void CreateSliderRow(
            Transform parent, string labelText, float min, float max, float initial,
            out Slider slider, out Text valueText)
        {
            var container = new GameObject(labelText + "_Row", typeof(RectTransform), typeof(VerticalLayoutGroup));
            container.transform.SetParent(parent, false);
            container.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 62f);
            var vlg = container.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;

            var header = new GameObject("Header", typeof(RectTransform));
            header.transform.SetParent(container.transform, false);
            header.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 26f);

            var lbl = CreateText(header.transform, "Label", labelText, 19, TextPrimary, TextAnchor.MiddleLeft);
            lbl.rectTransform.anchorMin = Vector2.zero;
            lbl.rectTransform.anchorMax = Vector2.one;
            lbl.rectTransform.offsetMin = Vector2.zero;
            lbl.rectTransform.offsetMax = Vector2.zero;

            valueText = CreateText(header.transform, "Value", "", 19, AccentArcane, TextAnchor.MiddleRight, FontStyle.Bold);
            valueText.rectTransform.anchorMin = Vector2.zero;
            valueText.rectTransform.anchorMax = Vector2.one;
            valueText.rectTransform.offsetMin = Vector2.zero;
            valueText.rectTransform.offsetMax = Vector2.zero;

            // Slider
            var sliderGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(container.transform, false);
            var sRt = sliderGo.GetComponent<RectTransform>();
            sRt.sizeDelta = new Vector2(0f, 28f);

            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(sliderGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.34f);
            bgRt.anchorMax = new Vector2(1f, 0.66f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.14f, 0.10f, 0.08f, 0.95f);

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGo.transform, false);
            var faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.34f);
            faRt.anchorMax = new Vector2(1f, 0.66f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = new Vector2(-10f, 0f);

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(fillArea.transform, false);
            var fRt = fill.GetComponent<RectTransform>();
            fRt.sizeDelta = Vector2.zero;
            fill.GetComponent<Image>().color = new Color(0.68f, 0.14f, 0.14f, 0.98f);

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGo.transform, false);
            var haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(10f, 0f);
            haRt.offsetMax = new Vector2(-10f, 0f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(handleArea.transform, false);
            var hRt = handle.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(18f, 26f);
            handle.GetComponent<Image>().color = AccentGold;

            slider = sliderGo.GetComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = initial;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.fillRect = fRt;
            slider.handleRect = hRt;
            slider.direction = Slider.Direction.LeftToRight;
        }

        public static Button CreateCompactButton(Transform parent, string name, string label, bool primary)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            if (ButtonFrameSprite != null)
            {
                img.sprite = ButtonFrameSprite;
                img.type = Image.Type.Sliced;
            }
            img.color = Color.white;

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = primary ? new Color(1.0f, 0.86f, 0.78f, 0.98f) : BtnNormal;
            colors.highlightedColor = primary ? new Color(1.0f, 0.94f, 0.84f, 1.0f) : BtnHover;
            colors.pressedColor = BtnPressed;
            colors.disabledColor = BtnDisabled;
            btn.colors = colors;
            btn.targetGraphic = img;

            var txt = CreateText(go.transform, "Label", label, 19, TextPrimary, TextAnchor.MiddleCenter, FontStyle.Bold);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = Vector2.zero;
            txt.rectTransform.offsetMax = Vector2.zero;

            return btn;
        }

        public static InputField CreateInputField(
            Transform parent, string name, string placeholderText, string initialValue,
            int characterLimit = 24, InputField.ContentType contentType = InputField.ContentType.Standard)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, 44f);

            var img = go.GetComponent<Image>();
            if (PanelFrameSprite != null)
            {
                img.sprite = PanelFrameSprite;
                img.type = Image.Type.Sliced;
                img.color = new Color(0.92f, 0.88f, 0.85f, 0.96f);
            }
            else
            {
                img.color = new Color(0.09f, 0.068f, 0.058f, 0.94f);
                var outline = go.AddComponent<Outline>();
                outline.effectColor = PanelBorder;
                outline.effectDistance = new Vector2(1.2f, -1.2f);
            }

            var ph = CreateText(go.transform, "Placeholder", placeholderText, 18, new Color(0.54f, 0.62f, 0.74f, 0.65f), TextAnchor.MiddleLeft, FontStyle.Italic);
            var phRt = ph.rectTransform;
            phRt.anchorMin = Vector2.zero;
            phRt.anchorMax = Vector2.one;
            phRt.offsetMin = new Vector2(14f, 0f);
            phRt.offsetMax = new Vector2(-14f, 0f);

            var txt = CreateText(go.transform, "Text", initialValue ?? string.Empty, 19, TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            txt.supportRichText = false;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            var txtRt = txt.rectTransform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(14f, 0f);
            txtRt.offsetMax = new Vector2(-14f, 0f);

            var input = go.GetComponent<InputField>();
            input.targetGraphic = img;
            input.textComponent = txt;
            input.placeholder = ph;
            input.characterLimit = characterLimit;
            input.contentType = contentType;
            input.caretColor = AccentGold;
            input.selectionColor = new Color(AccentArcane.r, AccentArcane.g, AccentArcane.b, 0.35f);
            input.text = initialValue ?? string.Empty;
            return input;
        }
    }
}
