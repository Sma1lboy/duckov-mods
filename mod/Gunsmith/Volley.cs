using System;
using System.Collections.Generic;

namespace Gunsmith
{
    /// <summary>
    /// 试枪：按原版公式算一梭子打下来准星飘到哪。按住不放、不压枪、站着开镜，难度系数按 1。
    /// 原版里竖后坐把准星往远处推，横后坐往两边推，停火超过一会儿才往回收；散布是出膛方向的随机偏角。只有算术，不碰游戏。
    /// </summary>
    internal static class Volley
    {
        public struct Hit { public float X, Y, Time; }
        /// <param name="roll">固定的种子，两把枪用同一组随机数才好比。</param>
        public static List<Hit> Fire(Func<string, float> g, int shots, int roll)
        {
            var r = new Random(roll); var all = new List<Hit>(); float speed = Math.Max(0.5f, g("ShootSpeed")), gap = 1 / speed, push = Math.Min(Math.Max(0.001f, g("RecoilTime")), gap), wait = g("RecoilRecoverTime"), back = g("RecoilRecover"), x = 0, y = 0, now = 0;
            float low = g("DefaultScatterADS") * g("ScatterFactorADS"), top = Math.Max(low, g("MaxScatterADS") * g("ScatterFactorADS")), grow = g("ScatterGrowADS") * g("ScatterFactorADS"), calm = g("ScatterRecoverADS") * grow * speed, wide = low;
            for (int i = 0; i < shots; i++)
            {
                double a = r.NextDouble(), b = r.NextDouble(), c = r.NextDouble(); all.Add(new Hit { X = x + (float)(c - 0.5) * wide * PerDegree, Y = y, Time = now });
                y += (float)(g("RecoilVMin") + (g("RecoilVMax") - g("RecoilVMin")) * a) * g("RecoilScaleV"); x += (float)(g("RecoilHMin") + (g("RecoilHMax") - g("RecoilHMin")) * b) * g("RecoilScaleH"); wide = Math.Min(top, wide + grow); wide = Math.Max(low, wide - calm * gap);
                float rest = gap - Math.Max(push, wait); if (rest > 0) { float far = (float)Math.Sqrt(x * x + y * y), less = Math.Min(far, back * rest); if (far > 0) { x -= x / far * less; y -= y / far * less; } } now += gap;
            }
            return all;
        }
        /// <summary>一度偏角折成多少像素：准星离人约 500 像素（1440 高的画面）时的横向距离。</summary>
        public const float PerDegree = 8.7f;
        /// <summary>整梭子的大小：离第一发的平均距离。越小越集中。</summary>
        public static float Spread(List<Hit> all) { if (all.Count < 2) return 0; float s = 0; foreach (var h in all) s += (float)Math.Sqrt((h.X - all[0].X) * (h.X - all[0].X) + (h.Y - all[0].Y) * (h.Y - all[0].Y)); return s / (all.Count - 1); }
    }
}
