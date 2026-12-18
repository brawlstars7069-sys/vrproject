using UnityEngine;
using UnityEngine.UI;

namespace MageArena.UI
{
    // Coordinates are in the wheel's design space, with 12 o'clock as slot zero.
    public sealed class EmoteWheel : MaskableGraphic
    {
        const float Inner = 102f, Outer = 286f;
        static readonly string[] Names = { "Средний палец", "Шака", "Лыжник" };
        static readonly Color Gold = MenuUiFactory.AccentGold;
        static readonly Color Bronze = new Color(.65f, .49f, .29f, .85f);
        static readonly Color Ink = new Color(.065f, .045f, .037f, .94f);
        Text _title, _hint;
        Vector2 _pointer;
        float _scale;
        int _hover;

        internal MageEmote Selection => _hover >= 0 && _hover < Names.Length ? (MageEmote)(_hover + 1) : MageEmote.None;

        internal static EmoteWheel Create()
        {
            var canvas = MenuUiFactory.CreateOverlayCanvas("EmoteWheelCanvas", 160);
            canvas.GetComponent<GraphicRaycaster>().enabled = false;
            var go = new GameObject("EmoteWheel", typeof(RectTransform), typeof(CanvasRenderer), typeof(EmoteWheel));
            go.transform.SetParent(canvas.transform, false);
            var wheel = go.GetComponent<EmoteWheel>();
            wheel.raycastTarget = false;
            wheel.rectTransform.sizeDelta = Vector2.one * 640f;
            wheel._title = Label(wheel.transform, "Emote", "", 26, 9f, MenuUiFactory.TextPrimary);
            wheel._hint = Label(wheel.transform, "Hint", "", 16, -29f, Gold);
            return wheel;
        }

        static Text Label(Transform parent, string name, string caption, int size, float y, Color ink)
        {
            var text = MenuUiFactory.CreateText(parent, name, caption, size, ink, TextAnchor.MiddleCenter);
            text.rectTransform.sizeDelta = new Vector2(180f, 62f);
            text.rectTransform.anchoredPosition = new Vector2(0f, y);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.resizeTextMaxSize = size;
            return text;
        }

        internal void Open()
        {
            gameObject.SetActive(true);
            _pointer = Vector2.zero;
            _hover = -2;
            Move(Vector2.zero);
        }

        internal static int Slot(Vector2 point)
        {
            if (point.sqrMagnitude < Inner * Inner) return -1;
            float angle = Mathf.Atan2(point.x, point.y) * Mathf.Rad2Deg;
            return Mathf.FloorToInt((angle + 382.5f) / 45f) % 8;
        }

        internal void Move(Vector2 delta)
        {
            float scale = Mathf.Min(Screen.width, Screen.height) * .58f / 640f;
            float canvasScale = scale / Mathf.Max(canvas.scaleFactor, .001f);
            if (delta == Vector2.zero && _hover != -2 && Mathf.Approximately(_scale, canvasScale)) return;
            _scale = canvasScale;
            rectTransform.localScale = Vector3.one * canvasScale;
            _pointer = Vector2.ClampMagnitude(_pointer + delta / Mathf.Max(.01f, scale), Outer - 10f);
            int slot = Slot(_pointer);
            if (slot != _hover)
            {
                _hover = slot;
                _title.text = slot < 0 ? "Эмоции" : Selection == MageEmote.None ? "Пусто" : Names[slot];
                _hint.text = Selection == MageEmote.None ? "Выберите жест" : "Отпустите B";
            }
            SetVerticesDirty();
        }

        static Vector2 Polar(float angle, float radius)
        {
            float a = angle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Band(mesh, Vector2.zero, 0, Outer + 13, 0, 360, new Color(.02f, .012f, .009f, .52f));
            Band(mesh, Vector2.zero, 0, Inner - 6, 0, 360, Ink);
            Band(mesh, Vector2.zero, Inner - 9, Inner - 7, 0, 360, Bronze);
            Band(mesh, Vector2.zero, Outer + 6, Outer + 8, 0, 360, Bronze);
            for (int i = 0; i < 8; ++i)
            {
                float a = i * 45f;
                bool occupied = i < Names.Length, hot = _hover == i;
                Color fill = hot && occupied ? new Color(.47f, .27f, .088f, .98f) :
                    hot ? new Color(.22f,.17f,.13f,.94f) : occupied ? new Color(.155f,.104f,.071f,.96f) : Ink;
                Color edge = hot && occupied ? Gold : Bronze;
                Band(mesh, Vector2.zero, Inner, Outer, a - 21.9f, a + 21.9f, fill);
                Band(mesh, Vector2.zero, Outer - (hot ? 6f : 2f), Outer, a - 21.9f, a + 21.9f, edge);
                Band(mesh, Vector2.zero, Inner, Inner + (hot ? 4f : 1.5f), a - 21.9f, a + 21.9f, edge);
                Diamond(mesh, Polar(a - 22.5f, Outer + 7), 5f, Gold);
                var center = Polar(a, 193f);
                if (!occupied)
                {
                    Diamond(mesh, center, 10f, Bronze);
                    Diamond(mesh, center, 7f, fill);
                }
                else
                {
                    Color ink = hot ? Color.white : Gold;
                    if (i == 2) Skier(mesh, center, ink);
                    else Hand(mesh, center, i == 1, ink, fill);
                }
            }
            if (_hover >= 0)
            {
                Vector2 dir = _pointer.normalized;
                Diamond(mesh, dir * (Inner - 3f), 9f, Gold);
            }
            if (_pointer.sqrMagnitude > 20f * 20f)
            {
                Diamond(mesh, _pointer, 11f, Ink);
                Diamond(mesh, _pointer, 8f, Color.white);
                Diamond(mesh, _pointer, 4f, Bronze);
            }
        }

        static void Hand(VertexHelper m, Vector2 p, bool shaka, Color ink, Color bg)
        {
            // Silhouette, separate folded knuckles and cuff; no dependency on emoji fonts.
            p.y -= 5f;
            void Stroke(float x, float y, float u, float v, float size, Color c) =>
                Line(m, p + new Vector2(x, y), p + new Vector2(u, v), size, c);
            Stroke(-13,-32,13,-32,5,ink);
            Stroke(-8,-10,9,-10,30,ink);
            if (shaka)
            {
                Stroke(-18,-5,-35,28,10,ink);
                Stroke(17,-10,37,15,12,ink);
            }
            else
            {
                Stroke(6,-1,6,43,11,ink);
                Stroke(21,-12,30,1,11,ink);
            }
            for (int i = 0; i < 4; ++i)
            {
                if (i == (shaka ? 0 : 2)) continue;
                float x = (i - 1.5f) * 12f;
                float top = i == 0 ? 5f : 11f;
                Stroke(x,-2,x,top,13f,bg);
                Stroke(x,-2,x,top,9f,ink);
            }
            if (!shaka)
            {
                Stroke(24,-8,12,-4,14,bg);
                Stroke(24,-8,12,-4,9,ink);
            }
        }

        static void Skier(VertexHelper m, Vector2 p, Color ink)
        {
            void Stroke(float x, float y, float u, float v, float size) =>
                Line(m, p + new Vector2(x,y), p + new Vector2(u,v), size, ink);
            Band(m, p + new Vector2(11,31), 0, 9, 0, 360, ink);
            Stroke(2,17,-13,-5,13);
            Stroke(-13,-5,6,-15,10);
            Stroke(6,-15,-8,-34,9);
            Stroke(0,15,13,4,8);
            Stroke(13,4,33,13,7);
            Stroke(35,18,14,-35,3);
            Stroke(-4,14,-22,9,7);
            Stroke(-22,9,-12,22,6);
            Stroke(-10,26,-35,-35,3);
            Stroke(-37,-37,32,-37,4);
            Stroke(32,-37,39,-32,4);
        }

        static void Line(VertexHelper m, Vector2 a, Vector2 b, float width, Color color)
        {
            var n = Vector2.Perpendicular((b-a).normalized) * (.5f * width);
            Quad(m, a-n, a+n, b+n, b-n, color);
            Band(m, a, 0, width * .5f, 0, 360, color);
            Band(m, b, 0, width * .5f, 0, 360, color);
        }

        static void Diamond(VertexHelper m, Vector2 p, float radius, Color color) =>
            Quad(m, p + Vector2.up * radius, p + Vector2.right * radius, p - Vector2.up * radius, p - Vector2.right * radius, color);

        static void Band(VertexHelper m, Vector2 p, float inner, float outer, float from, float to, Color color)
        {
            int steps = Mathf.CeilToInt((to - from) / (outer < 12 ? 30f : 3f));
            Vector2 prev = Polar(from, 1);
            for (int i = 1; i <= steps; i++)
            {
                Vector2 next = Polar(Mathf.Lerp(from, to, (float)i / steps), 1);
                Quad(m, p + prev * inner, p + prev * outer, p + next * outer, p + next * inner, color);
                prev = next;
            }
        }

        static void Quad(VertexHelper m, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int index = m.currentVertCount;
            m.AddVert(a, color, Vector2.zero);
            m.AddVert(b, color, Vector2.zero);
            m.AddVert(c, color, Vector2.zero);
            m.AddVert(d, color, Vector2.zero);
            m.AddTriangle(index, index+1, index+2);
            m.AddTriangle(index, index+2, index+3);
        }
    }
}
