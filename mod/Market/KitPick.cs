using System;
using System.Collections.Generic;
using System.Linq;
using Market.Core;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Market
{
    /// <summary>
    /// 换东西的那一列，盖在背包栏上。先列手上有的，再列要买的和价钱。
    /// 装备槽：点一下就换进草稿，鼠标停着时鸭子先试给你看；子弹和药：加减数量。这里不花钱，也不动真东西。
    /// </summary>
    public sealed partial class KitView
    {
        private sealed class Line { public Btn b, less, more; public Image tint, icon; public TextMeshProUGUI name, say, price, count; public Kits.Choice c; public bool skip; }
        private readonly List<Line> picks = new List<Line>(); private string picking; /* 槽的名字，或者「#ammo」这样的一类 */ private Body pickBody; private RectTransform pickBox, pickList; private TextMeshProUGUI pickHead, pickTip, pickNone; private readonly List<TextMeshProUGUI> pickCaps = new List<TextMeshProUGUI>(); private List<(Kits.Choice c, bool skip)> plan = new List<(Kits.Choice, bool)>(); private int ownN, fed; private float feedY; private bool Many => picking != null && picking[0] == '#';

        private void BuildPick(RectTransform host, float h)
        {
            picks.Clear(); pickCaps.Clear(); pickBox = Ui.Node("pick", host).Fill(); var catcher = pickBox.gameObject.AddComponent<Image>(); catcher.color = Color.clear; pickBody = Body.Of(pickBox).From(70, 0); pickHead = Ui.Label("h", pickBox, "", 28, Color.white, TextAlignmentOptions.Left, true); pickHead.rectTransform.At(24, 16, Bagw - 110, 42); pickTip = Ui.Label("tip", pickBox, "", 20, Ui.Dim); pickTip.rectTransform.At(24, 56, Bagw - 110, 28);
            var x = Ui.Button("x", pickBox, "×", 34, () => Pick(null), 12); x.Rect.At(Bagw - 20 - 56, 16, 56, 56); var list = Ui.Node("list", pickBox).At(20, 94, Bagw - 40, h - 94 - 20); Grid.List(list, out _, out pickList); for (int i = 0; i < 2; i++) pickCaps.Add(Ui.Label("cap", pickList, i == 0 ? L("手上有的", "You own") : L("要买的", "For sale"), 21, Ui.Dim, TextAlignmentOptions.Left, true)); pickNone = Ui.Label("none", pickBox, L("手上没有，现在也没有人卖", "You have none and nobody sells it now"), 23, Ui.Dim, TextAlignmentOptions.Center); pickNone.enableWordWrapping = true; pickNone.rectTransform.At(60, h / 2 - 60, Bagw - 120, 80); pickBody.Shut();
        }
        /// <summary>打开、换到另一格，或者收起（空）。</summary>
        private void Pick(string what, bool quick = false)
        {
            if (pickBox == null) return; trying = null; if (what != null && what == picking) what = null; bool was = picking != null; picking = what; if (stage != null) { stage.Look(what != null && what[0] != '#' ? what : null); if (draft != null) stage.Wear(Kits.After(draft)); } if (what == null) { if (quick) pickBody.Shut(); else if (was) pickBody.Hide(); bagBody.Show(); if (was && entered && draft != null && fit != null) Slots(false); return; }
            var s = CharacterMainControl.Main.CharacterItem.Slots.GetSlot(what); pickHead.text = Many ? PocketName(what.Substring(1)) : s != null ? s.DisplayName : what; pickTip.text = Many ? L("加进这一套，出发前才拿、才买", "Added to the loadout, bought only when you confirm") : L("点一下换上看看，买齐时才花钱", "Tap to try. You pay only when you confirm"); var (own, buy) = Many ? Kits.Stock(draft, what.Substring(1)) : Kits.Choices(draft, what);
            plan = own.Select(c => (c, false)).Concat(buy.Select(c => (c, false))).ToList(); ownN = own.Count; if (!Many) { var on = draft.worn.FirstOrDefault(p => p.slot == what); int at = on == null ? -1 : plan.FindIndex(p => p.c.id == on.item.id && (!p.c.own || Shape(p.c.goods) == Shape(on.item))); if (at >= 0) { var x = plan[at]; plan.RemoveAt(at); plan.Insert(at < ownN ? 0 : ownN, x); } } /* 现在选着的排在那一组最前 */ if (!Many) { plan.Insert(0, (null, true)); ownN++; } fed = 0; feedY = 0; foreach (var l in picks) l.b.gameObject.SetActive(false); pickCaps[0].gameObject.SetActive(false); pickCaps[1].gameObject.SetActive(false); pickNone.gameObject.SetActive(own.Count + buy.Count == 0); pickList.anchoredPosition = Vector2.zero; pickList.sizeDelta = Vector2.zero; bagBody.Hide(); if (was) pickBody.Bump(0.03f); else pickBody.Show(); Feed(); Slots(false);
        }
        /// <summary>一帧铺十行，几十把枪也不卡。</summary>
        private void Feed()
        {
            if (picking == null || fed >= plan.Count) return; float w = Bagw - 40; for (int i = 0; i < 10 && fed < plan.Count; i++, fed++)
            {
                int cap = fed == 0 && ownN > 0 ? 0 : fed == ownN ? 1 : -1; if (cap >= 0) { if (feedY > 0) feedY += 10; pickCaps[cap].gameObject.SetActive(true); pickCaps[cap].rectTransform.At(4, feedY, w, 32); feedY += 38; }
                if (fed == picks.Count) picks.Add(NewLine(w)); var l = picks[fed]; (l.c, l.skip) = plan[fed]; l.b.gameObject.SetActive(true); l.b.Rect.At(0, feedY, w, 90); feedY += 98; Paint(l); if (fed < 12) { var m = Body.Of(l.b).From(50, 0); m.Shut(); m.Show(0.02f * fed); } else Body.Of(l.b).Show();
            }
            pickList.sizeDelta = new Vector2(0, feedY); Marks();
        }
        private Line NewLine(float w)
        {
            var l = new Line(); l.b = Ui.Button("line", pickList, "", 20, () => Choose(l), 12); var t = l.b.transform; l.tint = Ui.Img("t", t, Color.clear, 12); l.tint.rectTransform.Fill(); l.icon = Ui.Img("i", t, Color.white); l.icon.preserveAspect = true; l.icon.rectTransform.At(12, 8, 86, 74); l.name = Snug(Ui.Label("n", t, "", 24, Color.white, TextAlignmentOptions.Left, true), 17); l.name.rectTransform.At(112, 12, w - 112 - 180, 34); l.say = Snug(Ui.Label("s", t, "", 19, Ui.Dim), 16); l.say.rectTransform.At(112, 48, w - 112 - 180, 28); l.price = Ui.Label("p", t, "", 25, Color.white, TextAlignmentOptions.Right, true); l.price.rectTransform.At(w - 16 - 150, 0, 150, 90);
            l.less = Ui.Button("-", t, "−", 28, () => Add(l, -1), 10); l.less.Rect.At(w - 12 - 172, 34, 48, 48); l.more = Ui.Button("+", t, "+", 28, () => Add(l, 1), 10); l.more.Rect.At(w - 12 - 48, 34, 48, 48); l.count = Ui.Label("c", t, "", 23, Color.white, TextAlignmentOptions.Center, true); l.count.rectTransform.At(w - 12 - 124, 34, 76, 48); l.b.gameObject.AddComponent<Hover>().Set(() => Try(l), () => Try(null)); return l;
        }
        private void Paint(Line l)
        {
            var c = l.c; var d = c != null ? Bridge.Def(c.id) : null; l.icon.enabled = c != null; l.less.gameObject.SetActive(Many); l.more.gameObject.SetActive(Many); l.count.gameObject.SetActive(Many); l.price.rectTransform.At(Bagw - 40 - 16 - 150, 0, 150, Many ? 38 : 90); l.price.fontSize = Many ? 20 : 25; l.name.rectTransform.sizeDelta = new Vector2(Bagw - 40 - 112 - (Many ? 196 : 180), 34);
            if (c == null) { l.name.text = L("这个槽不带", "Leave empty"); l.say.text = ""; l.price.text = ""; l.tint.color = Color.clear; l.name.rectTransform.At(24, 28, 400, 34); return; } l.name.rectTransform.At(112, 12, l.name.rectTransform.sizeDelta.x, 34); l.icon.sprite = Icon(c.id); l.name.text = Name(c.id); l.tint.color = d != null ? Ui.Alpha(Ui.OfValue(d.value, d.quality), 0.06f) : Color.clear;
            var say = new List<string>(); if (d != null && Kinds.Graded(d)) say.Add(L($"{Kinds.Level(d)} 级", $"Lv.{Kinds.Level(d)}")); int parts = c.goods?.slots.Count(s => s.item != null) ?? 0; if (c.own) { say.Add(c.on ? L("在身上", "On you") : c.bag ? L("在背包", "In your bag") : L("在仓库", "In stash")); if (parts > 0) say.Add(L($"带 {parts} 个配件", $"{parts} parts")); if (c.have > 1) say.Add(L($"{c.have:N0} 个", $"×{c.have:N0}")); if (c.dur < 0.995) say.Add(L($"耐久 {c.dur * 100:0}%", $"{c.dur * 100:0}%")); } else say.Add(c.none ? L("现在没人卖", "Not for sale now") : c.bazaar ? L("交易行", "Market") : L("商人", "Merchant"));
            l.say.text = string.Join(L("　", "   "), say); l.say.color = c.own && c.dur < 0.3 ? Ui.Amber : Ui.Dim; int step = Kits.Step(c.id); l.price.text = c.own ? (Many ? "" : L("有", "Owned")) : c.none ? "" : Ui.Num(c.cost) + (Many && step > 1 ? L($" / {step} 发", $" / {step}") : ""); l.price.color = c.own ? Ui.Green : c.cost <= Funds ? Color.white : Ui.Amber;
        }
        /// <summary>哪一行是现在选着的、各带了几个。</summary>
        private void Marks()
        {
            if (picking == null) return; var p = draft.worn.FirstOrDefault(x => x.slot == picking); string mark = p == null ? null : Shape(p.item); for (int i = 0; i < fed && i < picks.Count; i++) { var l = picks[i]; bool sel; if (Many) { int n = Kits.Carried(draft, l.c.id); l.count.text = n.ToString("N0"); l.count.color = n > 0 ? Color.white : Ui.Dim; l.less.Enable(n > 0); sel = n > 0; } else sel = l.skip ? p == null : p != null && l.c.id == p.item.id && (!l.c.own || Shape(l.c.goods) == mark); l.b.face.color = sel ? new Color(1, 1, 1, 0.19f) : Ui.Field; if (l.c != null && !(l.c.own && l.c.dur < 0.3)) l.say.color = sel ? Ui.Text : Ui.Dim; }
        }
        private static string Shape(Goods g) => g.id + "(" + string.Join(",", g.slots.Where(s => s.item != null).OrderBy(s => s.k, StringComparer.Ordinal).Select(s => s.k + Shape(s.item))) + ")";
        private void Choose(Line l) { if (Many) { Add(l, 1); return; } Duckov.AudioManager.Post("UI/click"); trying = null; Edit(Kits.Put(draft, picking, l.skip ? null : l.c.goods)); }
        private void Add(Line l, int by) { int n = Kits.Carried(draft, l.c.id) + by * Kits.Step(l.c.id); Duckov.AudioManager.Post("UI/click"); Edit(Kits.Carry(draft, l.c.id, Mathf.Max(0, n))); Body.Of(l.count).Bump(0.16f); }

        // ---- 鼠标停在哪一件，鸭子先穿上看看；移开就换回来 ----
        private Line trying; private void Try(Line l) { if (Many || picking == null || l == trying || stage == null) return; trying = l; stage.Wear(Kits.After(l == null ? draft : Kits.Put(draft, picking, l.skip ? null : l.c.goods))); }
        private sealed class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler { private Action on, off; public void Set(Action a, Action b) { on = a; off = b; } public void OnPointerEnter(PointerEventData e) => on(); public void OnPointerExit(PointerEventData e) => off(); }
    }
}
