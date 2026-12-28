using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>重排并重绘 LootView。左：角色与装备；中：背包；右：容器。</summary>
    internal class LootSkin : MonoBehaviour
    {
        private const float MidX = 862, LeftW = 850, Foot = 152; // Foot：快捷栏以上从这里开始
        private LootView view; private RectTransform main, left, lines; private ItemSlotCollectionDisplay slots;
        private InventoryDisplay loot, bag, pet; private DuckStage stage; private RectTransform duck;
        private TextMeshProUGUI ghost, place, level, found, foundCaption, carried; private readonly Dictionary<string, (TextMeshProUGUI num, Image bar)> vitals = new Dictionary<string, (TextMeshProUGUI, Image)>();
        private PackPeek peek; private RectTransform mid, rightCol; private TextMeshProUGUI safeCount; private GameObject takeAll; private float nextScan; private int slotSign, gearSign; private bool ok; private Motion.Roll foundRoll, carriedRoll; private Body midBody, rightBody, ghostBody, foundBody, duckBody; private readonly Page columns = new Page(0);
        private readonly Dictionary<string, RectTransform> slotRects = new Dictionary<string, RectTransform>();
        private readonly List<(string key, Image a, Image b, Image dot)> leaders = new List<(string, Image, Image, Image)>();

        private void Awake()
        {
            try { Build(); ok = true; }
            catch (Exception e) { Debug.LogError("[TacticalLootUI] " + e); enabled = false; }
        }

        private Transform Need(Transform t, string path) => t.Find(path) ?? throw new MissingMemberException("界面里找不到 " + path);

        private void Build()
        {
            // 先把要用的节点全部找齐；缺一个就整体放弃，保留原版
            view = GetComponent<LootView>(); main = (RectTransform)Need(transform, "Main");
            slots = Ui.Field<ItemSlotCollectionDisplay>(view, "characterSlotCollectionDisplay"); bag = Ui.Field<InventoryDisplay>(view, "characterInventoryDisplay");
            pet = Ui.Field<InventoryDisplay>(view, "petInventoryDisplay"); loot = Ui.Field<InventoryDisplay>(view, "lootTargetInventoryDisplay");
            mid = (RectTransform)Need(main, "EquipmentAndInventory"); var midBox = Need(mid, "Content"); var weight = (RectTransform)Need(midBox, "WeghtBarContainer"); var eqTitle = Need(midBox, "TitleBar");
            var right = (RectTransform)Need(main, "LootTarget"); var rightBox = Need(right, "Content"); var hot = (RectTransform)Need(main, "ShortcutEditor"); var info = (RectTransform)Need(transform, "ItemDetails/Panel");
            Ui.Font = Ui.Field<TextMeshProUGUI>(view, "lootTargetDisplayName").font;

            Ui.GlassMat = GetComponentsInChildren<LeTai.Asset.TranslucentImage.TranslucentImage>(true).Select(g => g.material).FirstOrDefault(m => m != null) ?? Ui.GlassMat;
            // 背景：半透明，能看到后面的游戏
            var back = Ui.Img("back", transform, new Color(0.02f, 0.045f, 0.055f, 0.6f)); back.rectTransform.Fill(0, -120, 0, 0); back.transform.SetSiblingIndex(0);
            var glow = Ui.Img("glow", back.transform, new Color(0.1f, 0.24f, 0.28f, 0.5f), Ui.Radial).rectTransform; glow.At(-260, 40, 1500, 1300);

            left = Ui.Node("left", main); left.anchorMin = new Vector2(0, 0); left.anchorMax = new Vector2(0, 1); left.pivot = new Vector2(0, 1); left.anchoredPosition = Vector2.zero; left.sizeDelta = new Vector2(LeftW, 0); left.SetSiblingIndex(0);
            BuildLeft(weight);

            // 中间：背包
            mid.anchoredPosition += new Vector2(MidX, 0); mid.offsetMin = new Vector2(mid.offsetMin.x, Foot);
            eqTitle.gameObject.SetActive(false); slots.transform.SetParent(left, false); Fixed(slots.gameObject); ((RectTransform)slots.transform).Fill();
            Money(mid.Find("Title/MoneyAndCash")); foreach (var sb in new[] { bag, loot }) Sort(Ui.Field<Button>(sb, "sortButton")); Sort(Ui.Field<Button>(view, "storeAllButton"));
            Box(midBox); Box(Need(pet.transform, "GameObject")); Box(rightBox); Bar(bag.transform); Bar(loot.transform);
            foreach (Transform t in pet.transform) if (t.name == "GameObject") foreach (Transform s in t) if (s.name.Contains("Shadow")) s.gameObject.SetActive(false);

            // 快捷栏与详情
            hot.anchorMin = hot.anchorMax = new Vector2(0, 0); hot.anchoredPosition = new Vector2(MidX + 320, hot.anchoredPosition.y - 44); Box(hot);
            var card = (RectTransform)info.parent; card.anchorMin = new Vector2(0, card.anchorMin.y); card.anchorMax = new Vector2(0, card.anchorMax.y); card.pivot = new Vector2(0.5f, card.pivot.y); card.anchoredPosition = new Vector2(80 + 280, card.anchoredPosition.y); card.localScale = new Vector3(0.745f, 0.745f, 1); card.SetAsLastSibling();
            Box(info); foreach (var m in info.GetComponentsInChildren<UniformModifier>(true)) m.Radius = Ui.R; { var ib = info.Find("TL_box").GetComponent<Image>(); if (ib is LeTai.Asset.TranslucentImage.TranslucentImage ti) ti.spriteBlending = 0.88f; else ib.color = new Color(0.03f, 0.06f, 0.072f, 0.96f); }

            BuildSafe(); peek = new PackPeek(left, loot); BuildRight(right); pages = rightBox.Find("PagesControl"); Stir(hot);
        }

        /// <summary>
        /// 三栏同时从各自的方向滑进来：左栏从左，背包从下，容器从右。路很短、不分先后，第一帧就能点，不拖慢搜东西。
        /// 其余只在事情发生时动：搜完了、发现贵重的、换了装备。
        /// </summary>
        private void Stir(Component hot)
        {
            Body In(Component c, float x, float y) => columns.Add(c, x, y).As(Feel.Quick);
            In(left, -34, 0); midBody = In(mid, 0, -26); In(pet, 0, -26); In(hot, 0, -26); rightBody = In(rightCol, 34, 0); In(found.transform.parent, 34, 0);
            ghostBody = Body.Of(ghost).From(-24, 0); foundBody = Body.Of(found).Around(0, 0.5f); duckBody = Body.Of(duck).Around(0.5f, 0); foundRoll = new Motion.Roll(found); carriedRoll = new Motion.Roll(carried); foundRoll.Set(0); carriedRoll.Set(0);
            Press.On(takeAll.transform, sink: 0.97f); foreach (var d in new[] { bag, loot }) Press.On(Ui.Field<Button>(d, "sortButton"), grow: 1.04f); Press.On(Ui.Field<Button>(view, "storeAllButton"));
        }

        /// <summary>宠物背包改成背包下方独立一栏的安全箱。</summary>
        private void BuildSafe()
        {
            var r = (RectTransform)pet.transform; r.SetParent(main, false); r.anchorMin = r.anchorMax = r.pivot = Vector2.zero; r.anchoredPosition = new Vector2(MidX + 5, Foot); r.sizeDelta = new Vector2(640, 180);
            var fit = pet.GetComponent<ContentSizeFitter>(); if (fit != null) fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            var v = pet.GetComponent<VerticalLayoutGroup>(); if (v != null) { v.padding = new RectOffset(8, 8, 46, 4); v.childAlignment = TextAnchor.UpperLeft; }
            var grid = Ui.Field<GridLayoutGroup>(pet, "contentLayout"); grid.constraintCount = 5; grid.childAlignment = TextAnchor.UpperLeft;
            var paw = pet.transform.Find("Image"); if (paw != null) paw.gameObject.SetActive(false);
            var bar = Ui.Img("safebar", pet.transform, new Color(0.12f, 0.88f, 0.56f, 0.2f)).Rounded(); var br = bar.rectTransform; br.anchorMin = new Vector2(0, 1); br.anchorMax = Vector2.one; br.pivot = new Vector2(0, 1); br.anchoredPosition = new Vector2(8, -8); br.sizeDelta = new Vector2(-16, 38);
            safeCount = Ui.Label("t", br, "", 22, Ui.Text, TextAlignmentOptions.Left); safeCount.fontStyle = FontStyles.Bold; safeCount.rectTransform.Fill(18);
            Ui.Label("k", br, Ui.L("阵亡保留", "Kept on death"), 18, Ui.Dim, TextAlignmentOptions.Right).rectTransform.Fill(0, 0, 14, 0);
        }
        
        private Transform pages; private readonly HashSet<Transform> paged = new HashSet<Transform>();

        /// <summary>分页按钮是用到才生成的，出现一个改一个。</summary>
        private void StylePages()
        {
            if (pages == null) return;
            foreach (Transform t in pages)
            {
                if (!t.gameObject.activeSelf || t.GetComponent<Button>() == null || !paged.Add(t)) continue;
                foreach (var m in t.GetComponentsInChildren<UniformModifier>(true)) m.Radius = Ui.R;
                foreach (var s in t.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false;
                var b = t.GetChild(0).GetComponent<ProceduralImage>(); if (b != null) b.color = new Color(0.09f, 0.16f, 0.18f, 0.95f);
                var on = b != null ? b.transform.Find("Procedural Image") : null; if (on != null) { var p = on.GetComponent<ProceduralImage>(); if (p != null) p.color = Ui.Alpha(Ui.Green, 0.9f); }
                foreach (var x in t.GetComponentsInChildren<TextMeshProUGUI>(true)) x.color = Ui.Text;
            }
        }

        private static void Fixed(GameObject g) { var le = g.GetComponent<LayoutElement>(); if (le == null) le = g.AddComponent<LayoutElement>(); le.ignoreLayout = true; }

        /// <summary>换成统一的毛玻璃圆角框。</summary>
        private static void Box(Transform t)
        {
            Ui.Mute(t); foreach (Transform c in t) if (c.name.EndsWith("'s Shadow")) c.gameObject.SetActive(false);
            var b = Ui.Glass("box", t); b.rectTransform.Fill(); b.transform.SetSiblingIndex(0);
        }

        private static void Money(Transform t)
        {
            if (t == null) return;
            foreach (var g in t.GetComponentsInChildren<LeTai.Asset.TranslucentImage.TranslucentImage>(true)) { g.enabled = false; var b = Ui.Glass("box", g.transform, r: 12); b.rectTransform.Fill(); b.transform.SetSiblingIndex(0); }
            foreach (var x in t.GetComponentsInChildren<TextMeshProUGUI>(true)) x.fontSize = 28;
        }

        private static void Sort(Button b)
        {
            foreach (var m in b.GetComponentsInChildren<UniformModifier>(true)) m.Radius = Ui.R;
            foreach (var s in b.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) s.enabled = false;
            foreach (var p in b.GetComponentsInChildren<ProceduralImage>(true)) if (p.name != "Hover") { p.color = new Color(0.09f, 0.16f, 0.18f, 0.95f); Ui.Outline(p.transform, new Color(0.66f, 0.8f, 0.82f, 0.36f)); }
            foreach (var x in b.GetComponentsInChildren<TextMeshProUGUI>(true)) x.color = Ui.Text;
        }

        private static void Bar(Transform display)
        {
            var bar = display.Find("TitleBar (1)"); if (bar == null) return;
            var bg = bar.GetComponent<Image>(); if (bg != null) { bg.Rounded(); bg.color = new Color(0.8f, 0.92f, 0.95f, 0.09f); }
            var roll = bar.Find("TitleBar"); if (roll != null) Ui.Mute(roll);
            foreach (var t in bar.GetComponentsInChildren<TextMeshProUGUI>(true)) if (t.transform.parent == bar) t.color = Ui.Text;
        }

        private void BuildLeft(RectTransform weight)
        {
            ghost = Ui.Label("ghost", left, "", 68, new Color(0.75f, 0.88f, 0.9f, 0.22f)); ghost.fontStyle = FontStyles.Bold; ghost.rectTransform.At(0, -14, 700, 80);
            place = Ui.Label("place", left, "", 22, Ui.Dim); place.rectTransform.At(4, 90, 500, 30);

            var ring = Ui.Img("ring", left, new Color(0.56f, 0.86f, 0.84f, 0.75f), Ui.Ring); ring.rectTransform.At(0, 836, 560, 140);
            stage = new GameObject("TacticalLootUI_Stage").AddComponent<DuckStage>();
            var raw = Ui.Node("duck", left).gameObject.AddComponent<RawImage>(); raw.texture = stage.Setup(840, 1200); raw.raycastTarget = false; duck = raw.rectTransform; duck.At(-10, 116, 581, 830);
            lines = Ui.Node("lines", left).Fill();
            foreach (var k in new[] { "Helmat", "FaceMask", "Armor", "Backpack" })
            {
                var c = Ui.Alpha(Ui.Text, 0.5f); var a = Ui.Img("a", lines, c); var b = Ui.Img("b", lines, c); var d = Ui.Img("d", lines, Ui.Text, Ui.Radial);
                foreach (var i in new[] { a, b, d }) i.rectTransform.anchorMin = i.rectTransform.anchorMax = new Vector2(0, 1); d.rectTransform.sizeDelta = new Vector2(16, 16);
                leaders.Add((k, a, b, d));
            }

            level = Ui.Label("level", left, "", 32, Ui.Text); level.fontStyle = FontStyles.Bold; level.rectTransform.At(0, 960, 300, 42);
            string[] keys = { "hp", "sta", "food", "water" }, names = { Ui.L("生命", "Health"), Ui.L("体力", "Stamina"), Ui.L("饱食", "Energy"), Ui.L("水分", "Water") };
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 * 280, y = 1006 + i / 2 * 44;
                Ui.Label(keys[i], left, names[i], 19, Ui.Dim).rectTransform.At(x, y, 160, 26);
                var n = Ui.Label(keys[i] + "n", left, "", 19, Ui.Text, TextAlignmentOptions.TopRight); n.rectTransform.At(x + 100, y, 156, 26);
                Ui.Img("bg", left, new Color(1, 1, 1, 0.14f)).rectTransform.At(x, y + 28, 256, 5); var bar = Ui.Img("bar", left, Ui.Text); bar.rectTransform.At(x, y + 28, 256, 5); vitals[keys[i]] = (n, bar);
            }
            // 原版负重条整体搬过来
            weight.SetParent(left, false); weight.anchorMin = weight.anchorMax = new Vector2(0, 1); weight.pivot = new Vector2(0, 1); weight.anchoredPosition = new Vector2(0, -1106); weight.sizeDelta = new Vector2(340, 48); Fixed(weight.gameObject); Ui.Mute(weight);
            foreach (Transform c in weight) if (c.name.EndsWith("'s Shadow")) c.gameObject.SetActive(false);
            Ui.Label("cc", left, Ui.L("随身价值", "Carried value"), 19, Ui.Dim, TextAlignmentOptions.TopRight).rectTransform.At(540, 1070, 240, 26);
            carried = Ui.Label("carried", left, "0", 40, Ui.Text, TextAlignmentOptions.TopRight); carried.fontStyle = FontStyles.Bold; carried.rectTransform.At(540, 1094, 240, 50);
        }

        private void BuildRight(RectTransform right)
        {
            rightCol = right; var foot = Ui.Node("foot", main); foot.anchorMin = foot.anchorMax = foot.pivot = new Vector2(1, 0); foot.sizeDelta = new Vector2(640, 150); foot.anchoredPosition = Vector2.zero;
            foundCaption = Ui.Label("fc", foot, Ui.L("已发现价值", "Value found"), 22, Ui.Dim, TextAlignmentOptions.Right); foundCaption.rectTransform.At(340, 42, 296, 34);
            found = Ui.Label("found", foot, "0", 58, Ui.Text); found.fontStyle = FontStyles.Bold; found.rectTransform.At(0, 12, 340, 70);
            var img = Ui.Img("take", foot, Ui.Green).Rounded(12); img.raycastTarget = true; img.rectTransform.At(0, 98, 640, 58); takeAll = img.gameObject;
            var b = takeAll.AddComponent<Button>(); b.targetGraphic = img; var cb = b.colors; cb.highlightedColor = new Color(0.72f, 1, 0.86f); cb.pressedColor = new Color(0.6f, 0.8f, 0.7f); b.colors = cb; b.navigation = new Navigation { mode = Navigation.Mode.None };
            var t = Ui.Label("t", takeAll.transform, Ui.L("全部拾取", "Take all"), 26, new Color(0.016f, 0.08f, 0.05f), TextAlignmentOptions.Center); t.fontStyle = FontStyles.Bold; t.rectTransform.Fill();
            // 游戏里本来就有这个功能，只是按钮被隐藏了
            var m = typeof(LootView).GetMethod("OnPickAllButtonClicked", BindingFlags.Instance | BindingFlags.NonPublic);
            b.onClick.AddListener(() => { try { m?.Invoke(view, null); } catch (Exception e) { Debug.LogException(e); } });
        }

        // ---------- 运行 ----------
        private void OnEnable() { nextScan = 0; gearSign = 0; foundTo = carriedTo = 0; foundRoll?.Set(0); carriedRoll?.Set(0); columns.Reset(); if (stage != null) stage.gameObject.SetActive(true); }
        private void OnDisable() { if (stage != null) stage.gameObject.SetActive(false); }
        private void OnDestroy() { if (stage != null) Destroy(stage.gameObject); }

        /// <summary>白的不出声，绿蓝一声轻响，紫金有一点光，只有红的才停下来亮相。</summary>
        public void Revealed(Item item, int rarity, RectTransform cell)
        {
            if (!UiSound.OwnLootSounds && rarity > 0) UiSound.Play("find" + Mathf.Clamp(rarity, 1, 6)); if (rarity < 3) return; if (rarity >= 5) foundBody.Bump(rarity >= 6 ? 0.26f : 0.16f); if (blaze == null) blaze = new Blaze(transform); blaze.Fire(cell, rarity, item.Icon);
        }
        private Blaze blaze;
        /// <summary>
        /// 格子里往外漏的光。红的：全屏压暗，物品先是一块剪影，停一下，光从格子四边漏出来照到旁边的格子，物品亮出来。
        /// 全是盖在上面的画，真正的格子没动过，随时能点、能拖。
        /// </summary>
        private sealed class Blaze
        {
            private const float Hold = 0.25f; private readonly RectTransform root, box; private readonly Image veil, leak, tile, tint, icon; private RectTransform cell; private float at = -9, life; private int rank; private Spring size = new Spring(1, Feel.Quick), spread = new Spring(0, Feel.Pop);
            public Blaze(Transform page) { root = Ui.Node("blaze", page).Fill(); veil = Ui.Img("veil", root, Color.clear); veil.rectTransform.Fill(-400, -400, -400, -400); box = Ui.Node("box", root); leak = Piece("leak", Ui.Leak); tile = Piece("tile", null); tile.Rounded(); tint = Piece("tint", Ui.Down); tint.type = Image.Type.Sliced; icon = Piece("icon", null); icon.preserveAspect = true; box.anchorMin = box.anchorMax = box.pivot = Vector2.one * 0.5f; root.gameObject.SetActive(false); }
            private Image Piece(string n, Sprite s) { var i = Ui.Img(n, box, Color.clear, s); i.type = Image.Type.Simple; var r = i.rectTransform; r.anchorMin = r.anchorMax = r.pivot = Vector2.one * 0.5f; return i; }
            private bool Big => rank >= 5; private float Wait => Big ? Hold : 0;
            public void Fire(RectTransform c, int rarity, Sprite pic)
            {
                if (root.gameObject.activeSelf && rarity < rank) return; cell = c; rank = rarity; at = Time.unscaledTime + Wait; life = rarity >= 6 ? 1.9f : rarity == 5 ? 1.2f : rarity == 4 ? 0.7f : 0.45f; size.Set(1); spread.X = 0.55f; spread.V = 0; spread.To = 1; icon.sprite = pic; root.gameObject.SetActive(true); root.SetAsLastSibling();
                var s = cell.rect.size; leak.rectTransform.sizeDelta = s * 3.2f * (rarity >= 6 ? 1.35f : rarity == 5 ? 1.1f : 0.9f); tile.rectTransform.sizeDelta = tint.rectTransform.sizeDelta = s; icon.rectTransform.sizeDelta = s - new Vector2(24, 28); icon.rectTransform.anchoredPosition = new Vector2(0, -6); tile.enabled = tint.enabled = icon.enabled = veil.enabled = Big; Tick();
            }
            public void Tick()
            {
                if (!root.gameObject.activeSelf) return; float t = Time.unscaledTime - at, dt = Runner.Delta; if (t > life || cell == null || !cell.gameObject.activeInHierarchy) { Off(); return; }
                box.position = cell.TransformPoint(cell.rect.center); var tone = Ui.OfRarity(rank); var warm = Color.Lerp(tone, Color.white, 0.35f); float dim = rank >= 6 ? 0.62f : 0.42f;
                if (t < 0) // 剪影：只有轮廓，边上透出一线光
                { float k = 1 + t / Hold; veil.color = new Color(0, 0, 0, dim * Mathf.Clamp01(k * 1.6f)); tile.color = new Color(0.02f, 0.03f, 0.035f, 1); tint.color = Ui.Alpha(tone, 0.2f + 0.25f * k); icon.color = new Color(0, 0, 0, 1); leak.color = Ui.Alpha(warm, 0.1f + 0.14f * k); leak.rectTransform.localScale = Vector3.one * 0.55f; box.localScale = Vector3.one * Mathf.Lerp(1, 0.95f, k); size.X = 0.95f; size.V = Calm.On ? 0 : rank >= 6 ? 9 : 5; return; }
                size.Step(dt); spread.Step(dt); float lit = Mathf.Clamp01(t / 0.07f), fade = 1 - t / life, glow = Mathf.Pow(fade, 1.5f) * (rank >= 6 ? 1 : rank == 5 ? 0.8f : rank == 4 ? 0.55f : 0.32f), hot = Mathf.Exp(-t * 10), keep = Mathf.Clamp01(fade * 2.4f);
                leak.color = Ui.Alpha(Color.Lerp(warm, Color.white, hot * 0.6f), glow); leak.rectTransform.localScale = Vector3.one * spread.X; if (!Big) { box.localScale = Vector3.one; return; }
                veil.color = new Color(0, 0, 0, dim * Mathf.Pow(fade, 1.2f)); icon.color = new Color(lit, lit, lit, keep); tile.color = new Color(0.02f, 0.03f, 0.035f, keep); tint.color = Ui.Alpha(Color.Lerp(tone, Color.white, hot), (0.72f + 0.28f * hot) * keep); box.localScale = Vector3.one * size.X;
            }
            public void Off() => root.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!ok) return; if (view.open != UiSound.Looting) { UiSound.Looting = view.open; UiSound.Play(view.open ? "open" : "close"); if (!view.open) blaze?.Off(); } blaze?.Tick(); columns.Turn(view.open);
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 0.15f; try { Slow(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] " + e); ok = false; return; } }
            foundRoll.To(foundTo, 0.4f); carriedRoll.To(carriedTo, 0.4f); DrawLines();
        }

        private float foundTo, carriedTo;

        private void Slow()
        {
            foreach (var d in GetComponentsInChildren<ItemDisplay>(true)) if (d.GetComponent<CellSkin>() == null) d.gameObject.AddComponent<CellSkin>().Owner = this;
            var me = CharacterMainControl.Main; if (me == null || me.CharacterItem == null) return;
            ArrangeSlots(); StylePages(); peek.Refresh();
            bool safe = pet.gameObject.activeSelf && pet.Target != null; float foot0 = Foot + (safe ? ((RectTransform)pet.transform).rect.height + 10 : 0); if (!Mathf.Approximately(mid.offsetMin.y, foot0)) midBody.Relay(() => mid.offsetMin = new Vector2(mid.offsetMin.x, foot0));
            if (safe) { var pad = pet.GetComponent<VerticalLayoutGroup>()?.padding; int px = GridShim.Is(pet.Target) ? 28 : 8; if (pad != null && pad.left != px) { pad.left = px; LayoutRebuilder.MarkLayoutForRebuild((RectTransform)pet.transform); } safeCount.text = Ui.L("安全箱", "Safe box") + $" ({Taken(pet.Target)}/{GridShim.Cells(pet.Target)})"; }
            int sign = 17; foreach (var s in me.CharacterItem.Slots) sign = sign * 31 + (s != null && s.Content != null ? s.Content.GetInstanceID() : 0); if (me.CurrentHoldItemAgent != null) sign = sign * 31 + me.CurrentHoldItemAgent.GetInstanceID();
            if (sign != gearSign) { if (gearSign != 0) duckBody.Bump(0.07f); gearSign = sign; stage.Copy(me); Debug.Log("[TacticalLootUI] 角色立绘: " + stage.Info); }

            Vital("hp", me.Health.CurrentHealth, me.Health.MaxHealth, Ui.Green); Vital("sta", me.CurrentStamina, me.MaxStamina, Ui.Text); Vital("food", me.CurrentEnergy, me.MaxEnergy, Ui.Text); Vital("water", me.CurrentWater, me.MaxWater, Ui.Text);
            level.text = Ui.L("等级 ", "Level ") + EXPManager.Level;
            var sc = SceneInfoCollection.GetSceneInfo(Duckov.Scenes.MultiSceneCore.MainSceneID); place.text = sc != null ? sc.DisplayName : "";

            var inv = view.TargetInventory; bool box = inv != null, store = box && inv == PlayerStorage.Inventory; bool busy = false; float sum = 0;
            if (box) foreach (var i in inv) { if (i == null) continue; if (i.NeedInspection) busy = true; else if (!store) sum += Price.Of(i); }
            // 拿走东西不让「已发现」倒退
            if (inv != lastInv) { lastInv = inv; foundTo = 0; } if (sum > foundTo || busy) foundTo = Mathf.Max(foundTo, sum);
            string was = ghost.text; ghost.text = store ? Ui.L("仓库", "STORAGE") : !box ? Ui.L("背包", "INVENTORY") : busy ? Ui.L("搜索中", "SEARCHING") : Ui.L("搜索完毕", "SEARCHED"); if (was != ghost.text && was != "") ghostBody.Replay();
            bool foot = box && !store; if (found.gameObject.activeSelf != foot) { found.gameObject.SetActive(foot); foundCaption.gameObject.SetActive(foot); takeAll.SetActive(foot); }
            float rb = foot ? 184 : 0; if (!Mathf.Approximately(rightCol.offsetMin.y, rb)) { rightBody.Relay(() => rightCol.offsetMin = new Vector2(rightCol.offsetMin.x, rb)); var sv = rightCol.GetComponentInChildren<ScrollViewMaxHeight>(true); if (sv != null) { typeof(ScrollViewMaxHeight).GetField("targetParentHeight", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(sv, foot ? 805f : 935f); LayoutRebuilder.MarkLayoutForRebuild((RectTransform)sv.transform); } }
            carriedTo = me.CharacterItem.Inventory.Where(i => i != null).Sum(i => Price.Of(i));
        }
        private Inventory lastInv;
        private static int Taken(Inventory v) => GridShim.Is(v) ? v.Where(i => i != null).Sum(i => { var f = GridShim.Footprint(i); return f.x * f.y; }) : v.GetItemCount();

        private void Vital(string k, float v, float max, Color c)
        { float f = max > 0 ? Mathf.Clamp01(v / max) : 0; var (n, b) = vitals[k]; c = f < 0.3f ? Ui.Amber : c; n.text = Mathf.CeilToInt(v).ToString(); n.color = f < 0.3f ? Ui.Amber : Ui.Text; b.color = c; b.rectTransform.sizeDelta = new Vector2(256 * f, 5); }

        // 左列连到鸭子身上，右列是其余装备，武器用宽格放在下面
        private static readonly string[] ColA = { "Helmat", "FaceMask", "Armor", "Backpack" };
        private void ArrangeSlots()
        {
            var all = slots.GetComponentsInChildren<SlotDisplay>().Where(s => s.Target != null).ToList(); int sign = all.Count; foreach (var s in all) sign = sign * 31 + s.GetInstanceID();
            if (sign != slotSign || all.Any(s => ((RectTransform)s.transform).sizeDelta.y < 125))
            {
                slotSign = sign; slotRects.Clear();
                var grid = slots.GetComponentInChildren<GridLayoutGroup>(true); if (grid != null) { grid.enabled = false; var g = (RectTransform)grid.transform; Fixed(g.gameObject); g.Fill(); }
                foreach (var lg in slots.GetComponents<LayoutGroup>()) lg.enabled = false;
                int guns = 0, other = 0;
                foreach (var s in all)
                {
                    string key = s.Target.Key; int a = Array.IndexOf(ColA, key); bool gun = key.Contains("Weapon") && !key.Contains("Melee"); var r = (RectTransform)s.transform;
                    if (gun) r.At(576, 640 + guns++ * 140, 268, 132);
                    else if (a >= 0) r.At(576, 84 + a * 138, 130, 130);
                    else { r.At(714, 84 + other % 4 * 138, 130, 130); other++; }
                    slotRects[key] = r; StyleSlot(s, gun);
                }
            }
            foreach (var s in all) { var lab = s.transform.Find("LabelContainer"); if (lab != null && lab.gameObject.activeSelf != (s.Target.Content == null)) lab.gameObject.SetActive(s.Target.Content == null); }
        }

        private static void StyleSlot(SlotDisplay s, bool gun)
        {
            var lg = s.GetComponent<LayoutGroup>(); if (lg != null) lg.enabled = false;
            var c = s.transform.Find("ItemDisplayContainer") as RectTransform; if (c != null) { c.Fill(); foreach (var m in c.GetComponentsInChildren<UniformModifier>(true)) m.Radius = Ui.R; var bg = c.Find("BG"); if (bg != null) { var g = bg.GetComponent<Graphic>(); if (g != null) g.color = new Color(0.03f, 0.06f, 0.07f, 0.7f); } }
            var ic = gun ? s.transform.Find("ItemDisplayContainer/ItemDisplay/Icon") as RectTransform : null; if (ic != null) { ic.offsetMin = new Vector2(40, -22); ic.offsetMax = new Vector2(-10, 18); }
            foreach (var can in s.GetComponentsInChildren<ProceduralImage>(true).Where(p => p.name == "PluggableIndicator")) { can.BorderWidth = 0; can.color = Ui.Alpha(Ui.Green, 0.26f); foreach (var x in can.GetComponentsInChildren<LeTai.TrueShadow.TrueShadow>(true)) x.enabled = false; } // 能装的位置用底色，不用粗框
            var l = s.transform.Find("LabelContainer") as RectTransform;
            if (l != null) { l.anchorMin = new Vector2(0, 1); l.anchorMax = Vector2.one; l.pivot = new Vector2(0, 1); l.anchoredPosition = new Vector2(7, -4); l.sizeDelta = new Vector2(-10, 24); var t = l.GetComponentInChildren<TextMeshProUGUI>(true); if (t != null) { t.enableAutoSizing = false; t.fontSize = 15; t.color = Ui.Dim; t.alignment = TextAlignmentOptions.TopLeft; } }
        }

        private void DrawLines()
        {
            foreach (var (key, a, b, dot) in leaders)
            {
                bool on = slotRects.TryGetValue(key, out var r) && r != null && stage.Viewport(key, out _) && CharacterMainControl.Main != null; Vector2 v = default; if (on) stage.Viewport(key, out v);
                a.enabled = b.enabled = dot.enabled = on; if (!on) continue;
                var from = new Vector2(r.anchoredPosition.x, r.anchoredPosition.y - 60); var elbow = from + new Vector2(-34, 0);
                var o = Offset(key); v += o; var to = new Vector2(duck.anchoredPosition.x + v.x * duck.sizeDelta.x, duck.anchoredPosition.y - (1 - v.y) * duck.sizeDelta.y);
                Seg(a.rectTransform, from, elbow); Seg(b.rectTransform, elbow, to); dot.rectTransform.anchoredPosition = to;
            }
        }
        private static Vector2 Offset(string key) => key switch { "Helmat" => new Vector2(0.17f, 0.05f), "FaceMask" => new Vector2(0.17f, -0.03f), "Armor" => new Vector2(0.16f, 0f), _ => new Vector2(0.2f, -0.06f) };
        private static void Seg(RectTransform t, Vector2 p, Vector2 q)
        { var d = q - p; t.pivot = new Vector2(0, 0.5f); t.anchoredPosition = p; t.sizeDelta = new Vector2(d.magnitude, 1.5f); t.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg); }
    }
}
