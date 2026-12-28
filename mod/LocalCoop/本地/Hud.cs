using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.MiniMaps;
using Duckov.Scenes;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>每个画面各一套 HUD。合作时原版全屏 HUD 收起来，退出合作后恢复。</summary>
    internal static class Hud
    {
        private static Canvas canvas; private static readonly Dictionary<Player, Pane> panes = new Dictionary<Player, Pane>(); private static Object token; private static TeamPane team; private static readonly Dictionary<Player, Ui.Frost> frost = new Dictionary<Player, Ui.Frost>(); private static readonly Dictionary<Health, float> hurt = new Dictionary<Health, float>();

        public static void Build()
        {
            Clear(); canvas = Ui.Canvas("Hud", -20); canvas.gameObject.AddComponent<GraphicRaycaster>(); foreach (var p in Coop.Players) { var r = Region(p); frost[p] = Ui.Frost.Of(p.Cam); panes[p] = new Pane(p, r); }
            int n = Coop.Players.Count; Bar(new Vector2(0.5f, 0), new Vector2(0.5f, 1), true); if (n > 2) Bar(new Vector2(0, 0.5f), new Vector2(1, 0.5f), false); if (n == 3) team = new TeamPane(Free(new Rect(0.5f, 0, 0.5f, 0.5f)));
            token = canvas.gameObject; HUDManager.RegisterHideToken(token); Health.OnHurt += OnHurt; Health.OnDead += OnDead;
        }
        public static void Clear()
        {
            Health.OnHurt -= OnHurt; Health.OnDead -= OnDead; hurt.Clear(); if (token != null) HUDManager.UnregisterHideToken(token); token = null; if (canvas != null) Object.Destroy(canvas.gameObject); canvas = null; panes.Clear(); foreach (var f in frost.Values) f?.Drop(); frost.Clear(); team = null; POI.Clear();
        }
        private static void OnHurt(Health h, DamageInfo d)
        {
            hurt[h] = Time.time; var c = h.TryGetCharacter(); var p = Coop.Of(c); if (p != null && panes.TryGetValue(p, out var a)) { a.Flash = 1f; if (d.damageValue >= 1.5f) p.Glow = h.CurrentHealth / Mathf.Max(1, h.MaxHealth) > 0.5f ? 0.5f : 1f; }
            var from = Coop.Of(d.fromCharacter); if (from != null && p == null && panes.TryGetValue(from, out var b)) { b.Feed.Hurt(h, d); }
        }
        private static void OnDead(Health h, DamageInfo d) { var from = Coop.Of(d.fromCharacter); if (from != null && Coop.Of(h.TryGetCharacter()) == null && panes.TryGetValue(from, out var b)) b.Feed.Kill(h, d); }
        private static RectTransform Region(Player p) => Free(Views.RectOf(p));
        private static RectTransform Free(Rect r) { var n = Ui.Node("view", canvas.transform); n.anchorMin = r.min; n.anchorMax = r.max; n.offsetMin = n.offsetMax = Vector2.zero; n.gameObject.AddComponent<RectMask2D>(); return n; }
        private static void Bar(Vector2 a, Vector2 b, bool tall) { var i = Ui.Img("split", canvas.transform, new Color(0.01f, 0.02f, 0.03f, 1)).rectTransform; i.anchorMin = a; i.anchorMax = b; i.offsetMin = i.offsetMax = Vector2.zero; i.sizeDelta = tall ? new Vector2(6, 0) : new Vector2(0, 6); }
        public static Ui.Frost FrostOf(Player p) => frost.TryGetValue(p, out var f) ? f : null;
        public static RectTransform RegionOf(Player p) => panes[p].Root;
        public static void Say(Player p, string s) { if (panes.TryGetValue(p, out var x)) x.Say(s); }
        public static void Snd(Player p, string key) { if (p.Duck != null) AudioManager.Post(key); }

        public static void Tick() { if (canvas == null) return; KillFeed.SeeExp(); bool show = !Coop.FullScreenUi; if (canvas.enabled != show) canvas.enabled = show; foreach (var x in panes.Values) x.Tick(hurt); team?.Tick(); }

        /// <summary>地图上给每名额外玩家一个标记。</summary>
        private static class POI { public static readonly List<Component> All = new List<Component>(); public static void Clear() { foreach (var c in All) if (c != null) Object.Destroy(c); All.Clear(); } }
        public static void MarkOnMap()
        {
            var src = Coop.Players[0].Duck.GetComponent<SimplePointOfInterest>(); if (src == null) return;
            foreach (var p in Coop.Players) if (p.Index > 0 && p.Duck != null && p.Duck.GetComponent<SimplePointOfInterest>() == null) { var s = p.Duck.gameObject.AddComponent<SimplePointOfInterest>(); s.Color = p.Color; s.ShadowColor = src.ShadowColor; s.ShadowDistance = 0; s.Setup(src.Icon, "P" + (p.Index + 1), true); POI.All.Add(s); }
        }

        private class Pane
        {
            public readonly RectTransform Root; public readonly KillFeed Feed; public float Flash;
            private readonly Player p; private readonly bool small; private readonly Image hp, sta, food, water, flash, cross, dot, prog, progBg, evBar; private readonly TextMeshProUGUI name, hpText, mag, res, gun, ammo, prompt, msg, ev, evNum, down, buffs; private readonly RectTransform left, right, evac, downBox, promptBox; private readonly Mark[] marks; private readonly ArmorCell helm, vest; private readonly Image evBadge; private float evLost; private bool evWas; private readonly Foe[] foes = new Foe[10]; private float msgUntil, slow;
            private class Mark { public RectTransform R; public TextMeshProUGUI T; public Image A, Bar; }
            private class Foe { public RectTransform R; public Image Fill; }
            private const float W = 300, Half = 146;

            public Pane(Player p, RectTransform root)
            {
                this.p = p; Root = root; small = Coop.Players.Count > 2; flash = Ui.Img("flash", root, Color.clear); flash.rectTransform.Fill(); foreach (var e in Ui.Edges(flash.transform, Color.white, 14)) e.color = Color.clear;
                for (int i = 0; i < foes.Length; i++) { var r = Ui.Node("foe", root).Pin(0, 0, 0, 0, 76, 7); r.pivot = new Vector2(0.5f, 0); Ui.Img("b", r, new Color(0, 0, 0, 0.65f)).rectTransform.Fill(-1, -1, -1, -1); var f = Ui.Img("f", r, Ui.Red); f.rectTransform.Pin(0, 0.5f, 0, 0, 76, 7); foes[i] = new Foe { R = r, Fill = f }; r.Show(false); }
                cross = Ui.Img("cross", root, Ui.Alpha(p.Color, 0.9f), Ui.Ring); cross.rectTransform.Pin(0, 0, 0, 0, 46, 46); cross.rectTransform.pivot = Vector2.one * 0.5f; dot = Ui.Img("dot", cross.transform, Color.white, Ui.Disc); dot.rectTransform.Pin(0.5f, 0.5f, 0, 0, 7, 7);
                marks = Coop.Players.Where(q => q != p).Select(q => { var r = Ui.Node("mate", root).Pin(0, 0, 0, 0, 130, 30); r.pivot = new Vector2(0.5f, 0); var m = new Mark { R = r, T = Ui.Label("t", r, "", 20, q.Color, TextAlignmentOptions.Center, true) }; m.T.rectTransform.Fill(); m.Bar = Ui.Img("b", r, q.Color); m.Bar.rectTransform.Pin(0.5f, 0, 0, -4, 70, 4); m.A = Ui.Img("a", r, q.Color, Ui.Disc); m.A.rectTransform.Pin(0.5f, 0, 0, -18, 10, 10); return m; }).ToArray();

                // 左下：头盔、护甲、血量、体力、饱腹、水分
                left = Ui.Node("left", root).Pin(0, 0, 26, 22, 480, 118); Shade(left, false); name = Ui.Label("p", left, "P" + (p.Index + 1), 24, Ui.Ink, TextAlignmentOptions.Center, true); var tag = Ui.Img("tag", left, p.Color).Rounded(8); tag.rectTransform.At(152, 8, 46, 30); helm = new ArmorCell(left, 0, Ui.L("头", "Head")); vest = new ArmorCell(left, 74, Ui.L("甲", "Vest")); name.transform.SetParent(tag.transform, false); name.rectTransform.Fill();
                hpText = Ui.Label("hp", left, "", 38, Color.white, TextAlignmentOptions.BottomLeft, true); hpText.rectTransform.At(208, 0, 244, 44); Bg(left, 152, 48, W, 14); hp = Ui.Img("f", left, Color.white); hp.rectTransform.At(152, 48, W, 14); Bg(left, 152, 66, W, 5); sta = Ui.Img("f", left, Ui.Green); sta.rectTransform.At(152, 66, W, 5);
                food = Mini(152, Ui.L("饱食", "Food")); water = Mini(306, Ui.L("水分", "Water")); buffs = Ui.Label("buff", left, "", 18, Ui.Amber, TextAlignmentOptions.BottomLeft); buffs.rectTransform.At(152, -30, 460, 26);

                // 右下：武器和弹药
                right = Ui.Node("right", root).Pin(1, 0, -26, Views.RectOf(p).xMax > 0.99f && Views.RectOf(p).yMin < 0.01f ? 60 : 22, 340, 112); Shade(right, true); gun = Ui.Label("g", right, "", 19, Ui.Dim, TextAlignmentOptions.TopRight); gun.rectTransform.At(0, 0, 340, 26); mag = Ui.Label("m", right, "", 58, Color.white, TextAlignmentOptions.Right, true); mag.rectTransform.At(0, 20, 236, 62); res = Ui.Label("r", right, "", 28, Ui.Dim, TextAlignmentOptions.BottomLeft); res.rectTransform.At(248, 34, 92, 40); ammo = Ui.Label("a", right, "", 19, Ui.Text, TextAlignmentOptions.Right); ammo.rectTransform.At(0, 84, 340, 26);

                // 中间：互动提示、进度、消息、撤离、倒地
                promptBox = Ui.Node("prompt", root); if (small) promptBox.Pin(0.5f, 0, 44, 82, 560, 40); else promptBox.Pin(0.5f, 0.5f, 0, -190, 560, 40);   // 画面矮时放在击杀提示下面，不叠在一起
                prompt = Ui.Label("t", promptBox, "", 25, Color.white, TextAlignmentOptions.Center, true); var pb = Ui.Glass("bg", promptBox, FrostOf(p), 0.6f, 12); pb.transform.SetAsFirstSibling(); pb.rectTransform.Fill(60, 0, 60, 0); prompt.rectTransform.Fill();
                progBg = Ui.Img("pg", root, new Color(0, 0, 0, 0.6f)); progBg.rectTransform.Pin(0.5f, 0.5f, 0, small ? -84 : -146, 170, 9); prog = Ui.Img("f", progBg.transform, p.Color); prog.rectTransform.Pin(0, 0.5f, 1, 0, 168, 7); msg = Ui.Label("msg", root, "", 25, Ui.Text, TextAlignmentOptions.Center, true); msg.rectTransform.Pin(0.5f, 0, small ? 44 : 0, small ? 40 : 210, small ? 440 : 900, 36); if (small) { msg.enableAutoSizing = true; msg.fontSizeMin = 17; msg.fontSizeMax = 25; msg.enableWordWrapping = false; msg.rectTransform.sizeDelta = new Vector2(400, 36); }
                evac = Ui.Node("ev", root).Pin(0.5f, 1, 0, -26, 460, 84); Ui.Glass("bg", evac, FrostOf(p), r: 18).rectTransform.Fill(); evBadge = Badge(evac); ev = Ui.Label("t", evac, "", 23, Ui.Text, TextAlignmentOptions.Left, true); ev.rectTransform.Fill(92, 0, 110, 6); evNum = Ui.Label("n", evac, "", 42, Color.white, TextAlignmentOptions.Right, true); evNum.rectTransform.Fill(0, 0, 18, 6); evBar = Ui.Img("b", evac, Ui.Green); evBar.rectTransform.Pin(0, 0, 16, 0, 428, 5);
                downBox = Ui.Node("down", root).Fill(); Ui.Img("bg", downBox, new Color(0.12f, 0.01f, 0.01f, 0.5f)).rectTransform.Fill(); down = Ui.Label("t", downBox, "", 36, Color.white, TextAlignmentOptions.Center, true); down.rectTransform.Pin(0.5f, 0.5f, 0, small ? 150 : 250, 1000, 120);
                Feed = new KillFeed(p, root, cross.transform, small); downBox.SetSiblingIndex(1); foreach (var r in new Component[] { promptBox, progBg, evac, downBox }) r.Show(false);
            }
            private static void Shade(RectTransform r, bool flip) { var i = Ui.Img("shade", r, new Color(0.01f, 0.03f, 0.04f, 0.6f), Ui.Edge); i.rectTransform.Fill(-26, -14, -40, -22); if (flip) i.transform.localScale = new Vector3(-1, 1, 1); }
            private static void Bg(Transform t, float x, float y, float w, float h) => Ui.Img("bg", t, new Color(1, 1, 1, 0.17f)).rectTransform.At(x, y, w, h);
            private Image Mini(float x, string label) { Ui.Label("l", left, label, 15, Ui.Dim).rectTransform.At(x, 76, 140, 20); Bg(left, x, 98, Half, 5); var i = Ui.Img("f", left, Ui.Text); i.rectTransform.At(x, 98, Half, 5); return i; }
            private static void Fill(Image i, float w, float f, Color c) { f = Mathf.Clamp01(f); var r = i.rectTransform; if (Mathf.Abs(r.sizeDelta.x - w * f) > 0.4f) r.sizeDelta = new Vector2(w * f, r.sizeDelta.y); i.color = c; }
            public void Say(string s) { msg.Set(s); msgUntil = Time.unscaledTime + 2.6f; }

            /// <summary>世界坐标转成本画面里的坐标。返回真表示在镜头前方。</summary>
            private bool Place(Vector3 w, out Vector2 at) { var v = p.Cam.WorldToViewportPoint(w); var s = Root.rect.size; at = new Vector2(v.x * s.x, v.y * s.y); return v.z > 0; }
            private bool Within(Vector2 a) => a.x > 0 && a.y > 0 && a.x < Root.rect.width && a.y < Root.rect.height;

            public void Tick(Dictionary<Health, float> hurt)
            {
                var c = p.Duck; if (c == null || p.Cam == null || c.CharacterItem == null) return; var h = c.Health; bool full = Coop.FullScreenUi; float hpF = h.CurrentHealth / Mathf.Max(1, h.MaxHealth);
                Fill(hp, W, p.Downed ? 0 : hpF, hpF > 0.5f ? Color.white : hpF > 0.25f ? Ui.Amber : Ui.Red); Fill(sta, W, c.CurrentStamina / Mathf.Max(1, c.MaxStamina), Ui.Green); hpText.Set(p.Downed ? "—" : Mathf.CeilToInt(h.CurrentHealth) + "<size=22><color=#8FA1A4> / " + Mathf.CeilToInt(h.MaxHealth) + "</color></size>");
                Flash = Mathf.MoveTowards(Flash, 0, Time.deltaTime * 2.2f); foreach (Transform t in flash.transform) t.GetComponent<Image>().color = new Color(1f, 0.2f, 0.15f, Flash * 0.7f);
                helm.Tick(c.GetHelmatItem()); vest.Tick(c.GetArmorItem()); Slow(c); Feed.Tick(); Cross(c); Prompt(c); Mates(); Foes(hurt); Evac(); msg.color = Ui.Alpha(Ui.Text, Mathf.Clamp01((msgUntil - Time.unscaledTime) * 2)); downBox.Show(p.Downed && !full); if (p.Downed) down.Set(Ui.L("倒地", "DOWN") + "\n<size=24>" + (p.Revive > 0 ? Ui.L("队友正在扶你 ", "Being revived ") + Mathf.RoundToInt(p.Revive * 100) + "%" : Ui.L("等队友来扶", "Wait for a teammate")) + "</size>");
                if (p.PanelOpen && Time.unscaledTime > nextPanel) { nextPanel = Time.unscaledTime + 0.12f; p.Panel.Refresh(); } p.Panel?.Spin();
            }
            private float nextPanel;

            private static void Low(Image i, float f) => Fill(i, Half, f, f < 0.3f ? Ui.Amber : Ui.Text);
            private void Slow(CharacterMainControl c)
            {
                if (Time.unscaledTime < slow) return; slow = Time.unscaledTime + 0.1f; Low(food, c.CurrentEnergy / Mathf.Max(1, c.MaxEnergy)); Low(water, c.CurrentWater / Mathf.Max(1, c.MaxWater));
                var g = c.GetGun(); var hold = c.CurrentHoldItemAgent != null ? c.CurrentHoldItemAgent.Item : null; right.Show(hold != null && !p.InScreen && !p.PanelOpen); left.Show(!p.InScreen && !p.PanelOpen); if (hold != null) gun.Set(hold.DisplayName + (hold.UseDurability ? "  " + Mathf.CeilToInt(hold.Durability / Mathf.Max(1, hold.MaxDurability) * 100) + "%" : ""));
                if (g != null) { var s = g.GunItemSetting; mag.Set(s.GetBulletCount().ToString()); mag.color = s.BulletCount <= Mathf.Max(1, s.Capacity / 5) ? Ui.Red : Color.white; int n = 0; foreach (var i in c.CharacterItem.Inventory) if (i != null && (s.TargetBulletID >= 0 ? i.TypeID == s.TargetBulletID : s.IsValidBullet(i))) n += i.StackCount; res.Set("/ " + n); ammo.Set(s.TargetBulletID >= 0 ? s.CurrentBulletName : ""); } else { mag.Set(""); res.Set(""); ammo.Set(""); }
                var list = c.GetBuffManager().Buffs; string t = ""; int k = 0; foreach (var b in list) if (b != null && !b.Hide && k++ < 5) t += (t == "" ? "" : " · ") + b.DisplayName + (b.CurrentLayers > 1 ? "×" + b.CurrentLayers : ""); buffs.Set(t);
            }
            private void Cross(CharacterMainControl c)
            {
                bool on = p.Alive && !p.PanelOpen && !p.InScreen && !Coop.FullScreenUi; Vector3 aim = p.Keyboard ? LevelManager.Instance.InputManager.InputAimPoint : p.AimPoint; on &= Place(aim, out var at) && Within(at); cross.Show(on); if (!on) return; cross.rectTransform.anchoredPosition = at; var g = c.GetGun(); float s = 40 + (g != null ? Mathf.Clamp(g.CurrentScatter, 0, 40) * 1.6f : 0); cross.rectTransform.sizeDelta = new Vector2(s, s); cross.color = p.Driver.Target != null ? Ui.Red : Ui.Alpha(p.Color, 0.9f);
            }
            private void Prompt(CharacterMainControl c)
            {
                var a = c.CurrentAction; float f = -1; if (a is IProgress ip && a.Running && !(a is CA_Interact && p.PanelOpen)) { var pr = ip.GetProgress(); if (pr.inProgress && pr.total > 0.05f) f = pr.current / pr.total; } var mate = Down.Reachable(p); if (Down.Helping(p) && mate != null) f = mate.Revive;
                progBg.Show(f >= 0); if (f >= 0) prog.rectTransform.sizeDelta = new Vector2(168 * Mathf.Clamp01(f), 7);
                string key = p.Keyboard ? "[" + InteractKey + "] " : "[A] ", t = null; if (p.Alive && !p.PanelOpen && !p.InScreen && !Coop.FullScreenUi)
                {
                    if (mate != null) t = key + Ui.L("按住扶起 ", "Hold to revive ") + mate.Name;
                    else { var i = c.interactAction.InteractTarget; if (i != null && (a == null || !a.Running)) { t = (p.IsMain || Rules.CanUse(i) ? key : "") + i.GetInteractName(); if (i.requireItem) t += Ui.L("（需要 ", " (needs ") + i.GetRequiredItemName() + Ui.L("）", ")"); if (!p.IsMain && !Rules.CanUse(i)) t += Ui.L("（仅玩家 1）", " (P1 only)"); int n = PadDriver.Options(c); if (n > 1) t += "   ◀ " + (c.interactAction.InteractIndexInGroup + 1) + "/" + n + " ▶"; } }
                }
                promptBox.Show(t != null); if (t != null) { prompt.Set(t); if (small) promptBox.sizeDelta = new Vector2(Mathf.Min(560, prompt.preferredWidth + 156), 40); }   // 四格时按字数收窄，不压到血条
            }
            private static string InteractKey { get { var a = GameManager.MainPlayerInput.actions.FindAction("Interact"); return a == null ? "F" : UnityEngine.InputSystem.InputActionRebindingExtensions.GetBindingDisplayString(a, 0); } }
            private void Mates()
            {
                int k = 0; foreach (var q in Coop.Players)
                {
                    if (q == p) continue; var m = marks[k++]; bool on = q.Duck != null && !Coop.FullScreenUi && !p.PanelOpen && !p.InScreen; m.R.Show(on); if (!on) continue; bool front = Place(q.Duck.transform.position + Vector3.up * 2f, out var at); var s = Root.rect.size; float pad = q.Downed ? 92 : 74; var lim = new Rect(pad, 150, s.x - pad * 2, s.y - 240); bool inside = front && lim.Contains(at); if (!inside) { var mid = s * 0.5f; var d = at - mid; if (!front) d = -d; float f = Mathf.Min(Mathf.Abs(lim.width * 0.5f / (Mathf.Abs(d.x) < 0.01f ? 0.01f : d.x)), Mathf.Abs(lim.height * 0.5f / (Mathf.Abs(d.y) < 0.01f ? 0.01f : d.y))); at = lim.center + d * f; at = new Vector2(Mathf.Clamp(at.x, lim.xMin, lim.xMax), Mathf.Clamp(at.y, lim.yMin, lim.yMax)); }
                    float dist = Vector3.Distance(p.Duck.transform.position, q.Duck.transform.position); if (inside && dist < 1.5f && !q.Downed) { m.R.Show(false); continue; } if (!inside) for (int j = 0; j < k - 1; j++) { var o = marks[j]; float gap = q.Downed || o.T.color == Ui.Red ? 160 : 108; if (o.R.gameObject.activeSelf && Mathf.Abs(o.R.anchoredPosition.x - at.x) < gap - 4 && Mathf.Abs(o.R.anchoredPosition.y - at.y) < 34) { at.y = o.R.anchoredPosition.y; at.x = o.R.anchoredPosition.x + (o.R.anchoredPosition.x + gap <= lim.xMax ? gap : -gap); } }   // 两个人都在很远的同一边时，标记并排放，不叠在一起
                    m.R.anchoredPosition = at; m.T.Set("P" + (q.Index + 1) + (q.Downed ? Ui.L(" 倒地", " DOWN") : "") + (inside ? "" : " " + Mathf.RoundToInt(dist) + "m")); m.T.color = q.Downed ? Ui.Red : q.Color; m.A.Show(!inside); m.Bar.Show(inside); m.Bar.rectTransform.sizeDelta = new Vector2(70 * Mathf.Clamp01(q.Downed ? q.Revive : q.Duck.Health.CurrentHealth / Mathf.Max(1, q.Duck.Health.MaxHealth)), 4);
                }
            }
            private void Foes(Dictionary<Health, float> hurt)
            {
                int k = 0; if (!Coop.FullScreenUi) foreach (var kv in hurt) { var h = kv.Key; if (k >= foes.Length) break; if (h == null || h.IsDead || Time.time - kv.Value > 4f) continue; var c = h.TryGetCharacter(); if (c == null || c.Hidden || Coop.Of(c) != null || !c.gameObject.activeInHierarchy) continue; if (!Place(c.transform.position + Vector3.up * 2.1f, out var at) || !Within(at)) continue; var f = foes[k++]; f.R.Show(true); f.R.anchoredPosition = at; f.Fill.rectTransform.sizeDelta = new Vector2(76 * Mathf.Clamp01(h.CurrentHealth / Mathf.Max(1, h.MaxHealth)), 7); }
                for (; k < foes.Length; k++) foes[k].R.Show(false);
            }
            private static readonly Color Go = new Color(0.36f, 0.83f, 0.42f), Lost = new Color(1f, 0.36f, 0.3f);
            /// <summary>原版撤离提示里的奔跑小人。</summary>
            private static Image Badge(Transform box)
            {
                var old = EvacuationCountdownUI.Instance != null ? EvacuationCountdownUI.Instance.transform.Find("BG") : null; var back = old != null ? old.GetComponent<Image>() : null; var icon = old != null ? old.Find("Icon") : null;
                var b = Ui.Img("badge", box, Go).Rounded(14); b.rectTransform.At(9, 8, 66, 66); if (back != null && back.sprite != null) { b.sprite = back.sprite; b.type = Image.Type.Sliced; } var run = Ui.Img("run", b.transform, Color.white, icon != null ? icon.GetComponent<Image>()?.sprite : null); run.type = Image.Type.Simple; run.preserveAspect = true; run.rectTransform.Fill(10, 10, 10, 10); run.enabled = run.sprite != null; return b;
            }
            private void Evac()
            {
                var z = Zone.Now; bool near = z != null && p.Alive; if (evWas && !Zone.Running && p.Alive && !Coop.FullScreenUi) evLost = Time.unscaledTime + 1.2f; evWas = Zone.Running; bool lost = Time.unscaledTime < evLost;
                evac.Show(near && !Coop.FullScreenUi || lost); if (!near && !lost) return; int alive = 0, ready = 0; foreach (var q in Coop.Players) if (q.Alive) { alive++; if (Zone.Inside.Contains(q.Duck)) ready++; } ev.color = lost ? Lost : Ui.Text; evBadge.color = lost ? Lost : Go;
                if (lost) { ev.Set(Ui.L("撤离中断", "Extraction lost")); evNum.Set(near ? ready + "/" + alive : ""); evBar.rectTransform.sizeDelta = new Vector2(0, 5); }
                else if (Zone.Running) { ev.Set(Ui.L("正在撤离", "Extracting")); evNum.Set(z.RemainingTime.ToString("0.0")); evBar.rectTransform.sizeDelta = new Vector2(428 * Mathf.Clamp01(z.Progress), 5); }
                else { ev.Set(Zone.Inside.Contains(p.Duck) ? Ui.L("等队友进撤离区", "Waiting for team") : Ui.L("队友在撤离区等你", "Team at extraction")); evNum.Set(ready + "/" + alive); evBar.rectTransform.sizeDelta = new Vector2(0, 5); }
            }

            /// <summary>护具格：等级和十段耐久，和「战术界面」一致，尺寸缩小。</summary>
            private class ArmorCell
            {
                private readonly Image tint, icon, badge; private readonly TextMeshProUGUI lv, label; private readonly Image[] seg = new Image[10]; private Item item; private float dur = -1;
                public ArmorCell(Transform parent, float x, string name)
                {
                    var r = Ui.Node("armor", parent).At(x, 8, 66, 100); Ui.Img("bg", r, new Color(0.03f, 0.06f, 0.07f, 0.62f)).Rounded().rectTransform.At(0, 0, 66, 76); tint = Ui.Img("tint", r, Color.clear, Ui.Down); tint.rectTransform.At(0, 0, 66, 76); icon = Ui.Img("icon", r, Color.white); icon.rectTransform.At(6, 14, 54, 54); icon.preserveAspect = true;
                    label = Ui.Label("n", r, name, 16, Ui.Dim, TextAlignmentOptions.Center); label.rectTransform.At(0, 24, 66, 28); badge = Ui.Img("badge", r, new Color(0.87f, 0.92f, 0.92f)).Rounded(6); badge.rectTransform.At(0, 0, 22, 22); lv = Ui.Label("lv", badge.transform, "", 16, Ui.Ink, TextAlignmentOptions.Center, true); lv.rectTransform.Fill();
                    for (int i = 0; i < 10; i++) { seg[i] = Ui.Img("s" + i, r, Color.white); seg[i].rectTransform.At(i * 6.7f, 82, 5.4f, 8); }
                }
                public void Tick(Item now)
                {
                    bool fresh = now != item || dur < 0; if (now != item) { item = now; if (now != null) { icon.sprite = now.Icon; int l = Armors.Level(now); lv.Set(l > 0 ? l.ToString() : "?"); } } if (fresh) { bool on = now != null; icon.enabled = badge.enabled = lv.enabled = on; label.enabled = !on; }
                    float d = now == null ? 0 : now.UseDurability && now.MaxDurability > 0 ? now.Durability / now.MaxDurability : 1; if (!fresh && Mathf.Approximately(d, dur)) return; dur = d; bool dead = now != null && now.UseDurability && now.Durability <= 0; var c = d < 0.3f ? Lost : d < 0.6f ? Ui.Amber : Ui.Green;
                    int full = Mathf.CeilToInt(d * 10 - 0.001f); for (int i = 0; i < 10; i++) seg[i].color = i < full ? c : new Color(1, 1, 1, 0.16f); tint.color = now == null ? Color.clear : dead ? new Color(0.9f, 0.16f, 0.13f, 0.5f) : Ui.Alpha(Ui.Tier(now), 0.45f); icon.color = dead ? new Color(1, 1, 1, 0.45f) : Color.white;
                }
            }
        }

        /// <summary>三人时空出来的一格：小地图和队伍状态。</summary>
        private class TeamPane
        {
            private readonly RectTransform root, map; private readonly Image picture; private readonly List<(Player p, Image hp, TextMeshProUGUI t, Image dot)> rows = new List<(Player, Image, TextMeshProUGUI, Image)>(); private MiniMapSettings.MapEntry entry; private float next;
            public TeamPane(RectTransform r)
            {
                root = r; Ui.Img("bg", r, new Color(0.018f, 0.035f, 0.045f, 1)).rectTransform.Fill(); Ui.Label("h", r, Ui.L("队伍", "Team"), 34, Color.white, TextAlignmentOptions.TopLeft, true).rectTransform.At(40, 34, 300, 46); map = Ui.Node("map", r).Pin(1, 0.5f, -36, 0, 640, 640); map.gameObject.AddComponent<RectMask2D>(); Ui.Img("mb", map, new Color(0.05f, 0.08f, 0.09f, 1)).rectTransform.Fill(); picture = Ui.Img("pic", map, new Color(1, 1, 1, 0.85f)); picture.preserveAspect = true;
                float y = 110; foreach (var p in Coop.Players) { var box = Ui.Img("row", r, new Color(1, 1, 1, 0.06f)).Rounded(16); box.rectTransform.At(40, y, 480, 116); var t = Ui.Label("t", box.transform, "", 24, Ui.Text); t.rectTransform.At(24, 14, 440, 70); t.lineSpacing = 12; Ui.Img("b", box.transform, new Color(1, 1, 1, 0.16f)).rectTransform.At(24, 94, 430, 8); var f = Ui.Img("f", box.transform, p.Color); f.rectTransform.At(24, 94, 430, 8); var dot = Ui.Img("dot", map, p.Color, Ui.Disc); dot.rectTransform.Pin(0.5f, 0.5f, 0, 0, 20, 20); rows.Add((p, f, t, dot)); y += 134; }
            }
            public void Tick()
            {
                if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.1f; var set = MiniMapSettings.Instance; var id = SceneInfoCollection.GetSceneID(SceneManager.GetActiveScene().buildIndex); entry = set != null ? set.maps.FirstOrDefault(m => m != null && m.sceneID == id && m.sprite != null) : null; map.Show(entry != null); Vector3 c = Vector3.zero; int n = 0; foreach (var r in rows) if (r.p.Duck != null) { c += r.p.Duck.transform.position; n++; } if (n > 0) c /= n; const float scale = 5f; // 每米多少像素
                if (entry != null) { float s = entry.imageWorldSize * scale; picture.sprite = entry.sprite; picture.rectTransform.Pin(0.5f, 0.5f, -(c.x - entry.mapWorldCenter.x) * scale, -(c.z - entry.mapWorldCenter.z) * scale, s, s); }
                foreach (var r in rows) { var d = r.p.Duck; if (d == null) continue; r.hp.rectTransform.sizeDelta = new Vector2(430 * Mathf.Clamp01(r.p.Downed ? 0 : d.Health.CurrentHealth / Mathf.Max(1, d.Health.MaxHealth)), 8); var w = d.CurrentHoldItemAgent != null ? d.CurrentHoldItemAgent.Item : null; r.t.Set("<b><color=#" + ColorUtility.ToHtmlStringRGB(r.p.Color) + ">" + r.p.Name + "</color></b>   " + (r.p.Downed ? "<color=#FF5C4D>" + Ui.L("倒地", "DOWN") + "</color>" : Mathf.CeilToInt(d.Health.CurrentHealth) + " / " + Mathf.CeilToInt(d.Health.MaxHealth)) + "\n<size=20><color=#8FA1A4>" + (w != null ? w.DisplayName : Ui.L("空手", "Unarmed")) + "</color></size>"); var o = d.transform.position - c; r.dot.rectTransform.anchoredPosition = Vector2.ClampMagnitude(new Vector2(o.x, o.z) * scale, 306); }
            }
        }
    }
}
