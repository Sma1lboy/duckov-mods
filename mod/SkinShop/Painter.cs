using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace SkinShop
{
    /// <summary>画贴图：钻石切面、金属、镭射膜，以及跟着真实棱角走的磨损。计算放在后台线程，不卡游戏。</summary>
    internal static class Painter
    {
        public class Result { public Texture2D C, N, M, E; }
        /// <summary>一次画一张图集：自己的枪模传全部部件；游戏原有的配件只传它自己。</summary>
        public class Job { public MeshRead[] Mesh; public byte[][] Zone; public bool[] Gem; public Matrix4x4 ToGun = Matrix4x4.identity; public Color32[] C, N, M, Mask; public int MaskSize, Size; public Look Look; public string Id; }
        private class Raw { public Color32[] C, N, M, E; }
        private struct Spot { public Vector3 P, N; public byte Zone; public bool Gem; public int Face; public float Rim, Hit; }

        private static readonly Dictionary<Texture, (Color32[] px, int w)> sources = new Dictionary<Texture, (Color32[], int)>();
        /// <summary>读原贴图。统一缩到 size，缺图时给一个平的。</summary>
        public static Color32[] Source(Texture t, int size, bool linear, Color32 none)
        {
            if (t == null) { var flat = new Color32[size * size]; for (int i = 0; i < flat.Length; i++) flat[i] = none; return flat; }
            if (sources.TryGetValue(t, out var hit) && hit.w == size) return hit.px;
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB); var old = RenderTexture.active;
            Graphics.Blit(t, rt); RenderTexture.active = rt; var x = new Texture2D(size, size, TextureFormat.RGBA32, false, linear); x.ReadPixels(new Rect(0, 0, size, size), 0, 0); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            var px = x.GetPixels32(); UnityEngine.Object.Destroy(x); sources[t] = (px, size); return px;
        }

        private static readonly System.Threading.SemaphoreSlim one = new System.Threading.SemaphoreSlim(1);   // 一次只画一张，最多用四分之一的核心，不抢别的程序
        public static async Task<Result> Paint(Job j)
        {
            Raw raw; await one.WaitAsync(); try { raw = await Task.Run(() => Fill(j)); } finally { one.Release(); } var r = new Result(); r.C = Make(raw.C, j.Size, false); await Task.Yield(); r.N = Make(raw.N, j.Size, true); await Task.Yield(); r.M = Make(raw.M, j.Size, true); await Task.Yield(); r.E = Make(raw.E, j.Size, false); return r;
        }
        private static Texture2D Make(Color32[] px, int n, bool linear) { var t = new Texture2D(n, n, TextureFormat.RGBA32, true, linear) { hideFlags = HideFlags.HideAndDontSave, anisoLevel = 4, wrapMode = TextureWrapMode.Repeat }; t.SetPixels32(px); t.Apply(true, true); return t; }

        // ---- 噪声 ----
        private static float Hash(int x, int y, int s) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f; } }
        private static float Noise(float x, float y, int s) { int X = Mathf.FloorToInt(x), Y = Mathf.FloorToInt(y); float u = x - X, v = y - Y; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); return Mathf.Lerp(Mathf.Lerp(Hash(X, Y, s), Hash(X + 1, Y, s), u), Mathf.Lerp(Hash(X, Y + 1, s), Hash(X + 1, Y + 1, s), u), v); }
        private static float Fbm(float x, float y, int s) => Noise(x, y, s) * 0.5f + Noise(x * 2.1f, y * 2.1f, s + 7) * 0.27f + Noise(x * 4.3f, y * 4.3f, s + 13) * 0.15f + Noise(x * 9, y * 9, s + 29) * 0.08f;

        // ---- 光栅化：先记下每个像素在枪上的位置，再多线程上色 ----
        private static Raw Fill(Job j)
        {
            int n = j.Size; var spot = new Spot[n * n]; for (int i = 0; i < spot.Length; i++) spot[i].Hit = -9; int face = 0;
            for (int k = 0; k < j.Mesh.Length; k++)
            {
                var m = j.Mesh[k]; for (int t = 0; t < m.T.Length; t += 3)
                {
                    face++; int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2]; Vector2 A = m.UV[a] * n, B = m.UV[b] * n, C = m.UV[c] * n; float area = (B.x - A.x) * (C.y - A.y) - (B.y - A.y) * (C.x - A.x); if (Mathf.Abs(area) < 1e-4f) continue;
                    Vector3 pa = j.ToGun.MultiplyPoint3x4(m.P[a]), pb = j.ToGun.MultiplyPoint3x4(m.P[b]), pc = j.ToGun.MultiplyPoint3x4(m.P[c]); var fn = j.ToGun.MultiplyVector(m.N[a] + m.N[b] + m.N[c]).normalized;
                    int x0 = Mathf.FloorToInt(Mathf.Min(A.x, Mathf.Min(B.x, C.x))) - 2, x1 = Mathf.CeilToInt(Mathf.Max(A.x, Mathf.Max(B.x, C.x))) + 2, y0 = Mathf.FloorToInt(Mathf.Min(A.y, Mathf.Min(B.y, C.y))) - 2, y1 = Mathf.CeilToInt(Mathf.Max(A.y, Mathf.Max(B.y, C.y))) + 2; if (x1 - x0 > n * 2 || y1 - y0 > n * 2) continue;
                    float abs = Mathf.Abs(area), ea = abs / Mathf.Max(0.01f, (C - B).magnitude), eb = abs / Mathf.Max(0.01f, (A - C).magnitude), ec = abs / Mathf.Max(0.01f, (B - A).magnitude), big = Vector3.Cross(pb - pa, pc - pa).magnitude, ha = big / Mathf.Max(1e-6f, (pc - pb).magnitude), hb = big / Mathf.Max(1e-6f, (pa - pc).magnitude), hc = big / Mathf.Max(1e-6f, (pb - pa).magnitude);
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                        {
                            var p = new Vector2(x + 0.5f, y + 0.5f); float wa = ((B.x - p.x) * (C.y - p.y) - (B.y - p.y) * (C.x - p.x)) / area, wb = ((C.x - p.x) * (A.y - p.y) - (C.y - p.y) * (A.x - p.x)) / area, wc = 1 - wa - wb;
                            float inside = Mathf.Min(wa * ea, Mathf.Min(wb * eb, wc * ec)); if (inside < -1.6f) continue;   // 往外多画一点，缩小后不露缝
                            int i = (y % n + n) % n * n + (x % n + n) % n; if (spot[i].Hit >= 0 || spot[i].Hit > inside) continue;
                            spot[i] = new Spot { P = pa * wa + pb * wb + pc * wc, N = fn, Zone = j.Zone != null ? j.Zone[k][a] : (byte)255, Gem = j.Gem != null && j.Gem[k], Face = face, Rim = Mathf.Max(0, Mathf.Min(wa * ha, Mathf.Min(wb * hb, wc * hc))), Hit = inside };
                        }
                }
            }
            var o = new Raw { C = new Color32[n * n], N = new Color32[n * n], M = new Color32[n * n], E = new Color32[n * n] }; var flat = new Color32(128, 128, 255, 255); var none = new Color32(0, 0, 0, 255);
            Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(1, Environment.ProcessorCount / 4) }, y =>
            {
                for (int i = y * n; i < y * n + n; i++) { if (spot[i].Hit <= -9) { o.N[i] = flat; o.E[i] = none; o.M[i] = new Color32(200, 255, 255, 120); continue; } if (j.Zone != null) Model(j, o, i, spot[i], y); else Accessory(j, o, i, spot[i]); }
            });
            return o;
        }
        private static Color32 Tilt(float x, float y) { float l = Mathf.Sqrt(x * x + y * y); if (l > 0.9f) { x *= 0.9f / l; y *= 0.9f / l; } return new Color(x * 0.5f + 0.5f, y * 0.5f + 0.5f, 1, 1); }

        /// <summary>遮罩取 3×3 平均，细倒角上才不会出现一段段的碎点。</summary>
        private static Vector3 Soft(Job j, int x, int y) { int n = j.MaskSize; float r = 0, g = 0, b = 0; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { var c = j.Mask[Mathf.Clamp(y + dy, 0, n - 1) * n + Mathf.Clamp(x + dx, 0, n - 1)]; r += c.r; g += c.g; b += c.b; } return new Vector3(r, g, b) / (9 * 255f); }

        /// <summary>自己的枪模。遮罩：R 遮蔽，G 凸棱，B 凹缝。</summary>
        private static void Model(Job j, Raw o, int i, Spot q, int y)
        {
            var L = j.Look; var P = L.P; int s = L.Seed; var p = q.P; int step = j.MaskSize / j.Size, X = i - y * j.Size; var mk = Soft(j, X * step, y * step); float ao = mk.x, edge = Mathf.Clamp01((mk.y - 0.26f) * 2.1f), pit = Mathf.Clamp01((mk.z - 0.25f) * 1.6f), along = Mathf.InverseLerp(-0.32f, 0.735f, p.z);
            float side = Mathf.Abs(q.N.y) > 0.75f ? p.x : p.y; float n1 = Fbm(p.z * 38 + p.x * 21, side * 41 + p.x * 13, s + 71), n2 = Noise(p.z * 9, side * 11 + p.x * 7, s + 91), h1 = Hash(q.Face, 3, s), h2 = Hash(q.Face, 7, s); Color col, e = Color.black; float metal, smooth, tx = 0, ty = 0, film = L.Film(p.z);

            // 磨损：棱角先掉，手常碰的地方更快。w 越大门槛越低
            float touch = Mathf.Clamp01((p.z - 0.69f) * 14) * 0.5f + (p.y < 0.06f && p.z < 0.06f ? 0.28f : 0) + (p.z > 0.165f && p.z < 0.285f && p.y < 0.1f && p.y > 0.05f ? 0.3f : 0) + (p.x > 0.05f && p.z > 0.2f && p.z < 0.26f ? 0.45f : 0), w = L.Wear, corner = edge;
            if (q.Zone == GunModel.Prism) { float some = Mathf.Clamp01((Noise(p.z * 30 + p.x * 17, side * 33, s + 61) - (0.56f - w * 0.3f)) * 5); corner = Mathf.Max(corner * 0.6f, some * Mathf.Clamp01(1.25f - q.Rim / (0.0007f + 0.0045f * n1 * n1 * (0.3f + w + 1.6f * w * w)))); }     // 只有一部分棱会崩口，宽窄不一
            float hurt = corner * (0.34f + n1 * 1.05f) + touch * n2 * 0.7f + (n1 - 0.5f) * 0.45f, gate = Mathf.Lerp(1.72f, 0.22f, Mathf.Pow(w, 0.42f)), bare = w < 0.01f ? 0 : Mathf.Clamp01((hurt - gate) * 9), under = w < 0.01f ? 0 : Mathf.Clamp01((hurt - gate + 0.1f) * 9);
            float cut = Mathf.Clamp01((Noise(p.z * 26 + side * 90, side * 420 - p.z * 60, s + 83) - (1.04f - w * 0.17f)) * 22) * Mathf.Clamp01(w * 4), dust = pit * Mathf.Clamp01(w * 1.5f - 0.15f) * (0.45f + 0.55f * n2);

            float brush = Noise(side * 1500 + p.x * 900, p.z * 16, 9) * 0.6f + Noise(side * 700 + p.x * 400, p.z * 9, 19) * 0.4f; // 拉丝：顺着枪身的细纹
            switch (q.Zone)
            {
                case GunModel.Prism:
                    {
                        var stone = P.GemAt(along); var tone = Color.Lerp(P.PrismA, P.PrismB, Mathf.Clamp01(along * 0.55f + (h1 - 0.5f) * 0.9f + 0.22f)); col = Color.Lerp(stone, tone, P.Aurora ? 0.25f : 0.45f); col *= Mathf.Lerp(0.72f, 1.18f, h2) * (P.Gem.grayscale > 0.8f ? 1.12f : 1); col = Color.Lerp(col, Color.Lerp(stone, Color.white, 0.55f), film * (0.18f + P.Film * 0.42f));  // 镭射区底色浅，反射图里的彩虹才透得出来
                        if (!q.Gem) col *= L.Fine ? 1 : 0.72f; metal = 1; smooth = L.Fine ? 0.93f : 0.8f; float seam = Mathf.Clamp01(1 - q.Rim / 0.0007f); col = Color.Lerp(col, Color.white, seam * 0.35f * (1 - w)); e = P.BoltAt(along) * seam * Mathf.Clamp01((n2 - 0.42f) * 4) * (0.8f - w * 0.35f) * (n1 > w * 0.55f ? 1 : 0); break;
                    }
                case GunModel.Paint: col = Color.Lerp(P.Body * 1.7f, P.Gem, 0.1f + (L.Fine ? 0 : 0.2f)) * Mathf.Lerp(0.88f, 1.1f, brush); metal = 0.92f; smooth = 0.62f + film * 0.12f; ty = (brush - 0.5f) * 0.05f; break;     // 缎面阳极氧化
                case GunModel.Trim: col = P.Trim * (L.Fine ? 1.05f : 0.55f); metal = 1; smooth = L.Fine ? 0.92f : 0.6f; break;      // 镶边：极品抛光，优品哑光
                case GunModel.Polymer: { float g = Noise(p.z * 900, side * 900 + p.x * 700, 5); col = Color.Lerp(new Color(0.05f, 0.052f, 0.058f), P.Body, 0.35f) * (0.85f + g * 0.3f); metal = 0; smooth = 0.36f; tx = (g - 0.5f) * 0.22f; ty = (Noise(p.z * 900 + 70, side * 900, 6) - 0.5f) * 0.22f; break; }
                case GunModel.GlowZ: { var b = P.BoltAt(along); col = b * 0.35f; metal = 0; smooth = 0.7f; e = Color.Lerp(b, Color.white, 0.12f) * (L.Fine ? 1 : 0.55f); if (w > 0.3f && Noise(p.z * 45, side * 60, s + 5) < (w - 0.3f) * 0.95f) e *= 0.08f; break; }
                case GunModel.Dark: col = new Color(0.02f, 0.021f, 0.024f); metal = 0.4f; smooth = 0.3f; break;
                default: { bool polish = p.z > 0.5f && p.z < 0.66f || p.x > 0.05f; col = Color.Lerp(new Color(0.56f, 0.575f, 0.6f), P.Trim, 0.1f) * (polish ? 1 : Mathf.Lerp(0.78f, 0.9f, brush)); metal = 1; smooth = polish ? 0.94f : 0.68f + brush * 0.1f; ty = polish ? 0 : (brush - 0.5f) * 0.09f; break; }      // 枪管抛光，其余拉丝
            }
            if (q.Zone != GunModel.GlowZ && q.Zone != GunModel.Dark)
            {
                bool hard = q.Zone == GunModel.Steel; bool soft = q.Zone == GunModel.Polymer; var primer = hard ? col * 0.7f : soft ? col * 1.7f : Color.Lerp(P.Body, new Color(0.1f, 0.1f, 0.11f), 0.6f); var raw = soft ? new Color(0.2f, 0.2f, 0.21f) : new Color(0.62f, 0.61f, 0.59f) * (0.75f + n1 * 0.5f);
                col = Color.Lerp(col, primer, under); col = Color.Lerp(col, raw, Mathf.Max(bare, cut * (soft ? 0.5f : 0.85f))); smooth = Mathf.Lerp(smooth, soft ? 0.55f : 0.5f + n1 * 0.15f, Mathf.Max(under, cut)); if (!soft) metal = Mathf.Lerp(metal, 1, bare); smooth *= 1 - w * (q.Zone == GunModel.Prism ? 0.2f : 0.26f) * (0.4f + n2); e *= 1 - Mathf.Max(under, bare); tx += (bare - under) * 0.25f;
            }
            col = Color.Lerp(col, new Color(0.17f, 0.145f, 0.115f), dust * 0.8f); smooth *= 1 - dust * 0.75f; metal *= 1 - dust * 0.8f; col *= Mathf.Lerp(0.62f, 1, ao);
            col.a = 1; e.a = 1; o.C[i] = col; o.E[i] = e; o.N[i] = Tilt(tx, ty); o.M[i] = new Color(metal, 1, Mathf.Lerp(0.25f, 1, ao), Mathf.Clamp01(smooth));
        }

        /// <summary>游戏原有的配件：没有我们的遮罩，用它自己的贴图分出金属和塑料，换成同一套金属。</summary>
        private static void Accessory(Job j, Raw o, int i, Spot q)
        {
            var L = j.Look; var P = L.P; int s = L.Seed; var p = q.P; Color32 sc = j.C[i], sm = j.M[i], sn = j.N[i]; float lum = (sc.r + sc.g + sc.b) / 765f, m0 = sm.r / 255f, ao = sm.b / 255f, side = Mathf.Abs(q.N.y) > 0.75f ? p.x : p.y, n1 = Fbm(p.z * 38, side * 41 + p.x * 13, s + 71); float hard = Mathf.Clamp01((m0 - 0.35f) / 0.25f);
            var col = Color.Lerp(Color.Lerp(new Color(0.05f, 0.052f, 0.058f), P.Body, 0.4f), Color.Lerp(new Color(0.5f, 0.515f, 0.54f), P.Trim, 0.18f), hard) * Mathf.Lerp(0.55f, 1.3f, Mathf.Clamp01(lum * 1.3f)); float bare = L.Wear < 0.02f ? 0 : Mathf.Clamp01((L.Wear * 0.265f + (lum - 0.42f) * 0.35f + n1 - 0.66f) * 8);
            col = Color.Lerp(col, new Color(0.58f, 0.57f, 0.55f) * (0.6f + lum), bare) * Mathf.Lerp(0.55f, 1, ao); col.a = 1; o.C[i] = col; o.E[i] = new Color32(0, 0, 0, 255); o.M[i] = new Color(Mathf.Lerp(0.05f, 1, Mathf.Max(hard, bare)), 1, ao, Mathf.Lerp(0.42f, 0.74f, hard) * (1 - L.Wear * 0.25f)); o.N[i] = Tilt(sn.a / 255f * (sn.r / 255f) * 2 - 1, sn.g / 255f * 2 - 1);
        }
    }
}
