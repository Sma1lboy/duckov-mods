using System.Collections.Generic;
using Duckov.UI.Animations;
using UnityEngine;
using UnityEngine.UI;

namespace Motion
{
    /// <summary>
    /// 会动的一块界面。平时停在布局给它的位置上，不花任何时间；动的时候只在那个位置上叠加偏移、大小和透明度，所以能放在 LayoutGroup 里。
    /// Show 和 Hide 只改目标，随时可以互相打断。
    /// </summary>
    internal sealed class Body : MonoBehaviour
    {
        private const float FadeIn = 0.13f, FadeOut = 0.11f, GlowTime = 0.1f;
        [SerializeField] private CanvasGroup fade; [SerializeField] private Vector3 normal = Vector3.zero; // 要跟着复制品走：别的模组会复制整行按钮
        private RectTransform rect; private Spring x, y, size, touch; private Vector2 home, wrote, away, centre = Vector2.one * 0.5f; private float awaySize = 1, alpha = 1, alphaTo = 1, wait, lit, litTo; private bool off; private Graphic glow; internal bool Live;

        public bool Shown { get; private set; } = true;
        /// <summary>完全停在原位，什么都没在动。</summary>
        public bool Resting => !Live;

        public static Body Of(Component c) { var b = c.GetComponent<Body>(); if (b == null) b = c.gameObject.AddComponent<Body>(); b.Awake(); return b; } // 没激活的节点不会自己跑 Awake

        private void Awake()
        {
            if (rect != null) return; rect = (RectTransform)transform; home = wrote = rect.anchoredPosition; if (normal == Vector3.zero) normal = rect.localScale; else rect.localScale = normal;
            if (fade != null) { fade.alpha = 1; fade.blocksRaycasts = true; } // 复制来的，原件可能正淡到一半
            x = y = new Spring(0, Feel.Pop); size = new Spring(1, Feel.Pop); touch = new Spring(1, Feel.Quick);
        }

        // ---- 设置 ----
        /// <summary>从哪边来，也回哪边去。单位是画布像素，右和上为正。</summary>
        public Body From(float dx, float dy, float scale = 1) { away = new Vector2(dx, dy); awaySize = scale; if (!Shown) { x.To = dx; y.To = dy; size.To = scale; } return this; }
        /// <summary>绕哪一点缩放，(0, 0.5) 是左边中点。默认正中，和轴心无关。</summary>
        public Body Around(float ax, float ay) { centre = new Vector2(ax, ay); return this; }
        public Body As(Feel f) { x = x.As(f); y = y.As(f); size = size.As(f); return this; }

        // ---- 出现、消失 ----
        /// <summary>进来。还看得见时不等 delay，直接从现在的样子折返。</summary>
        /// <param name="activate">节点关着时顺便打开。</param>
        public void Show(float delay = 0, bool activate = true)
        {
            if (activate && !gameObject.activeSelf) { Shut(); gameObject.SetActive(true); }
            off = false; Shown = true; Group(true); wait = alpha > 0.01f || Calm.On ? 0 : delay; x.To = y.To = 0; size.To = 1; alphaTo = 1; Wake();
        }
        /// <summary>离开，立刻不再接点击。deactivate：走完以后关掉节点。</summary>
        public void Hide(float delay = 0, bool deactivate = false)
        {
            off = deactivate; Shown = false; Group(false); wait = Calm.On ? 0 : delay; x.To = away.x; y.To = away.y; size.To = awaySize; alphaTo = 0; Wake();
        }
        /// <summary>不演，直接到场外。</summary>
        public void Shut() { Wake(); Shown = false; Group(false); wait = 0; x.Set(away.x); y.Set(away.y); size.Set(awaySize); touch.Set(1); alpha = alphaTo = 0; Write(); }
        /// <summary>从场外重新进来一次。</summary>
        public void Replay(float delay = 0) { Shut(); Show(delay); }

        /// <summary>改 offsetMin、sizeDelta 这类会牵动位置的东西时包一层，动画途中也不会记错原位。</summary>
        public void Relay(System.Action change) { rect.anchoredPosition = home; change(); home = rect.anchoredPosition; Write(); }

        // ---- 反应 ----
        /// <summary>弹一下。0.1 很轻，0.3 很重，负数是往里缩。</summary>
        public void Bump(float power) { touch.V += power * 38; Wake(); }
        /// <summary>悬停、按下时的大小。</summary>
        public void Touch(float scale, float kick = 0) { touch.To = scale; touch.V += kick; Wake(); }
        /// <summary>悬停底色，淡入淡出。</summary>
        public void Glow(Graphic g, bool on, bool now = false) { glow = g; litTo = on ? 1 : 0; if (now) { lit = litTo; Shine(); } Wake(); }

        // ---- 推进，由 Runner 调用 ----
        private void Group(bool open)
        {
            if (fade == null) { if (GetComponent<FadeElement>() != null) return; fade = GetComponent<CanvasGroup>(); if (fade == null) fade = gameObject.AddComponent<CanvasGroup>(); } // 游戏自己在淡入淡出的，不抢
            fade.blocksRaycasts = open;
        }
        private void Wake() { if (Live) return; Live = true; Runner.Add(this); }

        internal bool Step(float dt)
        {
            touch.Step(dt); if (lit != litTo) { lit = Mathf.MoveTowards(lit, litTo, dt / GlowTime); Shine(); }
            if (wait > 0 && (wait -= dt) <= 0) { dt = -wait; wait = 0; } // 用掉多出来的零头，低帧率时错开的间隔也准
            if (wait <= 0) { x.Step(dt); y.Step(dt); size.Step(dt); alpha = Mathf.MoveTowards(alpha, alphaTo, dt / (alphaTo > alpha ? FadeIn : FadeOut)); }
            bool still = wait <= 0 && alpha == alphaTo && lit == litTo && x.Still(0.05f) && y.Still(0.05f) && size.Still(0.0005f) && touch.Still(0.0005f);
            if (still) { x.Set(x.To); y.Set(y.To); size.Set(size.To); touch.Set(touch.To); }
            Write(); if (!still) return true;
            Live = false; if (off && !Shown) { off = false; gameObject.SetActive(false); } return false;
        }
        private void Write()
        {
            if (Moved(out var at)) home = at; float s = Mathf.Max(0.01f, size.X * touch.X); var r = rect.rect.size; var p = rect.pivot;
            wrote = home + new Vector2(x.X + (centre.x - p.x) * r.x * normal.x * (1 - s), y.X + (centre.y - p.y) * r.y * normal.y * (1 - s));
            rect.anchoredPosition = wrote; rect.localScale = new Vector3(normal.x * s, normal.y * s, normal.z); if (fade != null) fade.alpha = alpha;
        }
        /// <summary>布局刚重排过就补上偏移，不会闪一帧。</summary>
        internal void Settle() { if (Moved(out _)) Write(); }
        /// <summary>位置被别人改过。读回来的数会有极小的误差，不能要求完全相等，否则会把场外的位置错当成原位。</summary>
        private bool Moved(out Vector2 at) { at = rect.anchoredPosition; return Mathf.Abs(at.x - wrote.x) > 0.02f || Mathf.Abs(at.y - wrote.y) > 0.02f; }
        private void Shine() { if (glow == null) return; if (glow.gameObject.activeSelf != lit > 0) glow.gameObject.SetActive(lit > 0); glow.canvasRenderer.SetAlpha(lit); }
    }

    /// <summary>推着所有在动的东西走，用不受暂停影响的时间。没有东西在动时什么都不做。</summary>
    internal sealed class Runner : MonoBehaviour
    {
        private static Runner me; private static readonly List<Body> bodies = new List<Body>(64); private static readonly List<Roll> rolls = new List<Roll>(16);
        public static float Delta => Mathf.Min(Time.unscaledDeltaTime, 0.05f); // 卡顿一下不要把整段动画跳过去
        public static int Count => bodies.Count + rolls.Count;

        internal static void Add(Body b) { Ready(); bodies.Add(b); }
        internal static void Add(Roll r) { Ready(); rolls.Add(r); }
        private static void Ready() { if (me != null) return; var go = new GameObject("Motion") { hideFlags = HideFlags.HideAndDontSave }; DontDestroyOnLoad(go); me = go.AddComponent<Runner>(); }

        private void OnEnable() { _ = CanvasUpdateRegistry.instance; Canvas.willRenderCanvases += After; } // 先让布局登记，我们排在它后面
        private void OnDisable() => Canvas.willRenderCanvases -= After;
        private void LateUpdate()
        {
            float dt = Delta; int n = 0;
            for (int i = 0; i < bodies.Count; i++) { var b = bodies[i]; if (b != null && b.Step(dt)) bodies[n++] = b; }
            if (n < bodies.Count) bodies.RemoveRange(n, bodies.Count - n); n = 0;
            for (int i = 0; i < rolls.Count; i++) if (rolls[i].Step(dt)) rolls[n++] = rolls[i];
            if (n < rolls.Count) rolls.RemoveRange(n, rolls.Count - n);
        }
        private static void After() { for (int i = 0; i < bodies.Count; i++) if (bodies[i] != null) bodies[i].Settle(); }
    }

    /// <summary>一页里依次进出的几块。先加的先动。</summary>
    internal sealed class Page
    {
        private readonly List<Body> parts = new List<Body>(); private readonly float gap; public bool On { get; private set; }
        /// <param name="gap">相邻两块错开多少秒。离开时只错开三分之一。</param>
        public Page(float gap = 0.03f) { this.gap = gap; }
        /// <param name="at">排在第几个动，不给就排最后。</param>
        public Body Add(Component c, float dx, float dy, float scale = 1, int at = -1) { var b = Body.Of(c).From(dx, dy, scale); if (!parts.Contains(b)) { if (at < 0 || at > parts.Count) parts.Add(b); else parts.Insert(at, b); if (!On) b.Shut(); } return b; }
        /// <summary>全部放回场外，下次 Turn(true) 从头演。</summary>
        public void Reset() { On = false; foreach (var b in parts) if (b != null) b.Shut(); }
        /// <summary>翻到这一页，或离开它。可以每帧调用。游戏自己关掉的节点不会被打开。last：最后才走的那一块。</summary>
        public void Turn(bool on, float delay = 0, Body last = null)
        {
            if (on == On) return; On = on; int n = 0;
            foreach (var b in parts) if (b != null) { if (on) b.Show(delay + n * gap, false); else b.Hide(b == last ? 0.12f : delay + n * gap / 3); n++; }
        }
    }
}
