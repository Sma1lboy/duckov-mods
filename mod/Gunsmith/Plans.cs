using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Gunsmith
{
    /// <summary>一套方案：哪个槽装哪种配件。槽用「父槽/子槽」的路径，父槽总在子槽前面。只有规则，不碰游戏类型。</summary>
    internal sealed class Plan
    {
        public string Name = ""; public int Gun; public List<Part> Parts = new List<Part>();
        public sealed class Part { public string Path; public int Type; public Part() { } public Part(string path, int type) { Path = path; Type = type; } }
        public Plan Sort() { Parts = Parts.Where(p => !string.IsNullOrEmpty(p.Path) && p.Type > 0).GroupBy(p => p.Path).Select(g => g.First()).OrderBy(p => p.Path.Count(c => c == '/')).ThenBy(p => p.Path, StringComparer.Ordinal).ToList(); return this; }
        public bool Same(Plan o) => o != null && Gun == o.Gun && Parts.Count == o.Parts.Count && Parts.All(p => o.Parts.Any(q => q.Path == p.Path && q.Type == p.Type));
        public int At(string path) => Parts.FirstOrDefault(p => p.Path == path)?.Type ?? 0;
    }

    /// <summary>
    /// 改枪码：Sma1lboy-Gunsmith-码。前缀只是告诉别人这是哪个模组的，读的时候有没有都行；码只有字母和数字，双击就能选全。
    /// 内容：版本、枪、几件，然后每件是槽和编号，最后三个字节校验；常见的槽名占一个字节，模组加的槽名写全。1.0.0 的 GS1- 码照样认。
    /// </summary>
    internal static class Code
    {
        public const string Head = "Sma1lboy-Gunsmith-"; private const string Abc = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"; private const int Version = 1, Most = 20000;
        private static readonly string[] keys = { "Scope", "Muzzle", "Grip", "Stock", "Tec", "Mag", "Gem", "GuaJian", "Magazine", "Barrel", "Special", "Ammo" }; // 只能往后加，改了顺序旧码就错了
        public static string Write(Plan p)
        {
            var b = new List<byte> { Version }; Num(b, p.Gun); Num(b, p.Parts.Count); foreach (var x in p.Parts) { var seg = x.Path.Split('/'); Num(b, seg.Length); foreach (var s in seg) { int k = Array.IndexOf(keys, s); if (k >= 0) b.Add((byte)(k + 1)); else { var u = Encoding.UTF8.GetBytes(s); b.Add(0); Num(b, u.Length); b.AddRange(u); } } Num(b, x.Type); }
            int c = Sum24(b); b.Add((byte)(c >> 16)); b.Add((byte)(c >> 8)); b.Add((byte)c); b.Reverse(); b.Add(0); var n = new BigInteger(b.ToArray()); var o = new StringBuilder(); while (!n.IsZero) { n = BigInteger.DivRem(n, 62, out var r); o.Insert(0, Abc[(int)r]); } return Head + o;
        }
        /// <summary>从一段文字里找出改枪码，前后有别的字、换行都不要紧。没带前缀的码容易撞上普通文字，所以枪和配件的编号都得查得到才算（known）。</summary>
        public static Plan Read(string text, Func<int, bool> known)
        {
            text ??= ""; if (text.Length > Most) text = text.Substring(0, Most);
            foreach (Match m in Regex.Matches(text, "(?<![A-Za-z0-9])((?i:" + Head + "))?([A-Za-z0-9]{8,2000})(?![A-Za-z0-9])", RegexOptions.CultureInvariant)) { var p = New(m.Groups[2].Value); if (p != null && (m.Groups[1].Success || known(p.Gun) && p.Parts.All(x => known(x.Type)))) return p; }
            foreach (Match m in Regex.Matches(text, "GS1-([A-Za-z0-9_-]{6,2000})")) { var p = Old(m.Groups[1].Value); if (p != null) return p; }
            return null;
        }
        private static Plan New(string s)
        {
            var n = BigInteger.Zero; foreach (char c in s) n = n * 62 + Abc.IndexOf(c); var b = n.ToByteArray().ToList(); if (b[b.Count - 1] == 0) b.RemoveAt(b.Count - 1); b.Reverse(); int k = b.Count - 3; if (k < 3 || b[0] != Version) return null;
            int want = b[k] << 16 | b[k + 1] << 8 | b[k + 2]; b.RemoveRange(k, 3); if (Sum24(b) != want) return null; b.RemoveAt(0); return Body(b);
        }
        private static Plan Old(string s)
        {
            if (s.Length % 4 == 1) return null; var b = Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight((s.Length + 3) / 4 * 4, '=')).ToList(); int k = b.Count - 2; if (k < 2) return null; int want = b[k] << 8 | b[k + 1]; b.RemoveRange(k, 2); return Sum(b) == want ? Body(b) : null;
        }
        private static Plan Body(List<byte> b)
        {
            try
            {
                int at = 0; var p = new Plan { Gun = Num(b, ref at) }; int n = Num(b, ref at); if (n < 0 || n > 64) return null; for (int i = 0; i < n; i++) { int deep = Num(b, ref at); if (deep < 1 || deep > 6) return null; var seg = new List<string>(); for (int k = 0; k < deep; k++) { int id = b[at++]; if (id > 0) { if (id > keys.Length) return null; seg.Add(keys[id - 1]); continue; } int len = Num(b, ref at); if (len < 0 || len > 60) return null; seg.Add(Encoding.UTF8.GetString(b.ToArray(), at, len)); at += len; } p.Parts.Add(new Plan.Part(string.Join("/", seg), Num(b, ref at))); }
                return at == b.Count && p.Gun > 0 ? p.Sort() : null;
            }
            catch (Exception e) when (e is FormatException || e is ArgumentException || e is IndexOutOfRangeException) { return null; }
        }
        private static void Num(List<byte> b, int v) { uint u = (uint)v; while (u >= 128) { b.Add((byte)(u | 128)); u >>= 7; } b.Add((byte)u); }
        private static int Num(List<byte> b, ref int at) { uint v = 0; for (int s = 0; s < 35; s += 7) { byte x = b[at++]; v |= (uint)(x & 127) << s; if (x < 128) return (int)v; } throw new FormatException(); }
        private static int Sum24(List<byte> b) { int c = 0xB704CE; foreach (var x in b) { c ^= x << 16; for (int i = 0; i < 8; i++) { c <<= 1; if ((c & 0x1000000) != 0) c ^= 0x1864CFB; } } return c; }
        /// <summary>旧码用的两字节校验。</summary>
        private static int Sum(List<byte> b) { int c = 0xFFFF; foreach (var x in b) { c ^= x << 8; for (int i = 0; i < 8; i++) c = (c & 0x8000) != 0 ? c << 1 ^ 0x1021 : c << 1; c &= 0xFFFF; } return c; }
    }

    /// <summary>推荐的三个方向。分数 = 各项变化率 × 权重，变好加分，变差扣分。全用原版数值，只是看重的不同。</summary>
    internal sealed class Goal
    {
        public string Zh, En; public Dictionary<string, float> Want;
        public static readonly Goal[] All =
        {
            new Goal { Zh = "稳", En = "Steady", Want = new Dictionary<string, float> { ["RecoilV"] = 1, ["RecoilH"] = 0.85f, ["Spread"] = 0.5f, ["Mag"] = 0.12f, ["Aim"] = 0.15f, ["Damage"] = 0.3f, ["Rate"] = 0.2f, ["MoveSpeedMultiplier"] = 0.2f, ["Weight"] = 0.03f, ["CritDamageFactor"] = 0.15f } },
            new Goal { Zh = "快", En = "Fast", Want = new Dictionary<string, float> { ["Aim"] = 1, ["MoveSpeedMultiplier"] = 1.3f, ["ReloadTime"] = 0.5f, ["Rate"] = 0.8f, ["Hip"] = 0.4f, ["RecoilV"] = 0.12f, ["RecoilH"] = 0.1f, ["Damage"] = 0.3f, ["Weight"] = 0.06f, ["CritDamageFactor"] = 0.15f } },
            new Goal { Zh = "远", En = "Long range", Want = new Dictionary<string, float> { ["Range"] = 1.2f, ["Spread"] = 0.9f, ["BulletSpeed"] = 0.5f, ["Damage"] = 0.8f, ["RecoilV"] = 0.45f, ["RecoilH"] = 0.35f, ["CritDamageFactor"] = 0.4f, ["Aim"] = 0.08f, ["Weight"] = 0.02f } },
        };
        public float Score(List<Shift> from) { float s = 0; foreach (var x in from) if (Want.TryGetValue(x.Trait.Key, out var w)) s += w * Math.Min(1.5f, Math.Abs(x.Rate)) * (x.Better ? 1 : -1); return s; }
        /// <summary>说取舍时先说这个方向看重的。</summary>
        public List<Shift> First(List<Shift> all) => all.OrderByDescending(x => Math.Abs(x.Rate) * (Want.TryGetValue(x.Trait.Key, out var w) ? w * 3 : x.Trait.Weight * 0.6f)).ToList();
        /// <summary>每个槽各挑分最高的，分数一样时要便宜的。没有加分的就保留现在装着的（比如瞄具），除非它明显拖后腿。</summary>
        public Plan Pick(int gun, IEnumerable<(string path, int type, long price, List<Shift> shifts)> all, Plan now = null)
        { var p = new Plan { Gun = gun }; foreach (var g in all.GroupBy(x => x.path)) { var best = g.Select(x => (x, s: Score(x.shifts))).Where(x => x.s > 0.005f).OrderByDescending(x => Math.Round(x.s, 3)).ThenBy(x => x.x.price).FirstOrDefault(); if (best.x.path != null) { p.Parts.Add(new Plan.Part(best.x.path, best.x.type)); continue; } int on = now?.At(g.Key) ?? 0; if (on > 0 && g.Where(x => x.type == on).Select(x => Score(x.shifts)).DefaultIfEmpty(-9).First() > -0.12f) p.Parts.Add(new Plan.Part(g.Key, on)); } return p.Sort(); }
    }
}
