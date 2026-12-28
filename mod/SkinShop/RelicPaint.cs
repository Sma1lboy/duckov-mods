using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkinShop
{
    /// <summary>两把枪的材质。金属按分区各一张小的循环贴图；琥珀是几层叠起来的，光每穿过一层就更深一点。</summary>
    internal class RelicPaint
    {
        private const byte Glass = 9, Smoke = 10, Brass = 11, Edge = 13, PolyEdge = 14, Amber = 16, Foil = 17, Bubble = 18, Mark = 19, Holo = 20, Jewel = 21, Cloud = 22, Lens = 23; /// <summary>枪身上的烟色面是瞄具镜片（只有 653 有），要能看穿，不能像弹匣那样压暗。</summary>
        public static byte Pane(string part, byte z) => part == "body" && z == Smoke ? Lens : z;
        public const byte HoloZ = Holo; public static bool Rich(byte z) => z == Bubble || z == Cloud;      // 优品里没有的
        public static bool IsClear(byte z) => z == Glass || z == Smoke || z == Amber || z == Bubble || z == Holo || z == Cloud;
        public static Vector2 Uv(byte z, Vector3 p, Vector3 n) { if (z == Amber || z == Cloud || z == Glass) return new Vector2((p.z + 0.36f) / 1.16f + p.x * 0.35f, (p.y + 0.13f) / 0.33f + p.x * 0.6f); const float k = 9; float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), w = Mathf.Abs(n.z); return x >= y && x >= w ? new Vector2(p.z, p.y) * k : y >= w ? new Vector2(p.z, p.x + 0.37f) * k : new Vector2(p.x + 0.21f, p.y) * k; }

        /// <summary>一种金属：干净的颜色、旧痕的颜色、旧痕多少、两处各多光滑、拉丝还是斑驳。</summary>
        private struct Ore { public Color A, B; public float Old, Sa, Sb; public bool Brushed; public float Metal, Glow; }
        private static Ore O(Color a, Color b, float old, float sa, float sb, bool brushed = false, float metal = 1, float glow = 0) => new Ore { A = a, B = b, Old = old, Sa = sa, Sb = sb, Brushed = brushed, Metal = metal, Glow = glow };
        private static Color C(int hex) => new Color((hex >> 16 & 255) / 255f, (hex >> 8 & 255) / 255f, (hex & 255) / 255f);
        public class Dye { public string Name; public Color Light, Deep, Film, Steel, Rust, Bare, Brass, Trim, Foil, Mark, Jewel, Body; public float Thread; public string Rim = "holo"; }
        /// <summary>M14「琥珀」：蜜糖、松烟、海蓝珀。</summary>
        public static readonly Dye[] Ambers =
        {
            new Dye { Name = "蜜糖", Light = C(0xFFF0B8), Deep = C(0xFBB348), Film = C(0xFFC25A), Steel = C(0x9A6E34), Rust = C(0x3A2412), Bare = C(0xF2C36A), Brass = C(0xE8B04A), Trim = C(0xC8924A), Foil = C(0xFFD873), Mark = C(0xFFE7A8), Jewel = C(0xD0142C), Body = C(0x8A6230) },
            new Dye { Name = "松烟", Light = C(0xE0C49C), Deep = C(0x8C7050), Film = C(0x9A7448), Steel = C(0x4A403A), Rust = C(0x17110F), Bare = C(0xC9A07A), Brass = C(0xC08A50), Trim = C(0x8E6A48), Foil = C(0xE8B070), Mark = C(0xF0CFA0), Jewel = C(0xFF8A1E), Body = C(0x3C342E), Thread = 0.9f },
            new Dye { Name = "海蓝珀", Light = C(0xB4E6F6), Deep = C(0x4A92CE), Film = C(0x3E9AD8), Steel = C(0xB08A4C), Rust = C(0x33424E), Bare = C(0xFFE0A0), Brass = C(0xF0C060), Trim = C(0xD9B870), Foil = C(0xFFD873), Mark = C(0xFFEFC0), Jewel = C(0x1FD0C0), Body = C(0x8C7444) },
        };
        /// <summary>StG 77「透视」：清水、墨玉、霓虹。</summary>
        public static readonly Dye[] Shells =
        {
            new Dye { Name = "清水", Light = C(0xF4FBFF), Deep = C(0xE4F0F6), Film = C(0xE6EAEC), Steel = C(0x868D95), Rust = C(0x4C5156), Bare = C(0xE4E8EC), Brass = C(0xE9B653), Trim = C(0xB4BAC0), Foil = C(0xFFD873), Mark = C(0xF6FAFF), Jewel = C(0xD0142C), Body = C(0x7C838A), Rim = "holo" },
            new Dye { Name = "墨玉", Light = C(0x9AA3A0), Deep = C(0x4C5452), Film = C(0x39403E), Steel = C(0x8C9296), Rust = C(0x202224), Bare = C(0xE8ECEE), Brass = C(0xD8B26A), Trim = C(0xB4BABE), Foil = C(0xD8DCE0), Mark = C(0xDDE6E2), Jewel = C(0x2FBF8A), Body = C(0x2A2D2F), Rim = "ink" },
            new Dye { Name = "霓虹", Light = C(0xF0F6FF), Deep = C(0xD8E2F2), Film = C(0xD6E2F4), Steel = C(0x9AA2B0), Rust = C(0x4A505E), Bare = C(0xFFFFFF), Brass = C(0xC9CFDA), Trim = C(0xE4E8F0), Foil = C(0xE8F6FF), Mark = C(0xF6FAFF), Jewel = C(0xFF2FA0), Body = C(0x3A3F4C), Rim = "neon" },
        };

        /// <summary>过场开头还没颜色的样子：灰白料、哑光金属。</summary>
        private static readonly Dye Bare0 = new Dye { Name = "素", Light = C(0xE8E8E8), Deep = C(0xC4C6C8), Film = C(0xC8CCD0), Steel = C(0x6A6E72), Rust = C(0x4A4D50), Bare = C(0x9A9EA2), Brass = C(0x808488), Trim = C(0x8A8E92), Foil = C(0xB0B4B8), Mark = C(0xB0B4B8), Jewel = C(0x808488), Body = C(0x5E6266), Rim = "steel" };
        private static Dye DyeOf(Look l) => l.Seed == -1 ? Bare0 : (l.Line == "amber" ? Ambers : Shells)[Mathf.Clamp(l.Template, 0, 2)]; public static string RimOf(Look l) => DyeOf(l).Rim;
        /// <summary>壳面那层反光带。视角一变就跟着滑。</summary>
        public Material sheen; public bool Amber0 => amber; private readonly bool far; private readonly Material src; private readonly Dye d; private readonly bool amber, fine; private readonly float wear; private readonly string key; private readonly List<UnityEngine.Object> trash; private readonly Dictionary<byte, Material> solid = new Dictionary<byte, Material>(); private readonly Dictionary<byte, (Material, string)[]> clear = new Dictionary<byte, (Material, string)[]>(); private static Shader lit, flat;
        public RelicPaint(Material src, Look l, bool far = false, List<UnityEngine.Object> trash = null) { this.far = far; this.src = src; amber = l.Line == "amber"; d = DyeOf(l); fine = l.Fine; wear = l.Wear; key = KeyOf(l); this.trash = trash ?? new List<UnityEngine.Object>(); if (src == null) return; Shaders(); }
        /// <summary>第一次找着色器可能要等它读进来，单独占一步。</summary>
        public static void Shaders() { if (lit == null) lit = Shader.Find("Universal Render Pipeline/Particles/Lit"); if (flat == null) flat = Shader.Find("Universal Render Pipeline/Particles/Unlit"); }
        public void Drop() { foreach (var t in trash) if (t != null) UnityEngine.Object.Destroy(t); trash.Clear(); }

        // ---- 像素在后台算好存着，主线程只上传；只留最近四件的 ----
        private static string KeyOf(Look l) => l.Line + l.Template + (l.Seed == -1 ? "raw" : "") + l.Fine + Mathf.RoundToInt(l.Wear * 50); private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Color32[]> px = new System.Collections.Concurrent.ConcurrentDictionary<string, Color32[]>(); private static readonly Dictionary<string, System.Threading.Tasks.Task> warm = new Dictionary<string, System.Threading.Tasks.Task>(); private static readonly Queue<string> order = new Queue<string>();
        public static System.Threading.Tasks.Task Warm(Look l)
        {
            var k = KeyOf(l); if (warm.TryGetValue(k, out var t)) return t; order.Enqueue(k); if (order.Count > 4) { var old = order.Dequeue(); warm.Remove(old); foreach (var x in px.Keys) if (x.StartsWith(old + "|")) px.TryRemove(x, out _); }
            return warm[k] = System.Threading.Tasks.Task.Run(() => { var p = new RelicPaint(null, l); foreach (byte z in new byte[] { 0, 1, 2, 5, 6, 11, 13, 14, 17, 19, 20, 21 }) p.Pixels(z); p.ScuffPx(); if (p.amber) { p.FlowPx(); p.WispsPx(); } else p.BandsPx(); });
        }
        private Color32[] Keep(string name, Func<Color32[]> make) => px.GetOrAdd(key + "|" + name, _ => make());

        private Ore Of(byte z)
        {
            float w = wear, dull = fine ? 0 : 0.14f; switch (z)
            {
                case GunModel.Paint: return O(d.Body, d.Rust, 0.18f + 0.4f * w, amber ? 0.62f - dull : 0.36f, amber ? 0.4f : 0.3f, !amber);
                case GunModel.Steel: return amber ? O(d.Steel, d.Rust, 0.5f + 0.35f * w, 0.7f - dull, 0.42f) : O(d.Steel, d.Rust, 0.10f + 0.4f * w, 0.34f, 0.28f);
                case Edge: return O(Color.Lerp(d.Steel, d.Bare, 0.55f + 0.45f * w), d.Steel, 0.3f, 0.84f - dull, 0.6f); case PolyEdge: return O(d.Trim, d.Rust, 0.1f, 0.7f, 0.5f);
                case GunModel.Trim: return O(d.Trim, d.Rust, amber ? 0.28f + 0.3f * w : 0.05f + 0.3f * w, amber ? 0.86f - dull : 0.38f, amber ? 0.5f : 0.3f, true); case Brass: return O(d.Brass, d.Rust, amber ? 0.16f + 0.3f * w : 0.04f + 0.3f * w, 0.88f - dull, 0.55f);
                case GunModel.Dark: return O(new Color(0.05f, 0.045f, 0.04f), new Color(0.02f, 0.02f, 0.02f), 0.3f, 0.5f, 0.3f, false, 0.2f); case Foil: return O(Color.Lerp(d.Foil, Color.white, 0.25f), d.Foil, 0.12f, 0.9f, 0.8f, false, 1, 0.30f); case Mark: return O(d.Mark, d.Mark, 0, 0.5f, 0.5f, false, 0, 0.28f); case Holo: return O(Color.white, Color.white, 0, fine ? 0.94f : 0.7f, 0.9f); case Jewel: return O(d.Jewel, d.Jewel * 0.5f, 0.2f, 0.95f, 0.9f, false, 0.2f, 0.35f); default: return O(d.Steel, d.Rust, 0.2f, 0.6f, 0.4f);
            }
        }
        private static bool Plain(byte z) => z == Holo || z == Foil || z == Mark || z == Jewel;
        private (Color32[], Color32[]) Pixels(byte z)
        {
            Color32[] g0 = null; var c0 = Keep("c" + z, () =>
            {
                var o = Of(z); bool plain = Plain(z); int s = plain ? 32 : 256; var c = new Color32[s * s]; var g = new Color32[s * s]; int seed = z * 13;
                System.Threading.Tasks.Parallel.For(0, s, Few, y => { for (int x = 0; x < s; x++) { float u = x / (float)s, v = y / (float)s, blot = Fbm(u, v, 4, seed), fineN = Tile(u, v, 64, seed + 5), line = o.Brushed ? Tile(u, v, 4, 128, seed + 9) : fineN; float a = Mathf.Clamp01((blot + (fineN - 0.5f) * 0.25f - (1 - o.Old) * 0.75f) * 4.5f) * Mathf.Clamp01(o.Old * 3); var col = Color.Lerp(o.A * (0.9f + 0.2f * line), o.B, a); float scr = plain ? 0 : Mathf.Clamp01((Tile(u, v + u * 0.31f, 3, 160, seed + 2) - 0.86f) * 9) * wear; col = Color.Lerp(col, d.Bare, scr * 0.6f); col.a = 1; c[y * s + x] = col; g[y * s + x] = new Color(o.Metal, 1, 1, Mathf.Lerp(o.Sa, o.Sb, a) - 0.1f * (line - 0.5f)); } });
                g0 = g; px[key + "|g" + z] = g; return c;
            }); return (c0, g0 ?? px[key + "|g" + z]);
        }
        public Material Solid(byte z)
        {
            if (solid.TryGetValue(z, out var m)) return m; var o = Of(z); int s = Plain(z) ? 32 : 256; var (c, g) = Pixels(z);
            Texture2D T(Color32[] px, bool lin) { var t = new Texture2D(s, s, TextureFormat.RGBA32, true, lin) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 }; t.SetPixels32(px); t.Apply(true, true); trash.Add(t); return t; }
            var tc = T(c, false); m = new Material(src) { hideFlags = HideFlags.HideAndDontSave }; m.SetTexture("_MainTex", tc); m.SetTexture("_MetallicSmoothness", T(g, true)); m.SetTexture("_NormalMap", null); m.SetTexture("_EmissionMap", o.Glow > 0 ? tc : null); m.SetColor("_Tint", Color.white); m.SetColor("_MaskTint", Color.white); m.SetFloat("_Metallic", 1); m.SetFloat("_Smoothness", 1); m.SetColor("_EmissionColor", Color.white * o.Glow); trash.Add(m); return solid[z] = m;
        }

        /// <summary>一块透明料要画几层，由里到外。</summary>
        public (Material, string)[] Clear(byte z)
        {
            if (clear.TryGetValue(z, out var o)) return o; Color A(Color c, float a) => new Color(c.r, c.g, c.b, a); switch (z)
            {
                // 琥珀：正反两面各乘一次颜色（厚处自然更深），再盖一层会接光的薄蜜色和油亮的表面
                case Amber: var t = Flow(); if (far) { o = new[] { (Sheet(flat, t, Color.white, 2, 0, 3001, 2), "glass"), (Sheet(flat, t, d.Film * 0.34f, 1, 1, 3004, 2), "glass"), (Sheet(lit, null, A(d.Film, 0.06f), 1, 10, 3006, 2, 0.95f), "glass") }; break; }      /* 俯视：让地面的光透上来，再补一点里面的蜜光，不铺一层实色 */ o = new[] { (Sheet(flat, t, Color.white, 2, 0, 3001, 0), "glass"), (Sheet(lit, Scuff(), Color.white, 1, 10, 3006, 2, fine ? 0.965f - 0.3f * wear : 0.42f), "glass"), (Sheet(flat, t, d.Film * 0.15f, 1, 1, 3004, 2), "glass") }; break;
                case Cloud: o = new[] { (Sheet(flat, Wisps(), A(d.Film, fine ? 0.55f : 0.8f), 5, 10, 3002, 2), "glass"), (Sheet(flat, Flow(), Color.Lerp(d.Light, Color.white, 0.75f), 2, 0, 3001, 1), "glass") }; break;
                case Glass: o = new[] { (sheen = Sheet(flat, Bands(), new Color(0.68f, 0.71f, 0.73f) * (far ? 0.62f : 0.46f), 1, 1, 3008, 2), "glass"), (Sheet(flat, null, new Color(0.041f, 0.043f, 0.045f) * (far ? 2.4f : 1.5f), 1, 1, 3003, 1), "glass"), (Sheet(flat, null, Color.Lerp(d.Light, Color.white, 0.25f) * new Color(0.9f, 0.93f, 0.94f), 2, 0, 3001, 2), "glass"), (Matte(Sheet(lit, Scuff(), Color.white, 1, 10, 3006, 2, fine ? 0.975f - 0.35f * wear : 0.35f)), "glass") }; break;
                case Smoke: o = new[] { (Sheet(flat, null, d.Deep * 0.55f, 2, 0, 3001, 2), "glass"), (Sheet(lit, null, A(d.Film * 0.4f, 0.12f), 1, 10, 3005, 2, 0.96f), "glass") }; break;
                case Lens: o = new[] { (Sheet(flat, null, Color.Lerp(d.Light, Color.white, 0.8f), 2, 0, 3001, 2), "glass"), (Sheet(lit, null, A(d.Film * 0.4f, 0.03f), 1, 10, 3005, 2, 0.96f), "glass") }; break;
                case Bubble: o = new[] { (Sheet(lit, null, new Color(1, 1, 1, 0.05f), 1, 10, 3003, 2, 0.97f), "glass"), (Sheet(lit, null, new Color(1, 1, 1, 0.03f), 1, 1, 3003, 1, 0.9f), "metal") }; break;
                default: o = new[] { (Solid(z), d.Rim) }; break;      // 透明材质的反光只认场景天空，指定不了反射图；棱边用金属材质才照得到彩带
            }
            return clear[z] = o;
        }
        private Material Sheet(Shader s, Texture2D t, Color c, int from, int to, int queue, int cull, float smooth = 0, float metal = 0) { var x = new Material(s) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue }; x.SetOverrideTag("RenderType", "Transparent"); x.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); if (s == lit) x.EnableKeyword("_ALPHAPREMULTIPLY_ON"); x.SetFloat("_Surface", 1); x.SetFloat("_SrcBlend", from); x.SetFloat("_DstBlend", to); x.SetFloat("_ZWrite", 0); x.SetFloat("_Cull", cull); if (s == lit) { x.SetFloat("_Metallic", metal); x.SetFloat("_Smoothness", smooth); } if (t != null) x.SetTexture("_BaseMap", t); c.a = Mathf.Clamp01(c.a); x.SetColor("_BaseColor", c); trash.Add(x); return x; }

        /// <summary>俯视用：全部金属合成一种材质，一格一个分区。</summary>
        public Material Flat()
        {
            const int n = 32; Texture2D T(bool lin, Func<byte, Color> f) { var t = new Texture2D(n, 1, TextureFormat.RGBA32, false, lin) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; for (int i = 0; i < n; i++) t.SetPixel(i, 0, f((byte)i)); t.Apply(false, true); trash.Add(t); return t; }
            var m = new Material(src) { hideFlags = HideFlags.HideAndDontSave }; m.SetTexture("_MainTex", T(false, z => { var o = Of(z); var c = Color.Lerp(o.A, o.B, o.Old * 0.45f); c.a = 1; return c; })); m.SetTexture("_MetallicSmoothness", T(true, z => { var o = Of(z); return new Color(o.Metal, 1, 1, Mathf.Lerp(o.Sa, o.Sb, o.Old * 0.5f)); })); m.SetTexture("_NormalMap", null); m.SetTexture("_EmissionMap", null); m.SetColor("_Tint", Color.white); m.SetColor("_MaskTint", Color.white); m.SetFloat("_Metallic", 1); m.SetFloat("_Smoothness", 1); m.SetColor("_EmissionColor", Color.black); trash.Add(m); return m;
        }
        public static Vector2 FlatUv(byte z) => new Vector2((z + 0.5f) / 32, 0.5f);
        /// <summary>后台算贴图最多占两个核，不和画面抢。</summary>
        private static readonly System.Threading.Tasks.ParallelOptions Few = new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 2 };
        private static Color32[] Fill(int w, int h, Func<float, float, Color> f) { var o = new Color32[w * h]; System.Threading.Tasks.Parallel.For(0, h, Few, y => { for (int x = 0; x < w; x++) o[y * w + x] = f(x / (float)w, y / (float)h); }); return o; }
        private Texture2D Up(int w, int h, TextureWrapMode wrap, Color32[] data) { var t = new Texture2D(w, h, TextureFormat.RGBA32, true, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = wrap, filterMode = FilterMode.Trilinear, anisoLevel = 6 }; t.SetPixels32(data); t.Apply(true, true); trash.Add(t); return t; }
        /// <summary>大平面的壳不接太阳高光：平面会把整个太阳反进镜头，糊掉半把枪。环境反射照留。</summary>
        private static Material Matte(Material m) { m.SetFloat("_SpecularHighlights", 0); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); return m; }
        private Texture2D scuff; private Texture2D Scuff() => scuff ??= Up(512, 256, TextureWrapMode.Mirror, ScuffPx());
        /// <summary>表面一层：平时是一层薄料；越旧雾斑越大、划痕越多越白。</summary>
        private Color32[] ScuffPx() => Keep("scuff", () => { float thin = amber ? (fine ? 0.10f : 0.36f) : (fine ? 0.02f : 0.2f); var film = !amber && !fine ? d.Film * 0.78f : d.Film; var pale = Color.Lerp(d.Film, Color.white, 0.6f); return Fill(512, 256, (u, v) => { float haze = Mathf.Clamp01((Fbm(u, v, 5, 91) - 0.78f + 0.5f * wear) * 3) * wear * 0.42f, a1 = Tile(u, v + u * 0.37f, 3, 150, 92), a2 = Tile(u + v * 0.21f, v - u * 0.55f, 5, 110, 93), cut = 1 - 0.26f * wear, k = Mathf.Clamp01(Mathf.Max(a1 - cut, a2 - cut - 0.03f) * 10) * Mathf.Clamp01(wear * 3) * 0.7f; k = Mathf.Max(k, haze); var c = Color.Lerp(film, pale, k); c.a = Mathf.Lerp(thin, 0.8f, k); return c; }); });
        private Texture2D wisps, bands, flow; private Texture2D Wisps() => wisps ??= Up(512, 128, TextureWrapMode.Mirror, WispsPx()); private Texture2D Bands() => bands ??= Up(512, 128, TextureWrapMode.Repeat, BandsPx()); private Texture2D Flow() => flow ??= Up(1024, 256, TextureWrapMode.Mirror, FlowPx());
        /// <summary>琥珀里面的云絮：只有一缕缕的地方不透明，和表面错开，转动时看得出深浅。</summary>
        private Color32[] WispsPx() => Keep("wisps", () => Fill(512, 128, (u, v) => { float w = Fbm(u, v, 3, 71) - 0.5f, a = Fbm(u + w * 0.3f, v + w * 0.5f, 5, 72); a = Mathf.Clamp01((a - 0.5f) * 3.2f); var c = Color.Lerp(d.Light, Color.white, 0.4f * a); c.a = a * a * 0.55f; return c; }));
        /// <summary>亚克力壳上的两道斜反光：一宽一细，边缘柔。</summary>
        private Color32[] BandsPx() => Keep("bands", () => Fill(512, 128, (u, v) => { float x = Mathf.Repeat(u * 2 - v * 0.45f, 1), k = Mathf.SmoothStep(0, 1, Mathf.Clamp01((0.13f - Mathf.Abs(x - 0.35f)) / 0.07f)) * 0.8f + Mathf.SmoothStep(0, 1, Mathf.Clamp01((0.022f - Mathf.Abs(x - 0.56f)) / 0.014f)) * 0.55f; k = 0.10f + k * (0.5f + 0.5f * v); return new Color(k, k, k, 1); }));

        /// <summary>琥珀里的流纹：亮蜜色底，顺着枪身有几股深色和云絮。优品更浑。</summary>
        private Color32[] FlowPx() => Keep("flow", () => Fill(1024, 256, (u, v) => { float warp = Fbm(u, v, 3, 21) - 0.5f, band = 0.5f + 0.5f * Mathf.Sin((v * 2 + warp * 2.4f + 0.35f * Mathf.Sin(u * 12.566f)) * 6.2832f), cloud = Fbm(u + warp * 0.1f, v, 6, 44), k = Mathf.Clamp01(0.08f + 0.75f * band * band * band + 1.7f * (cloud - 0.45f)); var c = Color.Lerp(d.Light, d.Deep, k); c = Color.Lerp(c, Color.white, fine ? 0.10f : 0); if (d.Thread > 0) c = Color.Lerp(c, new Color(0.05f, 0.03f, 0.025f), d.Thread * Mathf.Pow(Mathf.Clamp01(1 - Mathf.Abs(Mathf.Repeat(v * 5 + warp * 3.2f, 1) - 0.5f) * 9), 1.5f) * Mathf.Clamp01(cloud * 1.6f - 0.3f));      /* 松烟：黑丝 */ c.a = 1; return c; }));
        private static float Hash(int x, int y, int s) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f; } }
        private static float Tile(float u, float v, int f, int s) => Tile(u, v, f, f, s);
        /// <summary>能无缝循环的噪声。</summary>
        private static float Tile(float u, float v, int fx, int fy, int s) { float x = u * fx, y = v * fy; int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float a = x - i, b = y - j; a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b); int X(int k) => (k % fx + fx) % fx; int Y(int k) => (k % fy + fy) % fy; return Mathf.Lerp(Mathf.Lerp(Hash(X(i), Y(j), s), Hash(X(i + 1), Y(j), s), a), Mathf.Lerp(Hash(X(i), Y(j + 1), s), Hash(X(i + 1), Y(j + 1), s), a), b); }
        private static float Fbm(float u, float v, int f, int s) => Tile(u, v, f, s) * 0.5f + Tile(u, v, f * 2, s + 1) * 0.27f + Tile(u, v, f * 4, s + 2) * 0.15f + Tile(u, v, f * 8, s + 3) * 0.08f;
    }
}
