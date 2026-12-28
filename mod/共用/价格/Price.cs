using System;
using System.Collections.Generic;
using System.Reflection;
using ItemStatsSystem;
using UnityEngine;

#if LOCALCOOP
namespace LocalCoop
#else
namespace TacticalLootUI
#endif
{
    /// <summary>
    /// 界面上所有「值多少」只从这里取：装了离线交易行就用它的均价，和格子上写的是同一个数；没装或还没准备好，用原版半价。
    /// 一件东西连着配件和里面的东西一起算，取整，所以各格之和一定等于总数。
    /// </summary>
    internal static class Price
    {
        private struct Memo { public int value, stack; public float wear, until; }
        private static readonly Dictionary<Item, Memo> memos = new Dictionary<Item, Memo>(); private static Func<Item, double> market; private static float nextLook = -9;

        /// <summary>同一件东西一秒内只算一次；数量或耐久变了马上重算。</summary>
        public static int Of(Item i)
        {
            if (i == null) return 0; float now = Time.unscaledTime; int n = i.Stackable ? i.StackCount : 1; float wear = i.UseDurability ? i.Durability : 0; if (memos.TryGetValue(i, out var m) && now < m.until && m.stack == n && m.wear == wear) return m.value;
            if (memos.Count > 1500) memos.Clear(); double v = Market(i); bool ok = v >= 0; m = new Memo { value = Round(ok ? v : Vanilla(i)), stack = n, wear = wear, until = now + 1 + (i.GetInstanceID() & 7) * 0.05f }; memos[i] = m; return m.value;
        }
        /// <summary>交易行均价；没有就是 -1。</summary>
        public static double Market(Item i)
        {
            if (market == null) { if (Time.unscaledTime < nextLook) return -1; nextLook = Time.unscaledTime + 2; Look(); if (market == null) return -1; }
            try { return market(i); } catch (Exception e) { Debug.LogWarning("[价格] 交易行均价取不到，用原版价: " + e.Message); market = null; nextLook = Time.unscaledTime + 30; return -1; }
        }
        /// <summary>现在用的是不是交易行的价。</summary>
        public static bool Priced { get { var me = CharacterMainControl.Main; return me != null && me.CharacterItem != null && Market(me.CharacterItem) >= 0; } }
        public static double Vanilla(Item i) => i.GetTotalRawValue() * 0.5;
        public static int Round(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
        private static void Look()
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { var m = a.GetType("Market.MarketLink")?.GetMethod("Value", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Item) }, null); if (m != null && m.ReturnType == typeof(double)) { market = (Func<Item, double>)Delegate.CreateDelegate(typeof(Func<Item, double>), m); return; } }
        }
    }
}
