using System.Linq;
using Motion;
using NetCoop.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using D = LocalCoop.Ui;

namespace NetCoop
{
    /// <summary>关卡里的联机信息：队友名单和血量、头顶名字、出击确认、倒地和扶起、撤离人数。</summary>
    [DefaultExecutionOrder(20000)]
    internal sealed class Hud : MonoBehaviour
    {
        /// <summary>左上角的一个队友。倒地时整块变大变红。</summary>
        private sealed class Row
        {
            public RectTransform Root, Tag; public Image Bg, Badge, Back, Hp, Shield, TagHp; public TextMeshProUGUI Num, Name, Note, Armor, Cry, TagName, Arrow; public CanvasGroup TagFade; public Mate Who;
            public Spring In = new Spring(0, Feel.Pop), Y = new Spring(0, Feel.Pop), Big = new Spring(0, Feel.Pop); public float Life = 1;
        }
        private Canvas canvas; private readonly Row[] rows = new Row[Proto.MaxPlayers]; private RectTransform ask, mid; private TextMeshProUGUI askText, midText, midNote; private Image midFill;
        private const float Wide = 380, Tall = 92, BigWide = 452, BigTall = 136; private static Sprite shield;
        private static Sprite Shield => shield != null ? shield : shield = D.Make(64, 64, (x, y) => { float X = Mathf.Abs(x - 31.5f), Y = y - 31.5f, w = Y > 0 ? 24 : 24 * Mathf.Sqrt(Mathf.Clamp01(1 - Y * Y / 900f)); return Mathf.Min(w - X, 27 - Y); });
        private void OnDestroy() { if (canvas != null) Destroy(canvas.gameObject); }

        private void Build()
        {
            canvas = Ui.Canvas("Hud", 60); DontDestroyOnLoad(canvas.gameObject); var root = canvas.transform;
            for (int i = 0; i < rows.Length; i++)
            {
                var w = rows[i] = new Row(); w.Bg = D.Rounded(D.Img("mate", root, Color.clear), 22); w.Root = w.Bg.rectTransform.At(28, 470, Wide, Tall);
                w.Badge = D.Rounded(D.Img("badge", w.Root, Ui.PlayerColor[i]), 14); w.Badge.rectTransform.At(12, 12, 54, 40); w.Num = D.Label("p", w.Badge.transform, "P" + (i + 1), 25, Ui.Ink, TextAlignmentOptions.Center, true); w.Num.rectTransform.Fill();
                w.Name = D.Label("n", w.Root, "", 26, Color.white, TextAlignmentOptions.Left, true); w.Name.rectTransform.At(78, 12, 190, 40); w.Name.Fit(15); w.Note = D.Label("s", w.Root, "", 24, Ui.Text, TextAlignmentOptions.Right, true); w.Note.rectTransform.Pin(1, 1, -16, -12, 130, 40);
                w.Cry = D.Label("cry", w.Root, "", 30, Color.white, TextAlignmentOptions.Left, true); w.Cry.rectTransform.At(16, 56, 400, 42); w.Back = D.Rounded(D.Img("hb", w.Root, new Color(0, 0, 0, 0.35f)), 6); w.Back.rectTransform.Pin(0, 0, 16, 14, 100, 14); w.Hp = D.Rounded(D.Img("hp", w.Root, Color.white), 6); w.Hp.rectTransform.Pin(0, 0, 16, 14, 100, 14);
                w.Shield = D.Img("shield", w.Root, Ui.Text, Shield); w.Shield.rectTransform.Pin(1, 0, -62, 9, 22, 24); w.Armor = D.Label("ar", w.Root, "", 22, Ui.Text, TextAlignmentOptions.Left, true); w.Armor.rectTransform.Pin(1, 0, -8, 6, 48, 30);
                w.Tag = Ui.Node("tag", root); w.Tag.sizeDelta = new Vector2(220, 40); w.TagFade = w.Tag.gameObject.AddComponent<CanvasGroup>(); w.TagName = Ui.Label("n", w.Tag, "", 24, Ui.PlayerColor[i], TextAlignmentOptions.Center, true); w.TagName.rectTransform.At(0, 0, 220, 28); w.TagHp = Ui.Img("hp", w.Tag, Ui.PlayerColor[i]); w.TagHp.rectTransform.At(65, 30, 90, 5); w.Arrow = Ui.Label("a", w.Tag, "▲", 26, Ui.PlayerColor[i], TextAlignmentOptions.Center, true); w.Arrow.rectTransform.Pin(0.5f, 0.5f, 0, 0, 40, 40);
            }
            ask = D.Rounded(D.Img("ask", root, new Color(0.035f, 0.085f, 0.1f, 0.94f)), 30).rectTransform.Pin(0.5f, 1, 0, -150, 1100, 112); askText = Ui.Label("t", ask, "", 32, Color.white, TextAlignmentOptions.Center, true); askText.rectTransform.Fill(20, 0, 20, 0); askText.enableWordWrapping = true;
            mid = Ui.Node("mid", root).Pin(0.5f, 0, 0, 330, 900, 110); midText = Ui.Label("t", mid, "", 40, Color.white, TextAlignmentOptions.Center, true); midText.rectTransform.At(0, 0, 900, 50); midNote = Ui.Label("n", mid, "", 26, Ui.Dim, TextAlignmentOptions.Center); midNote.rectTransform.At(0, 52, 900, 34); D.Rounded(D.Img("bb", mid, new Color(0, 0, 0, 0.45f)), 7).rectTransform.At(250, 92, 400, 16); midFill = D.Rounded(D.Img("bf", mid, Ui.Green), 7); midFill.rectTransform.At(250, 92, 400, 16);
        }

        private void LateUpdate()
        {
            bool on = (Net.Active && Net.Me != null || Return.Can) && LevelManager.Instance != null && LevelManager.AfterInit && !SceneLoader.IsSceneLoading; if (!on) { if (canvas != null && canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false); return; } if (canvas == null) Build(); if (!canvas.gameObject.activeSelf) canvas.gameObject.SetActive(true); bool busy = Duckov.UI.View.ActiveView != null || GameManager.Paused; Keys(busy); Asking(); Middle(busy);
            float y = 470, dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f); for (int i = 0; i < rows.Length; i++)
            {
                var m = Net.Get(i); var w = rows[i]; bool show = m != null && !m.Me && !busy; w.Root.Show(show); if (!show) { w.In.Set(0); w.Who = null; } else { Line(w, m, y, dt); y += Mathf.Lerp(Tall, BigTall, w.Big.To) + 10; }
                bool tag = show && m.Body?.Duck != null && Camera.main != null; w.Tag.Show(tag); if (tag) Tag(w, m);
            }
        }
        private static string Far(Mate m) => m.Body?.Duck != null && LocalCoop.Scope.RealMain != null ? Mathf.RoundToInt((m.Body.Duck.transform.position - LocalCoop.Scope.RealMain.transform.position).magnitude) + " m" : "";
        private static bool Fallen(Mate m) => Net.Stage == Stage.Raid && World.IsDown(m);
        private static void Line(Row w, Mate m, float y, float dt)
        {
            bool down = Fallen(m) && !m.Away; if (w.Who != m) { w.Who = m; w.Y.Set(y); w.Big.Set(0); w.In.Set(0); w.Life = m.Hp; } w.In.To = 1; w.Y.To = y; w.Big.To = down ? 1 : 0; w.In.Step(dt); w.Y.Step(dt); w.Big.Step(dt); w.Life = Mathf.MoveTowards(w.Life, Mathf.Clamp01(m.Hp), dt * 2);
            float b = Mathf.Clamp(w.Big.X, 0, 1.15f), wide = Mathf.LerpUnclamped(Wide, BigWide, b), beat = down && !Calm.On ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6) : 0.5f; w.Root.anchoredPosition = new Vector2(28 - 460 * (1 - w.In.X), -w.Y.X); w.Root.sizeDelta = new Vector2(wide, Mathf.LerpUnclamped(Tall, BigTall, b));
            var tone = Ui.PlayerColor[m.Index]; w.Bg.color = down ? Color.Lerp(new Color(0.62f, 0.1f, 0.08f, 0.94f), new Color(0.86f, 0.2f, 0.15f, 0.96f), beat) : new Color(0.03f + tone.r * 0.13f, 0.05f + tone.g * 0.13f, 0.06f + tone.b * 0.13f, m.Away ? 0.5f : 0.86f); w.Badge.color = m.Away ? Ui.Dim : tone; w.Name.Set(m.Name); w.Name.color = m.Away ? Ui.Dim : Color.white;
            string far = m.Away ? Ui.L("掉线", "Offline") : m.Stage == Stage.Room ? Ui.L("未进基地", "In menu") : !m.Loaded ? Ui.L("载入中", "Loading") : m.Place != Net.Me.Place ? Ui.L("在别处", "Elsewhere") : Far(m); w.Note.Set(far); w.Note.color = down ? Color.white : Ui.Text;
            bool help = World.Progress.TryGetValue(m.Index, out var p) && Net.Time - p.at < 0.6; w.Cry.Show(down); if (down) w.Cry.Set(help ? Ui.L("正在扶起……", "Getting up...") : Ui.L("倒下了，快去扶！", "Down! Go help!"));
            float armor = m.Body?.Duck != null ? Mathf.Max(m.Body.Duck.Health.BodyArmor, m.Body.Duck.Health.HeadArmor) : 0; bool guard = !down && armor > 0.05f; w.Shield.Show(guard); w.Armor.Show(guard); if (guard) w.Armor.Set(armor.ToString("0.#")); float full = wide - 32 - (guard ? 60 : 0), part = down ? help ? p.part : 0 : w.Life; bool any = part > 0.005f; w.Back.rectTransform.sizeDelta = new Vector2(full, 14); w.Hp.Show(any); w.Hp.rectTransform.sizeDelta = new Vector2(Mathf.Max(14, full * Mathf.Clamp01(part)), 14); w.Hp.color = down ? Color.white : part < 0.3f ? Ui.Red : tone;
        }
        private void Tag(Row w, Mate m)
        {
            var cam = Camera.main; var s = cam.WorldToScreenPoint(m.Body.Duck.transform.position + Vector3.up * (Fallen(m) ? 3f : 2.15f)); bool front = s.z > 0; if (!front) { s.x = Screen.width - s.x; s.y = Screen.height - s.y; } float e = 60; bool inside = front && s.x > 0 && s.x < Screen.width && s.y > 0 && s.y < Screen.height; var c = new Vector2(Mathf.Clamp(s.x, e, Screen.width - e), Mathf.Clamp(s.y, e, Screen.height - e));
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, c, null, out var l); w.Tag.anchorMin = w.Tag.anchorMax = w.Tag.pivot = new Vector2(0.5f, 0.5f); w.Tag.anchoredPosition = l; bool down = Fallen(m); var tone = down ? Ui.Red : Ui.PlayerColor[m.Index]; w.TagName.Set(down ? Ui.L("快来扶 ", "Help ") + m.Name : m.Name); w.TagName.color = w.Arrow.color = tone; w.Tag.localScale = Vector3.one * (down ? 1.35f + (Calm.On ? 0 : 0.06f * Mathf.Sin(Time.unscaledTime * 6)) : 1); w.TagName.Show(inside); w.TagHp.Show(inside && !down); w.TagHp.rectTransform.sizeDelta = new Vector2(90 * Mathf.Clamp01(m.Hp), 5); w.Arrow.Show(!inside);
            if (!inside) { var d = new Vector2(s.x - Screen.width * 0.5f, s.y - Screen.height * 0.5f); w.Arrow.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90); } w.TagFade.alpha = 0.92f;
        }
        private static void Keys(bool busy)
        { var k = Keyboard.current; bool yes = k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame), no = k != null && k.backspaceKey.wasPressedThisFrame; foreach (var g in Gamepad.all) { yes |= g.startButton.wasPressedThisFrame; no |= g.selectButton.wasPressedThisFrame; } if (Return.Can) { if (yes && !busy) Return.Go(); else if (no && !busy) Return.Forget(); return; } if (Travel.Asking == null) { if (Net.Pending.Count > 0 && !busy && (yes || no)) Net.Answer(yes); return; } if (Net.IsHost) { if (no) Travel.Cancel(); } else if (yes) Travel.Vote(); }
        private static string Two(string a, string b) => a + "\n<size=24><color=#8FA1A4>" + b + "</color></size>";
        private void Asking()
        { string plain = Return.Can ? Two(Ui.L("和房主断开了，东西都在。", "Lost the host. Your items are safe."), Ui.L("回车重新连接，退格放弃", "Enter to reconnect, Backspace to give up")) : Travel.Asking == null && Net.Pending.Count > 0 ? Two(Net.Pending[0].Name + "（" + Net.Pending[0].Where + "）" + Ui.L("想加入", " wants to join"), Ui.L("回车同意，退格拒绝", "Enter to accept, Backspace to decline")) : null; if (plain != null) { ask.Show(true); askText.Set(plain); return; }
            bool show = Travel.Asking != null; ask.Show(show); if (!show) return; askText.Set(Net.IsHost ? Ui.L("出发去「", "Going to \"") + Travel.Asking + Ui.L("」，等待：", "\". Waiting for: ") + Travel.Waiting + "\n<size=24><color=#8FA1A4>" + Ui.L("退格键取消", "Backspace to cancel") + "</color></size>" : Ui.L("房主要去「", "The host is going to \"") + Travel.Asking + Ui.L("」", "\"") + "\n<size=24>" + (Travel.Voted ? "<color=#1FE08F>" + Ui.L("已准备，等其他人", "Ready. Waiting for the others") + "</color>" : Ui.L("按回车准备出发", "Press Enter when ready")) + "</size>"); }
        private void Middle(bool busy)
        {
            string t = "", n = ""; float f = -1; var c = Ui.Text; if (World.On && !busy)
            {
                bool live(int i) => World.Progress.TryGetValue(i, out var p) && Net.Time - p.at < 0.6; if (World.MeDown) { t = Ui.L("你倒下了", "You are down"); c = Ui.Red; if (live(Net.Me.Index)) { var p = World.Progress[Net.Me.Index]; f = p.part; n = (Net.Get(p.by)?.Name ?? "?") + Ui.L(" 正在扶你", " is helping you"); } else n = Ui.L("等队友来扶", "Wait for a teammate"); }
                else { var m = World.Reachable(); if (m != null) { t = Ui.L("按住互动键扶起 ", "Hold interact to help ") + m.Name; if (live(m.Index)) f = World.Progress[m.Index].part; } else if (World.ZoneNow != null && !World.ZoneRunning) { int alive = Net.Mates.Count(x => !x.Away && x.Loaded && !World.IsDown(x)); t = Ui.L("撤离区 ", "Extraction ") + World.ZoneIn.Count + " / " + alive; n = Ui.L("等所有站着的人到齐", "Everyone still standing must be here"); c = Ui.Amber; } }
            }
            mid.Show(t != ""); if (t == "") return; midText.Set(t); midText.color = c; midNote.Set(n); midFill.transform.parent.GetChild(2).gameObject.SetActive(f >= 0); midFill.Show(f >= 0); midFill.rectTransform.sizeDelta = new Vector2(Mathf.Max(16, 400 * Mathf.Clamp01(f)), 16);
        }
    }
}
