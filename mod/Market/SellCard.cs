using System;
using System.Linq;
using ItemStatsSystem;
using Market.Core;
using Motion;
using Roll = Market.Roll;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>
    /// 上架小卡片：在物品旁边弹出，比价、定价、上架。也用来给挂着的货改价。
    /// 开着的时候每帧核对东西还在原处，被挪走、用掉、整理了就自己收起；真正扣物时 Bridge.List 会再核对一遍。
    /// </summary>
    internal sealed class SellCard : MonoBehaviour
    {
        private Item item; private Inventory from; private int listing; private Goods goods; private Action<string, bool> say; private Action gone; private RectTransform box, near, amountRow; private int amount = 1; private double price; private bool setting; private Vector2 at;
        private Image icon, tint; private TextMeshProUGUI title, sub, avg, low, shop, trend, when, count; private Chart chart; private Slider slide; private TMP_InputField field; private Roll fee, net; private Btn go; private float next; public const float W = 600; private float H;
        public bool Typing => field != null && field.isFocused; public Item Target => item; public static SellCard Open1 { get; private set; }

        /// <summary>给一件东西定价。near 是它的格子，卡片贴着它放；为空就放中间。</summary>
        public static SellCard For(RectTransform area, RectTransform near, Item item, Action<string, bool> say, Action gone = null) { var c = Make(area, near, say, gone); c.item = item; c.from = item.InInventory; c.goods = Bridge.Pack(item); c.amount = c.goods.n; c.Begin(Bridge.Eng.Fill(c.goods)); return c; }
        /// <summary>给挂着的货改价。</summary>
        public static SellCard For(RectTransform area, Listing l, Action<string, bool> say) { var c = Make(area, null, say, null); c.listing = l.no; c.goods = l.item; c.amount = l.item.n; c.Begin(l.price); return c; }
        private static SellCard Make(RectTransform area, RectTransform near, Action<string, bool> say, Action gone)
        {
            if (Open1 != null) Open1.Shut(); var veil = Ui.Img("cardveil", area, new Color(0, 0, 0, 0)); veil.raycastTarget = true; veil.rectTransform.Fill(); veil.transform.SetAsLastSibling(); var c = veil.gameObject.AddComponent<SellCard>(); veil.gameObject.AddComponent<Outside>().hit = c.Shut; c.near = near; c.say = say; c.gone = gone; Open1 = c; return c;
        }
        private sealed class Outside : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler { public Action hit; public void OnPointerClick(UnityEngine.EventSystems.PointerEventData e) { hit(); e.Use(); } }
        private bool shut; private Body body;
        /// <summary>收起：立刻不再接操作，画面退回那一格再销毁。</summary>
        public void Shut() { if (Open1 == this) Open1 = null; if (this == null || shut) return; shut = true; GetComponent<Image>().raycastTarget = false; if (body != null) body.Hide(); Destroy(gameObject, 0.2f); var g = gone; gone = null; g?.Invoke(); }
        private void OnDestroy() { if (Open1 == this) Open1 = null; }

        private void Begin(double first)
        {
            var e = Bridge.Eng.cat.Get(goods.id); bool many = goods.n > 1 && listing == 0; H = many ? 600 : 538; var bg = Ui.Glass("card", transform, 18); box = bg.rectTransform; box.anchorMin = box.anchorMax = Vector2.one * 0.5f; box.pivot = Vector2.one * 0.5f; box.sizeDelta = new Vector2(W, H); Place(); body = Body.Of(box).From(near == null ? 0 : near.position.x < box.position.x ? -36 : 36, near == null ? -30 : 0, 0.94f); body.Replay();
            tint = Ui.Img("tint", box, Ui.Alpha(MarketView.Rare(e), 0.1f), 12); tint.rectTransform.At(22, 20, 88, 88); icon = Ui.Img("icon", tint.transform, Color.white, 0, MarketView.Icon(goods.id)); icon.preserveAspect = true; icon.rectTransform.Fill(8, 8, 8, 8); title = Ui.Label("t", box, MarketView.Name(goods.id), 30, Color.white, TextAlignmentOptions.Left, true); title.rectTransform.At(128, 20, W - 200, 42);
            sub = Ui.Label("s", box, "", 20, Ui.Dim); sub.rectTransform.At(128, 64, W - 150, 32); var x = Ui.Button("x", box, "×", 30, Shut, 10); x.Rect.At(W - 60, 16, 44, 44);
            float c3 = (W - 44 - 16) / 3; TextMeshProUGUI Col(int i, string cap) { var b = Ui.Img("col", box, Ui.Field, 10); b.rectTransform.At(22 + i * (c3 + 8), 122, c3, 74); var l = Ui.Label("l", b.transform, cap, 19, Ui.Dim, TextAlignmentOptions.Center); l.rectTransform.At(4, 6, c3 - 8, 26); var v = Ui.Label("v", b.transform, "", 27, Color.white, TextAlignmentOptions.Center, true); v.rectTransform.At(4, 32, c3 - 8, 36); return v; }
            avg = Col(0, Ui.L("均价", "Average")); low = Col(1, Ui.L("最低在售", "Lowest offer")); shop = Col(2, Ui.L("商人收", "Merchants pay")); trend = Ui.Label("trend", box, "", 21, Ui.Text, TextAlignmentOptions.Left, true); trend.rectTransform.At(24, 206, W - 48, 32); var cr = Ui.Node("chart", box).At(22, 240, W - 44, 66); chart = cr.gameObject.AddComponent<Chart>(); chart.raycastTarget = false; float y = 322;
            if (many)
            {
                amountRow = Ui.Node("amount", box).At(0, y, W, 50); var l = Ui.Label("l", amountRow, Ui.L("数量", "Amount"), 20, Ui.Dim); l.rectTransform.At(24, 0, 80, 50); slide = Slide(amountRow, 108, W - 108 - 24 - 104 - 110, goods.n, v => { amount = v; Sum(); }); count = Ui.Label("c", amountRow, "", 23, Color.white, TextAlignmentOptions.Center, true); count.rectTransform.At(W - 24 - 100 - 112, 0, 106, 50); var all = Ui.Button("all", amountRow, Ui.L("全部", "All"), 20, () => { slide.value = goods.n; }, 10); all.Rect.At(W - 24 - 100, 2, 100, 46); y += 62;
            }
            var pl = Ui.Label("pl", box, Ui.L("单价", "Price"), 20, Ui.Dim); pl.rectTransform.At(24, y, 70, 50); var down = Ui.Button("-5", box, "−5%", 20, () => Set(Math.Min(price * 0.95, price - Grain)), 10); down.Rect.At(92, y, 66, 50); field = Ui.Input("price", box, "0", 26, s => { if (setting) return; double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out price); price = price <= 0 ? 0 : Engine.Tick(Entry, price); Sum(); }, true); ((RectTransform)field.transform).At(166, y, 180, 50); var up = Ui.Button("+5", box, "+5%", 20, () => Set(Math.Max(price * 1.05, price + Grain)), 10); up.Rect.At(354, y, 66, 50); var cut = Ui.Button("cut", box, Ui.L("比最低价低", "Undercut"), 20, () => { double p = Under(); Set(p > 0 ? p : Bridge.Eng.Fill(goods, listing)); }, 10); cut.Rect.At(428, y, W - 428 - 22, 50); y += 62;
            Roll Cell(float px, string cap, Color col) { var l = Ui.Label("l", box, cap, 19, Ui.Dim); l.rectTransform.At(px, y, 200, 26); var v = Ui.Label("v", box, "", 28, col, TextAlignmentOptions.Left, true); v.rectTransform.At(px, y + 25, 230, 38); return Roll.On(v); } fee = Cell(24, Ui.L("手续费 10%", "Fee 10%"), Ui.Text); net = Cell(W / 2, Ui.L("到手", "You get"), Ui.Green); y += 72;
            when = Ui.Label("w", box, "", 21, Ui.Text); when.rectTransform.At(24, y, W - 48 - 226, 60); when.enableWordWrapping = true; go = Ui.Button("go", box, "", 25, Do); go.Rect.At(W - 22 - 214, y, 214, 60); Compare(); Set(first);
        }
        /// <summary>贴着格子放：右边放得下就放右边，不然放左边；上下不出画面。</summary>
        private void Place()
        {
            var area = ((RectTransform)transform).rect; if (near == null) { at = Vector2.zero; box.anchoredPosition = at; return; } var c = new Vector3[4]; near.GetWorldCorners(c); Vector2 a = transform.InverseTransformPoint(c[0]), b = transform.InverseTransformPoint(c[2]); float x = b.x + 14 + W / 2; if (x + W / 2 > area.xMax - 12) x = a.x - 14 - W / 2; x = Mathf.Clamp(x, area.xMin + W / 2 + 12, area.xMax - W / 2 - 12); float y = Mathf.Clamp((a.y + b.y) / 2, area.yMin + H / 2 + 12, area.yMax - H / 2 - 12); at = new Vector2(x, y) - area.center; box.anchoredPosition = at;
        }
private Entry Entry => Bridge.Eng.cat.Get(goods.id); private double Grain => Engine.Grain(Entry, price); private double Under() { double p = Bridge.Eng.Lowest(Entry); return p <= 0 ? 0 : Below(Entry, goods, p); }
        /// <summary>比最低在售价低一格。</summary>
        internal static double Below(Entry e, Goods g, double low) { double t = Catalog.TopAt(e, low, g.d); return Engine.Tick(e, t - Engine.Grain(e, t), -1); }
        private void Compare()
        {
            var en = Bridge.Eng; var e = en.cat.Get(goods.id); double lowest = en.Lowest(e), mean = en.Mean(e); avg.text = Ui.Num(mean); low.text = lowest > 0 ? Ui.Num(lowest) : "—"; shop.text = Ui.Num(en.MerchantOf(goods)); var h = en.History(e); int off = (int)Math.Round((h[h.Length - 1] / h.Average() - 1) * 100); trend.text = MarketView.Trend(off) + (en.Impact(e, en.s.clock, listing) < 0.85 ? Ui.L("，你最近卖得多，被压价了", ", held down by your own sales") : en.Paid(goods.id) > 0 ? Ui.L("，买来的转手最多赚 5%", ". Resale is capped at +5%") : ""); trend.color = chart.color = off >= 3 ? Ui.Green : off <= -3 ? Ui.Amber : Ui.Text; chart.Set(h);
            sub.text = (e.def.dur > 0 ? Ui.L("耐久 ", "Condition ") + Math.Round(goods.d * 100) + "%" + (goods.d < 0.995 ? Ui.L("　均价按全新算", "   Average is for new ones") : "") : goods.n > 1 ? Ui.L($"有 {goods.n} 个", $"{goods.n} in stack") : "") + (goods.Tree().Count() > 1 ? Ui.L("　连配件和里面的一起卖", "   Sold with everything on it") : en.wanted.Contains(goods.id) ? Ui.L("　任务或建造正需要", "   Needed for a quest or build") : "");
        }
        private void Set(double p) { price = Engine.Tick(Entry, Math.Min(99999999, p)); setting = true; field.text = price.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); setting = false; Sum(); }
        private void Sum()
        {
            amount = Mathf.Clamp(amount, 1, goods.n); if (count != null) count.text = amount + " / " + goods.n; fee.Set(Engine.FeeOf(price, amount)); net.Set(Engine.Net(price, amount)); var en = Bridge.Eng; double h = price > 0 ? en.Expect(goods, price, listing) : double.PositiveInfinity; bool full = listing == 0 && en.s.listings.Count >= Bridge.MaxListings, hold = listing == 0 && Bridge.Careful(goods); when.text = full ? Ui.L("摊位满了，先撤一单", "No free stall") : MarketView.When(h); when.color = full || double.IsInfinity(h) ? Ui.Amber : h <= 12 ? Ui.Green : Ui.Text; go.hold = hold ? 0.9f : 0; go.label.text = listing != 0 ? Ui.L("改价", "Set price") : hold ? Ui.L("按住上架", "Hold to list") : Ui.L("上架", "List"); go.Primary(price > 0 && !full);
        }
        private void Do()
        {
            if (listing != 0) { var bad = Bridge.Reprice(listing, price); say(bad ?? Ui.L($"改成 {Ui.Num(price)} 了", $"Price set to {Ui.Num(price)}"), bad == null); Shut(); return; }
            var pic = icon.sprite; var start = near != null ? near.position : box.position; var why = Bridge.List(item, amount, price); if (why != null) { say(why, false); if (item == null) Shut(); return; } Duckov.AudioManager.Post("UI/sell"); Fly.Go(transform.parent, pic, start); say(Bridge.Listed(), true); Shut();
        }
        private void Update()
        {
            if (shut) return; if (listing != 0) { if (Bridge.Eng == null || Bridge.Eng.s.listings.All(l => l.no != listing)) { say(Ui.L("已经卖掉了", "Already sold"), false); Shut(); } return; }
            if (item == null || item.InInventory != from || from == null || Bridge.Eng == null) { say(Ui.L("东西挪走了", "The item was moved"), false); Shut(); return; }
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.25f; int n = item.Stackable ? item.StackCount : 1; if (n != goods.n) { goods = Bridge.Pack(item); if (slide != null) slide.maxValue = Math.Max(1, goods.n); Sum(); }
        }
        private static Slider Slide(RectTransform p, float x, float w, int max, Action<int> change)
        {
            var r = Ui.Node("slide", p).At(x, 0, w, 50); var hit = r.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0); var track = Ui.Img("track", r, new Color(1, 1, 1, 0.12f), 4); track.rectTransform.anchorMin = new Vector2(0, 0.5f); track.rectTransform.anchorMax = new Vector2(1, 0.5f); track.rectTransform.sizeDelta = new Vector2(0, 8); var fa = Ui.Node("fa", r); fa.anchorMin = new Vector2(0, 0.5f); fa.anchorMax = new Vector2(1, 0.5f); fa.sizeDelta = new Vector2(0, 8); var fill = Ui.Img("fill", fa, Ui.Green, 4); fill.rectTransform.sizeDelta = Vector2.zero; var ha = Ui.Node("ha", r).Fill(11, 0, 11, 0); var knob = Ui.Img("knob", ha, Color.white, 11); knob.raycastTarget = true; knob.rectTransform.sizeDelta = new Vector2(22, -28);
            var s = r.gameObject.AddComponent<Slider>(); s.fillRect = fill.rectTransform; s.handleRect = knob.rectTransform; s.targetGraphic = knob; s.navigation = new Navigation { mode = Navigation.Mode.None }; s.wholeNumbers = true; s.minValue = 1; s.maxValue = max; s.value = max; s.onValueChanged.AddListener(v => change((int)v)); return s;
        }
    }

    /// <summary>上架后图标飞向「交易行」按钮，到了按钮弹一下；没有按钮就飞向右上角。</summary>
    internal sealed class Fly : MonoBehaviour
    {
        private Vector3 a, b; private Spring go; private Image i; private Component goal;
        public static void Go(Transform area, Sprite s, Vector3 from)
        {
            var goal = area.Find("MK_open"); if (s == null || Calm.On) { if (goal != null) Body.Of(goal).Bump(0.1f); return; } var i = Ui.Img("fly", area, Color.white, 0, s); i.preserveAspect = true; i.rectTransform.sizeDelta = Vector2.one * 96; i.transform.position = from; var f = i.gameObject.AddComponent<Fly>(); f.i = i; f.a = from; f.goal = goal; f.go = new Spring(0, Feel.Soft) { To = 1 }; var c = new Vector3[4]; ((RectTransform)(goal != null ? goal : area)).GetWorldCorners(c); f.b = goal != null ? (c[0] + c[2]) / 2 : Vector3.Lerp(c[2], c[0], 0.08f); i.transform.SetAsLastSibling();
        }
        private void Update() { go.Step(Runner.Delta); if (go.X >= 0.985f) { if (goal != null) Body.Of(goal).Bump(0.16f); Destroy(gameObject); return; } transform.position = Vector3.Lerp(a, b, go.X); transform.localScale = Vector3.one * Mathf.Lerp(1, 0.35f, go.X); i.color = new Color(1, 1, 1, 1 - Mathf.Max(0, go.X - 0.75f) / 0.25f * 0.8f); }
    }

    /// <summary>角上的一句话。</summary>
    internal sealed class Toast : MonoBehaviour
    {
        private float end; private Body body;
        public static void Say(Transform area, string text, bool good)
        {
            var old = area.Find("MK_toast2"); if (old != null) DestroyImmediate(old.gameObject); var p = Ui.Glass("toast2", area, 14); p.raycastTarget = false; var r = p.rectTransform; r.anchorMin = r.anchorMax = r.pivot = Vector2.one; r.anchoredPosition = new Vector2(-88, -114); var x = p.gameObject.AddComponent<Toast>(); var t = Ui.Label("t", p.transform, text, 24, good ? Ui.Green : Ui.Text, TextAlignmentOptions.Center, true); r.sizeDelta = new Vector2(Mathf.Ceil(t.GetPreferredValues(text).x) + 56, 58); t.rectTransform.Fill(16, 0, 16, 0); x.end = Time.unscaledTime + 2.6f; r.SetAsLastSibling(); x.body = Body.Of(p).From(0, 24, 0.96f); x.body.Replay(); foreach (var g in p.GetComponents<CanvasGroup>()) g.interactable = false;
        }
        private void Update() { float left = end - Time.unscaledTime; if (left <= 0.3f && body.Shown) body.Hide(); if (left <= 0) Destroy(gameObject); }
    }
}
