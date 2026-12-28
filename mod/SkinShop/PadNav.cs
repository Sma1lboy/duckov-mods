using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>单人用手柄逛商城：方向键或左摇杆在按钮间移动，A 确认。分屏时「本地多人」有自己的光标，这里就不插手。</summary>
    internal sealed class PadNav : MonoBehaviour
    {
        private Btn at; private Image ring; private float wait; private Vector2 held; private PointerEventData ghost; private bool used;
        /// <summary>手柄正在操作。鼠标一动就让位。</summary>
        public bool Active => used; public Btn At => at;
        public static Gamepad Pad => Mates.Split ? null : Gamepad.current;

        private void Update()
        {
            var g = Pad; if (g == null) { Leave(); return; } var m = Mouse.current; if (used && m != null && m.delta.ReadValue().sqrMagnitude > 4) { Leave(); return; }
            var v = g.leftStick.ReadValue(); if (v.magnitude < 0.55f) v = g.dpad.ReadValue(); if (v.magnitude < 0.5f) { held = Vector2.zero; wait = 0; } else { v = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? new Vector2(Mathf.Sign(v.x), 0) : new Vector2(0, Mathf.Sign(v.y)); if (v != held) { held = v; wait = 0.34f; Step(v); } else if ((wait -= Time.unscaledDeltaTime) <= 0) { wait = 0.12f; Step(v); } }
            if (used && (at == null || !at.isActiveAndEnabled)) To(Near(where)); if (g.buttonSouth.wasPressedThisFrame) { if (at == null) { Step(Vector2.zero); return; } var b = at; ghost ??= new PointerEventData(EventSystem.current); ghost.button = PointerEventData.InputButton.Left; ExecuteEvents.Execute(b.gameObject, ghost, ExecuteEvents.pointerDownHandler); ExecuteEvents.Execute(b.gameObject, ghost, ExecuteEvents.pointerUpHandler); ExecuteEvents.Execute(b.gameObject, ghost, ExecuteEvents.pointerClickHandler); }
            if (at != null) { where = Center(at); if (ring != null) { var r = ring.rectTransform; r.position = at.Rect.TransformPoint(at.Rect.rect.center); r.sizeDelta = Vector2.Lerp(r.sizeDelta, at.Rect.rect.size, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 22)); float big = at.Rect.rect.width > 420 && at.Rect.rect.height > 300 ? 0.2f : 1; /* 首页整张卡自己会变宽，不用再盖一层灰 */ ring.color = new Color(1, 1, 1, (0.12f + 0.05f * Mathf.Sin(Time.unscaledTime * 4)) * big); } }
        }
        private Vector2 where; private static Vector2 Half(Btn b) => b.Rect.rect.size * (Vector2)b.Rect.lossyScale / 2; private static Vector2 Center(Btn b) => b.Rect.TransformPoint(b.Rect.rect.center);
        /// <summary>能按的按钮。被裁掉的（滚动列表外面）也算，走到就把它滚进来。</summary>
        private IEnumerable<Btn> All() => GetComponentsInChildren<Btn>().Where(b => b.isActiveAndEnabled && b.GetComponent<Button>().interactable && !(b.GetComponentInParent<CanvasGroup>() is CanvasGroup c && c.alpha < 0.05f));
        private Btn Near(Vector2 p) => All().OrderBy(b => (Center(b) - p).sqrMagnitude).FirstOrDefault();
        /// <summary>打开一页时先停在哪。</summary>
        public void Begin(Btn b) { if (used) To(b); else where = b != null ? Center(b) : where; }
        private void Step(Vector2 d)
        {
            if (!used || at == null) { used = true; To(Near(where)); return; } Vector2 p = Center(at), half = Half(at); float s = Mathf.Max(0.01f, transform.lossyScale.x); bool flat = d.x != 0;
            // 左右只在同一行里走，到头就停，不会斜着跳到别的行；上下先找正对着的，没有才找斜的
            var to = All().Where(b => b != at).Select(b => { var q = Center(b) - p; var h = Half(b); float along = Vector2.Dot(q, d), off = Mathf.Abs(flat ? q.y : q.x); bool facing = off < (flat ? half.y + h.y : half.x + h.x) - 2 * s; return (b, along, facing, cost: along + off * (flat ? 2.2f : 0.5f)); }).Where(x => x.along > 6 * s && (x.facing || !flat)).OrderBy(x => x.facing ? 0 : 1).ThenBy(x => x.cost).Select(x => x.b).FirstOrDefault(); if (to != null) To(to);
        }
        private void To(Btn b)
        {
            if (b == null) { at = null; if (ring != null) ring.enabled = false; return; } at = b; where = Center(b); if (ring == null) { ring = Ui.Img("padring", transform, new Color(1, 1, 1, 0.14f), 14); ring.rectTransform.anchorMin = ring.rectTransform.anchorMax = ring.rectTransform.pivot = new Vector2(0.5f, 0.5f); } ring.enabled = true; ring.transform.SetAsLastSibling(); Sound.Play("tick", 0.18f, 1.3f);
            var sr = b.GetComponentInParent<ScrollRect>(); if (sr == null) return; var view = sr.viewport; var c = view.InverseTransformPoint(b.Rect.TransformPoint(b.Rect.rect.center)); float half = b.Rect.rect.height / 2 + 8, top = view.rect.yMax - c.y - half, bottom = c.y - half - view.rect.yMin; var o = sr.content.anchoredPosition; if (top < 0) o.y += top; else if (bottom < 0) o.y -= bottom; sr.content.anchoredPosition = o;
        }
        private void Leave() { used = false; at = null; if (ring != null) ring.enabled = false; }
    }
}
