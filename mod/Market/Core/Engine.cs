using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>交易行的全部规则。行情和卖家都是「种子 + 市场时钟」的函数，同一个存档读多少次都一样。</summary>
    public sealed partial class Engine
    {
        public const double RaidHours = 8, MaxAway = 48, ListHours = 72, Memory = 48, Resale = 336, ResaleGain = 1.05; public const int NeedLevel = 10;
        public readonly Catalog cat; public State s; public HashSet<int> wanted { get; private set; } = new HashSet<int>(); public Dictionary<int, double> blackDemand = new Dictionary<int, double>(); 
        public Engine(Catalog c, State state) { cat = c; s = state; }
        public static int Slots(int level) => Math.Min(12, 4 + Math.Max(0, level - NeedLevel) / 2);

        // ---- 确定的随机 ----
        public static uint Hash(uint a, long b, long c = 0, long d = 0)
        { unchecked { ulong h = a * 0x9E3779B97F4A7C15UL ^ 0xD6E8FEB86659FD93UL; foreach (var x in new[] { b, c, d }) { h ^= (ulong)x + 0x9E3779B97F4A7C15UL + (h << 6) + (h >> 2); h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 29; } h *= 0x94D049BB133111EBUL; return (uint)(h >> 32); } }
        private double R(long b, long c = 0, long d = 0) => Hash(s.seed, b, c, d) / 4294967296.0;

        private Wave wave; private Sheet sheet; private long sheetStep = long.MinValue; private uint waveSeed;
        /// <summary>任务要的东西、游戏里的钟变了，价格单要重算。</summary>
        public void World(HashSet<int> want, double phase) { if (wave != null && Math.Abs(phase - Waves.phase) < 0.01 && wanted.SetEquals(want)) return; wanted = want; Waves.phase = phase; sheetStep = long.MinValue; }
        private Wave Waves { get { if (wave == null || waveSeed != s.seed) { double p = wave?.phase ?? 0; wave = new Wave(s.seed) { phase = p }; waveSeed = s.seed; sheetStep = long.MinValue; } return wave; } }
        private static long StepOf(double t) => (long)Math.Floor(t / Wave.Step);
        private double Factor(Entry e, long step) => Waves.At(e, step) * Rush(e, step * Wave.Step) * (wanted.Contains(e.Id) ? 1.08 : 1);
        public Sheet Now { get { long k = StepOf(s.clock); var w = Waves; if (sheetStep != k) { sheet = cat.book.Make(e => Factor(e, k)); sheetStep = k; } return sheet; } }
        private int Ix(Entry e) => cat.book.index[e.Id];
        /// <summary>玩家卖得多，价格就往下走，两天左右恢复。1 是没有影响。</summary>
        public double Impact(Entry e, double t, int skip = 0)
        { double q = 0; foreach (var d in s.dumps) if (d.id == e.Id && d.at <= t) q += d.n * Math.Exp(-(t - d.at) / Memory); if (t >= s.clock) foreach (var l in s.listings) if (l.no != skip && l.item.id == e.Id) q += l.item.n; return 1 / (1 + 0.5 * q / e.Depth); }
        /// <summary>最低开价大概在哪。</summary>
        public double Price(Entry e, double t) { long k = StepOf(t); return k == StepOf(s.clock) ? Now.ask[Ix(e)] : cat.book.Ask(e, Factor(e, k)); }
        /// <summary>均价：在售的货平均要多少钱。界面和走势图说的都是它。</summary>
        public double Mean(Entry e, double t) => Price(e, t) * 1.1; public double Mean(Entry e) => Mean(e, s.clock);
        /// <summary>过去七天的均价，每 4 小时一个点，最后一个是现在。</summary>
        public double[] History(Entry e) { long now = StepOf(s.clock); var v = new double[43]; for (int i = 0; i < v.Length; i++) v[i] = Mean(e, (now - v.Length + 1 + i) * Wave.Step + 0.1); return v; }
        /// <summary>现在最便宜的一份，折成全新的价；没人卖返回 0。</summary>
        public double Lowest(Entry e) { double low = 0; foreach (var o in Offers(e)) { if (o.parts.Length > 0) continue; double w = Whole(e, o.price, o.dur); if (low == 0 || w < low) low = w; } return low; }
        /// <summary>折算成全新的价：旧货加上修理费。</summary>
        public static double Whole(Entry e, double price, double dur) => dur >= 1 || e.def.dur <= 0 ? price : e.def.repairable ? price + 0.5 * e.def.value * (1 - dur) : price / Math.Max(0.05, dur);

        // ---- 买 ----
        private static readonly string[] first = { "老", "小", "胖", "铁", "瘸腿", "夜班", "独眼", "睡不醒的", "码头", "加油站", "沉默的", "赶路的", "三只脚的", "二手", "穷", "阔" }, last = { "鸭阿福", "鸭掌柜", "灰毛", "扁嘴", "鸭三", "绿头", "麻鸭", "鸭嫂", "拾荒鸭", "番鸭", "鸭会计", "水手鸭", "鸭教授", "板鸭", "鸭大夫", "阿嘎" };
        private static readonly string[] firstEn = { "Old", "Little", "Chubby", "Iron", "Limping", "Nightshift", "One-eyed", "Sleepy", "Dockside", "Gas-stop", "Quiet", "Drifter", "Three-toe", "Secondhand", "Broke", "Fancy" }, lastEn = { "Alfred", "Mallard", "Greyfeather", "Flatbill", "Quackers", "Greenhead", "Speckle", "Mama Duck", "Scav Duck", "Muscovy", "Bookkeeper", "Sailor", "Professor", "Saltduck", "Doc Duck", "Agha" };
        private static string Seller(uint h, bool zh) => zh ? first[h % 16] + last[h / 16 % 16] : firstEn[h % 16] + " " + lastEn[h / 16 % 16];

        public List<Offer> Offers(Entry e, bool zh = true)
        {
            var list = new List<Offer>(); if (e == null || !e.CanBuy) return list; int slots = e.tier == Tier.Rare ? 1 : e.tier == Tier.Fine ? 3 : 6; double chance = e.tier == Tier.Rare ? 0.2 : e.tier == Tier.Fine ? 0.4 : 0.7;
            for (int k = 0; k < slots; k++)
            {
                double life = 9 + 3.7 * k + (e.tier == Tier.Rare ? 8 : 0), phase = R(e.Id, k, 1) * life; long ep = (long)Math.Floor((s.clock + phase) / life); double born = ep * life - phase; if (R(e.Id * 100L + k, ep, 2) > chance) continue;
                double a = R(e.Id * 100L + k, ep, 3), gone = born + life * (0.45 + 0.55 * a); if (s.clock >= gone) continue; // 便宜的先被别人买走
                int max = e.def.stack, units; double u = R(e.Id * 100L + k, ep, 4);
                if (e.cat == "ammo") units = e.tier == Tier.Rare ? 5 + (int)(u * 16) : e.tier == Tier.Fine ? 20 + (int)(u * 41) : Math.Max(10, (int)(e.def.pack * (1 + u * 4)));
                else units = max > 1 && e.tier != Tier.Rare ? 1 + (int)(u * Math.Min(max, 6)) : 1;
                double dur = 1; if (e.def.dur > 0) { double w = R(e.Id * 100L + k, ep, 5); dur = w < 0.35 ? 1 : 0.45 + 0.54 * (w - 0.35) / 0.65; dur = Math.Round(dur, 2); }
                double spread = 1 + 0.35 * a * a, one = Now.ask[Ix(e)], ask = Catalog.AskAt(e, one * spread, dur);
                var parts = new List<int>(); if (e.def.gun && e.def.fits.Length > 0) { int want = (int)(R(e.Id * 100L + k, ep, 6) * 3.2), at = (int)(R(e.Id * 100L + k, ep, 8) * e.def.fits.Length); for (int i = 0; i < Math.Min(want, e.def.fits.Length); i++) { var fit = e.def.fits[(at + i) % e.def.fits.Length]; if (fit.Length == 0) continue; int pid = fit[Hash(s.seed, e.Id * 100L + k, ep, 20 + i) % (uint)fit.Length]; var pe = cat.Get(pid); if (pe == null || !pe.CanBuy || pe.tier == Tier.Rare || parts.Contains(pid)) continue; parts.Add(pid); ask += Now.ask[Ix(pe)]; } }
                if (blackDemand.TryGetValue(e.Id, out var bd)) ask = Math.Max(ask, bd * 1.02); // 黑市正在高价收的，卖家也知道
                var o = new Offer { id = e.Id, slot = k, epoch = ep, dur = dur, until = gone, price = Tick(e, ask, 1), parts = parts.ToArray(), seller = Seller(Hash(s.seed, e.Id * 100L + k, ep, 7), zh) }; o.left = units - (s.bought.TryGetValue(o.Key, out var got) ? got : 0); if (o.left > 0) list.Add(o);
            }
            return list.OrderBy(o => o.price).ToList();
        }
        /// <summary>重新核对这份货还在、价没变。界面上停久了也不会按旧价成交。</summary>
        public Offer Recheck(Offer o) => Offers(cat.Get(o.id)).FirstOrDefault(x => x.Key == o.Key && Math.Abs(x.price - o.price) < 0.01);
        public void Took(Offer o, int n) { s.bought[o.Key] = (s.bought.TryGetValue(o.Key, out var b) ? b : 0) + n; s.lots.Add(new Lot { id = o.id, n = n, at = s.clock, unit = Whole(cat.Get(o.id), o.price - o.parts.Sum(p => Now.ask[Ix(cat.Get(p))]), o.dur) }); foreach (var p in o.parts) s.lots.Add(new Lot { id = p, n = n, at = s.clock, unit = Now.ask[Ix(cat.Get(p))] }); Note(o.id, n, Total(o.price, n), true); }

        // ---- 卖 ----
        public bool Sellable(Goods g) => g != null && g.Tree().All(x => cat.Get(x.id)?.CanSell == true);
        /// <summary>一份货（一件或一发，连配件）买家最多肯出多少。</summary>
        public double TopOf(Goods g) { double sum = 0; foreach (var x in g.Tree()) { var e = cat.Get(x.id); if (e != null) sum += Catalog.TopAt(e, Most(e), x.d) * (x == g ? 1 : x.n); } return sum; }
        private double Most(Entry e) { double t = Now.top[Ix(e)]; foreach (var u in s.gluts) if (u.id == e.Id && u.until > s.clock) t = Math.Min(t, u.unit * Catalog.Margin / (1 - Catalog.Fee)); double paid = Paid(e.Id); return paid > 0 ? Math.Min(t, paid * ResaleGain / (1 - Catalog.Fee)) : t; }
        /// <summary>最近从交易行买过这种东西时，当时的单价；没有返回 0。</summary>
        public double Paid(int id) { double m = 0; foreach (var l in s.lots) if (l.id == id && s.clock - l.at < Resale) m = Math.Max(m, l.unit); return m; }
        /// <summary>建议价：现在大约八小时内能卖掉的价。跟着最低在售价走，比它低一点点就好卖。</summary>
        public double Suggest(Goods g, int skip = 0)
        {
            var root = cat.Get(g.id); double low = Lowest(root), sum = 0; foreach (var x in g.Tree()) { var e = cat.Get(x.id); if (e == null) continue; double p = Now.ask[Ix(e)] * 0.97; if (x == g && low > 0) p = Math.Max(p * 0.93, Math.Min(low * 0.985, p * 1.12)); sum += Catalog.TopAt(e, Math.Min(Most(e) * 0.97, p), x.d) * (x == g ? 1 : x.n); } return Math.Max(Grain(root, 0), sum * Impact(root, s.clock, skip));
        }
        /// <summary>单价的最小一格：能堆叠的便宜货（子弹这类）是 0.1，其他是 1。总额再取整。</summary>
        public static double Grain(Entry e, double price) => e != null && e.def.stack > 1 && price < 100 ? 0.1 : 1;
        /// <summary>把单价对到最小一格上。way 大于 0 往上，小于 0 往下，0 取最近的；最少一格。</summary>
        public static double Tick(Entry e, double p, int way = 0) { double g = Grain(e, p), k = p / g; k = way > 0 ? Math.Ceiling(k - 1e-6) : way < 0 ? Math.Floor(k + 1e-6) : Math.Round(k); return Math.Round(Math.Max(1, k) * g, 1); }
        /// <summary>界面默认填的价：一定有人买，大约一局卖掉。取整会超过买家上限时往下取。</summary>
        public double Fill(Goods g, int skip = 0)
        { var e = cat.Get(g.id); double p = Suggest(g, skip) * Math.Min(1, 1 + Math.Log(Eager(g, e) * 11.5) / 7), t = Tick(e, p); return t > Math.Max(TopOf(g), Grain(e, 0)) || Expect(g, t, skip) > 12 ? Tick(e, p, -1) : t; }
        /// <summary>按建议价挂，每小时成交的概率。</summary>
        private double Eager(Goods g, Entry e) => 0.16 * (e.Fair > 50000 ? 0.5 : e.Fair > 8000 ? 0.8 : 1) * (wanted.Contains(g.id) ? 1.4 : 1);
        /// <summary>商人现在给多少，一份。</summary>
        public double MerchantOf(Goods g) { double sum = 0; foreach (var x in g.Tree()) { var e = cat.Get(x.id); if (e != null) sum += Math.Floor(e.Merchant * (e.def.dur > 0 ? x.d : 1)) * (x == g ? 1 : x.n); } return sum; }
        /// <summary>每小时成交的概率。</summary>
        public double Chance(Goods g, double price, int skip = 0)
        { var e = cat.Get(g.id); if (e == null || price > Math.Max(TopOf(g), Grain(e, 0))) return 0; return Math.Min(0.6, Eager(g, e) * Math.Exp(-7 * (price / Suggest(g, skip) - 1))); }
        /// <summary>挂着的货每小时成交的概率。当时没超过建议价的，行情跌下来也有人慢慢收，不会挂到过期。</summary>
        public double Chance(Listing l) { double c = Chance(l.item, l.price, l.no); return l.price <= l.fair * 1.001 ? Math.Max(c, 0.07) : c; }
        public double Expect(Listing l) { double c = Chance(l); return c < 0.004 ? double.PositiveInfinity : 1 / c; }
        /// <summary>预计多少小时卖出第一批；卖不掉返回无穷大。</summary>
        public double Expect(Goods g, double price, int skip = 0) { double c = Chance(g, price, skip); return c < 0.004 ? double.PositiveInfinity : 1 / c; }
        /// <summary>买家总共付多少，往上取整。</summary>
        public static long Total(double price, long n) => (long)Math.Ceiling(price * n - 1e-6); public static long Net(double price, long n) => (long)Math.Floor(price * n * (1 - Catalog.Fee) + 1e-6); public static long FeeOf(double price, long n) => Total(price, n) - Net(price, n);

        public Listing List(Goods g, double price) { price = Tick(cat.Get(g.id), price); double fair = Fill(g); var l = new Listing { no = s.next++, item = g, total = g.n, price = price, fair = fair, at = s.clock, until = s.clock + ListHours }; s.listings.Add(l); return l; }
        public bool Cancel(int no) { var l = s.listings.FirstOrDefault(x => x.no == no); if (l == null) return false; s.listings.Remove(l); s.claims.Add(new Claim { item = l.item, why = "cancel", at = s.clock, no = l.no, price = l.price, money = l.due }); return true; }

        /// <summary>把能领的钱全拿走。只剩钱的那几笔就此了结，东西另外领。</summary>
        public long Collect() { long m = s.Due; s.money = 0; foreach (var l in s.listings) l.due = 0; foreach (var c in s.claims) c.money = 0; s.claims.RemoveAll(c => c.item == null); return m; }
        /// <summary>改价：钱货都不动，只换价格，重新算三天。</summary>
        public bool Reprice(int no, double price) { var l = s.listings.FirstOrDefault(x => x.no == no); if (l == null || price <= 0) return false; l.price = Tick(cat.Get(l.item.id), price); l.fair = Fill(l.item, no); l.until = s.clock + ListHours; return true; }

        // ---- 时间：打一局走 8 小时，现实里每过一小时走 1 小时 ----
        public int Sync(long raid, DateTime utcNow)
        {
            double add = 0; if (s.raid < 0) s.raid = raid; if (raid > s.raid) { add += Math.Min(30, raid - s.raid) * RaidHours; s.raid = raid; } var was = s.utc == 0 ? utcNow : new DateTime(s.utc, DateTimeKind.Utc); double real = (utcNow - was).TotalHours; if (real > 0) add += Math.Min(MaxAway, real); s.utc = utcNow.Ticks; return Advance(add);
        }
        /// <summary>按整点一格格走。每一格的结果只看种子、挂单号和钟点，所以读档重来结果不变。</summary>
        public int Advance(double hours)
        {
            int sold = 0; double end = s.clock + hours;
            for (long h = (long)Math.Floor(s.clock) + 1; h <= Math.Floor(end); h++)
            {
                s.clock = h; Report(h);
                foreach (var l in s.listings.ToList())
                {
                    if (h >= l.until) { s.listings.Remove(l); s.claims.Add(new Claim { item = l.item, why = "late", at = h, no = l.no, price = l.price, money = l.due }); continue; }
                    if (Hash(s.seed, 31337, l.no, h) / 4294967296.0 >= Chance(l)) continue;
                    int n = l.item.n > 1 ? Math.Max(1, (int)Math.Ceiling(l.item.n * (0.3 + 0.7 * R(4242, l.no, h)))) : 1; long got = Net(l.price, n); l.due += got; l.earned += got; l.item.n -= n; s.dumps.Add(new Dump { id = l.item.id, at = h, n = n }); foreach (var x in l.item.Tree()) Settle(x.id, x == l.item ? n : x.n); Note(l.item.id, n, got, false, FeeOf(l.price, n)); sold += n; if (l.item.n <= 0) { s.listings.Remove(l); s.claims.Add(new Claim { why = "sold", at = h, no = l.no, id = l.item.id, n = l.total, price = l.price, money = l.due }); }
                }
            }
            s.clock = end; Prune(); return sold;
        }
        private void Prune()
        {
            s.dumps.RemoveAll(d => s.clock - d.at > 260); s.lots.RemoveAll(l => s.clock - l.at > Resale); s.gluts.RemoveAll(g => g.until <= s.clock); while (s.deals.Count > 50) s.deals.RemoveAt(0);
            foreach (var k in s.bought.Keys.ToList()) { var p = k.Split(':'); int slot = int.Parse(p[1]); var e = cat.Get(int.Parse(p[0])); if (e == null) continue; double life = 9 + 3.7 * slot + (e.tier == Tier.Rare ? 8 : 0); if ((long)Math.Floor((s.clock + R(e.Id, slot, 1) * life) / life) > long.Parse(p[2])) s.bought.Remove(k); }
        }
        private void Settle(int id, int n) { foreach (var l in s.lots.Where(q => q.id == id).OrderBy(q => q.at).ToList()) { int k = Math.Min(n, l.n); l.n -= k; n -= k; if (l.n <= 0) s.lots.Remove(l); if (n <= 0) return; } }
        private void Note(int id, int n, long money, bool buy, long fee = 0) => s.deals.Add(new Deal { fee = fee, id = id, n = n, money = money, buy = buy, at = s.clock });
        /// <summary>黑市卖过比行情低的货：之后七天这种东西最多按那个价卖。</summary>
        public void SeeBlackSupply(int id, double unit)
        { var e = cat.Get(id); if (e == null || unit * Catalog.Margin / (1 - Catalog.Fee) >= Now.top[Ix(e)]) return; var g = s.gluts.FirstOrDefault(x => x.id == id); if (g == null) s.gluts.Add(g = new Glut { id = id, unit = unit }); g.unit = Math.Min(g.unit, unit); g.until = s.clock + 168; }
    }
}
