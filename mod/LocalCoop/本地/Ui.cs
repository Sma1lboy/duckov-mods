using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using LeTai.Asset.TranslucentImage;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>配色、文案和绘制小工具，风格和「战术界面」一致。</summary>
    internal static class Ui
    {
        public static readonly Color Green = Hex(0x1FE08F), Amber = Hex(0xF0A13A), Red = Hex(0xFF5C4D), Text = Hex(0xDBE5E5), Dim = Hex(0x8FA1A4);
        public static readonly Color Line = new Color(0.63f, 0.76f, 0.78f, 0.24f), Dark = new Color(0.024f, 0.05f, 0.06f, 0.88f), Ink = new Color(0.02f, 0.09f, 0.07f);
        public static readonly Color[] PlayerColor = { Hex(0x1FE08F), Hex(0x4FA8FF), Hex(0xFFB03A), Hex(0xE86BD0) };
        private static readonly Color[] Rarity = { Hex(0x94A3A5), Hex(0x4AB070), Hex(0x3E84D6), Hex(0x8E5CD6), Hex(0xE29E34), Hex(0xE8623E), Hex(0xE83A3A) };
        private static TMP_FontAsset font;
        public static TMP_FontAsset Font { get { if (font == null) { var all = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>(); font = all.FirstOrDefault(t => t.font != null && t.font.name.Contains("Resource"))?.font ?? all.FirstOrDefault(t => t.font != null)?.font; } return font; } }

        private static Color Hex(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        public static Color Alpha(Color c, float a) { c.a = a; return c; }
        public static bool Zh => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional;
        public static string L(string zh, string en) => Zh ? zh : en;
        public static Color Tier(Item i)
        {
            if (i == null) return Dim; int v = i.Value / 2, r = v >= 10000 ? 6 : v >= 5000 ? 5 : v >= 2500 ? 4 : v >= 1200 ? 3 : v >= 600 ? 2 : v >= 200 ? 1 : 0;
            return Rarity[Mathf.Max(r, Mathf.Clamp((int)i.DisplayQuality - 1, 0, 6))];
        }

        private static Sprite ring, disc, edge;
        /// <summary>细圆环，用于准星和脚下标记。</summary>
        public static Sprite Ring => ring != null ? ring : ring = Make(128, 128, (x, y) => { float d = new Vector2(x - 63.5f, y - 63.5f).magnitude; return Mathf.Clamp01(1.5f - Mathf.Abs(d - 56f) / 3f); });
        /// <summary>搜索用的圆圈，配合环形填充。</summary>
        private static Sprite hoop; public static Sprite Hoop => hoop != null ? hoop : hoop = Make(128, 128, (x, y) => 7.5f - Mathf.Abs(new Vector2(x - 63.5f, y - 63.5f).magnitude - 54f));
        public static Sprite Disc => disc != null ? disc : disc = Make(64, 64, (x, y) => Mathf.Clamp01(31f - new Vector2(x - 31.5f, y - 31.5f).magnitude));
        public static Sprite Edge => edge != null ? edge : edge = Make(64, 1, (x, y) => 1f - x / 63f);
        // ---- 圆角和毛玻璃，和「战术界面」同一套 ----
        public const int R = 10;
        private static float Corner(int x, int y, int n, float rad, float ring)
        {
            float px = Mathf.Max(rad - x - 0.5f, x + 0.5f - (n - rad), 0), py = Mathf.Max(rad - y - 0.5f, y + 0.5f - (n - rad), 0), d = rad - Mathf.Sqrt(px * px + py * py);
            if (px <= 0 || py <= 0) d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y)) + 0.5f; d = Mathf.Min(d, rad); float a = Mathf.Clamp01(d + 0.5f); return ring > 0 ? a * Mathf.Clamp01(ring + 0.5f - d) : a;
        }
        private static readonly Dictionary<int, Sprite> rounds = new Dictionary<int, Sprite>(), rims = new Dictionary<int, Sprite>(); private static Sprite down;
        public static Sprite Round(int r) => rounds.TryGetValue(r, out var s) && s != null ? s : rounds[r] = Make(r * 2 + 8, r * 2 + 8, (x, y) => Corner(x, y, r * 2 + 8, r, 0), r + 2);
        private static Sprite Rim(int r) => rims.TryGetValue(r, out var s) && s != null ? s : rims[r] = Make(r * 2 + 8, r * 2 + 8, (x, y) => Corner(x, y, r * 2 + 8, r, 1.5f), r + 2);
        public static Sprite Down => down != null ? down : down = Make(R * 2 + 44, R * 2 + 44, (x, y) => Corner(x, y, R * 2 + 44, R, 0) * Mathf.Lerp(1f, 0.28f, y / (R * 2 + 43f)), R + 2);
        public static Image Rounded(this Image i, int r = R) { i.sprite = Round(r); i.type = Image.Type.Sliced; return i; }
        /// <summary>细描边，圆角。</summary>
        public static void Outline(Transform parent, Color c, int r = R) { var i = Img("line", parent, c, Rim(r)); i.type = Image.Type.Sliced; i.rectTransform.Fill(); }

        /// <summary>自己画的骷髅：头盖骨、下颌，挖掉眼窝、鼻孔和牙缝。</summary>
        private static Sprite skull;
        public static Sprite Skull => skull != null ? skull : skull = Make(128, 128, (x, y) =>
        {
            float X = (x - 63.5f) / 64f, Y = (y - 63.5f) / 64f, soft = 26f, ax = Mathf.Abs(X);
            float El(float cx, float cy, float rx, float ry) => (1 - Mathf.Sqrt((ax - cx) * (ax - cx) / (rx * rx) + (Y - cy) * (Y - cy) / (ry * ry))) * Mathf.Min(rx, ry);
            float Box(float cy, float hx, float hy, float r) { float qx = Mathf.Max(ax - hx + r, 0), qy = Mathf.Max(Mathf.Abs(Y - cy) - hy + r, 0); return r - Mathf.Sqrt(qx * qx + qy * qy); }
            float bone = Mathf.Max(El(0, 0.2f, 0.78f, 0.7f), Mathf.Max(Box(-0.36f, 0.56f, 0.26f, 0.16f), Box(-0.66f, 0.4f, 0.24f, 0.12f)));
            float hole = Mathf.Max(El(0.34f, 0.06f, 0.225f, 0.24f), Y < -0.12f && Y > -0.36f ? (0.13f * (-0.12f - Y) / 0.24f - ax) : -1);
            if (Y < -0.56f) hole = Mathf.Max(hole, 0.028f - Mathf.Min(ax, Mathf.Abs(ax - 0.2f)));
            return Mathf.Clamp01(bone * soft + 0.5f) * Mathf.Clamp01(0.5f - hole * soft);
        });
        private static Sprite radial; public static Sprite Radial => radial != null ? radial : radial = Make(128, 128, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - new Vector2(x - 63.5f, y - 63.5f).magnitude / 63.5f), 1.6f));

        private static Material glass;
        /// <summary>游戏自带的毛玻璃材质。模糊图写在材质里，所以每个画面要用自己的一份。</summary>
        public static Material GlassMat { get { if (glass == null) glass = Resources.FindObjectsOfTypeAll<TranslucentImage>().Select(t => t.material).FirstOrDefault(m => m != null && m.shader != null && m.shader.name == "UI/TranslucentImage"); return glass; } }
        /// <summary>毛玻璃底板。没有材质或模糊源时退成半透明圆角。</summary>
        public static Image Glass(string name, Transform parent, Frost pane, float solid = 0.62f, int r = 16)
        {
            Image i; var tone = new Color(0.05f, 0.1f, 0.12f, 1);
            if (pane != null && pane.Mat != null && pane.Source != null) { var t = Node(name, parent).gameObject.AddComponent<TranslucentImage>(); t.source = pane.Source; t.material = pane.Mat; t.spriteBlending = solid; t.color = tone; i = t; } else i = Img(name, parent, Alpha(tone, 0.82f));
            i.raycastTarget = false; if (r > 0) { i.Rounded(r); Outline(i.transform, new Color(0.85f, 0.95f, 0.97f, 0.2f), r); } return i;
        }
        /// <summary>一个画面的模糊源和材质副本。</summary>
        public class Frost
        {
            public TranslucentImageSource Source; public Material Mat;
            public static Frost Of(Camera cam) { var s = cam != null ? cam.GetComponent<TranslucentImageSource>() : null; return s == null || GlassMat == null ? null : new Frost { Source = s, Mat = new Material(GlassMat) { hideFlags = HideFlags.HideAndDontSave } }; }
            public void Drop() { if (Mat != null) UnityEngine.Object.Destroy(Mat); Mat = null; }
        }

        internal static Sprite Make(int w, int h, Func<int, int, float> alpha, int border = 0)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha(x, y))));
            t.SetPixels32(px); t.Apply(); var s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * border); s.hideFlags = HideFlags.HideAndDontSave; return s;
        }

        /// <summary>独立的全屏画布，按 2560x1440 设计。</summary>
        public static Canvas Canvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject("LC_" + name, typeof(RectTransform)); go.transform.SetParent(parent, false); go.layer = 5; var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order;
            var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(2560, 1440); s.matchWidthOrHeight = 0.5f; return c;
        }
        public static RectTransform Node(string name, Transform parent) { var go = new GameObject("LC_" + name, typeof(RectTransform)) { layer = 5 }; var r = (RectTransform)go.transform; r.SetParent(parent, false); return r; }
        public static RectTransform Fill(this RectTransform r, float l = 0, float t = 0, float rt = 0, float b = 0) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rt, -t); return r; }
        /// <summary>左上角为原点。</summary>
        public static RectTransform At(this RectTransform r, float x, float y, float w, float h) => r.Pin(0, 1, x, -y, w, h);
        /// <summary>钉在父节点的某个角或边上，锚点同时是自身的轴心。</summary>
        public static RectTransform Pin(this RectTransform r, float ax, float ay, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(ax, ay); r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); return r; }
        public static Image Img(string name, Transform parent, Color c, Sprite s = null) { var i = Node(name, parent).gameObject.AddComponent<Image>(); i.color = c; i.sprite = s; if (s != null && s.border != Vector4.zero) i.type = Image.Type.Sliced; i.raycastTarget = false; return i; }
        public static TextMeshProUGUI Label(string name, Transform parent, string text, float size, Color c, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, bool bold = false)
        {
            var t = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>(); if (Font != null) t.font = Font;
            t.text = text; t.fontSize = size; t.color = c; t.alignment = align; t.raycastTarget = false; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow; if (bold) t.fontStyle = FontStyles.Bold; return t;
        }
        /// <summary>四条直边，只用于受伤闪红。</summary>
        public static Image[] Edges(Transform parent, Color c, float w)
        {
            var all = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                all[i] = Img("line" + i, parent, c); var r = all[i].rectTransform; bool h = i < 2; float e = i % 2;
                r.anchorMin = h ? new Vector2(0, e) : new Vector2(e, 0); r.anchorMax = h ? new Vector2(1, e) : new Vector2(e, 1); r.pivot = h ? new Vector2(0.5f, e) : new Vector2(e, 0.5f); r.anchoredPosition = Vector2.zero; r.sizeDelta = h ? new Vector2(0, w) : new Vector2(w, 0);
            }
            return all;
        }
        public static void Set(this TextMeshProUGUI t, string s) { if (t.text != s) t.text = s; }
        public static void Show(this Component c, bool on) { if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on); }
    }
}
