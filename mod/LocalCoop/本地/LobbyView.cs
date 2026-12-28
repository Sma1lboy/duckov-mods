using System;
using System.Collections.Generic;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>
    /// 匹配界面的画面，只管画和动，不管配对规则：外面每帧告诉它每个座位坐着谁，它自己演进场、准备、离开。
    /// 座位的来源可以是手柄、键盘，或远处玩家的名字，线上大厅也能用同一套卡片。
    /// </summary>
    internal class LobbyView
    {
        public enum Source { None, Pad, Keys, Remote }
        /// <summary>一个座位现在的样子。Who 用来认人：换了人就重新演一遍进场。</summary>
        public struct Seat { public Source From; public object Who; public string Name; public bool Ready; }
        /// <summary>手柄图标落地的一刻，外面用来震动。</summary>
        public Action<int> Landed;

        private const float CardW = 540, CardH = 830, Step = 578, Top = 236;
        private readonly RectTransform root; private readonly Card[] cards = new Card[4]; private readonly LobbyDucks ducks; private readonly RawImage back; private readonly TextMeshProUGUI status, note; private readonly CanvasGroup texts; private readonly RectTransform wipe; private readonly Image[] pours = new Image[5]; private readonly Image dark; private readonly TextMeshProUGUI[] nums = new TextMeshProUGUI[2]; private readonly Image[] bubbles = new Image[6];
        private Spring num = new Spring(1, 4.2f, 0.38f); private int shown; private float numAge = 9, wipeAt = -1, clock; private float sink; private bool counting;
        public bool Wiping => wipeAt >= 0; public bool Covered => wipeAt > 0.62f;

        public LobbyView(RectTransform canvas, LobbyDucks ducks)
        {
            root = canvas; this.ducks = ducks; var bg = Ui.Img("bg", root, new Color(0.012f, 0.028f, 0.036f, 1f)); bg.rectTransform.Fill(); bg.raycastTarget = true; back = Ui.Node("back", root).gameObject.AddComponent<RawImage>(); back.raycastTarget = false; ((RectTransform)back.transform).Fill(); back.color = new Color(0.5f, 0.58f, 0.6f, 1f);
            for (int i = 0; i < bubbles.Length; i++) { bubbles[i] = Ui.Img("bubble", root, Ui.Alpha(Ui.PlayerColor[i % 4], 0.03f), LobbyArt.Dot); float d = 260 + i * 97 % 300; bubbles[i].rectTransform.Pin(0, 0, 0, 0, d, d); }
            var head = Ui.Node("texts", root).Fill(); texts = head.gameObject.AddComponent<CanvasGroup>(); Ui.Label("t", head, Ui.L("多人", "Co-op"), 82, Color.white, TextAlignmentOptions.Left, true).rectTransform.At(134, 84, 1000, 110); note = Ui.Label("s", head, "", 34, Ui.Dim, TextAlignmentOptions.Right, true); note.rectTransform.Pin(1, 1, -134, -106, 700, 70);
            status = Ui.Label("st", head, "", 46, Color.white, TextAlignmentOptions.Center, true); status.rectTransform.Pin(0.5f, 0, 0, 226, 2200, 70); hint = Ui.Label("sub", head, "", 28, Ui.Dim, TextAlignmentOptions.Center); hint.rectTransform.Pin(0.5f, 0, 0, 184, 2200, 40); Legends(head);
            for (int i = 0; i < 4; i++) cards[i] = new Card(this, i); Above = Ui.Node("above", root).Fill();
            var veil = Ui.Img("veil", root, Color.clear, Ui.Radial); veil.rectTransform.Pin(0.5f, 0.5f, 0, 0, 1500, 1500); dark = veil; for (int i = 0; i < 2; i++) { nums[i] = Ui.Label("num", root, "", 560, Color.white, TextAlignmentOptions.Center, true); nums[i].rectTransform.Pin(0.5f, 0.5f, 0, 10, 900, 700); nums[i].Show(false); }
            wipe = Ui.Node("wipe", root).Fill(); for (int i = 0; i < pours.Length; i++) { pours[i] = Ui.Img("pour", wipe, i < 4 ? Ui.PlayerColor[i] : new Color(0.012f, 0.028f, 0.036f, 1f), LobbyArt.Dot); pours[i].rectTransform.Pin(0.5f, 0.5f, 0, 0, 3300, 3300); } wipe.Show(false);
        }

        public void Open(Texture behind)
        {
            back.texture = behind; back.enabled = behind != null; wipeAt = -1; wipe.Show(false); shown = 0; numAge = 9; counting = false; clock = 0; texts.alpha = 0; foreach (var n in nums) n.Show(false); dark.color = Color.clear; foreach (var c in cards) c.Open();
        }
        public void Set(int i, Seat s) => cards[i].Set(s);
        /// <summary>有人按了键，晃一下他的卡片。</summary>
        public void Wiggle(int i) => cards[i].Wiggle();
        public void Note(string s) => note.Set(s); public void Hint(string s) => hint.Set(s);
        /// <summary>盖在卡片上面、倒数和转场下面的一层，联机面板画在这里。</summary>
        public readonly RectTransform Above; private readonly TextMeshProUGUI hint;
        /// <summary>底部的按键说明。</summary>
        public enum Keys { Pick, Local, List, Lan, Steam } private readonly RectTransform[] rows = new RectTransform[5];
        public void Legend(Keys k) { for (int i = 0; i < rows.Length; i++) rows[i].Show(i == (int)k); }
        /// <summary>卡片退下去多少：联机面板上来时让开。</summary>
        public float Aside;
        /// <summary>没人坐的卡片写什么。</summary>
        public string Vacant;
        public void Status(string s, Color c) { status.Set(s); status.color = c; }

        /// <summary>剩余秒数，小于 0 表示没在倒数。返回真表示跳到了新的数字。</summary>
        public bool Count(float left)
        {
            if (left < 0) { if (counting) { counting = false; shown = 0; numAge = 0; } return false; } if (!counting) { counting = true; for (int i = 0; i < 4; i++) cards[i].Hop(i * 0.08f); } int n = Mathf.Clamp(Mathf.CeilToInt(left), 1, 3); if (n == shown) return false;
            shown = n; var t = nums[0]; nums[0] = nums[1]; nums[1] = t; t.text = n.ToString(); t.Show(true); num.X = 0.2f; num.To = 1; num.V = 6; numAge = 0; return true;
        }
        public void Wipe() { wipeAt = 0; wipe.Show(true); for (int i = 0; i < 4; i++) { pours[i].Show(cards[i].Taken); pours[i].transform.position = cards[i].Middle; } foreach (var p in pours) p.transform.localScale = Vector3.zero; }

        public void Tick(float dt)
        {
            if (!Calm.On) clock += dt; texts.alpha = Mathf.MoveTowards(texts.alpha, 1, dt * 5); foreach (var c in cards) c.Tick(dt, clock);
            for (int i = 0; i < bubbles.Length; i++) { float t = clock * (0.05f + 0.012f * i) + i * 1.7f; bubbles[i].rectTransform.anchoredPosition = new Vector2(1280 + Mathf.Sin(t) * 1150, 640 + Mathf.Cos(t * 1.3f + i) * 560); }
            // 倒数：在正中弹出来，亮一下就缩到卡片下面，不挡鸭子
            num.Step(dt); numAge += dt; bool on = counting; float go = Calm.On ? 1 : Mathf.Clamp01((numAge - 0.3f) / 0.26f); if (on) sink = go * go * (3 - 2 * go); dark.color = new Color(0, 0, 0, Mathf.MoveTowards(dark.color.a, on ? 0.6f * (1 - sink) : 0, dt * 5));
            var spot = new Vector2(0, Mathf.Lerp(10, -452, sink)); nums[1].rectTransform.anchoredPosition = spot; nums[1].transform.localScale = Vector3.one * (Mathf.Lerp(1, 0.3f, sink) * (on ? num.X : 1 + numAge)); nums[1].color = Ui.Alpha(Color.white, on ? 1 : Mathf.Clamp01(1 - numAge * 6));
            nums[0].rectTransform.anchoredPosition = new Vector2(0, -452); nums[0].transform.localScale = Vector3.one * (0.3f + numAge); nums[0].color = Ui.Alpha(Color.white, on ? Mathf.Clamp01(1 - numAge * 6) * 0.8f : 0);
            if (wipeAt < 0) return; wipeAt += dt; for (int i = 0; i < pours.Length; i++) { float t = Mathf.Clamp01((wipeAt - (i < 4 ? i * 0.05f : 0.24f)) / 0.36f); pours[i].transform.localScale = Vector3.one * (i < 4 ? 1.35f : 1.1f) * t * t * (3 - 2 * t); }
        }

        private void Legends(RectTransform head)
        {
            for (int n = 0; n < rows.Length; n++) rows[n] = Legend(head, (Keys)n); Legend(Keys.Pick);
        }
        private static RectTransform Legend(RectTransform head, Keys kind)
        {
            var row = Ui.Node("keys", head).Pin(0.5f, 0, 0, 104, 2200, 60); var g = row.gameObject.AddComponent<HorizontalLayoutGroup>(); g.childAlignment = TextAnchor.MiddleCenter; g.spacing = 14; g.childControlWidth = g.childControlHeight = true; g.childForceExpandWidth = g.childForceExpandHeight = false;
            void Text(string s) => Ui.Label("t", row, s, 30, Ui.Text, TextAlignmentOptions.Left, true); void Gap() { var e = Ui.Node("gap", row).gameObject.AddComponent<LayoutElement>(); e.preferredWidth = 46; }
            void Key(string s, bool round) { var i = Ui.Img("key", row, new Color(1, 1, 1, 0.92f)).Rounded(round ? 24 : 12); var e = i.gameObject.AddComponent<LayoutElement>(); e.preferredHeight = 48; e.preferredWidth = round ? 48 : 34 + s.Length * 17; Ui.Label("k", i.transform, s, 28, Ui.Ink, TextAlignmentOptions.Center, true).rectTransform.Fill(); }
            // 局域网里只有键鼠能玩，不写手柄的 A
            if (kind <= Keys.Local) Key("A", true); Key("Enter", false); Text(kind == Keys.Pick ? Ui.L("选这个", "Choose") : kind == Keys.Local ? Ui.L("加入 · 准备", "Join, ready") : kind == Keys.List ? Ui.L("确定", "Confirm") : Ui.L("准备", "Ready")); Gap();
            if (kind == Keys.Steam || kind == Keys.List && NetCoop.Lobby.Offered) { Key("Tab", false); Text(kind == Keys.List ? Ui.L("用 Steam 开房", "Steam room") : Ui.L("邀请好友", "Invite")); Gap(); }
            Key("B", true); Key("Esc", false); Text(kind == Keys.Lan || kind == Keys.Steam ? Ui.L("取消 · 离开", "Cancel, leave") : Ui.L("返回", "Back")); return row;
        }

        /// <summary>一张卡片。每次状态变化只记下时刻，动作由时间推出来，所以按得再快也不会丢。</summary>
        private class Card
        {
            private readonly LobbyView own; private readonly int i; private readonly Color tone; private readonly RectTransform box, body, icon, burst, stamp; private readonly Image glass, fill, shade, pad, padDim, badge, hint, shadow; private readonly RawImage duck; private readonly TextMeshProUGUI num, name, press, stampText; private readonly CanvasGroup stampFade, iconFade; private readonly Image ring; private readonly Image[] sparks = new Image[8];
            private Seat now; private float age = 99, readyAge = 99, leaveAge = 99, burstAge = 99, hopAge = 99, hopWait = -1, enterWait; private bool landed = true, duckDown = true, hopDown = true, ready; private Source leaving;
            private Spring pop = new Spring(1, 3.6f, 0.36f), lift = new Spring(0, 3f, 0.42f), tilt = new Spring(0, 5f, 0.2f), hush = new Spring(0, 2f, 0.9f), padTilt = new Spring(0, 5.5f, 0.18f), padSquash = new Spring(0, 5f, 0.28f), duckSquash = new Spring(0, 4.4f, 0.28f), pour = new Spring(0, 2.6f, 0.62f), ink = new Spring(1, 4.6f, 0.4f), enter = new Spring(1, 2.2f, 0.62f), press1 = new Spring(1, 5f, 0.4f);
            private const float Fall = 0.17f, DuckFrom = 0.1f, DuckFor = 0.36f, PadY = -652, DuckY = 0;
            public bool Taken => now.From != Source.None; public Vector3 Middle => box.position;

            public Card(LobbyView own, int i)
            {
                this.own = own; this.i = i; tone = Ui.PlayerColor[i]; box = Ui.Node("card", own.root); box.anchorMin = box.anchorMax = new Vector2(0.5f, 1); box.pivot = Vector2.one * 0.5f; box.sizeDelta = new Vector2(CardW, CardH);
                glass = Ui.Img("glass", box, Color.white).Rounded(44); glass.rectTransform.Fill(); body = glass.rectTransform; glass.gameObject.AddComponent<Mask>().showMaskGraphic = true; fill = Ui.Img("fill", body, tone, LobbyArt.Dot); fill.rectTransform.Pin(0.5f, 0.5f, 0, -120, 1240, 1240); shade = Ui.Img("shade", body, new Color(1, 1, 1, 0.1f), Ui.Radial); shade.rectTransform.Pin(0.5f, 0.5f, 0, 60, 760, 760);
                shadow = Ui.Img("shadow", body, new Color(0, 0, 0, 0.35f), Ui.Radial); shadow.rectTransform.Pin(0.5f, 1, 0, -535, 330, 70);
                duck = Ui.Node("duck", body).gameObject.AddComponent<RawImage>(); duck.raycastTarget = false; ((RectTransform)duck.transform).Pin(0.5f, 1, 0, DuckY, 540, 730); duck.enabled = false;
                badge = Ui.Img("badge", box, tone).Rounded(24); badge.rectTransform.At(26, 26, 104, 70); num = Ui.Label("n", badge.transform, "P" + (i + 1), 46, Ui.Ink, TextAlignmentOptions.Center, true); num.rectTransform.Fill();
                burst = Ui.Node("burst", box).Pin(0.5f, 1, 0, PadY, 0, 0); burst.pivot = Vector2.one * 0.5f; ring = Ui.Img("ring", burst, tone, LobbyArt.Hoop); ring.rectTransform.Pin(0.5f, 0.5f, 0, 0, 420, 420); for (int k = 0; k < sparks.Length; k++) { sparks[k] = Ui.Img("spark", burst, tone).Rounded(9); sparks[k].rectTransform.Pin(0.5f, 0.5f, 0, 0, 20, 46); } burst.Show(false);
                icon = Ui.Node("icon", box).Pin(0.5f, 1, 0, PadY, 300, 200); icon.pivot = Vector2.one * 0.5f; iconFade = icon.gameObject.AddComponent<CanvasGroup>(); padDim = Ui.Img("dim", icon, Ui.Alpha(tone, 0.6f), LobbyArt.PadLine); padDim.rectTransform.Fill(); hint = Ui.Img("a", icon, tone, LobbyArt.Dot); hint.rectTransform.Pin(0.5f, 0.5f, LobbyArt.ButtonA.x * 100, LobbyArt.ButtonA.y * 100, 30, 30); pad = Ui.Img("pad", icon, tone, LobbyArt.Pad); pad.rectTransform.Fill(); foreach (var p in new[] { pad, padDim }) { p.type = Image.Type.Simple; p.preserveAspect = true; }
                name = Ui.Label("name", box, "", 32, Color.white, TextAlignmentOptions.Center, true); name.rectTransform.At(20, 736, CardW - 40, 50); press = Ui.Label("press", box, "", 44, Color.white, TextAlignmentOptions.Center, true); press.rectTransform.Pin(0.5f, 1, 0, -720, CardW - 30, 60); press.rectTransform.pivot = Vector2.one * 0.5f;
                stamp = Ui.Node("stamp", box); stamp.anchorMin = stamp.anchorMax = new Vector2(0.5f, 1); stamp.sizeDelta = new Vector2(430, 124); var plate = Ui.Img("p", stamp, Color.white).Rounded(34); plate.rectTransform.Fill(); stampText = Ui.Label("t", stamp, Ui.L("准备好了！", "READY!"), 66, tone * 0.62f + new Color(0, 0, 0, 1), TextAlignmentOptions.Center, true); stampText.color = Ui.Alpha(tone * 0.6f, 1); stampText.rectTransform.Fill(); stampFade = stamp.gameObject.AddComponent<CanvasGroup>(); stamp.Show(false);
            }

            public void Open() { now = default; age = readyAge = leaveAge = burstAge = hopAge = 99; hopWait = -1; landed = duckDown = hopDown = true; ready = false; pour.Set(0); pop.Set(1); lift.Set(0); tilt.Set(0); padTilt.Set(0); padSquash.Set(0); duckSquash.Set(0); enter.X = 1; enter.To = 0; enter.V = 0; enterWait = i * 0.06f; duck.texture = own.ducks != null ? own.ducks.Picture(i) : null; stamp.Show(false); }
            public void Hop(float wait) { if (Taken) hopWait = wait; }
            public void Wiggle() { tilt.V += (tilt.V >= 0 ? 1 : -1) * 70; padTilt.V += (padTilt.V >= 0 ? 1 : -1) * 330; }

            public void Set(Seat s)
            {
                bool same = s.From == now.From && Equals(s.Who, now.Who); if (!same)
                {
                    if (s.From != Source.None) { age = 0; leaveAge = 99; landed = duckDown = false; if (Calm.On) { age = 1; landed = duckDown = true; } pad.sprite = s.From == Source.Keys ? LobbyArt.Keys : s.From == Source.Remote ? LobbyArt.Remote : LobbyArt.Pad; duck.texture = own.ducks != null ? own.ducks.Picture(i) : null; }
                    else { leaveAge = Calm.On ? 1 : 0; leaving = now.From; pop.V -= 3; }
                }
                if (s.Ready != ready) { ready = s.Ready; readyAge = 0; if (ready) { ink.X = 2.3f; ink.To = 1; ink.V = -10; pour.To = 1; Jump(); } else { pour.To = 0; if (s.From != Source.None) pop.V -= 1.5f; } }
                now = s; name.Set(s.From == Source.None ? "" : s.Name ?? "");
            }
            private void Jump() { if (Calm.On) return; hopAge = 0; hopDown = false; }

            public void Tick(float dt, float clock)
            {
                age += dt; readyAge += dt; leaveAge += dt; burstAge += dt; hopAge += dt; if (enterWait > 0) enterWait -= dt; else enter.Step(dt); if (hopWait >= 0 && (hopWait -= dt) < 0) { lift.V += 620; pop.V += 1.6f; Jump(); }
                if (!landed && age >= Fall) { landed = true; padSquash.V = 11; pop.V += 2.4f; lift.V -= 260; burstAge = 0; own.Landed?.Invoke(i); }
                if (!duckDown && age >= DuckFrom + DuckFor) { duckDown = true; duckSquash.V = 8; lift.V -= 90; } if (!hopDown && hopAge >= 0.34f) { hopDown = true; duckSquash.V = 7; }
                pop.Step(dt); lift.Step(dt); tilt.Step(dt); padTilt.Step(dt); padSquash.Step(dt); duckSquash.Step(dt); pour.Step(dt); ink.Step(dt); press1.Step(dt);
                bool on = Taken; hush.To = !on && (own.counting || own.Wiping) ? 1 : 0; hush.Step(dt); float awake = 1 - 0.8f * Mathf.Clamp01(hush.X), beat = Mathf.Sin(clock * 3.4f - i * 0.5f);
                box.anchoredPosition = new Vector2((i - 1.5f) * Step, -Top - CardH / 2 + lift.X - enter.X * 900 - own.Aside * (1500 + i * 60)); box.Show(own.Aside < 0.97f); box.localScale = Vector3.one * Mathf.Max(0.5f, pop.X * (on ? 1 : 0.965f)); box.localRotation = Quaternion.Euler(0, 0, tilt.X);
                float p = Mathf.Max(0, pour.X); glass.color = on ? new Color(0.05f, 0.11f, 0.13f, 0.86f) : new Color(0.03f, 0.07f, 0.085f, 0.5f * awake); fill.transform.localScale = Vector3.one * p; shade.color = new Color(1, 1, 1, on ? 0.12f : 0.04f);
                bool inked = p > 0.5f; badge.color = inked ? Color.white : on ? tone : Ui.Alpha(tone, 0.3f); num.color = inked ? Ui.Alpha(tone * 0.6f, 1) : on ? Ui.Ink : Ui.Alpha(Color.white, 0.55f); pad.color = inked ? Color.white : tone; name.color = inked ? Ui.Ink : Ui.Text;

                // 手柄：落下、压扁弹回；离开时掉出去；空位只有轮廓，轻轻上下浮
                float y = 0, a = 1; bool solid = on || leaveAge < 0.28f; if (on && age < Fall) { float t = age / Fall; y = (1 - t * t) * 560; a = Mathf.Clamp01(t * 3); } else if (!on && solid) { float t = leaveAge / 0.28f; y = -t * t * 520; a = 1 - t; } else if (!on) y = 8 + beat * 10;
                float q = Mathf.Clamp(padSquash.X, -0.5f, 0.5f); if (on && age < Fall) q = -0.22f; icon.anchoredPosition = new Vector2(0, PadY + y); icon.localScale = new Vector3(1 + q, 1 - q, 1); icon.localRotation = Quaternion.Euler(0, 0, padTilt.X); iconFade.alpha = solid ? a : Mathf.Clamp01((leaveAge - 0.28f) * 5) * 0.75f * awake; pad.enabled = solid; padDim.enabled = hint.enabled = !solid; float pulse = 0.5f + 0.5f * beat; hint.transform.localScale = Vector3.one * (0.9f + 0.45f * pulse); hint.color = Ui.Alpha(tone, 0.45f + 0.55f * pulse);
                if (!on) { press.Set(own.Vacant ?? Ui.L("按 A 加入", "Press A")); press.rectTransform.anchoredPosition = new Vector2(0, -778); press.color = Ui.Alpha(Color.white, (0.4f + 0.45f * pulse) * Mathf.Clamp01((leaveAge - 0.2f) * 5) * (awake - 0.2f)); press.transform.localScale = Vector3.one * (1 + 0.035f * beat); }
                else { bool ask = !ready && age > 0.5f; press.Set(now.From == Source.Remote ? "" : now.From == Source.Keys ? Ui.L("回车 准备", "Enter: ready") : Ui.L("A 准备", "A: ready")); press.rectTransform.anchoredPosition = new Vector2(0, -800); press.color = Ui.Alpha(tone, ask ? Mathf.Clamp01((age - 0.5f) * 5) * (0.7f + 0.3f * pulse) : 0); press.transform.localScale = Vector3.one * (0.72f + 0.02f * beat); }
                name.color = Ui.Alpha(name.color, Mathf.Clamp01((age - 0.15f) * 6));

                burst.Show(burstAge < 0.42f); if (burstAge < 0.42f) { float t = burstAge / 0.42f, o = 1 - (1 - t) * (1 - t); ring.transform.localScale = Vector3.one * (0.35f + 0.95f * o); ring.color = Ui.Alpha(tone, (1 - t) * 0.9f); for (int k = 0; k < sparks.Length; k++) { float r = k * 45 + 22; var dir = Quaternion.Euler(0, 0, r) * Vector3.up; sparks[k].rectTransform.anchoredPosition = dir * (110 + 170 * o); sparks[k].transform.localRotation = Quaternion.Euler(0, 0, r); sparks[k].transform.localScale = new Vector3(1 - t, 1 - t * 0.6f, 1); sparks[k].color = Ui.Alpha(tone, 1 - t * t); } }

                // 印章：砸下来；取消时翘起一角掉下去
                bool stamped = ready && on; float peel = readyAge / 0.24f; stamp.Show(stamped || !ready && peel < 1 && stampFade.alpha > 0 && stamp.gameObject.activeSelf);
                if (stamped) { stamp.anchoredPosition = new Vector2(0, -782); stamp.localScale = Vector3.one * Mathf.Max(0.2f, ink.X); stamp.localRotation = Quaternion.Euler(0, 0, -5); stampFade.alpha = Mathf.Clamp01(readyAge / 0.06f); if (readyAge < 0.09f && readyAge + dt >= 0.09f) { pop.V -= 2.2f; lift.V -= 200; } }
                else if (stamp.gameObject.activeSelf) { stamp.anchoredPosition = new Vector2(60 * peel, -782 - 240 * peel * peel); stamp.localRotation = Quaternion.Euler(0, 0, -5 - 34 * peel); stampFade.alpha = Mathf.Max(0.001f, 1 - peel * peel); }

                // 鸭子：从卡片下面跳上来落地；准备时跳一下；离开时掉出去
                if (own.ducks == null) return; float h = 0; bool see = on && age > DuckFrom || !on && leaveAge < 0.3f; if (on && age < DuckFrom + DuckFor) { float t = Mathf.Clamp01((age - DuckFrom) / DuckFor); h = -2.1f * (1 - t) * (1 - t) + 2.6f * t * (1 - t); } else if (!on) { float t = leaveAge / 0.3f; h = 0.5f * t - 3.2f * t * t; } else if (hopAge < 0.34f) { float t = hopAge / 0.34f; h = 4 * 0.34f * t * (1 - t); }
                bool air = on && (age < DuckFrom + DuckFor || hopAge < 0.34f); own.ducks.Pose(i, see, h, air ? -0.1f : duckSquash.X + 0.012f * Mathf.Sin(clock * 4 + i), padTilt.X * 0.5f); bool ghost = !see && !on && !own.Wiping && own.ducks.Has(i); if (ghost) own.ducks.Pose(i, true, 0, 0.01f * beat, 0);   // 空位站一只淡淡的影子
                duck.color = ghost ? Ui.Alpha(tone, 0.13f * awake * Mathf.Clamp01((leaveAge - 0.3f) * 3)) : Color.white; duck.enabled = (see || ghost) && own.ducks.Has(i); if (duck.enabled) duck.texture = own.ducks.Picture(i); shadow.color = new Color(0, 0, 0, duck.enabled ? Mathf.Clamp01(0.42f - Mathf.Abs(h) * 0.35f) : 0); shadow.transform.localScale = Vector3.one * Mathf.Clamp(1 - Mathf.Abs(h) * 0.5f, 0.3f, 1);
            }
        }
    }

    /// <summary>匹配界面用的图形，都是自己用公式画的。</summary>
    internal static class LobbyArt
    {
        public static readonly Vector2 ButtonA = new Vector2(0.72f, 0.02f); private static Sprite dot, hoop, pad, line, keys, remote;
        public static Sprite Dot => dot != null ? dot : dot = Ui.Make(512, 512, (x, y) => 255.5f - Dist(x - 255.5f, y - 255.5f));
        public static Sprite Hoop => hoop != null ? hoop : hoop = Ui.Make(256, 256, (x, y) => 9f - Mathf.Abs(Dist(x - 127.5f, y - 127.5f) - 116f));
        private static float Dist(float x, float y) => Mathf.Sqrt(x * x + y * y);
        private static float Box(float x, float y, float hx, float hy, float r) { float a = Mathf.Max(Mathf.Abs(x) - hx + r, 0), b = Mathf.Max(Mathf.Abs(y) - hy + r, 0); return Dist(a, b) - r + Mathf.Min(Mathf.Max(Mathf.Abs(x) - hx + r, Mathf.Abs(y) - hy + r), 0); }
        private static float Rod(float x, float y, float ax, float ay, float bx, float by, float r) { float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)); return Dist(x - ax - dx * t, y - ay - dy * t) - r; }
        private static float Blend(float a, float b, float k) { float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k); return Mathf.Lerp(b, a, h) - k * h * (1 - h); }
        /// <summary>手柄外形，单位是高度的一半，负数在里面。</summary>
        private static float Shell(float x, float y) { float m = Mathf.Abs(x); return Blend(Box(x, y - 0.2f, 1.04f, 0.5f, 0.42f), Rod(m, y, 0.88f, 0.1f, 1.08f, -0.52f, 0.32f), 0.2f); }
        private static float Holes(float x, float y)
        {
            float d = Mathf.Abs(Dist(x + 0.72f, y - 0.24f) - 0.17f) - 0.035f; d = Mathf.Min(d, Mathf.Min(Box(x + 0.36f, y + 0.12f, 0.17f, 0.055f, 0.03f), Box(x + 0.36f, y + 0.12f, 0.055f, 0.17f, 0.03f))); d = Mathf.Min(d, Mathf.Abs(Dist(x - 0.36f, y + 0.12f) - 0.15f) - 0.035f);
            foreach (var o in new[] { new Vector2(0, -0.2f), new Vector2(0, 0.2f), new Vector2(0.2f, 0), new Vector2(-0.2f, 0) }) d = Mathf.Min(d, Dist(x - 0.72f - o.x, y - 0.22f - o.y) - 0.078f); return Mathf.Min(d, Mathf.Min(Box(x + 0.13f, y - 0.32f, 0.06f, 0.028f, 0.02f), Box(x - 0.13f, y - 0.32f, 0.06f, 0.028f, 0.02f)));
        }
        private const int W = 384, H = 256; private static Sprite Draw(Func<float, float, float> f) => Ui.Make(W, H, (x, y) => 0.5f - f((x - (W - 1) / 2f) / (H / 2f), (y - (H - 1) / 2f) / (H / 2f)) * (H / 2f));
        public static Sprite Pad => pad != null ? pad : pad = Draw((x, y) => Mathf.Max(Shell(x, y), -Holes(x, y)));
        public static Sprite PadLine => line != null ? line : line = Draw((x, y) => Mathf.Min(Mathf.Abs(Shell(x, y) + 0.03f) - 0.03f, Holes(x, y)));
        public static Sprite Keys => keys != null ? keys : keys = Draw((x, y) =>
        {
            float d = Box(x, y, 1.3f, 0.62f, 0.2f), k = 9; for (int r = 0; r < 2; r++) for (int c = 0; c < 6; c++) k = Mathf.Min(k, Box(x + 1.0f - c * 0.4f, y - 0.32f + r * 0.32f, 0.13f, 0.1f, 0.04f)); k = Mathf.Min(k, Box(x, y + 0.34f, 0.66f, 0.09f, 0.04f)); return Mathf.Max(d, -Mathf.Min(k, Mathf.Min(Box(x + 1f, y + 0.34f, 0.13f, 0.09f, 0.04f), Box(x - 1f, y + 0.34f, 0.13f, 0.09f, 0.04f))));
        });
        /// <summary>远处的玩家：一个点和三道电波。</summary>
        public static Sprite Remote => remote != null ? remote : remote = Draw((x, y) => { float v = y + 0.62f, d = Dist(x, v) - 0.16f, a = Mathf.Abs(x) - v * 0.95f; for (int i = 1; i < 4; i++) d = Mathf.Min(d, Mathf.Max(Mathf.Abs(Dist(x, v) - i * 0.42f) - 0.085f, a * 0.72f)); return d; });
    }
}
