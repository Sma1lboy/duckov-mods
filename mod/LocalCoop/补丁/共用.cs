using System.Collections.Generic;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using LocalCoop;
using NetCoop;
using UnityEngine;
using Split = LocalCoop.Coop;
using Ring = LocalCoop.Zone;

namespace Coop
{
    // 本地分屏和联机都要改的地方，每处只补一次，在这里分情况：
    //   Split.Live   本机有两个以上的人：画面、手柄、面板、Scope
    //   Split.Rules  本机多人，而且不在联机的局里：倒地、撤离、敌人找谁由本机判定
    //   World.On     在联机的局里：这些由房主判定

    // ---- 角色和枪的更新：远程的替身不跑原版更新，额外玩家在 Scope 里跑 ----
    [HarmonyPatch(typeof(CharacterMainControl), "Update")] internal static class DuckUpdate
    {
        private static bool Prefix(CharacterMainControl __instance, out Scope.Token __state) { __state = default; if (Body.Is(__instance)) return false; var p = Split.Of(__instance); if (p != null && (p.Index > 0 || Screens.Doer != null)) __state = Scope.As(p); return true; }
        private static void Finalizer(Scope.Token __state) => __state.Dispose();
    }
    [HarmonyPatch(typeof(ItemAgent_Gun), "Update")] internal static class GunUpdate
    {
        private static bool Prefix(ItemAgent_Gun __instance, out Scope.Token __state) { __state = default; if (Body.Is(__instance.Holder)) { Body.GunTick(__instance); return false; } var p = Split.Extra(__instance.Holder); if (p != null) __state = Scope.As(p); return true; }
        private static void Finalizer(Scope.Token __state) => __state.Dispose();
    }

    // ---- 存盘：先写额外玩家的装备文件，再处理联机日志，次序不能反 ----
    [HarmonyPatch] internal static class Saved
    { private static IEnumerable<System.Reflection.MethodBase> TargetMethods() { foreach (var m in AccessTools.GetDeclaredMethods(typeof(Saves.SavesSystem))) if (m.Name == "SaveFile") yield return m; } private static void Postfix() { List<int> ok; try { ok = LocalCoop.Gear.Flush(); } catch (System.Exception e) { Debug.LogError("[Coop] 额外玩家的装备没写成: " + e); ok = new List<int>(); } Journal.OnSaved(ok); } }

    // ---- 倒地和友伤 ----
    [HarmonyPatch(typeof(Health), "CurrentHealth", MethodType.Setter)] internal static class HealthFloor
    { private static void Prefix(Health __instance, ref float value) { if (value > 0f) return; if (World.On ? World.Catch(__instance) : Split.Active && Down.Catch(__instance)) value = 0.01f; } }
    [HarmonyPatch(typeof(Health), "Hurt")] internal static class HurtGate
    {
        private static bool Prefix(Health __instance, DamageInfo damageInfo, ref bool __result)
        {
            if (Split.Live) { var from = damageInfo.fromCharacter; var to = __instance.TryGetCharacter(); if ((object)from != null && !damageInfo.isFromBuffOrEffect && (object)to != (object)from && Split.Of(from) != null && Split.Of(to) != null) { __result = false; return false; } }
            return World.OnHurt(__instance, damageInfo, ref __result);
        }
    }
    /// <summary>脚边有倒地的队友时，互动键用来救人。</summary>
    [HarmonyPatch(typeof(InputManager), "Interact")] internal static class InteractGate
    {
        private static bool Prefix()
        {
            if (Net.Active && World.Reachable() != null) return false; if (!Split.Live) return true; var p = Split.Players[0]; if (Split.Rules && Down.TryRevive(p)) return false;
            var t = p.Duck.GetInteractableTargetToInteract(); if (Screens.Opens(p, t) && Screens.Busy(p)) return false; Screens.Talk(p); return true;
        }
    }

    // ---- 敌人和刷新距离按最近的玩家算 ----
    [HarmonyPatch(typeof(SetActiveByPlayerDistance), "FixedUpdate")] internal static class NearAny
    {
        private static bool Prefix(SetActiveByPlayerDistance __instance)
        {
            bool host = Net.Active && Net.IsHost && Travel.Trip != 0 && CharacterMainControl.Main != null; if (!host && !Split.Rules) return true; var l = Game.Nearby(__instance); if (l == null) return host; float d = __instance.Distance * __instance.Distance;
            foreach (var g in l) { if (g == null) continue; bool on = (host ? World.NearestSqr(g.transform.position) : Split.NearestSqr(g.transform.position)) < d; if (g.activeSelf != on) g.SetActive(on); } return false;
        }
    }
    /// <summary>「直接追玩家」的敌人改追最近的、没倒地的人。</summary>
    [HarmonyPatch(typeof(AICharacterController), "Update")] internal static class TraceNearest
    {
        private static void Prefix(AICharacterController __instance, out float __state)
        {
            __state = __instance.forceTracePlayerDistance; bool host = Net.Active && Net.IsHost && Travel.Trip != 0; if (!host && !Split.Rules || __state <= 0.5f) return; var me = __instance.CharacterMainControl; if (me == null || !Team.IsEnemy(me.Team, Teams.player)) return;
            CharacterMainControl best = null; float d = __state * __state; var at = me.transform.position; foreach (var c in host ? World.Standing() : Split.Standing()) { float s = (c.transform.position - at).sqrMagnitude; if (s < d) { d = s; best = c; } }
            __instance.forceTracePlayerDistance = 0; if (best != null) __instance.searchedEnemy = best.mainDamageReceiver;
        }
        private static void Finalizer(AICharacterController __instance, float __state) { if (__instance != null) __instance.forceTracePlayerDistance = __state; }
    }

    // ---- 传送：本机的人一起走；客机要向房主报备 ----
    [HarmonyPatch(typeof(CharacterMainControl), "SetPosition")] internal static class Teleported
    {
        /// <summary>换子场景后的几秒内，主角被放到新位置时大家跟着走。</summary>
        public static float Until;
        private static void Postfix(CharacterMainControl __instance, Vector3 pos)
        { if (Net.IsClient && __instance == Scope.RealMain) Net.Jumped(pos); if (!Split.Live || Time.unscaledTime > Until || (object)__instance != (object)Split.Players[0].Duck) return; Until = 0; Split.Gather(pos); }
    }

    // ---- 丢东西：基础装备落地就消失，联机时由房主来丢 ----
    [HarmonyPatch(typeof(ItemExtensions), "Drop", typeof(Item), typeof(Vector3), typeof(bool), typeof(Vector3), typeof(float))] internal static class DropGate
    {
        private static bool Prefix(Item item, Vector3 pos, bool createRigidbody, Vector3 dropDirection, float randomAngle, ref DuckovItemAgent __result)
        { if (Split.Active && Kit.Is(item)) { Kit.Vanish(item, pos); __result = null; return false; } if (World.OnDrop(item, pos, createRigidbody, dropDirection, randomAngle)) return true; __result = null; return false; }
        private static void Postfix(DuckovItemAgent __result) => World.OnDropped(__result);
    }

    // ---- 撤离：所有还站着的人都要在圈里 ----
    [HarmonyPatch(typeof(CountDownArea), "OnTriggerEnter")] internal static class ZoneIn
    { private static bool Prefix(CountDownArea __instance, Collider other, HashSet<CharacterMainControl> ___hoveringMainCharacters) => Gate(__instance, other, ___hoveringMainCharacters, true); internal static bool Gate(CountDownArea a, Collider other, HashSet<CharacterMainControl> inside, bool enter) { if (World.On) return false; if (!Split.Rules) return true; var c = other.GetComponent<CharacterMainControl>(); if (a.enabled && Split.Of(c) != null) { if (enter) inside.Add(c); else inside.Remove(c); Ring.Check(a, inside); } return false; } }
    [HarmonyPatch(typeof(CountDownArea), "OnTriggerExit")] internal static class ZoneOut
    { private static bool Prefix(CountDownArea __instance, Collider other, HashSet<CharacterMainControl> ___hoveringMainCharacters) => ZoneIn.Gate(__instance, other, ___hoveringMainCharacters, false); }
    /// <summary>有人在自己的画面里开着商店时，倒数照常走。</summary>
    [HarmonyPatch(typeof(CountDownArea), "Update")] internal static class ZoneTick
    {
        private static void Prefix(CountDownArea __instance, HashSet<CharacterMainControl> ___hoveringMainCharacters, out Duckov.UI.View __state)
        {
            __state = Screens.Hide(Screens.Confined); if (!__instance.enabled) return; if (World.On) { if (!World.Evacuating) World.CheckZone(__instance, ___hoveringMainCharacters); return; }
            if (Split.Rules && (___hoveringMainCharacters.Count > 0 || Ring.Now == __instance)) Ring.Check(__instance, ___hoveringMainCharacters);
        }
        private static void Finalizer(Duckov.UI.View __state) => Screens.Show(__state);
    }
}
