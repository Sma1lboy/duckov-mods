using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.UI;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using ItemStatsSystem.Items;
using UnityEngine;

namespace Gunsmith
{
    /// <summary>枪的替身：照真枪另造一把，不在任何背包里。预览和算数都在它身上做，真枪不动。用完必须 Dispose。</summary>
    internal sealed class Ghost : IDisposable
    {
        public Item Gun; private bool dead;
        /// <summary>照抄一件物品，连同里面装的东西和其他模组写在上面的数据。</summary>
        public static async UniTask<Item> Copy(Item real) { var i = await ItemTreeData.InstantiateAsync(ItemTreeData.FromItem(real)); if (i != null) Hide(i); return i; }
        public static Item Fresh(int type) { var i = ItemAssetsCollection.InstantiateSync(type); if (i != null) { Hide(i); i.Inspected = true; } return i; }
        private static void Hide(Item i) { i.gameObject.name = "Gunsmith_" + i.gameObject.name; }
        public static async UniTask<Ghost> Of(Item real) { var g = new Ghost { Gun = await Copy(real) }; return g.Gun == null ? null : g; }

        // ---- 槽：用「父槽/子槽」这样的路径指代，配件自己带的槽也算 ----
        public static IEnumerable<(string path, Slot slot)> Slots(Item root, string at = "", int deep = 0)
        {
            if (root == null || root.Slots == null || deep > 4) yield break;
            foreach (var s in root.Slots) { if (s == null) continue; string p = at + s.Key; yield return (p, s); if (s.Content != null) foreach (var x in Slots(s.Content, p + "/", deep + 1)) yield return x; }
        }
        public static Slot Find(Item root, string path) { Slot s = null; foreach (var k in path.Split('/')) { var on = s == null ? root : s.Content; if (on == null || on.Slots == null) return null; s = on.Slots.GetSlot(k); if (s == null) return null; } return s; }

        /// <summary>换上一件替身配件，返回换下来的。part 为空就是拆下。</summary>
        public bool Put(string path, Item part, out Item off) { off = null; var s = Find(Gun, path); if (s == null) return false; if (part == null) { off = s.Unplug(); return true; } return s.Plug(part, out off); }

        // ---- 数值 ----
        public static Func<string, float> Reader(Item gun) { var kept = new Dictionary<string, float>(); foreach (var s in gun.Stats) kept[s.Key] = s.Value; kept["Weight"] = gun.RecalculateTotalWeight(); return k => kept.TryGetValue(k, out var v) ? v : 0; }
        /// <summary>主要几项以外、游戏自己愿意显示的属性。</summary>
        public static List<Trait> Others(Item gun)
        {
            var all = new List<Trait>(); foreach (var s in gun.Stats) { if (!s.Display || Reading.Used.Contains(s.Key)) continue; var info = StatInfoDatabase.Get(s.Key); if (info.polarity == Polarity.Neutral) continue; string key = s.Key, name = s.DisplayName; Reading.Known.TryGetValue(key, out var w); all.Add(new Trait { Key = key, Zh = w?.Zh ?? name, En = w?.En ?? name, ShortZh = w?.ShortZh, ShortEn = w?.ShortEn, WhoZh = w?.WhoZh, WhoEn = w?.WhoEn, GoodZh = w?.GoodZh, GoodEn = w?.GoodEn, BadZh = w?.BadZh, BadEn = w?.BadEn, Format = info.DisplayFormat, Less = info.polarity == Polarity.Negative, Weight = w?.Weight ?? 0.6f, Read = g => g(key) }); }
            return all;
        }
        public void Dispose() { if (dead) return; dead = true; if (Gun != null) { Gun.AgentUtilities.ReleaseActiveAgent(); Gun.DestroyTree(); } }
    }

    /// <summary>动真东西的只有这里。每次都一口气做完，中间不等任何动画；做不成就保持原样。</summary>
    internal static class Fit
    {
        /// <summary>把背包或仓库里的一件装到枪上。换下来的旧件放回新件腾出的格子。</summary>
        public static bool Install(Item gun, string path, Item part, out string why)
        {
            why = ""; var slot = Ghost.Find(gun, path); if (gun == null || gun.IsBeingDestroyed || slot == null) { why = "gone"; return false; } var from = part != null && !part.IsBeingDestroyed ? part.InInventory : null; if (from == null) { why = "gone"; return false; }
            if (!slot.CanPlug(part)) { why = "unfit"; return false; } if (part.Stackable && part.StackCount > 1) { why = "stack"; return false; } int cell = from.GetIndex(part); if (from.IsIndexLocked(cell)) from.UnlockIndex(cell);
            if (!slot.Plug(part, out var old)) { why = "unfit"; return false; } if (old != null && !from.AddAt(old, cell)) Store(old, from); return true;
        }
        /// <summary>拆下来。先放进给定的背包，满了去仓库，再满进收件箱。</summary>
        public static bool Remove(Item gun, string path, Inventory to)
        { var slot = Ghost.Find(gun, path); if (gun == null || slot == null || slot.Content == null) return false; Store(slot.Unplug(), to); return true; }
        private static void Store(Item i, Inventory to) { if (to != null && to != PlayerStorage.Inventory && to.AddItem(i)) return; ItemUtilities.SendToPlayerStorage(i); }
    }
}
