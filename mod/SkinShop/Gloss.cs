using UnityEngine;

namespace SkinShop
{
    /// <summary>
    /// 玻璃壳的高光。URP 的透明着色器按世界坐标选反射图，用不了枪专用的那张，所以这里自己算：
    /// 每个顶点把视线按法线反射，换成灯条图上的位置，再按斜视程度加亮边缘。壳动、镜头动，灯条就在表面滑。
    /// </summary>
    internal class Gloss : MonoBehaviour
    {
        private static Texture2D lamps; private Mesh mesh; private Vector3[] v, n; private Vector2[] uv; private Color32[] col; private Renderer r; private Matrix4x4 last; private float strength; private int slot; private static int made;

        private const int S = 512; private static System.Threading.Tasks.Task<Color[]> px;
        /// <summary>灯条图的像素在后台算好。</summary>
        public static System.Threading.Tasks.Task Warm() => px ??= System.Threading.Tasks.Task.Run(() =>
        {
            var o = new Color[S * S]; for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {   // 球面映射的反函数：图上一点对应哪个反射方向（z 朝着看的人）
                    float a = (x + 0.5f) / S * 4 - 2, b = (y + 0.5f) / S * 4 - 2, f = a * a + b * b; if (f >= 4) { o[y * S + x] = Color.black; continue; }
                    float g = Mathf.Sqrt(1 - f / 4); o[y * S + x] = Crystal.Outside(new Vector3(a * g, b * g, 1 - f / 2));
                }
            return o;
        });
        private static Texture2D Lamps()
        {
            if (lamps != null) return lamps; using var lag = Lag.Do("灯条图"); Warm(); lamps = new Texture2D(S, S, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 }; lamps.SetPixels(px.GetAwaiter().GetResult()); lamps.Apply(true); return lamps;
        }
        public static void Add(GameObject shell, Mesh source, float strength, Color tint, Material wear, System.Collections.Generic.List<Object> trash)
        {
            var o = new GameObject(shell.name + "gloss") { layer = shell.layer }; o.transform.SetParent(shell.transform, false); var g = o.AddComponent<Gloss>(); g.strength = strength; g.slot = made++; g.mesh = Instantiate(source); g.mesh.hideFlags = HideFlags.HideAndDontSave; g.mesh.MarkDynamic(); trash.Add(g.mesh);
            g.v = g.mesh.vertices; g.n = g.mesh.normals; g.uv = new Vector2[g.v.Length]; g.col = new Color32[g.v.Length]; o.AddComponent<MeshFilter>().sharedMesh = g.mesh; g.r = o.AddComponent<MeshRenderer>(); var m = new Material(Fx.Glow(Lamps())) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3008 }; m.SetFloat("_Cull", 2); trash.Add(m); g.r.sharedMaterial = m; g.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var pb = new MaterialPropertyBlock(); pb.SetColor("_BaseColor", new Color(2.7f * tint.r, 2.7f * tint.g, 2.8f * tint.b, 1)); g.r.SetPropertyBlock(pb); if (wear != null) { var d = new GameObject(shell.name + "wear") { layer = shell.layer }; d.transform.SetParent(shell.transform, false); d.AddComponent<MeshFilter>().sharedMesh = source; var dr = d.AddComponent<MeshRenderer>(); dr.sharedMaterial = wear; dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
        }
        /// <summary>累计耗时和次数，测试用。</summary>
        public static long Ticks, Points;
        private void LateUpdate()
        {
            if (r == null) { enabled = false; return; } if (!r.isVisible) return; var cam = Fx.Eye(); if (cam == null) return; var m = cam.transform.worldToLocalMatrix * transform.localToWorldMatrix; if (m == last) return;
            var mid = m.MultiplyPoint3x4(mesh.bounds.center); bool far = cam.orthographic || mid.sqrMagnitude > 16; if (far && (Time.frameCount + slot) % 3 != 0) return; last = m; long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            // 全用浮点数展开写，少调函数；远处视线当成平行的
            float scale = 1 / Mathf.Max(1e-6f, m.GetColumn(0).magnitude); float a00 = m.m00, a01 = m.m01, a02 = m.m02, a03 = m.m03, a10 = m.m10, a11 = m.m11, a12 = m.m12, a13 = m.m13, a20 = -m.m20, a21 = -m.m21, a22 = -m.m22, a23 = -m.m23; var e = cam.orthographic ? new Vector3(0, 0, -1) : new Vector3(mid.x, mid.y, -mid.z).normalized; float ex = e.x, ey = e.y, ez = e.z; int len = v.Length;
            for (int i = 0; i < len; i++)
            {
                float x = n[i].x, y = n[i].y, z = n[i].z, qx = (a00 * x + a01 * y + a02 * z) * scale, qy = (a10 * x + a11 * y + a12 * z) * scale, qz = (a20 * x + a21 * y + a22 * z) * scale;      // z 朝着看的人
                if (!far) { x = v[i].x; y = v[i].y; z = v[i].z; ex = a00 * x + a01 * y + a02 * z + a03; ey = a10 * x + a11 * y + a12 * z + a13; ez = a20 * x + a21 * y + a22 * z + a23; float k0 = 1 / (float)System.Math.Sqrt(ex * ex + ey * ey + ez * ez); ex *= k0; ey *= k0; ez *= k0; }
                float c = -(ex * qx + ey * qy + ez * qz), lit = c * 12 + 0.2f; if (lit <= 0) { col[i] = default; continue; }     // 背面不用算
                float dx = ex + 2 * c * qx, dy = ey + 2 * c * qy, dz = ez + 2 * c * qz + 1, k = 0.5f / (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz + 1e-4f); uv[i].x = dx * k + 0.5f; uv[i].y = dy * k + 0.5f;
                float w = c > 1 ? 0 : 1 - (c < 0 ? 0 : c); w *= w; w *= w; float g = strength * (0.45f + 0.55f * w) * (lit > 1 ? 1 : lit); byte b = (byte)(255 * (g > 1 ? 1 : g)); col[i].r = b; col[i].g = b; col[i].b = b; col[i].a = 255;
            }
            mesh.uv = uv; mesh.colors32 = col; Ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; Points += len;
        }
    }
}
