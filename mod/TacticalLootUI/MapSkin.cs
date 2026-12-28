using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>
    /// 选目的地：每张图一张大卡片，写着自己在那里的战绩。点哪张、能不能去、要多少钱，都还是原版在管。
    /// 所有位置按这一页根框的实际大小算：整屏时三列加右侧介绍；分屏时根框只有一格大，就排成两三列，装不下能滚动。
    /// </summary>
    internal class MapSkin : MonoBehaviour
    {
        private sealed class Card { public MapSelectionEntry E; public RectTransform R, Name, Lock, Sign, Cost; public TextMeshProUGUI NameText, Rec; public ProceduralImage Face; public Sprite Pic, Cut; public Press P; public Body B; }
        private const float Gap = 28, Ratio = 560f / 300; private MapSelectionView view; private readonly Page page = new Page(0.03f); private readonly List<Card> cards = new List<Card>(); private bool shown; private Vector3 laid = -Vector3.one;
        private RectTransform view0, box, side, info, /* 今天的悬赏：节点名 Bounty_Slot_Map，地图卡片下面横着一条，1736×170；分屏时关掉 */ bounty; private CanvasGroup bountyFade; private RectMask2D mask; private ScrollRect scroll; private CanvasGroup cardsFade, sideFade, infoFade; private TextMeshProUGUI title; private Body titleBody; private float fadeTo = 1; private ProceduralImage pic; private TextMeshProUGUI infoName, infoTimes, infoBest, infoNone; private Body infoBody; private MapSelectionEntry focus; private readonly List<(Image box, Image tint, Image icon)> finds = new List<(Image, Image, Image)>();
        /// <summary>
        /// 留给别的模组的一块，节点名 Market_Slot_Map（交易行按这个名字找），左上角为原点。一直是 536×494：整屏时在所选地图的介绍下面；分屏时放在这一格的底部，有内容才占地方；格子小到放不下就关掉。
        /// </summary>
        public static RectTransform Side { get; internal set; }
        /// <summary>玩家选好了图：这一页的字和卡片先退掉，免得和装备检查叠在一起。退回来时再出现。</summary>
        public static void Step(MapSelectionView v, bool away) { var sand = v != null ? v.GetComponent<SandMap>() : null; if (sand != null) { sand.Step(away); return; } var m = v != null ? v.GetComponent<MapSkin>() : null; if (m == null) return; m.fadeTo = away ? 0 : 1; if (away) m.titleBody.Hide(); else m.titleBody.Show(); }

        private void Awake()
        {
            view = GetComponent<MapSelectionView>(); box = (RectTransform)(transform.Find("Content") ?? throw new MissingMemberException("选地图页里找不到 Content")); var name = transform.Find("MapName")?.GetComponent<TextMeshProUGUI>(); var list = box.GetComponentsInChildren<MapSelectionEntry>(true).Where(e => e.gameObject.activeSelf).ToList(); if (list.Count == 0) throw new MissingMemberException("选地图页是空的");
            if (Ui.Font == null) Ui.Font = name != null ? name.font : list[0].GetComponentInChildren<TextMeshProUGUI>(true).font;
            foreach (var l in box.GetComponents<Behaviour>()) if (l is LayoutGroup || l is ContentSizeFitter) l.enabled = false; var bg = GetComponent<Image>(); if (bg != null) bg.color = new Color(0.008f, 0.022f, 0.03f, 0.9f); if (name != null) name.gameObject.SetActive(false);
            title = Ui.Label("title", transform, Ui.L("去哪里", "Where to"), 92, Color.white, TextAlignmentOptions.Left); title.fontStyle = FontStyles.Bold; titleBody = page.Add(title, -80, 0);
            view0 = Ui.Node("list", transform); view0.SetSiblingIndex(box.GetSiblingIndex()); mask = view0.gameObject.AddComponent<RectMask2D>(); cardsFade = view0.gameObject.AddComponent<CanvasGroup>(); var catcher = view0.gameObject.AddComponent<Image>(); catcher.color = Color.clear; box.SetParent(view0, false); box.anchorMin = box.anchorMax = box.pivot = new Vector2(0, 1); box.localScale = Vector3.one;
            scroll = view0.gameObject.AddComponent<ScrollRect>(); scroll.viewport = view0; scroll.content = box; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 60;
            foreach (var e in list) Dress(e); side = Side = Ui.Node("side", transform); side.name = "Market_Slot_Map"; sideFade = side.gameObject.AddComponent<CanvasGroup>(); bounty = Ui.Node("bounty", transform); bounty.name = "Bounty_Slot_Map"; bountyFade = bounty.gameObject.AddComponent<CanvasGroup>(); BuildInfo(); infoFade = info.GetComponent<CanvasGroup>(); try { Ask(transform); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 确认条保留原版: " + e.Message); } Lay();
        }

        /// <summary>分屏时用原版的确认：绿白斜纹换成深色一条，两个按钮上下排好。单人时由出击画面代替，看不到它。</summary>
        internal static void Ask(Transform transform)
        {
            var ask = transform.Find("ConfirmIndicator"); if (ask == null) return; foreach (var s in ask.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false; var back = ask.GetComponent<LeTai.Asset.TranslucentImage.TranslucentImage>(); if (back != null) { back.color = new Color(0.05f, 0.1f, 0.12f, 1); back.spriteBlending = 0.6f; }
            var strip = ask.Find("Image")?.GetComponent<Image>(); if (strip != null) { strip.material = null; strip.color = new Color(0.012f, 0.03f, 0.036f, 0.9f); var over = strip.transform.Find("Image_1")?.GetComponent<Image>(); if (over != null) over.enabled = false; }
            void Paint(string path, Color face, Color ink) { var b = ask.Find(path); var g = b?.Find("btn_Interact")?.GetComponent<Image>(); if (g == null) return; g.material = null; g.color = face; g.Rounded(14); var t = b.Find("Text (TMP)")?.GetComponent<TextMeshProUGUI>(); if (t != null) { t.color = ink; t.fontStyle = FontStyles.Bold; } } Paint("Image/Btn_Confirm", Ui.Green, new Color(0.02f, 0.09f, 0.07f)); Paint("Image/Btn_Cancel", new Color(0.03f, 0.07f, 0.08f, 0.92f), Ui.Text);
            if (ask.Find("Image/Btn_Cancel") is RectTransform no && ask.Find("Image/Btn_Confirm") is RectTransform yes) { no.anchorMin = yes.anchorMin; no.anchorMax = yes.anchorMax; no.pivot = yes.pivot; no.anchoredPosition = yes.anchoredPosition - new Vector2(0, 122); }
        }

        private void Dress(MapSelectionEntry e)
        {
            var r = (RectTransform)e.transform; var c = new Card { E = e, R = r, Face = e.GetComponent<ProceduralImage>() }; c.Pic = e.FullScreenImage != null ? e.FullScreenImage : c.Face != null ? c.Face.sprite : null; foreach (var m in e.GetComponents<UniformModifier>()) m.Radius = 18;
            foreach (var n in new[] { "Gradient", "Image_1", "Image" }) { var g = r.Find(n); if (g != null) Ui.Mute(g); } var low = Ui.Img("low", r, new Color(0.008f, 0.02f, 0.026f, 0.86f), Ui.Fade(18)); low.rectTransform.Fill(); low.transform.SetSiblingIndex(1);
            c.Name = r.Find("NameBackground") as RectTransform; if (c.Name != null) { var g = c.Name.GetComponent<Graphic>(); if (g != null) g.color = Color.clear; var t = c.NameText = c.Name.GetComponentInChildren<TextMeshProUGUI>(true); foreach (var l in c.Name.GetComponents<Behaviour>()) if (l is LayoutGroup || l is ContentSizeFitter) l.enabled = false; t.enableAutoSizing = false; t.fontStyle = FontStyles.Bold; t.alignment = TextAlignmentOptions.Left; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Ellipsis; t.rectTransform.Fill(); c.Name.SetAsLastSibling(); }
            e.gameObject.AddComponent<Peek>().Seen = () => { if (view.open) Look(e, true); }; c.Rec = Ui.Label("rec", r, "", 26, Ui.Text, TextAlignmentOptions.Left); c.Rec.overflowMode = TextOverflowModes.Ellipsis;
            c.Lock = r.Find("LockedIndicator") as RectTransform; if (c.Lock != null) { var g = c.Lock.GetComponent<Graphic>(); if (g != null) g.color = new Color(0.02f, 0.045f, 0.055f, 0.84f); foreach (var s in c.Lock.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false; foreach (var m in c.Lock.GetComponents<UniformModifier>()) m.Radius = 18; c.Sign = c.Lock.Find("NoSignal") as RectTransform; if (c.Sign != null) { var red = c.Sign.Find("NoSignal_1"); if (red != null) Ui.Mute(red); } }
            c.Cost = r.Find("CostDisplay") as RectTransform; if (c.Cost != null) { c.Cost.SetAsLastSibling(); foreach (var g in c.Cost.GetComponents<ProceduralImage>()) g.color = new Color(0.02f, 0.05f, 0.06f, 0.72f); foreach (var s in c.Cost.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false; }
            var lift = Ui.Img("lift", r, new Color(1, 1, 1, 0.13f)).Rounded(18); lift.rectTransform.Fill(); c.B = page.Add(e, 0, -60, 0.95f); c.P = Press.On(e, lift, 1.025f, 0.965f); cards.Add(c);
        }

        /// <summary>按根框现在的大小排一遍。大小、有没有交易行的内容变了才重排。</summary>
        private void Lay()
        {
            var full = ((RectTransform)transform).rect.size; if (full.x < 10 || full.y < 10) return; bool guest = false; foreach (Transform k in side) if (k.gameObject.activeSelf) { guest = true; break; }
            bool wide = full.x >= 2250 && full.y >= 1300; var key = new Vector3(full.x, full.y, wide || !guest ? 0 : 1); if (key == laid) return; laid = key; float W, H, left, top, tall, big = wide ? 1 : 1.25f; int cols;
            if (wide)
            {
                left = full.x / 2 - 1280 + 124; top = 250; cols = 3; W = 560; H = 300; tall = full.y - top - 40; title.fontSize = 92; titleBody.Relay(() => title.rectTransform.At(left + 76, 66, 1100, 130)); info.gameObject.SetActive(true); info.At(left + 1776, top, 536, 470); side.At(left + 1776, top + 490, 536, 494); side.gameObject.SetActive(true); bounty.At(left, top + 984, 1736, 170); bounty.gameObject.SetActive(true); tall = Mathf.Min(tall, 956);
            }
            else
            {
                left = 44; top = 150; cols = full.x >= 1750 ? 3 : 2; W = (full.x - left * 2 - Gap * (cols - 1)) / cols; H = Mathf.Round(W / Ratio); bool fits = full.x >= 536 + left * 2 && full.y - top - 36 - 518 >= H * 2 + Gap; if (side.gameObject.activeSelf != fits) side.gameObject.SetActive(fits); float foot = guest && fits ? 518 : 0; tall = full.y - top - 36 - foot; title.fontSize = 72; titleBody.Relay(() => title.rectTransform.At(170, 26, full.x - 220, 110)); info.gameObject.SetActive(false); bounty.gameObject.SetActive(false); side.At(left, full.y - 494 - 24, 536, 494);
            }
            const float Pad = 18; int rows = (cards.Count + cols - 1) / cols; float need = rows * (H + Gap) - Gap; view0.At(left - Pad, top - Pad, cols * (W + Gap) - Gap + Pad * 2, tall + Pad * 2); box.sizeDelta = new Vector2(view0.sizeDelta.x, Mathf.Max(need + Pad * 2, 1)); box.anchoredPosition = Vector2.zero; bool more = need > tall + 1; scroll.enabled = mask.enabled = more; view0.GetComponent<Image>().raycastTarget = more;
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i]; int n = i; c.B.Relay(() => c.R.At(Pad + n % cols * (W + Gap), Pad + n / cols * (H + Gap), W, H)); if (c.Face != null && c.Pic != null) { var s = Crop(c.Pic, W / H); if (s != null) { c.Face.sprite = s; Drop(c.Cut); c.Cut = s; } }
                float line = 46 * big, nm = 84 * big; /* 行高要够，放不下时整行会被省略 */ if (c.Name != null) { c.Name.At(28, H - 16 - line - nm, W - 56, nm); c.NameText.fontSize = 46 * big; } c.Rec.fontSize = 26 * big; c.Rec.rectTransform.At(29, H - 22 - line, W - 58, line);
                if (c.Cost != null) { c.Cost.anchoredPosition = new Vector2(-24, 38); c.Cost.localScale = Vector3.one * (wide ? 1.35f : 1.6f); var need1 = c.Cost.Find("Text (TMP)_1"); if (need1 != null) need1.gameObject.SetActive(wide); /* 窄格里省掉「需要」两个字，金额不缩小 */ }
                if (c.Sign != null) { var t = c.Sign.GetComponentInChildren<TextMeshProUGUI>(true); float w = t != null ? t.GetPreferredValues(t.text).x + 62 : 140; c.Sign.localScale = Vector3.one * Mathf.Min(2.3f, (W - 70) / Mathf.Max(60, w)); c.Sign.anchoredPosition = new Vector2(0, H * 0.14f); } // 按卡片宽度收，英文长也不出卡片
            }
        }
        /// <summary>大图中间那一块，占整张贴图的哪里。</summary>
        private static Rect Part(Sprite s, float want) { var u = s.textureRect; float w = u.width, h = u.height, cw = Mathf.Min(w, h * want), ch = Mathf.Min(h, w / want), W = s.texture.width, H = s.texture.height; return new Rect((u.x + (w - cw) / 2) / W, (u.y + (h - ch) / 2) / H, cw / W, ch / H); }
        /// <summary>切出来单独存一张小图：圆角是着色器按贴图坐标算的，直接引用大图的一角会算错。</summary>
        private static Sprite Crop(Sprite s, float want)
        {
            if (s.packed && s.packingRotation != SpritePackingRotation.None) return null; var p = Part(s, want); int w = 1024, h = Mathf.RoundToInt(w / want); var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(s.texture, rt, p.size, p.position);
            var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(true, true); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            var x = Sprite.Create(t, new Rect(0, 0, w, h), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect); x.hideFlags = HideFlags.HideAndDontSave; return x;
        }
        private static void Drop(Sprite s) { if (s == null) return; var t = s.texture; Destroy(s); if (t != null) Destroy(t); }
        /// <summary>这张卡片用的原图，和卡片上露出来的是原图的哪一块。出击画面从这里接着放大。</summary>
        public static bool Source(MapSelectionEntry e, out Sprite pic, out Rect uv) { pic = null; uv = default; var m = e != null ? e.GetComponentInParent<MapSkin>() : null; var c = m != null ? m.cards.FirstOrDefault(k => k.E == e) : null; if (c == null || c.Pic == null) return false; pic = c.Pic; uv = Part(c.Pic, c.R.rect.width / Mathf.Max(1, c.R.rect.height)); return true; }
        private void Update()
        {
            if (view.open)
            {
                Lay(); float a = Mathf.MoveTowards(cardsFade.alpha, fadeTo, Runner.Delta * 9); if (a != cardsFade.alpha) { cardsFade.alpha = sideFade.alpha = infoFade.alpha = bountyFade.alpha = a; cardsFade.blocksRaycasts = sideFade.blocksRaycasts = bountyFade.blocksRaycasts = fadeTo > 0; }
            }
            bool on = view.open; if (on == shown) return; if (on) { fadeTo = 1; cardsFade.alpha = sideFade.alpha = infoFade.alpha = bountyFade.alpha = 1; cardsFade.blocksRaycasts = sideFade.blocksRaycasts = bountyFade.blocksRaycasts = true; box.anchoredPosition = Vector2.zero; } shown = on; page.Turn(on, 0.04f); UiSound.Play(on ? "open" : "close"); if (!on) return;
            focus = null; Look(cards.Where(c => c.E.ConditionsSatisfied).OrderByDescending(c => RaidLog.Past(c.E.SceneID).Count).Select(c => c.E).FirstOrDefault() ?? cards[0].E, false);
            foreach (var c in cards) { bool can = c.E.ConditionsSatisfied; c.P.enabled = can; var past = can ? RaidLog.Past(c.E.SceneID) : null; c.Rec.text = !can ? "" : past.Count == 0 ? Ui.L("还没去过", "Not visited yet") : Ui.L($"来过 {past.Count} 次　撤出 {past.Count(q => !q.dead)} 次", $"{past.Count} raids   {past.Count(q => !q.dead)} extracted") + (past.Any(q => !q.dead) ? Ui.L("　最多带出 ", "   best ") + $"<color=#1FE08F>$ {past.Where(q => !q.dead).Max(q => q.value):N0}</color>" : ""); }
        }

        /// <summary>右上角：鼠标停在哪张图，就介绍哪张。大图、战绩、在那里带出过的好东西。</summary>
        private void BuildInfo()
        {
            info = Ui.Node("info", transform).At(0, 0, 536, 470); info.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false; Ui.Img("bg", info, new Color(0.05f, 0.1f, 0.12f, 0.72f)).Rounded(18).rectTransform.Fill();
            var body = Ui.Node("body", info).Fill(); infoBody = Body.Of(body).From(36, 0).As(Feel.Quick); var pr = Ui.Node("pic", body).At(12, 12, 512, 232); pic = pr.gameObject.AddComponent<ProceduralImage>(); pic.raycastTarget = false; pic.ModifierType = typeof(UniformModifier); pr.GetComponent<UniformModifier>().Radius = 12; Ui.Img("low", pr, new Color(0.008f, 0.02f, 0.026f, 0.86f), Ui.Fade(12)).rectTransform.Fill();
            infoName = Ui.Label("n", body, "", 46, Color.white, TextAlignmentOptions.Left); infoName.fontStyle = FontStyles.Bold; infoName.overflowMode = TextOverflowModes.Ellipsis; infoName.rectTransform.At(30, 160, 476, 84); infoTimes = Ui.Label("t", body, "", 27, Ui.Text, TextAlignmentOptions.Left); infoTimes.rectTransform.At(26, 254, 490, 42); infoBest = Ui.Label("b", body, "", 27, Ui.Text, TextAlignmentOptions.Left); infoBest.rectTransform.At(26, 296, 490, 42);
            infoNone = Ui.Label("x", body, "", 25, Ui.Dim, TextAlignmentOptions.Left); infoNone.rectTransform.At(26, 366, 490, 80); infoNone.enableWordWrapping = true;
            for (int i = 0; i < 5; i++) { var b = Ui.Img("f" + i, body, new Color(0.03f, 0.06f, 0.07f, 0.9f)).Rounded(); b.rectTransform.At(24 + i * 98, 356, 90, 90); var t = Ui.Img("t", b.transform, Color.clear, Ui.Down); t.rectTransform.Fill(); var ic = Ui.Img("i", b.transform, Color.white); ic.preserveAspect = true; ic.rectTransform.Fill(10, 10, 10, 10); finds.Add((b, t, ic)); }
        }
        private void Look(MapSelectionEntry e, bool move)
        {
            if (e == null || e == focus && move) return; focus = e; bool can = e.ConditionsSatisfied; var face = e.GetComponent<ProceduralImage>(); if (face != null) pic.sprite = face.sprite; pic.color = can ? Color.white : new Color(0.32f, 0.36f, 0.38f); infoName.text = SceneInfoCollection.GetSceneInfo(e.SceneID)?.DisplayName ?? ""; var past = RaidLog.Past(e.SceneID); var outs = past.Where(r => !r.dead).ToList();
            infoTimes.text = !can ? Ui.L("信标还没激活", "Beacon not active yet") : past.Count == 0 ? Ui.L("还没去过", "Not visited yet") : Ui.L($"来过 {past.Count} 次，撤出 {outs.Count} 次", $"{past.Count} raids, {outs.Count} extracted"); infoBest.text = can && outs.Count > 0 ? Ui.L("最多一次带出 ", "Best haul ") + $"<color=#1FE08F>$ {outs.Max(r => r.value):N0}</color>" : "";
            var top = past.SelectMany(RaidLog.Finds).GroupBy(f => f.type).Select(g => (type: g.Key, value: g.Max(f => f.value))).OrderByDescending(f => f.value).Take(finds.Count).ToList(); for (int i = 0; i < finds.Count; i++) { bool on = can && i < top.Count; finds[i].box.gameObject.SetActive(on); if (!on) continue; finds[i].tint.color = Ui.Alpha(Ui.OfRarity(Ui.RarityOf(ItemAssetsCollection.GetPrefab(top[i].type))), 0.6f); finds[i].icon.sprite = ItemAssetsCollection.GetMetaData(top[i].type).icon; }
            infoNone.text = !can ? Ui.L("先在局内找到这张图的信标，激活后就能从这里直接去", "Find and activate its beacon in a raid to travel here") : top.Count == 0 ? Ui.L("从这里带出来的好东西会记在这里", "Your best finds from here will show up here") : ""; if (move) infoBody.Replay(); else infoBody.Show();
        }
        /// <summary>鼠标移上来时告诉这一页。</summary>
        private class Peek : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler { public Action Seen; public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => Seen?.Invoke(); }
        private void OnDestroy() { foreach (var c in cards) Drop(c.Cut); }
    }
}
