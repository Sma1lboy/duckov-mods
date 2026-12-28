using System.Linq;
using Contracts.Core;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Contracts
{
    /// <summary>三张单子，挑一张。是游戏的一个 View：打开时停住角色、Esc 关闭；局里时间不停，所以只有一屏、点一下就接。</summary>
    public sealed class Board3 : View
    {
        internal static Board3 Instance; private CanvasGroup group; private RectTransform page; private Page cards; private TextMeshProUGUI stats; private int count;
        internal static Board3 Make()
        {
            Skin.Borrow(); var by = new View[] { Duckov.Economy.UI.StockShopView.Instance, LootView.Instance }.FirstOrDefault(v => v != null && v.transform.parent != null && v.transform.parent.gameObject.activeInHierarchy); if (by == null) { Log.Warn("没有能挂接单页的界面"); return null; } var go = new GameObject("Contracts_Board", typeof(RectTransform)); go.SetActive(false); go.layer = by.gameObject.layer; var r = (RectTransform)go.transform; r.SetParent(by.transform.parent, false); r.Fill(); r.SetAsLastSibling(); var b = go.AddComponent<Board3>(); Instance = b; go.SetActive(true); return b;
        }
        protected override void Awake() { group = gameObject.AddComponent<CanvasGroup>(); page = Ui.Node("page", transform).Fill(); page.gameObject.SetActive(false); base.Awake(); }
        protected override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }
        /// <summary>谁按的就开在谁的画面里。</summary>
        internal static void Toggle(Seat by = null) { if (Instance == null) return; if (Instance.open) { if (by == null || by == Instance.user || !People.Seats.Contains(Instance.user)) Instance.Close(); return; } if (ActiveView != null || Raid.Me == null || Raid.Me.Offers.Count == 0) return; Instance.user = by ?? People.Seats.FirstOrDefault(); var scope = by != null && by.player != null ? Peek.Type("LocalCoop.Scope")?.GetMethod("As", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.Invoke(null, new[] { by.player }) as System.IDisposable : null; try { Instance.Open(); } finally { scope?.Dispose(); } }
        private Seat user; internal static bool Mine(Seat s) => Instance != null && Instance.open && Instance.user == s;
        protected override void OnOpen() { base.OnOpen(); Build(); group.blocksRaycasts = true; group.alpha = 1; page.gameObject.SetActive(true); cards.Turn(true); }
        protected override void OnClose() { base.OnClose(); group.blocksRaycasts = false; if (cards != null) cards.Turn(false); group.alpha = 0; page.gameObject.SetActive(false); }
        private readonly System.Collections.Generic.List<Image> glows = new System.Collections.Generic.List<Image>(); private int focus = -1;
        private void Update() { if (!open) return; Pad(); if (!open || Keyboard.current == null || user != null && user.Pads) return; for (int i = 0; i < count; i++) if (Keyboard.current[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) { Pick(i); return; } }
        /// <summary>手柄：十字键左右选，A 接下，B 关上。没动过十字键时，A 留给分屏的光标去点。</summary>
        private void Pad() { var g = user?.Pad ?? (People.Seats.Count == 1 ? Gamepad.current : null); if (g == null) return; if (g.buttonEast.wasPressedThisFrame) { Close(); return; } int d = g.dpad.left.wasPressedThisFrame ? -1 : g.dpad.right.wasPressedThisFrame ? 1 : 0; if (d != 0 && count > 0) { focus = focus < 0 ? d > 0 ? 0 : count - 1 : (focus + d + count) % count; for (int i = 0; i < glows.Count; i++) glows[i].color = new Color(1, 1, 1, i == focus ? 0.14f : 0); } if (focus >= 0 && g.buttonSouth.wasPressedThisFrame) Pick(focus); }
        private void Pick(int i) { var r = Raid.Me; if (r == null || i >= r.Offers.Count) return; if (r.Run.job == null) r.Take(r.Offers[i]); Close(); }

        private void Build()
        {
            glows.Clear(); focus = -1; foreach (Transform c in page) Destroy(c.gameObject); var raid = Raid.Me; var list = raid.Offers; count = raid.Run.job == null ? list.Count : 0; cards = new Page(0.05f); const float W = 400, H = 470, Gap = 26; float all = list.Count * W + (list.Count - 1) * Gap; var room = ((RectTransform)transform).rect.size; float s = Mathf.Min(room.x * 0.94f / all, room.y * 0.8f / (H + 110), People.Seats.Count > 1 ? 2.4f : 1);
            var veil = Ui.Img("veil", page, new Color(0.01f, 0.03f, 0.04f, 0.38f)); veil.raycastTarget = true; veil.rectTransform.Fill(-40, -40, -40, -40); var box = Ui.Node("box", page); box.anchorMin = box.anchorMax = box.pivot = Vector2.one * 0.5f; box.sizeDelta = new Vector2(all, H + 110); box.localScale = Vector3.one * s;
            var head = Skin.Word("head", box, 44, Color.white, TextAlignmentOptions.Left, true); head.text = raid.Run.job == null ? Text.L("接一张悬赏", "Pick a bounty") : Text.L("这局的悬赏", "This raid's bounty"); head.rectTransform.At(6, 0, 600, 60); cards.Add(head, -50, 0); stats = Skin.Word("stats", box, 21, Ui.Dim, TextAlignmentOptions.Right); stats.text = Stats.Done > 0 ? Text.L($"做成 {Stats.Done} 单，连成 {Stats.Streak}，共领 ¥{Stats.Earned:N0}", $"{Stats.Done} done, streak {Stats.Streak}, ¥{Stats.Earned:N0} earned") : Text.L("活着撤离才给钱，一局一张", "Paid only if you get out. One per raid"); stats.rectTransform.At(all - 620, 18, 612, 34); cards.Add(stats, 50, 0);
            for (int i = 0; i < list.Count; i++) { var c = Card(box, list[i], i, W, H); c.At(i * (W + Gap), 84, W, H); cards.Add(c, 0, -120, 0.94f); }
        }
        private RectTransform Card(Transform parent, Job j, int n, float w, float h)
        {
            var run = Raid.Me.Run; bool mine = run.job == j, shut = run.job != null && !mine; var g = Ui.Glass("card", parent, 0.66f, 26); g.raycastTarget = true; var glow = Ui.Img("glow", g.transform, new Color(1, 1, 1, 0), Ui.Round(26)); glow.type = Image.Type.Sliced; glow.rectTransform.Fill(); glows.Add(glow); var t = g.transform;
            var tint = Ui.Img("tint", t, Ui.Alpha(Hud.Gold, 0.1f), Ui.Radial); tint.rectTransform.At(-20, -40, 260, 260); var icon = Ui.Img("icon", t, Hud.Gold, Icons.Of(j.kind == Kind.Fetch ? "fetch" : j.kind == Kind.Hunt ? "hunt" : "leave")); icon.preserveAspect = true; icon.rectTransform.At(30, 30, 72, 72);
            var risk = Skin.Word("risk", t, 20, j.grade == 3 ? Hud.Bad : j.grade == 2 ? Hud.Gold : Ui.Green, TextAlignmentOptions.Right, true); risk.text = j.grade == 1 ? Text.L("稳妥", "Safe") : j.grade == 2 ? Text.L("有风险", "Risky") : Text.L("很危险", "Dangerous"); risk.rectTransform.At(w - 170, 30, 142, 28); var far = Skin.Word("far", t, 20, Ui.Dim, TextAlignmentOptions.Right); float m = j.at != null ? j.at.far : j.who.far; far.text = Text.L($"{m:0} 米", $"{m:0} m"); far.rectTransform.At(w - 170, 60, 142, 28);
            var title = Skin.Word("title", t, 32, Color.white, TextAlignmentOptions.TopLeft, true); title.enableWordWrapping = true; title.text = j.Title(Text.Zh); title.margin = Vector4.zero; title.enableAutoSizing = true; title.fontSizeMin = 24; title.fontSizeMax = 32; title.rectTransform.At(30, 124, w - 56, 84); var brief = Skin.Word("brief", t, 21, Ui.Text, TextAlignmentOptions.TopLeft); brief.enableWordWrapping = true; brief.margin = Vector4.zero; brief.lineSpacing = 6; brief.text = j.Brief(Text.Zh); brief.rectTransform.At(30, 214, w - 58, 118);
            var pay = Skin.Word("pay", t, 40, Hud.Gold, TextAlignmentOptions.Left, true); pay.rectTransform.At(30, h - 128, 210, 48); var roll = new Motion.Roll(pay, "¥"); roll.Set(0); roll.To(j.pay, 0.6f);
            float x = w - 28; foreach (var good in Enumerable.Reverse(j.goods)) { x -= 58; var cell = Ui.Img("good", t, new Color(0, 0, 0, 0.28f), Ui.Round(12)); cell.type = Image.Type.Sliced; cell.rectTransform.At(x, h - 132, 54, 54); var p = ItemAssetsCollection.GetPrefab(good.id); if (p != null) { var pic = Ui.Img("pic", cell.transform, Color.white, p.Icon); pic.preserveAspect = true; pic.rectTransform.Fill(5, 5, 5, 5); } }
            var cap = Ui.Img("take", t, mine ? Ui.Alpha(Ui.Green, 0.2f) : shut ? new Color(1, 1, 1, 0.05f) : Ui.Green, Ui.Round(14)); cap.type = Image.Type.Sliced; cap.rectTransform.At(24, h - 66, w - 48, 46); var say = Skin.Word("say", cap.transform, 23, mine ? Ui.Green : shut ? Ui.Dim : new Color(0.02f, 0.09f, 0.07f), TextAlignmentOptions.Center, true); say.rectTransform.Fill(); say.text = mine ? Text.L("进行中", "Taken") : shut ? Text.L("这局不接了", "Not this raid") : Text.L($"接下　{n + 1}", $"Take it  {n + 1}");
            if (run.job == null) { var b = g.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => Pick(n)); Press.On(b, glow); } else if (shut) g.gameObject.AddComponent<CanvasGroup>().alpha = 0.55f; return g.rectTransform;
        }
    }

    /// <summary>撤离或阵亡时的结账条：盖在结算页上，过一会儿自己走。跨场景，所以单独一层。</summary>
    internal sealed class Receipt : MonoBehaviour
    {
        private Body body; private float until; private static Receipt me;
        /// <summary>j 空着是没有悬赏、只有事件的额外报酬。</summary>
        public static void Show(Job j, bool ok, long bonus = 0, string why = null)
        {
            Skin.Borrow(); if (me != null) Destroy(me.gameObject); var c = Skin.Canvas("Contracts_Receipt", 900); DontDestroyOnLoad(c.gameObject); me = c.gameObject.AddComponent<Receipt>(); me.until = Time.unscaledTime + 30; var g = Ui.Glass("card", c.transform, 0.7f, 24); var r = g.rectTransform; r.anchorMin = r.anchorMax = r.pivot = Vector2.zero; r.anchoredPosition = new Vector2(48, 40); r.sizeDelta = new Vector2(600, 96); var t = g.transform; long pay = (ok ? j.pay : 0) + bonus; ok = ok || bonus > 0; var icon = Ui.Img("icon", t, ok ? Hud.Gold : Ui.Dim, Icons.Of(j == null ? "leave" : j.kind == Kind.Fetch ? "fetch" : j.kind == Kind.Hunt ? "hunt" : "leave")); icon.preserveAspect = true; icon.rectTransform.At(24, 20, 56, 56);
            var a = Skin.Word("a", t, 20, Ui.Dim); a.text = j == null ? Text.L("额外报酬", "Bonus") : (pay > bonus ? Text.L("悬赏完成", "Bounty complete") : Text.L("悬赏没做成", "Bounty failed")) + (bonus > 0 ? " · " + why : ""); a.rectTransform.At(98, 14, 260, 28); var b = Skin.Word("b", t, 28, Color.white, TextAlignmentOptions.Left, true); b.text = j != null ? j.Title(Text.Zh) : why; float wide = Mathf.Max(264, Mathf.Ceil(b.GetPreferredValues(b.text, 2000, 40).x) + 6); b.rectTransform.At(98, 42, wide, 38); r.sizeDelta = new Vector2(wide + 336, 96); // 英文标题长，条子跟着变宽，不截断
            var p = Skin.Word("p", t, 42, ok ? Hud.Gold : Ui.Dim, TextAlignmentOptions.Right, true); p.rectTransform.At(108 + wide, 22, 204, 52); if (ok) { var roll = new Motion.Roll(p, "+¥"); roll.Set(0); me.go = () => roll.To(pay, 0.9f); } else p.text = "¥0";
            me.body = Body.Of(g).From(-120, 0, 0.96f); me.body.Shut(); me.ok = ok; me.at = Time.unscaledTime + 6;
        }
        private System.Action go; private bool ok, rung; private float at;
        /* 等结算页打开、黑屏退掉再出来；六秒还没等到就直接出 */ private bool seen; private void Update() { if (!seen && ClosureView.Instance != null && ClosureView.Instance.open) { seen = true; at = Time.unscaledTime + 1.2f; } if (!rung && Time.unscaledTime > at) { rung = true; until = Time.unscaledTime + 8; body.Show(); go?.Invoke(); Sfx.Play(ok ? "paid" : "lost", 0.8f); } if (Time.unscaledTime > until) { until = 1e9f; body.Hide(); Destroy(gameObject, 1); } }
    }
}
