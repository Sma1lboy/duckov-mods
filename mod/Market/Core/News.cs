using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>一条市场新闻：某个小类的东西突然抢手，几局之后回落。kind 是「大类/小类」，map 是你搜到过这类东西最多的那张图。</summary>
    public sealed class News { public string kind, map; public double from, until, up; public int text; }

    /// <summary>
    /// 新闻怎么来。每过一个市场日看一次，同一时间只有一条。只看种子、日子和你搜到过什么，所以读档重来是同一条。
    /// 涨价当场到位、之后慢慢回落：没有机会提前囤货；从交易行买来转手最多赚 5%，所以涨价只对自己搜来的东西有意义。
    /// </summary>
    public sealed partial class Engine
    {
        public const double NewsDay = 24;
        public News Hot => s.news.LastOrDefault(n => n.from <= s.clock && s.clock < n.until);
        private static string KindId(Entry e) { var k = Kinds.Of(e.def); return k.group + "/" + k.sub; }
        private Dictionary<string, List<Entry>> kinds; private Dictionary<string, List<Entry>> ByKind => kinds ?? (kinds = cat.all.Values.Where(e => e.CanBuy).GroupBy(KindId).Where(g => g.Count() >= 4 && !g.Key.EndsWith("/x") && !g.Key.StartsWith("ammo") && !g.Key.StartsWith("key") && !g.Key.EndsWith("totem")).ToDictionary(g => g.Key, g => g.ToList()));
        private Dictionary<int, string> kindOf; private string KindOfId(Entry e) { if (kindOf == null) kindOf = cat.all.Values.ToDictionary(x => x.Id, KindId); return kindOf[e.Id]; }
        /// <summary>这条新闻让价格乘多少：当场涨满，之后匀速回落到四成。</summary>
        public double Rush(Entry e, double t) { double k = 1; foreach (var n in s.news) if (n.from <= t && t < n.until && KindOfId(e) == n.kind) k *= 1 + n.up * (1 - 0.6 * (t - n.from) / (n.until - n.from)); return k; }
        private void Report(long h)
        {
            if (h % (long)NewsDay != 0) return; s.news.RemoveAll(n => h - n.until > 200); if (s.news.Any(n => n.until > h - 8) || R(7001, h) > 0.75) return; var last = s.news.LastOrDefault()?.kind; var list = ByKind.Keys.Where(k => k != last).OrderBy(k => k, StringComparer.Ordinal).Select(k => (k, w: 1 + 3 * Math.Log(1 + s.finds.Values.Sum(f => f.TryGetValue(k, out var c) ? c : 0)))).ToList(); if (list.Count == 0) return;
            double at = R(7002, h) * list.Sum(x => x.w); string pick = list[list.Count - 1].k; foreach (var x in list) { at -= x.w; if (at <= 0) { pick = x.k; break; } } var map = s.finds.Where(f => f.Value.TryGetValue(pick, out var c) && c >= 2).OrderByDescending(f => f.Value[pick]).ThenBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Key).FirstOrDefault();
            s.news.Add(new News { kind = pick, map = map, from = h, until = h + 40 + Math.Floor(R(7003, h) * 3) * 8, up = Math.Round(0.18 + 0.17 * R(7004, h), 2), text = (int)(R(7005, h) * 3) }); sheetStep = long.MinValue;
        }
        /// <summary>一局结束，记下在哪张图搜到了哪些类的东西。旧的慢慢淡掉。</summary>
        public void Found(string map, IEnumerable<int> ids) { if (string.IsNullOrEmpty(map)) return; if (!s.finds.TryGetValue(map, out var f)) s.finds[map] = f = new Dictionary<string, double>(); foreach (var k in f.Keys.ToList()) { f[k] *= 0.9; if (f[k] < 0.3) f.Remove(k); } foreach (var id in ids) { var e = cat.Get(id); if (e == null) continue; var k = KindOfId(e); f[k] = (f.TryGetValue(k, out var c) ? c : 0) + 1; } }
    }
}
