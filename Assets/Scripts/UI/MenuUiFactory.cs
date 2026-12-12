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
        public static readonly Color PanelBg = new Color(0.055f, 0.070f, 0.105f, 0.84f);
        public static readonly Color PanelBorder = new Color(0.42f, 0.56f, 0.78f, 0.35f);
        public static readonly Color AccentGold = new Color(0.92f, 0.76f, 0.44f, 1.0f);
        public static readonly Color AccentArcane = new Color(0.46f, 0.76f, 1.0f, 1.0f);
        public static readonly Color TextPrimary = new Color(0.93f, 0.95f, 0.99f, 1.0f);
        public static readonly Color TextMuted = new Color(0.56f, 0.63f, 0.74f, 0.92f);
        public static readonly Color BtnNormal = new Color(0.11f, 0.15f, 0.22f, 0.88f);
        public static readonly Color BtnHover = new Color(0.19f, 0.27f, 0.40f, 0.96f);
        public static readonly Color BtnPressed = new Color(0.10f, 0.20f, 0.34f, 1.0f);
        public static readonly Color BtnDisabled = new Color(0.08f, 0.095f, 0.13f, 0.55f);

        private static Font _cachedFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _cachedFont = null;
        }

        public static Font DefaultFont
        {
            get
            {
                if (_cachedFont == null)
                {
                    _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    if (_cachedFont == null)
                    {
                        _cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
                    }
                }
                return _cachedFont;
            }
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
            img.color = bgColor;

            if (withBorder)
            {
                var outline = go.AddComponent<Outline>();
                outline.effectColor = PanelBorder;
                outline.effectDistance = new Vector2(1.5f, -1.5f);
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
            img.color = Color.white;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = !interactable
                ? new Color(0.35f, 0.40f, 0.50f, 0.18f)
                : (primaryAccent ? new Color(AccentGold.r, AccentGold.g, AccentGold.b, 0.72f) : PanelBorder);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var btn = go.GetComponent<Button>();
            btn.interactable = interactable;
            var colors = btn.colors;
            colors.normalColor = primaryAccent ? new Color(0.18f, 0.22f, 0.30f, 0.94f) : BtnNormal;
            colors.highlightedColor = primaryAccent ? new Color(0.28f, 0.31f, 0.40f, 0.98f) : BtnHover;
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
            barRt.sizeDelta = new Vector2(4f, 0f);
            barRt.anchoredPosition = Vector2.zero;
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

        public static RectTransform CreateSettingsCard(
            Transform parent, out Slider volumeSlider, out Text volumeValueText,
            out Slider sensSlider, out Text sensValueText,
            out Button resetBtn, out Button closeBtn)
        {
            var card = CreatePanel(parent, "SettingsPanel", PanelBg, withBorder: true);
            card.sizeDelta = new Vector2(460f, 360f);

            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(32, 32, 28, 28);
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var title = CreateText(card, "Title", "НАСТРОЙКИ", 26, AccentGold, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.sizeDelta = new Vector2(0f, 36f);

            CreateDivider(card, "Divider", new Color(AccentGold.r, AccentGold.g, AccentGold.b, 0.35f), 2f);

            // --- Volume row ---
            CreateSliderRow(
                card, "Громкость", 0f, 1f, GameSettings.Volume,
                out volumeSlider, out volumeValueText);

            // --- Sensitivity row ---
            CreateSliderRow(
                card, "Чувствительность мыши", GameSettings.MinSensitivity, GameSettings.MaxSensitivity, GameSettings.MouseSensitivity,
                out sensSlider, out sensValueText);

            // Spacer
            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(card, false);
            spacer.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 14f);

            // Bottom buttons row
            var btnRow = new GameObject("ButtonRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            btnRow.transform.SetParent(card, false);
            btnRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 52f);
            var hlg = btnRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 14f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;

            resetBtn = CreateCompactButton(btnRow.transform, "ResetButton", "Сбросить", false);
            closeBtn = CreateCompactButton(btnRow.transform, "CloseButton", "Назад", true);

            return card;
        }

        private static void CreateSliderRow(
            Transform parent, string labelText, float min, float max, float initial,
            out Slider slider, out Text valueText)
        {
            var container = new GameObject(labelText + "_Row", typeof(RectTransform), typeof(VerticalLayoutGroup));
            container.transform.SetParent(parent, false);
            container.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 68f);
            var vlg = container.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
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
            bgGo.GetComponent<Image>().color = new Color(0.16f, 0.21f, 0.30f, 0.95f);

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
            fill.GetComponent<Image>().color = AccentArcane;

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
            img.color = Color.white;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = primary ? new Color(AccentGold.r, AccentGold.g, AccentGold.b, 0.65f) : PanelBorder;
            outline.effectDistance = new Vector2(1.2f, -1.2f);

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = primary ? new Color(0.18f, 0.22f, 0.30f, 0.94f) : BtnNormal;
            colors.highlightedColor = primary ? new Color(0.28f, 0.31f, 0.40f, 0.98f) : BtnHover;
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
            img.color = new Color(0.08f, 0.11f, 0.17f, 0.94f);

            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(AccentArcane.r, AccentArcane.g, AccentArcane.b, 0.45f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);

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
