using System.Collections.Generic;
using System.Reflection;
using Duckov.UI;
using Duckov.UI.Animations;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Motion
{
    /// <summary>按钮的手感：悬停放大一点、亮起底色，按下沉下去，松开弹回来。只管样子，点击还是按钮自己的，当场生效。</summary>
    internal sealed class Press : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        private static readonly FieldInfo indicator = typeof(ButtonAnimation).GetField("hoveringIndicator", BindingFlags.Instance | BindingFlags.NonPublic), toggles = typeof(ButtonAnimation).GetField("toggles", BindingFlags.Instance | BindingFlags.NonPublic);
        private Body body; private Graphic glow; private Selectable button; private float grow, sink; private bool over, down;

        /// <param name="glow">悬停时亮起的底色。不给就接管游戏按钮自带的那块。</param><param name="grow">悬停时的大小。</param><param name="sink">按下时的大小。</param>
        public static Press On(Component b, Graphic glow = null, float grow = 1.02f, float sink = 0.955f)
        {
            var p = b.GetComponent<Press>(); if (p != null && p.body != null) return p; if (p == null) p = b.gameObject.AddComponent<Press>(); p.grow = grow; p.sink = sink; p.body = Body.Of(b); p.button = b.GetComponent<Selectable>();
            foreach (var a in b.GetComponents<ButtonAnimation>()) // 声音还归游戏放，只接管它的缩放和悬停块
            { if (glow == null && indicator?.GetValue(a) is GameObject g && g != null) glow = g.GetComponent<Graphic>(); if (glow != null) indicator?.SetValue(a, null); (toggles?.GetValue(a) as List<ToggleAnimation>)?.Clear(); }
            foreach (var r in b.GetComponents<PunchReceiver>()) r.enabled = false;
            p.glow = glow; if (glow != null) p.body.Glow(glow, false, true); return p;
        }
        private bool Can => body != null && (button == null || button.IsInteractable());
        private void Aim(float kick = 0) => body.Touch(down ? sink : over ? grow : 1, kick);

        public void OnPointerEnter(PointerEventData e) { if (!Can) return; over = true; Aim(); if (glow != null) body.Glow(glow, true); }
        public void OnPointerExit(PointerEventData e) { if (body == null) return; over = false; Aim(); if (glow != null) body.Glow(glow, false); }
        public void OnPointerDown(PointerEventData e) { if (!Can) return; down = true; Aim(-0.9f); } // 给一点初速度，点得再快也看得到下沉
        public void OnPointerUp(PointerEventData e) { if (body == null || !down) return; down = false; Aim(); }
        private void OnDisable() { over = down = false; if (body == null) return; body.Touch(1); if (glow != null) body.Glow(glow, false, true); }
    }
}
