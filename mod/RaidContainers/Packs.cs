using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using ItemStatsSystem;
using SodaCraft.Localizations;
using UnityEngine;

namespace RaidContainers
{
    /// <summary>
    /// 背包内容。身上的格子分两段：前面是口袋，后面是背包提供的。
    /// 脱下背包时后半段跟着背包走；装着东西的背包不能再放进身上或安全箱。
    /// 物品存进背包物品自带的 Inventory，用的是游戏原生存档结构。
    /// </summary>
    internal static class Packs
    {
        private static Item last, off;      // 上一帧穿着的背包；刚脱下的背包
        private static float offAt;         // 格子数比脱下动作晚一两帧才变，所以要记一会儿
        private static int holdUntil = -1;  // 把背包穿回去之后，等格子数恢复

        public static void Reset() { last = off = null; }
        public static bool IsPack(Item i) => i != null && i.Tags.Contains("Backpack");
        public static int Count(Item i) => i != null && i.Inventory != null ? i.Inventory.GetItemCount() : 0;

        private static bool Ready(CharacterMainControl me, out Inventory inv)
        {
            inv = null; if (LevelManager.Instance == null || LevelManager.Instance.MainCharacter != me || me.CharacterItem == null) return false;
            inv = me.CharacterItem.Inventory; return inv != null && !inv.Loading && !me.Health.IsDead;
        }

        /// <returns>false 表示这一帧先别改格子数。</returns>
        public static bool BeforeResize(CharacterMainControl me)
        {
            if (LevelManager.Instance == null || LevelManager.Instance.MainCharacter != me) return true; // 敌人也会走到这里
            if (!Ready(me, out var inv)) { last = off = null; return true; }
            var slot = me.BackpackSlot(); var worn = slot?.Content;
            if (last != worn) { if (last != null) { off = last; offAt = Time.unscaledTime; } last = worn; }
            if (off == worn || Time.unscaledTime - offAt > 1f) off = null;
            int size = Mathf.RoundToInt(me.InventoryCapacity); if (size >= inv.Capacity) return true;
            if (Time.frameCount <= holdUntil) return false;
            var old = off; if (old == null) return true;

            bool grid = GridShim.Is(inv); var spill = new List<Item>(); for (int i = grid ? 0 : size; i < inv.Capacity; i++) { var x = inv.GetItemAt(i); if (x != null && x != old && !x.Sticky && Last(inv, x, i) >= size) spill.Add(x); }
            if (spill.Count == 0) return true;

            bool ontoSelf = old.InInventory == inv || (PetProxy.PetInventory != null && old.InInventory == PetProxy.PetInventory);
            if (ontoSelf)
            {
                int free = 0; for (int i = 0; i < size; i++) if (inv.GetItemAt(i) == null) free++;
                int need = spill.Count + (old.InInventory == inv && inv.GetIndex(old) >= size ? 1 : 0);
                if (grid ? GridShim.FitsIn(inv, size) : need <= free) return true; // 口袋装得下，按原版挪进口袋
                Say("背包里还有东西，不能塞进身上。拖到箱子里或丢在地上。", "The backpack still has items in it. Put it in a box or drop it.");
                old.Detach();
                if (worn == null && slot.Plug(old, out _)) { last = old; off = null; holdUntil = Time.frameCount + 5; return false; }
                Fill(old, spill); old.Drop(me, true); return Again(me, old, spill);
            }
            Fill(old, spill);
            return Again(me, old, spill);
        }

        /// <summary>搬走的东西里可能有自带加格子的，它一离身格子又少几格，所以要再算一次，不然那几件会掉在脚边。背包装满了就停。</summary>
        private static bool Again(CharacterMainControl me, Item pack, List<Item> moved) => moved.Exists(x => x.InInventory != pack.Inventory) || BeforeResize(me);

        public static void AfterResize(CharacterMainControl me)
        {
            if (!Ready(me, out var inv)) return;
            var worn = me.BackpackSlot()?.Content; if (Count(worn) == 0) return;
            if (GridShim.Is(inv))
            {
                if (Time.unscaledTime < retryAt && worn == retryFor) return; retryAt = Time.unscaledTime + 0.5f; retryFor = worn; // 剩下的装不下时隔一会儿再试
                foreach (var x in worn.Inventory.Where(i => i != null).ToList()) GridShim.Restore(inv, x); return; // 回到原来的格子；装不下的留在包里
            }
            // 自带加格子的先上身，排在前面；之后换小包时它留在身上，能多带几件
            foreach (var x in worn.Inventory.Where(i => i != null).OrderByDescending(GivesRoom).ToList())
            {
                if (inv.GetFirstEmptyPosition() < 0) break;
                x.Detach(); x.Inspected = true; if (!inv.AddAndMerge(x)) { worn.Inventory.AddItem(x); break; }
            }
        }

        private static bool GivesRoom(Item i) => i.Modifiers != null && i.Modifiers.Any(m => m.Key == "InventoryCapacity");
        private static float retryAt; private static Item retryFor;
        /// <summary>这件东西占到的最后一格。</summary>
        private static int Last(Inventory inv, Item x, int at) { int w = GridShim.Columns(inv); if (w == 0) return at; var f = GridShim.Footprint(x); return at + (f.y - 1) * w + Mathf.Min(f.x, w) - 1; }

        private static void Fill(Item pack, List<Item> items)
        {
            if (pack.Inventory == null) pack.CreateInventoryComponent();
            var into = pack.Inventory; if (into.Capacity < 64) into.SetCapacity(64);
            foreach (var x in items) { if (into.GetFirstEmptyPosition() < 0) break; x.Detach(); into.AddItem(x); }
            pack.RecalculateTotalWeight(); Unpack.Repaint(pack); Debug.Log("[RaidContainers] " + pack.DisplayName + " 带走 " + Count(pack) + " 件");
        }

        /// <summary>从地上或箱子里直接拿到身上的满背包：没背包就穿上，否则放回去。</summary>
        public static void Police(CharacterMainControl me)
        {
            if (!Ready(me, out var inv)) return;
            foreach (var x in inv.Where(i => IsPack(i) && Count(i) > 0).ToList())
            {
                x.Detach(); var slot = me.BackpackSlot();
                if (slot != null && slot.Content == null && slot.Plug(x, out _)) continue;
                Say("已经背着一个包了，装着东西的背包拿不下。", "You can't carry a filled backpack while wearing one."); PutBack(x, me, inv);
            }
        }

        public static void PutBack(Item x, CharacterMainControl me, Inventory self)
        {
            var view = LootView.Instance; var box = view != null && view.open ? view.TargetInventory : null;
            if (box != null && box != self && box != PetProxy.PetInventory)
            {
                if (box.GetFirstEmptyPosition() < 0 && box != PlayerStorage.Inventory) box.SetCapacity(box.Capacity + 1);
                if (box.GetFirstEmptyPosition() >= 0 && box.AddItem(x)) return;
            }
            x.Drop(me, true);
        }

        public static void Say(string zh, string en)
        {
            NotificationText.Push(Cn ? zh : en);
        }
        public static bool Cn => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional;
    }
}
