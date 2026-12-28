using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using Saves;
using UnityEngine;

namespace LocalCoop
{
    // ---- 额外玩家自己的更新都放进 Scope ----
    [HarmonyPatch] internal static class DuckScope
    {
        private static IEnumerable<MethodBase> TargetMethods()
        { var names = new HashSet<string> { "UseItem", "PickupItem", "Interact" }   /* Update 在 补丁/共用.cs */; return AccessTools.GetDeclaredMethods(typeof(CharacterMainControl)).Where(m => names.Contains(m.Name)); }
        private static void Prefix(CharacterMainControl __instance, out Scope.Token __state) { var p = Coop.Of(__instance); __state = p == null || p.Index == 0 && Screens.Doer == null ? default : Scope.As(p); }
        private static void Finalizer(Scope.Token __state) => __state.Dispose();
    }
    /// <summary>背包格子数单独算。不能放进 Scope：「背包与安全箱」只记一个人的背包，轮流当主角会串包。</summary>
    [HarmonyPatch(typeof(CharacterMainControl), "LateUpdate")] internal static class OwnCapacity { private static void Postfix(CharacterMainControl __instance) { if (Coop.Extra(__instance) != null) Bags.Fit(__instance); } }

    // ---- 存档：任何时候都只存真正的主角，额外玩家另存 ----
    [HarmonyPatch] internal static class SaveReal
    {
        private static IEnumerable<MethodBase> TargetMethods()
        { yield return AccessTools.Method(typeof(LevelManager), "SaveMainCharacter"); yield return AccessTools.Method(typeof(LevelManager), "NotifyEvacuated"); yield return AccessTools.Method(typeof(LevelManager), "NotifySaveBeforeLoadScene"); yield return AccessTools.Method(typeof(SavesSystem), "CollectSaveData"); }
        private static void Prefix(out Scope.Token __state) => __state = Scope.Real();
        private static void Finalizer(Scope.Token __state) => __state.Dispose();
    }
    [HarmonyPatch(typeof(SavesSystem), "CollectSaveData")] internal static class CollectGear { private static void Postfix() => Gear.Collect(); }

    // ---- 镜头和视野 ----
    [HarmonyPatch(typeof(GameCamera), "UpdateAimOffsetNormal")] internal static class MainOffset
    {
        private static bool Prefix(GameCamera __instance, float deltaTime)
        { if (!Coop.Live || Coop.Players[0].Cam == null) return true; var o = Views.Offset(Coop.Players[0], new Vector2(Game.OffX(__instance), Game.OffZ(__instance)), Game.MaxOff(__instance), Game.OffFactor(__instance), deltaTime); Game.OffX(__instance) = o.x; Game.OffZ(__instance) = o.y; return false; }
    }
    [HarmonyPatch(typeof(GameCamera), "UpdateFov")] internal static class MainFov
    { private static void Postfix(GameCamera __instance) { if (Coop.Live && Coop.Players.Count == 2) __instance.mainVCam.m_Lens.FieldOfView = Views.Widen(Mathf.Lerp(__instance.defaultFOV, __instance.adsFOV, Coop.Players[0].Duck.AdsValue)); } }
    [HarmonyPatch(typeof(GameCamera), "IsOffScreen")] internal static class AnyScreen
    { private static bool Prefix(Vector3 woorldPos, ref bool __result) { if (!Coop.Live) return true; __result = Views.OffScreen(woorldPos); return false; } }
    [HarmonyPatch(typeof(FogOfWarManager), "Update")] internal static class FogAll { private static void Postfix(FogOfWarManager __instance) { if (Coop.Live && __instance.fogOfWar != null) Views.FogBounds(__instance); } }
    [HarmonyPatch(typeof(CameraShaker), "Shake")] internal static class OwnShake
    { private static bool Prefix(Vector3 velocity) { var p = Scope.Now; if (p == null) return true; p.Shake += velocity * 2f; return false; } }

    /// <summary>头顶气泡画在能看见说话人的那个画面里。</summary>
    [HarmonyPatch(typeof(Duckov.UI.DialogueBubbles.DialogueBubble), "UpdatePosition")] internal static class BubbleView
    {
        private static void Postfix(Duckov.UI.DialogueBubbles.DialogueBubble __instance)
        {
            if (!Coop.Live || __instance.Target == null || !(__instance.transform.parent is RectTransform area)) return; var at = __instance.Target.position + Vector3.up * 2f; var own = Coop.Of(__instance.Target.GetComponent<CharacterMainControl>()); Camera see = own != null ? own.Cam : null;
            if (see == null) foreach (var p in Coop.Players) { if (p.Cam == null) continue; var v = p.Cam.WorldToViewportPoint(at); if (v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1) { see = p.Cam; break; } }
            if (see != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(area, see.WorldToScreenPoint(at), null, out var l)) __instance.transform.localPosition = l; else __instance.transform.localPosition = Vector3.one * 1e6f;
        }
    }

    // ---- 输入 ----
    [HarmonyPatch(typeof(InputManager), "ClampMousePosInWindow")] internal static class MouseInView
    {
        private static bool Prefix(ref Vector2 mousePosition, ref Vector2 deltaValue)
        { if (!Coop.Live || Coop.Players[0].Cam == null) return true; var r = Coop.Players[0].Cam.pixelRect; var z = new Vector2(Mathf.Clamp(mousePosition.x, r.xMin, r.xMax), Mathf.Clamp(mousePosition.y, r.yMin, r.yMax)); deltaValue = z - mousePosition; mousePosition = z; return false; }
    }
    [HarmonyPatch(typeof(InputManager), "AddRecoil")] internal static class PadRecoil
    {
        private static bool Prefix(InputManager __instance, ItemAgent_Gun gun)
        {
            if (!Coop.Live || gun == null) return true; var p = Scope.Now ?? Coop.Players[0]; if (p.Keyboard) return true;
            float h = Random.Range(gun.RecoilHMin, gun.RecoilHMax) * gun.RecoilScaleH / Mathf.Max(0.1f, gun.CharacterRecoilControl) * LevelManager.Rule.RecoilMultiplier; p.Driver.Kick(h * (Random.value < 0.5f ? 1 : -1)); return false;
        }
    }
    [HarmonyPatch(typeof(CharacterInputControl), "OnUIInventoryInput")] internal static class MainBag
    {
        private static bool Prefix(UnityEngine.InputSystem.InputAction.CallbackContext context)
        { if (!Coop.Live || !Coop.Raid || GameManager.Paused || View.ActiveView != null && !Screens.ByExtra || Coop.Players[0].Panel == null) return true; if (context.performed && Coop.Players[0].Alive) { var p = Coop.Players[0].Panel; if (p.Open) p.Close(); else p.Show(null); } return false; }
    }
    [HarmonyPatch(typeof(Duckov.UI.InventoryView), "Show")] internal static class NoFullBag { private static bool Prefix() => !(Coop.Live && Coop.Raid); }

    /// <summary>自己的物品面板开着时，取消键先关面板。</summary>
    [HarmonyPatch(typeof(PauseMenu), "Toggle")] internal static class EscClosesBag { private static bool Prefix() { if (!Coop.Live || GameManager.Paused) return true; var p = Coop.Players[0].Panel; if (p == null || !p.Open || !Coop.Players[0].Keyboard) return true; p.Close(); return false; } }

// ---- 换子场景：主角被放到新位置时大家一起走 ----

    // ---- 搜箱子 ----
    [HarmonyPatch(typeof(InteractableLootbox), "StartLoot")] internal static class OwnLoot
    {
        private static bool Prefix(InteractableLootbox __instance, CharacterMainControl ___interactCharacter, ref bool __result)
        { var p = LootPanel.For(___interactCharacter); if (p == null || __instance.Inventory == null) return true; p.Panel.Show(__instance); __result = true; return false; }
    }

    // ---- 撤离：所有还站着的人都要在圈里 ----
    internal static class Zone
    {
        /// <summary>有人在里面的撤离区，和里面的人。</summary>
        public static CountDownArea Now; public static readonly HashSet<CharacterMainControl> Inside = new HashSet<CharacterMainControl>(); public static bool Running;
        private static readonly MethodInfo begin = AccessTools.Method(typeof(CountDownArea), "BeginCountDown"), abort = AccessTools.Method(typeof(CountDownArea), "AbortCountDown"); private static readonly AccessTools.FieldRef<CountDownArea, bool> going = AccessTools.FieldRefAccess<CountDownArea, bool>("countingDown");
        public static void Check(CountDownArea a, HashSet<CharacterMainControl> inside)
        {
            // 传送和复活时物理的离开事件不可靠，有触发体就直接看人在不在里面
            var zone = a.GetComponent<Collider>(); if (zone != null) { inside.Clear(); foreach (var p in Coop.Players) if (p.Duck != null) { var at = p.Duck.transform.position + Vector3.up * 0.4f; if ((zone.ClosestPoint(at) - at).sqrMagnitude < 0.01f) inside.Add(p.Duck); } }
            inside.RemoveWhere(c => c == null); int alive = 0, ready = 0; foreach (var p in Coop.Players) { if (!p.Alive) continue; alive++; if (inside.Contains(p.Duck)) ready++; } bool all = alive > 0 && ready == alive;
            if (all && !going(a)) begin.Invoke(a, null); else if (!all && going(a)) abort.Invoke(a, null);
            if (ready > 0) { Now = a; Inside.Clear(); Inside.UnionWith(inside); } else if (Now == a) { Now = null; Inside.Clear(); } Running = Now != null && going(Now);
        }
        public static void Clear() { Now = null; Inside.Clear(); Running = false; }
    }
}
