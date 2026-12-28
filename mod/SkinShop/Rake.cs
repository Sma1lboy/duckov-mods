using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>
    /// 枪身上会动的光。游戏的枪身材质只认一盏平行光，扫描头这种贴着枪走的光照不上去，所以在枪外面再叠一层只加亮的皮：
    /// 每个点该多亮事先算进贴图坐标，光往哪走只要挪贴图，不花每帧的时间。同一把枪算一次，黑枪和成品共用。
    /// </summary>
    internal class Rake
    {
        public enum Kind { /// <summary>台上：扫描头底下那一段。</summary>
            Lamp, /// <summary>展示：一道斜光扫过枪身。</summary>
            Sweep, /// <summary>展示：布景从背后打过来的边光。</summary>
            Rim, /// <summary>展示：垫在透明壳背面的光，壳是乘法透光，背后亮它才亮。</summary>
            Plate, /// <summary>展示：枪口上方来的主光，往枪托那边慢慢弱下去，枪身才有起伏。</summary>
            Key }
        private const float Span = 1.6f; private static readonly Dictionary<int, Rake> all = new Dictionary<int, Rake>(); private readonly Mesh[] mesh = new Mesh[3]; private Mesh body;
        public static bool Has(int type) => all.TryGetValue(type, out var r) && r.mesh[2] != null;

        /// <summary>照着已经摆在台上的枪算。读网格要回显卡取，一帧取一块；算在后台。</summary>
        public static async Task Of(int type, Transform gun)
        {
            if (all.ContainsKey(type) || !busy.Add(type)) return; try { await Make(type, gun); } finally { busy.Remove(type); }
        }
        private static readonly HashSet<int> busy = new HashSet<int>(); public static bool Busy(int type) => busy.Contains(type);
        private static async Task Make(int type, Transform gun)
        {
            var had = new HashSet<(Mesh, Vector3)>(); var parts = new List<(MeshRead m, Matrix4x4 to)>(); foreach (var f in gun.GetComponentsInChildren<MeshFilter>()) { if (gun == null) return; var r = f.GetComponent<MeshRenderer>(); if (r == null || !r.enabled || r.forceRenderingOff || f.sharedMesh == null || !had.Add((f.sharedMesh, gun.InverseTransformPoint(f.transform.position)))) continue; /* 透明壳一块料画好几层，只算一次 */ var to = gun.worldToLocalMatrix * f.transform.localToWorldMatrix; MeshRead m; using (Lag.Do("读枪身")) m = MeshRead.Of(f.sharedMesh); if (m != null) parts.Add((m, to)); await Task.Yield(); if (gun == null) return; }
            var seat = new GameObject("seat").transform; Bench.Lay(seat, type, -0.32f, 0.74f); var lay = seat.localToWorldMatrix; UnityEngine.Object.Destroy(seat.gameObject); var show = Matrix4x4.Rotate(Quaternion.AngleAxis(6, Vector3.forward) * Quaternion.Euler(0, -86, 0)); int n = 0, k = 0; foreach (var p in parts) { n += p.m.P.Length; k += p.m.T.Length; } if (n == 0) return; float fat = 0.0004f;
            var P = new Vector3[n]; var T = new int[k]; var N = new Vector3[n]; var tan = new Vector4[n]; var skin = new Vector2[n]; var uv = new[] { new Vector2[n], new Vector2[n], new Vector2[n] }; Vector3 hTable = (Vector3.up + Bench.Dir).normalized, hShow = new Vector3(-0.3f, 0.9f, -0.5f).normalized, view = new Vector3(0, 0.1f, -1).normalized, from = new Vector3(0.5f, 0.62f, 0.6f).normalized;
            await Task.Run(() =>
            {
                int a = 0, t = 0; foreach (var (m, to) in parts)
                {
                    for (int i = 0; i < m.P.Length; i++) { var q = to.MultiplyPoint3x4(m.P[i]); var d = to.MultiplyVector(m.N[i]).normalized; P[a + i] = q + d * fat; N[a + i] = d; tan[a + i] = GunModel.Tangent(d); float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y), az = Mathf.Abs(d.z); skin[a + i] = (ax >= ay && ax >= az ? new Vector2(q.z, q.y) : ay >= az ? new Vector2(q.z, q.x + 0.37f) : new Vector2(q.x + 0.21f, q.y)) * 2.4f; var x = lay.MultiplyPoint3x4(q); var nt = lay.MultiplyVector(d).normalized; uv[0][a + i] = new Vector2(0.5f + (x.x + nt.x * 0.035f) / Span, 0.5f + 0.5f * Vector3.Dot(nt, hTable)); x = show.MultiplyPoint3x4(q); var ns = show.MultiplyVector(d).normalized; uv[1][a + i] = new Vector2(0.5f + (x.x * 0.92f + x.y * 0.5f + ns.x * 0.06f) / Span, 0.5f + 0.5f * Vector3.Dot(ns, hShow)); uv[2][a + i] = new Vector2(0.5f, Mathf.Pow(1 - Mathf.Abs(Vector3.Dot(ns, view)), 1.2f) * Mathf.Clamp01(Vector3.Dot(ns, from) * 1.1f + 0.1f)); }
                    for (int i = 0; i < m.T.Length; i++) T[t++] = m.T[i] + a; a += m.P.Length;
                }
            });
            var o = new Rake(); for (int i = 0; i < 3; i++) { using (Lag.Do("枪身光")) { var g = o.mesh[i] = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32, vertices = P, uv = uv[i], triangles = T }; g.UploadMeshData(true); } await Task.Yield(); } using (Lag.Do("毛坯网格")) { o.body = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32, vertices = P, normals = N, tangents = tan, uv = skin, triangles = T }; o.body.UploadMeshData(true); } await Task.Yield(); all[type] = o; Debug.Log($"[SkinShop] {type} 枪身光 {n} 点");
        }
        /// <summary>一把枪上的一层光。着色器不认贴图平移，所以光动一下就把这张 256×64 的小图重写一遍，不到十分之一毫秒。</summary>
        public class Beam
        {
            private const int W = 256, H = 64; private readonly Material m; private readonly Texture2D t; private readonly Kind kind; private readonly Color32[] px = new Color32[W * H]; private readonly float[] near = new float[W], wide = new float[W]; private float was = 99, wasW, wasK, wasR; private readonly float[] cut = new float[W]; private readonly MeshRenderer r; /// <summary>灯两边散开多远，1 是原样；Keep 是整把枪一直留着的亮度，不跟灯走。</summary>
            public float Wide = 1, Keep; /// <summary>光只落在灯两边这么远以内，再远一点都没有；0 是不限。门架的颜色用它，黑枪才不会整把发红。</summary>
            public float Reach;
            public Beam(Kind k, Material m, Texture2D t, MeshRenderer r, float side) { kind = k; this.m = m; this.t = t; this.r = r; if (k == Kind.Plate) { for (int x = 0; x < W; x++) { float u = ((x + 0.5f) / W - 0.5f) * Span, g = 0.30f + 0.70f * Mathf.Exp(-(u + 0.05f) * (u + 0.05f) / 0.05f); for (int y = 0; y < H; y++) { byte v = (byte)(g * (0.55f + 0.45f * Mathf.Sin((y + 0.5f) / H * Mathf.PI)) * 255); px[y * W + x] = new Color32(v, v, v, 255); } } t.SetPixels32(px); t.Apply(); } else if (k == Kind.Key) { for (int x = 0; x < W; x++) { float u = ((x + 0.5f) / W - 0.5f) * Span, g = Mathf.Exp(-(u + side) * (u + side) / 0.14f); for (int y = 0; y < H; y++) { float c = Mathf.Clamp01((y + 0.5f) / H * 2 - 1); byte v = (byte)(255 * g * (0.05f + 0.30f * c * c + 0.45f * Mathf.Pow(c, 10))); px[y * W + x] = new Color32(v, v, v, 255); } } t.SetPixels32(px); t.Apply(); } else if (k == Kind.Rim) { for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { byte v = (byte)(y * 255 / (H - 1)); px[y * W + x] = new Color32(v, v, v, 255); } t.SetPixels32(px); t.Apply(); } else At(9); Tone(Color.black); }
            /// <summary>按人眼的明暗存，暗处才有足够多的级，不会一刀切开。</summary>
            private static byte G(float v) => (byte)(Mathf.Pow(Mathf.Clamp01(v), 1 / 2.2f) * 255 + 0.5f);
            public void Tone(Color c) { bool on = c.maxColorComponent > 0.004f; if (r != null && r.enabled != on) r.enabled = on; if (!on) return; c.a = 1; m.SetColor("_BaseColor", c); }
            /// <summary>光走到哪：台上是 x，展示时是画面里从左到右。</summary>
            public void At(float at)
            {
                if (kind >= Kind.Rim || Mathf.Abs(at - was) < 0.0005f && wasW == Wide && wasR == Reach && Mathf.Abs(wasK - Keep) < 0.002f || t == null) return; was = at; wasW = Wide; wasK = Keep; wasR = Reach; bool lamp = kind == Kind.Lamp; for (int x = 0; x < W; x++) { float u = ((x + 0.5f) / W - 0.5f) * Span - at, edge = Mathf.Clamp01(Mathf.Min(x, W - 1 - x) / 6f), away = Reach > 0 ? Mathf.Clamp01(1 - Mathf.Abs(u) / Reach) : 1; cut[x] = away * away * (3 - 2 * away); if (lamp) { float q = 1 + u * u / (0.085f * 0.085f); near[x] = 1 / (q * q) * edge; wide[x] = (1 / (1 + u * u / 0.028f) * Mathf.Exp(-u * u / 0.16f)) * edge; /* 离灯越远越暗，慢慢没下去 */ } else { near[x] = (Mathf.Exp(-u * u / 0.0022f) + 0.35f * Mathf.Exp(-(u + 0.13f) * (u + 0.13f) / 0.0005f)) * edge; wide[x] = Mathf.Exp(-u * u / 0.02f) * edge; } }
                for (int y = 0; y < H; y++) { float c = (y + 0.5f) / H * 2 - 1, f = Mathf.Clamp01(c), a = lamp ? 0.028f * f + 0.17f * Mathf.Pow(f, 10) + 0.75f * Mathf.Pow(f, 55) : 0.05f + 0.42f * Mathf.Pow(f, 4), b = lamp ? 0.012f * f + 0.022f * Mathf.Pow(f, 8) + 0.15f * Mathf.Pow(f, 60) + 0.018f * Mathf.Exp(-(c - 0.22f) * (c - 0.22f) / 0.02f) : 0.06f * f * f, rest = lamp ? 0.004f * Mathf.Exp(-(c - 0.25f) * (c - 0.25f) / 0.03f) + 0.045f * Mathf.Pow(f, 60) + Keep * (0.004f + 0.035f * f * f * f + 0.17f * Mathf.Pow(f, 14) + 0.85f * Mathf.Pow(f, 50)) : 0; /* 没照到的地方留一点轮廓 */ for (int x = 0; x < W; x++) { byte v = G((near[x] * a + wide[x] * b * Wide + rest) * cut[x]); px[y * W + x] = new Color32(v, v, v, 255); } }
                t.SetPixels32(px); t.Apply(false);
            }
        }
        /// <summary>套在一把枪上。没算好就返回空，少一层光而已。</summary>
        public static Beam Put(int type, Transform gun, Kind kind, int layer, List<UnityEngine.Object> trash, float side = 0)
        {
            if (gun == null || !all.TryGetValue(type, out var r)) return null; int i = kind == Kind.Lamp ? 0 : kind == Kind.Rim ? 2 : 1; var g = new GameObject("光") { layer = layer }; g.transform.SetParent(gun, false); g.AddComponent<MeshFilter>().sharedMesh = r.mesh[i]; var x = g.AddComponent<MeshRenderer>(); x.shadowCastingMode = ShadowCastingMode.Off; x.receiveShadows = false; x.lightProbeUsage = LightProbeUsage.Off; x.reflectionProbeUsage = ReflectionProbeUsage.Off; var t = new Texture2D(256, 64, TextureFormat.RGBA32, false, kind != Kind.Lamp && kind != Kind.Sweep) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; var m = Bench.Make(t, 1, 1, kind == Kind.Plate ? 2606 : kind == Kind.Lamp ? 3012 : 3030 + i); /* 扫描光排在臂（3020 起）前面，灯头才盖得住底下的枪 */ if (kind == Kind.Plate) m.SetFloat("_Cull", 1); trash.Add(m); trash.Add(t); x.sharedMaterial = m; return new Beam(kind, m, t, x, side);
        }
        // ---- 扫过以后的枪：同一个外形，看得清的旧钢，拉丝、油渍、划痕都在；越旧划得越多 ----
        /// <summary>摆一把扫过的。贴图在后台画，画好自己换上去。</summary>
        public static Transform Bare(int type, Material src, float wear, Stage st, List<UnityEngine.Object> trash, out Beam lamp, out Material steel)
        {
            lamp = null; steel = null; if (src == null || !all.TryGetValue(type, out var r) || r.body == null) return null; var g = new GameObject("扫过的枪"); g.transform.SetParent(st.transform, false); var b = new GameObject("body") { layer = st.Layer }; b.transform.SetParent(g.transform, false); b.AddComponent<MeshFilter>().sharedMesh = r.body; var x = b.AddComponent<MeshRenderer>(); x.shadowCastingMode = ShadowCastingMode.Off; x.reflectionProbeUsage = ReflectionProbeUsage.Simple; x.probeAnchor = Shine.Anchor(Crystal.ProbeMetal + 3); var m = steel = Crystal.Blank(src, trash); x.sharedMaterial = m; lamp = Put(type, g.transform, Kind.Lamp, st.Layer, trash); _ = Paint(m, wear, trash); return g.transform;
        }
        private static async Task Paint(Material m, float wear, List<UnityEngine.Object> trash)
        {
            const int S = 1024; var (c, g, e) = await Task.Run(() => Steel(S, wear)); for (int i = 0; i < 3; i++) { if (m == null) return; using (Lag.Do("毛坯贴图")) { var t = new Texture2D(S, S, TextureFormat.RGBA32, true, i == 1) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 6 }; t.SetPixels32(i == 0 ? c : i == 1 ? g : e); t.Apply(true, true); trash.Add(t); m.SetTexture(i == 0 ? "_MainTex" : i == 1 ? "_MetallicSmoothness" : "_EmissionMap", t); } await Task.Yield(); }
        }
        private static (Color32[], Color32[], Color32[]) Steel(int S, float wear)
        {
            var rnd = new System.Random(11); float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); var line = new float[S]; for (int i = 0; i < S; i++) line[i] = R(0, 1); var cut = new float[S * S];
            int many = Mathf.RoundToInt(Mathf.Lerp(130, 950, Mathf.Clamp01(wear))); for (int i = 0; i < many; i++) { float x = R(0, S), y = R(0, S), ang = R(0, 1) < 0.7f ? R(-0.35f, 0.35f) : R(-1.5f, 1.5f), len = R(18, 60) * (R(0, 1) < 0.2f ? 3.5f : 1), deep = R(0.35f, 1), bend = R(-0.004f, 0.004f); int wide = R(0, 1) < 0.35f + 0.3f * wear ? 3 : 2; for (float t = 0; t < len; t++) { float k = deep * Mathf.Sqrt(Mathf.Sin(t / len * Mathf.PI)); x += Mathf.Cos(ang); y += Mathf.Sin(ang); ang += bend; for (int w = 0; w < wide; w++) { int at = (((int)y + w) % S + S) % S * S + ((int)x % S + S) % S; if (k > cut[at]) cut[at] = k; } } }
            var c = new Color32[S * S]; var g = new Color32[S * S]; var e = new Color32[S * S]; /* 自己亮的只有划痕和拉丝，底子不亮，不然整把一片灰 */ Parallel.For(0, S, new ParallelOptions { MaxDegreeOfParallelism = 2 }, y =>
            {
                for (int x = 0; x < S; x++) { float u = x / (float)S, v = y / (float)S, wrap = Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v)) * 8, blot = Mathf.PerlinNoise(u * 7 + 3, v * 7 + 9) * 0.6f + Mathf.PerlinNoise(u * 23, v * 23 + 5) * 0.4f, stain = Mathf.Clamp01((blot - 0.62f + 0.22f * wear) * 4) * Mathf.Clamp01(wrap), brush = line[y] * 0.6f + Mathf.PerlinNoise(x * 0.02f, y * 0.7f) * 0.4f, k = cut[y * S + x]; float s = Mathf.Lerp(0.25f + 0.09f * brush, 0.10f, stain * 0.75f); s = Mathf.Lerp(s, 0.95f, k * 0.9f); c[y * S + x] = new Color(s * 0.97f, s, s * 1.05f, 1); g[y * S + x] = new Color(0.85f, 1, 1, Mathf.Clamp01(0.58f + 0.10f * brush - 0.26f * stain + 0.18f * k)); float w = 0.06f + 0.16f * brush * brush * (1 - stain) + 0.75f * k * k; e[y * S + x] = new Color(w * 0.95f, w, w * 1.06f, 1); }
            }); return (c, g, e);
        }
        /// <summary>展示时枪身上的全套光。宣传页和过场共用。</summary>
        public class Coat
        {
            private readonly Beam brim, sweep, plate, key; private readonly Color through; private readonly float edge; /// <summary>枪有多白。白枪底光要压低，不然一片平。</summary>
            public readonly float Pale; /// <summary>过场里描边和正面补光收窄，黑的地方才黑得下去；宣传页照旧是 1。</summary>
            public float Lean = 1;
            public static float PaleOf(Look l) => l.Line == Core.Lines.Storm ? Mathf.Clamp01((Style.Of(l).Steel.grayscale - 0.35f) * 1.7f) : 0;
            public Coat(int type, Transform gun, Look l, Hall h, int layer, List<UnityEngine.Object> trash)
            {
                brim = Put(type, gun, Kind.Rim, layer, trash); sweep = Put(type, gun, Kind.Sweep, layer, trash); var st = Style.Of(l); if (l.Line == "amber") { plate = Put(type, gun, Kind.Plate, layer, trash); through = Color.Lerp(new Color(1, 0.74f, 0.40f), h.Tint, 0.25f) * 0.72f; } else if (l.Line == "xray") { plate = Put(type, gun, Kind.Plate, layer, trash); through = Color.Lerp(new Color(0.75f, 0.92f, 1), h.Tint, 0.3f) * 0.55f; }
                Pale = PaleOf(l); edge = 1; key = Put(type, gun, Kind.Key, layer, trash, 0.28f);
            }
            /// <summary>turn 是枪从正侧面转开了多少度；swept 是扫光走到哪，0 到 1 之外就没有。</summary>
            public void Sync(Hall h, float lum, float turn, float swept, float bright) { brim?.Tone(h.Edge * (edge * lum * Lean * Lean * Mathf.Clamp01(1.5f - Mathf.Abs(turn) / 45))); plate?.Tone(through * lum); key?.Tone(Color.Lerp(Color.white, h.Tint, 0.12f) * (lum * Lean * (plate != null ? 0.16f : Mathf.Lerp(0.85f, 1.15f, Pale)))); sweep?.At(Mathf.Lerp(-0.85f, 0.85f, swept)); sweep?.Tone(swept >= 0 && swept < 1 ? new Color(1, 0.98f, 0.95f) * bright : Color.black); }
        }
        public static void Clear() { foreach (var r in all.Values) foreach (var m in r.mesh.Append(r.body)) if (m != null) UnityEngine.Object.Destroy(m); all.Clear(); }
    }
}
