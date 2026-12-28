using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>枪口焰和烟。每把枪瓣数、长短、颜色不同，亮两三帧就没；连打之后枪口会冒烟。</summary>
    internal class Flash : MonoBehaviour
    {
        private static Flash me; private static readonly Dictionary<int, Texture2D> stars = new Dictionary<int, Texture2D>(); private static Texture2D tongue, puff; private static Material smoke; private Transform star, a, b; private MeshRenderer[] rs; private float age = 9, life, heat, next; private Temper T; private Transform muzzle; private MaterialPropertyBlock mpb; private Color hot;
        private class Puff { public Transform T; public MeshRenderer R; public Vector3 V; public float Age, Life, S0, S1, A; } private readonly List<Puff> puffs = new List<Puff>(); private readonly Stack<Puff> spare = new Stack<Puff>();
        public static void Clear() { if (me != null) Destroy(me.gameObject); me = null; }
        private static Texture2D Tex(int n, System.Func<float, float, float> f) { var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; var px = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(f((x + 0.5f) / n * 2 - 1, (y + 0.5f) / n * 2 - 1)))); t.SetPixels32(px); t.Apply(); return t; }
        /// <summary>正对枪口看的焰：中间一团，往外几个长短不一的瓣。</summary>
        private static Texture2D Star(int n) => stars.TryGetValue(n, out var t) && t != null ? t : stars[n] = Tex(128, (x, y) => { float r = Mathf.Sqrt(x * x + y * y), an = Mathf.Atan2(y, x), k = Mathf.Pow(Mathf.Abs(Mathf.Cos(an * n * 0.5f)), 5), len = 0.34f + 0.6f * k * (0.72f + 0.28f * Mathf.Sin(an * 2.3f + n)); float petal = Mathf.Pow(Mathf.Clamp01(1 - r / len), 2.4f) * (0.35f + 0.65f * k) * 1.7f; return petal * Mathf.SmoothStep(1, 0, (r - 0.55f) / 0.45f) + Mathf.Pow(Mathf.Clamp01(1 - r * 2.1f), 2) * 1.5f; });
        /// <summary>侧面看的火舌：根部窄，中间鼓，前头收尖，有一节亮斑。</summary>
        private static Texture2D Tongue => tongue != null ? tongue : tongue = Tex(128, (x, y) => { float u = (x + 1) / 2, w = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.62f)) * (0.42f + 0.14f * Mathf.Sin(u * 19)) + 0.02f, d = Mathf.Abs(y) / Mathf.Max(0.02f, w); return Mathf.Pow(Mathf.Clamp01(1 - d), 0.9f) * Mathf.Clamp01((1 - u) * 2.4f) * 1.5f; });
        private static Texture2D Puff1 => puff != null ? puff : puff = Tex(128, (x, y) => { float r = Mathf.Sqrt(x * x + y * y), n = Mathf.PerlinNoise(x * 2.3f + 7, y * 2.3f + 3) * 0.7f + Mathf.PerlinNoise(x * 6 + 2, y * 6 + 9) * 0.3f; return Mathf.Clamp01(1 - r) * Mathf.SmoothStep(0, 1, (n - 0.18f + (1 - r) * 0.3f) * 1.6f); });
        private static Material Smoke() { if (smoke != null) return smoke; smoke = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3005 }; smoke.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); smoke.SetOverrideTag("RenderType", "Transparent"); smoke.SetFloat("_Surface", 1); smoke.SetFloat("_SrcBlend", 5); smoke.SetFloat("_DstBlend", 10); smoke.SetFloat("_ZWrite", 0); smoke.SetFloat("_Cull", 0); smoke.SetTexture("_BaseMap", Puff1); return smoke; }

        public static void Fire(ItemAgent_Gun g, Temper t)
        {
            if (me == null) { me = new GameObject("SkinShop_Flash").AddComponent<Flash>(); me.Make(); } me.T = t; me.muzzle = g.muzzle; me.tip = 0; if (t.Tip > 0) foreach (var r in g.GetComponentsInChildren<MeshRenderer>()) if (r.name == "~muzzle") me.tip = t.Tip; bool quiet = g.Silenced; me.age = 0; me.life = quiet ? 0 : 0.055f; me.heat = Mathf.Min(1, me.heat + 0.13f + t.Smoke * 0.08f); float k = Random.Range(0.8f, 1.2f); me.hot = t.Hot; me.wide = t.FlashWide * 1.9f * k; me.spin = Random.Range(-12f, 12f) + (Random.value < 0.5f ? 0 : 180f / t.Petals); me.len = t.FlashLen * k; me.rs[0].sharedMaterial = Fx.Glow(Star(t.Petals));
            var m = g.muzzle; int n = quiet ? 1 : t.Smoke > 0.6f ? 3 : 2; for (int i = 0; i < n; i++) me.Out(m.position + m.forward * (0.05f + me.tip + i * 0.06f), m.forward * Random.Range(0.6f, 1.7f) + Vector3.Cross(m.forward, Vector3.up) * Random.Range(-0.35f, 0.35f) + Vector3.up * 0.25f, 0.1f, 0.34f + 0.3f * t.Smoke, 0.42f + 0.4f * t.Smoke, 0.2f * t.Smoke);
        }
        private float spin, len, tip, wide;
        private void Make()
        {
            mpb = new MaterialPropertyBlock(); Transform Q(string n) { var g = new GameObject(n); g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = Fx.QuadMesh; var r = g.AddComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; return g.transform; } star = Q("star"); a = Q("a"); b = Q("b"); rs = new[] { star.GetComponent<MeshRenderer>(), a.GetComponent<MeshRenderer>(), b.GetComponent<MeshRenderer>() }; rs[1].sharedMaterial = rs[2].sharedMaterial = Fx.Glow(Tongue); foreach (var r in rs) r.enabled = false;
        }
        private void Out(Vector3 at, Vector3 v, float s0, float s1, float lf, float alpha)
        {
            Puff p = null; while (spare.Count > 0 && (p == null || p.T == null)) p = spare.Pop(); if (p == null || p.T == null) { if (puffs.Count > 40) return; var g = new GameObject("puff"); g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = Fx.QuadMesh; p = new Puff { T = g.transform, R = g.AddComponent<MeshRenderer>() }; p.R.sharedMaterial = Smoke(); p.R.shadowCastingMode = ShadowCastingMode.Off; }
            p.T.gameObject.SetActive(true); p.T.position = at; p.V = v; p.Age = 0; p.Life = lf * Random.Range(0.8f, 1.25f); p.S0 = s0; p.S1 = s1; p.A = alpha; p.T.rotation = Quaternion.identity; puffs.Add(p); p.T.localScale = Vector3.zero;
        }
        private void LateUpdate()
        {
            float dt = Time.deltaTime; var cam = Fx.Eye(); if (cam == null) return; age += dt; heat = Mathf.MoveTowards(heat, 0, dt * 0.22f); bool on = age < life && muzzle != null; foreach (var r in rs) r.enabled = on;
            if (on)
            {
                float k = 1 - age / life, bright = Mathf.Lerp(1.2f, 5.5f, k * k); var c = new Color(hot.r * bright, hot.g * bright, hot.b * bright, k * k); mpb.SetColor("_BaseColor", c); foreach (var r in rs) r.SetPropertyBlock(mpb); var f = muzzle.forward; var end = muzzle.position + f * tip; star.position = end + f * 0.05f; star.localScale = Vector3.one * wide * (0.45f + 0.55f * k);      // 边熄边往回缩
                 star.rotation = Quaternion.LookRotation(cam.transform.forward, muzzle.up) * Quaternion.Euler(0, 0, spin);
                float l = len * (0.55f + 0.45f * (1 - k)); for (int i = 0; i < 2; i++) { var q = i == 0 ? a : b; var side = Vector3.Cross(f, cam.transform.forward).normalized; q.position = end + f * l * 0.5f; q.rotation = Quaternion.LookRotation(i == 0 ? Vector3.Cross(f, side) : side, Vector3.Cross(f, i == 0 ? side : Vector3.Cross(f, side))) * Quaternion.identity; q.rotation = Quaternion.LookRotation(q.forward, Vector3.Cross(q.forward, f)); q.localScale = new Vector3(l, T.FlashWide * (0.8f + 0.4f * k), 1); }
            }
            if (heat > 0.45f && muzzle != null && Time.time > next && age > 0.12f) { next = Time.time + Mathf.Lerp(0.16f, 0.06f, heat); Out(muzzle.position + muzzle.forward * tip, Vector3.up * 0.55f + Random.insideUnitSphere * 0.1f, 0.03f, 0.2f, 0.9f, 0.16f * heat * T.Smoke); }     // 停火后枪口的余烟
            for (int i = puffs.Count - 1; i >= 0; i--) { var p = puffs[i]; p.Age += dt; float u = p.Age / p.Life; if (u >= 1 || p.T == null) { if (p.T != null) { p.T.gameObject.SetActive(false); spare.Push(p); } puffs.RemoveAt(i); continue; } p.V = Vector3.Lerp(p.V, Vector3.up * 0.3f, dt * 5); p.T.position += p.V * dt; p.T.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up) * Quaternion.Euler(0, 0, p.S1 * 700 + u * 30); p.T.localScale = Vector3.one * Mathf.Lerp(p.S0, p.S1, Mathf.Sqrt(u)); mpb.Clear(); mpb.SetColor("_BaseColor", new Color(0.72f, 0.72f, 0.74f, p.A * Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.45f)))); p.R.SetPropertyBlock(mpb); }
        }
    }
}
