using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>通透的钻面：深色抛光骨架、里面两层碎片、半透明叠片、最外面的光滑玻璃壳。前后都是真几何，转动时自然错开。</summary>
    internal static class Crystal
    {
        // 分区编号接在 GunModel 的后面，和 建模/crystal.py 一致
        public const byte Shard = 7, Flake = 8, Glass = 9, Smoke = 10, Brass = 11, Rim = 12, Edge = 13, PolyEdge = 14, GlassB = 15; public const int Groups = 14, Scuff = 13, ProbeIn = 100, ProbeDull = 120, ProbeMetal = 150, Rows = 8, Atlas = 32;
        /// <summary>0 杂项色块，1 碎片，2 发光，3 叠片，4 玻璃，5 烟色玻璃，6 拉丝钢，7 抛光钢，8 哑光黑，9 金属棱角，10 盖板玻璃（优品是金属板），11 黄铜，12 塑料棱角。远处那层把金属都并进 0 和 6。</summary>
        public static int GroupOf(byte z, bool lite) => z switch { Shard => 1, GunModel.Prism => 1, GunModel.GlowZ => 2, Rim => 2, Flake => 3, Glass => 4, Smoke => 5, GunModel.Paint => 6, GunModel.Steel => lite ? 0 : 7, GunModel.Polymer => lite ? 0 : 8, Edge => lite ? 0 : 9, GlassB => 10, Brass => lite ? 0 : 11, PolyEdge => lite ? 0 : 12, _ => 0 };
        /// <summary>会蹭花的金属和塑料，多叠一层按枪身位置长的磨痕。</summary>
        public static bool Rubs(byte z) => z == GunModel.Paint || z == GunModel.Steel || z == GunModel.Polymer || z == Edge || z == PolyEdge;
        public static bool Clearish(int g) => g == 4 || g == 5 || g == 10;
        public static Vector2 Uv(byte z, Vector2 uv, Vector3 p, Vector3 n, bool lite)
        {
            int g = GroupOf(z, lite); if (z == GunModel.Prism) return new Vector2(0.4f, 1.5f / Rows); if (g == 1 || g == 3) return uv; if (g == 0 || g == 2) return new Vector2((z + 0.5f) / Atlas, 0.5f);
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z); var q = az > ax && az > ay ? new Vector2(p.x, p.y) : ay > ax ? new Vector2(p.z, p.x + 0.31f) : new Vector2(p.z, p.y); return g == 6 ? new Vector2(q.x * 1.7f, q.y * 9 + p.x * 0.37f) : q / 0.17f;      // 按朝向平铺，划痕和掉漆就是真实大小
        }

        // ---------- 贴图 ----------
        private const int S = 512; private static float[] scratch, blotch, grain, streak; private static Shader glass, film;
        /// <summary>几张能无缝平铺的底子：划痕、斑块、细噪点、拉丝。只算一次。</summary>
        private static void Bases()
        {
            if (streak != null) return; var r = new System.Random(77); float R() => (float)r.NextDouble(); var sc = new float[S * S]; var bl = new float[S * S]; var gr = new float[S * S]; var st = new float[S * S];
            for (int i = 0; i < 520; i++) { float x = R() * S, y = R() * S, a = (R() < 0.7f ? (R() - 0.5f) * 0.7f : R() * 6.28f), len = 10 + R() * R() * 190, d = 0.25f + R() * 0.75f, w = R() < 0.12f ? 1.6f : 0.7f, bend = (R() - 0.5f) * 0.004f; for (float t = 0; t < len; t += 0.5f) { float px = x + Mathf.Cos(a + bend * t) * t, py = y + Mathf.Sin(a + bend * t) * t, f = d * Mathf.Sin(Mathf.PI * t / len); int ix = Mathf.FloorToInt(px), iy = Mathf.FloorToInt(py); for (int k = 0; k <= (w > 1 ? 1 : 0); k++) { int q = ((iy + k) & S - 1) * S + (ix & S - 1); if (sc[q] < f) sc[q] = f; } } }
            float[] Noise(int cells) { var g = new float[cells * cells]; for (int i = 0; i < g.Length; i++) g[i] = R(); return g; } void Octave(float[] to, int cells, float amp) { var g = Noise(cells); for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float fx = (float)x * cells / S, fy = (float)y * cells / S; int x0 = (int)fx, y0 = (int)fy; fx -= x0; fy -= y0; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); int x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells; to[y * S + x] += amp * Mathf.Lerp(Mathf.Lerp(g[y0 * cells + x0], g[y0 * cells + x1], fx), Mathf.Lerp(g[y1 * cells + x0], g[y1 * cells + x1], fx), fy); } }
            Octave(bl, 5, 0.42f); Octave(bl, 11, 0.28f); Octave(bl, 27, 0.18f); Octave(bl, 64, 0.12f); for (int i = 0; i < gr.Length; i++) gr[i] = R(); var line = new float[S]; for (int i = 0; i < S; i++) line[i] = R(); var lo = new float[S * S]; Octave(lo, 24, 1); for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) st[y * S + x] = line[y] * 0.62f + lo[y * S + (x / 5)] * 0.38f; scratch = sc; blotch = bl; grain = gr; streak = st;
        }
        private static float Step(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }

        /// <summary>一把枪要用的像素，后台算好再交给主线程。同配色同做工同成色的枪共用。</summary>
        public class Sheets { public bool Up, Busy; public Dictionary<int, (Color32[] c, Color32[] m)> Px = new Dictionary<int, (Color32[], Color32[])>(); public Color32[] AtlasC, AtlasM, ShardC, ShardE, Dirt, Rub; public Texture2D[] C = new Texture2D[Groups], M = new Texture2D[Groups]; public Texture2D TAtlasC, TAtlasM, TShardC, TShardE, TShardM, TDirt, TRub; }
        private static readonly Dictionary<string, System.Threading.Tasks.Task<Sheets>> made = new Dictionary<string, System.Threading.Tasks.Task<Sheets>>();
        public static System.Threading.Tasks.Task<Sheets> Prepare(Look l) { string k = l.Template + "|" + l.Fine + "|" + Mathf.RoundToInt(l.Wear * 50); if (!made.TryGetValue(k, out var t)) { int tint = Mathf.Clamp(l.Template, 0, Style.All.Length - 1); var env = new[] { Shine.Warm((l.Fine ? ProbeIn : ProbeDull) + tint), Shine.Warm(ProbeMetal + tint) }; made[k] = t = System.Threading.Tasks.Task.Run(async () => { Sheets o; await turns.WaitAsync(); try { o = Compute(Style.Of(l), l.Fine, l.Wear); } finally { turns.Release(); } await System.Threading.Tasks.Task.WhenAll(env); return o; }); } return t; }
        /// <summary>同时最多算两套。十连一次来十套，全放开会占满处理器，画面跟着卡。</summary>
        private static readonly System.Threading.SemaphoreSlim turns = new System.Threading.SemaphoreSlim(2);
        /// <summary>算好并且贴图也传上显卡。一帧只传一张，不卡。</summary>
        public static async System.Threading.Tasks.Task<Sheets> Ready(Look l) { var c = System.Diagnostics.Stopwatch.StartNew(); var o = await Prepare(l); if (c.Elapsed.TotalSeconds > 1) UnityEngine.Debug.Log($"[SkinShop] 算贴图用了 {c.Elapsed.TotalSeconds:0.00} 秒"); while (!o.Up) { if (!o.Busy) { o.Busy = true; try { foreach (var step in Upload(o, l)) await System.Threading.Tasks.Task.Yield(); o.Up = true; } finally { o.Busy = false; } } else await System.Threading.Tasks.Task.Yield(); } return o; }
        public static void Clear() { foreach (var t in made.Values) if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) foreach (var x in t.Result.C.Concat(t.Result.M).Concat(new[] { t.Result.TAtlasC, t.Result.TAtlasM, t.Result.TShardC, t.Result.TShardE, t.Result.TShardM, t.Result.TDirt, t.Result.TRub })) if (x != null) Object.Destroy(x); made.Clear(); }
        private static readonly object gate = new object();
        private static Sheets Compute(Style s, bool fine, float w)
        {
            lock (gate) Bases(); var o = new Sheets(); float worn = Step(0.04f, 1, w);
            // 大面：细划痕、手汗斑、抛光变哑；拉丝和漆面还会成片露底
            void Metal(int g, Color b, float smooth, float metallic, float bare, bool brush)
            {
                var c = new Color32[S * S]; var m = new Color32[S * S]; for (int i = 0; i < c.Length; i++)
                {
                    float st = brush ? streak[i] : 0.5f, sc = scratch[i] * Mathf.Clamp01(worn * 1.5f - (1 - grain[(i * 7) & S * S - 1]) * 0.25f), dirt = Step(0.55f, 0.8f, blotch[i]) * worn * 0.4f, lift = bare > 0 ? Step(1.02f - w * bare, 1.1f - w * bare, blotch[i] + grain[i] * 0.05f + scratch[i] * 0.12f) : 0;
                    var q = b * (brush ? 0.84f + 0.34f * st : 1); q = Color.Lerp(q, s.Bare, Mathf.Clamp01(sc * 0.75f + lift)); q *= 1 - dirt * 0.62f * (1 - lift); float sm = smooth + (brush ? (st - 0.5f) * 0.2f : 0); sm = Mathf.Lerp(sm, 0.42f, Mathf.Clamp01(dirt * 0.7f + sc * 0.35f)); sm = Mathf.Lerp(sm, 0.62f, lift * 0.7f); float me = Mathf.Lerp(metallic, 1, Mathf.Clamp01(sc * 0.7f + lift)); q.a = 1; c[i] = q; m[i] = new Color(me, 1, 1 - dirt * 0.3f, sm);
                }
                o.Px[g] = (c, m);
            }
            // 棱角：先掉的就是这里。磨损越高，露底越连成片
            void Edges(int g, Color b, float smooth, float metallic, float near)
            {
                var c = new Color32[S * S]; var m = new Color32[S * S]; float cut = 1.05f - Mathf.Pow(w, 0.62f) * near; for (int i = 0; i < c.Length; i++) { float k = w < 0.02f ? 0 : Step(cut, cut + 0.07f, blotch[i] * 0.85f + grain[i] * 0.12f + scratch[i] * 0.25f); var q = Color.Lerp(b, s.Bare, k); q *= 1 - Step(cut - 0.14f, cut, blotch[i]) * (1 - k) * 0.35f * worn; q.a = 1; c[i] = q; m[i] = new Color(Mathf.Lerp(metallic, 1, k), 1, 1, Mathf.Lerp(smooth, 0.6f, k)); }
                o.Px[g] = (c, m);
            }
            Metal(6, s.Brush, 0.76f, Mathf.Max(s.Metal, 0.4f), 0.1f, true); Metal(7, s.Steel, 0.875f, s.Metal, 0, false); Metal(8, s.Polymer, 0.42f, 0, 0.3f, false); Metal(11, s.Brass, 0.88f, 1, 0, false); Edges(9, Color.Lerp(s.Steel, s.Brush, 0.5f), 0.86f, s.Metal, 0.86f); Edges(12, s.Polymer, 0.45f, 0, 0.8f); if (!fine) Metal(10, Color.Lerp(s.Brush, s.Steel, 0.35f) * 0.92f, 0.7f, 1, 0.5f, true);
            // 玻璃上的划痕和起雾，新枪这层是空的
            if (w >= 0.06f) { o.Dirt = new Color32[S * S]; for (int i = 0; i < o.Dirt.Length; i++) { float sc = scratch[i] * Mathf.Clamp01(worn * 1.7f - (1 - grain[(i * 3) & S * S - 1]) * 0.4f), fog = worn * 0.025f; o.Dirt[i] = new Color(0.86f, 0.9f, 0.95f, Mathf.Clamp01(sc * sc * 0.7f + fog)); } var q = new System.Random(5); for (int k = 0; k < (int)(26 * worn); k++) { float cx = (float)q.NextDouble() * S, cy = (float)q.NextDouble() * S, rad = 2 + (float)(q.NextDouble() * q.NextDouble()) * 9, a0 = (float)q.NextDouble() * 6.28f; for (int y = -12; y <= 12; y++) for (int x = -12; x <= 12; x++) { float d = Mathf.Sqrt(x * x + y * y), an = Mathf.Atan2(y, x), edge = rad * (0.72f + 0.28f * Mathf.Sin(an * 3 + a0) + 0.12f * Mathf.Sin(an * 7 + a0 * 2)); if (d > edge) continue; int id = (((int)cy + y) & S - 1) * S + (((int)cx + x) & S - 1); float v = 0.35f + 0.55f * Mathf.Clamp01(Mathf.Sin(an - a0) * 0.6f + d / edge * 0.7f); o.Dirt[id] = new Color(0.95f, 0.98f, 1, Mathf.Max(o.Dirt[id].a / 255f, v)); } } }
            if (w >= 0.12f) o.Rub = Rubbed(s, w);
            Color dullish(Color c) { float g = c.grayscale; return Color.Lerp(c, new Color(g, g, g), 0.18f); }
            o.ShardC = new Color32[64 * Rows]; o.ShardE = new Color32[64 * Rows]; for (int y = 0; y < Rows; y++) for (int x = 0; x < 64; x++)
                {
                    Color c = y switch { 0 => s.Shard[0], 6 => s.Shard[1], 1 => s.Shard[2], 2 => s.Shard[3], 3 => s.Shard[4], 5 => s.Ridge, 7 => s.Flake, _ => Color.black }; if (y == 4) { float p = x / 63f * 3.999f; int n = (int)p; c = fine ? Color.Lerp(s.Fire[n], s.Fire[n + 1], p - n) : s.Shard[0]; } if (!fine) c = Color.Lerp(dullish(c), s.Shard[0], y == 5 ? 0.6f : 0.4f);
                    float e = y == 4 && fine ? 0.42f : y == 5 ? s.RidgeGlow * (fine ? 1 : 0.12f) : 0.02f; e *= 1 - 0.55f * worn; c.a = 1; o.ShardC[y * 64 + x] = c; var q = c * Mathf.Min(1, e); q.a = 1; o.ShardE[y * 64 + x] = q;
                }
            Color dim(Color c, float k) { c *= k; c.a = 1; return c; } float glow = fine ? 1 - 0.45f * worn : 0.14f; o.AtlasC = new Color32[Atlas]; o.AtlasM = new Color32[Atlas]; var worne = Color.Lerp(Color.Lerp(s.Steel, s.Brush, 0.5f), s.Bare, worn * 0.8f);
            for (int z = 0; z < Atlas; z++) { var c = z switch { GunModel.Paint => s.Brush, GunModel.Steel => s.Steel, GunModel.Polymer => s.Polymer, GunModel.Dark => dim(s.Polymer, 0.4f), GunModel.Trim => fine ? s.Trim : Color.Lerp(s.Trim, s.Steel, 0.5f), GunModel.GlowZ => dim(s.Glow, glow), Brass => s.Brass, Rim => dim(Color.Lerp(s.Ridge, Color.white, 0.5f), 0.8f * (1 - 0.5f * worn) * (fine ? 1 : 0.35f)), Edge => worne, _ => s.Steel }; bool pl = z == GunModel.Polymer; o.AtlasC[z] = dim(c, 1 - (z == GunModel.GlowZ || z == Rim ? 0 : 0.22f * worn)); o.AtlasM[z] = new Color(pl ? 0 : z == GunModel.Steel || z == Edge ? s.Metal : 1, 1, 1, pl ? 0.42f : z == GunModel.Dark ? 0.5f : 0.875f - 0.3f * worn); }
            return o;
        }
        /// <summary>手和零件常蹭到的地方：中心 z、y，半径 z、y，轻重。整张图按枪身侧面铺，所以磨痕长在真该磨的位置。</summary>
        private static readonly float[,] hot = { { 0.215f, 0.092f, 0.085f, 0.013f, 0.72f }, { 0.165f, 0.157f, 0.13f, 0.008f, 0.8f }, { 0.10f, 0.132f, 0.085f, 0.022f, 0.6f }, { 0.312f, 0.125f, 0.042f, 0.045f, 0.9f }, { 0.10f, 0.012f, 0.055f, 0.016f, 0.8f }, { 0.725f, 0.136f, 0.022f, 0.032f, 0.9f }, { 0.695f, 0.245f, 0.022f, 0.022f, 0.8f }, { 0.30f, 0.24f, 0.05f, 0.014f, 0.7f }, { -0.2f, 0.158f, 0.12f, 0.010f, 0.8f }, { -0.305f, 0.08f, 0.016f, 0.09f, 0.9f }, { -0.025f, 0.12f, 0.016f, 0.05f, 0.7f }, { 0.44f, 0.092f, 0.09f, 0.012f, 0.7f }, { 0.59f, 0.17f, 0.04f, 0.03f, 0.5f }, { 0.43f, 0.165f, 0.09f, 0.008f, 0.8f }, { 0.155f, 0.02f, 0.02f, 0.05f, 0.8f }, { -0.02f, -0.09f, 0.05f, 0.02f, 0.9f } };
        public static Vector2 SideUv(Vector3 p) => new Vector2((p.z + 0.33f) / 1.08f, (p.y + 0.22f) / 0.5f);
        private static Color32[] Rubbed(Style s, float w)
        {
            const int W = 1024, H = 512; var o = new Color32[W * H]; float worn = Mathf.Pow(Mathf.Clamp01((w - 0.08f) / 0.9f), 0.8f); var c = s.Bare; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    float z = (x + 0.5f) / W * 1.08f - 0.33f, h = (y + 0.5f) / H * 0.5f - 0.22f, k = 0; for (int i = 0; i < hot.GetLength(0); i++) { float a = (z - hot[i, 0]) / hot[i, 2], b = (h - hot[i, 1]) / hot[i, 3]; k = Mathf.Max(k, hot[i, 4] * Mathf.Exp(-(a * a + b * b) * 0.9f)); }
                    int t = ((y * 2) & S - 1) * S + ((x * 2) & S - 1), t2 = ((y * 5 + 77) & S - 1) * S + ((x * 2 + 31) & S - 1); float rough = blotch[t2] * 0.55f + grain[t] * 0.25f + scratch[t] * 0.55f, need = 1.12f - k * worn * 1.05f, v = Step(need, need + 0.24f, rough) * 0.88f; c.a = v; o[y * W + x] = c;
                }
            return o;
        }
        private static Texture2D Up(Color32[] p, int w, int h, bool linear, FilterMode f, bool repeat) { using var lag = Lag.Do("传贴图"); var t = new Texture2D(w, h, TextureFormat.RGBA32, h > 32, linear) { hideFlags = HideFlags.HideAndDontSave, wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode = f, anisoLevel = 6 }; t.SetPixels32(p); t.Apply(true, true); return t; }

        private static IEnumerable<int> Upload(Sheets o, Look l)
        {
            foreach (var g in o.Px.Keys.ToArray()) { if (o.C[g] == null) { o.C[g] = Up(o.Px[g].c, S, S, false, FilterMode.Trilinear, true); yield return g; } if (o.M[g] == null) { o.M[g] = Up(o.Px[g].m, S, S, true, FilterMode.Trilinear, true); yield return g; } } o.Px.Clear();
            if (o.TDirt == null && o.Dirt != null) { o.TDirt = Up(o.Dirt, S, S, false, FilterMode.Trilinear, true); yield return 0; } if (o.TRub == null && o.Rub != null) { o.TRub = Up(o.Rub, 1024, 512, false, FilterMode.Trilinear, false); yield return 0; }
            if (o.TAtlasC == null) { o.TShardC = Up(o.ShardC, 64, Rows, false, FilterMode.Bilinear, false); o.TShardE = Up(o.ShardE, 64, Rows, false, FilterMode.Bilinear, false); o.TShardM = Up(Enumerable.Repeat((Color32)new Color(0.98f, 1, 1, l.Fine ? 0.92f - 0.12f * l.Wear : 0.6f), 16).ToArray(), 4, 4, true, FilterMode.Bilinear, false); o.TAtlasM = Up(o.AtlasM, Atlas, 1, true, FilterMode.Point, false); o.TAtlasC = Up(o.AtlasC, Atlas, 1, false, FilterMode.Point, false); }
        }
        public static Material[] Materials(Material src, Sheets o, Look l, List<Object> trash)
        {
            if (!o.Up) { foreach (var _ in Upload(o, l)) { } o.Up = true; }
            var s = Style.Of(l); Material Solid(Texture2D c, Texture2D m, Texture2D e, float emit) { var x = new Material(src) { hideFlags = HideFlags.HideAndDontSave }; x.SetTexture("_MainTex", c); x.SetTexture("_NormalMap", null); x.SetTexture("_MetallicSmoothness", m); x.SetTexture("_EmissionMap", e); x.SetColor("_Tint", Color.white); x.SetColor("_MaskTint", Color.white); x.SetFloat("_Metallic", 1); x.SetFloat("_Smoothness", 1); x.SetColor("_EmissionColor", new Color(emit, emit, emit, 1)); trash.Add(x); return x; }
            if (glass == null) { glass = Shader.Find("Universal Render Pipeline/Particles/Lit"); film = Shader.Find("Universal Render Pipeline/Particles/Unlit"); }
            Material Clear(Color c, float smooth, int queue, bool lit = false) { var x = new Material(lit ? glass : film) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue }; x.SetOverrideTag("RenderType", "Transparent"); x.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); if (lit) x.EnableKeyword("_ALPHAPREMULTIPLY_ON"); x.SetFloat("_Surface", 1); x.SetFloat("_SrcBlend", lit ? 1 : 5); x.SetFloat("_DstBlend", 10); x.SetFloat("_ZWrite", 0); x.SetFloat("_Cull", 2); x.SetFloat("_Metallic", 0); x.SetFloat("_Smoothness", smooth); x.SetColor("_BaseColor", c); trash.Add(x); return x; }
            Color A(Color c, float a) { c.a = a; return c; } var clear = l.Fine ? s.Glass : A(Color.Lerp(s.Shard[0], Color.white, 0.4f), 0.2f); var r = new Material[Groups]; r[0] = Solid(o.TAtlasC, o.TAtlasM, null, 0); r[1] = Solid(o.TShardC, o.TShardM, o.TShardE, 1); r[2] = Solid(o.TAtlasC, o.TAtlasM, o.TAtlasC, s.GlowPower); r[3] = Clear(A(s.Flake, l.Fine ? 0.12f : 0.05f), 0.97f, 3002, true); r[4] = Clear(clear, 0.985f, 3006); r[5] = Clear(s.Smoke, 0.985f, 3005); foreach (var g in new[] { 6, 7, 8, 9, 11, 12 }) r[g] = Solid(o.C[g], o.M[g], s.Lift > 0 && g != 11 ? o.C[g] : null, s.Lift); if (o.TRub != null) { var x = Clear(Color.white, 0.55f, 2990, true); x.DisableKeyword("_ALPHAPREMULTIPLY_ON"); x.SetFloat("_SrcBlend", 5); x.SetTexture("_BaseMap", o.TRub); r[Scuff] = x; } r[10] = l.Fine ? Clear(s.Glass, 0.985f, 3006) : Solid(o.C[10], o.M[10], null, 0); return r;
        }
        /// <summary>毛坯：没上皮肤的枪，灰黑底漆。</summary>
        public static Material Blank(Material src, List<Object> trash) { var x = new Material(src) { hideFlags = HideFlags.HideAndDontSave }; var c = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; c.SetPixel(0, 0, new Color(0.1f, 0.105f, 0.115f)); c.Apply(); var m = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave }; m.SetPixel(0, 0, new Color(0.75f, 1, 1, 0.62f)); m.Apply(); trash.Add(c); trash.Add(m); x.SetTexture("_MainTex", c); x.SetTexture("_NormalMap", null); x.SetTexture("_MetallicSmoothness", m); x.SetTexture("_EmissionMap", null); x.SetColor("_Tint", Color.white); x.SetColor("_MaskTint", Color.white); x.SetFloat("_Metallic", 1); x.SetFloat("_Smoothness", 1); x.SetColor("_EmissionColor", Color.black); trash.Add(x); return x; }
        /// <summary>玻璃上的旧痕，另叠一层。没磨损就没有。</summary>
        public static Material Wear(Sheets o, List<Object> trash) { if (o.TDirt == null) return null; var x = new Material(Fx.Glow(o.TDirt)) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3007 }; x.SetFloat("_SrcBlend", 5); x.SetFloat("_DstBlend", 10); x.SetFloat("_Cull", 2); x.SetTexture("_BaseMap", o.TDirt); x.SetColor("_BaseColor", new Color(0.8f, 0.82f, 0.86f, 0.85f)); trash.Add(x); return x; }
        public static int Probe(int group, Look l) => (group == 1 || group == 3 ? l.Fine ? ProbeIn : ProbeDull : ProbeMetal) + Mathf.Clamp(l.Template, 0, Style.All.Length - 1);
        public static bool IsMetal(int key) => key >= ProbeMetal;
        public static Color Env(int key, Vector3 d) => key >= ProbeMetal ? Chrome(d) * Style.All[key - ProbeMetal].Chrome : key >= ProbeDull ? Dull(d, Style.All[key - ProbeDull]) : Inside(d, Style.All[key - ProbeIn]);

        private static float Lamp(Vector3 d, Vector3 at, float w, float h) { at.Normalize(); var u = Vector3.Cross(Mathf.Abs(at.y) > 0.95f ? Vector3.right : Vector3.up, at).normalized; var v = Vector3.Cross(at, u); float z = Vector3.Dot(d, at); if (z <= 0) return 0; float a = Mathf.Abs(Vector3.Dot(d, u)) / z, b = Mathf.Abs(Vector3.Dot(d, v)) / z; return Mathf.Clamp01((w - a) / 0.025f) * Mathf.Clamp01((h - b) / 0.025f); }
        private static volatile Vector4[] cells;
        /// <summary>碎片看到的环境：硬边的亮块和黑块拼成的球。一片碎片差不多只照到一块，转一点就整片翻面。</summary>
        private static Color Inside(Vector3 d, Style s)
        {
            if (cells == null) { var r = new System.Random(4); var q = new Vector4[90]; for (int i = 0; i < 90; i++) { float y = 1 - 2 * (i + 0.5f) / 90, a = i * 2.399963f + (float)r.NextDouble() * 0.7f, h = Mathf.Sqrt(1 - y * y); q[i] = new Vector4(h * Mathf.Cos(a), y, h * Mathf.Sin(a), (float)r.NextDouble()); } cells = q; }
            float best = -2, k = 0; foreach (var c in cells) { float t = d.x * c.x + d.y * c.y + d.z * c.z; if (t > best) { best = t; k = c.w; } }
            var o = k < s.Dark ? s.Shade * (s.Black + k * 0.09f) : k < s.Dark + 0.1f ? s.Shade * 0.34f : k < 0.87f ? s.Lamp * s.White : s.Lamp * s.Hot; o.a = 1; return o;
        }
        /// <summary>优品的磨砂钻：环境柔，没有刺眼的灯。</summary>
        private static Color Dull(Vector3 d, Style s) { var o = Color.Lerp(s.Shade * 0.22f, s.Lamp * 0.95f, 0.5f + 0.5f * Mathf.Sin(d.y * 4 + d.x * 2.2f) * Mathf.Cos(d.z * 2.4f)); o.a = 1; return o; }
        private static float Ring(float x, float at, float half) => Mathf.Clamp01((half - Mathf.Abs(x - at)) / 0.012f);
        /// <summary>玻璃壳看到的环境：黑底上一宽一细两条灯带，鼓起的壳面上总有一条锐利的高光在滑。</summary>
        public static Color Outside(Vector3 d)
        {
            float a = Mathf.Atan2(d.x, d.z) / (2 * Mathf.PI) + 0.5f, tilt = d.y + 0.16f * Mathf.Sin(a * 4 * Mathf.PI);
            float l = Ring(tilt, 0.1f, 0.014f) * 0.9f + Ring(tilt, 0.15f, 0.004f) * 0.6f + Ring(d.y, 0.55f, 0.014f) * 0.7f + Ring(d.x + 0.4f * d.y, 0.09f, 0.013f) * 0.7f + Ring(d.x + 0.4f * d.y, 0.135f, 0.004f) * 0.5f; var c = new Color(1, 1, 1.02f) * Mathf.Clamp01(l + 0.003f); c.a = 1; return c;
        }
        /// <summary>骨架看到的环境：黑底硬灯，深色金属才有镜面感。</summary>
        public static Color Chrome(Vector3 d)
        {
            float a = Mathf.Atan2(d.x, d.z) / (2 * Mathf.PI) + 0.5f, l = Lamp(d, new Vector3(0.45f, 0.85f, 0.2f), 0.5f, 0.16f) * 2.6f + Lamp(d, new Vector3(-0.5f, 0.8f, -0.2f), 0.5f, 0.12f) * 2.2f + Ring(d.y, 0.3f, 0.035f) * (Mathf.Repeat(a * 4, 1) < 0.6f ? 1.5f : 0.2f) + Ring(d.y, -0.22f, 0.02f) * 0.6f; float g = d.y > 0 ? 0.09f + 0.34f * d.y * d.y : 0.055f + 0.09f * Mathf.Pow(1 + d.y, 6); var c = new Color(g, g * 1.06f, g * 1.16f) + new Color(1, 1.01f, 1.03f) * l; c.a = 1; return c;
        }
    }
}
