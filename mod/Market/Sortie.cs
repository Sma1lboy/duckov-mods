using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov;
using Duckov.Economy;
using Duckov.Quests;
using Duckov.Quests.UI;
using Duckov.UI;
using ItemStatsSystem;
using Market.Core;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Market
{
    /// <summary>阵亡到再出发这一段：结算页的「照原样再来一套」、回基地自动穿、选图页的提醒、任务页的「去买」。</summary>
    internal static class Sortie
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; private static float arrive = -1; private static Btn again, fetch; private static Advice advice; public static float PressedAt, ReadyAt;
        public static void Hook() => ManagedUIElement.onOpen += Opened; public static void Unhook() { ManagedUIElement.onOpen -= Opened; foreach (var c in new Component[] { again, fetch, advice }) if (c != null) UnityEngine.Object.Destroy(c.gameObject); }
        private static void Opened(ManagedUIElement m)
        { try { if (m is ClosureView c) Closing(c); else if (m is MapSelectionView v) Choosing(v); else if (m is QuestView q) Asking(q); } catch (Exception e) { Debug.LogError("[Market] 出击前后：" + e); } }
        private static T Field<T>(object o, string n) where T : class => o.GetType().GetField(n, Any)?.GetValue(o) as T;

        // ---- 结算页 ----
        private static void Closing(ClosureView v)
        {
            if (again != null) UnityEngine.Object.Destroy(again.gameObject); again = null; bool dead = RaidUtilities.CurrentRaid.dead; if (Kits.Last == null || !dead && Bridge.Prices == null) return; var loot = dead ? null : Hauls.Items(); if (!dead && loot.Count == 0) return; var go = Field<Button>(v, "continueButton"); if (go == null) return; var holder = go.transform.parent as RectTransform; if (Ui.Font == null) Ui.Font = v.GetComponentInChildren<TextMeshProUGUI>(true).font; var host = v.transform as RectTransform;
            again = Ui.Button("again", host, dead ? Ui.L("照原样再来一套", "Same loadout again") : Ui.L("回去清点", "Go sort the loot"), 32, () => { }, 14); again.Retarget(() => Press(v, dead)); var sub = Ui.Label("sub", again.transform, !dead ? Ui.L($"背包里 {loot.Count} 件，约值 {Ui.Num(loot.Sum(Worth.Of))}", $"{loot.Count} in your bag, about {Ui.Num(loot.Sum(Worth.Of))}") + (Hauls.Worn is int w && w > 0 ? Ui.L($"；穿上的 {w} 件不动", $"; {w} worn, kept") : "") : Estimate(), 28, Ui.Text, TextAlignmentOptions.Center, true); sub.enableAutoSizing = true; sub.fontSizeMin = 18; sub.fontSizeMax = 28; sub.rectTransform.anchorMin = Vector2.zero; sub.rectTransform.anchorMax = new Vector2(1, 0); sub.rectTransform.pivot = new Vector2(0.5f, 0); sub.rectTransform.anchoredPosition = new Vector2(0, 14); sub.rectTransform.sizeDelta = new Vector2(-28, 42); again.label.margin = new Vector4(0, -14, 0, 36); again.face.color = new Color(1, 1, 1, 0.12f);
            view = v; anchor = holder; Follow(); Follow(); body = Body.Of(again).From(0, -46, 0.94f); body.Shut(); body.Show(0.9f);
        }
        /// <summary>不等经验条走完：把它的时长清零，「继续」一出来就替玩家点。</summary>
        private static bool sort; private static void Press(ClosureView v, bool dead) { PressedAt = Time.unscaledTime; ReadyAt = 0; Kits.Again = dead; sort = !dead; again.Enable(false); again.label.text = Ui.L("马上…", "On it…"); v.GetType().GetField("expBarAnimationTime", Any)?.SetValue(v, 0f); leaving = v; }
        private static long budget; private static bool working;
        /// <summary>「差 9 样，回去自动补齐，约 4,300」。点下按钮就是同意花这么多；贵出一成半就停下来让人看。</summary>
        private static string Estimate()
        {
            var k = Kits.Last; var (n, cost) = Kits.Guess(k); long funds = EconomyManager.Money + EconomyManager.Cash; budget = 0; if (n < 0) return Ui.L($"{Kits.Title(k)} 那套，值 {Ui.Num(Kits.Worth(k))}", $"{Kits.Title(k)}, worth {Ui.Num(Kits.Worth(k))}"); if (n == 0) return Ui.L("仓库里都有，回去直接穿好、选图", "All in your stash. Gear up and deploy");
            if (cost > funds) return Ui.L($"还差 {n} 样，约 {Ui.Num(cost)}，钱不够，回去换便宜的", $"{n} missing, about {Ui.Num(cost)}. Not enough money, swap for cheaper"); budget = cost + cost * 15 / 100 + 50; return Ui.L($"差 {n} 样，自动补齐约 {Ui.Num(cost)}", $"{n} missing, restock for about {Ui.Num(cost)}");
        }
        /// <summary>回到基地：齐了就穿；差的在预算内就买齐再穿；超了、关键的买不到，就停在清单上。</summary>
        private static async void Rearm(Kit k)
        {
            working = true; try
            {
                var no = Kits.Refuse(k, true); if (no != null) { NotificationText.Push(no); MarketView.ShowKit(k); ReadyAt = Time.unscaledTime; return; } var f = Kits.Check(k); if (!f.Ready) { var gaps = Kits.Gaps(f); long cost = gaps.Sum(g => g.cost), funds = EconomyManager.Money + EconomyManager.Cash; bool key = gaps.Any(g => !g.Can && g.row.kind == Fitting.Kind.Worn && (g.row.slot == "PrimaryWeapon" || g.row.slot == "Armor" || g.row.slot == "Backpack")); if (budget <= 0 || cost > budget || cost > funds || key) { MarketView.ShowKit(k); ReadyAt = Time.unscaledTime; if (budget > 0 && cost > budget) NotificationText.Push(Ui.L($"补齐要 {cost:N0}，比刚才估的贵，先看一眼", $"It costs {cost:N0}, more than estimated. Check the list")); return; } var why = await Kits.Buy(k, cost); if (!Bridge.InBase) return; int left = Kits.Wear(k); ReadyAt = Time.unscaledTime; NotificationText.Push(Ui.L($"补齐花了 {cost:N0}，穿好了", $"Spent {cost:N0}. Geared up") + (left > 0 ? Ui.L($"，{left} 样买不到先空着", $", {left} unavailable") : "")); if (why != null) NotificationText.Push(why); }
                else { Kits.Wear(k); ReadyAt = Time.unscaledTime; NotificationText.Push(Ui.L("照原样穿好了：", "Geared up like last raid: ") + Kits.Title(k)); } if (View.ActiveView == null && MapSelectionView.Instance != null) MapSelectionView.Instance.Open();
            }
            catch (Exception e) { Debug.LogError("[Market] 再来一套：" + e); if (Bridge.InBase) MarketView.ShowKit(k); } finally { working = false; budget = 0; }
        }
        private static ClosureView leaving, view; private static RectTransform anchor; private static readonly Vector3[] corner = new Vector3[4];
        /// <summary>贴在「继续」下面。换皮的模组会在打开之后才改布局，所以要一直跟着。</summary>
        private static void Follow()
        {
            if (again == null || anchor == null || view == null) return; var host = (RectTransform)view.transform; anchor.GetWorldCorners(corner); Vector2 a = host.InverseTransformPoint(corner[0]), b = host.InverseTransformPoint(corner[2]); float w = Mathf.Clamp(b.x - a.x, 420, 900), x = (a.x + b.x) / 2, y = a.y - 14; if (y - Tall < host.rect.yMin + 8) y = b.y + 14 + Tall; var r = again.Rect; r.anchorMin = r.anchorMax = Vector2.one * 0.5f; r.pivot = new Vector2(0.5f, 1); r.sizeDelta = new Vector2(w, Tall); var at = new Vector2(x, y) - host.rect.center; r.anchoredPosition = at; // 动效会把它当成新的原位，途中改也不跳
        }
        private static Body body; private const float Tall = 124;

        public static void Tick()
        {
            if (view != null && view.open) Follow(); if (leaving != null) { var go = Field<Button>(leaving, "continueButton"); if (!leaving.open) leaving = null; else if (go != null && go.gameObject.activeInHierarchy) { go.onClick.Invoke(); leaving = null; } }
            if ((Kits.Again || sort) && SceneLoader.IsSceneLoading && SceneLoader.LoadingComment == "Wait for click...") typeof(SceneLoader).GetField("clicked", Any)?.SetValue(SceneLoader.Instance, true); /* 载入完的「点击屏幕继续」，替玩家点掉 */
            if (!Bridge.InBase) { arrive = -1; return; } if (!Kits.Again && !sort) return; if (arrive < 0) arrive = Time.unscaledTime + 0.3f; if (Time.unscaledTime < arrive || View.ActiveView != null || Bridge.Eng == null || MarketView.Instance == null) return; if (sort) { sort = false; ReadyAt = Time.unscaledTime; MarketView.ShowHaul(); return; } Kits.Again = false; var k = Kits.Last; if (k == null) return; if (!working && !Kits.Busy) Rearm(k);
        }

        // ---- 选图页 ----
        private static void Choosing(MapSelectionView v) { if (Ui.Font == null) Ui.Font = v.GetComponentInChildren<TextMeshProUGUI>(true).font; if (advice != null) UnityEngine.Object.Destroy(advice.gameObject); if (!Bridge.InBase) return; advice = Advice.Make(v); }

        // ---- 任务页 ----
        private static void Asking(QuestView v) { if (fetch != null) return; var d = v.GetComponentInChildren<QuestViewDetails>(true); if (d == null) return; if (Ui.Font == null) Ui.Font = d.GetComponentInChildren<TextMeshProUGUI>(true).font; fetch = Ui.Button("fetch", d.transform, "", 22, null, 12); var r = fetch.Rect; r.anchorMin = r.anchorMax = Vector2.one * 0.5f; r.pivot = new Vector2(1, 0.5f); r.sizeDelta = new Vector2(460, 54); fetch.gameObject.AddComponent<Fetch>().details = d; }
        private sealed class Fetch : MonoBehaviour
        {
            public QuestViewDetails details; private Quest seen; private float next; private int id; private CanvasGroup g; private void Awake() { g = gameObject.AddComponent<CanvasGroup>(); GetComponent<Btn>().Retarget(() => { if (id == 0) return; var v = View.ActiveView; if (v is QuestView) v.Close(); MarketLink.Item(id); }); }
            /// <summary>贴在任务目标那几行的右边。</summary>
            private void LateUpdate() { if (id == 0) return; if (tasks == null) tasks = Field<Transform>(details, "tasksParent") as RectTransform; if (tasks == null) return; var host = (RectTransform)transform.parent; tasks.GetWorldCorners(corner); Vector2 a = host.InverseTransformPoint(corner[0]), b = host.InverseTransformPoint(corner[2]); float x = Mathf.Min(host.rect.xMax - 20, Mathf.Max(b.x, a.x + 900)); ((RectTransform)transform).anchoredPosition = new Vector2(x, (a.y + b.y) / 2) - host.rect.center; } private RectTransform tasks;
            private void Update()
            { if (details.Target == seen && Time.unscaledTime < next) return; seen = details.Target; next = Time.unscaledTime + 1; id = 0; var (want, n) = Short(seen); if (want != 0 && Bridge.Open && Bridge.InBase) { var e = Bridge.Eng.cat.Get(want); if (e != null && e.CanBuy) { id = want; double p = Bridge.Eng.Offers(e).Select(o => o.price).DefaultIfEmpty(0).Min(); GetComponent<Btn>().label.text = Ui.L($"去交易行买　{MarketView.Name(want)} 还差 {n}", $"Buy {MarketView.Name(want)}, {n} short") + (p > 0 ? "　" + Ui.Num(p) : ""); } } g.alpha = id != 0 ? 1 : 0; g.blocksRaycasts = id != 0; }
        }
        /// <summary>这个任务还缺哪样东西、差几个。</summary>
        internal static (int id, int n) Short(Quest q)
        { if (q == null || q.Complete) return (0, 0); foreach (var t in Field<System.Collections.IEnumerable>(q, "tasks") ?? new object[0]) if (t is Duckov.Quests.Tasks.SubmitItems s && !s.IsFinished()) { int need = (int)(s.GetType().GetField("requiredAmount", Any)?.GetValue(s) ?? 1), done = (int)(s.GetType().GetField("submittedAmount", Any)?.GetValue(s) ?? 0), have = ItemUtilities.GetItemCount(s.ItemTypeID); if (need - done > have) return (s.ItemTypeID, need - done - have); } if (q.RequiredItemID > 0) { int have = ItemUtilities.GetItemCount(q.RequiredItemID); if (have < q.RequiredItemCount) return (q.RequiredItemID, q.RequiredItemCount - have); } return (0, 0); }
    }

    /// <summary>出击前的提醒。只说有问题的，不拦人；能马上补的给个按钮，补完关掉界面就回到选图。</summary>
    internal sealed class Advice : MonoBehaviour
    {
        internal sealed class Note { public string text, act; public Action go; public bool bad, good; /* 当场补：哪种、几个 */ public int id, n; } private MapSelectionView view; private RectTransform box, list; private TextMeshProUGUI head, foot; private float next; private string seen; private Btn kit; private TextMeshProUGUI kitSay, plain; private static bool back;
        /// <summary>从选图页去配装，关掉还回到选图页、原来点的地方。整页开不了（分屏）才用交易行里的页签。连点第二下不算。</summary>
        private static void ToKit(MapSelectionView v) { if (!v.open) return; if (KitView.Can) { KitView.Enter(null); return; } v.Close(); back = true; MarketView.ShowKit(); }
        public static Advice Make(MapSelectionView v)
        {
            var p = Ui.Glass("advice", v.transform, 18); var a = p.gameObject.AddComponent<Advice>(); a.view = v; a.box = p.rectTransform; a.box.anchorMin = a.box.anchorMax = a.box.pivot = new Vector2(1, 0.5f); a.box.anchoredPosition = new Vector2(-48, 0); a.box.sizeDelta = new Vector2(540, 300); a.head = Ui.Label("h", p.transform, "", 30, Color.white, TextAlignmentOptions.Left, true); a.head.rectTransform.At(26, 18, 488, 42); a.list = Ui.Node("list", p.transform).At(20, 66, 500, 10); a.foot = Ui.Label("f", p.transform, "", 23, Ui.Dim);
            a.kit = Ui.Button("kit", p.transform, "", 27, () => ToKit(v), 14); a.kit.face.color = new Color(1, 1, 1, 0.15f); a.kitSay = Ui.Label("s", a.kit.transform, "", 23, Ui.Text, TextAlignmentOptions.Right, true); a.kitSay.rectTransform.Fill(110, 0, 22, 0); a.plain = Ui.Label("plain", p.transform, "", 23, Ui.Dim, TextAlignmentOptions.Left, true); a.kit.label.text = Ui.L("配装", "Loadout"); a.kit.label.alignment = TextAlignmentOptions.Left; a.kit.label.rectTransform.Fill(22, 0, 22, 0); if (me != null) Destroy(me.gameObject); me = a; a.born = Time.unscaledTime; a.glass = p; a.rim = p.transform.Find("MK_rim")?.gameObject; a.find = Time.unscaledTime + 0.05f; a.Fill(); a.Step(); return a;
        }
        /// <summary>上次打的那张图，条件和钱都够时给个按钮，点了等于点那张图。</summary>
        private void Again()
        {
            if (again != null) return; var last = Kits.Last; if (last == null || string.IsNullOrEmpty(last.map)) return; var e = view.GetComponentsInChildren<MapSelectionEntry>(true).FirstOrDefault(x => x.SceneID == last.map && x.gameObject.activeInHierarchy && x.ConditionsSatisfied); if (e == null) return; again = Ui.Button("again", box, Ui.L("再去 ", "Back to ") + Paper.Map(last.map), 26, () => { if (e == null || !e.Cost.Enough) return; typeof(MapSelectionView).GetMethod("NotifyEntryClicked", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(view, new object[] { e, null }); }, 14); again.Primary(e.Cost.Enough); var r = again.Rect; r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(0.5f, 1); r.sizeDelta = new Vector2(0, 72); r.anchoredPosition = new Vector2(0, -14); Body.Of(again).From(0, 30, 0.94f).Replay();
        }
        private Btn again; private float lift, find, tall; private bool brief; private float wide = 540, born; private Transform shown;
        // ---- 别的模组给我们留的空位：只认名字，互不引用。找到就只画在里面，按宽高等比缩小；没有就用自己的位置 ----
        public const string SlotMap = "Market_Slot_Map", SlotBrief = "Market_Slot_Brief", Said = "Market_Changed"; private static readonly Dictionary<string, RectTransform> slots = new Dictionary<string, RectTransform>(); private RectTransform slot; private Image glass; private GameObject rim; private static Advice me; private readonly Dictionary<string, float> looked = new Dictionary<string, float>();
        private RectTransform Slot(string name)
        { if (slots.TryGetValue(name, out var r) && r != null) return r; if (name == SlotMap) { foreach (Transform c in view.transform) if (c.name == name) return slots[name] = (RectTransform)c; return null; } if (looked.TryGetValue(name, out float at) && Time.unscaledTime < at) return null; looked[name] = Time.unscaledTime + 1.5f; r = Resources.FindObjectsOfTypeAll<RectTransform>().FirstOrDefault(x => x.name == name && x.gameObject.scene.IsValid()); if (r != null) slots[name] = r; return r; }
        /// <summary>每帧由外面推着走：面板可能跟着空位一起被关掉，靠自己的 Update 会停在那里回不来。</summary>
        private void Step()
        {
            if (view == null || !view.open) { Destroy(gameObject); return; } bool chosen = Where(view) != null; if (chosen != brief) { brief = chosen; seen = null; next = 0; } var want = Slot(chosen ? SlotBrief : SlotMap); bool hide = Bridge.Extra || want != null && !want.gameObject.activeInHierarchy || want == null && Bridge.Coop || want != null && !chosen && !Fits(want); /* 内容是 P1 的装备，别人打开的不显示；分屏的格子里没有空位也不显示，免得压住地图卡片 */ if (hide) want = null; if (want != slot || box.parent != (want != null ? want : view.transform)) Dock(want); if (hide && box.localScale.x > 0) box.localScale = Vector3.zero;
            if (want == null && !hide && !chosen && Time.unscaledTime - born < 0.25f) { box.localScale = Vector3.zero; return; } /* 等一等空位，免得先在旧位置露一下再跳 */ float w = slot != null && slot.rect.width > 1 ? slot.rect.width : 540; if (Mathf.Abs(w - wide) > 1) { wide = w; seen = null; next = 0; }
            if (Time.unscaledTime > next) Fill(); if (again == null && Time.unscaledTime > find) { find = Time.unscaledTime + 0.2f; Again(); } if (again != null) again.gameObject.SetActive(!chosen && slot == null); /* 在别人的空位里不出：那时已经选了一个地方，再冒出另一张图会点错 */ if (hide) return;
            if (slot != null) { var size = slot.rect.size; if (size.x > 1 && size.y > 1) box.localScale = Vector3.one * Mathf.Min(1, size.y / Mathf.Max(tall, 1)); return; }
            box.localScale = Vector3.one; float up = chosen ? 330 : 0; if (Mathf.Abs(lift - up) > 0.5f) { lift = Mathf.Lerp(lift, up, 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime)); box.anchoredPosition = new Vector2(-48, lift); } // 点了图，让开中间那条
        }
        /// <summary>空位有没有伸出这一页。分屏时格子小，伸出去就会画到别人的画面里。</summary>
        private bool Fits(RectTransform r) { var q = new Vector3[4]; r.GetWorldCorners(q); var root = (RectTransform)view.transform; Vector2 a = root.InverseTransformPoint(q[0]), b = root.InverseTransformPoint(q[2]); var f = root.rect; return a.x >= f.xMin - 8 && b.x <= f.xMax + 8 && a.y >= f.yMin - 8 && b.y <= f.yMax + 8; }
        private void Dock(RectTransform to)
        {
            slot = to; box.SetParent(to != null ? to : view.transform, false); box.localRotation = Quaternion.identity; box.localScale = Vector3.one; var c = to != null ? new Vector2(0, 1) : new Vector2(1, 0.5f); box.anchorMin = box.anchorMax = box.pivot = c; box.anchoredPosition = to != null ? Vector2.zero : new Vector2(-48, lift); glass.enabled = to == null; if (rim != null) rim.SetActive(to == null); seen = null; next = 0;
        }
        private void OnDestroy() { if (me == this) me = null; }
        /// <summary>从提醒里出去买东西的，关掉那个界面后回到选图。</summary>
        internal static void Tick() { if (me != null) me.Step(); if (!back) return; if (!Bridge.InBase) { back = false; return; } if (View.ActiveView is MarketView) { was = true; return; } if (!was) return; was = false; back = false; if (View.ActiveView == null && MapSelectionView.Instance != null) MapSelectionView.Instance.Open(); } private static bool was;
        /// <summary>带进去的一共值多少：身上、背包、安全箱。和「带进去的总价值」同一个口径，前后两页数字要一样。</summary>
        internal static long Carried() { var body = CharacterMainControl.Main?.CharacterItem; if (body == null) return 0; long One(Item x) => (long)Math.Round(Worth.Of(x), MidpointRounding.AwayFromZero); /* 那一页是按件取整再加，这里也一样，不然会差 1 */ long v = body.Slots.Where(x => x != null && x.Content != null).Sum(x => One(x.Content)) + body.Inventory.Where(x => x != null).Sum(One); if (PetProxy.PetInventory != null) v += PetProxy.PetInventory.Where(x => x != null).Sum(One); return v; }
        private void Fill()
        {
            next = Time.unscaledTime + 1; float L = wide - 40; list.sizeDelta = new Vector2(L, 10); head.rectTransform.sizeDelta = new Vector2(L - 12, 42); long worth = Carried(); var mine = Kits.Snap(); int vest = Kits.Tier(mine, "Armor"); plain.text = Kits.Title(mine) + (vest > 0 ? Ui.L($"　{vest} 级甲", $"   Lv.{vest}") : ""); kitSay.text = plain.text + "　›"; foot.text = Ui.L($"这一身值 {Ui.Num(worth)}", $"Worth {Ui.Num(worth)}"); var notes = Look(Where(view)); bool quiet = slot != null && brief, line = slot != null && !brief; /* 两个空位旁边对方都有自己的「配装」按钮，还带着选中的地方，所以空位里不出按钮；选图页那个留一行字 */ if (quiet) notes = notes.Where(n => !n.good).ToList(); int room = slot == null ? 7 : Mathf.Max(1, Mathf.FloorToInt((slot.rect.height - 66 - (line ? 40 : 0)) / 84)), more = Mathf.Max(0, notes.Count - room); bool clean = notes.All(n => n.good); if (more > 0) { notes = notes.Take(room).ToList(); foot.text += Ui.L($"　还有 {more} 条", $"   +{more}"); } string now = quiet + string.Join("|", notes.Select(n => n.text)); if (now == seen) return; seen = now; bool first = shown != list.parent.parent; shown = list.parent.parent; /* 只在刚露面时逐条进场，内容变了直接换 */ foreach (Transform c in list) Destroy(c.gameObject); float y = 0; int k = 0; foreach (var n in notes)
            {
                var r = Ui.Img("note", list, Ui.Field, 12); r.rectTransform.At(0, y, L, 76); var t = Ui.Label("t", r.transform, n.text, 26, n.good ? Ui.Green : n.bad ? Ui.Amber : Ui.Text, TextAlignmentOptions.Left, true); t.enableWordWrapping = true; t.lineSpacing = -20; t.enableAutoSizing = true; t.fontSizeMin = 18; t.fontSizeMax = 26; t.rectTransform.At(16, 0, n.act != null ? L - 32 - 128 : L - 32, 76); if (n.id != 0) { var q = Kits.Quote(n.id, n.n); if (q.ok) { n.act = null; int id = n.id, amt = n.n; t.rectTransform.At(16, 0, L - 32 - 226, 76); var ic = Ui.Img("i", r.transform, Color.white, 0, MarketView.Icon(id)); ic.preserveAspect = true; ic.rectTransform.At(L - 12 - 214, 16, 44, 44); var fb = Ui.Button("fetch", r.transform, (q.buy == 0 ? Ui.L($"拿 {amt}", $"Take {amt}") : Ui.L($"补 {amt}　", $"+{amt}  ") + Ui.Num(q.cost)), 23, null, 10); fb.Rect.At(L - 12 - 160, 11, 160, 54); fb.label.enableAutoSizing = true; fb.label.fontSizeMin = 16; fb.label.fontSizeMax = 23; fb.Retarget(async () => { fb.Enable(false); var why = await Kits.Fetch(id, amt, q.cost); if (why != null) NotificationText.Push(why); else AudioManager.Post("UI/confirm"); if (this != null) { seen = null; next = 0; if (slot != null) slot.SendMessageUpwards(Said, SendMessageOptions.DontRequireReceiver); } }); } } if (n.act != null) { var go = n.go; Ui.Button("a", r.transform, n.act, 23, () => { if (go == null) { ToKit(view); return; } view.Close(); back = true; go(); }, 10).Rect.At(L - 12 - 116, 11, 116, 54); } if (first) { var b = Body.Of(r).From(40, 0); b.Shut(); b.Show(0.2f + 0.04f * k++); } y += 84;
            }
            head.text = clean ? Ui.L("带齐了，可以走", "All set") : Ui.L("出发前看一眼", "Before you go"); head.color = clean ? Ui.Green : Color.white;  head.gameObject.SetActive(!quiet || notes.Count > 0); bool way = slot == null; plain.gameObject.SetActive(line); kit.gameObject.SetActive(way); foot.rectTransform.At(wide - 26 - 300, 18, 300, 42); head.rectTransform.sizeDelta = new Vector2(L - 12 - (quiet ? 0 : 260), 42); head.enableAutoSizing = true; head.fontSizeMin = 20; head.fontSizeMax = 30; foot.alignment = TextAlignmentOptions.Right; float up = quiet && notes.Count == 0 ? 0 : 66, h = up + y + (way ? 84 : line ? 40 : 0); plain.rectTransform.At(26, up + y, wide - 52, 32); tall = h; box.sizeDelta = new Vector2(wide, h); kit.Rect.At(20, h - 78, wide - 40, 66);
        }
        /// <summary>已经点了哪张图；还没点返回空。</summary>
        private static string Where(MapSelectionView v) { bool on = v.GetType().GetField("loading", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(v) as bool? == true; if (!on) return null; var t = v.GetType().GetField("destinationDisplayNameText", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(v) as TextMeshProUGUI; return t?.text; }

        internal static List<Note> Look(string map)
        {
            var l = new List<Note>(); var me = CharacterMainControl.Main; if (me == null || me.CharacterItem == null) return l; var bag = me.CharacterItem.Inventory.Where(i => i != null).ToList(); var safe = PetProxy.PetInventory != null ? PetProxy.PetInventory.Where(i => i != null).ToList() : new List<Item>(); var all = bag.Concat(safe).ToList(); int N(Item i) => i.Stackable ? i.StackCount : 1; bool shop = Bridge.Open; string buy = shop ? Ui.L("去买", "Buy") : null;
            var guns = me.CharacterItem.Slots.Where(s => s != null && s.Content != null).Select(s => s.Content).Where(i => i.GetComponent<ItemSetting_Gun>() != null).ToList(); if (guns.Count == 0) l.Add(new Note { bad = true, text = Ui.L("没带枪", "No gun"), act = Ui.L("配装", "Loadouts") /* 没写 go 就是去配装 */ });
            foreach (var g in guns) { var cal = g.Constants.GetString("Caliber"); int cap = g.GetComponent<ItemSetting_Gun>().Capacity, loose = all.Where(i => i.Tags.Contains("Bullet") && i.Constants.GetString("Caliber") == cal).Sum(N), mag = g.Inventory != null ? g.Inventory.Where(i => i != null).Sum(N) : 0; if (loose + mag == 0) l.Add(new Note { bad = true, text = Ui.L($"{g.DisplayName} 一发子弹都没有", $"{g.DisplayName} has no ammo"), act = buy, go = () => MarketLink.Ammo(cal), id = Kits.AmmoFor(g), n = Math.Max(30, cap * 4) }); else if (loose + mag < cap * 2) l.Add(new Note { text = Ui.L($"{g.DisplayName} 只有 {loose + mag} 发，不到两个弹匣", $"{g.DisplayName}: only {loose + mag} rounds"), act = buy, go = () => MarketLink.Ammo(cal), id = Kits.AmmoFor(g), n = Math.Max(30, cap * 4 - loose - mag) }); }
            var cals = new HashSet<string>(guns.Select(g => g.Constants.GetString("Caliber"))); foreach (var x in bag.Where(i => i.Tags.Contains("Bullet") && !cals.Contains(i.Constants.GetString("Caliber"))).GroupBy(i => i.TypeID).Take(1)) l.Add(new Note { text = Ui.L($"{x.First().DisplayName} 没有枪能用", $"No gun fires {x.First().DisplayName}") });
            if (!all.Any(i => i.Tags.Contains("Healing") && Bridge.Def(i.TypeID) is ItemDef d && Kinds.Of(d).sub == "heal")) l.Add(new Note { bad = true, text = Ui.L("没带药", "No healing"), act = buy, go = () => MarketView.Jump("med", "heal"), id = Kits.MedFor(), n = 1 });
            foreach (var s in me.CharacterItem.Slots) { var i = s?.Content; if (i == null || !i.UseDurability || i.MaxDurability <= 0 || i.Durability / i.MaxDurability > 0.3f || !(i.Tags.Contains("Armor") || i.Tags.Contains("Helmat") || i.GetComponent<ItemSetting_Gun>() != null)) continue; l.Add(new Note { text = Ui.L($"{i.DisplayName} 快坏了，耐久 {i.Durability / i.MaxDurability * 100:0}%", $"{i.DisplayName} is at {i.Durability / i.MaxDurability * 100:0}%") }); }
            var inv = me.CharacterItem.Inventory; int free = inv.Capacity - bag.Count; if (me.GetSlot("Backpack".GetHashCode())?.Content == null) l.Add(new Note { text = Ui.L("没背包，装不了多少", "No backpack"), act = buy, go = () => MarketView.Jump("gear", "Backpack") }); else if (free < 8) l.Add(new Note { text = Ui.L($"背包只剩 {free} 格", $"Only {free} free slots") });
            float w = me.CharacterItem.TotalWeight, max = me.MaxWeight; if (max > 0 && w > max * 0.75f) l.Add(new Note { text = Ui.L($"已经 {w:0} / {max:0} 公斤，搜到的东西带不动", $"{w:0}/{max:0} kg before looting") });
            if (map != null && QuestManager.Instance != null) foreach (var q in QuestManager.Instance.ActiveQuests) { if (q == null || q.RequiredItemID <= 0 || q.RequireSceneInfo == null || q.RequireSceneInfo.DisplayName != map) continue; int have = all.Where(i => i.TypeID == q.RequiredItemID).Sum(N); if (have >= q.RequiredItemCount) continue; int id = q.RequiredItemID; bool sold = shop && Bridge.Eng.cat.Get(id)?.CanBuy == true; l.Add(new Note { bad = true, text = Ui.L($"任务「{q.DisplayName}」要带 {MarketView.Name(id)}", $"Quest \"{q.DisplayName}\" needs {MarketView.Name(id)}"), act = sold ? buy : null, go = () => MarketLink.Item(id), id = id, n = q.RequiredItemCount - have }); }
            long worth = Kits.Worth(Kits.Snap()), rest = EconomyManager.Money + EconomyManager.Cash; if (worth > 20000 && worth > rest) l.Add(new Note { text = Ui.L($"这一身值 {Ui.Num(worth)}，丢了剩下的钱不够再配一套", $"Worth {Ui.Num(worth)}: more than the money you have left") });
            var hot = shop ? Bridge.Eng.Hot : null; if (hot != null) l.Add(new Note { good = true, text = Paper.Head(hot) + Ui.L("，", ". ") + (Paper.Where(hot) != "" ? Paper.Where(hot) : Paper.Left(hot, Bridge.Eng.s.clock)) });
            return l.OrderByDescending(n => n.bad).ThenByDescending(n => n.good).Take(7).ToList();
        }
    }
}
