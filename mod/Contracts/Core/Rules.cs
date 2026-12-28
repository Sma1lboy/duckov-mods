using System;
using System.Collections.Generic;
using System.Linq;

namespace Contracts.Core
{
    // 纯规则，不引用 Unity 和游戏，可以不开游戏测试。

    /// <summary>英文地名分两种：「Forest Path」和「southeast of Forest Path」，前后接的词不一样。</summary>
    public static class En
    {
        private static bool Rel(string s) => s.Contains(" of ");
        public static string Near(string s) => Rel(s) ? s : "near " + s; public static string Exit(string s) => Rel(s) ? "the exit " + s : "the " + s + " exit";
        /// <summary>同名的出口有好几个时，前面加方向。</summary>
        public static string Side(string way, string exit) => exit.StartsWith("the ") ? "the " + way + " " + exit.Substring(4) : way + " " + exit;
    }

    /// <summary>取东西、从指定地方撤离、干掉带头的。</summary>
    public enum Kind { Fetch, Leave, Hunt }
    public enum State { None, Active, Holding, Ready, Paid, Lost }

    /// <summary>定死种子就每次一样的随机数，读档重来换不出别的结果。</summary>
    public sealed class Dice
    {
        private uint s; public Dice(uint seed) { s = seed * 2654435761u ^ 0x9E3779B9u; if (s == 0) s = 1; for (int i = 0; i < 4; i++) Next(); }
        public uint Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
        public float F => (Next() >> 8) / 16777216f;
        public float In(float a, float b) => a + (b - a) * F;
        public int To(int n) => n <= 0 ? 0 : (int)(F * n);
        public T Of<T>(IList<T> l) => l[To(l.Count)];
    }

    /// <summary>图上一个叫得出名字的地方。Far 是离玩家出生点多远。</summary>
    public sealed class Place { public string id, zh, en; public float x, y, z, r = 12, far; public bool exit; /* 出口由那张图自己管开关，指路时总算数 */ public bool always; public int worth; }
    /// <summary>能被悬赏的人。</summary>
    public sealed class Mark { public string id, zh, en, whereZh, whereEn; public int hp; public float far; }
    public struct Good { public int id, n; public Good(int id, int n) { this.id = id; this.n = n; } }

    public sealed class Job
    {
        public Kind kind; public int grade = 1; public Place at; public Mark who; public string thingZh, thingEn; /* 出发前就挂出来的单子要说清是哪张图 */ public string map; public int thing, boxes; /* 图上只有一个出口 */ public bool only; /* 出口改过道，走哪个都算 */ public bool any; public long pay; public List<Good> goods = new List<Good>();
        public string Key => kind + "/" + (at != null ? at.id : who != null ? who.id : "") + "/" + thing;
        public string Title(bool zh) => kind == Kind.Fetch ? zh ? $"取回{thingZh}" : $"Recover the {thingEn}" : kind == Kind.Leave ? only ? zh ? $"搜 {boxes} 个箱子再撤离" : $"Search {boxes} containers and leave" : zh ? $"从{at.zh}撤离" : $"Leave via {at.en}" : zh ? $"干掉{who.zh}" : $"Take out {who.en}";
        /// <summary>单子上的一句话，要具体到地方和做法。</summary>
        public string Brief(bool zh) => kind == Kind.Fetch ? zh ? $"在{at.zh}。拿到后你的位置会不时暴露，带着它活着出来。" : $"At {at.en}. Once you hold it, your position leaks now and then. Get out alive with it."
            : kind == Kind.Leave ? zh ? $"搜 {boxes} 个箱子，再从{at.zh}离开。{(only ? "" : "走别的出口不算。")}" : $"Search {boxes} containers, then leave through {at.en}.{(only ? "" : " Other exits do not count.")}"
            : zh ? $"最后出现在{who.whereZh}。干掉他，再活着撤离。" : $"Last seen {En.Near(who.whereEn)}. Take them out, then get out alive.";
    }

    public static class Board
    {
        /// <summary>目标物：借用的原版物品编号和单子上的叫法。原版价格都低，带不走的好处不大。</summary>
        public static readonly (int id, string zh, string en)[] Things = { (298, "加密硬盘", "encrypted drive"), (113, "加密电台", "encrypted radio"), (64, "被监听的对讲机", "bugged radio"), (112, "窃听麦克风", "hidden microphone") };
        /// <summary>物资：急救箱、大急救箱。只放消耗品，不放能倒手的贵重货。</summary>
        private static readonly Good[][] Goods = { new Good[0], new[] { new Good(16, 1) }, new[] { new Good(15, 1), new Good(16, 1) } };

        /// <summary>一局给三张：轻松的、一般的、难的，三种活尽量不重样。</summary>
        public static List<Job> Deal(uint seed, int level, IList<Place> places, IList<Place> exits, IList<Mark> marks)
        {
            var d = new Dice(seed); var list = new List<Job>(); float most = Math.Max(1, places.Select(p => p.far).DefaultIfEmpty(1).Max());
            if (exits.Count > 0) { var far = exits.OrderByDescending(e => e.far).Take(Math.Max(1, (exits.Count + 1) / 2)).ToList(); var e0 = d.Of(far); list.Add(new Job { kind = Kind.Leave, grade = e0.worth > 2 ? 2 : 1, at = e0, boxes = exits.Count > 1 ? 5 : 8, only = exits.Count == 1 }); }
            if (places.Count > 0)
            {
                var pool = places.OrderBy(p => p.far).ToList(); var mid = pool.Skip(pool.Count / 3).ToList(); var p1 = d.Of(mid); var t = d.Of(Things); list.Add(new Job { kind = Kind.Fetch, grade = p1.far > most * 0.75f || p1.worth > 1 ? 3 : 2, at = p1, thing = t.id, thingZh = t.zh, thingEn = t.en });
            }
            if (marks.Count > 0) { var w = d.Of(marks); list.Add(new Job { kind = Kind.Hunt, grade = w.hp >= 150 ? 3 : 2, who = w }); }
            else if (places.Count > 1) { var rest = places.Where(p => list.All(j => j.at != p)).ToList(); var p2 = d.Of(rest); var t = d.Of(Things.Where(x => list.All(j => j.thing != x.id)).ToList()); list.Add(new Job { kind = Kind.Fetch, grade = 2, at = p2, thing = t.id, thingZh = t.zh, thingEn = t.en }); }
            foreach (var j in list) { j.pay = Money(j.grade, level); j.goods.AddRange(Goods[j.grade - 1]); }
            return list.OrderBy(j => j.grade).ToList();
        }
        /// <summary>出发前在选图页挂出来的三张：零号区三张取货。这时还不知道你会从哪进图，所以难度只看地方本身。</summary>
        public static List<Job> Ahead(uint seed, int level, IList<Place> ground)
        {
            var d = new Dice(seed ^ 0x3C6EF372u); var l = new List<Job>(); var left = ground.ToList(); var things = Things.ToList(); const int n = 3;
            for (int i = 0; i < n && left.Count > 0; i++) { var p = d.Of(left); left.Remove(p); var t = d.Of(things); things.Remove(t); l.Add(new Job { kind = Kind.Fetch, grade = p.worth > 1 ? 3 : 2, at = p, thing = t.id, thingZh = t.zh, thingEn = t.en, map = "ground" }); }
            foreach (var j in l) { j.pay = Money(j.grade, level); j.goods.AddRange(Goods[j.grade - 1]); } return l;
        }
        /// <summary>给多少钱：看难度和等级，封顶。数字取整到五十，好看。</summary>
        public static long Money(int grade, int level) { double b = grade == 1 ? 350 : grade == 2 ? 850 : 1500; return (long)Math.Round(b * (1 + Math.Min(level, 40) / 40.0) / 50) * 50; }
    }

    /// <summary>一张单子从接下到结账。钱只在撤离那一刻给一次，其他任何路都给不了钱。</summary>
    public sealed class Run
    {
        public Job job; public State state = State.None; public int boxes; public bool killed, holding; public Action<State> changed;
        public bool Take(Job j) { if (state != State.None || j == null) return false; job = j; Go(State.Active); return true; }
        private void Go(State s) { if (state == s) return; state = s; changed?.Invoke(s); }
        private bool Open => state == State.Active || state == State.Holding || state == State.Ready;
        public void Hold(bool on) { if (!Open || job.kind != Kind.Fetch || holding == on) return; holding = on; Go(on ? State.Holding : State.Active); }
        public void Box() { if (!Open || job.kind != Kind.Leave) return; boxes++; if (boxes >= job.boxes) Go(State.Ready); }
        public void Kill() { if (!Open || job.kind != Kind.Hunt) return; killed = true; Go(State.Ready); }
        /// <summary>人撤出来了。exit 是走的哪个口。返回该不该给钱，只会有一次是真。</summary>
        public bool Out(string exit)
        {
            if (!Open) return false; bool ok = job.kind == Kind.Fetch ? holding : job.kind == Kind.Hunt ? killed : boxes >= job.boxes && (job.any || exit == job.at.id); Go(ok ? State.Paid : State.Lost); return ok;
        }
        public void Dead() { if (Open) Go(State.Lost); }
    }

    /// <summary>带着目标物时，隔一阵漏一次位置。漏出去的点故意偏一些，别人只知道大概。</summary>
    public sealed class Leak
    {
        public float every = 28, first = 12, next = -1; public int count;
        public void Start(float now) { if (next < 0) next = now + first; } public void Stop() => next = -1;
        public bool Tick(float now) { if (next < 0 || now < next) return false; next = now + every; count++; return true; }
        public static (float x, float z) Blur(Dice d) { double a = d.F * Math.PI * 2; float r = d.In(8, 15); return ((float)Math.Cos(a) * r, (float)Math.Sin(a) * r); }
    }

    /// <summary>一局里会发生什么，进图时就定好。每局至多一件大事，开头两分半不打扰。</summary>
    public sealed class Beat { public string kind; public float at, warn; public uint seed; }
    public static class Plan
    {
        /// <summary>strength：0 没有，1 少，2 平常，3 多。kinds 是这张图能办的事。</summary>
        public static List<Beat> Make(uint seed, int strength, IList<string> kinds)
        {
            var d = new Dice(seed ^ 0x5bd1e995u); var l = new List<Beat>(); if (strength <= 0 || kinds.Count == 0) return l; float one = strength == 1 ? 0.45f : strength == 2 ? 0.8f : 1f;
            if (d.F < one) { var k = d.Of(kinds); l.Add(new Beat { kind = k, at = d.In(150, 270), warn = 50, seed = d.Next() }); }
            return l;
        }
    }

    /// <summary>越晚越紧：没有倒计时赶人，只是第八分钟起不时有搜捕队进场，一次比一次多；强度就是最多来几次。</summary>
    public static class Pressure
    {
        public static float At(int wave, int strength) => 480 + wave * (strength >= 3 ? 150 : 210); public static int Size(int wave) => 2 + wave;
        /// <summary>现在该来第几队了；不该来是 -1。</summary>
        public static int Due(float now, int sent, int strength) => strength > 0 && sent < strength && now >= At(sent, strength) ? sent : -1;
    }

    /// <summary>一件值钱的东西：至少紫色，挑一件，价钱有上下限，跟着等级走。</summary>
    public static class Prize
    {
        public static (int lo, int hi) Range(int level) { double k = 1 + Math.Min(level, 40) / 40.0; return ((int)(2400 * k), (int)(3500 * k)); }
        public static Crate.Thing Pick(uint seed, int level, IList<Crate.Thing> all) { var (lo, hi) = Range(level); var fit = all.Where(t => t.pack == 1 && t.value >= lo && t.value <= hi).ToList(); if (fit.Count == 0) fit = all.Where(t => t.pack == 1 && t.value <= hi).OrderByDescending(t => t.value).Take(3).ToList(); return fit.Count == 0 ? null : new Dice(seed).Of(fit); }
    }

    /// <summary>空投箱里放什么：几份好东西加几份常用的。总价有上下限，抽歪了就重抽。</summary>
    public static class Crate
    {
        public sealed class Thing { public int id, value, pack = 1; public string tag; }
        public static (int lo, int hi) Range(int level) { double k = 1 + Math.Min(level, 40) / 40.0; return ((int)(6000 * k), (int)(10000 * k)); }
        /// <summary>紫色以上的单价。界面按卖价 1200 起算紫。</summary>
        public const int Purple = 2400;
        public static List<Good> Fill(uint seed, int level, IList<Thing> all)
        {
            var d = new Dice(seed); var (lo, hi) = Range(level); List<Good> best = null; double off = 1e9; var rich = all.Where(t => t.value * t.pack >= lo / 3 && t.value * t.pack <= hi * 0.7).ToList(); var top = rich.Where(t => t.value >= Purple).ToList(); if (top.Count == 0) top = all.OrderByDescending(t => t.value).Take(5).ToList(); var plain = all.Where(t => t.value * t.pack >= 150 && t.value * t.pack < lo / 5).ToList();
            for (int k = 0; k < 60; k++)
            {
                var l = new List<Good>(); double sum = 0; void Put(IList<Thing> from) { if (from.Count == 0) return; var t = d.Of(from); if (l.Any(g => g.id == t.id)) return; l.Add(new Good(t.id, t.pack)); sum += t.value * t.pack; }
                Put(top); Put(rich); int n = 3 + d.To(3); for (int i = 0; i < n; i++) Put(plain); double miss = sum < lo ? lo - sum : sum > hi ? sum - hi : 0; if (miss < off) { off = miss; best = l; } if (miss == 0) break;
            }
            return best ?? new List<Good>();
        }
    }
}
