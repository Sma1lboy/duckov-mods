using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>一件存进交易行的东西，连同配件和里面装的，原样保存。</summary>
    public sealed class Goods
    {
        public int id, n = 1; public double d = 1; public List<Var> vars = new List<Var>(); public List<Slot> slots = new List<Slot>(); public List<Cell> bag = new List<Cell>(); public List<int> locks = new List<int>();
        public IEnumerable<Goods> Tree() { yield return this; foreach (var s in slots) foreach (var x in s.item.Tree()) yield return x; foreach (var c in bag) foreach (var x in c.item.Tree()) yield return x; }
        public Goods Shallow(int count) { var g = (Goods)MemberwiseClone(); g.n = count; return g; }
    }
    public sealed class Var { public string k; public int t; public string v; public bool s; }
    public sealed class Slot { public string k; public Goods item; }
    public sealed class Cell { public int p; public Goods item; }

    public sealed class Listing { public int no; public Goods item; public int total; public double price; /* 单价，可堆叠的便宜货带一位小数 */ public double at, until, fair; /* 挂上时的建议价 */ /* due 是卖出去还没领的钱 */ public long earned, due; }
    /// <summary>等着领的一笔：卖光了（只有钱，item 为空），或者没卖掉、撤单退回来的东西。</summary>
    public sealed class Claim { public Goods item; public string why; public double at; public int no, id, n; public double price; public long money; public int Id => item?.id ?? id; public int Count => item?.n ?? n; }
    public sealed class Dump { public int id; public double at, n; }
    public sealed class Deal { public long fee; public int id; public double at; public int n; public long money; public bool buy; }
    public sealed class Watch { public int id; public double price; public bool told; }
    /// <summary>黑市放过低价货：这段时间里买家不会出更高的价。</summary>
    public sealed class Glut { public int id; public double until, unit; }

    /// <summary>从交易行买来的货：两周内转手最多赚 5%，按件数记账，卖掉就销账。</summary>
    public sealed class Lot { public int id, n; public double at, unit; }

    public sealed class State
    {
        public int version = 1; public uint seed; public double clock = 1000; public long utc; /* 游戏里的钟和市场时间差几小时 */ public double phase = -1; public long raid = -1; public int next = 1; public long money;
        public List<Listing> listings = new List<Listing>(); public List<Claim> claims = new List<Claim>(); public List<Dump> dumps = new List<Dump>(); public Dictionary<string, int> bought = new Dictionary<string, int>(); public List<Deal> deals = new List<Deal>(); public List<Watch> watch = new List<Watch>(); public List<Glut> gluts = new List<Glut>(); public List<Lot> lots = new List<Lot>(); public List<News> news = new List<News>(); /* 哪张图搜到过哪类东西多少件 */ public Dictionary<string, Dictionary<string, double>> finds = new Dictionary<string, Dictionary<string, double>>();
        public IEnumerable<Goods> Held => listings.Select(l => l.item).Concat(claims.Where(c => c.item != null).Select(c => c.item)); public long Due => money + listings.Sum(l => l.due) + claims.Sum(c => c.money);
    }

    public sealed class Offer
    {
        public int id, slot, left; public long epoch; public double price, dur = 1, until; public string seller; public int[] parts = new int[0]; public string Key => id + ":" + slot + ":" + epoch;
    }
}
