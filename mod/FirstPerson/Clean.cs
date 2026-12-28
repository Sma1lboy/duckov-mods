using System; using System.Collections.Generic; using System.Reflection; using UnityEngine;
namespace FirstPerson
{
    /// <summary>为俯视做的几样，第一人称里碍眼：准星挡着树时在树上挖个洞；靠近掩体时给掩体描白边，还画在枪前面；宠物贴在脚边，头盔挡住半个下巴的视线。只在第一人称里收掉。</summary>
    internal static class Clean
    {
        static readonly FieldInfo Near = typeof(CharacterMainControl).GetField("nearByHalfObsticles", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        static readonly HashSet<HalfObsticle> hidden = new HashSet<HalfObsticle>(); static Renderer[] pet; static bool petOff; static object fade, dotFor; static FieldInfo noMark; static FieldInfo bar; static RectTransform wide; static RectTransform[] marks; static readonly List<UnityEngine.UI.Outline> edges = new List<UnityEngine.UI.Outline>(); static FieldInfo fadeOff;
        public static void Look(Type controller, object me, BindingFlags any, CharacterMainControl main)
        {
            fadeOff ??= controller.GetField("disableAimOcclusionFadeEnabled", any); if (fadeOff != null && !(bool)fadeOff.GetValue(me)) { fadeOff.SetValue(me, true); fade = me; }
            if (marks == null) { var a = UnityEngine.Object.FindObjectOfType<AimMarker>(); if (a != null) marks = new[] { a.left, a.right, a.up, a.down }; } if (marks != null) foreach (var m in marks) if (m != null && m.localScale.x != Thick) Edge(m, true); // 准星四条杠又细又没有边，在亮草地上看不见
            Pet(main); Dot(controller, me, any, main); bar ??= controller.GetField("compassViewport", any); if (bar?.GetValue(me) is RectTransform b && b != null && b.anchorMin.x == 0) { b.anchorMin = new Vector2(0.3f, 1); b.anchorMax = new Vector2(0.7f, 1); wide = b; if (b.GetComponent<UnityEngine.UI.RectMask2D>() == null) b.gameObject.AddComponent<UnityEngine.UI.RectMask2D>(); } // 罗盘铺满全宽，压住左上角的钟
            if (Near?.GetValue(main) is IEnumerable<GameObject> near) foreach (var g in near) { var h = g != null ? g.GetComponentInParent<HalfObsticle>() : null; if (h != null && h.outline != null && h.outline.enabled) { h.outline.enabled = false; hidden.Add(h); } }
        }
        /// <summary>红点、全息的点是游戏画在画面正中的标记。它默认把开镜时的标记全关掉，点也跟着没了。拿着这几种瞄具时放回来，别的时候照它的。</summary>
        static void Dot(Type controller, object me, BindingFlags any, CharacterMainControl main)
        {
            noMark ??= controller.GetField("disableAdsCrosshairEnabledOption", any); if (noMark == null) return; var slot = main.GetGun()?.Item?.Slots?["Scope"]; int id = slot != null && slot.Content != null ? slot.Content.TypeID : 0; bool want = IsDot(id);
            if (want && (bool)noMark.GetValue(me)) { noMark.SetValue(me, false); dotFor = me; }
            if (want) foreach (var m in UnityEngine.Object.FindObjectsOfType<ADSAimMarker>()) foreach (var t in m.GetComponentsInChildren<RectTransform>(true)) if ((t.name == "Point" || t.name == "CenterDot") && t.localScale.x != Big) { t.localScale = new Vector3(Big, Big, 1); foreach (var g in t.GetComponentsInChildren<UnityEngine.UI.Graphic>(true)) { big.Add((t, g, g.color)); g.color = new Color(1, 0.1f, 0.06f, 1); } }
            if (!want) DotBack();
        }
        internal const float Big = 1.8f; static readonly List<(RectTransform t, UnityEngine.UI.Graphic g, Color c)> big = new List<(RectTransform, UnityEngine.UI.Graphic, Color)>();
        /// <summary>570 数字瞄具、571 全息、572 快速、573 红点。</summary>
        internal static bool IsDot(int id) => id >= 570 && id <= 573;
        static void DotBack() { foreach (var (t, g, c) in big) if (t != null && g != null) { t.localScale = Vector3.one; g.color = c; } big.Clear(); if (dotFor != null) noMark.SetValue(dotFor, true); dotFor = null; }
        internal const float Thick = 2f;
        /// <summary>准星加粗、描一圈黑边；关掉时还原。</summary>
        static void Edge(RectTransform m, bool on)
        {
            m.localScale = on ? new Vector3(Thick, Thick, 1) : Vector3.one;
            foreach (var g in m.GetComponentsInChildren<UnityEngine.UI.Image>(true)) { var e = g.GetComponent<UnityEngine.UI.Outline>(); if (on && e == null) { e = g.gameObject.AddComponent<UnityEngine.UI.Outline>(); e.effectColor = new Color(0, 0, 0, 0.8f); e.effectDistance = new Vector2(0.8f, 0.8f); edges.Add(e); } else if (!on && e != null && edges.Remove(e)) UnityEngine.Object.Destroy(e); }
        }
        /// <summary>宠物离眼睛一米四以内不画，走开就回来。</summary>
        public static void Pet(CharacterMainControl main)
        {
            var p = LevelManager.Instance != null ? LevelManager.Instance.PetCharacter : null; var cam = Camera.main; if (p == null || cam == null) return; bool off = Vector3.Distance(p.transform.position + Vector3.up * 0.5f, cam.transform.position) < (petOff ? 1.7f : 1.4f); if (off == petOff) return;
            if (off) pet = p.GetComponentsInChildren<Renderer>(); Draw(off);
        }
        static void Draw(bool off) { petOff = off; if (pet != null) foreach (var r in pet) if (r != null) r.forceRenderingOff = off; }
        /// <summary>退出第一人称或停用：还原。</summary>
        public static void Undo() { DotBack(); if (petOff) Draw(false); if (marks != null) foreach (var m in marks) if (m != null) Edge(m, false); marks = null; if (wide != null) { wide.anchorMin = new Vector2(0, 1); wide.anchorMax = Vector2.one; } wide = null; if (fade != null) fadeOff.SetValue(fade, false); fade = null; foreach (var h in hidden) if (h != null && h.outline != null && Near?.GetValue(CharacterMainControl.Main) is ICollection<GameObject> near && h.parts.Exists(near.Contains)) h.outline.enabled = true; hidden.Clear(); }
    }
}
