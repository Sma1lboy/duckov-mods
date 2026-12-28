using System.Collections.Generic;
using UnityEngine;

namespace Contracts
{
    /// <summary>边搭边合并的网格。贴图坐标先按米记，合并时再除以贴图尺寸。默认按世界坐标铺，相邻的块格线能对上。</summary>
    internal class Shape
    {
        public readonly List<Vector3> v, n; public readonly List<Vector2> uv; public readonly List<int> tri; private readonly Vector2? pin;
        public Shape() { v = new List<Vector3>(); n = new List<Vector3>(); uv = new List<Vector2>(); tri = new List<int>(); }
        /// <summary>往另一个网格里加东西，但贴图坐标全钉在一点上：纯色件共用一张调色板时用。</summary>
        public Shape(Shape to, Vector2 pin) { v = to.v; n = to.n; uv = to.uv; tri = to.tri; this.pin = pin; }
        private void Uv(Vector2 q) => uv.Add(pin ?? q);

        /// <summary>一个平面多边形（扇形展开），点的顺序不限，朝向由 nor 决定。</summary>
        public void Face(Vector3 nor, params Vector3[] p) => Face(nor, 0, p);
        private void Face(Vector3 nor, float y0, Vector3[] p)
        {
            var i = v.Count; var u = Mathf.Abs(nor.y) > 0.7f ? Vector3.right : new Vector3(-nor.z, 0, nor.x).normalized; var w = Mathf.Abs(nor.y) > 0.7f ? Vector3.forward : Vector3.up;
            foreach (var q in p) { v.Add(q); n.Add(nor); Uv(new Vector2(Vector3.Dot(q, u), Vector3.Dot(q, w) - (w.y > 0.5f ? y0 : 0))); }
            var ok = Vector3.Dot(Vector3.Cross(p[1] - p[0], p[2] - p[0]), nor) > 0; for (var k = 1; k < p.Length - 1; k++) { tri.Add(i); tri.Add(ok ? i + k : i + k + 1); tri.Add(ok ? i + k + 1 : i + k); }
        }

        /// <summary>方块。cap 给了就把顶面放到另一个网格；y0 是贴图从哪个高度量起；fit 是贴图尺寸，给了就让每一面都铺整数张。</summary>
        public void Box(Vector3 c, Vector3 size, float deg, Shape cap = null, float y0 = 0, Vector2 fit = default)
        {
            if (fit.x > 0) { Fit(c, size, deg, fit); return; }
            var q = Quaternion.Euler(0, -deg, 0); var h = size / 2; Vector3 P(float x, float y, float z) => c + q * new Vector3(x * h.x, y * h.y, z * h.z);
            (cap ?? this).Face(Vector3.up, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1)); Face(Vector3.down, P(-1, -1, -1), P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1));
            Face(q * Vector3.right, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1)); Face(q * Vector3.left, P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1));
            Face(q * Vector3.forward, P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1), P(1, -1, 1)); Face(q * Vector3.back, P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1));
        }

        /// <summary>任意方向的方管。</summary>
        public void Bar(Vector3 a, Vector3 b, float r)
        {
            var q = Quaternion.LookRotation(b - a, Mathf.Abs((b - a).normalized.y) > 0.95f ? Vector3.right : Vector3.up); Vector3 u = q * Vector3.up * r / 2, s = q * Vector3.right * r / 2; var c = new[] { u + s, u - s, -u - s, -u + s };
            for (var i = 0; i < 4; i++) { var j = (i + 1) % 4; Face((c[i] + c[j]).normalized, a + c[i], b + c[i], b + c[j], a + c[j]); }
        }

        /// <summary>多边形棱柱。tris 只有顶面的三角形，rings 是每圈点数。</summary>
        public void Prism(Vector2[] p, int[] tris, int[] rings, float y0, float y1, bool sides = true, bool bottom = false, Shape side = null)
        {
            Vector3 A(int i, float y) => new Vector3(p[i].x, y, p[i].y);
            for (var i = 0; i < tris.Length; i += 3) { Face(Vector3.up, A(tris[i], y1), A(tris[i + 1], y1), A(tris[i + 2], y1)); if (bottom) (side ?? this).Face(Vector3.down, A(tris[i], y0), A(tris[i + 1], y0), A(tris[i + 2], y0)); }
            if (!sides) return; var at = 0;
            foreach (var k in rings) { for (var i = 0; i < k; i++) { int a = at + i, b = at + (i + 1) % k; var d = p[b] - p[a]; if (d.sqrMagnitude < 1e-6f) continue; (side ?? this).Face(new Vector3(d.y, 0, -d.x).normalized, A(a, y0), A(a, y1), A(b, y1), A(b, y0)); } at += k; }
        }

        /// <summary>四个角的坡道：q0、q3 在低端，q1、q2 在高端。steps 大于 0 时表面做成台阶，只影响外观。</summary>
        public void Ramp(Vector2[] q, float y0, float y1, float under, bool flat, int steps, Shape side = null, Shape nosing = null)
        {
            Vector3 P(Vector2 a, float y) => new Vector3(a.x, y, a.y); Vector3 N(Vector2 a, Vector2 b) { var d = b - a; return new Vector3(d.y, 0, -d.x).normalized; } var c = (q[0] + q[1] + q[2] + q[3]) / 4;
            Vector3 Out(Vector2 a, Vector2 b) { var n_ = N(a, b); return Vector3.Dot(n_, P((a + b) / 2 - c, 0)) > 0 ? n_ : -n_; } float b0 = flat ? under : y0 - under, b1 = flat ? under : y1 - under;
            if (steps < 1) { var nor = Vector3.Cross(P(q[1], y1) - P(q[0], y0), P(q[3], y0) - P(q[0], y0)).normalized; if (nor.y < 0) nor = -nor; Face(nor, P(q[0], y0), P(q[1], y1), P(q[2], y1), P(q[3], y0)); }
            for (var i = 0; i < steps; i++) { float a = i / (float)steps, b = (i + 1f) / steps, y = Mathf.Lerp(y0, y1, (i + 0.5f) / steps), dn = (y1 - y0) / steps; Vector2 l0 = Vector2.Lerp(q[0], q[1], a), l1 = Vector2.Lerp(q[0], q[1], b), r0 = Vector2.Lerp(q[3], q[2], a), r1 = Vector2.Lerp(q[3], q[2], b); Face(Vector3.up, P(l0, y), P(l1, y), P(r1, y), P(r0, y)); var foot = i == 0 && dn > 0 ? y0 : y - dn; /* 第一级从坡脚起，不和底座的端面重叠 */ Face(Out(q[3], q[0]), P(l0, foot), P(l0, y), P(r0, y), P(r0, foot)); if (nosing != null) { var e = Mathf.Min(1, 0.05f / Mathf.Max(0.01f, Vector2.Distance(l0, l1))); nosing.Face(Vector3.up, P(l0, y + 0.006f), P(Vector2.Lerp(l0, l1, e), y + 0.006f), P(Vector2.Lerp(r0, r1, e), y + 0.006f), P(r0, y + 0.006f)); } }
            var g = side ?? this; g.Face(Out(q[0], q[1]), P(q[0], b0), P(q[0], y0), P(q[1], y1), P(q[1], b1)); g.Face(Out(q[3], q[2]), P(q[3], b0), P(q[3], y0), P(q[2], y1), P(q[2], b1)); g.Face(Out(q[1], q[2]), P(q[1], b1), P(q[1], y1), P(q[2], y1), P(q[2], b1)); g.Face(Out(q[3], q[0]), P(q[0], b0), P(q[0], y0), P(q[3], y0), P(q[3], b0));
            if (!flat) { var d = Vector3.Cross(P(q[1], b1) - P(q[0], b0), P(q[3], b0) - P(q[0], b0)).normalized; if (d.y > 0) d = -d; g.Face(d, P(q[0], b0), P(q[1], b1), P(q[2], b1), P(q[3], b0)); }
        }

        /// <summary>一张竖着的薄片，两面都看得见，贴图正好铺满。</summary>
        public void Card(Vector3 a, Vector3 b, Vector3 up) { var i = v.Count; foreach (var (p, t) in new[] { (a, Vector2.zero), (a + up, Vector2.up), (b + up, Vector2.one), (b, Vector2.right) }) { v.Add(p); n.Add(Vector3.up); uv.Add(t); } tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i, i + 2, i + 1, i, i + 3, i + 2 }); }

        public void Cylinder(Vector3 at, float rad, float h, float topScale = 1)
        {
            const int k = 24; var top = rad * topScale; Vector3 D(int i) { var a = i * Mathf.PI * 2 / k; return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); } var lid = new Vector3[k]; for (var i = 0; i < k; i++) lid[i] = at + D(i) * top + Vector3.up * h; if (top > 0.01f) Face(Vector3.up, lid);
            for (var i = 0; i < k; i++) { var s = v.Count; foreach (var j in new[] { i, i + 1 }) { var d = D(j); var nor = (d + Vector3.up * ((rad - top) / Mathf.Max(h, 0.01f))).normalized; v.Add(at + d * rad); v.Add(at + d * top + Vector3.up * h); n.Add(nor); n.Add(nor); Uv(new Vector2(j * rad * 0.26f, 0)); Uv(new Vector2(j * rad * 0.26f, h)); } tri.AddRange(new[] { s, s + 1, s + 3, s, s + 3, s + 2 }); }
        }

        private void Fit(Vector3 c, Vector3 size, float deg, Vector2 tile)
        {
            var q = Quaternion.Euler(0, -deg, 0); foreach (var (a, b, k) in new[] { (Vector3.right, Vector3.up, Vector3.back), (Vector3.left, Vector3.up, Vector3.forward), (Vector3.forward, Vector3.up, Vector3.right), (Vector3.back, Vector3.up, Vector3.left), (Vector3.right, Vector3.forward, Vector3.up) })
            {
                float L(Vector3 d) => Mathf.Abs(Vector3.Dot(size, d)); float w = L(a), h = L(b), u = Mathf.Max(1, Mathf.Round(w / tile.x)) * tile.x, t = Mathf.Max(1, Mathf.Round(h / tile.y)) * tile.y; if (w < 0.3f * tile.x) u = w; if (h < 0.3f * tile.y) t = h; var m = c + q * (k * L(k) / 2); Vector3 x = q * a * w / 2, y = q * b * h / 2; var i = v.Count;
                v.Add(m - x - y); v.Add(m - x + y); v.Add(m + x + y); v.Add(m + x - y); for (var j = 0; j < 4; j++) n.Add(q * k); Uv(Vector2.zero); Uv(new Vector2(0, t)); Uv(new Vector2(u, t)); Uv(new Vector2(u, 0)); tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
        }

        /// <summary>轮子：轴沿局部 z 的短圆柱，at 是中心。</summary>
        public void Wheel(Vector3 at, float rad, float width, float deg)
        {
            const int k = 14; var q = Quaternion.Euler(0, -deg, 0); Vector3 D(int i) { var a = i * Mathf.PI * 2 / k; return q * new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0); } var z = q * Vector3.forward * width / 2; var f = new Vector3[k]; var b = new Vector3[k];
            for (var i = 0; i < k; i++) { f[i] = at + D(i) * rad + z; b[i] = at + D(i) * rad - z; } Face(z.normalized, f); Face(-z.normalized, b); for (var i = 0; i < k; i++) Face(((D(i) + D(i + 1)) / 2).normalized, f[i], f[(i + 1) % k], b[(i + 1) % k], b[i]);
        }

        /// <summary>灌木用的疙瘩球：八面体细分一次，顶点随机推一推，平面着色。</summary>
        public void Blob(Vector3 at, Vector3 r, int seed)
        {
            var o = new[] { Vector3.up, Vector3.right, Vector3.forward, Vector3.left, Vector3.back, Vector3.down }; Vector3 J(Vector3 d) { d.Normalize(); var j = 0.86f + 0.28f * Mathf.Repeat(Mathf.Sin(Vector3.Dot(d, new Vector3(12.9f, 78.2f, 37.7f)) + seed) * 437.5f, 1); return at + Vector3.Scale(d, r) * j; }
            for (var s = 0; s < 4; s++) foreach (var t in new[] { o[0], o[5] }) { Vector3 a = o[1 + s], b = o[1 + (s + 1) % 4], ab = a + b, at_ = a + t, bt = b + t; void F(Vector3 x, Vector3 y, Vector3 z) { x = J(x); y = J(y); z = J(z); var m = Vector3.Cross(y - x, z - x).normalized; if (Vector3.Dot(m, (x + y + z) / 3 - at) < 0) m = -m; Face(m, x, y, z); } F(a, ab, at_); F(b, ab, bt); F(ab, at_, bt); F(t, at_, bt); }
        }

        public Mesh Build(Vector2 tile = default)
        {
            if (tile.x > 0) for (var i = 0; i < uv.Count; i++) uv[i] = new Vector2(uv[i].x / tile.x, uv[i].y / tile.y);
            var m = new Mesh { indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateTangents(); m.RecalculateBounds(); return m;
        }
    }
}
