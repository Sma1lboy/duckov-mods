using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.Options;
using Duckov.UI;
using ItemStatsSystem;
using Market.Core;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>
    /// 局内看价值：搜出来的东西在格子左下角写均价，值得带走的底下淡淡亮一下；背包满了，提示放下哪件、换上哪件，点一下就换。
    /// 价钱用的是出发时的行情。没搜出来的东西什么都不显示。
    /// </summary>
    internal static class Worth
    {
        private const string Key = "Market_Worth"; private static bool read, on; public static bool On { get { if (!read) { read = true; try { on = OptionsManager.Load(Key, 1) != 0; } catch { on = true; } } return on; } set { on = value; read = true; OptionsManager.Save(Key, value ? 1 : 0); } }
        private static float next; private static Trade bar; private static TextMeshProUGUI hover; private static Btn toggle; public static bool Full { get; private set; } public static double Floor { get; private set; } /* 值不值得带的线 */ private static bool hooked;
        public static void Hook() { if (hooked) return; hooked = true; ItemHoveringUI.onSetupItem += Hovering; } public static void Unhook() { hooked = false; ItemHoveringUI.onSetupItem -= Hovering; foreach (var c in new Component[] { bar, hover, toggle }) if (c != null) UnityEngine.Object.Destroy(c.gameObject); foreach (var t in Resources.FindObjectsOfTypeAll<Tag>()) if (t != null && t.gameObject.scene.IsValid()) UnityEngine.Object.Destroy(t.gameObject); }
        public static bool InRaid => LevelManager.LevelInited && LevelManager.Instance != null && LevelManager.Instance.IsRaidMap && LevelManager.AfterInit; public static bool Live => InRaid && On && Bridge.Prices != null;

        /// <summary>一件东西连着上面的配件、里面的东西值多少。耐久按现在的算。</summary>
        public static double Of(Item i) { if (i == null) return 0; double v = One(i); if (i.Slots != null) foreach (var s in i.Slots) if (s != null && s.Content != null) v += Of(s.Content); if (i.Inventory != null) foreach (var x in i.Inventory) if (x != null) v += Of(x); return v; }
        private static double One(Item i) { var en = Bridge.Prices; var e = en?.cat.Get(i.TypeID); int n = i.Stackable ? i.StackCount : 1; double d = i.UseDurability && i.MaxDurability > 0 ? Mathf.Clamp01(i.Durability / i.MaxDurability) : 1; if (e == null) return i.TypeID == Duckov.Economy.EconomyManager.CashItemID ? n : i.CanBeSold ? i.Value * 0.5 * n * d : 0; return Catalog.TopAt(e, en.Mean(e), d) * n; }
        public static bool Hot(Item i) { var en = Bridge.Prices; var h = en?.Hot; var e = h != null ? en.cat.Get(i.TypeID) : null; if (e == null) return false; var k = Kinds.Of(e.def); return k.group + "/" + k.sub == h.kind; }

        public static void Tick()
        {
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.25f; var v = LootView.Instance; bool open = v != null && v.open && InRaid && Bridge.Prices != null; if (!open) { if (bar != null && bar.gameObject.activeSelf) bar.gameObject.SetActive(false); if (toggle != null) toggle.gameObject.SetActive(false); return; }
            if (Ui.Font == null) Ui.Font = v.GetComponentInChildren<TextMeshProUGUI>(true).font; if (Ui.GlassMat == null) Ui.GlassMat = Resources.FindObjectsOfTypeAll<LeTai.Asset.TranslucentImage.TranslucentImage>().Where(g => g.gameObject.scene.IsValid()).Select(g => g.material).FirstOrDefault(m => m != null);
            if (toggle == null) { toggle = Ui.Button("worth", v.transform, "", 20, () => { On = !On; next = 0; }, 10); var r = toggle.Rect; r.anchorMin = r.anchorMax = r.pivot = Vector2.one; r.anchoredPosition = new Vector2(-88, -48); r.sizeDelta = new Vector2(150, 48); toggle.face.color = new Color(0.05f, 0.1f, 0.12f, 0.85f); } toggle.gameObject.SetActive(true); toggle.label.text = On ? Ui.L("价格 开", "Prices on") : Ui.L("价格 关", "Prices off");
            var bag = CharacterMainControl.Main?.CharacterItem?.Inventory; if (bag == null) return; var mine = bag.Where(i => i != null && !Kits.Stays(i)).Select(Of).Where(x => x > 0).OrderBy(x => x).ToList(); double mid = mine.Count > 0 ? mine[mine.Count / 2] : 0; Full = bag.GetFirstEmptyPosition() < 0; Floor = Math.Max(250, bag.GetFirstEmptyPosition() < 0 ? (mine.Count > 0 ? mine[0] * 1.3 : 0) : mid * 0.8);
            foreach (var d in v.GetComponentsInChildren<ItemDisplay>()) if (d.transform.Find("MK_worth") == null && d.GetComponentInParent<InventoryEntry>() != null) Tag.On(d); /* 身上的装备格和快捷栏不写 */ if (bar == null) bar = Trade.Make(v); bar.Look(v, bag);
        }
        private static void Hovering(ItemHoveringUI ui, Item i)
        {
            if (hover == null) { hover = UnityEngine.Object.Instantiate(Field(ui, "weightDisplay"), ui.LayoutParent); hover.name = "Market_worth"; foreach (var m in hover.GetComponents<MonoBehaviour>()) if (m != hover && m.GetType().Name.Contains("Local")) UnityEngine.Object.Destroy(m); hover.transform.SetSiblingIndex(1); } bool show = On && i != null && !i.NeedInspection && (InRaid || Bridge.InBase) && Bridge.Prices != null; double v = show ? Of(i) : 0; show &= v > 0; hover.gameObject.SetActive(show); if (!show) return;
            int n = i.Stackable ? i.StackCount : 1; float kg = i.TotalWeight; hover.text = Ui.L("均价 ", "Avg ") + Ui.Num(v / n) + (n > 1 ? Ui.L($"　这一叠 {Ui.Num(v)}", $"   Stack {Ui.Num(v)}") : "") + (kg > 0.05f ? Ui.L($"　每公斤 {Ui.Num(v / kg)}", $"   {Ui.Num(v / kg)}/kg") : "") + (Hot(i) ? Ui.L("　正抢手", "   In demand") : ""); hover.color = Hot(i) ? Ui.Green : Ui.Text;
        }
        private static TextMeshProUGUI Field(ItemHoveringUI ui, string n) => (TextMeshProUGUI)typeof(ItemHoveringUI).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ui);

        /// <summary>格子上的价。只在刚搜出来、换了东西时重算。</summary>
        internal sealed class Tag : MonoBehaviour
        {
            private ItemDisplay cell; private TextMeshProUGUI t; private Image glow; private Item seen; private int n = -1; private bool hid = true; private double v; private float lit, floor; private Body body;
            public static void On(ItemDisplay d) { var r = Ui.Node("worth", d.transform).Fill(); var x = r.gameObject.AddComponent<Tag>(); x.cell = d; x.glow = Ui.Img("glow", r, Color.clear, 10); x.glow.rectTransform.Fill(); x.t = Ui.Label("t", r, "", 16, Ui.Text, TextAlignmentOptions.Left, true); var q = x.t.rectTransform; q.anchorMin = Vector2.zero; q.anchorMax = new Vector2(1, 0); q.pivot = Vector2.zero; q.anchoredPosition = new Vector2(7, 11); q.sizeDelta = new Vector2(-10, 22); x.t.outlineWidth = 0.18f; x.t.outlineColor = new Color32(0, 0, 0, 200); x.body = Body.Of(x.t).From(0, -10, 0.8f); }
            private void LateUpdate()
            {
                var i = Live ? cell.Target : null; bool hide = i == null || i.NeedInspection; int c = i != null && i.Stackable ? i.StackCount : 1; if (hide != hid || i != seen || c != n) { bool fresh = !hide && hid && i == seen; hid = hide; seen = i; n = c; v = hide ? 0 : Of(i); t.text = v >= 1 ? Ui.Num(v) + (Hot(i) ? " ↑" : "") : ""; if (fresh) { body.Replay(0.12f); lit = 1; } } bool good = !hide && v >= Floor && v > 0; bool mine = !hide && CharacterMainControl.Main != null && i.InInventory == CharacterMainControl.Main.CharacterItem.Inventory;
                if (t.enabled == (mine && !Full)) t.enabled = !(mine && !Full); /* 自己背包里的，满了要取舍时才写 */ t.color = good && !mine ? Ui.Green : Ui.Alpha(Ui.Text, 0.75f); floor = Mathf.MoveTowards(floor, good && !mine ? 0.075f : 0, Time.unscaledDeltaTime * 0.3f); lit = Mathf.MoveTowards(lit, 0, Time.unscaledDeltaTime / 0.7f); float a = floor + (good && !mine ? lit * lit * 0.3f : 0); if (Mathf.Abs(glow.color.a - a) > 0.002f) glow.color = Ui.Alpha(Ui.Green, a);
            }
        }

        /// <summary>背包满了：放下最不值钱的，换上箱子里最值钱的。</summary>
        internal sealed class Trade : MonoBehaviour
        {
            private TextMeshProUGUI t, u; private Btn go; private Image a, b; private Item give, take; private Body body;
            public static Trade Make(LootView v) { const float W = 638; var p = Ui.Glass("trade", v.transform, 16); var r = p.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0); r.anchoredPosition = new Vector2(-84, 268); r.sizeDelta = new Vector2(W, 132); var x = p.gameObject.AddComponent<Trade>(); Image Pic(float at) { var i = Ui.Img("i", p.transform, Color.white); i.preserveAspect = true; i.rectTransform.At(at, 52, 66, 66); return i; } TextMeshProUGUI Word(string n, float at, float w, Color c) { var l = Ui.Label(n, p.transform, "", 20, c, TextAlignmentOptions.Left, true); l.enableWordWrapping = true; l.lineSpacing = -14; l.enableAutoSizing = true; l.fontSizeMin = 14; l.fontSizeMax = 20; l.rectTransform.At(at, 48, w, 74); return l; } Ui.Label("h", p.transform, Ui.L("背包满了，可以换一件", "Bag full. Worth a swap"), 20, Ui.Dim, TextAlignmentOptions.Left, true).rectTransform.At(20, 8, 420, 36); x.a = Pic(16); x.t = Word("give", 88, 120, Ui.Dim); Ui.Label("to", p.transform, "→", 30, Ui.Dim, TextAlignmentOptions.Center, true).rectTransform.At(210, 52, 40, 66); x.b = Pic(254); x.u = Word("take", 326, 140, Ui.Green); x.go = Ui.Button("go", p.transform, Ui.L("换过来", "Swap"), 23, x.Do); x.go.Rect.At(W - 16 - 148, 56, 148, 58); x.body = Body.Of(r).From(90, 0); x.body.Shut(); return x; }
            public void Look(LootView v, Inventory bag)
            {
                var box = v.TargetInventory; give = take = null; if (Live && box != null && box != bag && bag.GetFirstEmptyPosition() < 0) { var keep = Kits.Last; take = box.Where(i => i != null && !i.NeedInspection && !i.Sticky).OrderByDescending(Of).FirstOrDefault(); give = bag.Where(i => i != null && !Kits.Stays(i) && !Needed(i, keep, bag)).OrderBy(Of).FirstOrDefault(); if (take == null || give == null || Of(take) < Of(give) * 1.25 + 50) give = take = null; }
                bool show = give != null; if (show) { if (!gameObject.activeSelf) gameObject.SetActive(true); a.sprite = give.Icon; b.sprite = take.Icon; t.text = give.DisplayName + "\n" + Ui.Num(Of(give)); u.text = take.DisplayName + "\n" + Ui.Num(Of(take)); go.Primary(true); } if (show != body.Shown) { if (show) body.Show(); else body.Hide(); }
            }
            /// <summary>出击时特意带的药和子弹、任务和建造要的，不劝你扔。</summary>
            private static bool Needed(Item i, Kit k, Inventory bag) { if (Bridge.Prices.wanted.Contains(i.TypeID)) return true; var d = Bridge.Def(i.TypeID); if (d == null) return true; var g = Kinds.Of(d); return k != null && (g.group == "ammo" || g.group == "med") && k.bag.Any(b => b.id == i.TypeID); }
            private void Do()
            {
                var bag = CharacterMainControl.Main?.CharacterItem?.Inventory; var v = LootView.Instance; var box = v != null ? v.TargetInventory : null; if (bag == null || box == null || give == null || take == null || give.InInventory != bag || take.InInventory != box) return; int p = bag.GetIndex(give), q = box.GetIndex(take); var g = give; var k = take; give = take = null;
                g.Detach(); k.Detach(); if (!bag.AddAt(k, p) && !bag.AddItem(k)) k.Drop(CharacterMainControl.Main, true); if (!box.AddAt(g, q) && !box.AddItem(g)) g.Drop(CharacterMainControl.Main, true); Duckov.AudioManager.Post("UI/confirm"); next = 0; body.Bump(0.08f);
            }
        }
    }

    /// <summary>新闻的说法。</summary>
    internal static class Paper
    {
        private static readonly Dictionary<string, (string zh, string en)[]> why = new Dictionary<string, (string, string)[]>
        {
            ["gun"] = new[] { ("有支队伍在招人，见枪就收", "A crew is hiring and buying every gun it sees"), ("北边打起来了，枪贩子空手而归", "Fighting up north. Dealers came back empty-handed"), ("几家靶场同时补货", "Several ranges are restocking at once") }, ["acc"] = new[] { ("改枪的人排起了队", "Gunsmiths have a queue out the door"), ("一批零件在路上翻了车", "A truckload of parts never arrived"), ("有人照着一把枪凑整套", "Someone is building a full set") },
            ["gear"] = new[] { ("护送队要出远门", "An escort crew is gearing up"), ("上周那场交火打坏了一堆装备", "Last week's firefight wrecked a lot of gear"), ("有人给新兵置办行头", "Someone is outfitting recruits") }, ["med"] = new[] { ("诊所断货了", "The clinic ran out"), ("流感过境，人人想囤一点", "Flu season. Everyone wants a few"), ("医生放话：有多少收多少", "The doc says: bring all you have") }, ["stuff"] = new[] { ("收藏的鸭子又来了", "The collectors are back"), ("有个大单子要凑料", "A big order needs parts"), ("旧货摊一早就被扫空", "The flea stalls were cleared by dawn") },
        };
        /// <summary>「针剂涨 28%」</summary>
        public static string Head(News n) { var p = n.kind.Split('/'); var s = Kinds.Sub(p[0], p[1]); return Ui.L($"{s.zh}涨 {n.up * 100:0}%", $"{s.en} up {n.up * 100:0}%"); }
        public static string Why(News n) { var w = why.TryGetValue(n.kind.Split('/')[0], out var l) ? l : why["stuff"]; var x = w[n.text % w.Length]; return Ui.L(x.zh, x.en); }
        public static string Left(News n, double now) { int r = Math.Max(1, (int)Math.Ceiling((n.until - now) / Engine.RaidHours)); return Ui.L($"还有大约 {r} 局", $"About {r} raid(s) left"); }
        public static string Where(News n) => string.IsNullOrEmpty(n.map) ? "" : Ui.L($"你在{Map(n.map)}搜到过", $"You've found these at {Map(n.map)}"); public static string Map(string id) { var s = SceneInfoCollection.GetSceneInfo(id); return s != null ? s.DisplayName : id; }
    }
}
