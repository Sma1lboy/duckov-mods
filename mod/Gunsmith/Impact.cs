using System;

namespace Gunsmith
{
    /// <summary>一发子弹打在人身上的数。Damage 是每颗弹丸的，霰弹一枪有好几颗。</summary>
    internal struct Round { public int Type, Pellets; public string Name; public float Damage, Pierce, Crit, Rate; }
    /// <summary>一件甲。Type 是物品编号，0 就是没穿。</summary>
    internal struct Vest { public int Type, Level; public float Armor, Max; }
    /// <summary>别的模组改了伤害规则时由它来算：给出伤害倍率和甲还剩多少耐久。不归它管就返回假，按原版算。</summary>
    internal delegate bool ArmorRule(Round r, Vest v, float left, out float scale, out float after);

    /// <summary>伤害算术，和原版 Health.Hurt 一致：伤害 × 爆头倍率 × 2 ÷ (护甲 − 穿甲 + 2)，最少 1 点。不碰游戏。</summary>
    internal static class Impact
    {
        /// <summary>打中一下掉多少血。left 是甲的耐久，会跟着变。</summary>
        public static float Hit(Round r, Vest v, ref float left, bool head, ArmorRule rule)
        {
            float d = r.Damage * (head ? r.Crit : 1); if (v.Type != 0 && rule != null && rule(r, v, left, out var scale, out var after)) { left = after; return scale <= 0 ? 0 : d * scale; }
            if (v.Armor > 0) d *= 2 / (Math.Max(0, Math.Min(999, v.Armor - r.Pierce)) + 2); return d > 0 && d < 1 ? 1 : d;
        }
        /// <summary>几枪打倒，每颗弹丸都打中。打不动返回 0。</summary>
        public static int Shots(Round r, Vest v, float hp, bool head, ArmorRule rule)
        {
            float left = v.Max; for (int n = 1; n <= 200; n++) for (int k = 0; k < Math.Max(1, r.Pellets); k++) { hp -= Hit(r, v, ref left, head, rule); if (hp <= 0) return n; } return 0;
        }
        /// <summary>从第一枪到打倒要多久。</summary>
        public static float Seconds(Round r, int shots) => shots <= 1 || r.Rate <= 0 ? 0 : (shots - 1) / r.Rate;

        // ---- 说人话。shots[0] 是没穿甲，shots[1..] 是各级甲；0 表示打不动 ----
        /// <summary>几级甲以内好打：枪数不超过没甲时的一倍半。</summary>
        public static int Easy(int[] shots) { int e = 0; for (int i = 1; i < shots.Length; i++) { if (shots[i] == 0 || shots[i] > Math.Ceiling(shots[0] * 1.5)) break; e = i; } return e; }
        /// <summary>从几级起别硬碰：打不动，或者要三倍以上的枪数。没有就返回 -1。</summary>
        public static int Hard(int[] shots) { for (int i = 1; i < shots.Length; i++) if (shots[i] == 0 || shots[i] > shots[0] * 3) return i; return -1; }
        public static string Say(int[] shots, bool zh)
        {
            if (shots[0] == 0) return zh ? "这种弹打不动人" : "Can't hurt anyone"; int e = Easy(shots), h = Hard(shots), top = shots.Length - 1; if (e == top) return zh ? "几级甲都好打" : "Good against any armor";
            string a = e == 0 ? zh ? "只适合打没穿甲的" : "Only good against no armor" : zh ? e + " 级甲以内好打" : "Good up to level " + e; return h < 0 ? a : a + (zh ? h == top ? "，" + h + " 级甲别硬碰" : "，" + h + " 级起别硬碰" : ", avoid level " + h + (h == top ? "" : "+"));
        }
        /// <summary>每一级甲该带哪种弹：枪数不比最好的多两成半的里面，挑最便宜的。都打不动返回 -1。</summary>
        public static int[] Best(int[][] shots, double[] price)
        {
            var pick = new int[shots.Length == 0 ? 0 : shots[0].Length]; for (int v = 0; v < pick.Length; v++) { int min = 0; foreach (var s in shots) if (s[v] > 0 && (min == 0 || s[v] < min)) min = s[v]; pick[v] = -1; if (min > 0) for (int b = 0; b < shots.Length; b++) if (shots[b][v] > 0 && shots[b][v] <= Math.Ceiling(min * 1.25) && (pick[v] < 0 || price[b] < price[pick[v]])) pick[v] = b; } return pick;
        }
    }
}
