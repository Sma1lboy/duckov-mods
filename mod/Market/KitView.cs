using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.Economy;
using Duckov.UI;
using ItemStatsSystem;
using Market.Core;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Roll = Market.Roll;

namespace Market
{
    /// <summary>
    /// 出发前的「配装」整页：左边选方案，中间鸭子和一圈装备槽，右边背包里带的。去哪里 → 配装 → 出发，可以跳过。
    /// 选方案、换东西都只改草稿；只有「穿上」「买齐并穿上」「出发」才动真东西。
    /// 画面窄（分屏）时不开这一页，用交易行里原来那个配装页签。
    /// </summary>
    public sealed partial class KitView : View
    {
        internal static KitView Instance; private RectTransform root, page; private CanvasGroup group; private Vector2 built; private bool builtZh, entered, stale, busy; private float nextPoll; private string seen;
        private Kit kit, draft, now; private Fitting fit; private List<Kits.Gap> gaps = new List<Kits.Gap>(); private DuckStage stage; private RawImage duck; private RectTransform duckBox; private Body floor;
        private static string L(string zh, string en) => Ui.L(zh, en); private static Sprite Icon(int id) => MarketView.Icon(id); private static string Name(int id) => MarketView.Name(id);

        internal static void Create()
        {
            if (Instance != null || MarketView.Instance == null) return; var host = MarketView.Instance.transform; var go = new GameObject("LoadoutView", typeof(RectTransform)); go.SetActive(false); go.layer = host.gameObject.layer; var r = (RectTransform)go.transform; r.SetParent(host.parent, false); r.Fill(); r.SetSiblingIndex(host.GetSiblingIndex() + 1); Instance = go.AddComponent<KitView>(); Instance.root = r; go.SetActive(true);
        }
        internal static void Remove() { if (Instance != null) Destroy(Instance.gameObject); Instance = null; trip = null; dest = null; road = false; }
        protected override void Awake() { group = gameObject.AddComponent<CanvasGroup>(); page = Ui.Node("page", transform).Fill(); page.gameObject.SetActive(false); base.Awake(); Bridge.Changed += Stale; Kits.Changed += Stale; }
        protected override void OnDestroy() { Bridge.Changed -= Stale; Kits.Changed -= Stale; UIInputManager.OnCancelEarly -= Early; if (stage != null) Destroy(stage.gameObject); if (Instance == this) Instance = null; base.OnDestroy(); }
        private void Stale() => stale = true;

        // ---- 从哪来，回哪去 ----
        private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private static MapSelectionEntry dest; /* 从选图来的 */ private static bool road, walking; private bool going; private Kit pending;
        /// <summary>这一页现在能不能开。分屏时物品是谁的分不清，画面也小，用原来的页签。</summary>
        internal static bool Can => Instance != null && Bridge.InBase && !Bridge.Coop && Instance.root.rect.width >= 1900 && Instance.root.rect.height >= 1000;
        internal static bool Show(Kit k = null) { if (!Can) return false; if (!walking) { road = false; dest = null; } Instance.pending = k; if (Instance.open) Instance.Take(k); else Instance.Open(); return true; }
        /// <summary>从选图页过来。原版正停在确认框的，先替玩家点取消，等它收完。</summary>
        internal static bool Enter(MapSelectionEntry e) { if (!Can || walking || SceneLoader.IsSceneLoading) return false; Walk(e).Forget(); return true; }
        private static async UniTaskVoid Walk(MapSelectionEntry e)
        {
            walking = true; try { var v = MapSelectionView.Instance; if (v != null && v.open) { if (e == null) e = Chosen(v); if (!await Unask(v)) return; } dest = e; road = true; Show(); } catch (Exception x) { Debug.LogError("[Market] 去配装：" + x); } finally { walking = false; }
        }
        private static bool Asking(MapSelectionView v) => v.GetType().GetField("loading", Any)?.GetValue(v) as bool? == true;
        private static async UniTask<bool> Unask(MapSelectionView v) { var no = v.GetType().GetField("btnCancel", Any)?.GetValue(v) as Button; for (float end = Time.unscaledTime + 2; Asking(v) && Time.unscaledTime < end;) { if (SceneLoader.IsSceneLoading || no == null) return false; no.onClick.Invoke(); await UniTask.Yield(); } return !Asking(v); }
        /// <summary>已经点了哪个地方。同一个场景可能有两个入口，要连信标一起认。</summary>
        internal static MapSelectionEntry Chosen(MapSelectionView v) { if (!Asking(v)) return null; var t = v.GetType().GetField("destinationDisplayNameText", Any)?.GetValue(v) as TextMeshProUGUI; var l = v.GetComponentsInChildren<MapSelectionEntry>(true).Where(x => SceneInfoCollection.GetSceneInfo(x.SceneID)?.DisplayName == t?.text).ToList(); return l.FirstOrDefault(x => x.BeaconIndex == LevelManager.loadLevelBeaconIndex) ?? l.FirstOrDefault(); }

        /// <summary>出发：回到选图页，替玩家点一下选好的地方，落在最后那个确认上。没选过地方就停在选图页。</summary>
        private async UniTaskVoid Go()
        {
            var e = dest; going = true; Close(); await UniTask.Yield(); going = false; var v = MapSelectionView.Instance; if (!Bridge.InBase || v == null || View.ActiveView != null) return; v.Open(); if (e == null) return; v.SendMessage("Market_Go", e, SendMessageOptions.DontRequireReceiver); await UniTask.Yield(); await UniTask.Yield(); if (!v.open || e == null || !e.ConditionsSatisfied || Asking(v)) return;
            if (!e.Cost.Enough) { NotificationText.Push(L("路费不够", "Not enough for the travel fee")); return; } v.GetType().GetMethod("NotifyEntryClicked", Any).Invoke(v, new object[] { e, null });
        }
        private static async UniTaskVoid Return() { var e = dest; await UniTask.Yield(); var v = MapSelectionView.Instance; if (!road || !Bridge.InBase || v == null || View.ActiveView != null || trip != null) return; road = false; v.Open(); if (e != null) v.SendMessage("Market_Back", e, SendMessageOptions.DontRequireReceiver); }

        // ---- 去改枪台，改完回来 ----
        private static string trip; private static Item tripGun; private static bool tripSeen; private static float tripAt, tripFree; private bool resume;
        private void Bench(string slot)
        {
            var gun = Kits.Real(fit, slot); var v = ItemCustomizeView.Instance; if (gun == null || v == null) { Say(L("先买到这把枪才能改", "Get this gun first")); return; } trip = slot; tripGun = gun; tripSeen = false; tripAt = Time.unscaledTime; tripFree = 0; v.Setup(gun, Kits.Bags()); v.Open();
        }
        private static FieldInfo range; private static bool looked; private static bool Shooting { get { if (!looked) { looked = true; range = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Gunsmith")?.GetType("Gunsmith.Field")?.GetField("Now", Any); } return range?.GetValue(null) is UnityEngine.Object o && o != null; } }
        internal static void Tick()
        {
            if (trip == null) return; if (!Bridge.InBase) { trip = null; return; } if (View.ActiveView != null || Shooting) { tripSeen |= View.ActiveView != null && !(View.ActiveView is KitView); tripFree = 0; return; } // 从改枪台去靶场时页面都关着，要等它回来
            if (!tripSeen) { if (Time.unscaledTime > tripAt + 2) trip = null; return; } if ((tripFree += Time.unscaledDeltaTime) < 0.25f) return; var slot = trip; trip = null; if (Instance == null || Instance.draft == null) return; if (tripGun != null && !tripGun.IsBeingDestroyed) Instance.draft = Kits.Put(Instance.draft, slot, Kits.Shape(tripGun)); tripGun = null; Instance.resume = true; walking = true; try { Show(); } finally { walking = false; } // walking：保住从哪来的
        }

        // ---- 开关 ----
        protected override void OnOpen()
        {
            base.OnOpen(); try { if (Bridge.Eng != null && Bridge.Error == null) Bridge.Sync(true); } catch (Exception e) { Debug.LogError("[Market] " + e); } entered = false; group.alpha = 0; group.blocksRaycasts = true; page.gameObject.SetActive(true); UIInputManager.OnCancelEarly += Early;
        }
        protected override void OnClose()
        {
            base.OnClose(); UIInputManager.OnCancelEarly -= Early; group.alpha = 0; group.blocksRaycasts = false; page.gameObject.SetActive(false); EndName(false); MarketView.Typing(false); if (stage != null) Destroy(stage.gameObject); stage = null; if (duck != null) { duck.texture = null; duck.color = Color.clear; } Bridge.Flush(); if (road && !going) Return().Forget();
        }
        private void Early(UIInputEventData e) { if (e.Used || !open) return; if (naming != null) { EndName(false); e.Use(); } else if (covering) { covering = false; Plans(); e.Use(); } else if (picking != null) { Pick(null); e.Use(); } }

        private int warm; private void Update()
        {
            if (!open) { try { if (Can && warm < 40 && ++warm == 40 && built != root.rect.size) { Build(root.rect.size); page.gameObject.SetActive(false); } } catch (Exception e) { Debug.LogError("[Market] 预备配装页 " + e); } return; } // 回基地后先搭好骨架，第一次点开不等
            group.alpha = Mathf.MoveTowards(group.alpha, 1, Time.unscaledDeltaTime * 8); if (root.rect.size != built || builtZh != Ui.Zh) { if (!Can) { Close(); return; } entered = false; Build(root.rect.size); } if (!entered) Enter(); if (Time.unscaledTime > nextPoll) { nextPoll = Time.unscaledTime + 1; stale = true; } if (stale && !busy) { stale = false; Refresh(false); }
            Rows(); Feed(); if (naming != null) MarketView.Typing(true); if (toast != null) toastGroup.alpha = Mathf.Clamp01((toastUntil - Time.unscaledTime) * 4); toastGroup.blocksRaycasts = toastGroup.alpha > 0.5f;
        }
        private void Enter()
        {
            entered = true; toastUntil = 0; covering = false; seen = null; states.Clear(); if (stage != null) Destroy(stage.gameObject); stage = new GameObject("Market_Stage").AddComponent<DuckStage>(); float k = Mathf.Clamp(page.lossyScale.x > 0 ? page.GetComponentInParent<Canvas>().rootCanvas.scaleFactor : 1, 1, 2); var size = duckBox.rect.size * k; duck.texture = stage.Setup(Mathf.Clamp((int)size.x, 256, 2400), Mathf.Clamp((int)size.y, 256, 2400)); stage.Bare(CharacterMainControl.Main); duck.color = Color.white;
            Pick(null, true); now = Kits.Wearing(); if (resume && draft != null) { resume = false; Refresh(true); } else Take(pending); pending = null; Route(); foreach (var b in intro) b.Replay(0.03f * intro.IndexOf(b));
        }
        /// <summary>选一套来看。没指定就停在：身上有枪的看身上，两手空空的看上次出击那套。</summary>
        private void Take(Kit k) { var all = All(); kit = k != null ? all.FirstOrDefault(x => x == k || x.id == k.id) : null; if (kit == null) kit = now.worn.Any(p => Bridge.Def(p.item.id)?.gun == true) ? now : Kits.Last ?? Kits.Saved.FirstOrDefault() ?? now; draft = Kits.Copy(kit); Pick(null); Refresh(true); }
        private List<Kit> All() => new[] { now }.Concat(Kits.Saved).Concat(Kits.Sorties).ToList();
        private bool Edited => draft.Mark != kit.Mark || !draft.empty.OrderBy(x => x).SequenceEqual(kit.empty.OrderBy(x => x));
        /// <summary>改了草稿：重算、重画，鸭子跟着换。</summary>
        private void Edit(Kit k) { draft = k; Refresh(false); }

        /// <summary>重算一遍。switched：换了整套，格子依次弹一下。</summary>
        private void Refresh(bool switched)
        {
            if (!entered || draft == null) return; string at = Bridge.Eng?.s.clock.ToString("0") + "#" + MarketView.Belong(); if (at != seen) { seen = at; states.Clear(); bool here = kit == now, same = here && !Edited; now = Kits.Wearing(); if (here) { kit = now; if (same) draft = Kits.Copy(now); } }
            if (kit != now && !Kits.Saved.Contains(kit) && !Kits.Sorties.Contains(kit)) { kit = Kits.Saved.FirstOrDefault(x => x.id == kit.id) ?? now; if (kit == now) draft = Kits.Copy(now); }
            fit = Kits.Check(draft); gaps = Kits.Gaps(fit); stage.Wear(Kits.After(draft)); if (switched) stage.Hop(); Plans(); Slots(switched); Bag(switched); if (picking != null) Marks(); Foot();
        }

        // ---- 底下一条：总价、负重、格子、缺几样，和主按钮 ----
        private Roll worthRoll; private TextMeshProUGUI worthT, kgT, roomT, lackT, note, worthC, lackC, seeing; private Btn go, wear;
        private long Cost => gaps.Where(g => g.Can).Sum(g => g.cost); private static long Funds => EconomyManager.Money + EconomyManager.Cash;
        private void Foot()
        {
            long cost = Cost, funds = Funds; int none = gaps.Count(g => !g.Can); bool on = Kits.On(draft, fit); var (kg, max, used, room) = Kits.Weigh(draft); cash.Set(funds); worthRoll.Set(Kits.Worth(draft)); kgT.text = $"{kg:0.0} <size=70%><color=#8FA1A4>/ {max:0} kg</color></size>"; kgT.color = max > 0 && kg > max ? Ui.Red : max > 0 && kg > max * 0.75f ? Ui.Amber : Color.white; roomT.text = $"{used} <size=70%><color=#8FA1A4>/ {room}</color></size>"; roomT.color = used > room ? Ui.Amber : Color.white; lackT.text = gaps.Count == 0 ? L("齐了", "Ready") : gaps.Count.ToString(); lackT.color = gaps.Count == 0 ? Ui.Green : Ui.Amber; lackC.text = gaps.Count == 0 ? L("缺", "Missing") : L("缺几样", "Missing");
            seeing.text = (kit == now ? L("正在看：现在身上", "Viewing: wearing now") : L("正在看：", "Viewing: ") + Called(kit)) + (on ? "" : "\n<size=74%><color=#8FA1A4>" + L("还没穿上", "Not worn yet") + "</color></size>"); // 右边画的是选中的那套，不一定是身上的
            wear.gameObject.SetActive(!on && !busy); wear.label.text = gaps.Count > 0 ? L("有的先穿上", "Wear what I have") : L("只穿上", "Just wear it"); if (busy) { go.label.text = L("正在备货…", "Getting it…"); go.Primary(false); note.text = ""; return; }
            string left = none > 0 ? L($"{none} 样现在买不到，先空着", $"{none} not for sale, left empty") : ""; bool armed = draft.worn.Any(p => Bridge.Def(p.item.id)?.gun == true); int crowd = on ? 0 : Kits.Short(draft, true); /* 穿着的就是这一套时什么都不搬，不用管仓库 */ if (crowd > 0) { go.label.text = L($"仓库放不下，差 {crowd} 格", $"Stash {crowd} slots short"); go.Primary(false); wear.Enable(false); note.text = L("换下来的东西没地方放。先去清点里腾地方", "No room for the replaced items. Free some space first"); note.color = Ui.Amber; return; } wear.Enable(true); if (cost > funds) { go.label.text = L($"钱不够，差 {cost - funds:N0}", $"Short by {cost - funds:N0}"); go.Primary(false); note.text = L("点一格换便宜的，或者选「不带」", "Tap a slot to pick something cheaper, or skip it"); note.color = Ui.Amber; }
            else if (cost > 0) { go.label.text = L($"买齐并穿上　{cost:N0}", $"Buy & wear   {cost:N0}"); go.Primary(true); note.text = L($"花 {cost:N0}，剩 {funds - cost:N0}", $"Spend {cost:N0}, {funds - cost:N0} left") + (left != "" ? L("。", ". ") + left : ""); note.color = Ui.Text; }
            else { go.label.text = L("出发", "Deploy"); go.Primary(true); note.text = left != "" ? left : !armed ? L("这一套没有枪", "This loadout has no gun") : on ? L("穿着的就是这一套", "You're wearing this") : L("出发时先穿上这一套，换下来的回仓库", "You'll put this on first. Replaced items go to the stash"); note.color = left != "" || !armed ? Ui.Amber : Ui.Dim; }
        }
        /// <summary>买（要花钱时）、穿、出发。穿的那一步在一帧里做完，中途关页面也不会停在半路。</summary>
        private async void Act(bool pay, bool leave)
        {
            if (busy || draft == null || !entered) return; if (Kits.Busy) { Say(Kits.Buying); return; } busy = true; Pick(null); Foot(); try
            {
                var plan = draft; string why = Kits.On(plan, Kits.Check(plan)) ? null : Kits.Refuse(plan, pay); if (why != null) { Say(why); return; } if (pay && gaps.Any(g => g.Can)) { int before = gaps.Count; bool paid = Cost > 0; why = await Kits.Buy(plan, Cost); if (!Bridge.InBase) return; if (why != null && Kits.Gaps(Kits.Check(plan)).Count >= before) { Say(why); return; } if (paid) AudioManager.Post("UI/buy"); }
                bool was = Kits.On(plan, Kits.Check(plan)); int lack = was ? 0 : Kits.Wear(plan); if (!open) return; if (!was) { AudioManager.Post("UI/confirm"); stage?.Hop(); floor?.Bump(0.1f); } if (why != null) Say(why); else if (!was && !leave) Say(lack == 0 ? L("穿好了", "Geared up") : L($"穿好了，还差 {lack} 样", $"Geared up, {lack} missing"), lack == 0); if (leave) Go().Forget();
            }
            catch (Exception e) { Debug.LogError("[Market] 配装：" + e); if (open) Say(L("出错了，东西都在背包或仓库里", "Something went wrong. Your items are in the bag or stash")); } finally { busy = false; seen = null; stale = true; }
        }

        // ---- 骨架 ----
        private readonly List<Body> intro = new List<Body>(); private Roll cash; private TextMeshProUGUI title, toast; private CanvasGroup toastGroup; private Btn toastBtn; private float toastUntil; private RectTransform route; private Image photo; private RectTransform stageBox; private float bodyH;
        private const float Side = 440, Bagw = 600, Gap = 24;
        private void Build(Vector2 size)
        {
            built = size; builtZh = Ui.Zh; intro.Clear(); rows.Clear(); cells.Clear(); pack.Clear(); picks.Clear(); naming = null; picking = null; foreach (Transform c in page) { c.gameObject.SetActive(false); Destroy(c.gameObject); } float w = Mathf.Min(size.x - 112, 2760), h = size.y, x0 = (size.x - w) / 2, top = 136, foot = 116, low = Mathf.Max(28, (h - 1440) / 2 + 28); bodyH = h - top - foot - low - 20;
            var ground = Ui.Img("ground", page, new Color(0.016f, 0.034f, 0.042f, 0.985f)); ground.raycastTarget = true; ground.rectTransform.Fill(-60, -60, -60, -60); photo = Ui.Img("photo", ground.transform, Color.clear); photo.rectTransform.Fill(); var box = Ui.Node("box", page).At(x0, 0, w, h);
            // 台子：鸭子和两边的槽，没有底板，让它站在画面里
            stageBox = Ui.Node("stage", box).At(Side + Gap, top, w - Side - Bagw - Gap * 2, bodyH); float sw = stageBox.sizeDelta.x; var glow = Ui.Img("glow", stageBox, new Color(0.16f, 0.52f, 0.5f, 0.2f), 0, Ui.Glow); glow.rectTransform.At((236 + sw - 392) / 2 - bodyH * 0.62f, -bodyH * 0.1f, bodyH * 1.24f, bodyH * 1.16f); 
            float mid = (236 + sw - 392) / 2; var pane = Ui.Node("pane", stageBox).At(mid - bodyH / 2, -top, bodyH, bodyH + top + 20); pane.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(160, 90); /* 推近时下沿化开，不是一刀切 */ duckBox = Ui.Node("duck", pane).At(0, top - 46, bodyH, bodyH + 66); duck = duckBox.gameObject.AddComponent<RawImage>(); duck.color = Color.clear; duckBox.gameObject.AddComponent<Touch>().Set(this); floor = Body.Of(duckBox).From(0, -40, 0.96f).As(Feel.Soft).Around(0.5f, 0.05f); intro.Add(floor);
            seeing = Ui.Label("seeing", stageBox, "", 27, Color.white, TextAlignmentOptions.Top, true); seeing.rectTransform.At(mid - 210, 2, 420, 76); BuildSlots(stageBox, sw, bodyH); BuildPlans(box, bodyH, top); BuildBag(box, w - Bagw, top, bodyH);
            // 上面一条
            title = Ui.Label("title", box, L("配装", "Loadout"), 54, Color.white, TextAlignmentOptions.Left, true); title.rectTransform.At(80, 38, 300, 74); var back = Ui.Button("back", box, "‹", 46, Close, 30); back.Rect.At(0, 46, 60, 60); route = Ui.Node("route", box).At(Side + Gap, 48, w - Side - Gap - 380, 56);
            var money = Ui.Img("cash", box, Ui.Field, 12); money.rectTransform.At(w - 290, 48, 290, 56); Ui.Label("l", money.transform, L("余额", "Funds"), 21, Ui.Dim).rectTransform.Fill(18, 0, 0, 0); var mv = Ui.Label("v", money.transform, "", 29, Color.white, TextAlignmentOptions.Right, true); mv.rectTransform.Fill(80, 0, 18, 0); cash = Roll.On(mv);
            // 底下一条
            var bar = Ui.Glass("foot", box).rectTransform.At(0, h - low - foot, w, foot); intro.Add(Body.Of(bar).From(0, -70)); TextMeshProUGUI Fact(float x, float fw, string cap, out TextMeshProUGUI c) { c = Ui.Label("c", bar, cap, 21, Ui.Dim); c.rectTransform.At(x, 14, fw, 30); var v = Ui.Label("v", bar, "", 38, Color.white, TextAlignmentOptions.Left, true); v.rectTransform.At(x, 46, fw, 54); return v; }
            worthT = Fact(30, 250, L("这一套值", "Worth"), out worthC); worthRoll = Roll.On(worthT); kgT = Fact(290, 230, L("负重", "Weight"), out _); roomT = Fact(530, 170, L("背包格子", "Bag slots"), out _); lackT = Fact(710, 160, L("缺几样", "Missing"), out lackC);
            go = Ui.Button("go", bar, "", 31, () => Act(Cost > 0, Cost == 0), 14); go.Rect.At(w - 22 - 440, 18, 440, 80); wear = Ui.Button("wear", bar, "", 25, () => Act(false, false), 14); wear.Rect.At(w - 22 - 440 - 14 - 230, 18, 230, 80); note = Ui.Label("note", bar, "", 23, Ui.Dim, TextAlignmentOptions.Right); note.enableWordWrapping = true; note.lineSpacing = -14; note.rectTransform.At(880, 14, w - 22 - 440 - 14 - 230 - 20 - 880, 88);
            var tip = Ui.Glass("toast", box, 14); toastGroup = tip.gameObject.AddComponent<CanvasGroup>(); toastGroup.alpha = 0; tip.rectTransform.At(w / 2 - 330, h - low - foot - 90, 660, 68); toast = Ui.Label("t", tip.transform, "", 25, Ui.Text, TextAlignmentOptions.Center, true); toast.rectTransform.Fill(20, 0, 20, 0); toastBtn = Ui.Button("undo", tip.transform, L("撤销", "Undo"), 22, null, 10); toastBtn.Rect.At(660 - 12 - 110, 11, 110, 46);
            gameObject.GetComponent<PadNav>()?.Begin(); if (GetComponent<PadNav>() == null) gameObject.AddComponent<PadNav>().Set(() => open, () => { if (naming != null) EndName(false); else if (covering) { covering = false; Plans(); } else if (picking != null) Pick(null); else Close(); }, by => { var l = All(); int i = l.IndexOf(kit); Take(l[(i + by + l.Count) % l.Count]); }, x => { if (stage != null) stage.Drag(x); }, () => stage?.Let());
        }
        /// <summary>「去哪里 › 配装 › 出发」和目的地。不是从选图来的就不写。</summary>
        private void Route()
        {
            foreach (Transform c in route) { c.gameObject.SetActive(false); Destroy(c.gameObject); } var pic = dest != null ? dest.FullScreenImage : null; photo.sprite = pic; photo.color = pic != null ? new Color(1, 1, 1, 0.075f) : Color.clear; if (pic != null) { photo.preserveAspect = false; var s = ((RectTransform)photo.transform.parent).rect.size; float a = pic.rect.width / pic.rect.height, wide = s.x / s.y; float gw = a > wide ? (a / wide - 1) * s.x / 2 : 0, gh = a > wide ? 0 : (wide / a - 1) * s.y / 2; photo.rectTransform.Fill(-gw, -gh, -gw, -gh); }
            if (!road) return; string place = dest != null ? SceneInfoCollection.GetSceneInfo(dest.SceneID)?.DisplayName : null; float x = 0; void Put(string t, Color c, Action click) { float tw; if (click != null) { var b = Ui.Button("r", route, t, 25, click, 12); tw = Mathf.Ceil(b.label.GetPreferredValues(t).x) + 40; b.Rect.At(x, 2, tw, 52); } else { var l = Ui.Label("r", route, t, 25, c, TextAlignmentOptions.Left, true); tw = Mathf.Ceil(l.GetPreferredValues(t).x) + 8; l.rectTransform.At(x, 2, tw, 52); } x += tw + 14; }
            Put(place != null ? L($"去 {place}　换地方", $"To {place}   Change") : L("去哪里", "Where to"), Ui.Text, Close); Put("›", Ui.Dim, null); Put(L("配装", "Loadout"), Color.white, null); Put("›", Ui.Dim, null); Put(L("出发", "Deploy"), Ui.Dim, null); if (dest != null && dest.Cost.money > 0) Put(L($"　路费 {dest.Cost.money:N0}，出击时扣", $"   Fee {dest.Cost.money:N0}, paid on deploy"), Ui.Dim, null);
        }
        private Action undo; private void Say(string text, bool ok = false, Action back = null) { undo = back; toast.text = text; toast.color = ok ? Ui.Green : Ui.Text; toastBtn.gameObject.SetActive(back != null); toastBtn.Retarget(() => { undo?.Invoke(); undo = null; toastUntil = 0; }); toast.rectTransform.Fill(20, 0, back != null ? 136 : 20, 0); toastUntil = Time.unscaledTime + (back != null ? 7 : 2.4f); }

        /// <summary>拖着鸭子转；点空白处收起换东西的那一列。</summary>
        internal sealed class Touch : MonoBehaviour, IDragHandler, IEndDragHandler, IPointerClickHandler
        { private KitView v; public void Set(KitView x) => v = x; public void OnDrag(PointerEventData e) { if (v.stage != null) v.stage.Drag(e.delta.x / Mathf.Max(0.01f, v.page.lossyScale.x)); } public void OnEndDrag(PointerEventData e) { if (v.stage != null) v.stage.Let(); } public void OnPointerClick(PointerEventData e) { if (!e.dragging) v.Pick(null); } }
    }
}
