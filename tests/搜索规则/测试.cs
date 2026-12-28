using System;
using System.Collections.Generic;
using System.Linq;
using DuckShared;

/// 搜索占用规则的单独测试，不开游戏：dotnet run -c Release --project mod/共用/测试
static class T
{
    static int bad; static void A(string n, bool ok, string d = "") { if (!ok) bad++; Console.WriteLine((ok ? "  通过  " : "  失败  ") + n + (d == "" ? "" : " | " + d)); }
    static SearchBoard New(int n, double len = 1, int people = 2) { var b = new SearchBoard(); b.Sync(Enumerable.Range(1, n).Select(i => (i, len, false)).ToList()); for (int p = 0; p < people; p++) b.Open(p); return b; }
    static bool Distinct(SearchBoard b) { var w = b.Snapshot().Where(e => e.Who >= 0).Select(e => e.Who).ToList(); return w.Distinct().Count() == w.Count && b.Snapshot().All(e => !(e.Done && e.Who >= 0)); }
    static int Of(SearchBoard b, int who) => b.TryClaimOf(who, out int id) ? id : 0;

    static int Main()
    {
        var b = New(5); b.Advance(10); A("开箱后各占一件", Of(b, 0) == 1 && Of(b, 1) == 2);
        A("进度由开始和时长算", Math.Abs(b.Progress(1, 10.25) - 0.25) < 1e-6 && b.Progress(3, 10.25) == 0);
        A("抢别人的失败且不变", !b.Claim(1, 1, 10.2) && Of(b, 1) == 2); A("改占另一件，旧的清零", b.Claim(1, 5, 10.4) && Of(b, 1) == 5 && b.Progress(2, 10.9) == 0 && Math.Abs(b.Progress(5, 10.9) - 0.5) < 1e-6);
        A("点自己正在搜的不重来", b.Claim(1, 5, 10.8) && Math.Abs(b.Progress(5, 10.9) - 0.5) < 1e-6); int v = b.Version; b.Advance(10.9); A("没变化时版本号不动", b.Version == v);
        var f = new List<int>(); b.Advance(11, f); A("搜完报出来，接着占下一件", f.SequenceEqual(new[] { 1 }) && Of(b, 0) == 2); b.Close(0); A("关箱放开并清零", b.Progress(2, 11.5) == 0 && !b.IsOpen(0)); b.Advance(11.4, f); A("别人接着搜那件", f.Contains(5) && Of(b, 1) == 2);
        A("没开箱的人不能占", !b.Claim(0, 3, 11.4)); b.Sync(new List<(int, double, bool)> { (1, 1, true), (3, 1, false), (4, 1, false) }); A("被拿走的件，占用跟着消失", Of(b, 1) == 0 && b.Count == 3); b.Advance(11.5); A("然后占别的", Of(b, 1) == 3);

        double Time(int people, int items) { var x = New(items, 1, people); double t = 0; x.Advance(0); while (!x.AllDone) { t += 0.01; x.Advance(t); } return t; }
        double one = Time(1, 12), two = Time(2, 12), four = Time(4, 12); A("两人用一半时间，四人用四分之一", Math.Abs(one / two - 2) < 0.02 && Math.Abs(one / four - 4) < 0.05, $"{one:0.00} {two:0.00} {four:0.00}");
        var s1 = New(9, 0.7, 2); var s2 = New(9, 0.7, 2); s1.Advance(0); s2.Advance(0); for (int i = 1; i <= 200; i++) s1.Advance(i * 0.01); s2.Advance(1); s2.Advance(2); A("帧率高低结果一样", s1.Snapshot().SequenceEqual(s2.Snapshot(), new Near()));

        var copy = new SearchBoard(); copy.Load(s1.Snapshot()); A("快照覆盖后读到的一样", copy.Snapshot().SequenceEqual(s1.Snapshot()) && copy.Progress(s1[6].Id, 2.1) == s1.Progress(s1[6].Id, 2.1));

        var r = new Random(7); int wrong = 0; for (int g = 0; g < 200; g++)
        {
            int next = 100; var world = new List<(int id, double len, bool done)>(); for (int i = 0; i < 10; i++) world.Add((next++, 0.2 + r.NextDouble(), false)); var x = new SearchBoard(); x.Sync(world); double t = 0; var done = new HashSet<int>();
            for (int k = 0; k < 300; k++)
            {
                t += r.NextDouble() * 0.08; int p = r.Next(4); switch (r.Next(7)) { case 0: x.Open(p); break; case 1: x.Close(p); break; case 2: x.Claim(p, world.Count > 0 ? world[r.Next(world.Count)].id : 1, t); break; case 3: if (world.Count > 0 && r.Next(4) == 0) world.RemoveAt(r.Next(world.Count)); x.Sync(world); break; case 4: if (r.Next(6) == 0) world.Add((next++, 0.3, r.Next(2) == 0)); x.Sync(world); break; case 5: x.Release(p); break; }
                f.Clear(); x.Advance(t, f); foreach (int id in f) if (!done.Add(id)) wrong++; for (int i = 0; i < world.Count; i++) if (done.Contains(world[i].id)) world[i] = (world[i].id, world[i].len, true);
                if (!Distinct(x) || x.Snapshot().Any(e => e.Who >= 0 && !x.IsOpen(e.Who))) wrong++; int idle = Enumerable.Range(0, 4).Count(q => x.IsOpen(q) && Of(x, q) == 0), left = x.Snapshot().Count(e => !e.Done && e.Who < 0); if (idle > 0 && left > 0) wrong++;
            }
        }
        A("随机 6 万步：不重占、不重报、有活时没人闲着", wrong == 0, wrong + ""); Console.WriteLine(bad == 0 ? "全部通过" : bad + " 项失败"); return bad;
    }
    class Near : IEqualityComparer<SearchBoard.Entry> { public bool Equals(SearchBoard.Entry a, SearchBoard.Entry b) => a.Id == b.Id && a.Done == b.Done && a.Who == b.Who && Math.Abs(a.Start - b.Start) < 1e-6; public int GetHashCode(SearchBoard.Entry e) => e.Id; }
}
