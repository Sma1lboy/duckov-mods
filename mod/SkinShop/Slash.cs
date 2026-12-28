using System.Collections.Generic;
using System.Linq;
using Motion;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>挥痕和目标的一顿。挥痕按武器尖端真正走过的路画，淡白、很快就没；目标只是画面里的模型往后让一下，位置没变。</summary>
    internal partial class Hands
    {
        private struct Mark { public float A, R, Y, B, T; } private readonly List<Mark> marks = new List<Mark>(); private Mesh ribbon; private MeshRenderer ribbonR; private Material pale; private Vector3 tip; private bool haveTip; private const float Stay = 0.13f; public int Arcs; public float Shoved;
        private readonly List<Vector3> rv = new List<Vector3>(); private readonly List<Color> rc = new List<Color>(); private readonly List<Vector2> ru = new List<Vector2>(); private readonly List<int> ri = new List<int>();
        private class Shove { public Transform T; public Spring X; public Vector3 D, At; public Quaternion Rot; public bool On; } private readonly List<Shove> shoves = new List<Shove>();

        /// <summary>武器离手最远的那个点，记在武器自己的坐标里。</summary>
        private void FindTip()
        {
            haveTip = false; if (blade == null) return; float best = 0.05f; foreach (var f in blade.GetComponentsInChildren<MeshFilter>()) { if (f.sharedMesh == null) continue; var b = f.sharedMesh.bounds; for (int i = 0; i < 8; i++) { var p = blade.transform.InverseTransformPoint(f.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)))); if (p.magnitude > best) { best = p.magnitude; tip = p; haveTip = true; } } }
        }
        private void Arc(bool swinging)
        {
            if (blade == null || !haveTip) { marks.Clear(); if (ribbonR != null) ribbonR.enabled = false; return; } var c = me.transform.position;
            if (swinging) { var w = blade.transform.TransformPoint(tip * 0.94f) - c; var g = blade.transform.TransformPoint(tip * Mathf.Lerp(0.5f, 0.42f, heavy)) - c; float a = Mathf.Atan2(w.x, w.z); if (marks.Count > 0) { float last = marks[marks.Count - 1].A; a = last + Mathf.DeltaAngle(last * Mathf.Rad2Deg, a * Mathf.Rad2Deg) * Mathf.Deg2Rad; } marks.Add(new Mark { A = a, R = new Vector2(w.x, w.z).magnitude, B = new Vector2(g.x, g.z).magnitude, Y = Mathf.Max(0.15f, w.y), T = Time.time }); }
            marks.RemoveAll(m => Time.time - m.T > Stay); if (marks.Count < 2) { if (ribbonR != null) ribbonR.enabled = false; return; }
            if (ribbonR == null)
            {
                ribbon = new Mesh { hideFlags = HideFlags.HideAndDontSave }; ribbon.MarkDynamic(); var o = new GameObject("arc"); o.transform.SetParent(transform, false); o.AddComponent<MeshFilter>().sharedMesh = ribbon; ribbonR = o.AddComponent<MeshRenderer>(); ribbonR.shadowCastingMode = ShadowCastingMode.Off; ribbonR.receiveShadows = false;
                pale = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3004 }; pale.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); pale.SetOverrideTag("RenderType", "Transparent"); pale.SetFloat("_Surface", 1); pale.SetFloat("_SrcBlend", 5); pale.SetFloat("_DstBlend", 10); pale.SetFloat("_ZWrite", 0); pale.SetFloat("_Cull", 0); pale.SetTexture("_BaseMap", Texture2D.whiteTexture); pale.SetColor("_BaseColor", Color.white); ribbonR.sharedMaterial = pale;
            }
            if (!ribbonR.enabled) Arcs++; ribbonR.enabled = true; ribbonR.transform.position = c; rv.Clear(); rc.Clear(); ru.Clear(); ri.Clear(); const int cut = 9;
            // 一帧能转过几十度，两次采样之间按角度补成圆弧
            for (int i = 0; i < marks.Count - 1; i++) for (int k = 0; k <= cut; k++)
            {
                if (k == cut && i < marks.Count - 2) continue; float u = k / (float)cut; Mark p = marks[i], q = marks[i + 1]; float a = Mathf.Lerp(p.A, q.A, u), r = Mathf.Lerp(p.R, q.R, u), b = Mathf.Lerp(p.B, q.B, u), y = Mathf.Lerp(p.Y, q.Y, u), age = (Time.time - Mathf.Lerp(p.T, q.T, u)) / Stay, x = (i + u) / (marks.Count - 1), fade = Mathf.Pow(Mathf.Clamp01(1 - age), 1.5f) * x * Mathf.Lerp(0.22f, 0.42f, heavy); var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); int n = rv.Count;
                rv.Add(d * Mathf.Lerp(r, b, 0.75f * (1 - x)) + Vector3.up * y); rv.Add(d * r + Vector3.up * y); rv[n] = d * Mathf.Lerp(b, r, 0.5f * (1 - x)) + Vector3.up * y; rc.Add(new Color(1, 1, 1, 0)); rc.Add(new Color(1, 1, 1, fade)); ru.Add(Vector2.zero); ru.Add(Vector2.one); if (n >= 2) ri.AddRange(new[] { n - 2, n - 1, n, n - 1, n + 1, n });
            }
            ribbon.Clear(); ribbon.SetVertices(rv); ribbon.SetColors(rc); ribbon.SetUVs(0, ru); ribbon.SetTriangles(ri, 0); ribbon.RecalculateBounds();
        }
        private void Push(Health h, Vector3 d)
        {
            var who = h.TryGetCharacter(); if (who == null || who.characterModel == null || who == me) return; var t = who.characterModel.transform; var s = shoves.FirstOrDefault(x => x.T == t); if (s == null) shoves.Add(s = new Shove { T = t, X = new Spring(0, 4.6f, 0.5f) }); s.D = d; s.X.V = Mathf.Lerp(6, 15, heavy);
        }
        private void PushPose(float dt)
        {
            Shoved = 0; for (int i = shoves.Count - 1; i >= 0; i--) { var s = shoves[i]; if (s.T == null || s.X.Still(0.004f)) { shoves.RemoveAt(i); continue; } s.X.Step(dt); s.At = s.T.localPosition; s.Rot = s.T.localRotation; s.On = true; float x = Mathf.Clamp(s.X.X, -0.12f, 0.45f); Shoved = Mathf.Max(Shoved, x); s.T.position += s.D * x; s.T.rotation = Quaternion.AngleAxis(x * 62, Vector3.Cross(Vector3.up, s.D)) * s.T.rotation; }
        }
        private void PushBack() { foreach (var s in shoves) if (s.On) { s.On = false; if (s.T != null) { s.T.localPosition = s.At; s.T.localRotation = s.Rot; } } }
        private void DropArc() { if (ribbon != null) Destroy(ribbon); if (pale != null) Destroy(pale); }
    }
}
