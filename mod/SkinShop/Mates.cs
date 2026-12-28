using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SkinShop
{
    /// <summary>现在在哪一关。没有关卡时直接是空：游戏自己的 LevelManager.Instance 找不到就把整个场景翻一遍，还不记住，主菜单里每问一次要 4 毫秒。每帧、定时会走到的地方都问这里。载图途中也是空。</summary>
    internal static class Here { public static LevelManager Level => LevelManager.LevelInited ? LevelManager.Instance : null; public static CharacterMainControl Me => LevelManager.LevelInited ? CharacterMainControl.Main : null; }

    /// <summary>和第一人称模组对接。没装时一直是俯视。只有一号玩家有第一人称，所以只认主角手里那把。</summary>
    internal static class FirstPerson
    {
        private static Func<bool> ask; private static float looked = -99, at = -1; private static bool now;
        private static bool Now
        {
            get
            {
                if (ask == null) { if (Time.unscaledTime - looked < 2) return false; looked = Time.unscaledTime; foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { try { var m = a.IsDynamic ? null : a.GetType("FirstPersonCamera.FirstPersonCameraAPI", false)?.GetMethod("IsFirstPersonMode", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null); if (m != null) ask = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), m); } catch { } } if (ask == null) return false; }
                if (at != Time.unscaledTime) { at = Time.unscaledTime; try { now = ask(); } catch { now = false; } } return now;
            }
        }
        /// <summary>这把枪是不是正被自己用第一人称端着。</summary>
        public static bool Holds(ItemAgent_Gun gun) => Now && gun != null && Here.Me is CharacterMainControl me && gun.Holder == me;
    }

    /// <summary>和「本地多人」对接。没装那个模组时只有主角一个人。只读它的状态，不改它。</summary>
    internal static class Mates
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic; private static Type coop, screens; private static float looked = -99; private static readonly List<(int, CharacterMainControl)> all = new List<(int, CharacterMainControl)>();
        private static bool Find()
        {
            if (coop != null) return true; if (Time.unscaledTime - looked < 5) return false; looked = Time.unscaledTime; /* 认类型，不认文件名：那个模组的程序集改过名 */ var a = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(x => { try { return !x.IsDynamic && x.GetType("LocalCoop.Coop", false) != null; } catch { return false; } }); coop = a?.GetType("LocalCoop.Coop"); screens = a?.GetType("LocalCoop.Screens"); return coop != null;
        }
        private static object Read(object o, string n) { var t = o as Type ?? o.GetType(); var i = o is Type ? null : o; var f = t.GetField(n, Any); return f != null ? f.GetValue(i) : t.GetProperty(n, Any)?.GetValue(i); }
        private static bool Live { get { try { return Find() && Read(coop, "Live") is bool b && b; } catch { return false; } } }
        /// <summary>场上的玩家：0 是存档主角，1 到 3 是分屏的额外玩家。</summary>
        public static List<(int who, CharacterMainControl duck)> All()
        {
            all.Clear(); var me = Here.Me; if (me == null) return all; all.Add((0, me)); if (!Live) return all;
            try { foreach (var p in (IEnumerable)Read(coop, "Players")) { int i = (int)Read(p, "Index"); var d = Read(p, "Duck") as CharacterMainControl; if (i > 0 && d != null && d != me) all.Add((i, d)); } } catch (Exception e) { Debug.LogWarning("[SkinShop] 读不到分屏玩家：" + e.Message); }
            return all;
        }
        /// <summary>正在分屏。</summary>
        public static bool Split => Live;
        /// <summary>开着界面的那个人的手柄，键鼠玩家返回空。</summary>
        public static UnityEngine.InputSystem.Gamepad Pad { get { if (!Live || screens == null) return UnityEngine.InputSystem.Gamepad.current; try { var p = Read(screens, "Owner"); return p == null ? null : Read(p, "Pad") as UnityEngine.InputSystem.Gamepad; } catch { return null; } } }
        /// <summary>现在这个界面是谁开的。一个人玩时永远是 0。</summary>
        public static int Opener { get { if (!Live || screens == null) return 0; try { var p = Read(screens, "Owner"); return p == null ? 0 : (int)Read(p, "Index"); } catch { return 0; } } }
    }

    /// <summary>找卡顿用：记下每一步在主线程上花了多久。某一帧太长时，把那一帧里做过的事写进日志。</summary>
    internal static class Lag
    {
        private static readonly List<string> marks = new List<string>(); private static double known; private static float quiet = -99;
        /// <summary>测试用：每一步超过 2 毫秒就写日志。</summary>
        internal static bool Loud { get; set; }
        /// <summary>把一件大活分到很多帧做，每帧只花几毫秒。stop 返回真就半路停下。</summary>
        public static async System.Threading.Tasks.Task Spread(string name, IEnumerable<int> steps, Func<bool> stop = null, int ms = 5)
        {
            using var e = steps.GetEnumerator(); while (true) { var c = System.Diagnostics.Stopwatch.StartNew(); bool more = true; using (Do(name)) while (more && c.ElapsedMilliseconds < ms) more = e.MoveNext(); if (!more) return; await System.Threading.Tasks.Task.Yield(); if (stop != null && stop()) return; }
        }
        public static Mark Do(string name) => new Mark { name = name, from = System.Diagnostics.Stopwatch.GetTimestamp() };
        public struct Mark : IDisposable { public string name; public long from; public void Dispose() { double s = (System.Diagnostics.Stopwatch.GetTimestamp() - from) / (double)System.Diagnostics.Stopwatch.Frequency; known += s; if (Loud && s > 0.002) Debug.Log($"[SkinShop] 耗时 {name} {s * 1000:0.0}"); if (s > 0.02) marks.Add($"{name} {s * 1000:0}"); } }
        /// <summary>每帧调一次。只在商城或过场开着时记。</summary>
        public static void Frame(bool watch)
        {
            float dt = Time.unscaledDeltaTime; if (watch && dt > 0.3f && Time.unscaledTime - quiet > 0.05f) Debug.Log($"[SkinShop] 卡了 {dt * 1000:0} 毫秒，其中皮肤商城占 {known * 1000:0}：{string.Join("，", marks)}"); marks.Clear(); known = 0;
        }
    }
}
