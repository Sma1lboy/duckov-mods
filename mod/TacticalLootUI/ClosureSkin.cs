using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using Duckov.UI.Animations;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.ProceduralImage;

namespace TacticalLootUI
{
    /// <summary>结算页：带出价值、净赚、击杀、用时和物品清单。经验条和继续按钮还是原版的。</summary>
    internal class ClosureSkin : MonoBehaviour
    {
        private ClosureView view; private RectTransform page, grid, kept; private RawImage duck; private DuckStage stage; private Texture2D photo; private Image tint; private bool shown;
        private TextMeshProUGUI sub, big, bigCap, net, listCap, keptCap; private readonly List<(TextMeshProUGUI v, TextMeshProUGUI c)> statText = new List<(TextMeshProUGUI, TextMeshProUGUI)>(); private readonly List<(Body b, float at)> cells = new List<(Body, float)>();
        private const int Cols = 6, Rows = 5;

        private Transform Need(string p) => transform.Find(p) ?? throw new MissingMemberException("结算页里找不到 " + p);

        private void Awake()
        {
            view = GetComponent<ClosureView>(); var content = (RectTransform)Need("Content"); var title = (RectTransform)Need("Content/Title"); var reason = (RectTransform)Need("Content/ReasonOfDeath"); var exp = (RectTransform)Need("Content/ExpBarContainer"); var holder = (RectTransform)Need("Content/ButtonContainer");
            var goBtn = (RectTransform)Need("Content/ButtonContainer/Button"); var goFace = Need("Content/ButtonContainer/Button/btn_Interact"); var goText = Need("Content/ButtonContainer/Button/Text (TMP)").GetComponent<TextMeshProUGUI>(); var expBox = (RectTransform)Need("Content/ExpBarContainer/ExpBar"); var tmp = title.GetComponent<TextMeshProUGUI>();
            head = tmp; if (Ui.Font == null) Ui.Font = tmp.font;
            // 以上节点都在，才开始动布局
            foreach (var l in new[] { content.GetComponent<LayoutGroup>() }) if (l != null) l.enabled = false;
            content.anchorMin = Vector2.zero; content.anchorMax = Vector2.one; content.offsetMin = content.offsetMax = Vector2.zero; Ui.Mute(content.Find("Image_2"));

            page = Ui.Node("page", content).Fill(); page.SetAsFirstSibling();
            Ui.Img("bg", page, new Color(0.02f, 0.045f, 0.055f)).rectTransform.Fill();
            tint = Ui.Img("tint", page, Color.clear, Ui.Radial); tint.rectTransform.At(-500, -200, 1900, 1700);
            var ring = Ui.Img("ring", page, new Color(0.56f, 0.86f, 0.84f, 0.7f), Ui.Ring); ring.rectTransform.At(110, 978, 660, 165);
            duck = Ui.Node("duck", page).gameObject.AddComponent<RawImage>(); duck.raycastTarget = false; duck.rectTransform.At(104, 236, 672, 960);

            title.At(118, 66, 1100, 130); tmp.enableAutoSizing = false; tmp.fontSize = 92; tmp.alignment = TextAlignmentOptions.Left; tmp.fontStyle = FontStyles.Bold;
            sub = Ui.Label("sub", page, "", 28, Ui.Dim); sub.rectTransform.At(122, 208, 900, 40);
            var rl = reason.GetComponent<LayoutGroup>(); reason.At(840, 100, 700, 70); reason.pivot = new Vector2(0, 1); if (rl != null) rl.childAlignment = TextAnchor.MiddleLeft;

            bigCap = Ui.Label("bigc", page, "", 28, Ui.Dim); bigCap.rectTransform.At(840, 250, 700, 40);
            big = Ui.Label("big", page, "0", 132, Color.white, TextAlignmentOptions.Left); big.fontStyle = FontStyles.Bold; big.rectTransform.At(836, 282, 760, 150);
            net = Ui.Label("net", page, "", 34, Ui.Green, TextAlignmentOptions.Left); net.fontStyle = FontStyles.Bold; net.rectTransform.At(840, 432, 700, 46);
            for (int i = 0; i < 3; i++)
            {
                var box = Ui.Img("stat" + i, page, new Color(1, 1, 1, 0.025f)).Rounded(12); box.rectTransform.At(840 + i * 228, 520, 212, 118);
                var c = Ui.Label("c", box.transform, "", 22, Ui.Dim); c.rectTransform.At(20, 14, 190, 30); var v = Ui.Label("v", box.transform, "", 44, Color.white, TextAlignmentOptions.Left); v.fontStyle = FontStyles.Bold; v.rectTransform.At(20, 48, 190, 58); statText.Add((v, c));
            }
            keptCap = Ui.Label("keptc", page, "", 26, Ui.Green); keptCap.fontStyle = FontStyles.Bold; keptCap.rectTransform.At(840, 690, 668, 36); kept = Ui.Node("kept", page).At(840, 736, 668, 230);

            listCap = Ui.Label("listc", page, "", 28, Ui.Text); listCap.fontStyle = FontStyles.Bold; listCap.rectTransform.At(1600, 100, 860, 40);
            grid = Ui.Node("grid", page).At(1600, 176, 860, 900);

            exp.At(840, 1080, 668, 200); expBox.anchorMin = expBox.anchorMax = expBox.pivot = new Vector2(0, 1); expBox.anchoredPosition = Vector2.zero; expBox.sizeDelta = new Vector2(668, 191);
            var eg = expBox.GetComponent<Image>(); if (eg != null) eg.color = Color.clear; var pad = expBox.GetComponent<HorizontalOrVerticalLayoutGroup>(); if (pad != null) pad.padding = new RectOffset(0, 0, 16, 16);
            foreach (var u in expBox.GetComponentsInChildren<UniformModifier>(true)) u.Radius = Ui.R; var cur = expBox.Find("Bar/Current"); if (cur != null) cur.GetComponent<Graphic>().color = Ui.Green;
            go = goBtn; holder.At(1600, 1150, 860, 112); goBtn.anchorMin = Vector2.zero; goBtn.anchorMax = Vector2.one; goBtn.offsetMin = goBtn.offsetMax = Vector2.zero;
            Ui.Mute(goFace); var face = Ui.Img("face", goBtn, Ui.Green).Rounded(14); face.rectTransform.Fill(); face.transform.SetAsFirstSibling(); goText.color = new Color(0.02f, 0.09f, 0.07f); goText.fontStyle = FontStyles.Bold; foreach (var s in goText.GetComponents<LeTai.TrueShadow.TrueShadow>()) s.enabled = false;
            var lift = Ui.Img("lift", goBtn, new Color(1, 1, 1, 0.16f)).Rounded(14); lift.rectTransform.Fill(); lift.transform.SetSiblingIndex(1); Stir(content, title, reason, ring, exp); var press = goBtn.GetComponentInChildren<Button>(true); Press.On(press, lift, 1.015f, 0.965f);
        }

        private void Update()
        {
            bool on = View.ActiveView == view; if (on != shown) { shown = on; try { if (on) Fill(); else Drop(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 结算页 " + e); } }
            if (!shown || bigRoll == null) return; time += Runner.Delta; float t = time - 0.45f;
            while (paid < bills.Count && t >= bills[paid].at) { var x = bills[paid]; due += x.value; if (++paid == bills.Count) due = target; if (!lost) UiSound.Play("coin", 1 + 0.5f * paid / bills.Count, x.big ? 1 : 0.7f); if (!handed) { bigRoll.To(due, 0.32f); bigBody.Bump(x.big ? 0.2f : 0.05f); } else if (x.big) bigBody.Bump(0.08f); }
            while (dealt < cells.Count && t >= cells[dealt].at) cells[dealt++].b.Show();
            if (!settled && t >= paidAt + 0.2f) { settled = true; if (!lost) UiSound.Play("paid"); netBody.Show(); netRoll.To(lost ? RaidLog.KeptValue : RaidLog.Net, 0.8f); }
            if (!spotted && settled && t >= paidAt + 0.75f) { spotted = true; if (!lost && best != null && best.rarity >= 3) { spot = new Spot(page.parent, best); UiSound.Play("find" + Mathf.Clamp(best.rarity, 3, 6)); } } if (spot != null && !spot.Tick(leaving)) spot = null;
            if (!keptBody.Shown && keptCap.text != "" && t >= keptAt) keptBody.Show();
            if (!told && t >= 0) { told = true; stats[0].To(RaidLog.Kills, 0.5f); stats[1].To((int)RaidLog.Seconds, 0.7f); stats[2].To(RaidLog.Exp, 0.8f); }
            bool ready = go.gameObject.activeInHierarchy; if (ready != goOn) { goOn = ready; if (ready) goBody.Replay(); } // 经验条走完，游戏才放出「继续」
            if (leaving || contentFade == null || contentFade.IsShown) return; leaving = true; heads.Turn(false); facts.Turn(false); netBody.Hide(); keptBody.Hide(); goBody.Hide(); foreach (var c in cells) if (c.b != null) c.b.Hide();
        }
        // 一件件入账：右边每落下一件，总价值就加上它的价值，数字跟着顶一下；最值钱的收获跟着它那一件出现；全部入账后才滚净赚
        private readonly List<(float at, float value, bool big)> bills = new List<(float, float, bool)>(); private int paid, dealt; private float due, paidAt, time; private float keptAt; private bool lost, settled, told, goOn, leaving;
        private readonly Page heads = new Page(0.04f), facts = new Page(0.025f); private Body bigBody, netBody, keptBody, goBody; private RectTransform go; private FadeGroup contentFade; private Roll bigRoll, netRoll; private readonly Roll[] stats = new Roll[3]; private bool handed; private Component reasonBox; private TextMeshProUGUI head; private RectTransform blow; private Spot spot; private RaidLog.Row best; private bool spotted;

        /// <summary>标题和立绘在左边，从左和下面来；数字从下面顶上来；清单标题从右边来。</summary>
        private void Stir(RectTransform content, Component title, Component reason, Component ring, Component exp)
        {
            contentFade = content.GetComponent<FadeGroup>(); reasonBox = reason; heads.Add(title, -80, 0); heads.Add(sub, -60, 0); heads.Add(ring, 0, 0, 0.8f); heads.Add(duck, 0, -90, 0.96f).As(Feel.Soft).Around(0.5f, 0); heads.Add(tint, 0, 0, 0.9f);
            facts.Add(reason, 60, 0); facts.Add(bigCap, 0, -36); bigBody = facts.Add(big, 0, -44).Around(0, 0.5f); foreach (var l in statText) facts.Add(l.c.transform.parent, 0, -44); facts.Add(exp, 0, -44); facts.Add(listCap, 60, 0);
            netBody = Body.Of(net).From(-40, 0); keptBody = Body.Of(keptCap).From(-40, 0); goBody = Body.Of(go).From(0, -46, 0.94f);
        }
        private float target;

        private void Fill()
        {
            RaidLog.Finish(false); Moment.TitleSpot = head.rectTransform; Moment.SumSpot = big.rectTransform; handed = Moment.Playing && !RaidLog.Dead; spot?.Off(); spot = null; spotted = false; best = null; if (blow != null) Destroy(blow.gameObject); time = dealt = 0; settled = told = goOn = leaving = false; bool dead = lost = RaidLog.Dead; bills.Clear(); paid = 0; due = 0; target = RaidLog.Value; var red = new Color(1f, 0.36f, 0.3f);
            sub.text = RaidLog.MapName(); if (dead) UiSound.Play("fallen"); var who = dead ? RaidLog.Last1 : null; reasonBox.gameObject.SetActive(dead && who == null); if (who != null) Killer(who); if (dead && head != null) head.text = Ui.L("阵亡", "KILLED"); tint.color = dead ? new Color(0.75f, 0.1f, 0.08f, 0.34f) : new Color(0.1f, 0.62f, 0.55f, 0.24f);
            bigCap.text = dead ? Ui.L("留在尸体上的价值", "Value left on your body") : Ui.L("带出价值", "Value extracted"); big.color = dead ? red : Color.white;
            net.color = dead ? Ui.Green : RaidLog.Net >= 0 ? Ui.Green : Ui.Amber;
            var s = new[] { Ui.L("击杀", "Kills"), Ui.L("用时", "Time"), Ui.L("经验", "EXP") }; for (int i = 0; i < 3; i++) statText[i].c.text = s[i];
            bigRoll = new Roll(big); netRoll = new Roll(net, dead ? Ui.L("保住 ", "Kept ") : Ui.L("本局净赚 ", "Net "), !dead); stats[0] = new Roll(statText[0].v); stats[1] = new Roll(statText[1].v, words: v => RaidLog.Clock(v)); stats[2] = new Roll(statText[2].v, plus: true); bigRoll.Set(handed ? target : 0); netRoll.Set(0); // 撤离那一刻已经滚过总价值，这里直接接住
            net.enabled = Mathf.Abs(dead ? RaidLog.KeptValue : RaidLog.Net) >= 1; int row = 0; foreach (var (l, on) in new[] { (statText[0], RaidLog.Kills > 0), (statText[1], true), (statText[2], RaidLog.Exp > 0) }) { var bx = (RectTransform)l.c.transform.parent; bx.gameObject.SetActive(on); if (on) { int at = row++; Body.Of(bx).Relay(() => bx.anchoredPosition = new Vector2(840 + at * 228, -520)); } } // 零没有意义，不占位置
            foreach (var n in stats) n.Set(0);
            listCap.text = (dead ? Ui.L("留在尸体上", "Left on your body") : Ui.L("带出的物品", "Items extracted")) + "  " + RaidLog.Items.Count + Ui.L(" 种", "");
            cells.Clear(); foreach (var p in new[] { grid, kept }) foreach (Transform c in p) Destroy(c.gameObject);
            var top = RaidLog.Items; int max = Cols * Rows; int count = Mathf.Min(top.Count, max); float clock = 0.1f, step = Mathf.Clamp(1.8f / Mathf.Max(1, count), 0.06f, 0.18f);
            for (int i = 0; i < count; i++) { bool rare = top[i].rarity >= 5; bills.Add((clock, top[i].value, rare)); clock += step + (rare ? 0.12f : 0); }
            int bestAt = dead ? -1 : top.FindIndex(r => r.gained); keptAt = dead || bestAt < 0 ? 0.1f : bestAt < count ? bills[bestAt].at + 0.2f : clock;
            paidAt = clock; for (int i = 0; i < Mathf.Min(top.Count, max); i++) if (i == max - 1 && top.Count > max) More(grid, i, Cols, 145, top.Count - max + 1); else Cell(grid, top[i], i, Cols, 145, !dead);
            keptCap.text = dead ? Ui.L("保住了", "Kept") + "  " + RaidLog.Kept.Count : RaidLog.Items.Count(r => r.gained) > 0 ? Ui.L("本局最值钱的收获", "Best find") : "";
            if (dead) for (int i = 0; i < Mathf.Min(RaidLog.Kept.Count, 10); i++) Cell(kept, RaidLog.Kept[i], i, 5, 112, false); else { best = RaidLog.Items.FirstOrDefault(r => r.gained); if (best != null) Best(best); }
            stage = null; photo = null;
            if (dead) { photo = RaidLog.Portrait(); duck.texture = photo; duck.color = new Color(0.62f, 0.42f, 0.42f, 0.9f); duck.enabled = photo != null; }
            else { stage = new GameObject("TacticalLootUI_Closure").AddComponent<DuckStage>(); stage.Zoom = 1.1f; stage.Drop = 0.05f; duck.texture = stage.Setup(1050, 1500); if (CharacterMainControl.Main != null) stage.Copy(CharacterMainControl.Main); duck.color = Color.white; duck.enabled = true; }
            cells.Sort((a, b) => a.at.CompareTo(b.at)); foreach (var b in new[] { netBody, keptBody, goBody }) b.Shut(); foreach (var g in new[] { heads, facts }) { g.Reset(); g.Turn(true, 0.08f); } // 黑幕拉开时大家都已经在进来的路上，中间不空着
        }
        private void Drop() { duck.texture = null; duck.enabled = false; if (stage != null) Destroy(stage.gameObject); if (photo != null) Destroy(photo); stage = null; photo = null; }
        private void OnDestroy() { if (duck != null) Drop(); }

        /// <summary>谁打的、用什么、多远；对方剩多少血、离撤离点还差多少。差一点点的，字亮一些。</summary>
        private void Killer(RaidLog.Blow b)
        {
            blow = Ui.Node("blow", page).At(840, 62, 668, 164); Ui.Img("b", blow, new Color(1f, 0.3f, 0.25f, 0.1f)).Rounded(14).rectTransform.Fill(); var body = Body.Of(blow).From(60, 0); body.Shut(); body.Show(0.35f);
            var sk = Ui.Img("s", blow, new Color(1f, 0.42f, 0.36f), Ui.Skull); sk.preserveAspect = true; sk.rectTransform.At(26, 34, 92, 92); string name = b.Self ? Ui.L("倒在自己手里", "Your own doing") : b.Who != "" ? b.Who : b.With != "" ? b.With : Ui.L("不知道是谁", "Unknown");
            var n = Ui.Label("n", blow, name, 40, Color.white, TextAlignmentOptions.Left); n.fontStyle = FontStyles.Bold; n.overflowMode = TextOverflowModes.Ellipsis; n.rectTransform.At(146, 4, 500, 72);
            var how = new List<string>(); if (b.Who != "" || b.Self) { if (b.With != "") how.Add(b.With); if (b.Far >= 1) how.Add(Ui.L($"{b.Far:0} 米外", $"{b.Far:0} m away")); if (b.Head) how.Add(Ui.L("爆头", "headshot")); }
            var h = Ui.Label("h", blow, string.Join("　", how), 25, Ui.Text, TextAlignmentOptions.Left); h.overflowMode = TextOverflowModes.Ellipsis; h.rectTransform.At(147, 62, 500, 48);
            var near = new List<string>(); string hot = "<color=#FFC24D>"; if (b.Left >= 0) near.Add(Ui.L($"他还剩 {(b.Left < 0.35f ? hot : "<color=#DBE5E5>")}{Mathf.Max(1, b.Left * 100):0}%</color> 血", $"They had {(b.Left < 0.35f ? hot : "<color=#DBE5E5>")}{Mathf.Max(1, b.Left * 100):0}%</color> health left"));
            if (b.Exit >= 0) near.Add(Ui.L($"离最近的撤离点 {(b.Exit < 80 ? hot : "<color=#DBE5E5>")}{b.Exit:0} 米</color>", $"{(b.Exit < 80 ? hot : "<color=#DBE5E5>")}{b.Exit:0} m</color> from the nearest exit")); Ui.Label("e", blow, string.Join("　", near), 25, Ui.Dim, TextAlignmentOptions.Left).rectTransform.At(147, 108, 510, 36);
        }

        /// <summary>最值钱的一件单独亮相：全场暗下来，它在正中间亮开，再飞回自己的位置。点继续就直接收走。</summary>
        private sealed class Spot
        {
            private const float Hold = 1.45f; private readonly RectTransform root, card; private readonly Image veil, rays, glow; private readonly CanvasGroup words; private readonly CanvasGroup all; private readonly Color tone; private readonly Vector2 to; private readonly float since = Time.unscaledTime; private Spring size = new Spring(0, Feel.Pop), fly = new Spring(0, Feel.Soft);
            public Spot(Transform page, RaidLog.Row x)
            {
                tone = Ui.OfRarity(x.rarity); root = Ui.Node("spot", page).Fill(); root.SetAsLastSibling(); all = root.gameObject.AddComponent<CanvasGroup>(); all.blocksRaycasts = false; veil = Ui.Img("veil", root, Color.clear); veil.rectTransform.Fill();
                card = Ui.Node("card", root); card.anchorMin = card.anchorMax = card.pivot = Vector2.one * 0.5f; card.sizeDelta = Vector2.one * 420; Image Piece(string n, Sprite s, float w) { var i = Ui.Img(n, card, Color.clear, s); i.type = Image.Type.Simple; var r = i.rectTransform; r.anchorMin = r.anchorMax = r.pivot = Vector2.one * 0.5f; r.sizeDelta = Vector2.one * w; return i; }
                glow = Piece("glow", Ui.Radial, 1150); rays = Piece("rays", Ui.Rays, 1700); var ic = Piece("icon", x.icon, 420); ic.color = Color.white; ic.preserveAspect = true;
                var w0 = Ui.Node("words", root); w0.anchorMin = w0.anchorMax = w0.pivot = Vector2.one * 0.5f; w0.sizeDelta = new Vector2(1400, 260); w0.anchoredPosition = new Vector2(0, -330); words = w0.gameObject.AddComponent<CanvasGroup>(); var cap = Ui.Label("c", w0, Ui.L("本局最值钱的收获", "Best find"), 28, tone, TextAlignmentOptions.Center); cap.rectTransform.Fill(0, 0, 0, 210); var n0 = Ui.Label("n", w0, x.name + (x.count > 1 ? " ×" + x.count : ""), 72, Color.white, TextAlignmentOptions.Center); n0.fontStyle = FontStyles.Bold; n0.rectTransform.Fill(0, 46, 0, 110); var v = Ui.Label("v", w0, "", 60, Ui.Text, TextAlignmentOptions.Center); v.fontStyle = FontStyles.Bold; v.rectTransform.Fill(0, 150, 0, 20); var roll = new Roll(v, "$ "); roll.Set(0); roll.To(x.value, 0.9f);
                size.To = 1; var full = root.rect; to = new Vector2(840 + 99 - full.width / 2, full.height / 2 - 736 - 85); Tick(false);
            }
            public bool Tick(bool leaving)
            {
                if (root == null) return false; float t = Time.unscaledTime - since, dt = Runner.Delta; bool home = t > Hold || leaving; if (home) fly.To = 1; size.Step(dt); fly.Step(dt); float f = Mathf.Clamp01(fly.X), hot = Mathf.Exp(-t * 7);
                veil.color = new Color(0.008f, 0.02f, 0.026f, 0.975f * Mathf.Clamp01(t * 6) * (1 - f)); glow.color = Ui.Alpha(Color.Lerp(tone, Color.white, hot), 0.8f * (1 - f)); rays.color = Ui.Alpha(Color.Lerp(tone, Color.white, hot * 0.5f), 0.8f * (1 - f)); rays.rectTransform.localRotation = Quaternion.Euler(0, 0, Calm.On ? 0 : t * 12);
                card.anchoredPosition = Vector2.LerpUnclamped(new Vector2(0, 60), to, fly.X); card.localScale = Vector3.one * Mathf.LerpUnclamped(0.45f + 0.55f * size.X, 0.35f, fly.X); words.alpha = Mathf.Clamp01((t - 0.12f) * 6) * (1 - Mathf.Clamp01(f * 2.5f)); all.alpha = leaving ? Mathf.MoveTowards(all.alpha, 0, dt * 6) : 1; if (fly.X < 0.97f && all.alpha > 0) return true; Off(); return false;
            }
            public void Off() { if (root != null) Destroy(root.gameObject); }
        }

        private RectTransform Slot(RectTransform to, int i, int cols, float step, int rarity)
        { var r = Ui.Node("cell", to).At(i % cols * step, i / cols * (step + (to == grid ? 32 : 0)), step - 9, step - 9); var b = Body.Of(r).From(0, rarity >= 5 ? 0 : -16, rarity >= 5 ? 1.6f : 0.7f); b.Shut(); cells.Add((b, to == grid && i < bills.Count ? bills[i].at : keptAt + 0.1f + i * 0.03f)); return r; }
        private void Cell(RectTransform to, RaidLog.Row x, int i, int cols, float step, bool mark)
        {
            var r = Slot(to, i, cols, step, x.rarity); float w = step - 9; var c = Ui.OfRarity(x.rarity); Ui.Img("b", r, new Color(0.03f, 0.06f, 0.07f)).Rounded().rectTransform.Fill(); Ui.Img("t", r, Ui.Alpha(c, 0.72f), Ui.Down).rectTransform.Fill(); Ui.Img("u", r, c).rectTransform.At(Ui.R, w - 3, w - Ui.R * 2, 3);
            var ic = Ui.Img("i", r, Color.white, x.icon); ic.preserveAspect = true; ic.rectTransform.Fill(16, 14, 16, 18);
            if (x.count > 1) { var n = Ui.Label("n", r, x.count.ToString(), 21, Color.white, TextAlignmentOptions.BottomRight); n.fontStyle = FontStyles.Bold; n.rectTransform.Fill(0, 0, 8, 6); }
            if (mark && x.gained) { var b = Ui.Img("new", r, Ui.Green).Rounded(7); b.rectTransform.At(0, 0, 38, 22); var l = Ui.Label("l", b.transform, Ui.L("新", "NEW"), 15, new Color(0.02f, 0.09f, 0.07f), TextAlignmentOptions.Center); l.fontStyle = FontStyles.Bold; l.rectTransform.Fill(); }
            if (to == grid) Ui.Label("v", r, x.value.ToString("N0"), 19, Ui.Dim, TextAlignmentOptions.Center).rectTransform.At(0, w + 5, w, 26);
        }
        private void More(RectTransform to, int i, int cols, float step, int n) { var r = Slot(to, i, cols, step, 0); Ui.Img("b", r, new Color(1, 1, 1, 0.06f)).Rounded().rectTransform.Fill(); Ui.Label("n", r, "+" + n, 34, Ui.Dim, TextAlignmentOptions.Center).rectTransform.Fill(); }
        private void Best(RaidLog.Row x)
        {
            var r = Ui.Node("best", kept).At(0, 0, 668, 170); var b = Body.Of(r).From(-60, 0, 0.97f); b.Shut(); cells.Add((b, keptAt + 0.06f)); var c = Ui.OfRarity(x.rarity); Ui.Img("b", r, new Color(0.03f, 0.06f, 0.07f)).Rounded(14).rectTransform.Fill(); var t = Ui.Img("t", r, Ui.Alpha(c, 0.5f)).Rounded(14); t.rectTransform.Fill();
            var ic = Ui.Img("i", r, Color.white, x.icon); ic.preserveAspect = true; ic.rectTransform.At(26, 12, 146, 146); var n = Ui.Label("n", r, x.name + (x.count > 1 ? " ×" + x.count : ""), 32, Color.white, TextAlignmentOptions.BottomLeft); n.fontStyle = FontStyles.Bold; n.overflowMode = TextOverflowModes.Ellipsis; n.rectTransform.At(200, 28, 450, 48); Ui.Label("v", r, x.value.ToString("N0"), 40, Ui.Text).rectTransform.At(200, 82, 450, 56);
        }
    }
}
