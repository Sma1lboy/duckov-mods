using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>带回来的一件东西怎么处理。</summary>
    public enum Fate { Keep, List, Sell }
    public sealed class Find { public int id, n = 1; public double list; /* 上架到手 */ public double shop; /* 卖商人到手 */ public bool need; /* 任务、建造、配装要用 */ public bool canList = true, canSell = true; public Fate fate; public string why = ""; public object tag; }
    /// <summary>清点：要用的留下；上架比卖商人多得明显、又有空摊位的上架，差得最多的先占摊位；其余卖商人；两边都不收的留下。</summary>
    public static class Haul
    {
        public const double Better = 1.15, Least = 150;
        public static void Sort(List<Find> all, int stalls)
        {
            foreach (var f in all) { f.fate = f.need || !f.canSell && !f.canList || f.shop <= 0 && f.list <= 0 ? Fate.Keep : f.canSell && f.shop > 0 ? Fate.Sell : Fate.Keep; }
            foreach (var f in all.Where(f => f.fate != Fate.Keep || !f.need && f.canList && !f.canSell).Where(f => f.canList && f.list >= f.shop * Better && f.list - f.shop >= Least).OrderByDescending(f => f.list - f.shop).ThenBy(f => f.id).Take(Math.Max(0, stalls))) f.fate = Fate.List;
        }
        /// <summary>点一下换下一种能做的处理。</summary>
        public static Fate Next(Find f, int free) { for (int i = 1; i <= 3; i++) { var x = (Fate)(((int)f.fate + i) % 3); if (x == Fate.Keep || x == Fate.Sell && f.canSell && f.shop > 0 || x == Fate.List && f.canList && (free > 0)) return x; } return Fate.Keep; }
        public static (double listed, double sold, int keep) Sum(IEnumerable<Find> all) { double l = 0, s = 0; int k = 0; foreach (var f in all) if (f.fate == Fate.List) l += f.list; else if (f.fate == Fate.Sell) s += f.shop; else k++; return (l, s, k); }
    }
}
