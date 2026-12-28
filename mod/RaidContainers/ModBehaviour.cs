using HarmonyLib;
using UnityEngine;

namespace RaidContainers
{
    /// <summary>背包自己装东西，宠物背包变成安全箱。需要先启用 HarmonyLib。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        private Harmony harmony;

        private void OnEnable() { harmony = new Harmony("RaidContainers"); harmony.PatchAll(typeof(ModBehaviour).Assembly); Unpack.Hook();
            foreach (var p in harmony.GetPatchedMethods()) Debug.Log("[RaidContainers] 已挂上 " + p.DeclaringType?.Name + "." + p.Name); }
        private void OnDisable() { harmony?.UnpatchAll("RaidContainers"); SafeBox.Release(); Packs.Reset(); Unpack.Unhook(); }

        private float next;
        private void Update()
        {
            if (Time.unscaledTime < next || !LevelManager.LevelInited) return;
            next = Time.unscaledTime + 0.2f; var me = CharacterMainControl.Main;
            if (me == null || me.CharacterItem == null || me.Health.IsDead) return;
            SafeBox.Tick(me); Packs.Police(me);
        }
    }

    [HarmonyPatch(typeof(CharacterMainControl), "UpdateInventoryCapacity")]
    internal static class CapacityPatch
    {
        [HarmonyPriority(Priority.First)] // 要先把后段的东西装进背包，「多格物品」再改格子数
        private static bool Prefix(CharacterMainControl __instance) => Packs.BeforeResize(__instance);
        private static void Postfix(CharacterMainControl __instance) => Packs.AfterResize(__instance);
    }

    /// <summary>安全箱变大后，读档时要先有足够的格子，否则后面的东西会放不进去。</summary>
    [HarmonyPatch(typeof(PetProxy), "Start")]
    internal static class PetLoadPatch
    {
        private static void Prefix(PetProxy __instance) { if (__instance.Inventory != null && __instance.Inventory.Capacity < 64) __instance.Inventory.SetCapacity(64); }
    }
}
