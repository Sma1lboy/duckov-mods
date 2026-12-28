using System.Collections.Generic;
using System.Linq;
using Duckov.Economy;
using Duckov.UI;
using HarmonyLib;
using ItemStatsSystem;
using LeTai.Asset.TranslucentImage;
using UnityEngine;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>
    /// 游戏自带的整屏界面（商店、任务、工作台、地图……）谁都能开。谁开的谁操作，界面缩进他自己的画面，其他人继续玩。
    /// 界面里写死的「主角」在这期间指打开的人：买到的进他的包，卖和交都从他的包里出。钱、任务、解锁、加成仍是存档的。
    /// 游戏同一时间只支持一个界面，第二个人会看到谁在用。
    /// </summary>
    internal static class Screens
    {
        private static Player owner, talker; private static float ended = -99, talked = -99; private static bool confined; private static float nextSource;
        private static readonly AccessTools.FieldRef<View> active = AccessTools.StaticFieldRefAccess<View>(AccessTools.Field(typeof(View), "_activeView"));
        /// <summary>要占用相机或整屏的界面，不能缩进小画面。</summary>
        private static readonly string[] whole = { "ClosureView", "IslandClosureView", "BuilderView", "GardenView", "GamingConsoleView", "GamingConsoleHUD", "FishingUI" };

        public static Player Owner => View.ActiveView != null ? owner : null;
        /// <summary>界面正开在某人自己的画面里。</summary>
        public static bool Confined => confined && View.ActiveView != null;
        /// <summary>界面的后续动作算在谁头上。买东西、领奖要等几帧才到手，所以关掉界面后再记几秒。只返回额外玩家。</summary>
        public static Player Doer => owner != null && owner.Index > 0 && owner.Duck != null && (View.ActiveView != null || Time.unscaledTime - ended < 4f) ? owner : null;
        public static bool ByExtra => Coop.Live && Owner != null && owner.Index > 0;

        public static void Talk(Player p) { talker = p; talked = Time.unscaledTime; }
        public static Player Talker => talker != null && talker.Duck != null && (Dialogues.DialogueUI.Active || Time.unscaledTime - talked < 4f) ? talker : null;
        private static Player Opener => Scope.Now ?? (Scope.Pinned ? Coop.Players[0] : Talker);

        public static void Reset() { Restore(); owner = talker = null; ended = -99; }
        public static void Changed()
        {
            if (!Coop.Live) return; var v = View.ActiveView; if (v == null) { ended = Time.unscaledTime; if (owner != null && owner.Hands != null) Game.InputCool(owner.Hands) = 0; confined = false; if (Coop.Live) Source(Coop.Players[0]); return; }
            owner = v is ClosureView ? Coop.Players[0] : Opener ?? Coop.Players[0]; confined = !whole.Contains(v.GetType().Name); if (confined) Confine(v); else Restore(); Debug.Log("[LocalCoop] " + owner.Name + " 打开 " + v.GetType().Name + (confined ? "" : "（整屏）"));
        }

        public static string BusyText => Owner.Name + Ui.L(" 正在用这类界面，等一下", " is using a screen. Hold on");
        /// <summary>别人占着界面时返回真，并提示是谁。</summary>
        public static bool Busy(Player p) { if (!Coop.Live || Owner == null || Owner == p) return false; Hud.Say(p, BusyText); return true; }
        /// <summary>互动后会打开界面的东西。</summary>
        public static bool Opens(Player p, InteractableBase t)
        {
            if (t == null || t is InteractablePickup || t is Duckov.Scenes.MultiSceneTeleporter || t is SimpleTeleporter || t is InteractableCarriable) return false;
            return t is InteractableLootbox ? p.IsMain && p.Keyboard && !Coop.Raid : !Coop.Raid || t.GetType() != typeof(InteractableBase);
        }
        public static void Quit(Player p) { if (Owner == p && View.ActiveView != null) using (Scope.As(p)) AccessTools.Method(typeof(View), "TryQuit").Invoke(View.ActiveView, null); }

        // ---- 排进自己的画面，见 Layout ----
        private static void Confine(View v) { Restore(); confined = true; Layout.Apply(v, Views.RectOf(owner)); Source(owner); }
        private static void Restore() { bool had = Layout.Clear(); confined = false; if (had && Coop.Live) Source(Coop.Players[0]); }
        /// <summary>原版界面的毛玻璃跟着换到打开者的画面。</summary>
        public static void Source(Player p)
        { var s = p.Cam != null ? p.Cam.GetComponent<TranslucentImageSource>() : null; if (s == null) return; foreach (var i in Resources.FindObjectsOfTypeAll<TranslucentImage>()) if (i != null && i.gameObject.scene.IsValid() && i.source != s && !i.name.StartsWith("LC_")) i.source = s; }
        public static void Tick() { if (!Confined) { if (Layout.Active && Time.unscaledTime > ended + 0.6f) Restore(); return; } Layout.Tick(); if (Time.unscaledTime > nextSource) { nextSource = Time.unscaledTime + 0.4f; Source(owner); } if (owner.Downed) Quit(owner); }

        // ---- 键盘归玩家 1，别人的界面对它来说不存在 ----
        public static View Hide(bool when) { if (!when || !Coop.Live) return null; var v = active(); if (v != null) active() = null; return v; }
        public static void Show(View v) { if (v != null && active() == null) active() = v; }
        /// <summary>第二个人想开界面时拦下。没有明确是谁开的，算当前使用者自己的后续界面。</summary>
        public static bool Refuse(View v) { if (!Coop.Live || Owner == null || v == View.ActiveView || v is ClosureView) return false; var by = Opener; if (by == null || by == Owner) return false; Hud.Say(by, BusyText); return true; }
    }

    [HarmonyPatch(typeof(ManagedUIElement), "Open")] internal static class OneScreen { private static bool Prefix(ManagedUIElement __instance) => !(__instance is View v) || !Screens.Refuse(v); }

    /// <summary>玩家 1 的快捷键、暂停键、准星，和撤离倒计时，不受别人开着的界面影响。</summary>
    [HarmonyPatch] internal static class NotMyScreen
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() { yield return AccessTools.Method(typeof(CharacterInputControl), "ShortCutInput"); yield return AccessTools.Method(typeof(UIInputManager), "OnInputActionCancel"); yield return AccessTools.Method(typeof(InputManager), "UpdateCursor"); }
        private static void Prefix(out View __state) => __state = Screens.Hide(Screens.ByExtra); private static void Finalizer(View __state) => Screens.Show(__state);
    }
    [HarmonyPatch] internal static class KeysAreP1
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() { foreach (var n in new[] { "OnInputActionConfirm", "OnInputActionNavigate", "OnInputActionFastPick", "OnInputActionUseItem", "OnInputActionDropItem", "OnInputActionNextPage", "OnInputActionPrevioursPage", "OnInputActionLockInventoryIndex", "OnInputWishlistHoveringItem" }) { var m = AccessTools.Method(typeof(UIInputManager), n); if (m != null) yield return m; } }
        private static bool Prefix() => !Screens.ByExtra;
    }
    [HarmonyPatch] internal static class KeysWait
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() { foreach (var n in new[] { "OnUIInventoryInput", "OnUIQuestViewInput", "OnUIMapInput" }) yield return AccessTools.Method(typeof(CharacterInputControl), n); }
        [HarmonyPriority(Priority.High)] private static bool Prefix(UnityEngine.InputSystem.InputAction.CallbackContext context, System.Reflection.MethodBase __originalMethod) { if (!Screens.ByExtra || Coop.Raid && __originalMethod.Name == "OnUIInventoryInput") return true; if (context.performed) Screens.Busy(Coop.Players[0]); return false; }
    }

    // ---- 界面触发、但要等几帧才执行的物品流动 ----
    [HarmonyPatch] internal static class UiItems
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        { var names = new HashSet<string> { "SendToPlayer", "SendToPlayerCharacter", "SendToPlayerCharacterInventory", "FindAllBelongsToPlayer", "GetItemCount", "ConsumeItems", "GetPlayerInventories", "IsInPlayerCharacter", "TryPlug" }; return AccessTools.GetDeclaredMethods(typeof(ItemUtilities)).Where(m => names.Contains(m.Name)); }
        private static void Prefix(out Scope.Token __state) { var p = Scope.Pinned ? null : Screens.Doer; __state = p == null ? default : Scope.As(p); }
        private static void Finalizer(Scope.Token __state) => __state.Dispose();
    }
    /// <summary>玩家 2 到 4 用界面时：基础装备不算数，玩家 1 的安全箱也不能动。</summary>
    [HarmonyPatch(typeof(ItemUtilities), "FindAllBelongsToPlayer")] internal static class OwnThings
    { private static void Postfix(List<Item> __result) { if (!Coop.Active) return; var pet = Scope.Now != null ? PetProxy.PetInventory : null; __result.RemoveAll(i => Kit.Is(i) || pet != null && i != null && i.InInventory == pet); } }
    [HarmonyPatch(typeof(Duckov.Economy.UI.StockShopView), "Setup")] internal static class ShopHidesSafe
    { private static void Postfix(InventoryDisplay ___petInventoryDisplay) { if (Scope.Now != null) ___petInventoryDisplay.gameObject.SetActive(false); } }
    /// <summary>任务奖励先进交任务的人的包，放不下再按原版进仓库待领区。</summary>
    [HarmonyPatch(typeof(Duckov.Quests.RewardItem), "SendItemToPlayerStorage")] internal static class RewardToDoer
    { private static bool Prefix(Item item) { var p = Coop.Live ? Scope.Now ?? Screens.Doer : null; if (p == null || p.Index == 0) return true; using (Scope.As(p)) return !ItemUtilities.SendToPlayerCharacterInventory(item); } }

    /// <summary>天赋、转职、建筑的加成永远加在存档主角身上，不管是谁点的。</summary>
    [HarmonyPatch] internal static class BonusToMain
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            foreach (var t in new[] { typeof(Duckov.PerkTrees.PerkBehaviour).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Duckov.PerkTrees.PerkBehaviour))) }.SelectMany(x => x)) foreach (var n in new[] { "OnUnlocked", "OnLocked" }) { var m = AccessTools.DeclaredMethod(t, n); if (m != null && !m.IsAbstract) yield return m; }
            yield return AccessTools.Method(typeof(Duckov.Endowment.EndowmentEntry), "ApplyModifiers"); yield return AccessTools.Method(typeof(Duckov.Endowment.EndowmentEntry), "DeleteModifiers"); yield return AccessTools.Method(typeof(Duckov.Buildings.BuildingEffect), "EnableEffects"); yield return AccessTools.Method(typeof(Duckov.Buildings.BuildingEffect), "DisableEffects");
        }
        private static void Prefix(out Scope.Token __state) => __state = Coop.Active ? Scope.Real() : default; private static void Finalizer(Scope.Token __state) => __state.Dispose();
    }

    /// <summary>对话结束后由剧情打开的界面，算在说话的人头上。</summary>
    [HarmonyPatch(typeof(InteractableBase), "InteractWithMainCharacter")] internal static class TalkerOpens
    { private static bool Prefix(InteractableBase __instance) { var p = Coop.Live && !Scope.Pinned ? Screens.Talker : null; if (p == null || p.Index == 0) return true; using (Scope.As(p)) p.Duck.Interact(__instance); return false; } }

    /// <summary>「到达某地」的任务，任何一人到了都算。</summary>
    [HarmonyPatch(typeof(Duckov.Quests.Tasks.QuestTask_ReachLocation), "Update")] internal static class AnyoneArrives
    {
        private static void Prefix(Transform ___target, float ___radius, bool ___finished, out Scope.Token __state)
        { __state = default; if (!Coop.Live || ___finished || ___target == null) return; foreach (var p in Coop.Players) if (p.Index > 0 && p.Alive && (p.Duck.transform.position - ___target.position).sqrMagnitude <= ___radius * ___radius) { __state = Scope.As(p); return; } }
        private static void Finalizer(Scope.Token __state) => __state.Dispose();
    }
}
