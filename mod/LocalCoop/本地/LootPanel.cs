using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using HarmonyLib;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>
    /// 每个人自己画面里的物品面板：左边装备，中间背包，右边箱子（没开箱子时是脚边的东西）。
    /// 装了「多格物品」时，背包和箱子按格子画，物品按大小占格；长按 A 拿起来自己摆，绿底能放，橙底对调，红底不行，按下左摇杆旋转。
    /// 手柄：方向选格，LB/RB 换栏，A 拿或放，X 使用或装备，Y 丢下，RT 全拿，LT 整理背包，右摇杆按下放进安全箱，B 关闭。
    /// </summary>
    internal class LootPanel
    {
        private struct Spot { public Slot Slot; public Inventory Inv; public int At; public InteractablePickup Pick; public string Label; public Item Item => Slot != null ? Slot.Content : Inv != null ? GridShim.ItemAt(Inv, At) : Pick != null && Pick.ItemAgent != null ? Pick.ItemAgent.Item : null; }
        private class Cell { public RectTransform Root; public Image Bg, Icon, Tier, Wear, Pick; public TextMeshProUGUI Count, Tag; public Item Shown, Live; public int Section, Index; public Image Track, Ring, Chip; public TextMeshProUGUI Who; public float PopAt = -9; public Vector2 Box = new Vector2(Size, Size); }
        /// <summary>一栏的格子画法。</summary>
        private class Board { public int Cols, Rows; public float Pitch; public RectTransform Root, Area; public Image[] Tiles; public readonly List<Cell> Items = new List<Cell>(); public Image Ghost, GhostIcon; public Inventory Inv; }
        private static readonly int[] Cols = { 3, 5, 5 }; private const int Rows = 5; private const float Size = 84, Gap = 6; private const float Wide = 5 * (Size + Gap) - Gap, High = Rows * (Size + Gap) - Gap;
        private readonly Board[] boards = new Board[3]; private readonly float[] left = new float[3]; private Item carry; private Inventory carryFrom; private bool carryTurned, lifted; private float holdAt = -1;

        private readonly Player p; private RectTransform root; private readonly Cell[][] cells = new Cell[3][]; private readonly List<Spot>[] spots = { new List<Spot>(), new List<Spot>(), new List<Spot>() }; private readonly int[] cur = new int[3], top = new int[3]; private int section; private readonly TextMeshProUGUI[] heads = new TextMeshProUGUI[3];
        private TextMeshProUGUI name, info, hint; private float repeat; private Vector2Int held; private float nextNear; private readonly List<InteractablePickup> near = new List<InteractablePickup>(); private int openedAt; private bool fromBox;
        public bool Open => root != null && root.gameObject.activeSelf; public InteractableLootbox Box { get; private set; }
        public LootPanel(Player p) { this.p = p; }

        /// <summary>谁该用这个面板：额外玩家始终用；玩家 1 在局内用，在基地只有手柄时用。</summary>
        public static Player For(CharacterMainControl c) { if (!Coop.Live) return null; var p = Coop.Of(c); return p == null || p.Panel == null || p.IsMain && !Coop.Raid && p.Keyboard ? null : p; }

        public void Show(InteractableLootbox box)
        {
            if (p.Duck == null || !p.Alive) return; if (root == null) Build(); Box = box; fromBox = box != null; root.gameObject.SetActive(true); carry = null; holdAt = -1; lifted = false; openedAt = Time.frameCount; section = box != null ? 2 : 1; top[2] = cur[2] = 0; repeat = 0.3f; held = Vector2Int.zero; nextNear = 0;
            if (box != null && LootView.Instance != null && AccessTools.Field(typeof(LootView), "lootedInventories")?.GetValue(LootView.Instance) is HashSet<Inventory> seen) seen.Add(box.Inventory);
            if (p.IsMain) InputManager.DisableInput(root.gameObject); Hud.Snd(p, "UI/confirm"); Refresh();
        }
        public void Close()
        {
            if (!Open) return; carry = null; root.gameObject.SetActive(false); var b = Box; Box = null; if (p.IsMain) InputManager.ActiveInput(root.gameObject);
            var a = p.Duck != null ? p.Duck.interactAction : null; if (a != null && a.Running && b != null && a.InteractingTarget == b) using (Scope.As(p)) a.StopAction();
        }
        public void Drop() { if (root != null) Object.Destroy(root.gameObject); root = null; Box = null; for (int i = 0; i < 3; i++) boards[i] = null; }

        private void Build()
        {
            root = Ui.Node("panel", Hud.RegionOf(p)); float w = 0; foreach (var c in Cols) w += c * Size + (c - 1) * Gap; w += 28 * 2 + 24 * 2; root.Pin(0.5f, 0.5f, 0, 0, w, 652);
            var bg = Ui.Glass("bg", root, Hud.FrostOf(p), 0.72f); bg.rectTransform.Fill(); bg.raycastTarget = p.IsMain;
            float x = 24;
            for (int s = 0; s < 3; s++)
            {
                left[s] = x; heads[s] = Ui.Label("h" + s, root, "", 22, Ui.Dim, TextAlignmentOptions.Left, true); heads[s].rectTransform.At(x, 14, Cols[s] * (Size + Gap), 32); cells[s] = new Cell[Cols[s] * Rows];
                for (int i = 0; i < cells[s].Length; i++) cells[s][i] = MakeCell(root, s, i, x + i % Cols[s] * (Size + Gap), 52 + i / Cols[s] * (Size + Gap)); x += Cols[s] * Size + (Cols[s] - 1) * Gap + 28;
            }
            float y = 52 + Rows * (Size + Gap) + 6; Ui.Img("l", root, Ui.Line).rectTransform.At(24, y, w - 48, 2);
            name = Ui.Label("n", root, "", 26, Color.white, TextAlignmentOptions.Left, true); name.rectTransform.At(24, y + 10, w * 0.5f, 34); info = Ui.Label("i", root, "", 20, Ui.Dim, TextAlignmentOptions.Right); info.rectTransform.At(w * 0.5f, y + 12, w * 0.5f - 24, 30);
            hint = Ui.Label("k", root, "", 19, Ui.Dim, TextAlignmentOptions.Left); hint.rectTransform.At(24, y + 50, w - 48, 60); hint.enableWordWrapping = true; hint.lineSpacing = 8;
        }
        private Cell MakeCell(Transform on, int s, int i, float x, float y)
        {
            var c = new Cell { Section = s, Index = i }; c.Bg = Ui.Img("c", on, Color.clear).Rounded(); c.Root = c.Bg.rectTransform.At(x, y, Size, Size); c.Tier = Ui.Img("t", c.Root, Color.clear, Ui.Down); c.Tier.rectTransform.Fill(); c.Pick = Ui.Img("p", c.Root, Ui.Alpha(p.Color, 0.42f)).Rounded(); c.Pick.rectTransform.Fill();
            c.Icon = Ui.Img("i", c.Root, Color.white); c.Icon.rectTransform.Fill(9, 9, 9, 9); c.Icon.preserveAspect = true; c.Wear = Ui.Img("w", c.Root, Ui.Green); c.Wear.rectTransform.Pin(0, 0, 7, 5, Size - 14, 4);
            c.Count = Ui.Label("n", c.Root, "", 19, Color.white, TextAlignmentOptions.BottomRight, true); c.Count.rectTransform.Fill(2, 2, 7, 9); c.Tag = Ui.Label("s", c.Root, "", 16, Ui.Alpha(Ui.Dim, 0.8f), TextAlignmentOptions.Center); c.Tag.rectTransform.Fill(2, 2, 2, 2);
            c.Pick.Show(false); return c;
        }

        // ---- 数据 ----
        private void Collect()
        {
            foreach (var l in spots) l.Clear(); var body = p.Duck.CharacterItem; foreach (var s in body.Slots) spots[0].Add(new Spot { Slot = s, Label = s.DisplayName });
            if (p.IsMain && PetProxy.PetInventory != null) for (int i = 0; i < PetProxy.PetInventory.Capacity; i++) if (Head(PetProxy.PetInventory, i)) spots[0].Add(new Spot { Inv = PetProxy.PetInventory, At = i, Label = Ui.L("安全箱", "Safe") });
            for (int i = 0; i < body.Inventory.Capacity; i++) spots[1].Add(new Spot { Inv = body.Inventory, At = i });
            Fit(1, body.Inventory); Fit(2, Box != null ? Box.Inventory : null); if (carry != null && (carry.InInventory != carryFrom || carryFrom == null)) carry = null; // 被别人拿走了
            if (boards[2] != null && boards[2].Inv != null) for (int i = 0; i < Box.Inventory.Capacity; i++) spots[2].Add(new Spot { Inv = Box.Inventory, At = i });
            else if (Box != null && Box.Inventory != null) { int n = Mathf.Max(Box.Inventory.GetLastItemPosition() + 1, Mathf.Min(Box.Inventory.Capacity, Rows * Cols[2])); if (n < Box.Inventory.Capacity) n = Mathf.Min(Box.Inventory.Capacity, n + Cols[2]); for (int i = 0; i < n; i++) spots[2].Add(new Spot { Inv = Box.Inventory, At = i }); }
            else
            {
                if (Time.unscaledTime > nextNear) { nextNear = Time.unscaledTime + 0.4f; near.Clear(); foreach (var c in Physics.OverlapSphere(p.Duck.transform.position, 2.2f, 1 << LayerMask.NameToLayer("Interactable"))) { var k = c.GetComponent<InteractablePickup>(); if (k != null) near.Add(k); } }
                foreach (var k in near) if (k != null && k.ItemAgent != null && k.ItemAgent.Item != null) spots[2].Add(new Spot { Pick = k });
            }
        }
        /// <summary>这格是空的，或是某件东西的左上角。</summary>
        private static bool Head(Inventory v, int i) { var x = GridShim.ItemAt(v, i); return x == null || v.GetItemAt(i) == x; }
        private bool Grid(int s) => boards[s] != null && boards[s].Inv != null;
        private int ColsOf(int s) => Grid(s) ? boards[s].Cols : Cols[s];
        private int RowsOf(int s) => Grid(s) ? boards[s].Rows : Rows;
        private float PitchOf(int s) => Grid(s) ? boards[s].Pitch : Size + Gap;

        /// <summary>这一栏该用格子还是原来的画法，换的时候重建底格。</summary>
        private void Fit(int s, Inventory v)
        {
            int w = GridShim.Columns(v); var b = boards[s]; if (w == 0) { if (b != null) { b.Inv = null; b.Root.Show(false); } return; }
            if (b == null || b.Cols != w)
            {
                if (b != null) Object.Destroy(b.Root.gameObject); b = boards[s] = new Board { Cols = w, Pitch = (Wide + 3) / w }; b.Rows = Mathf.Max(3, Mathf.FloorToInt((High + 3) / b.Pitch)); b.Root = Ui.Node("grid", root).At(left[s], 52, Wide, b.Rows * b.Pitch - 3); b.Root.gameObject.AddComponent<RectMask2D>(); b.Tiles = new Image[w * b.Rows];
                for (int i = 0; i < b.Tiles.Length; i++) { b.Tiles[i] = Ui.Img("c", b.Root, Color.clear).Rounded(6); b.Tiles[i].rectTransform.At(i % w * b.Pitch, i / w * b.Pitch, b.Pitch - 3, b.Pitch - 3); }
                b.Area = Ui.Node("items", b.Root).Fill(); b.Ghost = Ui.Img("ghost", b.Root, Color.clear).Rounded(8); b.GhostIcon = Ui.Img("i", b.Ghost.transform, new Color(1, 1, 1, 0.85f)); b.GhostIcon.preserveAspect = true;
            }
            b.Inv = v; b.Root.Show(true);
        }
        /// <summary>手里那件的左上角：光标在格子右边或底部时往回收，不伸出去。</summary>
        private int CarryAt(int s, out Vector2Int f) { f = PackGrid.Foot(carry, carryTurned); int w = ColsOf(s), rows = Mathf.Max(1, GridShim.Cells(boards[s].Inv) / w); return Mathf.Clamp(cur[s] / w, 0, Mathf.Max(0, rows - f.y)) * w + Mathf.Clamp(cur[s] % w, 0, Mathf.Max(0, w - f.x)); }
        /// <summary>0 不行，1 放下，2 合并，3 对调。别人的规矩（任务物品、基础装备）也在这里挡。</summary>
        private int Judge(int s, out int at)
        {
            at = CarryAt(s, out var f); var v = boards[s].Inv; if (Kit.Is(carry) && !Kit.OwnBag(v)) return 0; int r = GridShim.Check(v, carry, at, carryTurned, cur[s]);
            return r == 3 && PackGrid.Under(v, at, f).Any(i => i != carry && (i.Sticky && !p.IsMain || Kit.Is(i) && !Kit.OwnBag(carryFrom))) ? 0 : r;
        }
        private void PaintGrid(int s, bool here)
        {
            var b = boards[s]; int w = b.Cols, from = top[s] * w, real = GridShim.Cells(b.Inv), k = 0; var sel = here ? Current?.Item : null;
            for (int i = 0; i < b.Tiles.Length; i++) { int at = i + from; bool on = at < b.Inv.Capacity; b.Tiles[i].Show(on); if (on) b.Tiles[i].color = here && at == cur[s] && sel == null && carry == null ? Ui.Alpha(p.Color, 0.42f) : at >= real ? new Color(0.5f, 0.1f, 0.08f, 0.55f) : new Color(0.03f, 0.06f, 0.07f, 0.45f); }
            var list = b.Inv.Content; for (int i = 0; i < list.Count; i++)
            {
                var x = list[i]; if (x == null) continue; var f = GridShim.Footprint(x); int row = i / w - top[s]; if (row >= b.Rows || row + f.y <= 0) continue; if (k == b.Items.Count) { b.Items.Add(MakeCell(b.Area, s, k, 0, 0)); b.Items[k].Count.fontSize = 17; }
                var c = b.Items[k++]; c.Index = i; c.Box = new Vector2(f.x * b.Pitch - 3, f.y * b.Pitch - 3); c.Root.At(i % w * b.Pitch, row * b.Pitch, c.Box.x, c.Box.y); c.Root.Show(true); Paint(c, new Spot { Inv = b.Inv, At = i }, x == sel && carry == null); c.Wear.rectTransform.Pin(0, 0, 7, 4, c.Wear.rectTransform.sizeDelta.x, 4);
                if (c.Icon.enabled) PackGrid.Icon(c.Icon.rectTransform, x, c.Box - Vector2.one * 8); c.Root.GetComponent<Image>().color = (i / w + f.y) * w > real ? new Color(0.5f, 0.1f, 0.08f, 0.9f) : new Color(0.03f, 0.06f, 0.07f, 0.8f); if ((i / w + f.y) * w > real) c.Tier.color = Color.clear; c.Icon.color = x == carry ? new Color(1, 1, 1, 0.3f) : Color.white;
            }
            for (; k < b.Items.Count; k++) b.Items[k].Root.Show(false); bool ghost = here && carry != null; b.Ghost.Show(ghost); if (!ghost) return;
            int v = Judge(s, out int to); var z = PackGrid.Foot(carry, carryTurned); b.Ghost.color = v == 0 ? Ui.Alpha(Ui.Red, 0.5f) : v == 3 ? Ui.Alpha(Ui.Amber, 0.5f) : Ui.Alpha(Ui.Green, 0.5f); b.Ghost.rectTransform.At(to % w * b.Pitch, (to / w - top[s]) * b.Pitch, z.x * b.Pitch - 3, z.y * b.Pitch - 3);
            b.GhostIcon.sprite = carry.Icon; b.GhostIcon.enabled = carry.Icon != null; PackGrid.Icon(b.GhostIcon.rectTransform, carry, (Vector2)PackGrid.Foot(carry, GridShim.Turned(carry)) * b.Pitch - Vector2.one * 11); if (carryTurned != GridShim.Turned(carry)) b.GhostIcon.rectTransform.localRotation *= Quaternion.Euler(0, 0, carryTurned ? -90 : 90);
        }
        private Spot? Current => cur[section] < spots[section].Count ? spots[section][cur[section]] : (Spot?)null;
        private static bool Known(Item i) => i.Inspected || i.InInventory == null || !i.InInventory.NeedInspection;

        private readonly Item[][] seen = { new Item[0], new Item[0], new Item[0] };
        public void Refresh()
        {
            if (!Open || p.Duck == null || p.Duck.CharacterItem == null) return; Collect(); for (int s = 0; s < 3; s++) seen[s] = spots[s].Select(q => q.Item).ToArray(); var body = p.Duck.CharacterItem;
            heads[0].Set(p.IsMain ? Ui.L("装备 / 安全箱", "Gear / Safe") : Ui.L("装备", "Gear")); heads[1].Set(Ui.L("背包 ", "Bag ") + (Grid(1) ? PackGrid.Used(body.Inventory) + "/" + GridShim.Cells(body.Inventory) + Ui.L(" 格", " cells") : body.Inventory.GetItemCount() + "/" + body.Inventory.Capacity) + "   " + body.TotalWeight.ToString("0.0") + "/" + p.Duck.MaxWeight.ToString("0") + "kg"); heads[2].Set(Box != null ? Box.Inventory.DisplayName : Ui.L("脚边", "On the ground"));
            for (int s = 0; s < 3; s++)
            {
                heads[s].color = s == section ? p.Color : Ui.Dim; cur[s] = Mathf.Clamp(cur[s], 0, Mathf.Max(0, spots[s].Count - 1)); int n = ColsOf(s), row = cur[s] / n, rows = RowsOf(s); if (row < top[s]) top[s] = row; if (row >= top[s] + rows) top[s] = row - rows + 1; if (Grid(s)) { Reveal(s); foreach (var c in cells[s]) c.Root.Show(false); PaintGrid(s, s == section); continue; }
                foreach (var c in cells[s]) { int k = c.Index + top[s] * Cols[s]; bool on = k < spots[s].Count; c.Root.Show(on); if (on) Paint(c, spots[s][k], s == section && k == cur[s]); }
            }
            var it = Current?.Item; if (it != null && Known(it)) { name.color = Ui.Tier(it); name.Set(it.DisplayName + (it.Stackable && it.StackCount > 1 ? " ×" + it.StackCount : "")); info.Set(Details(it)); } else { name.color = Ui.Dim; name.Set(it == null ? "" : Search.Look(it, out var by, out _) ? by.Name + Ui.L(" 正在搜", " is searching") : Ui.L("还没搜出来", "Not searched yet")); info.Set(it != null && !Search.Look(it, out _, out _) ? (p.Keyboard ? Ui.L("[左键] 先搜这件", "[LMB] Search this first") : Ui.L("[A] 先搜这件", "[A] Search this first")) : ""); }
            bool grid = Grid(1) || Grid(2); if (carry != null) { name.color = Ui.Tier(carry); name.Set(carry.DisplayName); info.Set(Ui.L("绿底能放，橙底对调，红底不行", "Green fits, amber swaps, red blocked")); hint.Set(p.Keyboard ? Ui.L("[左键/E] 放下　[Q] 旋转　[Tab] 取消", "[LMB/E] Place  [Q] Rotate  [Tab] Cancel") : Ui.L("[A] 放下　[L3] 旋转　[LB/RB] 换栏　[B] 取消", "[A] Place  [L3] Rotate  [LB/RB] Section  [B] Cancel")); return; }
            hint.Set(p.Keyboard ? Ui.L("[左键/E] 拿放　[右键/F] 使用装备　[G] 丢下　[R] 全拿　[T] 整理　[V] 安全箱　[Tab] 关闭", "[LMB/E] Move  [RMB/F] Use/Equip  [G] Drop  [R] Take all  [T] Sort  [V] Safe  [Tab] Close")
                : Ui.L("[A] 拿放　[X] 使用装备　[Y] 丢下　[RT] 全拿　[LT] 整理　[LB/RB] 换栏　[B] 关闭", "[A] Move  [X] Use/Equip  [Y] Drop  [RT] Take all  [LT] Sort  [LB/RB] Section  [B] Close") + (p.IsMain ? Ui.L("　[R3] 安全箱", "  [R3] Safe") : "") + (!p.Keyboard && !Coop.Raid && MarketAsk != null ? Ui.L("　[视图] 上架", "  [View] Sell on market") : "") + (!grid ? "" : p.Keyboard ? Ui.L("　长按 [左键/E] 拿起来摆　[Q] 旋转", "  Hold [LMB/E] Carry  [Q] Rotate") : Ui.L("　长按 [A] 拿起来摆　[L3] 旋转", "  Hold [A] Carry  [L3] Rotate")));
        }
        /// <summary>选中的大件尽量整件露出来。</summary>
        private void Reveal(int s)
        {
            int w = ColsOf(s), a, h; if (carry != null && s == section) { a = CarryAt(s, out var f) / w; h = f.y; } else { var it = cur[s] < spots[s].Count ? spots[s][cur[s]].Item : null; if (it == null) return; a = boards[s].Inv.GetIndex(it) / w; h = GridShim.Footprint(it).y; }
            if (a + h > top[s] + RowsOf(s)) top[s] = a + h - RowsOf(s); if (a < top[s]) top[s] = a;
        }
        private static string Details(Item i)
        {
            if (Kit.Is(i)) return Ui.L("基础装备，不能存放，丢掉就没了", "Basic kit: can't be stored, gone if dropped"); string t = i.TotalWeight.ToString("0.0#") + "kg   $" + Price.Of(i).ToString("N0"); if (i.UseDurability) t = Ui.L("耐久 ", "Dur ") + Mathf.CeilToInt(i.Durability) + "/" + Mathf.CeilToInt(i.MaxDurability) + "   " + t; string cal = i.Constants.GetString("Caliber".GetHashCode()); return string.IsNullOrEmpty(cal) ? t : cal + "   " + t;
        }
        private void Paint(Cell c, Spot s, bool sel)
        {
            var i = s.Item; bool known = i != null && Known(i); if (known && c.Live == i && c.Shown == null) c.PopAt = Time.unscaledTime; c.Live = i; c.Pick.Show(sel); Spin(c); c.Bg.color = new Color(0.03f, 0.06f, 0.07f, i != null ? 0.62f : 0.38f);
            bool pic = known && i.Icon != null; c.Icon.enabled = pic; if (pic && c.Shown != i) c.Icon.sprite = i.Icon; c.Shown = known ? i : null; c.Tier.color = known ? Ui.Alpha(Ui.Tier(i), 0.45f) : Color.clear;
            c.Count.Set(!known ? "" : i.Stackable ? i.StackCount.ToString() : i.GetComponent<ItemSetting_Gun>() is ItemSetting_Gun g && g != null ? g.GetBulletCount().ToString() : ""); c.Tag.Set(i == null ? s.Label ?? "" : known ? pic ? "" : i.DisplayName : Search.Look(i, out _, out _) ? "" : "?"); c.Tag.fontSize = i != null && !known ? 34 : 13;
            bool w = known && i.UseDurability; c.Wear.enabled = w; if (w) { float f = Mathf.Clamp01(i.Durability / Mathf.Max(0.01f, i.MaxDurability)); c.Wear.rectTransform.sizeDelta = new Vector2((c.Box.x - 14) * f, 4); c.Wear.color = f > 0.5f ? Ui.Green : f > 0.2f ? Ui.Amber : Ui.Red; }
        }

        /// <summary>每帧转圈。圈和底色用正在搜的人的颜色，所有开着这个箱子的人看到的是同一份进度。</summary>
        public void Spin()
        {
            if (!Open || Box == null) return; if (Grid(2)) { foreach (var c in boards[2].Items) if (c.Root.gameObject.activeSelf) Spin(c); } else foreach (var c in cells[2]) if (c.Root.gameObject.activeSelf) Spin(c);
        }
        private void Spin(Cell c)
        {
            float k = (Time.unscaledTime - c.PopAt) / 0.22f; if (k < 1.3f) c.Root.localScale = Vector3.one * (k < 1 ? 1 + 0.16f * (1 - k) * (1 - k) : 1); else if (c.Root.localScale.x != 1) c.Root.localScale = Vector3.one;
            Player who = null; float f = 0; bool on = c.Section == 2 && Search.Look(c.Live, out who, out f); if (!on) { if (c.Ring != null) c.Track.Show(false); return; }
            if (c.Ring == null)
            {
                c.Track = Ui.Img("track", c.Root, Color.white, Ui.Hoop); c.Ring = Ui.Img("ring", c.Track.transform, Color.white, Ui.Hoop); c.Ring.rectTransform.Fill(); c.Ring.type = Image.Type.Filled; c.Ring.fillMethod = Image.FillMethod.Radial360; c.Ring.fillOrigin = (int)Image.Origin360.Top; c.Ring.fillClockwise = true;
                c.Chip = Ui.Img("chip", c.Track.transform, Color.white).Rounded(6); c.Who = Ui.Label("t", c.Chip.transform, "", 17, Ui.Ink, TextAlignmentOptions.Center, true); c.Who.rectTransform.Fill();
            }
            float d = Mathf.Min(c.Box.x, c.Box.y) * 0.64f; c.Track.Show(true); c.Track.rectTransform.Pin(0.5f, 0.5f, 0, 0, d, d); c.Track.color = Ui.Alpha(who.Color, 0.22f); c.Ring.color = who.Color; c.Ring.fillAmount = f; c.Bg.color = Ui.Alpha(Color.Lerp(new Color(0.03f, 0.06f, 0.07f), who.Color, 0.34f), 0.75f);
            c.Chip.color = who.Color; c.Chip.rectTransform.anchorMin = c.Chip.rectTransform.anchorMax = Vector2.one * 0.5f; c.Chip.rectTransform.pivot = new Vector2(1, 0); c.Chip.rectTransform.anchoredPosition = new Vector2(c.Box.x * 0.5f - 4, -c.Box.y * 0.5f + 4); c.Chip.rectTransform.sizeDelta = new Vector2(30, 21); c.Who.Set("P" + (who.Index + 1));
        }

        // ---- 操作 ----
        public void Tick(Gamepad g)
        {
            if (Time.frameCount <= openedAt + 1 || !Guard()) return; if (away) { away = false; Refresh(); } bool shop = !Coop.Raid && MarketAsk != null && carry == null; if (shop && g.selectButton.wasPressedThisFrame) { Sell(); return; } var v = g.leftStick.ReadValue(); var d = new Vector2Int(g.dpad.right.isPressed || v.x > 0.6f ? 1 : g.dpad.left.isPressed || v.x < -0.6f ? -1 : 0, g.dpad.up.isPressed || v.y > 0.6f ? -1 : g.dpad.down.isPressed || v.y < -0.6f ? 1 : 0); Nav(d);
            if (g.leftShoulder.wasPressedThisFrame) section = (section + 2) % 3; if (g.rightShoulder.wasPressedThisFrame) section = (section + 1) % 3;
            Turn(g.leftStickButton.wasPressedThisFrame); Act(Press(g.buttonSouth.wasPressedThisFrame, g.buttonSouth.isPressed), g.buttonWest.wasPressedThisFrame, g.buttonNorth.wasPressedThisFrame, g.rightTrigger.wasPressedThisFrame, g.leftTrigger.wasPressedThisFrame, g.rightStickButton.wasPressedThisFrame, g.buttonEast.wasPressedThisFrame || !shop && g.selectButton.wasPressedThisFrame);
        }
        private bool away; private static System.Reflection.MethodInfo marketAsk; private static bool marketLooked;
        /// <summary>装了「离线交易行」时，基地里按视图键给选中的东西开上架卡片，卡片开在自己的画面里。</summary>
        private static System.Reflection.MethodInfo MarketAsk { get { if (!marketLooked) { marketLooked = true; marketAsk = System.AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Market")?.GetType("Market.SellView")?.GetMethod("Ask"); } return marketAsk; } }
        private void Sell() { var it = Current?.Item; if (it == null || !Known(it) || Screens.Busy(p)) return; string no; using (Scope.As(p)) no = (string)MarketAsk.Invoke(null, new object[] { it }); if (no != null) Hud.Say(p, no); else away = true; }
        public void TickKeyboard()
        {
            var k = Keyboard.current; if (k == null || Time.frameCount <= openedAt + 1 || !Guard()) return; bool Is(Key a, Key b) => k[a].isPressed || k[b].isPressed; Nav(new Vector2Int(Is(Key.D, Key.RightArrow) ? 1 : Is(Key.A, Key.LeftArrow) ? -1 : 0, Is(Key.W, Key.UpArrow) ? -1 : Is(Key.S, Key.DownArrow) ? 1 : 0));
            bool click = false, right = false; var m = Mouse.current;
            if (m != null)
            {
                var at = m.position.ReadValue(); foreach (var l in cells) foreach (var c in l) if (c.Root.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(c.Root, at, null)) { if (m.delta.ReadValue().sqrMagnitude > 0.1f || m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame) { section = c.Section; cur[section] = c.Index + top[section] * Cols[section]; } click = m.leftButton.wasPressedThisFrame; right = m.rightButton.wasPressedThisFrame; }
                for (int s = 1; s < 3; s++) if (Grid(s) && RectTransformUtility.RectangleContainsScreenPoint(boards[s].Root, at, null) && RectTransformUtility.ScreenPointToLocalPointInRectangle(boards[s].Root, at, null, out var q))
                {
                    var b = boards[s]; int n = (Mathf.Clamp((int)((b.Root.rect.yMax - q.y) / b.Pitch), 0, b.Rows - 1) + top[s]) * b.Cols + Mathf.Clamp((int)((q.x - b.Root.rect.xMin) / b.Pitch), 0, b.Cols - 1); if (n >= spots[s].Count) continue;
                    if (m.delta.ReadValue().sqrMagnitude > 0.1f || m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame) { section = s; cur[s] = n; } click = m.leftButton.wasPressedThisFrame; right = m.rightButton.wasPressedThisFrame;
                }
                float w = m.scroll.ReadValue().y; if (Mathf.Abs(w) > 0.1f) cur[section] = Mathf.Clamp(cur[section] - (int)Mathf.Sign(w) * ColsOf(section), 0, Mathf.Max(0, spots[section].Count - 1));
            }
            Turn(k.qKey.wasPressedThisFrame); Act(Press(click || k.eKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame, k.eKey.isPressed || k.enterKey.isPressed || m != null && m.leftButton.isPressed), right || k.fKey.wasPressedThisFrame, k.gKey.wasPressedThisFrame, k.rKey.wasPressedThisFrame, k.tKey.wasPressedThisFrame, k.vKey.wasPressedThisFrame, false);
        }
        /// <summary>离箱子太远或倒地就关上。</summary>
        private bool Guard()
        {
            if (p.Duck == null || !p.Alive) { Close(); return false; }
            if (fromBox && Box == null) { Close(); return false; } // 箱子被游戏或别的模组收走了
            if (Box != null && (Box.Inventory == null || (Box.transform.position - p.Duck.transform.position).magnitude > 5f)) { Close(); return false; } return true;
        }
        private void Nav(Vector2Int d)
        {
            if (d == Vector2Int.zero) { held = d; repeat = 0; return; } if (d == held) { repeat -= Time.unscaledDeltaTime; if (repeat > 0) return; repeat = 0.09f; } else { repeat = 0.32f; held = d; }
            int c = ColsOf(section), i = cur[section], n = spots[section].Count, x = i % c + d.x, y = i / c + d.y;
            // 大件算一整块，一步跨过去；拿着东西时一格一格走
            if (Grid(section) && carry == null && Current?.Item is Item big && big != null) { int a = boards[section].Inv.GetIndex(big); var f = GridShim.Footprint(big); if (d.x > 0) x = a % c + f.x; else if (d.x < 0) x = a % c - 1; if (d.y > 0) y = a / c + f.y; else if (d.y < 0) y = a / c - 1; }
            if (x < 0 || x >= c)
            {
                int to = section + (x < 0 ? -1 : 1); if (to < 0 || to > 2 || carry != null && to == 0) return; int row = Mathf.Clamp(Mathf.RoundToInt((y - top[section]) * PitchOf(section) / PitchOf(to)), 0, RowsOf(to) - 1); section = to; cur[to] = Mathf.Clamp((top[to] + row) * ColsOf(to) + (x < 0 ? ColsOf(to) - 1 : 0), 0, Mathf.Max(0, spots[to].Count - 1)); return;
            }
            if (y < 0) return; int k = y * c + x; if (k < n) cur[section] = k; else if (d.y > 0 && i / c < (n - 1) / c) cur[section] = n - 1;
        }

        // ---- 拿起来自己摆 ----
        /// <summary>有格子栏时，短按拿放，长按拿起来；没有时和原来一样按下就算。</summary>
        private bool Press(bool down, bool held)
        {
            if (!Grid(1) && !Grid(2)) return down; if (carry != null) { lifted = true; if (down) Drop1(); return false; }
            if (down) { holdAt = Time.unscaledTime; lifted = false; } if (holdAt < 0) return false; if (!held) { holdAt = -1; return !lifted; } if (!lifted && Time.unscaledTime - holdAt > 0.28f) { lifted = true; holdAt = -1; Lift(); } return false;
        }
        private void Lift()
        {
            var it = Current?.Item; if (it == null || !Known(it) || it.InInventory == null || !(p.Duck.CanEditInventory() || p.Duck.interactAction.Running)) return; if (it.Sticky && !p.IsMain) { Hud.Say(p, Ui.L("任务物品要由玩家 1 拿", "Quest items are for P1")); return; }
            carry = it; carryFrom = it.InInventory; carryTurned = GridShim.Turned(it); if (Grid(section)) cur[section] = boards[section].Inv.GetIndex(it); Refresh();
        }
        private void Drop1()
        {
            if (section == 0) return; var it = carry; bool ok; if (Grid(section)) { ok = Judge(section, out int at) != 0 && GridShim.Place(boards[section].Inv, it, at, carryTurned, cur[section]); } else ok = section == 2 && Box != null && carryFrom != Box.Inventory && Bags.Put(it, Box.Inventory);
            if (!ok) { Hud.Say(p, Kit.Is(it) && section == 2 ? Ui.L("基础装备不能存放", "Basic kit can't be stored") : Ui.L("这里放不下", "Won't fit here")); return; } carry = null; Bags.Sound(it, p.Duck); Refresh();
        }
        private void Turn(bool on)
        {
            if (!on) return; if (carry != null) { var z = GridShim.Size(carry); if (z.x != z.y) carryTurned = !carryTurned; Refresh(); return; } var it = Grid(section) ? Current?.Item : null; if (it == null || !Known(it) || it.Sticky && !p.IsMain) return;
            var f = GridShim.Size(it); if (f.x == f.y) return; if (GridShim.Rotate(it)) { cur[section] = boards[section].Inv.GetIndex(it); Bags.Sound(it, p.Duck); } else Hud.Say(p, Ui.L("转不开", "No room to rotate")); Refresh();
        }
        private void Act(bool move, bool use, bool drop, bool all, bool sort, bool safe, bool close)
        {
            if (carry != null) { if (close) carry = null; else if (section == 0) section = 1; Refresh(); return; } if (close) { Close(); return; } var s = Current; var it = s?.Item; bool known = it != null && Known(it);
            // 画面上看到的那件已经不在了：别人刚拿走。什么都不做，马上刷新
            if (section == 2 && (move || use || drop)) { var was = cur[2] < seen[2].Length ? seen[2][cur[2]] : null; if (!ReferenceEquals(was, null) && was != it || ReferenceEquals(was, null) && it != null) { if (!ReferenceEquals(was, null)) Hud.Say(p, Ui.L("被别人先拿走了", "Someone took it first")); Refresh(); return; } }
            if (move && it != null && !known && Box != null && section == 2) { Search.Pick(p, it); Refresh(); return; } var bag = p.Duck.CharacterItem.Inventory; bool can = p.Duck.CanEditInventory() || p.Duck.interactAction.Running;
            if (sort) bag.Sort(); if (all && can) { bool full = false; foreach (var x in spots[2].Select(q => q.Item).Where(x => x != null).Distinct().ToList()) if (Known(x) && !(x.Sticky && !p.IsMain) && !Bags.Take(p, x, Box != null ? Box.Inventory : null)) { full = true; if (!Grid(1)) break; } if (full) Hud.Say(p, Ui.L("背包满了", "Bag is full")); }
            if (known && can)
            {
                if (move) Move(it, bag); else if (use) { if (Bags.Use(p, it)) { Close(); return; } } else if (drop) { if (it.PluggedIntoSlot == null || Unequip(it, false)) Bags.Drop(p, it); }
                else if (safe && p.IsMain && PetProxy.PetInventory != null && it.InInventory != PetProxy.PetInventory) { if (it.PluggedIntoSlot == null && !Bags.Put(it, PetProxy.PetInventory)) Hud.Say(p, Ui.L("安全箱放不下", "Safe box is full")); }
            }
            Refresh();
        }
        private void Move(Item it, Inventory bag)
        {
            if (section == 2) { Bags.Take(p, it, Box != null ? Box.Inventory : null); return; }
            if (it.InInventory == bag) { if (Box == null) { Bags.Use(p, it); return; } if (Kit.Is(it)) Hud.Say(p, Ui.L("基础装备不能存放", "Basic kit can't be stored")); else if (Bags.Put(it, Box.Inventory)) Bags.Sound(it, p.Duck); else Hud.Say(p, Ui.L("放不进去", "Won't fit")); return; }
            if (it.PluggedIntoSlot != null) { if (Unequip(it, true) && Bags.Put(it, bag)) Bags.Sound(it, p.Duck); return; }
            if (!Bags.Put(it, bag)) Hud.Say(p, Ui.L("背包满了", "Bag is full"));
        }
        /// <summary>脱背包前要先腾出位置，避免东西掉一地。</summary>
        private bool Unequip(Item it, bool toBag)
        {
            var bag = p.Duck.CharacterItem.Inventory; if (it.Sticky && !toBag) { Hud.Say(p, Ui.L("这个不能丢", "Can't drop this")); return false; }
            if (toBag && !GridShim.CanFit(bag, it)) { Hud.Say(p, Ui.L("背包满了", "Bag is full")); return false; }
            if (it == p.Duck.BackpackSlot()?.Content && !p.IsMain && !GridShim.Is(bag)) { var st = it.GetStat("InventoryCapacity".GetHashCode()); int room = Mathf.RoundToInt(p.Duck.InventoryCapacity), used = bag.GetItemCount() + (toBag ? 1 : 0); float gives = PackSize(it); if (used > room - gives) { Hud.Say(p, Ui.L("先把背包里的东西清掉一些", "Empty the backpack first")); return false; } }
            return true;
        }
        private static float PackSize(Item pack) { if (pack.Modifiers == null) return 0; float n = 0; foreach (var m in pack.Modifiers) if (m != null && m.Key == "InventoryCapacity") n += m.Value; return n; }
    }
}
