using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using Duckov.UI.Animations;
using LeTai.Asset.TranslucentImage;
using LeTai.TrueShadow;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>
    /// 基地里剩下的原版界面，统一成一套：毛玻璃圆角面板，选中用底色，没有亮边框；整块带弹簧进出，按钮会沉会弹。
    /// 游戏各页的零件命名和配色很统一，所以按规则换，不逐页写。只改颜色、圆角和动画，点什么、花多少钱都不碰。
    /// </summary>
    internal class BaseSkin : MonoBehaviour
    {
        /// <summary>换哪些页。地图、背包、搜索、结算有自己的皮肤或不适合换。</summary>
        private static readonly HashSet<string> pages = new HashSet<string> { "StockShopView", "QuestView", "QuestGiverView", "CraftView", "PerkTreeView", "SleepView", "PlayerStatsView", "NoteIndexView", "MasterKeysView", "MasterKeysRegisterView", "ItemRepairView", "ItemDecomposeView", "ItemCustomizeSelectionView", "ATMView", "BlackMarketView", "StorageDock", "FormulasIndexView", "FormulasRegisterView", "BitcoinMinerView", "EndowmentSelectionPanel", "ExtraBuffView", "DeathLotteryVIew", "MiniMapView" };
        public static bool Wants(View v) => v != null && pages.Contains(v.GetType().Name);
        private static readonly FieldInfo parts = typeof(FadeGroup).GetField("fadeElements", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo home = typeof(RectTransformFade).GetMethod("OnSkipShow", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingMethodException("RectTransformFade.OnSkipShow");
        private static readonly Color Pane = new Color(0.05f, 0.1f, 0.12f, 1), Field = new Color(1, 1, 1, 0.022f), Pick = new Color(0.12f, 0.88f, 0.56f, 0.2f), Over = new Color(1, 1, 1, 0.04f);

        private View view; private readonly HashSet<int> seen = new HashSet<int>(); private readonly List<Graphic> buffer = new List<Graphic>(512); private readonly Page page = new Page(0.045f); private bool shown, map; private float next;

        private void Awake()
        {
            view = GetComponent<View>(); if (Ui.Font == null) Ui.Font = GetComponentInChildren<TextMeshProUGUI>(true)?.font; if (Ui.GlassMat == null) Ui.GlassMat = GetComponentsInChildren<TranslucentImage>(true).Select(g => g.material).FirstOrDefault(m => m != null); map = view.GetType().Name == "MiniMapView"; try { Trim(); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 换肤小处理 " + e.Message); } Paint();
            // 原版的平移淡入换成弹簧：先让它回到原位，再从名单里拿掉，位置以后归我们管；透明度还是它的
            foreach (var g in GetComponentsInChildren<FadeGroup>(true))
            {
                if (!(parts?.GetValue(g) is List<FadeElement> list)) continue; foreach (var f in list.OfType<RectTransformFade>().ToList()) { if (f == null) continue; home.Invoke(f, null); list.Remove(f); f.enabled = false; if (g.transform != transform || !(f.transform is RectTransform r)) continue; Vector2 at = transform.InverseTransformPoint(r.TransformPoint(r.rect.center)); bool head = r.rect.height < 200; page.Add(r, at.x < -200 ? -90 : at.x > 200 ? 90 : 0, head ? 46 : -46, head ? 1 : 0.97f); }
            }
        }
        /// <summary>个别页面里大得过分的按钮和漏风的缝。找不到节点就算了，不影响别的。</summary>
        private void Trim()
        {
            foreach (var n in new[] { "RepairAllButton", "RepairButton" }) foreach (var b in GetComponentsInChildren<Button>(true).Where(b => b.name == n)) { var im = b.GetComponent<Image>(); if (im == null) continue; seen.Add(im.GetInstanceID()); im.color = Color.white; Soft(im, null, 14); var c = b.colors; c.normalColor = c.selectedColor = Ui.Green; c.highlightedColor = new Color(0.32f, 0.95f, 0.66f); c.pressedColor = new Color(0.09f, 0.66f, 0.42f); c.disabledColor = new Color(1, 1, 1, 0.05f); b.colors = c; foreach (var g in b.GetComponentsInChildren<Graphic>(true)) if (g != im) { seen.Add(g.GetInstanceID()); g.color = new Color(0.02f, 0.09f, 0.07f, g.color.a); } var le = b.transform.parent.GetComponent<LayoutElement>(); if (n == "RepairAllButton" && le != null) { le.minHeight = -1; le.preferredHeight = 136; } }
            foreach (var b in GetComponentsInChildren<Button>(true).Where(b => b.name.StartsWith("Btn_Select_"))) { var hg = b.transform.parent.GetComponent<HorizontalLayoutGroup>(); if (hg != null) { var p = hg.padding; p.top = p.bottom = 270; hg.padding = p; LayoutRebuilder.MarkLayoutForRebuild((RectTransform)hg.transform); } var t = b.GetComponentInChildren<TextMeshProUGUI>(true); if (t != null) { t.fontSize = 46; t.fontStyle = FontStyles.Bold; } }
            var tree = transform.Find("Content/TreeMapPanel"); if (tree != null) { var back = Ui.Glass("back", tree.parent, 0.66f, 18); foreach (Transform k in back.transform) Destroy(k.gameObject); back.color = Pane; back.rectTransform.Fill(); back.transform.SetAsFirstSibling(); } // 两块面板之间原来露着没糊的背景
        }
        private void OnEnable() => next = 0;
        private void Update()
        {
            if (view.open != shown) { shown = view.open; page.Turn(shown, 0.02f); UiSound.Play(shown ? "open" : "close"); next = 0; }
            if (!shown || Time.unscaledTime < next) return; next = Time.unscaledTime + 0.2f; try { Paint(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 换肤 " + view.GetType().Name + " " + e); enabled = false; }
        }

        /// <summary>新出来的格子和条目也要换，所以开着的时候隔一会儿看一遍；换过的记下来，不重复做。</summary>
        private void Paint() { if (view is CraftView craft) { CraftGo.On(craft); foreach (var e in GetComponentsInChildren<CraftView_ListEntry>(true)) if (e.GetComponent<CraftRow>() == null) e.gameObject.AddComponent<CraftRow>(); } GetComponentsInChildren(true, buffer); foreach (var g in buffer) if (g != null && seen.Add(g.GetInstanceID()) && !g.name.StartsWith("TL_")) One(g); buffer.Clear(); }

        private static bool Like(Color c, int hex) { return Mathf.Abs(c.r - (hex >> 16 & 255) / 255f) < 0.012f && Mathf.Abs(c.g - (hex >> 8 & 255) / 255f) < 0.012f && Mathf.Abs(c.b - (hex & 255) / 255f) < 0.012f; }
        private static float Light(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
        /// <summary>地图本身、图标和标记颜色是信息，不能动；只换外框、工具条和滑杆。</summary>
        private bool Keep(Graphic g) { if (!map) return false; for (var t = g.transform; t != null && t != transform; t = t.parent) if (t.name == "MiniMapDIsplay" || t.name == "POI" || t.name.StartsWith("ColorBtn") || t.name.StartsWith("Arrow") || t.name == "Compass") return true; return false; }
        private void One(Graphic g)
        {
            if (Keep(g)) return;
            if (g.GetComponentInParent<ItemDisplay>(true) is ItemDisplay d) { if (d.GetComponent<CellSkin>() == null) Cell(d); return; }
            var c = g.color; var r = (RectTransform)g.transform; string n = g.name; float w = r.rect.width, h = r.rect.height; if (!(g is TextMeshProUGUI) && (w < 1 || h < 1)) { seen.Remove(g.GetInstanceID()); return; } /* 还没排版，尺寸不准，下一遍再看 */ if (g is TextMeshProUGUI t) { if (Like(c, 0x69A7C4) || Like(c, 0x446D80) || c.a > 0.5f && Light(c) < 0.42f && !OnBright(g)) t.color = Ui.Text; else if (Like(c, 0xF8F2EA)) t.color = Color.white; return; }
            if (g is RawImage) return; var p = g as ProceduralImage; var im = g as Image; if (im == null) return; foreach (var s in g.GetComponents<TrueShadow>()) if (w > 60) s.enabled = false;
            if (!map && p != null && w <= 8 && h >= 40) { g.enabled = false; return; } // 名称和数值中间那种竖线
            if (view is CraftView && (g.GetComponentInParent<CraftGo>(true) != null || n == "BG" && g.GetComponentInParent<CraftView_ListEntry>(true) != null)) { Soft(im, p, 12); return; } // 颜色由 CraftSkin 管
            if (n == "UpFrame" || n == "DownFrame" || n == "Image" && im.sprite != null && im.sprite.name == "Slash") { g.enabled = false; return; }
            if (g is TranslucentImage glass) { glass.spriteBlending = 0.66f; glass.color = Pane; glass.sprite = Ui.Round(18); glass.type = Image.Type.Sliced; Ui.Outline(g.transform, new Color(0.85f, 0.95f, 0.97f, 0.13f), 18); return; }
            if (g.GetComponent<Mask>() is Mask m && m.enabled) { if (m.showMaskGraphic) g.color = new Color(1, 1, 1, 0.012f); Round(p, 14); return; }
            if (n == "Frame" || n.EndsWith("Frame")) { if (p != null) { p.BorderWidth = 1; g.color = Ui.Alpha(Ui.Line, c.a > 0.02f ? 0.16f : c.a); Round(p, 12); } return; }
            if (n == "SelectionIndicator" || n == "Highlight" || n == "Selected") { if (p != null) p.BorderWidth = 0; g.color = Pick; Round(p, 12); return; }
            if (n.StartsWith("Hover")) { if (p != null) p.BorderWidth = 0; g.color = Over; Round(p, 12); return; }
            if (n == "Sliding" || n == "Handle") { g.color = new Color(1, 1, 1, 0.28f); return; }
            if (c.a < 0.02f) return; bool big = w > 380 && h > 200, flat = p != null || im.sprite == null || im.sprite.name.StartsWith("Rect") || im.sprite.name.StartsWith("Frame_Basic"); if (!flat) return;
            if (im.sprite == null && w > 1800) { g.color = new Color(0.008f, 0.022f, 0.03f, Mathf.Clamp(c.a, 0.45f, 0.82f)); return; } // 整屏的暗底
            if (Like(c, 0x7AE58F) || Like(c, 0xAFEE42)) { g.color = Ui.Green; Soft(im, p, 14); Dark(g); return; } if (Like(c, 0xFF9E3A)) { g.color = Pick; Soft(im, p, 12); return; } if (map && im.sprite != null && im.sprite.name.StartsWith("Gradient")) { g.color = new Color(0.008f, 0.024f, 0.03f, 0.72f); return; } if (Like(c, 0x808080) || Like(c, 0x282828)) { g.color = new Color(1, 1, 1, 0.025f); Soft(im, p, 14); return; }
            bool button = g.GetComponentInParent<Button>(true) != null, blue = c.b > c.r + 0.06f || Light(c) > 0.8f && im.sprite != null; if (Like(c, 0xF85566) || Like(c, 0xB24646) || c.r > 0.6f && c.g < 0.45f) { Soft(im, p, 12); return; } // 警告的红留着
            if (big && !button) { g.color = blue || Light(c) > 0.25f ? Ui.Alpha(Pane, 0.95f) : new Color(0, 0, 0, Mathf.Min(c.a, 0.24f)); Soft(im, p, 18); return; }
            if (h < 40 && w > 40 && !button) { if (Light(c) < 0.5f) g.color = new Color(1, 1, 1, 0.04f); return; } // 进度条和细条：底变淡，填充留着原色
            if (blue && w > 60 && h > 30) { g.color = button ? new Color(1, 1, 1, 0.045f) : Field; Soft(im, p, 14); return; } if (Light(c) < 0.35f && w > 60 && h > 30) { g.color = Field; Soft(im, p, 12); } else if (Like(c, 0xFFF1DA)) { g.color = Field; Soft(im, p, 12); }
        }
        private static void Soft(Image im, ProceduralImage p, int r) { if (p != null) Round(p, r); else if (im.sprite != null) { im.material = null; /* 标题栏自带一层斜纹材质 */ im.sprite = Ui.Round(r); im.type = Image.Type.Sliced; } }
        private static void Round(ProceduralImage p, float r) { if (p == null) return; foreach (var u in p.GetComponents<UniformModifier>()) u.Radius = r; }
        /// <summary>绿按钮上的字用深色。</summary>
        private static void Dark(Graphic g) { foreach (var t in g.GetComponentsInChildren<TextMeshProUGUI>(true)) t.color = new Color(0.02f, 0.09f, 0.07f); }
        private static bool OnBright(Graphic g) { for (var t = g.transform.parent; t != null; t = t.parent) { var i = t.GetComponent<Image>(); if (i == null || !i.enabled || i.color.a < 0.5f) continue; return i.color == Ui.Green || i.color.g > 0.7f && i.color.r < 0.7f; } return false; }
        /// <summary>物品格用搜索页那一套；任务需求这类小图标不动。</summary>
        private void Cell(ItemDisplay d) { if (Coop.On || /* 分屏时画面小，原版格子的字更大，留着 */ ((RectTransform)d.transform).rect.width < 70 || d.transform.Find("BG") == null) return; d.gameObject.AddComponent<CellSkin>(); }
    }
}
