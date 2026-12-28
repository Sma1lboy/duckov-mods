using System;
using System.Linq;
using ItemStatsSystem;
using UnityEngine;

namespace Gunsmith
{
    /// <summary>按枪械规范给一把枪补挂点，台上的和手里的都走这里。规范里没写这把枪就什么都不做。</summary>
    internal static class Mend
    {
        private static ItemAgent held; private static float again;
        public static void Do(ItemAgent agent, int type)
        {
            try
            {
                var g = agent != null ? agent.GetComponent<ItemGraphicInfo>() : null; if (g == null) return; bool any = false;
                foreach (var kv in Guns.GunFit.Slots(agent.gameObject, type)) any |= Guns.Mounts.Put(g, kv.Key, kv.Value.At, kv.Value.Turn, kv.Value.Hide, kv.Value.Show); if (any) Guns.Mounts.Refresh(g);
            }
            catch (Exception e) { Debug.LogWarning($"[Gunsmith] {type} 的挂点没补上: {e.Message}"); }
        }
        /// <summary>台上的枪：先认枪模里现成的点，再按规范修正。手里的枪不认，那是作者自己的事。</summary>
        public static void Table(ItemAgent agent, Item gun)
        {
            Swap(agent, gun); /* 先切好自带的瞄具，外形是按显示着的节点认的 */
            try { var g = agent != null ? agent.GetComponent<ItemGraphicInfo>() : null; if (g != null && gun.Slots != null && Guns.Mounts.Adopt(g, gun.Slots.Where(s => s != null).Select(s => s.Key).Except(BuiltIn(agent, gun.TypeID)))) Guns.Mounts.Refresh(g); } catch (Exception e) { Debug.LogWarning($"[Gunsmith] {gun.TypeID} 的挂点没认全: {e.Message}"); }
            Do(agent, gun.TypeID);
        }
        private static string[] BuiltIn(ItemAgent agent, int type)
        {
            return Guns.GunFit.BuiltIn(agent.gameObject, type) ?? new string[0];
        }
        /// <summary>瞄具、消音器做在枪身里的枪，作者只在拿到手里时切换，台上由我们按规范里的「换件」切。返回有没有变。</summary>
        public static bool Swap(ItemAgent agent, Item gun)
        {
            bool any = false;
            try
            {
                var all = Guns.GunFit.Swaps(gun.TypeID); if (agent == null || all == null || all.Count == 0) return false; var nodes = agent.GetComponentsInChildren<Transform>(true);
                foreach (var g in all.GroupBy(s => s.Slot))
                {
                    var part = gun.Slots?.GetSlot(g.Key)?.Content; var pick = g.FirstOrDefault(s => Fits(s, part, agent as ItemAgent_Gun)); // 同一个槽第一条对上的显示，其余藏起来
                    foreach (var t in nodes) { if (t == agent.transform || !g.Any(s => Named(t.name, s.Node))) continue; bool on = pick != null && Named(t.name, pick.Node); if (t.gameObject.activeSelf != on) { t.gameObject.SetActive(on); any = true; } }
                }
            }
            catch (Exception e) { Debug.LogWarning($"[Gunsmith] {gun.TypeID} 自带的配件没切换: {e.Message}"); }
            return any;
        }
        private static bool Fits(Guns.Swap s, Item part, ItemAgent_Gun gun)
        {
            if (s.Worn != null && s.Worn.Length > 0 && (part == null || !s.Worn.Contains(part.TypeID))) return false;
            if (s.Names != null && s.Names.Length > 0) { if (part == null) return false; string n = part.name + " | " + part.DisplayName; if (!s.Names.Any(k => n.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)) return false; }
            return s.Silent == null || gun != null && gun.Silenced == s.Silent;
        }
        /// <summary>节点名，两头可以带 *。</summary>
        private static bool Named(string name, string want)
        {
            bool a = want.StartsWith("*"), b = want.EndsWith("*"); var k = want.Trim('*'); return a && b ? name.Contains(k) : a ? name.EndsWith(k, StringComparison.Ordinal) : b ? name.StartsWith(k, StringComparison.Ordinal) : name == k;
        }
        /// <summary>主角手里的枪。换枪时补一次；皮肤过一会儿才穿好，外形可能变，两秒后再查一次。</summary>
        // ponytail: 只管主角。分屏的二到四号、联机队友手里的枪不补，要补就让合作模组把人交过来
        public static void Hand()
        {
            if (!LevelManager.LevelInited) return; var who = CharacterMainControl.Main; var now = who != null ? who.CurrentHoldItemAgent : null; bool fresh = !ReferenceEquals(now, held); if (!fresh && (again == 0 || Time.unscaledTime < again)) return;
            held = now; again = fresh ? Time.unscaledTime + 2 : 0; if (now is ItemAgent_Gun && now.Item != null) Do(now, now.Item.TypeID);
        }
    }
}
