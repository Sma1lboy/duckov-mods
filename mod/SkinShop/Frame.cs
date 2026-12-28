using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace SkinShop
{
    /// <summary>只存在于画面里的动作：所有 LateUpdate 之后、蒙皮之前摆好姿势，下一帧任何逻辑开始之前还原。所以子弹从哪出、瞄哪里，游戏看到的永远是原来的位置。</summary>
    internal static class Frame
    {
        private struct Pose { } private struct Back { }
        public static event Action OnPose, OnBack; private static bool on;
        public static void Hook()
        {
            if (on) return; on = true; var loop = PlayerLoop.GetCurrentPlayerLoop(); Add(ref loop, typeof(PostLateUpdate), typeof(Pose), () => Run(OnPose)); Add(ref loop, typeof(Initialization), typeof(Back), () => Run(OnBack, true)); PlayerLoop.SetPlayerLoop(loop);
        }
        public static void Unhook()
        {
            if (!on) return; on = false; Run(OnBack, true); var loop = PlayerLoop.GetCurrentPlayerLoop(); for (int i = 0; i < loop.subSystemList.Length; i++) { var s = loop.subSystemList[i]; if (s.subSystemList == null) continue; var l = new List<PlayerLoopSystem>(s.subSystemList); if (l.RemoveAll(x => x.type == typeof(Pose) || x.type == typeof(Back)) > 0) { s.subSystemList = l.ToArray(); loop.subSystemList[i] = s; } }
            PlayerLoop.SetPlayerLoop(loop); OnPose = OnBack = null;
        }
        private static void Add(ref PlayerLoopSystem loop, Type phase, Type me, PlayerLoopSystem.UpdateFunction f)
        {
            for (int i = 0; i < loop.subSystemList.Length; i++) { if (loop.subSystemList[i].type != phase) continue; var s = loop.subSystemList[i]; var l = new List<PlayerLoopSystem>(s.subSystemList ?? Array.Empty<PlayerLoopSystem>()); l.Insert(0, new PlayerLoopSystem { type = me, updateDelegate = f }); s.subSystemList = l.ToArray(); loop.subSystemList[i] = s; return; }
            throw new Exception("找不到播放循环阶段 " + phase);
        }
        /// <summary>还原要倒着来：后摆的先还原，不然两处动过同一根骨头时会留下前一处摆的姿势。</summary>
        private static void Run(Action a, bool back = false) { if (a == null) return; var l = a.GetInvocationList(); for (int i = 0; i < l.Length; i++) try { ((Action)l[back ? l.Length - 1 - i : i])(); } catch (Exception e) { Debug.LogError("[SkinShop] 动作 " + e); } }
    }
}
