using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>一套装备：身上各槽穿什么（枪连配件和弹匣里的子弹），背包里带什么。只记种类和数量，不记具体是哪一件。</summary>
    public sealed class Kit
    {
        public string name = ""; public string id = ""; public string when = ""; /* 打的哪张图 */ public string map = ""; public List<Piece> worn = new List<Piece>(); public List<Load> bag = new List<Load>(); /* 当时背包里的全部，包括不算配装的零碎，清点战利品时要用 */ public List<Load> brought = new List<Load>();
        /* 存的时候确实空着的槽，穿的时候才脱。旧文件没有这一项，没记的槽一律不动身上那件 */ public List<string> empty = new List<string>();
        public sealed class Piece { public string slot; public Goods item; } public sealed class Load { public int id, n; }
        public bool Empty => worn.Count == 0 && bag.Count == 0;
        /// <summary>两套是不是一样，不看名字和时间。</summary>
        public string Mark => string.Join(";", worn.OrderBy(p => p.slot, StringComparer.Ordinal).Select(p => p.slot + "=" + string.Join(",", p.item.Tree().Select(g => g.id + "x" + g.n)))) + "|" + string.Join(",", bag.OrderBy(b => b.id).Select(b => b.id + "x" + b.n));
        /// <summary>去掉磨损这类只属于那一件的记录。</summary>
        public static Goods Bare(Goods g) => new Goods { id = g.id, n = g.n, d = 1, slots = g.slots.Select(s => new Slot { k = s.k, item = Bare(s.item) }).ToList(), bag = g.bag.Select(c => new Cell { p = c.p, item = Bare(c.item) }).ToList() };
    }

    /// <summary>手上的一件（或一叠）东西。slot 不为空表示正穿在那个槽里；bag 表示在背包里，否则在仓库。</summary>
    public sealed class Own { public int id, n = 1; public double d = 1; public string slot; public bool bag, mine; /* mine：枪上的配件槽 → 编号 */ public Dictionary<string, int> parts = new Dictionary<string, int>(); public object tag; }

    /// <summary>
    /// 把一套装备和手上的东西对一遍。只算账，不动东西；真正搬动在 Kits.Wear。
    /// 一件东西只会派一次用场，所以算出来「齐了」就真的够。
    /// </summary>
    public sealed class Fitting
    {
        public enum Kind { Worn, Part, Mag, Bag }
        public sealed class Row { public Kind kind; public string slot, path; public int id, need, have; public List<(Own o, int n)> from = new List<(Own, int)>(); public Own swap; /* 手上有、能顶替的 */ public Row host; public int Lack => Math.Max(0, need - have); }
        public readonly List<Row> rows = new List<Row>(); public bool Ready => rows.All(r => r.Lack == 0); public IEnumerable<Row> Lacks => rows.Where(r => r.Lack > 0);

        /// <param name="like">第二件能不能顶第一件（槽位、口径、等级都由外面判断），返回越小越像，负数是不行。</param>
        public static Fitting Of(Kit kit, List<Own> own, Func<int, int, string, double> like)
        {
            var f = new Fitting(); var left = own.ToDictionary(o => o, o => o.n); int Free(Own o) => left[o]; void Use(Row r, Own o, int n) { left[o] -= n; r.have += n; r.from.Add((o, n)); }
            foreach (var p in kit.worn) f.rows.Add(new Row { kind = Kind.Worn, slot = p.slot, id = p.item.id, need = 1 });
            // 已经穿对的先占住，免得被别的槽挑走；再从背包、仓库里挑，配件对得上的多、耐久高的优先
            foreach (var r in f.rows) { var o = own.FirstOrDefault(x => x.slot == r.slot && x.id == r.id && Free(x) > 0); if (o != null) Use(r, o, 1); }
            foreach (var r in f.rows.Where(r => r.Lack > 0))
            {
                var want = Parts(kit.worn.First(p => p.slot == r.slot).item).ToDictionary(x => x.path, x => x.id); var o = own.Where(x => x.id == r.id && Free(x) > 0).OrderBy(x => x.slot != null).ThenBy(x => x.d < 0.3).ThenByDescending(x => x.parts.Count(q => want.TryGetValue(q.Key, out var w) && w == q.Value)).ThenByDescending(x => x.d).ThenByDescending(x => x.bag).FirstOrDefault(); if (o != null) Use(r, o, 1);
            }
            foreach (var r in f.rows.Where(r => r.Lack > 0)) { var o = own.Where(x => Free(x) > 0 && x.id != r.id).Select(x => (x, k: like(r.id, x.id, r.slot))).Where(x => x.k >= 0).OrderBy(x => x.x.slot != null && x.x.slot != r.slot).ThenBy(x => x.k).ThenByDescending(x => x.x.d).Select(x => x.x).FirstOrDefault(); if (o != null) { r.swap = o; left[o]--; } }
            foreach (var host in f.rows.ToList())
            {
                var item = kit.worn.First(p => p.slot == host.slot).item; var on = host.from.Count > 0 ? host.from[0].o : null; foreach (var (path, id) in Parts(item)) { var r = new Row { kind = Kind.Part, slot = host.slot, path = path, id = id, need = 1, host = host }; f.rows.Add(r); if (on != null && on.parts.TryGetValue(path, out var had) && had == id) { r.have = 1; continue; } var o = own.FirstOrDefault(x => x.id == id && x.slot == null && Free(x) > 0); if (o != null) Use(r, o, 1); }
            }
            // 弹匣和背包：同一种东西合在一起数
            foreach (var p in kit.worn) foreach (var g in p.item.bag.Where(c => c.item != null).GroupBy(c => c.item.id)) { var r = new Row { kind = Kind.Mag, slot = p.slot, id = g.Key, need = g.Sum(c => c.item.n), host = f.rows.First(x => x.kind == Kind.Worn && x.slot == p.slot) }; f.rows.Add(r); var on = r.host.from.Count > 0 ? r.host.from[0].o : null; if (on != null && on.parts.TryGetValue("#" + r.id, out var loaded)) r.have = Math.Min(r.need, loaded); Take(r); }
            foreach (var b in kit.bag) { var r = new Row { kind = Kind.Bag, id = b.id, need = b.n }; f.rows.Add(r); Take(r); }
            void Take(Row r) { foreach (var o in own.Where(x => x.id == r.id && x.slot == null).OrderByDescending(x => x.bag).ThenByDescending(x => x.d).ThenBy(x => x.n)) { if (r.Lack == 0) break; int k = Math.Min(Free(o), r.Lack); if (k > 0) Use(r, o, k); } }
            return f;
        }
        /// <summary>枪上的配件，路径用 / 连，父件在前。</summary>
        public static IEnumerable<(string path, int id)> Parts(Goods g, string at = "") { foreach (var s in g.slots) { if (s.item == null) continue; yield return (at + s.k, s.item.id); foreach (var x in Parts(s.item, at + s.k + "/")) yield return x; } }
    }

    /// <summary>补货：同一种东西从几处买最便宜。</summary>
    public sealed class Supply
    {
        public int id, gives; public double each; public long cost; public object source; public int most; /* 最多能买几份 */ public int take;
        /// <summary>按单价从低到高拿够 n 个。整份卖的会多出一点。买不够时返回能买到的，由 got 看差多少。</summary>
        public static List<Supply> Fill(IEnumerable<Supply> offers, int n, out int got, out long cost)
        { got = 0; cost = 0; var list = new List<Supply>(); foreach (var o in offers.Where(o => o.gives > 0 && o.most > 0).OrderBy(o => o.each).ThenBy(o => o.gives)) { if (got >= n) break; int k = Math.Min(o.most, (n - got + o.gives - 1) / o.gives); o.take = k; got += k * o.gives; list.Add(o); } foreach (var o in list) cost += o.Cost; return list; }
        /// <summary>整份的算整份的钱；交易行论个卖，总额取整。</summary>
        public long Cost => cost > 0 ? cost * take : Engine.Total(each, take * gives);
    }
}
