using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>把远层里不会动的零件焊成几大块。俯视里看不清单个零件，可每个零件都要单独画一遍、投一次影，几十个加起来就慢了。
    /// 只留弹匣和枪机单独一块，它们要动；其余零件的空节点留着，按名字找零件的代码照样能用。</summary>
    internal static class Weld
    {
        /// <summary>测试对比用：关掉就按原来的一件一件画。</summary>
        internal static bool Off { get; set; }
        private static readonly string[] moving = { "~mag", "~bolt" };

        /// <summary>root 是「~far」节点。shadows：哪些材质投影，空就按原来的。焊出来的网格放进 trash，跟着枪一起删。</summary>
        public static void Far(Transform root, List<Object> trash)
        {
            if (Off || root == null) return; var keep = root.Cast<Transform>().Where(t => moving.Contains(t.name)).ToArray(); Join(root, root.GetComponentsInChildren<MeshRenderer>(true).Where(r => !keep.Any(k => r.transform == k || r.transform.IsChildOf(k))), trash); foreach (var k in keep) Join(k, k.GetComponentsInChildren<MeshRenderer>(true), trash);
        }
        private static void Join(Transform to, IEnumerable<MeshRenderer> from, List<Object> trash)
        {
            var all = from.Where(r => r.GetComponent<Gloss>() == null /* 高光每帧要改自己的网格，不能焊 */ && r.GetComponent<MeshFilter>() is MeshFilter f && f.sharedMesh != null && f.sharedMesh.isReadable).ToArray(); if (all.Length < 2) return; var bins = new Dictionary<(Material, Transform), List<(MeshRenderer r, int sub)>>();
            foreach (var r in all) { var mesh = r.GetComponent<MeshFilter>().sharedMesh; var ms = r.sharedMaterials; for (int i = 0; i < mesh.subMeshCount && i < ms.Length; i++) { var k = (ms[i], r.probeAnchor); if (!bins.TryGetValue(k, out var l)) bins[k] = l = new List<(MeshRenderer, int)>(); l.Add((r, i)); } }
            var back = to.worldToLocalMatrix; int n = 0; foreach (var b in bins)
            {
                var parts = b.Value.Select(x => new CombineInstance { mesh = x.r.GetComponent<MeshFilter>().sharedMesh, subMeshIndex = x.sub, transform = back * x.r.transform.localToWorldMatrix }).ToArray(); var m = new Mesh { name = "weld", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 }; m.CombineMeshes(parts, true, true); trash.Add(m); var like = b.Value[0].r;
                var o = new GameObject("~body" + n++) { layer = like.gameObject.layer }; o.transform.SetParent(to, false); o.AddComponent<MeshFilter>().sharedMesh = m; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = b.Key.Item1; r.probeAnchor = b.Key.Item2; r.reflectionProbeUsage = like.reflectionProbeUsage; r.lightProbeUsage = like.lightProbeUsage; r.renderingLayerMask = like.renderingLayerMask; r.shadowCastingMode = b.Value.Any(x => x.r.shadowCastingMode == ShadowCastingMode.On) ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            foreach (var r in all) { var f = r.GetComponent<MeshFilter>(); Object.DestroyImmediate(r); Object.DestroyImmediate(f); }
        }
    }
}
