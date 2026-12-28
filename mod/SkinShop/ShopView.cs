using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using Motion;
using SkinShop.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>皮肤商城。左边一把能转的大枪，右边三页：抽取、我的皮肤、碎片兑换。是游戏的一个 View：打开时停住角色，Esc 关闭。</summary>
    public sealed partial class ShopView : View
    {
        internal static ShopView Instance; private CanvasGroup group; private RectTransform root, fit, page, box, side; private Vector2 built; private Roll cash, tickets, shards; private Btn[] tabs; private int tab, gun, tint = 3; private bool fineTab = true; private Preview pic, seed; private TextMeshProUGUI name1, name2, today, toast; private TextMeshProUGUI head; private RectTransform panelBox; private bool rates; private CanvasGroup toastBox; private float toastUntil; private bool stale; private int picked, versus, who; private bool comparing; private RectTransform overlay;
        private static string L(string zh, string en) => Ui.L(zh, en); private static Odds O => Vault.O; private static State S => Vault.S;
        private static readonly string[] EnGrades = { "Sealed", "Marked", "Veteran", "Battered", "Relic" };

        internal static ShopView Create()
        {
            var shop = Duckov.Economy.UI.StockShopView.Instance; if (shop == null) return null; Ui.Borrow(shop.GetComponentsInChildren<TextMeshProUGUI>(true)); var go = new GameObject("SkinShopView", typeof(RectTransform)); go.SetActive(false); go.layer = shop.gameObject.layer; var r = (RectTransform)go.transform; r.SetParent(shop.transform.parent, false); r.Fill(); r.SetSiblingIndex(shop.transform.GetSiblingIndex()); var v = go.AddComponent<ShopView>(); v.root = r; Instance = v; go.SetActive(true); return v;
        }
        protected override void Awake() { group = gameObject.AddComponent<CanvasGroup>(); fit = Ui.Node("fit", transform); fit.anchorMin = fit.anchorMax = fit.pivot = new Vector2(0.5f, 0.5f); page = Ui.Node("page", fit).Fill(); clip = page.gameObject.AddComponent<RectMask2D>(); clip.enabled = false; UIInputManager.OnCancel += Cancel; /* 要排在 View 自己的前面，才拦得住 */ nav = page.gameObject.AddComponent<PadNav>(); page.gameObject.SetActive(false); group.alpha = 0; group.blocksRaycasts = false; base.Awake(); Vault.Changed += Stale; }
        protected override void OnDestroy() { UIInputManager.OnCancel -= Cancel; Vault.Changed -= Stale; if (Instance == this) Instance = null; base.OnDestroy(); }
        private void Stale() => stale = true;
        // ---------- 返回键和手柄 ----------
        private bool grand; private int calmGun; private Vector2 calmSize; private float calmAt; private PadNav nav; private int backAt = -1; private Action leave;
        private void Cancel(UIInputEventData e) { if (!open || ActiveView != this || e.Used) return; if (backAt == Time.frameCount || Back()) e.Use(); backAt = Time.frameCount; }
        /// <summary>退一步：过场里是跳过，结果页是返回，比较时是不比了。没什么可退的返回假，由游戏关掉界面。</summary>
        private bool Back() { if (SkinShop.Show.Now != null) { if (!SkinShop.Show.Now.Resting) SkinShop.Show.Now.Skip(); else leave?.Invoke(); return true; } if (rates) { rates = false; Refresh(); return true; } if (tab == 0 && !home && Grand) { home = true; blinkAt = 0; Refresh(); return true; } if (comparing) { comparing = false; Refresh(); return true; } return false; }
        private void Pad()
        {
            nav.enabled = SkinShop.Show.Now == null; var g = Mates.Pad; if (g == null) return; int by = g.rightShoulder.wasPressedThisFrame ? 1 : g.leftShoulder.wasPressedThisFrame ? -1 : 0; if (by != 0 && SkinShop.Show.Now == null) { if (Promo) Step(by); else Turn((tab + by + 3) % 3); Sound.Play("tick", 0.3f); } if (Mates.Split) return; /* 分屏时光标、返回键和摇杆归「本地多人」管 */ if (g.buttonEast.wasPressedThisFrame && backAt != Time.frameCount) { backAt = Time.frameCount; if (!Back()) { Close(); return; } } var stick = g.rightStick.ReadValue();
            if (SkinShop.Show.Now != null) { if (SkinShop.Show.Now.Resting && stick.magnitude > 0.2f) SkinShop.Show.Now.Drag(stick * (Time.unscaledDeltaTime * 700)); return; } if (pic != null) pic.Pad(stick, g.rightTrigger.ReadValue() - g.leftTrigger.ReadValue());
        }
        /// <summary>进基地以后趁空闲把第一次打开要用的东西备好：改装台和布景的贴图、声音、第一次才画的小图、要用到的中文字。一格只做一点。</summary>
        internal static async System.Threading.Tasks.Task Ahead()
        {
            try { float from = Time.unscaledTime; while (Time.unscaledTime < from + 2.5f || Ui.Font == null) { if (Time.unscaledTime > from + 60) return; await System.Threading.Tasks.Task.Yield(); } await Kit.Warm(); await Lag.Spread("提前备商城", Early()); Sound.Warm(); for (int i = 0; i < 20; i++) await System.Threading.Tasks.Task.Yield(); if (Instance != null && !Instance.open && Instance.pic == null) Instance.StartCoroutine(Instance.Rehearse()); } catch (Exception e) { Debug.LogWarning("[SkinShop] 提前备商城：" + e.Message); }
        }
        /// <summary>悄悄打开一遍：看不见，也点不到。第一次给大图分配显存、排版、出字都在这时做掉。半路真打开了就让给它。</summary>
        private System.Collections.IEnumerator Rehearse()
        {
            if (Room() is Vector2 size && size.x < 2) yield break; if (!Vault.Guns.Contains(gun)) gun = TodayGun; tint = Today; group.alpha = 0.004f; /* 不能是 0，那样一样都不画，着色器还是留到真打开时才编 */ group.blocksRaycasts = false; page.gameObject.SetActive(true); seed = Preview.Make(page, 1920, 1080); yield return null; if (open) yield break; Rebuild(Room()); float until = Time.unscaledTime + 1.6f; while (Time.unscaledTime < until || making != null) { if (open) yield break; TickPromo(); TickHome(); yield return null; } group.alpha = 0; page.gameObject.SetActive(false);
        }
        private static IEnumerable<int> Early()
        {
            _ = Fx.Arcs; yield return 0; _ = Fx.Dot; yield return 0; _ = Fall(true); _ = Fall(false); yield return 0; foreach (int r in new[] { 12, 14, 16, 20, 22 }) { _ = Ui.Round(r); yield return 0; } if (Ui.Font.atlasPopulationMode != AtlasPopulationMode.Dynamic) yield break;
            string all = "0123456789.,%×·：+-/ 皮肤商城抽取我的碎片兑换现金券概率和规则再次以内必出极品优一十张不清零平均配色成原封微痕久战斑驳残锋重复留好那件另折撤离功送磨损比同款新跳过空格已经有更旧使用中装备上返回看"; foreach (var l in Vault.Guns.Select(g => Lines.Of(g)).Where(l => l != null).Distinct()) all += l.Zh + l.En + string.Concat(l.Tones.Select(t => t.Zh + t.En)); foreach (char c in all.Distinct()) { Ui.Font.HasCharacter(c, true, true); yield return 0; }
        }
        internal static void Show() { if (Instance == null || !Vault.InBase) return; Instance.Open(); }
        protected override void OnOpen() { using var lag = Lag.Do("打开商城"); using (Lag.Do("打开商城·游戏那半")) base.OnOpen(); stale = true; home = true; tab = 0; if (pic == null) built = Vector2.zero; else pic.gameObject.SetActive(!Grand); page.gameObject.SetActive(true); group.alpha = 0; group.blocksRaycasts = true; picked = versus = 0; who = Mates.Opener; comparing = false; if (!Vault.Guns.Contains(gun)) gun = TodayGun; tint = Today; _ = Craft.Of(Kind.Id).Warm(Craft.Of(Kind.Id).Raw(gun)); Sound.Warm(); _ = Kit.Warm(); }
        protected override void OnClose() { base.OnClose(); group.alpha = 0; group.blocksRaycasts = false; if (SkinShop.Show.Now != null) Destroy(SkinShop.Show.Now.gameObject); Booth.Drop(); calmGun = 0; rates = false; page.gameObject.SetActive(false); /* 页面留着，下次打开是现成的；离开基地跟着界面一起拆 */ Vault.Flush(); }

        private void Update()
        {
            if (!open) return; using var lag = Lag.Do("商城这一格"); group.alpha = Mathf.MoveTowards(group.alpha, 1, Time.unscaledDeltaTime * 7); var size = Room(); if (size != built && SkinShop.Show.Now == null) { if (seed == null) seed = pic; if (seed == null) using (Lag.Do("搭大图")) seed = Preview.Make(page, 1920, 1080); else using (Lag.Do("搭商城页")) Rebuild(size); if (built == Vector2.zero) return; } if (toastBox != null) toastBox.alpha = Mathf.Clamp01((toastUntil - Time.unscaledTime) * 4);
            if (Grand != grand && SkinShop.Show.Now == null) { grand = Grand; stale = true; } /* 刚进基地就打开时首页的图还没备好，备好了要自己换过去 */ if (stale || Promo && poster == null) { stale = false; Refresh(); } TickPromo(); TickHome(); Pad(); if (SkinShop.Show.Now != null || gun != calmGun || built != calmSize) { calmGun = gun; calmSize = built; calmAt = Time.unscaledTime + 0.6f; } else if (Time.unscaledTime > calmAt) { calmAt = float.PositiveInfinity; if (!Config.Now.SkipShow && !Booth.Ahead(built, gun)) calmAt = 0; }      // 停下来看的时候，把过场的场地先搭好
        }
        /// <summary>现在这把枪的款。</summary>
        private Line Kind => Lines.Of(gun) ?? Lines.Get(Lines.Storm);
        private static readonly int[] stormOrder = { 3, 4, 0, 5, 2, 1, 6 }; /// <summary>配色在页面上的顺序。</summary>
        private int[] Cycle => Kind.Id == Lines.Storm ? stormOrder : Enumerable.Range(0, Kind.Tones.Length).ToArray();
        /// <summary>今天主推的配色和枪，按日期轮换，只影响打开时先看到哪把，不改概率。</summary>
        private int Today => Cycle[DateTime.Now.DayOfYear % Cycle.Length]; private static int TodayGun => Vault.Guns.Length == 0 ? 0 : Vault.Guns[DateTime.Now.DayOfYear / 7 % Vault.Guns.Length];
        private void Say(string text, bool good = false) { toast.text = text; toast.color = good ? Ui.Green : Ui.Text; toastUntil = Time.unscaledTime + 2.4f; }

        // ---------- 骨架 ----------
        /// <summary>分屏时「本地多人」会把不认识的整页缩小一半塞进格子，字就看不清了。这里按同样的倍数放回来，再按格子的真实大小排。返回格子有多大。</summary>
        private Vector2 Room() { float s = Mathf.Max(0.05f, root.localScale.x); var size = root.rect.size * s; if (fit.sizeDelta != size || Mathf.Abs(fit.localScale.x * s - 1) > 0.001f) { fit.sizeDelta = size; fit.localScale = Vector3.one / s; } return size; }
        private RectMask2D clip; /// <summary>竖的格子：枪在上、面板在下。cell 是分屏里的格子，不能画到外面去。</summary>
        private bool tall, cell; private float W, H, SideW;
        private void Rebuild(Vector2 size)
        {
            built = size; foreach (Transform c in page) if (c != seed.transform) Destroy(c.gameObject); tall = size.y > size.x; cell = size.x < 1700; clip.enabled = cell; W = Mathf.Min(size.x - 56, 2300); H = Mathf.Min(size.y - 48, tall ? 2000 : 1300); SideW = tall ? W : Mathf.Clamp(W * 0.32f, cell ? 560 : 500, 660); float sideH = tall ? Mathf.Min(840, H * 0.605f) : H - 84, picH = tall ? H - sideH - 20 : H; float x = (size.x - W) / 2, y = (size.y - H) / 2;
            var veil = Ui.Img("veil", page, new Color(0, 0, 0, 1)); veil.raycastTarget = true; if (cell) veil.rectTransform.Fill(); else veil.rectTransform.Fill(-60, -60, -60, -60); box = Ui.Node("box", page).At(x, y, W, H);
            pic = seed; seed = null; float picTop = y + picH + 10; if (tall) pic.Rect.At(0, 0, size.x, picTop); else pic.Rect.Fill(); veil.transform.SetAsFirstSibling(); pic.GetComponent<RawImage>().uvRect = Fit(tall ? size.x / picTop : size.x / size.y, 16f / 9); pic.Side = tall ? 0 : (SideW + 24) / size.x * (cell ? 0.38f : 0.42f); pic.Back = tall ? 1.05f : cell ? 1.62f : 1; float pw = tall ? W : W - SideW - 24, big = cell ? 48 : 66;
            head = Ui.Label("title", box, L("皮肤商城", "Skin Shop"), 46, Color.white, TextAlignmentOptions.Left, true); head.rectTransform.At(4, 0, 260, 64); var close = Ui.Button("close", box, "×", 38, Close); close.Rect.At(W - 60, 4, 60, 56);
            Roll Purse(string l, float right, float w) { var b = Ui.Img("purse", box, new Color(0.03f, 0.045f, 0.055f, 0.78f), 12); b.rectTransform.At(W - right - w, 4, w, 56); Ui.Label("l", b.transform, l, 20, Ui.Alpha(Ui.Text, 0.85f)).rectTransform.Fill(18, 0, 0, 0); var v = Ui.Label("v", b.transform, "", 27, Color.white, TextAlignmentOptions.Right, true); v.rectTransform.Fill(60, 0, 18, 0); return Roll.On(v); }
            cash = Purse(L("现金", "Cash"), 74, 250); tickets = Purse(L("抽取券", "Tickets"), 338, 176); shards = Purse(L("碎片", "Shards"), 528, 176);
            name1 = Ui.Label("n1", box, "", big, Color.white, TextAlignmentOptions.BottomLeft, true); name1.rectTransform.At(26, picH - 180, pw - 60, 90); name2 = Ui.Label("n2", box, "", 25, Ui.Dim, TextAlignmentOptions.TopLeft); name2.rectTransform.At(30, picH - 72, pw - 60, 40);
            today = Ui.Label("today", box, "", 26, Ui.Amber, TextAlignmentOptions.BottomLeft, true); today.rectTransform.At(30, picH - (cell ? 196 : 218), pw - 60, 40);
            var panel = Ui.Glass("side", box, 22); panelBox = panel.rectTransform; DropPromo(); DropHome(); blink = null; panel.rectTransform.At(W - SideW, H - sideH, SideW, sideH); string[] names = { L("抽取", "Draw"), L("我的皮肤", "Collection"), L("碎片兑换", "Exchange") }; tabs = new Btn[3]; float tw = (SideW - 40 - 16) / 3; for (int i = 0; i < 3; i++) { int k = i; tabs[i] = Ui.Button("tab" + i, panel.transform, names[i], 25, () => Turn(k)); tabs[i].Rect.At(20 + i * (tw + 8), 20, tw, 54); } side = Ui.Node("body", panel.transform).At(20, 92, SideW - 40, sideH - 112);
            var tip = Ui.Glass("toast", box, 14); tip.raycastTarget = false; toastBox = tip.gameObject.AddComponent<CanvasGroup>(); toastBox.blocksRaycasts = false; toastBox.alpha = 0; tip.rectTransform.At((pw - 560) / 2, 100, 560, 60); toast = Ui.Label("t", tip.transform, "", 24, Ui.Text, TextAlignmentOptions.Center, true); toast.rectTransform.Fill(16, 0, 16, 0); toastUntil = 0; Turn(tab);
        }
        private static Rect Fit(float want, float have) => want > have ? new Rect(0, (1 - have / want) / 2, 1, have / want) : new Rect((1 - want / have) / 2, 0, want / have, 1);
        private void Turn(int to) { if (to != tab) { rates = false; scrolled = 0; picked = versus = 0; comparing = false; } tab = to; for (int i = 0; i < 3; i++) tabs[i].Select(i == to); Refresh(); }
        private void Refresh()
        {
            using var lag = Lag.Do("刷新商城");             if (side == null || S == null) { if (toast != null && Vault.Error != null) Say(L("皮肤记录读不出来，先不开放，原来的记录没有动", "Records can't be read. Nothing was changed")); return; } cash.Set(Vault.Funds); tickets.Set(S.tickets); shards.Set(S.shards); foreach (Transform c in side) Destroy(c.gameObject); bool front = AtHome, on = Promo; if (!on) DropPromo(); SyncHome(front); if (SkinShop.Show.Now == null) pic.gameObject.SetActive(!front); head.gameObject.SetActive(!on); panelBox.gameObject.SetActive(!front && (!on || rates)); name1.gameObject.SetActive(!on && !front); name2.gameObject.SetActive(!on && !front); today.gameObject.SetActive(!on && !front); pic.Scenic(on); if (on) SyncPromo(); if (front) return; if (on && !rates) { } else if (tab == 0) BuildDraw(); else if (tab == 1) BuildMine(); else BuildBuy(); Paint();
        }
        private float scrolled;
        /// <summary>一块放内容的地方。放得下就是普通的一块，放不下就能上下滚，右边有一根细条。重画时停在原来的位置。</summary>
        private RectTransform Area(float y, float room, float need)
        {
            float w = side.rect.width; if (need <= room + 1) return Ui.Node("area", side).At(0, y, w, room); var area = Ui.Node("area", side).At(0, y, w, room); area.gameObject.AddComponent<RectMask2D>(); area.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0); var list = Ui.Node("list", area).At(0, 0, w - 16, need); var sr = area.gameObject.AddComponent<ScrollRect>(); sr.content = list; sr.viewport = area; sr.horizontal = false; sr.scrollSensitivity = 40; sr.movementType = ScrollRect.MovementType.Clamped; list.anchoredPosition = new Vector2(0, Mathf.Clamp(scrolled, 0, need - room));
            float bar = Mathf.Max(40, room * room / need); var thumb = Ui.Img("thumb", area, new Color(1, 1, 1, 0.28f), 3); thumb.rectTransform.At(w - 6, 0, 6, bar); void Move() { float at = Mathf.Clamp(list.anchoredPosition.y, 0, need - room); scrolled = at; thumb.rectTransform.anchoredPosition = new Vector2(w - 6, -at / (need - room) * (room - bar)); } Move(); sr.onValueChanged.AddListener(_ => Move()); return list;
        }
        /// <summary>左边的大图和名字。</summary>
        private void Paint()
        {
            if (pic == null) return; today.text = tab == 0 && tint == Today && gun == TodayGun ? L("今日主推", "Today's pick") : ""; if (tab == 1 && S.Find(picked) is Skin k && k.gun == gun) { var a = Vault.LookOf(k); if (comparing && S.Find(versus) is Skin v) { pic.Set(gun, a, Vault.LookOf(v)); name1.text = ""; name2.text = L("上：", "Top: ") + Tag(k) + "      " + L("下：", "Bottom: ") + Tag(v); return; } pic.Set(gun, a); Name(a); return; }
            if (tab == 1) { pic.Set(gun, (Look)null); name1.text = L("原版", "Original"); name1.color = Color.white; name2.text = Vault.GunName(gun); return; } var l = new Look { Line = Kind.Id, Template = tint, Fine = tab != 2 || fineTab, Wear = 0.01f, Seed = 7, Clear = true }; pic.Set(gun, l); Name(l);
        }
        private static string Tag(Skin k) => Look(k).P.Zh is string z ? L(z, Look(k).P.En) + " " + Look(k).QualityName + "  " + L("磨损 ", "Wear ") + Mathf.RoundToInt((float)k.wear * 100) : ""; private static Look Look(Skin k) => Vault.LookOf(k);
        private void Name(Look l) { name1.text = L(l.P.Zh, l.P.En); name1.color = Color.Lerp(Style.Of(l).Glow, Color.white, 0.6f); name2.text = l.LineName + "  ·  " + Vault.GunName(gun) + "  ·  " + l.QualityName + (tab == 1 ? "  ·  " + l.GradeName + " " + Mathf.RoundToInt(l.Wear * 100) : ""); name2.fontSize = 25; name2.Snug(); }
        private float GunRow(float y) { var all = Vault.Guns; if (all.Length < 2) return y; int per = all.Length <= 4 ? all.Length : side.rect.width > 900 ? 6 : 3, rows = (all.Length + per - 1) / per; float w = (side.rect.width - 8 * (per - 1)) / per; for (int i = 0; i < all.Length; i++) { int g = all[i]; var b = Ui.Button("gun", side, Vault.GunName(g), w < 135 ? 20 : 23, () => { bool other = Lines.Of(g)?.Id != Kind.Id; gun = g; if (other) tint = Today; scrolled = 0; picked = versus = 0; comparing = false; Refresh(); }); b.Rect.At(i % per * (w + 8), y + i / per * 58, w, 50); b.Select(g == gun); } return y + rows * 58 + 6; }

        internal static Color Hue(Line kind, int i) { var c = Style.Of(kind.Id, i).Glow; float m = Mathf.Max(0.01f, c.maxColorComponent); return new Color(Mathf.Pow(c.r / m, 1.6f), Mathf.Pow(c.g / m, 1.6f), Mathf.Pow(c.b / m, 1.6f)); }
        private static readonly Sprite[] falls = new Sprite[2]; /// <summary>从一边慢慢淡到没有的压暗：side 从左往右，否则从下往上。</summary>
        internal static Sprite Fall(bool side) { int k = side ? 1 : 0; if (falls[k] != null) return falls[k]; var t = new Texture2D(side ? 128 : 1, side ? 1 : 128, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; for (int i = 0; i < 128; i++) { float a = 1 - i / 127f; a = a * a * (3 - 2 * a); t.SetPixel(side ? i : 0, side ? 0 : i, new Color(1, 1, 1, a)); } t.Apply(); var s = Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.one * 0.5f); s.hideFlags = HideFlags.HideAndDontSave; return falls[k] = s; }

        // ---------- 抽取 ----------
        private void BuildDraw()
        {
            float w = side.rect.width, h = side.rect.height, top = rates ? 0 : GunRow(0), y = 0, room = h - top - (rates ? 0 : 104); var kind = Kind; int many = kind.Tones.Length, cols = w > 900 ? Mathf.Min(4, many) : 2, rows = (many + cols - 1) / cols; string P(double v) => v >= 0.0995 ? (v * 100).ToString("0.#") + "%" : (v * 100).ToString("0.0#") + "%";
            // 单人整屏时照高度伸缩；放不下（分屏）就用正常大小，能滚
            float bare = 402 + rows * 62, gaps = rows * 8, fits = (room - gaps) / bare, roomy = fits < 0.95f ? 1 : Mathf.Min(fits, 1.12f); float Z(float v) => v * roomy; float F(float v) => Mathf.Max(20, v * roomy); var into = Area(top, room, bare * roomy + gaps); w = into.rect.width; TextMeshProUGUI T(string s, float x, float up, float ww, float hh, float size, Color c, TextAlignmentOptions a = TextAlignmentOptions.Left, bool b = false) { var t = Ui.Label("t", into, s, size, c, a, b); t.rectTransform.At(x, up, ww, hh); return t; }
            int left = Gacha.Left(S, O);
            var card = Ui.Img("pity", into, Ui.Field, 14); card.rectTransform.At(0, y, w, Z(132)); T(L("极品", "Exquisite"), 20, y + Z(12), 240, Z(46), Z(32), Color.white, TextAlignmentOptions.Left, true); T(P(O.Fine), w - 200, y + Z(12), 180, Z(46), Z(36), Ui.Amber, TextAlignmentOptions.Right, true); T(L($"再抽 {left} 次以内必出，换枪不清零。平均 {O.Average:0.0} 抽", $"Guaranteed in {left}, any gun. Avg {O.Average:0.0}"), 20, y + Z(58), w - 40, Z(34), F(23), Ui.Alpha(Ui.Text, 0.8f)).Snug();
            var bar = Ui.Img("bar", into, new Color(1, 1, 1, 0.07f), 5); bar.rectTransform.At(20, y + Z(104), w - 40, 10); float full = O.Pity <= 1 ? 1 : Mathf.Clamp01((O.Pity - left) / (O.Pity - 1f)); if (full > 0) { var f = Ui.Img("f", bar.transform, Ui.Amber, 5); f.rectTransform.At(0, 0, Mathf.Max(10, (w - 40) * full), 10); } y += Z(150);
            T(L("配色", "Colour") + "  ·  " + L(kind.Zh, kind.En), 2, y, w, Z(36), F(24), Ui.Alpha(Ui.Text, 0.75f)); y += Z(42); float cw = (w - 8 * (cols - 1)) / cols, ch = Z(62); for (int i = 0; i < many; i++) { int c = Cycle[i]; bool wide = i == many - 1; float bw = wide ? w - i % cols * (cw + 8) : cw; var b = Ui.Button("c" + c, into, "", 22, () => { tint = c; Paint(); foreach (Transform t in into) if (t.name.StartsWith("SS_c") && t.TryGetComponent<Btn>(out var q)) q.Select(t.name == "SS_c" + c); }, 12); b.Rect.At(i % cols * (cw + 8), y + i / cols * (ch + 8), bw, ch); b.Select(c == tint); var dot = Ui.Img("dot", b.transform, Style.Of(kind.Id, c).Shard[0], 12); dot.rectTransform.At(16, (ch - 24) / 2, 24, 24); var called = Ui.Label("n", b.transform, L(kind.Tones[c].Zh, kind.Tones[c].En), F(24), Ui.Text); called.rectTransform.At(50, 0, bw - 122, ch); called.Snug(); Ui.Label("p", b.transform, P(O.Chance(kind, c)), F(22), Ui.Alpha(Ui.Text, 0.8f), TextAlignmentOptions.Right).rectTransform.At(bw - 84, 0, 72, ch); }
            y += rows * (ch + 8) + Z(10); T(L("成色", "Condition"), 2, y, w, Z(36), F(24), Ui.Alpha(Ui.Text, 0.75f)); y += Z(44); float gw = w / 5, gx = 0; for (int g = 0; g < 5; g++) { float seg = (w - 16) * (float)O.GradeChance(g); if (seg > 1) { var q = Ui.Img("g", into, Color.Lerp(new Color(0.85f, 0.95f, 1), new Color(0.42f, 0.33f, 0.27f), g / 4f), 4); q.rectTransform.At(gx, y, Mathf.Max(8, seg), 10); gx += seg + 4; } T(L(Odds.GradeNames[g], EnGrades[g]), g * gw, y + Z(18), gw, Z(32), F(22), Ui.Text, TextAlignmentOptions.Center); T(P(O.GradeChance(g)), g * gw, y + Z(48), gw, Z(32), F(21), Ui.Alpha(Ui.Text, 0.75f), TextAlignmentOptions.Center); } y += Z(92);
            T(L($"重复的留成色好的那件，另一件折成碎片。撤离成功一次送 {O.PerExtract} 张券。", $"Duplicates keep the better one; the other becomes shards. +{O.PerExtract} ticket per extraction."), 2, y, w, Z(64), F(20), Ui.Alpha(Ui.Text, 0.7f)).enableWordWrapping = true; w = side.rect.width;
            if (!rates) { Buy(side, 1, 0, h - 92, w * 0.42f, false); Buy(side, 10, w * 0.42f + 12, h - 92, w * 0.58f - 12, true); }
        }
        private Btn Buy(Transform on, int n, float x, float y, float ww, bool main)
        {
            long cost = Vault.PriceOf(n); int use = Mathf.Min(n, S.tickets); string how = cost == 0 ? L($"{use} 张券", $"{use} ticket{(use > 1 ? "s" : "")}") : use > 0 ? L($"{use} 张券 + {cost:N0}", $"{use} tickets + {cost:N0}") : cost.ToString("N0"); bool can = cost <= Vault.Funds; var b = Ui.Button("draw" + n, on, "", 26, () => Draw(n), 16); b.Rect.At(x, y, ww, 92); if (main) b.Primary(can); else b.Enable(can); var ink = main && can ? Ui.Ink : can ? Ui.Text : Ui.Dim; Ui.Label("a", b.transform, n == 1 ? L("抽一次", "Draw 1") : L("抽十次", "Draw 10"), 30, ink, TextAlignmentOptions.Center, true).rectTransform.At(0, 12, ww, 40); Ui.Label("b", b.transform, how, 21, main && can ? ink : Ui.Alpha(ink, 0.8f), TextAlignmentOptions.Center).rectTransform.At(0, 50, ww, 30); return b;
        }
        private void Draw(int n)
        {
            if (SkinShop.Show.Now != null) return; int g = gun; List<Pull> got; string why; using (Lag.Do("抽取")) got = Vault.Draw(g, n, out why); if (got == null) { Say(why); return; } using (Lag.Do("付款声")) Sound.Play("pay", 0.6f); Play(g, got);
        }
        private void Play(int g, List<Pull> got)
        {
            var prizes = got.Select(p => new Show.Prize { Gun = g, Look = Vault.LookOf(p.skin), GunName = Vault.GunName(g), Note = !p.dupe ? L("新皮肤", "New") : p.better ? L($"比原来那件新，旧的折成 {p.shards} 碎片", $"Better than yours. Old one: +{p.shards} shards") : L($"已经有更新的，折成 {p.shards} 碎片", $"You own a better one: +{p.shards} shards") }).ToList(); if (pic != null) pic.gameObject.SetActive(false); Show show; using (Lag.Do("开过场")) show = SkinShop.Show.Play(fit, prizes, s => Ended(s, g, got)); if (Config.Now.SkipShow) for (int i = 0; i < 3; i++) show.Skip();
        }
        private void Ended(Show s, int g, List<Pull> got)
        {
            var r = (RectTransform)s.transform; float w = r.rect.width, h = r.rect.height; if (got.Count > 1) { Overview(s, g, got); return; } var k = got[0].skin; bool mine = S.Find(k.id) != null && !(got[0].dupe && !got[0].better); float x = (w - 760) / 2; var bar = Ui.Node("bar", r).At(x, h - 112, 760, 68); var body = Body.Of(bar).From(0, -60); body.Shut(); body.Show(); Btn B(string t, float bx, float bw, Action a) { var b = Ui.Button("b", bar, t, 26, a, 14); b.Rect.At(bx, 0, bw, 68); return b; }
            var wear = B(mine ? L("装备上", "Equip") : L("看看我的", "See mine"), 0, 240, () => { if (mine) { Vault.Wear(g, k.id, who); Say(L("装备好了", "Equipped"), true); } Finish(s, mine ? 0 : 1); }); long cost = Vault.PriceOf(1); var again = B(cost == 0 ? L("再抽一次 · 用券", "Again · ticket") : L($"再抽一次 · {cost:N0}", $"Again · {cost:N0}"), 256, 300, () => { Finish(s, 0); Draw(1); }); again.Primary(cost <= Vault.Funds); B(L("返回", "Back"), 572, 188, () => Finish(s, 0)); leave = () => Finish(s, 0); s.gameObject.AddComponent<PadNav>().Begin(wear); Drag(r);
        }
        private void Drag(RectTransform r) { var pad = Ui.Img("drag", r, new Color(0, 0, 0, 0)); pad.rectTransform.Fill(0, 100, 0, 330); pad.raycastTarget = true; pad.gameObject.AddComponent<Dragger>(); }
        private void Finish(Show s, int to) { if (s != null) { s.gameObject.SetActive(false); Destroy(s.gameObject); SkinShop.Show.Now = null; } home = false; if (pic != null) { pic.gameObject.SetActive(true); pic.Show(true); } Turn(to); }
        /// <summary>十连的总览：十张卡依次落下，极品先大后小砸进来。</summary>
        private void Overview(Show s, int g, List<Pull> got)
        {
            var r = (RectTransform)s.transform; float w = r.rect.width, h = r.rect.height, cw = Mathf.Min(330, (w - 160) / 5 - 16), ch = cw * 0.86f, x0 = (w - (cw + 16) * 5 + 16) / 2, y0 = (h - ch * 2 - 16) / 2 - 40; s.Quiet(); var veil = Ui.Img("veil", r, new Color(0.01f, 0.014f, 0.018f, 0.86f)); veil.rectTransform.Fill(); veil.raycastTarget = true; overlay = veil.rectTransform; int fine = got.Count(p => p.skin.fine), sh = got.Sum(p => p.shards); Ui.Label("t", r, fine > 0 ? L($"{fine} 件极品", $"{fine} Exquisite") : L("十连结果", "Ten draws"), 44, Color.white, TextAlignmentOptions.Center, true).rectTransform.At(0, y0 - 100, w, 60); if (sh > 0) Ui.Label("s", r, L($"重复的折成了 {sh} 碎片", $"+{sh} shards from duplicates"), 24, Ui.Dim, TextAlignmentOptions.Center).rectTransform.At(0, y0 - 44, w, 34);
            for (int i = 0; i < got.Count; i++) { var p = got[i]; var c = Card(r, g, p.skin, cw, ch, p.dupe ? $"+{p.shards}" : L("新", "New"), null); c.At(x0 + i % 5 * (cw + 16), y0 + i / 5 * (ch + 16), cw, ch); var b = Body.Of(c).From(0, 40, p.skin.fine ? 1.35f : 0.9f); b.Shut(); b.Show(i * 0.055f); if (p.skin.fine) c.gameObject.AddComponent<Prized>().Tone = Style.Of(Vault.LookOf(p.skin)).Glow; }
            foreach (var p in r.GetComponentsInChildren<Prized>()) p.transform.SetAsLastSibling();
            var again = Ui.Button("again", r, L("再抽十次", "Draw 10 more") + (Vault.PriceOf(10) == 0 ? "" : " · " + Vault.PriceOf(10).ToString("N0")), 26, () => { Finish(s, 0); Draw(10); }, 14); again.Rect.At(w / 2 - 380, y0 + ch * 2 + 56, 460, 68); again.Primary(Vault.PriceOf(10) <= Vault.Funds); var ok = Ui.Button("ok", r, L("去看看", "See them"), 26, () => Finish(s, 1), 14); ok.Rect.At(w / 2 + 96, y0 + ch * 2 + 56, 284, 68); leave = () => Finish(s, 1); s.gameObject.AddComponent<PadNav>().Begin(ok);
        }
        /// <summary>一张皮肤卡：小图、名字、磨损。极品底色亮一点。</summary>
        private RectTransform Card(Transform parent, int g, Skin k, float w, float h, string corner, Action click)
        {
            var l = Vault.LookOf(k); var st = Style.Of(l); Transform t; if (click != null) { var b = Ui.Button("card", parent, "", 20, click, 14); t = b.transform; } else t = Ui.Img("card", parent, Ui.Field, 14).transform;
            var clip = Ui.Img("clip", t, Color.black, 12); clip.rectTransform.Fill(3, 3, 3, 3); clip.gameObject.AddComponent<Mask>().showMaskGraphic = true; var im = Ui.Node("im", clip.transform).Fill().gameObject.AddComponent<RawImage>(); im.texture = Thumbs.Of(g, l); im.raycastTarget = false; im.uvRect = Fit(w / h, 480f / 380); var glow = Ui.Img("g", clip.transform, Ui.Alpha(st.Glow, k.fine ? 0.09f : 0.04f), 0); glow.rectTransform.Fill();
            Ui.Label("n", t, L(l.P.Zh, l.P.En), 22, Color.white, TextAlignmentOptions.Left, true).rectTransform.At(14, h - 66, w - 28, 32); Ui.Label("q", t, w >= 270 ? l.QualityName + " · " + l.GradeName : k.fine ? l.QualityName : l.GradeName, 20, Ui.Dim).rectTransform.At(14, h - 36, w - 80, 26); Ui.Label("w", t, Mathf.RoundToInt(l.Wear * 100).ToString(), 20, Ui.Text, TextAlignmentOptions.Right, true).rectTransform.At(w - 74, h - 38, 60, 28); if (corner != null) Ui.Label("c", t, corner, 20, Ui.Amber, TextAlignmentOptions.Right, true).rectTransform.At(w - 124, 8, 110, 26); return (RectTransform)t;
        }

        // ---------- 我的皮肤 ----------
        private void BuildMine()
        {
            float w = side.rect.width, h = side.rect.height, y = GunRow(0); var all = S.owned.Where(k => k.gun == gun && k.color >= 0 && k.Line == Kind.Id).OrderByDescending(k => k.fine).ThenBy(k => k.wear).ToList(); var on = S.On(gun, who); if (picked == 0 && !comparing) picked = on?.id ?? all.FirstOrDefault()?.id ?? 0; bool dress = !comparing && S.Find(picked) is Skin mine && mine.fine && mine.Line == Lines.Storm; float foot = comparing ? 250 : dress ? 162 : 92;
            var area = Ui.Node("area", side).At(0, y, w, h - y - foot - 14); area.gameObject.AddComponent<RectMask2D>(); var hit = area.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0); var list = Ui.Node("list", area); list.anchorMin = new Vector2(0, 1); list.anchorMax = Vector2.one; list.pivot = new Vector2(0.5f, 1); int cols = Mathf.Max(2, Mathf.FloorToInt(w / 290)); float cw = (w - 12 * (cols - 1)) / cols, ch = cw * 0.72f; var sr = area.gameObject.AddComponent<ScrollRect>(); sr.content = list; sr.viewport = area; sr.horizontal = false; sr.scrollSensitivity = 40; sr.movementType = ScrollRect.MovementType.Clamped;
            var none = Ui.Button("none", list, L("原版外观", "Original look"), 24, () => { picked = -1; comparing = false; Refresh(); }, 14); none.Rect.At(0, 0, cw, ch); none.Select(picked == -1); if (on == null) Ui.Label("on", none.transform, L("使用中", "In use"), 20, Ui.Green, TextAlignmentOptions.Right, true).rectTransform.At(cw - 124, 8, 110, 26);
            for (int i = 0; i < all.Count; i++) { var k = all[i]; int j = i + 1; var c = Card(list, gun, k, cw, ch, null, () => { if (comparing) { versus = k.id == picked ? 0 : k.id; } else picked = k.id; Refresh(); }); c.At(j % cols * (cw + 12), j / cols * (ch + 12), cw, ch); c.GetComponent<Btn>().Select(k.id == picked || comparing && k.id == versus); if (on == k) Ui.Label("on", c, L("使用中", "In use"), 20, Ui.Green, TextAlignmentOptions.Right, true).rectTransform.At(cw - 124, 8, 110, 26); }
            list.sizeDelta = new Vector2(0, (all.Count / cols + 1) * (ch + 12)); list.anchoredPosition = new Vector2(0, Mathf.Clamp(scrolled, 0, Mathf.Max(0, list.sizeDelta.y - area.rect.height))); sr.onValueChanged.AddListener(_ => scrolled = list.anchoredPosition.y); var sel = S.Find(picked); if (all.Count == 0) { var t = Ui.Label("empty", side, L("还没有皮肤，去抽一次试试", "No skins yet. Try a draw"), 24, Ui.Dim, TextAlignmentOptions.Center); t.rectTransform.At(0, h * 0.5f, w, 40); }
            if (comparing && sel != null) { Compare(sel, S.Find(versus), h - foot, w); return; } if (dress) { string full = sel.Line + "/" + sel.Tone; bool set = S.SuitBy(who) == full; var d = Ui.Button("dress", side, set ? L("脱下成套头盔背包", "Take off matching helmet & pack") : L("穿上成套头盔背包", "Wear matching helmet & pack"), 24, () => { Vault.Dress(full, !set, who); Sound.Play("clink", 0.5f, 0.8f); Say(set ? L("换回原来的头盔和背包了", "Back to your own gear") : L("穿好了，头盔和背包只换样子", "On. Looks only"), true); }, 14); d.Rect.At(0, h - 148, w, 58); d.Select(set); }
            bool worn = sel == null ? on == null : on == sel; var eq = Ui.Button("eq", side, worn ? L("使用中", "In use") : L("装备上", "Equip"), 28, () => { Vault.Wear(gun, sel?.id ?? 0, who); Sound.Play("stamp", 0.4f, 1.3f); Say(sel == null ? L("换回原版了", "Back to original") : L("装备好了", "Equipped"), true); }, 16); eq.Rect.At(0, h - 78, w * 0.62f, 78); eq.Primary(!worn); var cmp = Ui.Button("cmp", side, L("比较两把", "Compare"), 25, () => { comparing = true; versus = 0; Refresh(); Say(L("再点一件和它比", "Pick another one")); }, 16); cmp.Rect.At(w * 0.62f + 12, h - 78, w * 0.38f - 12, 78); cmp.Enable(sel != null && all.Count > 1);
        }
        private void Compare(Skin a, Skin b, float y, float w)
        {
            var bg = Ui.Img("cmp", side, Ui.Field, 16); bg.rectTransform.At(0, y, w, 160); void Row(Skin k, float top, string tag) { Ui.Label("t", bg.transform, tag, 20, Ui.Dim).rectTransform.At(18, top, 50, 30); if (k == null) { Ui.Label("n", bg.transform, L("再点一件", "Pick another"), 22, Ui.Dim).rectTransform.At(70, top, w - 90, 30); return; } var l = Vault.LookOf(k); Ui.Label("n", bg.transform, L(l.P.Zh, l.P.En) + " " + l.QualityName + " · " + l.GradeName, 22, Color.white, TextAlignmentOptions.Left, true).rectTransform.At(70, top, w - 170, 30); Ui.Label("w", bg.transform, (k.wear * 100).ToString("0.00"), 22, Ui.Text, TextAlignmentOptions.Right, true).rectTransform.At(w - 118, top, 100, 30); var bar = Ui.Img("bar", bg.transform, new Color(1, 1, 1, 0.07f), 4); bar.rectTransform.At(70, top + 38, w - 88, 8); Ui.Img("f", bar.transform, Color.Lerp(Ui.Green, Ui.Red, (float)k.wear), 4).rectTransform.At(0, 0, Mathf.Max(8, (w - 88) * (float)k.wear), 8); }
            Row(a, 16, L("上", "A")); Row(b, 86, L("下", "B")); var u = Ui.Button("ua", side, L("用上面这把", "Use A"), 24, () => { Vault.Wear(gun, a.id, who); comparing = false; Say(L("装备好了", "Equipped"), true); }, 14); u.Rect.At(0, y + 174, (w - 24) / 3, 70); u.Enable(S.On(gun, who) != a); var v = Ui.Button("ub", side, L("用下面这把", "Use B"), 24, () => { Vault.Wear(gun, b.id, who); picked = b.id; comparing = false; Say(L("装备好了", "Equipped"), true); }, 14); v.Rect.At((w - 24) / 3 + 12, y + 174, (w - 24) / 3, 70); v.Enable(b != null && S.On(gun, who) != b); Ui.Button("x", side, L("不比了", "Done"), 24, () => { comparing = false; Refresh(); }, 14).Rect.At((w - 24) / 3 * 2 + 24, y + 174, (w - 24) / 3, 70);
        }

        // ---------- 兑换 ----------
        private string Id(int tone) => gun + "/" + Kind.Id + "/" + Kind.Tones[tone].Id;
        private void BuildBuy()
        {
            float w = side.rect.width, h = side.rect.height, y = GunRow(0); var q1 = Ui.Button("q1", side, L("极品", "Exquisite"), 24, () => { fineTab = true; Refresh(); }); q1.Rect.At(0, y, w / 2 - 4, 52); q1.Select(fineTab); var q0 = Ui.Button("q0", side, L("优品", "Standard"), 24, () => { fineTab = false; Refresh(); }); q0.Rect.At(w / 2 + 4, y, w / 2 - 4, 52); q0.Select(!fineTab); y += 68;
            var kind = Kind; int many = kind.Tones.Length, cols = w > 900 ? 2 : 1, rows = (many + cols - 1) / cols; float room = h - y - 78 - 12, rh = Mathf.Clamp((room - 78) / rows - 8, 58, 78); var into = Area(y, room, rows * (rh + 8) + 68); w = into.rect.width; float cw = (w - 8 * (cols - 1)) / cols; y = 0; for (int i = 0; i < many; i++) { int c = Cycle[i]; var has = S.owned.FirstOrDefault(k => k.what == Id(c) && k.fine == fineTab); var b = Ui.Button("c" + c, into, "", 22, () => { tint = c; Refresh(); }, 12); b.Rect.At(i % cols * (cw + 8), i / cols * (rh + 8), cw, rh); b.Select(c == tint); Ui.Img("dot", b.transform, Style.Of(kind.Id, c).Shard[0], 12).rectTransform.At(18, (rh - 24) / 2, 24, 24); Ui.Label("n", b.transform, L(kind.Tones[c].Zh, kind.Tones[c].En), 26, Ui.Text).rectTransform.At(58, 0, cw - 58 - 300, rh); Ui.Label("h", b.transform, has == null ? "" : L("已有 · ", "Owned · ") + Vault.LookOf(has).GradeName, 21, Ui.Alpha(Ui.Text, 0.75f), TextAlignmentOptions.Right).rectTransform.At(cw - 300, 0, 190, rh); Ui.Label("p", b.transform, O.Cost(kind, c, fineTab).ToString(), 26, S.shards >= O.Cost(kind, c, fineTab) ? Color.white : Ui.Alpha(Ui.Text, 0.7f), TextAlignmentOptions.Right, true).rectTransform.At(cw - 110, 0, 92, rh); } y = rows * (rh + 8);
            var note = Ui.Label("note", into, L("换到的都是原封。已经有同款的，换完旧的那件折回碎片。", "Always Sealed. If you own one, the old one turns back into shards."), 20, Ui.Dim); note.rectTransform.At(2, y + 4, w, 60); note.enableWordWrapping = true; w = side.rect.width; int cost = O.Cost(kind, tint, fineTab); var own = S.owned.FirstOrDefault(k => k.what == Id(tint) && k.fine == fineTab); bool sealed1 = own != null && O.GradeOf(own.wear) == 0; var go = Ui.Button("go", side, sealed1 ? L("已经有原封的了", "Already sealed") : S.shards < cost ? L($"还差 {cost - S.shards} 碎片", $"{cost - S.shards} shards short") : L($"用 {cost} 碎片换", $"Exchange for {cost}"), 28, () => { int g = gun; var p = Vault.Buy(g, tint, fineTab); if (p == null) { Say(L("没换成", "Not exchanged")); return; } Play(g, new List<Pull> { p }); }, 16); go.Rect.At(0, h - 78, w, 78); go.Primary(!sealed1 && S.shards >= cost);
        }
    }
    /// <summary>结果页空白处拖着转枪。</summary>
    internal sealed class Dragger : MonoBehaviour, UnityEngine.EventSystems.IDragHandler { public void OnDrag(UnityEngine.EventSystems.PointerEventData e) { if (Show.Now != null) Show.Now.Drag(e.delta); } }
    /// <summary>十连总览里的极品：稍微大一点，不压到旁边的卡，四周一层很淡的柔光，没有边框，隔一会儿扫过一道亮光。</summary>
    internal sealed class Prized : MonoBehaviour
    {
        public Color Tone; private Image halo, sweep; private RectTransform me; private float t; private bool grown; private const float Big = 1.04f;
        private void Start()
        {
            me = (RectTransform)transform; float w = me.rect.width, h = me.rect.height; halo = Ui.Img("halo", transform, Ui.Alpha(Tone, 0), 0, Ui.Soft(84)); halo.type = Image.Type.Sliced; float wide = Mathf.Min(64, w * 0.2f); halo.rectTransform.Fill(-wide, -wide, -wide, -wide); halo.transform.SetAsFirstSibling(); var clip = Ui.Img("sweepclip", transform, new Color(1, 1, 1, 0.01f), 12); clip.rectTransform.Fill(3, 3, 3, 3); clip.gameObject.AddComponent<Mask>().showMaskGraphic = false; sweep = Ui.Img("sweep", clip.transform, new Color(1, 1, 1, 0.3f)); sweep.rectTransform.At(-80, -30, 34, h + 60); sweep.rectTransform.localRotation = Quaternion.Euler(0, 0, -18);
        }
        private void LateUpdate()
        {
            if (halo == null) return; t += Time.unscaledDeltaTime; halo.color = Ui.Alpha(Color.Lerp(Tone, Color.white, 0.25f), Mathf.Clamp01(t * 2) * (0.36f + 0.05f * Mathf.Sin(t * 1.6f))); float k = Mathf.Repeat(t, 2.2f) / 0.55f; sweep.enabled = k < 1; sweep.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-90, me.rect.width + 60, k), 30); if (t > 0.5f && !grown) { grown = true; Body.Of(this).Touch(Big); }
        }
    }
}
