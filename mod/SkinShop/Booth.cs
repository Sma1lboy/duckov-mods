using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Motion;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>
    /// 过场用的场地：两个一样的影棚，各有一座改装台。一边放成品，另一边放黑枪（十连里是上一把），画面按门架的位置拼起来。
    /// 演到展示时，放黑枪的那边撤掉台子，换成这款皮肤自己的布景。商城页空闲时就搭好，商城关掉才拆。平时相机都关着，不花时间。
    /// </summary>
    internal class Booth : MonoBehaviour
    {
        private static Booth me; public Stage St, Night; public Bench Bench { get; private set; } public Hall Hall { get; private set; } public Transform Dark; /// <summary>台子和黑枪都备好了没有。</summary>
        public bool Ok { get; private set; } private int gun, w, h; private readonly List<Object> trash = new List<Object>(); private Coroutine work; internal List<Object> Trash => trash; /// <summary>扫描头打在黑枪上的光。</summary>
        public Stage Crisp; /// <summary>成品有多白。白枪在顶灯下压一压，不然窗和尾板一片死白。</summary>
        public float Pale; public Rake.Beam Scan { get; private set; } /// <summary>游戏枪身的材质，做毛坯用。</summary>
        public Material Src { get; private set; }

        public static float Ratio(Vector2 room) => room.x > 1 && room.y > 1 ? Mathf.Clamp(room.x / room.y, 0.5f, 3) : 16f / 9;
        /// <summary>按格子大小拿场地。已经有合适的就直接用。</summary>
        public static Booth Get(Vector2 room, int gun)
        {
            while (!Half(room)) { }
            Sound.Warm(); me.Black(gun); return me;
        }
        /// <summary>趁空闲先搭好。过场正在演就不动。返回假就下一格再来一次。</summary>
        public static bool Ahead(Vector2 room, int gun) { if (Show.Now != null) return true; if (!Half(room)) return false; Get(room, gun); return true; }
        /// <summary>两座影棚一次搭一座，分配显存那一下不挤在同一格。都好了返回真。</summary>
        private static bool Half(Vector2 room)
        {
            float ar = Ratio(room), high = Mathf.Sqrt(1920f * 1080 / ar); int w = Mathf.RoundToInt(high * ar), h = Mathf.RoundToInt(high); if (me != null && (me.w != w || me.h != h)) Drop(); if (me == null) { me = new GameObject("SkinShop_Booth").AddComponent<Booth>(); DontDestroyOnLoad(me.gameObject); me.w = w; me.h = h; } if (me.St != null && me.Night != null) return true;
            using (Lag.Do("搭影棚")) { var s = Stage.Make(w, h); s.Cam.backgroundColor = new Color(0.004f, 0.005f, 0.006f); s.Cam.enabled = false; if (me.St == null) me.St = s; else me.Night = s; } return false;
        }
        public static void Drop() { if (me == null) return; var b = me; me = null; b.Hall?.Drop(); foreach (var s in new[] { b.St, b.Night }) if (s != null) Destroy(s.gameObject); foreach (var x in b.trash) if (x != null) Destroy(x); Destroy(b.gameObject); }
        /// <summary>哪边在画。</summary>
        public void On(bool real, bool dark) { St.Cam.enabled = real; Night.Cam.enabled = dark; }
        public void Rest() { On(false, false); if (Bench != null) { Set(false); Bench.Cold = 1; Bench.Lamp = Bench.RingAt = Bench.Ring2At = 0; } }
        /// <summary>右边那个影棚现在是台子还是展示布景。</summary>
        public void Set(bool hall) { if (Bench == null) return; Bench.Root[1].gameObject.SetActive(!hall); Hall.Root.gameObject.SetActive(hall); if (Dark != null) Dark.gameObject.SetActive(!hall && Dark.localPosition.y < 5); }
        /// <summary>换一把黑枪。已经是这把就不动。</summary>
        public void Black(int type) { if (type == gun && (Dark != null || work != null)) return; if (work != null) StopCoroutine(work); work = StartCoroutine(Blacken(type)); }
        /// <summary>黑枪：同一把枪的外形，全部涂成哑光黑。外壳不透，看不出里面是极品还是优品。</summary>
        private IEnumerator Blacken(int type)
        {
            Ok = false; gun = type; if (Dark != null) Destroy(Dark.gameObject); Dark = null; _ = Kit.Warm(); var raw = Craft.Of(Core0(type)).Raw(type); Transform d; using (Lag.Do("摆黑枪")) d = Dark = Night.Gun(type, raw, Vector3.up * 40); var skin = d.GetComponentInChildren<Skinned>(true); var probe = Shine.Raise(new[] { Crystal.ProbeMetal + 3 }); while (skin == null || !skin.Ready || !probe.IsCompleted || !Kit.Ready && !Kit.Broken) yield return null;
            var src = ItemStatsSystem.ItemAssetsCollection.GetPrefab(type).ItemGraphic.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).First(m => m != null && m.shader.name == "SodaCraft/SodaLit"); Src = src; var black = Crystal.Blank(src, trash); var anchor = Shine.Anchor(Crystal.ProbeMetal + 3);
            foreach (var r in d.GetComponentsInChildren<MeshRenderer>(true)) { var m = r.sharedMaterial; if (m != null && m.renderQueue >= 3000 && m.HasProperty("_DstBlend") && m.GetFloat("_DstBlend") == 1) { r.forceRenderingOff = true; continue; } /* 高光一类叠加的光，黑枪上不要 */ r.sharedMaterials = Enumerable.Repeat(black, Mathf.Max(1, r.sharedMaterials.Length)).ToArray(); r.reflectionProbeUsage = ReflectionProbeUsage.Simple; r.probeAnchor = anchor; }
            Measure(type); if (Kit.Ready) { yield return null; if (Bench == null) { Bench b; using (Lag.Do("搭改装台")) b = new Bench(St, Night, trash); foreach (var _ in b.Steps()) yield return null; Bench = b; using (Lag.Do("搭展示布景")) Hall = new Hall(Night, trash); yield return null; } using (Lag.Do("换影子")) Bench.Gun(type); Bench.Sync(); Set(false); }
            Bench.Lay(d, type, Z0, Z1); if (Bench == null) { work = null; yield break; } var rake = Rake.Of(type, d); while (!rake.IsCompleted || !Rake.Has(type) && Rake.Busy(type)) yield return null; Scan = Rake.Put(type, d, Rake.Kind.Lamp, Night.Layer, trash); Ok = true; work = null; if (Show.Now == null) { On(true, false); yield return null; yield return null; if (Show.Now == null) { On(false, true); yield return null; yield return null; } if (Show.Now == null) On(false, false); }      // 先画两格，第一次画的那一顿不留给过场
        }
        /// <summary>这把枪沿枪管的两头。模型表里写了「切段」就用表里的，没写就量黑枪。</summary>
        public float Z0 { get; private set; } = -0.32f; public float Z1 { get; private set; } = 0.74f;
        private void Measure(int type)
        {
            if (GunModel.About(type)?.Cut is float[] c && c.Length == 2 && c[1] > c[0]) { (Z0, Z1) = (c[0], c[1]); return; } float a = 9, b = -9; var root = Dark.GetChild(0); foreach (var f in Dark.GetComponentsInChildren<MeshFilter>()) { var r = f.GetComponent<MeshRenderer>(); if (r == null || !r.enabled || r.forceRenderingOff || f.sharedMesh == null) continue; var box = f.sharedMesh.bounds; for (int i = 0; i < 8; i++) { float z = root.InverseTransformPoint(f.transform.TransformPoint(box.center + Vector3.Scale(box.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)))).z; a = Mathf.Min(a, z); b = Mathf.Max(b, z); } } if (b - a > 0.3f && b - a < 3) (Z0, Z1) = (a, b); Debug.Log($"[SkinShop] {type} 枪身 {Z0:0.00} 到 {Z1:0.00}");
        }
        private static string Core0(int type) => SkinShop.Core.Lines.Of(type)?.Id;

        // ---- 改装台上的机位和灯 ----
        private static readonly Quaternion coldSun = Quaternion.LookRotation(new Vector3(1.4f, -1.5f, -1.2f)), lampSun = Quaternion.LookRotation(new Vector3(-0.21f, -0.455f, -0.40f));
        /// <summary>两台相机一起摆。push 是贴近枪身，0 到 1；jolt 是震动；tall 是窄格子把视角放大几倍。</summary>
        public void Aim(float dolly, float push, Vector3 jolt, float tall, Vector3 pan)
        {
            var at = Vector3.Lerp(Bench.Look + pan, new Vector3(0.05f, 0.08f, 0.01f), push); float far = Mathf.Lerp(Bench.Far * dolly, 0.30f, push), fov = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(Bench.Fov * Mathf.Deg2Rad / 2) * tall); var dir = Vector3.Slerp(Bench.Dir, new Vector3(0.10f, 0.94f, -0.32f).normalized, push * 0.6f);
            foreach (var s in new[] { St, Night }) { var c = s.Cam.transform; c.localPosition = at + dir * far + jolt; c.rotation = Quaternion.LookRotation(-dir, Vector3.up) * Quaternion.Euler(0, 0, -7 * push); s.Cam.fieldOfView = fov; }
        }
        /// <summary>枪身上的光跟着台子的灯走，两边一样。</summary>
        public void Light() /* Crisp 那一边摆着扫过的钢枪：冷光底下主光加强、环境光压低，棱和面才分得开 */
        {
            float l = Bench.Lamp, k = Bench.Cold; var ring = Bench.RingNow(0); float sum = 0.42f * k + 0.62f * l; foreach (var s in new[] { St, Night }) { if (s == Night && Hall.Root.gameObject.activeSelf) continue; s.SunC = Color.Lerp(new Color(0.66f, 0.82f, 1), new Color(1, 0.86f, 0.68f), Mathf.Clamp01(l * 1.4f)); float crisp = s == Crisp ? 1 - Mathf.Clamp01(l * 1.6f) : 0; s.SunI = sum * (1 + 2.2f * crisp) * (s == St ? 1 - 0.55f * Pale * Mathf.Clamp01(l * 1.6f) : 1); s.Sun = Quaternion.Slerp(coldSun, lampSun, Mathf.Clamp01(l * 1.4f)); s.Air = new Color(0.07f, 0.09f, 0.12f) * k + new Color(0.13f, 0.11f, 0.09f) * l + ring * 0.35f; s.Air *= 1 - 0.5f * crisp; }
            Shine.Lum = Mathf.Clamp(0.42f * k + 0.62f * l + ring.maxColorComponent * 0.5f, 0.02f, 1) * (1 - 0.6f * Pale * Mathf.Clamp01(l * 1.6f)) * (Crisp != null ? 1 + 0.9f * (1 - Mathf.Clamp01(l * 1.6f)) : 1);
        }
    }

    /// <summary>
    /// 展示布景：每款皮肤一套，过场和商城宣传页用的是同一套。有分层图的：虚的后景、清楚的前景、飘着的碎块，中间夹着枪；没有的先用一张整图。
    /// 每层分白光和彩光，彩光按配色上色。只在要用时打开。
    /// </summary>
    internal class Hall
    {
        private class Bit { public Transform T; public Vector3 At; public float Size, Turn, Spin, Rise; public MeshRenderer White, Hue; }
        public readonly Transform Root; private readonly Stage s; private readonly MeshRenderer[] back = new MeshRenderer[2], front = new MeshRenderer[2]; private readonly List<Bit> bits = new List<Bit>(); private static readonly Mesh[] cells = new Mesh[8]; private string line = ""; private bool rich; private float age; public Color Tint = Color.white;
        /// <summary>整体多亮。</summary>
        public float Gain = 1;
        public Hall(Stage stage, List<Object> trash)
        {
            s = stage; Root = new GameObject("hall").transform; Root.SetParent(s.transform, false); MeshRenderer Quad(string n, Material m) { var g = new GameObject(n) { layer = s.Layer }; g.transform.SetParent(Root, false); g.AddComponent<MeshFilter>().sharedMesh = Fx.QuadMesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; return r; } Material Mat(int a, int b, int q, bool solid = false) { var m = Bench.Make(Texture2D.blackTexture, a, b, q, solid); trash.Add(m); return m; }
            back[0] = Quad("后白", Mat(1, 0, 2600, true)); back[1] = Quad("后彩", Mat(1, 1, 2601)); front[0] = Quad("前白", Mat(5, 10, 3100)); front[1] = Quad("前彩", Mat(1, 1, 3101)); var w = Mat(5, 10, 3050); var h = Mat(1, 1, 3051); var rnd = new System.Random(8); float R(float a, float b) => Mathf.Lerp(a, b, (float)rnd.NextDouble());
            for (int i = 0; i < 16; i++) { var b = new Bit { At = new Vector3(R(-1.1f, 1.1f), R(-1.1f, 1.1f), i < 11 ? R(2.5f, 5.5f) : R(1.05f, 1.3f)), Size = R(0.10f, 0.24f), Turn = R(0, 360), Spin = R(-9, 9), Rise = R(0.008f, 0.022f) }; if (i >= 11) b.Size *= 0.42f; b.T = new GameObject("粒").transform; b.T.SetParent(Root, false); b.White = Quad("粒白", w); b.Hue = Quad("粒彩", h); if (cells[i % 8] == null) { float u = i % 4 * 0.25f, v = i / 4 % 2 * 0.5f; var m = cells[i % 8] = new Mesh { hideFlags = HideFlags.HideAndDontSave, vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) }, uv = new[] { new Vector2(u, v), new Vector2(u, v + 0.5f), new Vector2(u + 0.25f, v + 0.5f), new Vector2(u + 0.25f, v) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } }; m.RecalculateBounds(); } b.White.GetComponent<MeshFilter>().sharedMesh = b.Hue.GetComponent<MeshFilter>().sharedMesh = cells[i % 8]; b.White.transform.SetParent(b.T, false); b.Hue.transform.SetParent(b.T, false); bits.Add(b); }
            Root.gameObject.SetActive(false);
        }
        public static string Of(Look l) => Kit.Has("幕_" + l.Line + "_后_白") || Kit.Has("景_" + l.Line) ? l.Line : "storm";
        public void Dress(Look l)
        {
            string to = Of(l); if (to == line) return; line = to; rich = Kit.Has("幕_" + line + "_后_白"); void Set(MeshRenderer r, string n) => r.sharedMaterial.SetTexture("_BaseMap", Kit.Tex(n)); foreach (var r in front) r.enabled = rich; back[1].enabled = rich; foreach (var b in bits) b.T.gameObject.SetActive(rich); if (!rich) { Set(back[0], "景_" + line); return; } string p = "幕_" + line; Set(back[0], p + "_后_白"); Set(back[1], p + "_后_彩"); Set(front[0], p + "_前_白"); Set(front[1], p + "_前_彩"); Set(bits[0].White, p + "_粒_白"); Set(bits[0].Hue, p + "_粒_彩");
        }
        /// <summary>几层都铺满画面，越近挪得越多，才有前后。lum 是整体亮度，slide、lift 是镜头左右上下挪了多少。</summary>
        public void Sync(float lum, float slide, float lift = 0)
        {
            var c = s.Cam; var t = c.transform; float half = Mathf.Tan(c.fieldOfView * Mathf.Deg2Rad / 2), k = lum * Gain; age += Calm.On ? 0 : Mathf.Min(0.05f, Time.unscaledDeltaTime); void Lay(MeshRenderer[] q, float far, float more, float move) { float h = 2 * far * half * more, w = Mathf.Max(h * 16 / 9, 2 * far * half * c.aspect * more); h = w * 9 / 16; foreach (var r in q) { r.transform.rotation = t.rotation; r.transform.position = t.position + t.forward * far + t.right * (w * (q == back ? Mathf.Clamp(slide * move, 0.5f / more - 0.5f, 0.5f - 0.5f / more) : (0.5f - 0.5f / more) * (float)System.Math.Tanh(slide * move / (0.5f - 0.5f / more))) /* 都不能移出画面，不然露出切口；前面那层慢慢停住 */) + t.up * (lift * h * move); r.transform.localScale = new Vector3(w, h, 1); } }
            Lay(back, 7, 1.12f, 0.04f); if (!rich) { back[0].sharedMaterial.SetColor("_BaseColor", Bench.Flat(Tint * (Kit.N("景_" + line) * k * 0.24f))); return; } string p = "幕_" + line; Lay(front, 0.9f, 1.12f, 0.11f); void Ink(MeshRenderer r, string n, Color x) => r.sharedMaterial.SetColor("_BaseColor", Bench.Flat(x * (Kit.N(p + n) * k)));
            float deep = line == "xray" ? 2.1f : 1; /* 片房本来就暗，不提亮会糊成一片黑 */ Ink(back[0], "_后_白", Color.white * (0.075f * deep)); Ink(back[1], "_后_彩", Tint * (0.095f * deep)); float shut = line == "amber" ? 0.2f : 1; Ink(front[0], "_前_白", Color.white * (0.40f * shut)); Ink(front[1], "_前_彩", Tint * (0.46f * shut)); Ink(bits[0].White, "_粒_白", Color.white * 0.5f); Ink(bits[0].Hue, "_粒_彩", Tint * 0.6f);
            foreach (var b in bits) { float y = Mathf.Repeat(b.At.y + age * b.Rise + 1.15f, 2.3f) - 1.15f, far = b.At.z, h = far * half; b.T.position = t.position + t.forward * far + t.right * ((b.At.x + slide * 0.12f / far) * h * c.aspect) + t.up * (y * h); b.T.rotation = t.rotation * Quaternion.Euler(0, 0, b.Turn + age * b.Spin); float room = b.At.x < -0.15f && y > 0.2f ? Mathf.Clamp01((0.35f - y) / 0.15f) : 1; b.T.localScale = Vector3.one * (b.Size * h * room); /* 左上是标题和字，不从后面过 */ }
        }
        /// <summary>枪在布景里怎么受光：主光从左上来，环境光带着布景的颜色。</summary>
        public void Light(float lum, float pale = 0) { s.Lum = lum * (1 - 0.62f * pale); s.Sun = null; if (!rich) { s.SunC = Color.Lerp(Color.white, Tint, 0.5f); s.SunI = 0.44f; s.Air = Color.Lerp(new Color(0.3f, 0.3f, 0.3f), Tint, 0.6f) * 0.34f; return; } s.SunC = Color.Lerp(Color.white, Tint, 0.18f); s.SunI = 0.52f; var a = Color.Lerp(new Color(0.42f, 0.44f, 0.48f), Tint, 0.6f); s.Air = a * 0.26f; }
        /// <summary>布景从背后打到枪边上的光。</summary>
        public Color Edge => Color.Lerp(Tint, Color.white, 0.25f) * (rich ? 1.1f : 0.6f);
        public void Drop() { if (Root != null) Object.Destroy(Root.gameObject); }
    }

    /// <summary>主题图案：外圈、里圈各转各的。金属是原色，晶体跟着皮肤的颜色发亮。只有极品有。</summary>
    internal class Emblem : MonoBehaviour
    {
        private readonly List<UnityEngine.UI.RawImage> metal = new List<UnityEngine.UI.RawImage>(), gem = new List<UnityEngine.UI.RawImage>(); private readonly Transform[] ring = new Transform[2]; private float t, turn; public float Spin = 1; public Color Tint = Color.white; public float Alpha = 1;
        public static Emblem Make(Transform parent, string line, Vector2 anchor, Vector2 at, float size, Color tint)
        {
            var r = Ui.Node("emblem", parent); r.anchorMin = r.anchorMax = anchor; r.pivot = Vector2.one * 0.5f; r.anchoredPosition = at; r.sizeDelta = Vector2.one * size; var e = r.gameObject.AddComponent<Emblem>(); e.Tint = tint;
            for (int i = 0; i < 2; i++) { var n = Ui.Node(i == 0 ? "out" : "in", r).Fill(); e.ring[i] = n; string p = "章_" + line + (i == 0 ? "_外_" : "_里_"); foreach (var k in new[] { "金", "晶" }) { var im = Ui.Node(k, n).Fill().gameObject.AddComponent<UnityEngine.UI.RawImage>(); im.texture = Kit.Tex(p + k); im.raycastTarget = false; (k == "金" ? e.metal : e.gem).Add(im); } }
            e.Late(); return e;
        }
        private void LateUpdate() { float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime); t += dt; turn += dt * Spin; Late(); }
        /// <summary>转着进来：先快后慢，落到自己的角度上。</summary>
        private void Late()
        {
            float k = Calm.On ? 1 : 1 - Mathf.Pow(1 - Mathf.Clamp01(t / 0.75f), 4), a = Alpha * Mathf.Clamp01(t / 0.22f); transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.72f, 1, k); ring[0].localRotation = Quaternion.Euler(0, 0, (1 - k) * 150 + turn * 5); ring[1].localRotation = Quaternion.Euler(0, 0, (k - 1) * 210 - turn * 9); var hot = Color.Lerp(Tint, Color.white, 0.25f + 0.6f * (1 - k)); foreach (var m in metal) m.color = new Color(1, 1, 1, a); foreach (var g in gem) g.color = new Color(hot.r, hot.g, hot.b, a);
        }
    }
}
