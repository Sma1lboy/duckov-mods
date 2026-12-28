using System;
using Duckov.UI;
using Duckov.UI.Animations;
using Motion;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>局内的身体感觉：挨打的方向、护甲挡下的那一声、血少时的心跳和暗角。只在有事时动，不挡视线，不挡操作。</summary>
    internal class RaidFx : MonoBehaviour
    {
        private const int Max = 4; private const float Life = 1.35f, Low = 0.3f;
        private sealed class Arc { public RectTransform R; public Image I; public Vector3 From; public float At = -9, Power; public Color C; public Spring Out = new Spring(0, Feel.Quick); }
        private readonly Arc[] arcs = new Arc[Max]; private RectTransform ring; private Image dark; private FadeGroup hud; private float beatAt, beat = -9, lowSince; private bool low;
        private static readonly Color Blood = new Color(1f, 0.25f, 0.2f), Steel = new Color(0.72f, 0.9f, 1f);
        /// <summary>给测试看：正亮着的方向，屏幕上的角度，正上方是 0，顺时针。</summary>
        public float Heading { get; private set; } = -1; public bool Beating => low;

        private void Awake()
        {
            hud = GetComponent<FadeGroup>(); dark = Ui.Img("low", transform, Color.clear, Ui.Vignette); dark.type = Image.Type.Simple; dark.rectTransform.Fill(-4, -4, -4, -4); dark.transform.SetAsFirstSibling(); dark.enabled = false;
            ring = Ui.Node("hurt", transform); ring.anchorMin = ring.anchorMax = ring.pivot = Vector2.one * 0.5f; ring.sizeDelta = Vector2.zero; ring.SetSiblingIndex(1);
            for (int i = 0; i < Max; i++) { var a = arcs[i] = new Arc { R = Ui.Node("arc", ring) }; a.R.anchorMin = a.R.anchorMax = a.R.pivot = Vector2.one * 0.5f; a.R.sizeDelta = Vector2.one * 640; a.I = a.R.gameObject.AddComponent<Image>(); a.I.sprite = Ui.Arc; a.I.raycastTarget = false; a.I.enabled = false; }
        }
        private void OnEnable() => Health.OnHurt += Hurt;
        private void OnDisable() => Health.OnHurt -= Hurt;

        /// <summary>方向记的是挨打那一刻，之后对方怎么走不会透露。</summary>
        private void Hurt(Health h, DamageInfo d)
        {
            try
            {
                if (h == null || !h.IsMainCharacterHealth || d.isFromBuffOrEffect || hud != null && !hud.IsShown) return; var me = CharacterMainControl.Main; if (me == null || d.fromCharacter == me && !d.isExplosion) return;
                Vector3 from = d.fromCharacter != null && d.fromCharacter != me ? d.fromCharacter.transform.position : d.damagePoint - d.damageNormal; if ((from - me.transform.position).sqrMagnitude < 0.04f) return;
                bool stopped = d.finalDamage < 1.5f; Arc a = arcs[0]; foreach (var x in arcs) { if (Time.unscaledTime - x.At < Life && (x.From - from).sqrMagnitude < 9) { a = x; break; } if (x.At < a.At) a = x; }
                bool again = Time.unscaledTime - a.At < Life; a.From = from; a.At = Time.unscaledTime; a.C = stopped ? Steel : Blood; a.Power = Mathf.Clamp01((stopped ? 0.55f : 0.7f) + d.finalDamage / Mathf.Max(20, h.MaxHealth) * 1.5f); a.Out.X = again ? 0.5f : 1; a.Out.V = 0; a.Out.To = 0; a.I.enabled = true;
                if (stopped) UiSound.Play("graze", UnityEngine.Random.Range(0.94f, 1.06f), 0.8f, 0.07f);
            }
            catch (Exception e) { Debug.LogError("[TacticalLootUI] 受伤方向 " + e); enabled = false; }
        }

        private void LateUpdate()
        {
            var me = CharacterMainControl.Main; var cam = LevelManager.Instance != null && LevelManager.Instance.GameCamera != null ? LevelManager.Instance.GameCamera.renderCamera : null; if (me == null || cam == null || me.Health == null) return; Beat(me.Health);
            bool any = false; foreach (var a in arcs) if (a.I.enabled) any = true; if (!any) { Heading = -1; return; }
            Vector3 at = me.transform.position + Vector3.up * 0.6f; Vector2 mine = cam.WorldToScreenPoint(at); var canvas = ring.GetComponentInParent<Canvas>(); canvas = canvas != null ? canvas.rootCanvas : null; var eye = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, mine, eye, out var p)) ring.localPosition = p;
            foreach (var a in arcs)
            {
                if (!a.I.enabled) continue; float t = (Time.unscaledTime - a.At) / Life; if (t >= 1) { a.I.enabled = false; continue; } a.Out.Step(Runner.Delta);
                // 用挨打点旁边一小步来算方向，对方在镜头后面也不会反
                var dir = a.From - me.transform.position; dir.y = 0; Vector2 v = (Vector2)cam.WorldToScreenPoint(at + dir.normalized) - mine; float deg = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg; Heading = Mathf.Repeat(deg, 360);
                a.R.localRotation = Quaternion.Euler(0, 0, -deg); a.R.localScale = Vector3.one * (1 + 0.22f * a.Out.X); a.I.color = Ui.Alpha(a.C, a.Power * Mathf.Clamp01((1 - t) / 0.55f));
            }
        }

        /// <summary>血少时暗角跟着心跳一收一放。头几下听得清，之后只留很轻的一声，不一直吵。</summary>
        private void Beat(Health h)
        {
            float f = h.MaxHealth > 0 ? h.CurrentHealth / h.MaxHealth : 1; bool now = f > 0 && f < Low && !h.IsDead && (hud == null || hud.IsShown); if (now != low) { low = now; if (now) { lowSince = Time.unscaledTime; beatAt = 0; } } if (!now) { if (dark.enabled) { var c = dark.color; c.a = Mathf.MoveTowards(c.a, 0, Runner.Delta * 1.6f); dark.color = c; dark.enabled = c.a > 0; } return; }
            float need = 1 - f / Low, gap = Mathf.Lerp(1.2f, 0.48f, need); if (Time.timeScale > 0 && Time.unscaledTime >= beatAt) { beatAt = Time.unscaledTime + gap; beat = Time.unscaledTime; float age = Time.unscaledTime - lowSince; UiSound.Play("heart", Mathf.Lerp(0.95f, 1.08f, need), Mathf.Lerp(0.9f, 0.28f, Mathf.InverseLerp(5, 9, age))); }
            float k = Time.unscaledTime - beat, pump = Calm.On ? 0.4f : Mathf.Exp(-k * 7) + 0.7f * (k > 0.17f ? Mathf.Exp(-(k - 0.17f) * 7) : 0); dark.enabled = true; dark.color = Ui.Alpha(new Color(0.55f, 0.02f, 0.02f), Mathf.Clamp01(0.22f + 0.22f * need + 0.22f * pump));
        }
    }

    /// <summary>
    /// 撤离成功的那一刻：当时的画面定格、变暗、虚化，字从下面弹上来，金额滚动。结算页打开后，字和金额飞到它们在结算页上的位置，中间不断。
    /// </summary>
    internal class Moment : MonoBehaviour
    {
        private static Moment me; private CanvasGroup all, back; private Body title, cap, sum; private TMPro.TextMeshProUGUI capText, titleText, sumText; private Roll roll; private RawImage sharp, soft; private Image dark; private float at, flyAt; private Spring fly = new Spring(0, Feel.Soft); private bool white; private RectTransform titleBox, sumBox; private RenderTexture shot, blur; public static bool Playing => me != null && me.gameObject.activeSelf;
        /// <summary>别的模组撤离时已经铺了白幕就先置真：字改深色，不定格画面，结算页一开就跟着退。用一次自动还原。</summary>
        public static bool White;
        /// <summary>结算页上标题和总价值的位置，由结算页告诉我们。</summary>
        public static RectTransform TitleSpot, SumSpot;
        public static void Out(float value)
        {
            if (Ui.Font == null) return; if (me == null) me = Make(); var m = me; m.gameObject.SetActive(true); m.at = Time.unscaledTime; m.flyAt = -1; m.fly.Set(0); m.all.alpha = m.back.alpha = 1; m.white = White; White = false; m.titleText.color = m.white ? new Color(0.02f, 0.07f, 0.08f) : Color.white; m.capText.color = m.white ? new Color(0.16f, 0.24f, 0.26f) : Ui.Text; m.sumText.color = m.white ? new Color(0.01f, 0.36f, 0.22f) : Ui.Green;
            m.back.gameObject.SetActive(!m.white); if (!m.white) m.Freeze(); m.titleText.text = Ui.L("撤离成功", "EXTRACTED"); m.capText.text = RaidLog.MapName(); m.roll.Set(0); m.roll.To(value, 1.2f); m.Rest(); m.title.Replay(0.06f); m.cap.Replay(0.14f); m.sum.Replay(0.2f); UiSound.Play("out");
        }
        private void Rest() { Mid(titleBox, 40, 1800, 230); Mid(sumBox, -120, 1400, 110); titleBox.localScale = sumBox.localScale = Vector3.one; }
        /// <summary>把游戏镜头这一刻单独拍一张，不带界面；再缩小几次变糊。拍不到就只压暗。</summary>
        private void Freeze()
        {
            Free(); sharp.enabled = soft.enabled = false; soft.color = new Color(1, 1, 1, 0); dark.color = Color.clear; try
            {
                var cam = LevelManager.Instance.GameCamera.renderCamera; int w = Mathf.Min(Screen.width, 1920), h = Mathf.RoundToInt(w * (float)Screen.height / Screen.width); shot = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); var old = cam.targetTexture; cam.targetTexture = shot; cam.Render(); cam.targetTexture = old;
                RenderTexture Step(RenderTexture from, int d) { var t = RenderTexture.GetTemporary(Mathf.Max(8, w / d), Mathf.Max(8, h / d), 0, RenderTextureFormat.ARGB32); t.filterMode = FilterMode.Bilinear; Graphics.Blit(from, t); if (from != shot) RenderTexture.ReleaseTemporary(from); return t; }
                var s = shot; foreach (int d in new[] { 2, 4, 8, 16, 32, 16, 8 }) s = Step(s, d); blur = new RenderTexture(w / 4, h / 4, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear }; Graphics.Blit(s, blur); RenderTexture.ReleaseTemporary(s); sharp.texture = shot; soft.texture = blur; sharp.enabled = soft.enabled = true;
            }
            catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 撤离定格没拍到: " + e.Message); }
        }
        private void Free() { sharp.texture = soft.texture = null; foreach (var r in new[] { shot, blur }) if (r != null) { r.Release(); Destroy(r); } shot = blur = null; }
        private static Moment Make()
        {
            var go = new GameObject("TacticalLootUI_Moment") { hideFlags = HideFlags.HideAndDontSave }; go.SetActive(false); DontDestroyOnLoad(go); var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 30000; var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(2560, 1440); s.matchWidthOrHeight = 1; var m = go.AddComponent<Moment>(); m.all = go.AddComponent<CanvasGroup>(); m.all.blocksRaycasts = m.all.interactable = false;
            var b = Ui.Node("back", go.transform).Fill(); m.back = b.gameObject.AddComponent<CanvasGroup>(); RawImage Pic(string n) { var i = Ui.Node(n, b).Fill().gameObject.AddComponent<RawImage>(); i.raycastTarget = false; return i; } m.sharp = Pic("sharp"); m.soft = Pic("soft"); m.dark = Ui.Img("dark", b, Color.clear); m.dark.rectTransform.Fill();
            m.titleBox = Ui.Node("tb", go.transform); m.sumBox = Ui.Node("sb", go.transform); m.capText = Ui.Label("cap", go.transform, "", 34, Ui.Text, TMPro.TextAlignmentOptions.Center); Mid(m.capText.rectTransform, 170, 1200, 56);
            m.titleText = Ui.Label("title", m.titleBox, "", 168, Color.white, TMPro.TextAlignmentOptions.Center); m.titleText.fontStyle = TMPro.FontStyles.Bold; m.titleText.rectTransform.Fill(); m.sumText = Ui.Label("sum", m.sumBox, "", 84, Ui.Green, TMPro.TextAlignmentOptions.Center); m.sumText.fontStyle = TMPro.FontStyles.Bold; m.sumText.rectTransform.Fill();
            m.roll = new Roll(m.sumText, "$ "); m.title = Body.Of(m.titleText).From(0, -230, 0.86f).As(Feel.Pop); m.cap = Body.Of(m.capText).From(0, -120); m.sum = Body.Of(m.sumText).From(0, -180, 0.86f); return m;
        }
        private static void Mid(RectTransform r, float y, float w, float h) { r.anchorMin = r.anchorMax = r.pivot = Vector2.one * 0.5f; r.anchoredPosition = new Vector2(0, y); r.sizeDelta = new Vector2(w, h); }
        private void Update()
        {
            float t = Time.unscaledTime - at, dt = Runner.Delta; if (!white) { float k = Mathf.SmoothStep(0, 1, t / 0.55f); soft.color = new Color(1, 1, 1, k); dark.color = new Color(0.008f, 0.024f, 0.03f, 0.72f * k); float z = Calm.On ? 1 : 1 + 0.05f * Mathf.Clamp01(t / 4); sharp.transform.localScale = soft.transform.localScale = Vector3.one * z; }
            bool next = ClosureView.Instance != null && View.ActiveView == ClosureView.Instance; if (white) { if (next || t > 5) Fade(dt / 0.3f); return; }
            if (next && flyAt < 0 && t > 1.35f) { flyAt = Time.unscaledTime; fly.To = 1; cap.Hide(); } if (flyAt < 0) { if (t > 6) Fade(dt / 0.3f); return; }
            fly.Step(dt); float f = Time.unscaledTime - flyAt; back.alpha = Mathf.MoveTowards(back.alpha, 0, dt / 0.6f); bool there = Fly(titleBox, titleText, TitleSpot) & Fly(sumBox, sumText, SumSpot); sumText.color = Color.Lerp(Ui.Green, Color.white, Mathf.Clamp01(fly.X)); if (!there || f > 0.62f) Fade(dt / 0.16f);
        }
        private void Fade(float by) { all.alpha -= by; if (all.alpha <= 0) { Free(); gameObject.SetActive(false); } }
        /// <summary>飞到结算页上那行字的位置，字号也对上。对方左对齐，所以按左边缘对。</summary>
        private bool Fly(RectTransform box, TMPro.TextMeshProUGUI mine, RectTransform spot)
        {
            if (spot == null) return false; var other = spot.GetComponent<TMPro.TextMeshProUGUI>(); var c = spot.GetComponentInParent<Canvas>(); c = c != null ? c.rootCanvas : null; if (other == null || c == null) return false; var cam = c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera; var q = new Vector3[4]; spot.GetWorldCorners(q);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, q[0]), b = RectTransformUtility.WorldToScreenPoint(cam, q[1]); var root = (RectTransform)transform; float px = root.rect.height / Screen.height; float size = other.fontSize * (b.y - a.y) / Mathf.Max(1, spot.rect.height) * px, scale = size / mine.fontSize, wide = mine.preferredWidth * scale;
            var to = new Vector2(a.x * px - root.rect.width / 2 + wide / 2, (a.y + b.y) / 2 * px - root.rect.height / 2); float y0 = box == titleBox ? 40 : -120; box.anchoredPosition = Vector2.LerpUnclamped(new Vector2(0, y0), to, fly.X); box.localScale = Vector3.one * Mathf.LerpUnclamped(1, scale, fly.X); return true;
        }
        private void OnDestroy() => Free();
    }
}
