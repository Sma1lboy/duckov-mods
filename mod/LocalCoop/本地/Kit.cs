using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ItemStatsSystem;
using UnityEngine;

namespace LocalCoop
{
    /// <summary>
    /// 白送的基础装备。带记号，只能待在玩家 2 到 4 自己身上：不能放进箱子和仓库，离身就消失，所以刷不出钱，也进不了游戏存档。
    /// </summary>
    internal static class Kit
    {
        private const string Mark = "LocalCoop_Kit";
        /// <summary>送的子弹是最便宜的锈弹，会和捡来的叠在一起，所以合作时这种子弹一律卖不掉。</summary>
        public const int Ammo = 594;
        public static void Tag(Item i) => i.SetBool(Mark, true);
        public static bool Is(Item i) => i != null && i.GetBool(Mark);
        public static bool OwnBag(Inventory v) { foreach (var p in Coop.Players) if (p.Index > 0 && p.Duck != null && p.Duck.CharacterItem != null && p.Duck.CharacterItem.Inventory == v) return true; return false; }

        /// <summary>后来装上去的配件和子弹是自己挣的，先掉在地上，再让基础装备消失。</summary>
        public static void Vanish(Item kit, Vector3 at)
        {
            var own = new List<Item>(); if (kit.Slots != null) own.AddRange(kit.Slots.Where(s => s != null && s.Content != null).Select(s => s.Content)); if (kit.Inventory != null) own.AddRange(kit.Inventory.Where(i => i != null));
            kit.Detach(); if (kit.AgentUtilities != null) kit.AgentUtilities.ReleaseActiveAgent(); foreach (var i in own) { i.Detach(); i.Drop(at, true, Vector3.forward, 360f); } kit.DestroyTree();
        }
    }


    // ---- 原版界面也不能把基础装备变成钱、材料或存货 ----
    [HarmonyPatch(typeof(Item), "CanBeSold", MethodType.Getter)] internal static class KitUnsold { private static void Postfix(Item __instance, ref bool __result) { if (__result && Coop.Active && (Kit.Is(__instance) || __instance.TypeID == Kit.Ammo)) __result = false; } }
    [HarmonyPatch(typeof(Duckov.Economy.StockShop), "Sell")] internal static class KitUnsold2 { private static bool Prefix(Item target, ref Cysharp.Threading.Tasks.UniTask __result) { if (!Coop.Active || !Kit.Is(target) && target?.TypeID != Kit.Ammo) return true; __result = Cysharp.Threading.Tasks.UniTask.CompletedTask; return false; } }
    [HarmonyPatch(typeof(DecomposeDatabase), "CanDecompose", typeof(Item))] internal static class KitWhole { private static void Postfix(Item item, ref bool __result) { if (__result && Coop.Active && Kit.Is(item)) __result = false; } }
    [HarmonyPatch(typeof(DecomposeDatabase), "Decompose")] internal static class KitWhole2 { private static bool Prefix(Item item, ref Cysharp.Threading.Tasks.UniTask<bool> __result) { if (!Coop.Active || !Kit.Is(item)) return true; __result = Cysharp.Threading.Tasks.UniTask.FromResult(false); return false; } }
    /// <summary>放进仓库、箱子、陈列柜或玩家 1 的包：直接消失。</summary>
    [HarmonyPatch(typeof(Inventory), "AddAt")] internal static class KitUnstored
    { private static bool Prefix(Inventory __instance, Item item, ref bool __result) { if (!Coop.Live || !Kit.Is(item) || __instance.AttachedToItem != null && __instance.AttachedToItem != Coop.Players[0].Duck.CharacterItem) return true; Kit.Vanish(item, item.transform.position); __result = false; return false; } }
    [HarmonyPatch(typeof(PlayerStorage), "Push")] internal static class KitUnstored2 { private static bool Prefix(Item item) { if (!Coop.Active || !Kit.Is(item)) return true; var p = Coop.Players[0].Duck; Kit.Vanish(item, p != null ? p.transform.position : Vector3.zero); return false; } }
}
