using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>不带皮肤的新枪模（M7、M14）：只换外形。近远两层，规则和 StormGun 的通透枪一样，按枪在画面里的大小切换；局内一律用简化版。模型由 建模/m7.py、m14.py 生成。</summary>
    internal class PlainGun : MonoBehaviour
    {
        /// <summary>打开的枪的型号，从设置里读。</summary>
        public static readonly HashSet<int> On = new HashSet<int>();
        /// <summary>外壳不透明时看不见的零件，不画。</summary>
        private static readonly HashSet<string> Inner = new HashSet<string> { "sear", "recoil", "hammer", "rounds", "follower", "magspring" }; private static readonly HashSet<string> InMag = new HashSet<string> { "shell_mag", "rounds", "follower", "magspring" };
        private class Part { public string Name; public Vector3 Pivot; public Mesh Mesh; public int[] Groups; public Vector3[] P, N; public Vector2[] U; public int[][] T; }
        private class Model { public JObject Sheet; public Dictionary<string, string[]> Slots; public List<Part> Near, Far; }
        private class Rig { public GameObject Root; public bool Far; public Transform Bolt, Charge, Mag, Trigger; public Vector3 BoltAt, ChargeAt, MagAt; }
        private static Dictionary<int, string> files; private static readonly Dictionary<int, Model> made = new Dictionary<int, Model>(); private static readonly Dictionary<int, Task> coming = new Dictionary<int, Task>(); private static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        public int Type, Triangles, FarTriangles; public bool Distant; public float BoltBack, MagDown; private ItemAgent_Gun gun; private readonly List<Rig> rigs = new List<Rig>(); private readonly List<Renderer> hidden = new List<Renderer>(); private readonly List<GameObject> added = new List<GameObject>(); private float slide, pull, travel, handle; private bool follow, dead; /// <summary>换好了没有。没好之前原来的枪照常显示。</summary>
        public bool Ready { get; private set; }

        /// <summary>每 0.1 秒看一次手里的枪。装了皮肤就让开。</summary>
        public static void Tick(ItemAgent_Gun g, bool skinned)
        {
            var p = g.GetComponent<PlainGun>(); bool want = !skinned && On.Contains(g.Item.TypeID); if (!want) { if (p != null) DestroyImmediate(p); return; } if (p != null) return;
            if (!made.TryGetValue(g.Item.TypeID, out var m)) { Fetch(g.Item.TypeID); return; } if (m == null) return; p = g.gameObject.AddComponent<PlainGun>(); p.gun = g; p.Type = g.Item.TypeID; p.Begin();
        }
        /// <summary>摆着看的枪，不是谁手里的。马上返回，模型在后台读，读好再换；没开新枪模时返回空，保持原样。</summary>
        public static PlainGun Put(GameObject on, int type)
        {
            var p = on.GetComponent<PlainGun>(); if (!On.Contains(type) || made.TryGetValue(type, out var m) && m == null) { if (p != null) DestroyImmediate(p); return null; } if (p != null && p.Type == type) return p; if (p != null) DestroyImmediate(p); p = on.AddComponent<PlainGun>(); p.Type = type; p.Begin(); return p;
        }
        private async void Begin()
        {
            try { await Fetch(Type); if (dead || this == null) return; if (!made.TryGetValue(Type, out var m) || m == null) { Destroy(this); return; } await Lag.Spread("搭素枪", Build(m), () => dead || this == null); if (dead || this == null) return; Ready = true; if (gun != null) gun.OnShootEvent += Shot; }
            catch (Exception e) { Debug.LogError("[SkinShop] 新枪模装不上，保留原样：" + e); On.Remove(Type); if (!dead && this != null) DestroyImmediate(this); }
        }
        private static bool Has(string n) => Assembly.GetExecutingAssembly().GetManifestResourceInfo(n + ".gun") != null; private static void Swap(List<Part> on, string n) { foreach (var p in Read(n)) { int i = on.FindIndex(x => x.Name == p.Name); if (i >= 0) on[i] = p; } }
        private static Stream Res(string n) => Assembly.GetExecutingAssembly().GetManifestResourceStream(n + ".gun");
        /// <summary>备好一把枪的素模：文件在后台读，网格和贴图分帧建。结果放进 made，读坏了放空，用原模型。</summary>
        public static Task Fetch(int type) { if (made.ContainsKey(type)) return Task.CompletedTask; if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { made[type] = null; return Task.CompletedTask; } return coming.TryGetValue(type, out var t) ? t : coming[type] = Bring(type); }
        private static async Task Bring(int type)
        {
            Model m = null; try
            {
                bool rich = Config.Now.DiamondStock; m = await Task.Run(() =>
                {
                    lock (made) if (files == null) { var d = new Dictionary<int, string>(); foreach (var n in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.EndsWith(".json.gun"))) d[(int)Text(n.Replace(".gun", ""))["型号"]] = n.Replace(".json.gun", ""); files = d; }
                    if (!files.TryGetValue(type, out var f)) return null; var j = Text(f + ".json"); var o = new Model { Sheet = j, Slots = ((JObject)j["部件"]).Properties().ToDictionary(p => p.Name, p => p.Value.Select(v => (string)v).ToArray()), Near = Read(f + ".bytes", j), Far = Read(f + "_lod.bytes", j) }; if (rich && Has(f + "w.bytes")) { Swap(o.Near, f + "w.bytes"); Swap(o.Far, f + "w_lod.bytes"); } return o;
                });
                if (m != null) { if (type == 787) await Grain(); await Lag.Spread("素枪网格", Meshes(m)); await Lag.Spread("素枪贴图", Pane.Textures()); await Shine.Raise(new[] { -1 }); }
            }
            catch (Exception e) { Debug.LogError("[SkinShop] 新枪模读取失败，用原模型：" + e); m = null; }
            made[type] = m; coming.Remove(type);
        }
        private static IEnumerable<int> Meshes(Model m)
        {
            foreach (var p in m.Near.Concat(m.Far)) { if (p.Mesh != null) continue; var x = new Mesh { name = p.Name, hideFlags = HideFlags.HideAndDontSave, indexFormat = p.P.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = p.P, normals = p.N, uv = p.U, subMeshCount = p.T.Length }; for (int s = 0; s < p.T.Length; s++) x.SetTriangles(p.T[s], s); x.RecalculateTangents(); x.RecalculateBounds(); x.UploadMeshData(true); p.Mesh = x; p.P = p.N = null; p.U = null; p.T = null; yield return 0; }
        }
        static PlainGun() { Shine.Warm(-1); }
        private static JObject Text(string n) { using var r = new StreamReader(Res(n), Encoding.UTF8); return JObject.Parse(r.ReadToEnd()); }
        private static List<Part> Read(string n, JObject sheet = null)
        {
            var seen = new HashSet<string>(sheet?["露出"]?.Select(v => (string)v) ?? new string[0]);      // 外壳有透明处，露出来的零件要画
            using var r = new BinaryReader(Res(n)); if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "DUCKMSH1") throw new Exception("格式不对"); var o = new List<Part>(); Vector3 V() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int c = r.ReadInt32(), i = 0; i < c; i++)
            {
                var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())); var at = V(); int v = r.ReadInt32(), t = r.ReadInt32(); if (Inner.Contains(name) && !seen.Contains(name) || name.StartsWith("frame_")) { r.BaseStream.Seek(v * 33L + t * 4L, SeekOrigin.Current); continue; }
                var P = new Vector3[v]; var N = new Vector3[v]; var U = new Vector2[v]; var T = new int[t]; for (int k = 0; k < v; k++) P[k] = V() - at; for (int k = 0; k < v; k++) N[k] = V(); for (int k = 0; k < v; k++) U[k] = new Vector2(r.ReadSingle(), r.ReadSingle()); var Z = r.ReadBytes(v); for (int k = 0; k < t; k++) T[k] = r.ReadInt32(); bool timber = n.StartsWith("m14") && (name == "shell_stock" || name == "shell_hand");
                for (int k = 0; k < v; k++) U[k] = timber && Z[k] == GunModel.Polymer ? Timber(P[k] + at, N[k]) : Pane.Is(Z[k]) ? Pane.Uv(Z[k], U[k]) : new Vector2((Z[k] + 0.5f) / 16, Cell); var sets = Enumerable.Range(0, t / 3).GroupBy(k => Pane.Is(Z[T[k * 3]]) ? Pane.GroupOf(Z[T[k * 3]]) : -1).OrderBy(g => g.Key).ToArray();
                o.Add(new Part { Name = name, Pivot = at, P = P, N = N, U = U, T = sets.Select(g => g.SelectMany(k => new[] { T[k * 3], T[k * 3 + 1], T[k * 3 + 2] }).ToArray()).ToArray(), Groups = sets.Select(g => g.Key).ToArray() });
            }
            return o;
        }
        private static Color K(float v) => new Color(v, v * 1.04f, v * 1.08f, 1);
        private static Color PalC(int i, int type) => i switch { GunModel.Paint => K(0.44f), GunModel.Steel => K(0.56f), GunModel.Polymer => type == 654 || type == 653 ? new Color(0.43f, 0.47f, 0.28f) : new Color(0.33f, 0.32f, 0.3f), GunModel.Dark => K(0.05f), GunModel.Trim => type == 787 ? K(0.42f) : new Color(0.62f, 0.56f, 0.46f), Crystal.Brass => new Color(0.8f, 0.6f, 0.3f), _ => K(0.5f) };
        private static Color PalM(int i, int type) => i switch { GunModel.Paint => new Color(0.6f, 1, 1, 0.38f), GunModel.Polymer => new Color(0, 1, 1, type == 787 ? 0.42f : 0.3f), GunModel.Dark => new Color(0, 1, 1, 0.2f), _ => new Color(1, 1, 1, 0.6f) };
        /// <summary>按分区给颜色：一张 16 格的小贴图，不用展开大贴图。</summary>
        private static Material Mat(Material src, int type)
        {
            bool walnut = type == 787; var key = walnut ? "wood" : type == 654 || type == 653 ? "olive" : "plain"; if (mats.TryGetValue(key, out var m) && m != null) return m; Texture2D Tex(bool lin, Func<int, Color> f) { var t = new Texture2D(16, 1, TextureFormat.RGBA32, false, lin) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; for (int i = 0; i < 16; i++) t.SetPixel(i, 0, f(i)); t.Apply(false, true); return t; }
            var c = walnut ? woodC : Tex(false, i => PalC(i, type)); var g = walnut ? woodM : Tex(true, i => PalM(i, type));
            m = new Material(src) { hideFlags = HideFlags.HideAndDontSave }; m.SetTexture("_MainTex", c); m.SetTexture("_MetallicSmoothness", g); m.SetTexture("_NormalMap", null); m.SetTexture("_EmissionMap", null); m.SetColor("_Tint", Color.white); m.SetColor("_MaskTint", Color.white); m.SetFloat("_Metallic", 1); m.SetFloat("_Smoothness", 1); m.SetColor("_EmissionColor", Color.black); return mats[key] = m;
        }

        /// <summary>木纹贴图占上面大半张，最下面一条是分区颜色。</summary>
        private const float Cell = 0.02f, Low = 0.06f; private Material[] gems; private readonly List<UnityEngine.Object> trash = new List<UnityEngine.Object>();
        private static Vector2 Timber(Vector3 p, Vector3 n) { float u = Mathf.InverseLerp(-0.36f, 0.79f, p.z), v = Mathf.Abs(n.x) > 0.55f ? (n.x > 0 ? 0.02f : 0.52f) + Mathf.Clamp01((p.y + 0.13f) / 0.33f) * 0.46f : (n.y > 0 ? 0.3f : 0.1f) + (p.x + 0.04f) * 1.4f; return new Vector2(u, Low + (1 - Low) * v); }
        private static Texture2D woodC, woodM;
        /// <summary>胡桃木：年轮沿枪身走，枪托那头起波浪花纹，夹细长的深色导管；深处颜色红，亮处偏蜜色。旧枪油亮，纹理深的地方暗哑。</summary>
        private static (Color32[] c, Color32[] g) Paint(Func<int, Color> pal, Func<int, Color> met)
        {
            var c = new Color32[W * H]; var g = new Color32[W * H]; int low = (int)(H * Low * 0.8f); float No(float x, float y) => Mathf.PerlinNoise(x + 40, y + 70);
            System.Threading.Tasks.Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; if (y < low) { c[i] = pal(x * 16 / W); g[i] = met(x * 16 / W); continue; } float u = x / (float)W * 7, v = y / (float)H * 6, butt = Mathf.Clamp01(1 - u / 2.6f);
                    float warp = (No(u * 0.55f, v * 0.8f) - 0.5f) * (1.5f + 2.6f * butt) + (No(u * 1.9f, v * 1.7f) - 0.5f) * 0.4f * (0.4f + butt), r = (v + warp) * 4.4f, ring = Mathf.Repeat(r, 1); ring = ring < 0.8f ? ring / 0.8f : (1 - ring) / 0.2f; ring = ring * ring * (0.6f + 0.6f * No(Mathf.Floor(r) * 3.1f, 1));
                    float fibre = No(u * 5, v * 95) * 0.6f + No(u * 13, v * 190) * 0.4f, pore = Mathf.Clamp01((No(u * 7, v * 130 + 9) - 0.7f) * 6), curl = Mathf.Pow(No(u * 9 + v * 1.4f, v * 0.7f + 5), 2) * butt, tone = No(u * 0.4f + 3, v * 0.5f);
                    float k = Mathf.Clamp01(0.62f - ring * 0.42f + (fibre - 0.5f) * 0.34f + curl * 0.55f + (tone - 0.5f) * 0.4f - pore * 0.32f); var col = Color.Lerp(new Color(0.15f, 0.066f, 0.03f), new Color(0.63f, 0.36f, 0.17f), k); c[i] = col; g[i] = new Color(0, 1, 1, 0.42f + 0.22f * k - 0.2f * pore);
                }
            });
            return (c, g);
        }
        private const int W = 2048, H = 1024; private static Texture2D Board(Color32[] px, bool lin) { using var lag = Lag.Do("木纹贴图"); var t = new Texture2D(W, H, TextureFormat.RGBA32, true, lin) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 }; t.SetPixels32(px); t.Apply(true, true); return t; }
        /// <summary>木纹在后台算，两张图各占一帧。</summary>
        private static async Task Grain() { if (woodM != null) return; var (c, g) = await Task.Run(() => Paint(i => PalC(i, 787), i => PalM(i, 787))); woodC ??= Board(c, false); await Task.Yield(); woodM ??= Board(g, true); await Task.Yield(); }

        private IEnumerable<int> Build(Model m)
        {
            travel = (float)m.Sheet["枪机行程"]; handle = (float)m.Sheet["拉机柄行程"]; follow = (bool)m.Sheet["拉机柄随枪机"]; var body = (string)m.Sheet["主体"]; var olds = GetComponentsInChildren<MeshRenderer>(true).Where(r => m.Slots.ContainsKey(r.name)).ToArray(); var main = olds.FirstOrDefault(r => r.name == body); if (main == null) throw new Exception("找不到原枪身，结构变了"); var mat = Mat(main.sharedMaterial, Type); var done = new List<Rig>(); yield return 0;
            foreach (var r in olds)
            {
                // 新部件挂在原部件下面，游戏按有没有装配件来显示隐藏时会一起变
                var box = new GameObject("~model").transform; box.SetParent(r.transform, false); box.localPosition = r.transform.InverseTransformPoint(transform.position); box.localRotation = Quaternion.Inverse(r.transform.rotation) * transform.rotation; var ls = r.transform.lossyScale; var rs = transform.lossyScale; box.localScale = new Vector3(rs.x / ls.x, rs.y / ls.y, rs.z / ls.z); added.Add(box.gameObject); box.gameObject.SetActive(false);
                foreach (bool far in new[] { false, true })
                {
                    var root = new GameObject("~building").transform; /* 搭好才改名 */ root.SetParent(box, false); var q = new Rig { Root = root.gameObject, Far = far }; done.Add(q);
                    foreach (var n in m.Slots[r.name])
                    {
                        var p = (far ? m.Far : m.Near).FirstOrDefault(x => x.Name == n); if (p == null) continue; var t = new GameObject("~" + n) { layer = r.gameObject.layer }.transform; bool mag = InMag.Contains(n) && q.Mag != null; t.SetParent(mag ? q.Mag : root, false); t.localPosition = mag ? p.Pivot - q.MagAt : p.Pivot;
                        t.gameObject.AddComponent<MeshFilter>().sharedMesh = p.Mesh; var mr = t.gameObject.AddComponent<MeshRenderer>(); mr.sharedMaterials = p.Groups.Select(g => g < 0 ? mat : (gems ??= Pane.Materials(main.sharedMaterial, trash))[g]).ToArray(); mr.renderingLayerMask = r.renderingLayerMask; mr.reflectionProbeUsage = ReflectionProbeUsage.Simple; mr.probeAnchor = Shine.Anchor(-1); /* 金属和漆面照的是影棚灯，不然俯视角里糊成黑块 */ if (r.gameObject.activeInHierarchy) { int k = Enumerable.Range(0, p.Mesh.subMeshCount).Sum(s => (int)p.Mesh.GetIndexCount(s)) / 3; if (far) FarTriangles += k; else Triangles += k; }
                        switch (n) { case "bolt": q.Bolt = t; q.BoltAt = p.Pivot; break; case "charge": q.Charge = t; q.ChargeAt = p.Pivot; break; case "mag": q.Mag = t; q.MagAt = p.Pivot; break; case "trigger": q.Trigger = t; break; }
                        yield return 0;
                    }
                }
            }
            foreach (var q in done) if (q.Root != null) q.Root.name = q.Far ? "~far" : "~near"; rigs.AddRange(done); foreach (var r in olds) if (r != null) { r.enabled = false; hidden.Add(r); } foreach (var b in added) if (b != null) b.SetActive(true); Pick(); Show();
        }
        private void Shot() { slide = pull = 1; }
        /// <summary>画面里枪有多小，不是单看距离。局内俯视永远是远的一层，背包立绘复制的也是它。</summary>
        private void Pick() { if (FirstPerson.Holds(gun)) { Distant = false; return; } var lm = Here.Level; if (lm != null && lm.IsRaidMap && !(GunAct.Now != null && GunAct.Now.Inspecting)) { Distant = true; return; } var cam = Fx.Eye(); if (cam == null) return; float size = Vector3.Distance(cam.transform.position, transform.position) * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2); Distant = size > (Distant ? 1.8f : 2.2f); }
        private void Show() { foreach (var q in rigs) if (q.Root != null && q.Root.activeSelf != (q.Far == Distant)) q.Root.SetActive(q.Far == Distant); }
        private void LateUpdate()
        {
            if (!Ready) return; Shine.Dim(false); float dt = Time.deltaTime; slide = Mathf.MoveTowards(slide, 0, dt / 0.085f); pull = Mathf.MoveTowards(pull, 0, dt / 0.16f); float back = slide * slide * (3 - 2 * slide), drop = 0, rack = 0; bool gone = false;
            if (gun != null) { var p = gun.GetReloadProgress(); if (p.inProgress && p.total > 0) { float t = p.current / p.total; drop = t < 0.3f ? Mathf.SmoothStep(0, 1, t / 0.3f) : t < 0.6f ? 1 : Mathf.SmoothStep(1, 0, (t - 0.6f) / 0.18f); gone = t > 0.3f && t < 0.6f; if (t > 0.82f) { rack = Mathf.Sin(Mathf.Clamp01((t - 0.82f) / 0.16f) * Mathf.PI); back = Mathf.Max(back, rack); } } }
            BoltBack = back * travel; MagDown = drop * 0.2f; Pick(); Show();
            foreach (var q in rigs)
            {
                if (q.Far != Distant || q.Root == null) continue; if (q.Bolt != null) q.Bolt.localPosition = q.BoltAt + Vector3.back * BoltBack; if (q.Charge != null) q.Charge.localPosition = q.ChargeAt + Vector3.back * (follow ? BoltBack : rack * handle); if (q.Trigger != null) q.Trigger.localRotation = Quaternion.Euler(-pull * 13, 0, 0);
                if (q.Mag != null) { q.Mag.localPosition = q.MagAt + new Vector3(0, -0.2f, 0.05f) * drop; q.Mag.localRotation = Quaternion.Euler(drop * 16, 0, 0); q.Mag.localScale = gone ? Vector3.zero : Vector3.one; }
            }
        }
        private void OnDestroy() { dead = true; if (gun != null) gun.OnShootEvent -= Shot; foreach (var r in hidden) if (r != null) r.enabled = true; foreach (var g in added) if (g != null) DestroyImmediate(g); foreach (var t in trash) if (t != null) Destroy(t); }
    }
}
