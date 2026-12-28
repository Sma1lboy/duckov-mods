using System;
using System.Collections.Generic;
using System.Reflection;
using Duckov;
using Duckov.UI.Animations;
using Motion;
using Saves;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>主菜单和选存档：按钮还是原版的，只换样子、排版，再加上角色立绘和上一局战绩。</summary>
    internal class MenuSkin : MonoBehaviour
    {
        private RectTransform side, card; private RawImage duck; private Image ring; private Texture2D photo; private TextMeshProUGUI head, line, result, value, detail;
        private static readonly Color Ink = new Color(0.02f, 0.09f, 0.07f), Dark = new Color(0.024f, 0.05f, 0.06f, 0.82f);
        private Transform Need(string p) => transform.Find(p) ?? throw new MissingMemberException("主菜单里找不到 " + p);

        private void Awake()
        {
            var main = Need("Menu/MainGroup"); var list = Need("Menu/MainGroup/Layout"); var rows = new[] { "Continue", "Saves", "Mods", "Settings", "Credits", "Btn_Quit", "DeleteData" }; var ts = new Transform[rows.Length]; for (int i = 0; i < rows.Length; i++) ts[i] = Need("Menu/MainGroup/Layout/" + rows[i]);
            if (Ui.Font == null) Ui.Font = Need("Menu/MainGroup/Layout/Continue/Text (TMP)").GetComponent<TextMeshProUGUI>().font;

            var shade = Ui.Img("shade", transform, new Color(0.01f, 0.025f, 0.035f, 0.93f), Ui.Edge); var sr = shade.rectTransform; sr.anchorMin = Vector2.zero; sr.anchorMax = new Vector2(0.62f, 1); sr.offsetMin = sr.offsetMax = Vector2.zero; sr.SetAsFirstSibling();
            side = Ui.Node("side", main).Fill(); side.SetAsFirstSibling();
            ring = Ui.Img("ring", side, new Color(0.56f, 0.86f, 0.84f, 0.75f), Ui.Ring); Right(ring.rectTransform, 700, 136, 500, 125); duck = Ui.Node("duck", side).gameObject.AddComponent<RawImage>(); duck.raycastTarget = false; Right(duck.rectTransform, 645, 80, 610, 871);

            // 标题
            var t0 = Ui.Label("t0", side, "ESCAPE FROM", 26, Ui.Dim); t0.characterSpacing = 14; t0.rectTransform.At(90, 74, 600, 36); var t1 = Ui.Label("t1", side, "DUCKOV", 96, Color.white); t1.fontStyle = FontStyles.Bold; t1.rectTransform.At(86, 98, 700, 112);

            // 上一局战绩
            card = Ui.Img("card", side, Dark).Rounded(16).rectTransform; Right(card, 90, 96, 500, 250); Ui.Outline(card, new Color(0.63f, 0.76f, 0.78f, 0.22f), 16); 
            head = Ui.Label("h", card, "", 24, Ui.Text); head.fontStyle = FontStyles.Bold; head.rectTransform.At(28, 20, 440, 32); line = Ui.Label("s", card, "", 19, Ui.Dim, TextAlignmentOptions.TopRight); line.rectTransform.At(28, 24, 444, 28);
            result = Ui.Label("r", card, "", 22, Ui.Dim); result.rectTransform.At(28, 80, 444, 30); value = Ui.Label("v", card, "", 62, Color.white, TextAlignmentOptions.Left); value.fontStyle = FontStyles.Bold; value.rectTransform.At(26, 110, 446, 76); detail = Ui.Label("d", card, "", 20, Ui.Dim); detail.rectTransform.At(28, 198, 444, 28);

            // 左侧按钮
            var lr = (RectTransform)list; var lg = list.GetComponent<VerticalLayoutGroup>(); lg.spacing = 6; lg.childControlWidth = lg.childControlHeight = true; lg.childForceExpandWidth = lg.childForceExpandHeight = false; lg.childAlignment = TextAnchor.UpperLeft; lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0, 1); lr.anchoredPosition = new Vector2(90, -286);
            // 别的模组加的按钮（本地多人）一起换样子，仍排在它原来跟着的那一行后面
            var extra = new List<(Transform row, Transform after)>(); Transform before = null; foreach (Transform c in list) { if (Array.IndexOf(ts, c) < 0 && c.GetComponent<Button>() != null && c.GetComponent<HorizontalLayoutGroup>() != null) extra.Add((c, before)); before = c; }
            for (int i = 0; i < ts.Length; i++) { ts[i].SetSiblingIndex(i); Row(ts[i], i == 0, rows[i] == "DeleteData"); }
            foreach (var (row, after) in extra) { Row(row, false, false); row.SetSiblingIndex(after != null ? after.GetSiblingIndex() + 1 : 0); }
            // 清除存档又危险又少用，挪到存档槽位页最下面
            var del = ts[ts.Length - 1]; var slots = transform.Find("SaveFileSelection") ?? transform.Find("Menu/SaveFileSelection"); if (slots != null) { del.SetParent(slots, false); var dr = (RectTransform)del; dr.anchorMin = dr.anchorMax = dr.pivot = new Vector2(1, 0); dr.anchoredPosition = new Vector2(-197, 40); dr.sizeDelta = new Vector2(480, 52); }
            foreach (Transform q in list) if (q.GetComponent<Button>() != null) q.gameObject.AddComponent<Ear>(); if (MenuSceneOption.On) MenuScene.Begin();
            options = transform.Find("OptionsPanel") ?? transform.Find("Menu/OptionsPanel"); Saves(transform); Refresh(); Stir(main, list, t0, t1, ring); SavesSystem.OnSetFile += Refresh; SavesSystem.OnSaveDeleted += Refresh; SodaCraft.Localizations.LocalizationManager.OnSetLanguage += Lang;
        }
        private Transform options; private bool optionsOn; private float again;
        private void Update()
        {
            Alive(); if (options == null) return; bool on = options.gameObject.activeInHierarchy; bool late = on && again > 0 && Time.unscaledTime > again;
            if (on == optionsOn && !late) return; again = on && !late ? Time.unscaledTime + 0.8f : 0; optionsOn = on; if (!on) return; // 别的模组会晚一点加选项，补一次
            try { OptionsSkin.Apply(options); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 设置页 " + e.Message); options = null; }
        }

        // ---- 动效 ----
        // 菜单靠左，更深的页从右边来、回右边去：进存档页时菜单往左让开，返回时菜单从左边回来。
        // 战绩卡和立绘在右边，跟着菜单一起进出；换了存档，卡片上的数从旧的滚到新的。
        private readonly Page menu = new Page(0.028f), aside = new Page(0.06f), saves = new Page(0.03f); private readonly List<(FadeGroup g, Body b)> panels = new List<(FadeGroup, Body)>();
        private Transform rowsBox; private int rowCount, slotShown, waitRows = -1; private FadeGroup menuFade, savesFade; private CanvasGroup curtain, menuAlpha; private Roll money; private float moneyTo, moneyWait; private readonly Dictionary<int, (Body row, Body mark)> entries = new Dictionary<int, (Body, Body)>();

        private void Stir(Transform main, Transform list, Component t0, Component t1, Component floor)
        {
            menuFade = main.GetComponent<FadeGroup>(); menuAlpha = main.GetComponent<CanvasGroup>(); // 从标题进来那次，游戏没有调 Show
            curtain = GetComponent<CanvasGroup>(); if (menuFade == null) return; rowsBox = list; slotShown = SavesSystem.CurrentSlot;
            menu.Add(t0, -46, 0); menu.Add(t1, -60, 0); foreach (Transform r in list) AddRow(r); rowCount = list.childCount;
            aside.Add(card, 70, 0, 0.97f); aside.Add(floor, 0, 0, 0.8f); aside.Add(duck, 0, -70, 0.96f).As(Feel.Soft).Around(0.5f, 0);
            // 设置、模组、制作人员：面板从右边滑进来，淡入淡出仍由游戏管
            var opens = typeof(FadeGroupButton).GetField("openOnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var b in list.GetComponentsInChildren<FadeGroupButton>(true)) if (opens?.GetValue(b) is FadeGroup g && g != null && !panels.Exists(p => p.g == g)) panels.Add((g, Body.Of(g).From(80, 0, 0.985f).As(Feel.Soft)));
            var box = transform.Find("SaveFileSelection") ?? transform.Find("Menu/SaveFileSelection"); if (box == null) return; savesFade = box.GetComponent<FadeGroup>(); var rows = box.Find("Layout"); if (savesFade == null || rows == null) { savesFade = null; return; }
            var back = box.Find("Cancel"); if (back != null) { saves.Add(back, -30, 0); Press.On(back, grow: 1.05f, sink: 0.92f); }
            foreach (Transform e in rows)
            {
                var b = saves.Add(e, 90, 0); if (!e.name.StartsWith("SaveFileSelectionEntry") || !int.TryParse(e.name.Substring(e.name.LastIndexOf('_') + 1), out int n)) continue;
                Press.On(e, sink: 0.965f); var mark = e.Find("SelectedIndicatorContainer/Indicator"); entries[n] = (b, mark != null ? Body.Of(mark).From(-26, 0, 0.98f) : null);
            }
            foreach (Transform c in box) if (c != rows && c != back && c.GetComponent<FadeElement>() == null && c.GetComponent<FadeGroup>() == null) saves.Add(c, 60, 0); foreach (var b in box.GetComponentsInChildren<Button>(true)) if (b.name == "MainButton") Press.On(b);
        }
        private void AddRow(Transform r) { if (r.GetComponentInChildren<Button>(true) == null) return; menu.Add(r, -76, 0, 1, 2 + r.GetSiblingIndex()); var b = r.GetComponent<Button>(); if (b != null) Press.On(b, grow: r.GetSiblingIndex() == 0 ? 1.025f : 1.02f); }

        private void LateUpdate()
        {
            if (menuFade == null) return;
            if (rowsBox.childCount != rowCount) { rowCount = rowsBox.childCount; waitRows = 3; } else if (waitRows > 0 && --waitRows == 0) foreach (Transform r in rowsBox) AddRow(r); // 别的模组晚一点才加按钮，等它收拾完再接手
            bool on = !menuFade.IsHidingInProgress && (menuFade.IsShown || menuAlpha != null && menuAlpha.alpha > 0.5f) && (curtain == null || curtain.alpha > 0.2f); if (on && !menu.On) moneyWait = 0.3f; if (moneyWait > 0 && (moneyWait -= Runner.Delta) <= 0 && money != null) money.To(moneyTo, 0.7f); // 卡片到了再滚
            Showing = on; menu.Turn(on); aside.Turn(on, on ? 0.1f : 0); foreach (var (g, b) in panels) if (g != null && g.IsShown != b.Shown) { if (g.IsShown) b.Show(0, false); else b.Hide(); }
            if (savesFade == null) return; int slot = SavesSystem.CurrentSlot; Body last = null;
            if (slot != slotShown) { slotShown = slot; if (saves.On && entries.TryGetValue(slot, out var e)) { last = chosen = e.row; e.row.Bump(0.12f); if (e.mark != null) e.mark.Replay(); } }
            if (savesFade.IsShown && !saves.On) chosen = null; saves.Turn(savesFade.IsShown, 0, last ?? chosen); // 选中的那个最后才走
        }
        private Body chosen;

        private void OnDestroy() { SavesSystem.OnSetFile -= Refresh; SavesSystem.OnSaveDeleted -= Refresh; SodaCraft.Localizations.LocalizationManager.OnSetLanguage -= Lang; if (photo != null) Destroy(photo); }
        private void Lang(SystemLanguage _) => Refresh();
        private static void Right(RectTransform r, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0); r.anchoredPosition = new Vector2(-x, y); r.sizeDelta = new Vector2(w, h); }

        private static void Flat(Transform t)
        {
            foreach (var s in t.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false;
            foreach (var m in t.GetComponentsInChildren<ProceduralImageModifier>(true)) { if (m is UniformModifier u) u.Radius = Ui.R; else if (m is RoundModifier) { var p = m.GetComponent<ProceduralImage>(); DestroyImmediate(m); p.ModifierType = typeof(UniformModifier); } } // 没激活过的图要先拆掉旧的，否则换不上，悬停时会变成药丸形
            foreach (var u in t.GetComponentsInChildren<UniformModifier>(true)) u.Radius = Ui.R;
        }
        private static void Tint(Button b, Color normal, Color over, Color down) { var c = b.colors; c.normalColor = c.selectedColor = c.disabledColor = normal; c.highlightedColor = over; c.pressedColor = down; c.colorMultiplier = 1; b.colors = c; }

        private static void Row(Transform t, bool primary, bool danger)
        {
            Flat(t); var b = t.GetComponent<Button>(); var white = new Color(1, 1, 1, 0.07f); Tint(b, primary ? new Color(0.1f, 0.72f, 0.48f, 0.94f) : new Color(1, 1, 1, 0), primary ? Ui.Green : white, primary ? Color.Lerp(Ui.Green, Color.black, 0.2f) : white);
            float h = primary ? 72 : danger ? 48 : 60; var le = t.GetComponent<LayoutElement>() ?? t.gameObject.AddComponent<LayoutElement>(); le.minWidth = le.preferredWidth = primary ? 480 : 440; le.minHeight = le.preferredHeight = h; le.flexibleWidth = le.flexibleHeight = 0;
            var g = t.GetComponent<HorizontalLayoutGroup>(); g.padding = new RectOffset(primary ? 26 : 22, 20, 0, 0); g.spacing = 18; g.childAlignment = TextAnchor.MiddleLeft; g.childControlWidth = g.childControlHeight = true; g.childForceExpandWidth = g.childForceExpandHeight = false;
            var ink = primary ? Ink : danger ? new Color(0.85f, 0.42f, 0.38f) : Ui.Text; float size = primary ? 34 : danger ? 24 : 30, icon = primary ? 32 : danger ? 26 : 30;
            foreach (Transform c in t)
            {
                if (c.name == "Hovering") { Hover(c, primary); continue; }
                if (c.name == "Image" && c.GetComponent<ProceduralImage>() != null) { c.GetComponent<Graphic>().color = Color.clear; var hv = c.Find("Hovering"); if (hv != null) Hover(hv, primary); continue; }
                if (c.name == "Image") { var e = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>(); e.minWidth = e.preferredWidth = e.minHeight = e.preferredHeight = icon; var im = c.GetComponent<Image>(); im.preserveAspect = true; im.color = primary ? Ink : danger ? ink : Ui.Dim; }
                if (c.name == "Text (TMP)") { var x = c.GetComponent<TextMeshProUGUI>(); x.enableAutoSizing = false; if (x.font != null) x.fontSharedMaterial = x.font.material; /* 原版带描边和黑影 */ foreach (var sh in x.GetComponents<Shadow>()) sh.enabled = false; x.fontSize = size; x.color = ink; x.alignment = TextAlignmentOptions.Left; x.enableWordWrapping = false; if (primary) x.fontStyle = FontStyles.Bold; }
            }
        }
        private static void Hover(Transform h, bool primary)
        { h.GetComponent<Graphic>().color = primary ? new Color(1, 1, 1, 0.12f) : new Color(1, 1, 1, 0.14f); }

        /// <summary>选存档页。缺了不影响主菜单。</summary>
        private static void Saves(Transform root)
        {
            var list = root.Find("SaveFileSelection/Layout") ?? root.Find("Menu/SaveFileSelection/Layout"); if (list == null) return; Flat(list.parent);
            foreach (Transform e in list)
            {
                if (!e.name.StartsWith("SaveFileSelectionEntry")) continue; e.GetComponent<Graphic>().color = Dark; Ui.Outline(e, new Color(0.63f, 0.76f, 0.78f, 0.24f));
                var on = e.Find("SelectedIndicatorContainer/Indicator"); if (on != null) { on.GetComponent<Graphic>().color = new Color(0.07f, 0.42f, 0.29f, 0.95f); }
                if (on != null) { on.GetComponent<RectTransform>().offsetMin = on.GetComponent<RectTransform>().offsetMax = Vector2.zero; foreach (var p in e.GetComponentsInChildren<ProceduralImage>(true)) if (p.BorderWidth > 0) p.color = Color.clear; } var info = e.Find("Info"); if (info != null) info.GetComponent<Graphic>().color = Color.clear;
            }
            foreach (var g in list.parent.GetComponentsInChildren<Graphic>(true)) if (g.name == "MainButton") { g.color = Dark; Ui.Outline(g.transform, new Color(0.63f, 0.76f, 0.78f, 0.24f)); }
            var back = list.parent.Find("Cancel"); if (back != null) back.GetComponent<Graphic>().color = Dark;
        }

        private TextMeshProUGUI cont;
        /// <summary>「继续」下面那行：上一局在哪、身上值多少、连着撤出几局。</summary>
        private void Line()
        {
            if (cont == null) { var row = transform.Find("Menu/MainGroup/Layout/Continue"); var le = row.GetComponent<LayoutElement>(); le.minHeight = le.preferredHeight = 112; cont = Ui.Label("cont", row, "", 25, new Color(0.01f, 0.09f, 0.07f), TextAlignmentOptions.Left); cont.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; cont.overflowMode = TextOverflowModes.Ellipsis; cont.enableWordWrapping = false; cont.enableAutoSizing = true; cont.fontSizeMin = 16; cont.fontSizeMax = 25; /* 英文长，缩一点也要写全 */ cont.fontStyle = FontStyles.Bold; var c = cont.rectTransform; c.anchorMin = Vector2.zero; c.anchorMax = new Vector2(1, 0); c.pivot = new Vector2(0, 0); c.anchoredPosition = new Vector2(28, 10); c.sizeDelta = new Vector2(-40, 42); }
            string s = RaidLog.Summary(); cont.text = s; var t = transform.Find("Menu/MainGroup/Layout/Continue/Text (TMP)").GetComponent<TextMeshProUGUI>(); var icon = transform.Find("Menu/MainGroup/Layout/Continue/Image"); t.margin = Vector4.zero; var g = t.transform.parent.GetComponent<HorizontalLayoutGroup>(); g.padding = new RectOffset(26, 20, 0, s == "" ? 0 : 40); var h = transform.Find("Menu/MainGroup/Layout/Continue").GetComponent<LayoutElement>(); h.minHeight = h.preferredHeight = s == "" ? 72 : 112;
        }
        /// <summary>背景换成活的场景之后，右边的立绘和战绩卡就不要了。</summary>
        private class Ear : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler { public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => MenuScene.Hear(); }
        private void Alive() { if (MenuSceneOption.On != (MenuScene.I != null) && !failed) { if (MenuSceneOption.On) { MenuScene.Begin(); failed = true; } else { MenuScene.I.Undo(); Destroy(MenuScene.I.gameObject); } } if (!MenuSceneOption.On) failed = false; bool on = MenuScene.I != null && !MenuScene.I.Broken; if (on == alive) return; alive = on; foreach (var g in new Component[] { card, ring, duck }) if (g != null) g.gameObject.SetActive(!on); }
        private bool alive, failed; public static bool Showing { get; private set; }
        private void Refresh()
        {
            try { Line(); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 继续那一行 " + e.Message); }
            if (photo != null) Destroy(photo); photo = RaidLog.Portrait(); duck.texture = photo; duck.enabled = ring.enabled = photo != null; var r = RaidLog.Last(); int n = SavesSystem.CurrentSlot;
            head.text = Ui.L("存档 ", "Save ") + n + (r != null && r.level > 0 ? "   Lv." + r.level : ""); line.text = r != null ? r.when : "";
            if (r == null) { result.text = Ui.L("上一局", "Last raid"); money = null; value.text = "—"; value.color = Ui.Dim; detail.text = Ui.L("还没有行动记录", "No raids recorded yet"); return; }
            result.text = (r.dead ? Ui.L("上一局  阵亡，保住", "Last raid: died, kept") : Ui.L("上一局  成功撤离，带出", "Last raid: extracted with")); moneyTo = r.value; if (money == null) { money = new Roll(value); money.Set(0); } if (menu.On && moneyWait <= 0) { money.To(moneyTo, 0.6f); Body.Of(card).Bump(0.06f); } value.color = r.dead ? new Color(1f, 0.55f, 0.48f) : Color.white;
            detail.text = r.map + "  ·  " + Ui.L("击杀 ", "Kills ") + r.kills + "  ·  " + RaidLog.Clock(r.seconds);
        }
    }
}
