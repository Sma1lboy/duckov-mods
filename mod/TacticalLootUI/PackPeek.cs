using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>选中一个装着东西的背包时，显示里面有什么，并可以倒进它所在的箱子。</summary>
    internal class PackPeek
    {
        private const int Max = 32;
        private readonly RectTransform root; private readonly TextMeshProUGUI title; private readonly GameObject button; private readonly InventoryDisplay loot;
        private readonly List<(Image bg, Image icon, TextMeshProUGUI n)> cells = new List<(Image, Image, TextMeshProUGUI)>();
        private Item pack; private int shown = -1; private readonly Body body;

        public static int CountIn(Item i) => i != null && i.Inventory != null && i.Tags.Contains("Backpack") ? i.Inventory.GetItemCount() : 0;

        public PackPeek(Transform parent, InventoryDisplay lootDisplay)
        {
            loot = lootDisplay; root = Ui.Node("peek", parent).At(0, 590, 560, 366);
            var bg = Ui.Glass("bg", root, 0.88f); bg.rectTransform.Fill(); bg.raycastTarget = true;
            title = Ui.Label("title", root, "", 22, Ui.Text); title.rectTransform.At(14, 12, 380, 30);
            var img = Ui.Img("unpack", root, new Color(0.09f, 0.16f, 0.18f, 1)).Rounded(); img.raycastTarget = true; img.rectTransform.At(410, 8, 138, 40); Ui.Outline(img.transform, Ui.Alpha(Ui.Green, 0.7f)); button = img.gameObject;
            var t = Ui.Label("t", img.transform, Ui.L("倒出来", "Unpack"), 20, Ui.Text, TextAlignmentOptions.Center); t.rectTransform.Fill();
            var b = button.AddComponent<Button>(); b.targetGraphic = img; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(Unpack);
            for (int i = 0; i < Max; i++)
            {
                var c = Ui.Img("c" + i, root, Color.clear, Ui.Down); c.rectTransform.At(14 + i % 8 * 67, 58 + i / 8 * 75, 64, 71);
                var ic = Ui.Img("i", c.transform, Color.white); ic.rectTransform.Fill(4, 4, 4, 16); ic.preserveAspect = true;
                var n = Ui.Label("n", c.transform, "", 15, Ui.Text, TextAlignmentOptions.BottomRight); n.rectTransform.Fill(2, 2, 5, 3); cells.Add((c, ic, n));
            }
            body = Body.Of(root).From(-30, 0, 0.98f).As(Feel.Quick); Press.On(b); body.Shut(); root.gameObject.SetActive(false);
        }

        public void Refresh()
        {
            var sel = ItemUIUtilities.SelectedItem; int n = CountIn(sel);
            if (n == 0) { if (body.Shown) body.Hide(deactivate: true); pack = null; shown = -1; return; }
            // 按钮每次都重算：背包可能选中后才被放进箱子，或箱子晚一点才绑定
            bool can = sel.InInventory != null && sel.InInventory == loot.Target; if (button.activeSelf != can) button.SetActive(can);
            if (sel == pack && shown == n) return;
            pack = sel; shown = n; if (!body.Shown) body.Show(); root.SetAsLastSibling();
            var list = sel.Inventory.Where(i => i != null).OrderByDescending(Ui.RarityOf).ToList();
            title.text = Ui.L($"背包里有 {n} 件，价值 {list.Sum(i => Price.Of(i)):N0}", $"{n} items inside, worth {list.Sum(i => Price.Of(i)):N0}");
            for (int i = 0; i < Max; i++)
            {
                bool on = i < list.Count; var (bg, ic, t) = cells[i]; bg.gameObject.SetActive(on); if (!on) continue;
                bg.color = Ui.Alpha(Ui.OfRarity(Ui.RarityOf(list[i])), 0.55f); ic.sprite = list[i].Icon; t.text = i == Max - 1 && list.Count > Max ? "+" + (list.Count - Max + 1) : list[i].Stackable ? list[i].StackCount.ToString() : "";
            }
        }

        private void Unpack()
        {
            var to = pack != null ? pack.InInventory : null; if (to == null) return;
            foreach (var x in pack.Inventory.Where(i => i != null).ToList())
            {
                if (to.GetFirstEmptyPosition() < 0) { if (to == PlayerStorage.Inventory) break; to.SetCapacity(to.Capacity + 1); }
                x.Detach(); x.Inspected = true; if (!to.AddItem(x)) { pack.Inventory.AddItem(x); break; }
            }
            pack.RecalculateTotalWeight(); shown = -1; if (to != PlayerStorage.Inventory) loot.Setup(to, null, null, true);
        }
    }
}
