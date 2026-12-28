using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>腾地方：哪几叠是多出来的。用得上的留两倍，其余才挑；只整叠地挑，不拆。</summary>
    public static class Spare
    {
        public const int Times = 2, Orange = 4;
        /// <summary>stacks：同一种东西在仓库里的每一叠有几个、能不能动（上锁的不能动，但算进留下的数）。返回挑中的是第几叠。先挑小叠，腾出的格子多。</summary>
        public static List<int> Pick(IList<(int n, bool fixedOne)> stacks, long need)
        {
            var l = new List<int>(); long left = stacks.Sum(s => (long)s.n), keep = Math.Max(0, need) * Times;
            foreach (var i in Enumerable.Range(0, stacks.Count).Where(i => !stacks[i].fixedOne).OrderBy(i => stacks[i].n).ThenByDescending(i => i)) { if (left - stacks[i].n < keep) break; left -= stacks[i].n; l.Add(i); }
            return l;
        }
        /// <summary>这一种能不能挑：橙色以上不挑；在两局里都见过才挑。</summary>
        public static bool May(int rank, int seen) => rank < Orange && seen >= 2;
        /// <summary>又在一局里搜到：见过的次数加一，到二为止。</summary>
        public static void See(Dictionary<int, int> known, IEnumerable<int> got) { foreach (var id in got.Distinct()) known[id] = Math.Min(2, (known.TryGetValue(id, out var k) ? k : 0) + 1); }
    }
}
