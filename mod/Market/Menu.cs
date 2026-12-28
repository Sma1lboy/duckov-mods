using System;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Market
{
    /// <summary>原版右键菜单里加一项「上架交易行」。按住 Ctrl 右键就直接按建议价上架。只在基地有。</summary>
    internal static class Menu
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; private static Btn2 row, ammo; private static ItemOperationMenu owner; private static Item quick; private static RectTransform quickAt;
        private sealed class Btn2 { public GameObject go; public Button b; public TextMeshProUGUI t; public Color normal; }
        public static void Hook() => ManagedUIElement.onOpen += Opened; public static void Unhook() { ManagedUIElement.onOpen -= Opened; foreach (var r in new[] { row, ammo }) if (r != null && r.go != null) UnityEngine.Object.Destroy(r.go); row = ammo = null; owner = null; if (SellCard.Open1 != null) SellCard.Open1.Shut(); }
        private static void Opened(ManagedUIElement m)
        {
            if (!(m is ItemOperationMenu menu)) return; try
            {
                if (SellCard.Open1 != null) SellCard.Open1.Shut(); if (owner != menu || row == null || row.go == null) { row = Add(menu, "Market_List"); ammo = Add(menu, "Market_Ammo"); } if (row == null) return; var show = typeof(ItemOperationMenu).GetField("TargetDisplay", Any).GetValue(menu) as ItemDisplay; var item = show != null ? show.Target : null; bool on = Bridge.InBase && Bridge.Eng != null && item != null && item.InInventory != null && show.GetComponentInParent<LootView>() != null && Bridge.Mine().Contains(item); row.go.SetActive(on); bool gun = Bridge.InBase && Bridge.Open && item != null && item.GetComponent<ItemSetting_Gun>() != null && show.GetComponentInParent<LootView>() != null; if (ammo != null) { ammo.go.SetActive(gun); if (gun) { var cal = item.Constants.GetString("Caliber"); ammo.t.text = Ui.L("买子弹 · 还有 ", "Buy ammo · have ") + Bridge.Mine().Where(i => i.Tags.Contains("Bullet") && i.Constants.GetString("Caliber") == cal).Sum(i => i.StackCount) + Ui.L(" 发", ""); ammo.b.onClick.RemoveAllListeners(); ammo.b.onClick.AddListener(() => { menu.Close(); if (LootView.Instance != null) LootView.Instance.Close(); MarketLink.Ammo(cal); }); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)ammo.go.transform.parent); } } if (!on) return;
                var no = Bridge.Blocked(item); row.b.interactable = no == null; row.t.color = no == null ? row.normal : Ui.Alpha(row.normal, 0.45f); row.t.text = Ui.L("上架交易行 · ", "List on market · ") + (no ?? Ui.L("均价 ", "avg ") + Ui.Num(Bridge.Eng.Mean(Bridge.Eng.cat.Get(item.TypeID)))); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)row.go.transform.parent);
                row.b.onClick.RemoveAllListeners(); row.b.onClick.AddListener(() => { menu.Close(); Card(show, item); }); if (Keyboard.current != null && Keyboard.current.ctrlKey.isPressed) { quick = item; quickAt = (RectTransform)show.transform; }
            }
            catch (Exception e) { Debug.LogError("[Market] 右键菜单：" + e); }
        }
        private static Btn2 Add(ItemOperationMenu menu, string name)
        {
            var src = typeof(ItemOperationMenu).GetField("btn_Wishlist", Any).GetValue(menu) as Button; if (src == null) return null; var go = UnityEngine.Object.Instantiate(src.gameObject, src.transform.parent); go.name = name; go.transform.SetSiblingIndex(src.transform.GetSiblingIndex());
            foreach (var m in go.GetComponentsInChildren<MonoBehaviour>(true)) { var n = m.GetType().FullName; if (n.Contains("Localiz") || n.Contains("Wishlist") || n.Contains("TextLocal")) UnityEngine.Object.DestroyImmediate(m); } var t = go.GetComponentInChildren<TextMeshProUGUI>(true); if (t == null) { UnityEngine.Object.Destroy(go); return null; } foreach (var x in go.GetComponentsInChildren<TextMeshProUGUI>(true)) if (x != t) x.gameObject.SetActive(false);
            var b = go.GetComponent<Button>(); b.onClick = new Button.ButtonClickedEvent(); t.enableWordWrapping = false; if (Ui.Font == null) Ui.Font = t.font; owner = menu; return new Btn2 { go = go, b = b, t = t, normal = t.color };
        }
        private static void Say(string s, bool good) { var v = LootView.Instance; if (v != null) Toast.Say(v.transform, s, good); }
        public static void Card(ItemDisplay show, Item item) { var v = LootView.Instance; if (v == null || !v.open || item == null) return; ItemUIUtilities.Select(null); SellCard.For((RectTransform)v.transform, (RectTransform)show.transform, item, Say); }
        public static void Tick()
        {
            var v = LootView.Instance; if (SellCard.Open1 != null && SellCard.Open1.Target != null && (v == null || !v.open) && !SellView.Showing) SellCard.Open1.Shut();
            if (quick == null) return; var i = quick; quick = null; if (owner != null) owner.Close(); var no = Bridge.Blocked(i) ?? (Bridge.Careful(Bridge.Pack(i)) ? Ui.L("这件要在卡片里按住上架", "Open the card and hold to list this") : null); var pic = i.Icon; var from = quickAt != null ? quickAt.position : Vector3.zero; if (no == null) { var g = Bridge.Pack(i); no = Bridge.List(i, g.n, Bridge.Eng.Fill(g)); } if (no == null) { Duckov.AudioManager.Post("UI/sell"); if (v != null) Fly.Go(v.transform, pic, from); } Say(no ?? Bridge.Listed(), no == null);
        }
    }

    /// <summary>手柄物品面板（本地多人）里上架：没有原版菜单可用，就把卡片开成一个小界面，由那边排进各自的画面。</summary>
    public sealed class SellView : View
    {
        private static SellView me; private RectTransform root; private Item pending; public static bool Showing => me != null && me.open;
        internal static void Create() { if (me != null || MarketView.Instance == null) return; var go = new GameObject("SellView", typeof(RectTransform)); go.SetActive(false); go.layer = MarketView.Instance.gameObject.layer; var r = (RectTransform)go.transform; r.SetParent(MarketView.Instance.transform.parent, false); r.Fill(); r.SetSiblingIndex(MarketView.Instance.transform.GetSiblingIndex()); me = go.AddComponent<SellView>(); me.root = r; go.SetActive(true); }
        internal static void Remove() { if (me != null) Destroy(me.gameObject); }
        /// <summary>别的模组调用：给这件东西开上架卡片。不能上架时返回原因，成功返回空。</summary>
        public static string Ask(Item item)
        { if (me == null || !Bridge.InBase || Bridge.Eng == null || item == null) return Ui.L("现在不能上架", "Can't list now"); var no = !Bridge.Mine().Contains(item) ? Ui.L("先放回背包或仓库", "Put it in the backpack or stash first") : Bridge.Blocked(item); if (no != null) return no; me.pending = item; me.Open(); return null; }
        protected override void OnOpen() { base.OnOpen(); var i = pending; pending = null; if (i == null) { Close(); return; } SellCard.For(root, null, i, (s, good) => { NotificationText.Push(s); }, () => { if (open) Close(); }); }
        protected override void OnClose() { base.OnClose(); if (SellCard.Open1 != null && root != null && SellCard.Open1.transform.parent == root) SellCard.Open1.Shut(); }
    }
}
