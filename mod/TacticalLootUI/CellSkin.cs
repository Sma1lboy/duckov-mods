using Duckov.UI;
using ItemStatsSystem;
using LeTai.TrueShadow;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>一个物品格：品质底色、左上名称、搜索扫描、揭晓爆闪。</summary>
    internal class CellSkin : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        private ItemDisplay cell;
        private Image tint, line, scan, flash;
        private GameObject now; private TMPro.TextMeshProUGUI inside; private Image insideBack; private int insideN = -1;
        private Item shown; private Image wash, track, ring, chip; private TMPro.TextMeshProUGUI chipText;
        private bool hidden, first = true;
        private int rarity;
        private float popAt = -9; private Spring pop = new Spring(1, Feel.Quick); private bool popping;
        public LootSkin Owner; private RectTransform icon; private Duckov.UI.InventoryEntry entry; private bool gridded, placed, gone;

        private void Awake()
        {
            cell = GetComponent<ItemDisplay>();
            foreach (var m in GetComponentsInChildren<UniformModifier>(true)) m.Radius = Ui.R;
            var bg = transform.Find("BG"); if (bg != null) Ui.Mute(bg);
            var baseImg = Ui.Img("base", transform, new Color(0.03f, 0.06f, 0.07f, 0.62f)).Rounded(); baseImg.rectTransform.Fill(); baseImg.transform.SetSiblingIndex(0);
            tint = Ui.Img("tint", transform, Color.clear, Ui.Down); tint.rectTransform.Fill(); tint.transform.SetSiblingIndex(1);
            line = Ui.Img("line", transform, Color.clear); var lr = line.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = new Vector2(1, 0); lr.pivot = new Vector2(0.5f, 0); lr.sizeDelta = new Vector2(-Ui.R * 2, 3); lr.anchoredPosition = Vector2.zero; line.transform.SetSiblingIndex(2);

            var frame = transform.Find("Frame"); if (frame != null) { var p = frame.GetComponent<ProceduralImage>(); if (p != null) { p.BorderWidth = 1.5f; p.color = Ui.Line; } }
            var sel = transform.Find("SelectionIndicator"); if (sel != null) { var p = sel.GetComponent<ProceduralImage>(); if (p != null) { p.BorderWidth = 0; p.color = new Color(1, 1, 1, 0.24f); foreach (var s in sel.GetComponents<TrueShadow>()) s.enabled = false; } }
            icon = transform.Find("Icon") as RectTransform; entry = GetComponentInParent<InventoryEntry>(); if (icon != null) { var im = icon.GetComponent<Image>(); if (im != null) im.preserveAspect = true; } PlaceIcon();

            // 名称挪到左上角
            var name = transform.Find("Layout/NameContainer") as RectTransform;
            if (name != null)
            {
                var g = name.GetComponent<Graphic>(); if (g != null) g.color = Color.clear;
                var le = name.GetComponent<LayoutElement>(); if (le == null) le = name.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true;
                name.anchorMin = new Vector2(0, 1); name.anchorMax = Vector2.one; name.pivot = new Vector2(0, 1); name.anchoredPosition = new Vector2(2, -1); name.sizeDelta = new Vector2(-4, 23);
                var hg = name.GetComponent<HorizontalLayoutGroup>(); if (hg != null) { hg.childAlignment = TextAnchor.MiddleLeft; hg.childControlWidth = true; hg.childForceExpandWidth = true; }
                var t = name.GetComponentInChildren<TextMeshProUGUI>(true); if (t != null) { t.fontSize = 15; t.alignment = TextAlignmentOptions.Left; t.overflowMode = TextOverflowModes.Ellipsis; t.enableWordWrapping = false; }
            }
            var dura = transform.Find("Layout/DurabilityContainer") as RectTransform;
            if (dura != null)
            {
                var le = dura.GetComponent<LayoutElement>(); if (le == null) le = dura.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true;
                dura.anchorMin = Vector2.zero; dura.anchorMax = new Vector2(1, 0); dura.pivot = new Vector2(0.5f, 0); dura.anchoredPosition = new Vector2(0, 6); dura.sizeDelta = new Vector2(-12, 6);
                foreach (var m in dura.GetComponentsInChildren<ProceduralImageModifier>(true)) DestroyImmediate(m);
                foreach (var p in dura.GetComponentsInChildren<ProceduralImage>(true)) { p.ModifierType = typeof(UniformModifier); if (p.transform != dura) ((RectTransform)p.transform).Fill(); else p.color = new Color(1, 1, 1, 0.16f); }
            }
            var dots = transform.Find("SlotIndicators") as RectTransform;
            if (dots != null) { var g = dots.GetComponent<HorizontalLayoutGroup>(); if (g != null) { g.childAlignment = TextAnchor.LowerLeft; g.padding = new RectOffset(6, 0, 0, 15); } }
            var count = transform.Find("Layout/CountContainer"); if (count != null) { var g = count.GetComponent<Graphic>(); if (g != null) g.color = Color.clear; var t = count.GetComponentInChildren<TextMeshProUGUI>(true); if (t != null) t.fontSize = 19; }
            var stripes = transform.Find("InspectioningIndicator/Stripes"); if (stripes != null) { var g = stripes.GetComponent<Graphic>(); if (g != null) g.color = new Color(0.42f, 0.52f, 0.54f, 0.35f); }

            now = Ui.Node("now", transform).Fill().gameObject; Ui.Outline(now.transform, Ui.Green);
            var clip = Ui.Node("clip", now.transform).Fill(); clip.gameObject.AddComponent<RectMask2D>();
            scan = Ui.Img("scan", clip, Ui.Alpha(Ui.Green, 0.3f), Ui.Down); scan.rectTransform.anchorMin = new Vector2(0, 0); scan.rectTransform.anchorMax = Vector2.one; scan.rectTransform.sizeDelta = Vector2.zero;
            insideBack = Ui.Img("insideBack", transform, new Color(0.02f, 0.05f, 0.05f, 0.82f)).Rounded(6); var ib = insideBack.rectTransform; ib.anchorMin = Vector2.zero; ib.anchorMax = new Vector2(1, 0); ib.pivot = new Vector2(0.5f, 0); ib.anchoredPosition = new Vector2(0, 13); ib.sizeDelta = new Vector2(-6, 23);
            inside = Ui.Label("inside", ib, "", 16, Ui.Green, TextAlignmentOptions.Center); inside.fontStyle = FontStyles.Bold; inside.rectTransform.Fill(); insideBack.enabled = false;
            flash = Ui.Img("flash", transform, Color.clear).Rounded(); flash.rectTransform.Fill();
        }

        /// <summary>装了「多格物品」时，格子栏里的图标由它排版；其余地方用这里的边距。</summary>
        private void PlaceIcon()
        {
            bool g = entry != null && entry.Master != null && entry.Master.filter == null && GridShim.Is(entry.Master.Target); if (placed && g == gridded) return; placed = true; gridded = g; if (g || icon == null || entry == null && transform.parent != null && transform.parent.name == "ItemDisplayContainer" && icon.offsetMin.y < 0) return;
            icon.localRotation = Quaternion.identity; icon.anchorMin = Vector2.zero; icon.anchorMax = Vector2.one; icon.pivot = Vector2.one * 0.5f; icon.offsetMin = new Vector2(12, 8); icon.offsetMax = new Vector2(-12, -20);
        }

        private void LateUpdate()
        {
            PlaceIcon();
            var item = cell.Target; bool hide = item != null && item.NeedInspection;
            if (first || !ReferenceEquals(item, shown) || hide != hidden || gone != (item == null)) // 物品用完销毁后引用没变，要单独判断，否则底色会留着
            {
                bool on0 = item != null && !hide, revealed = !first && item != null && item == shown && hidden && !hide;
                bool arrived = !first && on0 && !ReferenceEquals(item, shown); shown = item; hidden = hide; first = false; gone = item == null;
                rarity = Ui.RarityOf(item); bool on = item != null && !hide; var c = Ui.OfRarity(rarity);
                tint.color = on ? Ui.Alpha(c, 0.5f) : Color.clear; line.color = on ? c : Color.clear;
                if (revealed) { if (rarity < 5) { popAt = Time.unscaledTime; Pop(rarity >= 3 ? 1.14f : 1.06f, Feel.Quick); } if (Owner != null) Owner.Revealed(item, rarity, (RectTransform)transform); }
                else { popAt = -9; flash.color = Color.clear; if (arrived) Pop(1.07f, Feel.Quick); else if (popping) { popping = false; transform.localScale = Vector3.one; } } // 闪到一半被拿走，也要把白光收掉
            }
            int n = hide ? 0 : PackPeek.CountIn(item); if (n != insideN) { insideN = n; insideBack.enabled = n > 0; inside.text = n > 0 ? Ui.L($"内有 {n} 件", $"{n} inside") : ""; }
            int who = hide && SearchMarks.Who != null ? SearchMarks.Who(item) : -1; Ring(who, item); bool scanning = hide && item.Inspecting && SearchMarks.Who == null;
            if (now.activeSelf != scanning) now.SetActive(scanning);
            if (scanning) scan.rectTransform.anchoredPosition = new Vector2(0, Mathf.Lerp(1, -1, Mathf.Repeat(Time.unscaledTime * 1.25f, 1)) * ((RectTransform)transform).rect.height);

            float len = 0.32f, k = (Time.unscaledTime - popAt) / len;
            if (popping) { pop.Step(Runner.Delta); if (pop.Still(0.0005f)) { pop.Set(1); popping = false; } transform.localScale = Vector3.one * pop.X; }
            if (popAt > 0)
            {
                if (k >= 1) popAt = -9; k = Mathf.Clamp01(k); // 哪怕中间卡了很久，最后也一定走到 1，白光不会留在格子上
                float e = 1 - Mathf.Pow(1 - k, 3);
                flash.color = Ui.Alpha(Color.Lerp(Color.white, Ui.OfRarity(rarity), 0.25f), (1 - e) * (rarity >= 3 ? 0.6f : 0.22f));
            }
            else if (rarity >= 6 && shown != null && !hidden) tint.color = Ui.Alpha(Ui.OfRarity(6), 0.5f + 0.22f * Mathf.Sin(Time.unscaledTime * 2.8f));
        }

        /// <summary>从这个大小弹回原样。搜出来的、刚放进这一格的，各弹一下。</summary>
        private void Pop(float from, Feel f) { pop = new Spring(from, f) { To = 1 }; popping = true; }

        /// <summary>别人（或自己）正在搜：玩家颜色的底、转圈的进度、角上的标签。</summary>
        private void Ring(int who, Item item)
        {
            if (who < 0) { if (wash != null && wash.gameObject.activeSelf) wash.gameObject.SetActive(false); return; }
            if (wash == null)
            {
                wash = Ui.Img("search", transform, Color.clear).Rounded(); wash.rectTransform.Fill(); Image Loop(string n) { var i = Ui.Img(n, wash.transform, Color.white, Ui.Hoop); var r = i.rectTransform; r.anchorMin = r.anchorMax = r.pivot = Vector2.one * 0.5f; r.sizeDelta = Vector2.one * 58; return i; }
                track = Loop("track"); ring = Loop("ring"); ring.type = Image.Type.Filled; ring.fillMethod = Image.FillMethod.Radial360; ring.fillOrigin = (int)Image.Origin360.Top; ring.fillClockwise = true;
                chip = Ui.Img("chip", wash.transform, Color.white).Rounded(6); var c = chip.rectTransform; c.anchorMin = c.anchorMax = c.pivot = new Vector2(1, 0); c.anchoredPosition = new Vector2(-6, 6); c.sizeDelta = new Vector2(32, 22); chipText = Ui.Label("t", c, "", 16, new Color(0.02f, 0.09f, 0.07f), TextAlignmentOptions.Center); chipText.fontStyle = FontStyles.Bold; chipText.rectTransform.Fill();
            }
            var tone = SearchMarks.Paint != null ? SearchMarks.Paint(who) : Ui.Green; if (!wash.gameObject.activeSelf) wash.gameObject.SetActive(true); wash.color = Ui.Alpha(tone, 0.2f); track.color = Ui.Alpha(tone, 0.25f); ring.color = tone; chip.color = tone; ring.fillAmount = SearchMarks.Progress != null ? SearchMarks.Progress(item) : 0; string tag = SearchMarks.Tag != null ? SearchMarks.Tag(who) : "P" + (who + 1); if (chipText.text != tag) chipText.text = tag;
        }
        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData e) { var i = cell != null ? cell.Target : null; if (i != null && i.NeedInspection && e.button == UnityEngine.EventSystems.PointerEventData.InputButton.Left) SearchMarks.Pick?.Invoke(i); }

        private void OnDisable() { transform.localScale = Vector3.one; popping = false; popAt = -9; if (flash != null) flash.color = Color.clear; first = true; }
    }
}
