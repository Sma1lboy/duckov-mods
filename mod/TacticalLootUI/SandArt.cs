using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>
    /// 沙盘的底图和数据，由「沙盘/建模.py」「沙盘/打包.py」算出来，嵌在 dll 里。读盘和解压在后台，显卡贴图一帧只建一张，进了基地就备好，打开页面时不用等。
    /// </summary>
    internal static class SandArt
    {
        /// <summary>底图的大小，画布单位。中间 2560 宽是 16:9 看到的，两边只有更宽的屏幕才露出来。</summary>
        public const float W = 1440f * 64 / 27, H = 1440;
        public sealed class Place { public string Key, Scene; public Vector2 At, R, Tag, Beacon; }
        /// <summary>路线上的一点。Seen：没被树和房子挡住。Kind：g 地上，z 滑索，s 水路，w 传送。</summary>
        public struct Pt { public Vector2 P; public float Seen; public char Kind; }
        public static readonly Dictionary<string, Place> Places = new Dictionary<string, Place>(); public static readonly Dictionary<string, List<Pt>> Routes = new Dictionary<string, List<Pt>>(); public static readonly List<Vector2> Glints = new List<Vector2>(), Lamps = new List<Vector2>();
        public static Texture2D Map { get; private set; } public static Texture2D Fog { get; private set; } public static Texture2D Mist { get; private set; }
        public static bool Ready => Mist != null; public static bool Listed { get; private set; } public static float Worst { get; private set; }
        private static Stream Res(string file) => typeof(SandArt).Assembly.GetManifestResourceStream("where." + file); public static bool Exists => typeof(SandArt).Assembly.GetManifestResourceInfo("where.map.txt") != null;
        private sealed class Raw { public int W, H, Mips; public byte[] Data; }
        private static Task<Raw> job; private static int step;

        /// <summary>地点和路线，几十 KB，用到时直接读。</summary>
        public static void List()
        {
            if (Listed) return; float F(string s) => float.Parse(s, CultureInfo.InvariantCulture); Vector2 V(string x, string y) => new Vector2(F(x) * W, F(y) * H);
            using var list = new StreamReader(Res("map.txt")); string line; while ((line = list.ReadLine()) != null)
            {
                var p = line.Split(' '); if (p[0] == "place") Places[p[1]] = new Place { Key = p[1], Scene = p[2], At = V(p[3], p[4]), R = V(p[5], p[6]), Tag = V(p[7], p[8]), Beacon = V(p[9], p[10]) };
                else if (p[0] == "route") { var l = new List<Pt>(); for (int i = 2; i + 3 < p.Length; i += 4) l.Add(new Pt { P = V(p[i], p[i + 1]), Seen = F(p[i + 2]), Kind = p[i + 3][0] }); Routes[p[1]] = l; }
                else if (p[0] == "glint") Glints.Add(V(p[1], p[2])); else if (p[0] == "lamp") Lamps.Add(V(p[1], p[2]));
            }
            Listed = true;
        }
        /// <summary>每帧叫一次，一次最多建一张贴图。没有显卡时什么都不做。</summary>
        public static void Warm()
        {
            if (step > 2 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return; var name = step == 0 ? "map" : step == 1 ? "fog" : "mist";
            if (job == null) { var f = name + ".bin"; job = Task.Run(() => Read(f)); return; }
            if (!job.IsCompleted) return; var done = job; job = null; if (done.IsFaulted) { step = 9; Debug.LogError("[TacticalLootUI] 沙盘底图读不出来: " + done.Exception.InnerException); return; }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var r = done.Result; int now = step; step = 9; /* 建到一半出错就别每帧再试 */ var t = new Texture2D(r.W, r.H, TextureFormat.BC7, r.Mips, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = now == 2 ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 1, name = "TL_where_" + name }; t.LoadRawTextureData(r.Data); t.Apply(false, true);
            if (now == 0) Map = t; else if (now == 1) Fog = t; else Mist = t; step = now + 1; Worst = Mathf.Max(Worst, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000f / System.Diagnostics.Stopwatch.Frequency);
        }
        private static Raw Read(string path)
        {
            using var f = Res(path) ?? throw new FileNotFoundException(path); using var b = new BinaryReader(f); var r = new Raw { W = b.ReadInt32(), H = b.ReadInt32(), Mips = b.ReadInt32(), Data = new byte[b.ReadInt32()] }; using var z = new DeflateStream(f, CompressionMode.Decompress); int n = 0, k; while (n < r.Data.Length && (k = z.Read(r.Data, n, r.Data.Length - n)) > 0) n += k;
            if (n != r.Data.Length) throw new InvalidDataException(path); return r;
        }

        // ---- 云雾用的噪声：开头算一张，之后只取样 ----
        private const int N = 128; private static float[] cloud;
        private static void Bake()
        {
            cloud = new float[N * N]; var rnd = new System.Random(5); float lo = 9, hi = -9;
            for (int o = 0, c = 4; o < 5; o++, c *= 2) { var g = new float[c * c]; for (int i = 0; i < g.Length; i++) g[i] = (float)rnd.NextDouble(); float a = Mathf.Pow(0.5f, o); for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float u = x * c / (float)N, v = y * c / (float)N; int i = (int)u, j = (int)v; u -= i; v -= j; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); int i1 = (i + 1) % c, j1 = (j + 1) % c; cloud[y * N + x] += a * Mathf.Lerp(Mathf.Lerp(g[j * c + i], g[j * c + i1], u), Mathf.Lerp(g[j1 * c + i], g[j1 * c + i1], u), v); } }
            foreach (var q in cloud) { lo = Mathf.Min(lo, q); hi = Mathf.Max(hi, q); } for (int i = 0; i < cloud.Length; i++) cloud[i] = (cloud[i] - lo) / (hi - lo);
        }
        /// <summary>0 到 1 的云，横竖每隔 1 重复一次。</summary>
        public static float Cloud(float x, float y)
        {
            if (cloud == null) Bake(); x = (x - Mathf.Floor(x)) * N; y = (y - Mathf.Floor(y)) * N; int i = (int)x, j = (int)y; float u = x - i, v = y - j; i &= N - 1; j &= N - 1; int i1 = (i + 1) & (N - 1), j1 = (j + 1) & (N - 1); return Mathf.Lerp(Mathf.Lerp(cloud[j * N + i], cloud[j * N + i1], u), Mathf.Lerp(cloud[j1 * N + i], cloud[j1 * N + i1], u), v);
        }
    }

    /// <summary>铺满底图的一张细网格，每个点自己有颜色和透明度。雾、薄云、压暗都用它，不需要自己的着色器。</summary>
    internal sealed class Sheet : MaskableGraphic
    {
        public const int NX = 129, NY = 55; public static readonly Vector2[] At = new Vector2[NX * NY]; public readonly Color32[] Tone = new Color32[NX * NY]; private readonly Vector2[] uv = new Vector2[NX * NY]; private Mesh mesh; private Texture tex; private float tile = 1; public override Texture mainTexture => tex != null ? tex : s_WhiteTexture;
        static Sheet() { for (int j = 0; j < NY; j++) for (int i = 0; i < NX; i++) At[j * NX + i] = new Vector2(i / (NX - 1f) * SandArt.W, j / (NY - 1f) * SandArt.H); }
        public static Sheet Make(string name, Transform parent, float tile = 1) { var s = Ui.Node(name, parent).At(0, 0, SandArt.W, SandArt.H).gameObject.AddComponent<Sheet>(); s.raycastTarget = false; s.tile = tile; s.Build(); return s; }
        public void Skin(Texture t) { if (tex == t) return; tex = t; SetMaterialDirty(); }
        private void Build()
        {
            var v = new Vector3[NX * NY]; var q = new int[(NX - 1) * (NY - 1) * 6]; for (int i = 0; i < v.Length; i++) { v[i] = new Vector3(At[i].x, -At[i].y); Tone[i] = new Color32(255, 255, 255, 0); } int n = 0;
            for (int j = 0; j < NY - 1; j++) for (int i = 0; i < NX - 1; i++) { int a = j * NX + i, b = a + NX; bool flip = ((i + j) & 1) == 1; /* 斜边交替，渐变不会都往一个方向偏 */ q[n++] = a; q[n++] = a + 1; q[n++] = flip ? b : b + 1; q[n++] = flip ? a + 1 : a; q[n++] = b + 1; q[n++] = b; }
            mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "TL_sheet" }; mesh.MarkDynamic(); mesh.vertices = v; mesh.triangles = q; Slide(0, 0); mesh.colors32 = Tone;
        }
        /// <summary>贴图往旁边滑，单位是一整张。</summary>
        public void Slide(float dx, float dy) { for (int i = 0; i < uv.Length; i++) uv[i] = tile == 1 ? new Vector2(At[i].x / SandArt.W, At[i].y / SandArt.H) /* 贴图第一行就是画面最上面 */ : new Vector2(At[i].x / SandArt.H * tile + dx, -At[i].y / SandArt.H * tile * 1.6f + dy); mesh.uv = uv; }
        public void Paint() { mesh.colors32 = Tone; canvasRenderer.SetMesh(mesh); }
        protected override void UpdateGeometry() { if (mesh != null) canvasRenderer.SetMesh(mesh); }
        protected override void OnDestroy() { base.OnDestroy(); if (mesh != null) Destroy(mesh); }
    }

    /// <summary>从基地画出去的一条路。沿路长出来，被树和房子挡住的地方不画；水上、空中是一段一段的。</summary>
    internal sealed class Trail : MaskableGraphic
    {
        private List<SandArt.Pt> pts; private readonly List<float> along = new List<float>(); private float total, shown; private Color tone = Color.white; private float width = 7;
        public static Trail Make(Transform parent) { var t = Ui.Node("trail", parent).At(0, 0, SandArt.W, SandArt.H).gameObject.AddComponent<Trail>(); t.raycastTarget = false; return t; }
        public void Set(List<SandArt.Pt> p, Color c) { tone = c; if (p != pts) { pts = p; along.Clear(); total = 0; shown = 0; if (p != null) for (int i = 0; i < p.Count; i++) { if (i > 0) total += (p[i].P - p[i - 1].P).magnitude; along.Add(total); } } SetVerticesDirty(); }
        /// <param name="k">画到全程的几分之几。</param><param name="w">线宽，底图单位。</param>
        public void Grow(float k, float w) { k = Mathf.Clamp01(k); if (Mathf.Abs(k - shown) < 0.0005f && Mathf.Abs(w - width) < 0.05f) return; shown = k; width = w; SetVerticesDirty(); }
        public Vector2 End => pts == null || pts.Count == 0 ? Vector2.zero : pts[pts.Count - 1].P; public bool Any => pts != null && pts.Count > 1;
        protected override void OnPopulateMesh(VertexHelper h) { h.Clear(); if (!Any || shown <= 0) return; Line(h, new Color(0.01f, 0.06f, 0.055f, 0.55f), width * 2.1f); Line(h, tone, width); }
        private void Line(VertexHelper h, Color c, float w)
        {
            float to = total * shown, half = w / 2, soft = Mathf.Max(1.2f, w * 0.16f); int last = -1; var v = UIVertex.simpleVert;
            for (int i = 0; i < pts.Count; i++)
            {
                float d = along[i]; bool tip = d >= to; var p = pts[i].P; if (tip && i > 0) p = Vector2.Lerp(pts[i - 1].P, p, Mathf.InverseLerp(along[i - 1], d, to));
                var dir = pts[Mathf.Min(i + 1, pts.Count - 1)].P - pts[Mathf.Max(i - 1, 0)].P; if (dir.sqrMagnitude < 1e-6f) dir = Vector2.right; dir.Normalize(); var n = new Vector2(-dir.y, dir.x);
                float a = c.a * Smooth(i); if (pts[i].Kind != 'g') a *= Mathf.SmoothStep(0, 1, Mathf.Clamp01((Mathf.PingPong(d / 15f, 1) - 0.3f) * 5)); a *= Mathf.Clamp01(d / 16f); int b = h.currentVertCount;
                foreach (var (o, k) in new[] { (-half - soft, 0f), (-half, 1f), (half, 1f), (half + soft, 0f) }) { var q = p + n * o; v.position = new Vector3(q.x, -q.y); v.color = new Color(c.r, c.g, c.b, a * k); h.AddVert(v); }
                if (last >= 0) for (int j = 0; j < 3; j++) { h.AddTriangle(last + j, b + j, b + j + 1); h.AddTriangle(last + j, b + j + 1, last + j + 1); } last = b; if (tip) break;
            }
        }
        /// <summary>挡住和露出之间过渡一小段，不会一截一截地断。</summary>
        private float Smooth(int i) { float s = 0; for (int k = -2; k <= 2; k++) s += pts[Mathf.Clamp(i + k, 0, pts.Count - 1)].Seen; return s / 5; }
    }
}
