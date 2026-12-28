using System;
using System.Collections.Generic;
using System.Linq;

namespace Guns
{
    /// <summary>哪些三角形是弹匣。Mine 和输入的三角形一一对应。At 是弹匣插进枪身处的中心，Down 是往外抽的方向，Cap 是封口那一片的四个角（12 个数），都是枪根坐标。</summary>
    internal class MagCut { public bool[] Mine; public int Count; public float[] At, Down, Cap; public string How; }

    /// <summary>
    /// 从一整块枪身里把弹匣认出来。只看三角形，不碰游戏，离线能测。
    /// 做法：位置相同的顶点并成一个，连在一起的三角形算一块；原版的枪都是好多块拼的，弹匣自己是一块。
    /// 弹匣和枪身焊成一块的枪认不出来，要在规范里写「弹匣」的「框」。
    /// </summary>
    internal static class MagFind
    {
        private struct Box { public float x0, x1, y0, y1, z0, z1; public int n;
            public void Add(float x, float y, float z) { if (n++ == 0) { x0 = x1 = x; y0 = y1 = y; z0 = z1 = z; return; } x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); z0 = Math.Min(z0, z); z1 = Math.Max(z1, z); }
            public bool Holds(Box b, float pad) => b.x0 >= x0 - pad && b.x1 <= x1 + pad && b.y0 >= y0 - pad && b.y1 <= y1 + pad && b.z0 >= z0 - pad && b.z1 <= z1 + pad;
            public float Volume => (x1 - x0) * (y1 - y0) * (z1 - z0); }

        /// <summary>一个盒子像不像弹匣。拆网格里的连通块和挑单独的节点都用这一条。没把握就说不像：拆错比不拆难看。</summary>
        public static bool Looks(float x0, float x1, float y0, float y1, float z0, float z1, float[] muzzle, float handZ) =>
            (Math.Abs((x0 + x1) / 2 - muzzle[0]) <= 0.004f || Math.Abs(x0 + x1) / 2 <= 0.004f) &&   // 对着枪口或者对着枪根的正中都行：UP-45、VPO-101 的枪口点自己偏了 18 毫米
            x1 - x0 <= 0.085f && x1 - x0 >= 0.008f && z1 - z0 <= 0.24f && y1 - y0 >= 0.06f
            && y1 <= muzzle[1] + 0.01f && y0 <= muzzle[1] - 0.14f && !(z0 <= handZ && z1 >= handZ) && z0 <= muzzle[2] * 0.75f
            && (z0 > handZ + 0.05f || z1 < handZ && z1 - z0 >= 0.09f);   // 紧贴握把前面的是扳机护圈（RPD）；握把后面的只收够长的（无托枪的弹匣），短的是枪托上的支架、脚架

        /// <summary>tris 每个三角形 9 个数；handZ 是握把的前后位置（多数枪是 0）；box 是规范里写的框 [x0,y0,z0,x1,y1,z1]，没写给 null。认不出返回 null。</summary>
        public static MagCut Of(float[] tris, float[] muzzle, float handZ, float[] box)
        {
            int nt = tris.Length / 9; if (nt < 12 || muzzle == null) return null; var mine = new bool[nt]; string how;
            // 并顶点（0.2 毫米一格），再把连着的三角形归成块
            var ids = new Dictionary<long, int>(); var par = new List<int>(); var vid = new int[nt * 3];
            for (int i = 0; i < nt * 3; i++) { long k = ((long)Math.Round(tris[i * 3] / 0.0002f) + (1 << 20)) << 42 | ((long)Math.Round(tris[i * 3 + 1] / 0.0002f) + (1 << 20)) << 21 | ((long)Math.Round(tris[i * 3 + 2] / 0.0002f) + (1 << 20)); if (!ids.TryGetValue(k, out int id)) { id = par.Count; ids[k] = id; par.Add(id); } vid[i] = id; }
            int Root(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            for (int t = 0; t < nt; t++) { int a = Root(vid[t * 3]); par[Root(vid[t * 3 + 1])] = a; par[Root(vid[t * 3 + 2])] = a; }
            var boxes = new Dictionary<int, Box>(); var of = new int[nt];
            for (int t = 0; t < nt; t++) { int r = of[t] = Root(vid[t * 3]); boxes.TryGetValue(r, out var b); for (int v = 0; v < 3; v++) b.Add(tris[t * 9 + v * 3], tris[t * 9 + v * 3 + 1], tris[t * 9 + v * 3 + 2]); boxes[r] = b; }
            if (box != null)
            {
                // 框里有整块的，就拿这些整块（切口干净）；一块都没有，说明弹匣和枪身焊在一起，按三角形的中心切
                var frame = new Box(); frame.Add(box[0], box[1], box[2]); frame.Add(box[3], box[4], box[5]); bool whole = false; for (int t = 0; t < nt; t++) if (mine[t] = frame.Holds(boxes[of[t]], 0)) whole = true;
                how = whole ? "规范里的框，整块" : "规范里的框，切开";
                if (!whole) for (int t = 0; t < nt; t++) { float x = 0, y = 0, z = 0; for (int v = 0; v < 3; v++) { x += tris[t * 9 + v * 3]; y += tris[t * 9 + v * 3 + 1]; z += tris[t * 9 + v * 3 + 2]; } x /= 3; y /= 3; z /= 3; mine[t] = x >= box[0] && x <= box[3] && y >= box[1] && y <= box[4] && z >= box[2] && z <= box[5]; }
            }
            else
            {
                // 弹匣的样子：在枪正中、不宽、不长、至少 6 厘米高、顶不超过枪管、底比枪管低 14 厘米以上（扳机护圈到不了这么低），而且不是握把。几块都像就取最大的
                int seed = -1; float best = 0;
                foreach (var kv in boxes)
                {
                    var b = kv.Value; if (!Looks(b.x0, b.x1, b.y0, b.y1, b.z0, b.z1, muzzle, handZ)) continue;
                    if (b.Volume > best) { best = b.Volume; seed = kv.Key; }
                }
                if (seed < 0) return null; var sb = boxes[seed]; how = "自己认的";
                // 整个落在弹匣里面的小块（子弹、托弹板、底板）跟着走
                for (int t = 0; t < nt; t++) mine[t] = of[t] == seed || sb.Holds(boxes[of[t]], 0.003f);
            }
            var cut = new MagCut { Mine = mine, How = how }; var m = new Box(); for (int t = 0; t < nt; t++) if (mine[t]) { cut.Count++; for (int v = 0; v < 3; v++) m.Add(tris[t * 9 + v * 3], tris[t * 9 + v * 3 + 1], tris[t * 9 + v * 3 + 2]); }
            if (cut.Count == 0 || cut.Count == nt) return null;
            // 插口的高度：弹匣顶上那一段的正上方，枪身的下沿。弹匣整个在枪身外面就用弹匣顶
            float h = m.y1 - m.y0; var top = new Box(); var low = new Box(); for (int t = 0; t < nt; t++) if (mine[t]) for (int v = 0; v < 3; v++) { int i = t * 9 + v * 3; if (tris[i + 1] >= m.y1 - h * 0.2f) top.Add(tris[i], tris[i + 1], tris[i + 2]); if (tris[i + 1] <= m.y0 + h * 0.2f) low.Add(tris[i], tris[i + 1], tris[i + 2]); }
            // 从弹匣顶的中心竖直往上，枪身上碰到的最低一点（低于弹匣四成高的不算，那是护圈之类）
            float lip = float.MaxValue, px = (top.x0 + top.x1) / 2, pz = (top.z0 + top.z1) / 2;
            for (int t = 0; t < nt; t++)
            {
                if (mine[t]) continue; int i = t * 9; float ax = tris[i] - px, az = tris[i + 2] - pz, bx = tris[i + 3] - px, bz = tris[i + 5] - pz, cx = tris[i + 6] - px, cz = tris[i + 8] - pz;
                float w0 = bx * cz - bz * cx, w1 = cx * az - cz * ax, w2 = ax * bz - az * bx, sum = w0 + w1 + w2; if (Math.Abs(sum) < 1e-12f || (w0 < 0 || w1 < 0 || w2 < 0) && (w0 > 0 || w1 > 0 || w2 > 0)) continue;
                float hit = (w0 * tris[i + 1] + w1 * tris[i + 4] + w2 * tris[i + 7]) / sum; if (hit > m.y0 + h * 0.4f) lip = Math.Min(lip, hit);
            }
            // 自己认的，顶上不到 2 厘米见方就不要：那是一片板、一根撑杆，不是弹匣
            if (box == null && (top.x1 - top.x0 < 0.02f || top.z1 - top.z0 < 0.02f)) return null;
            float ay = Math.Min(lip, m.y1); cut.At = new[] { (top.x0 + top.x1) / 2, ay, (top.z0 + top.z1) / 2 };
            // 抽的方向：弹匣顶到弹匣底。弯弹匣（AK）会往前斜，真枪也是往前掰下来的
            float dx = (low.x0 + low.x1 - top.x0 - top.x1) / 2, dy = (low.y0 + low.y1 - top.y0 - top.y1) / 2, dz = (low.z0 + low.z1 - top.z0 - top.z1) / 2, len = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz); cut.Down = len > 1e-4f ? new[] { dx / len, dy / len, dz / len } : new[] { 0f, -1f, 0f };
            // 封口：插口往里 2 毫米的一片，比弹匣顶四周各小 1 毫米，免得从枪身侧面露出来
            float cy = ay + 0.002f, a0 = top.x0 + 0.001f, a1 = top.x1 - 0.001f, b0 = top.z0 + 0.001f, b1 = top.z1 - 0.001f; cut.Cap = new[] { a0, cy, b0, a1, cy, b0, a1, cy, b1, a0, cy, b1 };
            return cut;
        }
    }
}
