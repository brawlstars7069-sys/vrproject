using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Scripting.LifecycleManagement;
using MageArena.Magic;

namespace MageArena.Combat
{
    [NoAutoStaticsCleanup]
    public class FloatingDamageSpawner : MonoBehaviour
    {
        private static FloatingDamageSpawner _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private class ActivePopup
        {
            public RectTransform Rect;
            public Text Label;
            public Vector3 WorldBase;
            public Vector2 ScreenOffset;
            public float Elapsed;
            public float Lifetime;
            public Color BaseColor;
        }

        [SerializeField] private Canvas targetCanvas;
        [SerializeField] private float popupLifetime = 1.15f;
        [SerializeField] private float risePixelsPerSec = 55f;
        [SerializeField] private float minSeparationX = 148f;
        [SerializeField] private float minSeparationY = 44f;

        private readonly List<ActivePopup> _active = new List<ActivePopup>();
        private Font _font;
        private int _slotIndex;

        private static readonly Vector2[] BaseSlots =
        {
            new Vector2(-115f, 12f),
            new Vector2(115f, 20f),
            new Vector2(0f, 62f),
            new Vector2(-165f, 68f),
            new Vector2(165f, 74f),
            new Vector2(-78f, 118f),
            new Vector2(78f, 124f),
            new Vector2(0f, 168f)
        };

        private void Awake()
        {
            _instance = this;
            if (targetCanvas == null) targetCanvas = GetComponentInParent<Canvas>();
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        public static void SpawnGlobal(Vector3 worldPos, DamagePopupInfo info)
        {
            if (_instance == null) return;
            _instance.Spawn(worldPos, info);
        }

        public void Spawn(Vector3 worldPos, DamagePopupInfo info)
        {
            if (targetCanvas == null || Camera.main == null) return;

            var go = new GameObject("DmgPopup");
            go.transform.SetParent(targetCanvas.transform, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(220f, 38f);

            var txt = go.AddComponent<Text>();
            txt.font = _font;
            txt.fontSize = 23;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;
            txt.color = info.Color;

            string numStr = info.Amount >= 1f ? Mathf.RoundToInt(info.Amount).ToString() : info.Amount.ToString("0.0");
            string prefix = info.IsHeal ? "+" : "-";
            txt.text = string.IsNullOrEmpty(info.Tag) ? $"{prefix}{numStr}" : $"{prefix}{numStr} {info.Tag}";

            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            Vector2 offset = PickNonOverlappingOffset(worldPos);

            var popup = new ActivePopup
            {
                Rect = rect,
                Label = txt,
                WorldBase = worldPos,
                ScreenOffset = offset,
                Elapsed = 0f,
                Lifetime = popupLifetime,
                BaseColor = info.Color
            };

            UpdatePopupPosition(popup);
            _active.Add(popup);
        }

        private Vector2 PickNonOverlappingOffset(Vector3 worldPos)
        {
            float scale = targetCanvas != null ? Mathf.Max(0.5f, targetCanvas.scaleFactor) : 1f;
            float sepX = minSeparationX * scale;
            float sepY = minSeparationY * scale;

            Vector2 candidate = BaseSlots[_slotIndex % BaseSlots.Length] * scale;
            _slotIndex++;

            Camera cam = Camera.main;
            Vector3 baseScreen = cam != null ? cam.WorldToScreenPoint(worldPos) : Vector3.zero;

            for (int attempt = 0; attempt < 20; attempt++)
            {
                Vector2 testPos = new Vector2(baseScreen.x, baseScreen.y) + candidate;
                bool overlaps = false;
                for (int i = 0; i < _active.Count; i++)
                {
                    var other = _active[i];
                    if (other.Rect == null) continue;
                    Vector2 otherPos = other.Rect.position;
                    if (Mathf.Abs(testPos.x - otherPos.x) < sepX &&
                        Mathf.Abs(testPos.y - otherPos.y) < sepY)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (!overlaps) return candidate;
                candidate.y += sepY + 6f * scale;
                candidate.x += (attempt % 2 == 0 ? 1f : -1f) * 28f * scale;
            }

            return candidate;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            float scale = targetCanvas != null ? Mathf.Max(0.5f, targetCanvas.scaleFactor) : 1f;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var p = _active[i];
                p.Elapsed += dt;
                if (p.Elapsed >= p.Lifetime || p.Rect == null)
                {
                    if (p.Rect != null) Destroy(p.Rect.gameObject);
                    _active.RemoveAt(i);
                    continue;
                }

                p.ScreenOffset.y += risePixelsPerSec * scale * dt;
                UpdatePopupPosition(p);

                float alpha = 1f - Mathf.Clamp01((p.Elapsed - p.Lifetime * 0.55f) / (p.Lifetime * 0.45f));
                Color c = p.BaseColor;
                c.a = alpha;
                p.Label.color = c;
            }
        }

        private void UpdatePopupPosition(ActivePopup p)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 screenPos = cam.WorldToScreenPoint(p.WorldBase);
            bool visible = screenPos.z > 0.1f;
            p.Rect.gameObject.SetActive(visible);
            if (visible)
            {
                p.Rect.position = new Vector3(screenPos.x + p.ScreenOffset.x, screenPos.y + p.ScreenOffset.y, 0f);
            }
        }
    }
}
