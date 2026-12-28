using System;
using System.Collections.Generic;
using Duckov.Options.UI;
using Duckov.UI.Animations;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>暂停菜单：按钮还是原版的，只换样子、排版。设置页交给 OptionsSkin，每次打开时重刷一遍。</summary>
    internal class PauseSkin : MonoBehaviour
    {
        // 画布是 2560x1440，主菜单是 1920x1080，尺寸按 1.33 放大；行宽 470 是为了不压到 x=528 的设置面板
        private const float S = 1.333f, Left = 52, RowW = 470;
        private static readonly Color Ink = new Color(0.02f, 0.09f, 0.07f), Red = new Color(0.85f, 0.42f, 0.38f), ChipBg = new Color(0.024f, 0.05f, 0.06f, 0.86f);
        private RectTransform options; private bool wasOn, warned; private float again;
        private Transform Need(string p) => transform.Find(p) ?? throw new MissingMemberException("暂停菜单里找不到 " + p);

        private void Awake()
        {
            // 先把要用的节点全找出来，缺一个就抛，原版菜单原样保留
            var layout = Need("Layout"); var title = Need("Layout/Title"); var recover = Need("Layout/Btn_RecoverPlayerPos"); var panel = Need("OptionsPanel");
            var tt = title.GetComponent<TextMeshProUGUI>() ?? throw new MissingMemberException("暂停菜单的 Title 不是文字");
            var lg = layout.GetComponent<VerticalLayoutGroup>() ?? throw new MissingMemberException("暂停菜单的 Layout 没有 VerticalLayoutGroup");
            if (recover.GetComponent<Button>() == null || recover.GetComponent<HorizontalLayoutGroup>() == null) throw new MissingMemberException("Btn_RecoverPlayerPos 结构变了");
            var rows = new List<Transform>();
            foreach (Transform c in layout)
            {
                if (c == recover || c.GetComponent<Button>() == null) continue;
                if (c.GetComponent<HorizontalLayoutGroup>() == null) throw new MissingMemberException("暂停菜单按钮缺 HorizontalLayoutGroup: " + c.name);
                rows.Add(c);
            }
            if (rows.Count < 4) throw new MissingMemberException("暂停菜单按钮不足 4 个");
            Transform warn = null; int n = 0; foreach (Transform c in recover) if (c.name == "Text (TMP)" && c.GetComponent<TextMeshProUGUI>() != null) { n++; warn = c; }
            if (n < 2) throw new MissingMemberException("Get Unstuck 下面的警告文字不见了");
            var warnText = warn.GetComponent<TextMeshProUGUI>(); var space = layout.Find("Space"); var survey = transform.Find("Questionnaire"); var mail = transform.Find("EmailOrOfficialWebsite");
            options = (RectTransform)panel;
            if (Ui.Font == null) Ui.Font = tt.font;

            var shade = Ui.Img("shade", transform, new Color(0.01f, 0.025f, 0.035f, 0.93f), Ui.Edge); var sr = shade.rectTransform; sr.anchorMin = Vector2.zero; sr.anchorMax = new Vector2(0.62f, 1); sr.offsetMin = sr.offsetMax = Vector2.zero; sr.SetAsFirstSibling();

            // 列表整体
            var lr = (RectTransform)layout; lg.spacing = 8; lg.childControlWidth = lg.childControlHeight = true; lg.childForceExpandWidth = lg.childForceExpandHeight = false; lg.childAlignment = TextAnchor.UpperLeft;
            var fit = layout.GetComponent<ContentSizeFitter>(); if (fit != null) fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            lr.anchorMin = lr.anchorMax = new Vector2(0, 0.5f); lr.pivot = new Vector2(0, 0.5f); lr.anchoredPosition = new Vector2(Left, 0);
            Flat(layout);

            // 标题和一排小绿块
            tt.fontSize = 96 * S; tt.fontStyle = FontStyles.Bold; tt.color = Color.white; tt.alignment = TextAlignmentOptions.BottomLeft; tt.enableAutoSizing = false; tt.enableWordWrapping = false; tt.margin = new Vector4(0, 0, 0, 44);
            var tl = title.GetComponent<LayoutElement>() ?? title.gameObject.AddComponent<LayoutElement>(); tl.minWidth = tl.preferredWidth = RowW; tl.minHeight = tl.preferredHeight = 210; tl.flexibleWidth = tl.flexibleHeight = 0;

            for (int i = 0; i < rows.Count; i++) Row(rows[i], i == 0, false, null);
            Row(recover, false, true, warn);
            if (space != null) { var sl = space.GetComponent<LayoutElement>(); if (sl != null) sl.minHeight = sl.preferredHeight = 70; }

            // 警告文字挂在按钮下面，不接收点击（原版点到它也会触发按钮）
            warnText.enableAutoSizing = false; warnText.fontSize = 20 * S; warnText.color = new Color(0.78f, 0.45f, 0.42f, 0.9f); warnText.alignment = TextAlignmentOptions.TopLeft; warnText.enableWordWrapping = true; warnText.raycastTarget = false;
            var wl = warn.GetComponent<LayoutElement>() ?? warn.gameObject.AddComponent<LayoutElement>(); wl.ignoreLayout = true;
            var wr = (RectTransform)warn; wr.anchorMin = wr.anchorMax = new Vector2(0, 0); wr.pivot = new Vector2(0, 1); wr.anchoredPosition = new Vector2(29, -10); wr.sizeDelta = new Vector2(RowW - 40, 90);

            // 左下角的问卷、邮箱：只压平加深
            Chip(survey); Chip(mail);

            // 动效：一行行从左边进来，不等，出现就能点；设置面板从列表那边滑出来
            fade = GetComponent<FadeGroup>(); if (fade == null) return; page.Add(title, -60, 0); foreach (Transform c in layout) if (c != title && c.GetComponent<Button>() != null) { page.Add(c, -76, 0); Press.On(c, c.Find("Image/Hovering")?.GetComponent<Graphic>()); }
            foreach (var c in new[] { survey, mail }) if (c != null) page.Add(c, 0, -30); optionsFade = panel.GetComponent<FadeGroup>(); optionsBody = Body.Of(panel).From(-70, 0, 0.985f).As(Feel.Soft);
        }

        private readonly Page page = new Page(0.02f); private FadeGroup fade, optionsFade; private Body optionsBody;
        private void LateUpdate()
        {
            if (fade == null) return; page.Turn(fade.IsShown); if (optionsFade != null && optionsFade.IsShown != optionsBody.Shown) { if (optionsFade.IsShown) optionsBody.Show(0, false); else optionsBody.Hide(); }
        }

        private void Update()
        {
            try
            {
                bool on = options.gameObject.activeInHierarchy;
                if (on)
                {
                    if (!wasOn) { OptionsSkin.Apply(options); again = Time.unscaledTime + 0.8f; }
                    else if (again > 0 && Time.unscaledTime >= again) { again = 0; OptionsSkin.Apply(options); } // 其他模组可能晚一点才加标签和选项
                }
                wasOn = on;
            }
            catch (Exception e) { if (!warned) { warned = true; Debug.LogWarning("[TacticalLootUI] 设置页换肤失败: " + e.Message); } }
        }

        private static void Flat(Transform t)
        {
            foreach (var s in t.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false;
            foreach (var m in t.GetComponentsInChildren<ProceduralImageModifier>(true)) { if (m is UniformModifier u) u.Radius = Ui.R; else if (m is RoundModifier) m.GetComponent<ProceduralImage>().ModifierType = typeof(UniformModifier); }
            foreach (var u in t.GetComponentsInChildren<UniformModifier>(true)) u.Radius = Ui.R;
        }
        private static void Tint(Button b, Color normal, Color over, Color down) { var c = b.colors; c.normalColor = c.selectedColor = c.disabledColor = normal; c.highlightedColor = over; c.pressedColor = down; c.colorMultiplier = 1; b.colors = c; }

        /// <summary>原版的底色在子节点 Image 上，根节点是透明的：主按钮把 Image 染成绿色，其余清空，悬停时亮条。</summary>
        private static void Row(Transform t, bool primary, bool danger, Transform skip)
        {
            Flat(t); Tint(t.GetComponent<Button>(), Color.white, Color.white, new Color(0.85f, 0.85f, 0.85f, 1));
            var rg = t.GetComponent<Graphic>(); if (rg != null && rg.color.a > 0.01f) rg.color = Color.clear;
            float h = (primary ? 92 : danger ? 48 : 62) * S; var le = t.GetComponent<LayoutElement>() ?? t.gameObject.AddComponent<LayoutElement>(); le.minWidth = le.preferredWidth = RowW; le.minHeight = le.preferredHeight = h; le.flexibleWidth = le.flexibleHeight = 0;
            var g = t.GetComponent<HorizontalLayoutGroup>(); g.padding = new RectOffset((int)((primary ? 26 : 22) * S), (int)(20 * S), 0, 0); g.spacing = (int)(18 * S); g.childAlignment = TextAnchor.MiddleLeft; g.childControlWidth = g.childControlHeight = true; g.childForceExpandWidth = g.childForceExpandHeight = false;
            var ink = primary ? Ink : danger ? Red : Ui.Text; float size = (primary ? 36 : danger ? 22 : 31) * S;
            foreach (Transform c in t)
            {
                if (c == skip) continue;
                if (c.name == "Hovering") { Hover(c, primary, danger); continue; }
                if (c.name == "Image" && c.GetComponent<ProceduralImage>() != null) { c.GetComponent<Graphic>().color = primary ? Ui.Green : Color.clear; var hv = c.Find("Hovering"); if (hv != null) Hover(hv, primary, danger); continue; }
                if (c.name == "Text (TMP)") { var x = c.GetComponent<TextMeshProUGUI>(); if (x == null) continue; x.enableAutoSizing = false; x.fontSize = size; x.color = ink; x.alignment = TextAlignmentOptions.Left; x.enableWordWrapping = false; if (primary) x.fontStyle = FontStyles.Bold; }
            }
        }
        private static void Hover(Transform h, bool primary, bool danger)
        {
            var gr = h.GetComponent<Graphic>(); if (gr != null) gr.color = primary ? new Color(1, 1, 1, 0.12f) : danger ? Ui.Alpha(Red, 0.16f) : new Color(1, 1, 1, 0.14f);
        }

        /// <summary>左下角的小条：去圆角和阴影，底色压暗，图标不动。</summary>
        private static void Chip(Transform t)
        {
            if (t == null) return;
            foreach (var s in t.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false;
            foreach (var im in t.GetComponentsInChildren<Image>(true))
            {
                if (im.sprite == null || im.sprite.name != "Rect16") continue;
                im.sprite = null; im.color = im.name == "Hovering" ? new Color(1, 1, 1, 0.06f) : ChipBg;
            }
        }
    }

    /// <summary>设置面板换肤：主菜单和暂停菜单里的 OptionsPanel 通用。按当前颜色映射，能重复调用，中性色不动。</summary>
    internal static class OptionsSkin
    {
        private static readonly Color Row = new Color(0.035f, 0.075f, 0.09f, 0.8f), Group = new Color(0.02f, 0.045f, 0.055f, 0.6f), Tab = new Color(0.02f, 0.05f, 0.06f, 0.7f),
            Field = new Color(0.1f, 0.17f, 0.19f, 1), Track = new Color(0.02f, 0.05f, 0.06f, 0.85f), Diff = new Color(0.05f, 0.17f, 0.13f, 0.9f), On = new Color(0.07f, 0.42f, 0.29f, 0.9f);

        public static void Apply(Transform panel)
        {
            if (panel == null) return;
            try
            {
                OurOptions.Ensure(panel); Flat(panel); Paint(panel); Sliders(panel); Scrollbars(panel); Toggles(panel); Inputs(panel); Lift(panel); OptionsMotion.On(panel);
                var rule = panel.Find("RuleIndexDisplay"); // 难度标签：原版是白底
                if (rule != null) foreach (var g in rule.GetComponentsInChildren<Graphic>(true)) { if (g is TextMeshProUGUI n) { if (n.name == "Name") n.color = Ui.Green; } else if (g.transform != rule) g.color = new Color(1, 1, 1, 0.08f); }
            }
            catch (Exception e) { Debug.LogWarning("[TacticalLootUI] OptionsSkin: " + e.Message); }
        }

        private static void Flat(Transform t)
        {
            foreach (var s in t.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false;
            foreach (var s in t.GetComponentsInChildren<Shadow>(true)) s.enabled = false;
            foreach (var m in t.GetComponentsInChildren<ProceduralImageModifier>(true))
            {
                if (m is UniformModifier u) u.Radius = Ui.R; else if (m is OnlyOneEdgeModifier e) e.Radius = Ui.R;
                else if (m is RoundModifier) m.GetComponent<ProceduralImage>().ModifierType = typeof(UniformModifier);
            }
            foreach (var u in t.GetComponentsInChildren<UniformModifier>(true)) u.Radius = Ui.R;
        }

        private static bool Is(Color c, int hex, float tol = 0.03f) => Mathf.Abs(c.r - (hex >> 16) / 255f) < tol && Mathf.Abs(c.g - (hex >> 8 & 255) / 255f) < tol && Mathf.Abs(c.b - (hex & 255) / 255f) < tol;
        private static Color Keep(Color src, Color dst) { dst.a = src.a; return dst; }
        private static bool Bluish(Color c) { Color.RGBToHSV(c, out var h, out var s, out var v); return h > 0.5f && h < 0.66f && s > 0.3f && v > 0.35f; }
        private static float Value(Color c) { Color.RGBToHSV(c, out _, out _, out var v); return v; }

        /// <summary>按当前颜色映射。Mask 和 Viewport 一律不碰，否则遮罩会坏。</summary>
        private static void Paint(Transform panel)
        {
            foreach (var g in panel.GetComponentsInChildren<Graphic>(true))
            {
                if (g == null || g.GetComponent<Mask>() != null || g.GetType().Name == "TranslucentImage") continue;
                var c = g.color;
                if (g is TextMeshProUGUI)
                {
                    if (Is(c, 0x627380)) g.color = Keep(c, Ui.Text);
                    else if (Is(c, 0x5C707B)) g.color = Keep(c, Ui.Green);
                    else if (Is(c, 0x323232) && c.a < 0.9f) g.color = Ui.Alpha(Ui.Dim, 0.55f);
                    else if (Bluish(c)) g.color = Keep(c, Ui.Text);
                    continue;
                }
                bool edge = g.GetComponent<OnlyOneEdgeModifier>() != null;
                if (Is(c, 0x51BBFF))
                {
                    if (!edge) g.color = Row;
                    else if (g.GetComponentInParent<OptionsPanel_TabButton>(true) != null) { g.color = On; }
                    else g.color = Color.clear; // 标签栏下面的横线不要
                }
                else if (Is(c, 0x3978A1)) g.color = Tab;
                else if (Is(c, 0xDCF2FF)) g.color = Keep(c, Field);
                else if (Is(c, 0x446D80)) g.color = Group;
                else if (Is(c, 0x32CFCF)) g.color = Diff;
                else if (Is(c, 0x69A7C4)) g.color = Track;
                else if (Is(c, 0x31688C) || Is(c, 0x75A2AB)) g.color = Keep(c, new Color(0.63f, 0.76f, 0.78f));
                else if (Is(c, 0x20A0C3)) g.color = Keep(c, Ui.Green);
                else if (Bluish(c)) g.color = g is ProceduralImage ? (Fill(g) ? Keep(c, Ui.Green) : Row) : Keep(c, Ui.Green);
            }
        }
        private static bool Fill(Graphic g) { var s = g.GetComponentInParent<Slider>(true); return s != null && s.fillRect == g.rectTransform; }

        private static void Sliders(Transform panel)
        {
            foreach (var s in panel.GetComponentsInChildren<Slider>(true))
            {
                var f = s.fillRect != null ? s.fillRect.GetComponent<Graphic>() : null; if (f != null) f.color = Ui.Green;
                var bg = s.transform.Find("Background"); var b = bg != null ? bg.GetComponent<Graphic>() : null; if (b != null && b.color.a > 0.3f && Value(b.color) > 0.6f) b.color = Track;
            }
        }

        private static void Scrollbars(Transform panel)
        {
            foreach (var s in panel.GetComponentsInChildren<Scrollbar>(true))
            {
                var t = s.GetComponent<Graphic>(); if (t != null && t.color.a > 0.4f && Value(t.color) > 0.6f && t.GetComponent<Mask>() == null) t.color = Track;
                var h = s.handleRect != null ? s.handleRect.GetComponent<Graphic>() : null; if (h != null && Is(h.color, 0xFFFFFF, 0.04f)) h.color = Ui.Dim;
            }
        }

        private static void Toggles(Transform panel)
        {
            foreach (var t in panel.GetComponentsInChildren<Toggle>(true)) if (t.graphic is Image && Is(t.graphic.color, 0x4B4B4B)) t.graphic.color = Ui.Green;
        }

        private static void Inputs(Transform panel)
        {
            foreach (var f in panel.GetComponentsInChildren<TMP_InputField>(true)) { f.selectionColor = new Color(Ui.Green.r, Ui.Green.g, Ui.Green.b, 0.35f); f.customCaretColor = true; f.caretColor = Ui.Green; }
        }

        /// <summary>深色底上，原来的悬停色（乘法着色）看不出来，所以平时压暗一点、悬停回到原色。</summary>
        private static void Lift(Transform panel)
        {
            foreach (var s in panel.GetComponentsInChildren<Selectable>(true))
            {
                if (s is Slider || s is Scrollbar || s.transition != Selectable.Transition.ColorTint || s.targetGraphic == null) continue;
                var c = s.targetGraphic.color; if (c.a < 0.3f || Value(c) > 0.35f) continue;
                var cb = s.colors; cb.normalColor = new Color(0.82f, 0.82f, 0.82f, 1); cb.highlightedColor = Color.white; cb.pressedColor = new Color(0.62f, 0.62f, 0.62f, 1); cb.selectedColor = new Color(0.9f, 0.9f, 0.9f, 1); cb.colorMultiplier = 1; s.colors = cb;
            }
        }
    }
}
