using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Motion;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>M14「琥珀」、StG 77「透视」穿在枪上的样子。模型由 建模/relic14.py、relicstg.py 生成；零件层级和名字跟别的枪一样，检视、换弹、开火的动作照常能用。</summary>
    internal class Relic : Skinned
    {
        internal class Part { public string Name; public Vector3 Pivot; public Mesh Solid; public byte[] Zones; public readonly Dictionary<byte, Mesh> Clear = new Dictionary<byte, Mesh>(); }
        private class Model { public Dictionary<string, string[]> Slots, FarSlots; public List<Part> Near, Far; public JObject Sheet; }
        private class Cog { public Transform T; public float Ratio; } private class Rig { public GameObject Root; public bool Far; public Transform Bolt, Charge, Mag, Trigger, Link; public Vector3 BoltAt, ChargeAt, MagAt; public readonly List<Cog> Cogs = new List<Cog>(); }
        private static readonly HashSet<string> InMag = new HashSet<string> { "shell_mag", "frame_mag", "rounds", "follower", "magspring" };
        /// <summary>优品里面不装的零件。</summary>
        private static readonly HashSet<string> Extra = new HashSet<string> { "gear2", "gear3", "gear4", "link", "sear" };
        private static readonly Dictionary<int, Model> made = new Dictionary<int, Model>(); private static readonly Dictionary<int, string> Files = new Dictionary<int, string> { [787] = "m14", [654] = "stg77", [653] = "stg77a1" };
        /// <summary>测试用：局内也显示精细的一层。</summary>
        public static bool Close { get; set; }
        public int FarTriangles; public bool Distant; private ItemAgent_Gun gun; private readonly List<Rig> rigs = new List<Rig>(); private readonly List<Renderer> hidden = new List<Renderer>(); private readonly List<GameObject> added = new List<GameObject>(); private float slide, pull, travel, handle, draw, shotAt = -9; private int shots; private bool follow, up, dead; private Spring turn = new Spring(0, 7.5f, 0.36f); private RelicPaint paint, afar;
        public float Turn => turn.X; public int Steps => shots; public const float Notch = 360f / 44 * 4;

        // ---- 模型：后台整理，主线程只上传网格，每把枪一次 ----
        private class Flat { public string Name; public Vector3 Pivot; public byte[] Zones; public (byte zone, bool clear, Vector3[] p, Vector3[] n, Vector2[] u, Vector4[] tan, int[][] t)[] Sets; }
        private class Cooked { public JObject Sheet; public Dictionary<string, string[]> Slots; public List<Flat> Near, Far; } private static readonly Dictionary<int, System.Threading.Tasks.Task<Cooked>> cooking = new Dictionary<int, System.Threading.Tasks.Task<Cooked>>();
        private static System.Threading.Tasks.Task<Cooked> Cook(int type)
        {
            if (cooking.TryGetValue(type, out var t)) return t; var a = GunModel.Warm(type); var b = GunModel.Warm(type, true); var f = Files[type]; return cooking[type] = System.Threading.Tasks.Task.Run(async () =>
            {
                var near = await a; var far = await b; if (near == null || far == null) return null; using var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(f + ".json"), Encoding.UTF8); var j = JObject.Parse(r.ReadToEnd()); var slots = ((JObject)j["部件"]).Properties().ToDictionary(p => p.Name, p => p.Value.Select(v => (string)v).ToArray());
                return new Cooked { Sheet = j, Slots = slots, Near = near.Parts.Select(p => Sort(new Raw(p), false)).ToList(), Far = Fuse(far.Parts.Select(p => new Raw(p)).ToList(), slots).Select(p => Sort(p, true)).ToList() };
            });
        }
        private class Raw { public string Name; public Vector3 Pivot; public Vector3[] P, N; public byte[] Z; public int[] T; public Raw() { } public Raw(GunModel.Part p) { Name = p.Name; Pivot = p.Pivot; P = p.Mesh.P; N = p.Mesh.N; Z = p.Zone; T = p.Mesh.T; } }
        /// <summary>俯视用的那层：不动的零件合成一块，弹匣里的合成一块，只留枪机和拉机柄单独。</summary>
        private static List<Raw> Fuse(List<Raw> all, Dictionary<string, string[]> slots)
        {
            var o = new List<Raw>(); Raw Join(string name, Vector3 at, IEnumerable<Raw> rs) { var l = rs.ToList(); var t = new List<int>(); int n = 0; foreach (var r in l) { foreach (var i in r.T) t.Add(i + n); n += r.P.Length; } return new Raw { Name = name, Pivot = at, P = l.SelectMany(r => r.P).ToArray(), N = l.SelectMany(r => r.N).ToArray(), Z = l.SelectMany(r => r.Z).ToArray(), T = t.ToArray() }; }
            foreach (var s in slots.Values) { var l = all.Where(r => s.Contains(r.Name)).ToList(); if (!s.Contains("body")) { o.AddRange(l); continue; } var mag = l.FirstOrDefault(r => r.Name == "mag"); if (mag != null) o.Add(Join("mag", mag.Pivot, l.Where(r => r.Name == "mag" || InMag.Contains(r.Name)))); o.AddRange(l.Where(r => r.Name == "bolt" || r.Name == "charge")); o.Add(Join("body", Vector3.zero, l.Where(r => r.Name != "mag" && !InMag.Contains(r.Name) && r.Name != "bolt" && r.Name != "charge"))); } return o;
        }
        private static Flat Sort(Raw r, bool far)
        {
            var by = Enumerable.Range(0, r.T.Length / 3).GroupBy(k => r.Z[r.T[k * 3]]).OrderBy(g => g.Key).ToArray(); var solid = by.Where(g => !RelicPaint.IsClear(g.Key)).ToArray(); var sets = new List<(byte, bool, Vector3[], Vector3[], Vector2[], Vector4[], int[][])>();
            void Add(byte zone, bool clear, IEnumerable<int>[] tris)
            {
                var map = new Dictionary<int, int>(); var p = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); int At(int k) { if (!map.TryGetValue(k, out var x)) { map[k] = x = p.Count; p.Add(r.P[k] - r.Pivot); n.Add(r.N[k]); u.Add(far && !clear ? RelicPaint.FlatUv(r.Z[k]) : RelicPaint.Uv(r.Z[k], r.P[k], r.N[k])); } return x; }
                var t = tris.Select(s => s.SelectMany(k => new[] { At(r.T[k * 3]), At(r.T[k * 3 + 1]), At(r.T[k * 3 + 2]) }).ToArray()).ToArray(); sets.Add((zone, clear, p.ToArray(), n.ToArray(), u.ToArray(), n.Select(GunModel.Tangent).ToArray(), t));
            }
            if (solid.Length > 0) Add(0, false, far ? new[] { solid.SelectMany(g => g) } : solid); foreach (var g in by.Where(g => RelicPaint.IsClear(g.Key))) Add(g.Key, true, new IEnumerable<int>[] { g }); return new Flat { Name = r.Name, Pivot = r.Pivot, Zones = solid.Select(g => g.Key).ToArray(), Sets = sets.ToArray() };
        }
        private static Part Upload(Flat f)
        {
            var o = new Part { Name = f.Name, Pivot = f.Pivot, Zones = f.Zones }; foreach (var s in f.Sets) { var m = new Mesh { name = f.Name, hideFlags = HideFlags.HideAndDontSave, indexFormat = s.p.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = s.p, normals = s.n, uv = s.u, tangents = s.tan, subMeshCount = s.t.Length }; for (int i = 0; i < s.t.Length; i++) m.SetTriangles(s.t[i], i); m.RecalculateBounds(); m.UploadMeshData(true); if (s.clear) o.Clear[s.zone] = m; else o.Solid = m; } return o;
        }
        public static System.Threading.Tasks.Task Warm(int type) => Cook(type);

        protected override void Begin() { Root = transform; gun = GetComponent<ItemAgent_Gun>(); if (gun != null) gun.OnShootEvent += Shot; Dress(); }
        private async void Dress()
        {
            try
            {
                await System.Threading.Tasks.Task.Yield();      // 先让旧枪模退场、把原枪还回来，再动手，不然两把叠在一起
                await RelicShine.Raise(); await RelicPaint.Warm(Look); var c = await Cook(Type); if (dead || this == null) return; if (c == null) throw new Exception("模型读不出来");
                bool Gone() => dead || this == null; if (!made.TryGetValue(Type, out var m)) { m = new Model { Sheet = c.Sheet, Slots = c.Slots, FarSlots = c.Slots.ToDictionary(k => k.Key, k => k.Value.Contains("body") ? new[] { "mag", "bolt", "charge", "body" } : k.Value), Near = new List<Part>(), Far = new List<Part>() }; await Lag.Spread("琥珀透视的网格", UploadAll(c, m), Gone); await System.Threading.Tasks.Task.Yield(); /* 收尾和下一步的开头别挤在一帧 */ if (Gone()) return; if (made.TryGetValue(Type, out var other)) m = other; else made[Type] = m; }
                await Lag.Spread("搭琥珀透视", Build(m), Gone); if (Gone()) return; foreach (var q in rigs) if (q.Root != null) q.Root.name = q.Far ? "~far" : "~near"; hidden.AddRange(olds); Bare.Hide(hidden); Pick(); Show(); Ready = true; if (WakeAt < 0) WakeAt = Time.unscaledTime;
            }
            catch (Exception e) { Debug.LogError("[SkinShop] 皮肤装不上，保留原样：" + e); if (this != null) Undo(); }
        }
        private static IEnumerable<int> UploadAll(Cooked c, Model m) { foreach (var f in c.Far) { m.Far.Add(Upload(f)); yield return 0; } foreach (var f in c.Near) { m.Near.Add(Upload(f)); yield return 0; } }
        private MeshRenderer[] olds = new MeshRenderer[0];
        /// <summary>一步一步搭在关着的节点里；全搭好才改名、关原枪，免得别处拿到半截的。</summary>
        private IEnumerable<int> Build(Model m)
        {
            travel = (float)m.Sheet["枪机行程"]; handle = (float)m.Sheet["拉机柄行程"]; follow = (bool)m.Sheet["拉机柄随枪机"]; var body = (string)m.Sheet["主体"]; olds = GetComponentsInChildren<MeshRenderer>(true).Where(r => m.Slots.ContainsKey(r.name)).ToArray(); var main = olds.FirstOrDefault(r => r.name == body); if (main == null) throw new Exception("找不到原枪身，结构变了");
            yield return 0; using (Lag.Do("找着色器")) RelicPaint.Shaders(); yield return 0; using (Lag.Do("近层材质")) paint = new RelicPaint(main.sharedMaterial, Look); yield return 0; using (Lag.Do("远层材质")) afar = new RelicPaint(main.sharedMaterial, Look, true); yield return 0; Material flat; using (Lag.Do("远层贴图")) flat = afar.Flat(); yield return 0; var cogs = (JObject)m.Sheet["齿轮"]; string metal = paint.Amber0 ? "metal" : "steel"; Triangles = FarTriangles = 0; yield return 0; foreach (var z in m.Near.SelectMany(p => p.Zones ?? new byte[0]).Distinct()) { paint.Solid(z); yield return 0; } foreach (var z in m.Near.SelectMany(p => p.Clear.Keys.Select(k => RelicPaint.Pane(p.Name, k))).Distinct()) { paint.Clear(z); yield return 0; afar.Clear(z); yield return 0; }
            foreach (var r in olds)
            {
                var box = new GameObject("~model").transform; box.SetParent(r.transform, false); box.localPosition = r.transform.InverseTransformPoint(transform.position); box.localRotation = Quaternion.Inverse(r.transform.rotation) * transform.rotation; var ls = r.transform.lossyScale; var rs = transform.lossyScale; box.localScale = new Vector3(rs.x / ls.x, rs.y / ls.y, rs.z / ls.z); added.Add(box.gameObject);
                foreach (bool far in new[] { false, true })
                {
                    if (far && (Studio || NearOnly)) continue; var root = new GameObject("~building").transform; root.SetParent(box, false); root.gameObject.SetActive(false); var q = new Rig { Root = root.gameObject, Far = far }; rigs.Add(q);
                    foreach (var n in (far ? m.FarSlots : m.Slots)[r.name].OrderBy(x => x == "mag" ? 0 : 1))
                    {
                        if (!far && !Look.Fine && Extra.Contains(n)) continue; var p = (far ? m.Far : m.Near).FirstOrDefault(x => x.Name == n); if (p == null) continue; var t = new GameObject("~" + n) { layer = r.gameObject.layer }.transform; bool mag = InMag.Contains(n) && q.Mag != null; t.SetParent(mag ? q.Mag : root, false); t.localPosition = mag ? p.Pivot - q.MagAt : p.Pivot;
                        void Skin(GameObject g, Mesh mesh, Material[] ms, string probe, bool shade) { g.layer = r.gameObject.layer; g.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterials = ms; mr.renderingLayerMask = r.renderingLayerMask; mr.reflectionProbeUsage = ReflectionProbeUsage.Simple; mr.probeAnchor = RelicShine.Anchor(probe); if (!shade) mr.shadowCastingMode = ShadowCastingMode.Off; int k = Enumerable.Range(0, mesh.subMeshCount).Sum(s => (int)mesh.GetIndexCount(s)) / 3; if (r.gameObject.activeInHierarchy) { if (far) FarTriangles += k; else Triangles += k; } }
                        if (p.Solid != null) Skin(t.gameObject, p.Solid, far ? new[] { flat } : p.Zones.Select(paint.Solid).ToArray(), metal, true);
                        foreach (var c in p.Clear) { if (!Look.Fine && RelicPaint.Rich(c.Key)) continue; foreach (var (mat, probe) in (far ? afar : paint).Clear(RelicPaint.Pane(n, c.Key))) { var g = new GameObject("~layer"); g.transform.SetParent(t, false); Skin(g, c.Value, new[] { mat }, probe, false); } }
                        switch (n) { case "bolt": q.Bolt = t; q.BoltAt = p.Pivot; break; case "charge": q.Charge = t; q.ChargeAt = p.Pivot; break; case "mag": q.Mag = t; q.MagAt = p.Pivot; break; case "trigger": q.Trigger = t; break; case "link": q.Link = t; break; } if (cogs != null && cogs[n] != null) q.Cogs.Add(new Cog { T = t, Ratio = (float)cogs[n] }); yield return 0;
                    }
                }
            }
            draw = m.Sheet["拉杆"] != null ? (float)m.Sheet["拉杆"]["link"] : 0;
        }
        private void Shot() { slide = pull = 1; shots++; shotAt = Time.time; Heat = 1; }
        private bool Mine => GunAct.Now != null && GunAct.Now.gameObject == gameObject;
        private void Pick() { if (Studio || NearOnly || Mine && GunAct.Now.Inspecting || FirstPerson.Holds(gun)) { Distant = false; return; } /* 商城和检视就是给人看细节的，一律用精细的一层 */ var lm = Here.Level; if (lm != null && lm.IsRaidMap && Fx.View == null) { Distant = true; return; } var cam = Fx.Eye(); if (cam == null) return; float size = Vector3.Distance(cam.transform.position, transform.position) * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2); Distant = size > (Distant ? 1.8f : 2.2f); }
        private void Show() { bool far = Distant && !Close; foreach (var q in rigs) if (q.Root != null && q.Root.activeSelf != (q.Far == far)) q.Root.SetActive(q.Far == far); }
        /// <summary>影棚里亮相：齿轮先一格一格醒过来，越走越快，最后一口气转起来。</summary>
        private float Wake() { float t = Time.unscaledTime - WakeAt - 0.15f; return t <= 0 ? 0 : t < 0.7f ? Mathf.Floor(Mathf.Pow(t / 0.7f, 1.6f) * 6) : t < 1.7f ? 6 + 22 * Mathf.SmoothStep(0, 1, (t - 0.7f) / 1f) : 28 + Mathf.Floor((t - 1.7f) / 1.4f); }
        private void LateUpdate()
        {
            if (!Ready) return; Bare.Hide(hidden); Sheen(paint); Sheen(afar); RelicShine.Dim(Studio); float dt = Studio ? Time.unscaledDeltaTime : Time.deltaTime; Heat = Mathf.MoveTowards(Heat, 0, dt * 0.38f); slide = Mathf.MoveTowards(slide, 0, dt / 0.085f); pull = Mathf.MoveTowards(pull, 0, dt / 0.16f); float back = slide * slide * (3 - 2 * slide), drop = 0, rack = 0; bool gone = false;
            if (gun != null) { var p = gun.GetReloadProgress(); if (p.inProgress && p.total > 0) { float t = p.current / p.total; drop = t < 0.3f ? Mathf.SmoothStep(0, 1, t / 0.3f) : t < 0.6f ? 1 : Mathf.SmoothStep(1, 0, (t - 0.6f) / 0.18f); gone = t > 0.3f && t < 0.6f; if (t > 0.82f) { rack = Mathf.Sin(Mathf.Clamp01((t - 0.82f) / 0.16f) * Mathf.PI); back = Mathf.Max(back, rack); } } }
            Pick(); Show(); float real = Mine ? Mathf.Max(back, GunAct.Now.BoltNow) : back; if (real > 0.6f) { if (!up && Time.time - shotAt > 0.2f) shots++; up = true; } else if (real < 0.25f) up = false;
            // 棘轮：枪机走一次，大齿轮正好走四个齿，不回头。优品的齿轮不走
            turn.To = !Look.Fine ? 0 : (shots + (Studio && !Calm.On ? Wake() : 0)) * Notch; if (Distant && !Close) turn.Set(turn.To); else turn.Step(Mathf.Min(dt, 0.05f));
            foreach (var q in rigs)
            {
                if (q.Root == null || !q.Root.activeSelf) continue; if (q.Bolt != null) q.Bolt.localPosition = q.BoltAt + Vector3.back * (back * travel); if (q.Charge != null) q.Charge.localPosition = q.ChargeAt + Vector3.back * (follow ? back * travel : rack * handle); if (q.Trigger != null) q.Trigger.localRotation = Quaternion.Euler(-pull * 13, 0, 0); if (q.Link != null) q.Link.localPosition = Vector3.back * (real * draw); foreach (var c in q.Cogs) c.T.localRotation = Quaternion.Euler(turn.X * c.Ratio, 0, 0);
                if (q.Mag != null) { q.Mag.localPosition = q.MagAt + new Vector3(0, -0.2f, 0.05f) * drop; q.Mag.localRotation = Quaternion.Euler(drop * 16, 0, 0); q.Mag.localScale = gone ? Vector3.zero : Vector3.one; }
            }
        }
        /// <summary>反光带跟着视角滑：镜头绕枪转一点，带子就走一截。</summary>
        private void Sheen(RelicPaint p) { if (p == null || p.sheen == null) return; var c = Fx.Eye(); if (c == null) return; var v = transform.InverseTransformPoint(c.transform.position).normalized; p.sheen.SetTextureOffset("_BaseMap", new Vector2(v.z * 0.55f + v.y * 0.3f, 0)); }
        private void Undo() { Bare.Show(hidden); hidden.Clear(); foreach (var g in added) if (g != null) DestroyImmediate(g); added.Clear(); rigs.Clear(); paint?.Drop(); afar?.Drop(); paint = afar = null; }
        private void OnDestroy() { dead = true; if (gun != null) gun.OnShootEvent -= Shot; Undo(); }
    }

    /// <summary>这两款怎么备贴图、手里用哪个组件。</summary>
    internal sealed class RelicCraft : Craft
    {
        private readonly string line; public RelicCraft(string line) { this.line = line; }
        public override Type Component => typeof(Relic);
        public override async System.Threading.Tasks.Task Warm(Look l) { foreach (var k in RelicShine.All) await RelicShine.Warm(k); await RelicPaint.Warm(l); }
        /// <summary>还没颜色的样子：种子写 -1，材质那边认得。</summary>
        public override Look Raw(int gun) => raw ??= new Look { Line = line, Template = 0, Seed = -1, Fine = true, Clear = true }; private Look raw;
    }

    /// <summary>这两把枪用的反射图：金属看影棚，玻璃看黑底细灯带，虹边看一圈细彩带——只有转到那个角度才扫得到颜色。</summary>
    internal static class RelicShine
    {
        private static readonly Dictionary<string, ReflectionProbe> probes = new Dictionary<string, ReflectionProbe>(); private static Transform root; private static float next;
        public static readonly string[] All = { "metal", "steel", "glass", "holo", "ink", "neon" }; private const int Size = 160; private static readonly Dictionary<string, System.Threading.Tasks.Task<Color[][]>> faces = new Dictionary<string, System.Threading.Tasks.Task<Color[][]>>();
        /// <summary>反射图在后台算好。</summary>
        public static System.Threading.Tasks.Task Warm(string key) => Faces(key);
        private static System.Threading.Tasks.Task<Color[][]> Faces(string key)
        {
            if (faces.TryGetValue(key, out var t)) return t; return faces[key] = System.Threading.Tasks.Task.Run(() => { const int n = Size; var o = new Color[6][]; for (int f = 0; f < 6; f++) { var px = o[f] = new Color[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float u = (x + 0.5f) * 2 / n - 1, v = (y + 0.5f) * 2 / n - 1; var d = (f == 0 ? new Vector3(1, -v, -u) : f == 1 ? new Vector3(-1, -v, u) : f == 2 ? new Vector3(u, 1, v) : f == 3 ? new Vector3(u, -1, -v) : f == 4 ? new Vector3(u, -v, 1) : new Vector3(-u, -v, -1)).normalized; px[y * n + x] = key == "holo" ? Holo(d) : key == "ink" ? Holo(d) * 0.28f + Glass(d) * 0.6f : key == "neon" ? Neon(d) : key == "glass" ? Glass(d) : key == "steel" ? Metal(d) * 0.85f : Metal(d); } } return o; });
        }
        /// <summary>一帧一张建好，免得挤在一起。</summary>
        public static async System.Threading.Tasks.Task Raise() { foreach (var k in All) { await Faces(k); if (probes.TryGetValue(k, out var p) && p != null) continue; Anchor(k); await System.Threading.Tasks.Task.Yield(); } }
        public static Transform Anchor(string key)
        {
            if (probes.TryGetValue(key, out var p) && p != null) return p.transform; if (root == null) { var g = new GameObject("SkinShop_RelicShine"); UnityEngine.Object.DontDestroyOnLoad(g); root = g.transform; } var o6 = Faces(key).GetAwaiter().GetResult(); var c = new Cubemap(Size, TextureFormat.RGBAHalf, true) { hideFlags = HideFlags.HideAndDontSave }; for (int f = 0; f < 6; f++) c.SetPixels(o6[f], (CubemapFace)f); c.Apply(true, true);
            var o = new GameObject("probe_" + key); o.transform.SetParent(root, false); o.transform.position = new Vector3(probes.Count * 200, -6000, 0); p = o.AddComponent<ReflectionProbe>(); p.mode = ReflectionProbeMode.Custom; p.size = Vector3.one * 60; p.importance = 100; p.customBakedTexture = c; return (probes[key] = p).transform;
        }
        public static void Clear() { if (root != null) UnityEngine.Object.Destroy(root.gameObject); root = null; foreach (var p in probes.Values) if (p != null && p.customBakedTexture != null) UnityEngine.Object.Destroy(p.customBakedTexture); probes.Clear(); }
        private static float Band(float x, float at, float half, float soft) => Mathf.Clamp01((half - Mathf.Abs(x - at)) / soft);
        private static float Lamp(Vector3 d, Vector3 at, float w, float h) { at.Normalize(); var u = Vector3.Cross(Mathf.Abs(at.y) > 0.95f ? Vector3.right : Vector3.up, at).normalized; var v = Vector3.Cross(at, u); float z = Vector3.Dot(d, at); return z <= 0 ? 0 : Mathf.Clamp01((w - Mathf.Abs(Vector3.Dot(d, u)) / z) / 0.05f) * Mathf.Clamp01((h - Mathf.Abs(Vector3.Dot(d, v)) / z) / 0.05f); }
        private static Color Metal(Vector3 d) { float g = 0.1f + 0.3f * Mathf.SmoothStep(0, 1, d.y * 0.5f + 0.5f) + 0.35f * Mathf.Exp(-d.y * d.y * 40), l = Lamp(d, new Vector3(0.4f, 0.85f, 0.3f), 0.6f, 0.22f) * 1.9f + Lamp(d, new Vector3(-0.7f, 0.55f, -0.15f), 0.22f, 0.6f) * 1.6f + Lamp(d, new Vector3(0.2f, 0.4f, -0.9f), 0.7f, 0.1f) * 1.6f; var c = new Color(1, 0.97f, 0.92f) * (g + l); c.a = 1; return c; }
        private static Color Glass(Vector3 d) { float a = Mathf.Atan2(d.x, d.z), t = d.y + 0.14f * Mathf.Sin(a * 2), l = Band(t, 0.12f, 0.018f, 0.012f) * 7 + Band(t, 0.18f, 0.005f, 0.006f) * 4 + Band(d.y, 0.62f, 0.05f, 0.03f) * 5 + Band(d.x + 0.4f * d.y, 0.1f, 0.012f, 0.01f) * 4 + 0.02f + 0.07f * Mathf.Max(0, d.y); var c = new Color(1, 1, 1.02f) * l; c.a = 1; return c; }
        /// <summary>虹边看到的环境：整圈颜色都在，但六成是黑的，所以静止时只有几段棱带颜色，一转就换地方。</summary>
        private static Color Holo(Vector3 d) { float hue = Mathf.Repeat(d.y * 1.5f + d.z * 0.9f + d.x * 0.7f, 1), k = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(d.x * 5.2f + d.y * 6.6f + d.z * 4.1f + 0.6f), 3) * 2.3f; var h = Color.HSVToRGB(hue, 0.95f, 1); float s = 0.16f + 0.2f * Mathf.Max(0, d.y); return new Color(s + h.r * k, s + h.g * k, s * 1.05f + h.b * k, 1); }
        /// <summary>霓虹：青到洋红，跟着朝向慢慢过渡，只有棱边看得到。</summary>
        private static Color Neon(Vector3 d) { float t = 0.5f + 0.5f * Mathf.Sin(d.y * 2.6f + d.x * 1.8f + d.z * 1.1f), k = 0.6f + 1.9f * Mathf.Pow(Mathf.Abs(Mathf.Sin(d.y * 5 + d.z * 3)), 6); var c = Color.Lerp(new Color(0.05f, 0.95f, 1), new Color(1, 0.1f, 0.75f), Mathf.SmoothStep(0, 1, t)) * k; c.a = 1; return c; }
        public static void Dim(bool studio) { if (Time.unscaledTime < next && !studio) return; next = Time.unscaledTime + 0.5f; var sh = RenderSettings.ambientProbe; float amb = sh[0, 0] * 0.3f + sh[1, 0] * 0.59f + sh[2, 0] * 0.11f; var s = RenderSettings.sun; float sun = s != null && s.isActiveAndEnabled ? s.intensity * s.color.grayscale : 0, k = Mathf.Clamp(0.3f + amb * 0.9f + sun * 0.4f, 0.4f, 1); foreach (var p in probes.Values) if (p != null) p.intensity = studio ? 1.1f : k * 1.2f; }
    }
}
