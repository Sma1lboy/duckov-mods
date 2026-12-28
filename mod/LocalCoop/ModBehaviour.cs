using System;
using HarmonyLib;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("PackSmokeTest")]   // 只给测试用

namespace LocalCoop
{
    /// <summary>
    /// 多人合作：本地分屏和局域网同一个模组。没有开始合作时，所有补丁直接放行。
    /// 名字必须叫 LocalCoop：游戏按它找入口、记开关，工坊里 1.0.0 就叫这个，改了老玩家要重新打开开关。
    /// </summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        private GameObject local, net;
        private void OnEnable()
        {
            try { Hooks.Base(); }
            catch (Exception e) { Debug.LogError("[LocalCoop] 和这个游戏版本对不上，已停用: " + e); Hooks.Clear(); enabled = false; return; }
            local = new GameObject("Coop_本地", typeof(LocalRunner)); net = new GameObject("Coop_联机", typeof(NetCoop.NetRunner)); DontDestroyOnLoad(local); DontDestroyOnLoad(net); Debug.Log("[LocalCoop] 分屏和局域网合一版已加载");
        }
        private void OnDisable() { if (local != null) DestroyImmediate(local); if (net != null) DestroyImmediate(net); Hooks.Clear(); }
    }

    /// <summary>
    /// 补丁分两批。分屏和共用的一直挂着；只有局域网用的（子弹、受伤、开枪这些每帧都跑）开房或加入时才挂，
    /// 回到主菜单、离开局域网那一页后卸掉，只玩分屏的人不用为它们付帧率。
    /// </summary>
    internal static class Hooks
    {
        public const string Id = "LocalCoop", LanId = "LocalCoop.lan";
        /// <summary>局域网那一批挂着。</summary>
        public static bool Lan { get; private set; }

        private static void Patch(string id, bool lan)
        { var h = new Harmony(id); foreach (var t in AccessTools.GetTypesFromAssembly(typeof(Hooks).Assembly)) if (t.IsDefined(typeof(HarmonyPatch), false) && t.Namespace == "NetCoop" == lan) h.CreateClassProcessor(t).Patch(); }
        public static void Base() => Patch(Id, false);
        /// <returns>假表示和这个游戏版本对不上，不能联机。分屏不受影响。</returns>
        public static bool NeedLan()
        {
            if (Lan) return true;
            try { Patch(LanId, true); return Lan = true; }
            catch (Exception e) { Debug.LogError("[LocalCoop] 局域网的补丁挂不上，不能联机: " + e); new Harmony(LanId).UnpatchAll(LanId); return false; }
        }
        /// <summary>只在主菜单里卸：局里、换图途中和断线回家的路上还要靠它们收尾。</summary>
        public static void Tick() { if (Lan && !NetCoop.Net.Active && !Lobby.OnLan && LevelManager.Instance == null && !SceneLoader.IsSceneLoading) DropLan(); }
        private static void DropLan() { new Harmony(LanId).UnpatchAll(LanId); Lan = false; NetCoop.OwnTime.On = false; Debug.Log("[LocalCoop] 离开局域网，卸掉联机补丁"); }
        public static void Clear() { if (Lan) DropLan(); new Harmony(Id).UnpatchAll(Id); }
    }
}
