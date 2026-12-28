using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>掉在地上的东西：弹壳、空弹匣。自己算抛物线和弹跳，没有碰撞体，不影响任何人；过几秒缩没。</summary>
    internal class Litter : MonoBehaviour
    {
        private class Bit { public Transform T; public Vector3 V, Spin; public float Floor, R, Age, Life, Bounce; public int Hits; public bool Shell, Rest; public Vector3 Size; }
        private static Litter me; private readonly List<Bit> bits = new List<Bit>(); private readonly Stack<Transform> spare = new Stack<Transform>(); private static Mesh shell; private static Material brass; private const int Most = 60;
        public static Litter I { get { if (me == null) { me = new GameObject("SkinShop_Litter").AddComponent<Litter>(); } return me; } }
        public static void Clear() { if (me != null) Destroy(me.gameObject); if (brass != null) Destroy(brass); me = null; brass = null; }

        /// <summary>一枚弹壳：底缘、退壳槽、壳身、斜肩、壳口，口是空的。单位长度，用的时候再缩放。</summary>
        private static Mesh Shell()
        {
            if (shell != null) return shell; var rs = new[] { (0f, 0.86f), (0f, 1.0f), (0.035f, 1.0f), (0.045f, 0.84f), (0.075f, 0.84f), (0.095f, 1f), (0.72f, 0.95f), (0.83f, 0.66f), (1f, 0.64f), (1f, 0.52f), (0.84f, 0.5f) }; const int n = 12; var v = new List<Vector3>(); var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int i = v.Count; v.AddRange(new[] { a, b, c, d }); t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); } Vector3 P(int k, int j) { float a = 2 * Mathf.PI * j / n; return new Vector3(Mathf.Cos(a) * rs[k].Item2, Mathf.Sin(a) * rs[k].Item2, rs[k].Item1); }
            for (int k = 0; k < rs.Length - 1; k++) for (int j = 0; j < n; j++) Quad(P(k, j), P(k, j + 1), P(k + 1, j + 1), P(k + 1, j)); for (int j = 0; j < n; j++) { Quad(P(0, j), Vector3.zero, Vector3.zero, P(0, j + 1)); var e = new Vector3(0, 0, 0.84f); Quad(P(rs.Length - 1, j + 1), e, e, P(rs.Length - 1, j)); }
            shell = new Mesh { name = "shell", hideFlags = HideFlags.HideAndDontSave }; shell.SetVertices(v); shell.SetTriangles(t, 0); shell.SetUVs(0, v.Select(_ => new Vector2(0.5f, 0.5f)).ToList()); shell.RecalculateNormals(); shell.RecalculateTangents(); shell.RecalculateBounds(); return shell;
        }
        private static float Ground(Vector3 at) { var L = Duckov.Utilities.GameplayDataSettings.Layers; return Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var h, 6, L.groundLayerMask, QueryTriggerInteraction.Ignore) ? h.point.y : at.y - 0.9f; }

        public void Brass(Vector3 at, Quaternion rot, Vector3 v, float len, float wide, Material like)
        {
            if (brass == null) { if (like == null) return; brass = new Material(like) { hideFlags = HideFlags.HideAndDontSave }; foreach (var x in new[] { "_NormalMap", "_EmissionMap", "_MetallicSmoothness", "_MainTex" }) brass.SetTexture(x, null); brass.SetColor("_Tint", new Color(0.95f, 0.68f, 0.3f)); brass.SetFloat("_Metallic", 0.9f); brass.SetFloat("_Smoothness", 0.72f); brass.SetColor("_EmissionColor", Color.black); }
            Transform t = null; while (spare.Count > 0 && t == null) t = spare.Pop(); if (t == null && bits.Count >= Most) { var old = bits.FirstOrDefault(b => b.Shell); if (old != null) { bits.Remove(old); t = old.T; } }
            if (t == null) { var g = new GameObject("shell"); g.transform.SetParent(transform, false); g.AddComponent<MeshFilter>().sharedMesh = Shell(); var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = brass; t = g.transform; }
            // 俯视角里真实大小看不见，放大到和游戏原来的弹壳差不多
            t.gameObject.SetActive(true); t.position = at; t.rotation = rot; var s = new Vector3(wide, wide, len) * 2.3f; t.localScale = s; bits.Add(new Bit { T = t, V = v, Spin = new Vector3(Random.Range(-900, 900), Random.Range(700, 1500), Random.Range(-400, 400)), Floor = Ground(at), R = wide * 2.3f, Life = 7, Bounce = 0.42f, Shell = true, Size = s });
        }
        /// <summary>把一个弹匣的样子复制一份扔下去。</summary>
        public void Mag(Transform src, Vector3 v)
        {
            var g = Instantiate(src.gameObject, src.position, src.rotation, transform); foreach (var c in g.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(c); g.name = "mag"; g.SetActive(true); g.transform.localScale = src.lossyScale; foreach (var r in g.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; if (r.sharedMaterial.HasProperty("_Tint")) { var b = new MaterialPropertyBlock(); b.SetColor("_Tint", new Color(0.4f, 0.4f, 0.42f)); r.SetPropertyBlock(b); } /* 平躺着会映天光发白，压暗 */ }
            bits.Add(new Bit { T = g.transform, V = v, Spin = new Vector3(Random.Range(60, 160), Random.Range(-70, 70), Random.Range(-60, 60)), Floor = Ground(src.position), R = 0.05f, Life = 9, Bounce = 0.22f, Size = src.lossyScale });
        }
        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f); for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i]; if (b.T == null) { bits.RemoveAt(i); continue; } b.Age += dt; if (b.Age > b.Life) { if (b.Shell) { b.T.gameObject.SetActive(false); spare.Push(b.T); } else Destroy(b.T.gameObject); bits.RemoveAt(i); continue; }
                if (b.Age > b.Life - 0.6f) b.T.localScale = b.Size * Mathf.SmoothStep(0, 1, (b.Life - b.Age) / 0.6f); if (b.Rest) continue;
                b.V += Physics.gravity * dt; var p = b.T.position + b.V * dt; b.T.rotation = Quaternion.AngleAxis(b.Spin.magnitude * dt, b.Spin.normalized) * b.T.rotation;
                if (p.y < b.Floor + b.R)
                {
                    p.y = b.Floor + b.R; b.Hits++; if (b.Hits == 1) Snd.Play(b.Shell ? "ting" : "drop", b.T.gameObject, b.Shell ? 0.12f : 0); b.V = new Vector3(b.V.x * 0.55f, -b.V.y * b.Bounce, b.V.z * 0.55f) + new Vector3(Random.Range(-0.2f, 0.2f), 0, Random.Range(-0.2f, 0.2f)); b.Spin *= 0.5f;
                    if (b.V.y < 0.35f) { b.Rest = true; var e = b.T.eulerAngles; b.T.rotation = b.Shell ? Quaternion.Euler(0, e.y, e.z) : Quaternion.Euler(0, e.y, 90); if (!b.Shell) p.y = b.Floor + 0.03f; }     // 躺平
                }
                b.T.position = p;
            }
        }
    }
}
