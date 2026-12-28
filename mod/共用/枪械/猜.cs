using System;
using System.Collections.Generic;
using System.Linq;

namespace Guns
{
    /// <summary>从模型上量出来的结果。量不准的那一项是 null，不拿不准的数充数。点是 [x, y, z]，枪根坐标。</summary>
    internal class Guessed { public float[] Right, Left, Rear, Front; public string AimKind; public string Why; }

    /// <summary>
    /// 自动猜握把、左手和瞄准线。只看三角形和枪口，不碰游戏，离线能测（测试/测试.cs）。
    /// 前提：枪根在握把处，+Z 朝枪口，+Y 朝上。不满足的枪要在规范里写「朝向」，这里不猜。
    /// </summary>
    internal static class Guess
    {
        private const float Cell = 0.004f;   // 沿枪身每 4 毫米一格

        /// <summary>tris 每个三角形 9 个数；muzzle 是游戏的 Muzzle 挂点。</summary>
        public static Guessed Of(float[] tris, float[] muzzle)
        {
            var g = new Guessed(); int nt = tris.Length / 9; if (nt < 50 || muzzle == null) { g.Why = "没有网格或没有枪口"; return g; }
            float xc = muzzle[0], z0 = float.MaxValue, z1 = float.MinValue; for (int i = 2; i < tris.Length; i += 3) { z0 = Math.Min(z0, tris[i]); z1 = Math.Max(z1, tris[i]); }
            int n = (int)((z1 - z0) / Cell) + 1; if (n < 20 || n > 2000 || muzzle[2] < z0 + (z1 - z0) * 0.5f) { g.Why = "枪口不在前头，这把枪可能是歪的"; return g; }
            // 侧面轮廓：每格里最低的一点，和枪正中 1.6 厘米宽的一条里最高的一点。极值总在三角形的边上，所以沿边每毫米取一点就够
            var lo = new float[n]; var mid = new float[n]; for (int k = 0; k < n; k++) { lo[k] = float.MaxValue; mid[k] = float.MinValue; }
            for (int t = 0; t < nt; t++) for (int e = 0; e < 3; e++)
            {
                int a = t * 9 + e * 3, b = t * 9 + (e + 1) % 3 * 3; float dx = tris[b] - tris[a], dy = tris[b + 1] - tris[a + 1], dz = tris[b + 2] - tris[a + 2]; int m = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy + dz * dz) / 0.001));
                for (int i = 0; i <= m; i++) { float u = (float)i / m, x = tris[a] + dx * u, y = tris[a + 1] + dy * u; int k = Math.Min(n - 1, (int)((tris[a + 2] + dz * u - z0) / Cell)); if (y < lo[k]) lo[k] = y; if (Math.Abs(x - xc) < 0.008f && y > mid[k]) mid[k] = y; }
            }
            for (int k = 0; k < n; k++) { if (mid[k] == float.MinValue) mid[k] = k > 0 ? mid[k - 1] : 0; if (lo[k] == float.MaxValue) lo[k] = k > 0 ? lo[k - 1] : 0; }
            Hands(g, lo, n, z0, xc, muzzle); Sights(g, tris, mid, n, z0, xc, muzzle); return g;
        }

        private static void Hands(Guessed g, float[] lo, int n, float z0, float xc, float[] muzzle)
        {
            // 右手：找握把，就是枪身往下伸到枪管轴线下面 12 厘米的一段。原点正好在这样一段里就用原点（多数枪的枪根在握把处）；
            // 不在就找原点后面 25 厘米内最近的一段（M200 的枪根在扳机前面，握把在后面 12 厘米）
            float deep = muzzle[1] - 0.12f; int k0 = (int)((0 - z0) / Cell);
            if (k0 >= 2 && k0 < n - 2 && Enumerable.Range(k0 - 2, 5).Min(k => lo[k]) < deep) g.Right = new[] { xc, -0.025f, 0f };
            else for (int k = Math.Min(n - 1, k0); k >= 1 && z0 + k * Cell > -0.25f; k--)
            {
                if (lo[k] >= deep) continue; int j = k; while (j > 0 && lo[j - 1] < deep) j--;
                // 握把上头的高度：握把前后紧挨着的枪身下沿里低的那个
                float roof = Math.Min(lo[Math.Min(n - 1, k + 2)], lo[Math.Max(0, j - 2)]); if ((k - j + 1) * Cell >= 0.03f && (k - j + 1) * Cell <= 0.14f) g.Right = new[] { xc, roof - 0.05f, z0 + (j + k + 1) * 0.5f * Cell };
                break;
            }
            // 左手：握把前面、枪管轴线下面，下沿平的几段里最低的一段（护木底），至少 8 厘米长，取中点。比原点低 2 厘米以上的是弹匣，不算
            var env = new float[n]; for (int k = 0; k < n; k++) { env[k] = lo[k]; for (int i = Math.Max(0, k - 2); i <= Math.Min(n - 1, k + 2); i++) env[k] = Math.Min(env[k], lo[i]); }
            int best = 0, at = -1; float y = float.MaxValue;
            for (int k = Math.Max(0, (int)((0.1f - z0) / Cell)); k < n;)
            {
                int j = k; float a = env[k], b = env[k]; while (j + 1 < n && Math.Max(b, env[j + 1]) - Math.Min(a, env[j + 1]) <= 0.008f) { j++; a = Math.Min(a, env[j]); b = Math.Max(b, env[j]); }
                if ((j - k + 1) * Cell >= 0.08f && b < muzzle[1] && a > -0.02f && (a + b) / 2 < y) { best = j - k + 1; at = k; y = (a + b) / 2; }
                k = j + 1;
            }
            if (best * Cell >= 0.08f) g.Left = new[] { xc, y, z0 + (at + best * 0.5f) * Cell };
        }

        /// <summary>枪正中的竖直面切出来的轮廓，沿线每 0.25 毫米一点，返回 (z, y) 一对一对。</summary>
        private static List<float> Section(float[] tris, float x)
        {
            var o = new List<float>(); var p = new float[4];
            for (int t = 0; t < tris.Length; t += 9)
            {
                int c = 0; for (int e = 0; e < 3 && c < 2; e++) { int a = t + e * 3, b = t + (e + 1) % 3 * 3; float da = tris[a] - x, db = tris[b] - x; if ((da <= 0) != (db <= 0)) { float u = da / (da - db); p[c * 2] = tris[a + 2] + (tris[b + 2] - tris[a + 2]) * u; p[c * 2 + 1] = tris[a + 1] + (tris[b + 1] - tris[a + 1]) * u; c++; } }
                if (c < 2) continue; float dz = p[2] - p[0], dy = p[3] - p[1]; int m = Math.Max(1, (int)(Math.Sqrt(dz * dz + dy * dy) / 0.00025));
                for (int i = 0; i <= m; i++) { o.Add(p[0] + dz * i / m); o.Add(p[1] + dy * i / m); }
            }
            return o;
        }

        private static void Sights(Guessed g, float[] tris, float[] mid, int n, float z0, float xc, float[] muzzle)
        {
            // 凸起：比前后 8 厘米内最低处高出 1 厘米、不超过 14 厘米宽、两头都落下去的一段。准星从最靠前的那个试起，连不成瞄准线就试后面一个
            // （工坊 3848447706 的 M7：最靠前的凸起是护木的前端，立起来的准星在它后面 3 厘米）
            var bumps = new List<float>();
            for (int k = 0; k < n;)
            {
                if (!Up(mid, n, k)) { k++; continue; }
                int j = k; while (j + 1 < n && Up(mid, n, j + 1)) j++; float top = float.MinValue, l = float.MaxValue, r = float.MaxValue;
                for (int i = k; i <= j; i++) top = Math.Max(top, mid[i]); for (int i = Math.Max(0, k - 3); i < k; i++) l = Math.Min(l, mid[i]); for (int i = j + 1; i < Math.Min(n, j + 4); i++) r = Math.Min(r, mid[i]);
                if (k == 0) l = float.MinValue; if (j == n - 1) r = float.MinValue;
                if ((j - k + 1) * Cell <= 0.14f && top - l >= 0.008f && top - r >= 0.008f && z0 + k * Cell > 0.25f * muzzle[2] && top > muzzle[1] + 0.02f) { bumps.Add(z0 + k * Cell); bumps.Add(z0 + (j + 1) * Cell); }
                k = j + 1;
            }
            for (int i = bumps.Count - 2; i >= 0; i -= 2) if (Iron(g, tris, xc, bumps[i], bumps[i + 1])) return;
            Rail(g, mid, n, z0, xc, muzzle);
        }
        private static bool Up(float[] mid, int n, int k) { float b = float.MaxValue; for (int i = Math.Max(0, k - 20); i <= Math.Min(n - 1, k + 20); i++) b = Math.Min(b, mid[i]); return mid[k] >= b + 0.010f; }

        private static bool Iron(Guessed g, float[] tris, float xc, float fa, float fb)
        {
            var sec = Section(tris, xc);
            // 准星尖：准星那一段里，正中从上往下数。最上面一段很薄、下面隔着空再有东西，那是护圈，尖在下一段的顶上
            var ys = new SortedSet<int>(); for (int i = 0; i < sec.Count; i += 2) if (sec[i] >= fa && sec[i] <= fb) ys.Add((int)Math.Round(sec[i + 1] * 1000));
            if (ys.Count == 0) return false; var d = ys.Reverse().ToList(); int top0 = d[0], end0 = d[0], next = int.MinValue; foreach (int y in d.Skip(1)) { if (end0 - y <= 2) end0 = y; else { next = y; break; } }
            float tip = (next != int.MinValue && top0 - end0 <= 8 && end0 - next >= 3 ? next : top0) / 1000f, fz = 0; int cnt = 0;
            for (int i = 0; i < sec.Count; i += 2) if (sec[i] >= fa && sec[i] <= fb && Math.Abs(sec[i + 1] - tip) < 0.0006f) { fz += sec[i]; cnt++; }
            if (cnt == 0) return false; fz /= cnt;
            // 从准星尖往后看：每一点挡在哪个仰角上。挡得最高的那一点就在照门那里（缺口的底，或觇孔圈的顶）
            const float Q = 0.0004f; var occ = Slopes(sec, fz, tip, Q, out var zs); if (occ.Count == 0) return false; int top = occ.Max; float zr = zs[top], dist = fz - zr, yr = tip + top * Q * dist; bool hole = false;
            // 再往下：紧接着空了一段、又被差不多远的东西挡住，就是觇孔，取孔心
            int k = top; while (occ.Contains(k)) k--; int hi = k; while (!occ.Contains(k) && (hi - k) * Q * dist < 0.03f) k--;
            if (occ.Contains(k) && (hi - k) * Q * dist >= 0.0015f && (top - hi) * Q * dist < 0.012f && Math.Abs(zs[k] - zr) < 0.08f) { yr = tip + (hi + k + 1) / 2f * Q * dist; hole = true; }
            if (!hole)
            {
                // 缺口：往两边各挪 4 毫米再看，两肩比缺口底高一点，取两肩的上沿
                float sh = float.MaxValue; foreach (float dx in new[] { -0.004f, 0.004f }) { var side = Section(tris, xc + dx); float best = float.MinValue; for (int i = 0; i < side.Count; i += 2) if (Math.Abs(side[i] - zr) < 0.02f) best = Math.Max(best, (side[i + 1] - tip) / (fz - side[i])); if (best > float.MinValue) sh = Math.Min(sh, tip + best * dist); }
                if (sh - yr > 0.0008f && sh - yr < 0.012f) yr = sh;
            }
            // 线太短，或者比枪管斜出去 8% 以上，多半是认错了东西（镜座、战术灯）
            if (dist < 0.15f || Math.Abs(tip - yr) / dist > 0.08f) { g.Why = "找到的两点连不成瞄准线"; return false; }
            g.Why = null; g.AimKind = Spec.Iron; g.Rear = new[] { xc, yr, zr }; g.Front = new[] { xc, tip, fz }; return true;
        }

        /// <summary>准星后面 5 厘米以外的每一点，落在哪个仰角格里；左右各补一格，免得取样的缝被当成空。zs 记每格里最靠前的 z。</summary>
        private static SortedSet<int> Slopes(List<float> sec, float fz, float tip, float q, out Dictionary<int, float> zs)
        {
            var occ = new SortedSet<int>(); zs = new Dictionary<int, float>();
            for (int i = 0; i < sec.Count; i += 2)
            {
                if (sec[i] >= fz - 0.05f) continue; int b = (int)Math.Round((sec[i + 1] - tip) / (fz - sec[i]) / q);
                for (int k = b - 1; k <= b + 1; k++) { occ.Add(k); if (!zs.TryGetValue(k, out float z) || sec[i] > z) zs[k] = sec[i]; }
            }
            return occ;
        }

        /// <summary>没有机瞄：枪管轴线以上最高的一段平顶，至少 10 厘米长，当导轨。齿缝不算不平。</summary>
        private static void Rail(Guessed g, float[] mid, int n, float z0, float xc, float[] muzzle)
        {
            var env = new float[n]; for (int k = 0; k < n; k++) { env[k] = mid[k]; for (int i = Math.Max(0, k - 2); i <= Math.Min(n - 1, k + 2); i++) env[k] = Math.Max(env[k], mid[i]); }
            float best = float.MinValue, ra = 0, rb = 0;
            for (int k = 0; k < n;)
            {
                int j = k; float a = env[k], b = env[k]; while (j + 1 < n && Math.Max(b, env[j + 1]) - Math.Min(a, env[j + 1]) <= 0.004f) { j++; a = Math.Min(a, env[j]); b = Math.Max(b, env[j]); }
                if ((j - k + 1) * Cell >= 0.10f && b > muzzle[1] + 0.02f && b > best) { best = b; ra = z0 + k * Cell; rb = z0 + (j + 1) * Cell; }
                k = j + 1;
            }
            if (best > float.MinValue) { g.AimKind = Spec.Rail; g.Rear = new[] { xc, best, ra }; g.Front = new[] { xc, best, rb }; }
        }
    }
}
