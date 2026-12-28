using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Duckov.UI;
using LeTai.Asset.TranslucentImage;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Contracts
{
    /// <summary>借游戏的字体和毛玻璃材质。</summary>
    internal static class Skin
    {
        public static void Borrow()
        {
            if (Ui.Font == null) { var hud = Object.FindObjectOfType<HUDManager>(true); var all = hud != null ? hud.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.font).Where(f => f != null).ToList() : null; Ui.Font = all?.FirstOrDefault(f => f.name.Contains("HanRounded")) ?? all?.FirstOrDefault(f => f.HasCharacter('悬', true)) ?? all?.FirstOrDefault(); }
            if (Ui.GlassMat == null) Ui.GlassMat = Resources.FindObjectsOfTypeAll<TranslucentImage>().Where(g => g.gameObject.scene.IsValid()).Select(g => g.material).FirstOrDefault(m => m != null);
        }
        public static TextMeshProUGUI Word(string n, Transform p, float size, Color c, TextAlignmentOptions a = TextAlignmentOptions.Left, bool bold = false) { var t = Ui.Label(n, p, "", size, c, a); t.margin = new Vector4(0, -14, 0, -14); t.overflowMode = TextOverflowModes.Ellipsis; if (bold) t.fontStyle = FontStyles.Bold; return t; }
        public static Canvas Canvas(string name, int order) { var go = new GameObject(name, typeof(RectTransform)); go.layer = LayerMask.NameToLayer("UI"); var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order; var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = 1; return c; }
    }

    /// <summary>
    /// 局内最多两块牌子。左上是悬赏：平时只有图标和距离，刚接、靠近、快暴露、有变化时才展开。上方正中同一时间只有一件事：事件或一句提示。
    /// 分屏时每人一套，指的都是自己的方向。
    /// </summary>
    internal sealed class Hud : MonoBehaviour
    {
        public static readonly Color Gold = new Color(1f, 0.78f, 0.36f), Hot = new Color(1f, 0.52f, 0.32f), Bad = new Color(1f, 0.44f, 0.38f);
        private readonly List<Pane> panes = new List<Pane>(); private readonly List<News> stack = new List<News>(); private News news; private float openUntil, shortAt = 1e9f, lastTick; private int seats; private Canvas canvas; private CanvasGroup vanilla; private Vector3 leakAt; private float leakT = -99;
        public int Blocks => panes.Count == 0 ? 0 : panes.Max(p => p.Blocks); public bool Open => Time.time < openUntil;

        public static Hud Make() { Skin.Borrow(); var c = Skin.Canvas("Contracts_Hud", 6); var h = c.gameObject.AddComponent<Hud>(); h.canvas = c; var m = FindObjectOfType<HUDManager>(true); h.vanilla = Peek.Get<CanvasGroup>(m, "canvasGroup", null); h.Seat(); return h; }
        private void Seat() { foreach (var p in panes) if (p.root != null) Destroy(p.root.gameObject); panes.Clear(); var all = People.Seats; seats = People.Version; foreach (var s in all) panes.Add(new Pane(this, s, canvas.transform)); }

        public void Offer(int n) { if (n <= 0) return; openUntil = Time.time + 10; Sfx.Play("notice", 0.5f); }
        /// <summary>接了单或进度变了：展开一会儿。</summary>
        public void Track() { openUntil = Time.time + 6; foreach (var p in panes) p.Bump(0.12f); if (Raid.Me.Run.state == State.Lost) Sfx.Play("lost", 0.7f); }
        public void Leaked(Vector3 blurred) { leakAt = blurred; leakT = Time.time; openUntil = Time.time + 4.5f; foreach (var p in panes) p.Bump(0.24f); }
        /// <summary>一句提示，占用上方那一块，说完把位置还给事件。</summary>
        public void Say(string title, string text, float sec, string icon = "paper", Color? c = null) { float end = Time.time + sec; Tell(new News { icon = icon, color = c ?? Gold, title = () => title, text = () => text, over = () => Time.time > end, brief = true }, false); }
        public void Tell(News n, bool ring = true) { stack.RemoveAll(x => x.brief); if (!stack.Contains(n)) stack.Add(n); bool same = news == n; news = n; shortAt = Time.time + 6; foreach (var p in panes) p.News(n, same); if (ring) Sfx.Play("notice", 0.75f); }
        public void Done(News n, string title, string text) { stack.Remove(n); Say(title, text, 3.5f, n.icon, n.color); }

        private void Update()
        {
            var raid = Raid.Me; if (raid == null) return; var live = People.Seats; if (People.Version != seats) Seat(); float t = Time.time; foreach (var gone in stack.Where(x => x.over != null && x.over()).ToList()) stack.Remove(gone);
            if (news != null && !stack.Contains(news)) { news = stack.LastOrDefault(); shortAt = t + 1.5f; if (news != null) foreach (var p in panes) p.News(news, false); }
            // 快暴露时逐秒收紧：展开、变红、每秒一声
            bool soon = raid.Run.state == State.Holding && Settings.Now.leak && raid.Leak.next > 0 && raid.Leak.next - t < 6; if (soon) { openUntil = Mathf.Max(openUntil, t + 0.5f); int sec = Mathf.CeilToInt(raid.Leak.next - t); if (sec != lastTick) { lastTick = sec; Sfx.Play("beep", 0.16f + (6 - sec) * 0.05f, 0.6f); foreach (var p in panes) p.Bump(0.05f); } }
            foreach (var p in panes) p.Tick(raid, news, t > shortAt, soon, t - leakT, leakAt, vanilla);
        }

        /// <summary>一个人的两块牌子。</summary>
        private sealed class Pane
        {
            public readonly RectTransform root; private readonly Hud hud; private readonly Seat seat; private readonly CanvasGroup all; private readonly Body job, air; private readonly RectTransform jobBox, airBox, jobArrow, airArrow, mapBox, blip; private readonly TextMeshProUGUI jobTitle, jobState, jobPay, jobFar, airTitle, airText, airTime; private readonly Image jobIcon, airIcon, airFlash, map, blipRing, edge, plume; private float wide, grow, w = -1, h = -1, full = 372; private string sized; private bool shortNews; private float swap;
            public int Blocks => all.alpha < 0.05f ? 0 : (job.Shown ? 1 : 0) + (air.Shown ? 1 : 0);
            public Pane(Hud hud, Seat seat, Transform parent)
            {
                this.hud = hud; this.seat = seat; root = Ui.Node("seat", parent); root.anchorMin = seat.rect.min; root.anchorMax = seat.rect.max; root.offsetMin = root.offsetMax = Vector2.zero; all = root.gameObject.AddComponent<CanvasGroup>(); all.blocksRaycasts = all.interactable = false; bool alone = seat.rect.width > 0.99f; var glass = Ui.GlassMat; if (!alone) Ui.GlassMat = null; // 分屏时毛玻璃取的是别人的画面，改用半透明底
                edge = Ui.Img("edge", root, Color.clear, Ui.Radial); edge.rectTransform.anchorMin = new Vector2(-0.5f, -0.5f); edge.rectTransform.anchorMax = new Vector2(1.5f, 1.5f); edge.rectTransform.offsetMin = edge.rectTransform.offsetMax = Vector2.zero; edge.enabled = false; plume = Ui.Img("plume", root, Color.clear, Ui.Radial); plume.rectTransform.sizeDelta = new Vector2(760, 760);
                var g = Ui.Glass("job", root, 0.55f, 18); g.gameObject.AddComponent<RectMask2D>(); jobBox = g.rectTransform; jobBox.At(24, alone ? 134 : 24, 178, 52); jobIcon = Ui.Img("icon", g.transform, Gold, Icons.Of("fetch")); jobIcon.preserveAspect = true; jobPay = Skin.Word("pay", g.transform, 19, Gold, TextAlignmentOptions.Right, true); jobTitle = Skin.Word("title", g.transform, 24, Color.white, TextAlignmentOptions.Left, true); jobState = Skin.Word("state", g.transform, 19, Ui.Text); jobFar = Skin.Word("far", g.transform, 23, Color.white, TextAlignmentOptions.Left, true); jobArrow = Arrow(g.transform);
                // 暴露那一刻，牌子往下撑开，露出一小块地图，红圈是别人以为你在的地方
                mapBox = Ui.Node("map", g.transform).At(14, 92, 344, 150); mapBox.gameObject.AddComponent<RectMask2D>(); Ui.Img("bg", mapBox, new Color(0.03f, 0.06f, 0.07f, 0.9f)).rectTransform.Fill(); map = Ui.Img("pic", mapBox, new Color(1, 1, 1, 0.8f)); map.rectTransform.anchorMin = map.rectTransform.anchorMax = Vector2.one * 0.5f; var me = Ui.Img("me", mapBox, Color.white, Icons.Of("dot")); me.rectTransform.anchorMin = me.rectTransform.anchorMax = Vector2.one * 0.5f; me.rectTransform.sizeDelta = Vector2.one * 12; blipRing = Ui.Img("blip", mapBox, Bad, Icons.Of("ring")); var core = Ui.Img("core", blipRing.transform, Bad, Icons.Of("dot")); core.rectTransform.anchorMin = core.rectTransform.anchorMax = Vector2.one * 0.5f; core.rectTransform.sizeDelta = Vector2.one * 14; blip = blipRing.rectTransform; blip.anchorMin = blip.anchorMax = Vector2.one * 0.5f; job = Body.Of(g).From(-70, 0, 0.97f); job.Shut();
                var e = Ui.Glass("air", root, 0.55f, 22); airBox = e.rectTransform; airBox.anchorMin = airBox.anchorMax = airBox.pivot = new Vector2(0.5f, 1); airBox.anchoredPosition = new Vector2(0, -30); airFlash = Ui.Img("flash", e.transform, Color.clear, Ui.Round(22)); airFlash.type = Image.Type.Sliced; airFlash.rectTransform.Fill(); airIcon = Ui.Img("icon", e.transform, Hot, Icons.Of("chute")); airIcon.preserveAspect = true; airTitle = Skin.Word("t", e.transform, 27, Color.white, TextAlignmentOptions.Left, true); airText = Skin.Word("d", e.transform, 20, Ui.Text); airTime = Skin.Word("time", e.transform, 34, Hot, TextAlignmentOptions.Right, true); /* 英文长，先缩字号，实在放不下才省略 */ airTitle.enableAutoSizing = airText.enableAutoSizing = true; airTitle.fontSizeMax = 27; airTitle.fontSizeMin = 19; airText.fontSizeMax = 20; airText.fontSizeMin = 15; airArrow = Arrow(e.transform); air = Body.Of(e).From(0, 90, 0.96f); air.Shut(); Shape(false); Ui.GlassMat = glass; float k = Mathf.Min(1, seat.rect.height > 0.9f ? 1 : 0.78f); foreach (var r in new[] { jobBox, airBox }) r.localScale = Vector3.one * k; job.Relay(() => { }); air.Relay(() => { });
            }
            private static RectTransform Arrow(Transform p) { var r = Ui.Img("arrow", p, Ui.Text, Icons.Of("arrow")).rectTransform; r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = Vector2.one * 0.5f; r.sizeDelta = new Vector2(20, 20); return r; }
            public void Bump(float p) { if (job.Shown) job.Bump(p); }
            public void News(News n, bool same) { airIcon.sprite = Icons.Of(n.icon); airIcon.color = airTime.color = airArrow.GetComponent<Image>().color = n.color; Shape(false); if (same && air.Shown) air.Bump(0.18f); else air.Replay(); }
            private void Shape(bool small)
            {
                shortNews = small; air.Relay(() => airBox.sizeDelta = new Vector2(small ? 250 : 560, small ? 60 : 84)); airTitle.gameObject.SetActive(!small); airText.gameObject.SetActive(!small); airIcon.rectTransform.At(small ? 18 : 22, small ? 11 : 15, small ? 38 : 54, small ? 38 : 54); airTitle.rectTransform.At(94, 11, 296, 34); airText.rectTransform.At(94, 45, 300, 28); airTime.fontSize = small ? 27 : 34; if (small) airTime.rectTransform.At(110, 10, 122, 40); else airTime.rectTransform.At(400, 20, 136, 44); airArrow.anchoredPosition = small ? new Vector2(78, -30) : new Vector2(414, -42); airArrow.sizeDelta = Vector2.one * 26;
            }
            /// <summary>箭头按这个人的镜头转，指的就是他屏幕上该走的方向。</summary>
            private float Turn(Vector3 to) { var cam = seat.Cam; if (seat.duck == null || cam == null) return 0; var o = to - seat.duck.transform.position; var f = cam.transform.forward; f.y = 0; f.Normalize(); var r = new Vector3(f.z, 0, -f.x); return -Mathf.Atan2(Vector3.Dot(o, r), Vector3.Dot(o, f)) * Mathf.Rad2Deg; }

            public void Tick(Raid raid, News news, bool small, bool soon, float sinceLeak, Vector3 leakAt, CanvasGroup vanilla)
            {
                airBox.anchoredPosition = new Vector2(0, Mathf.Lerp(airBox.anchoredPosition.y, Neighbor.Live ? -118 : -30, 1 - Mathf.Exp(-10 * Time.unscaledDeltaTime))); // 别的模组的播报条在正上方时，往下让一行
                if (raid.Away && news != null && news.at != null) news = null; // 人在地下室，上面的事先不提
                if (seat.duck == null) return; float dt = Time.unscaledDeltaTime; bool gone = raid.Over || raid.Leaving; bool hide = gone || seat.Busy || (seat.rect.width > 0.99f ? View.ActiveView != null || vanilla != null && vanilla.alpha < 0.05f : false); all.alpha = raid.Over ? 0 : Mathf.MoveTowards(all.alpha, hide ? 0 : 1, dt * (gone ? 14 : 8)); // 撤离倒计时开始就全部让开，到结算都不再出来
                Job(raid, soon, sinceLeak, leakAt, dt);
                bool on = news != null; if (on != air.Shown) { if (on) air.Show(); else air.Hide(); }
                Plume(raid); if (news == null) return; if (small && !news.brief != shortNews) Shape(!shortNews); var at = news.at?.Invoke(); float left = news.left?.Invoke() ?? 0; airArrow.gameObject.SetActive(at != null && (shortNews || left <= 0)); if (at != null) airArrow.localRotation = Quaternion.Euler(0, 0, Turn(at.Value)); if (!shortNews) { airTitle.text = news.title(); airText.text = news.text(); float wide = at == null && left <= 0 ? 440 : 296; /* 右边没有倒计时和距离时，字可以写到头 */ if (airTitle.rectTransform.sizeDelta.x != wide) { airTitle.rectTransform.At(94, 11, wide, 34); airText.rectTransform.At(94, 45, wide + 4, 28); } } int far = at != null ? Mathf.RoundToInt(Land.Flat(at.Value, seat.duck.transform.position)) : 0; airTime.text = left > 0 ? Text.Clock(left) : at != null ? Text.L($"{far} 米", $"{far} m") : "";
                float hot = left > 0 ? Mathf.Clamp01(1 - left / 10) : 0; var c = news.color; c.a = hot * 0.12f * (0.5f + 0.5f * Mathf.Sin(Time.time * 7)); airFlash.color = c;
            }
            private void Job(Raid raid, bool soon, float sinceLeak, Vector3 leakAt, float dt)
            {
                var run = raid.Run; bool offer = run.job == null && raid.Offers.Count > 0 && Settings.Now.offer && raid.Age < 75, lost = run.state == State.Lost; bool show = offer || run.job != null && run.state != State.Paid && (!lost || hud.Open); if (show != job.Shown) { if (show) job.Show(); else job.Hide(); } if (!show) return;
                bool go = raid.Goal(seat.duck.transform.position, out var to); int m = go ? Mathf.RoundToInt(Land.Flat(to, seat.duck.transform.position)) : 0; bool near = go && m < 22 && run.state != State.Lost; bool big = hud.Open || near; bool radar = run.state == State.Holding && sinceLeak < 3.6f && raid.Entry != null; wide = Mathf.MoveTowards(wide, big ? 1 : 0, dt * 6); grow = Mathf.MoveTowards(grow, radar ? 1 : 0, dt * 5); float e = Mathf.SmoothStep(0, 1, wide), q = Mathf.SmoothStep(0, 1, grow), nw = Mathf.Lerp(offer ? 118 : 178, Mathf.Max(full, q * 372), e), nh = Mathf.Lerp(52, 92, e) + q * 164;
                if (Mathf.Abs(nw - w) > 0.3f || Mathf.Abs(nh - h) > 0.3f) { w = nw; h = nh; job.Relay(() => jobBox.sizeDelta = new Vector2(w, h)); mapBox.sizeDelta = new Vector2(w - 28, 150); float ic = Mathf.Lerp(32, 46, e); jobIcon.rectTransform.At(Mathf.Lerp(12, 18, e), Mathf.Lerp(10, 23, e), ic, ic); jobTitle.rectTransform.At(80, 14, full - 92, 32); jobPay.rectTransform.At(full - 108, 51, 90, 26); jobTitle.alpha = jobState.alpha = jobPay.alpha = Mathf.Clamp01(e * 2 - 1); jobFar.alpha = Mathf.Clamp01(1 - e * 2); jobFar.rectTransform.At(offer ? 56 : 82, 10, 96, 32); jobArrow.anchoredPosition = Vector2.Lerp(new Vector2(64, -26), new Vector2(91, -64), e); mapBox.gameObject.SetActive(q > 0.02f); }
                // 牌子按名字的长短变宽，名字不截断
                var need = jobTitle.text + "|" + jobState.text + "|" + jobPay.text; if (need != sized) { bool other = sized == null || !need.StartsWith(jobTitle.text + "|") || !sized.StartsWith(jobTitle.text + "|"); sized = need; float under = (go ? 108 : 80) + jobState.GetPreferredValues(jobState.text, 2000, 40).x + 18 + (jobPay.text == "" ? 0 : jobPay.GetPreferredValues(jobPay.text, 2000, 40).x) + 22; float fit = Mathf.Ceil(Mathf.Clamp(Mathf.Max(80 + jobTitle.GetPreferredValues(jobTitle.text, 2000, 40).x + 26, under), 300, 600) / 20) * 20; if (other || fit > full) { full = fit; w = -1; } } // 同一张单子只变宽不变窄，免得数字一跳牌子就抖
                jobArrow.gameObject.SetActive(go); jobState.rectTransform.At(go ? 108 : 80, 51, offer ? 270 : full - (go ? 212 : 184), 26); var tone = run.state == State.Lost ? Ui.Dim : Gold; var j = run.job;
                if (offer) { jobIcon.sprite = Icons.Of("paper"); jobTitle.text = Text.L($"有 {raid.Offers.Count} 张悬赏", $"{raid.Offers.Count} bounties"); jobPay.text = ""; jobState.text = seat.Pads ? Text.L("按住十字键下挑一张", "Hold D-pad down to pick") : Text.L($"按 {Settings.Board} 挑一张", $"Press {Settings.Board} to pick"); jobFar.text = "×" + raid.Offers.Count; jobIcon.color = Gold; return; }
                jobIcon.sprite = Icons.Of(j.kind == Kind.Fetch ? "fetch" : j.kind == Kind.Hunt ? "hunt" : "leave"); jobIcon.color = soon ? Color.Lerp(Gold, Bad, 0.5f + 0.5f * Mathf.Sin(Time.time * 9)) : tone; jobPay.color = tone; jobTitle.text = j.Title(Text.Zh); jobPay.text = "¥" + j.pay.ToString("N0"); float left = raid.Leak.next - Time.time; string s = "";
                switch (run.state) { case State.Active: s = j.kind == Kind.Leave ? Text.L($"搜箱 {run.boxes}/{j.boxes}", $"Containers {run.boxes}/{j.boxes}") : Text.L($"{m} 米 · {(j.at != null ? j.at.zh : j.who.whereZh)}", $"{m} m · {(j.at != null ? j.at.en : j.who.whereEn)}"); break; case State.Holding: s = sinceLeak < 3.6f ? Text.L("位置暴露了！", "Position leaked!") : soon ? Text.L($"{Mathf.CeilToInt(left)} 秒后暴露", $"Leaks in {Mathf.CeilToInt(left)}") : Text.L($"撤离点 {m} 米", $"Exit {m} m"); break; case State.Ready: s = j.kind == Kind.Leave ? Text.L($"{m} 米 · {j.at.zh}", $"{m} m · {j.at.en}") : Text.L($"撤离点 {m} 米", $"Exit {m} m"); break; case State.Lost: s = Text.L("作废了", "Failed"); break; }
                if (jobState.text != s) jobState.text = s; var far = j.kind == Kind.Leave && run.state == State.Active ? $"{run.boxes}/{j.boxes}" : go ? Text.L($"{m} 米", $"{m} m") : ""; if (jobFar.text != far) jobFar.text = far; if (go) jobArrow.localRotation = Quaternion.Euler(0, 0, Turn(to)); var hot = soon || sinceLeak < 3.6f ? Bad : Ui.Text; jobState.color = jobArrow.GetComponent<Image>().color = hot;
                bool mine = raid.Bearer == seat.duck; float glow = mine ? Mathf.Clamp01(1 - sinceLeak / 1.1f) * 0.5f + (soon ? 0.1f * (0.5f + 0.5f * Mathf.Sin(Time.time * 9)) : 0) : 0; Edge(glow); if (!radar) return;
                const float Px = 3.4f; var en = raid.Entry; var c0 = seat.duck.transform.position; float side = en.imageWorldSize * Px; map.sprite = en.sprite; map.rectTransform.sizeDelta = Vector2.one * side; map.rectTransform.anchoredPosition = new Vector2(-(c0.x - en.mapWorldCenter.x) * Px, -(c0.z - en.mapWorldCenter.z) * Px); var d = leakAt - c0; blip.anchoredPosition = new Vector2(d.x, d.z) * Px; float beat = Mathf.Repeat(sinceLeak, 0.9f) / 0.9f; blip.sizeDelta = Vector2.one * Mathf.Lerp(24, 120, 1 - (1 - beat) * (1 - beat)); blipRing.color = Ui.Alpha(Bad, 1 - beat * 0.85f); map.color = Color.Lerp(new Color(1, 0.6f, 0.55f, 1), new Color(1, 1, 1, 0.75f), Mathf.Clamp01(sinceLeak / 0.7f));
            }
            private readonly Image[] rims = new Image[4];
            private void Edge(float a) { for (int i = 0; i < 4; i++) { if (rims[i] == null) { rims[i] = Ui.Img("rim", root, Color.clear, Ui.Edge); rims[i].transform.SetAsFirstSibling(); rims[i].type = Image.Type.Simple; var r = rims[i].rectTransform; r.anchorMin = r.anchorMax = new Vector2(i == 0 ? 0 : i == 1 ? 1 : 0.5f, i == 2 ? 0 : i == 3 ? 1 : 0.5f); r.pivot = new Vector2(0, 0.5f); r.localRotation = Quaternion.Euler(0, 0, new[] { 0, 180, 90, -90 }[i]); } var size = root.rect.size; rims[i].rectTransform.sizeDelta = new Vector2(150, i < 2 ? size.y : size.x); rims[i].color = Ui.Alpha(Bad, a * 0.55f); rims[i].enabled = a > 0.01f; } }
            /// <summary>空投在屏幕外时，那个方向的屏幕边上透进来一片红烟的颜色，越近越浓；看得见烟柱了就退掉。</summary>
            private void Plume(Raid raid)
            {
                var d = raid.Air; float a = 0; if (d != null && d.Burning > 0 && seat.Cam != null) { var v = seat.Cam.WorldToViewportPoint(d.at + Vector3.up * 4); bool seen = v.z > 0 && v.x > 0.02f && v.x < 0.98f && v.y > 0.02f && v.y < 0.98f; float far = Land.Flat(d.at, seat.duck.transform.position); a = seen ? 0 : d.Burning * Mathf.Lerp(0.34f, 0.12f, Mathf.Clamp01(far / 160)) * (0.85f + 0.15f * Mathf.Sin(Time.time * 1.7f)); float ang = (Turn(d.at) + 90) * Mathf.Deg2Rad; var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)); var half = root.rect.size / 2; float k = Mathf.Min(half.x / Mathf.Max(0.001f, Mathf.Abs(dir.x)), half.y / Mathf.Max(0.001f, Mathf.Abs(dir.y))); plume.rectTransform.anchoredPosition = dir * k; }
                swap = Mathf.MoveTowards(swap, a, Time.deltaTime * 0.6f); plume.color = new Color(0.95f, 0.2f, 0.12f, swap); plume.enabled = swap > 0.005f;
            }
        }
    }

    /// <summary>一件正在发生的事，给上方的牌子用。left 大于 0 显示倒计时，否则显示距离。</summary>
    internal sealed class News { public string icon; public Color color = Hud.Hot; public System.Func<string> title, text; public System.Func<Vector3?> at; public System.Func<float> left; public System.Func<bool> over; /* 只是一句话，不缩成小块 */ public bool brief; }

    /// <summary>自己画的几个图标，运行时生成。</summary>
    internal static class Icons
    {
        private static readonly System.Collections.Generic.Dictionary<string, Sprite> all = new System.Collections.Generic.Dictionary<string, Sprite>();
        public static Sprite Of(string k) { if (all.TryGetValue(k, out var s) && s != null) return s; const int n = 128; var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; var px = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float a = 0; for (int i = 0; i < 4; i++) a += Mathf.Clamp01(Shape(k, (x + 0.25f + i % 2 * 0.5f) / n * 2 - 1, (y + 0.25f + i / 2 * 0.5f) / n * 2 - 1) * 48 + 0.5f); px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 63.75f)); } t.SetPixels32(px); t.Apply(true, true); s = Sprite.Create(t, new Rect(0, 0, n, n), Vector2.one * 0.5f, 100); s.hideFlags = HideFlags.HideAndDontSave; return all[k] = s; }
        private static float Box(float x, float y, float cx, float cy, float hx, float hy, float r) { float qx = Mathf.Max(Mathf.Abs(x - cx) - hx + r, 0), qy = Mathf.Max(Mathf.Abs(y - cy) - hy + r, 0); return r - Mathf.Sqrt(qx * qx + qy * qy); } private static float Dot(float x, float y, float cx, float cy, float r) => r - Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)); private static float Line(float x, float y, float ax, float ay, float bx, float by, float r) { float dx = bx - ax, dy = by - ay, k = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)); return Dot(x, y, ax + dx * k, ay + dy * k, r); }
        private static float Shape(string k, float x, float y)
        {
            float ax = Mathf.Abs(x); switch (k)
            {
                case "arrow": { float a = Mathf.Min((0.86f - y) * 0.5f - ax, y + 0.72f) * 0.8f; float cut = (-0.28f - y) * 0.62f - ax; return Mathf.Min(a, -cut); } // 导航箭头，尾部挖一个角
                case "chute": { float dome = Mathf.Min(Dot(x, y, 0, 0.1f, 0.78f), y - 0.1f); for (int i = -1; i <= 1; i++) dome = Mathf.Min(dome, -Dot(x, y, i * 0.52f, 0.02f, 0.27f)); float cords = Mathf.Max(Line(ax, y, 0.74f, 0.12f, 0.17f, -0.42f, 0.032f), Line(ax, y, 0.26f, 0.2f, 0.1f, -0.42f, 0.032f)); return Mathf.Max(dome, Mathf.Max(cords, Box(x, y, 0, -0.62f, 0.27f, 0.22f, 0.06f))); }
                case "fetch": { float body = Box(x, y, 0, 0, 0.56f, 0.74f, 0.13f); body = Mathf.Min(body, -Mathf.Min(Dot(x, y, 0, 0.18f, 0.37f), -Dot(x, y, 0, 0.18f, 0.29f))); body = Mathf.Min(body, -Dot(x, y, 0, 0.18f, 0.08f)); body = Mathf.Min(body, -Line(x, y, 0.3f, -0.36f, 0.06f, 0.02f, 0.05f)); return Mathf.Min(body, -Box(x, y, -0.22f, -0.5f, 0.16f, 0.045f, 0.04f)); } // 硬盘
                case "hunt": { float r = Mathf.Sqrt(x * x + y * y), ring = 0.065f - Mathf.Abs(r - 0.58f); float m = Mathf.Min(ax, Mathf.Abs(y)), far = Mathf.Max(ax, Mathf.Abs(y)); float tick = Mathf.Min(0.065f - m, Mathf.Min(far - 0.36f, 0.88f - far)); return Mathf.Max(Mathf.Max(ring, tick), Dot(x, y, 0, 0, 0.11f)); }
                case "leave": { float door = Mathf.Min(Box(x, y, -0.12f, 0, 0.56f, 0.78f, 0.12f), -Box(x, y, -0.12f, 0, 0.42f, 0.64f, 0.06f)); door = Mathf.Min(door, -Box(x, y, 0.5f, 0, 0.3f, 0.26f, 0.01f)); float shaft = Line(x, y, -0.24f, 0, 0.72f, 0, 0.075f), head = Mathf.Max(Line(x, y, 0.78f, 0, 0.5f, 0.27f, 0.075f), Line(x, y, 0.78f, 0, 0.5f, -0.27f, 0.075f)); return Mathf.Max(door, Mathf.Max(shaft, head)); }
                case "dot": return Dot(x, y, 0, 0, 0.8f);
                case "ring": return 0.09f - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.86f);
                case "squad": { float a = Mathf.Max(Dot(x, y, 0, 0.34f, 0.24f), Mathf.Min(Dot(x, y, 0, -0.62f, 0.52f), y + 0.62f)); float gap = Mathf.Max(Dot(x, y, 0, 0.34f, 0.33f), Mathf.Min(Dot(x, y, 0, -0.62f, 0.61f), y + 0.71f)); float side = Mathf.Max(Dot(ax, y, 0.55f, 0.2f, 0.19f), Mathf.Min(Dot(ax, y, 0.55f, -0.62f, 0.4f), y + 0.62f)); return Mathf.Max(a, Mathf.Min(side, -gap)); }
                case "gem": { float g = Mathf.Min(Mathf.Min(0.42f - y, (0.98f - ax * 1.0f - Mathf.Max(0, y) * 0.75f) * 0.7f), (y + 0.8f - ax * 0.95f) * 0.72f); g = Mathf.Min(g, -(0.03f - Mathf.Abs(y - 0.1f))); return Mathf.Min(g, -Mathf.Min(0.03f - Mathf.Abs(ax - 0.34f - Mathf.Min(0, y) * 0.36f), 0.1f - y)); }
                default: { float page = Box(x, y, 0, 0, 0.56f, 0.76f, 0.1f); for (int i = 0; i < 3; i++) page = Mathf.Min(page, -Line(x, y, -0.3f, 0.32f - i * 0.26f, i == 2 ? 0.05f : 0.3f, 0.32f - i * 0.26f, 0.052f)); return page; }
            }
        }
    }
}
