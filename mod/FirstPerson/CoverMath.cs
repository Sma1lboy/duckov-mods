using System;

namespace FirstPerson
{
    /// <summary>
    /// 矮掩体视线穿透的纯几何算式与静态三角形 BVH（不依赖 Unity，离线单测可直接覆盖）。
    /// - 射线与三角形双面相交（Möller–Trumbore），避免单面法线漏穿。
    /// - BVH 构建一次缓存，每发子弹零堆分配遍历，开销微秒级。
    /// </summary>
    public static class CoverMath
    {
        internal const float MinAimDistance = 3f;

        // 近处角色在眼睛和最小校准点之间，且此前没遇到矮掩体时，
        // 让原有枪口逻辑处理，不能额外把弹道拉向角色后方的虚拟点。
        internal static bool UseOriginalAim(float distance, bool crossedCover, bool character)
            => !crossedCover && character && distance < MinAimDistance;

        public struct Vec3
        {
            public float X, Y, Z;
            public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
            public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.X * s, a.Y * s, a.Z * s);
            public float Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;
            public Vec3 Cross(Vec3 b) => new Vec3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
            public float SqrMagnitude => X * X + Y * Y + Z * Z;
            public float Magnitude => (float)Math.Sqrt(SqrMagnitude);
            public float Axis(int axis) => axis == 0 ? X : (axis == 1 ? Y : Z);
        }

        public static bool RayHitsAabb(Vec3 o, Vec3 d, Vec3 bMin, Vec3 bMax, float maxDist, out float tEnter)
        {
            tEnter = 0f;
            float tMin = 0f;
            float tMax = maxDist;

            for (int axis = 0; axis < 3; axis++)
            {
                float orig = o.Axis(axis);
                float dir = d.Axis(axis);
                float mn = bMin.Axis(axis);
                float mx = bMax.Axis(axis);
                if (Math.Abs(dir) < 1e-8f)
                {
                    if (orig < mn || orig > mx) return false;
                }
                else
                {
                    float inv = 1f / dir;
                    float t0 = (mn - orig) * inv;
                    float t1 = (mx - orig) * inv;
                    if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
                    if (t0 > tMin) tMin = t0;
                    if (t1 < tMax) tMax = t1;
                    if (tMax < tMin) return false;
                }
            }
            tEnter = tMin;
            return true;
        }

        /// <summary>双面射线-三角形相交（带微小边缝容差，防止相邻三角形接缝漏穿）。</summary>
        public static bool RayHitsTriangle(Vec3 o, Vec3 d, Vec3 v0, Vec3 v1, Vec3 v2, float maxDist, out float t)
        {
            t = 0f;
            Vec3 e1 = v1 - v0;
            Vec3 e2 = v2 - v0;
            Vec3 p = d.Cross(e2);
            float det = e1.Dot(p);
            if (Math.Abs(det) < 1e-7f) return false;
            float invDet = 1f / det;
            Vec3 s = o - v0;
            float u = s.Dot(p) * invDet;
            if (u < -1e-4f || u > 1.0001f) return false;
            Vec3 q = s.Cross(e1);
            float v = d.Dot(q) * invDet;
            if (v < -1e-4f || u + v > 1.0002f) return false;
            float dist = e2.Dot(q) * invDet;
            if (dist < 0f || dist > maxDist) return false;
            t = dist;
            return true;
        }

        /// <summary>从枪口朝眼睛落点收敛弹道方向；偏角过大（贴墙开枪）返回 false。</summary>
        public static bool TryConverge(Vec3 eye, Vec3 bulletDir, float eyeDist, Vec3 muzzle, float maxAngleDeg, out Vec3 convergedDir, out float muzzleDist)
        {
            float aimLen = eyeDist < MinAimDistance ? MinAimDistance : eyeDist;
            Vec3 aimPoint = eye + bulletDir * aimLen;
            Vec3 to = aimPoint - muzzle;
            muzzleDist = to.Magnitude;
            if (muzzleDist < 0.1f)
            {
                convergedDir = bulletDir;
                return false;
            }
            convergedDir = to * (1f / muzzleDist);
            float cos = convergedDir.Dot(bulletDir);
            if (cos > 1f) cos = 1f;
            if (cos < -1f) cos = -1f;
            float angleDeg = (float)(Math.Acos(cos) * (180.0 / Math.PI));
            return angleDeg <= maxAngleDeg;
        }

        public sealed class MeshBvh
        {
            struct Node
            {
                public Vec3 Min, Max;
                public int Left;   // >= 0 为左子节点索引；< 0 为叶子（triStart = -Left - 1）
                public int Right;  // 内部节点为右子节点索引；叶子为 triCount
            }

            readonly Vec3[] verts;
            readonly int[] triIndices; // 重排后的三角形索引（每个三角形在原 tris 里的偏移，步长 3）
            readonly int[] tris;
            readonly Node[] nodes;
            readonly int nodeCount;

            MeshBvh(Vec3[] verts, int[] tris, int[] triIndices, Node[] nodes, int nodeCount)
            {
                this.verts = verts;
                this.tris = tris;
                this.triIndices = triIndices;
                this.nodes = nodes;
                this.nodeCount = nodeCount;
            }

            public static MeshBvh Build(Vec3[] verts, int[] tris)
            {
                if (verts == null || tris == null || tris.Length < 3) return null;
                int triCount = tris.Length / 3;
                var order = new int[triCount];
                var centroids = new Vec3[triCount];
                for (int i = 0; i < triCount; i++)
                {
                    order[i] = i;
                    int i0 = tris[i * 3], i1 = tris[i * 3 + 1], i2 = tris[i * 3 + 2];
                    if ((uint)i0 >= (uint)verts.Length || (uint)i1 >= (uint)verts.Length || (uint)i2 >= (uint)verts.Length)
                        return null;
                    Vec3 a = verts[i0], b = verts[i1], c = verts[i2];
                    centroids[i] = new Vec3((a.X + b.X + c.X) * (1f / 3f), (a.Y + b.Y + c.Y) * (1f / 3f), (a.Z + b.Z + c.Z) * (1f / 3f));
                }

                var nodes = new Node[Math.Max(1, triCount * 2)];
                int used = 0;
                BuildNode(verts, tris, order, centroids, nodes, ref used, 0, triCount, 0);
                return new MeshBvh(verts, tris, order, nodes, used);
            }

            static int BuildNode(Vec3[] verts, int[] tris, int[] order, Vec3[] centroids, Node[] nodes, ref int used, int start, int count, int depth)
            {
                int idx = used++;
                ComputeBounds(verts, tris, order, start, count, out Vec3 mn, out Vec3 mx);
                nodes[idx].Min = mn;
                nodes[idx].Max = mx;

                if (count <= 8 || depth >= 24)
                {
                    nodes[idx].Left = -start - 1;
                    nodes[idx].Right = count;
                    return idx;
                }

                float sx = mx.X - mn.X, sy = mx.Y - mn.Y, sz = mx.Z - mn.Z;
                int axis = sx >= sy && sx >= sz ? 0 : (sy >= sz ? 1 : 2);
                float mid = (mn.Axis(axis) + mx.Axis(axis)) * 0.5f;

                int i = start, j = start + count - 1;
                while (i <= j)
                {
                    if (centroids[order[i]].Axis(axis) < mid) i++;
                    else
                    {
                        int tmp = order[i];
                        order[i] = order[j];
                        order[j] = tmp;
                        j--;
                    }
                }
                int leftCount = i - start;
                if (leftCount == 0 || leftCount == count)
                    leftCount = count >> 1;

                nodes[idx].Left = BuildNode(verts, tris, order, centroids, nodes, ref used, start, leftCount, depth + 1);
                nodes[idx].Right = BuildNode(verts, tris, order, centroids, nodes, ref used, start + leftCount, count - leftCount, depth + 1);
                return idx;
            }

            static void ComputeBounds(Vec3[] verts, int[] tris, int[] order, int start, int count, out Vec3 mn, out Vec3 mx)
            {
                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
                float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                for (int k = 0; k < count; k++)
                {
                    int b = order[start + k] * 3;
                    for (int c = 0; c < 3; c++)
                    {
                        Vec3 v = verts[tris[b + c]];
                        if (v.X < minX) minX = v.X; if (v.X > maxX) maxX = v.X;
                        if (v.Y < minY) minY = v.Y; if (v.Y > maxY) maxY = v.Y;
                        if (v.Z < minZ) minZ = v.Z; if (v.Z > maxZ) maxZ = v.Z;
                    }
                }
                mn = new Vec3(minX, minY, minZ);
                mx = new Vec3(maxX, maxY, maxZ);
            }

            /// <summary>零堆分配 BVH 射线检测。</summary>
            public bool Raycast(Vec3 origin, Vec3 dir, float maxDist, out float hitDist)
            {
                hitDist = maxDist;
                if (nodeCount == 0) return false;
                if (!RayHitsAabb(origin, dir, nodes[0].Min, nodes[0].Max, maxDist, out _)) return false;

                bool hit = false;
                return RaycastIterative(origin, dir, maxDist, out hitDist, ref hit);
            }

            [ThreadStatic]
            static int[] stackBuf;

            bool RaycastIterative(Vec3 origin, Vec3 dir, float maxDist, out float hitDist, ref bool hit)
            {
                var stack = stackBuf ?? (stackBuf = new int[64]);
                int sp = 0;
                stack[sp++] = 0;
                float best = maxDist;

                while (sp > 0)
                {
                    int ni = stack[--sp];
                    var node = nodes[ni];
                    if (node.Left < 0)
                    {
                        int start = -node.Left - 1;
                        int count = node.Right;
                        for (int k = 0; k < count; k++)
                        {
                            int tBase = triIndices[start + k] * 3;
                            if (RayHitsTriangle(origin, dir, verts[tris[tBase]], verts[tris[tBase + 1]], verts[tris[tBase + 2]], best, out float d))
                            {
                                best = d;
                                hit = true;
                            }
                        }
                    }
                    else
                    {
                        int l = node.Left, r = node.Right;
                        bool hitL = RayHitsAabb(origin, dir, nodes[l].Min, nodes[l].Max, best, out float tL);
                        bool hitR = RayHitsAabb(origin, dir, nodes[r].Min, nodes[r].Max, best, out float tR);
                        if (hitL && hitR)
                        {
                            if (tL < tR)
                            {
                                if (sp + 2 <= stack.Length) { stack[sp++] = r; stack[sp++] = l; }
                            }
                            else
                            {
                                if (sp + 2 <= stack.Length) { stack[sp++] = l; stack[sp++] = r; }
                            }
                        }
                        else if (hitL && sp < stack.Length) stack[sp++] = l;
                        else if (hitR && sp < stack.Length) stack[sp++] = r;
                    }
                }
                hitDist = best;
                return hit;
            }
        }
    }
}
