using System;
using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.Economy;
using Duckov.UI;
using ItemStatsSystem;
using Market.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>
    /// 交易行界面。是游戏的一个 View：打开时停住角色、Esc 关闭，分屏时由「本地多人」缩进打开者自己的画面。
    /// 尺寸都按自己这块框的大小算，窄到 1280 也排得下。
    /// </summary>
    public sealed partial class MarketView : View
    {
        internal static MarketView Instance; private CanvasGroup group; private RectTransform root, page, buy, sell; private Vector2 built; private Roll cash; private Btn tabBuy, tabSell; private TextMeshProUGUI locked, toast; private float toastUntil; private bool selling, stale; private float nextPoll;
        private static string L(string zh, string en) => Ui.L(zh, en);

        internal static MarketView Create()
        {
            var shop = Duckov.Economy.UI.StockShopView.Instance; if (shop == null) return null; var words = shop.GetComponentsInChildren<TextMeshProUGUI>(true); Ui.Font = words.Select(t => t.font).FirstOrDefault(f => f != null); if (Ui.GlassMat == null) Ui.GlassMat = Resources.FindObjectsOfTypeAll<LeTai.Asset.TranslucentImage.TranslucentImage>().Where(g => g.gameObject.scene.IsValid()).Select(g => g.material).FirstOrDefault(m => m != null);
            var go = new GameObject("MarketView", typeof(RectTransform)); go.SetActive(false); go.layer = shop.gameObject.layer; var r = (RectTransform)go.transform; r.SetParent(shop.transform.parent, false); r.Fill(); r.SetSiblingIndex(shop.transform.GetSiblingIndex()); var v = go.AddComponent<MarketView>(); v.root = r; Instance = v; go.SetActive(true); return v;
        }
        protected override void Awake() { group = gameObject.AddComponent<CanvasGroup>(); page = Ui.Node("page", transform).Fill(); page.gameObject.SetActive(false); base.Awake(); Bridge.Changed += Stale; }
        protected override void OnDestroy() { Bridge.Changed -= Stale; UIInputManager.OnNextPage -= Next; UIInputManager.OnPreviousPage -= Previous; if (Instance == this) Instance = null; base.OnDestroy(); }
        private void Stale() => stale = true;

        internal static void Show(bool sellPage = false) { if (Instance == null || !Bridge.InBase) return; Instance.kitting = Instance.hauling = false; Instance.selling = sellPage; Instance.Open(); }
        /// <summary>测试用：不为空时记下打开每一步花了多少毫秒。</summary>
        internal static List<string> Marks = null; private static readonly System.Diagnostics.Stopwatch markAt = new System.Diagnostics.Stopwatch(); private static void Mark(string what) { if (Marks == null) return; if (what != "") Marks.Add(what + " " + markAt.Elapsed.TotalMilliseconds.ToString("0")); markAt.Restart(); }
        protected override void OnOpen() { Mark(""); base.OnOpen(); Mark("原版打开"); try { if (Bridge.Eng != null && Bridge.Error == null) Bridge.Sync(true); Mark("行情"); if (you.Count == 0) you = Bridge.ForYou(); else youLate = 2; Mark("适合你"); } catch (Exception e) { Debug.LogError("[Market] " + e); } picked = null; card = null; Land(); Mark("落点"); UIInputManager.OnNextPage += Next; UIInputManager.OnPreviousPage += Previous; entered = false; group.alpha = 0; page.gameObject.SetActive(true); Mark("激活"); group.blocksRaycasts = true; Typing(false); }
        protected override void OnClose() { base.OnClose(); UIInputManager.OnNextPage -= Next; UIInputManager.OnPreviousPage -= Previous; group.alpha = 0; group.blocksRaycasts = false; page.gameObject.SetActive(false); Typing(false); Bridge.Flush(); }

        /// <summary>回到基地、还没人打开时先备好「买」这一页，一帧只做一步。这样第一次点开也不用等。</summary>
        internal const int Warmed = 14; private int warm; /* 每一步最长花了多少毫秒，测试看 */ internal static readonly double[] WarmCost = new double[Warmed]; private void Warm()
        {
            if (!Bridge.InBase || !Bridge.Open || !LevelManager.AfterInit || root.rect.width < 100) return; var en = Bridge.Eng; if (warm >= Warmed) { if (builtZh == Ui.Zh && builtFor == en) return; warm = 0; }
            if (warm < 9) group.alpha = 0; group.blocksRaycasts = false; if (!page.gameObject.activeSelf) page.gameObject.SetActive(true); // 透明着、点不到；不激活的话字宽量不出来
            if (warm == 0) { if (built == Vector2.zero || builtFor != en || builtZh != Ui.Zh) Rebuild(root.rect.size); warm = 1; } else if (warm == 1) { if (!madeLeft) BuildLeft(pageW, pageH, pageSlim); warm = 2; } else if (warm == 2) { if (!madeBuy) BuildBuy(pageW, pageH, pageSlim); warm = 3; } else if (warm == 3) { if (Scout(en)) warm = 4; } else if (warm == 4) { you = Bridge.ForYou(); warm = 5; } else if (warm == 5) { guns = Bridge.Guns(); if (cards.Grow(5)) warm = 6; } else if (warm == 6) { picked = null; detail.gameObject.SetActive(false); RefreshShelf(en); warm = 7; } else if (warm == 7) { RefreshHint(en); warm = 8; }
            // 全透明时引擎不画，第一次露面就要补画。所以每一页都先用看不出来的淡度画一帧
            else if (warm == 8) { group.alpha = 0.004f; warm = 9; } else if (warm == 9) { buy.gameObject.SetActive(false); sell.gameObject.SetActive(true); if (!madeSell) { madeSell = true; BuildSell(pageW, pageH, pageSlim); } RefreshSell(); warm = 10; }
            else if (warm == 10 && KitView.Can) { sell.gameObject.SetActive(false); haulPage.gameObject.SetActive(true); if (!madeHaul) { madeHaul = true; BuildHaul(pageW, pageH, pageSlim); } RefreshHaul(); warm = 13; } /* 用整页的配装时，这里的页签不用备 */ else if (warm == 10) { sell.gameObject.SetActive(false); kitPage.gameObject.SetActive(true); if (!madeKit) { madeKit = true; BuildKit(pageW, pageH, pageSlim); } warm = 11; } else if (warm == 11) { RefreshKit(); warm = 12; } else if (warm == 12) { kitPage.gameObject.SetActive(false); haulPage.gameObject.SetActive(true); if (!madeHaul) { madeHaul = true; BuildHaul(pageW, pageH, pageSlim); } RefreshHaul(); warm = 13; }
            else { haulPage.gameObject.SetActive(false); buy.gameObject.SetActive(true); group.alpha = 0; page.gameObject.SetActive(false); warm = Warmed; }
        }
        private void Update()
        {
            if (!open) { try { if (warm < Warmed) { int step = warm; markAt.Restart(); Warm(); if (step < WarmCost.Length) WarmCost[step] = Math.Max(WarmCost[step], markAt.Elapsed.TotalMilliseconds); } else Warm(); } catch (Exception e) { warm = Warmed; group.alpha = 0; page.gameObject.SetActive(false); Debug.LogError("[Market] 预备界面 " + e); } return; } if (Bridge.Open && !selling && !kitting && !hauling) Scout(Bridge.Eng); group.alpha = Mathf.MoveTowards(group.alpha, 1, Time.unscaledDeltaTime * 8); var size = root.rect.size; if (size != built || builtZh != Ui.Zh || builtFor != Bridge.Eng) { Mark(""); Rebuild(size); Mark("骨架"); } if (!entered) { Mark(""); Enter(); Mark("填内容"); } if (youLate > 0 && --youLate == 0) { var fresh = Bridge.ForYou(); guns = Bridge.Guns(); if (fresh.Count != you.Count || fresh.Any(x => !you.TryGetValue(x.Key, out var o) || o != x.Value)) { you = fresh; resort = true; stale = true; } }
            if (toast != null) toast.transform.parent.GetComponent<CanvasGroup>().alpha = Mathf.Clamp01((toastUntil - Time.unscaledTime) * 4); if (Time.unscaledTime > nextPoll) { nextPoll = Time.unscaledTime + 1; stale = true; } bool typing = search != null && search.isFocused || card != null && card.Typing; Typing(typing); Pad(); if (stale) { stale = false; Refresh(); }
        }
        /// <summary>打字时先关掉「背包」快捷键，免得按到它把界面关了。</summary>
        private static bool typingNow; internal static void Typing(bool on) { if (on == typingNow) return; typingNow = on; var a = GameManager.MainPlayerInput != null ? GameManager.MainPlayerInput.actions.FindAction("UI_Inventory") : null; if (a == null) return; if (on) a.Disable(); else a.Enable(); }
        /// <summary>每一页第一次打开时说一句话，只说一次。</summary>
        private void Hello(int page)
        {
            const string key = "Market_Hello"; int seen; try { seen = Duckov.Options.OptionsManager.Load(key, 0); } catch { return; } if ((seen & 1 << page) != 0) return; Duckov.Options.OptionsManager.Save(key, seen | 1 << page); Say(page == 0 ? L("想卖东西不用来这里，在仓库里右键就行", "To sell, just right-click an item in your stash") : page == 1 ? L("卖掉的钱和退回来的东西，都在这里领", "Collect your money and returned items here") : page == 2 ? L("每次出击自动记一套，死了点一下就能穿回来", "Each raid is saved. Die, click once, gear up again") : L("点一件换一堆，满意了按住右上角", "Tap an item to move it, then hold the top-right button")); toastUntil = Time.unscaledTime + 6;
        }
        private void Say(string text, bool ok = false) { ((RectTransform)toast.transform.parent).anchoredPosition = new Vector2(0, hauling ? 172 : kitting ? 122 : 26); /* 不压住底下的总价和按钮 */ toast.text = text; toast.color = ok ? Ui.Green : Ui.Text; toastUntil = Time.unscaledTime + 2.2f; }

        // ---- 骨架 ----
        // 界面留着重用：大小、语言、存档变了才重建；每一页第一次用到时才建，没看的页不花时间
        private int youLate; /* 先用上次的「适合你」，露面后再更新 */ private bool entered, builtZh, madeBuy, madeSell, madeKit, madeHaul; private Engine builtFor; private float pageW, pageH; private bool pageSlim;
        /// <summary>现在要看的这一页还没建就建出来。</summary>
        private void Need()
        {
            if (kitting) { if (!madeKit) { madeKit = true; BuildKit(pageW, pageH, pageSlim); } } else if (hauling) { if (!madeHaul) { madeHaul = true; BuildHaul(pageW, pageH, pageSlim); } } else if (!Bridge.Open) return; else if (selling) { if (!madeSell) { madeSell = true; BuildSell(pageW, pageH, pageSlim); } } else if (!madeBuy) { Mark(""); BuildBuy(pageW, pageH, pageSlim); Mark("建买页"); }
        }
        /// <summary>每次打开都从干净的样子开始：搜索清空、菜单收起、各页重新算一遍。</summary>
        private void Enter()
        {
            entered = true; find = ""; if (search != null) search.SetTextWithoutNotify(""); if (sortMenu != null) sortMenu.gameObject.SetActive(false); toastUntil = 0; kitSeen = haulSeen = nextSeen = null; gapOpen = 0; tookN = 0; sparing = false; bool extra = Bridge.Extra; if (extra) kitting = hauling = false; /* 配装只认玩家 1 身上的东西 */ tabKit.gameObject.SetActive(!extra); tabHaul.gameObject.SetActive(!extra); if (kitting) TurnKit(); else if (hauling) TurnHaul(); else Turn(selling);
        }
        private void Rebuild(Vector2 size)
        {
            built = size; builtZh = Ui.Zh; builtFor = Bridge.Eng; entered = madeLeft = madeBuy = madeSell = madeKit = madeHaul = false; chips = kinds = null; sortMenu = null; cats.Clear(); foreach (Transform c in page) Destroy(c.gameObject); cards = null; table = null; search = null; find = ""; float w = Mathf.Min(size.x - 56, 2240), h = Mathf.Min(size.y - (size.y > 1200 ? 150 : 48), 1260), x = (size.x - w) / 2, y = (size.y - h) / 2; bool slim = w < 1700;
            var veil = Ui.Img("veil", page, new Color(0.01f, 0.03f, 0.04f, 0.42f)); veil.raycastTarget = true; veil.rectTransform.Fill(-40, -40, -40, -40); var box = Ui.Node("box", page).At(x, y, w, h); float top = 84;
            var title = Ui.Label("title", box, L("交易行", "Market"), 46, Color.white, TextAlignmentOptions.Left, true); title.rectTransform.At(4, 0, slim ? 190 : 240, 64); float tx = slim ? 190 : 200; tabBuy = Ui.Button("buy", box, L("买", "Buy"), 28, () => Turn(false)); tabBuy.Rect.At(tx, 4, 100, 56); tabSell = Ui.Button("sell", box, L("我的上架", "My listings"), 26, () => Turn(true)); tabSell.Rect.At(tx + 108, 4, 176, 56); tabKit = Ui.Button("kit", box, L("配装", "Loadouts"), 26, TurnKit); tabKit.Rect.At(tx + 292, 4, 112, 56); tabHaul = Ui.Button("haul", box, L("清点", "Sort loot"), 26, TurnHaul); tabHaul.Rect.At(tx + 412, 4, 112, 56); foreach (var t in new[] { tabSell, tabKit, tabHaul }) { t.label.enableAutoSizing = true; t.label.fontSizeMin = 16; t.label.fontSizeMax = 26; }
            var close = Ui.Button("close", box, "×", 38, Close); close.Rect.At(w - 60, 4, 60, 56); var money = Ui.Img("cash", box, Ui.Field, 12); money.rectTransform.At(w - 60 - 14 - 270, 4, 270, 56); var ml = Ui.Label("l", money.transform, L("余额", "Funds"), 20, Ui.Dim); ml.rectTransform.Fill(18, 0, 0, 0); var mv = Ui.Label("v", money.transform, "", 28, Color.white, TextAlignmentOptions.Right, true); mv.rectTransform.Fill(76, 0, 18, 0); cash = Roll.On(mv);
            var body = Ui.Node("body", box).At(0, top, w, h - top); buy = Ui.Node("buyPage", body).Fill(); sell = Ui.Node("sellPage", body).Fill(); kitPage = Ui.Node("kitPage", body).Fill(); haulPage = Ui.Node("haulPage", body).Fill(); pageW = w; pageH = h - top; pageSlim = slim;
            locked = Ui.Label("locked", body, "", 34, Ui.Text, TextAlignmentOptions.Center, true); locked.enableWordWrapping = true; locked.rectTransform.Fill(60, 0, 60, 0);
            var tip = Ui.Glass("toast", box, 14); tip.raycastTarget = false; tip.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false; var tr = tip.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0); tr.pivot = new Vector2(0.5f, 0); tr.anchoredPosition = new Vector2(0, 26); tr.sizeDelta = new Vector2(Mathf.Min(760, w - 80), 64); toast = Ui.Label("t", tip.transform, "", 25, Ui.Text, TextAlignmentOptions.Center, true); toast.enableAutoSizing = true; toast.fontSizeMin = 18; toast.fontSizeMax = 25; toast.rectTransform.Fill(20, 0, 20, 0); toastUntil = 0;
        }
        private void Turn(bool toSell) { kitting = hauling = false; tabKit.Select(false); tabHaul.Select(false); selling = toSell; tabBuy.Select(!toSell); tabSell.Select(toSell); Refresh(); }
        private void Refresh()
        {
            if (toast == null || !entered || Bridge.Eng == null && Bridge.Error == null) return; cash.Set(EconomyManager.Money + EconomyManager.Cash); bool ok = Bridge.Open; kitPage.gameObject.SetActive(kitting); haulPage.gameObject.SetActive(hauling); bool other = kitting || hauling; buy.gameObject.SetActive(ok && !selling && !other); sell.gameObject.SetActive(ok && selling && !other); locked.gameObject.SetActive(!ok && !other); Need(); if (kitting) { RefreshKit(); Hello(2); return; } if (hauling) { RefreshHaul(); Hello(3); return; }
            if (!ok) { locked.text = Bridge.Error != null ? L("交易行的记录文件读不出来，先停用，原来的记录没有动。\n详情看 Player.log", "Market records can't be read, so the market is closed. Nothing was overwritten.\nSee Player.log") : L($"{Engine.NeedLevel} 级开放，现在 {EXPManager.Level} 级", $"Opens at level {Engine.NeedLevel}. You are level {EXPManager.Level}"); return; } if (selling) RefreshSell(); else RefreshBuy(); Hello(selling ? 1 : 0);
        }
        internal static string Name(int id) => ItemAssetsCollection.GetMetaData(id).DisplayName; internal static Sprite Icon(int id) => ItemAssetsCollection.GetMetaData(id).icon; internal static Color Rare(Entry e) => Ui.OfValue(e.def.value, e.def.quality);
        internal static string When(double hours) => double.IsInfinity(hours) ? L("这个价没人买", "No one will pay this") : hours <= 5 ? L("很快就能卖掉", "Sells fast") : hours <= 12 ? L("大约打一局能卖掉", "Sells in about 1 raid") : L($"大约打 {Math.Round(hours / Engine.RaidHours)} 局能卖掉", $"Sells in about {Math.Round(hours / Engine.RaidHours)} raids");

        // ---- 买 ----
        private Grid cards; private TMP_InputField search; private bool byDur; private Dictionary<int, (int order, string why)> you = new Dictionary<int, (int, string)>(); private Chart chart; private TextMeshProUGUI cSay, cStat, cHi, cLo, wPrice; private Btn wBtn; private RectTransform wBox; private Btn durBtn; private Entry picked; private int qty = 1; private TextMeshProUGUI empty, dName, dInfo, dCompare, dMarket, qtyText; private Image dIcon, dTint; private RectTransform detail, qtyBox; private readonly List<OfferRow> rows = new List<OfferRow>(); private RectTransform rowBody;
        private sealed class OfferRow { public RectTransform r; public TextMeshProUGUI who, parts, dur, each; public Btn buy; public Offer o; }
        // 分左右两半建，回基地预备时一帧建一半
        private bool madeLeft; private void BuildLeft(float w, float h, bool slim) { madeLeft = true; float lw = Mathf.Round(w * (slim ? 0.53f : 0.6f)); BuildShelf(Ui.Glass("goods", buy).rectTransform.At(0, 0, lw, h), lw, h, slim); }
        private void BuildBuy(float w, float h, bool slim)
        {
            madeBuy = true; if (!madeLeft) BuildLeft(w, h, slim); float lw = Mathf.Round(w * (slim ? 0.53f : 0.6f)), rw = w - lw - 16; var right = Ui.Glass("detail", buy).rectTransform.At(lw + 16, 0, rw, h); rows.Clear();

            BuildHint(right, rw, h); detail = Ui.Node("d", right).Fill(); float iw = slim ? 120 : 150; dTint = Ui.Img("tint", detail, Color.clear, 14); dTint.rectTransform.At(22, 22, iw, iw); dIcon = Ui.Img("icon", dTint.transform, Color.white); dIcon.preserveAspect = true; dIcon.rectTransform.Fill(12, 12, 12, 12);
            float tx = 22 + iw + 20, tw = rw - tx - 20; dName = Ui.Label("n", detail, "", 32, Color.white, TextAlignmentOptions.Left, true); dName.rectTransform.At(tx, 20, tw, 42); dMarket = Ui.Label("m", detail, "", 22, Ui.Text); dMarket.rectTransform.At(tx, 62, tw, 32); dCompare = Ui.Label("c", detail, "", 22, Ui.Dim); dCompare.rectTransform.At(tx, 94, tw, 32); dInfo = Ui.Label("i", detail, "", 20, Ui.Dim); if (slim) dInfo.gameObject.SetActive(false); dInfo.rectTransform.At(tx, 128, tw, 32);
            float ry = 22 + iw + 14, ch = h < 850 ? 84 : 150; cSay = Ui.Label("say", detail, "", 24, Color.white, TextAlignmentOptions.Left, true); cSay.rectTransform.At(24, ry, rw * 0.34f, 34); cStat = Ui.Label("stat", detail, "", 19, Ui.Dim, TextAlignmentOptions.Right); cStat.rectTransform.At(24 + rw * 0.34f, ry, rw * 0.66f - 46, 34); ry += 42;
            var cr = Ui.Node("chart", detail).At(24, ry, rw - 48, ch); chart = cr.gameObject.AddComponent<Chart>(); chart.raycastTarget = false; cHi = Ui.Label("hi", cr, "", 19, Ui.Dim, TextAlignmentOptions.Center); cLo = Ui.Label("lo", cr, "", 19, Ui.Dim, TextAlignmentOptions.Center); foreach (var t in new[] { cHi, cLo }) { t.rectTransform.anchorMin = t.rectTransform.anchorMax = Vector2.one * 0.5f; t.rectTransform.sizeDelta = new Vector2(110, 24); } ry += ch + 14;
            wBtn = Ui.Button("watch", detail, "", 21, () => { if (Bridge.Watching(picked.Id) != null) Bridge.Unfollow(picked.Id); else Bridge.Follow(picked.Id, Bridge.Eng.Mean(picked) * 0.9); RefreshBuy(); }, 10); wBtn.Rect.At(22, ry, 150, 46); wBox = Ui.Node("target", detail).At(184, ry, rw - 206, 46); wPrice = Ui.Label("p", wBox, "", 22, Ui.Text); wPrice.rectTransform.At(4, 0, rw - 206 - 120, 46); void Shift(double k) { var x = Bridge.Watching(picked.Id); if (x == null) return; Bridge.Follow(picked.Id, k > 1 ? Math.Max(x.price + Engine.Grain(picked, x.price), x.price * k) : Math.Min(x.price - Engine.Grain(picked, x.price), x.price * k)); RefreshBuy(); } var wm = Ui.Button("-", wBox, "−", 27, () => Shift(0.95), 10); wm.Rect.At(rw - 206 - 108, 0, 50, 46); var wp = Ui.Button("+", wBox, "+", 27, () => Shift(1.05), 10); wp.Rect.At(rw - 206 - 50, 0, 50, 46); ry += 58; var rh = Ui.Label("h", detail, L("在售", "For sale"), 24, Ui.Text, TextAlignmentOptions.Left, true); rh.rectTransform.At(24, ry, 160, 48); durBtn = Ui.Button("dur", detail, "", 20, () => { byDur = !byDur; RefreshBuy(); }, 10); durBtn.Rect.At(rw - 20 - 170, ry, 170, 46);
            qtyBox = Ui.Node("qty", detail).At(rw - 20 - 170 - 12 - 200, ry, 200, 46); var minus = Ui.Button("-", qtyBox, "−", 28, () => Qty(-1), 10); minus.Rect.At(0, 0, 50, 46); qtyText = Ui.Label("q", qtyBox, "", 24, Color.white, TextAlignmentOptions.Center, true); qtyText.rectTransform.At(50, 0, 100, 46); var plus = Ui.Button("+", qtyBox, "+", 28, () => Qty(1), 10); plus.Rect.At(150, 0, 50, 46); ry += 58;
            var listBox = Ui.Node("rows", detail).At(20, ry, rw - 40, h - ry - 16); Grid.List(listBox, out _, out rowBody);
            for (int i = 0; i < 6; i++)
            {
                var row = new OfferRow(); var bg = Ui.Img("row", rowBody, Ui.Field, 12); row.r = bg.rectTransform.At(0, i * 98, rw - 40, 90); float bw = slim ? 156 : 190, inner = rw - 40 - bw - 50; row.who = Ui.Label("w", row.r, "", 22, Ui.Text, TextAlignmentOptions.Left, true); row.who.rectTransform.At(18, 10, inner * 0.56f, 34); row.parts = Ui.Label("p", row.r, "", 19, Ui.Dim); row.parts.rectTransform.At(18, 46, inner * 0.56f, 30); row.each = Ui.Label("e", row.r, "", 27, Color.white, TextAlignmentOptions.Right, true); row.each.rectTransform.At(18 + inner * 0.56f, 8, inner * 0.44f, 38); row.dur = Ui.Label("d", row.r, "", 19, Ui.Dim, TextAlignmentOptions.Right); row.dur.rectTransform.At(18 + inner * 0.56f, 46, inner * 0.44f, 30);
                row.buy = Ui.Button("buy", row.r, "", 23, () => BuyRow(row)); row.buy.Rect.At(rw - 40 - bw - 10, 14, bw, 62); rows.Add(row);
            }
        }
        private int Step => picked == null || picked.def.stack <= 1 ? 1 : picked.cat == "ammo" ? 10 : 1; private int Most => picked == null ? 1 : Math.Max(1, Bridge.Eng.Offers(picked, Ui.Zh).Select(o => o.left).DefaultIfEmpty(1).Max());
        private void Qty(int d) { int to = qty + d * Step; if (d > 0 && qty == 1 && Step > 1) to = Step; qty = Mathf.Clamp(to, 1, Most); RefreshBuy(); }
        private void BuyRow(OfferRow row) { if (row.o == null) return; int n = Mathf.Min(qty, row.o.left); var name = Name(row.o.id); var why = Bridge.Buy(row.o, n); Say(why ?? L($"买到 {name}" + (n > 1 ? " ×" + n : ""), $"Bought {name}" + (n > 1 ? " ×" + n : "")), why == null); if (why == null) AudioManager.Post("UI/buy"); Refresh(); }
        /// <summary>折算成全新的价：旧货加上修理费再和商人比，免得破东西显得很便宜。</summary>
        private static double Whole(Entry e, Offer o) => Engine.Whole(e, o.price, o.dur);
        /// <summary>和商人比。商人不卖这种东西时返回空。</summary>
        private static string Versus(Entry e, double price, out Color c)
        { c = Ui.Dim; if (double.IsInfinity(e.Shop)) return null; int p = (int)Math.Round((price / e.Shop - 1) * 100); c = p <= 0 ? Ui.Green : Ui.Amber; return p == 0 ? L("和商人一样", "Same as merchants") : p < 0 ? L($"比商人便宜 {-p}%", $"{-p}% below merchants") : L($"比商人贵 {p}%", $"{p}% above merchants"); }
        private void RefreshBuy()
        {
            var en = Bridge.Eng; RefreshShelf(en); bool has = picked != null; detail.gameObject.SetActive(has); RefreshHint(en); if (!has) return;
            var e = picked; var offers = en.Offers(e, Ui.Zh); if (byDur) offers = offers.OrderByDescending(o => o.dur).ThenBy(o => o.price).ToList(); dIcon.sprite = Icon(e.Id); dTint.color = Ui.Alpha(Rare(e), 0.1f); dName.text = Name(e.Id); double market = en.Mean(e); dMarket.text = L("均价 ", "Average ") + Ui.Num(market) + (en.wanted.Contains(e.Id) ? L("　任务或建造正需要", "   Needed for a quest or build") : ""); double low = offers.Where(o => o.parts.Length == 0).Select(o => Whole(e, o)).DefaultIfEmpty(market).Min(); var vs = Versus(e, low, out var col); dCompare.text = vs == null ? L("商人不卖", "Not sold by merchants") : L($"商人卖 {Ui.Num(e.Shop)}，", $"Merchants: {Ui.Num(e.Shop)}. ") + vs; dCompare.color = col; dInfo.text = ItemAssetsCollection.GetMetaData(e.Id).Description.Replace("\n", " ");
            var hist = en.History(e); double avg = hist.Average(); int off = (int)Math.Round((hist[hist.Length - 1] / avg - 1) * 100); cSay.text = Trend(off); cSay.color = off <= -3 ? Ui.Green : off >= 3 ? Ui.Amber : Ui.Text; cStat.text = L($"七日均价 {Ui.Num(avg)}　最高 {Ui.Num(hist.Max())}　最低 {Ui.Num(hist.Min())}", $"7-day avg {Ui.Num(avg)}   High {Ui.Num(hist.Max())}   Low {Ui.Num(hist.Min())}"); chart.color = off <= -3 ? Ui.Green : off >= 3 ? Ui.Amber : Ui.Text; chart.Set(hist); Mark(cHi, hist, Array.IndexOf(hist, hist.Max()), 15); Mark(cLo, hist, Array.IndexOf(hist, hist.Min()), -15);
            var wt = Bridge.Watching(e.Id); wBtn.label.text = wt != null ? L("取消关注", "Unwatch") : L("关注", "Watch"); wBtn.Select(wt != null); wBox.gameObject.SetActive(wt != null); if (wt != null) wPrice.text = L($"降到 {Ui.Num(wt.price)} 提醒我", $"Alert me at {Ui.Num(wt.price)}") + (wt.told ? L("（已经到了）", " (reached)") : "");
            bool many = offers.Any(o => o.left > 1); qtyBox.gameObject.SetActive(many); if (!many) qty = 1; qty = Mathf.Clamp(qty, 1, Math.Max(1, offers.Select(o => o.left).DefaultIfEmpty(1).Max())); qtyText.text = qty.ToString(); durBtn.gameObject.SetActive(e.def.dur > 0); durBtn.label.text = byDur ? L("按耐久排", "By condition") : L("按价格排", "By price"); long funds = EconomyManager.Money + EconomyManager.Cash; rowBody.sizeDelta = new Vector2(0, offers.Count * 98);
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i]; bool on = i < offers.Count; row.r.gameObject.SetActive(on); row.o = on ? offers[i] : null; if (!on) continue; var o = row.o; int n = Mathf.Min(qty, o.left); long total = Engine.Total(o.price, n); row.who.text = o.seller; double hrs = o.until - en.s.clock; row.parts.text = o.parts.Length > 0 ? L("带 ", "With ") + string.Join(L("、", ", "), o.parts.Select(Name)) : o.left > 1 ? L($"还有 {o.left} 个", $"{o.left} left") : hrs < 2.5 ? L("快卖完了", "Going soon") : "";
                row.each.text = Ui.Num(o.price); row.dur.text = e.def.dur > 0 ? L("耐久 ", "Condition ") + Math.Round(o.dur * 100) + "%" : ""; row.dur.color = o.dur < 0.6 ? Ui.Amber : Ui.Dim; row.buy.label.text = n > 1 ? L($"买 {n} 个\n", $"Buy {n}\n") + Ui.Num(total) : L("购买", "Buy"); row.buy.label.fontSize = n > 1 ? 20 : 24; row.buy.Primary(funds >= total);
            }
            if (offers.Count == 0) dMarket.text += L("　现在没人卖", "   No sellers right now");
        }
        internal static string Trend(int off) => Math.Abs(off) < 3 ? L("和平时差不多", "About the usual price") : off < 0 ? L($"比平时便宜 {-off}%", $"{-off}% cheaper than usual") : L($"比平时贵 {off}%", $"{off}% dearer than usual");
        private void Mark(TextMeshProUGUI t, double[] v, int i, float dy) { t.text = Ui.Num(v[i]); var p = chart.At(i); var r = chart.rectTransform.rect; t.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp(p.x - r.center.x, -r.width / 2 + 50, r.width / 2 - 50), Mathf.Clamp(p.y - r.center.y + dy, -r.height / 2 + 9, r.height / 2 - 9)); }
    }
}
