using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Guns
{
    /// <summary>
    /// 一把枪的弹匣，换弹时拿下来用。两种情况：
    /// 弹匣本来就是单独的节点：Whole 是这些节点，From、Body、Mag 都是 null，Cap 也是 null。
    /// 弹匣和枪身在同一块网格里：From 是那块网格所在的节点，Body 是去掉弹匣的，Mag 是只有弹匣的，Whole 是空数组。
    /// Body、Mag 和原网格同一个坐标、同样的材质分段和顶点数据，直接顶替原网格画。Cap 是封口的一片，枪根坐标，两面都有，画的人给它一个深色材质。
    /// At 是弹匣插进枪身处的中心，Down 是往外抽的方向，枪根坐标。
    /// </summary>
    internal class MagPart { public MeshFilter From; public Mesh Body, Mag, Cap; public MeshFilter[] Whole = new MeshFilter[0]; public Vector3 At, Down; public string How; }

    internal static partial class GunFit
    {
        private class Split { public int Index; public Mesh Body, Mag, Cap; public Vector3 At, Down; public string How; }
        private static readonly Dictionary<int, Split> splits = new Dictionary<int, Split>();   // 按「这把枪用了哪几块网格」记，读和拆只做一次
        private static readonly Dictionary<int, (int stamp, MagPart part)> mags = new Dictionary<int, (int, MagPart)>();

        /// <summary>没有弹匣、认不出、读不到网格（无画面模式）都返回 null。显示的东西没变就返回上次那一份。</summary>
        public static MagPart Magazine(ItemAgent_Gun gun)
        {
            if (gun == null) return null; int id = gun.GetInstanceID(), stamp = Stamp(gun.gameObject); if (mags.TryGetValue(id, out var c) && c.stamp == stamp) return c.part;
            MagPart part = null; try { part = FindMag(gun); } catch (Exception e) { Debug.LogWarning("[枪械规范] " + gun.name + " 弹匣没拆出来：" + e.Message); }
            if (mags.Count > 64) mags.Clear(); mags[id] = (stamp, part); return part;
        }

        /// <summary>这把枪自己显示着的网格。装着的配件和激光的小球不算。</summary>
        private static List<MeshFilter> Own(ItemAgent_Gun gun)
        {
            var item = gun.Item; var o = new List<MeshFilter>();
            foreach (var mf in gun.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = mf.GetComponent<Renderer>(); if (r == null || !r.enabled || mf.sharedMesh == null || Extra(mf.name)) continue;   // 第一人称的手也挂在枪根下面
                var owner = mf.GetComponentInParent<ItemGraphicInfo>(); if (owner != null && item != null && owner.ItemRefrence != null && owner.ItemRefrence != item) continue; o.Add(mf);
            }
            return o;
        }
        private static readonly string[] MagTypes = { "GunType_AR", "GunType_BR", "GunType_SMG", "GunType_SNP", "GunType_SHT", "GunType_MAG", "GunType_PST" };
        private static bool MagName(string name) { string n = name.TrimStart('~').ToLowerInvariant(); return n.Contains("mag") && !n.Contains("catch") && !n.Contains("release") && !n.Contains("well") && !n.Contains("magnif") || n.StartsWith("rounds") || n.StartsWith("follower"); }

        private static MagPart FindMag(ItemAgent_Gun gun)
        {
            Load(); var root = gun.transform; var item = gun.Item; var sheet = Spec.Pick(item != null ? item.TypeID : 0, Shown(gun.gameObject))?.Mag; var own = Own(gun); if (own.Count == 0 || sheet != null && sheet.None) return null;
            // 没写规范的枪：只拆整匣换弹的、枪型是这七种的。火箭筒、弓、怪物的枪长得什么样都有，不猜
            if (sheet == null) { var set = item != null ? item.GetComponent<ItemSetting_Gun>() : null; if (set != null && set.reloadMode.ToString() != "fullMag" || System.Array.IndexOf(MagTypes, Of(gun).GunType) < 0) return null; }
            Vector3 Fix(float[] p, Vector3 v) => p != null ? V(p) : v;
            var whole = own.Where(f => sheet?.Nodes != null ? sheet.Nodes.Any(p => Spec.Like(f.name, p)) : MagName(f.name)).ToArray();
            Bounds In(MeshFilter f) { var mb = f.sharedMesh.bounds; var to = root.worldToLocalMatrix * f.transform.localToWorldMatrix; var b = new Bounds(to.MultiplyPoint3x4(mb.center), Vector3.zero); for (int i = 0; i < 8; i++) b.Encapsulate(to.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1)))); return b; }
            if (whole.Length > 0)
            {
                // ponytail: 单独的弹匣不读网格，插口按包围盒估在顶下面两成处、竖直往下抽。不对就在规范里写「插口」「方向」
                var b = In(whole[0]); foreach (var f in whole) b.Encapsulate(In(f));
                return new MagPart { Whole = whole, At = Fix(sheet?.At, new Vector3(b.center.x, b.max.y - b.size.y * 0.2f, b.center.z)), Down = Fix(sheet?.Down, Vector3.down).normalized, How = "单独的节点" };
            }
            int key = own.Count; foreach (var f in own) key = unchecked(key * 31 + f.sharedMesh.GetInstanceID());
            if (!splits.TryGetValue(key, out var s)) { if (splits.Count > 64) splits.Clear(); splits[key] = s = Cut(gun, own, sheet); }
            if (s == null && sheet?.Box == null && own.Count > 1)
            {
                // 网格里拆不出来（读不到，或者没有像弹匣的连通块），枪又是好几个节点拼的、名字看不出来（比如叫 part 4）：整个节点的盒子像弹匣就是它，几个都像取最大的
                var fit = Of(gun); MeshFilter pick = null; float hz = fit.Right.Has ? fit.Right.Value.At.z : 0, best = 0; var bb = new Bounds();
                if (fit.Muzzle.Has) foreach (var f in own) { var b = In(f); if (MagFind.Looks(b.min.x, b.max.x, b.min.y, b.max.y, b.min.z, b.max.z, F(fit.Muzzle.Value), hz) && b.size.x * b.size.y * b.size.z > best) { best = b.size.x * b.size.y * b.size.z; pick = f; bb = b; } }
                if (pick != null) return new MagPart { Whole = new[] { pick }, At = new Vector3(bb.center.x, bb.max.y - bb.size.y * 0.2f, bb.center.z), Down = Vector3.down, How = "单独的节点，按盒子认的" };
            }
            return s == null ? null : new MagPart { From = own[s.Index], Body = s.Body, Mag = s.Mag, Cap = s.Cap, At = Fix(sheet?.At, s.At), Down = Fix(sheet?.Down, s.Down).normalized, How = s.How };
        }

        private static Split Cut(ItemAgent_Gun gun, List<MeshFilter> own, MagSheet sheet)
        {
            var fit = Of(gun); if (!fit.Muzzle.Has) return null; var root = gun.transform; var raws = new List<Raw>(); var soup = new List<float>(); var first = new List<int>();
            foreach (var f in own)
            {
                var r = Raw.Read(f.sharedMesh); if (r == null) return null; raws.Add(r); first.Add(soup.Count / 9); var to = root.worldToLocalMatrix * f.transform.localToWorldMatrix;
                r.Each((a, b, c) => { foreach (int v in new[] { a, b, c }) { var p = to.MultiplyPoint3x4(r.P(v)); soup.Add(p.x); soup.Add(p.y); soup.Add(p.z); } });
            }
            float[] box = sheet?.Box != null ? sheet.Box[0].Concat(sheet.Box[1]).ToArray() : null; var cut = MagFind.Of(soup.ToArray(), F(fit.Muzzle.Value), fit.Right.Has ? fit.Right.Value.At.z : 0, box); if (cut == null) return null;
            // 弹匣落在哪块网格里。ponytail: 跨了两块网格的只拆占得多的那块，碰到再说
            int best = 0, most = -1; for (int i = 0; i < own.Count; i++) { int end = i + 1 < own.Count ? first[i + 1] : cut.Mine.Length, n = 0; for (int t = first[i]; t < end; t++) if (cut.Mine[t]) n++; if (n > most) { most = n; best = i; } }
            if (most <= 0) return null; var cap = new Mesh { name = "弹匣封口" }; cap.vertices = Enumerable.Range(0, 4).Select(i => new Vector3(cut.Cap[i * 3], cut.Cap[i * 3 + 1], cut.Cap[i * 3 + 2])).ToArray(); cap.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }; cap.RecalculateNormals(); cap.RecalculateBounds();
            return new Split { Index = best, Body = raws[best].Part(cut.Mine, first[best], false), Mag = raws[best].Part(cut.Mine, first[best], true), Cap = cap, At = V(cut.At), Down = V(cut.Down), How = cut.How };
        }

        /// <summary>一块网格在显存里的原样数据。别人的网格大多不可读，只能这么拿；拆的时候顶点数据整块照搬，贴图坐标、法线、切线都不变，只改索引。</summary>
        private class Raw
        {
            private Mesh m; private byte[][] vb; private byte[] ib; private int stream, offset, stride; private bool wide;
            public static Raw Read(Mesh m)
            {
                if (!m.HasVertexAttribute(VertexAttribute.Position) || m.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32) return null;
                var r = new Raw { m = m, vb = new byte[m.vertexBufferCount][], stream = m.GetVertexAttributeStream(VertexAttribute.Position), offset = m.GetVertexAttributeOffset(VertexAttribute.Position), wide = m.indexFormat == IndexFormat.UInt32 };
                for (int s = 0; s < r.vb.Length; s++) using (var b = m.GetVertexBuffer(s)) { r.vb[s] = new byte[b.count * b.stride]; b.GetData(r.vb[s]); if (s == r.stream) r.stride = b.stride; }
                using (var b = m.GetIndexBuffer()) { r.ib = new byte[b.count * b.stride]; b.GetData(r.ib); }
                return r;
            }
            public Vector3 P(int v) { int o = v * stride + offset; var d = vb[stream]; return new Vector3(BitConverter.ToSingle(d, o), BitConverter.ToSingle(d, o + 4), BitConverter.ToSingle(d, o + 8)); }
            private int At(int i) => wide ? BitConverter.ToInt32(ib, i * 4) : BitConverter.ToUInt16(ib, i * 2);
            /// <summary>按材质分段的顺序，一个个三角形给出三个顶点号。不是三角形的分段跳过。</summary>
            public void Each(Action<int, int, int> tri) { for (int s = 0; s < m.subMeshCount; s++) { var d = m.GetSubMesh(s); if (d.topology != MeshTopology.Triangles) continue; for (int i = 0; i + 2 < d.indexCount; i += 3) tri(d.baseVertex + At(d.indexStart + i), d.baseVertex + At(d.indexStart + i + 1), d.baseVertex + At(d.indexStart + i + 2)); } }
            /// <summary>只留 mine 等于 want 的三角形。mine 从 first 起和 Each 的顺序对应。</summary>
            public Mesh Part(bool[] mine, int first, bool want)
            {
                var o = new Mesh { name = m.name + (want ? " 弹匣" : " 枪身"), indexFormat = m.indexFormat }; o.SetVertexBufferParams(m.vertexCount, m.GetVertexAttributes());
                for (int s = 0; s < vb.Length; s++) { if (o.GetVertexBufferStride(s) * m.vertexCount != vb[s].Length) throw new Exception("顶点格式对不上"); o.SetVertexBufferData(vb[s], 0, 0, vb[s].Length, s); }
                var idx = new List<int>(); var subs = new SubMeshDescriptor[m.subMeshCount]; int t = first;
                for (int s = 0; s < subs.Length; s++)
                {
                    var d = m.GetSubMesh(s); int start = idx.Count;
                    if (d.topology != MeshTopology.Triangles) { if (!want) for (int i = 0; i < d.indexCount; i++) idx.Add(At(d.indexStart + i)); }
                    else for (int i = 0; i + 2 < d.indexCount; i += 3) if (mine[t++] == want) for (int k = 0; k < 3; k++) idx.Add(At(d.indexStart + i + k));
                    subs[s] = new SubMeshDescriptor(start, idx.Count - start, d.topology) { baseVertex = d.baseVertex };
                }
                o.SetIndexBufferParams(idx.Count, m.indexFormat); if (wide) o.SetIndexBufferData(idx, 0, 0, idx.Count); else o.SetIndexBufferData(idx.Select(i => (ushort)i).ToArray(), 0, 0, idx.Count);
                o.subMeshCount = subs.Length; for (int s = 0; s < subs.Length; s++) o.SetSubMesh(s, subs[s]); o.bounds = m.bounds; return o;
            }
        }
    }
}
