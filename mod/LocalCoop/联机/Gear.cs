using System;
using System.Collections.Generic;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>游戏物品和网络格式互转。生成时把数量、耐久压回合法范围。</summary>
    internal static class Gear
    {
        public static bool Known(int id) => id > 0 && ItemAssetsCollection.GetPrefab(id) != null;

        /// <summary>外观的根是角色本体，它的编号不是普通物品。</summary>
        public static bool KnownOrBody(int id) => id == GameplayDataSettings.ItemAssets.DefaultCharacterItemTypeID || Known(id);

        public static ItemNode Take(Item i, Func<Item, uint> uid = null, int depth = 0)
        {
            var n = new ItemNode { Type = i.TypeID, Uid = uid != null ? uid(i) : 0, Seen = i.Inspected };
            foreach (var v in i.Variables)
            {
                if (n.Vars.Count >= ItemWire.MaxVars) break; if (string.IsNullOrEmpty(v.Key) || v.Key == "Inspected") continue; if (Pack(v, out var x)) n.Vars.Add(x); else Debug.LogWarning("[NetCoop] 物品 " + i.TypeID + " 的变量 " + v.Key + " 太大，没有带上");
            }
            if (depth >= ItemWire.MaxDepth) return n;
            if (i.Slots != null) foreach (var s in i.Slots) if (s.Content != null) n.Slots.Add(new KeyValuePair<string, ItemNode>(s.Key, Take(s.Content, uid, depth + 1)));
            if (i.Inventory != null) for (int p = 0; p <= i.Inventory.GetLastItemPosition() && p <= ItemWire.MaxPos; p++) { var x = i.Inventory[p]; if (x != null) n.Bag.Add(new KeyValuePair<int, ItemNode>(p, Take(x, uid, depth + 1))); }
            return n;
        }

        /// <summary>变量转成网络格式。太大的返回假。</summary>
        public static bool Pack(CustomData v, out Value x)
        {
            x = new Value { Key = v.Key }; if (System.Text.Encoding.UTF8.GetByteCount(v.Key) > ItemWire.MaxKey) return false;
            switch (v.DataType)
            {
                case CustomDataType.Int: x.Type = Value.Int; x.I = v.GetInt(); return true;
                case CustomDataType.Float: x.Type = Value.Float; x.F = v.GetFloat(); return !float.IsNaN(x.F) && Math.Abs(x.F) < 1e9f;
                case CustomDataType.Bool: x.Type = Value.Bool; x.I = v.GetBool() ? 1 : 0; return true;
                case CustomDataType.String: x.Type = Value.Text; x.S = v.GetString() ?? ""; return System.Text.Encoding.UTF8.GetByteCount(x.S) <= ItemWire.MaxText;
                default: x.Type = Value.Raw; x.B = v.GetRawCopied(); return x.B.Length <= ItemWire.MaxText;
            }
        }

        /// <param name="spare">装不回原位的东西放进这里，由调用者安置，不直接销毁。</param>
        public static Item Make(ItemNode n, List<Item> spare = null, Action<Item, uint> uid = null)
        {
            var i = ItemAssetsCollection.InstantiateSync(n.Type); i.Inspected = n.Seen; if (n.Uid != 0) uid?.Invoke(i, n.Uid);
            foreach (var v in n.Vars)
                switch (v.Type)
                {
                    case Value.Int: i.Variables.SetInt(v.Key, v.Key == "Count" ? Mathf.Clamp(v.I, 1, i.MaxStackCount) : v.I); break;
                    case Value.Float: i.Variables.SetFloat(v.Key, v.Key == "Durability" ? Mathf.Clamp(v.F, 0, Mathf.Max(0, i.MaxDurability)) : v.Key == "DurabilityLoss" ? Mathf.Clamp01(v.F) : v.F); break;
                    case Value.Bool: i.Variables.SetBool(v.Key, v.I != 0); break;
                    case Value.Text: i.Variables.SetString(v.Key, v.S); break;
                    default: i.Variables.SetRaw(v.Key, CustomDataType.Raw, v.B); break;
                }
            foreach (var s in n.Slots)
            {
                var c = Make(s.Value, spare, uid); if (i.Slots == null) i.CreateSlotsComponent(); var slot = i.Slots[s.Key]; if (slot == null) { slot = new Slot(s.Key); i.Slots.Add(slot); }   // 模组加的插槽，和原版读档的做法一致
                if (slot.Content != null || !slot.Plug(c, out _)) Spare(c, spare, "插槽 " + s.Key);
            }
            if (n.Bag.Count > 0)
            {
                if (i.Inventory == null) i.CreateInventoryComponent(); int need = 0; foreach (var b in n.Bag) need = Math.Max(need, b.Key + 1); if (i.Inventory.Capacity < need) i.Inventory.SetCapacity(need);
                foreach (var b in n.Bag) { var c = Make(b.Value, spare, uid); if (i.Inventory.GetItemAt(b.Key) != null || !i.Inventory.AddAt(c, b.Key)) Spare(c, spare, "格子 " + b.Key); }
            }
            return i;
        }
        private static void Spare(Item c, List<Item> spare, string where) { Debug.LogWarning("[NetCoop] " + c.TypeID + " 放不回 " + where); if (spare != null) spare.Add(c); else c.DestroyTree(); }

        /// <summary>只留外观和手感需要的：插槽里的装备和配件；枪里有没有子弹；不含背包内容、耐久和数量。</summary>
        public static ItemNode Look(Item body)
        {
            var n = new ItemNode { Type = body.TypeID }; if (body.Slots == null) return n;
            foreach (var s in body.Slots) if (s.Content != null) n.Slots.Add(new KeyValuePair<string, ItemNode>(s.Key, Bare(s.Content, 0))); return n;
        }
        private static ItemNode Bare(Item i, int depth)
        {
            var n = new ItemNode { Type = i.TypeID, Seen = true }; if (i.Slots != null && depth < 3) foreach (var s in i.Slots) if (s.Content != null) n.Slots.Add(new KeyValuePair<string, ItemNode>(s.Key, Bare(s.Content, depth + 1)));
            if (i.UseDurability) n.Vars.Add(new Value { Key = "Durability", Type = Value.Float, F = i.Durability > 0 ? i.MaxDurability : 0 });
            if (depth == 0 && i.Inventory != null && i.GetBool("IsGun")) foreach (var b in i.Inventory) { n.Bag.Add(new KeyValuePair<int, ItemNode>(0, new ItemNode { Type = b.TypeID, Seen = true })); break; }
            return n;
        }
        public static byte[] Pack(ItemNode n) { var w = new Writer(); ItemWire.Write(w, n); return w.ToArray(); }
    }
}
