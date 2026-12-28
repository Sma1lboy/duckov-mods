using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace RaidContainers
{
    /// <summary>
    /// 换场景时游戏要停掉寻路线程，原版只等 200 毫秒，等不到就强行中止；中止可能让主线程一起锁死，画面冻住。
    /// 电脑忙的时候更容易碰上。这里先通知它收工，再多等几秒，绝大多数情况下它自己就停了，原版那一步不再需要中止。
    /// </summary>
    [HarmonyPatch]
    internal static class PathStopPatch
    {
        internal const int Patience = 5000;
        private static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("Pathfinding.PathProcessor"), "StopThreads");
        private static bool Prepare() => TargetMethod() != null;

        private static void Prefix(object __instance)
        {
            try
            {
                var threads = AccessTools.Field(__instance.GetType(), "threads")?.GetValue(__instance) as Thread[]; if (threads == null) return;
                var queue = AccessTools.Field(__instance.GetType(), "queue")?.GetValue(__instance); if (queue == null) return;
                AccessTools.Method(queue.GetType(), "Close").Invoke(queue, null);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                foreach (var t in threads) { int left = Patience - (int)watch.ElapsedMilliseconds; if (t != null && t.IsAlive && left > 0) t.Join(left); }
                if (watch.ElapsedMilliseconds > 200) Debug.Log("[RaidContainers] 寻路线程收工用了 " + watch.ElapsedMilliseconds + " 毫秒，原版这时会强行中止");
            }
            catch (System.Exception e) { Debug.Log("[RaidContainers] 等寻路线程时出错，照原版走：" + e.Message); }
        }
    }
}
