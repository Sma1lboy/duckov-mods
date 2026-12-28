using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Market
{
    /// <summary>手柄操作配装整页：左摇杆或方向键在按钮间走，A 确认（要按住的就按住），B 返回，LB、RB 换方案，右摇杆转鸭子。鼠标一动就让位。走法和皮肤商城的一样。</summary>
    internal sealed class PadNav : MonoBehaviour
    {
        private Btn at; private Image spot; private float wait; private Vector2 held, where; private PointerEventData ghost; private bool used, down, turning; private Func<bool> on; private Action back, let; private Action<int> flip; private Action<float> turn;
        public void Set(Func<bool> live, Action b, Action<int> f, Action<float> t, Action l) { on = live; back = b; flip = f; turn = t; let = l; }
        /// <summary>页面重搭过，停着的按钮没了。</summary>
        public void Begin() { at = null; if (spot != null) spot.enabled = false; }

        private void Update()
        {
            var g = Bridge.Coop ? null : Gamepad.current; if (g == null || !on()) { Leave(); return; } var m = Mouse.current; if (used && m != null && m.delta.ReadValue().sqrMagnitude > 4) { Leave(); return; }
            var v = g.leftStick.ReadValue(); if (v.magnitude < 0.55f) v = g.dpad.ReadValue(); if (v.magnitude < 0.5f) { held = Vector2.zero; wait = 0; } else { v = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? new Vector2(Mathf.Sign(v.x), 0) : new Vector2(0, Mathf.Sign(v.y)); if (v != held) { held = v; wait = 0.34f; Step(v); } else if ((wait -= Time.unscaledDeltaTime) <= 0) { wait = 0.12f; Step(v); } }
            float r = g.rightStick.x.ReadValue(); if (Mathf.Abs(r) > 0.2f) { turning = true; turn(r * 420 * Time.unscaledDeltaTime); } else if (turning) { turning = false; let(); }
            if (g.leftShoulder.wasPressedThisFrame) flip(-1); if (g.rightShoulder.wasPressedThisFrame) flip(1); if (g.buttonEast.wasPressedThisFrame) { back(); return; } if (used && (at == null || !at.isActiveAndEnabled)) { down = false; To(Near(where)); }
            if (g.buttonSouth.wasPressedThisFrame) { if (at == null) { Step(Vector2.zero); return; } down = true; ghost = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }; ExecuteEvents.Execute(at.gameObject, ghost, ExecuteEvents.pointerDownHandler); }
            else if (down && g.buttonSouth.wasReleasedThisFrame) { down = false; var b = at; ExecuteEvents.Execute(b.gameObject, ghost, ExecuteEvents.pointerUpHandler); ExecuteEvents.Execute(b.gameObject, ghost, ExecuteEvents.pointerClickHandler); }
            if (at != null && spot != null) { where = Center(at); var s = spot.rectTransform; s.position = at.Rect.TransformPoint(at.Rect.rect.center); s.sizeDelta = Vector2.Lerp(s.sizeDelta, at.Rect.rect.size, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 22)); }
        }
        private static Vector2 Center(Btn b) => b.Rect.TransformPoint(b.Rect.rect.center); private static Vector2 Half(Btn b) => b.Rect.rect.size * (Vector2)b.Rect.lossyScale / 2;
        private IEnumerable<Btn> All() => GetComponentsInChildren<Btn>().Where(b => b.isActiveAndEnabled && b.GetComponent<Button>().interactable && b.GetComponentsInParent<CanvasGroup>().All(c => c.alpha > 0.05f && c.blocksRaycasts));
        private Btn Near(Vector2 p) => All().OrderBy(b => (Center(b) - p).sqrMagnitude).FirstOrDefault();
        /// <summary>左右只在同一行里走；上下先找正对着的，没有才找斜的。</summary>
        private void Step(Vector2 d)
        {
            if (!used || at == null) { used = true; To(Near(where == Vector2.zero ? (Vector2)transform.position : where)); return; } Vector2 p = Center(at), half = Half(at); float s = Mathf.Max(0.0001f, transform.lossyScale.x); bool flat = d.x != 0;
            var to = All().Where(b => b != at).Select(b => { var q = Center(b) - p; var h = Half(b); float along = Vector2.Dot(q, d), off = Mathf.Abs(flat ? q.y : q.x); return (b, along, facing: off < (flat ? half.y + h.y : half.x + h.x) - 2 * s, cost: along + off * (flat ? 2.2f : 0.5f)); }).Where(x => x.along > 6 * s).OrderBy(x => x.facing ? 0 : 1).ThenBy(x => x.cost).Select(x => x.b).FirstOrDefault(); if (to != null) To(to);
        }
        private void To(Btn b)
        {
            Hover(false); at = b; if (b == null) { if (spot != null) spot.enabled = false; return; } where = Center(b); if (spot == null) { spot = Ui.Img("pad", transform, new Color(1, 1, 1, 0.16f), 14); var s = spot.rectTransform; s.anchorMin = s.anchorMax = s.pivot = Vector2.one * 0.5f; } spot.enabled = true; spot.transform.SetAsLastSibling(); Hover(true);
            var list = b.GetComponentInParent<ScrollRect>(); if (list == null) return; var view = list.viewport; var c = view.InverseTransformPoint(b.Rect.TransformPoint(b.Rect.rect.center)); float half = b.Rect.rect.height / 2 + 8, top = view.rect.yMax - c.y - half, low = c.y - half - view.rect.yMin; var o = list.content.anchoredPosition; if (top < 0) o.y += top; else if (low < 0) o.y -= low; list.content.anchoredPosition = o;
        }
        private void Hover(bool over) { if (at == null || EventSystem.current == null) return; var e = new PointerEventData(EventSystem.current); if (over) ExecuteEvents.Execute(at.gameObject, e, ExecuteEvents.pointerEnterHandler); else ExecuteEvents.Execute(at.gameObject, e, ExecuteEvents.pointerExitHandler); }
        private void Leave() { if (!used) return; Hover(false); used = down = false; at = null; if (spot != null) spot.enabled = false; }
    }
}
