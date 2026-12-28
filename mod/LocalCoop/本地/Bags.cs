using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.UI;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using UnityEngine;

namespace LocalCoop
{
    /// <summary>物品的拿、放、穿、丢。每一步都保证物品不会悬空丢失。</summary>
    internal static class Bags
    {
        /// <summary>背包变小时，放不下的掉在脚边；穿上装着东西的背包时，里面的东西铺回身上。</summary>
        public static void Fit(CharacterMainControl c)
        {
            var inv = c.CharacterItem != null ? c.CharacterItem.Inventory : null; if (inv == null || inv.Loading) return; int want = Mathf.RoundToInt(c.InventoryCapacity); if (PackGrid.Wait(inv, want)) return;
            if (GridShim.Is(inv)) { want = Mathf.RoundToInt(c.InventoryCapacity); if (want != GridShim.Cells(inv)) inv.SetCapacity(want); } // 变小时放不下的进溢出行，和玩家 1 一样
            else if (inv.Capacity != want)
            {
                bool shrink = want < inv.Capacity; var spill = new List<Item>(); if (shrink) for (int i = want; i < inv.Content.Count; i++) if (inv.Content[i] != null) spill.Add(inv.Content[i]);
                foreach (var s in spill) s.Detach(); inv.SetCapacity(want); foreach (var s in spill) if (!inv.AddAndMerge(s)) s.Drop(c.transform.position, true, Vector3.forward, 360f);
            }
            var pack = c.BackpackSlot()?.Content; if (pack == null || pack.Inventory == null || pack.Inventory.GetItemCount() == 0) return;
            foreach (var x in pack.Inventory.Where(i => i != null).ToList()) { x.Inspected = true; Put(x, inv); }
        }

        /// <summary>放进某个格子栏，放不下就原地不动。</summary>
        public static bool Put(Item x, Inventory to)
        {
            if (x == null || to == null || x.InInventory == to || to.Loading) return false; if (x.Sticky && !to.AcceptSticky || Kit.Is(x) && !Kit.OwnBag(to)) return false;
            bool merges = x.Stackable && to.Any(i => i != null && i.TypeID == x.TypeID && i.StackCount < i.MaxStackCount); if (!GridShim.CanFit(to, x) && !merges) return false; return to.AddAndMerge(x);
        }

        /// <summary>
        /// 从箱子或地上拿。几个人可能同时伸手，所以只认「现在还在 from 里」：先到的拿走，后到的什么都不动，只得到提示。
        /// </summary>
        public static bool Take(Player p, Item x, Inventory from)
        {
            if (x == null || x.IsBeingDestroyed || from != null && x.InInventory != from) { Hud.Say(p, Ui.L("被别人先拿走了", "Someone took it first")); return false; } return Take(p, x);
        }
        public static bool Take(Player p, Item x)
        {
            if (x == null || x.IsBeingDestroyed) return false;
            var c = p.Duck; if (x.Sticky && !p.IsMain) { Hud.Say(p, Ui.L("任务物品要由玩家 1 拿", "Quest items are for P1")); return false; }
            if (Fits(c, x)) { using (Scope.As(p)) if (c.CharacterItem.TryPlug(x, true)) { AfterPlug(p, x); return true; } }
            if (Put(x, c.CharacterItem.Inventory)) { Sound(x, c); return true; } Hud.Say(p, Ui.L("背包满了", "Bag is full")); return false;
        }
        /// <summary>对应的装备栏空着。</summary>
        private static bool Fits(CharacterMainControl c, Item x) => c.CharacterItem.Slots.Any(s => s != null && s.Content == null && s.CanPlug(x));

        /// <summary>主要操作：能用就用，能穿就穿，配件装到枪上，投掷物拿到手里。返回真表示要关掉面板。</summary>
        public static bool Use(Player p, Item x)
        {
            var c = p.Duck; if (x == null) return false;
            using (Scope.As(p))
            {
                bool mine = x.GetRoot() == c.CharacterItem;
                if (x.UsageUtilities != null && x.UsageUtilities.IsUsable(x, c)) { if (!mine && !Take(p, x)) return false; c.UseItem(x); return true; }
                if (x.GetBool("IsSkill")) { if (!mine && !Take(p, x)) return false; c.ChangeHoldItem(x); return true; }
                if (x.Sticky && !p.IsMain) return false;
                if (c.CharacterItem.Slots.Any(s => s != null && s.CanPlug(x)))
                {
                    if (x.PluggedIntoSlot != null) return false; var bag = c.CharacterItem.Inventory; bool empty = Fits(c, x);
                    // 换下来的是基础装备时只能回自己包里
                    bool kit = !empty && c.CharacterItem.Slots.Any(s => s != null && s.CanPlug(x) && Kit.Is(s.Content)); if (kit && x.InInventory != bag && !GridShim.CanFit(bag, c.CharacterItem.Slots.First(s => s != null && s.CanPlug(x) && Kit.Is(s.Content)).Content)) { Hud.Say(p, Ui.L("背包满了", "Bag is full")); return false; }
                    if (c.CharacterItem.TryPlug(x, false, kit ? bag : x.InInventory)) { AfterPlug(p, x); return false; }
                    if (!empty && GridShim.Is(kit ? bag : x.InInventory)) { Hud.Say(p, Ui.L("换下来的没地方放", "No room for the replaced item")); return false; }
                }
                foreach (var s in new[] { c.PrimWeaponSlot(), c.SecWeaponSlot(), c.MeleeWeaponSlot() }) { var w = s?.Content; if (w != null && w != x && w.Slots != null && w.Slots.Any(k => k != null && k.Content == null && k.CanPlug(x)) && w.TryPlug(x, true)) { Sound(x, c); Hud.Say(p, x.DisplayName + " → " + w.DisplayName); return false; } }
            }
            Hud.Say(p, Ui.L("这个现在用不了", "Can't use this now")); return false;
        }
        private static void AfterPlug(Player p, Item x) { Sound(x, p.Duck); if (p.Duck.CurrentHoldItemAgent == null && x.Tags.Contains("Weapon")) p.Duck.ChangeHoldItem(x); }

        public static void Drop(Player p, Item x)
        {
            if (x == null) return; if (!x.CanDrop) { Hud.Say(p, Ui.L("这个不能丢", "Can't drop this")); return; }
            using (Scope.As(p)) x.Drop(p.Duck, true);
        }
        public static void Sound(Item x, CharacterMainControl c) { if (x != null) AudioManager.Post("SFX/Item/put_" + x.SoundKey, c.gameObject); }
    }
}
