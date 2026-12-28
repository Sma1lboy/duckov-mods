using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>游戏的模型大多不能直接读，从显卡里读回一份。读不到（比如无画面模式）就返回 null。缺法线或 UV 时那一项是 null，P 和 T 照给；要用全套的先看 Whole。</summary>
    internal class MeshRead
    {
        public Vector3[] P, N; public Vector2[] UV; public int[] T; public bool Whole => N != null && UV != null;
        private static readonly Dictionary<Mesh, MeshRead> cache = new Dictionary<Mesh, MeshRead>();

        public static MeshRead Of(Mesh m)
        {
            if (m == null) return null; if (cache.TryGetValue(m, out var r)) return r;
            try { r = m.isReadable ? new MeshRead { P = m.vertices, N = m.normals, UV = m.uv, T = m.triangles } : Gpu(m); if (r.P.Length == 0) r = null; else { if (r.N?.Length != r.P.Length) r.N = null; if (r.UV?.Length != r.P.Length) r.UV = null; } }
            catch (Exception e) { Debug.LogWarning("[" + typeof(MeshRead).Assembly.GetName().Name + "] 读不到模型 " + m.name + "：" + e.Message); r = null; }
            return cache[m] = r;
        }

        private static MeshRead Gpu(Mesh m)
        {
            var data = new byte[m.vertexBufferCount][];
            for (int s = 0; s < data.Length; s++) using (var b = m.GetVertexBuffer(s)) { data[s] = new byte[b.count * b.stride]; b.GetData(data[s]); }
            int n = m.vertexCount; var r = new MeshRead { P = new Vector3[n] };
            var pos = Read(m, data, VertexAttribute.Position); var nor = m.HasVertexAttribute(VertexAttribute.Normal) ? Read(m, data, VertexAttribute.Normal) : null; var uv = m.HasVertexAttribute(VertexAttribute.TexCoord0) ? Read(m, data, VertexAttribute.TexCoord0) : null; if (nor != null) r.N = new Vector3[n]; if (uv != null) r.UV = new Vector2[n];
            for (int i = 0; i < n; i++) { r.P[i] = pos[i]; if (nor != null) r.N[i] = ((Vector3)nor[i]).normalized; if (uv != null) r.UV[i] = uv[i]; }
            using (var b = m.GetIndexBuffer())
            {
                var raw = new byte[b.count * b.stride]; b.GetData(raw); bool wide = m.indexFormat == IndexFormat.UInt32; var tris = new List<int>();
                for (int s = 0; s < m.subMeshCount; s++) { var d = m.GetSubMesh(s); if (d.topology != MeshTopology.Triangles) continue; for (int i = 0; i < d.indexCount; i++) tris.Add(d.baseVertex + (wide ? BitConverter.ToInt32(raw, (d.indexStart + i) * 4) : BitConverter.ToUInt16(raw, (d.indexStart + i) * 2))); }
                r.T = tris.ToArray();
            }
            return r;
        }

        private static Vector4[] Read(Mesh m, byte[][] data, VertexAttribute a)
        {
            if (!m.HasVertexAttribute(a)) throw new Exception("缺 " + a);
            int s = m.GetVertexAttributeStream(a), off = m.GetVertexAttributeOffset(a), stride = m.GetVertexBufferStride(s), dim = m.GetVertexAttributeDimension(a); var f = m.GetVertexAttributeFormat(a); var d = data[s]; var o = new Vector4[m.vertexCount];
            for (int i = 0; i < o.Length; i++) for (int c = 0; c < dim; c++)
                {
                    int p = i * stride + off;
                    o[i][c] = f switch
                    {
                        VertexAttributeFormat.Float32 => BitConverter.ToSingle(d, p + c * 4), VertexAttributeFormat.Float16 => Mathf.HalfToFloat(BitConverter.ToUInt16(d, p + c * 2)),
                        VertexAttributeFormat.SNorm16 => BitConverter.ToInt16(d, p + c * 2) / 32767f, VertexAttributeFormat.UNorm16 => BitConverter.ToUInt16(d, p + c * 2) / 65535f,
                        VertexAttributeFormat.SNorm8 => (sbyte)d[p + c] / 127f, VertexAttributeFormat.UNorm8 => d[p + c] / 255f, _ => throw new Exception("没见过的顶点格式 " + f)
                    };
                }
            return o;
        }
    }
}
