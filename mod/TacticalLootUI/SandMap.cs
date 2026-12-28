using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>
    /// 去哪里：一整张微缩沙盘。能不能去、要多少钱、怎么付、怎么进图都还是原版在管，这里只是把原版那几格藏起来，换成地图上的地点；点「出发」等于点原版那一格。
    /// 图上没画的地点（别的模组加的）排在下面一行，一样能选。底图没读出来时地点照样在，不影响出发。
    /// </summary>
    internal sealed class SandMap : MonoBehaviour, IPointerClickHandler
    {
        private sealed class Spot { public MapSelectionEntry E; public string Key, Name; public SandArt.Place P; public RectTransform Tag; public TextMeshProUGUI Title, Sub, Arrow; public Image Core; public Image Beacon; public Body B; public bool Can; public float Open = -1, Fade = 1; public bool Off; public float Stick; public int Side; public Vector2 Q, Want; public List<RaidLog.Record> Past = new List<RaidLog.Record>(); public float[] Far; }
        private MapSelectionView view; private readonly List<Spot> spots = new List<Spot>(); private Spot sel, over; private bool shown, away; private Vector2 laid; private RectTransform port, world, tags, extra, pane, body; private CanvasGroup all, tagFade; private Sheet clear, fog, mist1, mist2, dim; private Trail trail; private Image ring; private Body ringBody, paneBody, titleBody, keysBody; private TextMeshProUGUI title, keys; private Image back;
        private Spring cx, cy, cz, spot = new Spring(0, Feel.Soft); private float grow, tick, born = -9; private bool tall; private Rect area; private float paneW; private readonly List<(Image i, Vector2 at, float seed)> glints = new List<(Image, Vector2, float)>(); private readonly List<Image> puffs = new List<Image>(); private Image bolt; private float nextBolt;

        public static SandMap Of(Component c) => c != null ? c.GetComponentInParent<SandMap>() : null;
        /// <summary>设置里选了沙盘，而且底图数据在。</summary>
        public static bool Wanted => Pages.On(Pages.Map) && MapPageOption.On && SandArt.Exists;

        // ---- 搭页面 ----
        private void Awake() { try { Build(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 沙盘没装上，换回卡片页: " + e); if (port != null) Destroy(port.gameObject); if (pane != null) Destroy(pane.gameObject); foreach (var x in new Component[] { title, keys }) if (x != null) Destroy(x.gameObject); var g = box != null ? box.GetComponent<CanvasGroup>() : null; if (g != null) { g.alpha = 1; g.blocksRaycasts = true; } enabled = false; Destroy(this); gameObject.AddComponent<MapSkin>(); } }
        private RectTransform box;
        private void Build()
        {
            view = GetComponent<MapSelectionView>(); box = (RectTransform)(transform.Find("Content") ?? throw new MissingMemberException("选地图页里找不到 Content")); var name = transform.Find("MapName")?.GetComponent<TextMeshProUGUI>(); if (Ui.Font == null) Ui.Font = name != null ? name.font : box.GetComponentInChildren<TextMeshProUGUI>(true).font; if (name != null) name.gameObject.SetActive(false); SandArt.List();
            // 原版那几格留着、照常刷新，只是看不见、点不到
            var g = box.GetComponent<CanvasGroup>(); if (g == null) g = box.gameObject.AddComponent<CanvasGroup>(); g.alpha = 0; g.blocksRaycasts = false; back = GetComponent<Image>(); if (back != null) back.color = new Color(0.006f, 0.02f, 0.026f, 1);
            port = Ui.Node("where", transform); port.SetSiblingIndex(box.GetSiblingIndex()); port.gameObject.AddComponent<RectMask2D>(); all = port.gameObject.AddComponent<CanvasGroup>(); var ground = port.gameObject.AddComponent<Image>(); ground.color = new Color(0.006f, 0.02f, 0.026f, 1); port.gameObject.AddComponent<Empty>().Hit = () => { if (!tall) Pick(null); };
            world = Ui.Node("world", port).At(0, 0, SandArt.W, SandArt.H); clear = Sheet.Make("clear", world); for (int i = 0; i < clear.Tone.Length; i++) clear.Tone[i] = new Color32(255, 255, 255, 255); clear.Paint(); fog = Sheet.Make("fog", world); mist1 = Sheet.Make("mist1", world, 0.9f); mist2 = Sheet.Make("mist2", world, 1.7f); dim = Sheet.Make("dim", world);
            for (int i = 0; i < Mathf.Min(26, SandArt.Glints.Count); i++) { var q = Ui.Img("glint", world, Color.clear, Ui.Radial); q.type = Image.Type.Simple; Put(q.rectTransform, SandArt.Glints[i], 34, 7); glints.Add((q, SandArt.Glints[i], i * 0.77f)); }
            for (int i = 0; i < 4; i++) { var q = Ui.Img("puff", world, Color.clear, Ui.Radial); q.type = Image.Type.Simple; puffs.Add(q); }
            bolt = Ui.Img("bolt", world, Color.clear, Ui.Radial); bolt.type = Image.Type.Simple; if (SandArt.Places.TryGetValue("storm", out var st)) Put(bolt.rectTransform, st.At - new Vector2(0, 40), st.R.x * 3.4f, st.R.y * 3.6f);
            trail = Trail.Make(world); ring = Ui.Img("ring", world, Color.white, Ui.Hoop); ringBody = Body.Of(ring).From(0, 0, 2.2f).As(Feel.Quick); ringBody.Shut(); tags = Ui.Node("tags", world).At(0, 0, SandArt.W, SandArt.H); tagFade = tags.gameObject.AddComponent<CanvasGroup>();
            var top = Ui.Img("top", port, new Color(0.008f, 0.03f, 0.04f, 0.62f), Ui.Edge); top.type = Image.Type.Simple; top.name = "TL_shadeTop"; top.rectTransform.anchorMin = top.rectTransform.anchorMax = new Vector2(0.5f, 1); topShade = top.rectTransform; var low = Ui.Img("low", port, new Color(0.008f, 0.03f, 0.04f, 0.92f), Ui.Edge); low.type = Image.Type.Simple; low.name = "TL_shadeLow"; lowShade = low.rectTransform; lowShade.anchorMin = lowShade.anchorMax = new Vector2(0.5f, 0); /* 按键提示底下垫暗，路线从那儿过也看得清 */ extra = Ui.Node("extra", port);
            title = Ui.Label("title", transform, Ui.L("去哪里", "Where to"), 84, Color.white, TextAlignmentOptions.Left); title.fontStyle = FontStyles.Bold; titleBody = Body.Of(title).From(-80, 0); titleBody.Shut(); keys = Ui.Label("keys", transform, "", 26, Ui.Text, TextAlignmentOptions.Left); keysBody = Body.Of(keys).From(0, -40); keysBody.Shut();
            BuildPane(); cx = cy = new Spring(0, new Feel(1.25f, 0.92f)); cz = new Spring(1, new Feel(1.25f, 0.92f)); var exit = transform.Find("ButtonContainer"); if (exit != null) exit.SetAsLastSibling(); var ask = transform.Find("ConfirmIndicator"); if (ask != null) { try { MapSkin.Ask(transform); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 确认条保留原版: " + e.Message); } ask.SetAsLastSibling(); }
            Sync(); Lay(); Camera(true);
        }
        private RectTransform topShade, lowShade;
        // ---- 预备：第一次打开要搭页面、排字、传贴图，放在进基地的读条里先走一遍，真打开时就不卡 ----
        private bool rehearse;
        /// <summary>几乎透明地开几帧再关掉。</summary>
        /// <param name="dark">读条最后那段全黑里：静音真开一次，原版和别的模组头一回打开要做的事也一起做掉。平时只把页面亮几帧，不走原版的 Open。</param>
        public static System.Collections.IEnumerator Preload(MapSelectionView v, bool dark)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic; var go = v.gameObject; if (go.activeSelf || v.open) yield break; dark &= !Coop.On; typeof(View).GetField("autoClose", any)?.SetValue(v, false); // 不然它醒来会自己关一次，带出关闭音
            var g = go.GetComponent<CanvasGroup>(); bool own = g == null; if (own) g = go.AddComponent<CanvasGroup>(); float a = g.alpha; bool hit = g.blocksRaycasts; g.alpha = 0.004f; g.blocksRaycasts = false; go.SetActive(true); var me = go.GetComponent<SandMap>(); if (me != null) me.rehearse = true;
            var fo = typeof(View).GetField("sfx_Open", any); var fc = typeof(View).GetField("sfx_Close", any); object so = fo?.GetValue(v), sc = fc?.GetValue(v); bool opened = dark && fo != null && fc != null && View.ActiveView == null;
            if (opened) { fo.SetValue(v, ""); fc.SetValue(v, ""); try { v.Open(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 预备选地图页: " + e); } }
            float until = Time.unscaledTime + 4; for (int left = 6; left > 0 && v != null && (opened || !v.open) && Time.unscaledTime < until;) { if (!go.activeSelf) go.SetActive(true); g.alpha = 0.004f; yield return null; if (v == null || !opened && v.open) break; if (opened || SandArt.Ready) { if (left == 4 && me != null && me.spots.Count > 0) me.Pick(me.spots[0], true); left--; } }
            if (v == null) yield break; if (opened) { try { if (v.open) v.Close(); (typeof(MapSelectionView).GetField("mainFadeGroup", any)?.GetValue(v) as Duckov.UI.Animations.FadeGroup)?.SkipHide(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 预备选地图页: " + e); } fo.SetValue(v, so); fc.SetValue(v, sc); }
            if (me != null) { if (me.shown) me.Turned(false); me.rehearse = false; } if (own) Destroy(g); else { g.alpha = a; g.blocksRaycasts = hit; } if (!v.open) go.SetActive(false);
        }
        /// <summary>底图坐标放一个居中的东西。</summary>
        private static void Put(RectTransform r, Vector2 at, float w, float h) { r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = Vector2.one * 0.5f; r.anchoredPosition = new Vector2(at.x, -at.y); r.sizeDelta = new Vector2(w, h); }
        private sealed class Empty : MonoBehaviour, IPointerClickHandler { public Action Hit; public void OnPointerClick(PointerEventData e) => Hit?.Invoke(); }
        /// <summary>盖住原版「点空白处关掉这页」：点地图空的地方只是看回全图。</summary>
        public void OnPointerClick(PointerEventData e) { }
        /// <summary>地点能点的那一片，按椭圆算，叠在一起时点中离得近的。</summary>
        private sealed class Zone : Graphic, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, ICanvasRaycastFilter
        {
            public Action<bool> Over; public Action<int> Hit; protected override void OnPopulateMesh(VertexHelper h) => h.Clear(); public void OnPointerEnter(PointerEventData e) => Over?.Invoke(true); public void OnPointerExit(PointerEventData e) => Over?.Invoke(false); public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Hit?.Invoke(e.clickCount); }
            public bool IsRaycastLocationValid(Vector2 p, Camera c) { if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, p, c, out var q)) return false; var s = rectTransform.rect.size / 2; q -= rectTransform.rect.center; return q.x * q.x / (s.x * s.x) + q.y * q.y / (s.y * s.y) <= 1; }
        }

        // ---- 地点：全部来自原版那几格 ----
        private static readonly FieldInfo fName = typeof(MapSelectionEntry).GetField("displayNameText", BindingFlags.Instance | BindingFlags.NonPublic);
        /// <summary>这一格是图上哪个地点。农场镇有两个信标，场景一样，靠名字的键分南北。</summary>
        private static string KeyOf(MapSelectionEntry e)
        {
            var here = SandArt.Places.Values.Where(p => p.Scene == e.SceneID).Select(p => p.Key).ToList(); if (here.Count < 2) return here.FirstOrDefault(); var text = fName?.GetValue(e) as TextMeshProUGUI; var l = text != null ? text.GetComponent<TextLocalizor>() : null; return l != null && l.Key != null && l.Key.Contains("South") ? "south" : "farm";
        }
        private void Sync()
        {
            var now = box.GetComponentsInChildren<MapSelectionEntry>(true).Where(e => e.gameObject.activeSelf).ToList(); foreach (var gone in spots.Where(s => s.E == null || !now.Contains(s.E)).ToList()) { if (gone.Tag != null) Destroy(gone.Tag.gameObject); spots.Remove(gone); if (sel == gone) sel = null; }
            foreach (var e in now) if (!spots.Any(s => s.E == e)) { var k = KeyOf(e); if (k != null && spots.Any(s => s.Key == k)) k = null; var s2 = new Spot { E = e, Key = k, P = k != null ? SandArt.Places[k] : null }; Dress(s2); spots.Add(s2); }
            foreach (var s in spots) Read(s); 
            // 图上没有的地点，一行四个，多了往上摞，再多也不会伸到介绍栏底下
            var more = spots.Where(s => s.P == null).ToList(); int n = more.Count, wide = Mathf.Min(n, 4), rows = (n + 3) / 4; for (int i = 0; i < n; i++) { int x = i % 4 * 300, y = i / 4 * 100; var tag = more[i].Tag; more[i].B.Relay(() => tag.At(x, y, 284, 84)); } extra.sizeDelta = new Vector2(Mathf.Max(0, wide * 300 - 16), Mathf.Max(0, rows * 100 - 16)); extra.gameObject.SetActive(n > 0);
        }
        private void Dress(Spot s)
        {
            if (s.P == null) { var c = Ui.Img("more", extra, new Color(0.02f, 0.06f, 0.07f, 0.86f)).Rounded(14); c.raycastTarget = true; s.Tag = c.rectTransform; s.Title = Ui.Label("n", c.transform, "", 30, Color.white, TextAlignmentOptions.Left); s.Title.rectTransform.At(18, -4, 250, 56); /* 省略号模式下，框比一行字矮就整行不画，所以留足 */ s.Sub = Ui.Label("s", c.transform, "", 22, Ui.Text, TextAlignmentOptions.Left); s.Sub.rectTransform.At(18, 40, 250, 44); s.Title.overflowMode = s.Sub.overflowMode = TextOverflowModes.Ellipsis; var glow = Ui.Img("glow", c.transform, new Color(1, 1, 1, 0.12f)).Rounded(14); glow.rectTransform.Fill(); var b = c.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => Pick(s)); c.gameObject.AddComponent<Clicky>(); s.B = Body.Of(c).From(0, -50); Press.On(b, glow); return; }
            var z = Ui.Node("zone", world).gameObject.AddComponent<Zone>(); z.transform.SetSiblingIndex(tags.GetSiblingIndex()); Put(z.rectTransform, s.P.At, s.P.R.x * 1.9f, s.P.R.y * 1.9f); z.Over = on => { if (on) { over = s; if (sel != s) UiSound.Play("hover"); } else if (over == s) over = null; Mood(); }; z.Hit = n => { if (n >= 2 && sel == s) Go(); else Pick(s); };
            s.Beacon = Ui.Img("beacon", world, Color.clear, Ui.Radial); s.Beacon.type = Image.Type.Simple; Put(s.Beacon.rectTransform, s.P.Beacon, 30, 30); s.Beacon.transform.SetSiblingIndex(tags.GetSiblingIndex()); s.Core = Ui.Img("core", s.Beacon.transform, Color.clear, Ui.Radial); s.Core.type = Image.Type.Simple; s.Core.rectTransform.anchorMin = s.Core.rectTransform.anchorMax = s.Core.rectTransform.pivot = Vector2.one * 0.5f; s.Core.rectTransform.sizeDelta = Vector2.one * 13;
            s.Tag = Ui.Node("tag", tags); Put(s.Tag, s.P.Tag, 10, 10); var body = Ui.Node("b", s.Tag); body.anchorMin = body.anchorMax = body.pivot = Vector2.one * 0.5f; body.sizeDelta = new Vector2(420, 120); s.B = Body.Of(body).From(0, -26, 0.92f); s.B.Shut(); var dark = Ui.Img("dark", body, new Color(0.004f, 0.035f, 0.045f, 0.9f), Ui.Radial); dark.type = Image.Type.Simple; dark.rectTransform.Fill(-60, -46, -60, -46);
            var hit = Ui.Node("hit", body).gameObject.AddComponent<Zone>(); hit.rectTransform.Fill(50, 0, 50, 0); hit.Hit = _ => Pick(s); hit.Over = on => { if (on) over = s; else if (over == s) over = null; Mood(); }; s.Title = Ui.Label("n", body, "", 46, Color.white, TextAlignmentOptions.Center); s.Title.fontStyle = FontStyles.Bold; s.Title.rectTransform.At(0, 8, 420, 60); s.Sub = Ui.Label("s", body, "", 27, Ui.Text, TextAlignmentOptions.Center); s.Sub.rectTransform.At(0, 66, 420, 38); s.Arrow = Ui.Label("a", body, "›", 60, Color.white, TextAlignmentOptions.CenterGeoAligned); s.Arrow.rectTransform.anchorMin = s.Arrow.rectTransform.anchorMax = s.Arrow.rectTransform.pivot = Vector2.one * 0.5f; s.Arrow.rectTransform.sizeDelta = new Vector2(60, 60); s.Arrow.gameObject.SetActive(false);
            s.Far = new float[Sheet.At.Length]; for (int i = 0; i < s.Far.Length; i++) { var d = Sheet.At[i] - s.P.At; s.Far[i] = new Vector2(d.x / s.P.R.x, d.y / s.P.R.y).magnitude; }
        }
        /// <summary>名字、去过几次、路费、缺什么，每次打开都按现在的重读。</summary>
        private void Read(Spot s)
        {
            s.Name = (fName?.GetValue(s.E) as TextMeshProUGUI)?.text; if (string.IsNullOrEmpty(s.Name)) s.Name = SceneInfoCollection.GetSceneInfo(s.E.SceneID)?.DisplayName ?? s.E.SceneID; s.Can = s.E.ConditionsSatisfied; s.Past = RaidLog.Past(s.E.SceneID).ToList(); s.Title.text = s.Name; s.Title.color = s.Can ? Color.white : Shut; var c = s.E.Cost; var lack = Lack(s.E);
            string fee = c.money > 0 ? Ui.L("路费 ", "Fee ") + c.money.ToString("N0") : "", been = s.Past.Count == 0 ? Ui.L("还没去过", "Not visited yet") : Ui.L($"去过 {s.Past.Count} 次", $"{s.Past.Count} raids"); s.Sub.text = (s.Can ? been + (fee != "" ? "   " + fee : "") : fee != "" ? fee : Ui.L("还没解锁", "Locked")) + (lack.Count > 0 ? "   <color=#FF8A72>" + Ui.L("缺 ", "Need ") + lack[0].name + "</color>" : ""); s.Sub.color = s.Can ? Ui.Text : new Color(0.8f, 0.88f, 0.9f); if (s.Open < 0) s.Open = s.Can ? 1 : 0;
        }
        private static readonly Color Shut = new Color(0.87f, 0.94f, 0.95f);
        private static List<(string name, int id, long have, long need)> Items(MapSelectionEntry e) => (e.Cost.items ?? new Duckov.Economy.Cost.ItemEntry[0]).Select(i => (ItemAssetsCollection.GetMetaData(i.id).DisplayName, i.id, (long)ItemUtilities.GetItemCount(i.id), i.amount)).ToList();
        private static List<(string name, int id, long have, long need)> Lack(MapSelectionEntry e) => Items(e).Where(i => i.have < i.need).ToList();

        // ---- 排版：整屏右边一栏；竖着的分屏格子里，图在上、介绍在下 ----
        private void Lay()
        {
            var full = ((RectTransform)transform).rect.size; if (full.x < 10 || full.y < 10 || (full - laid).sqrMagnitude < 1) return; laid = full; tall = full.x < full.y * 1.15f; float h = tall ? Mathf.Min(full.y * 0.58f, full.x * 0.5625f) : full.y; area = new Rect(0, 0, full.x, h); port.At(0, 0, full.x, h);
            topShade.sizeDelta = new Vector2(h * 0.24f, full.x + 40); topShade.pivot = new Vector2(0, 0.5f); topShade.localRotation = Quaternion.Euler(0, 0, -90); topShade.anchoredPosition = Vector2.zero; lowShade.sizeDelta = new Vector2(h * 0.15f, full.x + 40); lowShade.pivot = new Vector2(0, 0.5f); lowShade.localRotation = Quaternion.Euler(0, 0, 90); lowShade.anchoredPosition = Vector2.zero; float k = tall ? 0.8f : Mathf.Clamp(full.y / 1440, 0.86f, 1); titleBody.Relay(() => title.rectTransform.At(tall ? 170 : 196, tall ? 26 : 34, 900, 116)); title.fontSize = 84 * k; keysBody.Relay(() => keys.rectTransform.At(66, h - 70, 900, 44)); keys.gameObject.SetActive(!tall && !Coop.On);
            paneW = tall ? full.x : 640; pane.anchorMin = pane.anchorMax = pane.pivot = new Vector2(1, 1); paneBody.From(tall ? 0 : 90, tall ? -60 : 0); paneBody.Relay(() => { pane.anchoredPosition = tall ? new Vector2(0, -h) : Vector2.zero; pane.sizeDelta = tall ? new Vector2(full.x, full.y - h) : new Vector2(640, full.y); }); extra.anchorMin = extra.anchorMax = extra.pivot = new Vector2(0.5f, 0); extra.anchoredPosition = new Vector2(0, 30); extra.localScale = Vector3.one * k;  Fill();
        }
        private float Whole => Mathf.Max(Mathf.Min(area.height / 1440, area.width / 2560), area.width / SandArt.W);
        private void Camera(bool now)
        {
            float z = Whole, side = 0; var at = new Vector2(SandArt.W / 2, SandArt.H / 2); if (sel?.P != null) { z *= away ? 2.3f : tall ? 1.4f : 1.75f; at = sel.P.At + new Vector2(0, 24); side = tall ? 0 : paneW; }
            float w = area.width - side, hw = w / 2 / z, hh = area.height / 2 / z; at.x = Mathf.Clamp(at.x, Mathf.Min(hw, SandArt.W / 2), Mathf.Max(SandArt.W - hw, SandArt.W / 2)); at.y = Mathf.Clamp(at.y, Mathf.Min(hh, SandArt.H / 2), Mathf.Max(SandArt.H - hh, SandArt.H / 2)); at.x += side / 2 / z;     // 对准的是图露出来那一块的正中
            cx.To = at.x; cy.To = at.y; cz.To = z; if (now) { cx.Set(at.x); cy.Set(at.y); cz.Set(z); } if (laid.x > 0) Place();
        }
        private void Place()
        {
            float z = Mathf.Max(cz.X, 0.05f), x = area.width / 2 - cx.X * z, y = area.height / 2 - cy.X * z; float under = tall ? 0 : paneW * Mathf.Clamp01(spot.X); if (SandArt.W * z >= area.width) x = Mathf.Clamp(x, area.width - under - SandArt.W * z, 0); /* 介绍栏底下可以露空，靠右的地点才能整个让到左边 */ if (SandArt.H * z >= area.height) y = Mathf.Clamp(y, area.height - SandArt.H * z, 0); world.localScale = new Vector3(z, z, 1); world.anchoredPosition = new Vector2(x, -y); float k = Mathf.Pow(1 / z, 0.75f); Edge(x, y, z); Glide(x, y, z); foreach (var s in spots) if (s.P != null) { bool small = tall || s.Off; if (s.Sub.gameObject.activeSelf == small) s.Sub.gameObject.SetActive(!small); } 
        }

        /// <summary>推近以后跑到画面外的地点，牌子贴在画面边上，照样能点。</summary>
        private readonly List<Vector2> put = new List<Vector2>();
        private static float Half(Spot s) => s.Title.preferredWidth * 0.4f + 46;     // 贴边时半个名字加箭头有多宽
        private void Edge(float x, float y, float z)
        {
            put.Clear(); Vector2 At(Vector2 p) => new Vector2(x + p.x * z, y + p.y * z); var r = new Rect(16, 0, area.width - (tall ? 0 : paneW) - 32, area.height); float headX = title.rectTransform.anchoredPosition.x + title.preferredWidth + 20, headY = tall ? 150 : 170, top = headY + 34, low = area.height - (tall ? 40 : 140); bool near = sel != null && !away; var from = sel?.P != null ? At(sel.P.At) : r.center; from = new Vector2(Mathf.Clamp(from.x, r.xMin + 60, r.xMax - 60), Mathf.Clamp(from.y, top + 60, low - 60));
            foreach (var s in spots) if (s.P != null) { var p = At(s.P.Tag); float w = s.Title.preferredWidth / 2 * Mathf.Pow(z, 0.25f); s.Off = near && s != sel && (p.x - w < r.xMin || p.x + w > r.xMax || p.y < top + 60 || p.y > low + 20); if (!s.Off) put.Add(p); }
            foreach (var j in jobs) if (j.Pin != null) { bool see = !spots.Any(s => s.Off && s.E.SceneID == j.Scene); if (j.Pin.gameObject.activeSelf != see) j.Pin.gameObject.SetActive(see); } /* 地点不在画面里，它的悬赏牌也收起来 */
            // 从选中的地方朝它真正的方向望过去，望到哪条边就挂在哪条边；同一条边上照先后排，挤了才往两头让
            var up = new List<Spot>(); var down = new List<Spot>(); var west = new List<Spot>(); var east = new List<Spot>();
            foreach (var s in spots) if (s.P != null && s.Off)
            {
                var p = At(s.P.Tag); if (p.x > r.xMin && p.x < r.xMax) { s.Want = new Vector2(p.x, p.y < area.height / 2 ? top : low); (p.y < area.height / 2 ? up : down).Add(s); continue; } /* 只是上下出了画面：就在它正上方或正下方 */ var d = At(s.P.At) - from; float tx = d.x > 0.01f ? (r.xMax - from.x) / d.x : d.x < -0.01f ? (r.xMin - from.x) / d.x : 1e9f, ty = d.y > 0.01f ? (low - from.y) / d.y : d.y < -0.01f ? (top - from.y) / d.y : 1e9f; s.Want = from + d * Mathf.Min(tx, ty); (ty < tx ? d.y < 0 ? up : down : d.x < 0 ? west : east).Add(s);
            }
            Row(up, r, top); Row(down, r, low); float Free(List<Spot> l, bool left) => l.Any(s => left ? s.Want.x - Half(s) < r.xMin + 330 : s.Want.x + Half(s) > r.xMax - 330) ? 84 : 0;
            Column(west, r, top + Free(up, true), low - Free(down, true), true); Column(east, r, top + Free(up, false), low - Free(down, false), false);
        }
        private void Row(List<Spot> l, Rect r, float y)
        {
            l.Sort((a, b) => a.Want.x.CompareTo(b.Want.x)); float need = l.Sum(s => 2 * Half(s)), squeeze = Mathf.Min(1, r.width / Mathf.Max(1, need)), at = r.xMin; foreach (var s in l) { float h = Half(s) * squeeze; s.Want.x = Mathf.Max(s.Want.x, at + h); at = s.Want.x + h; } at = r.xMax; for (int i = l.Count - 1; i >= 0; i--) { float h = Half(l[i]) * squeeze; l[i].Want.x = Mathf.Min(l[i].Want.x, at - h); at = l[i].Want.x - h; } foreach (var s in l) { s.Want.y = y; s.Side = y < area.height / 2 ? 0 : 1; Clear(s); }
        }
        private void Column(List<Spot> l, Rect r, float a, float b, bool left)
        {
            l.Sort((p, q) => p.Want.y.CompareTo(q.Want.y)); float gap = l.Count > 1 ? Mathf.Min(78, (b - a) / (l.Count - 1)) : 0, at = a - gap; foreach (var s in l) { s.Want.y = Mathf.Max(s.Want.y, at + gap); at = s.Want.y; } at = b + gap; for (int i = l.Count - 1; i >= 0; i--) { l[i].Want.y = Mathf.Min(l[i].Want.y, at - gap); at = l[i].Want.y; } foreach (var s in l) { s.Want.x = left ? r.xMin + Half(s) : r.xMax - Half(s); s.Side = left ? 2 : 3; put.Add(s.Want); }
        }
        /// <summary>碰上地图里本来就露着的名字，往画面中间挪一点。</summary>
        private void Clear(Spot s) { for (int k = 0; k < 4 && put.Any(o => Mathf.Abs(s.Want.x - o.x) < Half(s) + 130 && Mathf.Abs(s.Want.y - o.y) < 74); k++) s.Want.y += s.Want.y > area.height / 2 ? -30 : 30; put.Add(s.Want); }
        /// <summary>牌子在「地点上」和「画面边上」之间滑，让位时也是滑过去，不跳。</summary>
        private void Glide(float x, float y, float z)
        {
            float dt = Runner.Delta, go = Calm.On ? 1 : 1 - Mathf.Exp(-dt * 11); foreach (var s in spots)
            {
                if (s.P == null) continue; var p = new Vector2(x + s.P.Tag.x * z, y + s.P.Tag.y * z); if (s.Off) s.Q = s.Stick <= 0 ? p : Vector2.Lerp(s.Q, s.Want, go); s.Stick = Calm.On ? s.Off ? 1 : 0 : Mathf.MoveTowards(s.Stick, s.Off ? 1 : 0, dt / 0.35f); if (s.Off && s.Stick <= 0) s.Stick = 0.001f;
                if (s.Arrow.gameObject.activeSelf != s.Off) s.Arrow.gameObject.SetActive(s.Off); if (s.Off) { var way = new Vector2(x + s.P.At.x * z, y + s.P.At.y * z) - s.Q; if (way.sqrMagnitude > 1) { way.Normalize(); s.Arrow.rectTransform.anchoredPosition = s.Side < 2 ? new Vector2(0, s.Side == 0 ? 68 : -24) : new Vector2((s.Side == 2 ? -1 : 1) * (s.Title.preferredWidth / 2 + 28), 22); s.Arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-way.y, way.x) * Mathf.Rad2Deg); s.Arrow.color = s.Title.color; } } /* 箭头指着它真正在的方向 */ float k = s.Stick * s.Stick * (3 - 2 * s.Stick); var at = Vector2.Lerp(p, s.Q, k); s.Tag.anchoredPosition = new Vector2((at.x - x) / z, -(at.y - y) / z); s.Tag.localScale = Vector3.one * Mathf.Lerp(Mathf.Pow(1 / z, 0.75f), 0.8f / z, k);
            }
        }

        // ---- 选中 ----
        private void Pick(Spot s, bool quiet = false)
        {
            if (away || s == sel) return; Clock(); sel = s; if (!quiet) UiSound.Play(s == null ? "close" : "press"); if (s != null) s.B.Bump(0.1f); Aim(); Fill(); Mood(); Camera(false); keys.text = Hints(); Spent("选中");
        }
        /// <summary>一次只亮一条路：选中的，没选时是指着的。</summary>
        private Spot lit, drawn; private void Aim()
        {
            var s = sel ?? over; if (s?.P == null) s = null; if (s == lit) return; lit = s; if (s == null || !SandArt.Routes.TryGetValue(s.Key, out var r)) { drawn = null; trail.Set(null, Color.white); ringBody.Hide(); return; } bool mine = jobs.Any(j => j.Taken && j.Scene == s.E.SceneID); var c = !s.Can ? new Color(0.66f, 0.73f, 0.74f, 0.9f) : mine ? Ui.Green : Color.white; trail.Set(r, c); ring.color = c; if (s == drawn) return; drawn = s; grow = 0; ringBody.Relay(() => Put(ring.rectTransform, trail.End, 44, 26)); ringBody.Shut();
        }
        private void Mood()
        {
            Aim(); foreach (var s in spots) { if (s.P == null) continue; bool me = s == (sel ?? over); s.Title.color = me || s.Can ? Color.white : Shut; var g = s.Tag.GetComponent<CanvasGroup>(); if (g == null) g = s.Tag.gameObject.AddComponent<CanvasGroup>(); s.Fade = me || sel == null ? 1 : 0.7f; s.B.Touch(me && sel == null ? 1.06f : 1); }
        }
        private static string Pad => Gamepad.current != null && Gamepad.current.lastUpdateTime > (Keyboard.current?.lastUpdateTime ?? 0) ? "p" : "k";
        private string Hints() { bool p = Pad == "p"; string K(string a, string b) => $"<b><color=#FFFFFF>{a}</color></b> {b}     "; return sel == null ? K(p ? Ui.L("左摇杆", "Left stick") : Ui.L("方向键", "Arrows"), Ui.L("选地方", "choose")) : K(p ? Ui.L("左摇杆", "Left stick") : Ui.L("方向键", "Arrows"), Ui.L("换地方", "move")) + (sel.Can ? K(p ? "A" : Ui.L("回车", "Enter"), Ui.L("出发", "go")) : "") + (jobs.Any(j => j.Scene == sel.E.SceneID) ? K(p ? "X" : "F", Ui.L("换悬赏", "bounty")) : "") + (tall ? "" : K(p ? "B" : "Esc", Ui.L("看全图", "whole map"))); }
        /// <summary>按方向找下一个：先看角度，再看远近。</summary>
        private void Turn(Vector2 d)
        {
            if (d.sqrMagnitude < 0.2f || spots.Count == 0) return; Vector2 At(Spot s) => s.P != null ? s.P.At : new Vector2(SandArt.W / 2 + (spots.IndexOf(s) - spots.Count / 2f) * 200, SandArt.H + 60); if (sel == null) { Pick(spots.Where(s => s.Can).OrderByDescending(s => s.Past.Count).FirstOrDefault() ?? spots[0]); return; }
            d.y = -d.y; d.Normalize(); var from = At(sel); var best = spots.Where(s => s != sel).Select(s => (s, v: At(s) - from)).Where(q => Vector2.Dot(q.v.normalized, d) > 0.35f).OrderBy(q => q.v.magnitude * (2.2f - 1.4f * Vector2.Dot(q.v.normalized, d))).Select(q => q.s).FirstOrDefault(); if (best != null) Pick(best); else sel.B.Bump(-0.06f);
        }
        private bool Mine => view != null && view.open && !rehearse && !away && !Coop.On && Deploy.State == "Off";
        private void OnEnable() { UIInputManager.OnNavigate += Nav; UIInputManager.OnConfirm += Yes; UIInputManager.OnCancelEarly += No; } private void OnDisable() { UIInputManager.OnNavigate -= Nav; UIInputManager.OnConfirm -= Yes; UIInputManager.OnCancelEarly -= No; }
        private void Nav(UIInputEventData e) { if (e.Used || !Mine || Arrow() != Vector2.zero) return; e.Use(); bool far = e.vector.sqrMagnitude > 0.25f; if (far && !pushed) Turn(e.vector); pushed = far; } private bool pushed; /* 推一下摇杆原版会报好几次，只算一次 */
        /// <summary>方向键、摇杆、十字键自己读：原版那几个界面动作单机时收不到它们。</summary>
        private static Vector2 Arrow() { var p = Gamepad.current; if (p != null) { var v = p.leftStick.ReadValue(); if (v.sqrMagnitude > 0.25f) return v; v = p.dpad.ReadValue(); if (v.sqrMagnitude > 0.25f) return v; } var k = Keyboard.current; return k == null ? Vector2.zero : new Vector2((k.rightArrowKey.isPressed ? 1 : 0) - (k.leftArrowKey.isPressed ? 1 : 0), (k.upArrowKey.isPressed ? 1 : 0) - (k.downArrowKey.isPressed ? 1 : 0)); }
        private bool held; private void Typed() { var d = Arrow(); if (d != Vector2.zero && !held) Turn(d); held = d != Vector2.zero; var k = Keyboard.current; if (k != null && sel != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) Go(); var p = Gamepad.current; if (p == null) return; if (p.buttonSouth.wasPressedThisFrame && sel != null) Go(); else if (p.buttonEast.wasPressedThisFrame && backed != Time.frameCount) { if (sel != null && !tall) Pick(null); else view.Close(); } } private int backed = -1;
        /// <summary>推近时按返回先退回全图，再按才关掉这一页。竖着的分屏格子没有全图，照原版直接关。</summary>
        private void No(UIInputEventData e) { if (e.Used || !Mine || sel == null || tall) return; Pick(null); backed = Time.frameCount; e.Use(); }
        private void Yes(UIInputEventData e) { if (e.Used || !Mine || sel == null) return; Go(); e.Use(); }

        /// <summary>出发：等于点原版那一格。能不能去、扣钱、确认都是它的事。</summary>
        private void Go()
        {
            if (sel == null || away || Time.unscaledTime < went + 0.3f) return; went = Time.unscaledTime; if (!sel.Can || !sel.E.Cost.Enough) { goBody.Bump(-0.12f); UiSound.Play("close"); return; } sel.E.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
        }
        /// <summary>出击画面盖上来时，这一页往地点里推，退回来再拉远。</summary>
        private float went = -9; public void Step(bool on) { away = on; if (on) { paneBody.Hide(); slotBody.Hide(); titleBody.Hide(); keysBody.Hide(); } else if (view.open) { titleBody.Show(); if (!tall && !Coop.On) keysBody.Show(); if (sel != null) { paneBody.Show(0.05f); slotBody.Show(0.05f, false); } } Camera(false); }
        /// <summary>交易行：从配装页回来，停在原来那个地方，不重演入场。</summary>
        private void Market_Back(MapSelectionEntry e) { skip = true; keep = e; } private void Market_Go(MapSelectionEntry e) { skip = true; keep = e; } private bool skip; private MapSelectionEntry keep;

        // ---- 右边一栏 ----
        private TextMeshProUGUI pName, pRec, pBest, pNote, goText, kitText; private RectTransform slot, foot, goBtn, kitBtn; private Image goFace; private Body goBody, bodyIn, slotBody; private readonly List<GameObject> rows = new List<GameObject>();
        private void BuildPane()
        {
            pane = Ui.Node("pane", transform); var face = Ui.Glass("face", pane, 0.8f, 0 + 4); face.rectTransform.Fill(); face.raycastTarget = true; var line = face.transform.Find("TL_line"); if (line != null) line.gameObject.SetActive(false); face.gameObject.AddComponent<Empty>(); paneBody = Body.Of(pane).From(90, 0).As(Feel.Pop); paneBody.Shut(); body = Ui.Node("body", pane).Fill(); bodyIn = Body.Of(body).From(28, 0).As(Feel.Quick);
            pName = Ui.Label("n", body, "", 66, Color.white, TextAlignmentOptions.Left); pName.fontStyle = FontStyles.Bold; pName.enableAutoSizing = true; pName.fontSizeMin = 36; pName.fontSizeMax = 66; pRec = Ui.Label("r", body, "", 30, Ui.Text, TextAlignmentOptions.Left); pBest = Ui.Label("b", body, "", 30, Ui.Dim, TextAlignmentOptions.Left); pNote = Ui.Label("x", body, "", 27, Ui.Text, TextAlignmentOptions.TopLeft); pNote.enableWordWrapping = true;
            slot = Ui.Node("slot", transform); slot.name = "Market_Slot_Map"; MapSkin.Side = slot; slotBody = Body.Of(slot).From(90, 0); slotBody.Shut(); slot.gameObject.SetActive(false); /* 交易行只在这一页的下一层找它 */ foot = Ui.Node("foot", body);
            goFace = Ui.Img("go", foot, Ui.Green).Rounded(20); goBtn = goFace.rectTransform; goText = Button(goFace, 42, Go, out goBody); var k = Ui.Img("kit", foot, new Color(0.6f, 0.76f, 0.78f, 0.17f)).Rounded(20); kitBtn = k.rectTransform; kitText = Button(k, 32, () => { if (Market.Kit(sel?.E)) return; }, out _);
        }
        private static TextMeshProUGUI Button(Image i, float size, UnityEngine.Events.UnityAction act, out Body b)
        { i.raycastTarget = true; var q = i.gameObject.AddComponent<Button>(); q.transition = Selectable.Transition.None; q.navigation = new Navigation { mode = Navigation.Mode.None }; q.onClick.AddListener(act); var lift = Ui.Img("lift", i.transform, new Color(1, 1, 1, 0.16f)).Rounded(20); lift.rectTransform.Fill(); var t = Ui.Label("t", i.transform, "", size, Color.white, TextAlignmentOptions.Center); t.fontStyle = FontStyles.Bold; t.enableAutoSizing = true; t.fontSizeMin = 20; t.fontSizeMax = size; t.rectTransform.Fill(14, 4, 14, 4); Press.On(q, lift, 1.02f, 0.95f); i.gameObject.AddComponent<Clicky>(); b = Body.Of(i); return t; }
        private void Fill()
        {
            if (sel == null) { if (shown) paneBody.Hide(); slot.gameObject.SetActive(false); return; } var s = sel; float L = 52, W = pane.sizeDelta.x - L * 2, H = pane.sizeDelta.y, y = tall ? 26 : 56; if (H < 50) return; foreach (var r in rows) if (r != null) { r.SetActive(false); Destroy(r); } rows.Clear(); float col = tall ? W - 536 - 36 : W; bool two = tall && col > 380; if (!two) col = W;
            pName.rectTransform.At(L - 2, y, col, 86); pName.text = s.Name; y += 90; var outs = s.Past.Where(r => !r.dead).ToList(); bool beacon = s.E.GetComponent<RequireBeaconUnlocked>() != null; pRec.text = !s.Can ? beacon ? Ui.L("信标没激活，还去不了", "Beacon not active yet") : Ui.L("还没解锁", "Locked for now") : s.Past.Count == 0 ? Ui.L("还没去过", "Not visited yet") : Ui.L($"去过 {s.Past.Count} 次，撤出 {outs.Count} 次", $"{s.Past.Count} raids, {outs.Count} extracted"); pRec.rectTransform.At(L, y, col, 42); y += 42; pBest.text = s.Can && outs.Count > 0 ? Ui.L("最多带出 ", "Best haul ") + "$ " + outs.Max(r => r.value).ToString("N0") : ""; pBest.rectTransform.At(L, y, col, 42); y += pBest.text != "" ? 50 : 8; pNote.text = !s.Can && beacon ? Ui.L("在局内找到这里的信标，激活后就能直接去", "Find and activate its beacon in a raid to travel here") : ""; if (pNote.text != "") { pNote.rectTransform.At(L, y, col, 76); y += 84; }
            var items = Items(s.E); if (s.E.Cost.money > 0 || items.Count > 0) { y += 10; if (s.E.Cost.money > 0) { Line(L, y, col, Ui.L("路费", "Fee"), "$ " + s.E.Cost.money.ToString("N0"), Duckov.Economy.EconomyManager.Money + Duckov.Economy.EconomyManager.Cash >= s.E.Cost.money ? Ui.Amber : Bad, null); y += 70; } foreach (var i in items) { Line(L, y, col, i.name, $"{i.have} / {i.need}", i.have >= i.need ? Ui.Green : Bad, ItemAssetsCollection.GetMetaData(i.id).icon); y += 70; } }
            float gap = Hard(), base_ = H - (tall ? 24 : 44) - gap, fh = 108; foot.At(L, base_ - fh, W, fh); bool kit = Market.Can && s.Can; kitBtn.gameObject.SetActive(kit); kitText.text = Ui.L("配装", "Loadout"); kitBtn.At(0, 0, 190, fh); goBtn.At(kit ? 206 : 0, 0, W - (kit ? 206 : 0), fh); bool ok = s.Can && s.E.Cost.Enough; goFace.color = ok ? Ui.Green : new Color(0.6f, 0.76f, 0.78f, 0.17f); goText.color = ok ? new Color(0.02f, 0.13f, 0.09f) : Ui.Text; goText.text = ok ? Ui.L("出 发", "GO") : !s.Can ? Ui.L("还去不了", "Not yet") : Lack(s.E).Count > 0 ? Ui.L("东西不够", "Missing items") : Ui.L("路费不够", "Not enough money");
            float end = base_ - fh - 24; foreach (var j in jobs.Where(j => j.Scene == s.E.SceneID)) { float jh = 96; if (y + jh > (two ? end : end - 40)) break; Job(j, L, y + 6, col, jh); y += jh + 12; } if (s.Past.Count > 0 && y + 108 <= end) { Raid(s.Past[s.Past.Count - 1], L, y + 6, col); y += 108; var top = s.Past.SelectMany(RaidLog.Finds).GroupBy(f => f.type).Select(g => (type: g.Key, value: g.Max(f => f.value))).OrderByDescending(f => f.value).Take(5).ToList(); if (top.Count > 0 && !two && end - y - 150 >= (s.Can ? 494 * 0.72f : 0)) { Finds(top.Select(f => f.type).ToList(), L, y + 14, col); y += 160; } }     // 上次怎么样、从这里带出来过什么；没去过就不占地方
            bool room = s.Can && (two || end - y >= 494 * 0.72f); slot.gameObject.SetActive(room); if (room) { float sh = two ? Mathf.Min(494, end - 20) : Mathf.Min(494, end - y - 22); slotBody.Relay(() => slot.At(laid.x - pane.sizeDelta.x + (two ? L + W - 536 : L), (tall ? laid.y - H : 0) + (two ? 26 : y + 22), 536, sh)); if (shown && !away) slotBody.Show(); }
            if (shown && !away) { if (!paneBody.Shown) paneBody.Show(); else if (filled != s) bodyIn.Replay(); } filled = s; foreach (var t in body.GetComponentsInChildren<TextMeshProUGUI>(true)) { var q = t.rectTransform; if (q.anchorMin != q.anchorMax || t == pName || t == pNote) continue; q.sizeDelta += new Vector2(0, 20); q.anchoredPosition += new Vector2(0, 10); } /* 字框上下多留一截：分屏会把小字抬大一号并改成放不下就省略，框太矮整句都会没 */ keys.text = Hints();
        }
        private Spot filled; private static readonly Color Bad = new Color(1, 0.54f, 0.45f);
        private void Line(float x, float y, float w, string a, string b, Color c, Sprite icon) { var r = Ui.Img("line", body, new Color(0.6f, 0.76f, 0.78f, 0.1f)).Rounded(14); r.rectTransform.At(x, y, w, 60); float ax = 20; if (icon != null) { var i = Ui.Img("i", r.transform, Color.white, icon); i.preserveAspect = true; i.rectTransform.At(12, 8, 44, 44); ax = 68; } var t = Ui.Label("a", r.transform, a, 28, Color.white, TextAlignmentOptions.Left); t.overflowMode = TextOverflowModes.Ellipsis; t.rectTransform.At(ax, 8, w - ax - 190, 44); var v = Ui.Label("b", r.transform, b, 30, c, TextAlignmentOptions.Right); v.fontStyle = FontStyles.Bold; v.rectTransform.At(w - 190, 8, 170, 44); rows.Add(r.gameObject); }
        private RectTransform Card(float x, float y, float w, float h, float a = 0.1f) { var r = Ui.Img("line", body, new Color(0.6f, 0.76f, 0.78f, a)).Rounded(16); r.rectTransform.At(x, y, w, h); rows.Add(r.gameObject); return r.rectTransform; }
        /// <summary>上次在这里的那一局。</summary>
        private void Raid(RaidLog.Record r, float x, float y, float w)
        {
            var c = Card(x, y, w, 96); var a = Ui.Label("a", c, r.dead ? Ui.L("上次阵亡", "Last raid: died") : Ui.L("上次撤离", "Last raid: got out"), 30, r.dead ? Bad : Color.white, TextAlignmentOptions.Left); a.fontStyle = FontStyles.Bold; a.rectTransform.At(22, 8, w - 240, 44); var t = System.TimeSpan.FromSeconds(r.seconds); var b = Ui.Label("b", c, Ui.L($"{(int)t.TotalMinutes} 分 {t.Seconds} 秒   击杀 {r.kills}", $"{(int)t.TotalMinutes}m {t.Seconds}s   {r.kills} kills"), 25, Ui.Dim, TextAlignmentOptions.Left); b.rectTransform.At(22, 50, w - 44, 38);
            var v = Ui.Label("c", c, (r.net < 0 ? "- $ " : "+ $ ") + Mathf.Abs(r.net).ToString("N0"), 31, r.net < 0 ? Bad : Ui.Green, TextAlignmentOptions.Right); v.fontStyle = FontStyles.Bold; v.rectTransform.At(w - 240, 8, 220, 44);
        }
        private void Finds(List<int> types, float x, float y, float w)
        {
            var cap = Ui.Label("cap", body, Ui.L("从这里带出来过", "Brought back from here"), 25, Ui.Dim, TextAlignmentOptions.Left); cap.rectTransform.At(x, y, w, 36); rows.Add(cap.gameObject); float size = (w - 4 * 12) / 5; size = Mathf.Min(size, 98);
            for (int i = 0; i < types.Count; i++) { var c = Card(x + i * (size + 12), y + 42, size, size, 0.12f); var tone = Ui.Img("t", c, Ui.Alpha(Ui.OfRarity(Ui.RarityOf(ItemAssetsCollection.GetPrefab(types[i]))), 0.6f), Ui.Down); tone.rectTransform.Fill(); var ic = Ui.Img("i", c, Color.white, ItemAssetsCollection.GetMetaData(types[i]).icon); ic.preserveAspect = true; ic.rectTransform.Fill(11, 11, 11, 11); }
        }
        /// <summary>「全局难度」是别的模组画在右下角的，它在就给它让出那一条，不在就不空。</summary>
        private float Hard() { if (tall) return 0; float up = 0; var k = new Vector3[4]; var me = (RectTransform)transform; foreach (Transform t in transform) { if (!t.gameObject.activeSelf || !(t is RectTransform r) || t == box || t == port || t == pane || t.name.StartsWith("TL_") || t.name == "ConfirmIndicator" || t.name == "ButtonContainer" || t.name == "MapName") continue; if (!t.GetComponentsInChildren<MonoBehaviour>(true).Any(m => m != null && m.GetType().Assembly.GetName().Name.Contains("Difficulty")) && !t.GetComponentsInChildren<TextMeshProUGUI>(true).Any(x => x.text.Contains("全局难度")) && !t.GetComponentsInChildren<Text>(true).Any(x => x.text.Contains("全局难度"))) continue; r.GetWorldCorners(k); up = Mathf.Max(up, me.InverseTransformPoint(k[1]).y - me.rect.yMin); t.SetAsLastSibling(); } return up > 10 && up < me.rect.height * 0.4f ? up - 20 : 0; }

        // ---- 悬赏：牌子插在地点上，侧栏里能接 ----
        private sealed class JobRow { public int Id; public string Scene, Name, Where, Icon; public int Pay; public bool Taken; public RectTransform Pin; public Image Face; public TextMeshProUGUI Text; }
        private List<JobRow> jobs = new List<JobRow>(); private string jobKey = "?"; private float nextJobs; private RectTransform oldSlot;
        private void Jobs()
        {
            if (Time.unscaledTime < nextJobs) return; nextJobs = Time.unscaledTime + 0.5f; if (Bounty.Old && oldSlot == null && !tall) { oldSlot = Ui.Node("bounty", transform); oldSlot.name = "Bounty_Slot_Map"; oldSlot.At(laid.x / 2 - 1736 * 0.36f, laid.y - 170 * 0.72f - 30, 1736, 170); oldSlot.localScale = Vector3.one * 0.72f; } /* 悬赏模组还没有新接口时，用它原来那条 */
            var now = Bounty.Today(); var key = string.Join("|", now.Select(j => j.Id + j.Name + j.Taken + j.Pay)); if (key == jobKey) return; bool same = now.Count == jobs.Count && now.Zip(jobs, (a, b) => a.Id == b.Id && a.Name == b.Name).All(q => q); jobKey = key; if (same) { for (int i = 0; i < now.Count; i++) jobs[i].Taken = now[i].Taken; } else { foreach (var j in jobs) if (j.Pin != null) Destroy(j.Pin.gameObject); jobs = now; var n = new Dictionary<string, int>(); foreach (var j in jobs) { var s = spots.FirstOrDefault(q => q.P != null && q.E.SceneID == j.Scene); if (s == null) continue; n.TryGetValue(j.Scene, out int i); n[j.Scene] = i + 1; Pin(j, s, i); } Place(); }
            foreach (var j in jobs) Tint(j); lit = null; Aim(); Fill();
        }
        private void Pin(JobRow j, Spot s, int i)
        {
            /* 只知道地方的名字，不知道在图上哪一点，所以不假装指着谁：排在这张图的名字上面 */ j.Pin = Ui.Node("job", s.B.transform); j.Pin.anchorMin = j.Pin.anchorMax = new Vector2(0.5f, 1); j.Pin.pivot = Vector2.one * 0.5f; j.Pin.sizeDelta = new Vector2(10, 10); int all = jobs.Count(q => q.Scene == j.Scene); j.Pin.anchoredPosition = new Vector2((i - (all - 1) / 2f) * 158, -24); j.Face = Ui.Img("f", j.Pin, Color.black).Rounded(14); j.Face.raycastTarget = true; var r = j.Face.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.pivot = new Vector2(0.5f, 0); r.anchoredPosition = new Vector2(0, 26); 
            j.Text = Ui.Label("t", r, "$ " + j.Pay.ToString("N0"), 30, Ui.Amber, TextAlignmentOptions.Center); j.Text.fontStyle = FontStyles.Bold; j.Text.rectTransform.Fill(); r.sizeDelta = new Vector2(j.Text.GetPreferredValues(j.Text.text).x + 32, 50); var b = j.Face.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => Pick(s)); Press.On(b, null, 1.05f, 0.95f); Body.Of(j.Face).From(0, 30, 0.8f).Replay(0.5f + i * 0.05f);
        }
        private static void Tint(JobRow j) { if (j.Face == null) return; j.Face.color = j.Taken ? Ui.Green : new Color(0.03f, 0.07f, 0.08f, 0.93f); j.Text.color = j.Taken ? new Color(0.02f, 0.13f, 0.09f) : Ui.Amber; }
        private void Job(JobRow j, float x, float y, float w, float h)
        {
            var r = Ui.Img("job", body, j.Taken ? new Color(0.12f, 0.88f, 0.56f, 0.2f) : new Color(0.6f, 0.76f, 0.78f, 0.1f)).Rounded(16); r.rectTransform.At(x, y, w, h); r.raycastTarget = true; var glow = Ui.Img("g", r.transform, new Color(1, 1, 1, 0.1f)).Rounded(16); glow.rectTransform.Fill(); var a = Ui.Label("a", r.transform, j.Name, 30, Color.white, TextAlignmentOptions.Left); a.fontStyle = FontStyles.Bold; a.overflowMode = TextOverflowModes.Ellipsis; a.rectTransform.At(22, 8, w - 220, 44); var b = Ui.Label("b", r.transform, j.Where, 25, Ui.Dim, TextAlignmentOptions.Left); b.overflowMode = TextOverflowModes.Ellipsis; b.rectTransform.At(22, 50, w - 180, 38); var c = Ui.Label("c", r.transform, "$ " + j.Pay.ToString("N0"), 31, Ui.Amber, TextAlignmentOptions.Right); c.fontStyle = FontStyles.Bold; c.rectTransform.At(w - 200, 8, 180, 44); var d = Ui.Label("d", r.transform, j.Taken ? Ui.L("已接", "Taken") : Ui.L("接下", "Take"), 25, j.Taken ? Ui.Green : Ui.Text, TextAlignmentOptions.Right); d.rectTransform.At(w - 160, 50, 140, 38);
            var q = r.gameObject.AddComponent<Button>(); q.transition = Selectable.Transition.None; q.navigation = new Navigation { mode = Navigation.Mode.None }; q.onClick.AddListener(() => Take(j)); Press.On(q, glow, 1.015f, 0.965f); r.gameObject.AddComponent<Clicky>(); rows.Add(r.gameObject);
        }
        private void Take(JobRow j) { Bounty.Take(j.Id); jobKey = "?"; nextJobs = 0; Jobs(); }

        // ---- 每帧 ----
        /// <summary>给测试看：各步最长花了多少毫秒。</summary>
        public static readonly Dictionary<string, float> Cost = new Dictionary<string, float>(); private static long since; private static void Clock() => since = System.Diagnostics.Stopwatch.GetTimestamp(); private static void Spent(string what) { float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000f / System.Diagnostics.Stopwatch.Frequency; if (!Cost.TryGetValue(what, out var o) || ms > o) Cost[what] = ms; }
        private void Update()
        {
            bool on = view.open || rehearse; if (on != shown) { Clock(); Turned(on); if (on) Spent("打开"); } if (!on) return; float dt = Runner.Delta; Lay(); Jobs();
            if (Mine) { Typed(); var kb = Keyboard.current; var pad = Gamepad.current; if (sel != null && (kb != null && kb.fKey.wasPressedThisFrame || pad != null && pad.buttonWest.wasPressedThisFrame)) { var l = jobs.Where(j => j.Scene == sel.E.SceneID).ToList(); if (l.Count > 0) { int i = l.FindIndex(j => j.Taken); if (i + 1 < l.Count) Take(l[i + 1]); else Take(l[i]); } } }
            cx.Step(dt); cy.Step(dt); cz.Step(dt); Place(); spot.To = sel?.P != null ? 1 : 0; spot.Step(dt); foreach (var s in spots) if (s.P != null) { var g = s.Tag.GetComponent<CanvasGroup>(); if (g != null) g.alpha = Mathf.MoveTowards(g.alpha, away ? 0 : s.Off ? 0.85f : s.Fade, dt * 6); }
            if (trail.Any && grow < 1) { grow = Calm.On ? 1 : Mathf.Min(1, grow + dt / 0.85f); if (grow >= 1) ringBody.Show(); } float e = 1 - Mathf.Pow(1 - grow, 2.4f); trail.Grow(e, 7 * Mathf.Pow(1 / Mathf.Max(0.05f, cz.X), 0.6f)); tick += dt; if (tick >= 1 / 30f) { Clock(); Weather(tick); Spent("雾"); tick = 0; }
        }
        private void Turned(bool on)
        {
            shown = on; if (!on) { paneBody.Hide(); slotBody.Hide(); titleBody.Hide(); keysBody.Hide(); if (!rehearse) UiSound.Play("close"); foreach (var s in spots) s.B.Shut(); return; }
            away = false; if (!rehearse) UiSound.Play("open"); Sync(); laid = Vector2.zero; Lay(); sel = null; over = null; lit = drawn = null; trail.Set(null, Color.white); ringBody.Shut(); jobKey = "?"; nextJobs = 0; title.text = Ui.L("去哪里", "Where to"); clear.Skin(SandArt.Map); fog.Skin(SandArt.Fog); mist1.Skin(SandArt.Mist); mist2.Skin(SandArt.Mist); born = Time.unscaledTime; bool fast = skip; skip = false; Jobs();
            var to = fast && keep != null ? spots.FirstOrDefault(s => s.E == keep) : tall ? spots.Where(s => s.Can).OrderByDescending(s => s.Past.Count).FirstOrDefault() : null; keep = null; if (to != null) Pick(to, true); else Fill(); Mood(); Camera(true); if (!fast && !Calm.On) { cz.X = cz.To * 1.12f; cz.V = 0; } /* 从近处拉开，看到全图 */ titleBody.Replay(fast ? 0 : 0.05f); keys.text = Hints(); if (!tall && !Coop.On) keysBody.Replay(0.3f); foreach (var j in jobs) if (j.Face != null) Body.Of(j.Face).Replay(0.5f); int n = 0; foreach (var s in spots.OrderBy(s => s.P != null ? s.P.At.x : 9999)) { if (fast) s.B.Show(); else s.B.Replay(0.14f + 0.035f * n++); } Weather(0.03f);
        }
        /// <summary>雾、薄云、压暗、水光、烟、信标。一秒三十次，动静都很小。</summary>
        private float clock; private void Weather(float dt)
        {
            if (!Calm.On) clock += dt; float t = clock; bool art = SandArt.Ready; if (art && clear.mainTexture != SandArt.Map) { clear.Skin(SandArt.Map); fog.Skin(SandArt.Fog); mist1.Skin(SandArt.Mist); mist2.Skin(SandArt.Mist); clear.Paint(); } clear.enabled = fog.enabled = mist1.enabled = mist2.enabled = art; float d = Mathf.Clamp01(spot.X) * (away ? 0.4f : 1); var me = sel?.P != null ? sel : null; if (me != null) last = me;
            foreach (var s in spots) if (s.P != null) { float to = s.Can ? 1 : 0; s.Open = Calm.On ? to : Mathf.MoveTowards(s.Open, to, Time.unscaledTime - born > 0.7f ? dt / 1.9f : 0); }     // 刚激活的地方，打开这页后雾才慢慢散开给玩家看
            for (int i = 0; i < Sheet.At.Length; i++)
            {
                var p = Sheet.At[i]; float o = 9, l = 9; foreach (var s in spots) { if (s.P == null) continue; float v = s.Open * s.Open * (3 - 2 * s.Open), q = s.Far[i]; o = Mathf.Min(o, q + (1 - v) * 4); l = Mathf.Min(l, q + v * 4); }
                float e = SandArt.Cloud(p.x / 1180 + t * 0.006f, p.y / 1180 + t * 0.002f) - 0.5f, f = Mathf.Clamp01((o - l + e * 0.95f + 0.2f) / 0.54f); f = f * f * (3 - 2 * f); if (last != null && !last.Can && d > 0.01f) { float n = Mathf.Clamp01((1.45f - last.Far[i] - e * 0.5f) / 0.8f); n = n * n * (3 - 2 * n) * d; f *= 1 - 0.68f * n; clear.Tone[i] = Color32.Lerp(new Color32(255, 255, 255, 255), new Color32(104, 158, 178, 255), n); cooled = true; } else if (cooled) clear.Tone[i] = new Color32(255, 255, 255, 255); /* 选中的地方散开大半，看得出大件，留一层灰蓝 */ fog.Tone[i] = new Color32(255, 255, 255, (byte)(f * 255)); float m = 0.03f + 0.3f * f; mist1.Tone[i] = new Color32(118, 158, 164, (byte)(m * 190)); mist2.Tone[i] = new Color32(134, 172, 176, (byte)(m * 130));
                float k = 0; if (last != null && d > 0.01f) { k = Mathf.Clamp01((last.Far[i] + e * 0.16f - 0.95f) / 0.75f); k = k * k * (3 - 2 * k) * d * 0.52f; } dim.Tone[i] = new Color32(1, 8, 11, (byte)(k * 255));
            }
            if (cooled) { clear.Paint(); cooled = last != null && !last.Can && d > 0.01f; } fog.Paint(); mist1.Slide(t * 0.0075f, t * 0.0016f); mist1.Paint(); mist2.Slide(-t * 0.0052f, t * 0.0024f); mist2.Paint(); dim.Paint();
            foreach (var (i, at, seed) in glints) { float a = Mathf.Sin(t * (0.7f + seed % 0.5f) + seed * 5); int v = Mathf.Clamp(Mathf.RoundToInt(at.y / SandArt.H * (Sheet.NY - 1)), 0, Sheet.NY - 1) * Sheet.NX + Mathf.Clamp(Mathf.RoundToInt(at.x / SandArt.W * (Sheet.NX - 1)), 0, Sheet.NX - 1); i.color = new Color(0.8f, 0.97f, 1, art ? Mathf.Max(0, a - 0.45f) * 0.6f * (1 - fog.Tone[v].a / 255f) : 0); } /* 雾盖着的水面不闪 */
            foreach (var s in spots) if (s.Beacon != null) { float a = s.Can ? 0.32f + 0.5f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 2.1f + s.P.At.x), 3) : 0; s.Beacon.color = new Color(0.25f, 1, 0.65f, a * 0.8f * Mathf.Clamp01(s.Open)); s.Core.color = new Color(0.72f, 1, 0.86f, a > 0 ? (0.45f + a * 0.6f) * Mathf.Clamp01(s.Open) : 0); }
            if (SandArt.Places.TryGetValue("base", out var b)) for (int i = 0; i < puffs.Count; i++) { float q = Mathf.Repeat(t * 0.11f + i * 0.25f, 1); Put(puffs[i].rectTransform, b.Beacon + new Vector2(q * 34 + 7 * Mathf.Sin(t * 0.7f + i * 2), -q * 120), 30 + q * 74, 26 + q * 62); puffs[i].color = new Color(0.72f, 0.78f, 0.78f, art ? 0.2f * Mathf.Sin(q * Mathf.PI) : 0); }
            if (t > nextBolt) { if (nextBolt > 0) boltAt = t; nextBolt = t + UnityEngine.Random.Range(5f, 13f); } float w = t - boltAt; bolt.color = new Color(0.72f, 0.5f, 1, art && !Calm.On && w < 0.5f ? 0.22f * (w < 0.07f ? w / 0.07f : w < 0.16f ? 0.35f : Mathf.Clamp01(1 - (w - 0.16f) / 0.34f)) : 0);
        }
        private float boltAt = -9; private Spot last; private bool cooled;
        private void OnDestroy() { if (MapSkin.Side == slot) MapSkin.Side = null; }

        // ---- 别的模组：只按名字找，没装就当没有 ----
        private static Type Find(string n) { foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { var t = a.GetType(n, false); if (t != null) return t; } return null; }
        private static class Bounty
        {
            private static bool looked; private static MethodInfo today, take; private static bool ahead; private static void Look() { if (looked) return; looked = true; var t = Find("Contracts.BountyLink"); today = t?.GetMethod("Today", Type.EmptyTypes); take = t?.GetMethod("Take", new[] { typeof(int) }); ahead = Find("Contracts.Ahead") != null; } public static bool Old { get { Look(); return today == null && ahead; } }
            public static List<JobRow> Today() { Look(); var l = new List<JobRow>(); if (today == null) return l; try { foreach (var r in (object[][])today.Invoke(null, null) ?? new object[0][]) l.Add(new JobRow { Id = (int)r[0], Scene = (string)r[1], Name = (string)r[2], Where = (string)r[3], Pay = (int)r[4], Icon = (string)r[5], Taken = (bool)r[6] }); } catch (Exception e) { today = null; Debug.LogError("[TacticalLootUI] 悬赏读不到: " + e); } return l; }
            public static void Take(int i) { try { take?.Invoke(null, new object[] { i }); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 接悬赏: " + e); } }
        }
        /// <summary>交易行的配装页。没装、或者它说现在不行，按钮就不出现。</summary>
        internal static class Market
        {
            private static bool looked; private static MethodInfo kit; private static PropertyInfo ready; private static float no = -99; public static bool Can { get { if (!looked) { looked = true; var t = Find("Market.MarketLink"); kit = t?.GetMethod("Kit", new[] { typeof(MapSelectionEntry) }); ready = t?.GetProperty("KitReady"); } return kit != null && (ready == null || (bool)ready.GetValue(null)) && Time.unscaledTime > no + 5; } }
            public static bool Kit(MapSelectionEntry e) { if (!Can) return false; try { if ((bool)kit.Invoke(null, new object[] { e })) return true; } catch (Exception x) { Debug.LogError("[TacticalLootUI] 配装: " + x); } no = Time.unscaledTime; return false; }
        }
    }
}
