using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using Market.Core;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>配装整页：鸭子两边的装备槽，和右边背包里带的。每一格都能点开换。</summary>
    public sealed partial class KitView
    {
        private sealed class Cell { public string slot; public Btn b; public Image tint, icon; public TextMeshProUGUI cap, name, say, tier; public Btn bench; public readonly List<Image> bits = new List<Image>(); public string seen; public int id = -1; public bool tiny; }
        private readonly List<Cell> cells = new List<Cell>(); private static readonly string[] Worn = { "Helmat", "FaceMask", "Headset", "Armor", "Backpack" }, Arms = { "PrimaryWeapon", "SecondaryWeapon", "MeleeWeapon" }; private static readonly Color Dark = new Color(0.03f, 0.062f, 0.074f, 0.78f), Lit = new Color(0.2f, 0.27f, 0.29f, 0.92f);

        private void BuildSlots(RectTransform box, float w, float h)
        {
            var me = CharacterMainControl.Main?.CharacterItem; if (me == null) return; bool Has(string s) => me.Slots.GetSlot(s) != null; var left = Worn.Where(Has).ToList(); var right = Arms.Where(Has).ToList(); var rest = me.Slots.Where(s => s != null && !Worn.Contains(s.Key) && !Arms.Contains(s.Key)).Select(s => s.Key).ToList();
            const float gap = 12, lw = 236, rw = 392; const int across = 3; float tall = (h - gap * (left.Count - 1)) / Mathf.Max(1, left.Count); for (int i = 0; i < left.Count; i++) Make(left[i], box, 0, i * (tall + gap), lw, tall, -60);
            // 右边：主副武器大，近战矮一点，图腾这类排在下面
            float small = (rw - gap * (across - 1)) / across, under = Mathf.CeilToInt(rest.Count / (float)across) * (small + gap), one = (h - under - gap * Mathf.Max(0, right.Count - 1)) / (right.Count - (right.Contains("MeleeWeapon") ? 0.5f : 0)), y = 0; foreach (var s in right) { float th = s == "MeleeWeapon" ? one * 0.5f : one; Make(s, box, w - rw, y, rw, th, 60); y += th + gap; }
            for (int i = 0; i < rest.Count; i++) Make(rest[i], box, w - rw + i % across * (small + gap), y + i / across * (small + gap), small, small, 60);
        }
        private void Make(string slot, Transform box, float x, float y, float w, float h, float from)
        {
            var c = new Cell { slot = slot, tiny = h < 150 && w < 150 }; c.b = Ui.Button("slot", box, "", 20, () => Pick(picking == slot ? null : slot), 14); c.b.Rect.At(x, y, w, h); c.b.face.color = Dark; var t = c.b.transform; bool wide = w > 300, big = wide && h > 200;
            c.tint = Ui.Img("tint", t, Color.clear, 14); c.tint.rectTransform.Fill(); c.icon = Ui.Img("i", t, Color.white); c.icon.preserveAspect = true; if (c.tiny) c.icon.rectTransform.At(16, 14, w - 32, h - 28); else if (big) c.icon.rectTransform.At(6, 30, w - 104, h - 96); else if (wide) c.icon.rectTransform.At(w / 2 - 20, 8, w / 2, h - 16); else c.icon.rectTransform.At(w / 2 - 92, 30, 184, h - 84); /* 图标自己四周留了白，画大一点正好 */
            c.cap = Ui.Label("cap", t, "", c.tiny ? 17 : 20, Ui.Dim, c.tiny ? TextAlignmentOptions.Center : TextAlignmentOptions.Left); c.cap.rectTransform.At(c.tiny ? 8 : 16, c.tiny ? h - 32 : 8, w - (c.tiny ? 16 : 32), 28); c.tier = Ui.Label("tier", t, "", 24, Color.white, TextAlignmentOptions.Right, true); c.tier.rectTransform.At(w - 16 - 150, 8, 150, 32);
            float tw = w - 32 - (big ? 104 : 0); c.name = Ui.Label("n", t, "", wide ? 25 : 22, Color.white, TextAlignmentOptions.Left, true); c.name.rectTransform.At(16, h - 74, tw, 34); Snug(c.name, 17); c.say = Ui.Label("s", t, "", 20, Ui.Dim, TextAlignmentOptions.Left, true); c.say.rectTransform.At(16, h - 40, tw, 30); Snug(c.say, 16); if (c.tiny) { c.name.gameObject.SetActive(false); c.say.gameObject.SetActive(false); }
            if (big)
            {
                for (int i = 0; i < 6; i++) { var bit = Ui.Img("bit", t, new Color(1, 1, 1, 0.06f), 8); bit.rectTransform.At(w - 16 - 40 - i / 3 * 44, 46 + i % 3 * 44, 40, 40); var bi = Ui.Img("i", bit.transform, Color.white); bi.preserveAspect = true; bi.rectTransform.Fill(3, 3, 3, 3); c.bits.Add(bit); }
                c.bench = Ui.Button("bench", t, L("改枪", "Modify"), 20, () => Bench(slot), 9); c.bench.Rect.At(w - 12 - 96, h - 12 - 46, 96, 46);
            }
            intro.Add(Body.Of(c.b).From(from, 0)); cells.Add(c);
        }
        /// <summary>放不下就缩一点字，最小到 min。</summary>
        private static TextMeshProUGUI Snug(TextMeshProUGUI t, float min) { t.fontSizeMax = t.fontSize; t.fontSizeMin = min; t.enableAutoSizing = true; return t; }

        /// <summary>这一样从哪来：身上、仓库，还是要花钱买。</summary>
        private (string text, Color c) Where(Fitting.Row r)
        {
            if (r.Lack == 0) return r.from.All(x => x.o.slot != null || x.o.bag) ? (L("在身上", "On you"), Ui.Green) : (L("在仓库", "In stash"), Ui.Text);
            var g = gaps.FirstOrDefault(x => x.id == r.id); string much = ""; return g != null && g.Can ? (much + L("要买 ", "Buy ") + Ui.Num(g.cost), Ui.Amber) : (much + L("买不到", "Not for sale"), Ui.Red);
        }
        private void Slots(bool switched)
        {
            var me = CharacterMainControl.Main?.CharacterItem; if (me == null) return; var off = Kits.Extras(draft); int k = 0; foreach (var c in cells)
            {
                var r = fit.rows.FirstOrDefault(x => x.kind == Fitting.Kind.Worn && x.slot == c.slot); var real = me.Slots.GetSlot(c.slot); var on = real?.Content; var d = r != null ? Bridge.Def(r.id) : null; bool gun = d?.gun == true, stays = false; string cap = c.slot == "PrimaryWeapon" ? L("主武器", "Primary") : c.slot == "SecondaryWeapon" ? L("副武器", "Secondary") : real != null ? real.DisplayName : c.slot, name, say, tier = ""; Color tone; var parts = fit.rows.Where(x => x.kind == Fitting.Kind.Part && x.slot == c.slot).ToList();
                if (r == null) { bool strip = off.Any(s => s.Key == c.slot); stays = on != null && !strip; name = strip ? L("不带 ", "Skip ") + Name(on.TypeID) : stays ? Name(on.TypeID) : L("空着", "Empty"); say = strip ? L("脱下来放回仓库", "Goes to the stash") : stays ? L("方案没记，留着", "Not in kit, kept") : L("点一下挑一件", "Tap to choose"); tone = strip ? Ui.Amber : Ui.Dim; }
                else
                {
                    name = Name(r.id); (say, tone) = Where(r); if (d != null && Kinds.Graded(d)) tier = L($"{Kinds.Level(d)} 级", $"Lv.{Kinds.Level(d)}"); if (gun)
                    {
                        int no = parts.Count(x => x.Lack > 0), mag = fit.rows.Where(x => x.kind == Fitting.Kind.Mag && x.slot == c.slot).Sum(x => x.need), spare = draft.bag.Where(b => Bridge.Def(b.id) is ItemDef a && a.Has("Bullet") && a.caliber == d.caliber).Sum(b => b.n); tier = L($"{mag} / {spare} 发", $"{mag} / {spare}");
                        if (no > 0) { long sum = gaps.Where(g => g.row.slot == c.slot && g.row.kind == Fitting.Kind.Part).Sum(g => g.cost); say = (r.Lack > 0 ? say + L("　", "   ") : "") + L($"缺 {no} 个配件", $"{no} parts missing") + (sum > 0 ? " " + Ui.Num(sum) : ""); tone = Ui.Amber; } else if (r.Lack == 0 && mag + spare == 0) { say = L("没带子弹", "No ammo"); tone = Ui.Amber; }
                    }
                }
                bool bench = gun && Kits.Real(fit, c.slot) != null, mine = picking == c.slot; int id = r?.id ?? (stays ? on.TypeID : 0); if (stays) d = Bridge.Def(id); string now = id + name + say + tier + bench + mine + string.Join(",", parts.Select(x => x.id + ":" + x.have)); if (now == c.seen) { if (switched) Body.Of(c.icon).Bump(0.08f); continue; } bool fresh = c.id != id; c.id = id; c.seen = now;
                int ghost = id != 0 || c.tiny ? 0 : Ghost(c.slot); c.icon.sprite = id != 0 ? Icon(id) : ghost != 0 ? Icon(ghost) : null; c.icon.enabled = c.icon.sprite != null; c.icon.color = ghost != 0 ? new Color(0.7f, 0.85f, 0.88f, 0.26f) : new Color(1, 1, 1, r != null && r.Lack > 0 ? 0.45f : 1); c.tint.color = d != null ? Ui.Alpha(Ui.OfValue(d.value, d.quality), 0.075f) : Color.clear; c.b.face.color = mine ? Lit : r == null ? new Color(0.75f, 0.9f, 0.92f, 0.1f) : Dark; c.cap.text = c.tiny && r != null ? "" : cap; c.name.text = name; c.name.color = r == null ? Ui.Dim : Color.white; c.say.text = say; c.say.color = tone; c.tier.text = c.tiny ? "" : tier; c.tier.fontSize = gun ? 21 : 24;
                var top = parts.Where(x => !x.path.Contains("/")).ToList(); for (int i = 0; i < c.bits.Count; i++) { bool has = i < top.Count; c.bits[i].gameObject.SetActive(has); if (!has) continue; var bi = c.bits[i].transform.GetChild(0).GetComponent<Image>(); bi.sprite = Icon(top[i].id); bi.color = new Color(1, 1, 1, top[i].Lack > 0 ? 0.3f : 1); } if (c.bench != null) c.bench.gameObject.SetActive(bench);
                if (switched || fresh) Body.Of(c.icon).Bump(0.1f + 0.008f * k); k++;
            }
        }

        /// <summary>空槽里淡淡画一件这一类的东西，看得出这里放什么。</summary>
        private static readonly Dictionary<string, int> ghosts = new Dictionary<string, int>();
        private static int Ghost(string slot) { if (ghosts.TryGetValue(slot, out var g)) return g; string want = slot == "PrimaryWeapon" ? "GunType_AR" : slot == "SecondaryWeapon" ? "GunType_PST" : slot == "MeleeWeapon" ? "melee" : slot; return ghosts[slot] = Bridge.Prices?.cat.all.Values.Where(e => e.CanBuy && Kinds.Of(e.def).sub == want).OrderBy(e => e.Id).FirstOrDefault()?.Id ?? 0; }

        // ---- 背包里带的 ----
        private sealed class Load { public Btn b; public Image tint, icon; public TextMeshProUGUI name, say, n; public int id; public string seen; }
        private RectTransform bagBox, bagList; private Body bagBody; private TextMeshProUGUI bagNone; private readonly List<Load> pack = new List<Load>(); private readonly List<TextMeshProUGUI> bagCaps = new List<TextMeshProUGUI>(); private readonly Dictionary<string, Btn> adds = new Dictionary<string, Btn>();
        private static string PocketName(string p) => p == "ammo" ? L("子弹", "Ammo") : p == "med" ? L("药和吃喝", "Meds & food") : p == "throw" ? L("投掷物", "Throwables") : L("其他", "Other");
        private void BuildBag(RectTransform box, float x, float top, float h)
        {
            pack.Clear(); bagCaps.Clear(); adds.Clear(); bagBox = Ui.Glass("bag", box).rectTransform.At(x, top, Bagw, h); intro.Add(Body.Of(bagBox).From(90, 0)); var inner = Ui.Node("in", bagBox).Fill(); bagBody = Body.Of(inner).From(-50, 0); Ui.Label("h", inner, L("背包里带", "In the bag"), 27, Color.white, TextAlignmentOptions.Left, true).rectTransform.At(24, 16, 300, 42); var list = Ui.Node("list", inner).At(20, 68, Bagw - 40, h - 68 - 96); Grid.List(list, out _, out bagList);
            bagNone = Ui.Label("none", inner, L("什么都没带。从下面加子弹和药", "Nothing yet. Add ammo and meds below"), 23, Ui.Dim, TextAlignmentOptions.Center); bagNone.enableWordWrapping = true; bagNone.rectTransform.At(60, h / 2 - 60, Bagw - 120, 80);
            float bw = (Bagw - 40 - 3 * 10) / 4; int i = 0; foreach (var p in Kits.Pockets) { var id = "#" + p; var b = Ui.Button("add", inner, "+ " + (p == "ammo" ? L("子弹", "Ammo") : p == "med" ? L("药", "Meds") : p == "throw" ? L("投掷", "Throw") : L("其他", "Other")), 22, () => Pick(id), 12); b.Rect.At(20 + i++ * (bw + 10), h - 20 - 60, bw, 60); adds[p] = b; }
            BuildPick(bagBox, h);
        }
        private Load NewLoad(int at, float w, float h)
        {
            var q = new Load(); q.b = Ui.Button("load", bagList, "", 18, () => Pick("#" + Kits.Pocket(pack[at].id)), 12); q.b.face.color = Dark; var t = q.b.transform; q.tint = Ui.Img("t", t, Color.clear, 12); q.tint.rectTransform.Fill(); q.icon = Ui.Img("i", t, Color.white); q.icon.preserveAspect = true; q.icon.rectTransform.At(18, 4, w - 36, h - (Ui.Zh ? 56 : 70)); q.n = Ui.Label("n", t, "", 20, Color.white, TextAlignmentOptions.Right, true); q.n.rectTransform.At(8, h - 31, w - 16, 26);
            q.name = Ui.Label("m", t, "", 19, Ui.Text, TextAlignmentOptions.Left, true); q.name.rectTransform.At(8, h - 58, w - 14, 28); if (Ui.Zh) Snug(q.name, 16); else { q.name.fontSize = 17; q.name.enableWordWrapping = true; q.name.lineSpacing = -34; q.name.alignment = TextAlignmentOptions.BottomLeft; q.name.margin = Vector4.zero; q.name.rectTransform.At(8, h - 76, w - 12, 46); } /* 英文名长，给两行 */ q.say = Snug(Ui.Label("s", t, "", 18, Ui.Dim), 15); q.say.rectTransform.At(8, h - 31, w - 16, 26); return q;
        }
        private void Bag(bool switched)
        {
            const int cols = 4; const float gap = 10; float cw = (Bagw - 40 - gap * (cols - 1)) / cols, ch = Ui.Zh ? cw + 12 : cw + 22, y = 0; int n = 0, heads = 0; bagNone.gameObject.SetActive(draft.bag.Count == 0); foreach (var pocket in Kits.Pockets)
            {
                var l = fit.rows.Where(r => r.kind == Fitting.Kind.Bag && Kits.Pocket(r.id) == pocket).OrderByDescending(r => Bridge.Def(r.id) is ItemDef d ? Kinds.Level(d) % 9 : 0).ThenBy(r => r.id).ToList(); if (l.Count == 0) continue; if (heads == bagCaps.Count) bagCaps.Add(Ui.Label("cap", bagList, "", 21, Ui.Dim, TextAlignmentOptions.Left, true)); var head = bagCaps[heads++]; head.gameObject.SetActive(true); head.text = PocketName(pocket); head.rectTransform.At(4, y, 300, 30); y += 36;
                for (int i = 0; i < l.Count; i++)
                {
                    if (n == pack.Count) pack.Add(NewLoad(n, cw, ch)); var r = l[i]; var c = pack[n++]; c.b.gameObject.SetActive(true); c.b.Rect.At(i % cols * (cw + gap), y + i / cols * (ch + gap), cw, ch); var (say, tone) = Where(r); string now = r.id + "x" + r.need + say; if (now == c.seen) continue; c.id = r.id; c.seen = now; var d = Bridge.Def(r.id);
                    c.icon.sprite = Icon(r.id); c.icon.color = new Color(1, 1, 1, r.have == 0 ? 0.45f : 1); c.tint.color = d != null ? Ui.Alpha(Ui.OfValue(d.value, d.quality), 0.075f) : Color.clear; c.n.text = r.need > 1 ? "×" + r.need.ToString("N0") : ""; c.name.text = Name(r.id); c.say.text = say; c.say.color = tone; c.say.rectTransform.sizeDelta = new Vector2(cw - 16 - (r.need > 1 ? c.n.GetPreferredValues(c.n.text).x + 4 : 0), 26); Body.Of(c.b).Bump(0.09f);
                }
                y += Mathf.CeilToInt(l.Count / (float)cols) * (ch + gap) + 10;
            }
            for (int i = n; i < pack.Count; i++) { pack[i].b.gameObject.SetActive(false); pack[i].seen = null; } for (int i = heads; i < bagCaps.Count; i++) bagCaps[i].gameObject.SetActive(false); bagList.sizeDelta = new Vector2(0, y);
        }
    }
}
