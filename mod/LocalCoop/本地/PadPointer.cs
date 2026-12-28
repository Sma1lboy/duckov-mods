using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;

namespace LocalCoop
{
    /// <summary>
    /// 手柄的界面光标。自己发出指针事件，不碰真正的鼠标，所以玩家 2 逛商店时，玩家 1 的键鼠照常瞄准。
    /// 左摇杆移动，A 点击或拖动，X 右键，Y 快速操作（买、卖、转移），LB/RB 翻页，右摇杆滚动，B 返回。
    /// </summary>
    internal static class PadPointer
    {
        private static Vector2 at; private static Player user; private static bool on, shared; private static GameObject arrow; private static RectTransform mark; private static UnityEngine.UI.Image ring; private static TMPro.TextMeshProUGUI tag;
        private static Mouse ghost, real; private static readonly Dictionary<InputActionAsset, (UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice>? before, int seen)> assets = new Dictionary<InputActionAsset, (UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice>?, int)>();
        private static PointerEventData ev; private static readonly List<RaycastResult> hits = new List<RaycastResult>(); private static readonly List<GameObject> hover = new List<GameObject>(); private static float clickAt; private static GameObject clickOn; private static int clicks; private static bool dragging;

        public static bool Active => on; public static Player User => user; public static Vector2 At => at;
        /// <summary>直接读鼠标的界面代码改读这里。</summary>
        public static Mouse MouseNow() => on && ghost != null && ghost.added ? ghost : Mouse.current;
        public static Pointer PointerNow() => on && ghost != null && ghost.added ? ghost : Pointer.current;
        public static bool ClickedNow => on && user != null && user.Pad.buttonSouth.wasPressedThisFrame;

        public static void Tick()
        {
            var who = Pick(); if (who == null || EventSystem.current == null) { Off(); return; } if (!on || user != who) { if (!on || !shared) Begin(who); user = who; }
            OnlyReal(); var g = who.Pad; var zone = Zone(); var v = g.leftStick.ReadValue(); if (v.magnitude < 0.06f) v = Vector2.zero; var from = at; at += v * v.magnitude * zone.height * 1.1f * Time.unscaledDeltaTime; at = new Vector2(Mathf.Clamp(at.x, zone.xMin + 1, zone.xMax - 2), Mathf.Clamp(at.y, zone.yMin + 1, zone.yMax - 2));
            Draw(); var p = Screens.Owner; using (shared || p == null ? default : Scope.As(p)) { Point(at - from); Buttons(g); } Ghost(g, at - from);
        }

        /// <summary>自己开的界面自己操作；暂停、结算、对话、读图谁都能操作。</summary>
        private static Player Pick()
        {
            bool all = GameManager.Paused || SceneLoader.IsSceneLoading || View.ActiveView is ClosureView || View.ActiveView == null && (Dialogues.DialogueUI.Active || CustomFaceUI.ActiveView != null); shared = all;
            if (!all) { var o = Screens.Owner; return o != null && o.Pad != null && !o.Lost ? o : null; }
            Player best = null; foreach (var p in Coop.Players) { if (p.Pad == null || p.Lost) continue; if (best == null || p == user) best = p; } foreach (var p in Coop.Players) if (p.Pad != null && !p.Lost && (p.Pad.leftStick.ReadValue().sqrMagnitude > 0.2f || p.Pad.buttonSouth.isPressed || p.Pad.buttonEast.isPressed)) return p; return best;
        }
        private static Rect Zone() => !shared && Screens.Confined && user.Cam != null ? user.Cam.pixelRect : new Rect(0, 0, Screen.width, Screen.height);

        private static void Begin(Player who)
        {
            Release(); on = true; user = who; at = Zone().center; ev = new PointerEventData(EventSystem.current) { pointerId = 90 + who.Index };
            if (ghost == null || !ghost.added) { real = Mouse.current; ghost = InputSystem.AddDevice<Mouse>("LocalCoopCursor"); if (real != null) real.MakeCurrent(); InputSystem.onAfterUpdate += KeepReal; }
        }
        /// <summary>自带的输入模块只认真键鼠，否则虚拟鼠标的每次点击会算两遍。每个场景的事件系统不同，所以每帧核对。</summary>
        private static void OnlyReal()
        {
            var m = EventSystem.current.GetComponent<InputSystemUIInputModule>(); var a = m != null ? m.actionsAsset : null; if (a == null) return; int n = InputSystem.devices.Count; bool known = assets.TryGetValue(a, out var was); if (known && was.seen == n && a.devices.HasValue) return;
            assets[a] = (known ? was.before : a.devices, n); a.devices = new UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice>(InputSystem.devices.Where(d => d != ghost && (d is Keyboard || d is Mouse)).ToArray());
        }
        private static void KeepReal() { if (Mouse.current == ghost && real != null && real.added) real.MakeCurrent(); }
        public static void Off() { if (!on) return; Release(); on = false; user = null; if (mark != null) mark.Show(false); }
        /// <summary>退出合作时撤掉虚拟鼠标。</summary>
        public static void Drop() { Off(); InputSystem.onAfterUpdate -= KeepReal; if (ghost != null && ghost.added) InputSystem.RemoveDevice(ghost); ghost = null; foreach (var a in assets) if (a.Key != null) a.Key.devices = a.Value.before; assets.Clear(); if (arrow != null) Object.Destroy(arrow); arrow = null; mark = null; }

        /// <summary>给直接读鼠标状态的代码（提示框、拖拽图标、右键菜单、建造）用。</summary>
        private static void Ghost(Gamepad g, Vector2 delta)
        { if (ghost == null || !ghost.added) return; var s = new MouseState { position = at, delta = delta }.WithButton(MouseButton.Left, g.buttonSouth.isPressed).WithButton(MouseButton.Right, g.buttonWest.isPressed); InputSystem.QueueStateEvent(ghost, s); }

        private static void Draw()
        {
            if (arrow == null) { var c = Ui.Canvas("Cursor", 32000); arrow = c.gameObject; Object.DontDestroyOnLoad(arrow); ring = Ui.Img("p", c.transform, Color.white, Ui.Ring); mark = ring.rectTransform; mark.anchorMin = mark.anchorMax = Vector2.zero; mark.pivot = Vector2.one * 0.5f; mark.sizeDelta = new Vector2(38, 38); Ui.Img("d", mark, Color.white, Ui.Disc).rectTransform.Pin(0.5f, 0.5f, 0, 0, 11, 11); var b = Ui.Img("b", mark, Color.white).Rounded(7); b.rectTransform.Pin(0.5f, 0.5f, 34, -24, 38, 24); b.name = "LC_badge"; tag = Ui.Label("t", b.transform, "", 17, Ui.Ink, TMPro.TextAlignmentOptions.Center, true); tag.rectTransform.Fill(); }
            mark.Show(true); mark.position = at; ring.color = user.Color; tag.transform.parent.GetComponent<UnityEngine.UI.Image>().color = user.Color; tag.Set("P" + (user.Index + 1));
        }

        // ---- 指针事件，次序和 Unity 自带的输入模块一致 ----
        private static void Point(Vector2 delta)
        {
            ev.Reset(); ev.position = at; ev.delta = delta; ev.scrollDelta = Vector2.zero; hits.Clear(); EventSystem.current.RaycastAll(ev, hits); ev.pointerCurrentRaycast = hits.FirstOrDefault(h => h.gameObject != null); var top = ev.pointerCurrentRaycast.gameObject;
            var chain = new List<GameObject>(); for (var t = top != null ? top.transform : null; t != null; t = t.parent) chain.Add(t.gameObject);
            foreach (var h in hover.ToList()) if (h == null) hover.Remove(h); else if (!chain.Contains(h)) { hover.Remove(h); ExecuteEvents.Execute(h, ev, ExecuteEvents.pointerExitHandler); } ev.pointerEnter = top;
            for (int i = 0; i < chain.Count; i++) if (!hover.Contains(chain[i])) { hover.Add(chain[i]); ExecuteEvents.Execute(chain[i], ev, ExecuteEvents.pointerEnterHandler); } if (delta != Vector2.zero && top != null) ExecuteEvents.ExecuteHierarchy(top, ev, ExecuteEvents.pointerMoveHandler);
            if (ev.pointerDrag != null && delta != Vector2.zero)
            {
                if (!dragging && (at - ev.pressPosition).sqrMagnitude > 144f) { ExecuteEvents.Execute(ev.pointerDrag, ev, ExecuteEvents.beginDragHandler); dragging = ev.dragging = true; if (ev.pointerPress != null && ev.pointerPress != ev.pointerDrag) { ExecuteEvents.Execute(ev.pointerPress, ev, ExecuteEvents.pointerUpHandler); ev.eligibleForClick = false; ev.pointerPress = null; } }
                if (dragging) ExecuteEvents.Execute(ev.pointerDrag, ev, ExecuteEvents.dragHandler);
            }
        }
        private static void Buttons(Gamepad g)
        {
            if (g.buttonSouth.wasPressedThisFrame) Down(PointerEventData.InputButton.Left); if (g.buttonSouth.wasReleasedThisFrame) Up(); if (!on) return;
            if (g.buttonWest.wasPressedThisFrame) { Down(PointerEventData.InputButton.Right); Up(); }
            float s = g.rightStick.ReadValue().y; if (Mathf.Abs(s) > 0.3f && ev.pointerCurrentRaycast.gameObject != null) { ev.scrollDelta = new Vector2(0, s * 14f * Time.unscaledDeltaTime); ExecuteEvents.ExecuteHierarchy(ev.pointerCurrentRaycast.gameObject, ev, ExecuteEvents.scrollHandler); }
            if (!GameManager.Paused && !SceneLoader.IsSceneLoading) { if (g.buttonNorth.wasPressedThisFrame) Raise("OnFastPick"); if (g.leftShoulder.wasPressedThisFrame) Raise("OnPreviousPage"); if (g.rightShoulder.wasPressedThisFrame) Raise("OnNextPage"); }
            if (g.buttonEast.wasPressedThisFrame) { if (GameManager.Paused) PauseMenu.Hide(); else if (Layout.Back()) { } else if (View.ActiveView != null && !(View.ActiveView is ClosureView)) AccessTools.Method(typeof(View), "TryQuit").Invoke(View.ActiveView, null); }
            if (SceneLoader.IsSceneLoading && g.buttonSouth.wasPressedThisFrame && SceneLoader.LoadingComment == "Wait for click...") AccessTools.Field(typeof(SceneLoader), "clicked").SetValue(SceneLoader.Instance, true);
        }
        private static void Raise(string e) { if (AccessTools.Field(typeof(UIInputManager), e)?.GetValue(null) is System.Delegate d) d.DynamicInvoke(new UIInputEventData()); }

        private static void Down(PointerEventData.InputButton b)
        {
            ev.Reset();
            var top = ev.pointerCurrentRaycast.gameObject; ev.button = b; ev.eligibleForClick = true; ev.pressPosition = at; ev.pointerPressRaycast = ev.pointerCurrentRaycast; ev.useDragThreshold = true; ev.dragging = dragging = false;
            if (top == null) { ev.pointerPress = ev.rawPointerPress = ev.pointerDrag = null; return; }
            var sel = ExecuteEvents.GetEventHandler<ISelectHandler>(top); if (sel != EventSystem.current.currentSelectedGameObject) EventSystem.current.SetSelectedGameObject(null, ev);
            var press = ExecuteEvents.ExecuteHierarchy(top, ev, ExecuteEvents.pointerDownHandler) ?? ExecuteEvents.GetEventHandler<IPointerClickHandler>(top); clicks = press == clickOn && Time.unscaledTime - clickAt < 0.35f ? clicks + 1 : 1; clickOn = press; clickAt = Time.unscaledTime; ev.clickCount = clicks; ev.clickTime = clickAt;
            ev.pointerPress = press; ev.rawPointerPress = top; ev.pointerDrag = b == PointerEventData.InputButton.Left ? ExecuteEvents.GetEventHandler<IDragHandler>(top) : null; if (ev.pointerDrag != null) ExecuteEvents.Execute(ev.pointerDrag, ev, ExecuteEvents.initializePotentialDrag);
        }
        private static void Up()
        {
            if (ev == null) return; var top = ev.pointerCurrentRaycast.gameObject; var press = ev.pointerPress; ev.Reset(); if (press != null) ExecuteEvents.Execute(press, ev, ExecuteEvents.pointerUpHandler); if (ev == null) return; ev.Reset(); var click = top != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(top) : null; bool talk = Dialogues.DialogueUI.Active && View.ActiveView == null && !GameManager.Paused;
            if (ev.eligibleForClick && press != null && press == click) ExecuteEvents.Execute(press, ev, ExecuteEvents.pointerClickHandler); else if (dragging && top != null) ExecuteEvents.ExecuteHierarchy(top, ev, ExecuteEvents.dropHandler); else if (talk && Dialogues.DialogueUI.instance != null) AccessTools.Method(typeof(Dialogues.DialogueUI), "Confirm")?.Invoke(Dialogues.DialogueUI.instance, null);
            if (ev == null) return; if (dragging && ev.pointerDrag != null) ExecuteEvents.Execute(ev.pointerDrag, ev, ExecuteEvents.endDragHandler); dragging = ev.dragging = false; ev.pointerPress = ev.rawPointerPress = ev.pointerDrag = null; ev.eligibleForClick = false;
            // 不留选中状态，否则玩家 1 按空格会再点一次；输入框除外
            var s = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null; if (s != null && s.GetComponent<TMPro.TMP_InputField>() == null) EventSystem.current.SetSelectedGameObject(null);
        }
        private static void Release()
        {
            if (ev == null) return; if (dragging && ev.pointerDrag != null) ExecuteEvents.Execute(ev.pointerDrag, ev, ExecuteEvents.endDragHandler); foreach (var h in hover) if (h != null) ExecuteEvents.Execute(h, ev, ExecuteEvents.pointerExitHandler); hover.Clear(); dragging = false; ev.pointerPress = ev.pointerDrag = null;
        }
    }

    /// <summary>几处界面直接读 Mouse.current，改成读当前光标。</summary>
    [HarmonyPatch] internal static class CursorReaders
    {
        private static readonly System.Reflection.MethodInfo mouse = AccessTools.PropertyGetter(typeof(Mouse), "current"), pointer = AccessTools.PropertyGetter(typeof(Pointer), "current");
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            foreach (var (t, n) in new[] { ("FollowCursor", "Update"), ("ItemHoveringUI", "RefreshPosition"), ("ItemOperationMenu", "Update"), ("Tooltips", "RefreshPosition"), ("ItemDraggingPointerDisplay", "Update"), ("ItemDraggingPointerDisplay", "RefreshPosition"), ("BuilderView", "UpdateContextMenuIndicator") })
            { var k = AccessTools.TypeByName("Duckov.UI." + t) ?? AccessTools.TypeByName("Duckov.Buildings.UI." + t) ?? AccessTools.TypeByName(t); var m = k != null ? AccessTools.Method(k, n) : null; if (m != null) yield return m; else Debug.LogWarning("[LocalCoop] 找不到 " + t + "." + n); }
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        { foreach (var i in code) { if (i.Calls(mouse)) i.operand = AccessTools.Method(typeof(PadPointer), "MouseNow"); else if (i.Calls(pointer)) i.operand = AccessTools.Method(typeof(PadPointer), "PointerNow"); yield return i; } }
    }
    [HarmonyPatch(typeof(UIInputManager), "Point", MethodType.Getter)] internal static class CursorPoint { private static bool Prefix(ref Vector2 __result) { if (!PadPointer.Active) return true; __result = PadPointer.At; return false; } }
    [HarmonyPatch(typeof(UIInputManager), "WasClickedThisFrame", MethodType.Getter)] internal static class CursorClick { private static bool Prefix(ref bool __result) { if (!PadPointer.Active) return true; __result = PadPointer.ClickedNow; return false; } }
}
