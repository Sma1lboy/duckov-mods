using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Guns
{
    /// <summary>
    /// 枪模没给某个槽留挂点，或者留错了位置时，补一个。原版按槽名找同名挂点，找不到配件就不显示。
    /// 只改这一份枪，不改原型。已有的挂点从不挪动：名叫 Muzzle 的那个还是子弹出膛的位置，挪了弹道就变了；这里另建一个，只给配件模型用。
    /// </summary>
    internal static class Mounts
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo sockets = typeof(ItemGraphicInfo).GetField("sockets", Any), built = typeof(ItemGraphicInfo).GetField("dicBuilt", Any);

        /// <summary>坐标是枪根的局部坐标，朝向是欧拉角。返回有没有改动；改完一批后要调一次 Refresh。补过的再补不会重复；换了外形、位置不一样时跟着改。</summary>
        public static bool Put(ItemGraphicInfo gun, string slot, Vector3 at, Vector3 turn, IList<string> hide = null, IList<string> show = null)
        {
            if (gun == null || string.IsNullOrEmpty(slot) || !(sockets?.GetValue(gun) is List<ItemGraphicInfo.ItemGraphicSocket> all)) return false; string mine = "~mounts"; var home = gun.transform.Find(mine);
            var old = home != null ? home.Find(slot) : null; if (old != null) { var q = Quaternion.Euler(turn); if ((old.localPosition - at).sqrMagnitude < 1e-8f && Quaternion.Angle(old.localRotation, q) < 0.1f) return false; old.localPosition = at; old.localRotation = q; return false; /* 配件就挂在它下面，会一起动，不用重挂 */ } if (home == null) { home = new GameObject(mine).transform; home.SetParent(gun.transform, false); }
            var p = new GameObject(slot).transform; p.SetParent(home, false); p.localPosition = at; p.localRotation = Quaternion.Euler(turn); int i = all.FindIndex(s => s.socketPoint != null && s.socketPoint.name == slot); var was = i >= 0 ? all[i] : default;
            was.socketPoint = p; if (hide != null) was.hideIfPluged = Group(gun, home, "HideIf_" + slot, hide) ?? was.hideIfPluged; if (show != null) was.showIfPluged = Group(gun, home, "ShowIf_" + slot, show) ?? was.showIfPluged; if (i >= 0) all[i] = was; else all.Add(was); built?.SetValue(gun, false); return true;
        }
        /// <summary>
        /// 枪模里有叫 Sockets 的节点、下面按槽名放好了点，但没登记进挂点表的，登记上。原版编辑器也是按这个名字认的。
        /// 工坊的 M200（3808422393）就是这样，作者只在枪拿到手里时才登记。返回有没有改动。
        /// </summary>
        public static bool Adopt(ItemGraphicInfo gun, IEnumerable<string> slots)
        {
            var from = gun != null ? gun.transform.Find("Sockets") : null; if (from == null || !(sockets?.GetValue(gun) is List<ItemGraphicInfo.ItemGraphicSocket> all) || BuiltIn(gun.transform)) return false; bool any = false;
            foreach (var k in slots.Distinct()) { var p = string.IsNullOrEmpty(k) || k.Contains("/") ? null : from.Find(k); if (!Placed(p) || all.Any(s => s.socketPoint != null && s.socketPoint.name == k)) continue; var hide = gun.FindDeepChild(gun.transform, "HideIf_" + k); var show = gun.FindDeepChild(gun.transform, "ShowIf_" + k); all.Add(new ItemGraphicInfo.ItemGraphicSocket { socketPoint = p, hideIfPluged = hide != null ? hide.gameObject : null, showIfPluged = show != null ? show.gameObject : null }); any = true; }
            if (any) built?.SetValue(gun, false); return any;
        }
        /// <summary>作者真放好的点。枪模里没有 Muzzle、Tec 时，原版造枪会各补一个空的放在原点，那种不算。</summary>
        public static bool Placed(Transform p) => p != null && p.localPosition != Vector3.zero;
        /// <summary>配件已经做在枪身里、由作者自己的脚本切换的枪，作者故意不登记挂点，补了会叠出两个瞄具。工坊的 MK47（3822257632）是这样，节点叫 mk47_opt_rd_…、mk47_opt_scope_…。</summary>
        // ponytail: 这是给规范里还没写「自带」的同类枪兜底的，靠节点名里的 _opt_ 认，换个命名就认不出，那时在规范里写「自带」
        private static bool BuiltIn(Transform gun) => gun.GetComponentsInChildren<Transform>(true).Any(t => t.name.Contains("_opt_"));

        /// <summary>按新的挂点把配件模型重新挂一遍。</summary>
        public static void Refresh(ItemGraphicInfo gun) { if (gun != null && gun.ItemRefrence != null) gun.Setup(gun.ItemRefrence); }
        /// <summary>游戏里每个槽只能指定一个要藏的物体，有好几个就收进一个空物体里。</summary>
        private static GameObject Group(ItemGraphicInfo gun, Transform home, string name, IList<string> names)
        {
            var found = gun.GetComponentsInChildren<Transform>(true).Where(t => t != gun.transform && names.Contains(t.name)).ToList(); if (found.Count == 0) return null; if (found.Count == 1) return found[0].gameObject;
            var g = new GameObject(name).transform; g.SetParent(home, false); foreach (var t in found) t.SetParent(g, true); return g.gameObject;
        }
    }
}
