using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

#pragma warning disable 0649   // 字段都是读 json 时填的
namespace Guns
{
    /// <summary>一项数据是怎么来的。借的只能用来摆姿势，不能用来对准。</summary>
    internal enum From { None, Written, Guessed, Borrowed }

    // 下面几个类就是 json 的样子，说明见同目录 README.md。点都是 [x, y, z]，枪根坐标，米。
    internal class HandSheet { [JsonProperty("点")] public float[] At; [JsonProperty("朝向")] public float[] Turn; }
    internal class AimSheet { [JsonProperty("种类")] public string Kind; [JsonProperty("后")] public float[] Rear; [JsonProperty("前")] public float[] Front; [JsonProperty("半径")] public float Radius; }
    internal class SlotSheet { [JsonProperty("点")] public float[] At; [JsonProperty("朝向")] public float[] Turn; [JsonProperty("藏")] public string[] Hide; [JsonProperty("显")] public string[] Show; }
    internal class TellSheet
    {
        /// <summary>一个名字或一组名字，两头可以带 *。</summary>
        [JsonProperty("节点")] public JToken Node;
        public string[] Nodes => Node == null ? new string[0] : Node.Type == JTokenType.Array ? Node.ToObject<string[]>() : new[] { (string)Node };
    }
    /// <summary>弹匣：节点是单独的弹匣节点名（两头可带 *）；框是两个角 [[x,y,z],[x,y,z]]，框里的三角形算弹匣；插口、方向是改自动量出来的数。</summary>
    internal class MagSheet { [JsonProperty("节点")] public string[] Nodes; [JsonProperty("框")] public float[][] Box; [JsonProperty("插口")] public float[] At; [JsonProperty("方向")] public float[] Down; [JsonProperty("不拆")] public bool None; }
    internal class FormSheet
    {
        [JsonProperty("名字")] public string Name; [JsonProperty("认法")] public TellSheet Tell; [JsonProperty("自带")] public string[] BuiltIn; [JsonProperty("枪型")] public string GunType;
        [JsonProperty("右手")] public HandSheet Right; [JsonProperty("左手")] public HandSheet Left; [JsonProperty("枪口")] public float[] Muzzle; [JsonProperty("瞄准线")] public AimSheet Aim;
        [JsonProperty("朝向")] public float[] Turn; [JsonProperty("缩放")] public float Scale = 1; [JsonProperty("槽位")] public Dictionary<string, SlotSheet> Slots; [JsonProperty("弹匣")] public MagSheet Mag;
        public bool Any => Tell == null || Tell.Nodes.Length == 0;
    }
    internal class SwapSheet { [JsonProperty("槽")] public string Slot; [JsonProperty("节点")] public string Node; [JsonProperty("装着")] public int[] Fitted; [JsonProperty("名字含")] public string[] NameHas; [JsonProperty("消音")] public bool? Silenced; }
    internal class GunSheet { [JsonProperty("型号")] public int Type; [JsonProperty("外形")] public List<FormSheet> Forms; [JsonProperty("换件")] public List<SwapSheet> Swaps; }
    internal class LensSheet { [JsonProperty("中心")] public float[] Center; [JsonProperty("朝向")] public float[] Turn; [JsonProperty("半径")] public float Radius; }
    internal class SightSheet { [JsonProperty("型号")] public int Type; [JsonProperty("镜片")] public LensSheet Lens; }

    /// <summary>读规范、查错、认外形。不碰游戏，离线能测。</summary>
    internal static class Spec
    {
        public const string Iron = "机瞄", Rail = "导轨", Glass = "镜", NoAim = "无";
        private static readonly Dictionary<int, GunSheet> guns = new Dictionary<int, GunSheet>();
        private static readonly Dictionary<int, LensSheet> lenses = new Dictionary<int, LensSheet>();
        // 写错的键要报出来，不能悄悄当没写
        private static readonly JsonSerializerSettings strict = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error };

        /// <summary>读进一份枪的 json。有毛病的整份不要，返回毛病；没毛病返回空表。坏数据不该让游戏起不来，所以不抛异常。</summary>
        public static List<string> AddGun(string json)
        {
            GunSheet g; try { g = JsonConvert.DeserializeObject<GunSheet>(json, strict); } catch (Exception e) { return new List<string> { "读不懂：" + e.Message }; }
            var bad = Check(g); if (bad.Count == 0) guns[g.Type] = g; return bad;
        }
        public static List<string> AddSight(string json)
        {
            SightSheet s; try { s = JsonConvert.DeserializeObject<SightSheet>(json, strict); } catch (Exception e) { return new List<string> { "读不懂：" + e.Message }; }
            var bad = new List<string>(); if (s == null || s.Type <= 0) bad.Add("没有型号"); else if (s.Lens == null || !P(s.Lens.Center) || s.Lens.Radius <= 0 || s.Lens.Turn != null && !P(s.Lens.Turn)) bad.Add(s.Type + " 镜片要有中心和半径");
            if (bad.Count == 0) lenses[s.Type] = s.Lens; return bad;
        }
        public static void Clear() { guns.Clear(); lenses.Clear(); }
        public static LensSheet Lens(int sight) => lenses.TryGetValue(sight, out var l) ? l : null;
        public static List<SwapSheet> Swaps(int type) => guns.TryGetValue(type, out var g) ? g.Swaps : null;

        private static bool P(float[] p) => p != null && p.Length == 3 && p.All(v => !float.IsNaN(v) && Math.Abs(v) < 5);
        public static List<string> Check(GunSheet g)
        {
            var bad = new List<string>(); if (g == null || g.Type <= 0) { bad.Add("没有型号"); return bad; }
            if (g.Forms == null || g.Forms.Count == 0 || g.Forms.Contains(null)) { bad.Add(g.Type + " 没有外形"); return bad; }
            if (g.Forms.Count(f => f.Any) > 1) bad.Add(g.Type + " 只能有一条不写认法的外形");
            foreach (var f in g.Forms)
            {
                string at = g.Type + "「" + f.Name + "」"; void Pt(float[] p, string what) { if (p != null && !P(p)) bad.Add(at + what + " 要是三个数"); }
                if (f.Tell != null && f.Tell.Nodes.Any(string.IsNullOrEmpty)) bad.Add(at + "认法里有空名字");
                if (f.GunType != null && !f.GunType.StartsWith("GunType_")) bad.Add(at + "枪型要用游戏标签 GunType_*");
                foreach (var (h, n) in new[] { (f.Right, "右手"), (f.Left, "左手") }) if (h != null) { if (!P(h.At)) bad.Add(at + n + " 要有点"); Pt(h.Turn, n + "朝向"); }
                Pt(f.Muzzle, "枪口"); Pt(f.Turn, "朝向"); if (f.Scale <= 0) bad.Add(at + "缩放要大于 0");
                if (f.Aim != null) { if (f.Aim.Kind != Iron && f.Aim.Kind != Rail && f.Aim.Kind != Glass && f.Aim.Kind != NoAim) bad.Add(at + "瞄准线种类只能是 机瞄、导轨、镜、无"); else if (f.Aim.Kind != NoAim && (!P(f.Aim.Rear) || !P(f.Aim.Front) || f.Aim.Front[2] <= f.Aim.Rear[2])) bad.Add(at + "瞄准线要有后、前两点，前在后的前面"); }
                if (f.Mag != null) { Pt(f.Mag.At, "弹匣插口"); Pt(f.Mag.Down, "弹匣方向"); if (f.Mag.Box != null && (f.Mag.Box.Length != 2 || !P(f.Mag.Box[0]) || !P(f.Mag.Box[1]) || Enumerable.Range(0, 3).Any(i => f.Mag.Box[0][i] >= f.Mag.Box[1][i]))) bad.Add(at + "弹匣的框要两个角，先小后大"); }
                if (f.Slots != null) foreach (var s in f.Slots) { if (s.Key.Contains("/")) bad.Add(at + "槽位 " + s.Key + "：子槽第一版不支持"); if (s.Value == null || !P(s.Value.At)) bad.Add(at + "槽位 " + s.Key + " 要有点"); else Pt(s.Value.Turn, "槽位 " + s.Key + " 朝向"); }
            }
            if (g.Swaps != null) foreach (var s in g.Swaps) if (s == null || string.IsNullOrEmpty(s.Slot) || string.IsNullOrEmpty(s.Node)) bad.Add(g.Type + " 换件每条要有槽和节点");
            return bad;
        }

        /// <summary>名字对不对得上。写法两头可以带 *：~* 是开头，*abc 是结尾，*abc* 是含有。</summary>
        public static bool Like(string name, string pat)
        {
            if (name == null || string.IsNullOrEmpty(pat)) return false; bool a = pat.StartsWith("*"), b = pat.Length > 1 && pat.EndsWith("*"); string core = pat.Substring(a ? 1 : 0, pat.Length - (a ? 1 : 0) - (b ? 1 : 0));
            return a && b ? name.IndexOf(core, StringComparison.Ordinal) >= 0 : a ? name.EndsWith(core, StringComparison.Ordinal) : b ? name.StartsWith(core, StringComparison.Ordinal) : name == core;
        }

        /// <summary>这把枪现在是哪个外形。shown 是枪下面正显示着的节点名。从上往下第一条认上的算数，没写认法的兜底；都不是返回 null。</summary>
        public static FormSheet Pick(int type, ICollection<string> shown)
        {
            if (!guns.TryGetValue(type, out var g)) return null; FormSheet rest = null;
            foreach (var f in g.Forms) { if (f.Any) { rest = f; continue; } if (f.Tell.Nodes.All(p => shown.Any(n => Like(n, p)))) return f; }
            return rest;
        }

        /// <summary>借手的位置：同枪型里两只手和枪口都写了的第一把，型号小的优先，结果固定。没有返回 null。</summary>
        public static FormSheet Lender(string gunType, int notType) => string.IsNullOrEmpty(gunType) ? null : guns.Values.Where(g => g.Type != notType).OrderBy(g => g.Type).SelectMany(g => g.Forms).FirstOrDefault(f => f.GunType == gunType && f.Right != null && f.Left != null && f.Muzzle != null);

        /// <summary>把借来的点换到这把枪上：前后按枪口远近的比例，高低跟着枪管轴线走。</summary>
        public static float[] Lend(float[] p, float[] theirMuzzle, float[] myMuzzle) => new[] { p[0], myMuzzle[1] + p[1] - theirMuzzle[1], theirMuzzle[2] > 0.05f ? p[2] * myMuzzle[2] / theirMuzzle[2] : p[2] };
    }
}
