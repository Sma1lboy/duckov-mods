using System; using System.Collections.Generic; using System.Reflection; using UnityEngine;
namespace FirstPerson
{
    /// <summary>为俯视做的几样，第一人称里碍眼：准星挡着树时在树上挖个洞；靠近掩体时给掩体描白边，还画在枪前面；宠物贴在脚边，头盔挡住半个下巴的视线。只在第一人称里收掉。</summary>
    internal static class Clean
    {
        static readonly FieldInfo Near = typeof(CharacterMainControl).GetField("nearByHalfObsticles", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        static readonly HashSet<HalfObsticle> hidden = new HashSet<HalfObsticle>(); static readonly List<Renderer> pet = new List<Renderer>();
        static CharacterMainControl owner, petOwner;
        static object controllerOwner;
        static UnityEngine.UI.RectMask2D ownMask;
        static Vector2 oldMin, oldMax;
        static bool petOff; static object fade, dotFor; static FieldInfo noMark; static FieldInfo bar; static RectTransform wide; static RectTransform[] marks; static readonly List<UnityEngine.UI.Outline> edges = new List<UnityEngine.UI.Outline>(); static FieldInfo fadeOff;
        public static void Look(Type controller, object me, BindingFlags any, CharacterMainControl main)
        {
            if (!ReferenceEquals(owner, main) || !ReferenceEquals(controllerOwner, me)) Undo();
            if (main == null || !Alive(me)) return;
            owner = main;
            controllerOwner = me;
            fadeOff ??= controller.GetField("disableAimOcclusionFadeEnabled", any); if (fadeOff != null && !(bool)fadeOff.GetValue(me)) { fadeOff.SetValue(me, true); fade = me; }
            if (marks == null) { var a = UnityEngine.Object.FindObjectOfType<AimMarker>(); if (a != null) marks = new[] { a.left, a.right, a.up, a.down }; } if (marks != null && !edged) { edged = true; foreach (var m in marks) if (m != null) Edge(m, true); } // 准星四条杠又细又没有边，在亮草地上看不见
            Dot(controller, me, any, main); bar ??= controller.GetField("compassViewport", any); if (bar?.GetValue(me) is RectTransform b && b != null && b.anchorMin.x == 0) { oldMin = b.anchorMin; oldMax = b.anchorMax; b.anchorMin = new Vector2(0.3f, 1); b.anchorMax = new Vector2(0.7f, 1); wide = b; if (b.GetComponent<UnityEngine.UI.RectMask2D>() == null) ownMask = b.gameObject.AddComponent<UnityEngine.UI.RectMask2D>(); } // 罗盘铺满全宽，压住左上角的钟
            if (Near?.GetValue(main) is IEnumerable<GameObject> near) foreach (var g in near) { var h = g != null ? g.GetComponentInParent<HalfObsticle>() : null; if (h != null && h.outline != null && h.outline.enabled) { h.outline.enabled = false; hidden.Add(h); } }
        }
        /// <summary>红点、全息的点是游戏画在画面正中的标记。它默认把开镜时的标记全关掉，点也跟着没了。拿着这几种瞄具时放回来，别的时候照它的。</summary>
        static void Dot(Type controller, object me, BindingFlags any, CharacterMainControl main)
        {
            noMark ??= controller.GetField("disableAdsCrosshairEnabledOption", any); if (noMark == null) return; var slot = main.GetGun()?.Item?.Slots?["Scope"]; int id = slot != null && slot.Content != null ? slot.Content.TypeID : 0; bool want = IsDot(id);
            if (want && (bool)noMark.GetValue(me)) { noMark.SetValue(me, false); dotFor = me; }
            if (want) foreach (var m in UnityEngine.Object.FindObjectsOfType<ADSAimMarker>()) { if (!m.hideNormalCrosshair) { m.hideNormalCrosshair = true; plus.Add(m); } /* 有的瞄具开镜时白十字还留着，套在红点外面 */ foreach (var t in m.GetComponentsInChildren<RectTransform>(true)) if ((t.name == "Point" || t.name == "CenterDot") && t.localScale.x != Big) { t.localScale = new Vector3(Big, Big, 1); foreach (var g in t.GetComponentsInChildren<UnityEngine.UI.Graphic>(true)) { big.Add((t, g, g.color)); g.color = new Color(1, 0.1f, 0.06f, 1); } } }
            if (!want) DotBack();
        }
        internal const float Big = 1.8f; static readonly List<(RectTransform t, UnityEngine.UI.Graphic g, Color c)> big = new List<(RectTransform, UnityEngine.UI.Graphic, Color)>();
        /// <summary>不放大、也没有自己那块镜片的瞄具：原版的四种，加上老编号的和别的模组加的。它们只靠画面正中的点来瞄，没有点就用不了。第一人称模组认不认识这块镜片，问它自己。</summary>
        internal static bool IsDot(int id) => id > 0 && !(Lens != null ? Lens(id) : id == 568 || id == 569 || id == 574 || id >= 195 && id <= 200 || id == 272 || id == 273); internal static Func<int, bool> Lens;
        static readonly List<ADSAimMarker> plus = new List<ADSAimMarker>(); static void DotBack() { foreach (var m in plus) if (m != null) m.hideNormalCrosshair = false; plus.Clear(); foreach (var (t, g, c) in big) if (t != null && g != null) { t.localScale = Vector3.one; g.color = c; } big.Clear(); var previous = dotFor; dotFor = null; if (Alive(previous)) noMark?.SetValue(previous, true); }
        internal const float Thick = 2f; static readonly Vector3[] put = new Vector3[4]; static bool edged;
        /// <summary>准星自己的动画每一格都把四条杠的大小写一遍，所以也得每一格乘一遍。以前隔 0.1 秒才乘一次，准星就一粗一细地闪。</summary>
        public static void Frame() {
            if (!ReferenceEquals(owner, null))
            {
                if (owner == null || !ReferenceEquals(owner, CharacterMainControl.Main) || !Alive(controllerOwner)) { Undo(); return; }
                Pet(owner);
            }
            if (marks == null) return; for (int i = 0; i < marks.Length; i++) { var m = marks[i]; if (m == null || m.localScale == put[i]) continue; put[i] = Vector3.Scale(m.localScale, new Vector3(Thick, Thick, 1)); m.localScale = put[i]; } }
        /// <summary>准星加粗、描一圈黑边；关掉时还原。</summary>
        static void Edge(RectTransform m, bool on)
        {
            if (!on) m.localScale = Vector3.one;
            foreach (var g in m.GetComponentsInChildren<UnityEngine.UI.Image>(true)) { var e = g.GetComponent<UnityEngine.UI.Outline>(); if (on && e == null) { e = g.gameObject.AddComponent<UnityEngine.UI.Outline>(); e.effectColor = new Color(0, 0, 0, 0.8f); e.effectDistance = new Vector2(0.8f, 0.8f); edges.Add(e); } else if (!on && e != null && edges.Remove(e)) UnityEngine.Object.Destroy(e); }
        }
        /// <summary>宠物离眼睛一米四以内不画，走开就回来。</summary>
        public static void Pet(CharacterMainControl main)
        {
            var p = LevelManager.Instance != null ? LevelManager.Instance.PetCharacter : null;
            var cam = Camera.main;
            if (!ReferenceEquals(petOwner, p) || p == null || cam == null) RestorePet();
            if (p == null || cam == null) return;
            bool off = Vector3.Distance(p.transform.position + Vector3.up * 0.5f, cam.transform.position) < (petOff ? 1.7f : 1.4f);
            if (off == petOff) return;
            if (!off) { RestorePet(); return; }
            petOwner = p;
            petOff = true;
            foreach (var r in p.GetComponentsInChildren<Renderer>())
                if (r != null && !r.forceRenderingOff) { pet.Add(r); r.forceRenderingOff = true; }
        }

        static void RestorePet()
        {
            petOwner = null;
            petOff = false;
            foreach (var r in pet) if (r != null) r.forceRenderingOff = false;
            pet.Clear();
        }

        internal static bool Alive(object value) => value is UnityEngine.Object u ? u != null : value != null;

        static void RestoreOutline()
        {
            // 主角可能已先于模组销毁。只在原主角仍在当前场景、仍靠着同一掩体时恢复其描边。
            if (owner == null || !ReferenceEquals(owner, CharacterMainControl.Main) || hidden.Count == 0) return;
            if (!(Near?.GetValue(owner) is ICollection<GameObject> near)) return;
            foreach (var h in hidden)
                if (h != null && h.outline != null && h.parts != null && h.parts.Exists(near.Contains))
                    h.outline.enabled = true;
        }

        public static void Undo()
        {
            if (ReferenceEquals(owner, null) && controllerOwner == null) return;
            ModBehaviour.Restore("红点", DotBack);
            ModBehaviour.Restore("宠物", RestorePet);
            ModBehaviour.Restore("准星", () => {
                if (marks != null) foreach (var m in marks) if (m != null) Edge(m, false);
            });
            marks = null;
            edges.Clear();
            edged = false;
            Array.Clear(put, 0, put.Length);
            ModBehaviour.Restore("罗盘", () => {
                if (wide != null) { wide.anchorMin = oldMin; wide.anchorMax = oldMax; }
                if (ownMask != null) UnityEngine.Object.Destroy(ownMask);
            });
            wide = null;
            ownMask = null;
            ModBehaviour.Restore("遮挡", () => { if (Alive(fade)) fadeOff?.SetValue(fade, false); });
            fade = null;
            ModBehaviour.Restore("掩体描边", RestoreOutline);
            hidden.Clear();
            owner = null;
            controllerOwner = null;
        }
    }
}
