using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>挂在一把枪的模型上：换成自己的枪模和材质，管枪机、弹匣、热度、电弧、星芒，以及极品的晶羽和全息环。原模型只是关掉显示，拆下皮肤就还原。</summary>
    internal class StormGun : Skinned
    {
        private ItemAgent_Gun gun; private readonly Dictionary<Renderer, Material[]> old = new Dictionary<Renderer, Material[]>(); private readonly List<Renderer> hidden = new List<Renderer>(); private readonly List<GameObject> added = new List<GameObject>(); private readonly List<UnityEngine.Object> trash = new List<UnityEngine.Object>(); private readonly List<Material> plain = new List<Material>();
        private readonly List<Vector3> skin = new List<Vector3>(); private Material shell, gemMat, glowMat, ringMat; private float scanAt, beat, idle, spin, slide, pull, flicker = 1; private int count = -1; private bool busy, dead; private Projectile bullet; private GameObject muzzle; private ItemSetting_Gun setting; private Transform holo, ringA, ringB, boltT, magT, trigT; private Vector3 boltAt, magAt; private float travel; private TextMeshPro ammo;
        private readonly List<(Transform t, Vector3 at, Vector3 dir, float k)> feathers = new List<(Transform, Vector3, Vector3, float)>(); private readonly List<(Transform t, MeshRenderer r, Vector3 at, Vector3 dir)> glints = new List<(Transform, MeshRenderer, Vector3, Vector3)>(); private static MaterialPropertyBlock mpb;
        private const float FeatherLen = 0.15f;

        protected override void Begin()
        {
            using var lag = Lag.Do("挂上组件"); Root = transform; gun = GetComponent<ItemAgent_Gun>(); shell = new Material(Fx.Glow(Fx.Arcs)) { hideFlags = HideFlags.HideAndDontSave }; shell.SetColor("_BaseColor", Color.clear); trash.Add(shell);
            if (gun != null && gun.Item != null && !Display)
            {
                gun.OnShootEvent += Shot; setting = gun.Item.GetComponent<ItemSetting_Gun>();
                if (setting != null) { bullet = setting.bulletPfb; muzzle = setting.muzzleFxPfb; setting.bulletPfb = Tracer.Prefab(bullet, Look); setting.muzzleFxPfb = Tint(muzzle); }
            }
            Scan();
        }

        // 配件拆装后模型会重建，数量一变就重新上皮
        private IEnumerable<MeshRenderer> Parts() => GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name[0] != '~' && !hidden.Contains(r) && (old.ContainsKey(r) || r.GetComponent<MeshFilter>() != null && r.sharedMaterial != null && r.sharedMaterial.shader.name == "SodaCraft/SodaLit"));
        private async void Scan()
        {
            if (busy) return; busy = true;
            try
            {
                if (Look.Clear && gemMat == null) { var clock = System.Diagnostics.Stopwatch.StartNew(); double t1, t2; await GunModel.Prepare(Type); if (!NearOnly) await GunModel.Prepare(Type, true); t1 = clock.Elapsed.TotalSeconds; if (dead || this == null) return; var cm = GunModel.Clear(Type); var b = Parts().FirstOrDefault(r => cm != null && r.name == cm.Info.Body); if (b != null) { var from = b.sharedMaterial; var sheets = await Crystal.Ready(Look); t2 = clock.Elapsed.TotalSeconds; if (dead || this == null) return; await Gloss.Warm(); await Shine.Raise(Enumerable.Range(0, Crystal.Groups).Select(g => Crystal.Probe(g, Look))); if (dead || this == null) return; await Lag.Spread("搭枪", BuildClear(cm, NearOnly ? null : GunModel.Clear(Type, true), from, sheets), () => dead || this == null); if (dead || this == null) return; Debug.Log($"[SkinShop] 皮肤装好：读模型 {t1:0.00} 秒，贴图 {t2 - t1:0.00} 秒，搭起来 {clock.Elapsed.TotalSeconds - t2:0.00} 秒"); } }
                var model = Look.Clear ? null : GunModel.Of(Type); /* 钻面用不着旧枪模，读它要白等几十毫秒 */ System.Threading.Tasks.Task<Painter.Result> own = null; MeshRenderer body = null; Material src = null;
                if (model != null && gemMat == null && !Look.Clear) { body = Parts().FirstOrDefault(r => r.name == model.Info.Body); if (body == null) throw new Exception("找不到原枪身，结构变了"); src = body.sharedMaterial; own = Cache.Get(new Painter.Job { Id = "own" + Type, Mesh = model.Parts.Select(p => p.Mesh).ToArray(), Zone = model.Parts.Select(p => p.Zone).ToArray(), Gem = model.Parts.Select(p => p.Name.StartsWith("gem")).ToArray(), Mask = model.Mask, MaskSize = model.MaskSize, Size = Config.Now.TextureSize, Look = Look }, Look); }
                var info = model?.Info ?? (Look.Clear ? GunModel.Clear(Type)?.Info : null); var parts = Parts().Where(r => info == null || !info.Slots.ContainsKey(r.name)).ToArray(); var toGun = Root.worldToLocalMatrix; var jobs = new List<(MeshRenderer r, System.Threading.Tasks.Task<Painter.Result> t)>();
                foreach (var r in parts)
                {
                    if (old.ContainsKey(r)) continue; var mesh = r.GetComponent<MeshFilter>().sharedMesh; var m = r.sharedMaterial; var read = MeshRead.Of(mesh); if (read == null) { Plain(r); continue; } var tex = m.GetTexture("_MainTex"); int size = tex != null && tex.width > 512 ? 1024 : 512;
                    jobs.Add((r, Cache.Get(new Painter.Job { Id = mesh.GetInstanceID() + "|" + (tex != null ? tex.GetInstanceID() : 0) + "|" + (toGun * r.transform.localToWorldMatrix).GetColumn(3).ToString("0.00"), Mesh = new[] { read }, ToGun = toGun * r.transform.localToWorldMatrix, Size = size, Look = Look, C = Painter.Source(tex, size, false, new Color32(110, 110, 110, 255)), N = Painter.Source(m.GetTexture("_NormalMap"), size, true, new Color32(255, 128, 255, 128)), M = Painter.Source(m.GetTexture("_MetallicSmoothness"), size, true, new Color32(90, 255, 255, 120)) }, Look)));
                }
                if (own != null) { var res = await own; if (dead || this == null) return; if (body != null) Build(model, src, res); }
                foreach (var (r, t) in jobs) { var res = await t; if (dead || this == null) return; if (r == null) continue; old[r] = r.sharedMaterials; r.sharedMaterial = Mat(r.sharedMaterial, res, 0); Reflect(r, -1); }
                count = Parts().Count(); Ready = true; Glow(0);
            }
            catch (Exception e) { Debug.LogError("[SkinShop] 上皮失败，保留原样：" + e); Undo(); }
            finally { busy = false; }
        }
        private Material Mat(Material src, Painter.Result t, float emission) { var m = new Material(src) { hideFlags = HideFlags.HideAndDontSave }; m.SetTexture("_MainTex", t.C); m.SetTexture("_NormalMap", t.N); m.SetTexture("_MetallicSmoothness", t.M); m.SetTexture("_EmissionMap", t.E); m.SetColor("_Tint", Color.white); m.SetColor("_MaskTint", Color.white); m.SetFloat("_Metallic", 1); m.SetFloat("_Smoothness", 1); m.SetFloat("_NormalScale", 1); m.SetColor("_EmissionColor", new Color(emission, emission, emission, 1)); trash.Add(m); return m; }
        private static void Reflect(Renderer r, int key) { r.reflectionProbeUsage = ReflectionProbeUsage.Simple; r.probeAnchor = Shine.Anchor(key); r.lightProbeUsage = LightProbeUsage.Off; }
        private void Plain(MeshRenderer r) { var m = new Material(r.sharedMaterial) { hideFlags = HideFlags.HideAndDontSave }; m.SetColor("_Tint", Color.Lerp(Look.P.Body, Look.P.Gem, 0.4f) * 1.6f); old[r] = r.sharedMaterials; r.sharedMaterial = m; trash.Add(m); }

        // ---- 自己的枪模 ----
        /// <summary>新部件挂在原部件下面，游戏按有没有装配件来显示隐藏时会一起变。</summary>
        /// <summary>通透钻面：不用画贴图，直接按分区给材质。近的一层零件全会动，远的一层只有枪机和弹匣动。</summary>
        private IEnumerable<int> BuildClear(GunModel near, GunModel far, Material src, Crystal.Sheets sheets)
        {
            var ms = Crystal.Materials(src, sheets, Look, trash); var wear = Crystal.Wear(sheets, trash); var style = Style.Of(Look); distant = Raid; var soft = new Material[ms.Length]; travel = near.Info.Travel; yield return 0; var done = new List<Rig>(); var boxes = new List<GameObject>(); var swap = new List<Renderer>(); Triangles = FarTriangles = 0; var slots = near.Info.Slots;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true).Where(r => slots.ContainsKey(r.name)).ToArray())
            {
                var box = Holder(r); box.gameObject.SetActive(false); boxes.Add(box.gameObject); foreach (var model in new[] { near, far })
                {
                    if (model == null) continue; bool lite = model == far; var root = new GameObject("~building").transform; /* 搭好才改成 ~near、~far，免得别处拿到半截的 */ root.SetParent(box, false); var rig = new Rig { Root = root.gameObject, Far = lite, Mag = near.Info.Mag }; done.Add(rig);
                    foreach (var p in model.Parts.Where(p => slots[r.name].Contains(p.Name)))
                    {
                        bool inMag = p.Name == "frame_mag" || p.Name == "rounds" || p.Name == "follower" || p.Name == "magspring"; var t = new GameObject("~" + p.Name).transform; t.SetParent(inMag && rig.MagT != null ? rig.MagT : root, false); t.localPosition = inMag ? p.Pivot - rig.MagAt : p.Pivot;
                        for (int g = 0; g < p.Groups.Length; g++)
                        {
                            var mesh = p.Groups[g]; if (mesh == null || g == 3 && !Look.Fine || ms[g] == null) continue; if (p.Name == "rounds" || p.Name == "magspring") { mesh = Instantiate(mesh); mesh.hideFlags = HideFlags.HideAndDontSave; trash.Add(mesh); if (p.Name == "rounds" && lite && rig.Mag.Lift > 0) { } /* 直弹匣的远层只画井口两发，不跟着数 */ else if (p.Name == "rounds") rig.Rounds.Add((mesh, (int)mesh.GetIndexCount(0) / rig.Mag.Rounds)); else { rig.Spring = mesh; rig.SpringAt = mesh.vertices; } }
                            var o = new GameObject("~" + p.Name + g) { layer = r.gameObject.layer }; o.transform.SetParent(t, false); o.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = lite ? Calm(ms, soft, g) : ms[g]; mr.shadowCastingMode = lite && !Weld.Off && g != 0 && g != 6 || g >= 2 && g < 6 || g == Crystal.Scuff || g == 10 && Look.Fine || !lite && inMag ? ShadowCastingMode.Off : ShadowCastingMode.On; mr.renderingLayerMask = r.renderingLayerMask; Reflect(mr, Crystal.Probe(g, Look)); if ((g == 4 || g == 5 || g == 10 && Look.Fine) && !(lite && Raid && !Weld.Off) /* 俯视里看不出玻璃高光，局内的远层不算它 */) Gloss.Add(o, mesh, (g == 5 ? 0.8f : 0.7f) * style.GlossPower * (Look.Fine ? 1 : 0.55f), style.Gloss, lite ? null : wear, trash); if (r.gameObject.activeInHierarchy) { if (lite) FarTriangles += (int)mesh.GetIndexCount(0) / 3; else Triangles += (int)mesh.GetIndexCount(0) / 3; }
                        }
                        switch (p.Name) { case "bolt": rig.BoltT = t; rig.BoltAt = p.Pivot; break; case "mag": rig.MagT = t; rig.MagAt = p.Pivot; break; case "trigger": rig.Trigger = t; break; case "hammer": rig.Hammer = t; break; case "recoil": rig.Recoil = t; rig.RecoilLen = p.Mesh.P.Max(v => v.z) - p.Pivot.z; break; case "follower": rig.Follower = t; break; }
                        yield return 0;
                    }
                    if (lite) { Weld.Far(root, trash); yield return 0; }
                }
                swap.Add(r);
            }
            // 全搭好了，这一帧里一起换
            distant = Raid; foreach (var q in done) { q.Root.name = q.Far ? "~far" : "~near"; q.Root.SetActive(q.Far == (distant && far != null)); } rigs.AddRange(done); foreach (var r in swap) if (r != null) { r.enabled = false; hidden.Add(r); } foreach (var b in boxes) if (b != null) b.SetActive(true); gemMat = ms[1]; lampMat = ms[2];
        }
        /// <summary>远层把光滑度压低两成。平的钻面正好把太阳反进镜头时，那一下会亮得糊掉半个画面；俯视下看不出反射变糊。</summary>
        private Material Calm(Material[] ms, Material[] soft, int g) { if (soft[g] != null) return soft[g]; var m = ms[g]; if (g == 2 || !m.HasProperty("_Smoothness") || !m.HasProperty("_MetallicSmoothness")) return soft[g] = m; m = new Material(m) { hideFlags = HideFlags.HideAndDontSave }; m.SetFloat("_Smoothness", m.GetFloat("_Smoothness") * 0.8f); trash.Add(m); return soft[g] = m; }
        /// <summary>局内而且没在检视。</summary>
        private bool Raid => !Studio && Here.Level is LevelManager lm && lm.IsRaidMap && !(GunAct.Now != null && GunAct.Now.Inspecting);
        public int FarTriangles; private Material lampMat; private readonly List<Rig> rigs = new List<Rig>(); private bool distant; private float strike;
        /// <summary>一层模型里会动的零件。</summary>
        private class Rig
        {
            public GameObject Root; public bool Far; public Transform BoltT, MagT, Trigger, Hammer, Recoil, Follower; public Vector3 BoltAt, MagAt; public float RecoilLen; public GunModel.MagSheet Mag; public Mesh Spring; public readonly List<(Mesh m, int per)> Rounds = new List<(Mesh, int)>(); public Vector3[] SpringAt; private int shown = -1;
            public void Pose(float back, float pull, float drop, bool gone, float strike)
            {
                if (BoltT != null) BoltT.localPosition = BoltAt + Vector3.back * back; if (Recoil != null) Recoil.localScale = new Vector3(1, 1, Mathf.Max(0.1f, 1 - back / RecoilLen)); if (Trigger != null) Trigger.localRotation = Quaternion.Euler(-pull * 13, 0, 0); if (Hammer != null) Hammer.localRotation = Quaternion.Euler(strike * 52, 0, 0);
                if (MagT != null) { MagT.localPosition = MagAt + new Vector3(0, -0.2f, 0.05f) * drop; MagT.localRotation = Quaternion.Euler(drop * 16, 0, 0); MagT.localScale = gone ? Vector3.zero : Vector3.one; }
            }
            private Vector3 followAt; private bool kept;
            /// <summary>直弹匣：托弹板直着往上，弹簧从底端拉长。</summary>
            private void Straight(float up)
            {
                if (Follower != null) { if (!kept) { kept = true; followAt = Follower.localPosition; } Follower.localPosition = followAt + Vector3.up * up; } if (Spring == null) return; var v = new Vector3[SpringAt.Length]; float py = MagAt.y, k = (Mag.Top + up - Mag.Bottom) / (Mag.Top - Mag.Bottom); for (int i = 0; i < v.Length; i++) { var p = SpringAt[i]; p.y = (p.y + py - Mag.Bottom) * k + Mag.Bottom - py; v[i] = p; } Spring.vertices = v; Spring.RecalculateBounds();
            }
            /// <summary>弹匣里还剩几发：少画下面的子弹，托弹板顺着弧线顶上去，弹匣簧跟着伸长。</summary>
            public void Load(int n)
            {
                if (n == shown || Rounds.Count == 0) return; shown = n; foreach (var (m, per) in Rounds) m.SetSubMesh(0, new SubMeshDescriptor(0, n * per), MeshUpdateFlags.DontRecalculateBounds); if (Mag.Lift > 0) { Straight((Mag.Rounds - n) * Mag.Lift); return; } float up = (Mag.Rounds - n) * Mag.Turn; if (Follower != null) Follower.localRotation = Quaternion.Euler(up, 0, 0);
                if (Spring == null) return; var v = new Vector3[SpringAt.Length]; float k = (Mag.Bottom - Mag.Top + up) / (Mag.Bottom - Mag.Top);
                for (int i = 0; i < v.Length; i++) { var p = SpringAt[i]; float a = Mathf.Atan2(p.y, p.z) * Mathf.Rad2Deg; if (a < 0) a += 360; float q = (a - Mag.Bottom) * (k - 1) * Mathf.Deg2Rad, s = Mathf.Sin(q), c = Mathf.Cos(q); v[i] = new Vector3(p.x, p.y * c + p.z * s, p.z * c - p.y * s); }
                Spring.vertices = v; Spring.RecalculateBounds();
            }
        }
        private Transform Holder(MeshRenderer r) { var box = new GameObject("~model").transform; box.SetParent(r.transform, false); box.localPosition = r.transform.InverseTransformPoint(Root.position); box.localRotation = Quaternion.Inverse(r.transform.rotation) * Root.rotation; var ls = r.transform.lossyScale; var rs = Root.lossyScale; box.localScale = new Vector3(rs.x / ls.x, rs.y / ls.y, rs.z / ls.z); added.Add(box.gameObject); return box; }
        private void Build(GunModel model, Material src, Painter.Result tex)
        {
            var metal = Mat(src, tex, 0); gemMat = Mat(src, tex, 0); glowMat = Mat(src, tex, 1); Triangles = 0; travel = model.Info.Travel;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true).Where(r => model.Info.Slots.ContainsKey(r.name)).ToArray())
            {
                var box = Holder(r);
                foreach (var n in model.Info.Slots[r.name])
                {
                    if (n.StartsWith("gem") && !Look.Fine) continue; var p = model.Parts.FirstOrDefault(x => x.Name == n); if (p == null) continue; var t = new GameObject("~" + n).transform; t.SetParent(box, false); t.localPosition = p.Pivot;
                    for (int g = 0; g < 3; g++) { if (p.Groups[g] == null) continue; var o = new GameObject("~" + n + g) { layer = r.gameObject.layer }; o.transform.SetParent(t, false); o.AddComponent<MeshFilter>().sharedMesh = p.Groups[g]; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = g == 0 ? metal : g == 1 ? gemMat : glowMat; mr.shadowCastingMode = g == 2 ? ShadowCastingMode.Off : ShadowCastingMode.On; mr.renderingLayerMask = r.renderingLayerMask; Reflect(mr, g == 1 ? Look.Template : -1); if (r.gameObject.activeInHierarchy) Triangles += (int)p.Groups[g].GetIndexCount(0) / 3; }
                    if (n == "bolt") { boltT = t; boltAt = p.Pivot; } if (n == "mag") { magT = t; magAt = p.Pivot; } if (n == "trigger") trigT = t; if (n == "gemmag" && magT != null) { t.SetParent(magT, false); t.localPosition = Vector3.zero; }
                    if (n == (Look.Fine ? "gem" : "body")) { Shell(t, p, r.gameObject.layer); if (Look.Fine) Sparkle(t, p, r.gameObject.layer); }
                }
                r.enabled = false; hidden.Add(r);
            }
            if (Look.Fine) { Feathers(src, tex); if (gun != null || Studio) Hologram(); }
        }

        /// <summary>沿法线外推一点的薄壳，电弧在上面爬。只在开火发热时看得见。</summary>
        private void Shell(Transform on, GunModel.Part p, int layer)
        {
            var tri = new List<int>(); for (int i = 0; i < p.Mesh.T.Length; i += 3) if (GunModel.GroupOf(p.Zone[p.Mesh.T[i]]) == 1) { tri.Add(p.Mesh.T[i]); tri.Add(p.Mesh.T[i + 1]); tri.Add(p.Mesh.T[i + 2]); }
            var map = new Dictionary<int, int>(); var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var idx = tri.Select(i => { if (!map.TryGetValue(i, out var k)) { map[i] = k = v.Count; var g = p.Mesh.P[i]; var n = p.Mesh.N[i]; v.Add(g + n * 0.003f); uv.Add(new Vector2(g.z * 1.1f, (g.y + (Mathf.Abs(n.y) > 0.7f ? Mathf.Abs(g.x) : 0)) * 1.5f)); col.Add(Look.P.BoltAt(Mathf.InverseLerp(-0.32f, 0.735f, g.z))); if (k % 5 == 0) skin.Add(g + n * 0.01f); } return k; }).ToArray();
            var m = new Mesh { hideFlags = HideFlags.HideAndDontSave }; m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.triangles = idx; m.RecalculateBounds(); trash.Add(m); var o = new GameObject("~arc") { layer = layer }; o.transform.SetParent(on, false); o.transform.localPosition = -p.Pivot; o.AddComponent<MeshFilter>().sharedMesh = m; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = shell; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        /// <summary>星芒：挑一些朝向各异的小面，视线正好对上时才闪一下。数量少，不常亮。</summary>
        private void Sparkle(Transform on, GunModel.Part p, int layer)
        {
            var r = new System.Random(Look.Seed + 9); var pick = new List<(Vector3 at, Vector3 n)>(); for (int i = 0; i < p.Mesh.T.Length; i += 3) { Vector3 a = p.Mesh.P[p.Mesh.T[i]], b = p.Mesh.P[p.Mesh.T[i + 1]], c = p.Mesh.P[p.Mesh.T[i + 2]]; var x = Vector3.Cross(b - a, c - a); if (x.magnitude > 0.00022f) pick.Add((a, p.Mesh.N[p.Mesh.T[i]])); }
            foreach (var (at, n) in pick.OrderBy(_ => r.Next()).Take(16))
            { var o = new GameObject("~glint") { layer = layer }; o.transform.SetParent(on, false); o.transform.localPosition = at - p.Pivot + n * 0.004f; o.AddComponent<MeshFilter>().sharedMesh = Fx.QuadMesh; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = Fx.Glow(Fx.Star); mr.shadowCastingMode = ShadowCastingMode.Off; mr.enabled = false; var d = (n + new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() * 0.9f, (float)r.NextDouble() - 0.5f) * 0.9f).normalized; glints.Add((o.transform, mr, at, d)); }
        }

        private void Hologram()
        {
            holo = new GameObject("~holo").transform; holo.SetParent(Root, false); holo.localPosition = new Vector3(0, 0.13f, 0.36f); added.Add(holo.gameObject); ringMat = new Material(Fx.Glow(Fx.Holo)) { hideFlags = HideFlags.HideAndDontSave }; trash.Add(ringMat); int layer = hidden.Count > 0 ? hidden[0].gameObject.layer : 9;
            Transform Ring(float s) { var g = new GameObject("~ring") { layer = layer }; g.AddComponent<MeshFilter>().sharedMesh = Fx.QuadMesh; g.transform.SetParent(holo, false); g.transform.localScale = Vector3.one * s; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = ringMat; r.shadowCastingMode = ShadowCastingMode.Off; return g.transform; }
            ringA = Ring(0.46f); ringB = Ring(0.34f); if (gun == null) return;
            var t = new GameObject("~ammo") { layer = layer }; t.transform.SetParent(holo, false); t.transform.localPosition = new Vector3(0, 0.2f, -0.04f); ammo = t.AddComponent<TextMeshPro>(); ammo.fontSize = 0.85f; ammo.fontStyle = FontStyles.Bold | FontStyles.Italic; ammo.alignment = TextAlignmentOptions.Center; ammo.enableWordWrapping = false; ammo.rectTransform.sizeDelta = new Vector2(1, 0.2f);
        }

        /// <summary>枪身两侧的棱镜晶羽：平时收在枪里，打热了才向外展开悬浮。形状全部现算。</summary>
        private void Feathers(Material src, Painter.Result tex)
        {
            var r = new System.Random(Look.Seed + 3); const int n = 5; var c = new Texture2D(1, 32, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; for (int y = 0; y < 32; y++) c.SetPixel(0, y, Color.Lerp(Look.P.PrismA, Look.P.PrismB, y / 31f)); c.Apply(); trash.Add(c);
            var m = Mat(src, tex, 0.12f); m.SetTexture("_MainTex", c); m.SetTexture("_EmissionMap", c); m.SetTexture("_NormalMap", null); m.SetTexture("_MetallicSmoothness", null); m.SetFloat("_Smoothness", 0.95f);
            for (int side = -1; side <= 1; side += 2) for (int i = 0; i < n; i++)
                {
                    float k = i / (n - 1f), len = Mathf.Lerp(FeatherLen, FeatherLen * 0.55f, k) * (0.92f + (float)r.NextDouble() * 0.16f); var at = new Vector3(side * 0.036f, 0.188f + 0.004f * k, 0.03f + 0.045f * i); var dir = new Vector3(side * 0.85f, 0.5f, -0.1f).normalized;
                    var g = new GameObject("~gem") { layer = hidden[0].gameObject.layer }; g.transform.SetParent(Root, false); g.transform.localPosition = at; g.transform.localRotation = Quaternion.LookRotation(new Vector3(side * Mathf.Lerp(0.7f, 0.45f, k), Mathf.Lerp(0.42f, 0.28f, k), -1).normalized, new Vector3(-side * 0.5f, 1, 0)); g.AddComponent<MeshFilter>().sharedMesh = Feather(len, len * 0.13f, len * 0.05f); var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; Reflect(mr, Look.Template); mr.shadowCastingMode = ShadowCastingMode.Off; g.transform.localScale = Vector3.zero; added.Add(g); feathers.Add((g.transform, at, dir, k));
                }
        }
        /// <summary>一片六面长晶：两头尖，前短后长，每个面各自平整。</summary>
        private Mesh Feather(float len, float w, float h)
        {
            Vector3 a = new Vector3(0, 0, -len * 0.12f), b = new Vector3(0, 0, len); var ring = new[] { new Vector3(w, 0, len * 0.22f), new Vector3(w * 0.35f, h, len * 0.3f), new Vector3(-w * 0.35f, h, len * 0.3f), new Vector3(-w, 0, len * 0.22f), new Vector3(-w * 0.35f, -h, len * 0.3f), new Vector3(w * 0.35f, -h, len * 0.3f) }; var v = new List<Vector3>(); var c = new Vector3(0, 0, len * 0.27f);
            void Face(Vector3 x, Vector3 y, Vector3 z) { if (Vector3.Dot(Vector3.Cross(y - x, z - x), (x + y + z) / 3 - c) < 0) { var t = y; y = z; z = t; } v.Add(x); v.Add(y); v.Add(z); }
            for (int i = 0; i < 6; i++) { Face(ring[i], ring[(i + 1) % 6], a); Face(ring[i], ring[(i + 1) % 6], b); }
            var m = new Mesh { hideFlags = HideFlags.HideAndDontSave }; m.SetVertices(v); m.SetUVs(0, v.Select(p => new Vector2(0.5f, Mathf.Clamp01(p.z / len))).ToList()); m.SetTriangles(Enumerable.Range(0, v.Count).ToArray(), 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds(); trash.Add(m); return m;
        }

        private GameObject Tint(GameObject src)
        {
            if (src == null) return null; var c = Instantiate(src, Tracer.Box); c.name = src.name; trash.Add(c); var p = Look.P; float size = Config.Now.MuzzleSize;
            foreach (var ps in c.GetComponentsInChildren<ParticleSystem>(true)) { var main = ps.main; main.startSizeMultiplier *= size; if (main.startSize3D) { main.startSizeYMultiplier *= size; main.startSizeZMultiplier *= size; } }
            foreach (var r in c.GetComponentsInChildren<ParticleSystemRenderer>(true)) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) if (ms[i] != null) { bool smoke = ms[i].name.Contains("Smoke"); ms[i] = new Material(ms[i]) { hideFlags = HideFlags.HideAndDontSave }; trash.Add(ms[i]); if (ms[i].HasProperty("_BaseColor")) ms[i].SetColor("_BaseColor", smoke ? Color.Lerp(p.Bolt, Color.white, 0.5f) : p.Bolt); if (ms[i].HasProperty("_EmissionColor")) ms[i].SetColor("_EmissionColor", Fx.Hot(p.Bolt, smoke ? 0.5f : 4)); } r.sharedMaterials = ms; }
            foreach (var l in c.GetComponentsInChildren<SodaPointLight>(true)) l.LightColor = Fx.Hot(p.Bolt, 0.9f); return c;
        }

        public void Shot()
        {
            Heat = Mathf.Min(1, Heat + 0.085f); idle = 0; slide = 1; pull = 1; strike = 1; if (!Ready || gun == null || gun.muzzle == null) return; var m = gun.muzzle; var fx = Fx.I; var c = Look.P.BoltAt(UnityEngine.Random.value);
            // 雷电只留在枪口一小圈，不往前窜
            float k = Config.Now.MuzzleSize * 2; if (k <= 0) return; fx.Pop(Fx.Dot, m.position + m.forward * 0.05f, Fx.Hot(c, 1.6f), 0.2f * k, 0.06f, 0.06f); var side = Quaternion.AngleAxis(UnityEngine.Random.value * 360, m.forward) * m.up; fx.Zap(m.position, m.position + (side + m.forward * 0.3f) * UnityEngine.Random.Range(0.08f, 0.14f) * k, Fx.Hot(c, 2), 0.03f, 0.02f, 0.06f);
        }

        private void Glow(float dt)
        {
            if (lampMat != null) { var s = Style.Of(Look); float beat = s.Pulse <= 0 ? 0 : Mathf.Pow(0.5f + 0.5f * Mathf.Sin(Time.time * 2.6f), 3) * s.Pulse, k = (Look.Fine ? 1 : 0.3f) * flicker; if (Look.Wear > 0.7f && UnityEngine.Random.value < dt * 2) flicker = UnityEngine.Random.Range(0.2f, 0.6f); flicker = Mathf.MoveTowards(flicker, 1, dt * 5); float g1 = s.GlowPower * (0.8f + beat * 0.7f + Heat * 1.6f) * k, e1 = (1 + beat * 1.1f + Heat * (0.6f + s.Pulse)) * k; lampMat.SetColor("_EmissionColor", new Color(g1, g1, g1, 1)); gemMat.SetColor("_EmissionColor", new Color(e1, e1, e1, 1)); return; }
            if (glowMat == null) return; float w = Look.Wear; if (w > 0.6f) { if (UnityEngine.Random.value < dt * (w - 0.55f) * 9) flicker = UnityEngine.Random.Range(0.1f, 0.5f); flicker = Mathf.MoveTowards(flicker, 1, dt * 5); }     // 旧枪的电路接触不良
            float g = (0.75f + 0.12f * Mathf.Sin(Time.time * 2.2f) + Heat * 2) * flicker, e = Heat * Heat * (Look.Fine ? 2.2f : 1.2f) * Config.Now.GunArcs * flicker; glowMat.SetColor("_EmissionColor", new Color(g, g, g, 1)); gemMat.SetColor("_EmissionColor", new Color(e, e, e, 1));
        }
        /// <summary>枪机、弹匣、扳机。只动自己的模型，换弹时间还是游戏的。</summary>
        private void Move(float dt)
        {
            if (boltT == null && rigs.Count == 0) return; strike = Mathf.MoveTowards(strike, 0, dt / 0.07f); slide = Mathf.MoveTowards(slide, 0, dt / 0.085f); pull = Mathf.MoveTowards(pull, 0, dt / 0.16f); float back = slide * slide * (3 - 2 * slide), drop = 0; bool gone = false;
            if (gun != null) { var p = gun.GetReloadProgress(); if (p.inProgress && p.total > 0) { float t = p.current / p.total; drop = t < 0.3f ? Mathf.SmoothStep(0, 1, t / 0.3f) : t < 0.6f ? 1 : Mathf.SmoothStep(1, 0, (t - 0.6f) / 0.18f); gone = t > 0.3f && t < 0.6f; if (t > 0.82f) back = Mathf.Max(back, Mathf.Sin(Mathf.Clamp01((t - 0.82f) / 0.16f) * Mathf.PI)); } }
            if (rigs.Count > 0)
            {
                if (GunAct.Now != null && GunAct.Now.Inspecting && GunAct.Now.gameObject == gameObject || FirstPerson.Holds(gun)) distant = false; else if (Raid && Fx.View == null) distant = true; else { var cam = Fx.Eye(); if (cam != null && !Studio) { float size = Vector3.Distance(cam.transform.position, Root.position) * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2); distant = size > (distant ? 1.8f : 2.2f); } }      // 检视时用近层；局内俯视用远层；别处按画面里枪有多小，不是单看距离
                int left = rigs[0].Mag == null ? 0 : gun == null ? rigs[0].Mag.Rounds : Mathf.Clamp(Mathf.CeilToInt((float)gun.BulletCount * rigs[0].Mag.Rounds / gun.Capacity), 0, rigs[0].Mag.Rounds); bool hasFar = rigs.Any(q => q.Far);
                foreach (var q in rigs) { bool on = !hasFar || q.Far == distant; if (q.Root == null) continue; if (q.Root.activeSelf != on) q.Root.SetActive(on); if (on) { q.Pose(back * travel, pull, drop, gone, strike); q.Load(left); } }
                return;
            }
            boltT.localPosition = boltAt + Vector3.back * (back * travel); if (trigT != null) trigT.localRotation = Quaternion.Euler(-pull * 13, 0, 0); if (magT != null) { magT.localPosition = magAt + new Vector3(0, -0.2f, 0.05f) * drop; magT.localRotation = Quaternion.Euler(drop * 16, 0, 0); magT.localScale = gone ? Vector3.zero : Vector3.one; }
        }
        private void LateUpdate()
        {
            if (Time.unscaledTime > scanAt) { scanAt = Time.unscaledTime + 0.3f; if (!busy && count >= 0 && Parts().Count() != count) { foreach (var k in old.Keys.Where(k => k == null).ToArray()) old.Remove(k); Scan(); } }
            if (!Ready) return; float dt = Time.deltaTime; idle += dt; if (idle > 0.35f && !Studio) Heat = Mathf.MoveTowards(Heat, 0, dt * 0.38f); Glow(dt); Move(dt); Shine.Dim(Studio); var cam = Fx.Eye();
            float open = Mathf.SmoothStep(0, 1, (Heat - 0.15f) / 0.6f); foreach (var (t, at, dir, k) in feathers) if (t != null) { float bob = Mathf.Sin(Time.time * 3 + k * 5) * 0.004f; t.localPosition = at + dir * (open * 0.045f * (0.6f + k * 0.4f) + bob * open); t.localScale = Vector3.one * open; }
            float a = Mathf.Clamp01(Heat * 1.1f - 0.12f) * Config.Now.GunArcs; beat += dt; if (beat > Mathf.Lerp(0.13f, 0.045f, Heat))
            {
                beat = 0; shell.SetTextureOffset("_BaseMap", new Vector2(UnityEngine.Random.value, UnityEngine.Random.value)); shell.SetColor("_BaseColor", new Color(1.5f, 1.5f, 1.5f, UnityEngine.Random.value < 0.35f + Heat * 0.3f ? Mathf.Clamp01(a * 0.55f) : 0));
                if (skin.Count > 8 && UnityEngine.Random.value < a * 0.7f) { var s = skin[UnityEngine.Random.Range(0, skin.Count)]; for (int k = 0; k < 6; k++) { var e = skin[UnityEngine.Random.Range(0, skin.Count)]; float d = (s - e).magnitude; if (d < 0.07f || d > 0.24f) continue; Fx.I.Zap(s, e, Fx.Hot(Look.P.BoltAt(UnityEngine.Random.value), 2), 0.022f + Heat * 0.018f, 0.025f, 0.09f, Root, added.Count > 0 ? hidden[0].gameObject.layer : 9); break; } }
            }
            if (cam != null && glints.Count > 0)
            {
                mpb ??= new MaterialPropertyBlock(); foreach (var (t, r, at, dir) in glints)
                {
                    if (t == null) continue; var to = cam.transform.position - t.position; float far = to.magnitude, s = Vector3.Dot(to / Mathf.Max(0.01f, far), Root.TransformDirection(dir)), k = Mathf.Clamp01((s - 0.984f) / 0.014f); r.enabled = k > 0.01f; if (!r.enabled) continue;
                    k *= k; t.rotation = cam.transform.rotation * Quaternion.Euler(0, 0, 20 + (1 - k) * 30); t.localScale = Vector3.one * ((0.035f + Mathf.Min(0.16f, far * 0.0042f)) * (0.35f + 0.65f * k)); mpb.SetColor("_BaseColor", new Color(3.2f, 3.2f, 3.3f, k)); r.SetPropertyBlock(mpb);
                }
            }
            if (holo != null)
            {
                spin += dt * (34 + Heat * 300); ringA.localRotation = Quaternion.Euler(24, spin * 0.35f, 0) * Quaternion.Euler(0, 0, spin); ringB.localRotation = Quaternion.Euler(-38, -spin * 0.5f, 20) * Quaternion.Euler(0, 0, -spin * 1.4f); float on = Mathf.Clamp01(Heat * 2); holo.localScale = Vector3.one * Mathf.Lerp(0.75f, 1, on); var c = Fx.Hot(Look.P.Bolt, 1 + Heat); c.a = on * 0.75f; ringMat.SetColor("_BaseColor", c); ringA.gameObject.SetActive(on > 0.01f); ringB.gameObject.SetActive(on > 0.01f);
                if (ammo != null) { ammo.text = gun.BulletCount.ToString("00"); var tc = Color.Lerp(Look.P.Bolt, Color.white, 0.25f); tc.a = on; ammo.color = tc; ammo.fontMaterial.SetColor("_FaceColor", new Color(2.2f, 2.2f, 2.2f, 1)); if (cam != null) ammo.transform.rotation = cam.transform.rotation; }
            }
        }

        private void Undo()
        {
            foreach (var kv in old) if (kv.Key != null) { kv.Key.sharedMaterials = kv.Value; kv.Key.probeAnchor = null; kv.Key.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes; kv.Key.lightProbeUsage = LightProbeUsage.BlendProbes; } old.Clear(); foreach (var r in hidden) if (r != null) r.enabled = true; hidden.Clear(); foreach (var s in added) if (s != null) DestroyImmediate(s); added.Clear(); rigs.Clear(); gemMat = glowMat = null; Ready = false;
            if (setting != null) { setting.bulletPfb = bullet; setting.muzzleFxPfb = muzzle; setting = null; } if (gun != null) gun.OnShootEvent -= Shot;
        }
        private void OnDestroy() { dead = true; Undo(); foreach (var t in trash) if (t != null) Destroy(t); }
    }

    /// <summary>画好的贴图留着，换枪、换图不用重画。</summary>
    internal static class Cache
    {
        private static readonly Dictionary<string, System.Threading.Tasks.Task<Painter.Result>> made = new Dictionary<string, System.Threading.Tasks.Task<Painter.Result>>(); private static readonly List<string> order = new List<string>();
        public static System.Threading.Tasks.Task<Painter.Result> Get(Painter.Job j, Look l) { string k = j.Id + "|" + j.Size + "|" + l.Key; if (!made.TryGetValue(k, out var t)) { made[k] = t = Painter.Paint(j); order.Add(k); } return t; }
        public static void Clear() { foreach (var t in made.Values) if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) foreach (var x in new UnityEngine.Object[] { t.Result.C, t.Result.N, t.Result.M, t.Result.E }) if (x != null) UnityEngine.Object.Destroy(x); made.Clear(); order.Clear(); }
    }
}
