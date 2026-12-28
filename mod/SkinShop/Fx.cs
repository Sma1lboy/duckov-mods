using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>特效的底层：发光材质、程序贴图、闪电线、和贴片。全部放进池子重复用，画面之外什么都不改。</summary>
    internal class Fx : MonoBehaviour
    {
        private static Fx me; public static Fx I { get { if (me == null) { var g = new GameObject("SkinShop_Fx"); DontDestroyOnLoad(g); me = g.AddComponent<Fx>(); } return me; } }
        public static bool Any => me != null;

        // ---- 材质和贴图 ----
        private static Shader shader; private static readonly Dictionary<Texture, Material> mats = new Dictionary<Texture, Material>(); private static readonly Dictionary<string, Texture2D> texs = new Dictionary<string, Texture2D>();
        public static Material Glow(Texture t)
        {
            if (mats.TryGetValue(t, out var m) && m != null) return m; if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3010 }; m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_FLIPBOOKBLENDING_OFF"); m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 2); m.SetFloat("_SrcBlend", 5); m.SetFloat("_DstBlend", 1); m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", 1); m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0); m.SetTexture("_BaseMap", t); m.SetColor("_BaseColor", Color.white); return mats[t] = m;
        }
        private static Texture2D Tex(string key, int w, int h, Func<float, float, float> a, bool repeat = false)
        {
            if (texs.TryGetValue(key, out var t) && t != null) return t; t = new Texture2D(w, h, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp }; var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a((x + 0.5f) / w, (y + 0.5f) / h)))); t.SetPixels32(px); t.Apply(); return texs[key] = t;
        }
        public static Texture2D Line => Tex("line", 4, 64, (x, y) => { float d = Mathf.Abs(y - 0.5f) * 2; return Mathf.Clamp01(1.5f - d * 5) + Mathf.Pow(1 - d, 2.6f) * 0.42f; });
        public static Texture2D Dot => Tex("dot", 128, 128, (x, y) => Mathf.Pow(Mathf.Clamp01(1 - new Vector2(x - 0.5f, y - 0.5f).magnitude * 2), 2.4f));
        /// <summary>四芒星，星芒用。</summary>
        public static Texture2D Star => Tex("star", 128, 128, (x, y) => { float X = Mathf.Abs(x - 0.5f) * 2, Y = Mathf.Abs(y - 0.5f) * 2, d = Mathf.Sqrt(X * X + Y * Y); float ray = Mathf.Max(Mathf.Clamp01(1 - Y / (0.045f * (1 - X) + 0.002f)) * (1 - X), Mathf.Clamp01(1 - X / (0.045f * (1 - Y) + 0.002f)) * (1 - Y)); return ray + Mathf.Pow(Mathf.Clamp01(1 - d * 2.6f), 2) * 0.9f; });
        /// <summary>全息环：几段断开的弧和刻度。</summary>
        public static Texture2D Holo => Tex("holo", 256, 256, (x, y) => { var p = new Vector2(x - 0.5f, y - 0.5f) * 2; float d = p.magnitude, a = Mathf.Repeat(Mathf.Atan2(p.y, p.x) / (2 * Mathf.PI), 1); float arc = Mathf.Repeat(a * 3, 1) < 0.72f ? Mathf.Clamp01(1.4f - Mathf.Abs(d - 0.9f) / 0.02f) : 0, tick = d > 0.74f && d < 0.8f && Mathf.Repeat(a * 48, 1) < 0.22f ? 0.6f : 0, thin = Mathf.Repeat(a * 2 + 0.2f, 1) < 0.4f ? Mathf.Clamp01(1.2f - Mathf.Abs(d - 0.66f) / 0.01f) * 0.8f : 0; return Mathf.Max(arc, Mathf.Max(tick, thin)); });
        /// <summary>裹在枪身上的电弧纹：可以无缝平铺。</summary>
        public static Texture2D Arcs => Tex("arcs", 256, 256, (x, y) => { float v = 0; for (int k = 0; k < 4; k++) { float f = Mathf.Sin((x * (k + 1) + k * 0.37f) * 2 * Mathf.PI) * 0.09f + Mathf.Sin((x * (5 + k * 2) + k * 0.71f) * 2 * Mathf.PI) * 0.045f + Mathf.Sin((x * (13 + k * 4) + 0.2f * k) * 2 * Mathf.PI) * 0.018f; float d = Mathf.Abs(Mathf.Repeat(y - (0.12f + k * 0.25f) - f + 0.5f, 1) - 0.5f); v = Mathf.Max(v, Mathf.Clamp01(1.3f - d / 0.011f) + Mathf.Exp(-d / 0.03f) * 0.35f); } return v; }, true);

        // ---- 闪电线 ----
        public class Bolt { public LineRenderer L; public Vector3 A, B; public Transform On; public Color C; public float W, Amp, Life, Age; public int Seed; public bool Hold; }
        private readonly List<Bolt> bolts = new List<Bolt>(); private readonly Stack<LineRenderer> spareL = new Stack<LineRenderer>(); private static readonly Vector3[] pts = new Vector3[64];
        /// <summary>一道闪电。on 不为空时坐标跟着它走；hold 表示由调用者自己结束。</summary>
        public Bolt Zap(Vector3 a, Vector3 b, Color c, float width, float amp, float life, Transform on = null, int layer = 0, bool hold = false)
        {
            LineRenderer l = null; while (spareL.Count > 0 && l == null) l = spareL.Pop();
            if (l == null) { l = new GameObject("bolt").AddComponent<LineRenderer>(); l.transform.SetParent(transform, false); l.useWorldSpace = true; l.textureMode = LineTextureMode.Stretch; l.alignment = LineAlignment.View; l.shadowCastingMode = ShadowCastingMode.Off; l.receiveShadows = false; l.numCornerVertices = 1; l.sharedMaterial = Glow(Line); }
            l.gameObject.layer = layer; l.enabled = true; float hot = Mathf.Max(1, c.maxColorComponent); c = new Color(c.r / hot, c.g / hot, c.b / hot, 1); if (mpb == null) mpb = new MaterialPropertyBlock(); mpb.SetColor(BaseColor, new Color(hot, hot, hot, 1)); l.SetPropertyBlock(mpb); /* 线的顶点色存不下高亮度，亮度放进材质参数里 */ var x = new Bolt { L = l, A = a, B = b, On = on, C = c, W = width, Amp = amp, Life = life, Seed = UnityEngine.Random.Range(0, 1 << 20), Hold = hold }; bolts.Add(x); Draw(x); return x;
        }
        private static void Draw(Bolt x)
        {
            var a = x.On ? x.On.TransformPoint(x.A) : x.A; var b = x.On ? x.On.TransformPoint(x.B) : x.B; var d = b - a; float len = d.magnitude; int n = Mathf.Clamp(Mathf.CeilToInt(len / Mathf.Max(0.02f, x.Amp * 0.9f)) + 2, 4, 48); var f = len > 1e-4f ? d / len : Vector3.forward; var u = Vector3.Cross(f, Mathf.Abs(f.y) > 0.9f ? Vector3.right : Vector3.up).normalized; var w = Vector3.Cross(f, u); var r = new System.Random(x.Seed);
            for (int i = 0; i < n; i++) { float t = i / (n - 1f), k = Mathf.Min(1, Mathf.Min(t, 1 - t) * 6) * x.Amp; pts[i] = a + d * t + u * (((float)r.NextDouble() - 0.5f) * 2 * k) + w * (((float)r.NextDouble() - 0.5f) * 2 * k); }
            x.L.positionCount = n; x.L.SetPositions(pts); float fade = x.Hold ? 1 : Mathf.Pow(1 - Mathf.Clamp01(x.Age / x.Life), 1.4f); x.L.widthMultiplier = x.W * (0.35f + 0.65f * fade); var c = x.C; c.a = fade; x.L.startColor = x.L.endColor = c;
        }
        public void End(Bolt x) { if (x == null) return; x.Hold = false; x.Age = x.Life; }

        // ---- 贴片：光斑 ----
        public class Quad { public Transform T; public MeshRenderer R; public Color C; public float S0, S1, Life, Age, Spin, Drag; public Vector3 V, Stretch; public bool Flat; }
        private readonly List<Quad> quads = new List<Quad>(); private readonly Stack<Quad> spareQ = new Stack<Quad>(); private static Mesh quad; public static Mesh QuadMesh { get { if (quad == null) { quad = new Mesh { hideFlags = HideFlags.HideAndDontSave }; quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) }; quad.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up }; quad.colors = new[] { Color.white, Color.white, Color.white, Color.white }; quad.triangles = new[] { 0, 2, 1, 0, 3, 2 }; quad.RecalculateBounds(); } return quad; } } private MaterialPropertyBlock mpb; private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public Quad Pop(Texture t, Vector3 at, Color c, float s0, float s1, float life, Vector3 v = default, float spin = 0, bool flat = false, int layer = 0)
        {
            Quad q = null; while (spareQ.Count > 0 && (q == null || q.T == null)) q = spareQ.Pop();
            if (q == null || q.T == null) { var g = new GameObject("quad"); g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = QuadMesh; q = new Quad { T = g.transform, R = g.AddComponent<MeshRenderer>() }; q.R.shadowCastingMode = ShadowCastingMode.Off; q.R.receiveShadows = false; }
            q.R.sharedMaterial = Glow(t); q.R.enabled = true; q.T.gameObject.layer = layer; q.T.position = at; q.C = c; q.S0 = s0; q.S1 = s1; q.Life = life; q.Age = 0; q.V = v; q.Spin = spin; q.Flat = flat; q.Drag = 4; q.Stretch = Vector3.one; q.T.rotation = flat ? Quaternion.Euler(90, UnityEngine.Random.value * 360, 0) : Quaternion.identity; quads.Add(q); Step(q, 0, Eye()); return q;
        }
        private static Camera eye; public static Camera View = null; public static Camera Eye() { if (View != null && View.isActiveAndEnabled) return View; if (eye == null || !eye.isActiveAndEnabled) eye = Here.Level != null && GameCamera.Instance != null && GameCamera.Instance.renderCamera != null ? GameCamera.Instance.renderCamera : Camera.main; return eye; }
        private float roll;
        private void Step(Quad q, float dt, Camera cam)
        {
            q.Age += dt; float t = Mathf.Clamp01(q.Age / q.Life), e = 1 - (1 - t) * (1 - t); q.V *= Mathf.Exp(-q.Drag * dt); q.T.position += q.V * dt; q.T.localScale = q.Stretch * Mathf.Lerp(q.S0, q.S1, e);
            if (!q.Flat && cam != null) q.T.rotation = cam.transform.rotation * Quaternion.Euler(0, 0, q.Spin * (q.Age + 1)); if (mpb == null) mpb = new MaterialPropertyBlock(); var c = q.C; c.a = q.C.a * (1 - t) * (1 - t); mpb.SetColor(BaseColor, c); q.R.SetPropertyBlock(mpb);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime; if (dt <= 0) return; roll += dt; bool beat = roll > 0.045f; if (beat) roll = 0;
            for (int i = bolts.Count - 1; i >= 0; i--) { var b = bolts[i]; b.Age += dt; if (b.L == null) { bolts.RemoveAt(i); continue; } if (!b.Hold && b.Age >= b.Life) { b.L.enabled = false; spareL.Push(b.L); bolts.RemoveAt(i); continue; } if (beat) b.Seed++; Draw(b); }
            var cam = Eye(); for (int i = quads.Count - 1; i >= 0; i--) { var q = quads[i]; if (q.T == null) { quads.RemoveAt(i); continue; } if (q.Age >= q.Life) { q.R.enabled = false; spareQ.Push(q); quads.RemoveAt(i); continue; } Step(q, dt, cam); }
        }
        public static Color Hot(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1);

        // ---- 成套的演出 ----
        /// <summary>命中：很小的一下电花，0.1 秒内散掉，不挡血条和伤害数字。</summary>
        public void Spark(Vector3 at, Vector3 dir, Look look)
        {
            var c = look.P.Bolt; Pop(Dot, at, Hot(c, 1.8f), 0.26f, 0.05f, 0.08f); for (int i = 0; i < 2; i++) Zap(at, at + (dir + UnityEngine.Random.onUnitSphere).normalized * UnityEngine.Random.Range(0.1f, 0.18f), Hot(c, 2), 0.04f, 0.025f, 0.09f);
        }
        /// <summary>击杀：只落一道细雷，0.28 秒收完，地面不留东西。设置里可以关。</summary>
        public void Strike(Vector3 at, Look look)
        {
            var c = look.P.Bolt; var top = at + new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), 7, UnityEngine.Random.Range(-0.5f, 0.5f)); var glow = Zap(top, at, Hot(c, 1.6f), 0.34f, 0.2f, 0.28f); var core = Zap(top, at, Hot(Color.Lerp(c, Color.white, 0.6f), 3), 0.11f, 0.2f, 0.24f); core.Seed = glow.Seed; Pop(Dot, at + Vector3.up * 0.3f, Hot(c, 1.6f), 0.8f, 0.2f, 0.15f);
        }
    }
}
