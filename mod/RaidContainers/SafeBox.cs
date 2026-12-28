using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Stats;
using UnityEngine;

namespace RaidContainers
{
    /// <summary>安全箱：用游戏自带的宠物背包，它阵亡后本来就保留。容量随等级提升，不能放武器和护具。</summary>
    internal static class SafeBox
    {
        private static Item owner; private static Modifier bonus; private static int given;
        private static Inventory seen; private static readonly HashSet<Item> already = new HashSet<Item>();

        public static int SizeAt(int level) => level >= 30 ? 9 : level >= 20 ? 6 : level >= 10 ? 4 : 2;

        public static void Tick(CharacterMainControl me)
        {
            if (owner != me.CharacterItem) { owner = me.CharacterItem; bonus = null; given = 0; }
            int want = Mathf.Max(0, SizeAt(EXPManager.Level) - (me.PetCapcity - given));
            if (want != given)
            {
                bonus?.RemoveFromTarget(); bonus = null; given = want;
                if (want > 0) { bonus = new Modifier(ModifierType.Add, want, typeof(SafeBox)); owner.AddModifier("PetCapcity", bonus); }
            }

            var box = PetProxy.PetInventory; if (box == null || box.Loading) return;
            if (box != seen) { seen = box; already.Clear(); foreach (var i in box) if (i != null) already.Add(i); return; } // 之前就放着的不追究
            foreach (var x in box.Where(i => i != null && !already.Contains(i) && !Allowed(i)).ToList())
            {
                Packs.Say("安全箱不能放武器、护甲、头盔和背包。", "Weapons, armor, helmets and backpacks can't go in the safe box.");
                x.Detach(); var inv = me.CharacterItem.Inventory;
                if (Packs.Count(x) > 0 || !inv.AddAndMerge(x)) Packs.PutBack(x, me, inv);
            }
        }

        private static bool Allowed(Item i)
        { var t = GameplayDataSettings.Tags; return !(i.Tags.Contains(t.Gun) || i.Tags.Contains(t.Armor) || i.Tags.Contains(t.Helmat) || i.Tags.Contains(t.Backpack)); }

        public static void Release() { bonus?.RemoveFromTarget(); bonus = null; given = 0; owner = null; seen = null; already.Clear(); }
    }
}
