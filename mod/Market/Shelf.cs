using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using Market.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Market
{
    /// <summary>
    /// 货架：一级分类、二级筛选、排序、搜索。分类和次序的规则在 Core/Kinds.cs。
    /// 次序只在打开页面、换分类、换筛选、换排序、搜索时算一次；之后只在原地更新价格，东西不会自己换位置。
    /// </summary>
    public sealed partial class MarketView
    {
        private sealed class Memo { public readonly HashSet<string> on = new HashSet<string>(); public Kinds.Sort sort; }
        /// <summary>每个分类上次选的小类和排序，关了再开还在。</summary>
        private static readonly Dictionary<string, Memo> memos = new Dictionary<string, Memo>(); private static string cat = "you"; private static Memo Now { get { if (!memos.TryGetValue(cat, out var m)) memos[cat] = m = new Memo(); return m; } }
        private readonly List<(Entry e, List<Offer> o)> shown = new List<(Entry, List<Offer>)>(); private readonly List<(int at, string text)> parts = new List<(int, string)>(); private readonly List<(string id, Btn b)> cats = new List<(string, Btn)>(); private bool resort = true; private string find = ""; private int padAt; private Chips chips; private Btn sortBtn, clearBtn, wider; private RectTransform sortMenu, gridBox; private float gridTop, gridW, gridH; private List<(int id, string name, string caliber)> guns = new List<(int, string, string)>(); private static (string cat, string on, int pick)? jump;
        private static readonly (Kinds.Sort s, string zh, string en)[] Sorts = { (Kinds.Sort.Kind, "按类型", "By type"), (Kinds.Sort.High, "价格从高到低", "Price: high first"), (Kinds.Sort.Low, "价格从低到高", "Price: low first"), (Kinds.Sort.Level, "等级从高到低", "Tier: high first"), (Kinds.Sort.Deal, "比平时便宜最多", "Best discount"), (Kinds.Sort.Worth, "每格价值", "Value per slot") };
        // 「适合你」的四组
        private static readonly (string id, string zh, string en)[] Mine4 = { ("ammo", "我的子弹", "My ammo"), ("med", "药", "Meds"), ("need", "任务和建造", "Quests & builds"), ("up", "升级配件", "Upgrades") }; private static string Part(int order) => order == 0 || order == 20 ? "need" : order == 21 ? "up" : order == 30 ? "med" : "ammo";

        private void BuildShelf(RectTransform left, float lw, float h, bool slim)
        {
            cats.Clear(); resort = true; var list = new List<(string id, string text)> { ("you", L("适合你", "For you")), ("watch", L("关注", "Watching")), ("", L("全部", "All")) }; if (Bridge.Eng != null) foreach (var g in Kinds.Groups) if (Bridge.Eng.cat.all.Values.Any(e => e.CanBuy && Kinds.Of(e.def).group == g.id)) list.Add((g.id, L(g.zh, g.en))); if (list.All(c => c.id != cat)) cat = "you"; float px = 20, py = 18;
            foreach (var c in list) { var id = c.id; var b = Ui.Button("cat", left, c.text, 21, () => Go(id), 10); float cw = Mathf.Ceil(b.label.GetPreferredValues(c.text).x) + 34; if (px + cw > lw - 20) { px = 20; py += 50; } b.Rect.At(px, py, cw, 42); px += cw + 8; cats.Add((id, b)); }
            py += 54; search = Ui.Input("search", left, L("搜名字、口径、几级甲", "Name, caliber, tier"), 23, s => { if (find == s.Trim()) return; find = s.Trim(); Redo(); }); ((RectTransform)search.transform).At(20, py, lw - 40 - 210 - 94, 50); clearBtn = Ui.Button("clear", left, L("清除", "Clear"), 20, () => { memos.Remove(cat); padAt = 0; find = ""; search.SetTextWithoutNotify(""); Redo(); }); clearBtn.Rect.At(lw - 20 - 200 - 94, py, 84, 50); sortBtn = Ui.Button("sort", left, "", 21, () => Menu6(!sortMenu.gameObject.activeSelf)); sortBtn.Rect.At(lw - 20 - 200, py, 200, 50); float menuY = py + 56; py += 62;
            chips = Chips.Make(left); ((RectTransform)chips.transform).At(20, py, lw - 40, 42); gridTop = py; gridW = lw - 40; gridH = h - 16;
            cards = Grid.Make(left, slim ? 150 : 168, slim ? 186 : 204, 10, BindGood, i => { if (i >= shown.Count) return; picked = picked == shown[i].e ? null : shown[i].e; /* 再点一下就放开 */ qty = 1; Refresh(); }); gridBox = (RectTransform)cards.transform; empty = Ui.Label("empty", left, "", 26, Ui.Dim, TextAlignmentOptions.Center); empty.rectTransform.At(20, py + 110, lw - 40, 60); wider = Ui.Button("wider", left, L("在全部里找", "Search everything"), 22, () => { var keep = find; cat = ""; memos.Remove(""); find = keep; Redo(); }); wider.Rect.At(lw / 2 - 120, py + 180, 240, 54);
            var veil = Ui.Img("sortveil", left, new Color(0, 0, 0, 0)); veil.raycastTarget = true; sortMenu = veil.rectTransform.Fill(); var shut = veil.gameObject.AddComponent<UnityEngine.UI.Button>(); shut.transition = UnityEngine.UI.Selectable.Transition.None; shut.onClick.AddListener(() => Menu6(false)); var box = Ui.Img("menu", sortMenu, new Color(0.05f, 0.075f, 0.085f, 0.97f), 14); box.raycastTarget = true; box.rectTransform.At(lw - 20 - 230, menuY, 230, 6 * 52 + 14);
            for (int i = 0; i < Sorts.Length; i++) { var s = Sorts[i]; var b = Ui.Button("s" + i, box.transform, L(s.zh, s.en), 20, () => { Now.sort = s.s; Menu6(false); Redo(); }, 10); b.Rect.At(8, 8 + i * 52, 214, 48); } sortMenu.gameObject.SetActive(false);
        }
        private void Menu6(bool on) { sortMenu.gameObject.SetActive(on); if (!on) return; var b = sortMenu.GetComponentsInChildren<Btn>(); for (int i = 0; i < b.Length; i++) b[i].Select(Sorts[i].s == Now.sort); }
        private void Go(string to) { cat = to; padAt = 0; Redo(); }
        /// <summary>重新排一次，回到顶上，错开淡入。</summary>
        private void Redo() { resort = true; if (!madeBuy && !selling) return; if (selling) Turn(false); else RefreshBuy(); }
        private void Turned(int by) { if (selling || kitting || hauling || cats.Count == 0 || search != null && search.isFocused) return; int i = cats.FindIndex(c => c.id == cat); Go(cats[(i + by + cats.Count) % cats.Count].id); }
        private void Next(UIInputEventData e) { if (open) Turned(1); } private void Previous(UIInputEventData e) { if (open) Turned(-1); }
        /// <summary>LB、RB 换一级分类走游戏自己的翻页键；LT、RT 换小类，只认打开这个界面的人的手柄。</summary>
        private void Pad() { var g = Bridge.Pad; if (g == null || selling || kitting || hauling || chips == null || card != null) return; int by = g.rightTrigger.wasPressedThisFrame ? 1 : g.leftTrigger.wasPressedThisFrame ? -1 : 0; if (by == 0 || chips.Count == 0) return; padAt = (padAt + by + chips.Count) % chips.Count; chips.Solo(padAt); chips.Focus(padAt); }

        // ---- 没选东西时的右边：现在划算的几样，和自己的摊位 ----
        private sealed class Tip { public RectTransform r; public UnityEngine.UI.Image icon; public TextMeshProUGUI name, price, off; public Btn b; public Entry e; } private readonly List<Tip> tips = new List<Tip>(); private RectTransform hint, news; private TextMeshProUGUI hintHead, newsHead, newsWhy; private Image newsPic; private Btn newsGo; private TextMeshProUGUI hintNone, stall; private List<(Entry e, int off)> bargains; private long bargainAt = long.MinValue;
        private void BuildNews(float rw)
        {
            news = Ui.Img("news", hint, new Color(1, 1, 1, 0.1f), 14).rectTransform.At(20, 20, rw - 40, 118); newsPic = Ui.Img("i", news, Color.white); newsPic.preserveAspect = true; newsPic.rectTransform.At(14, 16, 86, 86); newsHead = Ui.Label("h", news, "", 27, Ui.Green, TextAlignmentOptions.Left, true); newsHead.rectTransform.At(116, 12, rw - 40 - 116 - 150, 40); newsWhy = Ui.Label("w", news, "", 19, Ui.Text); newsWhy.enableWordWrapping = true; newsWhy.lineSpacing = -10; newsWhy.rectTransform.At(116, 50, rw - 40 - 116 - 140, 62); newsGo = Ui.Button("go", news, L("看看", "Show me"), 20, () => { var n = Bridge.Eng.Hot; if (n == null) return; var p = n.kind.Split('/'); Jump(p[0], p[1]); }, 10); newsGo.Rect.At(rw - 40 - 14 - 110, 35, 110, 48);
        }
        /// <summary>有新闻时放在最上面，下面的推荐往下让。</summary>
        private void RefreshNews(Engine en) { var n = en.Hot; bool on = n != null; news.gameObject.SetActive(on); float d = on ? 132 : 0; hintHead.rectTransform.anchoredPosition = new Vector2(24, -18 - d); hintNone.rectTransform.anchoredPosition = new Vector2(24, -70 - d); for (int i = 0; i < tips.Count; i++) { tips[i].r.anchoredPosition = new Vector2(20, -68 - d - i * 88); } if (!on) return; var p = n.kind.Split('/'); newsPic.sprite = Icon(en.cat.all.Values.Where(e => e.CanBuy && Kinds.Of(e.def) == (p[0], p[1])).OrderByDescending(e => e.Fair).First().Id); newsHead.text = Paper.Head(n); newsWhy.text = Paper.Why(n) + L("。", ". ") + Paper.Left(n, en.s.clock) + (Paper.Where(n) != "" ? L("，", ". ") + Paper.Where(n) : ""); }
        private void BuildHint(RectTransform right, float rw, float h)
        {
            tips.Clear(); hint = Ui.Node("hint", right).Fill(); BuildNews(rw); var t = hintHead = Ui.Label("t", hint, L("现在比平时便宜的", "Cheaper than usual right now"), 24, Ui.Text, TextAlignmentOptions.Left, true); t.rectTransform.At(24, 18, rw - 48, 42); int n = Mathf.Clamp(Mathf.FloorToInt((h - 68 - 100) / 88), 3, 10);
            for (int i = 0; i < n; i++)
            {
                var tip = new Tip(); tip.b = Ui.Button("tip", hint, "", 20, () => { picked = tip.e; qty = 1; Refresh(); }); tip.r = tip.b.Rect.At(20, 68 + i * 88, rw - 40, 80); tip.icon = Ui.Img("i", tip.r, Color.white); tip.icon.preserveAspect = true; tip.icon.rectTransform.At(12, 8, 64, 64); float w = rw - 40 - 92 - 18; tip.name = Ui.Label("n", tip.r, "", 23, Color.white, TextAlignmentOptions.Left, true); tip.name.rectTransform.At(92, 7, w * 0.7f - 8, 36); tip.price = Ui.Label("p", tip.r, "", 25, Color.white, TextAlignmentOptions.Right, true); tip.price.rectTransform.At(92 + w * 0.7f, 0, w * 0.3f, 80); tip.off = Ui.Label("o", tip.r, "", 20, Ui.Green); tip.off.rectTransform.At(92, 42, w * 0.7f - 8, 30); /* 名字一行、便宜多少一行，窄格子里也不会叠 */ tips.Add(tip);
            }
            hintNone = Ui.Label("none", hint, L("现在没有特别便宜的，点左边的东西看谁在卖", "No bargains right now. Pick an item to see who is selling"), 22, Ui.Dim); hintNone.enableWordWrapping = true; hintNone.rectTransform.At(24, 70, rw - 48, 80); var foot = Ui.Img("foot", hint, Ui.Field, 12).rectTransform.At(20, h - 92, rw - 40, 72); stall = Ui.Label("s", foot, "", 22, Ui.Text, TextAlignmentOptions.Left, true); stall.rectTransform.At(18, 0, rw - 40 - 18 - 190, 72); var go = Ui.Button("mine", foot, L("我的上架", "My listings"), 21, () => Turn(true), 10); go.Rect.At(rw - 40 - 12 - 160, 12, 160, 48);
        }
        private static readonly List<(Entry e, int off)> none = new List<(Entry, int)>(); private readonly List<(Entry e, int off)> found = new List<(Entry, int)>(); private List<Entry> queue; private int queueAt; private long queueFor; private Engine queueEng; private static readonly System.Diagnostics.Stopwatch budget = new System.Diagnostics.Stopwatch();
        /// <summary>给每样东西看一眼七天价格，挑出便宜的。几百样一口气算会卡一下，所以每帧只算 3 毫秒，算完再换上。返回这一轮算完没有。</summary>
        private bool Scout(Engine en)
        {
            long step = (long)Math.Floor(en.s.clock / Wave.Step); if (queueEng == en && bargains != null && step == bargainAt) return true; if (queue == null || queueEng != en || queueFor != step) { if (queueEng != en) bargains = null; queueEng = en; queueFor = step; queueAt = 0; found.Clear(); queue = en.cat.all.Values.Where(e => e.CanBuy).ToList(); }
            budget.Restart(); while (queueAt < queue.Count && budget.Elapsed.TotalMilliseconds < 3) { var e = queue[queueAt++]; if (!en.Offers(e, Ui.Zh).Any(o => o.price >= 20)) continue; var h = en.History(e); int off = (int)Math.Round((h[h.Length - 1] / h.Average() - 1) * 100); if (off <= -5) found.Add((e, off)); } if (queueAt < queue.Count) return false;
            bargains = found.OrderBy(x => x.off).ThenBy(x => x.e.Id).GroupBy(x => Kinds.Of(x.e.def)).SelectMany(g => g.Take(2)).OrderBy(x => x.off).ThenBy(x => x.e.Id).Take(10).ToList(); bargainAt = step; queue = null; stale = true; return true;
        }
        /// <summary>行情 4 小时变一次，这里也只跟着重算一次。同一小类最多两样，免得全是一种。</summary>
        private void RefreshHint(Engine en)
        {
            hint.gameObject.SetActive(picked == null); if (picked != null) return; RefreshNews(en); int room = tips.Count - (en.Hot != null ? 2 : 0); var bargains = this.bargains ?? none; /* 还没算完先空着，算完会自己补上 */
            for (int i = 0; i < tips.Count; i++) { var t = tips[i]; bool on = i < bargains.Count && i < room; t.r.gameObject.SetActive(on); if (!on) continue; var (e, off) = bargains[i]; t.e = e; var o = en.Offers(e, Ui.Zh); t.icon.sprite = Icon(e.Id); t.name.text = Name(e.Id); t.price.text = o.Count > 0 ? Ui.Num(o[0].price) : L("卖完了", "Sold out"); t.off.text = Trend(off); }
            hintNone.gameObject.SetActive(this.bargains != null && bargains.Count == 0); stall.text = L($"摊位 {en.s.listings.Count}/{Bridge.MaxListings}", $"Stalls {en.s.listings.Count}/{Bridge.MaxListings}") + (en.s.Due > 0 ? L($"　可领 {en.s.Due:N0}", $"   To collect {en.s.Due:N0}") : "");
        }

        // ---- 筛选 ----
        private bool Special => cat == "you" || cat == "watch";
        private bool Pool(Entry e) { if (!e.CanBuy) return false; if (find != "" && !Kinds.Match(find, e.def, Name(e.Id))) return false; if (Special) return find != "" || (cat == "you" ? you.ContainsKey(e.Id) : Bridge.Watching(e.Id) != null); return cat == "" || Kinds.Of(e.def).group == cat; }
        private bool Pass(Entry e)
        {
            var on = Now.on; if (on.Count == 0 || cat == "" || Special && find != "") return true; if (cat == "you") return on.Contains(Part(you[e.Id].order)); if (cat == "watch") return on.Contains(Kinds.Of(e.def).group); var sub = on.Where(x => !x.Contains(':')).ToList(); if (sub.Count > 0 && !sub.Contains(Kinds.Of(e.def).sub)) return false;
            var lv = on.Where(x => x.StartsWith("lv:")).ToList(); if (lv.Count > 0 && !(Kinds.Graded(e.def) && lv.Contains("lv:" + Kinds.Level(e.def)))) return false; var fit = on.Where(x => x.StartsWith("fit:")).ToList(); if (fit.Count > 0 && !fit.Any(x => Bridge.Fits(int.Parse(x.Substring(4))).Contains(e.Id))) return false; return !on.Contains("need:") || you.TryGetValue(e.Id, out var y) && Need(y.order) || Bridge.Eng.wanted.Contains(e.Id);
        }
        private void FillChips(List<Entry> pool)
        {
            var on = Now.on; var list = new List<Chips.Chip>(); void Add(string id, string text, int n) { if (n == 0 && !on.Contains(id)) return; list.Add(new Chips.Chip { text = text + " " + n, on = on.Contains(id), toggle = () => { if (!on.Remove(id)) on.Add(id); Redo(); }, solo = () => { on.Clear(); on.Add(id); Redo(); } }); }
            if (cat != "" && !(Special && find != ""))
            {
                list.Add(new Chips.Chip { text = L("全部", "All") + " " + pool.Count, on = on.Count == 0, toggle = () => { on.Clear(); Redo(); }, solo = () => { on.Clear(); Redo(); } });
                if (cat == "you") foreach (var p in Mine4) Add(p.id, L(p.zh, p.en), pool.Count(e => Part(you[e.Id].order) == p.id));
                else if (cat == "watch") foreach (var g in Kinds.Groups) Add(g.id, L(g.zh, g.en), pool.Count(e => Kinds.Of(e.def).group == g.id));
                else
                {
                    var by = pool.GroupBy(e => Kinds.Of(e.def).sub).ToDictionary(g => g.Key, g => g.Count()); if (cat == "ammo") { var mine = new HashSet<string>(guns.Select(g => Kinds.Ammo(g.caliber)).Where(by.ContainsKey)); if (mine.Count > 0) { void Set() { on.Clear(); on.UnionWith(mine); Redo(); } list.Add(new Chips.Chip { text = L("我的枪", "My guns") + " " + mine.Sum(m => by[m]), on = on.SetEquals(mine), toggle = () => { if (on.SetEquals(mine)) { on.Clear(); Redo(); } else Set(); }, solo = Set }); } }
                    if (cat == "stuff") Add("need:", L("任务和建造要用", "Needed"), pool.Count(e => you.TryGetValue(e.Id, out var y) && Need(y.order) || Bridge.Eng.wanted.Contains(e.Id))); foreach (var s in Kinds.Subs(cat)) Add(s.id, L(s.zh, s.en), by.TryGetValue(s.id, out var n) ? n : 0);
                    if (cat == "gear" && !on.Any(x => !x.Contains(':') && x != "Armor" && x != "Helmat")) foreach (var g in pool.Where(e => Kinds.Graded(e.def) && (!on.Any(x => !x.Contains(':')) || on.Contains(Kinds.Of(e.def).sub))).GroupBy(e => Kinds.Level(e.def)).OrderBy(g => g.Key)) Add("lv:" + g.Key, L(g.Key + " 级", "Tier " + g.Key), g.Count());
                    if (cat == "acc") foreach (var g in guns) { var fit = Bridge.Fits(g.id); Add("fit:" + g.id, L("装得上 ", "Fits ") + g.name, pool.Count(e => fit.Contains(e.Id))); }
                }
            }
            if (list.Count <= 2 && on.Count == 0) list.Clear(); chips.Set(list); float y = gridTop + (list.Count > 0 ? 54 : 0); gridBox.At(20, y, gridW, gridH - y);
        }
        private void Fill(Engine en)
        {
            var pool = en.cat.all.Values.Where(Pool).ToList(); FillChips(pool); shown.Clear(); parts.Clear(); var sort = Now.sort; bool groups = cat == "you" && find == "";
            var items = pool.Where(Pass).Select(e => { var o = en.Offers(e, Ui.Zh); double p = o.Count > 0 ? o[0].price : en.Mean(e), usual = 1; if (sort == Kinds.Sort.Deal) usual = en.History(e).Average() * (o.Count > 0 ? p / Whole(e, o[0]) : 1); return new Kinds.Item { e = e, price = p, usual = usual, sold = o.Count > 0 }; }); var list = Kinds.Order(items, sort); int Slot(Entry e) => Array.FindIndex(Mine4, m => m.id == Part(you[e.Id].order)); if (groups && sort == Kinds.Sort.Kind) list = list.OrderBy(i => Slot(i.e)).ToList();
            string last = null; foreach (var i in list) { if (sort == Kinds.Sort.Kind) { var k = Kinds.Of(i.e.def); string title; if (groups) { var m = Mine4[Slot(i.e)]; title = L(m.zh, m.en); } else { var s = Kinds.Sub(k.group, k.sub); var g = Kinds.Group(k.group); title = k.sub == "x" && k.group != "misc" ? L("其他" + g.zh, "Other " + g.en.ToLowerInvariant()) : L(s.zh, s.en); } if (title != last) parts.Add((shown.Count, last = title)); } shown.Add((i.e, en.Offers(i.e, Ui.Zh))); }
        }
        private void RefreshShelf(Engine en)
        {
            foreach (var c in cats) c.b.Select(c.id == cat); bool fresh = resort; if (resort) { resort = false; Fill(en); } else for (int i = 0; i < shown.Count; i++) shown[i] = (shown[i].e, en.Offers(shown[i].e, Ui.Zh));
            var s = Sorts.First(x => x.s == Now.sort); sortBtn.label.text = L(s.zh, s.en); bool any = find != "" || Now.on.Count > 0 || Now.sort != Kinds.Sort.Kind; clearBtn.gameObject.SetActive(any); var sr = (RectTransform)search.transform; sr.sizeDelta = new Vector2(gridW - 210 - (any ? 94 : 0), 50); empty.gameObject.SetActive(shown.Count == 0); empty.text = cat == "watch" && find == "" ? L("还没有关注的东西", "Nothing watched yet") : L("没有找到", "Nothing found"); wider.gameObject.SetActive(shown.Count == 0 && find != "" && cat != ""); cards.Show(shown.Count, fresh, parts);
        }
        private static bool Need(int order) => order == 0 || order >= 20 && order < 30;
        private void BindGood(Card c, int i)
        {
            var (e, o) = shown[i]; c.Paint(Icon(e.Id), Rare(e), picked == e); c.Dim(o.Count == 0); c.name1.text = Name(e.Id); c.count.text = o.Count > 1 ? L(o.Count + " 家", o.Count + " offers") : ""; c.count.color = Ui.Dim; c.count.fontSize = 20; if (o.Count == 0) { c.price.text = "—"; c.note.text = L("没人卖", "No sellers"); c.note.color = Ui.Dim; return; }
            c.price.text = Ui.Num(o[0].price); if (cat == "you" && you.TryGetValue(e.Id, out var y)) { c.note.text = y.why; c.note.color = Need(y.order) ? Ui.Amber : Ui.Dim; return; } if (o[0].dur < 1) { c.note.text = L("耐久 ", "Cond. ") + Math.Round(o[0].dur * 100) + "%"; c.note.color = Ui.Dim; return; }
            int p = double.IsInfinity(e.Shop) ? 999 : (int)Math.Round((o[0].price / e.Shop - 1) * 100); c.note.text = p == 999 ? L("商人不卖", "Market only") : p == 0 ? L("和商人一样", "Same price") : p < 0 ? L($"便宜 {-p}%", $"{-p}% less") : L($"贵 {p}%", $"{p}% more"); c.note.color = p == 999 ? Ui.Dim : p <= 0 ? Ui.Green : Ui.Amber;
        }
        /// <summary>打开时带着别处交代的筛选。</summary>
        private void Land() { resort = true; padAt = 0; if (guns == null || guns.Count == 0 || jump != null) guns = Bridge.Guns(); if (memos.TryGetValue("acc", out var old)) old.on.RemoveWhere(x => x.StartsWith("fit:") && guns.All(g => "fit:" + g.id != x)); if (jump == null) return; var j = jump.Value; jump = null; cat = j.cat; var m = Now; m.on.Clear(); m.sort = Kinds.Sort.Kind; if (j.on != null) m.on.Add(j.on); if (j.on != null && j.on.StartsWith("fit:")) { int id = int.Parse(j.on.Substring(4)); if (guns.All(g => g.id != id)) guns.Insert(0, (id, Name(id), "")); } if (j.pick != 0) picked = Bridge.Eng?.cat.Get(j.pick); }
        internal static bool Jump(string group, string on, int pick = 0) { if (Instance == null || !Bridge.InBase || Bridge.Eng == null) return false; jump = (group, on, pick); if (Instance.open) { Instance.Land(); Instance.Redo(); } else Show(); return true; }

        // ---- 「我的上架」和成交记录用同一套小类 ----
        private static readonly HashSet<string> kindOn = new HashSet<string>(); private Chips kinds;
        private static string KindOf(int id) { var e = Bridge.Eng.cat.Get(id); if (e == null) return "misc/x"; var k = Kinds.Of(e.def); return k.group + "/" + k.sub; }
        /// <summary>按这一页有的东西列出小类，返回筛过的编号。</summary>
        private List<int> Sift(IList<int> ids)
        {
            var all = ids.Select(KindOf).ToList(); kindOn.IntersectWith(all); var list = new List<Chips.Chip>(); if (all.Distinct().Count() > 1) { list.Add(new Chips.Chip { text = L("全部", "All") + " " + ids.Count, on = kindOn.Count == 0, toggle = () => { kindOn.Clear(); RefreshSell(); } }); foreach (var g in Kinds.Groups) foreach (var s in Kinds.Subs(g.id)) { var id = g.id + "/" + s.id; int n = all.Count(x => x == id); if (n > 0) list.Add(new Chips.Chip { text = (s.id == "x" && g.id != "misc" ? L("其他" + g.zh, "Other " + g.en.ToLowerInvariant()) : L(s.zh, s.en)) + " " + n, on = kindOn.Contains(id), toggle = () => { if (!kindOn.Remove(id)) kindOn.Add(id); RefreshSell(); } }); } } kinds.Set(list);
            return Enumerable.Range(0, ids.Count).Where(i => kindOn.Count == 0 || kindOn.Contains(all[i])).ToList();
        }
    }

    /// <summary>给别的模组用：带着筛选打开交易行。不在基地、还没准备好时返回 false。</summary>
    public static class MarketLink
    {
        /// <summary>某种口径的子弹，枪没子弹时用。口径是枪的 Constants 里的 Caliber。</summary>
        public static bool Ammo(string caliber) => MarketView.Jump("ammo", Kinds.Ammo(caliber));
        /// <summary>能装在这把枪上的配件，改枪台缺配件时用。</summary>
        public static bool Parts(int gunTypeID) => MarketView.Jump("acc", "fit:" + gunTypeID);
        /// <summary>一件东西连着配件和里面的东西值多少（均价，按现在的耐久）。局内用出发时的行情；还没准备好时返回 -1。</summary>
        public static double Value(ItemStatsSystem.Item item) => Bridge.Prices == null || item == null ? -1 : Worth.Of(item);
        /// <summary>出发前的配装整页，选图页用：传选中的地方（没选传空）。返回假表示现在开不了，按钮就别显示。关掉时回到选图页并对它 SendMessage("Market_Back", 地方)；点了出发则先 "Market_Go"，再走原版的选中。</summary>
        public static bool Kit(Duckov.UI.MapSelectionEntry entry) => KitView.Enter(entry); public static bool KitReady => KitView.Can;
        /// <summary>某一件东西，任务或建造缺东西时用：停在它的小类里并选中它。</summary>
        public static bool Item(int typeID) { var e = Bridge.Eng?.cat.Get(typeID); if (e == null || !e.CanBuy) return false; var k = Kinds.Of(e.def); return MarketView.Jump(k.group, k.sub, typeID); }
    }

    /// <summary>一排可以多选的小按钮，放不下就横着滚。</summary>
    internal sealed class Chips : MonoBehaviour
    {
        public sealed class Chip { public string text; public bool on; public Action toggle, solo; }
        private UnityEngine.UI.ScrollRect scroll; private RectTransform view, body; private readonly List<Btn> btns = new List<Btn>(); private List<Chip> list = new List<Chip>(); public int Count => list.Count;
        public static Chips Make(Transform parent)
        {
            var r = Ui.Node("chips", parent); var c = r.gameObject.AddComponent<Chips>(); c.scroll = Grid.List(r, out c.view, out c.body); c.scroll.vertical = false; c.scroll.horizontal = true; var m = c.view.GetComponent<UnityEngine.UI.RectMask2D>(); m.softness = new Vector2Int(28, 0); m.padding = new Vector4(-28, 0, 0, 0); c.body.anchorMin = Vector2.zero; c.body.anchorMax = new Vector2(0, 1); c.body.pivot = new Vector2(0, 0.5f); return c;
        }
        public void Set(List<Chip> chips)
        {
            gameObject.SetActive(chips.Count > 0); list = chips; for (int i = 0; i < list.Count; i++) { if (i == btns.Count) { int n = i; btns.Add(Ui.Button("chip", body, "", 19, () => { if (n < list.Count) list[n].toggle(); }, 10)); } var b = btns[i]; b.gameObject.SetActive(true); if (b.label.text != list[i].text) b.label.text = list[i].text; b.Select(list[i].on); } for (int i = list.Count; i < btns.Count; i++) btns[i].gameObject.SetActive(false); settle = 4; Lay();
        }
        private int settle; private void LateUpdate() { if (settle <= 0) return; settle--; Lay(); }
        /// <summary>按字宽排开。刚建好、刚缩进小画面的头几帧量不准，所以多量几次；放不下就横着滚，不缩字。</summary>
        private void Lay() { float x = 0; for (int i = 0; i < list.Count; i++) { float w = Mathf.Ceil(Mathf.Max(btns[i].label.preferredWidth, btns[i].label.GetPreferredValues(list[i].text).x)) + 32; btns[i].Rect.At(x, 0, w, 42); x += w + 8; } body.sizeDelta = new Vector2(x + 24, 0); var p = body.anchoredPosition; p.x = Mathf.Clamp(p.x, Mathf.Min(0, view.rect.width - x - 24), 0); body.anchoredPosition = p; }
        public void Solo(int i) { if (i < list.Count) (list[i].solo ?? list[i].toggle)(); }
        /// <summary>把第几个滚进画面。</summary>
        public void Focus(int i) { if (i >= list.Count) return; var r = btns[i].Rect; float a = r.anchoredPosition.x, w = r.sizeDelta.x, see = view.rect.width, x = -body.anchoredPosition.x; if (a - 60 < x) x = Mathf.Max(0, a - 60); else if (a + w + 60 > x + see) x = a + w + 60 - see; body.anchoredPosition = new Vector2(-Mathf.Clamp(x, 0, Mathf.Max(0, body.sizeDelta.x - see)), 0); }
    }
}
