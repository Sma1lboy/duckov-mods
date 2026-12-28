using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Contracts
{
    /// <summary>空投用的模型和贴图，全部在运行时用代码做出来，没有外来素材。</summary>
    internal static class Models
    {
        private static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>(); private static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>(); private static Texture2D puff, plane, ring, pool;
        private static Color Hex(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        private static readonly Dictionary<string, (int tint, float metal, float smooth, int glow)> kinds = new Dictionary<string, (int, float, float, int)> { { "shell", (0x8A9C68, .05f, .3f, 0) }, { "rib", (0x6B7C50, .05f, .3f, 0) }, { "steel", (0xB4BCBE, .45f, .5f, 0) }, { "wood", (0x9A7446, 0, .12f, 0) }, { "strap", (0xF08236, 0, .2f, 0) }, { "dark", (0x3A4246, .2f, .35f, 0) }, { "cloth", (0xE2723A, 0, .1f, 0) }, { "cloth2", (0xE9E4D6, 0, .1f, 0) }, { "cord", (0xCFC8B4, 0, .1f, 0) }, { "lamp", (0xFF4A2A, 0, .4f, 0xFF4A2A) }, { "white", (0xFFFFFF, 0, .2f, 0) }, /* 警报箱：深灰箱体，红色警示带 */ { "ashell", (0x3C4146, .25f, .35f, 0) }, { "arib", (0x2B2F33, .25f, .35f, 0) }, { "astrap", (0xD9291F, 0, .3f, 0x5A0A06) } };

        /// <summary>和场景同一套着色器，光照、阴影、夜色都跟着走。</summary>
        public static Material Mat(string k)
        {
            if (mats.TryGetValue(k, out var m) && m != null) return m; var e = kinds[k]; var s = Shader.Find("SodaCraft/SodaLit") ?? Shader.Find("Universal Render Pipeline/Lit"); m = mats[k] = new Material(s) { name = "CT_" + k, enableInstancing = true }; var c = Hex(e.tint);
            foreach (var p in new[] { "_Tint", "_MaskTint", "_BaseColor", "_Color" }) if (m.HasProperty(p)) m.SetColor(p, c); void F(string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
            F("_Metallic", e.metal); F("_Smoothness", e.smooth); F("_AlphaCutoff", 0); F("_ORGNormalIntensity", 0); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", Texture2D.whiteTexture); if (e.glow != 0 && m.HasProperty("_EmissionColor")) { if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", Texture2D.whiteTexture); m.SetColor("_EmissionColor", Hex(e.glow) * 2.4f); } return m;
        }
        private static GameObject Part(Transform p, string k, Shape s, bool shade = true)
        {
            var m = new Mesh { name = "CT_" + k, indexFormat = s.v.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.SetVertices(s.v); m.SetNormals(s.n); m.SetUVs(0, s.uv); m.SetTriangles(s.tri, 0); m.RecalculateBounds(); m.RecalculateTangents(); var go = new GameObject(k); go.transform.SetParent(p, false); go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = Mat(k); r.shadowCastingMode = shade ? ShadowCastingMode.On : ShadowCastingMode.Off; go.AddComponent<Scrap>().mesh = m; return go;
        }

        /// <summary>把军用货箱改成警报箱的样子：同一个模型，深灰箱体、红色警示带，去掉空投的白十字，灯放大。远看不会当成空投。</summary>
        public static void Alarm(Transform crate, Renderer lamp)
        {
            foreach (var r in crate.GetComponentsInChildren<MeshRenderer>(true)) { if (r.name == "white") r.enabled = false; else if (r.name == "shell" || r.name == "rib" || r.name == "strap") r.sharedMaterial = Mat("a" + r.name); }
            if (lamp != null) { var t = lamp.transform; var mf = lamp.GetComponent<MeshFilter>(); var c = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.center : Vector3.zero; t.localScale = Vector3.one * 1.8f; t.localPosition = -c * 0.8f; /* 网格的顶点带着位置，绕灯自己的中心放大 */ }
        }

        /// <summary>军用货箱：木托盘、带筋的箱体、护角、搭扣、两道捆扎带、顶上一盏灯。1.9 × 1.25 × 1.25 米。</summary>
        public static Transform Crate(Transform parent, out Renderer lamp, out Transform lid)
        {
            var root = new GameObject("crate").transform; root.SetParent(parent, false); Shape shell = new Shape(), rib = new Shape(), steel = new Shape(), wood = new Shape(), strap = new Shape(), dark = new Shape(), white = new Shape(); const float L = 1.9f, W = 1.25f, H = 0.86f, y0 = 0.2f;
            for (int i = 0; i < 3; i++) wood.Box(new Vector3(0, 0.05f, (i - 1) * 0.5f), new Vector3(L + 0.1f, 0.1f, 0.13f), 0); for (int i = 0; i < 7; i++) wood.Box(new Vector3((i - 3) * 0.31f, 0.14f, 0), new Vector3(0.23f, 0.06f, W + 0.12f), 0);
            shell.Box(new Vector3(0, y0 + H / 2, 0), new Vector3(L, H, W), 0); foreach (var z in new[] { -1, 1 }) { for (int i = 0; i < 6; i++) rib.Box(new Vector3((i - 2.5f) * 0.29f, y0 + H / 2, z * W / 2), new Vector3(0.075f, H - 0.2f, 0.05f), 0); rib.Box(new Vector3(0, y0 + 0.06f, z * W / 2), new Vector3(L - 0.1f, 0.07f, 0.05f), 0); rib.Box(new Vector3(0, y0 + H - 0.06f, z * W / 2), new Vector3(L - 0.1f, 0.07f, 0.05f), 0); }
            foreach (var x in new[] { -1, 1 }) { dark.Box(new Vector3(x * (L / 2 + 0.03f), y0 + H * 0.62f, 0), new Vector3(0.05f, 0.06f, 0.46f), 0); foreach (var z in new[] { -1, 1 }) { dark.Box(new Vector3(x * (L / 2 + 0.02f), y0 + H * 0.62f, z * 0.22f), new Vector3(0.05f, 0.15f, 0.05f), 0); foreach (var up in new[] { 0f, 1f }) { var c = new Vector3(x * L / 2, y0 + up * H, z * W / 2); float s = up > 0 ? -1 : 1; steel.Box(c + new Vector3(-x * 0.08f, s * 0.08f, z * 0.012f), new Vector3(0.2f, 0.2f, 0.03f), 0); steel.Box(c + new Vector3(x * 0.012f, s * 0.08f, -z * 0.08f), new Vector3(0.03f, 0.2f, 0.2f), 0); } } }
            foreach (var x in new[] { -0.52f, 0.52f }) { strap.Box(new Vector3(x, y0 + H / 2, 0), new Vector3(0.1f, H + 0.06f, W + 0.13f), 0); steel.Box(new Vector3(x, y0 + H * 0.45f, -W / 2 - 0.08f), new Vector3(0.15f, 0.12f, 0.04f), 0); } foreach (var x in new[] { -0.24f, 0.24f }) { steel.Box(new Vector3(x, y0 + H - 0.05f, -W / 2 - 0.04f), new Vector3(0.09f, 0.18f, 0.05f), 0); }
            Part(root, "wood", wood); Part(root, "shell", shell); Part(root, "rib", rib); Part(root, "steel", steel); Part(root, "dark", dark); Part(root, "strap", strap);
            // 箱盖单独一块，开箱时掀起来
            lid = new GameObject("lid").transform; lid.SetParent(root, false); lid.localPosition = new Vector3(0, y0 + H, W / 2); Shape top = new Shape(), tr = new Shape(), ts = new Shape(), th = new Shape(); var o = new Vector3(0, 0, -W / 2); top.Box(o + new Vector3(0, 0.07f, 0), new Vector3(L + 0.05f, 0.14f, W + 0.05f), 0); foreach (var z in new[] { -0.44f, 0.44f }) tr.Box(o + new Vector3(0, 0.15f, z), new Vector3(L - 0.16f, 0.045f, 0.09f), 0); foreach (var x in new[] { -0.86f, 0.86f }) tr.Box(o + new Vector3(x, 0.15f, 0), new Vector3(0.09f, 0.045f, 0.96f), 0);
            foreach (var x in new[] { -0.52f, 0.52f }) ts.Box(o + new Vector3(x, 0.09f, 0), new Vector3(0.105f, 0.19f, W + 0.14f), 0); foreach (var x in new[] { -1, 1 }) foreach (var z in new[] { -1, 1 }) th.Box(o + new Vector3(x * (L / 2 - 0.07f), 0.09f, z * (W / 2 - 0.07f)), new Vector3(0.2f, 0.16f, 0.2f), 0); // 白色十字条，俯视时一眼认得
            white.Box(o + new Vector3(0, 0.147f, 0), new Vector3(0.62f, 0.02f, 0.15f), 0); white.Box(o + new Vector3(0, 0.147f, 0), new Vector3(0.15f, 0.021f, 0.62f), 0); Part(lid, "shell", top); Part(lid, "rib", tr); Part(lid, "strap", ts); Part(lid, "steel", th); Part(lid, "white", white);
            var l = new Shape(); l.Cylinder(new Vector3(0.74f, y0 + H + 0.14f, 0.42f), 0.075f, 0.13f, 0.7f); var ls = new Shape(); ls.Cylinder(new Vector3(0.74f, y0 + H + 0.12f, 0.42f), 0.11f, 0.05f); Part(root, "dark", ls); lamp = Part(root, "lamp", l, false).GetComponent<Renderer>(); return root;
        }

        /// <summary>降落伞：十二瓣，两色相间，每瓣鼓起来，边是弧形的，顶上有透气孔；十二根伞绳收到箱子四角上方。</summary>
        public static Transform Chute(Transform parent, float hang)
        {
            var root = new GameObject("chute").transform; root.SetParent(parent, false); const int G = 12, A = 6, U = 8; const float R = 3.3f, Tall = 2.0f; var cloth = new[] { new Shape(), new Shape() }; var cord = new Shape();
            Vector3 P(int g, int a, int u) { float k = a / (float)A, w = Mathf.Lerp(0.09f, 1, u / (float)U), ang = (g + k) * Mathf.PI * 2 / G, puffed = Mathf.Sin(k * Mathf.PI), r = R * Mathf.Sin(w * Mathf.PI * 0.53f) * (1 + 0.055f * puffed * w), y = hang + Tall * Mathf.Cos(w * Mathf.PI * 0.53f) + 0.16f * puffed * w - (u == U ? -0.2f * puffed : 0); return new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r); }
            for (int g = 0; g < G; g++) for (int a = 0; a < A; a++) for (int u = 0; u < U; u++) { Vector3 p = P(g, a, u), q = P(g, a + 1, u), s = P(g, a + 1, u + 1), t = P(g, a, u + 1); var n = Vector3.Cross(q - p, t - p).normalized; if (n.y < 0) n = -n; var side = cloth[g % 2]; side.Face(n, p, q, s, t); side.Face(-n, p, q, s, t); }
            for (int g = 0; g < G; g++) { var a = P(g, 0, U); var b = new Vector3(Mathf.Sign(a.x) * 0.4f, 1.25f, Mathf.Sign(a.z) * 0.3f); var d = (b - a).normalized; var x = Vector3.Cross(d, Vector3.up).normalized * 0.014f; var y = Vector3.Cross(d, x).normalized * 0.014f; cord.Face(x.normalized, a - y, a + y, b + y, b - y); cord.Face(-x.normalized, a - y, a + y, b + y, b - y); cord.Face(y.normalized, a - x, a + x, b + x, b - x); cord.Face(-y.normalized, a - x, a + x, b + x, b - x); }
            Part(root, "cloth", cloth[0]); Part(root, "cloth2", cloth[1]); Part(root, "cord", cord); return root;
        }

        // ---------- 贴图 ----------
        private static Texture2D Draw(int n, System.Func<float, float, Color> f) { var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; var px = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[y * n + x] = f((x + 0.5f) / n * 2 - 1, (y + 0.5f) / n * 2 - 1); t.SetPixels32(px); t.Apply(true, true); return t; }
        private static float Noise(float x, float y) { float s = 0, a = 0.5f; for (int i = 0; i < 4; i++) { s += Mathf.PerlinNoise(x + i * 17.3f, y - i * 9.1f) * a; x *= 2.03f; y *= 2.03f; a *= 0.5f; } return s / 0.9375f; }
        /// <summary>一团烟：边缘是碎的，朝左上亮、朝右下暗，叠起来才有体积。</summary>
        public static Texture2D Puff => puff != null ? puff : puff = Draw(128, (x, y) => { float d = Mathf.Sqrt(x * x + y * y), n = Noise(x * 2.1f + 9, y * 2.1f + 5), a = Mathf.Clamp01((0.98f - d - (1 - n) * 0.62f) * 2.4f); float lit = Mathf.Clamp01(0.74f + (y - x) * 0.2f + (n - 0.5f) * 0.5f); return new Color(lit, lit, lit, a * a * (3 - 2 * a)); });
        public static Texture2D Ring => ring != null ? ring : ring = Draw(256, (x, y) => { float d = Mathf.Sqrt(x * x + y * y); float line = Mathf.Exp(-Mathf.Pow((d - 0.93f) / 0.018f, 2)), fill = d < 0.93f ? Mathf.Pow(d / 0.93f, 5) * 0.3f : 0; return new Color(1, 1, 1, Mathf.Clamp01(line + fill)); });
        public static Texture2D Pool => pool != null ? pool : pool = Draw(128, (x, y) => { float d = Mathf.Clamp01(1 - Mathf.Sqrt(x * x + y * y)); return new Color(1, 1, 1, d * d * (3 - 2 * d)); });
        /// <summary>四发运输机从下面看的影子，机头朝上。</summary>
        public static Texture2D Plane => plane != null ? plane : plane = Draw(512, (x, y) =>
        {
            float ax = Mathf.Abs(x), d = -9; void Or(float v) => d = Mathf.Max(d, v); float Pill(float cx, float cy, float hx, float hy, float r) { float qx = Mathf.Max(Mathf.Abs(ax - cx) - hx + r, 0), qy = Mathf.Max(Mathf.Abs(y - cy) - hy + r, 0); return r - Mathf.Sqrt(qx * qx + qy * qy); }
            Or(Pill(0, 0.06f, 0.075f, 0.66f, 0.075f)); if (y < -0.3f) Or(Mathf.Lerp(0.075f, 0.022f, Mathf.Clamp01((-0.3f - y) / 0.5f)) - ax - (y < -0.86f ? 1 : 0)); float w = Mathf.Clamp01(ax / 0.95f), half = Mathf.Lerp(0.115f, 0.06f, w); Or(Mathf.Min(half - Mathf.Abs(y - 0.2f + w * 0.02f), 0.95f - ax)); float th = Mathf.Lerp(0.075f, 0.045f, ax / 0.36f); Or(Mathf.Min(th - Mathf.Abs(y + 0.76f), 0.36f - ax));
            foreach (var e in new[] { 0.31f, 0.6f }) { Or(Pill(e, 0.29f, 0.032f, 0.13f, 0.032f)); float r = Mathf.Sqrt((ax - e) * (ax - e) + (y - 0.42f) * (y - 0.42f)); if (r < 0.12f) Or(-0.004f); } return new Color(0, 0, 0, Mathf.Clamp01(d * 38 + 0.5f));
        });

        private static Material Flat(string k, Texture2D t, bool over = false) { if (mats.TryGetValue(k, out var m) && m != null) return m; m = mats[k] = new Material(Shader.Find("Sprites/Default")) { name = "CT_" + k, mainTexture = t, renderQueue = over ? 3100 : 3000 }; return m; }
        /// <summary>平铺在地上的一张图：影子、光圈。颜色走顶点色。</summary>
        public static Decal Ground(string kind, Vector3 at, float size, Color c, Transform parent = null)
        {
            var go = new GameObject("CT_" + kind); if (parent != null) go.transform.SetParent(parent, false); go.transform.position = at; go.transform.localScale = new Vector3(size, 1, size); var m = new Mesh { name = kind }; m.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(-.5f, 0, .5f), new Vector3(.5f, 0, .5f), new Vector3(.5f, 0, -.5f) }; m.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right }; m.triangles = new[] { 0, 1, 2, 0, 2, 3 }; m.RecalculateBounds(); go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.sharedMaterial = Flat(kind, kind == "plane" ? Plane : kind == "ring" ? Ring : Pool, kind == "ring"); go.AddComponent<Scrap>().mesh = m; var d = go.AddComponent<Decal>(); d.mesh = m; d.Paint(c); return d;
        }

        /// <summary>烟柱：越往上越大越淡，被风吹歪。</summary>
        public static ParticleSystem Smoke(Transform parent, Vector3 at, Color c, Vector3 wind)
        {
            var go = new GameObject("smoke"); go.SetActive(false); go.transform.SetParent(parent, false); go.transform.position = at; go.transform.rotation = Quaternion.Euler(-90, 0, 0); var p = go.AddComponent<ParticleSystem>(); var m = p.main; m.duration = 5; m.loop = true; m.startLifetime = new ParticleSystem.MinMaxCurve(8.5f, 12f); m.startSpeed = new ParticleSystem.MinMaxCurve(2.6f, 3.8f); m.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.5f); m.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f); m.startColor = new ParticleSystem.MinMaxGradient(c, Color.Lerp(c, Color.white, 0.18f)); m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 420; m.gravityModifier = -0.012f;
            var e = p.emission; e.rateOverTime = 24; var s = p.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 7; s.radius = 0.12f; var v = p.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World; v.x = new ParticleSystem.MinMaxCurve(wind.x); v.y = new ParticleSystem.MinMaxCurve(0f); v.z = new ParticleSystem.MinMaxCurve(wind.z);
            var z = p.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(5.4f, new AnimationCurve(new Keyframe(0, 0.14f), new Keyframe(0.25f, 0.45f), new Keyframe(1, 1))); var r = p.rotationOverLifetime; r.enabled = true; r.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f); var col = p.colorOverLifetime; col.enabled = true; var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(0.82f, 0.82f, 0.84f), 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.85f, 0.05f), new GradientAlphaKey(0.5f, 0.45f), new GradientAlphaKey(0, 1) }); col.color = g;
            var n = p.noise; n.enabled = true; n.strength = 0.5f; n.frequency = 0.25f; n.scrollSpeed = 0.3f; var q = go.GetComponent<ParticleSystemRenderer>(); q.sharedMaterial = Flat("puff", Puff); q.shadowCastingMode = ShadowCastingMode.Off; q.sortMode = ParticleSystemSortMode.OldestInFront; go.SetActive(true); return p;
        }
        /// <summary>落地那一下扬起的土，一圈往外推。</summary>
        public static void Dust(Vector3 at, float size)
        {
            var go = new GameObject("CT_dust"); go.SetActive(false); go.transform.position = at; go.transform.rotation = Quaternion.Euler(-90, 0, 0); var p = go.AddComponent<ParticleSystem>(); var m = p.main; m.duration = 1; m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.9f); m.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * size, 6f * size); m.startSize = new ParticleSystem.MinMaxCurve(0.8f * size, 1.8f * size); m.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f); m.startColor = new Color(0.62f, 0.55f, 0.45f, 0.7f); m.stopAction = ParticleSystemStopAction.Destroy; m.simulationSpace = ParticleSystemSimulationSpace.World;
            var e = p.emission; e.rateOverTime = 0; e.SetBursts(new[] { new ParticleSystem.Burst(0, (short)34) }); var s = p.shape; s.shapeType = ParticleSystemShapeType.Circle; s.radius = 0.6f * size; var l = p.limitVelocityOverLifetime; l.enabled = true; l.dampen = 0.14f; l.limit = 0.4f; var z = p.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1.8f, AnimationCurve.EaseInOut(0, 0.4f, 1, 1)); var col = p.colorOverLifetime; col.enabled = true; var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0.9f, 0), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0, 1) }); col.color = g; var q = go.GetComponent<ParticleSystemRenderer>(); q.sharedMaterial = Flat("puff", Puff); q.shadowCastingMode = ShadowCastingMode.Off; go.SetActive(true); p.Play();
        }
    }
    /// <summary>运行时做的网格不会自己回收，跟着物体一起销毁。</summary>
    internal sealed class Scrap : MonoBehaviour { public Mesh mesh; private void OnDestroy() { if (mesh != null) Destroy(mesh); } }
    internal sealed class Decal : MonoBehaviour { public Mesh mesh; public void Paint(Color c) { if (mesh != null) mesh.colors = new[] { c, c, c, c }; } }
}
