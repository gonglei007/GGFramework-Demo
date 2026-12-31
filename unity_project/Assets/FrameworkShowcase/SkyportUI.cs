using System;
using System.Collections.Generic;
using UnityEngine;

namespace GGFramework.Demo
{
    // Scene-owned IMGUI theme. The painting is shared by Resources, only the small
    // runtime style textures and dynamic fonts belong to this scene.
    internal sealed class SkyportUI : IDisposable
    {
        internal static readonly Color Ink = new Color32(8, 27, 42, 255);
        internal static readonly Color Gold = new Color32(255, 216, 142, 255);
        internal static readonly Color Paper = new Color32(255, 248, 227, 255);
        internal static readonly Color Mist = new Color32(189, 218, 225, 255);
        internal static readonly Color Mint = new Color32(111, 239, 215, 255);
        private readonly Dictionary<(int, TextAnchor, bool), GUIStyle> labels = new();
        private readonly List<Texture2D> generated = new();
        // Load independently of IMGUI layout/repaint. A late completion only holds
        // this resource holder, never a scene component or a disposed GUI theme.
        internal sealed class Backdrops
        {
            private Texture2D harbor, training;
            private bool requestedTraining;

            internal Backdrops()
            {
                var request = Resources.LoadAsync<Texture2D>("FrameworkShowcase/SkyHarbor");
                request.completed += _ => harbor = request.asset as Texture2D;
            }

            internal void RequestTraining()
            {
                if (requestedTraining) return;
                requestedTraining = true;
                var request = Resources.LoadAsync<Texture2D>("FrameworkShowcase/TrainingDeck");
                request.completed += _ => training = request.asset as Texture2D;
            }

            internal Texture2D Current(bool deck) => deck ? training : harbor;
        }

        private readonly Backdrops backdrops;
        private readonly Texture2D shade, edge;
        private readonly Font font, display;
        internal readonly GUIStyle Button;
        internal float W, H;
        internal bool Tall => W < 950;
        private Matrix4x4 previous;
        private Rect painting;

        internal SkyportUI(Backdrops backdrops)
        {
            this.backdrops = backdrops;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Arial" }, 20);
            display = Font.CreateDynamicFontFromOSFont(new[] { "SimSun", "Songti SC", "Noto Serif CJK SC", "Microsoft YaHei", "Arial" }, 74);
            shade = Strip(128, 1, i => Alpha(Ink, .89f * (1 - Mathf.SmoothStep(0, 1, i * 1.65f))));
            edge = Strip(1, 128, i => Alpha(Ink, Mathf.Max(.88f * Mathf.Pow(1 - i, 6), .74f * Mathf.Pow(i, 12))));
            Button = new GUIStyle(GUI.skin.button)
            {
                font = font, fontSize = 16, wordWrap = true, padding = new RectOffset(13, 13, 10, 10),
                margin = new RectOffset(4, 4, 4, 4), border = new RectOffset(),
                normal = State(new Color32(33, 69, 86, 255), Paper),
                hover = State(new Color32(46, 100, 111, 255), Color.white),
                active = State(Gold, Ink)
            };
            Button.onNormal = Button.active;
            Button.onHover = Button.active;
            Button.onActive = Button.active;
        }

        private GUIStyleState State(Color bg, Color fg) =>
            new GUIStyleState { background = Strip(1, 1, _ => bg), textColor = fg };

        private Texture2D Strip(int w, int h, Func<float, Color> pixel)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < w * h; i++)
                t.SetPixel(i % w, i / w, pixel(i / (float)Mathf.Max(1, w * h - 1)));
            t.Apply(false, true);
            generated.Add(t);
            return t;
        }

        public void Dispose()
        {
            foreach (var t in generated) UnityEngine.Object.Destroy(t);
            UnityEngine.Object.Destroy(font);
            UnityEngine.Object.Destroy(display);
        }

        internal static Color Alpha(Color c, float a) { c.a = a; return c; }

        internal void Begin(bool scene, bool deck = false)
        {
            previous = GUI.matrix;
            float scale = Mathf.Max(.01f, Mathf.Min(Mathf.Max(Screen.width / 1280f, Screen.height / 930f),
                Screen.height / 690f, Screen.width / 620f));
            W = Screen.width / scale;
            H = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            var full = new Rect(0, 0, W, H);
            Box(full, Ink);
            if (!scene) return;
            var background = backdrops.Current(deck);
            // Both source paintings are 1672 × 941. Keep map anchors usable
            // against the solid backdrop while the first request is in flight.
            float aspect = background ? (float)background.width / background.height : 1672f / 941f;
            float h = Mathf.Max(H, W / aspect), w = h * aspect;
            float x = deck && Tall ? W * .5f - w * .725f : (W - w) * .69f;
            float y = deck && Tall ? (H-340) * .53f - h * .46f : (H - h) * .36f;
            painting = new Rect(x, y, w, h);
            if (!background) return;
            GUI.DrawTexture(painting, background);
            GUI.DrawTexture(full, shade);
            GUI.DrawTexture(full, edge);
        }

        internal void End() => GUI.matrix = previous;
        internal float PaintingHeight => painting.height;
        internal Vector2 Point(float x, float y) => new Vector2(painting.x + x * painting.width, painting.y + y * painting.height);

        internal GUIStyle Label(int size, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false)
        {
            var key = (size, anchor, bold);
            if (!labels.TryGetValue(key, out var label))
            {
                label = new GUIStyle(GUI.skin.label)
                {
                    font = size >= 54 ? display : font, fontSize = size, alignment = anchor,
                    fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                    richText = false, wordWrap = false, clipping = TextClipping.Clip,
                    padding = new RectOffset(), margin = new RectOffset()
                };
                labels.Add(key, label);
            }
            return label;
        }

        internal void Text(Rect r, string value, int size, Color color, bool center = false, bool bold = false)
        {
            var style = Label(size, center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, bold);
            style.normal.textColor = color;
            GUI.Label(r, value, style);
        }

        internal static void Box(Rect r, Color color, float radius = 0)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        internal static void Line(Vector2 from, Vector2 to, Color color, float width = 1.5f)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.matrix;
            Vector2 v = to - from;
            // Rotate in design coordinates before the display scale. RotateAroundPivot
            // uses a screen-space pivot and would scatter strokes at non-unit scales.
            var rotation = Quaternion.Euler(0, 0, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
            GUI.matrix = old * Matrix4x4.TRS(from, rotation, Vector3.one);
            try { Box(new Rect(0, -width / 2, v.magnitude, width), color); }
            finally { GUI.matrix = old; }
        }

        internal static void Compass(Vector2 p, float r, Color color)
        {
            GUI.DrawTexture(new Rect(p.x-r, p.y-r, r*2, r*2), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, color, 1.5f, r);
            for (int i = 0; i < 4; i++)
            {
                var axis = new Vector2(Mathf.Cos(i * Mathf.PI / 2), Mathf.Sin(i * Mathf.PI / 2));
                var side = new Vector2(-axis.y, axis.x);
                var tip = p + axis * r * 1.32f;
                Line(tip, p + (axis + side) * r * .24f, color, 2);
                Line(tip, p + (axis - side) * r * .24f, color, 2);
            }
            Box(new Rect(p.x - 2, p.y - 2, 4, 4), color, 2);
        }

        internal void Brand()
        {
            Compass(new Vector2(61, 51), 19, Gold);
            Text(new Rect(96, 29, 220, 40), "GGFramework", 23, Paper, false, true);
        }

        internal bool Action(Rect rect, string title, bool primary = false, int size = 18)
        {
            bool over = GUI.enabled && rect.Contains(Event.current.mousePosition);
            var color = primary ? (over ? Paper : Gold) : (over ? new Color32(37, 86, 99, 248) : Alpha(Ink, .85f));
            Box(rect, primary ? Paper : Alpha(Gold, over ? 1 : .48f), 5);
            Box(new Rect(rect.x+1, rect.y+1, rect.width-2, rect.height-2), color, 4);
            if (primary)
            {
                var p = new Vector2(rect.xMax - 27 + (over ? 4 : 0), rect.center.y);
                Line(p - Vector2.right * 22, p, Ink, 2);
                Line(p - new Vector2(8, 7), p, Ink, 2);
                Line(p - new Vector2(8, -7), p, Ink, 2);
            }
            Text(rect, title, size, primary ? Ink : Paper, true, primary);
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        internal static bool Escape()
        {
            if (Event.current.type != EventType.KeyDown || Event.current.keyCode != KeyCode.Escape) return false;
            Event.current.Use();
            return true;
        }
    }
}
