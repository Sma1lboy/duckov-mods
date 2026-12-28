using System;
using System.Collections.Generic;
using System.Linq;
using Market.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>「我的上架」：一张表管所有挂单和等着领的，另一页是成交记录。</summary>
    public sealed partial class MarketView
    {
        private sealed class Row { public RectTransform r; public Image icon; public TextMeshProUGUI name, count, price, versus, age, state; public Btn a, b; public Action onA, onB; }
        private readonly List<Row> lines = new List<Row>(); private RectTransform table, vacant; private TextMeshProUGUI total, head2; private readonly List<TextMeshProUGUI> heads = new List<TextMeshProUGUI>(); private Btn pageOn, pageLog, claimAll; private bool log, narrow; private SellCard card; private float[] cx; private Roll dueRoll; private Action newRow;

        private void BuildSell(float w, float h, bool slim)
        {
            narrow = slim; lines.Clear(); heads.Clear(); card = null; var top = Ui.Glass("sum", sell).rectTransform.At(0, 0, w, 92); total = Ui.Label("t", top, "", slim ? 21 : 25, Ui.Text, TextAlignmentOptions.Left, true); total.rectTransform.At(26, 0, w - 26 - 350, 92); claimAll = Ui.Button("all", top, "", 24, () => Take(null)); claimAll.Rect.At(w - 22 - 310, 18, 310, 56); dueRoll = Roll.On(claimAll.label);
            var body = Ui.Glass("list", sell).rectTransform.At(0, 108, w, h - 108); pageOn = Ui.Button("on", body, Ui.L("上架中", "Listed"), 22, () => { log = false; RefreshSell(); }, 10); pageOn.Rect.At(22, 16, 130, 46); pageLog = Ui.Button("log", body, Ui.L("成交记录", "History"), 22, () => { log = true; RefreshSell(); }, 10); pageLog.Rect.At(160, 16, 140, 46);
            kinds = Chips.Make(body); ((RectTransform)kinds.transform).At(316, 18, w - 316 - 22, 42);
            // 各列左边的位置；窄屏少两列
            float ops = slim ? 236 : 268, u = w - 44 - 78 - ops; cx = slim ? new[] { 78, 78 + u * 0.36f, 78 + u * 0.46f, 78 + u * 0.63f, 78 + u, 78 + u * 0.63f } : new[] { 78, 78 + u * 0.24f, 78 + u * 0.32f, 78 + u * 0.44f, 78 + u * 0.64f, 78 + u * 0.75f }; string[] cap = { L("物品", "Item"), L("数量", "Qty"), L("单价", "Price"), L("和均价比", "Vs average"), L("挂了", "Listed for"), L("状态", "Status") };
            for (int i = 0; i < 6; i++) { var t = Ui.Label("h", body, cap[i], 19, Ui.Dim); t.rectTransform.At(22 + cx[i], 70, 200, 30); t.gameObject.SetActive(!slim || i < 3 || i == 5); heads.Add(t); }
            var box = Ui.Node("rows", body).At(22, 104, w - 44, h - 108 - 120); Grid.List(box, out _, out table);
            newRow = () => // 有几件建几行，不一口气建满
            {
                int i = lines.Count; var row = new Row(); var bg = Ui.Img("row", table, Ui.Field, 12); row.r = bg.rectTransform.At(0, i * 78, w - 44, 70); row.icon = Ui.Img("i", row.r, Color.white); row.icon.preserveAspect = true; row.icon.rectTransform.At(12, 7, 56, 56); TextMeshProUGUI Cell(int k, float width, float size, bool bold = false) { var t = Ui.Label("c" + k, row.r, "", size, Ui.Text, TextAlignmentOptions.Left, bold); t.rectTransform.At(cx[k], 0, width - 10, 70); return t; }
                row.name = Cell(0, cx[1] - cx[0], 22, true); row.count = Cell(1, cx[2] - cx[1], 22); row.price = Cell(2, cx[3] - cx[2], 23, true); row.versus = Cell(3, (slim ? cx[4] : cx[4]) - cx[3], 19); row.age = Cell(4, cx[5] - cx[4], 20); row.state = Cell(5, 78 + u - cx[5], 20); row.versus.color = row.age.color = Ui.Dim; if (slim) { row.age.gameObject.SetActive(false); row.versus.rectTransform.At(cx[3], 34, u + 78 - cx[3] - 10, 30); row.state.rectTransform.At(cx[3], 6, u + 78 - cx[3] - 10, 30); }
                float ow = (ops - 24) / 2; row.a = Ui.Button("a", row.r, "", 20, () => row.onA?.Invoke(), 10); row.a.Rect.At(w - 44 - ops + 8, 11, ow, 48); row.b = Ui.Button("b", row.r, "", 20, () => row.onB?.Invoke(), 10); row.b.Rect.At(w - 44 - ops + 16 + ow, 11, ow, 48); lines.Add(row);
            };
            vacant = Ui.Node("vacant", body).At(0, h * 0.28f, w, 160); head2 = Ui.Label("t", vacant, "", 27, Ui.Text, TextAlignmentOptions.Center, true); head2.rectTransform.At(0, 0, w, 46); var goB = Ui.Button("stash", vacant, L("去仓库", "Open stash"), 24, () => { Close(); PlayerStorage.Instance.InteractableLootBox.InteractWithMainCharacter(); }); goB.Rect.At(w / 2 - 110, 66, 220, 58); goB.gameObject.name = "MK_tostash";
        }
        /// <summary>领一笔；不指定就全领。</summary>
        private void Take(Claim one) { long got = one == null ? Bridge.Eng.s.Due : one.money; var why = one == null ? Bridge.Claim() : Bridge.Claim(one); Say(why ?? (got > 0 ? L($"领到 {got:N0}", $"Collected {got:N0}") : L("东西放回去了", "Item returned")), why == null); if (why == null) Duckov.AudioManager.Post(got > 0 ? "UI/sell" : "UI/confirm"); Refresh(); }

        private void RefreshSell()
        {
            var en = Bridge.Eng; var s = en.s; long hung = (long)s.listings.Sum(l => l.price * l.item.n), due = s.Due; int back = s.claims.Count(c => c.item != null); void Sum(double show) => total.text = L($"摊位 {s.listings.Count}/{Bridge.MaxListings}　　挂着 {Ui.Num(hung)}　　可领 {show:N0}", $"Stalls {s.listings.Count}/{Bridge.MaxListings}     Listed {Ui.Num(hung)}     To collect {show:N0}") + (back > 0 ? L($" 和 {back} 件", $" + {back} item(s)") : ""); dueRoll.also = null;
            bool any = due > 0 || back > 0; claimAll.gameObject.SetActive(any); claimAll.Primary(any); if (due > 0) { dueRoll.also = Sum; dueRoll.Set(due, L("全部领取 ", "Collect "), ""); dueRoll.Sync(); } else { Sum(0); dueRoll.Set(back, L("领回 ", "Take back "), L(" 件", " item(s)"), true); } pageOn.Select(!log); pageLog.Select(log); string[] cap = log ? new[] { L("物品", "Item"), L("数量", "Qty"), L("金额", "Money"), L("手续费", "Fee"), L("时间", "When"), "" } : new[] { L("物品", "Item"), L("数量", "Qty"), L("单价", "Price"), L("和均价比", "Vs average"), L("挂了", "Listed for"), L("状态", "Status") }; for (int i = 0; i < 6; i++) heads[i].text = cap[i]; if (narrow && log) heads[5].text = L("时间和手续费", "When and fee");
            var ids = log ? Enumerable.Reverse(s.deals).Select(d => d.id).ToList() : s.claims.Select(c => c.Id).Concat(s.listings.Select(l => l.item.id)).ToList(); var sift = Sift(ids); int n = Math.Min(sift.Count, 64); while (lines.Count < n) newRow(); table.sizeDelta = new Vector2(0, n * 78); vacant.gameObject.SetActive(n == 0); head2.text = log ? L("还没有成交", "No trades yet") : Bridge.Coop ? L("在仓库里右键物品，手柄按视图键，就能上架", "Right-click an item in your stash, or press View on a pad") : L("在仓库里右键物品就能上架", "Right-click an item in your stash to list it"); vacant.Find("MK_tostash").gameObject.SetActive(!log && !Bridge.Coop);
            for (int i = 0; i < lines.Count; i++) { var r = lines[i]; bool on = i < n; r.r.gameObject.SetActive(on); if (!on) continue; r.state.text = r.versus.text = r.age.text = ""; r.state.color = Ui.Text; r.price.color = Color.white; int at = sift[i]; if (log) Past(r, s.deals[s.deals.Count - 1 - at]); else if (at < s.claims.Count) Waiting(r, s.claims[at]); else Hanging(r, en, s.listings[at - s.claims.Count]); }
        }
        private static string Ago(double hours) { double k = hours / Engine.RaidHours; return k < 0.5 ? L("刚刚", "Just now") : L($"{Math.Max(1, Math.Round(k))} 局", $"{Math.Max(1, Math.Round(k))} raid(s)"); }
        private void Ops(Row r, string a, Action onA, bool main, string b, Action onB) { r.onA = onA; r.onB = onB; r.a.gameObject.SetActive(a != null); r.b.gameObject.SetActive(b != null); if (a != null) { r.a.label.text = a; if (main) r.a.Primary(true); else { r.a.Enable(true); r.a.Select(false); } } if (b != null) { r.b.label.text = b; if (a == null) r.b.Primary(true); else { r.b.Enable(true); r.b.Select(false); } } }
        private void Past(Row r, Deal d)
        { r.icon.sprite = Icon(d.id); r.name.text = Name(d.id); r.count.text = "×" + d.n; r.price.text = (d.buy ? "−" : "+") + Ui.Num(d.money); r.price.color = d.buy ? Ui.Text : Ui.Green; string fee = d.buy ? L("买进", "Bought") : (narrow ? L("手续费 ", "Fee ") : "") + Ui.Num(d.fee), when = Ago(Bridge.Eng.s.clock - d.at); if (when != L("刚刚", "Just now")) when += L("前", " ago"); if (narrow) { r.state.text = when; r.versus.text = fee; } else { r.versus.text = fee; r.age.text = when; } r.versus.color = Ui.Dim; Ops(r, null, null, false, null, null); }
        private void Waiting(Row r, Claim c)
        { r.icon.sprite = Icon(c.Id); r.name.text = Name(c.Id); r.count.text = "×" + c.Count; r.price.text = c.price > 0 ? Ui.Num(c.price) : ""; bool sold = c.why == "sold"; r.state.text = sold ? L($"已卖出，到手 {Ui.Num(c.money)}", $"Sold for {Ui.Num(c.money)}") : c.why == "late" ? L("没卖掉", "Didn't sell") : c.why == "cancel" ? L("已撤单", "Cancelled") : L("等你领取", "Ready"); r.state.color = sold ? Ui.Green : Ui.Amber; Ops(r, null, null, false, sold ? L("领取", "Collect") : L("领回", "Take"), () => Take(c)); }
        private void Hanging(Row r, Engine en, Listing l)
        {
            var e = en.cat.Get(l.item.id); r.icon.sprite = Icon(l.item.id); r.name.text = Name(l.item.id); r.count.text = "×" + l.item.n; r.price.text = Ui.Num(l.price); if (e == null) { r.state.text = L("所属模组没启用", "Its mod is disabled"); Ops(r, null, null, false, L("撤单", "Cancel"), () => Off(l)); return; }
            double mean = Catalog.TopAt(e, en.Mean(e), l.item.d), rest = l.item.Tree().Where(x => x != l.item).Sum(x => { var q = en.cat.Get(x.id); return q == null ? 0 : Catalog.TopAt(q, en.Mean(q), x.d) * x.n; }); int off = (int)Math.Round((l.price / Math.Max(1, mean + rest) - 1) * 100); double low = en.Lowest(e); bool beaten = low > 0 && rest == 0 && Catalog.TopAt(e, low, l.item.d) < l.price; double hrs = en.Expect(l);
            r.versus.text = beaten ? L($"均价 {Ui.Num(mean + rest)}，最低价比你低", $"Avg {Ui.Num(mean + rest)}, undercut") : L($"均价 {Ui.Num(mean + rest)}，", $"Avg {Ui.Num(mean + rest)}, ") + (Math.Abs(off) < 1 ? L("一样", "same") : off < 0 ? L($"低 {-off}%", $"{-off}% lower") : L($"高 {off}%", $"{off}% higher")); r.versus.color = beaten ? Ui.Amber : Ui.Dim; r.age.text = Ago(en.s.clock - l.at); r.state.text = (l.earned > 0 ? L($"卖了 {l.total - l.item.n}，", $"Sold {l.total - l.item.n}, ") : "") + When(hrs); r.state.color = double.IsInfinity(hrs) ? Ui.Amber : Ui.Text;
            if (beaten) Ops(r, L("跟价", "Match"), () => { double p = SellCard.Below(e, l.item, low); var why = Bridge.Reprice(l.no, p); Say(why ?? L($"改成 {Ui.Num(p)} 了", $"Price set to {Ui.Num(p)}"), why == null); Refresh(); }, false, L("撤单", "Cancel"), () => Off(l)); else Ops(r, L("改价", "Reprice"), () => { card = SellCard.For(page, l, (t, ok) => { Say(t, ok); Refresh(); }); }, false, L("撤单", "Cancel"), () => Off(l));
        }
        private void Off(Listing l) { var why = Bridge.Cancel(l.no); Say(why ?? L("已撤单，点「领回」拿回来", "Cancelled. Take the item back"), why == null); Refresh(); }
    }
}
