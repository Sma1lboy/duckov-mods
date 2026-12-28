using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.Economy;
using Duckov.UI;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Gunsmith
{
    /// <summary>改枪页。左边属性，中间枪和槽，右边候选。画面上的枪是替身，只有 Install / Remove 会动真枪。</summary>
    internal sealed partial class Bench : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler, IPointerClickHandler
    {
        // ---- 数据 ----
        private sealed class Place { public string Path; public Slot Real; public int Fits; public List<int> Types; public Vector3 At; public bool Known; public RectTransform Root; public CanvasGroup Fade; public Image Bg, Icon; public TextMeshProUGUI Name, Part; public Spring X, Y, Small; public bool Placed; }
        private sealed class Offer { public Item Mine; public int Type, Count = 1; public long Price; public string From; public List<Shift> Shifts; public RectTransform Root; public Image Bg; public TextMeshProUGUI Changes; public Item Look => Mine != null ? Mine : Prefab(Type); }
        private sealed class Line { public Trait Trait; public TextMeshProUGUI Value, Change; public Image Base, Gain; public float Top, Shown, ShownTo, From; public TextMeshProUGUI Name; public RectTransform Track; }
        public Item Real; private ItemCustomizeView view; private Ghost ghost, calc; private Stage stage; private readonly List<Inventory> bags = new List<Inventory>(); private readonly List<Place> places = new List<Place>(); private readonly List<Offer> offers = new List<Offer>(); private readonly List<Line> lines = new List<Line>(); private List<Trait> others = new List<Trait>();
        private Place chosen; private Offer hover; private readonly List<(string path, Item off)> trial = new List<(string, Item)>(); private int token; private bool busy, dirty, dead; private Func<string, float> baseline, trying, bare; private readonly Dictionary<Transform, Vector3> hidden = new Dictionary<Transform, Vector3>();
        // ---- 节点 ----
        private RectTransform root, page, list; private ScrollRect scroll; private RawImage picture; private TextMeshProUGUI title, under, sentence, slotName, slotPart, empty, hint, toast; private Body side, left, toastBody; private Button off; private float toastAt = -9, checkAt; private int padAt = -1; private Vector2 lastStick; private bool byPad;

        private const float RightWide = 440;
        /// <summary>三种排法。宽：全屏。高：左右分屏的半边，枪在上，面板在下。小：四分屏，字放大，中间留得窄。</summary>
        private sealed class Shape1 { public float Wide, High, LeftX, LeftWide, Row, Chip; public bool Tall, Small; public float Bar => LeftWide - 48; }
        private static readonly Shape1 Full = new Shape1 { Wide = 1720, High = 1080, LeftX = 48, LeftWide = 350, Row = 58, Chip = 142 }, Half = new Shape1 { Wide = 940, High = 1, LeftX = 16, LeftWide = 440, Row = 40, Chip = 142, Tall = true }, Quarter = new Shape1 { Wide = 1200, High = 660, LeftX = 16, LeftWide = 280, Row = 40, Chip = 100, Small = true };
        private Shape1 form = Full; private float grown; private Image statCard, sideCard; private float LeftEnd => form.Tall ? 24 : form.LeftX + form.LeftWide + 16; private float RightEdge => form.Tall ? 24 : (form.Small ? 16 : 48) + RightWide + 16; private float Bar => form.Bar; private float PanelTop => form.Tall ? page.rect.height * 0.47f : form.Small ? 100 : 142; private float Floor => form.Tall ? page.rect.height - PanelTop : 0; 
        private static bool Zh => Ui.L("1", "0") == "1"; private static Item Prefab(int type) { var c = ItemAssetsCollection.GetPrefab(type); return c; }
        private static readonly Color Panel = new Color(0.035f, 0.058f, 0.07f, 0.97f), Tile = new Color(0.75f, 0.9f, 0.95f, 0.07f), TileOn = new Color(0.16f, 0.36f, 0.42f, 0.95f), Good = Ui.Green, Bad = Ui.Amber;
        /// <summary>放不下就缩一点字，最小到 min，再放不下才省略。英文的配件名都很长。</summary>
        private static TextMeshProUGUI Snug(TextMeshProUGUI t, float min) { t.fontSizeMax = t.fontSize; t.fontSizeMin = min; t.enableAutoSizing = true; t.overflowMode = TextOverflowModes.Ellipsis; return t; }
        private static void Snd(string s) { try { AudioManager.Post(s); } catch { } }

        public static Bench Open(ItemCustomizeView v) { var r = Ui.Node("Gunsmith", v.transform).Fill(); r.name = "Gunsmith"; r.SetAsLastSibling(); var b = r.gameObject.AddComponent<Bench>(); b.view = v; b.Real = v.Target; b.Begin(); return b; }

        /// <summary>已经看得见枪的那一页是谁的。</summary>
        public static Item Shown;
        private void Begin()
        {
            root = (RectTransform)transform; if (Ui.Font == null) Ui.Font = view.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.font).FirstOrDefault(f => f != null);
            foreach (Transform t in view.transform) if (t != transform) { hidden[t] = t.localScale; t.localScale = Vector3.zero; } // 原版内容缩没，关页面时还原；它自己的显隐逻辑照跑
            bags.AddRange(Ui.Field<List<Inventory>>(view, "avaliableInventories").Where(i => i != null)); if (PlayerStorage.Inventory != null && !bags.Contains(PlayerStorage.Inventory)) bags.Add(PlayerStorage.Inventory); foreach (var i in bags) i.onContentChanged += Moved;
            Build(); UIInputManager.OnCancelEarly += Back; Load().Forget();
        }
        private void Moved(Inventory _, int __) => dirty = true;
        private void OnDestroy()
        {
            dead = true; Shown = null; Unpose(); Typing(false); UIInputManager.OnCancelEarly -= Back; foreach (var i in bags) if (i != null) i.onContentChanged -= Moved; ModBehaviour.Unhide(hidden, view != null && !view.open);
            foreach (var t in trial) Junk(t.off); trial.Clear(); ghost?.Dispose(); calc?.Dispose(); naked?.Dispose(); if (stage != null) Destroy(stage.gameObject);
        }
        private static void Junk(Item i) { if (i != null && !i.IsBeingDestroyed) i.DestroyTree(); }
        private void Back(UIInputEventData e) { if (e.Used || dead || View.ActiveView != view) return; if (posing) { e.Use(); backed = Time.frameCount; Pose(false); return; } if (naming != null) { e.Use(); backed = Time.frameCount; naming = null; renaming = null; Later(); return; } if (sideOpen) { e.Use(); backed = Time.frameCount; Step1(); } }
        /// <summary>退一步：清单回方案，其余收起面板。</summary>
        private void Step1() { if (working) return; if (page1 == Page.Bill) Turn(Page.Plans); else if (page1 != Page.Slot) Shut(); else Choose(null); } private int backed = -1; // 有的模组会把手柄 B 接到返回键，同一帧只退一步

        /// <summary>这把枪打不开，外面据此退回原版页。</summary>
        public bool Failed { get; private set; }
        private async UniTaskVoid Load() { try { await Fill(); } catch (Exception e) { if (dead) return; Debug.LogError($"[Gunsmith] {(Real != null ? Real.TypeID : 0)} 打不开，改用原版页: {e}"); Failed = true; } }
        private async UniTask Fill()
        {
            var a = await Ghost.Of(Real); if (dead) { a?.Dispose(); return; } var b = await Ghost.Of(Real); var c0 = await Ghost.Of(Real); if (dead) { a?.Dispose(); b?.Dispose(); c0?.Dispose(); return; }
            if (a == null || b == null || c0 == null) { Debug.LogError("[Gunsmith] 造不出替身"); Say(Ui.L("这把枪暂时改不了", "Can't open this gun")); return; }
            ghost = a; calc = b; naked = c0; if (naked.Gun.Slots != null) foreach (var s in naked.Gun.Slots) if (s != null && s.Content != null) Junk(s.Unplug()); stage = new GameObject("Gunsmith_Stage").AddComponent<Stage>(); stage.Wall = Backdrop(); stage.Dark = Studio; var r = root.rect; float k = Mathf.Min(1f, 1440f / Mathf.Max(1, Screen.height)); stage.Setup(Mathf.RoundToInt(r.width * root.lossyScale.x * k), Mathf.RoundToInt(r.height * root.lossyScale.y * k)); stage.Show(ghost.Gun); picture.texture = stage.Picture; picture.enabled = true;
            others = Ghost.Others(Real); baseline = Ghost.Reader(ghost.Gun); bare = Ghost.Reader(naked.Gun); trying = null; Layout(); foreach (var l in lines) { l.Shown = l.ShownTo = Now(l.Trait); } Numbers(); if (Errand.Back(Real) is Plan p) Check(p);
        }

        // ---- 搭界面，按 1080 高排，整页等比缩放 ----
        private void Build()
        {
            var bg = Ui.Node("back", root).gameObject.AddComponent<RawImage>(); bg.rectTransform.Fill(); bg.texture = Backdrop(); bg.raycastTarget = true; bg.gameObject.AddComponent<Cover>(); var pic = Ui.Node("gun", root).gameObject.AddComponent<RawImage>(); pic.rectTransform.Fill(); pic.raycastTarget = false; pic.enabled = false; picture = pic;
            page = Ui.Node("page", root); page.anchorMin = page.anchorMax = page.pivot = Vector2.one * 0.5f; Fit1();
            title = Ui.Label("title", page, Ghost.Plain(Real), 38, Ui.Text); title.fontStyle = FontStyles.Bold; title.rectTransform.At(52, 38, 700, 50); under = Ui.Label("under", page, "", 20, Ui.Dim); under.rectTransform.At(54, 88, 700, 30);
            // 属性
            var l = Card("stats", page); statCard = l; left = Body.Of(l).From(-60, 0); int n = 0; foreach (var t in Reading.Main)
            {
                n++; var row = new Line { Trait = t, Top = Highest(t) }; lines.Add(row); row.Name = Ui.Label("n", l.transform, t.Name(Zh), 19, Ui.Dim); row.Change = Ui.Label("d", l.transform, "", 18, Good, TextAlignmentOptions.TopRight); row.Value = Ui.Label("v", l.transform, "", 22, Ui.Text, TextAlignmentOptions.TopRight); row.Value.fontStyle = FontStyles.Bold;
                var track = Ui.Img("t", l.transform, new Color(1, 1, 1, 0.08f)).Rounded(3); row.Track = track.rectTransform; row.Gain = Ui.Img("g", track.transform, Good).Rounded(3); row.Base = Ui.Img("b", track.transform, new Color(0.8f, 0.88f, 0.9f, 0.85f)).Rounded(3); foreach (var i in new[] { row.Gain, row.Base }) i.rectTransform.At(0, 0, 0, 7);
            }
            sentence = Ui.Label("say", l.transform, "", 22, Ui.Text, TextAlignmentOptions.MidlineLeft); sentence.enableWordWrapping = true;
            // 候选
            var s = Card("side", page); var sr = s.rectTransform; sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(1, 1); sideCard = s; side = Body.Of(s).From(90, 0); side.Shut();
            slotName = Ui.Label("slot", s.transform, "", 26, Ui.Text); slotName.fontStyle = FontStyles.Bold; slotName.rectTransform.At(24, 18, 280, 34); slotPart = Ui.Label("part", s.transform, "", 18, Ui.Dim); Snug(slotPart, 13); slotPart.rectTransform.At(24, 50, 280, 34);
            off = Push(s.transform, Ui.L("卸下", "Remove"), Remove); ((RectTransform)off.transform).At(316, 24, 100, 46);
            var box = Ui.Node("box", s.transform); box.Fill(12, 94, 12, 12); var hit = box.gameObject.AddComponent<Image>(); hit.color = Color.clear; box.gameObject.AddComponent<RectMask2D>(); list = Ui.Node("list", box); list.anchorMin = new Vector2(0, 1); list.anchorMax = Vector2.one; list.pivot = new Vector2(0.5f, 1); list.sizeDelta = Vector2.zero; scroll = box.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.content = list; scroll.viewport = box; scroll.scrollSensitivity = 60; scroll.movementType = ScrollRect.MovementType.Clamped;
            empty = Ui.Label("empty", s.transform, "", 20, Ui.Dim, TextAlignmentOptions.Center); empty.enableWordWrapping = true; empty.rectTransform.At(36, 330, 368, 130);
            hint = Ui.Label("hint", page, "", 18, Ui.Dim); hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = Vector2.zero; hint.rectTransform.anchoredPosition = new Vector2(52, 22); hint.rectTransform.sizeDelta = new Vector2(1100, 28); var close = Push(page, Ui.L("返回", "Back"), () => { if (sideOpen) Step1(); else view.Close(); }); Top(Ui.L("试枪", "Test fire"), 184, 110, Page.Range); Top(Ui.L("弹药", "Ammo"), 310, 110, Page.Ammo); Top(Ui.L("方案", "Builds"), 436, 110, Page.Plans); { var ph = Push(page, Ui.L("拍照", "Photo"), () => Pose(true)); var pr = (RectTransform)ph.transform; pr.anchorMin = pr.anchorMax = pr.pivot = Vector2.one; pr.anchoredPosition = new Vector2(-562, -44); pr.sizeDelta = new Vector2(110, 52); } if (Field.Museum != null && !Field.Together) { var mu = (RectTransform)Push(page, Ui.L("收藏室", "Trophies"), () => { view.Close(); Field.Museum?.Invoke(null, null); }).transform; mu.anchorMin = mu.anchorMax = mu.pivot = Vector2.one; mu.anchoredPosition = new Vector2(-688, -44); mu.sizeDelta = new Vector2(124, 52); } var cr = (RectTransform)close.transform; cr.anchorMin = cr.anchorMax = cr.pivot = Vector2.one; cr.anchoredPosition = new Vector2(-48, -44); cr.sizeDelta = new Vector2(120, 52);
            var tb = Card("toast", page); var tr = tb.rectTransform; tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0.5f, 0); tr.anchoredPosition = new Vector2(0, 72); tr.sizeDelta = new Vector2(620, 60); toast = Ui.Label("t", tr, "", 21, Ui.Text, TextAlignmentOptions.Center); toast.rectTransform.Fill(); toastBody = Body.Of(tb).From(0, -30); toastBody.Shut(); Arrange(); Hint();
        }
        private void Top(string text, float right, float w, Page p) { var b = Push(page, text, () => { if (sideOpen && page1 == p) Shut(); else Turn(p); }); var r = (RectTransform)b.transform; r.anchorMin = r.anchorMax = r.pivot = Vector2.one; r.anchoredPosition = new Vector2(-right, -44); r.sizeDelta = new Vector2(w, 52); }
        private static Image Card(string n, Transform p, int r = 18) { var i = Ui.Img(n, p, Panel).Rounded(r); i.raycastTarget = true; Ui.Outline(i.transform, new Color(0.85f, 0.95f, 0.97f, 0.1f), r); return i; }
        private static Button Push(Transform p, string text, Action go) { var i = Ui.Img("b", p, new Color(0.75f, 0.9f, 0.95f, 0.13f)).Rounded(12); i.raycastTarget = true; var b = i.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => go()); var glow = Ui.Img("glow", i.transform, new Color(1, 1, 1, 0.14f)).Rounded(12); glow.rectTransform.Fill(); var t = Ui.Label("t", i.transform, text, 20, Ui.Text, TextAlignmentOptions.Center); t.rectTransform.Fill(); Press.On(b, glow); return b; }
        private void Fit1()
        {
            var r = root.rect; float px = r.height * root.lossyScale.y; var want = r.width / Mathf.Max(1, r.height) < 1.25f ? Half : px < Screen.height * 0.7f ? Quarter : Full; float k = Mathf.Max(0.2f, want.Tall ? r.width / want.Wide : Mathf.Min(r.width / want.Wide, r.height / want.High)); page.localScale = Vector3.one * k; page.sizeDelta = new Vector2(r.width / k, r.height / k);
            if (want != form) { form = want; if (statCard != null) Arrange(); foreach (var p in places) p.Placed = false; } float now = page.lossyScale.y; if (now > 1e-4f && Mathf.Abs(now / Mathf.Max(1e-6f, grown) - 1) > 0.01f) { grown = now; foreach (var t in GetComponentsInChildren<TextMeshProUGUI>(true)) t.ForceMeshUpdate(true, true); } /* 窗格刚打开时缩放是 0，那时生成的字不会自己好 */
        }
        private void Arrange()
        {
            float top = PanelTop, row = form.Row; bool tight = row < 50; int n = 0; foreach (var l in lines) { float y = (tight ? 14 : 22) + n++ * row; l.Name.rectTransform.At(24, y, 200, 26); l.Change.rectTransform.At(Bar + 24 - 212, y + 1, 90, 26); l.Value.rectTransform.At(Bar + 24 - 122, y - 2, 122, 28); l.Track.At(24, y + (tight ? 27 : 32), Bar, tight ? 5 : 7); }
            float say = (tight ? 14 : 22) + n * row; sentence.rectTransform.At(24, say, Bar, tight ? 84 : 116); statCard.rectTransform.At(form.LeftX, top, form.LeftWide, say + (tight ? 92 : 138)); var sr = sideCard.rectTransform; sr.anchoredPosition = new Vector2(form.Tall || form.Small ? -16 : -48, -top); sr.sizeDelta = new Vector2(RightWide, form.Tall || form.Small ? page.rect.height - top - 16 : 850); hint.gameObject.SetActive(!form.Tall && !form.Small); under.gameObject.SetActive(!form.Tall && !form.Small);
        }
        private static Texture2D wall; private static Texture2D Backdrop() { if (wall != null) return wall; using (var s = typeof(Bench).Assembly.GetManifestResourceStream("bench.jpg")) { var b = new byte[s.Length]; int at = 0, got; while ((got = s.Read(b, at, b.Length - at)) > 0) at += got; wall = new Texture2D(2, 2, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; wall.LoadImage(b, true); } return wall; }
        private void Hint() => hint.text = sideOpen && page1 != Page.Slot ? byPad ? Ui.L("上下 选　A 确定　B 返回　右摇杆 转枪", "Up/Down pick   A select   B back   RS rotate") : page1 == Page.Range || page1 == Page.Ammo ? Ui.L("Esc 返回", "Esc to go back") : page1 == Page.Bill ? Ui.L("确认前不花钱，也不动枪　Esc 返回", "Nothing is paid or fitted until you confirm") : Ui.L("指着看整套效果，点一下看清单　Esc 返回", "Point to preview, click for the parts list") : byPad ? chosen == null ? Ui.L("左摇杆 选槽　A 打开　Y 方案　X 试枪　右摇杆 转枪　B 返回", "LS slot   A open   Y builds   X test fire   RS rotate   B back") : Ui.L("上下 选配件　A 装上　X 卸下　右摇杆 转枪　B 返回", "Up/Down pick   A fit   X remove   RS rotate   B back") : chosen == null ? Ui.L("拖动 转枪　滚轮 远近　点槽位换配件", "Drag to rotate   Wheel to zoom   Click a slot") : Ui.L("指着看效果，点一下装上　Esc 返回", "Point to preview, click to fit   Esc to go back");
        private void Say(string s) { toast.text = s; toastAt = Time.unscaledTime; toastBody.Show(); toastBody.Bump(0.08f); }

        // ---- 属性条：长就是好。上限取全部枪里最好的那把 ----
        private static readonly Dictionary<string, (float lo, float hi)> span = new Dictionary<string, (float, float)>();
        internal static IEnumerable<Item> Every() { foreach (var e in ItemAssetsCollection.Instance.entries) if (e != null && e.prefab != null) yield return e.prefab; if (typeof(ItemAssetsCollection).GetField("dynamicDic", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.GetValue(null) is System.Collections.IDictionary d) foreach (var v in d.Values) if (v != null && v.GetType().GetField("prefab")?.GetValue(v) is Item i && i != null) yield return i; }
        private static float Highest(Trait t)
        {
            if (span.Count == 0) { var all = new List<Func<string, float>>(); foreach (var g in Every()) if (g.Stats != null && g.GetComponent<ItemSetting_Gun>() != null) { var kept = new Dictionary<string, float>(); foreach (var s in g.Stats) kept[s.Key] = s.BaseValue; kept["Weight"] = g.UnitSelfWeight; all.Add(k => kept.TryGetValue(k, out var v) ? v : 0); } foreach (var m in Reading.Main) { var v = all.Select(r => m.Read(r)).Where(x => x > 0 && !float.IsInfinity(x)).OrderBy(x => x).ToList(); span[m.Key] = v.Count == 0 ? (0, 1) : (v[0], v[Mathf.Clamp((int)(v.Count * 0.92f), 0, v.Count - 1)]); } }
            return span.TryGetValue(t.Key, out var p) ? p.hi : 1;
        }
        private static float Part(Line l, float v) { float top = Mathf.Max(1e-4f, l.Top * 1.15f); return Mathf.Clamp(l.Trait.Less ? 1 - v / top : v / top, 0.03f, 1); }
        /// <summary>真枪现在的值，加上替身换件前后的差。其他模组直接写在真枪上的数不会丢。</summary>
        private float Now(Trait t) => t.Read(realNow ??= Ghost.Reader(Real)); private Func<string, float> realNow;
        private void Numbers()
        {
            bool total = trying == null && !(sideOpen && page1 == Page.Plans) && chosen == null && bare != null && Real.Slots.Any(s => s.Content != null); /* 没选槽时，和拆光配件的枪比 */ var all = trying != null && baseline != null ? Reading.Compare(baseline, trying, others) : total ? Reading.Compare(bare, baseline, others) : new List<Shift>(); foreach (var l in lines) { float d = trying != null ? l.Trait.Read(trying) - l.Trait.Read(baseline) : 0; l.ShownTo = Now(l.Trait) + d; l.From = trying != null ? Now(l.Trait) : total ? Now(l.Trait) + l.Trait.Read(bare) - l.Trait.Read(baseline) : l.ShownTo; int at = all.FindIndex(s => s.Trait == l.Trait); l.Change.text = at < 0 ? "" : Reading.Huge(all[at]) ? all[at].From.ToString(l.Trait.Format) + " →" : Reading.Change(all[at]); if (at >= 0) l.Change.color = all[at].Better ? Good : Bad; }
            if (trying != null) { sentence.text = Reading.Say(all, Zh); sentence.color = Ui.Text; } else if (total && all.Count > 0) { sentence.text = $"<size=17><color=#{ColorUtility.ToHtmlStringRGB(Ui.Dim)}>{Ui.L("和光枪比", "Compared to bare")}</color></size>\n" + Reading.Say(all, Zh); sentence.color = Ui.Text; } else { sentence.text = sideOpen && page1 == Page.Plans ? Ui.L("指着一套方案，看整把枪的变化", "Point at a build to see the change") : chosen == null ? Ui.L("选一个槽位，看看能换什么", "Pick a slot to see what fits") : Ui.L("指着右边的配件，先看效果再决定", "Point at a part to see what it does"); sentence.color = Ui.Dim; }
        }

        // ---- 图标。原版有两百多件没做完的物品，图标都是名叫 cross 的白叉占位图，正常玩拿不到，也不算进「可装几种」 ----
        private static bool Finished(Item i) => i.Icon != null && i.Icon.name != "cross";
        /// <summary>万一手上真有这种占位图的配件，就借同一个槽里别的配件的图标。</summary>
        private static Sprite IconOf(Item i, List<int> kin) { if (Finished(i)) return i.Icon; if (kin != null) foreach (int t in kin) { var p = Prefab(t); if (p != null && Finished(p)) return p.Icon; } return i.Icon; }

        // ---- 槽位 ----
        private readonly Dictionary<string, List<int>> fits = new Dictionary<string, List<int>>();
        private void Layout()
        {
            var was = chosen?.Path; var old = places.ToDictionary(p => p.Path); places.Clear(); int filled = 0;
            foreach (var (path, slot) in Ghost.Slots(Real))
            {
                string key = path + "|" + (slot.Master != null ? slot.Master.TypeID : 0); if (!fits.TryGetValue(key, out var f)) { f = new List<int>(); foreach (var i in Every()) if (Finished(i) && Ghost.Takes(slot, i) && (slot.ForbidItemsWithSameID || slot.CanPlug(i)) /* 别的模组会在标签以外再加限制；不许重复的槽，结果随已装的变，不能记下来 */) f.Add(i.TypeID); fits[key] = f; }
                if (f.Count == 0 && slot.Content == null) continue; if (!old.TryGetValue(path, out var p)) p = Make(path); else old.Remove(path); p.Real = slot; p.Fits = f.Count; p.Types = f; places.Add(p); if (slot.Content != null) filled++; p.Known = stage.Where(Ghost.Find(ghost.Gun, path), out p.At);
                var c = slot.Content; p.Name.text = Ghost.NameOf(slot); p.Part.text = c != null ? c.DisplayName : Ui.L($"可装 {f.Count} 种", $"{f.Count} fit"); p.Part.color = c != null ? Ui.Text : Ui.Dim; p.Icon.sprite = c != null ? IconOf(c, f) : slot.SlotIcon; p.Icon.enabled = p.Icon.sprite != null; p.Icon.color = c != null ? Color.white : new Color(1, 1, 1, 0.38f);
            }
            foreach (var g in old.Values) Destroy(g.Root.gameObject); chosen = places.FirstOrDefault(p => p.Path == was); if (was != null && chosen == null) { side.Hide(); sideOpen = false; } under.text = Ui.L($"已装 {filled} / {places.Count}", $"{filled} / {places.Count} fitted"); Spread();
        }
        private Place Make(string path)
        {
            var i = Card("slot", page, 14); var r = i.rectTransform; r.anchorMin = r.anchorMax = Vector2.zero; r.pivot = Vector2.one * 0.5f; r.sizeDelta = new Vector2(206, 68); var p = new Place { Path = path, Root = r, Bg = i, X = new Spring(0, Feel.Soft), Y = new Spring(0, Feel.Soft), Small = new Spring(0, Feel.Pop) }; p.Icon = Ui.Img("icon", r, Color.white); p.Icon.preserveAspect = true; p.Icon.rectTransform.At(10, 10, 48, 48);
            p.Name = Ui.Label("n", r, "", 16, Ui.Dim); p.Name.rectTransform.At(68, 7, 132, 28); p.Part = Ui.Label("p", r, "", 18, Ui.Text); p.Part.rectTransform.At(68, 30, 132, 34); Snug(p.Name, 13); Snug(p.Part, 13);
            var b = i.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => { byPad = false; Choose(chosen == p ? null : p); }); var glow = Ui.Img("glow", r, new Color(1, 1, 1, 0.1f)).Rounded(14); glow.rectTransform.Fill(); Press.On(b, glow); p.Fade = i.GetComponent<CanvasGroup>(); if (p.Fade == null) p.Fade = i.gameObject.AddComponent<CanvasGroup>(); return p;
        }
        /// <summary>每张卡片贴着枪上的位置：在枪上半边的放上面一排，下半边的放下面一排，同一排互相让开。</summary>
        private void Spread()
        {
            if (stage == null || places.Count == 0 || posing) return; var size = page.rect.size; float lo = LeftEnd, hi = size.x - (sideOpen || form.Tall ? RightEdge : 60), cw = 218; stage.Gap = new Vector2(lo / size.x, hi / size.x); stage.Rise = form.Tall ? new Vector2(Floor / size.y, 0.93f) : new Vector2(0, 1);
            if (chosen != null)
            {
                float wide = form.Chip; int per = Mathf.Max(1, (int)((hi - lo) / wide)), rows = (places.Count + per - 1) / per; for (int i = 0; i < places.Count; i++) { int row = i / per, inRow = Mathf.Min(per, places.Count - row * per); places[i].X.To = (lo + hi) / 2 + (i % per - (inRow - 1) / 2f) * wide; places[i].Y.To = Floor + (form.Tall ? 34 : form.Small ? 40 : 92) + (rows - 1 - row) * 52; places[i].Small.To = 1; }
                return;
            }
            bool crowd = places.Count > 2 * Mathf.Max(1, (int)((hi - lo) / cw)); if (crowd) cw = form.Chip; /* 槽太多，上下两排大卡片放不下，改用只写名字的小标签 */ foreach (var p in places) p.Small.To = crowd ? 1 : 0; var spots = places.Select(p => (p, v: p.Known ? stage.Project(p.At) : new Vector2(0.6f, 0.12f))).ToList();
            // 按高低分成上下两半，零件在上面的卡片放上面；没有位置的放下面
            var order = spots.OrderByDescending(s => s.p.Known ? s.v.y : -1).ToList(); int half = (order.Count + 1) / 2; Row(order.Take(half).ToList(), size, lo, hi, cw, true); Row(order.Skip(half).ToList(), size, lo, hi, cw, false);
            foreach (var p in places) if (!p.Placed) { p.Placed = true; p.X.Set(p.X.To); p.Y.Set(p.Y.To); Body.Of(p.Root); }
        }
        private void Row(List<(Place p, Vector2 v)> row, Vector2 size, float lo, float hi, float cw, bool top)
        {
            int per = Mathf.Max(1, (int)((hi - lo) / cw)); var o = row.OrderBy(s => s.v.x).ToList(); float reach = top ? 0.075f : -0.075f;
            for (int from = 0, tier = 0; from < o.Count; from += per, tier++)
            {
                var part = o.Skip(from).Take(per).ToList(); var x = part.Select(s => Mathf.Clamp(s.v.x * size.x, lo + cw / 2, hi - cw / 2)).ToArray(); for (int k = 0; k < 24; k++) for (int i = 1; i < x.Length; i++) { float gap = cw - (x[i] - x[i - 1]); if (gap > 0) { x[i] += gap / 2; x[i - 1] -= gap / 2; } }
                float shift = Mathf.Max(0, lo + cw / 2 - x[0]); for (int i = 0; i < x.Length; i++) x[i] += shift; float over = Mathf.Max(0, x[x.Length - 1] - (hi - cw / 2));
                for (int i = 0; i < x.Length; i++) { var p = part[i].p; float y = p.Known ? stage.Project(p.At + Vector3.up * reach).y * size.y + (top ? 62 : -62) : 150; if (stage.Astray > 25 || places.Count > 8) /* 转开了，或者槽多得有卡片落到枪身中间：都按轮廓让开 */ { var g = stage.Silhouette((x[i] - over - 103) / size.x, (x[i] - over + 103) / size.x); if (g.y > g.x) y = top ? Mathf.Max(y, g.y * size.y + 46) : Mathf.Min(y, g.x * size.y - 46); } p.X.To = x[i] - over; float low = Floor + (form.Tall ? 44 : form.Small ? 60 : 118), high = size.y - (form.Tall ? 140 : form.Small ? 130 : 186), half = (low + high) / 2; p.Y.To = (top ? Mathf.Clamp(y, half + 36, high) : Mathf.Clamp(y, low, half - 36)) + tier * (top ? -78 : 78); }
            }
        }

        /// <summary>大卡片和小标签之间渐变：小标签只留名字，装了东西的字亮一些。</summary>
        private void Shape(Place p)
        {
            float t = Mathf.Clamp01(p.Small.X), tx = p.Icon.enabled ? 68 : 20; p.Root.sizeDelta = Vector2.Lerp(new Vector2(206, 68), new Vector2(form.Chip - 8, 44), t); float a = 1 - Mathf.Clamp01(t * 2); p.Icon.canvasRenderer.SetAlpha(a); bool two = a > 0.02f; if (p.Part.gameObject.activeSelf != two) p.Part.gameObject.SetActive(two); if (two) { p.Part.alpha = a; p.Part.rectTransform.At(tx, 30, 198 - tx, 34); }
            p.Name.rectTransform.At(Mathf.Lerp(tx, 0, t), Mathf.Lerp(7, 8, t), Mathf.Lerp(198 - tx, form.Chip - 8, t), 28); var al = t > 0.5f ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft; if (p.Name.alignment != al) p.Name.alignment = al; p.Name.color = Color.Lerp(Ui.Dim, p == chosen || p.Real != null && p.Real.Content != null ? Ui.Text : Ui.Dim, t);
        }

        private void Choose(Place p)
        {
            if (ghost == null || working || p == chosen && p != null) return; think++; EndTrial(); if (page1 != Page.Slot) Wipe(); page1 = Page.Slot; slotPart.rectTransform.sizeDelta = new Vector2(280, 34); chosen = p; sideOpen = p != null; Snd("UI/click"); if (p == null) { side.Hide(); stage.Home(); padAt = -1; } else { stage.Focus(p.Known ? p.At : stage.Centre); Offers(); side.Show(); scroll.verticalNormalizedPosition = 1; } Hint(); Numbers();
        }

        // ---- 候选 ----
        private void Offers()
        {
            Wipe(); if (chosen == null) return; var slot = chosen.Real; var now = slot.Content; slotName.text = Ghost.NameOf(slot); slotPart.text = now != null ? now.DisplayName : Ui.L("空着", "Empty"); off.gameObject.SetActive(now != null);
            foreach (var bag in bags) if (bag != null) foreach (var i in bag) { if (i == null || i.IsBeingDestroyed || !slot.CanPlug(i)) continue; bool plain = i.Slots == null || i.Slots.All(s => s.Content == null); var same = plain ? offers.FirstOrDefault(o => o.Type == i.TypeID && o.Mine != null && (o.Mine.Slots == null || o.Mine.Slots.All(s => s.Content == null))) : null; if (same != null) { same.Count++; continue; } offers.Add(new Offer { Mine = i, Type = i.TypeID, From = bag == PlayerStorage.Inventory ? Ui.L("仓库", "Storage") : Ui.L("背包", "Bag") }); }
            int locked = 0, gone = 0; int mine = offers.Count; var have = new HashSet<int>(offers.Select(o => o.Type)); var sold = new Dictionary<int, Offer>(); foreach (var shop in FindObjectsOfType<StockShop>()) foreach (var e in shop.entries) { if (e == null || !e.Show || have.Contains(e.ItemTypeID) || now != null && now.TypeID == e.ItemTypeID || !chosen.Types.Contains(e.ItemTypeID)) continue; if (!EconomyManager.IsUnlocked(e.ItemTypeID)) { locked++; continue; } if (e.CurrentStock <= 0) { gone++; continue; } var pf = Prefab(e.ItemTypeID); if (pf == null) continue; long price = shop.ConvertPrice(pf); if (!sold.TryGetValue(e.ItemTypeID, out var o) || price < o.Price) sold[e.ItemTypeID] = new Offer { Type = e.ItemTypeID, Price = price, From = shop.DisplayName }; }
            offers.AddRange(sold.Values.OrderBy(o => o.Price)); float y = 0; if (mine > 0) Head(Ui.L("仓库里有的", "You have"), ref y); for (int i = 0; i < offers.Count; i++) { if (i == mine) Head(Ui.L("没有，能买到", "For sale"), ref y); Row(offers[i], ref y); } list.sizeDelta = new Vector2(0, y); empty.text = offers.Count == 0 ? Why(now != null, locked, gone) : ""; padAt = byPad && offers.Count > 0 ? 0 : -1; if (padAt == 0) Point(offers[0]); Weigh(++token).Forget();
        }
        private static string Why(bool on, int locked, int gone)
        {
            string a = on ? Ui.L("没有别的可换", "Nothing else to swap in") : Ui.L("仓库里没有能装的", "Nothing in storage fits"), b = locked + gone == 0 ? Ui.L("商店也不卖这类配件", "No shop sells these") : string.Join(Ui.L("，", ", "), new[] { locked > 0 ? Ui.L($"商店有 {locked} 种还没解锁", $"{locked} still locked in shops") : null, gone > 0 ? Ui.L($"{gone} 种卖完了", $"{gone} sold out") : null }.Where(x => x != null)); return a + "\n" + b;
        }
        private void Head(string s, ref float y) { Ui.Label("h", list, s, 17, Ui.Dim).rectTransform.At(12, y + 8, 400, 26); y += 38; }
        private void Row(Offer o, ref float y)
        {
            var i = Ui.Img("row", list, Tile).Rounded(14); i.raycastTarget = true; o.Root = i.rectTransform; o.Bg = i; o.Root.At(4, y, 408, 88); y += 96; var look = o.Look; var icon = Ui.Img("icon", o.Root, o.Mine != null ? Color.white : new Color(1, 1, 1, 0.6f), IconOf(look, chosen.Types)); icon.preserveAspect = true; icon.rectTransform.At(12, 14, 60, 60);
            var n = Ui.Label("n", o.Root, look.DisplayName, 20, o.Mine != null ? Ui.Text : Ui.Alpha(Ui.Text, 0.75f)); Snug(n, 13); var f = Ui.Label("f", o.Root, o.Mine != null ? o.From + (o.Count > 1 ? " ×" + o.Count : "") : o.From + " $" + o.Price.ToString("N0"), 16, Ui.Dim, TextAlignmentOptions.TopRight); f.overflowMode = TextOverflowModes.Ellipsis; f.rectTransform.At(262, 13, 132, 32); n.rectTransform.At(84, 10, 400 - 84 - Mathf.Min(132, f.preferredWidth) - 14, 38);
            o.Changes = Ui.Label("c", o.Root, "", 17, Ui.Dim); Snug(o.Changes, 13); o.Changes.rectTransform.At(84, 46, 316, 34); var h = i.gameObject.AddComponent<Hover>(); h.In = () => { byPad = false; Point(o); }; h.Out = () => { if (hover == o && !byPad) Point(null); }; h.Click = () => Install(o); h.Wheel = scroll;
        }
        private static readonly string good = ColorUtility.ToHtmlStringRGB(Good), bad = ColorUtility.ToHtmlStringRGB(Bad);
        /// <summary>逐件在算数用的替身上试一遍，每帧两件，不影响画面。</summary>
        private async UniTaskVoid Weigh(int my)
        {
            string path = chosen.Path; int n = 0; foreach (var o in offers.ToList())
            {
                var part = o.Mine != null ? await Ghost.Copy(o.Mine) : Ghost.Fresh(o.Type); if (dead || my != token || calc == null) { Junk(part); return; } if (part == null) continue; var a = Ghost.Reader(calc.Gun);
                if (calc.Put(path, part, out var old)) { o.Shifts = Reading.Compare(a, Ghost.Reader(calc.Gun), others); if (old != null) calc.Put(path, old, out _); else calc.Put(path, null, out _); }
                Junk(part); if (o.Changes != null) o.Changes.text = o.Shifts == null ? "" : o.Shifts.Count == 0 ? Ui.L("和现在一样", "Same as now") : string.Join("　", Reading.Top(o.Shifts, 3).Select(s => $"{s.Trait.Brief(Zh)} <color=#{(s.Better ? good : bad)}>{Reading.Change(s)}</color>")); if (++n % 2 == 0) await UniTask.Yield(); if (dead || my != token) return;
            }
        }

        // ---- 预览：只换替身上的 ----
        private int aim; private void Point(Offer o) { if (hover == o) return; if (hover?.Bg != null) hover.Bg.color = Tile; hover = o; if (o != null) { o.Bg.color = TileOn; Try(o, ++aim).Forget(); } else { aim++; EndTrial(); } }
        private async UniTaskVoid Try(Offer o, int my)
        {
            string path = chosen.Path; var part = o.Mine != null ? await Ghost.Copy(o.Mine) : Ghost.Fresh(o.Type); if (dead || my != aim || chosen == null || chosen.Path != path || busy) { Junk(part); return; } EndTrial(false); if (part == null) return;
            if (!ghost.Put(path, part, out var was)) { Junk(part); return; } trial.Add((path, was)); stage.SlideIn(Ghost.Find(ghost.Gun, path), false); trying = Ghost.Reader(ghost.Gun); Numbers();
        }
        private void EndTrial(bool show = true)
        { if (trial.Count > 0 && ghost != null) { var paths = trial.Select(t => t.path).ToList(); Undress(ghost, trial); if (chosen == null) stage.Refit(); if (show) foreach (var p in paths) { var s = Ghost.Find(ghost.Gun, p); if (s?.Content != null) stage.SlideIn(s, false); } } trying = null; if (show) Numbers(); }

        // ---- 真的动枪 ----
        private void Install(Offer o)
        {
            if (o == null || chosen == null || busy || ghost == null) return; if (o.Mine == null) { Snd("UI/click"); Say(Ui.L($"还没有这件。{o.From} 有卖，${o.Price:N0}", $"You don't own this. {o.From} sells it for ${o.Price:N0}")); return; }
            string path = chosen.Path; if (!Fit.Install(Real, path, o.Mine, out var why)) { EndTrial(); Snd("UI/click"); Say(why == "unfit" ? Ui.L("这件装不上", "It doesn't fit") : Ui.L("这件已经不在原处了", "That part is no longer there")); After(path, false).Forget(); return; }
            Snd("UI/confirm"); if (trial.Count == 1 && trial[0].path == path) { Junk(trial[0].off); trial.Clear(); trying = null; } else EndTrial(false); aim++; After(path, true).Forget();
        }
        private void Remove()
        {
            if (chosen == null || busy || ghost == null) return; string path = chosen.Path; EndTrial(false); aim++; var g = Ghost.Find(ghost.Gun, path); if (Real == null || !Fit.Remove(Real, path, PlayerStorage.Inventory != null ? PlayerStorage.Inventory : bags.FirstOrDefault())) return; Snd("SFX/Combat/Gun/unload"); if (g?.Content != null) stage.SlideOut(g); After(path, false).Forget();
        }
        /// <summary>真枪变过以后，让两把替身重新和它一致，再刷新界面。</summary>
        private async UniTaskVoid After(string path, bool slam, List<string> all = null)
        {
            busy = true; try { realNow = null; await Match(ghost); if (dead) return; await Match(calc); if (dead) return; } finally { busy = false; }
            baseline = Ghost.Reader(ghost.Gun); dirty = false; stage.Measure(); Layout(); if (slam) { var p = places.FirstOrDefault(x => x.Path == path); stage.SlideIn(Ghost.Find(ghost.Gun, path), true); if (p != null) Body.Of(p.Root).Bump(0.16f); } if (all != null) foreach (var p in all) stage.SlideIn(Ghost.Find(ghost.Gun, p), true); if (chosen != null) Offers(); else if (sideOpen && naming == null) { if (page1 == Page.Bill) bill = Bill.Of(Real, bill.Plan, bags); Keep(); } Numbers();
        }
        private async UniTask Match(Ghost g)
        {
            for (int round = 0; round < 6; round++)
            {
                bool same = true; foreach (var (path, slot) in Ghost.Slots(Real).ToList()) { var mine = Ghost.Find(g.Gun, path); if (mine == null) continue; int a = slot.Content != null ? slot.Content.TypeID : 0, b = mine.Content != null ? mine.Content.TypeID : 0; if (a == b) continue; same = false; Item part = null; if (a != 0) { part = await Ghost.Copy(slot.Content); if (dead) { Junk(part); return; } } if (!g.Put(path, part, out var old)) Junk(part); Junk(old); break; }
                if (same) return;
            }
        }

        // ---- 每帧 ----
        private void Update()
        {
            if (Real == null || Real.IsBeingDestroyed) { view.Close(); return; } Fit1(); if (toastBody.Shown && Time.unscaledTime > toastAt + 2.4f) toastBody.Hide(); if (stage == null || ghost == null) return; float dt = Runner.Delta; Pad(); Posed(); Shots(); Typing(naming != null);
            if (dirty && !busy && !working && Time.unscaledTime > checkAt) { checkAt = Time.unscaledTime + 0.3f; dirty = false; EndTrial(false); After("", false).Forget(); }
            Spread(); foreach (var p in places) { p.X.Step(dt); p.Y.Step(dt); p.Small.Step(dt); Shape(p); p.Root.anchoredPosition = new Vector2(p.X.X, p.Y.X); bool on = p == chosen; p.Fade.alpha = Mathf.MoveTowards(p.Fade.alpha, chosen == null && (Time.unscaledTime < stage.Turned + 0.45f || form.Small && sideOpen) ? 0 : 1, dt * 5); p.Bg.color = Color.Lerp(p.Bg.color, on || byPad && chosen == null && places.IndexOf(p) == padAt ? new Color(0.2f, 0.34f, 0.39f, 0.94f) : Panel, 1 - Mathf.Exp(-dt * 16)); }
            float ease = Calm.On ? 1 : 1 - Mathf.Exp(-dt * 13); foreach (var l in lines)
            {
                l.Shown = Mathf.Abs(l.ShownTo - l.Shown) < Mathf.Abs(l.ShownTo) * 0.0015f + 1e-4f ? l.ShownTo : Mathf.Lerp(l.Shown, l.ShownTo, ease); string s = l.Trait.Write(l.Shown); if (l.Value.text != s) l.Value.text = s; float a = Part(l, l.From), b = Part(l, l.Shown); bool up = b >= a; l.Gain.color = up ? Good : Ui.Alpha(Bad, 0.9f); l.Base.rectTransform.sizeDelta = new Vector2(Bar * Mathf.Min(a, b), l.Track.rect.height); l.Gain.rectTransform.sizeDelta = new Vector2(Mathf.Abs(a - b) < 0.002f ? 0 : Bar * Mathf.Max(a, b), l.Track.rect.height);
            }
            var c = root.rect.size * root.lossyScale.x; stage.Size(Mathf.RoundToInt(c.x * Mathf.Min(1, 1440f / Mathf.Max(1, Screen.height))), Mathf.RoundToInt(c.y * Mathf.Min(1, 1440f / Mathf.Max(1, Screen.height)))); if (picture.texture != stage.Picture) picture.texture = stage.Picture; if (picture.enabled) Shown = Real;
        }

        /// <summary>打字时先关掉「背包」快捷键，免得按到它把页面关了。</summary>
        private bool typing; private void Typing(bool on) { if (on == typing) return; typing = on; var a = GameManager.MainPlayerInput != null ? GameManager.MainPlayerInput.actions.FindAction("UI_Inventory") : null; if (a == null) return; if (on) a.Disable(); else a.Enable(); }

        // ---- 鼠标 ----
        public void OnBeginDrag(PointerEventData e) { } public void OnDrag(PointerEventData e) { if (stage != null) stage.Drag(e.delta * (1080f / Mathf.Max(1, Screen.height))); } public void OnScroll(PointerEventData e) { if (stage != null) stage.Zoom(Mathf.Sign(e.scrollDelta.y)); }
        public void OnPointerClick(PointerEventData e) { if (!e.dragging && sideOpen) Step1(); }

        // ---- 手柄。分屏时由多人模组把手柄变成各自的鼠标，这里就不再重复处理 ----
        private static Func<bool> coop; private static bool Coop { get { if (coop == null) { var p = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("LocalCoop.Coop")).FirstOrDefault(t => t != null)?.GetProperty("Live", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); coop = p == null ? (Func<bool>)(() => false) : () => (bool)p.GetValue(null); } return coop(); } }
        private void Pad()
        {
            var g = Gamepad.current; if (g == null || Coop || View.ActiveView != view) return; var look = g.rightStick.ReadValue(); if (look.sqrMagnitude > 0.03f) { byPad = true; stage.Drag(look * (Runner.Delta * 620)); } float z = g.rightTrigger.ReadValue() - g.leftTrigger.ReadValue(); if (Mathf.Abs(z) > 0.15f) stage.Zoom(z * Runner.Delta * 9);
            var s = g.leftStick.ReadValue(); Vector2 step = Vector2.zero; if (s.magnitude > 0.6f && lastStick.magnitude <= 0.6f) step = Mathf.Abs(s.x) > Mathf.Abs(s.y) ? new Vector2(Mathf.Sign(s.x), 0) : new Vector2(0, Mathf.Sign(s.y)); lastStick = s; if (g.dpad.left.wasPressedThisFrame) step.x = -1; if (g.dpad.right.wasPressedThisFrame) step.x = 1; if (g.dpad.up.wasPressedThisFrame) step.y = 1; if (g.dpad.down.wasPressedThisFrame) step.y = -1;
            if (posing) { if (g.buttonSouth.wasPressedThisFrame) Snap(); else if (g.buttonEast.wasPressedThisFrame && Time.frameCount != backed) Pose(false); return; } if (naming != null) return; if (chosen == null && !sideOpen && g.rightStickButton.wasPressedThisFrame) { byPad = true; Pose(true); return; } if (sideOpen && page1 != Page.Slot)
            {
                if (step.y != 0 && spots.Count > 0) { byPad = true; padAt = Mathf.Clamp(padAt < 0 ? 0 : padAt - (int)step.y, 0, spots.Count - 1); var t = spots[padAt]; Light(t); if (t.In != null) t.In(); else if (page1 == Page.Plans) { aim++; EndTrial(); } if (t.Root.parent == list) Reveal(t.Root); Hint(); }
                if (g.buttonSouth.wasPressedThisFrame && padAt >= 0 && padAt < spots.Count) spots[padAt].Click?.Invoke(); else if (g.buttonEast.wasPressedThisFrame && Time.frameCount != backed) Step1(); return;
            }
            if (chosen == null && g.buttonNorth.wasPressedThisFrame) { byPad = true; Turn(Page.Plans); return; } if (chosen == null && g.buttonWest.wasPressedThisFrame) { byPad = true; Turn(Page.Range); return; }
            if (step != Vector2.zero) { byPad = true; if (chosen == null) Walk(step); else if (offers.Count > 0 && step.y != 0) { padAt = Mathf.Clamp(padAt - (int)step.y, 0, offers.Count - 1); Point(offers[padAt]); Reveal(offers[padAt].Root); } Hint(); }
            if (g.buttonSouth.wasPressedThisFrame) { byPad = true; if (chosen == null) { if (padAt < 0) Walk(Vector2.right); else if (padAt < places.Count) Choose(places[padAt]); } else if (hover != null) Install(hover); } if (g.buttonEast.wasPressedThisFrame) { byPad = true; if (Time.frameCount != backed) { if (chosen != null) Choose(null); else { view.Close(); return; } } } if (g.buttonWest.wasPressedThisFrame && chosen != null) { byPad = true; Remove(); }
        }
        private void Walk(Vector2 d) { if (places.Count == 0) return; if (padAt < 0 || padAt >= places.Count) { padAt = 0; return; } var from = new Vector2(places[padAt].X.To, places[padAt].Y.To); int best = -1; float score = 1e9f; for (int i = 0; i < places.Count; i++) { if (i == padAt) continue; var v = new Vector2(places[i].X.To, places[i].Y.To) - from; float along = Vector2.Dot(v, d); if (along < 8) continue; float s = along + Mathf.Abs(d.x != 0 ? v.y : v.x) * 1.6f; if (s < score) { score = s; best = i; } } if (best >= 0) { padAt = best; Body.Of(places[best].Root).Bump(0.07f); } }
        private void Reveal(RectTransform o) { float top = -o.anchoredPosition.y, tall = o.sizeDelta.y + 8, h = ((RectTransform)scroll.transform).rect.height, max = Mathf.Max(0, list.sizeDelta.y - h); float y = list.anchoredPosition.y; if (top < y) y = top; else if (top + tall > y + h) y = top + tall - h; list.anchoredPosition = new Vector2(0, Mathf.Clamp(y, 0, max)); }
    }

    /// <summary>背景图铺满，不变形，多出来的裁掉。</summary>
    internal sealed class Cover : MonoBehaviour { private RawImage i; private void Update() { if (i == null) i = GetComponent<RawImage>(); var r = i.rectTransform.rect; if (r.height < 1 || i.texture == null) return; float a = r.width / r.height, t = i.texture.width / (float)i.texture.height; i.uvRect = a > t ? new Rect(0, (1 - t / a) / 2, 1, t / a) : new Rect((1 - a / t) / 2, 0, a / t, 1); } }

    /// <summary>候选里的一行：指着、离开、点。滚轮交给列表。</summary>
    internal sealed class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public Action In, Out, Click; public ScrollRect Wheel;
        public void OnPointerEnter(PointerEventData e) => In?.Invoke(); public void OnPointerExit(PointerEventData e) => Out?.Invoke(); public void OnPointerClick(PointerEventData e) { if (!e.dragging && e.button == PointerEventData.InputButton.Left) Click?.Invoke(); }
        public void OnScroll(PointerEventData e) => Wheel.OnScroll(e); public void OnBeginDrag(PointerEventData e) => Wheel.OnBeginDrag(e); public void OnDrag(PointerEventData e) => Wheel.OnDrag(e); public void OnEndDrag(PointerEventData e) => Wheel.OnEndDrag(e);
    }
}
