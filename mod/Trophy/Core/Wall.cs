using System;
using System.Collections.Generic;
using System.Linq;

namespace Trophy.Core
{
    /// <summary>枪墙怎么排。每把枪一排，每个配色一列；配色数一样的枪才放同一块板上，免得窄的那几排空一大截。</summary>
    public static class Wall
    {
        public const int Rows = 3; public sealed class Panel { public int[] Guns; public int Tones; public float Mid, Wide; }
        /// <summary>每块板最多三排，多了平均分到几块上。色数多的那种摆在前面；同色数的保持原来的先后。返回的位置以整面墙的中点为零。</summary>
        public static List<Panel> Plan(IEnumerable<(int gun, int tones)> guns, float step, float edge, float gap, out float half)
        {
            var l = new List<Panel>(); foreach (var g in guns.Where(g => g.tones > 0).GroupBy(g => g.tones).OrderByDescending(g => g.Key))
            {
                var all = g.Select(x => x.gun).ToArray(); int many = (all.Length + Rows - 1) / Rows, rows = (all.Length + many - 1) / many; for (int i = 0; i < all.Length; i += rows) l.Add(new Panel { Guns = all.Skip(i).Take(rows).ToArray(), Tones = g.Key, Wide = g.Key * step + edge });
            }
            half = l.Count == 0 ? 0 : (l.Sum(p => p.Wide) + (l.Count - 1) * gap) / 2; float x = -half; foreach (var p in l) { p.Mid = x + p.Wide / 2; x += p.Wide + gap; } return l;
        }
    }
}
