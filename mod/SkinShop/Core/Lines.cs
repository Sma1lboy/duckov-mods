using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace SkinShop.Core
{
    /// <summary>一个配色。</summary>
    public sealed class Tone { [JsonProperty("编号")] public string Id = ""; [JsonProperty("名字")] public string Zh = ""; [JsonProperty("英文")] public string En = ""; [JsonProperty("权重")] public double Weight = 1; [JsonProperty("色块")] public string Dot = "808080"; [JsonProperty("光")] public string Glow = "FFFFFF"; }
    /// <summary>一款皮肤：自己的名字，自己的几个配色。</summary>
    public sealed class Line
    {
        [JsonProperty("编号")] public string Id = ""; [JsonProperty("名字")] public string Zh = ""; [JsonProperty("英文")] public string En = ""; [JsonProperty("配色")] public Tone[] Tones = new Tone[0];
        public int IndexOf(string tone) => Array.FindIndex(Tones, t => t.Id == tone);
    }
    /// <summary>有哪些款、哪把枪用哪一款。都从清单读，代码里只认「雷暴棱镜」这一个编号，因为第一版的存档全是它。</summary>
    public static class Lines
    {
        public const string Storm = "storm"; private sealed class Book { [JsonProperty("款")] public Line[] Items = new Line[0]; }
        private static Dictionary<string, Line> all = new Dictionary<string, Line>(); private static readonly Dictionary<int, string> guns = new Dictionary<int, string>();
        public static void Load(string json)
        {
            var b = JsonConvert.DeserializeObject<Book>(json) ?? throw new Exception("款式清单是空的"); var d = new Dictionary<string, Line>();
            foreach (var l in b.Items) { if (l.Id == "" || l.Id.Contains("/") || l.Tones.Length == 0 || l.Tones.Any(t => t.Id == "" || t.Id.Contains("/")) || l.Tones.Select(t => t.Id).Distinct().Count() != l.Tones.Length) throw new Exception("款式清单写错了：" + l.Id); d.Add(l.Id, l); }
            if (!d.ContainsKey(Storm)) throw new Exception("款式清单里没有 " + Storm); all = d;
        }
        /// <summary>记下一把枪用哪一款。清单里没有这一款返回假，这把枪就不上架。</summary>
        public static bool Assign(int gun, string line) { if (line == null || !all.ContainsKey(line)) return false; guns[gun] = line; return true; }
        public static Line Get(string id) => id != null && all.TryGetValue(id, out var l) ? l : null;
        public static Line Of(int gun) => guns.TryGetValue(gun, out var id) ? Get(id) : null;
    }
}
