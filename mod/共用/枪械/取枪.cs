using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Guns
{
    internal struct Got<T> { public T Value; public From From; public bool Has => From != From.None; }
    internal class Hand { public Vector3 At; public Vector3? Turn; }
    /// <summary>Kind 是 机瞄、导轨、镜、无 之一。镜的 Radius 是目镜半径，没写是 0。</summary>
    internal class Aim { public string Kind; public Vector3 Rear, Front; public float Radius; }
    internal class SlotFix { public Vector3 At, Turn; public string[] Hide, Show; }
    /// <summary>对应 json 的 槽、节点、装着、名字含、消音。没写的是 null。</summary>
    internal class Swap { public string Slot, Node; public int[] Worn; public string[] Names; public bool? Silent; }
    internal class Lens { public Vector3 Center, Turn; public float Radius; }
    internal class Fit
    {
        public string Form, GunType; public Got<Hand> Right, Left; public Got<Vector3> Muzzle; public Got<Aim> Aim;
        public Vector3 Turn; public float Scale = 1; public Dictionary<string, SlotFix> Slots = new Dictionary<string, SlotFix>(); public string[] BuiltIn = new string[0];
    }

    /// <summary>游戏这一侧：给一把枪，返回规范里它现在这个外形的数据。说明见同目录 README.md。</summary>
    internal static partial class GunFit
    {
        private static bool loaded; private static readonly Fit none = new Fit(); private static readonly Swap[] noSwaps = new Swap[0];
        private static readonly List<Renderer> seen = new List<Renderer>(); private static readonly Dictionary<int, (int stamp, Fit fit)> cache = new Dictionary<int, (int, Fit)>();
        private static readonly Dictionary<int, Swap[]> swaps = new Dictionary<int, Swap[]>();

        private static void Load()
        {
            if (loaded) return; loaded = true; var a = typeof(GunFit).Assembly;
            foreach (var n in a.GetManifestResourceNames())
            {
                bool gun = n.StartsWith("guns."), sight = n.StartsWith("sights."); if (!gun && !sight) continue;
                using (var r = new StreamReader(a.GetManifestResourceStream(n))) { string json = r.ReadToEnd(); foreach (var bad in gun ? Spec.AddGun(json) : Spec.AddSight(json)) Debug.LogWarning("[枪械规范] " + n + " 没用上：" + bad); }
            }
        }

        private static Vector3 V(float[] p) => new Vector3(p[0], p[1], p[2]);
        private static float[] F(Vector3 v) => new[] { v.x, v.y, v.z };

        /// <summary>显示着的渲染件算一个指纹。换皮、装拆配件、切瞄具都会让它变。不分配内存。</summary>
        /// <summary>挂在枪根下面、但不算枪外形的东西：第一人称的手、命中标记。它们时有时无，算进指纹会让整把枪反复重读。</summary>
        internal static bool Extra(string name) => name.StartsWith("FirstPerson_") || name.StartsWith("FPC_") || name.Contains("HitMarker");
        private static int Stamp(GameObject gun) { gun.GetComponentsInChildren(false, seen); int h = 17, n = 0; foreach (var r in seen) if (r.enabled && !Extra(r.name)) { n++; h = unchecked(h * 31 + r.GetInstanceID()); } return unchecked(h * 31 + n); }
        private static HashSet<string> Shown(GameObject gun) { gun.GetComponentsInChildren(false, seen); var s = new HashSet<string>(); foreach (var r in seen) if (r.enabled && !Extra(r.name)) s.Add(r.name); return s; }

        /// <summary>手里或台上的一把枪，当前外形。没数据也不抛异常；显示的东西没变就直接返回上次的结果。</summary>
        public static Fit Of(ItemAgent_Gun gun)
        {
            if (gun == null) return none; int id = gun.GetInstanceID(), stamp = Stamp(gun.gameObject); if (cache.TryGetValue(id, out var c) && c.stamp == stamp) return c.fit;
            Fit fit; try { fit = Build(gun); } catch (Exception e) { Debug.LogWarning("[枪械规范] " + gun.name + " 没取到：" + e.Message); fit = none; }
            if (cache.Count > 64) cache.Clear(); cache[id] = (stamp, fit); return fit;
        }

        private static Fit Build(ItemAgent_Gun gun)
        {
            Load(); var item = gun.Item; int type = item != null ? item.TypeID : 0; var form = Spec.Pick(type, Shown(gun.gameObject)); var fit = new Fit { Form = form?.Name };
            fit.GunType = form?.GunType; if (fit.GunType == null && item != null) foreach (var t in item.Tags) if (t != null && t.name.StartsWith("GunType_")) { fit.GunType = t.name; break; }
            if (form != null)
            {
                if (form.Turn != null) fit.Turn = V(form.Turn); fit.Scale = form.Scale; fit.BuiltIn = form.BuiltIn ?? fit.BuiltIn; fit.Slots = Fixes(form);
                if (form.Muzzle != null) fit.Muzzle = new Got<Vector3> { Value = V(form.Muzzle), From = From.Written };
                if (form.Aim != null) fit.Aim = new Got<Aim> { Value = new Aim { Kind = form.Aim.Kind, Rear = form.Aim.Rear != null ? V(form.Aim.Rear) : default, Front = form.Aim.Front != null ? V(form.Aim.Front) : default, Radius = form.Aim.Radius }, From = From.Written };
                if (form.Right != null) fit.Right = Written(form.Right); if (form.Left != null) fit.Left = Written(form.Left);
            }
            // 枪口没写就用游戏的 Muzzle 挂点，只读不挪
            if (!fit.Muzzle.Has) { Transform m = null; try { m = gun.muzzle; } catch { } if (m != null) fit.Muzzle = new Got<Vector3> { Value = gun.transform.InverseTransformPoint(m.position), From = From.Guessed }; }
            Fill(gun, fit);
            // 手还没有：借同枪型里写过的一把。瞄准线和槽位不借
            if ((!fit.Right.Has || !fit.Left.Has) && fit.Muzzle.Has)
            {
                var lender = Spec.Lender(fit.GunType, type); float[] mine = F(fit.Muzzle.Value);
                if (lender != null) { if (!fit.Right.Has) fit.Right = Lent(lender.Right, lender, mine); if (!fit.Left.Has) fit.Left = Lent(lender.Left, lender, mine); }
            }
            return fit;
        }
        /// <summary>规范里没写的，从模型上量。量不准的不填。</summary>
        private static void Fill(ItemAgent_Gun gun, Fit fit)
        {
            if (fit.Right.Has && fit.Left.Has && fit.Aim.Has || !fit.Muzzle.Has) return; var tris = Tris(gun); if (tris == null) return; var g = Guess.Of(tris, F(fit.Muzzle.Value));
            if (!fit.Right.Has && g.Right != null) fit.Right = new Got<Hand> { Value = new Hand { At = V(g.Right) }, From = From.Guessed };
            if (!fit.Left.Has && g.Left != null) fit.Left = new Got<Hand> { Value = new Hand { At = V(g.Left) }, From = From.Guessed };
            if (!fit.Aim.Has && g.AimKind != null) fit.Aim = new Got<Aim> { Value = new Aim { Kind = g.AimKind, Rear = V(g.Rear), Front = V(g.Front) }, From = From.Guessed };
        }
        /// <summary>这把枪显示着的网格，换到枪根坐标。装着的配件和激光的小球不算。有一块读不到就整把不猜：缺一块猜出来的是错的。</summary>
        private static float[] Tris(ItemAgent_Gun gun)
        {
            // ponytail: 只看 MeshFilter。带骨骼的枪（SkinnedMeshRenderer）猜不了，碰到再加
            var root = gun.transform; var item = gun.Item; var o = new List<float>();
            foreach (var mf in gun.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = mf.GetComponent<Renderer>(); if (r == null || !r.enabled || mf.sharedMesh == null || Extra(mf.name)) continue;   // 第一人称的手也挂在枪根下面
                var owner = mf.GetComponentInParent<ItemGraphicInfo>(); if (owner != null && item != null && owner.ItemRefrence != null && owner.ItemRefrence != item) continue;
                var m = SkinShop.MeshRead.Of(mf.sharedMesh); if (m == null || m.P == null || m.T == null) return null;
                var to = root.worldToLocalMatrix * mf.transform.localToWorldMatrix; foreach (int i in m.T) { var p = to.MultiplyPoint3x4(m.P[i]); o.Add(p.x); o.Add(p.y); o.Add(p.z); }
            }
            return o.Count >= 450 ? o.ToArray() : null;
        }
        private static Got<Hand> Written(HandSheet h) => new Got<Hand> { Value = new Hand { At = V(h.At), Turn = h.Turn != null ? V(h.Turn) : (Vector3?)null }, From = From.Written };
        private static Got<Hand> Lent(HandSheet h, FormSheet lender, float[] mine) => new Got<Hand> { Value = new Hand { At = V(Spec.Lend(h.At, lender.Muzzle, mine)), Turn = h.Turn != null ? V(h.Turn) : (Vector3?)null }, From = From.Borrowed };
        private static Dictionary<string, SlotFix> Fixes(FormSheet f)
        {
            var d = new Dictionary<string, SlotFix>(); if (f?.Slots != null) foreach (var s in f.Slots) d[s.Key] = new SlotFix { At = V(s.Value.At), Turn = s.Value.Turn != null ? V(s.Value.Turn) : Vector3.zero, Hide = s.Value.Hide ?? new string[0], Show = s.Value.Show ?? new string[0] };
            return d;
        }

        /// <summary>只要槽位修正的用这个：不读网格、不猜。没有返回空表。</summary>
        public static IReadOnlyDictionary<string, SlotFix> Slots(GameObject gun, int typeId) { Load(); return Fixes(gun != null ? Spec.Pick(typeId, Shown(gun)) : null); }
        /// <summary>配件做在枪身里的槽。这些槽不补挂点、不挂配件模型。</summary>
        public static string[] BuiltIn(GameObject gun, int typeId) { Load(); return (gun != null ? Spec.Pick(typeId, Shown(gun))?.BuiltIn : null) ?? none.BuiltIn; }
        /// <summary>台上用：枪身里的几套配件该显示哪一套。没有返回空表。</summary>
        public static IReadOnlyList<Swap> Swaps(int typeId)
        {
            Load(); if (swaps.TryGetValue(typeId, out var s)) return s; var raw = Spec.Swaps(typeId);
            return swaps[typeId] = raw == null ? noSwaps : raw.Select(w => new Swap { Slot = w.Slot, Node = w.Node, Worn = w.Fitted, Names = w.NameHas, Silent = w.Silenced }).ToArray();
        }
        public static Lens LensOf(int sightTypeId) { Load(); var l = Spec.Lens(sightTypeId); return l == null ? null : new Lens { Center = V(l.Center), Turn = l.Turn != null ? V(l.Turn) : Vector3.zero, Radius = l.Radius }; }
    }
}
