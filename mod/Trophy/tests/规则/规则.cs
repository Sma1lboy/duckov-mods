using System; using System.Collections.Generic; using System.IO; using System.Linq; using Trophy.Core;
class T
{
    static int bad; static void A(string n, bool ok) { Console.WriteLine((ok ? "  通过 " : "  没过 ") + n); if (!ok) bad++; }
    static int Main()
    {
        var b = new Book(); A("第一次结束算一局", b.End(3, false) && b.raids == 1 && b.outs == 1); A("同一局不算两遍", !b.End(3, false) && !b.End(3, true) && b.raids == 1); A("阵亡只加出击", b.End(4, true) && b.raids == 2 && b.outs == 1);
        var z = new Book(); A("编号为 0 的一局也算", z.End(0, false) && z.raids == 1 && !z.End(0, false));
        A("第一次带出来会摆上", b.Put(7, "d1", "A", 900)); A("再带一次不改日期和价钱", !b.Put(7, "d2", "B", 5) && b.shelf.Count == 1 && b.shelf[0].when == "d1" && b.shelf[0].value == 900);
        A("带进去又带出来的不算", !Book.Gained(new Dictionary<int, int> { [1] = 2 }, new Dictionary<int, int> { [1] = 2 }).Any()); A("多出来的才算", Book.Gained(new Dictionary<int, int> { [1] = 1 }, new Dictionary<int, int> { [1] = 2, [5] = 1 }).OrderBy(x => x).SequenceEqual(new[] { 1, 5 }));
        A("最远只往上改", b.Far(30, 1, "x") && !b.Far(20, 2, "y") && !b.Far(float.NaN, 2, "y") && b.farGun == 1); b.Shoot(5); b.Shoot(9); b.Shoot(9); A("打得最多的枪", b.Gun == 9 && new Book().Gun == 0);
        var lines = new List<Line> { new Line { net = 100, map = "A", when = "1", finds = "11:500,12:3,坏的,13:" }, new Line { dead = true, net = 9999, finds = "14:1" }, null, new Line { net = 50.6f, map = "B" } };
        var p = new Book(); p.Read(lines, true, t => t != 12); A("以前的局补进来", p.raids == 3 && p.outs == 2 && p.best == 100 && p.bestMap == "A"); A("以前的稀有东西补进来，普通的不摆", p.shelf.Count == 1 && p.shelf[0].type == 11 && p.shelf[0].value == 500);
        lines.Add(new Line { net = 800, map = "C", finds = "15:9" }); p.Read(lines, false, t => true); A("之后只取净赚，不重复数局", p.raids == 3 && p.best == 800 && p.shelf.Count == 1 && p.seen == 5); lines.Clear(); p.Read(lines, false, t => true); A("战绩簿被清空也不出错", p.seen == 0 && p.best == 800);
        var q = new Book(); for (int i = 1; i <= 6; i++) q.Put(i, "", "", i * 10); A("最值钱的进罩子，其余按价钱", q.Order(17, out var top).Select(x => x.type).SequenceEqual(new[] { 5, 4, 3, 2, 1 }) && top.type == 6); q.Pin(2); q.Pin(1); A("自己挑的排最前", q.Order(17, out _).Select(x => x.type).SequenceEqual(new[] { 2, 1, 5, 4, 3 })); q.Pin(3); q.Pin(4); A("最多三件，最早的让位", q.pins.SequenceEqual(new[] { 1, 3, 4 })); q.Pin(3); q.Pin(99); A("再按一次放回去，没有的挑不了", q.pins.SequenceEqual(new[] { 1, 4 })); q.Pin(6); A("罩子里那件不会摆两遍", q.Order(17, out _).Count == 5 && new Book().Order(3, out var none).Count == 0 && none == null);
        var dir = Path.Combine(Path.GetTempPath(), "trophy_" + Guid.NewGuid().ToString("N")); var s = new Shelf(Path.Combine(dir, "slot_1.json")); var n = s.Load(out bool fresh); A("没有文件是新的", fresh); n.Put(3, "d", "m", 1); s.Save(n); n.Put(4, "d", "m", 1); s.Save(n); A("存了能读回来", s.Load(out fresh).shelf.Count == 2 && !fresh);
        File.WriteAllText(Path.Combine(dir, "slot_1.json"), "{坏"); A("主文件坏了读备份", s.Load(out _).shelf.Count == 1); File.WriteAllText(Path.Combine(dir, "slot_1.json.bak"), ""); bool threw = false; try { s.Load(out _); } catch (InvalidDataException) { threw = true; } A("都坏了就报错，不当成空的", threw); s.Forget(); A("删档一起清掉", Directory.GetFiles(dir).Length == 0); Directory.Delete(dir);
        var w = Wall.Plan(new[] { (238, 7), (788, 7), (787, 3), (654, 3) }, 2.15f, 0.5f, 0.6f, out float half); A("配色数一样的排一块", w.Count == 2 && w[0].Guns.SequenceEqual(new[] { 238, 788 }) && w[1].Guns.SequenceEqual(new[] { 787, 654 }) && w[0].Tones == 7 && w[1].Tones == 3); A("板不重叠，正好铺满", Math.Abs(w[0].Mid + w[0].Wide / 2 + 0.6f - (w[1].Mid - w[1].Wide / 2)) < 0.001f && Math.Abs(w[0].Mid - w[0].Wide / 2 + half) < 0.001f && Math.Abs(w[1].Mid + w[1].Wide / 2 - half) < 0.001f);
        A("多了平均分", Wall.Plan(Enumerable.Range(1, 4).Select(g => (g, 7)), 2, 0, 1, out _).Select(p => p.Guns.Length).SequenceEqual(new[] { 2, 2 }) && Wall.Plan(Enumerable.Range(1, 7).Select(g => (g, 7)), 2, 0, 1, out _).All(p => p.Guns.Length <= 3)); A("没枪、没配色不出错", Wall.Plan(new (int, int)[0], 2, 0, 1, out float zero).Count == 0 && zero == 0 && Wall.Plan(new[] { (1, 0) }, 2, 0, 1, out _).Count == 0);
        Console.WriteLine(bad == 0 ? "全部通过" : bad + " 项没过"); return bad;
    }
}
