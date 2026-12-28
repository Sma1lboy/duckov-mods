using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Economy;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gunsmith
{
    /// <summary>右侧面板的另外三页：方案和推荐、配齐清单、试枪。</summary>
    internal sealed partial class Bench
    {
        private enum Page { Slot, Plans, Bill, Range, Ammo } private Page page1; private bool sideOpen; private Ghost naked; private Bill bill; private int think; private bool working; private TMP_InputField naming; private Plan renaming, doomed; private string cached; private readonly List<(string path, int type, long price, List<Shift> shifts)> weighed = new List<(string, int, long, List<Shift>)>();
        /// <summary>手柄上下走的几行。</summary>
        private sealed class Spot { public RectTransform Root; public Image Bg; public Color Rest; public Action In, Click, Alt; } private readonly List<Spot> spots = new List<Spot>();
        private RectTransform foot;

        private void Turn(Page p)
        {
            if (ghost == null || busy || working) return; EndTrial(); if (chosen != null) { chosen = null; stage.Home(); } token++; aim++; think++; page1 = p; naming = null; renaming = doomed = null; sideOpen = true; side.Show(); scroll.verticalNormalizedPosition = 1; Paper(); padAt = -1; Hint(); Numbers();
        }
        private void Shut() { if (!sideOpen || page1 == Page.Slot) return; think++; EndTrial(); sideOpen = false; naming = null; side.Hide(); padAt = -1; stage.Home(); Hint(); Numbers(); }
        private void Paper() { Wipe(); slotPart.rectTransform.sizeDelta = new Vector2(396, 34); off.gameObject.SetActive(false); empty.text = ""; switch (page1) { case Page.Plans: PlansPage(); break; case Page.Bill: BillPage(); break; case Page.Range: RangePage(); break; case Page.Ammo: AmmoPage(); break; } }
        private void Wipe() { foreach (Transform t in list) Destroy(t.gameObject); offers.Clear(); spots.Clear(); hover = null; if (foot != null) { foot.gameObject.SetActive(false); Destroy(foot.gameObject); foot = null; } ((RectTransform)scroll.transform).Fill(12, 94, 12, 12); }
        private void Foot(float high) { foot = Ui.Node("foot", scroll.transform.parent); foot.anchorMin = Vector2.zero; foot.anchorMax = new Vector2(1, 0); foot.pivot = new Vector2(0.5f, 0); foot.anchoredPosition = Vector2.zero; foot.sizeDelta = new Vector2(0, high); ((RectTransform)scroll.transform).Fill(12, 94, 12, high); }
        private Button FootKey(string text, float x, float y, float w, Action go) { var b = Push(foot, text, go); ((RectTransform)b.transform).At(x, y, w, 50); spots.Add(new Spot { Root = (RectTransform)b.transform, Bg = b.GetComponent<Image>(), Rest = b.GetComponent<Image>().color, Click = go }); return b; }

        /// <summary>一行：标题、说明、右边一个小字。指着预览，点了做事。</summary>
        private Spot Line1(string name, string note, string right, float high, ref float y, Action over, Action click)
        {
            var i = Ui.Img("row", list, Tile).Rounded(14); i.raycastTarget = true; var r = i.rectTransform; r.At(4, y, 408, high); y += high + 8; var n = Ui.Label("n", r, name, 21, Ui.Text); n.fontStyle = FontStyles.Bold; Snug(n, 14); n.rectTransform.At(18, 9, 366, 38);
            if (right != "") { var t = Ui.Label("r", r, right, 16, Ui.Dim, TextAlignmentOptions.TopRight); t.rectTransform.At(230, 13, 162, 32); n.rectTransform.At(18, 9, 366 - Mathf.Min(162, t.preferredWidth), 38); } var s = Ui.Label("s", r, note, 17, Ui.Dim); s.enableWordWrapping = true; s.overflowMode = TextOverflowModes.Truncate; s.rectTransform.At(18, 44, 374, high - 48);
            var spot = new Spot { Root = r, Bg = i, Rest = Tile, In = over, Click = click }; spots.Add(spot); var h = i.gameObject.AddComponent<Hover>(); h.In = () => { byPad = false; Light(spot); over?.Invoke(); }; h.Out = () => { if (!byPad) { Light(null); if (over != null) { aim++; EndTrial(); } } }; h.Click = () => click?.Invoke(); h.Wheel = scroll; return spot;
        }
        private Spot lit1; private void Light(Spot s) { if (lit1?.Bg != null) lit1.Bg.color = lit1.Rest; lit1 = s; if (s?.Bg != null) s.Bg.color = TileOn; }
        private void Chip(Spot s, string text, float right, float w, Action go) { var b = Push(s.Root, text, go); b.GetComponentInChildren<TextMeshProUGUI>().fontSize = 16; ((RectTransform)b.transform).At(408 - right - w, s.Root.sizeDelta.y - 44, w, 34); }

        // ---- 方案和推荐 ----
        private Plan Current() => new Plan { Gun = Real.TypeID, Parts = Ghost.Slots(Real).Where(s => s.slot.Content != null).Select(s => new Plan.Part(s.path, s.slot.Content.TypeID)).ToList() }.Sort();
        private void PlansPage()
        {
            slotName.text = Ui.L("方案", "Builds"); slotPart.text = Ghost.Plain(Real); float y = 0; Head(Ui.L("推荐，按现在弄得到的配件算", "Suggested from parts you can get"), ref y); var now = Current(); bool ready = cached == Mark();
            foreach (var g in Goal.All)
            {
                if (!ready) { Line1(Zh ? g.Zh : g.En, Ui.L("正在算…", "Working…"), "", 98, ref y, null, null); continue; } var p = g.Pick(Real.TypeID, weighed, now); p.Name = Zh ? g.Zh : g.En; bool same = p.Same(now); var b = Bill.Of(Real, p, bags);
                Line1(p.Name, same ? Ui.L("就是现在这套", "This is what you have on") : Tell(p, g), same ? "" : Cost(b), 98, ref y, same ? (Action)null : () => TryPlan(p), same ? (Action)null : () => Check(p));
            }
            var mine = Shelf.For(Real.TypeID); Head(Ui.L($"我的方案 {mine.Count}/{Shelf.Most}", $"My builds {mine.Count}/{Shelf.Most}"), ref y); if (mine.Count == 0) { Ui.Label("none", list, Ui.L("还没有。装好一套后点下面的「存下这套」", "None yet. Fit a build, then press Save"), 17, Ui.Dim).rectTransform.At(12, y + 6, 400, 30); y += 48; }
            foreach (var p in mine)
            {
                bool same = p.Same(now); var b = Bill.Of(Real, p, bags); var s = Line1(p.Name, same ? Ui.L("就是现在这套", "This is what you have on") : Tell(p), same ? "" : Cost(b), 132, ref y, same ? (Action)null : () => TryPlan(p), same ? (Action)null : () => Check(p));
                Chip(s, Ui.L("改名", "Rename"), 212, 86, () => { renaming = p; Paper(); }); Chip(s, Ui.L("复制码", "Copy code"), 112, 92, () => Copy(p)); Chip(s, doomed == p ? Ui.L("确定删除", "Sure?") : Ui.L("删除", "Delete"), 12, 92, () => { if (doomed == p) { Shelf.Drop(p); doomed = null; Snd("UI/click"); } else doomed = p; Keep(); }); if (renaming == p) Rename(s, p);
            }
            list.sizeDelta = new Vector2(0, y); Foot(136); FootKey(Ui.L("存下这套", "Save this build"), 16, 10, 196, SaveNow); FootKey(Ui.L("复制这套的码", "Copy its code"), 228, 10, 196, () => Copy(now)); FootKey(Ui.L("粘贴改枪码", "Paste a build code"), 16, 70, 408, Paste); if (!ready) Suggest(++think).Forget();
        }
        private void Keep() { float at = list.anchoredPosition.y; Paper(); list.anchoredPosition = new Vector2(0, at); }
        private static string Cost(Bill b) { int lack = b.Count(Bill.Kind.Lack) + b.Count(Bill.Kind.Misfit), buy = b.Count(Bill.Kind.Buy); return lack > 0 ? Ui.L($"缺 {lack} 件", $"{lack} missing") : buy > 0 ? Ui.L($"买 {buy} 件 ${b.Total:N0}", $"Buy {buy}, ${b.Total:N0}") : Ui.L("配件齐了", "All parts ready"); }
        /// <summary>和现在这套比，用人话说取舍。在算数的替身上整套试一遍。</summary>
        private string Tell(Plan p, Goal g = null) { var swaps = Dress(calc, p, false); var d = Reading.Compare(baseline, Ghost.Reader(calc.Gun), others); var s = Reading.Say(g != null ? g.First(d) : d, Zh); Undress(calc, swaps); return s; }
        private void SaveNow() { var p = Current(); if (p.Parts.Count == 0) { Say(Ui.L("光枪没什么可存的", "Nothing fitted yet")); return; } var mine = Shelf.For(Real.TypeID); var same = mine.FirstOrDefault(q => q.Same(p)); if (same != null) { Say(Ui.L($"已经存过了：{same.Name}", $"Already saved as {same.Name}")); return; } int n = 1; while (mine.Any(q => q.Name == Ui.L("方案 ", "Build ") + n)) n++; p.Name = Ui.L("方案 ", "Build ") + n; var no = Shelf.Add(p); Snd(no == null ? "UI/confirm" : "UI/click"); Say(no == null ? Ui.L($"存好了：{p.Name}", $"Saved as {p.Name}") : no == "full" ? Ui.L($"这把枪最多存 {Shelf.Most} 套", $"{Shelf.Most} builds at most for one gun") : Ui.L("没存进去，磁盘写不了", "Couldn't write the file")); if (no == null) Keep(); }
        private void Copy(Plan p) { GUIUtility.systemCopyBuffer = Code.Write(p); Snd("UI/confirm"); Say(Ui.L("改枪码已复制，发给朋友粘贴就能照着配", "Build code copied. Send it to a friend")); }
        private void Paste() { var p = Code.Read(GUIUtility.systemCopyBuffer, t => Prefab(t) != null); if (p == null) { Snd("UI/click"); Say(Ui.L("剪贴板里没有认得出的改枪码", "No valid build code in the clipboard")); return; } if (p.Gun != Real.TypeID) { Snd("UI/click"); var g = Prefab(p.Gun); Say(g != null ? Ui.L($"这是 {Ghost.Plain(g)} 的码", $"This code is for {Ghost.Plain(g)}") : Ui.L("这是另一把枪的码", "This code is for another gun")); return; } p.Name = Ui.L("粘贴的方案", "Pasted build"); Check(p); }
        private void Rename(Spot s, Plan p)
        {
            var box = Ui.Img("name", s.Root, new Color(0.02f, 0.05f, 0.06f, 1)).Rounded(8); box.raycastTarget = true; box.rectTransform.At(12, 6, 280, 38); var port = Ui.Node("port", box.transform).Fill(10, 0, 10, 0); port.gameObject.AddComponent<RectMask2D>(); var t = Ui.Label("t", port, p.Name, 20, Ui.Text, TextAlignmentOptions.MidlineLeft); t.rectTransform.Fill(); var f = box.gameObject.AddComponent<TMP_InputField>(); f.textViewport = port; f.textComponent = t; f.characterLimit = 16; f.text = p.Name; f.caretColor = Ui.Text; f.customCaretColor = true; f.selectionColor = new Color(0.2f, 0.5f, 0.6f, 0.8f); f.onFocusSelectAll = true;
            naming = f; f.onSubmit.AddListener(_ => Done(true)); f.onEndEdit.AddListener(_ => Done(!f.wasCanceled)); void Done(bool ok) { if (naming != f) return; naming = null; renaming = null; if (ok) Shelf.Rename(p, f.text); Later(); } f.ActivateInputField();
        }
        private async void Later() { await UniTask.Yield(); if (!dead && sideOpen && page1 == Page.Plans) Keep(); }

        /// <summary>手上和店里能弄到的东西变了，推荐就要重算。</summary>
        private string Mark() => string.Join(",", bags.Where(b => b != null).SelectMany(b => b).Where(i => i != null).Select(i => i.TypeID).Distinct().OrderBy(i => i)) + "|" + string.Join(",", Ghost.Slots(Real).Where(s => s.slot.Content != null).Select(s => s.slot.Content.TypeID).OrderBy(i => i));
        /// <summary>在光枪替身上逐件试，记下每件单独装上的变化。每帧三件。</summary>
        private async UniTaskVoid Suggest(int my)
        {
            await UniTask.Yield(); if (dead || my != think) return; string mark = Mark(); var sale = Bill.OnSale(); var own = new HashSet<int>(bags.Where(b => b != null).SelectMany(b => b).Where(i => i != null).Select(i => i.TypeID)); foreach (var s in Ghost.Slots(Real)) if (s.slot.Content != null) own.Add(s.slot.Content.TypeID); var made = new List<(string, int, long, List<Shift>)>(); int n = 0; var zero = Ghost.Reader(naked.Gun);
            foreach (var p in places.Where(p => !p.Path.Contains("/")).ToList()) foreach (int t in p.Types)
            {
                bool mine = own.Contains(t); if (!mine && !sale.ContainsKey(t)) continue; var part = Ghost.Fresh(t); if (part == null) continue; if (naked.Put(p.Path, part, out _)) { made.Add((p.Path, t, mine ? 0 : sale[t].price, Reading.Compare(zero, Ghost.Reader(naked.Gun), others))); naked.Put(p.Path, null, out _); } Junk(part); if (++n % 3 == 0) { await UniTask.Yield(); if (dead || my != think) return; }
            }
            weighed.Clear(); weighed.AddRange(made); cached = mark; if (sideOpen && page1 == Page.Plans && naming == null) Keep();
        }

        // ---- 一次换好几件，只换替身 ----
        private static List<(string path, Item off)> Dress(Ghost g, Plan p, bool keepParts)
        {
            var swaps = new List<(string, Item)>(); foreach (var (path, slot) in Ghost.Slots(g.Gun).Where(s => s.slot.Content != null && p.At(s.path) == 0).OrderByDescending(s => s.path.Count(c => c == '/')).ToList()) if (g.Put(path, null, out var off) && off != null) swaps.Add((path, off));
            foreach (var x in p.Parts) { var s = Ghost.Find(g.Gun, x.Path); if (s == null || s.Content != null && s.Content.TypeID == x.Type) continue; var part = Prefab(x.Type) != null ? Ghost.Fresh(x.Type) : null; if (part == null) continue; if (g.Put(x.Path, part, out var off)) swaps.Add((x.Path, off)); else Junk(part); } return swaps;
        }
        private static void Undress(Ghost g, List<(string path, Item off)> swaps) { for (int i = swaps.Count - 1; i >= 0; i--) { g.Put(swaps[i].path, swaps[i].off, out var cur); Junk(cur); } swaps.Clear(); }
        private void TryPlan(Plan p) { if (busy || working) return; aim++; EndTrial(false); trial.AddRange(Dress(ghost, p, true)); foreach (var (path, _) in trial) stage.SlideIn(Ghost.Find(ghost.Gun, path), false); trying = Ghost.Reader(ghost.Gun); stage.Refit(); Numbers(); }

        // ---- 配齐清单 ----
        private void Check(Plan p) { bill = Bill.Of(Real, p, bags); Snd("UI/click"); Turn(Page.Bill); }
        private void BillPage()
        {
            slotName.text = Ui.L("配齐清单", "Parts list"); slotPart.text = bill.Plan.Name; float y = 0; int lack = bill.Count(Bill.Kind.Lack), odd = bill.Count(Bill.Kind.Misfit), buy = bill.Count(Bill.Kind.Buy), have = bill.Count(Bill.Kind.Have), strip = bill.Count(Bill.Kind.Strip); foreach (var r in bill.Rows.OrderBy(r => r.Kind == Bill.Kind.Keep ? 9 : r.Kind == Bill.Kind.Lack ? 0 : r.Kind == Bill.Kind.Misfit ? 1 : r.Kind == Bill.Kind.Buy ? 2 : 3)) BillRow(r, ref y); list.sizeDelta = new Vector2(0, y);
            bool bazaar = lack > 0 && Bazaar.There; Foot(bazaar ? 236 : 176); float at = 8; string sum = buy > 0 ? Ui.L($"要买 {buy} 件，共 ${bill.Total:N0}", $"Buy {buy} for ${bill.Total:N0}") : lack + odd > 0 ? have + strip > 0 ? Ui.L($"{lack + odd} 件弄不到，其余照装", $"{lack + odd} unavailable, the rest will fit") : Ui.L($"{lack + odd} 件弄不到，没有别的可装", $"{lack + odd} unavailable, nothing to fit") : Ui.L("不用花钱", "Nothing to pay"); var t = Ui.Label("sum", foot, sum, 22, Ui.Text); t.fontStyle = FontStyles.Bold; Snug(t, 15); t.rectTransform.At(20, at, 400, 34); bool enough = EconomyManager.IsEnough(new Cost(bill.Total));
            Ui.Label("money", foot, buy > 0 ? (enough ? Ui.L("现有 $", "You have $") : Ui.L("钱不够，现有 $", "Not enough. You have $")) + (EconomyManager.Money + EconomyManager.Cash).ToString("N0") : "", 17, enough ? Ui.Dim : Bad).rectTransform.At(20, at + 32, 400, 28); at += 62;
            if (bazaar) { FootKey(Ui.L("去交易行找缺的", "Look in the market"), 16, at, 408, () => { Errand.Leave(Real, bill.Plan, bags); if (Bazaar.Go(Real.TypeID, bill.Rows.First(r => r.Kind == Bill.Kind.Lack).Type)) return; Errand.Drop(); Say(Ui.L("交易行现在打不开", "The market isn't open now")); }); at += 60; }
            bool any = have + strip + buy > 0; if (buy > 0) { if (have + strip > 0) { FootKey(Ui.L("只装现有的", "Only what I have"), 16, at, 196, () => Go(false).Forget()); FootKey(Ui.L($"买下并装上", "Buy and fit"), 228, at, 196, () => Go(true).Forget()); } else FootKey(Ui.L("买下并装上", "Buy and fit"), 16, at, 408, () => Go(true).Forget()); } else if (any) FootKey(Ui.L("装上", "Fit"), 16, at, 408, () => Go(false).Forget()); else FootKey(Ui.L("返回", "Back"), 16, at, 408, () => Turn(Page.Plans)); TryPlan(bill.Plan);
        }
        private void BillRow(Bill.Row r, ref float y)
        {
            var i = Ui.Img("row", list, Tile).Rounded(12); i.rectTransform.At(4, y, 408, 62); y += 70; i.raycastTarget = true; var h = i.gameObject.AddComponent<Hover>(); h.Wheel = scroll; var pf = Prefab(r.Type); bool dim = r.Kind == Bill.Kind.Keep || r.Kind == Bill.Kind.Strip; if (pf != null) { var c = Ui.Img("icon", i.transform, dim ? new Color(1, 1, 1, 0.5f) : Color.white, IconOf(pf, places.FirstOrDefault(p => p.Path == r.Path)?.Types)); c.preserveAspect = true; c.rectTransform.At(10, 8, 46, 46); }
            Ui.Label("s", i.transform, r.Slot, 15, Ui.Dim).rectTransform.At(68, 6, 190, 26); var n = Ui.Label("n", i.transform, pf != null ? pf.DisplayName : Ui.L("没装这个模组的配件", "Part from a missing mod"), 18, dim ? Ui.Dim : Ui.Text); Snug(n, 12); n.rectTransform.At(68, 28, 206, 34);
            string say = r.Kind switch { Bill.Kind.Keep => Ui.L("已经装着", "Fitted"), Bill.Kind.Have => r.Mine.InInventory == PlayerStorage.Inventory && r.Mine.InInventory != null ? Ui.L("仓库里有", "In storage") : r.Mine.InInventory != null ? Ui.L("背包里有", "In your bag") : Ui.L("从枪上挪过来", "Moved over"), Bill.Kind.Buy => "$" + r.Price.ToString("N0"), Bill.Kind.Lack => Bazaar.There ? Ui.L("商人没有", "Not in shops") : Ui.L("买不到", "Not sold"), Bill.Kind.Misfit => Ui.L("装不上", "Doesn't fit"), _ => Ui.L("卸下", "Take off") }; bool bad = r.Kind == Bill.Kind.Lack || r.Kind == Bill.Kind.Misfit;
            var a = Ui.Label("a", i.transform, say, 18, bad ? Bad : dim ? Ui.Dim : r.Kind == Bill.Kind.Buy ? Ui.Text : Good, TextAlignmentOptions.TopRight); a.rectTransform.At(270, r.Kind == Bill.Kind.Buy ? 8 : 18, 124, 32); if (r.Kind == Bill.Kind.Buy) { var f = Ui.Label("f", i.transform, r.Shop.DisplayName, 15, Ui.Dim, TextAlignmentOptions.TopRight); f.overflowMode = TextOverflowModes.Ellipsis; f.rectTransform.At(270, 34, 124, 26); }
        }
        /// <summary>按下确认才走到这里。做的时候清单重新核对一遍，免得东西已经被挪走。</summary>
        private async UniTaskVoid Go(bool buy)
        {
            if (busy || working || bill == null) return; working = true; think++; aim++; var plan = bill.Plan; long told = bill.Total; int failed = 0; bool broke = false; EndTrial(false);
            try
            {
                var fresh = Bill.Of(Real, plan, bags); if (buy && fresh.Total > told) { bill = fresh; working = false; Say(Ui.L("价格变了，请再看一眼清单", "Prices changed. Please check again")); Paper(); return; } bill = fresh;
                (failed, broke) = await bill.Do(Real, bags, buy, () => dead || Real == null, r => { if (!dead) Snd(r.Kind == Bill.Kind.Strip ? "SFX/Combat/Gun/unload" : "UI/confirm"); });
            }
            catch (Exception e) { Debug.LogError("[Gunsmith] 配齐中断: " + e); failed++; } finally { working = false; }
            if (dead) return; if (broke) { Say(Ui.L("钱不够，一件都没买", "Not enough money. Nothing was bought")); Paper(); return; } page1 = Page.Plans; After("", false, bill.Rows.Where(r => r.Kind == Bill.Kind.Have || r.Kind == Bill.Kind.Buy).Select(r => r.Path).ToList()).Forget(); bool half = !Current().Same(plan); Say(!half ? Ui.L($"「{plan.Name}」装好了", $"{plan.Name} fitted") : Ui.L("装上了能装的，其余还缺", "Fitted what was available"));
        }

        // ---- 试枪 ----
        private readonly List<(Image dot, Volley.Hit hit, bool mine)> holes = new List<(Image, Volley.Hit, bool)>(); private float shotAt = -1; private int fired; private TextMeshProUGUI verdict;
        private void RangePage()
        {
            slotName.text = Ui.L("试枪", "Test fire"); slotPart.text = Ui.L("按住连发，不压枪，开着镜", "Full auto, no compensation, aiming"); holes.Clear(); int n = Mathf.Clamp(Mathf.RoundToInt(baseline("Capacity")), 5, 15); var a = Volley.Fire(Ghost.Reader(naked.Gun), n, 11); var b = Volley.Fire(baseline, n, 11);
            var board = Ui.Img("board", list, new Color(0.75f, 0.9f, 0.95f, 0.06f)).Rounded(16); board.rectTransform.At(4, 4, 408, 430); float far = Mathf.Max(60, a.Concat(b).Max(h => Mathf.Max(h.Y / 380, Mathf.Abs(h.X - a[0].X) / 180)) * 380), k = 380 / far; var aimed = Ui.Img("aim", board.transform, new Color(1, 1, 1, 0.35f), Ui.Hoop); aimed.rectTransform.anchorMin = aimed.rectTransform.anchorMax = new Vector2(0.5f, 0); aimed.rectTransform.anchoredPosition = new Vector2(0, 30); aimed.rectTransform.sizeDelta = Vector2.one * 44; // 第一发瞄的地方
            foreach (var (set, mine) in new[] { (a, false), (b, true) }) foreach (var h in set) { var d = Ui.Img("hit", board.transform, mine ? Good : new Color(0.75f, 0.82f, 0.85f, 0.4f), Ui.Round(60)); d.type = Image.Type.Simple; var r = d.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0); r.sizeDelta = Vector2.one * (mine ? 16 : 12); r.anchoredPosition = new Vector2(Mathf.Clamp((h.X - set[0].X) * k, -190, 190), 30 + Mathf.Clamp(h.Y * k, -20, 385)); d.gameObject.SetActive(false); holes.Add((d, h, mine)); }
            float x = Volley.Spread(a), z = Volley.Spread(b); bool bare = Real.Slots.All(s => s.Content == null); verdict = Ui.Label("v", list, "", 20, Ui.Text); verdict.enableWordWrapping = true; verdict.rectTransform.At(16, 448, 384, 64); string line = bare ? Ui.L("这是光枪。装上配件再来，会和光枪放在一起比", "Bare gun. Fit parts and compare") : Mathf.Abs(z / x - 1) < 0.03f ? Ui.L("和光枪差不多", "About the same as bare") : z < x ? Ui.L($"比光枪集中 {(1 - z / x) * 100:0}%", $"{(1 - z / x) * 100:0}% tighter than bare") : Ui.L($"比光枪散 {(z / x - 1) * 100:0}%", $"{(z / x - 1) * 100:0}% looser than bare"); verdict.text = line + "\n<size=16><color=#8FA1A4>" + Ui.L("绿点是现在这套，灰点是光枪。按原版数值推算，不是真开枪", "Green: this build. Grey: bare gun. Calculated, not live fire") + "</color></size>"; bool live = Field.Can(Real); list.sizeDelta = new Vector2(0, 520); Foot(live ? 132 : 72); if (live) FootKey(Ui.L("去靶场真打两枪", "Shoot it for real"), 16, 70, 408, () => { if (!busy && !working) Field.Go(Real, bags, view).Forget(); }); FootKey(Ui.L("再打一梭子", "Fire again"), 16, 10, 408, () => { foreach (var q in holes) q.dot.gameObject.SetActive(false); shotAt = Time.unscaledTime; fired = 0; }); shotAt = Time.unscaledTime + 0.12f; fired = 0;
        }
        private void Shots() { if (!sideOpen || page1 != Page.Range || shotAt < 0 || Time.unscaledTime < shotAt) return; float t = Time.unscaledTime - shotAt; int n = 0; bool left = false; foreach (var (dot, hit, mine) in holes) { if (hit.Time > t) { left = true; continue; } if (mine) n++; if (dot != null && !dot.gameObject.activeSelf) dot.gameObject.SetActive(true); } if (n > fired) { fired = n; stage.Recoil(); } if (!left) shotAt = -1; }
    }
}
