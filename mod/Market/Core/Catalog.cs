using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>从游戏里读出来的一种物品。规则只认这些字段，不碰游戏类型，所以能单独测。</summary>
    public sealed class ItemDef
    {
        public int id, quality, value, stack = 1, pack = 1; /* 不能手滑卖掉的：钥匙和特殊物品 */ public bool Precious => Has("Key") || Has("SpecialKey") || Has("ColorCard") || Has("JLab"); public string name = "", en = "", key = "", caliber; public string[] tags = new string[0]; public float dur; public bool repairable, sellable = true, hasIcon = true, gun, opens; /* 枪的每个配件槽能装哪些配件 */ public int[][] fits = new int[0][];
        public bool Has(string t) => Array.IndexOf(tags, t) >= 0;
    }
    public struct Part { public int id; public double n; public Part(int i, double c) { id = i; n = c; } }
    /// <summary>花 money 和 input 得到 output：配方和拆解都用它。</summary>
    public sealed class Recipe { public double money; public List<Part> input = new List<Part>(), output = new List<Part>(); public string kind = ""; }
    /// <summary>价格来源表里的一行：别的玩家市场的挂单价快照，只是参考，不是成交价。</summary>
    public sealed class Quote { public int id, listings; public double avg, market, min, max; }
    public sealed class QuoteTable { public string source = "", date = ""; public List<Quote> rows = new List<Quote>(); }

    public enum Tier { Common, Fine, Rare }

    /// <summary>一种物品的底子：平时值多少、商人卖多少收多少、市场一天吃得下多少。具体价格每 4 小时由 Book 出一张。</summary>
    public sealed class Entry
    {
        public ItemDef def; public double Fair, Shop = double.PositiveInfinity, Merchant, Depth; public bool CanBuy, CanSell, FromQuote; public Tier tier; public string cat = "misc";
        public int Id => def.id;
    }

    /// <summary>
    /// 物品总表。这里算好两样不随行情变的东西：平时值多少，和「保底值」——靠商人、合成、拆解最多能换回多少钱。
    /// 防刷钱靠 Book 每 4 小时出的价格单：开价不低于保底值，买家出的价扣掉手续费后不高于当时最便宜的到手成本。
    /// </summary>
    public sealed class Catalog
    {
        public const double Fee = 0.10, Margin = 0.98; public Book book; public readonly Dictionary<int, Entry> all = new Dictionary<int, Entry>(); public readonly List<string> notes = new List<string>(); public string quoteDate = "";
        public readonly List<int> vanillaLeaks = new List<int>(), held = new List<int>();
        public Entry Get(int id) => all.TryGetValue(id, out var e) ? e : null;

        private static readonly string[] never = { "Quest", "Cash", "Character", "Sticky", "NotForSell", "NotSellable" }, noBuy = { "Key", "SpecialKey", "Special", "DestroyInBase", "DestroyOnLootBox", "Formula", "Formula_Blueprint", "Formula_Medic", "Formula_Printer", "Formula_Normal", "JLab", "AdvancedDebuffMode", "Fish", "Crop", "Seed", "Bait" };
        private static readonly double[] guess = { 0.95, 0.95, 0.95, 1.0, 1.05, 1.15, 1.25, 1.25, 1.25 };
        public static bool Named(ItemDef d) => d.name.Trim().Length > 0 && !d.name.StartsWith("*") && !d.name.StartsWith("?") && d.key.IndexOf("Template", StringComparison.OrdinalIgnoreCase) < 0 && !d.name.Contains("模板") && d.hasIcon;

        public static Catalog Build(IEnumerable<ItemDef> items, IEnumerable<(int id, double price)> shop, Func<int, double> sellFactor, IEnumerable<Recipe> recipes, QuoteTable quotes)
        {
            var c = new Catalog(); var quote = new Dictionary<int, Quote>(); if (quotes != null) { c.quoteDate = quotes.date; foreach (var q in quotes.rows) quote[q.id] = q; }
            foreach (var (id, price) in shop) if (!c.shops.TryGetValue(id, out var old) || price < old) c.shops[id] = price;
            foreach (var d in items)
            {
                c.values[d.id] = d.value; if (d.value <= 1 || !Named(d) || never.Any(d.Has) || !d.sellable) continue; var e = new Entry { def = d, cat = Category(d), CanSell = true }; e.CanBuy = d.quality >= 1 && d.quality <= 6 && d.tags.Length > 0 && !d.opens && !noBuy.Any(d.Has); e.tier = TierOf(d, e.cat); e.Merchant = d.value * sellFactor(d.id); if (c.shops.TryGetValue(d.id, out var sp)) e.Shop = sp;
                double b = quote.TryGetValue(d.id, out var q) ? Trust(q, d.value) : 0; e.FromQuote = b > 0; e.Fair = b > 0 ? b : Guess(e); c.all[d.id] = e;
            }
            c.Learn(); foreach (var e in c.all.Values) e.Depth = Math.Max(2, 30000 / e.Fair) * (e.tier == Tier.Rare ? 0.5 : 1) * (quote.TryGetValue(e.Id, out var q) ? Math.Min(2, Math.Max(0.5, Math.Sqrt(q.listings / 20.0))) : 1);
            foreach (var e in c.all.Values) c.keep[e.Id] = e.Merchant; var rs = recipes.Where(r => r.input.Count > 0 && r.output.Count > 0).ToList(); var leaks = c.Leaks(rs); var sound = rs.Where(r => !leaks.Contains(r)).ToList(); c.Lift(sound, leaks); c.Guard(rs); c.book = new Book(c, rs, c.shops, c.keep, c.floor); return c;
        }
        /// <summary>原版自己就赚的配方：只靠商人进货、合成、拆解，成品卖商人已经比材料贵。</summary>
        private HashSet<Recipe> Leaks(List<Recipe> rs)
        {
            var bad = new HashSet<Recipe>(); while (true) { var cost = Cheapest(rs.Where(r => !bad.Contains(r)).ToList(), new Dictionary<int, double>(shops)); var more = rs.Where(r => !bad.Contains(r) && r.input.All(p => cost.ContainsKey(p.id)) && r.output.Sum(p => p.n * Keep(p.id)) > (r.money + r.input.Sum(p => p.n * cost[p.id])) * 1.0001).ToList(); if (more.Count == 0) return bad; foreach (var r in more) bad.Add(r); }
        }
        /// <summary>从已有的进货价出发，把合成、拆解都算上，每样东西最低多少钱能弄到。拆出来的零件按保底值分摊成本。</summary>
        private Dictionary<int, double> Cheapest(List<Recipe> rs, Dictionary<int, double> cost)
        {
            double Cost(int id) => cost.TryGetValue(id, out var x) ? x : double.PositiveInfinity; double Share(int id) => Math.Max(Keep(id), 0.01);
            for (int round = 0; round < 100; round++)
            {
                bool moved = false; foreach (var r in rs) { double total = r.money; foreach (var p in r.input) total += p.n * Cost(p.id); if (double.IsInfinity(total)) continue; double weight = r.output.Sum(p => p.n * Share(p.id)); foreach (var p in r.output) { double each = total * Share(p.id) / weight; if (each >= Cost(p.id) * 0.9999) continue; cost[p.id] = each; moved = true; } } if (!moved) break;
            }
            return cost;
        }

        /// <summary>没有挂单价时的估价：原版价 × 按品质的系数，稀有的再贵一点。</summary>
        private static double Guess(Entry e) { int q = e.def.quality; return e.def.value * (q >= 0 && q < guess.Length ? guess[q] : 1.2) * (e.tier == Tier.Rare ? 1.3 : e.tier == Tier.Fine ? 1.1 : 1); }
        /// <summary>同类校正：已知物品的挂单价比估价高多少低多少，取中位数，带着整类没有挂单价的一起动。知道的越少，改得越轻；一件都不知道的大类跟着全体走。</summary>
        private void Learn()
        {
            double Mid(List<double> v) { v.Sort(); return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2; } var known = all.Values.Where(e => e.FromQuote).ToList(); if (known.Count == 0) return; double Off(Entry e) => Math.Log(e.Fair / Guess(e)); double total = Mid(known.Select(Off).ToList()) * known.Count / (known.Count + 4.0); shift.Clear();
            foreach (var g in all.Values.GroupBy(e => e.cat)) { var k = g.Where(e => e.FromQuote).Select(Off).ToList(); double n = k.Count, by = n == 0 ? total : (Mid(k) * n + total * 3) / (n + 3); shift[g.Key] = (Math.Exp(by), k.Count); foreach (var e in g) if (!e.FromQuote) e.Fair *= Math.Exp(by); }
        }
        /// <summary>每个大类的估价被校正了多少倍、依据几件。</summary>
        public readonly Dictionary<string, (double by, int from)> shift = new Dictionary<string, (double, int)>();
        /// <summary>挂单价可信才用：在售太少、最高最低差太多、和原版价差太多倍，都当没有。</summary>
        public static double Trust(Quote q, double value)
        {
            if (q.listings < 3) return 0; double p = q.market > 0 && q.avg > 0 ? Math.Min(q.market, q.avg) : Math.Max(q.market, q.avg); if (p <= 0) return 0; if (q.min > 0 && q.max / q.min > 25 && q.listings < 8) return 0; double r = p / value; return r < 0.5 || r > 6 ? 0 : p;
        }

        private readonly Dictionary<int, double> keep = new Dictionary<int, double>();
        private double Keep(int id) => keep.TryGetValue(id, out var x) ? x : 0;
        /// <summary>
        /// 保底值：一件东西靠商人、合成、拆解最多能换回多少钱。比如六个中级零件能做成一把卖商人 2100 的枪，零件的保底值就得摊到这个数。
        /// 交易行最低开价不能低于保底值，否则买零件、造枪、卖商人就能刷钱。摊不下去的（材料本来就在商人那里便宜卖）是原版自己的漏洞，记下来。
        /// </summary>
        private void Lift(List<Recipe> rs, HashSet<Recipe> leaks)
        {
            var easy = Cheapest(rs, new Dictionary<int, double>(shops)); double Shop(int id) => easy.TryGetValue(id, out var s) ? s : double.PositiveInfinity; var stuck = new HashSet<Recipe>(); // 保底值不会超过原版里弄到它的最低成本，所以除了漏洞配方都摊得平
            for (int round = 0; round < 200; round++)
            {
                bool moved = false;
                foreach (var r in rs)
                {
                    if (stuck.Contains(r)) continue; double need = r.output.Sum(p => p.n * Keep(p.id)) - r.money, have = r.input.Sum(p => p.n * Math.Min(Keep(p.id), Shop(p.id))); if (need <= have * 1.0001 + 0.01) continue;
                    var free = r.input.Where(p => double.IsInfinity(Shop(p.id)) && Get(p.id)?.CanBuy != true).ToList(); if (free.Count == 0) free = r.input.Where(p => Keep(p.id) < Shop(p.id)).ToList(); if (free.Count == 0) { stuck.Add(r); continue; }
                    double weight = free.Sum(p => p.n * Worth(p.id)), gap = need - have; foreach (var p in free) keep[p.id] = Math.Min(Math.Max(Shop(p.id), Keep(p.id)), Keep(p.id) + gap * Worth(p.id) / weight); moved = true;
                    if (free.Any(p => Keep(p.id) > 8 * Math.Max(10, Worth(p.id)))) stuck.Add(r);
                }
                if (!moved) break;
            }
            stuck.UnionWith(leaks); foreach (var r in stuck) foreach (var p in r.input) { var e = Get(p.id); if (e != null && e.CanBuy) { e.CanBuy = false; held.Add(p.id); } } // 这些材料商人那里有；交易行再供货，就是帮漏洞加速
            foreach (var r in stuck) foreach (var p in r.output) if (!vanillaLeaks.Contains(p.id)) vanillaLeaks.Add(p.id);
        }
        /// <summary>
        /// 交易行自己的底价：把漏洞配方也算进去，东西经过任何步骤最多能换回多少，开价就不能低于多少。商人那边能不能赚是原版的事，至少不能从交易行进货去喂它。
        /// 抬得太离谱的（绕着圈越换越多），干脆不供货。
        /// </summary>
        private void Guard(List<Recipe> rs)
        {
            var made = new HashSet<int>(rs.SelectMany(r => r.output).Select(p => p.id)); // 缺一样「不卖也做不出来」的材料，这条路就断了，差价全记在它头上，不牵连别的
            foreach (var k in keep) floor[k.Key] = k.Value; double F(int id) => floor.TryGetValue(id, out var x) ? x : 0; bool Sold(int id) => Get(id)?.CanBuy == true;
            for (int round = 0; round < 60; round++)
            {
                bool moved = false; foreach (var r in rs) { double gap = r.output.Sum(p => p.n * F(p.id)) - r.money - r.input.Sum(p => p.n * F(p.id)); if (gap <= 0.01 + r.money * 1e-4) continue; var free = r.input.Where(p => !Sold(p.id)).ToList(); var stop = free.Where(p => !made.Contains(p.id)).ToList(); if (stop.Count > 0) free = stop; if (free.Count == 0) free = r.input; double weight = free.Sum(p => p.n * Worth(p.id)); foreach (var p in free) { floor[p.id] = F(p.id) + gap * Worth(p.id) / weight; if (Sold(p.id) && F(p.id) > 1.6 * Worth(p.id)) { Get(p.id).CanBuy = false; held.Add(p.id); } if (F(p.id) > 50 * Worth(p.id)) floor[p.id] = 50 * Worth(p.id); else moved = true; } } if (!moved) break;
            }
            foreach (var e in all.Values) if (e.CanBuy && F(e.Id) * 1.03 > e.Shop * 1.05) { e.CanBuy = false; held.Add(e.Id); } // 底价比商人还贵，没有挂出来的意义
        }
        private readonly Dictionary<int, double> floor = new Dictionary<int, double>();
        private readonly Dictionary<int, double> values = new Dictionary<int, double>(), shops = new Dictionary<int, double>(); private double Worth(int id) => values.TryGetValue(id, out var v) ? Math.Max(1, v) : 1;

        public static Tier TierOf(ItemDef d, string cat)
        {
            bool fight = cat == "gun" || cat == "armor" || cat == "ammo" || cat == "melee"; if (d.quality >= 6 || fight && d.quality >= 5 || d.value >= 20000) return Tier.Rare; return fight && d.quality == 4 || d.quality == 5 || d.value >= 6000 ? Tier.Fine : Tier.Common;
        }
        public static readonly string[] Cats = { "gun", "ammo", "armor", "pack", "acc", "med", "food", "elec", "tool", "lux", "misc" };
        public static string Category(ItemDef d)
        {
            if (d.Has("Bullet")) return "ammo"; if (d.gun || d.Has("Gun")) return "gun"; if (d.Has("MeleeWeapon")) return "melee"; if (d.Has("Armor") || d.Has("Helmat") || d.Has("FaceMask") || d.Has("Headset")) return "armor"; if (d.Has("Backpack") || d.Has("Continer")) return "pack"; if (d.Has("Accessory")) return "acc"; if (d.Has("Medic") || d.Has("Healing") || d.Has("Injector")) return "med";
            if (d.Has("Food") || d.Has("Drink") || d.Has("Fish")) return "food"; if (d.Has("Electric") || d.Has("Computer")) return "elec"; if (d.Has("Luxury") || d.Has("Gem") || d.Has("Totem")) return "lux"; if (d.Has("Tool") || d.Has("Material") || d.Has("Daily") || d.Has("Explosive")) return "tool"; return "misc";
        }

        // ---- 耐久：能修的，每差一截只按修理费打折，所以「买破的、修好、再卖」赚不到；不能修的按剩余比例算 ----
        public static double AskAt(Entry e, double full, double d) => e.def.dur <= 0 ? full : e.def.repairable ? Math.Max(full - 0.5 * e.def.value * (1 - d), e.Merchant * d * 1.05) : full * Math.Max(d, 0.02);
        public static double TopAt(Entry e, double top, double d) => e.def.dur <= 0 ? top : e.def.repairable ? Math.Max(0, top - Math.Min(0.5 * e.def.value / (1 - Fee), top) * (1 - d)) : top * d;
    }
}
