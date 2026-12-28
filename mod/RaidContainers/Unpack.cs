using System;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov.Economy;
using Duckov.UI;
using HarmonyLib;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaidContainers
{
    /// <summary>
    /// 装着东西的背包：格子角上写件数，右键能倒出来。装了「战术界面」时它自己有这两样，这里就不加。
    /// 商人不收装着东西的背包；合成、建造要用掉背包时先倒空。原版这两处会把里面的东西一起毁掉。
    /// </summary>
    internal static class Unpack
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static GameObject row; private static ItemOperationMenu owner; private static bool? skinned;
        /// <summary>模组的先后不一定，所以等到真要用时才看。</summary>
        public static bool Skinned => skinned ?? (skinned = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "TacticalLootUI")).Value;

        public static void Hook() { skinned = null; ManagedUIElement.onOpen += Opened; }
        public static void Unhook() { ManagedUIElement.onOpen -= Opened; if (row != null) UnityEngine.Object.Destroy(row); row = null; owner = null; }

        private static void Opened(ManagedUIElement m)
        {
            if (!(m is ItemOperationMenu menu)) return;
            try
            {
                var show = typeof(ItemOperationMenu).GetField("TargetDisplay", Any)?.GetValue(menu) as ItemDisplay; var pack = show != null ? show.Target : null; int n = Packs.IsPack(pack) ? Packs.Count(pack) : 0;
                bool on = n > 0 && !Skinned && pack.InInventory != null && show.GetComponentInParent<LootView>() != null; if (!on) { if (row != null) row.SetActive(false); return; }
                if (row == null || owner != menu) { row = Add(menu); owner = menu; } if (row == null) return;
                row.SetActive(true); row.GetComponentInChildren<TextMeshProUGUI>().text = Packs.Cn ? $"倒出来（{n} 件）" : $"Unpack ({n})"; var b = row.GetComponent<Button>(); b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { menu.Close(); Out(pack); }); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)row.transform.parent);
            }
            catch (Exception e) { Debug.LogError("[RaidContainers] 右键菜单：" + e); }
        }
        /// <summary>照「关注」那一项复制一个。</summary>
        private static GameObject Add(ItemOperationMenu menu)
        {
            var src = typeof(ItemOperationMenu).GetField("btn_Wishlist", Any)?.GetValue(menu) as Button; if (src == null) return null; var go = UnityEngine.Object.Instantiate(src.gameObject, src.transform.parent); go.name = "RC_unpack"; go.transform.SetSiblingIndex(src.transform.GetSiblingIndex());
            foreach (var x in go.GetComponentsInChildren<MonoBehaviour>(true)) { var n = x.GetType().FullName; if (n.Contains("Localiz") || n.Contains("Wishlist") || n.Contains("TextLocal")) UnityEngine.Object.DestroyImmediate(x); }
            var t = go.GetComponentInChildren<TextMeshProUGUI>(true); if (t == null) { UnityEngine.Object.Destroy(go); return null; } t.gameObject.SetActive(true); t.enableWordWrapping = false; foreach (var x in go.GetComponentsInChildren<TextMeshProUGUI>(true)) if (x != t) x.gameObject.SetActive(false);
            go.GetComponent<Button>().onClick = new Button.ButtonClickedEvent(); return go;
        }

        /// <summary>倒进背包所在的地方：在仓库就进仓库（满了进自提柜），在箱子就进箱子。</summary>
        public static void Out(Item pack)
        {
            if (pack == null || Packs.Count(pack) == 0) return; var to = pack.InInventory; bool box = to != null && to != PlayerStorage.Inventory && to != CharacterMainControl.Main?.CharacterItem?.Inventory && to != PetProxy.PetInventory;
            foreach (var x in pack.Inventory.Where(i => i != null).ToList())
            {
                x.Detach(); x.Inspected = true; if (box) { if (to.GetFirstEmptyPosition() < 0) to.SetCapacity(to.Capacity + 1); if (to.AddItem(x)) continue; }
                if (PlayerStorage.Inventory != null) ItemUtilities.SendToPlayerStorage(x); else ItemUtilities.SendToPlayer(x, false, false);
            }
            pack.RecalculateTotalWeight(); Repaint(pack);
        }

        private static readonly MethodInfo refresh = AccessTools.Method(typeof(ItemDisplay), "Refresh");
        /// <summary>里面的件数变了，把画着它的格子重画一下。</summary>
        public static void Repaint(Item pack) { var v = LootView.Instance; if (v == null || !v.open || refresh == null) return; foreach (var d in v.GetComponentsInChildren<ItemDisplay>()) if (d.Target == pack) refresh.Invoke(d, null); }
    }

    [HarmonyPatch(typeof(ItemDisplay), "Refresh")]
    internal static class BadgePatch
    {
        private static void Postfix(ItemDisplay __instance, GameObject ___countGameObject, TextMeshProUGUI ___countText)
        {
            var i = __instance.Target; if (i == null || i.NeedInspection || !Packs.IsPack(i) || Unpack.Skinned || ___countGameObject == null || ___countText == null) return;
            int n = Packs.Count(i); ___countGameObject.SetActive(n > 0); if (n > 0) ___countText.text = n.ToString();
        }
    }

    [HarmonyPatch(typeof(StockShop), "Sell")]
    internal static class SellPatch
    {
        private static bool Prefix(Item target, ref UniTask __result)
        {
            int n = Packs.IsPack(target) ? Packs.Count(target) : 0; if (n == 0) return true;
            Packs.Say($"背包里还有 {n} 件东西，先去仓库里倒出来再卖。", $"This backpack still has {n} items in it. Unpack it in your stash first."); __result = UniTask.CompletedTask; return false;
        }
    }

    /// <summary>合成、建造付材料。</summary>
    [HarmonyPatch(typeof(ItemUtilities), "ConsumeItems", new[] { typeof(Cost) })]
    internal static class ConsumePatch
    {
        private static void Prefix(Cost cost)
        {
            if (cost.items == null) return; foreach (var e in cost.items) { int id = e.id; foreach (var p in ItemUtilities.FindAllBelongsToPlayer(i => i != null && i.TypeID == id && Packs.IsPack(i) && Packs.Count(i) > 0)) Unpack.Out(p); }
        }
    }
}
