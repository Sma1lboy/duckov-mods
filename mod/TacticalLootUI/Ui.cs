using System;
using System.Reflection;
using ItemStatsSystem;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>绘制小工具、配色和文案。</summary>
    internal static class Ui
    {
        public static readonly Color Green = Hex(0x1FE08F), Amber = Hex(0xF0A13A), Text = Hex(0xDBE5E5), Dim = Hex(0x8FA1A4);
        public static readonly Color Line = new Color(0.63f, 0.76f, 0.78f, 0.2f), Panel = new Color(0.024f, 0.047f, 0.059f, 0.66f);
        private static readonly Color[] Rarity = { Hex(0x94A3A5), Hex(0x4AB070), Hex(0x3E84D6), Hex(0x8E5CD6), Hex(0xE29E34), Hex(0xE8623E), Hex(0xE83A3A) };
        public static TMP_FontAsset Font;

        private static Color Hex(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        public static Color Alpha(Color c, float a) { c.a = a; return c; }
        public static Color OfRarity(int r) => Rarity[Mathf.Clamp(r, 0, 6)];

        private static bool Zh => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional;
        public static string L(string zh, string en) => Zh ? zh : en;

        // ---- 稀有度：优先用「稀有度与搜索音效」的分级，和它的搜索时长、音效保持一致 ----
        private static bool looked;
        private static MethodInfo external;

        public static int RarityOf(Item item)
        {
            if (item == null) return 0;
            if (!looked)
            {
                looked = true;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "ItemLevelAndSearchSoundMod")
                        external = a.GetType("ItemLevelAndSearchSoundMod.Util")?.GetMethod("GetItemValueLevel", new[] { typeof(Item) });
            }
            if (external != null)
                try { return Convert.ToInt32(external.Invoke(null, new object[] { item })); }
                catch { external = null; }
            int v = item.Value / 2, r = v >= 10000 ? 6 : v >= 5000 ? 5 : v >= 2500 ? 4 : v >= 1200 ? 3 : v >= 600 ? 2 : v >= 200 ? 1 : 0;
            return Mathf.Max(r, Mathf.Clamp((int)item.DisplayQuality - 1, 0, 6));
        }

        // ---- 贴图：全部运行时生成 ----
        private static Sprite down, stripes, ring, radial, edge;
        public const int R = 10;
        /// <summary>圆角方块的覆盖率；ring 大于 0 时只留描边。</summary>
        private static float Corner(int x, int y, int n, float rad, float ring)
        {
            float px = Mathf.Max(rad - x - 0.5f, x + 0.5f - (n - rad), 0), py = Mathf.Max(rad - y - 0.5f, y + 0.5f - (n - rad), 0), d = rad - Mathf.Sqrt(px * px + py * py);
            if (px <= 0 || py <= 0) d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y)) + 0.5f; d = Mathf.Min(d, rad); float a = Mathf.Clamp01(d + 0.5f); return ring > 0 ? a * Mathf.Clamp01(ring + 0.5f - d) : a;
        }
        private static readonly System.Collections.Generic.Dictionary<int, Sprite> rounds = new System.Collections.Generic.Dictionary<int, Sprite>(), rims = new System.Collections.Generic.Dictionary<int, Sprite>();
        public static Sprite Round(int r) => rounds.TryGetValue(r, out var s) && s != null ? s : rounds[r] = Make(r * 2 + 8, r * 2 + 8, (x, y) => Corner(x, y, r * 2 + 8, r, 0), border: r + 2);
        private static Sprite Rim(int r) => rims.TryGetValue(r, out var s) && s != null ? s : rims[r] = Make(r * 2 + 8, r * 2 + 8, (x, y) => Corner(x, y, r * 2 + 8, r, 1.5f), border: r + 2);
        public static Image Rounded(this Image i, int r = R) { i.sprite = Round(r); i.type = Image.Type.Sliced; return i; }

        /// <summary>毛玻璃：沿用游戏自带的材质，模糊的是后面的游戏画面。找不到材质时退成半透明圆角。</summary>
        public static Material GlassMat;
        public static Image Glass(string name, Transform parent, float solid = 0.62f, int r = 16)
        {
            Image i; var tone = new Color(0.05f, 0.1f, 0.12f, 1);
            if (GlassMat != null) { var t = Node(name, parent).gameObject.AddComponent<LeTai.Asset.TranslucentImage.TranslucentImage>(); t.material = GlassMat; t.spriteBlending = solid; t.color = tone; i = t; }
            else { i = Img(name, parent, Alpha(tone, 0.8f)); }
            i.raycastTarget = false; i.Rounded(r); Outline(i.transform, new Color(0.85f, 0.95f, 0.97f, 0.2f), r: r); return i;
        }
        public static Sprite Down => down ??= Make(R * 2 + 44, R * 2 + 44, (x, y) => Corner(x, y, R * 2 + 44, R, 0) * Mathf.Lerp(1f, 0.28f, y / (R * 2 + 43f)), border: R + 2);
        /// <summary>圆角卡片用的下半截渐暗，底边圆角跟卡片一致。</summary>
        private static readonly System.Collections.Generic.Dictionary<int, Sprite> fades = new System.Collections.Generic.Dictionary<int, Sprite>(); public static Sprite Fade(int r) { if (!fades.TryGetValue(r, out var s) || s == null) { int n = 160; fades[r] = s = Make(n, n, (x, y) => Corner(x, y, n, r, 0) * Mathf.Pow(Mathf.Clamp01(1 - y / (n * 0.72f)), 1.2f)); s = fades[r] = Sprite.Create(s.texture, s.rect, s.pivot / n, 100, 0, SpriteMeshType.FullRect, new Vector4(r + 2, 0, r + 2, 0)); s.hideFlags = HideFlags.HideAndDontSave; } return s; }
        /// <summary>自己画的骷髅：头盖骨、下颌，挖掉眼窝、鼻孔和牙缝。</summary>
        private static Sprite skull;
        public static Sprite Skull => skull ??= Make(128, 128, (x, y) =>
        {
            float X = (x - 63.5f) / 64f, Y = (y - 63.5f) / 64f, soft = 26f, ax = Mathf.Abs(X);
            float El(float cx, float cy, float rx, float ry) => (1 - Mathf.Sqrt((ax - cx) * (ax - cx) / (rx * rx) + (Y - cy) * (Y - cy) / (ry * ry))) * Mathf.Min(rx, ry);
            float Box(float cy, float hx, float hy, float r) { float qx = Mathf.Max(ax - hx + r, 0), qy = Mathf.Max(Mathf.Abs(Y - cy) - hy + r, 0); return r - Mathf.Sqrt(qx * qx + qy * qy); }
            float bone = Mathf.Max(El(0, 0.2f, 0.78f, 0.7f), Mathf.Max(Box(-0.36f, 0.56f, 0.26f, 0.16f), Box(-0.66f, 0.4f, 0.24f, 0.12f)));
            float hole = Mathf.Max(El(0.34f, 0.06f, 0.225f, 0.24f), Y < -0.12f && Y > -0.36f ? (0.13f * (-0.12f - Y) / 0.24f - ax) : -1);
            if (Y < -0.56f) hole = Mathf.Max(hole, 0.028f - Mathf.Min(ax, Mathf.Abs(ax - 0.2f)));
            return Mathf.Clamp01(bone * soft + 0.5f) * Mathf.Clamp01(0.5f - hole * soft);
        });
        /// <summary>搜索用的圆圈，配合 Image 的环形填充。</summary>
        private static Sprite hoop; public static Sprite Hoop => hoop ??= Make(128, 128, (x, y) => 7.5f - Mathf.Abs(new Vector2(x - 63.5f, y - 63.5f).magnitude - 54f));
        /// <summary>四角和边上暗，中间全透明。</summary>
        private static Sprite vignette, arc, rays, halo; public static Sprite Vignette => vignette ??= Make(128, 128, (x, y) => { float X = Mathf.Abs(x - 63.5f) / 64f, Y = Mathf.Abs(y - 63.5f) / 64f, d = Mathf.Pow(Mathf.Pow(X, 3) + Mathf.Pow(Y, 3), 1 / 3f); return Mathf.Pow(Mathf.Clamp01((d - 0.84f) / 0.34f), 1.8f); });
        /// <summary>挨打方向：正上方一段弧，里沿利落，外面散开，两头渐隐。</summary>
        public static Sprite Arc => arc ??= Make(320, 320, (x, y) => { float X = x - 159.5f, Y = y - 159.5f, d = Mathf.Sqrt(X * X + Y * Y), a = Mathf.Abs(Mathf.Atan2(X, Y)) * Mathf.Rad2Deg; if (a > 34) return 0; float side = Mathf.Pow(Mathf.Cos(a / 34 * Mathf.PI / 2), 1.3f), w = 5.5f * side + 0.6f, core = Mathf.Clamp01(w - Mathf.Abs(d - 108)), glow = d > 108 ? Mathf.Exp(-(d - 108) / 11) * 0.42f : Mathf.Exp(-(108 - d) / 3f) * 0.3f; return Mathf.Max(core, glow * side) * Mathf.Clamp01(side * 3); });
        /// <summary>从中心散开的光芒，长短不一。</summary>
        public static Sprite Rays => rays ??= Make(256, 256, (x, y) => { float X = (x - 127.5f) / 128f, Y = (y - 127.5f) / 128f, d = Mathf.Sqrt(X * X + Y * Y), a = Mathf.Atan2(Y, X); float beam = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * 9 + 0.7f), 6) * (0.62f + 0.38f * Mathf.Sin(a * 4 + 1.9f)) + 0.5f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(a * 14 + 2.4f), 9); return beam * Mathf.Pow(Mathf.Clamp01(1 - d), 1.5f) * Mathf.Clamp01(d * 5); });
        /// <summary>从圆角格子四边漏出来的光：贴边最亮，往外很快散掉，深浅不匀，像缝里透出来的。格子占正中 1/3.2。</summary>
        private static Sprite leak; public static Sprite Leak => leak ??= Make(256, 256, (x, y) =>
        {
            float X = x - 127.5f, Y = y - 127.5f, h = 40, r = 7, qx = Mathf.Max(Mathf.Abs(X) - h + r, 0), qy = Mathf.Max(Mathf.Abs(Y) - h + r, 0), d = Mathf.Max(0, Mathf.Sqrt(qx * qx + qy * qy) - r), a = Mathf.Atan2(Y, X);
            float uneven = 0.78f + 0.14f * Mathf.Sin(a * 5 + 0.8f) + 0.08f * Mathf.Sin(a * 11 + 2.1f), edge = Mathf.SmoothStep(0, 1, (127 - Mathf.Max(Mathf.Abs(X), Mathf.Abs(Y))) / 40f); return (0.62f * Mathf.Exp(-d / 7f) + 0.38f * Mathf.Exp(-d / 26f) * uneven) * edge;
        });
        /// <summary>往外扩的一圈光。</summary>
        public static Sprite Halo => halo ??= Make(256, 256, (x, y) => { float d = new Vector2(x - 127.5f, y - 127.5f).magnitude / 127.5f; return d > 0.93f ? Mathf.Clamp01(1 - (d - 0.93f) / 0.03f) : Mathf.Max(Mathf.Exp(-(0.93f - d) / 0.018f), 0.3f * Mathf.Exp(-(0.93f - d) / 0.09f)); });
        public static Sprite Edge => edge ??= Make(64, 1, (x, y) => 1f - x / 63f);
        public static Sprite Radial => radial ??= Make(128, 128, (x, y) => Mathf.Pow(Mathf.SmoothStep(0, 1, Mathf.Clamp01(1f - new Vector2(x - 63.5f, y - 63.5f).magnitude / 63.5f)), 1.5f));
        public static Sprite Stripes => stripes ??= Make(32, 32, (x, y) => (x + y) % 16 < 7 ? 1f : 0f, TextureWrapMode.Repeat);
        public static Sprite Ring => ring ??= Make(512, 128, (x, y) =>
        {
            var p = new Vector2((x - 255.5f) / 255f, (y - 63.5f) / 63f); float d = p.magnitude, a = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
            float line = Mathf.Clamp01(1f - Mathf.Abs(d - 0.86f) / 0.012f) * 0.8f;
            float tick = d > 0.9f && d < 0.97f && Mathf.Repeat(a, 6f) < 0.9f ? 0.7f : 0f;
            return Mathf.Max(line, tick, d < 0.86f ? 0.16f * (1f - d) : 0f);
        });

        private static Sprite Make(int w, int h, Func<int, int, float> alpha, TextureWrapMode wrap = TextureWrapMode.Clamp, int border = 0)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = wrap, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha(x, y))));
            t.SetPixels32(px); t.Apply();
            var s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, Vector4.one * border);
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }

        // ---- 节点 ----
        public static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject("TL_" + name, typeof(RectTransform)); go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            return r;
        }
        public static RectTransform Fill(this RectTransform r, float l = 0, float t = 0, float rt = 0, float b = 0)
        { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rt, -t); return r; }
        /// <summary>左上角为原点。</summary>
        public static RectTransform At(this RectTransform r, float x, float y, float w, float h)
        { r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); return r; }
        public static Image Img(string name, Transform parent, Color c, Sprite s = null)
        { var i = Node(name, parent).gameObject.AddComponent<Image>(); i.color = c; i.sprite = s; if (s != null && s.border != Vector4.zero) i.type = Image.Type.Sliced; i.raycastTarget = false; return i; }
        public static TextMeshProUGUI Label(string name, Transform parent, string text, float size, Color c, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
        {
            var t = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (Font != null) t.font = Font;
            t.text = text; t.fontSize = size; t.color = c; t.alignment = align; t.raycastTarget = false; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }
        public static void Outline(Transform parent, Color c, int r = R) => Img("line", parent, c, Rim(r)).rectTransform.Fill();
        /// <summary>关掉一个原版图形，保留节点本身。</summary>
        public static void Mute(Component c)
        {
            if (c == null) return;
            foreach (var g in c.GetComponents<Behaviour>()) if (g is Graphic || g is LeTai.TrueShadow.TrueShadow) g.enabled = false;
        }
        public static T Field<T>(object o, string name) where T : class =>
            o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(o) as T ?? throw new MissingFieldException(o.GetType().Name, name);
    }
}
