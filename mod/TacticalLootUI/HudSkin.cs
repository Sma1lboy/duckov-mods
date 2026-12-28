using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>局内 HUD：左下护具与生命，右下弹匣与穿甲等级，顶部撤离倒计时。数据全部来自游戏本身。</summary>
    internal class HudSkin : MonoBehaviour
    {
        private RectTransform left, right, evac; private bool ok; private readonly List<Transform> hidden = new List<Transform>();
        private ArmorCell helm, vest; private TextMeshProUGUI hp, hpMax, mag, reserve, ammo, chip, beats, gunName, evacText, evacTime, food, water;
        private Image hpBar, hpGhost, staBar, foodBar, waterBar, chipBg, magBar, evacBar; private CanvasGroup staGroup; private Body hpBody, magBody, gunBody, rightBody, evacBody; private int hpShown = -1, hpMaxShown = -1, tenths = -1; private float hpLast = -1, alertAt = -9; private bool low; private string gunShown; private float ghost, evacUntil; private bool evacAborted;
        private int magShown = -99, resShown = -99; private float nextSlow; private Transform shortcuts; private FieldInfo evacTarget; private const float HpW = 340;

        private void Awake()
        {
            try { Build(); ok = true; }
            catch (Exception e) { Debug.LogError("[TacticalLootUI] HUD 保留原版: " + e); GiveBack(); }
        }

        private Transform Need(string p) => transform.Find(p) ?? throw new MissingMemberException("HUD 里找不到 " + p);
        private void Hide(Transform t) { hidden.Add(t); t.localScale = Vector3.zero; }

        private void Build()
        {
            var parts = new[] { Need("HP"), Need("Energy"), Need("Water"), Need("BulletTypeHUD/BulletCount") }; var weapons = Need("WeaponButtons"); shortcuts = Need("ItemShortCut"); var evacOld = Need("EvacuationCountDown/BG"); var distance = (RectTransform)Need("AimMarker/DistanceIndicator");
            evacTarget = typeof(EvacuationCountdownUI).GetField("target", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException("EvacuationCountdownUI.target");
            if (Ui.Font == null) Ui.Font = Need("HP").GetComponentsInParent<Canvas>(true)[0].GetComponentsInChildren<TextMeshProUGUI>(true).First(t => t.font != null && t.font.name.Contains("Resource")).font;
            foreach (var p in parts) Hide(p); Hide(evacOld);

            // ---- 左下 ----
            Ui.GlassMat = evacOld.GetComponent<LeTai.Asset.TranslucentImage.TranslucentImage>()?.material ?? Ui.GlassMat;
            left = Corner("hudL", 0, 48, 44, 560, 150); Shade(left, false);
            helm = new ArmorCell(left, 0, Ui.L("头盔", "Head")); vest = new ArmorCell(left, 100, Ui.L("护甲", "Armor"));
            hp = Ui.Label("hp", left, "", 50, Color.white, TextAlignmentOptions.BottomLeft); hp.fontStyle = FontStyles.Bold; hp.rectTransform.At(208, 2, 200, 52);
            hpMax = Ui.Label("hpm", left, "", 22, Ui.Dim, TextAlignmentOptions.BottomRight); hpMax.rectTransform.At(208, 10, HpW, 40);
            Bar(208, 60, HpW, 16, out hpGhost, new Color(1f, 0.62f, 0.5f, 0.75f)); hpBar = Ui.Img("bar", left, Color.white); hpBar.rectTransform.At(208, 60, HpW, 16);
            for (int i = 1; i < 10; i++) Ui.Img("seg" + i, left, new Color(0, 0, 0, 0.55f)).rectTransform.At(208 + HpW * i / 10 - 1, 60, 2, 16);
            Bar(208, 82, HpW, 5, out staBar, Ui.Green); staGroup = staBar.gameObject.AddComponent<CanvasGroup>();
            food = Ui.Label("food", left, "", 17, Ui.Dim); food.rectTransform.At(208, 100, 160, 24); Bar(208, 126, 160, 5, out foodBar, Ui.Text);
            water = Ui.Label("water", left, "", 17, Ui.Dim); water.rectTransform.At(388, 100, 160, 24); Bar(388, 126, 160, 5, out waterBar, Ui.Text);

            // ---- 右下 ----
            right = Corner("hudR", 1, -48, 70, 480, 168); Shade(right, true);
            gunName = Ui.Label("gun", right, "", 19, Ui.Dim, TextAlignmentOptions.TopRight); gunName.rectTransform.At(0, 0, 480, 26);
            mag = Ui.Label("mag", right, "", 78, Color.white, TextAlignmentOptions.Right); mag.fontStyle = FontStyles.Bold; mag.rectTransform.At(140, 20, 220, 80);
            reserve = Ui.Label("res", right, "", 34, Ui.Dim, TextAlignmentOptions.BottomLeft); reserve.rectTransform.At(374, 40, 110, 46);
            var mb = Ui.Img("magbg", right, new Color(1, 1, 1, 0.16f)); mb.rectTransform.At(140, 102, 340, 5); magBar = Ui.Img("magb", right, Color.white); magBar.rectTransform.At(140, 102, 340, 5);
            chipBg = Ui.Img("chip", right, Ui.Dim).Rounded(8); chipBg.rectTransform.At(382, 114, 98, 28); chip = Ui.Label("chipt", chipBg.transform, "", 18, new Color(0.02f, 0.05f, 0.06f), TextAlignmentOptions.Center); chip.fontStyle = FontStyles.Bold; chip.rectTransform.Fill();
            ammo = Ui.Label("ammo", right, "", 20, Ui.Text, TextAlignmentOptions.Right); ammo.rectTransform.At(0, 114, 372, 28);
            beats = Ui.Label("beats", right, "", 17, Ui.Dim, TextAlignmentOptions.TopRight); beats.rectTransform.At(0, 146, 480, 24);
            Shift(distance, 200); Shift((RectTransform)Need("Buffs"), 166); Square(distance);

            // ---- 顶部撤离 ----
            evac = Ui.Node("evac", transform); evac.anchorMin = evac.anchorMax = evac.pivot = new Vector2(0.5f, 1); evac.anchoredPosition = new Vector2(0, -92); evac.sizeDelta = new Vector2(480, 104); 
            Ui.Glass("bg", evac, r: 18).rectTransform.Fill();
            evacText = Ui.Label("t", evac, "", 26, Ui.Text, TextAlignmentOptions.Left); evacText.fontStyle = FontStyles.Bold; evacText.rectTransform.Fill(128, 0, 0, 8);
            // 原版的奔跑小人
            var run = evacOld.Find("Icon"); var old = evacOld.GetComponent<Image>(); evacBadge = Ui.Img("badge", evac, Go); evacBadge.rectTransform.At(10, 8, 82, 82); if (old != null && old.sprite != null) { evacBadge.sprite = old.sprite; evacBadge.type = Image.Type.Sliced; }
            var ri = Ui.Img("run", evacBadge.transform, Color.white, run != null ? run.GetComponent<Image>()?.sprite : null); ri.preserveAspect = true; ri.rectTransform.Fill(13, 13, 13, 13); ri.enabled = ri.sprite != null;
            evacTime = Ui.Label("n", evac, "", 56, Color.white, TextAlignmentOptions.Right); evacTime.fontStyle = FontStyles.Bold; evacTime.rectTransform.Fill(0, 0, 24, 8);
            evacBar = Ui.Img("bar", evac, Ui.Green); var er = evacBar.rectTransform; er.anchorMin = Vector2.zero; er.anchorMax = new Vector2(0, 0); er.pivot = Vector2.zero; er.anchoredPosition = new Vector2(16, 0); er.sizeDelta = new Vector2(0, 5);

            hpBody = Body.Of(hp).Around(0, 0.3f); magBody = Body.Of(mag).Around(1, 0.5f); gunBody = Body.Of(gunName).From(30, 0).As(Feel.Quick); rightBody = Body.Of(right).From(70, 0).As(Feel.Quick); evacBody = Body.Of(evac).From(0, 70, 0.96f); evacBody.Shut();
            // ---- 中下格子 ----
            foreach (var t in new[] { weapons, shortcuts, Need("BulletTypeHUD") }) Square(t);
            foreach (Transform b in weapons) Cell(b.Find("BG")); foreach (Transform b in shortcuts) Cell(b.Find("BG"));
            foreach (Transform b in weapons) { var f = b.Find("DisplayParent/SelectionFrame"); if (f == null) continue; var p = f.GetComponent<ProceduralImage>(); if (p != null) { p.color = Ui.Alpha(Ui.Green, 0.26f); p.BorderWidth = 0; } foreach (var s in f.GetComponents<LeTai.TrueShadow.TrueShadow>()) s.enabled = false; }
        }

        private RectTransform Corner(string n, float side, float x, float y, float w, float h)
        { var r = Ui.Node(n, transform); r.anchorMin = r.anchorMax = r.pivot = new Vector2(side, 0); r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); return r; }
        private static void Shade(RectTransform r, bool flip)
        { var i = Ui.Img("shade", r, new Color(0.01f, 0.03f, 0.04f, 0.62f), Ui.Edge); i.rectTransform.Fill(-48, -26, -48, -70); if (flip) i.transform.localScale = new Vector3(-1, 1, 1); }
        private void Bar(float x, float y, float w, float h, out Image fill, Color c)
        { Ui.Img("bg", left, new Color(1, 1, 1, 0.16f)).rectTransform.At(x, y, w, h); fill = Ui.Img("fill", left, c); fill.rectTransform.At(x, y, w, h); }
        private static void Square(Transform t) { foreach (var m in t.GetComponentsInChildren<ProceduralImageModifier>(true)) { if (m is UniformModifier u) u.Radius = Ui.R; else if (m is RoundModifier) { var p = m.GetComponent<ProceduralImage>(); if (p != null && p.name == "Background") p.ModifierType = typeof(UniformModifier); } } }
        private static void Cell(Transform bg) { if (bg == null) return; var g = bg.GetComponent<Graphic>(); if (g != null) g.color = new Color(0.024f, 0.05f, 0.06f, 0.74f); foreach (var s in bg.GetComponents<LeTai.TrueShadow.TrueShadow>()) s.enabled = false; Ui.Outline(bg, new Color(0.63f, 0.76f, 0.78f, 0.24f)); }

        private void LateUpdate()
        {
            if (!ok) return; var me = CharacterMainControl.Main; if (me == null || me.CharacterItem == null || me.Health == null) return;
            try
            {
                float f = me.Health.MaxHealth > 0 ? Mathf.Clamp01(me.Health.CurrentHealth / me.Health.MaxHealth) : 0; ghost = f >= ghost ? f : Mathf.MoveTowards(ghost, f, Time.deltaTime * 0.45f);
                Hp(me.Health.CurrentHealth, me.Health.MaxHealth, f); Width(hpBar, HpW * f); Width(hpGhost, HpW * ghost);
                float pulse = Flash(alertAt); var danger = new Color(1f, 0.32f, 0.27f, f < 0.3f ? pulse : 1); hpBar.color = f < 0.3f ? danger : Color.white; hp.color = f < 0.3f ? danger : Color.white;
                float s = me.MaxStamina > 0 ? me.CurrentStamina / me.MaxStamina : 1; Width(staBar, HpW * Mathf.Clamp01(s)); staGroup.alpha = Mathf.MoveTowards(staGroup.alpha, s < 0.995f ? 1 : 0.25f, Time.deltaTime * 3);
                helm.Tick(me.GetHelmatItem()); vest.Tick(me.GetArmorItem()); Gun(me); Evac(); fails = 0;
                if (Time.unscaledTime < nextSlow) return; nextSlow = Time.unscaledTime + 0.25f;
                Need2(food, foodBar, Ui.L("饱食", "Energy"), me.CurrentEnergy, me.MaxEnergy); Need2(water, waterBar, Ui.L("水分", "Water"), me.CurrentWater, me.MaxWater);
                foreach (var d in shortcuts.GetComponentsInChildren<ItemDisplay>(true)) if (d.GetComponent<CellSkin>() == null) d.gameObject.AddComponent<CellSkin>();
            }
            catch (Exception e) { if (++fails == 1) Debug.LogError("[TacticalLootUI] HUD " + e); if (fails > 60) { Debug.LogError("[TacticalLootUI] HUD 连续出错，退回原版"); GiveBack(); } }
        }

        /// <summary>数字当场变；掉血时往里一缩，回血时轻轻顶一下。血少的红闪只在刚掉血的一秒多里，之后保持红色，不一直晃眼。</summary>
        private void Hp(float now, float max, float f)
        {
            int n = Mathf.CeilToInt(now), m = Mathf.RoundToInt(max); if (m != hpMaxShown) { hpMaxShown = m; hpMax.text = "/ " + m; } if (n == hpShown) return;
            if (hpShown >= 0 && now < hpLast) { hpBody.Bump(-Mathf.Clamp(0.06f + (hpLast - now) / Mathf.Max(1, max) * 0.6f, 0.06f, 0.24f)); alertAt = Time.unscaledTime; } else if (hpShown >= 0 && now - hpLast > 1.5f) hpBody.Bump(0.08f);
            hpShown = n; hpLast = now; hp.text = n.ToString();
        }
        /// <summary>从那一刻起闪一秒半，越来越弱，最后停在全亮。</summary>
        private static float Flash(float since) { float a = Mathf.Clamp01(1 - (Time.unscaledTime - since) / 1.5f); return a <= 0 || Calm.On ? 1 : 1 - 0.45f * a * (0.5f - 0.5f * Mathf.Cos((Time.unscaledTime - since) * 13)); }

        private static void Width(Image i, float w) => i.rectTransform.sizeDelta = new Vector2(w, i.rectTransform.sizeDelta.y);
        private static void Need2(TextMeshProUGUI t, Image b, string n, float v, float max)
        { float f = max > 0 ? Mathf.Clamp01(v / max) : 0; bool low = f < 0.3f; t.text = n + "  " + Mathf.CeilToInt(v); t.color = low ? Ui.Amber : Ui.Dim; b.color = low ? Ui.Amber : Ui.Text; Width(b, 160 * f); }

        private void Gun(CharacterMainControl me)
        {
            var g = me.GetGun(); if (rightBody.Shown != (g != null)) { if (g != null) rightBody.Show(); else rightBody.Hide(deactivate: true); } if (g == null) { magShown = resShown = -99; gunShown = null; return; }
            int n = g.BulletCount, cap = Mathf.Max(1, g.GunItemSetting.Capacity);
            // 换弹：弹匣条跟着进度灌满，装好那一下亮一闪，数字滚上去。中途打断就退回原来的数
            var pr = g.GetReloadProgress(); if (pr.inProgress) { loading = true; Width(magBar, 340 * Mathf.Clamp01(pr.current / Mathf.Max(0.01f, pr.total))); magBar.color = Ui.Green; mag.color = Ui.Dim; }
            else if (loading) { loading = false; if (n > magShown || magShown < 0) loadedAt = Time.unscaledTime; magShown = magShown < 0 ? -1 : magShown + 100000; }
            float lit = (Time.unscaledTime - loadedAt) / 0.4f; if (!loading && lit < 1.3f && n > 0) magBar.color = Color.Lerp(Ui.Green, n <= cap * 0.25f ? Ui.Amber : Color.white, Mathf.Clamp01(lit)); if (loading && n >= 0) return;
            if (n < 0) { if (n != magShown) { mag.text = "···"; mag.color = Ui.Amber; magShown = n; } }
            else if (n != magShown) { bool few = n <= cap * 0.25f; if (magShown != -99 && (n > magShown || n == 0 || few && !low)) magBody.Bump(n > magShown ? 0.12f : 0.18f); low = few; magShown = n; // 每发都弹会晃眼，只在装满、快空、打空时弹
                if (magRoll == null) magRoll = new Roll(mag); if (Time.unscaledTime - loadedAt < 0.05f) { magRoll.Set(0); magRoll.To(n, 0.22f); magBody.Bump(0.16f); UiSound.Play("press", 0.8f, 0.6f); } else magRoll.Set(n); mag.color = n == 0 ? new Color(1f, 0.32f, 0.27f) : n <= cap * 0.25f ? Ui.Amber : Color.white; magBar.color = mag.color; Width(magBar, 340 * Mathf.Clamp01(n / (float)cap)); }
            if (Time.unscaledTime < nextSlow) return;
            int r = g.GetBulletCountInInventory(); if (r != resShown) { resShown = r; reserve.text = "/ " + r; reserve.color = r == 0 ? Ui.Amber : Ui.Dim; }
            string name = g.Item.DisplayName; if (name != gunShown) { if (gunShown != null) gunBody.Replay(); gunShown = name; gunName.text = name; } var b = g.BulletItem; chipBg.enabled = chip.enabled = b != null; ammo.text = b != null ? b.DisplayName : Ui.L("没有子弹", "No ammo"); if (b == null) { beats.text = ""; return; }
            float pen = g.ArmorPiercing + g.BulletArmorPiercingGain; string p = Mathf.Max(0, pen).ToString("0.#"); chip.text = Ui.L("穿甲 ", "PEN ") + p; chipBg.color = Ui.OfRarity(Mathf.Clamp(Mathf.FloorToInt(pen), 0, 6));
            beats.text = !Armors.HasRules ? "" : Armors.Ammo(b.TypeID) ? Beats(pen) : Ui.L("这种子弹按原版规则算伤害", "This ammo uses vanilla damage");
        }

        /// <summary>高于甲级全额，等于甲级一半，低于甲级只磨耐久。</summary>
        private static string Beats(float pen)
        {
            int full = Mathf.CeilToInt(pen) - 1; bool half = Mathf.Approximately(pen, Mathf.Round(pen)) && pen >= 1; int wear = half ? Mathf.RoundToInt(pen) + 1 : full + 1; var a = new List<string>();
            if (full >= 1) a.Add(Ui.L($"打穿 {Mathf.Min(full, 6)} 级及以下", $"Beats Lv.{Mathf.Min(full, 6)}"));
            if (half && pen <= 6) a.Add(Ui.L($"{pen:0} 级半伤", $"half vs Lv.{pen:0}"));
            if (wear <= 6) a.Add(Ui.L($"{Mathf.Max(1, wear)} 级起只磨甲", $"wears Lv.{Mathf.Max(1, wear)}+"));
            return string.Join(" · ", a);
        }

        private void Evac()
        {
            var ui = EvacuationCountdownUI.Instance; var t = ui != null ? evacTarget.GetValue(ui) as CountDownArea : null; float want = 0;
            if (t != null)
            {
                want = 1; evacAborted = false; evacUntil = Time.unscaledTime + 1.2f; evacText.text = Ui.L("正在撤离", "EXTRACTING"); evacText.color = Ui.Text; int left10 = Mathf.RoundToInt(t.RemainingTime * 10); if (left10 != tenths) { tenths = left10; evacTime.text = t.RemainingTime.ToString("0.0"); int sec = Mathf.CeilToInt(t.RemainingTime - 0.001f); if (sec != evacSec) { if (evacSec > 0 && sec < evacSec && sec > 0) { bool last = sec <= 3; UiSound.Play("count", last ? 1.12f + (3 - sec) * 0.13f : 1, last ? 1 : 0.5f); Body.Of(evacTime).Bump(last ? 0.2f : 0.07f); } evacSec = sec; } evacTime.color = t.RemainingTime <= 3 ? Ui.Green : Color.white; } evacBar.color = Ui.Green; evacBadge.color = Go; evacBar.rectTransform.sizeDelta = new Vector2(448 * Mathf.Clamp01(t.Progress), 5); evacDone = t.RemainingTime <= 0.15f;
            }
            else if (Time.unscaledTime < evacUntil && !evacDone)
            { want = 1; if (!evacAborted) { evacAborted = true; tenths = -1; evacBody.Bump(-0.12f); var red = new Color(1f, 0.36f, 0.3f); evacText.text = Ui.L("撤离中断", "EXTRACTION LOST"); evacText.color = red; evacTime.text = ""; evacBar.color = red; evacBadge.color = red; } }
            if (evacBody.Shown != want > 0) { if (want > 0) evacBody.Show(); else evacBody.Hide(); }
        }
        private bool evacDone; private int evacSec = -1; private Image evacBadge; private Roll magRoll; private bool loading; private float loadedAt = -9; private static readonly Color Go = new Color(0.36f, 0.83f, 0.42f); private int fails; private readonly Dictionary<RectTransform, Vector2> moved = new Dictionary<RectTransform, Vector2>();
        private void Shift(RectTransform r, float up) { moved[r] = r.anchoredPosition; r.anchoredPosition += new Vector2(0, up); }

        private void GiveBack()
        {
            ok = false; enabled = false; foreach (var t in hidden) if (t != null) t.localScale = Vector3.one; foreach (var m in moved) if (m.Key != null) m.Key.anchoredPosition = m.Value;
            foreach (var r in new[] { left, right, evac }) if (r != null) r.gameObject.SetActive(false);
        }

        /// <summary>护具格：等级、分段耐久、受击闪白、碎甲报警。</summary>
        private class ArmorCell
        {
            private readonly Image tint, icon, hit, badge; private readonly TextMeshProUGUI lv, label, broken; private readonly Image[] seg = new Image[10]; private Item item; private float dur = -1, hitAt = -9, brokeAt = -9; private bool wasDead; private readonly Body body;
            public ArmorCell(Transform parent, float x, string name)
            {
                var r = Ui.Node("armor", parent).At(x, 2, 92, 132); body = Body.Of(r); var bg = Ui.Glass("bg", r, r: Ui.R); bg.rectTransform.At(0, 0, 92, 108); tint = Ui.Img("tint", r, Color.clear, Ui.Down); tint.rectTransform.At(0, 0, 92, 108);
                icon = Ui.Img("icon", r, Color.white); icon.rectTransform.At(8, 16, 76, 76); icon.preserveAspect = true; label = Ui.Label("n", r, name, 17, Ui.Dim, TextAlignmentOptions.Center); label.rectTransform.At(0, 36, 92, 34);
                badge = Ui.Img("badge", r, new Color(0.87f, 0.92f, 0.92f)).Rounded(8); badge.rectTransform.At(0, 0, 26, 26); lv = Ui.Label("lv", badge.transform, "", 19, new Color(0.03f, 0.07f, 0.08f), TextAlignmentOptions.Center); lv.fontStyle = FontStyles.Bold; lv.rectTransform.Fill();
                for (int i = 0; i < 10; i++) { seg[i] = Ui.Img("s" + i, r, Color.white); seg[i].rectTransform.At(i * 9.3f, 114, 7.6f, 10); }
                broken = Ui.Label("b", r, Ui.L("已碎", "BROKEN"), 18, new Color(1f, 0.42f, 0.36f), TextAlignmentOptions.Center); broken.fontStyle = FontStyles.Bold; broken.rectTransform.At(-4, 82, 100, 24); hit = Ui.Img("hit", r, Color.clear).Rounded(); hit.rectTransform.At(0, 0, 92, 108);
            }
            private bool fresh = true; // 一进局就没穿时也要走一遍，不然空图标是一块白
            public void Tick(Item now)
            {
                if (fresh || now != item) { fresh = false; if (item != null && now != null) body.Bump(0.1f); item = now; dur = -1; wasDead = now != null && now.UseDurability && now.Durability <= 0; bool on = now != null; icon.enabled = badge.enabled = lv.enabled = on; label.enabled = !on; if (on) { icon.sprite = now.Icon; int l = Armors.Level(now); lv.text = l > 0 ? l.ToString() : "?"; } else tint.color = Color.clear; }
                float d = now == null ? 0 : now.UseDurability && now.MaxDurability > 0 ? now.Durability / now.MaxDurability : 1; if (dur >= 0 && d < dur - 0.0001f) { hitAt = Time.unscaledTime; body.Bump(-0.08f); }
                bool dead = now != null && now.UseDurability && now.Durability <= 0; var c = d < 0.3f ? new Color(1f, 0.36f, 0.3f) : d < 0.6f ? Ui.Amber : Ui.Green; // 分界和甲弹对抗的磨损加速一致
                if (!Mathf.Approximately(d, dur)) { dur = d; int full = Mathf.CeilToInt(d * 10 - 0.001f); for (int i = 0; i < 10; i++) seg[i].color = i < full ? c : new Color(1, 1, 1, 0.16f); if (now != null) tint.color = dead ? new Color(0.9f, 0.16f, 0.13f, 0.5f) : Ui.Alpha(Ui.OfRarity(Ui.RarityOf(now)), 0.45f); icon.color = dead ? new Color(1, 1, 1, 0.45f) : Color.white; }
                if (dead && !wasDead) { brokeAt = Time.unscaledTime; body.Bump(-0.3f); } wasDead = dead; broken.enabled = dead; if (dead) broken.alpha = Flash(brokeAt); float k = (Time.unscaledTime - hitAt) / 0.35f; if (k < 1.5f) hit.color = k < 1 ? Ui.Alpha(Color.white, 0.75f * (1 - k)) : Color.clear;
            }
        }
    }

    /// <summary>护甲和子弹登记，读自「甲弹对抗」；没装时退回防护数值。</summary>
    internal static class Armors
    {
        private static bool looked; private static PropertyInfo armor, ammo; private static FieldInfo config;
        public static bool HasRules { get { Look(); return config != null && config.GetValue(null) != null; } }
        private static void Look()
        {
            if (looked) return; looked = true;
            var a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "DuckovArmorCombat"); var rt = a?.GetTypes().FirstOrDefault(t => t.Name == "Runtime" && t.GetField("Config") != null);
            config = rt?.GetField("Config"); armor = config?.FieldType.GetProperty("Armor"); ammo = config?.FieldType.GetProperty("Ammo"); if (armor == null || ammo == null) config = null;
        }
        private static object Get(PropertyInfo p, int id)
        { if (!HasRules) return null; var t = p.GetValue(config.GetValue(null)); var args = new object[] { id, null }; var m = p.PropertyType.GetMethod("TryGetValue") ?? t.GetType().GetMethod("TryGetValue"); return m != null && (bool)m.Invoke(t, args) ? args[1] : null; }
        public static int Level(Item i)
        { Look(); var v = Get(armor, i.TypeID); if (v != null) return Convert.ToInt32(v); float s = Mathf.Max(i.GetStatValue("BodyArmor".GetHashCode()), i.GetStatValue("HeadArmor".GetHashCode())); return s > 0 ? Mathf.RoundToInt(s) : Mathf.Clamp(i.Quality, 0, 6); }
        public static bool Ammo(int id) { Look(); return Get(ammo, id) != null; }
    }
}
