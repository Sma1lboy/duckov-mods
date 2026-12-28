using System;
using System.Collections.Generic;
using Duckov.Economy.UI;
using Duckov.UI;
using Duckov.UI.Animations;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>
    /// 把原版界面排进一格画面。原版按 2560×1440 贴边拉伸，这里把根框改成这一格的大小，再按界面真正需要的宽高缩放，所以字不会跟着整屏缩小。
    /// 商店和任务另外重排。改过的地方都记下来，关闭时照原样还回去。
    /// </summary>
    internal static class Layout
    {
        /// <summary>各界面排得下的最小宽高（画布单位）。没列出的按整屏缩。</summary>
        private static readonly Dictionary<string, Vector2> need = new Dictionary<string, Vector2>
        {
            ["StockShopView"] = new Vector2(1280, 800), ["QuestGiverView"] = new Vector2(1280, 840), ["QuestView"] = new Vector2(1280, 840), ["CraftView"] = new Vector2(1740, 960), ["ItemRepairView"] = new Vector2(1440, 1180), ["ItemDecomposeView"] = new Vector2(1530, 900),
            ["PerkTreeView"] = new Vector2(1700, 1000), ["MapSelectionView"] = new Vector2(1400, 1180), ["MiniMapView"] = new Vector2(1280, 720), ["StorageDock"] = new Vector2(1520, 900), ["ItemCustomizeSelectionView"] = new Vector2(1460, 900), ["ItemCustomizeView"] = new Vector2(1900, 1100),
            ["FormulasRegisterView"] = new Vector2(1480, 960), ["MasterKeysRegisterView"] = new Vector2(1480, 960), ["FormulasIndexView"] = new Vector2(1440, 900), ["MasterKeysView"] = new Vector2(1440, 900), ["NoteIndexView"] = new Vector2(1740, 1000), ["BlackMarketView"] = new Vector2(2000, 1200),
            ["SleepView"] = new Vector2(900, 700), ["EndowmentSelectionPanel"] = new Vector2(1900, 1100), ["BitcoinMinerView"] = new Vector2(1600, 1100), ["ATMView"] = new Vector2(1360, 1040), ["MarketView"] = new Vector2(1280, 900), ["SellView"] = new Vector2(700, 720),
        };
        private const float MinFont = 19;
        private static readonly List<Action> undo = new List<Action>(); private static readonly HashSet<Transform> framed = new HashSet<Transform>(); private static readonly HashSet<TextMeshProUGUI> texts = new HashSet<TextMeshProUGUI>();
        private static RectTransform canvas; private static View view; private static Rect cell; private static Vector2 full; private static float nextText; private static bool tall; private static Action side, fit;
        public static float Scale { get; private set; }
        public static bool Active => undo.Count > 0;
        /// <summary>详情盖住了对面一栏时，返回键先收起详情。</summary>
        public static bool Back() { if (side == null || !(view is StockShopView s) || s.GetSelection() == null && ItemUIUtilities.SelectedItemDisplay == null) return false; ItemUIUtilities.Select(null); s.SetSelection(null); return true; }

        public static void Apply(View v, Rect r)
        {
            Clear(); var c = v.GetComponentInParent<Canvas>(true); if (c == null) return; canvas = (RectTransform)c.rootCanvas.transform; view = v; cell = r; full = canvas.rect.size; var room = full * r.size; tall = room.y > room.x;
            var n = need.TryGetValue(v.GetType().Name, out var q) ? q : full; Scale = Mathf.Min(1, room.x / n.x, room.y / n.y); Frame();
            try { if (v is StockShopView) Shop(); else if (v is Duckov.Quests.UI.QuestGiverView || v is Duckov.Quests.UI.QuestView) Quest(); else if (v is ItemCustomizeSelectionView) PickGun(); else if (v is NoteIndexView || v is FormulasIndexView || v is Duckov.MasterKeys.UI.MasterKeysView) Tight(); } catch (Exception e) { Debug.LogError("[LocalCoop] 界面重排 " + v.GetType().Name + "：" + e); }
            nextText = 0; Tick();
        }
        public static bool Clear()
        {
            bool had = undo.Count > 0; for (int i = undo.Count - 1; i >= 0; i--) try { undo[i](); } catch (MissingReferenceException) { } undo.Clear(); framed.Clear(); texts.Clear(); side = fit = null; view = null; canvas = null; return had;
        }
        public static void Tick() { if (canvas == null || view == null) return; Frame(); side?.Invoke(); fit?.Invoke(); if (Time.unscaledTime < nextText) return; nextText = Time.unscaledTime + 0.15f; Read(); }

        // ---- 工具：改之前先记原样 ----
        private static void Keep(RectTransform t)
        { var (a, b, p, d, v, s) = (t.anchorMin, t.anchorMax, t.anchoredPosition3D, t.sizeDelta, t.pivot, t.localScale); undo.Add(() => { if (t == null) return; t.anchorMin = a; t.anchorMax = b; t.pivot = v; t.anchoredPosition3D = p; t.sizeDelta = d; t.localScale = s; }); }
        private static void Field(object o, string name, object value) { var f = AccessTools.Field(o.GetType(), name); var old = f.GetValue(o); undo.Add(() => f.SetValue(o, old)); f.SetValue(o, value); }
        private static RectTransform At(Transform root, string path) { var t = root.Find(path) as RectTransform; if (t == null) throw new Exception("找不到 " + path); return t; }
        /// <summary>放到父框左上角量起的一块地方。</summary>
        private static void Put(RectTransform t, float x, float y, float w, float h) { t.anchorMin = t.anchorMax = new Vector2(0, 1); t.pivot = new Vector2(0, 1); t.anchoredPosition = new Vector2(x, -y); t.sizeDelta = new Vector2(w, h); }
        /// <summary>滚动框最高多高。</summary>
        private static void Limit(RectTransform root, float h) { foreach (var s in root.GetComponentsInChildren<ScrollViewMaxHeight>(true)) { Field(s, "useTargetParentSize", false); Field(s, "maxHeight", h); } }

        /// <summary>画布下每一项都换到这一格里：拉伸的改大小，其余的挪位置。提示框、右键菜单也在内。</summary>
        private static void Frame()
        {
            foreach (Transform k in canvas)
            {
                if (!(k is RectTransform t) || !framed.Add(k)) continue; Keep(t); bool sx = t.anchorMin.x != t.anchorMax.x, sy = t.anchorMin.y != t.anchorMax.y; var room = full * cell.size / Scale; var mid = (cell.center - Vector2.one * 0.5f) * full; var p = (Vector2)t.localPosition;
                t.sizeDelta += new Vector2(sx ? room.x - full.x : 0, sy ? room.y - full.y : 0); t.localScale *= Scale; t.localPosition = new Vector3(mid.x + p.x * (sx ? Scale : cell.width), mid.y + p.y * (sy ? Scale : cell.height), t.localPosition.z);
            }
        }
        /// <summary>缩完还比物品面板小的字，抬到一样大。</summary>
        private static void Read()
        {
            if (Scale <= 0.55f) return; float unit = canvas.lossyScale.x;
            foreach (var t in view.GetComponentsInChildren<TextMeshProUGUI>()) { float min = MinFont * unit / Mathf.Max(0.0001f, t.transform.lossyScale.x); if (t.fontSize * t.transform.localScale.x < 8 || t.transform.localScale.x < 0.3f) continue; if (t.fontSize >= min - 0.1f || t.fontSize < 8 || !texts.Add(t)) continue; var (s, a, w, o) = (t.fontSize, t.enableAutoSizing, t.enableWordWrapping, t.overflowMode); undo.Add(() => { if (t != null) { t.enableAutoSizing = a; t.fontSize = s; t.enableWordWrapping = w; t.overflowMode = o; } }); if (t.textInfo != null && t.textInfo.lineCount <= 1 && t.rectTransform.rect.height < min * 2) { t.enableWordWrapping = false; if (t.overflowMode == TextOverflowModes.Overflow && t.rectTransform.rect.width > 30) t.overflowMode = TextOverflowModes.Ellipsis; } t.enableAutoSizing = false; t.fontSize = min; }
        }

        // ---- 商店：两人时货架在上，背包和详情在下；四格时背包和货架并排，详情盖住对面那栏 ----
        private static void Shop()
        {
            var shop = (StockShopView)view; var body = At(view.transform, "Content"); RectTransform self = At(body, "SelfStuff"), goods = At(body, "MerchantStuff"), more = At(view.transform, "ItemDetails"), info = At(more, "Panel"), shelf = At(goods, "Content"), title = At(view.transform, "Text (TMP)"); foreach (var t in new[] { body, more, self, goods, info, shelf, title }) Keep(t); var room = full * cell.size / Scale; const float M = 20;
            body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one; body.offsetMin = Vector2.one * M; body.offsetMax = Vector2.one * -M; more.anchorMin = Vector2.zero; more.anchorMax = Vector2.one; more.offsetMin = body.offsetMin; more.offsetMax = body.offsetMax; float w = room.x - M * 2, h = room.y - M * 2; title.gameObject.SetActive(false); undo.Add(() => { if (title != null) title.gameObject.SetActive(true); });
            if (tall)
            {
                float top = Mathf.Round(h * 0.44f), low = h - top - M; Put(goods, 0, 0, w, top); shelf.sizeDelta = new Vector2(w, shelf.sizeDelta.y); Limit(goods, top - 176); Put(self, 0, top + M, 640, low); Limit(self, low - 92); Place(info, 640 + M, top + M + 26, w - 640 - M); Short(info, low - 26);
            }
            else
            {
                float gw = w - 640 - M; Put(self, 0, 0, 640, h); Limit(self, h - 92); Put(goods, 640 + M, 0, gw, h); shelf.sizeDelta = new Vector2(gw, shelf.sizeDelta.y); Limit(goods, h - 176);
                CanvasGroup ga = Group(self), gb = Group(goods); var fade = (FadeGroup)AccessTools.Field(typeof(StockShopView), "detailsFadeGroup").GetValue(shop); int now = -1; Short(info, h - 26);
                side = () => { int want = !fade.IsShown ? 0 : shop.GetSelection() != null ? 1 : 2; if (want == now) return; now = want; if (want == 1) Place(info, 0, 26, 640); else if (want == 2) Place(info, 640 + M, 26, gw); Show(ga, want != 1); Show(gb, want != 2); };
            }
            NoTwice(shop);
        }
        /// <summary>属性多的枪会把详情撑高，把购买按钮顶出画面。属性区限高，自己滚动。</summary>
        private static void Short(RectTransform info, float room)
        {
            var s = info.GetComponentInChildren<ScrollViewMaxHeight>(true); if (s == null) return; Field(s, "useTargetParentSize", false); Field(s, "maxHeight", 100f); var max = AccessTools.Field(typeof(ScrollViewMaxHeight), "maxHeight"); var r = (RectTransform)s.transform; const float Button = 140;
            fit = () => { float want = Mathf.Clamp(room - Button - (info.rect.height - r.rect.height), 60, 900); if (Mathf.Abs((float)max.GetValue(s) - want) > 1) max.SetValue(s, want); };
        }
        /// <summary>详情栏已经在显示这件东西时，悬停提示就不再重复一遍，也不挡着它。</summary>
        private static void NoTwice(StockShopView shop)
        {
            var ui = ItemHoveringUI.Instance; if (ui == null) return; var body = (RectTransform)AccessTools.Field(typeof(ItemHoveringUI), "contents").GetValue(ui); var over = AccessTools.Field(typeof(ItemHoveringUI), "target"); var fade = (FadeGroup)AccessTools.Field(typeof(StockShopView), "detailsFadeGroup").GetValue(shop); var info = (ItemDetailsDisplay)AccessTools.Field(typeof(StockShopView), "details").GetValue(shop);
            var g = body.GetComponent<CanvasGroup>(); if (g == null) g = Group(body); else { float was = g.alpha; undo.Add(() => { if (g != null) g.alpha = was; }); }
            fit += () => g.alpha = fade.IsShown && over.GetValue(ui) is ItemDisplay d && d != null && d.Target != null && d.Target == info.Target ? 0 : 1;
        }
        private static CanvasGroup Group(RectTransform t) { var g = t.gameObject.AddComponent<CanvasGroup>(); undo.Add(() => { if (g != null) UnityEngine.Object.DestroyImmediate(g); }); return g; }
        private static void Show(CanvasGroup g, bool on) { g.alpha = on ? 1 : 0; g.blocksRaycasts = g.interactable = on; }
        /// <summary>带滑入动画的面板，要连动画记的落点一起改。</summary>
        private static void Place(RectTransform t, float x, float y, float w, bool low = false)
        {
            var f = t.GetComponent<RectTransformFade>(); if (f != null && !(bool)AccessTools.Field(typeof(RectTransformFade), "initialized").GetValue(f)) AccessTools.Method(typeof(RectTransformFade), "Initialize").Invoke(f, null);
            Put(t, x, y, w, t.sizeDelta.y); if (low) { t.anchorMin = t.anchorMax = t.pivot = Vector2.zero; t.anchoredPosition = new Vector2(x, y); /* 从下边量起 */ } if (f != null) Field(f, "cachedAnchordPosition", t.anchoredPosition);
        }

        // ---- 任务：两人时列表在上详情在下，四格时左右分 ----
        private static void Quest()
        {
            var body = At(view.transform, "Content"); RectTransform list = At(body, "Selection"), info = At(body, "Details"); foreach (var t in new[] { body, list, info }) Keep(t); float w = full.x * cell.width / Scale - 48; body.sizeDelta = new Vector2(w, body.sizeDelta.y);
            if (tall) { list.anchorMin = new Vector2(0, 0.64f); list.anchorMax = Vector2.one; info.anchorMin = Vector2.zero; info.anchorMax = new Vector2(1, 0.63f); }
            else { list.anchorMin = Vector2.zero; list.anchorMax = new Vector2(0.37f, 1); info.anchorMin = new Vector2(0.38f, 0); info.anchorMax = Vector2.one; }
            list.offsetMin = list.offsetMax = info.offsetMin = info.offsetMax = Vector2.zero;
        }
        // ---- 工作台选枪：背包、详情、「开始改装」三栏并排要两千多宽，窄了详情就压在按钮和背包上。两人时详情在上按钮在下；四格时收起详情，右栏本来就有枪名和图标 ----
        private static void PickGun()
        {
            var room = full * cell.size / Scale; if (room.x >= 2100) return; const float M = 20, Bag = 640, Title = 84, Low = 630 /* 按钮那栏有多高，刚打开时还没排好，量不到 */;
            RectTransform body = At(view.transform, "Content"), go = At(body, "Operation"), more = At(view.transform, "ItemDetails"), info = At(more, "Panel"); foreach (var t in new[] { body, go, more, info }) Keep(t); foreach (var t in new[] { body, more }) { t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one; t.offsetMin = Vector2.one * M; t.offsetMax = Vector2.one * -M; }
            float w = room.x - M * 2 - Bag - M, h = room.y - M * 2; if (tall) { Place(go, Bag + M, 0, w, true); Place(info, Bag + M, Title, w); Short(info, h - Low - M - Title + 140 /* 这里的详情没有购买按钮 */); } else { Place(go, Bag + M, Title, w); more.localScale = Vector3.zero; Limit(At(body, "EquipmentAndInventory"), h - Title - 12); /* 背包栏不伸到下面那格 */ }
        }
        /// <summary>两侧留白很大的界面，收窄留白。</summary>
        private static void Tight() { var b = At(view.transform, "Content"); Keep(b); b.offsetMin = new Vector2(70, b.offsetMin.y); b.offsetMax = new Vector2(-30, b.offsetMax.y); }
    }
}
