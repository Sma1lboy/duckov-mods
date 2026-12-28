using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.Economy;
using Duckov.UI;
using ItemStatsSystem;
using Market.Core;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>「清点」页：背包里比出击时多出来的东西，自动分成上架、卖商人、留下三堆。点一件换一堆，按住确认一次办完。</summary>
    public sealed partial class MarketView
    {
        private bool hauling, clearing, sparing, tookSpare; private List<Item> spare = new List<Item>(); private Btn haulAlt; private RectTransform haulPage, haulGrid; private TextMeshProUGUI haulSum, haulNone; private Btn tabHaul, haulGo; private TextMeshProUGUI haulBig, haulCap; private Roll haulRoll; private long tookNow; private double tookLater; private int tookN; private List<Find> finds = new List<Find>(); private string haulSeen; private float haulW; private readonly Dictionary<Find, Body> haulCards = new Dictionary<Find, Body>();

        private void BuildHaul(float w, float h, bool slim)
        {
            haulW = w; haulSeen = null; var top = Ui.Glass("sum", haulPage).rectTransform.At(0, 0, w, 100); haulSum = Ui.Label("t", top, "", slim ? 20 : 24, Ui.Text, TextAlignmentOptions.Left, true); haulSum.enableWordWrapping = true; haulSum.rectTransform.At(26, 0, w - 26 - 380, 100); haulGo = Ui.Button("go", top, L("按住，照这样处理", "Hold to confirm"), 24, () => { if (finds.Count > 0) Settle().Forget(); }); haulAlt = Ui.Button("alt", top, "", 22, () => { sparing = !sparing; if (sparing) { try { spare = Hauls.Spare(); } catch (Exception e) { spare = new List<Item>(); Debug.LogError("[Market] 腾地方：" + e); } if (spare.Count == 0) Say(L("没有确定用不上的，仓库里的都可能有用", "Nothing here is clearly spare")); } tookN = 0; haulSeen = null; Refresh(); }); haulAlt.Rect.At(w - 22 - 330 - 14 - 300, 18, 300, 64); haulAlt.label.enableAutoSizing = true; haulAlt.label.fontSizeMin = 15; haulAlt.label.fontSizeMax = 22; haulGo.hold = 0.6f; haulGo.Rect.At(w - 22 - 330, 18, 330, 64); haulGo.label.enableAutoSizing = true; haulGo.label.fontSizeMin = 15; haulGo.label.fontSizeMax = 24;
            var body = Ui.Glass("list", haulPage).rectTransform.At(0, 116, w, h - 116 - 156); var box = Ui.Node("grid", body).At(22, 16, w - 44, h - 116 - 156 - 32); BuildNext(w, h, slim); haulBig = Ui.Label("big", body, "", slim ? 84 : 120, Color.white, TextAlignmentOptions.Center, true); haulBig.rectTransform.At(0, (h - 272) / 2 - 110, w, 150); haulRoll = Roll.On(haulBig); haulCap = Ui.Label("cap", body, "", 26, Ui.Dim, TextAlignmentOptions.Center); haulCap.rectTransform.At(0, (h - 272) / 2 + 44, w, 40); Grid.List(box, out _, out haulGrid); haulNone = Ui.Label("none", body, L("没有要清点的。撤离带回来的东西会出现在这里", "Nothing to sort. Loot you extract with shows up here"), 25, Ui.Dim, TextAlignmentOptions.Center); haulNone.enableWordWrapping = true; haulNone.rectTransform.Fill(80, 0, 80, 0);
        }
        private RectTransform nextBox; private Image nextGun; private TextMeshProUGUI nextName, nextSay, nextCost; private Btn nextGo; private readonly List<Image> nextBits = new List<Image>(); private string nextSeen; private Kit nextKit; private List<Kits.Gap> nextGaps = new List<Kits.Gap>();
        /// <summary>下面一条「下一把」：上次那套还差什么，补齐、穿好、去选图一步做完。</summary>
        private void BuildNext(float w, float h, bool slim)
        {
            nextSeen = null; nextBits.Clear(); nextBox = Ui.Glass("next", haulPage).rectTransform.At(0, h - 140, w, 140); nextGun = Ui.Img("gun", nextBox, Color.white); nextGun.preserveAspect = true; nextGun.rectTransform.At(24, 16, 170, 108); nextName = Ui.Label("n", nextBox, "", 28, Color.white, TextAlignmentOptions.Left, true); nextName.rectTransform.At(214, 18, w * 0.4f, 42); nextSay = Ui.Label("s", nextBox, "", 21, Ui.Dim); nextSay.rectTransform.At(214, 62, w * 0.42f, 32); for (int i = 0; i < 8; i++) { var b = Ui.Img("b" + i, nextBox, Color.white); b.preserveAspect = true; b.rectTransform.At(214 + i * 44, 94, 38, 38); nextBits.Add(b); }
            nextGo = Ui.Button("go", nextBox, "", 26, () => Onward().Forget()); nextGo.Rect.At(w - 24 - 330, 32, 330, 76); nextCost = Ui.Label("c", nextBox, "", 44, Color.white, TextAlignmentOptions.Right, true); nextCost.rectTransform.At(w - 24 - 330 - 24 - 220, 32, 220, 76); if (slim) nextCost.rectTransform.At(w - 24 - 330 - 24 - 150, 32, 150, 76);
        }
        private void RefreshNext()
        {
            nextKit = Kits.Last ?? Kits.Saved.FirstOrDefault(); nextBox.gameObject.SetActive(nextKit != null); if (nextKit == null) return; string seen = nextKit.id + "#" + Bridge.Eng?.s.clock.ToString("0") + "#" + Belong(); if (seen == nextSeen) return; nextSeen = seen; var f = Kits.Check(nextKit); nextGaps = Kits.Gaps(f); long cost = nextGaps.Sum(g => g.cost), funds = EconomyManager.Money + EconomyManager.Cash; int no = nextGaps.Count(g => !g.Can);
            var gun = nextKit.worn.FirstOrDefault(p => p.slot == "PrimaryWeapon") ?? nextKit.worn.FirstOrDefault(); nextGun.enabled = gun != null; if (gun != null) nextGun.sprite = Icon(gun.item.id); nextName.text = L("下一把　", "Next raid   ") + Kits.Title(nextKit); nextSay.text = nextGaps.Count == 0 ? L("上次那套都齐，可以直接走", "Last loadout is complete") : L($"上次那套差 {nextGaps.Count} 样", $"{nextGaps.Count} missing from last loadout") + (no > 0 ? L($"，{no} 样买不到先空着", $", {no} unavailable") : ""); nextSay.color = nextGaps.Count == 0 ? Ui.Green : Ui.Text; for (int i = 0; i < nextBits.Count; i++) { bool on = i < nextGaps.Count; nextBits[i].enabled = on; if (on) { nextBits[i].sprite = Icon(nextGaps[i].id); nextBits[i].color = new Color(1, 1, 1, nextGaps[i].Can ? 0.9f : 0.35f); } }
            nextCost.text = cost > 0 ? Ui.Num(cost) : ""; nextCost.color = cost <= funds ? Color.white : Ui.Amber; nextGo.label.text = cost > funds ? L("看清单，换便宜的", "Open list to swap") : cost > 0 ? L("补齐穿好，去选图", "Restock & deploy") : L("穿好，去选图", "Gear up & deploy"); nextGo.Primary(true);
        }
        private async UniTaskVoid Onward()
        {
            if (clearing || wearing || nextKit == null) return; if (Kits.Busy) { Say(Kits.Buying); return; } long cost = nextGaps.Sum(g => g.cost); if (cost > EconomyManager.Money + EconomyManager.Cash) { ShowKit(nextKit); return; } if (finds.Count > 0) { Say(L("先把上面带回来的处理掉", "Sort the loot above first")); return; } { var no = Kits.Refuse(nextKit, true); if (no != null) { Say(no); return; } } wearing = true; nextGo.Primary(false); try { var k = nextKit; var why = cost > 0 ? await Kits.Buy(k, cost) : null; if (!Bridge.InBase) return; Kits.Wear(k); if (why != null) NotificationText.Push(why); AudioManager.Post("UI/confirm"); if (open) Close(); await UniTask.Yield(); if (Bridge.InBase && Duckov.UI.MapSelectionView.Instance != null) Duckov.UI.MapSelectionView.Instance.Open(); } catch (Exception e) { Debug.LogError("[Market] 下一把：" + e); } finally { wearing = false; nextSeen = null; }
        }
        internal static void ShowHaul() { if (Instance == null || !Bridge.InBase) return; Instance.kitting = false; Instance.hauling = true; if (Instance.open) Instance.TurnHaul(); else Instance.Open(); }
        private void TurnHaul() { hauling = true; kitting = selling = false; foreach (var t in new[] { tabBuy, tabSell, tabKit }) t.Select(false); tabHaul.Select(true); haulSeen = null; Refresh(); }

        private void RefreshHaul()
        {
            if (clearing) return; RefreshNext(); var loot = Hauls.Items(); if (loot.Count > 0) sparing = false; if (sparing) spare.RemoveAll(i => i == null || i.InInventory != PlayerStorage.Inventory); if (spare.Count == 0) sparing = false; var now = sparing ? spare : loot; haulAlt.gameObject.SetActive(loot.Count == 0 && (sparing || Hauls.Tight && !(tookSpare && tookN > 0))); haulAlt.Primary(!sparing && Hauls.Tight); haulAlt.label.text = sparing ? L("先不卖", "Not now") : L("挑出仓库里用不上的", "Find spare items"); if (sparing) haulAlt.Enable(true); string seen = string.Join(",", now.Select(i => i.GetInstanceID() + "x" + i.StackCount)) + "#" + Bridge.Eng?.s.listings.Count; if (seen != haulSeen) { haulSeen = seen; finds = Hauls.Read(now); if (sparing) foreach (var f in finds) { f.need = false; f.why = ""; } /* 该留的数量已经留够了 */ Haul.Sort(finds, Hauls.Stalls); PaintHaul(true); } bool any = finds.Count > 0; if (any) tookN = 0; bool took = !any && tookN > 0; haulNone.gameObject.SetActive(!any && !took); haulBig.gameObject.SetActive(took); haulCap.gameObject.SetActive(took); if (took) { haulRoll.Set(tookNow, "+"); haulBig.color = Ui.Green; haulCap.text = (tookSpare ? L($"仓库现在空着 {Hauls.Free} 格", $"{Hauls.Free} free slots in your stash") : L("这一趟到手", "Earned this run")) + (tookLater > 0 ? L($"　　挂着的卖掉还能拿 {Ui.Num(tookLater)}", $"     {Ui.Num(tookLater)} more once listings sell") : ""); } haulGo.gameObject.SetActive(any); haulAlt.Rect.anchoredPosition = new Vector2(haulW - 22 - 300 - (any ? 344 : 0), -18); haulSum.rectTransform.sizeDelta = new Vector2(haulW - 26 - 380 - (haulAlt.gameObject.activeSelf ? 300 : 0), 100); var (l, s, _) = Haul.Sum(finds); int Of(Fate x) => finds.Where(f => f.fate == x).Sum(f => f.n); haulGo.label.text = Of(Fate.Sell) > 0 ? L($"按住，卖 {Of(Fate.Sell)} 件，到手 {Ui.Num(s)}", $"Hold: sell {Of(Fate.Sell)} for {Ui.Num(s)}") : Of(Fate.List) > 0 ? L($"按住，上架 {Of(Fate.List)} 件", $"Hold: list {Of(Fate.List)}") : L("按住，收回仓库", "Hold to store"); haulSum.text = !any ? (Hauls.Tight ? L($"仓库只剩 {Hauls.Free} 格，换下来的东西会掉进自提柜", $"Only {Hauls.Free} free stash slots. Swapped gear goes to the pickup locker") : L("都收拾好了", "All sorted")) : (sparing ? L($"仓库里 {finds.Count} 格是多出来的。任务、合成、升级、建造要用的都留了两倍", $"{finds.Count} spare stacks. Twice what quests, recipes, perks and builds need is kept") : L($"这一趟带回 {finds.Count} 件", $"{finds.Count} items brought back")) + "\n<size=80%>" + (Bridge.Open && Bridge.Eng.s.Due > 0 ? L($"摊位到账 {Ui.Num(Bridge.Eng.s.Due)}，一起领　　", $"Stall income {Ui.Num(Bridge.Eng.s.Due)}     ") : "") + L($"上架 {Of(Fate.List)} 件，卖掉约得 {Ui.Num(l)}　　卖商人 {Of(Fate.Sell)} 件，马上到手 {Ui.Num(s)}　　留下 {Of(Fate.Keep)} 件", $"List {Of(Fate.List)} for about {Ui.Num(l)}     Sell {Of(Fate.Sell)} now for {Ui.Num(s)}     Keep {Of(Fate.Keep)}") + "</size>"; haulGo.Primary(any);
        }
        private void PaintHaul(bool move)
        {
            haulCards.Clear(); foreach (Transform c in haulGrid) Destroy(c.gameObject); float full = haulW - 44, gap = 10; float room = ((RectTransform)haulGrid.parent.parent).sizeDelta.y; int most = Mathf.Max(6, Mathf.FloorToInt((full + gap) / 160)), cols = 6; int Pile(Fate x) => sparing ? finds.Where(f => f.fate == x).Select(f => f.id).Distinct().Count() : finds.Count(f => f.fate == x); int[] piles = { Pile(Fate.List), Pile(Fate.Sell), Pile(Fate.Keep) }; for (; cols < most; cols++) if (piles.Sum(c => c == 0 ? 0 : 52 + Mathf.CeilToInt(c / (float)cols) * ((full + gap) / cols * 1.08f)) <= room) break; float cell = (full + gap) / cols - gap, tall = cell * 1.08f, y = 0; int n = 0;
            foreach (var g in new[] { Fate.List, Fate.Sell, Fate.Keep })
            {
                var l = finds.Where(f => f.fate == g).OrderByDescending(f => g == Fate.List ? f.list : f.shop).ThenBy(f => f.id).GroupBy(f => sparing ? f.id : (object)f).Select(x => x.ToList()).OrderByDescending(x => x.Sum(f => g == Fate.List ? f.list : f.shop)).ToList(); /* 腾地方时同一种合成一张 */ if (l.Count == 0) continue; double sum = l.Sum(x => x.Sum(f => g == Fate.List ? f.list : g == Fate.Sell ? f.shop : 0)); var head = Ui.Label("head", haulGrid, (g == Fate.List ? L("上架交易行", "List on market") : g == Fate.Sell ? L("卖给商人", "Sell to merchants") : L("留下，放回仓库", "Keep in stash")) + $"　{l.Sum(x => x.Sum(f => f.n))}" + (sum > 0 ? "　" + Ui.Num(sum) : ""), 21, g == Fate.Keep ? Ui.Dim : Ui.Text, TextAlignmentOptions.Left, true); head.rectTransform.At(4, y, full, 34); y += 40;
                for (int i = 0; i < l.Count; i++)
                {
                    var pile = l[i]; var f = pile[0]; int sumN = pile.Sum(x => x.n); double sumList = pile.Sum(x => x.list), sumShop = pile.Sum(x => x.shop); var b = Ui.Button("haul", haulGrid, "", 18, () => { int free = Hauls.Stalls - finds.Count(x => x.fate == Fate.List) + pile.Count(x => x.fate == Fate.List); var to = Haul.Next(f, free); foreach (var x in pile) { if (to == Fate.List && free-- <= 0) break; x.fate = to; } PaintHaul(false); RefreshHaul(); }, 12); b.Rect.At(i % cols * (cell + gap), y + i / cols * (tall + gap), cell, tall); b.face.color = new Color(0.012f, 0.03f, 0.037f, 0.72f); var def = Bridge.Def(f.id); if (def != null) { var t = Ui.Img("tint", b.transform, Ui.Alpha(Ui.OfValue(def.value, def.quality), 0.055f), 12); t.rectTransform.Fill(); } var ic = Ui.Img("i", b.transform, Color.white, 0, Icon(f.id)); ic.preserveAspect = true; ic.rectTransform.At(16, 34, cell - 32, tall - 34 - 72);
                    TextMeshProUGUI Line(string s, float at, float size, Color c) { var x = Ui.Label("l", b.transform, s, size, c, TextAlignmentOptions.Left, true); x.rectTransform.At(10, at, cell - 18, 30); x.enableAutoSizing = true; x.fontSizeMin = 11; x.fontSizeMax = size; return x; } Line(Name(f.id) + (sumN > 1 ? " ×" + sumN : ""), 6, 21, Ui.Text); Line(g == Fate.List ? Ui.Num(sumList) : g == Fate.Sell ? Ui.Num(sumShop) : f.why != "" ? f.why : L("留下", "Keep"), tall - 66, 27, g == Fate.Keep ? Ui.Dim : Color.white); Line(g == Fate.List ? L("商人只给 ", "Merchant: ") + Ui.Num(sumShop) : g == Fate.Sell ? (f.canList && sumList > sumShop ? L("上架约 ", "Listing: ") + Ui.Num(sumList) : L("上架不划算", "Not worth listing")) : sumShop > 0 ? L("能卖 ", "Sells for ") + Ui.Num(sumShop) : "", tall - 34, 18, Ui.Dim);
                    var card = Body.Of(b).From(0, -26, 0.9f); foreach (var x in pile) haulCards[x] = card; if (move) { var m = card; m.Shut(); m.Show(0.018f * Mathf.Min(n, 24)); } n++;
                }
                y += Mathf.Ceil(l.Count / (float)cols) * (tall + gap) + 12;
            }
            haulGrid.sizeDelta = new Vector2(0, y);
        }
        private async UniTaskVoid Settle()
        {
            if (clearing || finds.Count == 0) return; clearing = true; haulGo.Primary(false); haulGo.label.text = L("正在处理…", "Working…"); try { long before = EconomyManager.Money; if (Bridge.Open && Bridge.Cashin() > 0) { cash.Set(EconomyManager.Money + EconomyManager.Cash); AudioManager.Post("UI/sell"); await UniTask.Delay(260, true); } var (listed, sold, bad) = await Hauls.Do(finds, f => { if (this == null || !open) return; cash.Set(EconomyManager.Money + EconomyManager.Cash); if (haulCards.TryGetValue(f, out var c) && c != null) { if (f.fate == Fate.Keep) c.From(0, -60, 0.8f); else c.From(haulW * 0.5f - ((RectTransform)c.transform).anchoredPosition.x * 0.4f, 160, 0.5f); c.Hide(); } if (f.fate == Fate.Sell) AudioManager.Post("UI/sell"); }); long got = EconomyManager.Money - before; tookNow = got; tookN = listed + sold; tookSpare = sparing; tookLater = listed > 0 ? finds.Where(f => f.fate == Fate.List).Sum(f => f.list) : 0; haulRoll.Set(0, "+", "", true); Say((sold > 0 ? L($"卖了 {sold} 件，到手 {got:N0}", $"Sold {sold} for {got:N0}") : L("收拾好了", "Sorted")) + (listed > 0 ? L($"，上架 {listed} 件", $", listed {listed}") : "") + (bad > 0 ? L($"，{bad} 件没办成，还在原处", $", {bad} failed and stay where they were") : ""), bad == 0); await UniTask.Delay(250, true); }
            catch (Exception e) { Debug.LogError("[Market] 清点：" + e); Say(L("出错了，没处理的还在原处", "Something went wrong. The rest is where it was")); } finally { clearing = false; haulSeen = null; haulGo.label.text = L("按住，照这样处理", "Hold to confirm"); if (open) Refresh(); }
        }
    }

    /// <summary>清点的游戏侧。卖商人走原版商人自己的收购，价钱、统计都是它的。</summary>
    internal static class Hauls
    {
        public static int Stalls => Bridge.Open ? Math.Max(0, Bridge.MaxListings - Bridge.Eng.s.listings.Count) : 0; private static Inventory Bag => CharacterMainControl.Main?.CharacterItem?.Inventory; private static int N(Item i) => i.Stackable ? i.StackCount : 1;
        /// <summary>背包里比上次出击时多出来的。混着自己带去那份的一叠不动。</summary>
        public static List<Item> Items()
        { var l = new List<Item>(); if (Bag == null || Kits.Last == null) return l; var had = Kits.Last.brought.ToDictionary(b => b.id, b => b.n); foreach (var i in Bag.Where(i => i != null)) { if (Kits.Stays(i) && !i.Tags.Contains("Key") && !i.Tags.Contains("SpecialKey") || i.Tags.Contains("Quest") || i.Sticky) continue; if (had.TryGetValue(i.TypeID, out var q) && q > 0) { had[i.TypeID] = q - N(i); continue; } l.Add(i); } return l; }
        /// <summary>这一趟换到身上的新装备有几件；清点不动它们。</summary>
        public static int Worn { get { var k = Kits.Last; var c = CharacterMainControl.Main?.CharacterItem; if (k == null || c == null) return 0; return c.Slots.Count(s => s != null && s.Content != null && !s.Content.Sticky && !k.worn.Any(p => p.slot == s.Key && p.item.id == s.Content.TypeID)); } }
        public static int Count { get { try { return Items().Count; } catch { return 0; } } }
        // ---- 腾地方：仓库里确定用不上的 ----
        private static Inventory Stash => PlayerStorage.Inventory; public static int Free { get { var s = Stash; return s == null ? 999 : Math.Max(0, s.Capacity - s.Count(i => i != null)); } } public static bool Tight => Free < 15;
        private static bool Locked(Item i) { var s = Stash; int at = s == null || i == null ? -1 : s.GetIndex(i); return at < 0 || s.IsIndexLocked(at); }
        /// <summary>每种东西以后一共用得上几个：每个合成配方做一次、没点亮的升级、没做完的任务（没接到的也算）、没建满的建造。读不出来就抛出去，宁可什么都不挑。</summary>
        internal static Dictionary<int, long> Uses()
        {
            var s = new Dictionary<int, long>(); void Add(int id, long n) { if (id > 0) s[id] = (s.TryGetValue(id, out var h) ? h : 0) + Math.Max(1, n); } void Cost(Cost c, int times = 1) { if (c.items != null) foreach (var i in c.items) Add(i.id, i.amount * times); }
            foreach (var f in CraftingFormulaCollection.Instance.Entries) Cost(f.cost); foreach (var t in UnityEngine.Object.FindObjectsOfType<Duckov.PerkTrees.PerkTree>(true)) foreach (var p in t.Perks) if (p != null && !p.Unlocked && p.Requirement != null) Cost(p.Requirement.cost);
            foreach (var i in Duckov.Buildings.BuildingDataCollection.Instance.Infos) if (!i.ReachedAmountLimit) Cost(i.cost, Math.Max(1, i.maxAmount - i.CurrentAmount));
            var ask = typeof(Duckov.Quests.Tasks.SubmitItems).GetField("requiredAmount", BindingFlags.Instance | BindingFlags.NonPublic); var done = new HashSet<int>(Duckov.Quests.QuestManager.Instance.HistoryQuests.Where(q => q != null).Select(q => q.ID)); foreach (var q in Duckov.Quests.QuestCollection.Instance) if (q != null && !done.Contains(q.ID)) { Add(q.RequiredItemID, q.RequiredItemCount); foreach (var t in q.Tasks) if (t is Duckov.Quests.Tasks.SubmitItems b) Add(b.ItemTypeID, (int)ask.GetValue(b)); } return s;
        }
        /// <summary>用得上的留两倍，多出来的才挑。只挑材料、配件、子弹；上锁的、第一次见的、橙色以上的、存过的配装里有的、你的枪能用的，都不挑。</summary>
        public static List<Item> Spare()
        {
            var l = new List<Item>(); if (Stash == null || !Bridge.Open) return l; var uses = Uses(); var used = new HashSet<int>(); foreach (var k in Kits.Sorties.Concat(Kits.Saved)) { foreach (var p in k.worn) foreach (var g in p.item.Tree()) used.Add(g.id); foreach (var b in k.bag) used.Add(b.id); } var guns = Bridge.Guns(); var cal = new HashSet<string>(guns.Select(g => g.caliber)); foreach (var g in guns) used.UnionWith(Bridge.Fits(g.id));
            foreach (var g in Stash.Where(i => i != null).GroupBy(i => i.TypeID))
            {
                var d = Bridge.Def(g.Key); if (d == null || used.Contains(g.Key) || d.Precious || g.Key == EconomyManager.CashItemID || !Core.Spare.May(Ui.Rank(d.value, d.quality), Kits.Seen(g.Key))) continue; var k = Kinds.Of(d); if (!(k.group == "stuff" && k.sub != "totem" || k.group == "acc" || k.group == "ammo" && !cal.Contains(d.caliber))) continue;
                var all = g.ToList(); bool Fixed(Item i) => i.Sticky || Kits.Stays(i) || i.Tags.Contains("Quest") || !i.CanBeSold || i.NeedInspection || Locked(i) || i.Inventory != null && i.Inventory.Any(x => x != null); foreach (int at in Core.Spare.Pick(all.Select(i => (N(i), Fixed(i))).ToList(), uses.TryGetValue(g.Key, out var need) ? need : 0)) l.Add(all[at]);
            }
            return l;
        }
        private static StockShop Shop() => UnityEngine.Object.FindObjectsOfType<StockShop>().Where(s => s != null && (bool?)typeof(StockShop).GetField("returnCash", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(s) != true).OrderByDescending(s => s.sellFactor).FirstOrDefault();
        public static List<Find> Read(List<Item> items)
        {
            var shop = Shop(); var cal = new HashSet<string>(Bridge.Guns().Select(g => g.caliber)); var l = new List<Find>(); foreach (var i in items)
            {
                var f = new Find { id = i.TypeID, n = N(i), tag = i }; var d = Bridge.Def(i.TypeID); f.canSell = i.CanBeSold && shop != null; f.shop = f.canSell ? shop.ConvertPrice(i, true) : 0; f.canList = Bridge.Blocked(i) == null; if (f.canList) { var g = Bridge.Pack(i); f.list = Engine.Net(Bridge.Eng.Fill(g), g.n); if (Bridge.Careful(g)) { f.need = true; f.why = Bridge.Eng.wanted.Contains(i.TypeID) ? Ui.L("任务或建造要", "Quest or build") : Ui.L("钥匙先留着", "Keep keys"); } }
                if (!f.need && d != null) { var k = Kinds.Of(d); if (k.group == "key") { f.need = true; f.why = Ui.L("钥匙先留着", "Keep keys"); } else if (k.group == "ammo" && cal.Contains(d.caliber)) { f.need = true; f.why = Ui.L("你的枪能用", "Fits your gun"); } else if (k.sub == "heal") { f.need = true; f.why = Ui.L("药留着用", "Healing"); } } l.Add(f);
            }
            return l;
        }
        /// <summary>一件件办，办一件动一次钱。中途离开基地就停，没办的留在背包里。</summary>
        public static async UniTask<(int listed, int sold, int bad)> Do(List<Find> all, Action<Find> each)
        {
            int listed = 0, sold = 0, bad = 0; using var hush = new Kits.Hush(); var shop = Shop(); var sell = typeof(StockShop).GetMethod("Sell", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(Item) }, null);
            int wait = Mathf.Clamp(900 / Math.Max(1, all.Count), 25, 90); foreach (var f in all.OrderBy(f => f.fate == Fate.Sell ? 0 : f.fate == Fate.List ? 1 : 2).ThenBy(f => f.shop)) { if (!Bridge.InBase) break; await UniTask.Delay(wait, true); var i = f.tag as Item; bool stored = i != null && Stash != null && i.InInventory == Stash; if (i == null || i.InInventory != Bag && !stored || N(i) != f.n || stored && f.fate != Fate.Keep && Locked(i)) { bad++; continue; } if (f.fate == Fate.Keep && stored) { each(f); continue; } if (f.fate == Fate.Keep) { ItemUtilities.SendToPlayerStorage(i); each(f); continue; } if (f.fate == Fate.List) { if (Bridge.List(i, f.n, Bridge.Eng.Fill(Bridge.Pack(i))) == null) { listed += f.n; each(f); } else bad++; continue; } for (int w = 0; w < 60 && shop != null && shop.Busy; w++) await UniTask.Yield(); if (shop == null || sell == null || !i.CanBeSold) { bad++; continue; } await (UniTask)sell.Invoke(shop, new object[] { i }); sold += f.n; each(f); }
            Bridge.Dirty(); return (listed, sold, bad);
        }
    }
}
