using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Newtonsoft.Json;

namespace SkinShop.Core
{
    /// <summary>抽取的全部数字。页面上写的概率和这里算的是同一份，改了设置页面跟着变。</summary>
    public sealed class Odds
    {
        [JsonProperty("一抽多少钱")] public long Price = 6800;
        [JsonProperty("新开张送几张券")] public int Gift = 10;
        [JsonProperty("成功撤离一次送几张券")] public int PerExtract = 1;
        [JsonProperty("极品概率")] public double Fine = 0.10;
        [JsonProperty("最多几抽必出极品")] public int Pity = 25;
        [JsonProperty("配色权重")] public Dictionary<string, double> Colors = new Dictionary<string, double> { ["雷青"] = 20, ["紫电"] = 18, ["赤霆"] = 18, ["霜白钻"] = 20, ["墨金"] = 11, ["樱粉"] = 11, ["极光"] = 2 };
        [JsonProperty("成色权重")] public Dictionary<string, double> Grades = new Dictionary<string, double> { ["原封"] = 10, ["微痕"] = 22, ["久战"] = 36, ["斑驳"] = 22, ["残锋"] = 10 };
        [JsonProperty("成色上限（磨损 0 到 1）")] public Dictionary<string, double> GradeTop = new Dictionary<string, double> { ["原封"] = 0.07, ["微痕"] = 0.18, ["久战"] = 0.4, ["斑驳"] = 0.7, ["残锋"] = 1 };
        [JsonProperty("重复的极品折多少碎片")] public int ShardFine = 60;
        [JsonProperty("重复的优品折多少碎片")] public int ShardPlain = 10;
        [JsonProperty("碎片按成色乘多少")] public Dictionary<string, double> ShardByGrade = new Dictionary<string, double> { ["原封"] = 1.6, ["微痕"] = 1.3, ["久战"] = 1, ["斑驳"] = 0.8, ["残锋"] = 0.6 };
        [JsonProperty("换指定极品要多少碎片")] public int BuyFine = 300;
        [JsonProperty("换指定优品要多少碎片")] public int BuyPlain = 60;
        [JsonProperty("极光多要几倍碎片")] public double RareTimes = 2;

        /// <summary>改坏了的数字拉回能用的范围。</summary>
        public Odds Checked()
        {
            var d = new Odds(); Price = Math.Max(0, Price); Gift = Math.Max(0, Gift); PerExtract = Math.Max(0, PerExtract); Fine = double.IsNaN(Fine) ? d.Fine : Math.Min(1, Math.Max(0, Fine)); Pity = Math.Max(1, Pity); ShardFine = Math.Max(0, ShardFine); ShardPlain = Math.Max(0, ShardPlain); BuyFine = Math.Max(1, BuyFine); BuyPlain = Math.Max(1, BuyPlain); RareTimes = Math.Max(1, RareTimes);
            Dictionary<string, double> Fix(Dictionary<string, double> x, Dictionary<string, double> y) { if (x == null) return y; var o = y.ToDictionary(k => k.Key, k => x.TryGetValue(k.Key, out var v) && !double.IsNaN(v) ? Math.Max(0, v) : x.Count == 0 ? k.Value : 0); return o.Values.Sum() > 0 ? o : y; }
            Colors = Fix(Colors, d.Colors); Grades = Fix(Grades, d.Grades); ShardByGrade = Fix(ShardByGrade, d.ShardByGrade); GradeTop = Fix(GradeTop, d.GradeTop); double last = 0; foreach (var k in d.GradeTop.Keys) { if (GradeTop[k] <= last) { GradeTop = d.GradeTop; break; } last = GradeTop[k]; } return this;
        }
        /// <summary>只用来检查设置里的「配色权重」。</summary>
        public static readonly string[] ColorNames = { "雷青", "紫电", "赤霆", "霜白钻", "墨金", "樱粉", "极光" }, GradeNames = { "原封", "微痕", "久战", "斑驳", "残锋" };
        /// <summary>一款里每个配色的权重。雷暴棱镜看设置，别的款看清单。</summary>
        public double[] Weights(Line l) => l.Id == Lines.Storm ? l.Tones.Select(t => Colors.TryGetValue(t.Zh, out var w) ? w : 0).ToArray() : l.Tones.Select(t => Math.Max(0, t.Weight)).ToArray();
        /// <summary>抽这把枪时，这个配色的概率。</summary>
        public double Chance(Line l, int tone) { var w = Weights(l); double all = w.Sum(); return all > 0 ? w[tone] / all : 1.0 / w.Length; }
        public double GradeChance(int g) => Grades[GradeNames[g]] / Grades.Values.Sum();
        public int GradeOf(double wear) { for (int i = 0; i < 4; i++) if (wear < GradeTop[GradeNames[i]]) return i; return 4; }
        /// <summary>算上保底以后，平均多少抽出一个极品。</summary>
        public double Average { get { double miss = 1, sum = 0; for (int i = 1; i <= Pity; i++) { double p = i == Pity ? 1 : Fine; sum += i * miss * p; miss *= 1 - p; } return sum; } }
        public int Shards(Skin s) => (int)Math.Round((s.fine ? ShardFine : ShardPlain) * ShardByGrade[GradeNames[GradeOf(s.wear)]]);
        public int Cost(Line l, int tone, bool fine) => (int)Math.Round((fine ? BuyFine : BuyPlain) * (l.Id == Lines.Storm && l.Tones[tone].Id == "aurora" ? RareTimes : 1));
    }

    /// <summary>一件皮肤。磨损、花纹在得到的那一刻定死。</summary>
    public sealed class Skin
    {
        /// <summary>第一版的配色编号 0 到 6 对应谁。只给老存档用，永远不改。</summary>
        internal static readonly string[] First = { "cyan", "violet", "red", "frost", "ink", "pink", "aurora" };
        public int id, seed; public bool fine, seen; public double wear; private string key; private int gun0, color0;
        /// <summary>是什么：「枪/款/配色」，比如 238/storm/cyan。存档认这个。</summary>
        public string what { get => key ??= Name(gun0, color0); set => key = value; }
        /// <summary>第一版的两个数字。照样写出去，退回第一版也读得懂；读的时候有 what 就以 what 为准。</summary>
        public int gun { get => key == null ? gun0 : int.TryParse(Part(0), out var g) ? g : 0; set => gun0 = value; }
        public int color { get => key == null ? color0 : Line == Lines.Storm ? Array.IndexOf(First, Tone) : Lines.Get(Line)?.IndexOf(Tone) ?? -1; set => color0 = value; }
        [JsonIgnore] public string Line => Part(1); [JsonIgnore] public string Tone => Part(2); private string Part(int i) { var p = what.Split('/'); return i < p.Length ? p[i] : ""; }
        private static string Name(int gun, int color) { var l = Lines.Of(gun); if (l != null && l.Id != Lines.Storm && color >= 0 && color < l.Tones.Length) return gun + "/" + l.Id + "/" + l.Tones[color].Id; return gun + "/" + Lines.Storm + "/" + (color >= 0 && color < First.Length ? First[color] : "?" + color); }
        public static Skin Of(int gun, Line l, int tone) => new Skin { what = gun + "/" + l.Id + "/" + l.Tones[tone].Id };
        public Skin Copy() => (Skin)MemberwiseClone();
        [OnDeserialized] private void Read(StreamingContext _) { if (string.IsNullOrEmpty(key)) key = Name(gun0, color0); }
    }
    /// <summary>一个存档位的全部皮肤记录。</summary>
    public sealed class State
    {
        /// <summary>成套头盔背包穿哪个：「款/配色」，空是不穿。suit 和 mateSuit 是第一版的写法（配色编号加一），照样写出去。</summary>
        public string dress = ""; public int suit; /// <summary>分屏的额外玩家各穿各的：玩家编号 → 枪 → 皮肤。主角的在 worn 里。</summary>
        public Dictionary<int, Dictionary<int, int>> mates = new Dictionary<int, Dictionary<int, int>>(); public Dictionary<int, int> mateSuit = new Dictionary<int, int>(); public Dictionary<int, string> mateDress = new Dictionary<int, string>(); public int version = 2, next = 1, since, pulls, shards, tickets; public uint raid; public ulong seed; public List<Skin> owned = new List<Skin>(); public Dictionary<int, int> worn = new Dictionary<int, int>(); public List<Skin> last = new List<Skin>();
        /// <summary>有这个配色的极品，成套的头盔和背包就能穿。取成色最好的那件的样子。</summary>
        public Skin Suit(string set) => string.IsNullOrEmpty(set) ? null : owned.Where(s => s.Line + "/" + s.Tone == set && s.fine).OrderBy(s => s.wear).FirstOrDefault();
        public Skin Find(int id) => owned.FirstOrDefault(s => s.id == id); public Skin On(int gun, int who = 0) => WornBy(who).TryGetValue(gun, out var id) ? Find(id) : null;
        public Dictionary<int, int> WornBy(int who) { if (who == 0) return worn; if (!mates.TryGetValue(who, out var d)) mates[who] = d = new Dictionary<int, int>(); return d; }
        public string SuitBy(int who) => who == 0 ? dress ?? "" : mateDress.TryGetValue(who, out var c) ? c ?? "" : "";
        private static int Old(string set) => set != null && set.StartsWith(Lines.Storm + "/") ? Array.IndexOf(Skin.First, set.Substring(Lines.Storm.Length + 1)) + 1 : 0;
        public void Dress(int who, string set) { set ??= ""; if (who == 0) { dress = set; suit = Old(set); return; } if (set == "") { mateDress.Remove(who); mateSuit.Remove(who); } else { mateDress[who] = set; if (Old(set) > 0) mateSuit[who] = Old(set); else mateSuit.Remove(who); } }
        /// <summary>第一版的记录读进来就换成新写法。皮肤自己会换，这里换头盔背包。</summary>
        [OnDeserialized] private void Read(StreamingContext _)
        {
            string New(int c) => c > 0 && c <= Skin.First.Length ? Lines.Storm + "/" + Skin.First[c - 1] : ""; mateDress ??= new Dictionary<int, string>(); dress ??= ""; /* 不看 version：退回第一版再存过的记录，版本号还是 2，新写法却没了 */ if (dress == "") dress = New(suit); foreach (var kv in mateSuit) if (!mateDress.ContainsKey(kv.Key) && kv.Value > 0) mateDress[kv.Key] = New(kv.Value); version = 2;
        }
    }
    /// <summary>一抽的结果：得到什么；是重复的话，哪一件折成了多少碎片。</summary>
    public sealed class Pull { public Skin skin; public bool dupe, better; public int shards; }

    /// <summary>抽取规则。不碰钱，也不碰游戏；同样的种子和次数永远抽出同样的结果。</summary>
    public static class Gacha
    {
        public static ulong Mix(ulong x) { x += 0x9E3779B97F4A7C15UL; x = (x ^ x >> 30) * 0xBF58476D1CE4E5B9UL; x = (x ^ x >> 27) * 0x94D049BB133111EBUL; return x ^ x >> 31; }
        private static double U(ref ulong s) { s = Mix(s); return (s >> 11) / (double)(1UL << 53); }
        private static int Pick(double[] w, double u) { double x = u * w.Sum(); for (int i = 0; i < w.Length; i++) { x -= w[i]; if (x < 0) return i; } for (int i = w.Length - 1; i > 0; i--) if (w[i] > 0) return i; return 0; }
        public static State New(ulong seed, Odds o) => new State { seed = seed, tickets = o.Gift };

        /// <summary>抽 n 次，只出这把枪自己那一款的配色。保底各枪合着算。直接改 s，调用者先付好钱；要反悔就丢掉这个 s。</summary>
        public static List<Pull> Draw(State s, Odds o, int gun, int n)
        {
            var line = Lines.Of(gun) ?? throw new InvalidOperationException("这把枪没有款式：" + gun); var tones = o.Weights(line); var grades = Odds.GradeNames.Select(x => o.Grades[x]).ToArray(); var got = new List<Pull>(); s.last.Clear(); for (int i = 0; i < n; i++)
            {
                s.pulls++; s.since++; ulong r = Mix(s.seed ^ (ulong)s.pulls * 0xD1342543DE82EF95UL); bool fine = U(ref r) < o.Fine || s.since >= o.Pity; if (fine) s.since = 0; int tone = Pick(tones, U(ref r)), g = Pick(grades, U(ref r)); double lo = g == 0 ? 0 : o.GradeTop[Odds.GradeNames[g - 1]], hi = o.GradeTop[Odds.GradeNames[g]], wear = lo + (hi - lo) * Math.Min(0.999, U(ref r)); int seed = (int)(U(ref r) * 1000000);
                var k = Skin.Of(gun, line, tone); k.fine = fine; k.wear = wear; k.seed = seed; got.Add(Take(s, o, k));
            }
            foreach (var p in got) s.last.Add(p.skin.Copy()); return got;
        }
        /// <summary>收下一件。同枪同配色同做工只留成色好的那件，另一件折碎片；换掉的那件要是正装着，新的自动接上。</summary>
        public static Pull Take(State s, Odds o, Skin k)
        {
            var old = s.owned.FirstOrDefault(x => x.what == k.what && x.fine == k.fine); if (old == null) { k.id = s.next++; s.owned.Add(k); return new Pull { skin = k }; }
            bool better = k.wear < old.wear; int give = o.Shards(better ? old : k); s.shards += give; if (better) { k.id = old.id; s.owned[s.owned.IndexOf(old)] = k; } return new Pull { skin = k, dupe = true, better = better, shards = give };
        }
        /// <summary>用碎片换指定的一件，给的是原封。换不了返回空。</summary>
        public static Pull Buy(State s, Odds o, int gun, int tone, bool fine)
        {
            var line = Lines.Of(gun); if (line == null || tone < 0 || tone >= line.Tones.Length) return null; int cost = o.Cost(line, tone, fine); var k = Skin.Of(gun, line, tone); var old = s.owned.FirstOrDefault(x => x.what == k.what && x.fine == fine); if (s.shards < cost || old != null && o.GradeOf(old.wear) == 0) return null; s.shards -= cost; s.pulls++; ulong r = Mix(s.seed ^ (ulong)s.pulls * 0xA24BAED4963EE407UL);
            k.fine = fine; k.wear = Math.Min(U(ref r) * o.GradeTop["原封"], old == null ? 1 : old.wear * 0.999); k.seed = (int)(U(ref r) * 1000000); return Take(s, o, k);
        }
        /// <summary>穿上或脱下。id 为 0 是原版。</summary>
        public static void Wear(State s, int gun, int id, int who = 0) { var on = s.WornBy(who); if (id == 0) on.Remove(gun); else if (s.Find(id)?.gun == gun) on[gun] = id; }
        public static int Left(State s, Odds o) => Math.Max(1, o.Pity - s.since);
    }
}
