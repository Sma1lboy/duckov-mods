using System;
using System.Collections.Generic;
using System.Linq;
using Market.Core;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>配装整页左边：现在身上、我的方案、最近三次出击。存、改名、覆盖、排序都在这一列里点完，删除要按住。</summary>
    public sealed partial class KitView
    {
        private sealed class Row { public Btn b, save, name, up, down, drop; public Image gun, hat, vest; public TextMeshProUGUI t1, t2, t3, hatT, vestT; public RectTransform tools; public Kit k; public string seen; public Spring y; public bool placed; public float h; }
        private readonly List<Row> rows = new List<Row>(); private readonly Dictionary<string, (bool ready, long cost, int miss, long worth)> states = new Dictionary<string, (bool, long, int, long)>(); private RectTransform planList; private TextMeshProUGUI mineCap, raidCap; private Btn keep, over; private bool covering; private TMP_InputField naming; private Kit named;
        private const float RowH = 116, ToolH = 58;

        private void BuildPlans(RectTransform box, float h, float top)
        {
            covering = false; var left = Ui.Glass("plans", box).rectTransform.At(0, top, Side, h); intro.Add(Body.Of(left).From(-90, 0)); var list = Ui.Node("list", left).At(16, 16, Side - 32, h - 16 - 104); Grid.List(list, out _, out planList); mineCap = Ui.Label("cap", planList, "", 23, Ui.Dim, TextAlignmentOptions.Left, true); raidCap = Ui.Label("cap2", planList, L("最近三次出击，自动记的", "Last three raids"), 23, Ui.Dim, TextAlignmentOptions.Left, true);
            keep = Ui.Button("keep", left, L("存成新方案", "Save as new"), 25, Keep, 14); over = Ui.Button("over", left, "", 23, () => { covering = !covering; Plans(); }, 14);
        }
        private void Keep()
        {
            covering = false; if (draft.Empty) { Say(L("这一套是空的", "This loadout is empty")); return; } var c = Kits.Add(draft, Kits.Title(draft)); if (c == null) { Say(L($"最多存 {Kits.MostSaved} 套，先删一套或者覆盖一套", $"Up to {Kits.MostSaved}. Delete or replace one")); return; }
            kit = c; draft = Kits.Copy(c); Duckov.AudioManager.Post("UI/confirm"); Refresh(false); planList.anchoredPosition = Vector2.zero; Rename(c); // 存好就能直接打字起名，不想起就不管它
        }
        /// <summary>用正在看的这一份盖掉一套，留七秒可以撤销。</summary>
        private void Cover(Kit at) { covering = false; var was = Kits.Cover(at, draft); if (was == null) { Say(L("这一套是空的", "This loadout is empty")); Plans(); return; } kit = Kits.Saved.First(x => x.id == at.id); draft = Kits.Copy(kit); states.Remove(at.id); Duckov.AudioManager.Post("UI/confirm"); Say(L($"已覆盖「{Called(kit)}」", $"Replaced \"{Called(kit)}\""), true, () => { var b = Kits.Undo(was); if (b != null) { states.Remove(b.id); Take(b); } }); Refresh(false); }
        private static string Called(Kit k) => k.name != "" ? k.name : Kits.Title(k);

        // ---- 改名：直接在那一行里打字 ----
        private void Rename(Kit k)
        {
            EndName(false); var row = rows.FirstOrDefault(r => r.k == k); if (row == null) return; named = k; naming = Ui.Input("name", row.b.transform, L("起个名字", "Name it"), 24, _ => { }); ((RectTransform)naming.transform).At(104, 8, Side - 32 - 104 - 12, 46); naming.GetComponent<Image>().color = new Color(0.02f, 0.05f, 0.06f, 1); naming.characterLimit = 16; naming.text = Called(k); naming.onSubmit.AddListener(_ => EndName(true)); naming.onEndEdit.AddListener(_ => EndName(true)); naming.Select(); naming.ActivateInputField();
        }
        private void EndName(bool save) { if (naming == null) return; var f = naming; var k = named; naming = null; named = null; MarketView.Typing(false); f.onEndEdit.RemoveAllListeners(); f.onSubmit.RemoveAllListeners(); if (save && k != null && Called(k) != f.text) Kits.Rename(k, f.text); f.gameObject.SetActive(false); Destroy(f.gameObject); if (entered && open) Plans(); }

        /// <summary>方案行右边的小图：头盔、护甲，角上写几级。几套用同一把枪时靠它们认。</summary>
        private static (Image, TextMeshProUGUI) Small(Transform t, float x, float y) { var i = Ui.Img("small", t, Color.white); i.preserveAspect = true; i.rectTransform.At(x, y, 56, 52); var p = Ui.Img("lv", i.transform, new Color(0.02f, 0.05f, 0.06f, 0.8f), 6); p.rectTransform.At(16, 32, 40, 20); var l = Ui.Label("t", p.transform, "", 16, Color.white, TextAlignmentOptions.Center, true); l.rectTransform.Fill(); return (i, l); }
        private void Wears(Image i, TextMeshProUGUI l, Kit k, string slot, int tier) { var p = k.worn.FirstOrDefault(x => x.slot == slot); i.sprite = p != null ? Icon(p.item.id) : null; i.gameObject.SetActive(i.sprite != null); l.text = L($"{tier} 级", $"Lv.{tier}"); l.transform.parent.gameObject.SetActive(tier > 0); }
        private Row NewRow()
        {
            float w = Side - 32; var r = new Row(); r.b = Ui.Button("plan", planList, "", 20, () => { if (covering && Kits.Saved.Contains(r.k)) Cover(r.k); else if (r.k != kit || Edited) { covering = false; Take(r.k); } }, 14); var t = r.b.transform; r.gun = Ui.Img("g", t, Color.white); r.gun.preserveAspect = true; r.gun.rectTransform.At(12, 16, 84, 84); (r.hat, r.hatT) = Small(t, w - 66, 5); (r.vest, r.vestT) = Small(t, w - 66, 59); r.t1 = Snug(Ui.Label("t1", t, "", 25, Color.white, TextAlignmentOptions.Left, true), 19); r.t1.rectTransform.At(108, 10, w - 180, 36); r.t2 = Snug(Ui.Label("t2", t, "", 20, Ui.Text), 16); r.t2.rectTransform.At(108, 46, w - 180, 28); r.t3 = Snug(Ui.Label("t3", t, "", 20, Ui.Dim, TextAlignmentOptions.Left, true), 16); r.t3.rectTransform.At(108, 76, w - 180, 28);
            r.tools = Ui.Node("tools", t).At(12, RowH - 4, w - 24, ToolH - 8); r.save = Ui.Button("save", r.tools, L("保存改动", "Save"), 20, () => Cover(r.k), 10); r.name = Ui.Button("name", r.tools, L("改名", "Rename"), 20, () => Rename(r.k), 10); r.up = Ui.Button("up", r.tools, "↑", 24, () => { Kits.Move(r.k, -1); Plans(); }, 10); r.down = Ui.Button("down", r.tools, "↓", 24, () => { Kits.Move(r.k, 1); Plans(); }, 10);
            r.drop = Ui.Button("drop", r.tools, L("按住删除", "Hold to delete"), 20, () => { var k = r.k; int i = Kits.Saved.ToList().IndexOf(k); Kits.Drop(k); Say(L($"删掉了「{Called(k)}」", $"Deleted \"{Called(k)}\"")); Take(i >= 0 && i < Kits.Saved.Count ? Kits.Saved[i] : null); }, 10); r.drop.hold = 0.7f; return r;
        }
        /// <summary>把左边这一列重画一遍。内容没变的行不动。</summary>
        private void Plans()
        {
            if (planList == null || draft == null) return; var all = All(); float w = Side - 32, y = 0; int n = 0, saved = Kits.Saved.Count; mineCap.text = L("我的方案", "My loadouts") + $"　{saved} / {Kits.MostSaved}"; raidCap.gameObject.SetActive(Kits.Sorties.Count > 0); foreach (var k in all)
            {
                if (n == rows.Count) rows.Add(NewRow()); var r = rows[n]; bool mine = n > 0 && n <= saved, sel = k == kit, edited = sel && Edited, target = covering && mine; if (n == 1) { mineCap.rectTransform.At(4, y, w, 32); y += 40; } if (n == saved + 1) { if (saved == 0 && n == 1) { } raidCap.rectTransform.At(4, y + 8, w, 32); y += 48; }
                r.h = RowH + (sel && mine && !covering ? ToolH : 0); r.y.To = y; if (!r.placed || r.k != k && !r.b.gameObject.activeSelf) { r.y = new Spring(y, Feel.Pop); r.placed = true; } r.k = k; r.b.gameObject.SetActive(true); y += r.h + 8; n++;
                bool known = states.TryGetValue(k.id, out var s); if (sel) { known = true; s = (fit.Ready, Cost, gaps.Count, Kits.Worth(draft)); } var show = sel ? draft : k; int vest = Kits.Tier(show, "Armor"), hat = Kits.Tier(show, "Helmat"); var gun = show.worn.FirstOrDefault(p => p.slot == "PrimaryWeapon") ?? show.worn.FirstOrDefault(p => p.slot == "SecondaryWeapon") ?? show.worn.FirstOrDefault();
                string t1 = k == now ? L("现在身上", "Wearing now") : mine ? Called(k) : Kits.Title(k), t2 = known ? L("值 ", "Worth ") + Ui.Num(s.worth) : "", t3 = target ? L("点一下，用右边这套盖掉它", "Tap to replace this one") : edited ? L("改过，还没存", "Edited, not saved") + (s.cost > 0 ? L("　补齐 ", "   Missing ") + Ui.Num(s.cost) : "") : !known ? "" : s.ready ? (k == now ? Kits.Title(k) : L("齐了", "Ready")) + (!mine && k != now ? "　" + k.when + (k.name != "" ? " " + k.name : "") : "") : L($"缺 {s.miss} 样", $"{s.miss} missing") + (s.cost > 0 ? L("　补齐 ", ", ") + Ui.Num(s.cost) : "");
                string now1 = k.id + t1 + t2 + t3 + sel + edited + target + r.h + (gun?.item.id ?? 0) + "/" + show.worn.FirstOrDefault(p => p.slot == "Helmat")?.item.id + "/" + show.worn.FirstOrDefault(p => p.slot == "Armor")?.item.id + (mine ? n + "/" + saved : ""); r.b.Rect.sizeDelta = new Vector2(w, r.h); if (now1 == r.seen) continue; r.seen = now1; Wears(r.hat, r.hatT, show, "Helmat", hat); Wears(r.vest, r.vestT, show, "Armor", vest); r.gun.sprite = gun != null ? Icon(gun.item.id) : null; r.gun.enabled = r.gun.sprite != null; r.t1.text = t1; r.t2.text = t2; r.t3.text = t3; r.t3.color = target ? Color.white : edited || known && !s.ready ? Ui.Amber : Ui.Green; r.b.face.color = target ? new Color(0.12f, 0.88f, 0.56f, 0.16f) : sel ? new Color(1, 1, 1, 0.17f) : Ui.Field;
                r.tools.gameObject.SetActive(r.h > RowH); if (r.h <= RowH) continue; float tw = w - 24, x = 0; void Put(Btn b, float bw, bool on = true) { b.gameObject.SetActive(on); if (!on) return; b.Rect.At(x, 0, bw, ToolH - 10); x += bw + 8; } Put(r.save, 104, edited); Put(r.name, edited ? 74 : 96); Put(r.up, 46); r.up.Enable(k != Kits.Saved[0]); Put(r.down, 46); r.down.Enable(k != Kits.Saved[saved - 1]); Put(r.drop, tw - x);
            }
            for (int i = n; i < rows.Count; i++) { rows[i].b.gameObject.SetActive(false); rows[i].seen = null; } planList.sizeDelta = new Vector2(0, y); mineCap.gameObject.SetActive(saved > 0); bool canOver = saved > 0; float full = Side - 32, h = bodyH; keep.Rect.At(16, h - 88, canOver ? full * 0.56f : full, 72); over.gameObject.SetActive(canOver); over.Rect.At(16 + full * 0.56f + 8, h - 88, full * 0.44f - 8, 72); over.label.text = covering ? L("先不覆盖", "Cancel") : L("覆盖一套", "Replace one"); over.Select(covering);
        }
        /// <summary>每帧：行滑到该在的位置；别的方案差多少钱一帧算一套，不卡开页。</summary>
        private void Rows()
        {
            float dt = Runner.Delta; foreach (var r in rows) if (r.placed && r.b.gameObject.activeSelf) { r.y.Step(dt); r.b.Rect.At(0, r.y.X, Side - 32, r.h); }
            if (draft == null || busy) return; foreach (var k in All()) if (k != kit && !states.ContainsKey(k.id)) { var f = Kits.Check(k); var g = Kits.Gaps(f); states[k.id] = (f.Ready, g.Sum(x => x.cost), g.Count, Kits.Worth(k)); Plans(); break; }
        }
    }
}
