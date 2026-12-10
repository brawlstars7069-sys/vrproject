using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using MageArena.Movement;
using MageArena.UI;

namespace MageArena.EditorTools
{
    public static class Stage1SetupMenu
    {
        [MenuItem("MageArena/Setup Stage 1 HUD")]
        public static void SetupHudAndWirePlayer()
        {
            var existingHud = GameObject.Find("MovementHUD");
            if (existingHud != null)
            {
                Object.DestroyImmediate(existingHud);
            }

            var player = GameObject.Find("Player");
            var cam = Camera.main;
            var movement = player != null ? player.GetComponent<MageMovementController>() : null;

            if (movement != null && cam != null)
            {
                var mso = new SerializedObject(movement);
                mso.FindProperty("cameraPivot").objectReferenceValue = cam.transform;
                mso.FindProperty("playerCamera").objectReferenceValue = cam;
                mso.FindProperty("obstacleMask").intValue = ~(1 << 2);
                mso.ApplyModifiedProperties();
            }

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGo = new GameObject("MovementHUD");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            var hudScript = canvasGo.AddComponent<MovementHudUI>();

            // 1. Crosshair
            var crossBg = MakeRect("Crosshair_Outline", canvasGo.transform);
            crossBg.anchorMin = crossBg.anchorMax = new Vector2(0.5f, 0.5f);
            crossBg.sizeDelta = new Vector2(8, 8);
            crossBg.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

            var crossDot = MakeRect("Crosshair_Dot", crossBg);
            crossDot.anchorMin = crossDot.anchorMax = new Vector2(0.5f, 0.5f);
            crossDot.sizeDelta = new Vector2(4, 4);
            crossDot.gameObject.AddComponent<Image>().color = Color.white;

            // 2. Controls Hint (Top-Left)
            var hintPanel = MakeRect("ControlsHintPanel", canvasGo.transform);
            hintPanel.anchorMin = hintPanel.anchorMax = new Vector2(0f, 1f);
            hintPanel.pivot = new Vector2(0f, 1f);
            hintPanel.anchoredPosition = new Vector2(24, -24);
            hintPanel.sizeDelta = new Vector2(380, 145);
            hintPanel.gameObject.AddComponent<Image>().color = new Color(0.08f, 0.1f, 0.14f, 0.72f);

            var hintTextRect = MakeRect("ControlsHintText", hintPanel);
            hintTextRect.anchorMin = Vector2.zero;
            hintTextRect.anchorMax = Vector2.one;
            hintTextRect.offsetMin = new Vector2(14, 10);
            hintTextRect.offsetMax = new Vector2(-14, -10);
            var hintText = hintTextRect.gameObject.AddComponent<Text>();
            hintText.font = font;
            hintText.fontSize = 18;
            hintText.color = new Color(0.9f, 0.93f, 0.98f, 1f);
            hintText.text = "WASD — Движение\nShift — Бег (вкл/выкл)\nCtrl / C — Присяд (с бега — подкат)\nSpace — Прыжок / Забраться (удерж.)\nEsc — Показать/скрыть курсор";

            // 3. Status Panel (Bottom-Left)
            var statusPanel = MakeRect("StatusPanel", canvasGo.transform);
            statusPanel.anchorMin = statusPanel.anchorMax = new Vector2(0f, 0f);
            statusPanel.pivot = new Vector2(0f, 0f);
            statusPanel.anchoredPosition = new Vector2(24, 24);
            statusPanel.sizeDelta = new Vector2(280, 115);
            statusPanel.gameObject.AddComponent<Image>().color = new Color(0.08f, 0.1f, 0.14f, 0.78f);

            var stateRect = MakeRect("StateText", statusPanel);
            stateRect.anchorMin = new Vector2(0f, 1f);
            stateRect.anchorMax = new Vector2(1f, 1f);
            stateRect.pivot = new Vector2(0.5f, 1f);
            stateRect.anchoredPosition = new Vector2(0, -10);
            stateRect.sizeDelta = new Vector2(-28, 34);
            var stateText = stateRect.gameObject.AddComponent<Text>();
            stateText.font = font;
            stateText.fontSize = 26;
            stateText.fontStyle = FontStyle.Bold;
            stateText.color = Color.white;
            stateText.text = "IDLE";

            var speedRect = MakeRect("SpeedText", statusPanel);
            speedRect.anchorMin = new Vector2(0f, 1f);
            speedRect.anchorMax = new Vector2(1f, 1f);
            speedRect.pivot = new Vector2(0.5f, 1f);
            speedRect.anchoredPosition = new Vector2(0, -46);
            speedRect.sizeDelta = new Vector2(-28, 28);
            var speedText = speedRect.gameObject.AddComponent<Text>();
            speedText.font = font;
            speedText.fontSize = 20;
            speedText.color = new Color(0.8f, 0.85f, 0.92f, 1f);
            speedText.text = "0.0 m/s";

            var slideBarBg = MakeRect("SlideCooldownBg", statusPanel);
            slideBarBg.anchorMin = new Vector2(0f, 0f);
            slideBarBg.anchorMax = new Vector2(1f, 0f);
            slideBarBg.pivot = new Vector2(0.5f, 0f);
            slideBarBg.anchoredPosition = new Vector2(0, 14);
            slideBarBg.sizeDelta = new Vector2(-28, 12);
            slideBarBg.gameObject.AddComponent<Image>().color = new Color(0.2f, 0.24f, 0.3f, 1f);

            var slideBarFill = MakeRect("SlideCooldownFill", slideBarBg);
            slideBarFill.anchorMin = Vector2.zero;
            slideBarFill.anchorMax = Vector2.one;
            slideBarFill.offsetMin = Vector2.zero;
            slideBarFill.offsetMax = Vector2.zero;
            var slideBarFillImg = slideBarFill.gameObject.AddComponent<Image>();
            slideBarFillImg.color = new Color(1f, 0.65f, 0.2f, 1f);
            slideBarFillImg.type = Image.Type.Filled;
            slideBarFillImg.fillMethod = Image.FillMethod.Horizontal;
            slideBarFillImg.fillAmount = 1f;

            // 4. Mantle Prompt (Center-Bottom)
            var mantleRect = MakeRect("MantlePrompt", canvasGo.transform);
            mantleRect.anchorMin = mantleRect.anchorMax = new Vector2(0.5f, 0.5f);
            mantleRect.anchoredPosition = new Vector2(0, -70);
            mantleRect.sizeDelta = new Vector2(260, 36);
            var mantleText = mantleRect.gameObject.AddComponent<Text>();
            mantleText.font = font;
            mantleText.fontSize = 22;
            mantleText.fontStyle = FontStyle.Bold;
            mantleText.alignment = TextAnchor.MiddleCenter;
            mantleText.color = new Color(0.45f, 1f, 0.55f, 1f);
            mantleText.text = "[Удерж. SPACE] Забраться";
            mantleRect.gameObject.SetActive(false);

            var hso = new SerializedObject(hudScript);
            hso.FindProperty("playerMovement").objectReferenceValue = movement;
            hso.FindProperty("stateText").objectReferenceValue = stateText;
            hso.FindProperty("speedText").objectReferenceValue = speedText;
            hso.FindProperty("mantlePromptText").objectReferenceValue = mantleText;
            hso.FindProperty("slideCooldownFill").objectReferenceValue = slideBarFillImg;
            hso.ApplyModifiedProperties();

            Debug.Log("Stage 1 MovementHUD created and wired.");
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.AddComponent<RectTransform>();
        }
    }
}
