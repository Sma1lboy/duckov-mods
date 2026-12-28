using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using Motion;
using TacticalLootUI;
using TMPro;
using Trophy.Core;
using UnityEngine;

namespace Trophy
{
    /// <summary>屋里摆的东西：枪墙在中间，左边人物台和战绩，右边战利品架。</summary>
    internal sealed partial class Room
    {
        private const float GunStep = 2.15f, Wide1 = 2f; private List<Wall.Panel> panels = new List<Wall.Panel>();
        /// <summary>先算好要多长的墙。枪按皮肤商城的清单来，排法见 Wall。</summary>
        private void Plan() { panels.Clear(); if (Skins.Look()) panels = Wall.Plan(Skins.Guns.Select(g => (g, Skins.Shades(g).Length)), GunStep, 0.5f, 0.6f, out half); if (panels.Count == 0) half = 3.6f; }
        private void Fill()
        {
            if (panels.Count > 0) try { GunWall(); } catch (Exception e) { Debug.LogError("[Trophy] 枪墙 " + e); }
            else try { Pegs(); } catch (Exception e) { Debug.LogError("[Trophy] 挂自己的枪 " + e); }
            try { things.Add(new Table(this, held)); } catch (Exception e) { Debug.LogError("[Trophy] 拆枪桌 " + e); }
            try { Rack(); } catch (Exception e) { Debug.LogError("[Trophy] 战利品架 " + e); } try { things.Add(new Figure(this, duck, new Vector3(-half - 1.75f, 0, 4.7f))); } catch (Exception e) { Debug.LogError("[Trophy] 人物台 " + e); } try { Score(); } catch (Exception e) { Debug.LogError("[Trophy] 战绩墙 " + e); }
        }

        // ---- 枪墙 ----
        private void GunWall()
        {
            var all = Skins.All(); foreach (var w in panels)
            {
                float mid = w.Mid; int n = w.Tones; Box("panel", mid, Back1 - 0.03f, w.Wide, 0.08f, 2.1f, 3.5f, Hex(0x2B2724), null); var mine = w.Guns; int rows1 = panels.Max(p => p.Guns.Length); /* 几块板的排要对齐 */ float gap = rows1 > 2 ? 1.08f : 1.32f, top = rows1 > 2 ? 3.2f : rows1 > 1 ? 2.98f : 2.3f;
                for (int c = 0; c < n; c++)
                {
                    float x = mid + (c - (n - 1) / 2f) * GunStep; var on = new List<Hung>(); Spot(x, all.Any(o => o.Color == c && mine.Contains(o.Gun)));
                    for (int r = 0; r < mine.Length; r++) on.Add(new Hung(this, mine[r], new Vector3(x, top - r * gap, Back1 - 0.3f), all.Where(o => o.Color == c && o.Gun == mine[r]).OrderByDescending(o => o.Fine).ThenBy(o => o.Wear).ToList(), rows1 > 2 ? 1.75f : Wide1)); things.Add(new Bay(this, on));
                }
            }
        }
        // ---- 没装皮肤商城：这面墙挂自己现有的枪，一种一把，最多六把 ----
        private void Pegs()
        {
            var mine = Table.Mine(held).GroupBy(i => i.TypeID).Select(g => g.Key).Take(6).ToList(); Box("panel", 0, Back1 - 0.03f, 6.9f, 0.08f, 2.1f, 3.5f, Hex(0x2B2724), null); var order = new[] { 1, 0, 2 }; // 最值钱的在正中
            for (int c = 0; c < 3; c++) { float x = (order[c] - 1) * GunStep; var on = new List<Peg>(); for (int r = 0; r < 2; r++) { var at = new Vector3(x, 2.98f - r * 1.32f, Back1 - 0.3f); Hooks(at); int i = r * 3 + c; if (i < mine.Count) on.Add(new Peg(this, mine[i], at)); } Spot(x, on.Count > 0); if (on.Count > 0) things.Add(new Pair(on)); }
            if (mine.Count == 0) { var p = Plate(new Vector3(0, 2.3f, Back1 - 0.5f), 400, 62, 0.62f); Write(p, Ui.L("有了枪，就会挂在这里", "Your guns will hang here"), 0, 19, 400, 18, Ui.Text, TextAlignmentOptions.Top); }
        }
        private void Hooks(Vector3 at) { foreach (int q in new[] { -1, 1 }) { Shape(PrimitiveType.Cube, at + new Vector3(q * 0.34f, -0.2f, 0.12f), new Vector3(0.05f, 0.05f, 0.3f), Vector3.zero, Hex(0x8A7048)); Shape(PrimitiveType.Cube, at + new Vector3(q * 0.34f, -0.15f, -0.04f), new Vector3(0.05f, 0.13f, 0.04f), Vector3.zero, Hex(0x8A7048)); } }
        private sealed class Peg
        {
            public readonly int Type; public readonly Vector3 Home; private readonly Transform pivot; private float yaw = 90, spin;
            public Peg(Room r, int type, Vector3 at) { Type = type; Home = at; pivot = new GameObject("gun").transform; pivot.SetParent(r.land, false); pivot.localPosition = at; pivot.localRotation = Quaternion.Euler(0, 90, 0); Show.Of(type, pivot, 1.8f, out _, 0.8f); r.Halo(at + Vector3.forward * 0.2f, 2.2f, 1.3f, Warm * new Color(1, 1, 1, 0.3f)).sortingOrder = -3; r.Pool(at, 1.9f, 2.4f); }
            public void Tick(float dt, float near) { if (near > 0.3f) { spin = Mathf.MoveTowards(spin, 24, dt * 30); yaw += spin * dt; } else { spin = 0; yaw = Mathf.LerpAngle(yaw, 90, 1 - Mathf.Exp(-dt * 6)); } pivot.localPosition = Home + new Vector3(0, 0, Closer.z) * Mathf.SmoothStep(0, 1, near); pivot.localRotation = Quaternion.Euler(0, yaw, 0); }
        }
        /// <summary>上下两把共用一个站位。只看，不能拿。</summary>
        private sealed class Pair : Exhibit
        {
            private readonly List<Peg> guns; private int at; public Pair(List<Peg> l) { guns = l; Stand = 3.4f; Reach = GunStep / 2; Far = 4.1f; At = l[0].Home + Closer; } private int Shots => Log.Book != null && Log.Book.shots.TryGetValue(guns[at].Type, out int n) ? n : 0;
            public override string Title => Name(guns[at].Type); public override string Note => Shots > 0 ? Ui.L($"局里打了 {Shots:N0} 发，从装上收藏室算起", $"{Shots:N0} rounds fired in raids since you got this room") : Ui.L("以后在局里打了多少发，会记在这里", "Rounds you fire in raids will be counted here"); public override string Turn => guns.Count > 1 ? Ui.L("看这一列的另一把", "next in this column") : "";
            public override void Next(int way) { at = (at + way + guns.Count) % guns.Count; At = guns[at].Home + Closer; } public override void Tick(float dt, float near) { for (int i = 0; i < guns.Count; i++) guns[i].Tick(dt, i == at ? near : 0); }
        }
        private static readonly Vector3 Closer = new Vector3(0, 0.05f, -1.05f);
        /// <summary>一列枪共用一个站位，Q、E 在这一列里换着看。</summary>
        private sealed class Bay : Exhibit
        {
            private readonly Room room; private readonly List<Hung> guns; private readonly List<(Hung h, int i)> list; private int at; private Hung Now => list.Count > 0 ? list[at].h : null; private Owned One => list.Count > 0 ? list[at].h.Have[list[at].i] : null;
            public Bay(Room r, List<Hung> guns) { room = r; this.guns = guns; list = guns.SelectMany(g => g.Have.Select((_, i) => (g, i))).ToList(); var p = Now ?? guns[0]; Stand = 3.4f; Reach = GunStep / 2; Far = 4.1f; if (list.Count == 0) Reach = -1; /* 没有的不用凑近 */ At = p.Home + Closer; }
            public override string Title => One == null ? "" : Skins.GunName(One.Gun) + "　" + One.Shade.Name + "　" + One.Quality; public override Color Tone => Color.Lerp(Color.white, One.Shade.Glow, 0.35f); public override string Note => One.Grade + Ui.L("　磨损 ", "   wear ") + (One.Wear * 100).ToString("0.00"); private bool Worn => Skins.Worn(One.Gun) == One.Id;
            public override string Act => Worn ? Ui.L("正在用，按一下换回原样", "In use, press to take off") : Ui.L("换上", "Use this"); public override string Turn => list.Count > 1 ? Ui.L("看这一列的另一把", "next in this column") : "";
            public override void Use() { bool off = Worn; if (!(off ? Skins.Off(One.Gun) : Skins.Wear(One))) { Duckov.UI.NotificationText.Push(Ui.L("现在换不了皮肤", "Can't change skins right now")); return; } if (off) room.Give(null); else { room.hush = true; room.Give(Now); } }
            public override void Next(int way) { at = (at + way + list.Count) % list.Count; Now.Pick(list[at].i); At = Now.Home + Closer; }
            public override void Tick(float dt, float near) { foreach (var g in guns) g.Tick(dt, g == Now ? near : 0); }
        }

        // ---- 拿在手里 ----
        private Hung taken; private Item copy; /// <summary>从墙上取一把，之前那把回墙上。给空就是只放回去。</summary>
        private void Give(Hung g) { if (taken != null && taken != g) taken.Out = false; if (g == taken && g != null && copy != null) return; taken = g; Empty(); if (g != null) g.Out = true; }
        /// <summary>飞到手边了，换成真拿着的样子。拿的是展示用的一把，不在背包里，出门就没了；皮肤由商城照常套上。</summary>
        private void Hold(Hung g) { if (taken != g || !on || leaving || copy != null) return; copy = ItemAssetsCollection.InstantiateSync(g.Type); if (copy == null) return; copy.gameObject.name = "Trophy_copy"; duck.agentHolder.ChangeHoldItem(copy); }
        private void Empty() { if (copy == null) return; if (!copy.IsBeingDestroyed) { if (duck != null && duck.CurrentHoldItemAgent != null && duck.CurrentHoldItemAgent.Item == copy) duck.agentHolder.ChangeHoldItem(null); copy.AgentUtilities.ReleaseActiveAgent(); copy.DestroyTree(); } copy = null; }
        private Vector3 Hand => land.InverseTransformPoint(duck.characterModel != null && duck.characterModel.RightHandSocket != null ? duck.characterModel.RightHandSocket.position : duck.transform.position + Vector3.up);

        /// <summary>挂在墙上的一把。没有的只留很淡的轮廓；有的先是轮廓，贴图备好就亮出来。</summary>
        private sealed class Hung
        {
            public readonly Vector3 Home; public readonly List<Owned> Have; public readonly int Type; public bool Out; private readonly Room room; private readonly Transform pivot; private readonly float wide; private GameObject shape, model; private Component skin; private float yaw = 90, spin, wait, fly; private Spring pop = new Spring(1, Feel.Soft); private readonly SpriteRenderer halo; private Color glow; private static int turn1;
            public Hung(Room r, int gun, Vector3 at, List<Owned> have, float wide)
            {
                room = r; Type = gun; Home = at; Have = have; this.wide = wide; pivot = new GameObject("gun").transform; pivot.SetParent(r.land, false); pivot.localPosition = at; pivot.localRotation = Quaternion.Euler(0, 90, 0); shape = Show.Of(gun, pivot, wide, out _); if (shape != null) foreach (var m in shape.GetComponentsInChildren<MeshRenderer>(true)) { m.sharedMaterials = Enumerable.Repeat(r.Pot(Hex(0x282421)), m.sharedMaterials.Length).ToArray(); m.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
                if (have.Count == 0) return; r.Hooks(at);
                halo = r.Halo(at + Vector3.forward * 0.2f, wide * 1.25f, wide * 0.72f, Color.clear); halo.sortingOrder = -3; r.Pool(at, 1.9f, 2.4f); wait = 0.15f + turn1++ % 14 * 0.12f; Pick(0, false);
            }
            private int want = -1; private bool next; public void Pick(int i, bool now = true) { if (i == want) return; want = i; next = true; if (now) wait = 0; }
            private void Load()
            {
                next = false; if (model != null) Destroy(model); model = Show.Of(Type, pivot, wide, out _); if (model == null) return; try { skin = Skins.Hang(model, Have[want]); foreach (var m in model.GetComponentsInChildren<MeshRenderer>(true)) m.forceRenderingOff = true; } catch (Exception e) { Debug.LogWarning("[Trophy] 皮肤没套上: " + e.Message); skin = null; Destroy(model); model = null; }
            }
            private bool lit; public void Tick(float dt, float near)
            {
                if (Have.Count == 0) return; if (next && (wait -= dt) <= 0) { lit = false; Load(); }
                if (!lit && skin != null && Skins.Ready(skin)) { lit = true; foreach (var m in model.GetComponentsInChildren<MeshRenderer>(true)) { m.forceRenderingOff = false; m.sortingOrder = -2; /* 通透的零件要比拆枪桌那块暗幕先画，才会被它压暗 */ } Show.Fit(model, pivot, wide); if (shape != null) shape.SetActive(false); pop.Set(0.86f); pop.To = 1; glow = Color.Lerp(Warm, Have[want].Shade.Glow, 0.45f); }
                bool was = fly >= 1; fly = Mathf.MoveTowards(fly, Out ? 1 : 0, dt / 0.75f); if (Out && fly >= 1 && !was) room.Hold(this); float k = Mathf.SmoothStep(0, 1, fly); pivot.gameObject.SetActive(fly < 1);
                pop.Step(dt); if (near > 0.3f && !Out) { spin = Mathf.MoveTowards(spin, 24, dt * 30); yaw += spin * dt; } else { spin = 0; if (!Out) yaw = Mathf.LerpAngle(yaw, 90, 1 - Mathf.Exp(-dt * 6)); }
                var at = Home + new Vector3(0, 0, Closer.z) * Mathf.SmoothStep(0, 1, near); if (k > 0) at = Vector3.Lerp(at, room.Hand, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.45f; pivot.localPosition = at; pivot.localRotation = Quaternion.Euler(0, yaw + 180 * k, 0); pivot.localScale = Vector3.one * pop.X * Mathf.Lerp(1, 0.5f, k);
                halo.color = new Color(glow.r, glow.g, glow.b, lit ? Mathf.Lerp(0.5f, 0.12f, k) : 0);
            }
        }

        // ---- 战利品架：上层三件是自己挑的，最值钱的一件单独在玻璃罩里 ----
        private Transform rack; private float RackX => half + 0.95f; private const int Most = 17, Cols = 7; private const float Step = 0.92f;
        private void Rack()
        {
            Color wood = Hex(0x8A6A4C), dark = Hex(0x2B2522); float w = Cols * Step + 0.1f, mid = RackX + w / 2; Box("frame", mid, Back1 - 0.03f, w + 0.2f, 0.08f, 1.95f, 3.5f, Hex(0x2E2A27), null); foreach (int q in new[] { -1, 1 }) Box("post", mid + q * (w / 2 + 0.05f), Back1 - 0.32f, 0.1f, 0.64f, 1.85f, 3.7f, dark, null);
            for (int r = 0; r < 3; r++) { Box("shelf", mid, Back1 - 0.34f, w, 0.64f, ShelfY(r) - 0.04f, 0.08f, wood, null); foreach (float q in new[] { -2.2f, 0, 2.2f }) Lamp(mid + q, Back1 - 0.75f, 2.5f, Warm * (r == 0 ? 1.7f : 1.3f), ShelfY(r) + 0.6f); } Solid(mid, Back1 - 0.34f, w, 0.65f, 2); foreach (float q in new[] { -2, 0, 2 }) Spot(mid + q, true);
            var view = new Stand1(this); view.Reach = w / 2; view.At = new Vector3(mid, 2, Back1 - 0.4f); view.Mid = mid; view.Stand = 3.2f; Stock(view); things.Add(view); var b = Log.Book; Piece best = null; b?.Order(Most, out best); Dome(mid + w / 2 + 1.55f, best);
            if (b == null || b.shelf.Count == 0) { var p = Plate(new Vector3(mid, 1.95f, Back1 - 0.68f), 400, 62, 0.62f); Write(p, Ui.L("第一件红色的东西带出来以后，会摆在这里", "The first red item you bring out will stand here"), 0, 19, 400, 18, Ui.Text, TextAlignmentOptions.Top); }
        }
        private static float ShelfY(int r) => r == 0 ? 2.52f : r == 1 ? 1.55f : 0.68f;
        private void Stock(Stand1 view)
        {
            if (rack != null) Destroy(rack.gameObject); rack = new GameObject("stock").transform; rack.SetParent(land, false); view.Items.Clear(); var l = Log.Book == null ? new List<Piece>() : Log.Book.Order(Most, out _);
            for (int k = 0; k < l.Count; k++) { bool top = k < Book.Front; int c = (k - Book.Front) % Cols, r = top ? 0 : 1 + (k - Book.Front) / Cols; float x = top ? view.Mid + (k - 1) * 2.1f : view.Mid + (c - (Cols - 1) / 2f) * Step; var at = new Vector3(x, ShelfY(r), Back1 - 0.38f); Set(rack, l[k], at, top ? 1.15f : 0.62f, top ? 0.68f : 0.52f, top ? 180 : 88); view.Items.Add((l[k], at + Vector3.up * (top ? 0.36f : 0.26f), top)); }
        }
        /// <summary>有模型的摆模型；没有的做成立着的小展牌，微微后仰，后面有撑脚。</summary>
        private Transform Set(Transform on, Piece p, Vector3 at, float wide, float high, float label)
        {
            var i = ItemAssetsCollection.GetPrefab(p.type); if (i == null) return null; var hold = new GameObject("piece").transform; hold.SetParent(on, false); hold.localPosition = at;
            if (Show.Of(p.type, hold, wide, out float tall, high) != null) { hold.localPosition = at + Vector3.up * (tall / 2 + 0.02f); hold.localRotation = Quaternion.Euler(0, i.GetComponent<ItemSetting_Gun>() != null ? 78 : 205, 0); if (Thin(tall, wide)) { hold.localRotation *= Lean; float low = hold.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).Select(r => r.bounds.min.y).DefaultIfEmpty(hold.position.y).Min(); hold.position += Vector3.up * (on.TransformPoint(at).y + 0.02f - low); } }
            else if (i.Icon != null)
            {
                float s = Mathf.Min(wide, high) * 0.92f; hold.localRotation = Quaternion.Euler(9, -8, 0); void Part(Vector3 pos, Vector3 size, Color c) { var g = Shape(PrimitiveType.Cube, pos, size, Vector3.zero, c); g.transform.SetParent(hold, false); g.transform.localPosition = pos; g.transform.localScale = size; g.transform.localRotation = Quaternion.identity; }
                Part(new Vector3(0, s / 2 + 0.03f, 0), new Vector3(s, s, 0.05f), Hex(0xA98A5C)); Part(new Vector3(0, s / 2 + 0.03f, -0.026f), new Vector3(s * 0.9f, s * 0.9f, 0.02f), Hex(0x3B3733)); Part(new Vector3(0, 0.02f, 0.02f), new Vector3(s * 0.7f, 0.04f, 0.22f), Hex(0x6E5A3E)); var r = new GameObject("icon").AddComponent<SpriteRenderer>(); r.sprite = i.Icon; r.transform.SetParent(hold, false); r.transform.localPosition = new Vector3(0, s / 2 + 0.03f, -0.045f); r.transform.localScale = Vector3.one * (s * 0.8f / Mathf.Max(0.01f, Mathf.Max(i.Icon.bounds.size.x, i.Icon.bounds.size.y)));
            }
            if (label > 0) { bool big = label > 100; float tall1 = big ? 17 : 13.5f, size = big ? 12.5f : 10; var t = Plate(at + new Vector3(0, -0.1f - tall1 / 200, -0.35f), label, tall1, 0.92f); t.parent.SetParent(on, true); var w = Write(t, i.DisplayName, 3, 0, label - 6, size, Ui.Text, TextAlignmentOptions.Center); w.enableAutoSizing = true; w.fontSizeMin = 5; w.fontSizeMax = size; w.rectTransform.sizeDelta = new Vector2(label - 6, tall1); ((RectTransform)t.parent).sizeDelta = new Vector2(Mathf.Min(label, w.GetPreferredValues(i.DisplayName).x * 1.02f + 10), tall1); w.rectTransform.Fill(3, 0, 3, 0); /* 挂在木条下面的小铭牌，按字数定宽 */ } return hold;
        }
        /// <summary>门禁卡这类扁的东西，平放着看不见，立起来摆。</summary>
        private static readonly Quaternion Lean = Quaternion.Euler(-68, 0, 0); private static bool Thin(float tall, float wide) => tall < wide * 0.16f;
        private static string Say(Piece p) => string.Join("　", new[] { p.when.Split(' ')[0], p.map, Ui.L("当时值 ", "worth ") + p.value.ToString("N0") }.Where(s => s != ""));
        private static Color Red(int type) => Ui.OfRarity(Ui.RarityOf(ItemAssetsCollection.GetPrefab(type)));
        private sealed class Stand1 : Exhibit
        {
            private readonly Room room; public readonly List<(Piece p, Vector3 at, bool top)> Items = new List<(Piece, Vector3, bool)>(); public float Mid; private int i; public Stand1(Room r) => room = r; private void Go(int k) { i = k; At = Items[i].at; Far = Items[i].top ? 4 : 3.2f; }
            public override void Come(float x) { if (Items.Count == 0) { At = new Vector3(Mid, 1.95f, Back1 - 0.4f); Far = 9; return; } Go(Enumerable.Range(0, Items.Count).OrderBy(k => Mathf.Abs(Items[k].at.x - x) + (Items[k].top ? 0 : 0.3f)).First()); }
            private bool Any => Items.Count > 0; private bool Pinned => Log.Book.pins.Contains(Items[i].p.type); public override string Title => Any ? ItemAssetsCollection.GetMetaData(Items[i].p.type).DisplayName : Ui.L("战利品架", "Trophy shelf"); public override Color Tone => Any ? Red(Items[i].p.type) : Ui.Text; public override string Note => Any ? Say(Items[i].p) : Ui.L("第一次带出来的稀有东西会留在这里", "Rare items stay here after the first time you extract with them"); public override string Turn => Items.Count > 1 ? Ui.L("看下一件", "next") : ""; public override string Act => !Any ? "" : Pinned ? Ui.L("从最上层放回去", "Move back") : Ui.L("摆到最上层", "Put on the top shelf");
            public override void Next(int way) => Go((i + way + Items.Count) % Items.Count);
            public override void Use() { if (!Any) return; int t = Items[i].p.type; Log.Pin(t); room.Stock(this); Go(Mathf.Max(0, Items.FindIndex(x => x.p.type == t))); }
        }

        // ---- 玻璃罩 ----
        private void Dome(float x, Piece p)
        {
            const float z = 4.35f, y = 1.05f, s = 1.15f, h = 1.2f; Color dark = Hex(0x2B2522), brass = Hex(0xB08D54); Box("plinth", x, z, 1.05f, 1.05f, 0.48f, 0.96f, Hex(0x4A443E), null); Box("cap", x, z, 1.24f, 1.24f, 1, 0.09f, dark, null); Box("cloth", x, z, 1.04f, 1.04f, y + 0.004f, 0.02f, Hex(0x6A2F2A), null); Solid(x, z, 1.2f, 1.2f, 1.6f); Spot(x, true); Lamp(x, z - 0.5f, 2.6f, Warm * 1.8f, y + 0.85f);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) Box("rail", x + a * s / 2, z + b * s / 2, 0.028f, 0.028f, y + h / 2, h, brass, null); foreach (float t in new[] { 0.02f, h }) foreach (int a in new[] { -1, 1 }) { Box("rail", x, z + a * s / 2, s, 0.028f, y + t, 0.028f, brass, null); Box("rail", x + a * s / 2, z, 0.028f, s, y + t, 0.028f, brass, null); }
            var dome = new Dome1 { Stand = 2.2f, Reach = 0.75f, Far = 4.9f, At = new Vector3(x, y + 0.5f, z), Flat = p != null && (ItemAssetsCollection.GetPrefab(p.type)?.ItemGraphic == null), P = p }; if (p != null) { dome.Turned = Set(land, p, new Vector3(x, y + 0.02f, z), 0.86f, 0.8f, 0); if (dome.Turned != null && !dome.Flat) dome.Rest = Quaternion.Inverse(Quaternion.Euler(0, dome.Turned.localEulerAngles.y, 0)) * dome.Turned.localRotation; Halo(new Vector3(x, y + 0.5f, z + 0.5f), 1.1f, 1.2f, new Color(1, 0.86f, 0.62f, 0.3f)); }
            Glass(new Vector3(x, y + h / 2, z - s / 2), new Vector3(0, 0, 0), s, h, 1); Glass(new Vector3(x + s / 2, y + h / 2, z), new Vector3(0, -90, 0), s, h, 0.6f); Glass(new Vector3(x - s / 2, y + h / 2, z), new Vector3(0, 90, 0), s, h, 0.6f); Glass(new Vector3(x, y + h, z), new Vector3(90, 0, 0), s, s, 0.7f);
            var card = Plate(new Vector3(x, 0.62f, z - 0.54f), 88, 24, 0.7f); var w = Write(card, p == null ? Ui.L("留给最值钱的那件", "For your best find") : ItemAssetsCollection.GetMetaData(p.type).DisplayName, 4, 5, 80, 11, Ui.Text, TextAlignmentOptions.Top); w.enableAutoSizing = true; w.fontSizeMin = 6; w.fontSizeMax = 11; things.Add(dome);
        }
        private readonly List<(Material m, Transform t)> panes = new List<(Material, Transform)>(); private Texture2D shine;
        /// <summary>一片玻璃：几乎透明，斜着几道反光，镜头一动反光跟着滑。</summary>
        private void Glass(Vector3 at, Vector3 turned, float w, float h, float power)
        {
            if (shine == null) { shine = new Texture2D(256, 256, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat }; var px = new Color32[256 * 256]; for (int v = 0; v < 256; v++) for (int u = 0; u < 256; u++) { float t = Mathf.Repeat((u + v * 0.55f) / 256f, 1); float Band(float c, float wide, float k) => k * Mathf.Clamp01(1 - Mathf.Abs(t - c) / wide); float soft = 0.05f + Band(0.32f, 0.1f, 0.3f) + Band(0.47f, 0.025f, 0.42f) + Band(0.8f, 0.05f, 0.14f); px[v * 256 + u] = new Color32(235, 244, 255, (byte)(255 * Mathf.Clamp01(soft))); } shine.SetPixels32(px); shine.Apply(); }
            var sh = Shader.Find("Sprites/Default"); if (sh == null) return; var g = Shape(PrimitiveType.Quad, at, new Vector3(w, h, 1), turned, Color.white); var m = new Material(sh) { mainTexture = shine, color = new Color(1, 1, 1, 0.8f * power) }; g.GetComponent<Renderer>().sharedMaterial = m; g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; panes.Add((m, g.transform));
        }
        private void Shine() { var c = GameCamera.Instance; if (c == null) return; var eye = land.InverseTransformPoint(c.renderCamera.transform.position); foreach (var (m, t) in panes) { var d = (t.localPosition - eye).normalized; m.mainTextureOffset = new Vector2(d.x * 1.6f, d.y * 0.8f); } }
        private void Wipe() { foreach (var (m, _) in panes) Destroy(m); panes.Clear(); if (shine != null) Destroy(shine); }
        private sealed class Dome1 : Exhibit
        {
            public Piece P; public Transform Turned; public bool Flat; public Quaternion Rest = Quaternion.identity; private float t; private float yaw = 205; public override string Title => P == null ? Ui.L("空着", "Empty") : ItemAssetsCollection.GetMetaData(P.type).DisplayName; public override Color Tone => P == null ? Ui.Text : Red(P.type); public override string Note => P == null ? Ui.L("带出来的东西里，最值钱的一件会放进来", "Your most valuable find goes in here") : Say(P);
            public override void Tick(float dt, float near) { if (Turned == null) return; yaw += dt * Mathf.Lerp(8, 20, near); t += dt; Turned.localRotation = Flat ? Quaternion.Euler(9, Mathf.Sin(t * 0.7f) * 28, 0) : Quaternion.Euler(0, yaw, 0) * Rest; /* 展牌背面没东西看，只左右摆 */ }
        }

        // ---- 战绩墙 ----
        private readonly List<(Roll r, float to, float wait)> rolls = new List<(Roll, float, float)>(); private bool rolled; private float rollAt;
        private void Score()
        {
            var b = Log.Book ?? new Book(); float x = -half - 4.95f; var p = Plate(new Vector3(x, 2.1f, Back1 - 0.06f), 385, 290, 0.55f); Lamp(x - 0.9f, Back1 - 0.9f, 3.4f, Warm * 1.2f, 2.9f); Lamp(x + 0.9f, Back1 - 0.9f, 3.4f, Warm * 1.2f, 2.9f); int n = 0;
            void Big(string name, float v, string tail, string sub, float cx, float cy, float w, float size, Func<int, string> how = null) { var num = Write(p, "", cx, cy + 16, w, size, Color.white, TextAlignmentOptions.TopLeft, true); Write(p, name, cx, cy, w, 13.5f, Ui.Text); if (sub != "") { var s = Write(p, sub, cx, cy + 16 + size * 1.22f, w, 13, Ui.Text); s.rectTransform.sizeDelta = new Vector2(w, 22); s.overflowMode = TextOverflowModes.Ellipsis; } if (v <= 0 && how == null) { num.text = Ui.L("还没有", "None yet"); num.fontSize = size * 0.6f; num.color = Ui.Dim; return; } var r = new Roll(num, words: how ?? (k => k.ToString("N0") + tail)); r.Set(0); rolls.Add((r, v, n++ * 0.12f)); }
            Big(Ui.L("出击", "Raids"), b.raids, "", "", 26, 22, 150, 40, k => k.ToString("N0")); Big(Ui.L("撤出", "Extracted"), b.outs, "", b.raids > 0 ? Ui.L($"十次里出来 {10f * b.outs / b.raids:0.#} 次", $"{100f * b.outs / b.raids:0}% of raids") : "", 206, 22, 170, 40, k => k.ToString("N0"));
            Big(Ui.L("最值钱的一局", "Best raid"), b.best, "", string.Join("　", new[] { b.bestMap, b.bestWhen.Split(' ')[0] }.Where(s => s != "")), 26, 112, 350, 34); Big(Ui.L("最远一枪", "Longest kill"), b.far, Ui.L(" 米", " m"), b.farGun == 0 ? "" : Name(b.farGun) + (b.farWho == "" ? "" : Ui.L("，打倒 ", ", downed ") + b.farWho), 26, 200, 165, 26); int g = b.Gun; Big(Ui.L("打得最多的枪", "Most fired"), g == 0 ? 0 : b.shots[g], Ui.L(" 发", " rounds"), g == 0 ? "" : Name(g), 206, 200, 170, 26);
        }
        private static string Name(int t) => ItemAssetsCollection.GetMetaData(t).DisplayName;
        /// <summary>人走过来看得见这面墙时，数字才开始滚。</summary>
        private void Rolls(Vector3 me, float dt) { if (rolls.Count == 0) return; if (!rolled) { if (me.x > -half - 0.5f) return; rolled = true; } rollAt += dt; for (int i = rolls.Count - 1; i >= 0; i--) if (rollAt > rolls[i].wait) { rolls[i].r.To(rolls[i].to, 1.1f); rolls.RemoveAt(i); } }
    }

    /// <summary>把物品自带的模型拿来当摆件：脚本、碰撞全部拆掉，只留网格。没有模型的返回空。</summary>
    internal static class Show
    {
        public static GameObject Of(int type, Transform on, float wide, out float tall, float high = 9)
        {
            tall = 0; var i = ItemAssetsCollection.GetPrefab(type); if (i == null || i.ItemGraphic == null) return null; var box = new GameObject("box"); box.SetActive(false); var g = UnityEngine.Object.Instantiate(i.ItemGraphic.gameObject, box.transform); // 先放进没激活的节点，脚本一次都不会跑
            foreach (var l in g.GetComponentsInChildren<SodaPointLight>(true)) { var o = l.gameObject; UnityEngine.Object.DestroyImmediate(l); foreach (var c in new Component[] { o.GetComponent<MeshRenderer>(), o.GetComponent<MeshFilter>() }) if (c != null) UnityEngine.Object.DestroyImmediate(c); } /* 光源自带一个看不见的方块，算进大小会把东西缩得很小、悬在半空 */
            for (int k = 0; k < 4; k++) foreach (var c in g.GetComponentsInChildren<Component>(true).Reverse()) if (c != null && !(c is Transform) && !(c is MeshFilter) && !(c is MeshRenderer)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var t in g.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 0; if (t.name.StartsWith("ShowIf_")) t.gameObject.SetActive(false); else if (t.name.StartsWith("HideIf_")) t.gameObject.SetActive(true); }
            g.transform.SetParent(on, false); UnityEngine.Object.Destroy(box); if (!Fit(g, on, wide, high)) { UnityEngine.Object.Destroy(g); return null; } tall = Size(g, on).size.y; return g;
        }
        private static Bounds Size(GameObject g, Transform on)
        {
            var all = new Bounds(); bool any = false; foreach (var f in g.GetComponentsInChildren<MeshFilter>()) { if (f.sharedMesh == null || f.name.StartsWith("~") && f.sharedMesh.vertexCount < 40) continue; var r = f.GetComponent<MeshRenderer>(); if (r == null || !r.enabled) continue; var m = on.worldToLocalMatrix * f.transform.localToWorldMatrix; var s = f.sharedMesh.bounds; for (int i = 0; i < 8; i++) { var p = m.MultiplyPoint3x4(s.center + Vector3.Scale(s.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1))); if (!any) { any = true; all = new Bounds(p, Vector3.zero); } else all.Encapsulate(p); } } return all;
        }
        /// <summary>缩放到合适的大小，中心对准挂点。</summary>
        public static bool Fit(GameObject g, Transform on, float wide, float high = 9)
        { g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity; g.transform.localScale = Vector3.one; var b = Size(g, on); float big = Mathf.Max(b.size.x, b.size.z); if (big < 0.001f) return false; float k = Mathf.Min(wide / big, high / Mathf.Max(0.001f, b.size.y)); g.transform.localScale = Vector3.one * k; g.transform.localPosition = -b.center * k; return true; }
    }
}
