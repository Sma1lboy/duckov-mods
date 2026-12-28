using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>
    /// 鸭棚工坊的改装台。台面、台沿、两只臂都是离线烘好的，每组灯一层，叠起来就是最后的光；哪组灯多亮、什么颜色随时能改。
    /// 形状是一张按深度立起来的浮雕网格，从抽枪那台镜头看过去和真模型一样。两个影棚里各摆一份，动作完全同步：一边放黑枪，一边放成品。
    /// 坐标：X 右，Y 上，Z 往里，台面在 Y=0，原点是圆台中心。
    /// </summary>
    internal class Bench
    {
        private const int GW = 256, GH = 144; private readonly Stage[] st; public readonly Transform[] Root = new Transform[2]; private readonly List<UnityEngine.Object> trash; private static Shader flat;
        private Vector3[] pos; private float[] along; private readonly Color32[] work = new Color32[(GW + 1) * (GH + 1)], ringC = new Color32[(GW + 1) * (GH + 1)]; private byte[] shCold, shRing, shLamp; private float[] irCold, irRing, irLamp; private Mesh mCold, mRing, mLamp, mWork; private Material cold, ring, lamp, spot; private readonly float sCold, sRing, sLamp, sWork;
        public Arm A { get; private set; } public Arm B { get; private set; }
        // ---- 灯：过场每一帧填 ----
        /// <summary>冷光多亮；暖顶灯多亮。</summary>
        public float Cold = 1, Lamp; public Color LampC = Color.white; /// <summary>台边一圈灯：颜色（含亮度），从右往左亮到哪（0 全灭，1 全亮），亮到以后换成的第二种颜色和它走到哪。</summary>
        public Color Ring, Ring2; public float RingAt, Ring2At;
        /// <summary>会动的光：在台面上照亮一块。</summary>
        public struct Pool { public Vector3 At; public Color C; public float R; } public readonly List<Pool> Pools = new List<Pool>(); private bool worked;

        public Bench(Stage a, Stage b, List<UnityEngine.Object> trash)
        {
            st = new[] { a, b }; this.trash = trash; for (int i = 0; i < 2; i++) { Root[i] = new GameObject("bench").transform; Root[i].SetParent(st[i].transform, false); }
            pos = Relief("台.深", GW, GH, Kit.N("台幅"), new[] { 0f, 1, 0, 1 }); along = pos.Select(p => Mathf.Clamp01(0.5f - p.x / 1.84f)).ToArray(); sCold = Kit.N("台.冷"); sRing = Kit.N("台.灯圈"); sLamp = Kit.N("台.顶灯"); sWork = Kit.N("台.平"); irCold = Kit.Floats("照.冷"); irRing = Kit.Floats("照.灯圈"); irLamp = Kit.Floats("照.顶灯");
            cold = Mat(Kit.Tex("台.冷"), 1, 0, 2600, true); ring = Mat(Kit.Tex("台.灯圈"), 1, 1, 2601); lamp = Mat(Kit.Tex("台.顶灯"), 1, 1, 2602); spot = Mat(Kit.Tex("台.平"), 1, 1, 2603);
            }
        /// <summary>剩下的一格做一件：四层台面、两只臂。</summary>
        public IEnumerable<int> Steps() { Mesh One(Material x) { using (Lag.Do("搭台面")) { var m = Sheet(pos, GW, GH); Both("台", m, x); return m; } } mCold = One(cold); yield return 0; mRing = One(ring); yield return 0; mLamp = One(lamp); yield return 0; mWork = One(spot); yield return 0; using (Lag.Do("搭臂")) A = new Arm(this, "臂A"); yield return 0; using (Lag.Do("搭臂")) B = new Arm(this, "臂B"); yield return 0; using (Lag.Do("台面第一次着色")) { Gun(0); Sync(); } yield return 0; }
        /// <summary>两边各摆一片。</summary>
        internal MeshRenderer[] Both(string n, Mesh m, Material x, Transform[] on = null)
        {
            var o = new MeshRenderer[2]; for (int i = 0; i < 2; i++) { var g = new GameObject(n) { layer = st[i].Layer }; g.transform.SetParent(on != null ? on[i] : Root[i], false); g.AddComponent<MeshFilter>().sharedMesh = m; var r = o[i] = g.AddComponent<MeshRenderer>(); r.sharedMaterial = x; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            return o;
        }
        /// <summary>不受场景灯影响的一层。队列都要在 2500 以后：排在前面会先写深度，把底下的台面挡成黑块。from、to 是混合方式：1,0 盖上去；1,1 加亮；5,10 半透明；5,1 按透明度加亮；0,3 压暗。</summary>
        internal Material Mat(Texture t, int from, int to, int queue, bool solid = false) { var x = Make(t, from, to, queue, solid); trash.Add(x); return x; }
        internal static Material Make(Texture t, int from, int to, int queue, bool solid = false)
        {
            if (flat == null) flat = Shader.Find("Universal Render Pipeline/Particles/Unlit"); var x = new Material(flat) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue }; x.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); x.SetOverrideTag("RenderType", "Transparent"); x.SetFloat("_Surface", 1); x.SetFloat("_SrcBlend", from); x.SetFloat("_DstBlend", to); x.SetFloat("_SrcBlendAlpha", 1); x.SetFloat("_DstBlendAlpha", to == 0 ? 0 : 1); x.SetFloat("_ZWrite", solid ? 1 : 0); x.SetFloat("_Cull", 0); x.SetTexture("_BaseMap", t); x.SetColor("_BaseColor", Color.white); return x;
        }
        internal Mesh Sheet(Vector3[] p, int gw, int gh)
        {
            var uv = new Vector2[p.Length]; var tri = new int[gw * gh * 6]; for (int y = 0, i = 0; y <= gh; y++) for (int x = 0; x <= gw; x++, i++) uv[i] = new Vector2(x / (float)gw, y / (float)gh); for (int y = 0, k = 0; y < gh; y++) for (int x = 0; x < gw; x++) { int a = y * (gw + 1) + x, b = a + gw + 1; tri[k++] = a; tri[k++] = b; tri[k++] = a + 1; tri[k++] = a + 1; tri[k++] = b; tri[k++] = b + 1; }
            var white = new Color32[p.Length]; for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255); var m = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = p.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = p, uv = uv, colors32 = white, triangles = tri }; m.MarkDynamic(); m.RecalculateBounds(); trash.Add(m); return m;
        }
        // ---- 镜头 ----
        private static float El => Kit.N("仰角") * Mathf.Deg2Rad; public static Vector3 Dir => new Vector3(0, Mathf.Sin(El), -Mathf.Cos(El)); public static Vector3 Look => new Vector3(0, 0, (float)Kit.Num["看"][1]); public static float Far => Kit.N("距离"); public static float Fov => Kit.N("视角");
        private static readonly Vector3 right = Vector3.right; private static Vector3 Eye => Look + Dir * Far; private static Vector3 Up => Vector3.Cross(-Dir, right);
        /// <summary>按烘焙那台镜头，把每个格点推到它的深度上。box 是只烘了画面的哪一块：左右下上。</summary>
        internal static Vector3[] Relief(string n, int gw, int gh, float over, float[] box)
        {
            var z = Kit.Floats(n); float v = Mathf.Tan(Fov * Mathf.Deg2Rad / 2) * over, h = v * 16 / 9; var o = new Vector3[z.Length]; Vector3 e = Eye, f = -Dir, u = Up; for (int y = 0, i = 0; y <= gh; y++) for (int x = 0; x <= gw; x++, i++) { float sx = Mathf.Lerp(box[0], box[1], x / (float)gw) * 2 - 1, sy = Mathf.Lerp(box[2], box[3], y / (float)gh) * 2 - 1; o[i] = e + (f + right * (sx * h) + u * (sy * v)) * z[i]; } return o;
        }
        /// <summary>台面上一点现在有多亮：给印在上面的字用，字才和台面在同一片光里。</summary>
        public Color At(Vector3 p)
        {
            var d = p - Eye; float z = Vector3.Dot(d, -Dir), v = Mathf.Tan(Fov * Mathf.Deg2Rad / 2) * Kit.N("台幅"), h = v * 16 / 9; int x = Mathf.Clamp(Mathf.RoundToInt((Vector3.Dot(d, right) / z / h + 1) / 2 * GW), 0, GW), y = Mathf.Clamp(Mathf.RoundToInt((Vector3.Dot(d, Up) / z / v + 1) / 2 * GH), 0, GH), i = y * (GW + 1) + x, k = i * 3;
            float c = Cold * shCold[i] / 255f, l = Lamp * shLamp[i] / 255f; var r = Beam(along[i]) * (shRing[i] / 255f); var o = new Color(irCold[k] * c + irLamp[k] * l * LampC.r + irRing[k] * r.r, irCold[k + 1] * c + irLamp[k + 1] * l * LampC.g + irRing[k + 1] * r.g, irCold[k + 2] * c + irLamp[k + 2] * l * LampC.b + irRing[k + 2] * r.b); foreach (var q in Pools) o += q.C * (Fall(p, q) / sWork); return o;
        }
        private static float Fall(Vector3 p, Pool q) { float dx = p.x - q.At.x, dz = p.z - q.At.z, k = (dx * dx + dz * dz) / (q.R * q.R); return k > 6 ? 0 : Mathf.Exp(-k); }
        private Color Beam(float t) => Color.Lerp(Ring * Mathf.Clamp01((RingAt * 1.15f - t) / 0.15f), Ring2, Mathf.Clamp01((Ring2At * 1.15f - t) / 0.15f));
        /// <summary>台上摆的是哪把枪：换成它的影子。0 是空台子。</summary>
        public void Gun(int type)
        {
            byte[] Sh(string k) { string n = "影." + type + "." + k; if (Kit.Has(n)) return Kit.Bytes(n); var o = new byte[pos.Length]; for (int i = 0; i < o.Length; i++) o[i] = 255; return o; } shCold = Sh("冷"); shRing = Sh("灯圈"); shLamp = Sh("顶灯"); var c = new Color32[pos.Length]; for (int i = 0; i < c.Length; i++) { byte b = shCold[i]; c[i] = new Color32(b, b, b, 255); } mCold.colors32 = c; for (int i = 0; i < c.Length; i++) { byte b = shLamp[i]; c[i] = new Color32(b, b, b, 255); } mLamp.colors32 = c; was = (-1, -1, Color.clear, Color.clear);
        }
        private (float a, float b, Color c, Color d) was;
        /// <summary>把灯的状态写进画面。</summary>
        public void Sync()
        {
            cold.SetColor("_BaseColor", Flat(Color.white * (sCold * Cold))); lamp.SetColor("_BaseColor", Flat(LampC * (sLamp * Lamp))); float top = Mathf.Max(0.001f, Mathf.Max(Ring.maxColorComponent, Ring2.maxColorComponent)); ring.SetColor("_BaseColor", Flat(Color.white * (sRing * top))); var now = (RingAt, Ring2At, Ring, Ring2);
            if (!now.Equals(was)) { was = now; for (int i = 0; i < ringC.Length; i++) { var c = Beam(along[i]) * (shRing[i] / 255f / top); ringC[i] = new Color32(B8(c.r), B8(c.g), B8(c.b), 255); } mRing.colors32 = ringC; }
            if (Pools.Count > 0 || worked)
            {
                worked = Pools.Count > 0; float hot = 0.001f; foreach (var q in Pools) hot = Mathf.Max(hot, q.C.maxColorComponent); spot.SetColor("_BaseColor", Flat(Color.white * hot)); for (int i = 0; i < work.Length; i++) { float r = 0, g = 0, b = 0; foreach (var q in Pools) { float k = Fall(pos[i], q); if (k <= 0) continue; r += q.C.r * k; g += q.C.g * k; b += q.C.b * k; } work[i] = new Color32(B8(r / hot), B8(g / hot), B8(b / hot), 255); } mWork.colors32 = work;
            }
            A.Sync(this); B.Sync(this);
        }
        /// <summary>顶点色在这个着色器里直接相乘，不做伽马转换；这里只夹住范围。</summary>
        private static byte B8(float v) => (byte)(Mathf.Clamp01(v) * 255); internal static Color Flat(Color c) { c.a = 1; return c; } /// <summary>灯芯很亮，颜色先压纯一点，冲到顶才还是橙的、蓝的，不发黄发青。</summary>
        internal static Color Deep(Color c) => new Color(Mathf.Pow(c.r, 1.5f), Mathf.Pow(c.g, 1.5f), Mathf.Pow(c.b, 1.5f));
        internal Color RingNow(float x) => Beam(Mathf.Clamp01(0.5f - x / 1.84f));

        /// <summary>一只臂。原点在枪身中线、台面高度，只会平移。</summary>
        internal class Arm
        {
            private readonly Transform[] t = new Transform[2]; private readonly Material[] m; private readonly float[] s; /// <summary>门架里那条灯：颜色带亮度，黑的就是没亮。</summary>
            public Color Strip = Color.black; private readonly MeshRenderer[] glow, flare; private readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock(); public Vector3 At = new Vector3(0, 9, 0); /// <summary>头上那条灯多亮。</summary>
            public float Led; /// <summary>读数臂往里挪一点，灯口正好在枪身中线上方，枪的下半边和弹匣还看得见。</summary>
            public Vector3 Over; public const float Reach = 0.095f; public Color LedC = Color.white; private readonly string n;
            public Arm(Bench b, string n)
            {
                this.n = n; var (gw, gh) = Kit.Size(n + ".深"); gw--; gh--; var p = Relief(n + ".深", gw, gh, Kit.N("臂幅"), Kit.Num[n + "框"].Select(v => (float)v).ToArray()); var mesh = b.Sheet(p, gw, gh); for (int i = 0; i < 2; i++) { t[i] = new GameObject(n).transform; t[i].SetParent(b.Root[i], false); }
                var k = n == "臂B" ? new[] { "冷", "灯圈", "顶灯", "灯条" } : new[] { "冷", "灯圈", "顶灯" }; m = new Material[k.Length]; s = new float[k.Length]; for (int i = 0; i < k.Length; i++) { s[i] = Kit.N(n + "." + k[i]); m[i] = b.Mat(Kit.Tex(n + "." + k[i]), 5, i == 0 ? 10 : 1, 3020 + i); b.Both(n, mesh, m[i], t); } var dot = b.Mat(Fx.Dot, 5, 1, 3024); glow = b.Both("led", Fx.QuadMesh, dot, t); flare = b.Both("led", Fx.QuadMesh, dot, t);
                bool head = n == "臂A"; if (head) Over = new Vector3(0, 0, Reach); foreach (var g in glow) { g.transform.localPosition = head ? new Vector3(0, 0.143f, -0.157f) : new Vector3(0, 0.150f, -0.300f); g.transform.localRotation = Quaternion.LookRotation(-Dir); g.transform.localScale = head ? new Vector3(0.20f, 0.030f, 1) : Vector3.zero; } foreach (var g in flare) { g.transform.localPosition = head ? new Vector3(0, 0.143f, -0.159f) : new Vector3(0, 0.13f, -0.05f); g.transform.localRotation = Quaternion.LookRotation(-Dir); g.transform.localScale = head ? Vector3.zero : new Vector3(0.0f, 0.0f, 1); }
            }
            public void Sync(Bench b)
            {
                bool on = At.y < 1.2f && Mathf.Abs(At.x) < 1.6f; foreach (var x in t) { if (x.gameObject.activeSelf != on) x.gameObject.SetActive(on); x.localPosition = At + Over; } if (!on) return; m[0].SetColor("_BaseColor", Flat(Color.white * (s[0] * 0.30f * Mathf.Lerp(0.35f, 1, b.Cold)))); m[1].SetColor("_BaseColor", Flat(b.RingNow(At.x) * s[1])); m[2].SetColor("_BaseColor", Flat(b.LampC * (s[2] * 0.38f * b.Lamp))); if (m.Length > 3) m[3].SetColor("_BaseColor", Flat(Deep(Strip) * (s[3] * 0.48f))); foreach (var (g, k) in new[] { (glow, 1.1f), (flare, 0.8f) }) { mpb.SetColor("_BaseColor", Flat(LedC * (Led * k))); foreach (var r in g) r.SetPropertyBlock(mpb); }
            }
        }

        // ---- 枪在台上怎么摆 ----
        private struct Seat { public float K, Zc, Yc, X, Y, Turn; } private static readonly Dictionary<int, Seat> seats = new Dictionary<int, Seat> { [238] = new Seat { K = 1.14f, Zc = 0.205f, Yc = 0.075f, X = 0.02f, Y = 0.005f, Turn = -5 }, [788] = new Seat { K = 1.08f, Zc = 0.20f, Yc = 0.075f, X = 0.02f, Y = 0.005f, Turn = -5 }, [787] = new Seat { K = 0.90f, Zc = 0.352f, Yc = 0.09f, X = 0.02f, Y = 0, Turn = -5 }, [654] = new Seat { K = 1.14f, Zc = 0.005f, Yc = 0.075f, X = 0.02f, Y = 0.005f, Turn = -5 } };
        private static Seat Of(int type, float z0, float z1) => seats.TryGetValue(type, out var s) ? s : new Seat { K = 1.2f / Mathf.Max(0.3f, z1 - z0), Zc = (z0 + z1) / 2, Yc = 0.075f, X = 0.02f, Y = 0.005f, Turn = -5 };
        /// <summary>放倒，枪口朝左，左侧朝上。数和烘影子时用的一样。z0、z1 是这把枪的两头，没登记的枪按它们居中。</summary>
        public static void Lay(Transform g, int type, float z0, float z1) { var s = Of(type, z0, z1); var r = Quaternion.AngleAxis(-s.Turn, Vector3.up) * Quaternion.LookRotation(Vector3.left, Vector3.forward); g.localScale = Vector3.one * s.K; g.localRotation = r; g.localPosition = new Vector3(s.X, 0.024f + 0.034f * s.K, s.Y) - r * ((new Vector3(0, -0.06f, -0.21f) + new Vector3(0, s.Yc, s.Zc)) * s.K); }
        /// <summary>枪托、枪口在台面上的 x。</summary>
        public static (float butt, float muzzle) Ends(int type, float z0, float z1) { var s = Of(type, z0, z1); return (s.X - (z0 - s.Zc) * s.K, s.X - (z1 - s.Zc) * s.K); }
    }

    /// <summary>印在台面上的一行字：字模贴在台面上，跟着透视，一个角一个角地吃台面的光。</summary>
    internal class Print
    {
        private const int NX = 8, NY = 2; private readonly Bench b; private readonly Mesh mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave }; private readonly MeshRenderer[] r; private Vector3 at; private readonly float high, wide; private readonly List<Vector3> v = new List<Vector3>(); private readonly List<Vector2> uv = new List<Vector2>(); private readonly List<Color> c = new List<Color>(); private readonly List<int> tri = new List<int>(); private string shown = ""; private float end;
        /// <summary>漆的颜色；自己发多少光（刚落下时是烫的）；从左往右露到哪，0 到 1；整体透明度。</summary>
        public Color Paint = new Color(0.80f, 0.80f, 0.78f); public float Hot, Open = 1, Alpha = 1, Burn; public float Wide => end; /// <summary>填了就以这个 x 居中。</summary>
        public float? Mid; public float Left => at.x;
        /// <summary>at 是左下角，high 是字高，wide 是最多多宽，超了整行缩小。</summary>
        public Print(Bench b, Vector3 at, float high, float wide, List<UnityEngine.Object> trash, int queue = 2620) { this.b = b; this.at = at; this.high = high; this.wide = wide; trash.Add(mesh); mesh.MarkDynamic(); r = b.Both("print", mesh, b.Mat(Kit.Tex("字"), 5, 10, queue)); }
        /// <summary>keys 是一个个字模的名字；step 大于 0 时每格一样宽，数字滚动不会抖。</summary>
        public void Say(string id, IEnumerable<string> keys, float step = 0)
        {
            if (id == shown) return; shown = id; v.Clear(); uv.Clear(); tri.Clear(); var all = Kit.Num["字"]; float W = Kit.Tex("字").width, H = Kit.Tex("字").height, x = 0; var boxes = keys.Select(k => all[k]).Where(k => k != null).Select(k => k.Select(q => (float)q).ToArray()).ToArray(); float Adv(float[] q) => step > 0 ? q[2] < q[3] * 0.4f ? step * 0.5f : step : q[2] / q[3] + 0.04f; float sum = boxes.Sum(Adv), h = high * Mathf.Min(1, wide / Mathf.Max(0.01f, sum * high)); if (Mid is float mid) at.x = mid - sum * h / 2;
            foreach (var q in boxes)
            {
                float w = q[2] / q[3], a = Adv(q), x0 = x + (step > 0 ? (a - w) / 2 : 0); int n = v.Count; for (int j = 0; j <= NY; j++) for (int i = 0; i <= NX; i++) { float s = i / (float)NX, t = j / (float)NY; v.Add(at + new Vector3((x0 + w * s) * h, 0, t * h)); uv.Add(new Vector2((q[0] + q[2] * s) / W, 1 - (q[1] + q[3] * (1 - t)) / H)); }
                for (int j = 0; j < NY; j++) for (int i = 0; i < NX; i++) { int k = n + j * (NX + 1) + i; tri.Add(k); tri.Add(k + NX + 1); tri.Add(k + 1); tri.Add(k + 1); tri.Add(k + NX + 1); tri.Add(k + NX + 2); } x += a;
            }
            end = x * h; mesh.Clear(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds(); Sync(); /* 换字和上色要在同一格，不然这一格的颜色是乱的 */
        }
        public void Sync()
        {
            bool on = v.Count > 0 && Alpha > 0.01f && Open > 0; foreach (var x in r) if (x.enabled != on) x.enabled = on; if (!on) return; c.Clear(); foreach (var p in v) { var l = b.At(p) * 4.2f; l += new Color(0.10f, 0.11f, 0.12f); l *= 1 / Mathf.Max(1, l.maxColorComponent / 1.1f); float gone = Open * (end + 0.03f) - (p.x - at.x), heat = Burn > 0 ? Burn * (Open < 1 ? Mathf.Exp(-Mathf.Max(0, gone) / 0.16f) : 0.35f) : 0; var k = new Color(Paint.r * (l.r + Hot) + heat, Paint.g * (l.g + Hot) + heat * 0.72f, Paint.b * (l.b + Hot) + heat * 0.42f, Alpha); if (Open < 1) k.a *= Mathf.Clamp01((Open * (end + 0.03f) - (p.x - at.x)) / 0.02f); c.Add(k); } mesh.SetColors(c);
        }
        public void Drop() { foreach (var x in r) if (x != null) UnityEngine.Object.Destroy(x.gameObject); }
    }
}
