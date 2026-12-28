using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Contracts
{
    /// <summary>
    /// 给别的模组听的：局里正在发生什么。只用基础类型，对方用反射接，互不引用。
    /// 六个数：编号、种类、位置、半径、还有几秒开始（0 已经开始，-1 结束）、大概值多少钱。
    /// 种类：drop 空投，carrier 带着目标物的人被暴露，prize 最值钱的东西，vault 限时金库，lockdown 封锁，blackout 停电，squad 强敌，exit 撤离点改道。
    /// </summary>
    public static class Signals
    {
        public static event Action<int, string, Vector3, float, float, int> Changed;
        private sealed class One { public int id; public string kind; public Vector3 at; public float r, begin; public int worth; }
        private static readonly List<One> live = new List<One>(); private static int next = 1;
        private static float Now => Time.time;
        public static List<object[]> Live() => live.Select(o => new object[] { o.id, o.kind, o.at, o.r, Mathf.Max(0, o.begin - Now), o.worth }).ToList();
        internal static int Say(string kind, Vector3 at, float r, float wait, int worth) { var o = new One { id = next++, kind = kind, at = at, r = r, begin = Now + wait, worth = worth }; live.Add(o); Send(o, wait); return o.id; }
        internal static void Move(int id, Vector3 at, float r, float wait) { var o = live.Find(x => x.id == id); if (o == null) return; o.at = at; o.r = r; o.begin = Now + wait; Send(o, wait); }
        internal static void End(int id) { var o = live.Find(x => x.id == id); if (o == null) return; live.Remove(o); Send(o, -1); }
        internal static void Clear() { foreach (var o in live.ToList()) End(o.id); }
        private static void Send(One o, float wait) { if (Changed == null) return; foreach (Action<int, string, Vector3, float, float, int> f in Changed.GetInvocationList()) try { f(o.id, o.kind, o.at, o.r, wait, o.worth); } catch (Exception e) { Log.Warn("听事件的一方出错：" + e.Message); } }
    }
}
