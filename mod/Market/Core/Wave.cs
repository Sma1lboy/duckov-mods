using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>
    /// 行情。基准价 ×（大盘 + 大类 + 单件）三层，各自往平时的价回归，加少量跳涨跳跌，再加时段节律。
    /// 参数是从公开的价格走势里统计出来的；只用了统计数字，没有用别人的物品和价格。
    /// 全部由种子和时间算出，不存历史，走势图随时能重画。时间一格 4 小时，一天 24 小时等于打 3 局。
    /// </summary>
    public sealed class Wave
    {
        public const double Step = 4, KeepDay = 0.43, JumpKeep = 0.72, JumpChance = 0.065; private static readonly double phi = Math.Pow(KeepDay, Step / 24), kick = Math.Sqrt(1 - phi * phi); private readonly uint seed; public double phase;
        private sealed class Walk { public long block = long.MinValue, step; public double v; } private readonly Dictionary<long, Walk> walks = new Dictionary<long, Walk>(); private readonly Dictionary<int, (long day, List<(double at, double size)> hits)> jumps = new Dictionary<int, (long, List<(double, double)>)>();
        public Wave(uint s) { seed = s; }
        // 大类：日波动、和大盘一起动的份额、和同类一起动的份额
        private static readonly Dictionary<string, (double day, double all, double kind)> kinds = new Dictionary<string, (double, double, double)> { ["gun"] = (0.09, 0.68, 0.22), ["ammo"] = (0.09, 0.65, 0.2), ["armor"] = (0.077, 0.65, 0.22), ["pack"] = (0.06, 0.65, 0.28), ["acc"] = (0.12, 0.65, 0.15), ["med"] = (0.07, 0.65, 0.15), ["food"] = (0.07, 0.6, 0.1), ["elec"] = (0.1, 0.5, 0.1), ["tool"] = (0.09, 0.5, 0.1), ["lux"] = (0.105, 0.06, 0), ["melee"] = (0.09, 0.3, 0.1), ["misc"] = (0.09, 0.3, 0.05) };
        private double U(long a, long b, long c = 0) => (Engine.Hash(seed, a, b, c) + 0.5) / 4294967296.0;
        private double Gauss(long key, long n) => Math.Sqrt(-2 * Math.Log(U(key, n, 11))) * Math.Cos(2 * Math.PI * U(key, n, 12));
        /// <summary>单位方差的回归过程。从固定的格子起算，所以不管按什么顺序问，答案都一样。</summary>
        private double Unit(long key, long n)
        {
            if (!walks.TryGetValue(key, out var w)) walks[key] = w = new Walk(); long block = (long)Math.Floor(n / 64.0); if (w.block != block || n < w.step) { w.block = block; w.step = (block - 1) * 64; w.v = 0; } while (w.step < n) { w.step++; w.v = w.v * phi + kick * Gauss(key, w.step); } return w.v;
        }
        /// <summary>这件东西天生稳还是野。</summary>
        private double Wild(int id) => Math.Exp(0.6 * Gauss(id + 3000000000000L, 0));
        /// <summary>行情倍数，1 是平时。</summary>
        public double At(Entry e, long step)
        {
            var k = kinds.TryGetValue(e.cat, out var z) ? z : kinds["misc"]; int c = Array.IndexOf(Catalog.Cats, e.cat); double sd = k.day * 0.55 * Math.Min(2.6, Wild(e.Id)) / Math.Sqrt(2 * (1 - KeepDay)); double x = sd * (Math.Sqrt(k.all) * Unit(800000000000L, step) + Math.Sqrt(k.kind) * Unit(800000000100L + c, step) + Math.Sqrt(1 - k.all - k.kind) * Unit(e.Id, step));
            double t = step * Step; foreach (var (at, size) in Jumps(e.Id, (long)Math.Floor(t / 24))) if (at <= t) x += size * Math.Pow(JumpKeep, (t - at) / 24); return Math.Max(0.5, Math.Min(2.2, Math.Exp(x - 0.02) * Rhythm(t)));
        }
        private List<(double at, double size)> Jumps(int id, long day)
        {
            if (jumps.TryGetValue(id, out var j) && j.day == day) return j.hits; var list = new List<(double, double)>(); double chance = JumpChance * Math.Min(3, Math.Max(0.25, Wild(id)));
            for (long d = day - 24; d <= day; d++) if (U(id + 5000000000000L, d, 1) < chance) { double big = 0.2 - 0.25 * Math.Log(U(id + 5000000000000L, d, 2)); list.Add((d * 24 + Math.Floor(U(id + 5000000000000L, d, 3) * 24), Math.Min(0.85, big) * (U(id + 5000000000000L, d, 4) < 0.5 ? 1 : -1))); }
            jumps[id] = (day, list); return list;
        }
        /// <summary>晚上九点最贵，凌晨三点最便宜；周末贵，周一便宜。用的是游戏里的钟，phase 是它和市场时间的差。</summary>
        public double Rhythm(double t)
        { double g = t + phase, h = ((g % 24) + 24) % 24; int day = (int)((((long)Math.Floor(g / 24)) % 7 + 7) % 7); double a = h >= 3 && h < 21 ? -Math.Cos((h - 3) / 18 * Math.PI) : Math.Cos(((h + 3) % 24) / 6 * Math.PI); return 1 + (a > 0 ? 0.07 : 0.06) * a + (day >= 5 ? 0.04 : day == 0 ? -0.03 : 0); }
    }

    /// <summary>
    /// 某一格时间里全部物品的价格单。买家上限每一格都按当时的开价重算一遍到手成本，所以同一时刻不管怎么倒腾、合成、拆解都不赚；
    /// 跨时间的低买高卖，由「买来的东西转手最多赚 5%」压住。
    /// </summary>
    public sealed class Sheet { public double[] ask, top; }
    public sealed class Book
    {
        /// <summary>整个市场的价位。按价格表算出来，让摆摊比全卖商人长期多赚三成左右；换了价格表也会自己跟着变。</summary>
        public readonly double Level; public const double Haggle = 1.2, Goal = 1.27;
        private readonly Entry[] list; private readonly Dictionary<int, int> at = new Dictionary<int, int>(); private readonly double[] shop, keep, cost, floor; private readonly int[][] ins, outs; private readonly double[][] inN, outN; private readonly double[] money; public readonly Dictionary<int, int> index = new Dictionary<int, int>();
        public Book(Catalog c, List<Recipe> rs, Dictionary<int, double> shops, Dictionary<int, double> keeps, Dictionary<int, double> floors)
        {
            list = c.all.Values.ToArray(); foreach (var e in list) { index[e.Id] = at.Count; at[e.Id] = at.Count; } foreach (var id in rs.SelectMany(r => r.input.Concat(r.output)).Select(p => p.id)) if (!at.ContainsKey(id)) at[id] = at.Count; int n = at.Count; shop = new double[n]; keep = new double[n]; cost = new double[n]; floor = new double[n];
            foreach (var kv in at) { shop[kv.Value] = shops.TryGetValue(kv.Key, out var s) ? s : double.PositiveInfinity; keep[kv.Value] = Math.Max(0.01, keeps.TryGetValue(kv.Key, out var k) ? k : 0); var fe = c.Get(kv.Key); floor[kv.Value] = Math.Max(keep[kv.Value], fe != null && fe.CanBuy && floors.TryGetValue(kv.Key, out var f) ? f : 0) * 1.03; } ins = rs.Select(r => r.input.Select(p => at[p.id]).ToArray()).ToArray(); outs = rs.Select(r => r.output.Select(p => at[p.id]).ToArray()).ToArray(); inN = rs.Select(r => r.input.Select(p => p.n).ToArray()).ToArray(); outN = rs.Select(r => r.output.Select(p => p.n).ToArray()).ToArray(); money = rs.Select(r => r.money).ToArray();
var loot = list.Where(e => e.CanBuy && e.tier != Tier.Rare && e.cat != "ammo").ToList(); double lo = 0.02, hi = 5; for (int i = 0; i < 40; i++) { double mid = Math.Sqrt(lo * hi), got = loot.Sum(e => Math.Max(e.Merchant, (1 - Catalog.Fee) * 0.97 * Usual(e, mid))); if (got > Goal * loot.Sum(e => e.Merchant)) hi = mid; else lo = mid; } Level = Math.Sqrt(lo * hi);
        }
        private double Usual(Entry e, double level) => Math.Max(Math.Min(e.Fair * level, e.Shop), floor[at[e.Id]]);
        /// <summary>行情是 m 倍时的开价。商人那里就有的，平时不会比商人贵。</summary>
        public double Ask(Entry e, double m) => Math.Max(Math.Min(e.Fair * Level, e.Shop) * m, floor[at[e.Id]]);
        public Sheet Make(Func<Entry, double> wave)
        {
            var s = new Sheet { ask = new double[list.Length], top = new double[list.Length] }; Array.Copy(shop, cost, shop.Length);
            for (int i = 0; i < list.Length; i++) { var e = list[i]; s.ask[i] = Ask(e, wave(e)); if (e.CanBuy && s.ask[i] < cost[i]) cost[i] = s.ask[i]; }
            for (int round = 0; round < 60; round++)
            {
                bool moved = false; for (int r = 0; r < ins.Length; r++) { double total = money[r]; var a = ins[r]; var an = inN[r]; for (int k = 0; k < a.Length; k++) total += an[k] * cost[a[k]]; if (double.IsInfinity(total)) continue; var o = outs[r]; var on = outN[r]; double weight = 0; for (int k = 0; k < o.Length; k++) weight += on[k] * keep[o[k]]; for (int k = 0; k < o.Length; k++) { double each = total * keep[o[k]] / weight; if (each < cost[o[k]] * 0.9999) { cost[o[k]] = each; moved = true; } } } if (!moved) break;
            }
            for (int i = 0; i < list.Length; i++) { if (cost[i] < double.PositiveInfinity) s.ask[i] = Math.Min(s.ask[i], Math.Max(cost[i] * 1.05, floor[i])); /* 自己做更便宜的，没人按高价买 */ s.top[i] = Math.Min(s.ask[i] * Haggle, cost[i] * Catalog.Margin / (1 - Catalog.Fee)); } return s;
        }
    }
}
