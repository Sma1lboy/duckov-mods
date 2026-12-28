using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>
    /// 抽枪过场。前半在改装台上：黑枪躺在台面，读数臂压着枪从枪口走到枪托，磨损数字印在台面上一直跳；成色弹出来；灯圈和顶灯亮起，
    /// 门架从枪托走到枪口，走过的地方直接就是成品；台面靠里刻出「极品」或「优品」。后半是展示：镜头贴上去切走，枪从近处甩进来停住，左下角打字，大字擦出来，极品再转出主题图案。
    /// 两个一样的影棚同时拍，一边成品一边黑枪，按门架的位置拼。真枪从头到尾只有一把，不会中途再换一次样子。
    /// 十连每把用短的，都从同一道门架底下出来，出来之前看不出是哪种；极品接着放完整的后半段。
    /// 结果在开演之前就已经存好，中途退出不会少东西。
    /// </summary>
    internal class Show : MonoBehaviour
    {
        /// <summary>一次抽取的结果。</summary>
        public class Prize { public int Gun; public Look Look; public string GunName, Note; }
        public static Show Now; public Stage St => booth.St; public Action<Show> Finished; public int At { get; private set; } = -1; public bool Resting { get; private set; }
        /// <summary>成品露出来多少，0 到 1。给测试看。</summary>
        public float Seam { get; private set; }

        private static readonly Color Gold = new Color(1, 0.66f, 0.2f), Ice = new Color(0.66f, 0.85f, 1), Amber = new Color(1, 0.46f, 0.09f), Warm0 = new Color(1, 0.80f, 0.56f), Ink = new Color(0.80f, 0.80f, 0.77f);
        private List<Prize> prizes; private Booth booth; private Stage night => booth.Night; private Bench bench => booth.Bench; private Transform real, old; private bool seen, holding; private readonly Dictionary<int, Transform> made = new Dictionary<int, Transform>();
        private RawImage view; private Wedge veil; private CanvasGroup words; private RectTransform box, back; private TextMeshProUGUI quality, title, wear, grade, note, count, hint; private Image block, cover, under; private RectTransform reveal; private FMOD.Channel hum; private int press; private Print digits, rank, class1, cooling; private MaterialPropertyBlock mpb; private MeshRenderer[] slabs, seams, shades; private readonly List<Emblem> emblems = new List<Emblem>();
        private float yaw = -86, pitch = 0.1f, dist = 1.75f, humVol, near, shutter, lum = 1; private Vector3 look = new Vector3(0, -0.02f, 0.02f), jolt, joltV; private Color coverC = new Color(0.012f, 0.014f, 0.018f);
        /// <summary>门架在台面上的 x；往哪边走（1 是从枪托到枪口）；两头。</summary>
        private float gate = 9, way = 1, butt, muzzle, z0 = -0.32f, z1 = 0.74f; private bool stagey = true;
        /// <summary>台上镜头：退多远、贴近多少。</summary>
        private float dolly = 1.05f, push;
        /// <summary>台上镜头自己的节奏：一直慢慢往里推；换灯、揭晓那一下先顿住，再推近一截；还会轻轻晃，跟着臂走一点。</summary>
        private float roll, hitch, punch, punchTo, follow, reach, reachTo; private Vector3 pan;
        private void Hit(float hold, float closer, float shake) { hitch = hold; punchTo += closer; Thump(shake); }
        private void Camera1(float dt)
        {
            if (hitch > 0) { hitch -= dt; dt = 0; } roll += dt; punch = Mathf.Lerp(punch, punchTo, 1 - Mathf.Exp(-dt * 8)); reach = Mathf.Lerp(reach, reachTo, 1 - Mathf.Exp(-dt * 5)); float x = bench.A.At.y < 0.5f ? bench.A.At.x : bench.B.At.y < 0.6f ? bench.B.At.x : 0; follow = Mathf.Lerp(follow, Mathf.Clamp(x, -0.7f, 0.7f) * 0.055f, 1 - Mathf.Exp(-dt * 2.2f)); dolly = 1.085f - 0.0165f * Mathf.Min(roll, 9) - punch;
            float n(float seed, float f) => Mathf.PerlinNoise(seed, Time.unscaledTime * f) - 0.5f; pan = Calm.On ? new Vector3(0, 0, reach) : new Vector3(follow + n(3, 0.45f) * 0.030f, n(17, 0.6f) * 0.012f, reach + n(41, 0.38f) * 0.022f);
        }
        /// <summary>黑枪上扫描头的光；成品上的边光和扫光。</summary>
        private Rake.Coat coat; /// <summary>扫过以后的枪：看得清的旧钢，带着这一件的划痕。scanAt 是扫到哪了。</summary>
        private Transform bare; private Rake.Beam bareLamp, realLamp, oldLamp; private Material steel; private float? scanAt; private Color gateC = Color.white; private float swept = -1, landed = -1;
        /// <summary>停住以后慢慢转：先把枪口转向镜头，看得到厚度，再转回去。</summary>
        private static float Turn(float t) => 27 * Mathf.Sin(t * 0.62f);
        /// <summary>一道光从枪口扫到枪托。</summary>
        private void Sweep() => swept = 0;
        /// <summary>分屏的窄格子：字往边上收、缩小一号；画面按格子的比例拍，横向看到的一样宽，枪不会被压扁或裁掉。</summary>
        private bool narrow; private float edge = 110, foot = 128, small = 1, tall = 1, lift = 0.1f, table = 1;
        /// <summary>品质当灯用的颜色：极品橙、优品蓝，和结果页那两个同一个色相，压纯一点打在金属上才看得出。门架、灯圈、刻字都用它。</summary>
        private static readonly Color Azure = new Color(0.20f, 0.52f, 1); private static Color Tier(bool fine) => fine ? Amber : Azure;
        private static Color A(Color c, float a) { c.a = a; return c; } private bool Soft => Config.Now.SoftFlash;

        public static Show Play(RectTransform parent, List<Prize> prizes, Action<Show> finished)
        {
            if (Now != null) Destroy(Now.gameObject); var r = Ui.Node("Show", parent).Fill(); var s = r.gameObject.AddComponent<Show>(); s.prizes = prizes; s.Finished = finished; Now = s; using (Lag.Do("搭过场界面")) s.Make(r); using (Lag.Do("过场第一格")) s.StartCoroutine(s.Run()); return s;
        }

        // ---------- 搭台 ----------
        private void Make(RectTransform r)
        {
            var bg = Ui.Img("bg", r, new Color(0.004f, 0.005f, 0.006f)); bg.rectTransform.Fill(); bg.raycastTarget = true;
            var room = r.rect.size; float ar = Booth.Ratio(room); tall = table = Mathf.Max(1, 16f / 9 / ar); narrow = room.x > 1 && room.x < 1700; if (narrow) { edge = 48; foot = 134; small = 0.8f; bool flat = ar > 1.2f; tall *= flat ? 1.42f : 1.15f; if (!flat) table *= 0.78f; /* 竖格子：台子两边裁掉一点，枪才不会太小 */ lift = flat ? 0.2f : 0.1f; r.gameObject.AddComponent<RectMask2D>(); }
            booth = Booth.Get(room, prizes[0].Gun); booth.Set(false); booth.On(false, true); Fx.View = St.Cam;
            view = Ui.Node("view", r).Fill().gameObject.AddComponent<RawImage>(); view.texture = St.Out; view.raycastTarget = false; veil = Ui.Node("veil", r).Fill().gameObject.AddComponent<Wedge>(); veil.Pic = night.Out; veil.raycastTarget = false; if (table > 1.05f) { var fade = Ui.Node("fade", r).Fill().gameObject.AddComponent<RawImage>(); fade.texture = Fade; fade.color = bg.color; fade.raycastTarget = false; vig = fade; }
            cover = Ui.Img("cover", r, coverC); cover.rectTransform.Fill(); cover.raycastTarget = false; back = Ui.Node("back", r).Fill(); under = Ui.Img("under", back, new Color(0.004f, 0.005f, 0.008f, 0), 0, ShopView.Fall(false)); under.rectTransform.anchorMin = Vector2.zero; under.rectTransform.anchorMax = new Vector2(1, 0.48f); under.rectTransform.offsetMin = under.rectTransform.offsetMax = Vector2.zero;
            words = Ui.Node("words", r).Fill().gameObject.AddComponent<CanvasGroup>(); words.alpha = 0; box = Ui.Node("box", words.transform); box.anchorMin = box.anchorMax = box.pivot = Vector2.zero; box.localScale = Vector3.one * small; box.anchoredPosition = new Vector2(edge, foot); float across = narrow ? (room.x - edge * 2) / small : 1200; box.sizeDelta = new Vector2(across, 290);
            TextMeshProUGUI Text(string n, float size, float y, float h, bool bold) { var t = Ui.Label(n, box, "", size, Color.white, TextAlignmentOptions.BottomLeft, bold); Put(t.rectTransform, 0, y, across, h); t.enableWordWrapping = false; return t; }
            reveal = Ui.Node("reveal", box); Put(reveal, 0, 158, across, 210); reveal.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(26, 0); quality = Text("quality", 112, 0, 210, true); quality.transform.SetParent(reveal, false); title = Text("title", 62, 86, 90, true); wear = Text("wear", 40, 26, 70, true); grade = Text("grade", 40, 26, 70, true); note = Text("note", 30, -22, 56, false); note.color = Ui.Amber; block = Ui.Img("block", box, Color.white, 0, Ui.Soft(84)); Put(block.rectTransform, 0, 0, 0, 0);
            count = Ui.Label("count", r, "", 26, Ui.Dim, TextAlignmentOptions.TopRight); count.rectTransform.anchorMin = count.rectTransform.anchorMax = count.rectTransform.pivot = Vector2.one; count.rectTransform.anchoredPosition = new Vector2(-60, -46); count.rectTransform.sizeDelta = new Vector2(300, 50);
            hint = Ui.Label("hint", r, Mates.Pad != null && (Mates.Split || Mates.Pad.lastUpdateTime > (Keyboard.current != null ? Keyboard.current.lastUpdateTime : 0)) ? Ui.L("A 跳过", "A to skip") : Ui.L("空格 跳过", "Space to skip"), 22, A(Ui.Dim, 0.7f), TextAlignmentOptions.TopLeft); hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = new Vector2(0, 1); hint.rectTransform.anchoredPosition = new Vector2(60, -46); hint.rectTransform.sizeDelta = new Vector2(400, 50);
        }
        private RawImage vig; private static Texture2D fadeT; private static Texture2D Fade { get { if (fadeT == null) { fadeT = new Texture2D(1, 64, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; for (int i = 0; i < 64; i++) { float d = Mathf.Abs(i / 63f - 0.5f) * 2; fadeT.SetPixel(0, i, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, (d - 0.55f) / 0.3f))); } fadeT.Apply(); } return fadeT; } }
        private static void Put(RectTransform t, float x, float y, float w, float h) { t.anchorMin = t.anchorMax = t.pivot = Vector2.zero; t.anchoredPosition = new Vector2(x, y); t.sizeDelta = new Vector2(w, h); }
        /// <summary>台面上的字、接缝的光、臂底下的影子。场地备好后才做得出来。</summary>
        private void Fit()
        {
            if (digits != null) return; var trash = booth.Trash; digits = new Print(bench, new Vector3(-0.232f, 0.0004f, -0.455f), 0.085f, 0.455f, trash); rank = new Print(bench, new Vector3(-0.418f, 0.0004f, -0.452f), 0.078f, 0.17f, trash); class1 = new Print(bench, new Vector3(0, 0.0085f, 0.322f), 0.236f, 0.53f, trash) { Mid = 0 }; foreach (var p in new[] { digits, rank, class1 }) p.Paint = Ink;
            slabs = bench.Both("slab", Fx.QuadMesh, bench.Mat(Fx.Dot, 5, 1, 2621)); seams = bench.Both("seam", Fx.QuadMesh, bench.Mat(Fx.Dot, 5, 1, 3015)); shades = bench.Both("shade", Fx.QuadMesh, bench.Mat(Dusk, 2, 10, 2610)); mpb = new MaterialPropertyBlock(); foreach (var q in new[] { slabs, seams, shades }) foreach (var x in q) x.enabled = false;
        }
        private static Texture2D dusk; /// <summary>一团软影子：四周白，中间黑，乘到台面上。</summary>
        private static Texture2D Dusk { get { if (dusk == null) { dusk = new Texture2D(64, 64, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { float d = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f, k = 1 - 0.72f * Mathf.SmoothStep(1, 0, d); dusk.SetPixel(x, y, new Color(k, k, k, 1)); } dusk.Apply(); } return dusk; } }
        private void Flat(MeshRenderer[] q, bool on, Vector3 at, float w, float h, Color c) { foreach (var r in q) { if (r.enabled != on) r.enabled = on; if (!on) continue; r.transform.localPosition = at; r.transform.localRotation = Quaternion.Euler(90, 0, 0); r.transform.localScale = new Vector3(w, h, 1); mpb.SetColor("_BaseColor", c); r.SetPropertyBlock(mpb); } }
        /// <summary>摆一件成品，先放在镜头外，备好了再搬进来。齿轮等展示时才转。</summary>
        private Transform Build(int i)
        {
            if (made.TryGetValue(i, out var t) && t != null) return t; using (Lag.Do("摆真枪")) t = St.Gun(prizes[i].Gun, prizes[i].Look, Vector3.up * 40); var s = t.GetComponentInChildren<Skinned>(true); if (s != null) s.WakeAt = float.PositiveInfinity; return made[i] = t;
        }
        private static bool Done(Transform t) { var s = t.GetComponentInChildren<Skinned>(true); return s != null && s.Ready; }

        // ---------- 每一帧 ----------
        private bool Pressed() { var k = Keyboard.current; var m = Mouse.current; var g = Mates.Pad; if (Mates.Split && g != null) return g.buttonSouth.wasPressedThisFrame; /* 分屏：别人点鼠标、按键盘不算 */ return k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame) || m != null && m.leftButton.wasPressedThisFrame || g != null && g.buttonSouth.wasPressedThisFrame; }
        /// <summary>给测试和外面的按钮用：等于按一次跳过。</summary>
        public void Skip() => press++;
        /// <summary>十连总览盖上来时，这边的字先收起。</summary>
        public void Quiet() { words.alpha = 0; count.text = ""; }
        /// <summary>结果页里拖着转枪。</summary>
        public void Drag(Vector2 d) { if (!holding) { yaw += landed > 0 ? Turn(landed) : 0; holding = true; } yaw -= d.x * 0.25f; pitch = Mathf.Clamp(pitch + d.y * 0.004f, -0.5f, 0.9f); }
        /// <summary>重东西落下来，镜头跟着颤一下。</summary>
        private void Thump(float k) { if (!Calm.On) joltV += new Vector3(0.22f, -0.95f, 0.1f) * k; }

        private void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime); if (!Resting && Pressed()) press++; Sound.Volume(hum, humVol); cover.color = A(coverC, shutter > 0 ? shutter : Mathf.MoveTowards(cover.color.a, seen ? 0 : 1, dt * 5)); for (int i = 0; i < 8; i++) { joltV += (-jolt * 900 - joltV * 26) * (dt / 8); jolt += joltV * (dt / 8); } /* 切成小步，不然一格超过四十来毫秒就会越震越大，镜头飞出去 */
            Frame(dt);
        }
        /// <summary>摆机位、灯和拼缝。换下一把时要当场调一次，不然会有一格露出还没盖住的真枪。</summary>
        private void Frame(float dt)
        {
            if (booth == null) return; if (!stagey) { Hang(); return; } if (bench == null || digits == null) return; Camera1(dt); Shine.Dim(true); booth.Aim(dolly, push, jolt, table, pan); booth.Light(); bench.Pools.Clear();
            var a = bench.A; var b0 = bench.B; if (a.Led > 0.01f && a.At.y < 0.6f) { bench.Pools.Add(new Bench.Pool { At = new Vector3(a.At.x, 0, -0.075f), C = new Color(0.62f, 0.78f, 1) * (a.Led * 0.85f), R = 0.13f }); bench.Pools.Add(new Bench.Pool { At = new Vector3(a.At.x, 0, -0.10f), C = new Color(0.5f, 0.7f, 1) * (a.Led * 0.20f), R = 0.34f }); } bool gating = b0.Led > 0.01f && b0.At.y < 0.5f; float dim = Soft ? 0.45f : 1; var lit = gateC * dim; float down = 1 - Mathf.Clamp01(b0.At.y / 0.5f); b0.Strip = lit * (b0.Led * 1.2f); foreach (var q in new[] { bareLamp, realLamp, oldLamp }) if (q != null) { bool mine = q == bareLamp; q.Wide = gating ? 0.10f : 0.5f; q.Reach = gating ? 0.17f : 0; q.Keep = mine && !gating ? 0.9f * (1 - Mathf.Clamp01(bench.Lamp * 1.6f)) : 0; q.At(gating ? b0.At.x : a.At.y < 0.6f ? a.At.x : 9); q.Tone(gating ? lit * (b0.Led * 2.0f * down) : mine ? new Color(0.72f, 0.86f, 1) : Color.black); } if (steel != null) { float glow = 0.24f * (1 - Mathf.Clamp01(bench.Lamp * 1.2f)) + 0.05f; steel.SetColor("_EmissionColor", new Color(glow, glow * 1.04f, glow * 1.12f, 1)); } /* 扫过的地方自己带一点亮，冷光底下才看得清划痕；顶灯开了就让给顶灯 */ if (booth.Scan != null) booth.Scan.Wide = 0.12f; booth.Scan?.At(a.At.x); booth.Scan?.Tone(new Color(0.72f, 0.86f, 1) * (a.At.y < 0.6f ? a.Led * 0.75f * (1 - a.At.y / 0.6f) : 0));
            var b = bench.B; if (b.Led > 0.01f && b.At.y < 0.5f) { for (int i = 0; i < 4; i++) bench.Pools.Add(new Bench.Pool { At = new Vector3(b.At.x, 0, -0.27f + i * 0.15f), C = lit * (b.Led * 0.55f), R = 0.15f }); }
            bench.Sync(); bool sweep = b.At.y < 0.02f && b.Led > 0.05f; Flat(seams, sweep, new Vector3(b.At.x, 0.118f, -0.02f), 0.05f, 0.42f, A(lit * (b.Led * 1.3f), 1)); Flat(shades, a.At.y < 0.7f || b.At.y < 0.5f, a.At.y < 0.7f ? new Vector3(a.At.x + 0.02f, 0.006f, 0.075f + Bench.Arm.Reach - a.At.y * 0.2f) : new Vector3(b.At.x + 0.05f, 0.006f, -0.05f), a.At.y < 0.7f ? 0.42f : 0.26f, a.At.y < 0.7f ? 0.46f : 0.66f, Color.white * Mathf.Clamp01(a.At.y < 0.7f ? (0.62f - a.At.y) / 0.5f : (0.5f - b.At.y) / 0.35f) /* 臂越低影子越重，透明度跟着颜色一起走，不会一下子跳出来 */);
            foreach (var p in new[] { digits, rank, class1 }) { p.Hot = Mathf.MoveTowards(p.Hot, 0, dt * 2.6f); if (p == cooling) p.Burn = Mathf.MoveTowards(p.Burn, 0, dt * 5); p.Sync(); }
            // 门架右边（或左边）是成品，另一边是黑枪或上一把
            float hi = Mathf.Max(butt, muzzle) + 0.12f, lo = Mathf.Min(butt, muzzle) - 0.12f; Seam = Mathf.Clamp01(way > 0 ? (hi - gate) / (hi - lo) : (gate - lo) / (hi - lo)); bool two = Seam < 1; veil.enabled = two; if (two) { float cut = scanAt ?? gate; Vector2 P(float z) => St.Cam.WorldToViewportPoint(St.transform.TransformPoint(new Vector3(cut, 0.075f, z))); if (scanAt != null) { veil.Cut(P(-0.35f), P(0.35f), false, 0.05f); return; } if (Seam <= 0) veil.All(); else veil.Cut(P(-0.35f), P(0.35f), way > 0); }
        }
        /// <summary>展示：枪悬在布景前面。</summary>
        private void Hang()
        {
            under.color = A(under.color, 0.88f * words.alpha); Shine.Lum = lum * (1 - 0.65f * (coat?.Pale ?? 0)); Shine.Dim(true); var s = booth.Hall != null ? night : St; float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime); if (landed >= 0 && !holding && !Calm.On) landed += dt; float drift = landed > 0 && !holding ? Turn(landed) : 0, nod = landed > 0 && !holding ? 0.09f * Mathf.Sin(landed * 0.5f) : 0; if (swept >= 0) { swept += dt / 0.95f; if (swept > 4.2f) swept = Calm.On ? -1 : 0; } var hall = booth.Hall; if (hall != null) coat?.Sync(hall, lum, Mathf.DeltaAngle(yaw + drift, -86), swept, Soft ? 0.7f : 1.5f); var rot = Quaternion.AngleAxis(6, Vector3.forward) * Quaternion.Euler(0, yaw + drift, 0); if (real != null) real.localRotation = rot; float longer = (z1 - z0) / 1.06f, shift = (z0 + z1) / 2 - 0.21f; var p = rot * (look + Vector3.forward * shift) + Vector3.down * lift; float far = Mathf.Lerp(dist * longer, 0.52f, near), fov = tall <= 1 ? 26 : 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(13 * Mathf.Deg2Rad) * tall); p += new Vector3(0.10f, -0.03f, 0) * near;
            var c = s.Cam.transform; var o = s.transform.position; c.position = o + p + new Vector3(0, pitch + nod, -1).normalized * far + jolt * 0.6f; c.LookAt(o + p + jolt * 0.6f); s.Cam.fieldOfView = fov; hall?.Light(lum, coat?.Pale ?? 0); hall?.Sync(lum, Mathf.DeltaAngle(yaw, -86) / 60 + drift / 40 + near);
        }

        // ---------- 顺序 ----------
        private IEnumerator Run()
        {
            using (Lag.Do("过场底声")) hum = Sound.Play("hum", 0, 1, true); bool many = prizes.Count > 1; yield return null; using (Lag.Do("过场备贴图")) Ready1(); yield return null;      // 开头几格是黑的，活分开做，一格一件
            for (int i = 0; i < prizes.Count; i++)
            {
                At = i; if (press >= 2) Pictures(); bool last = i == prizes.Count - 1; if (press >= 1000 && !last) continue; if (many) count.text = $"{i + 1} / {prizes.Count}"; yield return One(i, many); if (!last && press < 1000) { float hold = prizes[i].Look.Fine ? 0.6f : 0.30f; for (float t = 0; t < hold && press == 0; t += Time.unscaledDeltaTime) yield return null; } press = press >= 2 ? 1000 : 0;
            }
            Pictures(); if (many) for (float t = 0; t < 2 && !prizes.All(x => Thumbs.Done(x.Gun, x.Look)); t += Time.unscaledDeltaTime) yield return null;      // 一路跳过时等小图拍齐再开总览，最多等两秒
            Resting = true; hint.text = ""; Finished?.Invoke(this); while (true) yield return null;
        }
        /// <summary>按出场顺序一件件备贴图。一起算的话会互相抢，第一件反而最慢。</summary>
        private async void Ready1() { try { foreach (var p in prizes) { if (this == null) return; var c = Craft.Of(p.Look); await c.Warm(c.Raw(p.Gun)); await c.Warm(p.Look); } } catch (Exception e) { Debug.LogWarning("[SkinShop] 过场备贴图：" + e.Message); } }
        /// <summary>总览的小图：第一把摆好就开始拍；一路跳过时马上拍。</summary>
        private void Pictures() { if (pictured || prizes.Count < 2) return; pictured = true; foreach (var x in prizes) Thumbs.Of(x.Gun, x.Look); } private bool pictured;
        private static float Ease(float k) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(k)); private static float Out(float k, float p = 3) => 1 - Mathf.Pow(1 - Mathf.Clamp01(k), p);

        private IEnumerator One(int i, bool many)
        {
            coverC = new Color(0.012f, 0.014f, 0.018f); landed = swept = -1; coat = null; realLamp = oldLamp = null; scanAt = null; gateC = Color.white; if (bare != null) Destroy(bare.gameObject); bare = null; final = false; clock = 0; rankText = ""; box.anchoredPosition = new Vector2(edge, foot); var p = prizes[i]; var L = p.Look; Resting = false; foreach (var e in emblems) if (e != null) Destroy(e.gameObject); emblems.Clear(); words.alpha = 0; under.color = A(under.color, 0); quality.text = title.text = grade.text = note.text = wear.text = ""; block.rectTransform.sizeDelta = Vector2.zero; bool first = i == 0 || real == null && old == null;
            // 上一把留在黑枪那边，这一把从它底下换出来；第一把盖着的是黑枪
            if (old != null) Destroy(old.gameObject); old = null; if (real != null) { old = real; made.Remove(i - 1); } real = null; foreach (int k in made.Keys.Where(k => k < i).ToArray()) { if (made[k] != null) Destroy(made[k].gameObject); made.Remove(k); }
            float waited = 0; bool Stuck() { waited += Mathf.Min(0.2f, Time.unscaledDeltaTime); return waited > 9 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || Kit.Broken; }      // 备不好就不演了，直接给结果，不能让人卡在黑屏
            booth.Black(p.Gun); var next = Build(i); if (i == 0) yield return null; while (!booth.Ok || bench == null) { if (Stuck()) { Settle(p); yield break; } if (many) Tick(L, 0.3f); /* 单抽的数字跟着扫描从 0 走，等场地时先滚起来，开扫就会倒退 */ yield return null; } if (digits == null) { using (Lag.Do("摆台面字")) Fit(); yield return null; } (z0, z1) = (booth.Z0, booth.Z1); (butt, muzzle) = Bench.Ends(p.Gun, z0, z1); using (Lag.Do("换台上影子")) bench.Gun(p.Gun); if (i == 0) yield return null;
            if (old != null) { old.SetParent(night.transform, false); Bench.Lay(old, p.Gun, z0, z1); oldLamp = Rake.Put(p.Gun, old, Rake.Kind.Lamp, night.Layer, booth.Trash); booth.Set(false); booth.Dark.localPosition = Vector3.up * 40; booth.Dark.gameObject.SetActive(false); } else { Bench.Lay(booth.Dark, p.Gun, z0, z1); booth.Set(false); }
            stagey = true; push = 0; if (first) roll = punch = follow = 0; punchTo = 0; reachTo = 0; shutter = 0; way = first || way < 0 ? 1 : -1; gate = way > 0 ? butt + 0.6f : muzzle - 0.6f; if (first) way = 1; class1.Say("", new string[0]); rank.Say("", new string[0]); digits.Paint = Ink; digits.Open = rank.Open = class1.Open = 1; view.texture = St.Out; booth.On(false, true); Fx.View = St.Cam; if (vig != null) vig.enabled = true; using (Lag.Do("过场第一次写字")) Tick(L, 0);
            if (first) { bench.Cold = 0.55f; bench.Lamp = 0; bench.RingAt = bench.Ring2At = 0; bench.A.At = new Vector3(muzzle - 0.55f, 0.62f, 0); bench.B.At = new Vector3(butt + 0.25f, 0.95f, 0); bench.A.Led = bench.B.Led = 0; } using (Lag.Do("过场第一次摆位")) Frame(0); seen = true;
            IEnumerator go = Table(i, p, next, many, first, Stuck); while (go.MoveNext()) yield return go.Current; if (bad) { bad = false; yield break; }
            if (press > 0) { Settle(p, many); yield break; } if (many && !L.Fine) { yield return Brief(p); yield break; }
            yield return Present(p, many);
        }
        private bool bad;

        /// <summary>台上那半场。单抽按完整的走，十连走短的。</summary>
        private IEnumerator Table(int i, Prize p, Transform next, bool many, bool first, Func<bool> stuck)
        {
            var L = p.Look; bool quick = many; float begin = Time.unscaledTime; humVol = 0.4f; bool there = false; int warm = 0; bool hold = !quick; if (hold) bare = Rake.Bare(p.Gun, booth.Src, L.Wear, St, booth.Trash, out bareLamp, out steel); booth.Crisp = bare != null ? St : null; booth.Pale = Rake.Coat.PaleOf(L); if (bare != null) Bench.Lay(bare, p.Gun, z0, z1); float T() => Time.unscaledTime - begin; var a = bench.A; var b = bench.B; void Seat() { if (!there && !hold && Done(next)) { there = true; real = next; Bench.Lay(real, p.Gun, z0, z1); realLamp = Rake.Put(p.Gun, real, Rake.Kind.Lamp, St.Layer, booth.Trash); Frame(0); if (i + 1 < prizes.Count && press < 1000) Build(i + 1); Pictures(); booth.On(true, true); /* 先在黑枪底下画几格，第一次画的那一顿就藏住了 */ } if (there && ++warm == 6) booth.On(false, true); }
            if (!quick || first)
            {
                // 冷光一盏盏稳住，读数臂从枪口那头压下来
                float open = quick ? 0.35f : 0.42f, come = quick ? 0 : 0.52f, scan = quick ? 0 : 1.80f; for (float t = 0; (t = T()) < open + come && press == 0;) { Seat(); bench.Cold = 0.55f + 0.45f * Ease(t / 0.5f); if (come <= 0 && t > 0.25f) Tick(L, 1); if (come > 0 && t > open) { float k = (t - open) / come; if (!lowered) { lowered = true; Sound.Play("servo", 0.75f); } a.At = new Vector3(Mathf.Lerp(muzzle - 0.55f, muzzle - 0.02f, Out(k, 2.2f)), Mathf.Lerp(0.62f, 0, Ease(k)), 0); a.Led = Mathf.Clamp01(k * 3 - 1.6f); } yield return null; } lowered = false;
                if (come > 0 && press == 0)
                {
                    Sound.Play("clunk", 0.85f); Hit(0.05f, 0.012f, 1.15f); Sound.Play("scan", 0.55f); booth.On(true, true); float s0 = T(), from = muzzle - 0.02f, over = butt + 0.03f; for (float t; (t = T() - s0) < scan && press == 0;)
                    {
                        float k = Mathf.Clamp01(t / scan), crawl = Mathf.Lerp(k, Ease(k), 0.55f); a.At = new Vector3(Mathf.Lerp(from, over, crawl), 0, 0); scanAt = a.At.x; Read(L, crawl); a.Led = 1 + 0.12f * Mathf.Sin(t * 31) * Mathf.Sin(t * 13);
                        yield return null;
                    }
                    if (press == 0) { Final(L); Swap(p); hold = false; rising = StartCoroutine(Rise(a, over)); for (float t = 0; t < 0.16f && press == 0; t += Time.unscaledDeltaTime) { Seat(); yield return null; } if (press == 0) { Stamp(L); Thump(0.35f); } for (float t = 0; t < 0.26f && press == 0; t += Time.unscaledDeltaTime) { Seat(); yield return null; } }
                }
            }
            hold = false; if (press > 0) yield break; while (!there || warm < 5) { Seat(); if (stuck()) { Settle(p, many); bad = true; yield break; } Tick(L, 0.3f); yield return null; }

            // 灯圈从右往左亮过去，顶灯亮。这时极品和优品完全一样
            if (first) { Sound.Play("power", quick ? 0.6f : 0.85f); float len = quick ? 0.28f : 0.42f, t0 = T(); Hit(0.15f, 0.028f, 0.45f); bench.Ring = Warm0 * 0.42f; bench.Ring2 = Warm0 * 0.42f; for (float t; (t = T() - t0) < len && press == 0;) { bench.RingAt = Ease(t / len); bench.Lamp = Soft ? 0.8f * Ease(t / len) : Flick(t / len) * 0.9f; Tick(L, 1); yield return null; } bench.RingAt = 1; bench.Lamp = 0.9f; }
            else { bench.Ring = Warm0 * 0.42f; bench.RingAt = 1; bench.Ring2At = 0; bench.Lamp = 0.9f; }

            // 门架落在枪托那头，锁住，走过去；走过的地方就是成品
            float edge0 = way > 0 ? butt + 0.10f : muzzle - 0.10f, edge1 = way > 0 ? muzzle - 0.10f : butt + 0.10f, drop = quick ? first ? 0.30f : 0.0f : 0.34f, walk = quick ? 0.74f : 1.5f; booth.On(true, true); /* 门架一落下右边就会露出成品那边，得先画起来，不然露出来的是旧的一格 */ gate = edge0; float g0 = T(); if (!quick || first) { Sound.Play("servo", 0.7f, 0.85f); for (float t; (t = T() - g0) < drop && press == 0;) { float k = t / drop; b.At = new Vector3(edge0, 0.95f * (1 - k * k), 0); b.Led = Mathf.Clamp01(k * 2 - 1) * 0.5f; Tick(L, 1); yield return null; } Sound.Play("clunk", 1); Thump(1.3f); }
            var slide = Sound.Play("gate", quick ? 0.6f : 0.85f, quick ? 1.9f : 1); g0 = T(); while (T() - g0 < walk && press == 0) { float k = (T() - g0) / walk; gate = Mathf.Lerp(edge0, edge1, Mathf.Lerp(k, Ease(k), 0.6f)); b.At = new Vector3(gate, 0, 0); b.Led = Mathf.Lerp(0.6f, 1, Mathf.Clamp01(k * 6)); gateC = Color.Lerp(Color.white, Tier(L.Fine), Ease((T() - g0) / (quick ? 0.12f : 0.22f))); if (rankText == "" && k > (quick ? 0.35f : 0)) Stamp(L); if (k < 0.55f) Tick(L, 1); else Final(L); yield return null; }
            if (press > 0) { Sound.Stop(slide); yield break; } Final(L); if (rankText == "") Stamp(L); gate = way > 0 ? -9 : 9; b.Led = 0.5f; Sound.Play("clunk", quick ? 0.5f : 0.7f, 1.15f); Thump(0.5f); booth.On(true, false); lifting = StartCoroutine(Lift(b, edge1, quick && i + 1 < prizes.Count && !L.Fine));

            // 台面靠里刻出等级。到这一刻才分得出是哪种
            yield return Carve(L, quick);
        }
        /// <summary>扫完了：扫过的那把搬到黑枪的位置上，这边腾出来给成品。两边长得一样，看不出换过。</summary>
        private void Swap(Prize p) { scanAt = null; if (bare == null) return; booth.Crisp = night; bare.SetParent(night.transform, false); Bench.Lay(bare, p.Gun, z0, z1); if (booth.Dark != null) booth.Dark.localPosition = Vector3.up * 40; Frame(0); }
        /// <summary>读数跟着已经扫过的长度走，扫完正好是最终值。</summary>
        private void Read(Look L, float k) { if (final) return; Write(L.Wear * k); if (Time.unscaledTime - rolled < 0.06f) return; rolled = Time.unscaledTime; Sound.Play("roll", 0.16f, 0.9f + 0.35f * k); }
        private Coroutine lifting, rising; private bool lowered;
        /// <summary>读完数，读数臂抬走，不等它走完就开灯。</summary>
        private IEnumerator Rise(Bench.Arm a, float x) { Sound.Play("servo", 0.6f, 1.18f); for (float t = 0; t < 0.5f && stagey; t += Time.unscaledDeltaTime) { float u = t / 0.5f; a.At = new Vector3(x + 0.35f * u * u, 0.62f * u * u * (0.4f + 0.6f * u), 0); a.Led = 1 - u; yield return null; } a.At = new Vector3(0, 9, 0); a.Led = 0; }
        private string rankText = "";
        /// <summary>走完抬起来让开。十连里就停在这头等下一把。</summary>
        private IEnumerator Lift(Bench.Arm b, float x, bool stay) { if (stay) { b.At = new Vector3(x, 0, 0); b.Led = 0.25f; yield break; } for (float t = 0; t < 0.5f; t += Time.unscaledDeltaTime) { float k = t / 0.5f; b.At = new Vector3(x, 0.95f * k * k, 0); b.Led = 0.5f * (1 - k); yield return null; } b.At = new Vector3(0, 9, 0); b.Led = 0; }
        private static float Flick(float k) => k < 0.12f ? 0 : k < 0.2f ? 0.7f : k < 0.3f ? 0.15f : k < 0.42f ? 0.9f : k < 0.5f ? 0.45f : Mathf.Lerp(0.8f, 1, (k - 0.5f) * 2);

        /// <summary>一道窄光从左划到右，刚刻出来的地方是白热的，慢慢凉成本色。极品灯圈一起换成橙色。</summary>
        private IEnumerator Carve(Look L, bool quick)
        {
            bool fine = L.Fine; string key = fine ? Ui.L("极品", "Exquisite") : Ui.L("优品", "Standard"); class1.Open = 0; /* 先藏好再写字：写字当场就上屏，反过来会整块先闪一格 */ class1.Say(key, new[] { key }); class1.Paint = fine ? new Color(1, 0.40f, 0.06f) : new Color(0.34f, 0.64f, 1); float w = class1.Wide + 0.10f; var at = new Vector3(class1.Left - 0.05f, 0.0095f, 0.440f); class1.Burn = fine ? 2.6f : 1.3f; reachTo = fine ? 0.045f : 0.025f; var c = Tier(fine); Sound.Play("engrave", fine ? 1 : 0.6f, quick ? 1.25f : 1); Sound.Play(fine ? "fine" : "good", fine ? 0.9f : 0.55f); bench.Ring2 = Bench.Deep(Tier(fine)) * (fine ? Soft ? 0.55f : 0.95f : Soft ? 0.35f : 0.55f); if (fine) Hit(0.10f, quick ? 0.02f : 0.05f, 1.5f); else Hit(0, 0.02f, 0.5f);
            float lamp0 = bench.Lamp; float len = fine ? 0.46f : 0.34f; for (float t = 0; t < len && press == 0; t += Time.unscaledDeltaTime) { float k = t / len, b = Mathf.Lerp(k, Ease(k), 0.5f), glare = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * 0.6f + 0.4f; Flat(slabs, true, at + new Vector3(w * b, 0, 0), 0.040f, 0.34f, new Color(c.r + 0.35f, c.g + 0.35f, c.b + 0.35f, 1) * ((Soft ? 1.0f : 2.4f) * glare * Mathf.Clamp01((1 - k) * 8))); class1.Open = Mathf.Clamp01((b * w - 0.05f) / Mathf.Max(0.01f, class1.Wide)); class1.Hot = fine ? 1.5f : 0.7f; bench.Lamp = Mathf.Lerp(lamp0, fine ? 0.42f : 0.62f, Ease(t / 0.3f)); bench.Cold = Mathf.Lerp(1, fine ? 0.55f : 0.85f, Ease(t / 0.3f)); bench.Ring2At = Mathf.Clamp01(k * 1.15f); yield return null; } Flat(slabs, false, at, 1, 1, c); class1.Open = 1; bench.Ring2At = 1; cooling = class1;
            rank.Paint = fine ? new Color(1, 0.46f, 0.10f) : new Color(0.45f, 0.70f, 1); bench.Lamp = Mathf.Min(bench.Lamp, fine ? 0.42f : 0.62f); float hold = quick ? fine ? 0.6f : 0.22f : fine ? 1.0f : 0.40f, l0 = bench.Lamp; for (float t = 0; t < hold && press == 0; t += Time.unscaledDeltaTime) { class1.Hot = Mathf.Max(class1.Hot, fine ? 1.0f + 0.12f * Mathf.Sin(t * 7) : 0.45f); bench.Lamp = Mathf.Lerp(l0, fine ? 0.62f : l0, Ease(t / 0.8f)); yield return null; }
        }
        /// <summary>十连里的优品：台面上一亮就过，不切走。</summary>
        private IEnumerator Brief(Prize p) { words.alpha = 1; Names(p, true); quality.text = ""; wear.text = grade.text = note.text = ""; if (!string.IsNullOrEmpty(p.Note)) title.text += "<size=30>   <color=#F0A13A>" + p.Note + "</color></size>"; box.anchoredPosition = new Vector2(edge, foot - 186 * small); /* 成色和磨损台面上已经有了，名字放低，不压台面的数字 */ Final(p.Look); for (float t = 0; t < 0.5f && press == 0; t += Time.unscaledDeltaTime) yield return null; }

        /// <summary>镜头贴上去，借这一下切走；枪从近处甩进自己的布景里停住，左下角一行行打出来。</summary>
        private IEnumerator Present(Prize p, bool many)
        {
            var L = p.Look; bool fine = L.Fine; Sound.Play("dive", fine ? 0.8f : 0.5f, fine ? 1 : 1.25f); float len = fine ? 0.56f : 0.44f, top = Soft ? 0.25f : 0.46f; var hue = Color.Lerp(Pure(Style.Of(L).Glow), Color.white, 0.45f); coverC = hue; for (float t = 0; t < len && press == 0; t += Time.unscaledDeltaTime) { float k = t / len; push = k < 0.16f ? -0.05f * Mathf.Sin(k / 0.16f * Mathf.PI) : Mathf.Pow((k - 0.16f) / 0.84f, 2.1f); float f = Mathf.Clamp01((k - 0.80f) / 0.20f); shutter = Mathf.Max(0.001f, top * f * f); yield return null; } if (press > 0) { Settle(p, many); yield break; }
            near = 1; yaw = -128; lum = Soft ? 1 : 1.7f; shutter = top; Enter(p); yield return null; Sound.Play("whip", fine ? 1 : 0.8f); float land = fine ? 0.62f : 0.46f; bool hit = false; words.alpha = 1; Type(p); float q0 = Time.unscaledTime;
            for (float t = 0; press == 0; t = Time.unscaledTime - q0)
            {
                float k = Out(t / land, 4); near = 1 - k; yaw = Mathf.Lerp(-128, -86, Out(t / (land * 1.25f), 4)); lum = 1 + (Soft ? 0 : 0.7f) * Mathf.Clamp01(1 - t / 0.3f); shutter = Mathf.Max(0.001f, top * Mathf.Pow(Mathf.Clamp01(1 - t / 0.2f), 2)); if (hit && landed < 0) landed = 0; if (!hit && t > land * 0.55f) { hit = true; Sound.Play("thud", fine ? 1 : 0.6f); Thump(0.8f); }
                Typed(p, t - 0.18f); if (fine && swept < 0 && t > 0.75f) Sweep(); if (t > (fine ? 1.95f : 0.72f)) break; yield return null;
            }
            if (press > 0) { Settle(p, many); yield break; } near = 0; yaw = -86; lum = 1; shutter = 0; Line(L, 1); if (landed < 0) landed = 0; if (swept < 0) Sweep(); if (Skin() is Skinned s) s.WakeAt = Time.unscaledTime; yield return Name0(p); if (press > 0) { Settle(p, many); yield break; }
            if (fine) { yield return Badges(p); for (float t = 0; t < (many ? 1.0f : 1.5f) && press == 0; t += Time.unscaledDeltaTime) yield return null; } Settle(p, many);
        }
        private Skinned Skin() => real != null ? real.GetComponentInChildren<Skinned>(true) : null;
        /// <summary>换到展示布景。</summary>
        private void Enter(Prize p)
        {
            stagey = false; scanAt = null; if (bare != null) Destroy(bare.gameObject); bare = null; if (lifting != null) StopCoroutine(lifting); lifting = null; if (old != null) Destroy(old.gameObject); old = null; veil.enabled = false; if (vig != null) vig.enabled = false; Seam = 1; if (booth.Hall != null) { booth.Set(true); booth.Hall.Dress(p.Look); booth.Hall.Tint = Color.Lerp(Pure(Style.Of(p.Look).Glow), Color.white, 0.12f); realLamp?.Tone(Color.black); realLamp = null; if (real != null) { real.SetParent(night.transform, false); coat = new Rake.Coat(p.Gun, real, p.Look, booth.Hall, night.Layer, booth.Trash) { Lean = 0.6f }; } view.texture = night.Out; booth.On(false, true); Fx.View = night.Cam; } else { view.texture = St.Out; booth.On(true, false); Fx.View = St.Cam; }
            if (real != null) { real.localPosition = Vector3.zero; real.localScale = Vector3.one; } dist = 1.70f; pitch = 0.1f; Frame(0);
        }
        /// <summary>直接摆到结束的样子。跳过、备不好的时候也走这里。</summary>
        private void Settle(Prize p, bool many = false)
        {
            var L = p.Look; if (real == null && made.TryGetValue(At, out var t) && t != null) real = t; if (stagey) Enter(p); near = 0; lum = 1; shutter = 0; if (landed < 0) landed = 0; if (!holding) yaw = -86; seen = true; words.alpha = 1; Names(p, false); Final(L); Line(L, 1); quality.text = L.QualityName; quality.color = L.Fine ? Gold : Ice; quality.alpha = title.alpha = note.alpha = grade.alpha = wear.alpha = 1; foreach (var w in new[] { title, wear, grade, note }) w.maxVisibleCharacters = 9999; block.rectTransform.sizeDelta = Vector2.zero; Put(reveal, 0, 158, box.sizeDelta.x, 210); if (L.Fine && emblems.Count == 0) Crest(p); if (Skin() is Skinned s && float.IsInfinity(s.WakeAt)) s.WakeAt = Time.unscaledTime; Seam = 1;
        }
        /// <summary>颜色压纯一点，透明的枪才透亮，不会发灰。冰蓝和金色只给字用。</summary>
        private static Color Pure(Color c) { float m = Mathf.Max(0.01f, c.maxColorComponent); return new Color(Mathf.Pow(c.r / m, 1.6f), Mathf.Pow(c.g / m, 1.6f), Mathf.Pow(c.b / m, 1.6f)); }

        // ---------- 左下角 ----------
        private void Names(Prize p, bool brief) { var L = p.Look; title.text = Ui.L(L.P.Zh, L.P.En) + "<size=38>   <color=#D5DBE2>" + L.LineName + "   " + p.GunName + "</color></size>"; title.color = Color.Lerp(Style.Of(L).Glow, Color.white, 0.72f); note.text = p.Note ?? ""; if (brief) { Line(L, 1); quality.alpha = 0; } }
        /// <summary>这个磨损比多少同款新：按设置里的成色权重和上限算出来的，不是编的数。</summary>
        public static double Newer(double wear) { var o = Config.Now.Odds; double lo = 0, sum = 0; for (int g = 0; g < 5; g++) { double hi = o.GradeTop[Core.Odds.GradeNames[g]], c = o.GradeChance(g); if (wear >= hi) { lo = hi; continue; } sum += c * (wear <= lo ? 1 : (hi - wear) / Math.Max(1e-6, hi - lo)); lo = hi; } return Math.Min(1, Math.Max(0, sum)); }
        private void Line(Look L, float k) { grade.text = L.GradeName; grade.color = Color.Lerp(new Color(0.85f, 0.95f, 1), new Color(0.86f, 0.68f, 0.55f), L.Grade / 4f); float x = grade.GetPreferredValues().x + 22; Put(wear.rectTransform, x, 26, Mathf.Max(100, box.sizeDelta.x - x), 70); wear.text = "<size=26><color=#AEB9C0>" + Ui.L("磨损", "Wear") + "</color></size> " + (L.Wear * 100).ToString("0.00") + "<size=26><color=#AEB9C0>   " + Ui.L($"比 {Newer(L.Wear) * 100 * k:0.0}% 的同款新", $"newer than {Newer(L.Wear) * 100 * k:0.0}%") + "</color></size>"; }
        private void Type(Prize p) { Names(p, false); Line(p.Look, 0); quality.text = ""; foreach (var w in new[] { title, wear, grade, note }) { w.alpha = 1; w.maxVisibleCharacters = 0; } typed = 0; }
        private int typed;
        /// <summary>一个字一个字打出来，百分比跟着往上滚。</summary>
        private void Typed(Prize p, float t)
        {
            if (t < 0) return; int n = Mathf.FloorToInt(t * 38); title.maxVisibleCharacters = n; int a = n - title.textInfo.characterCount / 2; grade.maxVisibleCharacters = Mathf.Max(0, a); Line(p.Look, Out((t - 0.45f) / (p.Look.Fine ? 1.3f : 0.25f), 2.4f)); wear.maxVisibleCharacters = Mathf.Max(0, a - 2); note.maxVisibleCharacters = Mathf.Max(0, a - 14); if (n / 3 != typed / 3 && a < 26) Sound.Play("roll", 0.14f, 1.25f); typed = n;
        }
        /// <summary>一道窄光从左划到右，划过的地方字就亮着。</summary>
        private IEnumerator Name0(Prize p)
        {
            var L = p.Look; bool fine = L.Fine; quality.text = L.QualityName; var ink = fine ? Gold : Ice; float wide = quality.GetPreferredValues().x + 40, high = reveal.sizeDelta.y, full = box.sizeDelta.x; quality.color = Color.white; Sound.Play("stamp", fine ? 0.8f : 0.55f, fine ? 0.85f : 1.1f); if (fine) Sound.Play("thud", 0.55f, 1.3f); float len = fine ? 0.38f : 0.28f; for (float t = 0; t < len && press == 0; t += Time.unscaledDeltaTime) { float k = Ease(t / len); Put(reveal, 0, 158, Mathf.Max(1, wide * k), high); quality.color = Color.Lerp(Color.white, ink, k * 0.8f); Put(block.rectTransform, wide * k - 40, 160, 80, 170); block.color = A(Color.Lerp(ink, Color.white, 0.6f), (Soft ? 0.4f : 0.95f) * Mathf.Sin(Mathf.Clamp01(t / len) * Mathf.PI)); yield return null; } Put(reveal, 0, 158, full, high); quality.color = ink; block.rectTransform.sizeDelta = Vector2.zero;
        }
        /// <summary>主题图案：左边一个大的在字上方，右上一个小的。</summary>
        private void Crest(Prize p) { if (booth.Hall == null) return; var line = Hall.Of(p.Look); var c = Color.Lerp(Pure(Style.Of(p.Look).Glow), Color.white, 0.15f); var s = ((RectTransform)transform).rect.size; float m = Mathf.Min(s.y, s.x * 0.7f); emblems.Add(Emblem.Make(back, line, Vector2.zero, new Vector2(-m * 0.02f, m * 0.64f), m * 0.48f, c)); emblems.Add(Emblem.Make(back, line, Vector2.one, new Vector2(-m * 0.07f, -m * 0.06f), m * 0.36f, c)); emblems[0].Alpha = 0.32f; emblems[1].Alpha = 0.45f; /* 退到后面去，也不压左下的字 */ emblems[1].Spin = -1; }
        private IEnumerator Badges(Prize p) { Sound.Play("crest", 0.9f); Crest(p); yield return null; }

        // ---- 磨损和成色，台面上那份 ----
        private float rolled, clock; private bool final; private string shownWear = "";
        private void Write(double w) { var s = (w * 100).ToString("0.00000"); shownWear = s; if (digits != null) digits.Say(s, s.Select(c => c.ToString()), 0.92f); wear.text = "<size=26><color=#AEB9C0>" + Ui.L("磨损", "Wear") + "</color></size> " + (w * 100).ToString("0.00"); }
        /// <summary>从 0 一路往上滚，只升不降，停在最终值。speed 小于 1 是还在等东西备好，慢慢走，不提前停下。</summary>
        private void Tick(Look L, float speed)
        {
            clock = Mathf.Min(clock + Time.unscaledDeltaTime * speed / (prizes.Count > 1 ? 0.7f : 2.75f), 0.985f); if (final) return; Write(L.Wear * (1 - Mathf.Pow(1 - clock, 1.6f))); if (Time.unscaledTime - rolled < Mathf.Lerp(0.05f, 0.11f, clock)) return; rolled = Time.unscaledTime; Sound.Play("roll", 0.16f, 0.9f + 0.35f * clock);
        }
        private void Final(Look L) { if (final) return; final = true; Write(L.Wear); if (digits != null) digits.Hot = 0.5f; if (stagey && press == 0) Sound.Play("tick", 0.6f, 0.8f); }
        private void Stamp(Look L) { rankText = L.GradeName; rank.Say(L.GradeName, new[] { L.GradeName }); rank.Hot = 0.8f; rank.Paint = Color.Lerp(new Color(0.75f, 0.86f, 0.95f), new Color(0.86f, 0.62f, 0.45f), L.Grade / 4f); Sound.Play("stamp", 0.65f); }
        private void OnDestroy()
        {
            Sound.Stop(hum); if (Now == this) Now = null; foreach (var t in made.Values) if (t != null) Destroy(t.gameObject); if (real != null) Destroy(real.gameObject); if (old != null) Destroy(old.gameObject); if (bare != null) Destroy(bare.gameObject); digits?.Drop(); rank?.Drop(); class1?.Drop(); foreach (var q in new[] { slabs, seams, shades }) if (q != null) foreach (var x in q) if (x != null) Destroy(x.gameObject); Shine.Lum = 1; if (booth == null) return; if (Fx.View == booth.St.Cam || Fx.View == booth.Night.Cam) Fx.View = null; if (ShopView.Instance != null && ShopView.Instance.open) booth.Rest(); else Booth.Drop();      // 商城还开着就留着影棚，再抽一次不用重搭
        }
    }

    /// <summary>一张图只露出斜线一侧的那部分。用来把两台相机的画面沿门架拼起来。</summary>
    internal sealed class Wedge : MaskableGraphic
    {
        public Texture Pic; private Vector2 a, b; private bool left, all = true; public override Texture mainTexture => Pic != null ? Pic : base.mainTexture;
        public void All() { if (all) return; all = true; SetVerticesDirty(); } private float soft; /// <summary>soft 是柔边多宽，按画面宽度算，0 是一刀切。</summary>
        public void Cut(Vector2 p, Vector2 q, bool keepLeft, float soft = 0) { all = false; this.soft = soft; if (p.y > q.y) (p, q) = (q, p); a = p; b = q; left = keepLeft; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear(); var r = GetPixelAdjustedRect(); var p = new List<Vector2> { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            var d = b - a; float len = Mathf.Max(1e-5f, d.magnitude); float Side(Vector2 v) { float s = (d.x * (v.y - a.y) - d.y * (v.x - a.x)) / len; return left ? s : -s; }
            List<Vector2> Clip(List<Vector2> q, Func<Vector2, float> f) { var o = new List<Vector2>(); for (int i = 0; i < q.Count; i++) { var u = q[i]; var v = q[(i + 1) % q.Count]; float s = f(u), t = f(v); if (s >= 0) o.Add(u); if (s >= 0 != t >= 0) o.Add(Vector2.Lerp(u, v, s / (s - t))); } return o; }
            void Fill(List<Vector2> q, bool fade) { int n = h.currentVertCount; foreach (var v in q) { var c = color; if (fade) c.a *= Mathf.Clamp01(Side(v) / soft + 0.5f); h.AddVert(new Vector3(r.x + r.width * v.x, r.y + r.height * v.y), c, v); } for (int i = 2; i < q.Count; i++) h.AddTriangle(n, n + i - 1, n + i); }
            if (all) Fill(p, false); else if (soft <= 0) Fill(Clip(p, Side), false); else { Fill(Clip(p, v => Side(v) - soft / 2), false); Fill(Clip(Clip(p, v => Side(v) + soft / 2), v => soft / 2 - Side(v)), true); }
        }
    }
}
