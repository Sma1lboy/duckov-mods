using System;
using System.Collections.Generic;
using System.Linq;
using SodaCraft.Localizations;
using TMPro;
using Motion;
using Roll = SkinShop.Roll;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>绘制小工具和配色，和「交易行」「战术界面」同一套：毛玻璃、圆角、选中用底色。</summary>
    internal static class Ui
    {
        public static readonly Color Green = Hex(0x1FE08F), Amber = Hex(0xF0A13A), Red = Hex(0xFF6F61), Text = Hex(0xDBE5E5), Dim = Hex(0x8FA1A4), Ink = new Color(0.02f, 0.09f, 0.07f), Field = new Color(1, 1, 1, 0.045f);
        private static readonly Color[] Rarity = { Hex(0x94A3A5), Hex(0x4AB070), Hex(0x3E84D6), Hex(0x8E5CD6), Hex(0xE29E34), Hex(0xE8623E), Hex(0xE83A3A) };
        private static Color Hex(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        public static Color Alpha(Color c, float a) { c.a = a; return c; }
        public static Color OfValue(int value, int quality) { int v = value / 2, r = v >= 10000 ? 6 : v >= 5000 ? 5 : v >= 2500 ? 4 : v >= 1200 ? 3 : v >= 600 ? 2 : v >= 200 ? 1 : 0; return Rarity[Mathf.Max(r, quality <= 6 ? Mathf.Clamp(quality - 1, 0, 5) : 0)]; }
        public static bool Zh => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional;
        public static string L(string zh, string en) => Zh ? zh : en;
        public static TMP_FontAsset Font; public static Material GlassMat; private static LeTai.Asset.TranslucentImage.TranslucentImageSource blur;

        /// <summary>借游戏自己的字体和毛玻璃材质。</summary>
        public static void Borrow(IEnumerable<TextMeshProUGUI> words) { Font = words.Select(t => t.font).FirstOrDefault(f => f != null) ?? Font; if (GlassMat == null) GlassMat = Resources.FindObjectsOfTypeAll<LeTai.Asset.TranslucentImage.TranslucentImage>().Where(g => g.gameObject.scene.IsValid()).Select(g => g.material).FirstOrDefault(m => m != null); }
        private static float Corner(int x, int y, int n, float rad, float ring)
        {
            float px = Mathf.Max(rad - x - 0.5f, x + 0.5f - (n - rad), 0), py = Mathf.Max(rad - y - 0.5f, y + 0.5f - (n - rad), 0), d = rad - Mathf.Sqrt(px * px + py * py);
            if (px <= 0 || py <= 0) d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y)) + 0.5f; d = Mathf.Min(d, rad); float a = Mathf.Clamp01(d + 0.5f); return ring > 0 ? a * Mathf.Clamp01(ring + 0.5f - d) : a;
        }
        private static readonly Dictionary<int, Sprite> rounds = new Dictionary<int, Sprite>(), rims = new Dictionary<int, Sprite>();
        public static Sprite Round(int r) => rounds.TryGetValue(r, out var s) && s != null ? s : rounds[r] = Make(r * 2 + 8, (x, y) => Corner(x, y, r * 2 + 8, r, 0), r + 2);
        private static Sprite Rim(int r) => rims.TryGetValue(r, out var s) && s != null ? s : rims[r] = Make(r * 2 + 8, (x, y) => Corner(x, y, r * 2 + 8, r, 1.5f), r + 2);
        /// <summary>柔光：中间实、往外 r 像素慢慢淡到没有，看不出边。</summary>
        public static Sprite Soft(int r) => softs.TryGetValue(r, out var s) && s != null ? s : softs[r] = Make(r * 2 + 8, (x, y) => { float n = r * 2 + 7, dx = Mathf.Max(r - x, x - (n - r), 0), dy = Mathf.Max(r - y, y - (n - r), 0), k = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy) / r); k = k * k * (3 - 2 * k); return k * k; }, r + 2);
        private static readonly Dictionary<int, Sprite> softs = new Dictionary<int, Sprite>();
        private static Sprite Make(int n, Func<int, int, float> alpha, int border)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; var px = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha(x, y)))); t.SetPixels32(px); t.Apply();
            var s = Sprite.Create(t, new Rect(0, 0, n, n), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect, Vector4.one * border); s.hideFlags = HideFlags.HideAndDontSave; return s;
        }

        public static RectTransform Node(string name, Transform parent) { var go = new GameObject("SS_" + name, typeof(RectTransform)); go.layer = parent.gameObject.layer; var r = (RectTransform)go.transform; r.SetParent(parent, false); return r; }
        public static RectTransform Fill(this RectTransform r, float l = 0, float t = 0, float rt = 0, float b = 0) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rt, -t); return r; }
        /// <summary>左上角为原点。</summary>
        public static RectTransform At(this RectTransform r, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); return r; }
        public static Image Img(string name, Transform parent, Color c, int round = 0, Sprite s = null) { var i = Node(name, parent).gameObject.AddComponent<Image>(); i.color = c; i.sprite = s; i.raycastTarget = false; if (round > 0) { i.sprite = Round(round); i.type = Image.Type.Sliced; } return i; }
        public static Image Glass(string name, Transform parent, int r = 18)
        {
            Image i; var tone = new Color(0.05f, 0.1f, 0.12f, 1); if (GlassMat != null) { var t = Node(name, parent).gameObject.AddComponent<LeTai.Asset.TranslucentImage.TranslucentImage>(); t.material = GlassMat; if (blur == null) blur = UnityEngine.Object.FindObjectOfType<LeTai.Asset.TranslucentImage.TranslucentImageSource>(); t.source = blur; /* 不给的话它会自己把整个场景找一遍，一块十来毫秒 */ t.spriteBlending = 0.62f; t.color = tone; i = t; } else i = Img(name, parent, Alpha(tone, 0.82f));
            i.sprite = Round(r); i.type = Image.Type.Sliced; i.raycastTarget = true; var rim = Img("rim", i.transform, new Color(0.85f, 0.95f, 0.97f, 0.14f)); rim.sprite = Rim(r); rim.type = Image.Type.Sliced; rim.rectTransform.Fill(); return i;
        }
        public static TextMeshProUGUI Label(string name, Transform parent, string text, float size, Color c, TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        { var t = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>(); if (Font != null) t.font = Font; t.text = text; t.fontSize = size; t.color = c; t.alignment = align; t.raycastTarget = false; t.margin = new Vector4(0, -14, 0, -14); /* 这套字体行高很大，不放宽就会整行不显示 */ t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Ellipsis; if (bold) t.fontStyle = FontStyles.Bold; return t; }

        /// <summary>小枪图卡上的名字：放不下就缩一点。</summary>
        public static void At1(this TextMeshProUGUI t, float w) { t.rectTransform.At(0, 14, w, 38); t.Snug(); }
        /// <summary>一行放不下时把字缩小一点，最小 20，再小分屏里看不清。</summary>
        public static TextMeshProUGUI Snug(this TextMeshProUGUI t) { float w = t.rectTransform.rect.width, need = t.GetPreferredValues().x + 1; if (need > w && t.fontSize > 20) t.fontSize = Mathf.Max(20, t.fontSize * w / need); return t; }
        /// <summary>按钮：一块圆角底色加文字。悬停和按下只变亮。</summary>
        public static Btn Button(string name, Transform parent, string text, float size, Action click, int round = 12) { var b = Node(name, parent).gameObject.AddComponent<Btn>(); b.Build(text, size, click, round); return b; }
        public static TMP_InputField Input(string name, Transform parent, string hint, float size, Action<string> changed, bool digits = false)
        {
            var bg = Img(name, parent, Field, 12); bg.raycastTarget = true; var area = Node("area", bg.transform).Fill(18, 4, 18, 4); area.gameObject.AddComponent<RectMask2D>(); var align = digits ? TextAlignmentOptions.Center : TextAlignmentOptions.Left; var txt = Label("t", area, "", size, Color.white, align, digits); txt.rectTransform.Fill(); txt.overflowMode = TextOverflowModes.Overflow; var ph = Label("p", area, hint, size, Dim, align); ph.rectTransform.Fill();
            bg.gameObject.SetActive(false); var f = bg.gameObject.AddComponent<TMP_InputField>(); f.textViewport = area; f.textComponent = txt; f.placeholder = ph; f.targetGraphic = bg; f.fontAsset = txt.font; f.pointSize = size; f.lineType = TMP_InputField.LineType.SingleLine; f.characterLimit = digits ? 9 : 24; if (digits) f.contentType = TMP_InputField.ContentType.DecimalNumber; f.selectionColor = Alpha(Green, 0.35f); f.caretColor = Color.white; f.customCaretColor = true; f.restoreOriginalTextOnEscape = false; bg.gameObject.SetActive(true); f.onValueChanged.AddListener(s => changed(s)); return f;
        }
        public static string Num(double v) => v >= 10000000 ? (v / 1000000).ToString("0.0") + "M" : v < 100 && Math.Abs(v - Math.Round(v)) > 0.049 ? v.ToString("0.0") : Math.Round(v).ToString("N0");
    }

    internal sealed class Btn : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        /// <summary>大于 0 时要按住这么多秒才算数，防手滑。</summary>
        public float hold { get; set; } private float held = -1; private Image fill; private Action act;
        public void OnPointerDown(PointerEventData e) { if (hold > 0 && on) held = 0; } public void OnPointerUp(PointerEventData e) => held = -1; public void OnPointerExit(PointerEventData e) => held = -1; private void OnDisable() => held = -1;
        private void Update()
        {
            if (held >= 0) { held += Time.unscaledDeltaTime; if (held >= hold) { held = -1; act(); } }
            float k = hold > 0 && held >= 0 ? Mathf.Clamp01(held / hold) : 0; if (fill == null) { if (k <= 0) return; fill = Ui.Img("fill", transform, new Color(1, 1, 1, 0.35f), 12); fill.transform.SetSiblingIndex(0); } fill.enabled = k > 0.02f; fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(k, 1); fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
        }
        public Image face; public TextMeshProUGUI label; private Image glow; private Button b; private bool on = true;
        public void Build(string text, float size, Action click, int round)
        {
            face = gameObject.AddComponent<Image>(); face.sprite = Ui.Round(round); face.type = Image.Type.Sliced; face.color = Ui.Field; glow = Ui.Img("glow", transform, Color.white, round); glow.rectTransform.Fill(); b = gameObject.AddComponent<Button>(); b.targetGraphic = glow; b.navigation = new Navigation { mode = Navigation.Mode.None }; var c = b.colors; c.normalColor = c.selectedColor = c.disabledColor = new Color(1, 1, 1, 0); c.highlightedColor = new Color(1, 1, 1, 0.1f); c.pressedColor = new Color(1, 1, 1, 0.2f); c.fadeDuration = 0.08f; b.colors = c;
            act = click; b.onClick.AddListener(() => { if (on && hold <= 0) click(); }); label = Ui.Label("t", transform, text, size, Ui.Text, TextAlignmentOptions.Center, true); label.rectTransform.Fill(8, 0, 8, 0); if (text.Length == 1) label.overflowMode = TextOverflowModes.Overflow; Press.On(this);
        }
        /// <summary>选中只换底色。</summary>
        public void Select(bool sel) { face.color = sel ? new Color(1, 1, 1, 0.18f) : Ui.Field; label.color = sel ? Color.white : Ui.Text; }
        public void Primary(bool can) { on = can; b.interactable = can; face.color = can ? Ui.Green : Ui.Field; label.color = can ? Ui.Ink : Ui.Dim; }
        public void Enable(bool can) { on = can; b.interactable = can; label.color = can ? Ui.Text : Ui.Alpha(Ui.Dim, 0.6f); }
        public RectTransform Rect => (RectTransform)transform;
    }

    /// <summary>滚动数字。</summary>
    internal sealed class Roll : MonoBehaviour
    {
        private TextMeshProUGUI t; private double now, to; /* 别处跟着一起滚的字 */ public Action<double> also { get; set; } private string pre = "", post = ""; private bool fresh = true;
        public static Roll On(TextMeshProUGUI label) { var r = label.gameObject.AddComponent<Roll>(); r.t = label; return r; }
        public void Set(double v, string before = "", string after = "", bool jump = false) { bool same = before == pre && after == post; pre = before; post = after; to = v; if (fresh || jump) { now = v; fresh = false; Paint(); } else if (!same) Paint(); }
        private void Update() { if (now == to) return; now = Math.Abs(to - now) < 1 ? to : now + (to - now) * (1 - Math.Exp(-11 * Time.unscaledDeltaTime)); Paint(); }
        public void Sync() => also?.Invoke(now);
        private void Paint() { t.text = pre + Math.Round(now).ToString("N0") + post; also?.Invoke(now); }
    }

    /// <summary>只画看得见的格子，几百种物品也不卡。</summary>
    internal sealed class Grid : MonoBehaviour
    {
        private ScrollRect scroll; private RectTransform view, body; private readonly List<Card> cards = new List<Card>(); private int count, cols = 1, top = -1; private float cw, ch, gap; private Action<Card, int> bind; private Action<int> click;
        public static Grid Make(Transform parent, float w, float h, float gap, Action<Card, int> bind, Action<int> click)
        { var r = Ui.Node("grid", parent); var g = r.gameObject.AddComponent<Grid>(); g.cw = w; g.ch = h; g.gap = gap; g.bind = bind; g.click = click; g.scroll = List(r, out g.view, out g.body); return g; }
        public static ScrollRect List(RectTransform r, out RectTransform view, out RectTransform body)
        { var bg = r.gameObject.AddComponent<Image>(); bg.color = new Color(0, 0, 0, 0); view = Ui.Node("view", r).Fill(); view.gameObject.AddComponent<RectMask2D>(); body = Ui.Node("body", view); body.anchorMin = new Vector2(0, 1); body.anchorMax = Vector2.one; body.pivot = new Vector2(0.5f, 1); body.sizeDelta = Vector2.zero; var s = r.gameObject.AddComponent<ScrollRect>(); s.viewport = view; s.content = body; s.horizontal = false; s.scrollSensitivity = 60; s.movementType = ScrollRect.MovementType.Clamped; return s; }
        private readonly List<(int first, int n, float y)> lines = new List<(int, int, float)>(); private readonly List<(int at, string text)> parts = new List<(int, string)>(); private readonly List<TextMeshProUGUI> heads = new List<TextMeshProUGUI>(); private const float Head = 42; private float born = -9;
        /// <summary>reset：换了内容，回到顶上，格子错开淡入。groups：从第几个开始是哪一组，每组另起一行，前面放小标题。</summary>
        public void Show(int n, bool reset = false, List<(int at, string text)> groups = null) { count = n; if (reset) { parts.Clear(); if (groups != null) parts.AddRange(groups); body.anchoredPosition = Vector2.zero; scroll.velocity = Vector2.zero; born = Time.unscaledTime; } Fit(); Refresh(); }
        private float k = 1; private float Down => ch * k + gap;
        /// <summary>算出一行放几个，再把格子整体放大一点点，正好铺满一行；然后定好每一行的位置。</summary>
        private void Fit()
        {
            float w = view.rect.width; if (w < 10) return; cols = Mathf.Max(1, Mathf.FloorToInt((w + gap) / (cw + gap))); k = (w - (cols - 1) * gap) / (cols * cw); lines.Clear(); float y = 0;
            for (int g = 0; g < Mathf.Max(1, parts.Count); g++) { int a = parts.Count == 0 ? 0 : parts[g].at, b = g + 1 < parts.Count ? parts[g + 1].at : count; if (parts.Count > 0) { if (g == heads.Count) { var t = Ui.Label("head", body, "", 20, Ui.Dim, TextAlignmentOptions.Left, true); heads.Add(t); } if (g > 0) y += 8; heads[g].text = parts[g].text; heads[g].rectTransform.At(4, y, w - 8, 34); y += Head; } for (; a < b; a += cols) { lines.Add((a, Mathf.Min(cols, b - a), y)); y += Down; } }
            for (int g = 0; g < heads.Count; g++) heads[g].gameObject.SetActive(g < parts.Count && count > 0); body.sizeDelta = new Vector2(0, y); int need = cols * (Mathf.CeilToInt(view.rect.height / Down) + 1); while (cards.Count < need) { var c = Ui.Node("card", body).gameObject.AddComponent<Card>(); c.Build(cw, ch, i => click(i)); cards.Add(c); }
        }
        /// <summary>第几个在 t 秒时有多实。标题跟着它那组的第一件一起出来。</summary>
        private static float In(float t, int i) => Mathf.Clamp01((t + 0.03f - Mathf.Min(i, 24) * 0.01f) / 0.12f);
        public void Refresh() { top = -1; Update(); }
        private void OnRectTransformDimensionsChange() { if (body != null && cards.Count > 0) { Fit(); top = -1; } }
        private void Update()
        {
            if (cards.Count == 0) { if (count > 0) Fit(); if (cards.Count == 0) return; } float t = Time.unscaledTime - born; if (t < 1.2f) { for (int i = 0; i < cards.Count; i++) cards[i].Fade(In(t, i)); for (int g = 0; g < parts.Count; g++) heads[g].alpha = In(t, parts[g].at); } else if (born > 0) { born = -9; foreach (var c in cards) c.Fade(1); foreach (var h in heads) h.alpha = 1; }
            float at = body.anchoredPosition.y; int row = 0; while (row + 1 < lines.Count && lines[row].y + Down <= at) row++; if (row == top) return; top = row; int used = 0;
            for (int l = row; l < lines.Count && used < cards.Count; l++) for (int i = 0; i < lines[l].n && used < cards.Count; i++) { int n = lines[l].first + i; var c = cards[used++]; c.gameObject.SetActive(true); c.index = n; ((RectTransform)c.transform).At(i * (cw * k + gap), lines[l].y, cw, ch); c.transform.localScale = new Vector3(k, k, 1); bind(c, n); }
            for (; used < cards.Count; used++) cards[used].gameObject.SetActive(false);
        }
    }
    internal sealed class Card : MonoBehaviour
    {
        public int index; public Image tint, icon, picked; public TextMeshProUGUI name1, price, note, count;
        public void Build(float w, float h, Action<int> click)
        {
            var bg = gameObject.AddComponent<Image>(); bg.sprite = Ui.Round(12); bg.type = Image.Type.Sliced; bg.color = new Color(0.012f, 0.03f, 0.037f, 0.72f); tint = Ui.Img("tint", transform, Color.clear, 12); tint.rectTransform.Fill(); picked = Ui.Img("picked", transform, new Color(1, 1, 1, 0), 12); picked.rectTransform.Fill(); var glow = Ui.Img("glow", transform, Color.white, 12); glow.rectTransform.Fill();
            icon = Ui.Img("icon", transform, Color.white); icon.preserveAspect = true; icon.rectTransform.At(18, 38, w - 36, h - 38 - 66); name1 = Ui.Label("n", transform, "", 19, Ui.Text); name1.rectTransform.At(12, 8, w - 20, 28); name1.enableAutoSizing = Ui.Zh; name1.fontSizeMin = 14; name1.fontSizeMax = 19; if (!Ui.Zh) { name1.enableWordWrapping = true; name1.fontSize = 16; name1.lineSpacing = -28; name1.alignment = TextAlignmentOptions.TopLeft; name1.margin = Vector4.zero; name1.rectTransform.At(12, 5, w - 20, 46); icon.rectTransform.At(24, 48, w - 48, h - 48 - 66); } /* 英文名长，给两行 */ price = Ui.Label("p", transform, "", 25, Color.white, TextAlignmentOptions.Left, true); price.rectTransform.At(12, h - 60, w - 24, 32); note = Ui.Label("d", transform, "", 18, Ui.Dim); note.rectTransform.At(12, h - 32, w - 24, 26); count = Ui.Label("c", transform, "", 21, Color.white, TextAlignmentOptions.Right, true); count.rectTransform.At(w - 122, h - 92, 112, 28);
            var b = gameObject.AddComponent<Button>(); b.targetGraphic = glow; b.navigation = new Navigation { mode = Navigation.Mode.None }; var c = b.colors; c.normalColor = c.selectedColor = new Color(1, 1, 1, 0); c.highlightedColor = new Color(1, 1, 1, 0.08f); c.pressedColor = new Color(1, 1, 1, 0.16f); c.fadeDuration = 0.08f; b.colors = c; b.onClick.AddListener(() => click(index));
        }
        private CanvasGroup g; private float fade = 1, dim = 1; public void Fade(float a) { fade = a; Alpha(); } /* 没人卖的变淡 */ public void Dim(bool on) { dim = on ? 0.42f : 1; Alpha(); } private void Alpha() { if (g == null) g = gameObject.AddComponent<CanvasGroup>(); g.alpha = fade * dim; }
        public void Paint(Sprite s, Color rare, bool sel) { icon.sprite = s; icon.enabled = s != null; tint.color = Ui.Alpha(rare, 0.055f); picked.color = new Color(1, 1, 1, sel ? 0.16f : 0); }
    }

    /// <summary>七日走势：一条线，下面淡淡铺一层，末端一个点。没有网格。</summary>
    internal sealed class Chart : MaskableGraphic
    {
        private double[] v; private float lo, hi; private float avg; public float Lo => lo; public float Hi => hi;
        public void Set(double[] values) { v = values; lo = (float)v.Min(); hi = (float)v.Max(); avg = (float)v.Average(); float pad = Mathf.Max((hi - lo) * 0.12f, hi * 0.03f); lo -= pad; hi += pad; SetVerticesDirty(); }
        public Vector2 At(int i) { var r = rectTransform.rect; return new Vector2(r.xMin + 6 + (r.width - 14) * i / (v.Length - 1), Y((float)v[i])); } private float Y(float p) { var r = rectTransform.rect; return r.yMin + r.height * (p - lo) / (hi - lo); }
        protected override void OnPopulateMesh(VertexHelper h)
        {
            h.Clear(); if (v == null || v.Length < 2) return; var r = rectTransform.rect; Color line = color, top = Ui.Alpha(color, color.a * 0.16f), none = Ui.Alpha(color, 0); void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd) { int n = h.currentVertCount; h.AddVert(a, ca, Vector2.zero); h.AddVert(b, cb, Vector2.zero); h.AddVert(c, cc, Vector2.zero); h.AddVert(d, cd, Vector2.zero); h.AddTriangle(n, n + 1, n + 2); h.AddTriangle(n, n + 2, n + 3); }
            for (float x = r.xMin; x < r.xMax; x += 18) { float y = Y(avg); var c = new Color(1, 1, 1, 0.13f); Quad(new Vector2(x, y - 1), new Vector2(x, y + 1), new Vector2(Mathf.Min(x + 9, r.xMax), y + 1), new Vector2(Mathf.Min(x + 9, r.xMax), y - 1), c, c, c, c); } // 虚线是七日均价
            for (int i = 0; i + 1 < v.Length; i++) { var a = At(i); var b = At(i + 1); Quad(new Vector2(a.x, r.yMin), a, b, new Vector2(b.x, r.yMin), none, top, top, none); }
            var up = new Vector2[v.Length]; for (int i = 0; i < v.Length; i++) { var d = (At(Mathf.Min(i + 1, v.Length - 1)) - At(Mathf.Max(i - 1, 0))).normalized; up[i] = new Vector2(-d.y, d.x) * 1.8f; } for (int i = 0; i + 1 < v.Length; i++) { var a = At(i); var b = At(i + 1); Quad(a - up[i], a + up[i], b + up[i + 1], b - up[i + 1], line, line, line, line); }
            var o = At(v.Length - 1); int m = h.currentVertCount; h.AddVert(o, Color.white, Vector2.zero); for (int i = 0; i <= 20; i++) h.AddVert(o + new Vector2(Mathf.Cos(i * Mathf.PI / 10), Mathf.Sin(i * Mathf.PI / 10)) * 5.5f, Color.white, Vector2.zero); for (int i = 1; i <= 20; i++) h.AddTriangle(m, m + i, m + i + 1);
        }
    }
}
