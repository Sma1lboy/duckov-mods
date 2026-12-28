using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Trophy
{
    /// <summary>一个配色。Index 是它在这把枪里排第几，Id 是商城给的编号。</summary>
    internal sealed class Shade { public int Index; public string Id, Name; public Color Glow; }
    /// <summary>一件拥有的皮肤，只抄要显示的几样。Key 原样交回给商城去套。</summary>
    internal sealed class Owned { public string Key; public int Id, Gun; public Shade Shade; public int Color => Shade.Index; public bool Fine; public float Wear; public string Quality, Grade; }

    /// <summary>皮肤商城。只用反射碰它给别的模组留的 SkinShop.Showcase，没装、是没有这些口子的旧版，都当作没有。换皮肤走它自己的入口，钱和记录都归它管。</summary>
    internal static class Skins
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public; private static Type shop; public static bool Here { get; private set; }
        private static object Get(object o, string n) => o.GetType().GetField(n, Any).GetValue(o);
        /// <summary>它后来多加的参数用它自己的默认值。</summary>
        private static object Call(string name, params object[] args)
        {
            foreach (var m in shop.GetMethods(Any).Where(m => m.Name == name).OrderBy(m => m.GetParameters().Length)) { var p = m.GetParameters(); if (p.Length < args.Length || p.Skip(args.Length).Any(x => !x.HasDefaultValue) || !args.Select((a, i) => a == null ? !p[i].ParameterType.IsValueType : p[i].ParameterType.IsInstanceOfType(a)).All(ok => ok)) continue; return m.Invoke(null, args.Concat(p.Skip(args.Length).Select(x => x.DefaultValue)).ToArray()); } throw new MissingMethodException("Showcase", name);
        }

        public static bool Look()
        {
            Here = false; tones.Clear(); try
            {
                shop = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(x => x.GetName().Name == "SkinShop")?.GetType("SkinShop.Showcase"); if (shop == null) return false; if (shop.GetMethod("Owned", Any) == null) { Debug.LogWarning("[Trophy] 皮肤商城是旧版，不挂枪，更新它就有了"); return false; }
                if (!(bool)shop.GetProperty("Open", Any).GetValue(null)) { Debug.LogWarning("[Trophy] 皮肤记录现在读不了，不挂枪"); return false; } Here = Guns.Length > 0;
            }
            catch (Exception e) { Debug.LogWarning("[Trophy] 皮肤商城的数据读不到，不挂枪: " + e.Message); }
            return Here;
        }

        // ---- 枪 ----
        public static int[] Guns => (int[])Call("Guns"); public static string GunName(int gun) => (string)Call("GunName", gun);
        private static readonly Dictionary<int, Shade[]> tones = new Dictionary<int, Shade[]>(); private static Shade One(object t) => new Shade { Index = (int)Get(t, "Index"), Id = (string)Get(t, "Id"), Name = (string)Get(t, "Name"), Glow = (Color)Get(t, "Glow") };
        /// <summary>这把枪有哪些配色，没拥有的也在里面。每把枪的个数不一样。</summary>
        public static Shade[] Shades(int gun) => tones.TryGetValue(gun, out var l) ? l : tones[gun] = ((Array)Call("Tones", gun)).Cast<object>().Select(One).ToArray();
        public static List<Owned> All() => !Here ? new List<Owned>() : ((Array)Call("Owned")).Cast<object>().Select(s => new Owned { Key = (string)Get(s, "Key"), Id = (int)Get(s, "Id"), Gun = (int)Get(s, "Gun"), Shade = One(Get(s, "Tone")), Fine = (bool)Get(s, "Fine"), Wear = (float)Get(s, "Wear"), Quality = (string)Get(s, "Quality"), Grade = (string)Get(s, "Grade") }).ToList();
        /// <summary>正在用的那件的编号，没有是 0。</summary>
        public static int Worn(int gun) => Here ? (int)Call("WornId", gun) : 0;
        /// <summary>返回换成了没有。</summary>
        public static bool Off(int gun) => (bool)Call("WearGun", gun, 0); public static bool Wear(Owned s) => (bool)Call("WearGun", s.Gun, s.Id);
        /// <summary>挂在墙上的：带一层省面的远模型。贴图备好前 Ready 是假的。</summary>
        public static Component Hang(GameObject on, Owned s) => (Component)Call("HangGun", on, s.Gun, s.Key);
        /// <summary>只在近处看的：只有近的一层。gun 是手里这把的真编号，可能和别的枪共用皮肤。</summary>
        public static Component Dress(GameObject on, int gun, Owned s) => (Component)Call("DressGun", on, gun, s.Key);
        public static bool Ready(Component c) => c != null && (bool)Call("Ready", c);

        // ---- 成套的头盔背包，编号是文字，空的是不穿 ----
        public static Shade[] Suits() => Here ? ((Array)Call("Suits")).Cast<object>().Select(One).ToArray() : new Shade[0];
        public static string Suit => Here ? (string)Call("WornSuit") ?? "" : ""; public static bool Suited(string id) => (bool)Call("WearSuit", id);
        public static void Fit(Transform socket, bool helmet, string id) => Call("FitSuit", socket, helmet, id);
    }
}
