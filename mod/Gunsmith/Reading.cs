using System;
using System.Collections.Generic;
using System.Linq;

namespace Gunsmith
{
    /// <summary>一项属性怎么看：名字、越大越好还是越小越好、怎么写。只有规则，不碰游戏类型，可以不开游戏测。</summary>
    internal sealed class Trait
    {
        public string Key, Zh, En, ShortZh, ShortEn, Unit = "", Format = "0.##"; public bool Less; public float Weight = 1; public Func<Func<string, float>, float> Read;
        /// <summary>好处拆成「谁」和「怎么样」，怎么样相同的能并成一句；「谁」可以空着。坏处是一句完整的话，后面接数字。</summary>
        public string WhoZh, GoodZh, BadZh, WhoEn, GoodEn, BadEn;
        public Trait Say(string whoZh, string goodZh, string badZh, string whoEn, string goodEn, string badEn) { WhoZh = whoZh; GoodZh = goodZh; BadZh = badZh; WhoEn = whoEn; GoodEn = goodEn; BadEn = badEn; return this; }
        public string Name(bool zh) => zh ? Zh : En;
        /// <summary>候选列表里用的短名字，三项要排得下。</summary>
        public string Brief(bool zh) => (zh ? ShortZh : ShortEn) ?? Name(zh);
        public string Write(float v) => v.ToString(Format) + Unit; public string Write(float v, bool zh) => v.ToString(Format) + (zh && Unit == "s" ? " 秒" : Unit);
    }

    /// <summary>一项变化。Rate 是相对原来变了多少，Better 说明是好是坏。</summary>
    internal struct Shift { public Trait Trait; public float From, To, Rate; public bool Better; public float Size => Math.Abs(Rate) * Trait.Weight; }

    internal static class Reading
    {
        /// <summary>左边一直显示的几项。算法和游戏开枪时用的一致：散布 = 基础散布 × 系数，后坐 = 平均值 × 系数。</summary>
        public static readonly Trait[] Main =
        {
            new Trait { Key = "Damage", Zh = "伤害", En = "Damage", Format = "0.#", Weight = 1.5f, Read = g => g("Damage") }.Say("", "打得更疼", "伤害低了", "", "hits harder", "damage down"),
            new Trait { Key = "Rate", Zh = "射速", En = "Fire rate", Format = "0", Unit = "/min", Weight = 1.4f, Read = g => g("ShootSpeed") * 60 }.Say("射速", "更快", "射速慢了", "fires", "faster", "fire rate down"),
            new Trait { Key = "RecoilV", Zh = "竖向后坐", En = "V. recoil", ShortZh = "竖后坐", ShortEn = "V recoil", Format = "0", Less = true, Read = g => (g("RecoilVMin") + g("RecoilVMax")) / 2 * g("RecoilScaleV") }.Say("", "更稳", "枪口更跳，后坐大了", "", "steadier", "recoil up"),
            new Trait { Key = "RecoilH", Zh = "横向后坐", En = "H. recoil", ShortZh = "横后坐", ShortEn = "H recoil", Format = "0", Less = true, Weight = 0.9f, Read = g => (Math.Abs(g("RecoilHMin")) + Math.Abs(g("RecoilHMax"))) / 2 * g("RecoilScaleH") }.Say("", "更稳", "左右更晃，后坐大了", "", "steadier", "side recoil up"),
            new Trait { Key = "Spread", Zh = "开镜散布", En = "Aimed spread", Less = true, Weight = 0.9f, Read = g => g("DefaultScatterADS") * g("ScatterFactorADS") }.Say("开镜", "更准", "开镜散布大了", "aimed fire", "more accurate", "aimed spread up"),
            new Trait { Key = "Hip", Zh = "腰射散布", En = "Hip spread", Less = true, Weight = 0.7f, Read = g => g("DefaultScatter") * g("ScatterFactor") }.Say("腰射", "更准", "腰射散布大了", "hip fire", "more accurate", "hip spread up"),
            new Trait { Key = "Aim", Zh = "开镜时间", En = "Aim time", ShortZh = "开镜", ShortEn = "Aim", Unit = "s", Less = true, Weight = 1.1f, Read = g => g("ADSTime") }.Say("开镜", "更快", "开镜慢了", "aims", "faster", "aiming slower by"),
            new Trait { Key = "Range", Zh = "射程", En = "Range", Format = "0.#", Unit = "m", Read = g => g("BulletDistance") }.Say("", "打得更远", "射程短了", "", "reaches farther", "range down"),
            new Trait { Key = "Weight", Zh = "重量", En = "Weight", Unit = "kg", Less = true, Weight = 0.45f, Read = g => g("Weight") }.Say("", "更轻", "重了", "", "lighter", "heavier by"),
            new Trait { Key = "Mag", Zh = "弹匣", En = "Magazine", Format = "0", Weight = 0.9f, Read = g => g("Capacity") }.Say("", "弹匣更大", "弹匣少了", "", "holds more rounds", "magazine down"),
        };
        /// <summary>其他常见属性的短名字和说法。没写在这里的用游戏自己的名字。</summary>
        public static readonly Dictionary<string, Trait> Known = new Dictionary<string, Trait>
        {
            ["ReloadTime"] = new Trait { Zh = "换弹", En = "Reload", Weight = 0.8f }.Say("换弹", "更快", "换弹慢了", "reloads", "faster", "reload slower by"),
            ["MoveSpeedMultiplier"] = new Trait { Zh = "移速", En = "Move speed", Weight = 1.2f }.Say("移动", "更快", "移动慢了", "moves", "faster", "movement slower by"),
            ["AdsWalkSpeedMultiplier"] = new Trait { Zh = "开镜移速", En = "Aim walk", Weight = 0.7f }.Say("开镜走动", "更快", "开镜走动慢了", "walks aiming", "faster", "aim walk slower by"),
            ["SoundRange"] = new Trait { Zh = "枪声", En = "Noise", Weight = 0.7f }.Say("", "更安静", "枪声传得更远", "", "quieter", "louder by"),
            ["CritRate"] = new Trait { Zh = "暴击", En = "Crit", Weight = 0.9f }.Say("", "更容易暴击", "暴击低了", "", "crits more often", "crit down"),
            ["CritDamageFactor"] = new Trait { Zh = "爆头伤害", En = "Headshot", ShortZh = "爆头", Weight = 0.9f }.Say("", "爆头更疼", "爆头伤害低了", "", "headshots hit harder", "headshot damage down"),
            ["ArmorPiercing"] = new Trait { Zh = "穿甲", En = "Pierce", Weight = 1.2f }.Say("", "穿甲更强", "穿甲弱了", "", "pierces better", "piercing down"),
            ["BulletSpeed"] = new Trait { Zh = "弹速", En = "Bullet speed", Weight = 0.6f }.Say("子弹", "更快", "子弹慢了", "bullets fly", "faster", "bullet speed down"),
        };
        /// <summary>上面已经算进去的原版属性，不再单独列。</summary>
        public static readonly HashSet<string> Used = new HashSet<string> { "Damage", "ShootSpeed", "RecoilVMin", "RecoilVMax", "RecoilScaleV", "RecoilHMin", "RecoilHMax", "RecoilScaleH", "DefaultScatter", "ScatterFactor", "DefaultScatterADS", "ScatterFactorADS", "ADSTime", "BulletDistance", "Capacity", "Weight" };

        /// <summary>从 a 换到 b 的变化，重要的在前。变化不到 0.5% 的不算。</summary>
        public static List<Shift> Compare(Func<string, float> a, Func<string, float> b, IEnumerable<Trait> also = null)
        {
            var all = new List<Shift>(); foreach (var t in also == null ? Main : Main.Concat(also))
            {
                float x = t.Read(a), y = t.Read(b); if (float.IsNaN(x) || float.IsNaN(y)) continue; float d = y - x; float rate = Math.Abs(x) < 1e-4f ? Math.Abs(d) < 1e-4f ? 0 : Math.Sign(d) : d / Math.Abs(x);
                if (Math.Abs(rate) < 0.005f) continue; all.Add(new Shift { Trait = t, From = x, To = y, Rate = rate, Better = d > 0 != t.Less });
            }
            return all.OrderByDescending(s => s.Size).ToList();
        }
        /// <summary>一行里写哪几项：1% 左右的零头不写，除非只有零头。</summary>
        public static List<Shift> Top(List<Shift> all, int n) { var big = all.Where(s => Math.Abs(s.Rate) >= 0.025f || s.Trait.Key == "Mag").Take(n).ToList(); return big.Count > 0 ? big : all.Take(1).ToList(); }

        /// <summary>变化超过一倍时，百分比看着吓人又说不清，改写成前后两个数。</summary>
        public static bool Huge(Shift s) => Math.Abs(s.From) >= 1e-4f && s.Trait.Key != "Mag" && Math.Abs(s.Rate) >= 0.995f;
        /// <summary>相对变化写成 +12%。从 0 开始的没有百分比，写实际差多少；弹匣写几发；超过一倍写前后两个数。</summary>
        public static string Change(Shift s) { if (Huge(s)) return s.From.ToString(s.Trait.Format) + "→" + s.Trait.Write(s.To); float d = s.To - s.From; string sign = d > 0 ? "+" : "-"; if (Math.Abs(s.From) < 1e-4f || s.Trait.Key == "Mag") return sign + s.Trait.Write(Math.Abs(d)); return sign + Math.Max(1, Math.Round(Math.Abs(s.Rate) * 100)).ToString("0") + "%"; }

        /// <summary>一句人话：好处最多两层意思，说法一样的并在一起（开镜和射速都更快）；坏处只说最大的一样，带数字。</summary>
        public static string Say(List<Shift> all, bool zh)
        {
            var known = all.Where(s => s.Trait.GoodZh != null && s.Size >= 0.01f).ToList(); if (known.Count == 0) return all.Count > 0 ? zh ? "主要数值不变" : "Main numbers unchanged" : zh ? "数值没有变化" : "No change";
            var groups = new List<(string how, List<string> who)>(); foreach (var s in known.Where(s => s.Better))
            {
                string how = zh ? s.Trait.GoodZh : s.Trait.GoodEn, who = zh ? s.Trait.WhoZh : s.Trait.WhoEn; int at = groups.FindIndex(g => g.how == how); if (at < 0) { if (groups.Count == 2) continue; groups.Add((how, new List<string>())); at = groups.Count - 1; }
                if (who != "" && groups[at].who.Count < 3 && !groups[at].who.Contains(who)) groups[at].who.Add(who);
            }
            var bad = known.Where(s => !s.Better).ToList(); if (groups.Count > 0) bad.RemoveAll(s => Math.Abs(s.Rate) < 0.04f); /* 有好处时，三四个点的零头不值得说 */ string worst = bad.Count == 0 ? "" : Huge(bad[0]) ? (zh ? bad[0].Trait.BadZh + "，" : (bad[0].Trait.BadEn.EndsWith(" by") ? bad[0].Trait.BadEn.Substring(0, bad[0].Trait.BadEn.Length - 3) : bad[0].Trait.BadEn) + ", ") + bad[0].From.ToString(bad[0].Trait.Format) + " → " + bad[0].Trait.Write(bad[0].To, zh) : (zh ? bad[0].Trait.BadZh : bad[0].Trait.BadEn) + " " + Change(bad[0]).TrimStart('+', '-') + (zh && bad[0].Trait.Key == "Mag" ? " 发" : "");
            if (groups.Count == 0) return zh ? worst : Cap(worst); string plus = zh ? string.Join("，", groups.Select(g => List(g.who, "、", "和") + (g.who.Count > 1 ? "都" : "") + g.how)) : Cap(string.Join("; ", groups.Select(g => (List(g.who, ", ", " and ") + " " + g.how).Trim()))); return worst == "" ? plus : zh ? plus + "，但" + worst : plus + ", but " + worst;
        }
        private static string List(List<string> w, string comma, string and) => w.Count < 2 ? string.Concat(w) : string.Join(comma, w.Take(w.Count - 1)) + and + w[w.Count - 1];
        private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
