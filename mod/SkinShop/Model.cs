using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>自己建的枪模。由 建模/ak103.py 生成，打包在 dll 里；坐标和原枪一致，所以挂点、枪口都对得上。</summary>
    internal class GunModel
    {
        public const byte Paint = 0, Steel = 1, Polymer = 2, Prism = 3, GlowZ = 4, Dark = 5, Trim = 6;
        public class Part { public string Name; public Vector3 Pivot; public MeshRead Mesh; public byte[] Zone; public Mesh[] Groups; internal Mesh[] Half; internal Raw[] Raws; }
        internal class Raw { public Vector3[] v, n; public Vector2[] uv; public Vector4[] tan; public int[] t; }
        public List<Part> Parts = new List<Part>(); public Color32[] Mask; public int MaskSize; private string file; public Sheet Info;
        /// <summary>每把枪一份 json：挂点、枪机行程、原枪部件对应哪些新部件。代码里不写死。</summary>
        public class MagSheet { [JsonProperty("发数")] public int Rounds { get; set; } [JsonProperty("每发转角")] public float Turn { get; set; } [JsonProperty("每发上移")] public float Lift { get; set; } [JsonProperty("簧顶")] public float Top { get; set; } [JsonProperty("簧底")] public float Bottom { get; set; } }
        public class Sheet { [JsonProperty("型号")] public int Type { get; set; } /* 下面三项只给商城用，可以不写：名字空着就用游戏里的；镜头是大图和小图退多远，长枪大一些；顺序小的排前面 */ [JsonProperty("名字")] public string Name { get; set; } [JsonProperty("镜头")] public float Far { get; set; } = 1; [JsonProperty("顺序")] public int Order { get; set; } = 100; /* 用哪一款，编号见 款式.json */ [JsonProperty("款")] public string Line { get; set; } = Core.Lines.Storm; /* 过场沿枪身切段的范围，z 从哪到哪 */ [JsonProperty("切段")] public float[] Cut { get; set; } /* 过场里极品亮相后镜头推到哪：枪根坐标 z、y，米。不写就不推 */ [JsonProperty("亮相")] public float[] Reveal { get; set; } /* 和哪把枪算同一把：不单独上架，那把枪的皮肤它也能穿，模型还是自己的 */ [JsonProperty("并入")] public int Into { get; set; } [JsonProperty("挂点")] public Dictionary<string, float[]> Points { get; set; } [JsonProperty("枪机行程")] public float Travel { get; set; } [JsonProperty("弹匣")] public MagSheet Mag { get; set; } [JsonProperty("主体")] public string Body { get; set; } [JsonProperty("部件")] public Dictionary<string, string[]> Slots { get; set; } }
        private static Dictionary<int, string> files; private static readonly Dictionary<int, Sheet> sheets = new Dictionary<int, Sheet>();
        /// <summary>查皮肤用哪把枪的编号。没写「并入」就是自己。</summary>
        public static int Main(int type) => About(type) is Sheet s && s.Into > 0 ? s.Into : type;
        /// <summary>一把枪的说明，没有就是空。</summary>
        public static Sheet About(int type) { _ = Files; return sheets.TryGetValue(type, out var s) ? s : null; }
        private static Dictionary<int, string> Files { get { if (files != null) return files; files = new Dictionary<int, string>(); Core.Lines.Load(Encoding.UTF8.GetString(Res("款式.json"))); foreach (var n in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.EndsWith(".json") && n != "款式.json")) { var s = JsonConvert.DeserializeObject<Sheet>(Encoding.UTF8.GetString(Res(n))); files[s.Type] = Path.GetFileNameWithoutExtension(n); sheets[s.Type] = s; if (s.Type < Gear.Helmet) Core.Lines.Assign(s.Type, s.Line); } return files; } } private static readonly Dictionary<int, GunModel> made = new Dictionary<int, GunModel>();

        private static readonly Dictionary<int, GunModel> clear = new Dictionary<int, GunModel>(); private bool crystal, lite;
        /// <summary>哪些枪有皮肤：「模型」文件夹里 名.json、名c.bytes、名c_lod.bytes 三样齐、款也认得的都算，加一把枪不用改代码。</summary>
        private static int[] withClear; public static int[] WithClear { get { if (withClear != null) return withClear; var has = new HashSet<string>(Assembly.GetExecutingAssembly().GetManifestResourceNames()); return withClear = Files.Where(f => f.Key < Gear.Helmet && sheets[f.Key].Into == 0 && Core.Lines.Of(f.Key) is Core.Line l && Craft.Of(l.Id) != null && has.Contains(f.Value + "c.bytes") && has.Contains(f.Value + "c_lod.bytes")).Select(f => f.Key).OrderBy(k => sheets[k].Order).ThenBy(k => k).ToArray(); } }
        private static readonly Dictionary<int, System.Threading.Tasks.Task<GunModel>> loading = new Dictionary<int, System.Threading.Tasks.Task<GunModel>>();
        /// <summary>先在后台把模型读好、分好组。等它完成再调 Clear，就不会卡住画面。</summary>
        public static System.Threading.Tasks.Task<GunModel> Warm(int type, bool lite = false)
        {
            int key = lite ? -type : type; if (loading.TryGetValue(key, out var t)) return t; if (!Files.TryGetValue(type, out var f) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return System.Threading.Tasks.Task.FromResult<GunModel>(null); return loading[key] = System.Threading.Tasks.Task.Run(() => { var m = new GunModel { file = f, crystal = true, lite = lite }; m.Load(); return m; });
        }
        /// <summary>通透钻面。lite 是俯视用的简化层。</summary>
        public static GunModel Clear(int type, bool lite = false)
        {
            int key = lite ? -type : type; if (clear.TryGetValue(key, out var m)) return m; if (!Files.TryGetValue(type, out var f) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            try { m = Warm(type, lite).GetAwaiter().GetResult(); m?.Finish(); } catch (Exception e) { Debug.LogError("[SkinShop] 通透枪模读取失败：" + e); m = null; } return clear[key] = m;
        }
        public static GunModel Of(int type)
        {
            if (!Files.TryGetValue(type, out var f) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null; if (made.TryGetValue(type, out var m)) return m; if (!Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains(f + ".bytes")) return made[type] = null;      // 只有钻面、没有旧版的枪
            try { m = new GunModel { file = f }; m.Load(); } catch (Exception e) { Debug.LogError("[SkinShop] 枪模读取失败，退回原模型：" + e); m = null; } return made[type] = m;
        }
        private static byte[] Res(string n) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n) ?? throw new FileNotFoundException(n); using var o = new MemoryStream(); s.CopyTo(o); return o.ToArray(); }

        private void Load()
        {
            Info = JsonConvert.DeserializeObject<Sheet>(Encoding.UTF8.GetString(Res(file + ".json")));
            var r = new BinaryReader(new MemoryStream(Res(file + (crystal ? lite ? "c_lod" : "c" : "") + ".bytes"))); if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "DUCKMSH1") throw new Exception("格式不对");
            T[] Read<T>(int n, int size) where T : struct { var b = r.ReadBytes(n * size); var a = new T[n]; var h = System.Runtime.InteropServices.GCHandle.Alloc(a, System.Runtime.InteropServices.GCHandleType.Pinned); try { System.Runtime.InteropServices.Marshal.Copy(b, 0, h.AddrOfPinnedObject(), b.Length); } finally { h.Free(); } return a; }
            int c = r.ReadInt32(); for (int i = 0; i < c; i++)
            {
                var p = new Part { Name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())), Pivot = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) }; int v = r.ReadInt32(), t = r.ReadInt32();
                p.Mesh = new MeshRead { P = Read<Vector3>(v, 12), N = Read<Vector3>(v, 12), UV = Read<Vector2>(v, 8) }; p.Zone = r.ReadBytes(v); p.Mesh.T = Read<int>(t, 4); p.Raws = Split(p, crystal, lite); Parts.Add(p);
            }
            if (crystal) return; Finish(); var x = new Texture2D(2, 2, TextureFormat.RGBA32, false, true); x.LoadImage(Res(file + "_mask.png")); MaskSize = x.width; Mask = x.GetPixels32(); UnityEngine.Object.Destroy(x);
        }

        /// <summary>按反射图分三组：0 金属和塑料，1 钻面和漆面，2 发光。</summary>
        public static int GroupOf(byte z) => z == Prism || z == Paint ? 1 : z == GlowZ ? 2 : 0;
        private static Raw[] Split(Part p, bool crystal, bool lite)
        {
            int all = crystal ? lite ? Crystal.Groups - 1 : Crystal.Groups : 3; var o = new Raw[all]; var M = p.Mesh; var map = new int[M.P.Length]; for (int g = 0; g < all; g++)
            {
                for (int i = 0; i < map.Length; i++) map[i] = -1; var ids = new List<int>(); var tri = new List<int>(); foreach (var i in M.T) { if (crystal ? g == Crystal.Scuff ? !Crystal.Rubs(p.Zone[i]) : Crystal.GroupOf(p.Zone[i], lite) != g : GroupOf(p.Zone[i]) != g) continue; if (map[i] < 0) { map[i] = ids.Count; ids.Add(i); } tri.Add(map[i]); }
                if (tri.Count == 0) continue; int n = ids.Count; var r = o[g] = new Raw { v = new Vector3[n], n = new Vector3[n], uv = new Vector2[n], tan = crystal ? new Vector4[n] : null, t = tri.ToArray() };
                for (int k = 0; k < n; k++) { int i = ids[k]; r.v[k] = M.P[i] - p.Pivot; r.n[k] = M.N[i]; r.uv[k] = crystal ? g == Crystal.Scuff ? Crystal.SideUv(M.P[i]) : Crystal.Uv(p.Zone[i], M.UV[i], M.P[i], M.N[i], lite) : M.UV[i]; if (crystal) r.tan[k] = Tangent(M.N[i]); }
            }
            return o;
        }
        /// <summary>钻面不用法线贴图，切线随便取一个垂直的就行，省掉很慢的计算。</summary>
        public static Vector4 Tangent(Vector3 n) { var t = Vector3.Cross(Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up, n).normalized; return new Vector4(t.x, t.y, t.z, 1); }
        /// <summary>在主线程上建网格。</summary>
        private void Finish() { using var lag = Lag.Do("建枪模网格"); foreach (var _ in Steps()) { } }
        /// <summary>一次建一个网格，外面想歇就歇。中途又被一口气建完也没事，建过的跳过。</summary>
        private IEnumerable<int> Steps()
        {
            foreach (var p in Parts)
            {
                if (p.Groups != null || p.Raws == null) continue; var raws = p.Raws; var made = p.Half ??= new Mesh[raws.Length]; for (int g = 0; g < raws.Length; g++)
                {
                    var r = raws[g]; if (r == null || made[g] != null) continue; var m = new Mesh { name = p.Name + g, hideFlags = HideFlags.HideAndDontSave, indexFormat = r.v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.vertices = r.v; m.normals = r.n; m.uv = r.uv; m.triangles = r.t; if (r.tan != null) m.tangents = r.tan; else m.RecalculateTangents(); m.RecalculateBounds(); made[g] = m; yield return 0;
                }
                if (p.Groups == null) { p.Groups = made; p.Raws = null; p.Half = null; }
            }
        }
        /// <summary>分帧把一把枪的网格建好，每帧只花几毫秒。等它完成再调 Clear 就不用等。</summary>
        public static async System.Threading.Tasks.Task Prepare(int type, bool lite = false)
        {
            int key = lite ? -type : type; if (clear.ContainsKey(key)) return; var m = await Warm(type, lite); if (m == null) return; await Lag.Spread("分帧建网格", m.Steps());
        }
    }

    /// <summary>只给枪用的反射图。反射探针放在地图外，枪的渲染器把取样点指到那里，场景和鸭子都不受影响。镭射色随视角滑动就靠它。</summary>
    internal static class Shine
    {
        private static readonly Dictionary<int, ReflectionProbe> probes = new Dictionary<int, ReflectionProbe>(); private static Transform root; private static float next;
        /// <summary>key：配色编号，-1 是金属用的中性影棚。</summary>
        public static Transform Anchor(int key)
        {
            if (probes.TryGetValue(key, out var p) && p != null) return p.transform; if (root == null) { var g = new GameObject("SkinShop_Shine"); UnityEngine.Object.DontDestroyOnLoad(g); root = g.transform; }
            var o = new GameObject("probe" + key); o.transform.SetParent(root, false); o.transform.position = new Vector3((key + 1) * 200, -4000, 0); p = o.AddComponent<ReflectionProbe>(); p.mode = ReflectionProbeMode.Custom; p.size = Vector3.one * 60; p.importance = 100; p.customBakedTexture = Cube(key); return (probes[key] = p).transform;
        }
        private static readonly Dictionary<int, ReflectionProbe> soft = new Dictionary<int, ReflectionProbe>();
        /// <summary>同一张反射图，只留三成五。头盔正对俯视镜头，用原来的亮度会像灯泡。</summary>
        public static Transform Soft(int key)
        {
            if (soft.TryGetValue(key, out var p) && p != null) return p.transform; var from = Anchor(key); var o = new GameObject("soft" + key); o.transform.SetParent(root, false); o.transform.position = from.position + Vector3.down * 1000; p = o.AddComponent<ReflectionProbe>(); p.mode = ReflectionProbeMode.Custom; p.size = Vector3.one * 60; p.importance = 100; p.customBakedTexture = probes[key].customBakedTexture; p.intensity = probes[key].intensity * 0.35f; return (soft[key] = p).transform;
        }
        private static readonly Dictionary<int, System.Threading.Tasks.Task<Color[][]>> faces = new Dictionary<int, System.Threading.Tasks.Task<Color[][]>>(); private static int SizeOf(int key) => Crystal.IsMetal(key) ? 192 : 128;
        /// <summary>反射图在后台算。</summary>
        public static System.Threading.Tasks.Task Warm(int key)
        {
            if (faces.TryGetValue(key, out var t)) return t; int n = SizeOf(key); var P = key < 0 || key >= 100 ? null : Palette.All[key]; return faces[key] = System.Threading.Tasks.Task.Run(() =>
            {
                var o = new Color[6][]; for (int f = 0; f < 6; f++)
                {
                    var px = o[f] = new Color[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                        {
                            float u = (x + 0.5f) * 2 / n - 1, v = (y + 0.5f) * 2 / n - 1; var d = (f == 0 ? new Vector3(1, -v, -u) : f == 1 ? new Vector3(-1, -v, u) : f == 2 ? new Vector3(u, 1, v) : f == 3 ? new Vector3(u, -1, -v) : f == 4 ? new Vector3(u, -v, 1) : new Vector3(-u, -v, -1)).normalized;
                            px[y * n + x] = key >= Crystal.ProbeIn ? Crystal.Env(key, d) : P == null ? Metal(d) : Gem(d, P);
                        }
                }
                return o;
            });
        }
        /// <summary>提前把要用的反射图建好，一帧一张，免得搭枪那一下全挤在一起。</summary>
        public static async System.Threading.Tasks.Task Raise(IEnumerable<int> keys) { foreach (int k in keys.Distinct().ToArray()) { if (probes.TryGetValue(k, out var p) && p != null) continue; await Warm(k); await Lag.Spread("分面传反射图", Faces(k)); Anchor(k); } }
        private static readonly Dictionary<int, Cubemap> ready = new Dictionary<int, Cubemap>();
        /// <summary>一次传一面。</summary>
        private static IEnumerable<int> Faces(int key) { yield return 0; if (ready.ContainsKey(key)) yield break; var o = faces[key].GetAwaiter().GetResult(); var c = new Cubemap(SizeOf(key), TextureFormat.RGBAHalf, true) { hideFlags = HideFlags.HideAndDontSave }; for (int f = 0; f < 6; f++) { c.SetPixels(o[f], (CubemapFace)f); yield return 0; } c.Apply(true, true); ready[key] = c; yield return 0; }
        private static Cubemap Cube(int key)
        {
            if (ready.TryGetValue(key, out var had) && had != null) { ready.Remove(key); return had; } using var lag = Lag.Do("反射图"); Warm(key); var o = faces[key].GetAwaiter().GetResult(); var c = new Cubemap(SizeOf(key), TextureFormat.RGBAHalf, true) { hideFlags = HideFlags.HideAndDontSave }; for (int f = 0; f < 6; f++) c.SetPixels(o[f], (CubemapFace)f); c.Apply(true, true); return c;
        }
        private static float Box(Vector3 d, Vector3 at, float w, float h, float soft) { var u = Vector3.Cross(Vector3.up, at).normalized; var v = Vector3.Cross(at, u); float z = Vector3.Dot(d, at); if (z <= 0) return 0; float a = Mathf.Abs(Vector3.Dot(d, u)) / z, b = Mathf.Abs(Vector3.Dot(d, v)) / z; return Mathf.Clamp01((w - a) / soft) * Mathf.Clamp01((h - b) / soft); }
        /// <summary>影棚：深色地面、亮地平线、几块灯箱，金属上才有东西可反。</summary>
        private static Color Metal(Vector3 d)
        {
            float sky = Mathf.SmoothStep(0, 1, d.y * 0.5f + 0.5f), hor = Mathf.Exp(-d.y * d.y * 60); var c = Color.Lerp(new Color(0.07f, 0.065f, 0.065f), new Color(0.55f, 0.6f, 0.68f), sky) + new Color(0.5f, 0.48f, 0.44f) * hor; float l = Box(d, new Vector3(0.5f, 0.75f, 0.45f).normalized, 0.55f, 0.22f, 0.08f) * 3.2f + Box(d, new Vector3(-0.75f, 0.5f, -0.2f).normalized, 0.2f, 0.6f, 0.06f) * 2.8f + Box(d, new Vector3(0.1f, 0.35f, -0.95f).normalized, 0.7f, 0.1f, 0.05f) * 1.6f; c += new Color(1, 0.98f, 0.94f) * l; c.a = 1; return c;
        }
        /// <summary>钻石：大片暗、小片很亮，转动时切面才会一片片闪。镭射是薄薄一层彩虹，压在主色下面。</summary>
        private static Color Gem(Vector3 d, Palette P)
        {
            float a = Mathf.Sin(d.x * 6.1f + d.y * 3.7f) + Mathf.Sin(d.y * 7.3f - d.z * 4.9f + 1.3f) + Mathf.Sin(d.z * 6.7f + d.x * 2.9f + 2.1f), cell = Mathf.SmoothStep(0, 1, (a - 0.1f) / 1.1f), spark = Mathf.SmoothStep(0, 1, (a - 1.75f) / 0.4f); float up = 0.55f + 0.45f * d.y;
            var film = Color.HSVToRGB(Mathf.Repeat(Mathf.Lerp(P.HueA, P.HueB, Mathf.PingPong(d.x * 1.7f + d.y * 2.7f + d.z * 1.3f + 5, 1)), 1), P.Aurora ? 0.8f : 0.62f, 1); var baseC = Color.Lerp(Color.white, P.PrismB, 0.35f); float light = P.Gem.grayscale; var c = Color.Lerp(Color.Lerp(baseC, film, P.Film * 0.8f) * Mathf.Lerp(0.2f, 0.78f, light * light), Color.Lerp(baseC, film, P.Film) * 2.1f, cell) * up + Color.white * (spark * 3f); c.a = 1; return c;
        }
        /// <summary>天黑时反射也要跟着暗，枪不能自己发光。</summary>
        public static float Lum = 1;
        public static void Dim(bool studio)
        {
            if (Time.unscaledTime < next && !studio) return; next = Time.unscaledTime + 0.5f; float k = 1; if (!studio) { var sh = RenderSettings.ambientProbe; float amb = sh[0, 0] * 0.3f + sh[1, 0] * 0.59f + sh[2, 0] * 0.11f; var s = RenderSettings.sun; float sun = s != null && s.isActiveAndEnabled ? s.intensity * s.color.grayscale : 0; k = Mathf.Clamp(0.3f + amb * 0.9f + sun * 0.4f, 0.35f, 1); }
            foreach (var kv in probes) if (kv.Value != null) kv.Value.intensity = Crystal.IsMetal(kv.Key) ? studio ? Mathf.Sqrt(Lum) : Mathf.Max(k, 0.8f) * 1.45f : kv.Key >= Crystal.ProbeIn ? studio ? Mathf.Sqrt(Lum) : Mathf.Max(k, 0.8f) * 1.15f : k; foreach (var kv in soft) if (kv.Value != null && probes.TryGetValue(kv.Key, out var full) && full != null) kv.Value.intensity = full.intensity * 0.35f;      // 钻面靠反光活着，暗处也不能全灭；游戏画面对比很高，金属要多给一些才不会糊成黑块
        }
        public static void Clear() { if (root != null) UnityEngine.Object.Destroy(root.gameObject); probes.Clear(); soft.Clear(); }
    }
}
