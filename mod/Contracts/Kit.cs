using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SodaCraft.Localizations;
using UnityEngine;
using UnityEngine.Events;

namespace Contracts
{
    internal static class Log { public static void Info(string s) => Debug.Log("[Contracts] " + s); public static void Warn(string s) => Debug.LogWarning("[Contracts] " + s); }

    /// <summary>文字只写中英两份，跟随游戏语言。</summary>
    internal static class Text
    {
        private static readonly Dictionary<string, (string zh, string en)> all = new Dictionary<string, (string, string)>();
        public static bool Zh => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional || LocalizationManager.CurrentLanguage == SystemLanguage.Chinese;
        public static string L(string zh, string en) => Zh ? zh : en;
        /// <summary>登记一条，返回可以交给游戏界面的 key。</summary>
        public static string Key(string id, string zh, string en) { var k = "Contracts_" + id; all[k] = (zh, en); LocalizationManager.SetOverrideText(k, L(zh, en)); return k; }
        public static void Refresh(SystemLanguage _) { foreach (var e in all) LocalizationManager.SetOverrideText(e.Key, L(e.Value.zh, e.Value.en)); }
        public static void Clear() { foreach (var e in all) LocalizationManager.RemoveOverrideText(e.Key); all.Clear(); }
        public static string Clock(float s) { int n = Mathf.Max(0, Mathf.CeilToInt(s)); return n / 60 + ":" + (n % 60).ToString("00"); }
    }

    /// <summary>读别的模组和游戏的私有字段。读不到就给默认值，不报错。</summary>
    internal static class Peek
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        public static object Get(object o, string name) { if (o == null) return null; var t = o as Type ?? o.GetType(); var self = o is Type ? null : o; for (; t != null; t = t.BaseType) { var f = t.GetField(name, F); if (f != null) return f.GetValue(self); var p = t.GetProperty(name, F); if (p != null) return p.GetValue(self); } return null; }
        public static T Get<T>(object o, string name, T other) => Get(o, name) is T v ? v : other;
        private static readonly Dictionary<string, Type> types = new Dictionary<string, Type>(); public static void Reset() => types.Clear();
        public static Type Type(string full) { if (types.TryGetValue(full, out var t)) return t; return types[full] = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(full)).FirstOrDefault(x => x != null); }
    }

    /// <summary>场上由真人操作的鸭子。装了本地多人就读它的名单。</summary>
    internal static class People
    {
        private static readonly List<CharacterMainControl> list = new List<CharacterMainControl>(); private static int frame = -1; private static Type coop; public static void Reset() { Peek.Reset(); seen = -1; seats.Clear(); coop = Peek.Type("LocalCoop.Coop"); frame = -1; }
        public static List<CharacterMainControl> All
        {
            get
            {
                if (frame == Time.frameCount) return list; frame = Time.frameCount; list.Clear(); if (coop != null && Peek.Get(coop, "Live", false) && Peek.Get(coop, "Players") is IEnumerable ps) foreach (var p in ps) if (Peek.Get(p, "Duck") is CharacterMainControl d && d != null) list.Add(d);
                if (list.Count == 0 && CharacterMainControl.Main != null) list.Add(CharacterMainControl.Main); return list;
            }
        }
        private static readonly List<Seat> seats = new List<Seat>(); private static int seen = -1;
        /// <summary>每个真人一个座位：他的鸭子、镜头、占屏幕的哪一块。</summary>
        public static List<Seat> Seats
        {
            get
            {
                if (seen == Time.frameCount) return seats; seen = Time.frameCount; var now = new List<Seat>(); if (coop != null && Peek.Get(coop, "Live", false) && Peek.Get(coop, "Players") is IEnumerable ps) foreach (var p in ps) if (Peek.Get(p, "Duck") is CharacterMainControl d && d != null) now.Add(new Seat { duck = d, player = p, rect = Peek.Get(p, "Cam") is Camera c && c != null && c.rect.width < 0.99f ? c.rect : new Rect(0, 0, 1, 1) });
                if (now.Count < 2) { now.Clear(); if (CharacterMainControl.Main != null) now.Add(new Seat { duck = CharacterMainControl.Main, rect = new Rect(0, 0, 1, 1) }); } if (now.Count == seats.Count && now.Zip(seats, (a, b) => a.duck == b.duck && a.rect == b.rect).All(x => x)) return seats; seats.Clear(); seats.AddRange(now); Version++; return seats;
            }
        }
        public static int Version;
        public static float Near(Vector3 p) { float m = 9999; foreach (var d in All) m = Mathf.Min(m, Vector3.Distance(d.transform.position, p)); return m; }
        public static bool Mine(CharacterMainControl c) => c != null && All.Contains(c);
    }

    internal sealed class Seat
    {
        public CharacterMainControl duck; public object player; public Rect rect; public Camera Cam => player != null && Peek.Get(player, "Cam") is Camera c && c != null ? c : Camera.main; public UnityEngine.InputSystem.Gamepad Pad => player != null ? Peek.Get(player, "Pad") as UnityEngine.InputSystem.Gamepad : null; public bool Pads => Pad != null;
        /// <summary>他自己开着背包、界面，或者整屏在放别的。</summary>
        public bool Busy => player != null && (Peek.Get(player, "PanelOpen", false) || Peek.Get(player, "InScreen", false) || Peek.Get(Peek.Type("LocalCoop.Coop"), "FullScreenUi", false));
    }

    /// <summary>运行时造物体。游戏组件的序列化字段在 AddComponent 时是空的，先补上再激活。</summary>
    internal static class Make
    {
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        public static GameObject Obj(string name, Transform parent = null, Vector3 pos = default, int layer = 0, bool active = true) { var go = new GameObject(name) { layer = layer }; if (parent != null) go.transform.SetParent(parent, false); go.transform.position = pos; go.SetActive(active); return go; }
        public static T Add<T>(GameObject go, params (string name, object value)[] set) where T : Component { var c = go.AddComponent<T>(); Fill(c); foreach (var (n, v) in set) Set(c, n, v); return c; }
        public static void Set(object o, string field, object value) { for (var x = o.GetType(); x != null; x = x.BaseType) { var f = x.GetField(field, Own); if (f != null) { f.SetValue(o, value); return; } } throw new MissingFieldException(o.GetType().Name, field); }
        private static void Fill(Component c)
        {
            for (var t = c.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(Behaviour); t = t.BaseType) foreach (var f in t.GetFields(Own))
                {
                    if (!(f.IsPublic || f.IsDefined(typeof(SerializeField), false)) || f.IsInitOnly || f.GetValue(c) != null) continue; var ft = f.FieldType;
                    if (ft.IsArray) f.SetValue(c, Array.CreateInstance(ft.GetElementType(), 0)); else if (ft.IsAbstract || ft.IsInterface || typeof(UnityEngine.Object).IsAssignableFrom(ft) || typeof(Delegate).IsAssignableFrom(ft)) continue;
                    else if (typeof(IList).IsAssignableFrom(ft) || typeof(UnityEventBase).IsAssignableFrom(ft) || ft.IsClass && ft.IsSerializable && ft != typeof(string) && ft.GetConstructor(System.Type.EmptyTypes) != null) f.SetValue(c, Activator.CreateInstance(ft));
                }
        }
    }
}
