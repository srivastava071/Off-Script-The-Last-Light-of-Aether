using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace OffScript.UI
{
    /// <summary>
    /// The game's UI look, built in code (uGUI): fonts, colours, rounded panels, buttons, and generated sprites
    /// (circle, ring, arrow, diamond). Every screen uses these so the HUD and menus read as one design.
    /// </summary>
    public static class UIKit
    {
        // ---------------------------------------------------------------- palette
        public static readonly Color Ink = new Color(0.05f, 0.075f, 0.11f, 0.84f);       // panels
        public static readonly Color InkSolid = new Color(0.04f, 0.06f, 0.09f, 0.96f);
        public static readonly Color Line = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color Text = new Color(0.96f, 0.94f, 0.89f);
        public static readonly Color Muted = new Color(0.66f, 0.70f, 0.76f);
        public static readonly Color Gold = new Color(0.98f, 0.79f, 0.43f);              // the lighthouse light
        public static readonly Color Danger = new Color(1f, 0.48f, 0.42f);
        public static readonly Color Good = new Color(0.56f, 0.82f, 0.56f);
        public static readonly Color Water = new Color(0.50f, 0.84f, 1f);

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        // ---------------------------------------------------------------- fonts
        static Font _title, _body;
        /// <summary>Display serif for titles (Resources/Fonts/Title), falling back to Unity's built-in font.</summary>
        public static Font TitleFont => _title != null ? _title : _title = Resources.Load<Font>("Fonts/Title") ?? Builtin;
        /// <summary>Readable sans for HUD and body text (Resources/Fonts/Body).</summary>
        public static Font BodyFont => _body != null ? _body : _body = Resources.Load<Font>("Fonts/Body") ?? Builtin;
        public static Font BodyBold => Resources.Load<Font>("Fonts/BodyBold") ?? BodyFont;
        static Font Builtin => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // ---------------------------------------------------------------- canvases
        public static RectTransform Canvas(Transform parent, string name, int order)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent != null) go.transform.SetParent(parent, false);
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.matchWidthOrHeight = 0.5f;
            return go.GetComponent<RectTransform>();
        }

        public static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Object.DontDestroyOnLoad(go);
        }

        // ---------------------------------------------------------------- elements
        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(Transform parent, string name)
        {
            var rt = Rect(parent, name, Vector2.zero, Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color? color = null, Vector2? pivot = null)
        {
            var rt = Rect(parent, name, anchor, pos, size, pivot);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded;
            img.type = Image.Type.Sliced;
            img.color = color ?? Ink;
            return img;
        }

        public static Image Fill(Transform parent, string name, Color color)
        {
            var img = Stretch(parent, name).gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        public static Image Icon(Transform parent, string name, Sprite sprite, Vector2 size, Color color)
        {
            var rt = Rect(parent, name, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(Transform parent, string text, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box,
            Font font = null, Color? color = null, bool shadow = true)
        {
            var rt = Rect(parent, "Text", anchor, pos, box);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font ?? BodyFont;
            t.fontSize = size;
            t.alignment = align;
            t.color = color ?? Text;
            t.text = text;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.05f;
            if (shadow)
            {
                var s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0, 0, 0, 0.75f);
                s.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return t;
        }

        /// <summary>A rounded button with a label; hover lightens it, the click plays the UI sound.</summary>
        public static Button Button(Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size, System.Action onClick,
            int fontSize = 26, Color? tint = null)
        {
            var img = Panel(parent, "Button " + label, anchor, pos, size, Color.white);
            var b = img.gameObject.AddComponent<Button>();
            var baseC = tint ?? new Color(0.13f, 0.17f, 0.23f, 0.92f);
            var cb = b.colors;
            cb.normalColor = baseC;
            cb.highlightedColor = Color.Lerp(baseC, Gold, 0.35f);
            cb.selectedColor = Color.Lerp(baseC, Gold, 0.35f);
            cb.pressedColor = Color.Lerp(baseC, Gold, 0.6f);
            cb.disabledColor = new Color(baseC.r, baseC.g, baseC.b, 0.35f);
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            var t = Label(img.transform, label, fontSize, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(24, 8));
            t.name = "Label";
            b.onClick.AddListener(() => { OffScript.Audio.AudioBus.Ui("click"); onClick?.Invoke(); });
            return b;
        }

        public static void SetLabel(Button b, string text) => b.transform.Find("Label").GetComponent<Text>().text = text;

        /// <summary>A key cap ("E", "Tab") drawn inline in rich text.</summary>
        public static string Key(string k) => $"<color=#{Hex(Gold)}><b>[{k}]</b></color>";

        // ---------------------------------------------------------------- generated sprites
        static Sprite _rounded, _circle, _ring, _arrow, _diamond, _soft;

        /// <summary>9-sliced rounded rectangle (radius 14 px).</summary>
        public static Sprite Rounded => _rounded != null ? _rounded : _rounded = Make(64, 64, (x, y) =>
        {
            const float r = 14f;
            float dx = Mathf.Max(0, Mathf.Max(r - x, x - (63 - r))), dy = Mathf.Max(0, Mathf.Max(r - y, y - (63 - r)));
            return Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
        }, new Vector4(18, 18, 18, 18));

        public static Sprite Circle => _circle != null ? _circle : _circle = Make(128, 128, (x, y) =>
            Mathf.Clamp01(63.5f - Vector2.Distance(new Vector2(x, y), new Vector2(63.5f, 63.5f)) + 0.5f));

        public static Sprite Ring => _ring != null ? _ring : _ring = Make(256, 256, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(127.5f, 127.5f));
            return Mathf.Clamp01(127f - d + 0.5f) * Mathf.Clamp01(d - 119f + 0.5f);
        });

        /// <summary>Arrow pointing up (the map's "you are here").</summary>
        public static Sprite Arrow => _arrow != null ? _arrow : _arrow = Make(64, 64, (x, y) =>
        {
            var p = new Vector2(x, y);
            Vector2 a = new Vector2(32, 60), b = new Vector2(8, 6), c = new Vector2(32, 18), d = new Vector2(56, 6);
            bool inside = InTri(p, a, b, c) || InTri(p, a, c, d);
            return inside ? 1f : 0f;
        });

        public static Sprite Diamond => _diamond != null ? _diamond : _diamond = Make(64, 64, (x, y) =>
            Mathf.Clamp01(30f - (Mathf.Abs(x - 31.5f) + Mathf.Abs(y - 31.5f)) + 0.5f));

        /// <summary>Soft round glow (vignettes, shadows behind text).</summary>
        public static Sprite Soft => _soft != null ? _soft : _soft = Make(128, 128, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(63.5f, 63.5f)) / 63.5f;
            return Mathf.Clamp01(1 - d) * Mathf.Clamp01(1 - d);
        });

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float s1 = Cross(b - a, p - a), s2 = Cross(c - b, p - b), s3 = Cross(a - c, p - c);
            return (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
        }
        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static Sprite Make(int w, int h, System.Func<int, int, float> alpha, Vector4 border = default)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(x, y)) * 255));
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        }

        // ---------------------------------------------------------------- fading
        /// <summary>Fades a CanvasGroup toward a target (unscaled time, so it works while paused).</summary>
        public static void FadeTo(CanvasGroup g, float target, float speed = 4f)
        {
            if (g == null) return;
            g.alpha = Mathf.MoveTowards(g.alpha, target, Time.unscaledDeltaTime * speed);
        }
    }
}
