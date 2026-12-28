using System;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov.Economy;
using ItemStatsSystem;
using UnityEngine;

namespace Trophy
{
    /// <summary>买一件配件。装了交易行就走它的「报价」和「照价取货」，扣钱、发货、存盘都归它管；没装就走原版商人。</summary>
    internal static class Deal
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic; private static MethodInfo Kits(string n, params Type[] t) => AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "Market")?.GetType("Market.Kits")?.GetMethod(n, Any, null, t, null);
        /// <summary>现在一件多少钱；买不到是 -1。</summary>
        public static long Quote(int type) { try { return Kits("Quote", typeof(int), typeof(int))?.Invoke(null, new object[] { type, 1 }) is ValueTuple<int, int, long, bool> q && q.Item4 && q.Item2 == 1 ? q.Item3 : -1; } catch (Exception e) { Debug.LogWarning("[Trophy] 交易行报价取不到: " + e.Message); return -1; } }
        /// <summary>返回空是买到了，否则是原因。比 most 贵就不买。</summary>
        public static async UniTask<string> Buy(int type, long most, Func<bool> stop)
        {
            if (EconomyManager.Money + EconomyManager.Cash < most) return TacticalLootUI.Ui.L("钱不够", "Not enough money"); if (Quote(type) >= 0 && Kits("Fetch", typeof(int), typeof(int), typeof(long)) is MethodInfo m) return await (UniTask<string>)m.Invoke(null, new object[] { type, 1, most });
            if (!Gunsmith.Bill.OnSale().TryGetValue(type, out var o)) return TacticalLootUI.Ui.L("现在买不到", "Not for sale now"); if (o.price > most) return TacticalLootUI.Ui.L("涨价了，再看一眼", "The price went up, check again"); for (int i = 0; i < 120 && o.shop.Busy; i++) await UniTask.Yield(); if (stop()) return "stop"; return await o.shop.Buy(type) ? null : TacticalLootUI.Ui.L("没买成", "Purchase failed");
        }
    }
}
