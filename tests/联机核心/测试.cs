using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NetCoop.Core;

/// <summary>核心层测试，不需要游戏：dotnet run --project mod/NetCoop/测试/核心</summary>
internal static class Program
{
    private static int pass, fail; private static readonly object gate = new object();
    private static void A(string name, bool ok, string more = "") { lock (gate) { if (ok) pass++; else fail++; } Console.WriteLine((ok ? "  PASS " : "  FAIL ") + name + (more == "" ? "" : " | " + more)); }
    private static bool Bad(Action a) { try { a(); return false; } catch (BadPacket) { return true; } }

    private static int Main()
    {
        Wire(); Items(); Fuzz(); Handshake(); Journal(); Ops(); Speed(); Sessions(); System.Threading.Tasks.Parallel.Invoke(Motion, () => SlowFrames(0), () => SlowFrames(0.3), () => Udp(0, 0, 0), () => Udp(40, 10, 0.02f), () => Udp(100, 60, 0.10f), Leaving, LanRooms, () => Quick(16), () => Quick(66));   // 大多在等时间，同时跑互不影响
        const int all = 78; if (pass + fail != all) { fail++; Console.WriteLine($"  FAIL 只跑了 {pass + fail - 1} 条，应有 {all} 条"); }
        Console.WriteLine($"通过 {pass}，失败 {fail}"); return fail;
    }

    private static void Wire()
    {
        var w = new Writer().U8(200).U16(65535).U32(4000000000).I32(-5).U64(ulong.MaxValue - 3).F32(1.5f).Var(300).Var(uint.MaxValue).Str("鸭🦆").Pos(-123.456f, 7.89f, 8000.01f).Yaw(359.9f).Yaw(-90).Part(0.001f); var r = new Reader(w.Buf, 0, w.Len);
        A("整数往返", r.U8() == 200 && r.U16() == 65535 && r.U32() == 4000000000 && r.I32() == -5 && r.U64() == ulong.MaxValue - 3 && r.F32() == 1.5f && r.Var() == 300 && r.Var() == uint.MaxValue && r.Str(20) == "鸭🦆");
        r.Pos(out var x, out var y, out var z); A("坐标精度", Math.Abs(x + 123.456f) < 0.006f && Math.Abs(y - 7.89f) < 0.011f && Math.Abs(z - 8000.01f) < 0.006f, $"{x} {y} {z}"); A("角度", Math.Abs(r.Yaw() - 359.9f) < 0.01f && Math.Abs(r.Yaw() - 270) < 0.01f); A("残血不显示为零", r.Part() > 0); r.End();
        A("越界", Bad(() => new Reader(new byte[3]).U32())); A("NaN", Bad(() => new Reader(new Writer().F32(float.NaN).ToArray()).F32())); A("假长度", Bad(() => new Reader(new Writer().Var(100000).ToArray()).Bytes(200000))); A("坏编码", Bad(() => new Reader(new byte[] { 2, 0xC3, 0x28 }).Str(10))); A("布尔值", Bad(() => new Reader(new byte[] { 7 }).Bool()));
    }

    private static ItemNode Tree(Random d, int depth = 0)
    {
        var n = new ItemNode { Type = d.Next(1, 2000), Uid = (uint)d.Next(), Seen = d.Next(2) == 0 }; n.Vars.Add(new Value { Key = "Count", Type = Value.Int, I = d.Next(1, 60) }); n.Vars.Add(new Value { Key = "Durability", Type = Value.Float, F = (float)d.NextDouble() * 100 }); n.Vars.Add(new Value { Key = "文字", Type = Value.Text, S = "你好" }); n.Vars.Add(new Value { Key = "b", Type = Value.Bool, I = 1 }); n.Vars.Add(new Value { Key = "GridRot", Type = Value.Int, I = d.Next(2) }); n.Vars.Add(new Value { Key = "raw", Type = Value.Raw, B = new byte[] { 1, 0, 255 } });
        if (depth < 4) { for (int i = 0; i < 2; i++) n.Slots.Add(new KeyValuePair<string, ItemNode>("S" + i, Tree(d, depth + 1))); for (int i = 0; i < 3; i++) n.Bag.Add(new KeyValuePair<int, ItemNode>(i * 5, Tree(d, depth + 1))); } return n;
    }
    private static byte[] Pack(ItemNode n) { var w = new Writer(); ItemWire.Write(w, n); return w.ToArray(); }
    private static void Items()
    {
        var t = Tree(new Random(1)); var b = Pack(t); var back = ItemWire.Read(new Reader(b), _ => true); A("物品往返", Pack(back).SequenceEqual(b) && back.Size == t.Size, t.Size + " 件 " + b.Length + " 字节"); A("不认识的编号", Bad(() => ItemWire.Read(new Reader(b), i => i != t.Slots[0].Value.Type)));
        var deep = new ItemNode { Type = 1 }; for (int i = 0; i < 8; i++) { var o = new ItemNode { Type = 1 }; o.Slots.Add(new KeyValuePair<string, ItemNode>("a", deep)); deep = o; } A("刚好最深", ItemWire.Read(new Reader(Pack(deep)), null) != null);
        var w = new Writer(); for (int i = 0; i < 40; i++) w.Var(1).Var(0).Bool(false).Var(0).Var(1).Str("a"); A("超深嵌套", Bad(() => ItemWire.Read(new Reader(w.ToArray()), null)));
        var flood = new Writer().Var(1).Var(0).Bool(false).Var(0).Var(0).Var(1024); for (int i = 0; i < 1024; i++) flood.Var((uint)i).Var(1).Var(0).Bool(false).Var(0).Var(0).Var(0); A("一层放满可以", ItemWire.Read(new Reader(flood.ToArray()), null).Size == 1025);
    }

    /// <summary>乱改和乱造的包只能得到 BadPacket，不能抛别的异常，也不能卡住。</summary>
    private static void Fuzz()
    {
        var d = new Random(7); var good = Pack(Tree(d)); int bad = 0, ok = 0; string other = null; var h = new Writer(); Me("a", 1).Write(h); var hello = h.ToArray();
        for (int i = 0; i < 60000; i++)
        {
            byte[] b; if (i % 3 == 0) { b = new byte[d.Next(0, 200)]; d.NextBytes(b); } else { b = (byte[])(i % 3 == 1 ? good : hello).Clone(); for (int k = d.Next(1, 6); k > 0; k--) b[d.Next(b.Length)] = (byte)d.Next(256); if (d.Next(4) == 0) Array.Resize(ref b, d.Next(b.Length)); }
            try { if (i % 3 == 2) { if (b.Length > 0) Hello.Read(new Reader(b, 1, b.Length - 1)); } else ItemWire.Read(new Reader(b), _ => true); ok++; } catch (BadPacket) { bad++; } catch (Exception e) { other = e.ToString(); break; }
        }
        A("六万个坏包", other == null, other ?? $"拒绝 {bad}，仍合法 {ok}");
    }

    private static Hello Me(string name, ulong hash) { var h = new Hello { Protocol = Proto.Version, Game = "1.0", Name = name }; h.Mods.Add(new ModEntry { Name = "Combat", Title = "战斗", Hash = hash }); h.Mods.Add(new ModEntry { Name = "Maps", Title = "地图", Hash = 5 }); return h; }
    private static void Handshake()
    {
        var w = new Writer(); Me("<b>坏\n名字</b>", 9).Write(w); var g = Hello.Read(new Reader(w.Buf, 1, w.Len - 1)); A("名字净化", g.Name == "b坏名字/b", g.Name); A("一致放行", Proto.Check(Me("a", 1), Me("b", 1)) == null);
        var x = Me("a", 2); x.Mods.RemoveAt(1); x.Mods.Add(new ModEntry { Name = "X", Title = "多的", Hash = 1 }); var c = Proto.Check(x, Me("b", 1)); A("模组不同说清楚", c?.why == Refusal.Mods && string.Join(",", c.Value.detail) == "~战斗,=战斗,-地图,+多的", string.Join(",", c.Value.detail));
        var v = Me("a", 1); v.Game = "1.1"; A("游戏版本", Proto.Check(v, Me("b", 1))?.why == Refusal.Game); A("协议版本先看", Hello.Read(new Reader(new Writer().U16(999).Str("乱七八糟").ToArray())).Protocol == 999);
    }
    private static void Journal()
    {
        A("没有日志", JournalRule.Decide(false, 0, 0, 5, 0, false) == JournalRule.Do.Nothing); A("崩溃后补回", JournalRule.Decide(true, 7, 100, 100, 3, true) == JournalRule.Do.Restore); A("已结算不再补", JournalRule.Decide(true, 7, 100, 100, 7, true) == JournalRule.Do.Archive); A("单人玩过不倒回", JournalRule.Decide(true, 7, 100, 101, 3, true) == JournalRule.Do.Archive); A("空日志不动存档", JournalRule.Decide(true, 7, 100, 100, 3, false) == JournalRule.Do.Archive);
    }
    private static void Ops()
    {
        var l = new OpLedger(); int did = 0; void Do(uint op) { if (l.Begin(op, out _)) { did++; l.Finish(op, new[] { (byte)op }); } } Do(1); Do(2); Do(2); Do(1); Do(3); A("重复操作只做一次", did == 3); A("重连补答复", l.After(1).Select(b => (int)b[0]).SequenceEqual(new[] { 2, 3 })); A("零号无效", Bad(() => l.Begin(0, out _)));
        for (uint i = 4; i < 200; i++) Do(i); A("很旧的操作也不重做", !l.Begin(5, out var r) && r == null);
    }
    private static void Speed()
    {
        var s = new SpeedCheck(16, 4); double t = 0; bool ok = true; for (int i = 0; i < 100; i++) { t += 0.05; ok &= s.Accept(new Snap { X = i * 0.6f }, t); } A("正常奔跑", ok); for (int i = 0; i < 6; i++) ok &= s.Accept(new Snap { X = 59.4f + i * 0.5f }, t); A("挤在一起的包", ok); A("瞬移被拒", !s.Accept(new Snap { X = 200 }, t + 0.05)); s.Allow(); A("允许后可瞬移", s.Accept(new Snap { X = 200 }, t + 0.1));
        var q = new Rate(10, 5); int n = 0; for (int i = 0; i < 1000; i++) if (q.Take(i * 0.001)) n++; A("限流", n >= 14 && n <= 16, n.ToString());
    }

    private static void Udp(float delay, float jitter, float loss)
    {
        string tag = $"[{delay * 2}ms 往返，抖动 {jitter}，丢包 {loss:P0}] "; using var h = UdpTransport.Host(0); using var c = UdpTransport.Join(h.Port); h.Rough = new Rough { DelayMs = delay, JitterMs = jitter, Loss = loss }; c.Rough = new Rough { DelayMs = delay, JitterMs = jitter, Loss = loss };
        int peer = 0; var got = new List<byte[]>(); int loose = 0; var dup = new HashSet<int>(); bool twice = false; h.Connected += p => peer = p; bool up = false; c.Connected += _ => up = true; h.Received += (p, b) => { if (b[0] == 1) got.Add(b); else { loose++; twice |= !dup.Add(BitConverter.ToInt32(b, 1)); } };
        var sw = System.Diagnostics.Stopwatch.StartNew(); while (!(up && peer != 0) && sw.ElapsedMilliseconds < 4000) { h.Poll(); c.Poll(); Thread.Sleep(1); } A(tag + "连接", up && peer != 0, sw.ElapsedMilliseconds + " ms");
        var d = new Random(3); var sent = new List<byte[]>(); for (int i = 0; i < 200; i++) { var b = new byte[i == 50 ? 200000 : d.Next(1, 3000)]; d.NextBytes(b); b[0] = 1; sent.Add(b); c.Send(0, b, b.Length, true); }
        for (int i = 0; i < 300; i++) { var b = new byte[40]; b[0] = 2; BitConverter.GetBytes(i).CopyTo(b, 1); c.Send(0, b, 40, false); if (i % 3 == 0) { h.Poll(); c.Poll(); Thread.Sleep(3); } }
        sw.Restart(); while (got.Count < 200 && sw.ElapsedMilliseconds < 30000) { h.Poll(); c.Poll(); Thread.Sleep(1); } bool same = got.Count == 200; for (int i = 0; same && i < 200; i++) same = got[i].SequenceEqual(sent[i]); A(tag + "可靠消息完整有序", same, $"{got.Count}/200，{sw.ElapsedMilliseconds} ms"); A(tag + "不可靠不重复", !twice && loose > 300 * (1 - loss) * 0.8, loose + "/300");
        sw.Restart(); for (int i = 0; i < 600; i++) { if (i % 6 == 0) { c.Send(0, new byte[40], 40, false); h.Send(peer, new byte[40], 40, false); } h.Poll(); c.Poll(); Thread.Sleep(1); } var s = c.Stats(0); float want = delay * 2 + jitter, tick = sw.ElapsedMilliseconds / 600f;
        // 来回要等四次轮询
        A(tag + "往返时间估计", s.RttMs > want * 0.8f - 1 && s.RttMs < want + 4 * tick + jitter * 0.5f + 5, $"{s.RttMs:0} ms，应在 {want:0} 到 {want + 4 * tick:0} 之间，测得丢包 {s.Loss:P1}"); A(tag + "丢包统计", Math.Abs(s.Loss - loss) < 0.05, $"{s.Loss:P1}，重发 {s.Resent}");
    }
    /// <summary>单程 40 ms、抖动 10、丢包 2% 下，一问一答要多久。frame 是每帧毫秒数，消息只在帧头收发。</summary>
    private static void Quick(int frame)
    {
        var r = new Rough { DelayMs = 40, JitterMs = 10, Loss = 0.02f }; using var h = UdpTransport.Host(0, 11); using var c = UdpTransport.Join(h.Port, 12); h.Rough = c.Rough = r; bool up = false; c.Connected += _ => up = true; h.Received += (p, b) => { if (b[0] == 1) h.Send(p, b, b.Length, true); }; var sent = new Dictionary<int, double>(); var took = new List<double>(); var sw = System.Diagnostics.Stopwatch.StartNew(); c.Received += (p, b) => { if (b[0] == 1) took.Add(sw.Elapsed.TotalMilliseconds - sent[BitConverter.ToInt32(b, 1)]); };
        int n = 0, turns = 0; double next = 0; while (sw.ElapsedMilliseconds < 10000) { turns++; c.Poll(); h.Poll(); if (up) { c.Send(0, new byte[] { 2, 0, 0 }, 3, false); h.Send(1, new byte[] { 2, 0, 0 }, 3, false); } if (up && sw.Elapsed.TotalMilliseconds > next && sw.ElapsedMilliseconds < 8500 && n < 80) { next = sw.Elapsed.TotalMilliseconds + 100; var b = new byte[60]; b[0] = 1; BitConverter.GetBytes(n).CopyTo(b, 1); sent[n++] = sw.Elapsed.TotalMilliseconds; c.Send(0, b, 60, true); } Thread.Sleep(frame); }
        double tick = sw.ElapsedMilliseconds / (double)turns;   // Windows 的 Sleep 比要求的长，按实际算
        took.Sort(); A($"可靠消息一问一答 [每帧 {tick:0} ms]", took.Count == n && took[took.Count / 2] < 100 + tick * 3 && took[took.Count - 1] < 1500, $"{took.Count}/{n}，中位 {took[took.Count / 2]:0} ms，90% 在 {took[(int)(took.Count * 0.9)]:0} ms 内，最慢 {took[took.Count - 1]:0} ms");
    }
    /// <summary>假的 Steam：按人投递，可靠消息有序，有延迟，可以断网。</summary>
    private sealed class FakeNet
    {
        public double Now; public readonly HashSet<ulong> Members = new HashSet<ulong>(); public bool Cut; public readonly Dictionary<ulong, Queue<(double at, ulong from, byte[] d)>> Box = new Dictionary<ulong, Queue<(double, ulong, byte[])>>();
        public sealed class Pipe : IPipe
        {
            private readonly FakeNet net; private readonly ulong me; public int Forgot; public bool Broken; public event Action<ulong, string> Lost; public Pipe(FakeNet n, ulong m) { net = n; me = m; if (!n.Box.ContainsKey(m)) n.Box[m] = new Queue<(double, ulong, byte[])>(); }
            public bool Send(ulong to, byte[] d, int len, bool reliable) { if (Broken) return false; if (net.Cut && !reliable) return true; if (net.Box.TryGetValue(to, out var q)) q.Enqueue((net.Now + 0.05, me, d.Take(len).ToArray())); return true; }
            public bool Next(out ulong from, out byte[] d) { from = 0; d = null; var q = net.Box[me]; if (net.Cut || q.Count == 0 || q.Peek().at > net.Now) return false; var m = q.Dequeue(); from = m.from; d = m.d; return true; }
            public bool Allowed(ulong u) => net.Members.Contains(u); public void Forget(ulong u) => Forgot++; public LinkStats Stats(ulong u) => default; public void Dispose() { } public void Leave(ulong u) => Lost?.Invoke(u, "离开了房间");
        }
    }
    /// <summary>Steam 用的连接逻辑，不需要 Steam。</summary>
    private static void Sessions()
    {
        var net = new FakeNet(); net.Members.Add(1); net.Members.Add(2); var hp = new FakeNet.Pipe(net, 1); var h = new SessionTransport(hp, true, 1, 77, () => net.Now); var log = new List<string>(); h.Connected += p => log.Add("+" + p); h.Disconnected += (p, w) => log.Add("-" + p + w); h.Received += (p, d) => log.Add(p + ":" + d[0]);
        var all = new List<ITransport> { h }; void Run(double sec) { for (double e = net.Now + sec; net.Now < e; net.Now += 0.02) foreach (var t in all.ToList()) t.Poll(); } SessionTransport Guest(ulong user, ulong token, List<string> say) { var t = new SessionTransport(new FakeNet.Pipe(net, user), false, 1, token, () => net.Now); t.Connected += p => say.Add("+"); t.Disconnected += (p, w) => say.Add("-" + w); t.Received += (p, d) => say.Add(":" + d[0]); all.Add(t); return t; }
        string All(List<string> l) => string.Join(" ", l); var a = new List<string>(); var g = Guest(2, 100, a); g.Send(0, new byte[] { 9 }, 1, true); Run(0.5); A("报到后连上", All(a) == "+" && All(log) == "+1", All(a) + " / " + All(log)); g.Send(0, new byte[] { 5 }, 1, true); h.Send(1, new byte[] { 6 }, 1, false); Run(0.2); A("双向收发，连上之前的不发", All(a) == "+ :6" && All(log) == "+1 1:5", All(a) + " / " + All(log)); A("房主认得出是谁", h.Identity(1) == 2);
        // 客机闪断后马上重连，房主还没发现。旧连接残留的包在前，新连接的报到在后
        log.Clear(); g.Send(0, new byte[] { 7 }, 1, true); all.Remove(g); var b = new List<string>(); var g2 = Guest(2, 200, b); Run(0.5); A("马上重连：先断旧的，再连新的", All(log) == "1:7 -1对方重新连接 +2" && All(b) == "+", All(log) + " / " + All(b)); log.Clear(); g2.Send(0, new byte[] { 8 }, 1, true); h.Send(2, new byte[] { 3 }, 1, true); Run(0.2); A("重连后照常收发", All(log) == "2:8" && All(b) == "+ :3", All(log) + " / " + All(b));
        h.Close(2, "模组不一致"); Run(0.2); A("踢人的原因送得到", All(b) == "+ :3 -模组不一致" && hp.Forgot == 0, All(b)); log.Clear(); g2.Send(0, new byte[] { 1 }, 1, true); Run(0.2); A("踢掉后不会自己回来", log.Count == 0, All(log)); all.Remove(g2);
        var c = new List<string>(); var stranger = Guest(3, 300, c); Run(16); A("不是房间成员连不上", log.Count == 0 && All(c) == "-连不上房主", All(c)); all.Remove(stranger);
        log.Clear(); var d2 = new List<string>(); var g4 = Guest(2, 400, d2); Run(0.5); net.Cut = true; Run(20); bool held = !log.Any(x => x[0] == '-'); Run(12); A("断网 30 秒才算掉线，两边都发现", held && log.Any(x => x.Contains("连接超时")) && All(d2) == "+ -连接超时", All(log) + " / " + All(d2)); net.Cut = false; all.Remove(g4); foreach (var q in net.Box.Values) q.Clear();
        log.Clear(); var e5 = new List<string>(); var g5 = Guest(2, 500, e5); Run(0.5); hp.Leave(2); bool later = log.Count == 1; Run(0.1); A("离开 Steam 房间就断开，等轮询时处理", later && log.Count == 2 && log[1].EndsWith("离开了房间"), All(log)); all.Remove(g5);
        log.Clear(); var g6 = Guest(2, 600, new List<string>()); Run(0.5); hp.Broken = true; int id = int.Parse(log.Last().Substring(1)); h.Send(id, new byte[] { 1 }, 1, false); bool loose = log.Count == 1; h.Send(id, new byte[] { 1 }, 1, true); A("可靠消息发不出去就断开", loose && log.Count == 2 && log[1].Contains("发送失败"), All(log));
    }

    /// <summary>找房间，只在回环地址上跑。</summary>
    private static void LanRooms()
    {
        bool P(string s) => Lan.Private(System.Net.IPAddress.Parse(s)); A("内网地址", P("10.1.2.3") && P("172.16.0.1") && P("172.31.9.9") && P("192.168.1.5") && P("169.254.3.3") && P("127.0.0.1")); A("外网地址不收", !P("8.8.8.8") && !P("172.32.0.1") && !P("172.15.0.1") && !P("192.169.1.1") && !P("100.64.0.1") && !P("0.0.0.0") && !P("::1"));
        A("手填地址", Lan.Parse(" 192.168.1.5 ", out var a) && a.Port == 0 && Lan.Parse("10.0.0.2：27616", out var b) && b.Port == 27616 && !Lan.Parse("8.8.8.8", out _) && !Lan.Parse("192.168.1", out _) && !Lan.Parse("1", out _) && !Lan.Parse("192.168.1.5:0", out _) && !Lan.Parse("", out _) && !Lan.Parse(null, out _));
        var cards = Lan.Cards(); A("查得到本机网卡", cards.All(c => Lan.Private(c.me)), cards.Count + " 块");   // 不打印地址
        Lan.Bind = System.Net.IPAddress.Loopback; RoomInfo Info(string n, ulong id) => new RoomInfo { Protocol = Proto.Version, Id = id, Players = 1, Max = 4, Name = n }; using var h1 = Lan.Host(() => Info("甲<b>\n", 1)); using var h2 = Lan.Host(() => Info("乙", 2)); using var f = new LanFinder(); var sw = System.Diagnostics.Stopwatch.StartNew(); void Spin(int ms, Func<bool> until) { var s = System.Diagnostics.Stopwatch.StartNew(); while (s.ElapsedMilliseconds < ms && !until()) { h1.Poll(); h2.Poll(); f.Poll(); Thread.Sleep(5); } }
        IEnumerable<RoomInfo> Ours() => f.Rooms.Where(r => r.Id < 3); /* 本机可能正开着别的房间 */ Spin(3000, () => Ours().Count() == 2); var rooms = Ours().ToList(); A("一台电脑开两个房间也都找得到", rooms.Count == 2 && h1.Port != h2.Port, string.Join(" ", rooms.Select(r => r.Name)) + "，" + sw.ElapsedMilliseconds + " ms"); A("房间名去掉标签和换行", rooms.Any(r => r.Name == "甲b"));
        int peer = 0; string who = null; h1.Connected += p => { peer = p; who = h1.Where(p); }; using (var c = Lan.Join(rooms.First(r => r.Id == 1).At)) { for (int i = 0; i < 300 && peer == 0; i++) { c.Poll(); h1.Poll(); Thread.Sleep(2); } A("按列表里的地址连得上", peer != 0 && who == "127.0.0.1" && c.HostAt != null, who); }
        // 乱发询问：回得再多也有上限，不能拿房主去轰炸别人
        using (var s = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0))) { var w = new Writer().U32(0x4E434F31).U8(5).U64(9); for (int i = 0; i < 500; i++) { s.Send(w.Buf, w.Len, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, h2.Port)); if (i % 20 == 0) h2.Poll(); } h2.Poll(); Thread.Sleep(50); int back = 0; while (s.Available > 0) { System.Net.IPEndPoint e = null; s.Receive(ref e); back++; } A("询问太多就不回", back > 10 && back < 150, back + "/500"); }
        h1.Dispose(); h2.Dispose(); sw.Restart(); while (Ours().Any() && sw.ElapsedMilliseconds < 6000) { f.Poll(); Thread.Sleep(10); } A("房主走了就从列表消失", !Ours().Any(), sw.ElapsedMilliseconds + " ms");
    }
    private static void Leaving()
    {
        using var h = UdpTransport.Host(0); var c = UdpTransport.Join(h.Port); int peer = 0; string why = null, bye = null; h.Connected += p => peer = p; h.Disconnected += (p, x) => why = x; c.Disconnected += (p, x) => bye = x; for (int i = 0; i < 300 && peer == 0; i++) { h.Poll(); c.Poll(); Thread.Sleep(1); }
        for (int i = 0; i < 30; i++) { h.Poll(); c.Poll(); Thread.Sleep(1); } h.Close(peer, "模组不一致"); for (int i = 0; i < 50 && bye == null; i++) { c.Poll(); Thread.Sleep(1); } A("踢人带原因", bye == "模组不一致" && why == "模组不一致", bye ?? "没收到"); c.Dispose();
        using var n = UdpTransport.Join(1); string no = null; n.Disconnected += (p, x) => no = x; var sw = System.Diagnostics.Stopwatch.StartNew(); while (no == null && sw.ElapsedMilliseconds < 13000) { n.Poll(); Thread.Sleep(20); } A("连不上会说", no != null, no + " " + sw.ElapsedMilliseconds + " ms");
    }

    /// <summary>
    /// 两边帧都很慢而且忽长忽短。标准答案是显示位置和那一刻真实位置的差；
    /// 旧量法只看这一帧最后的速度，长帧里拐弯会误报；新量法要和前后两帧的速度都相反才算。
    /// pull 不为 0 时故意往回拉，新量法必须抓得到。
    /// </summary>
    private static void SlowFrames(double pull)
    {
        var d = new Random(9); var line = new Timeline(); var clock = new RemoteClock(); var wire = new List<(double at, Snap p)>(); var truth = new List<Snap>(); var err = new List<double>(); double x = 0, z = 0, ang = 0, nextOut = 0, nextIn = 2, lastIn = 2; int frames = 0, old = 0, now = 0, pulled = 0, caught = 0; double lx = 0, lz = 0, pvx = 0, pvz = 0; bool shown = false; const int Hz = 500; double Frame() => d.NextDouble() < 0.1 ? 0.12 + d.NextDouble() * 0.08 : 0.04 + d.NextDouble() * 0.05;
        for (int n = 0; n < 240 * Hz; n++)
        {
            double t = n / (double)Hz; if (n % (Hz * 2) == 0) ang += Math.PI * (0.6 + d.NextDouble() * 0.3); ang += 1.6 / Hz; double sp = n % (Hz * 2) < Hz * 0.15 ? 0.8 : 6; /* 撞墙顿一下再折返 */ x += Math.Cos(ang) * sp / Hz; z += Math.Sin(ang) * sp / Hz; truth.Add(new Snap { T = t, X = (float)x, Z = (float)z });
            if (t >= nextOut) { nextOut = t + Math.Max(0.05, Frame()); if (d.NextDouble() >= 0.02) wire.Add((t + 0.04 + d.NextDouble() * 0.01, truth[n])); }
            if (t < nextIn) continue; double dt = t - lastIn; lastIn = t; nextIn = t + Frame(); foreach (var m in wire.Where(m => m.at <= t).OrderBy(m => m.at).ToList()) { wire.Remove(m); clock.Heard(m.p.T, t, 0.05); line.Push(m.p); }
            if (!clock.Ready || !line.Sample(clock.ShowAt(t), (float)dt, out var p, out var vx, out var vz)) continue; double px = p.X, pz = p.Z; bool hit = pull > 0 && shown && frames % 50 == 49; if (hit) { double v = Math.Sqrt(pvx * pvx + pvz * pvz) + 1e-6; px = lx - pvx / v * pull; pz = lz - pvz / v * pull; pulled++; }
            int c = Math.Min(truth.Count - 1, (int)(clock.ShowAt(t) * Hz)); if (!hit) err.Add(Math.Sqrt(Math.Pow(truth[c].X - px, 2) + Math.Pow(truth[c].Z - pz, 2)));
            if (shown) { frames++; double sx = px - lx, sz = pz - lz, a = sx * vx + sz * vz, b = sx * pvx + sz * pvz; if (a < -0.01) old++; if (a < -0.01 && b < -0.01) { now++; if (hit) caught++; } } lx = px; lz = pz; pvx = vx; pvz = vz; shown = true;
        }
        err.Sort(); double p99 = err[(int)(err.Count * 0.99)]; string note = $"离应在位置平均 {err.Average() * 100:0.0} 厘米，99% 在 {p99 * 100:0} 厘米内，最远 {err[err.Count - 1] * 100:0} 厘米；{frames} 帧里旧量法报 {old}，新量法报 {now}"; if (pull == 0) A("慢帧不倒退 [每帧 40 到 200 ms]", p99 < 0.35 && now < frames / 200, note); else A("故意回拉抓得到", caught >= pulled * 0.8, $"拉了 {pulled} 次，抓到 {caught}；" + note);
    }

    /// <summary>在模拟网络上放一只跑动的鸭子，看显示位置和真实位置差多少、有没有回跳。</summary>
    private static void Motion()
    {
        foreach (var (delay, jitter, loss) in new[] { (0f, 0f, 0f), (40f, 10f, 0.02f), (75f, 60f, 0.05f) })
        {
            var d = new Random(5); var line = new Timeline(); var clock = new RemoteClock(); var wire = new List<(double at, Snap p)>(); var truth = new List<Snap>(); double next = 0, x = 0, z = 0, ang = 0; int back = 0, frames = 0, freeze = 0; var err = new List<double>(); double lx = 0, lz = 0; bool shown = false;
            for (double t = 0; t < 60; t += 1 / 60.0)
            {
                ang += (d.NextDouble() - 0.5) * 0.5; double sp = (int)(t / 3) % 3 == 2 ? 0 : 5.5; double mx = Math.Cos(ang) * sp / 60, mz = Math.Sin(ang) * sp / 60; x += mx; z += mz; truth.Add(new Snap { T = t, X = (float)x, Z = (float)z });
                if (t >= next) { next += 0.05; if (d.NextDouble() >= loss) wire.Add((t + (delay + d.NextDouble() * jitter) / 1000, truth[truth.Count - 1])); }
                foreach (var m in wire.Where(m => m.at <= t).OrderBy(m => m.at).ToList()) { wire.Remove(m); clock.Heard(m.p.T, t, 0.05); line.Push(m.p); }
                if (!clock.Ready || t < 2) continue; double at = clock.ShowAt(t); if (!line.Sample(at, 1 / 60f, out var p, out var vx, out var vz)) continue; frames++; int i = Math.Max(0, Math.Min(truth.Count - 1, (int)Math.Round(at * 60))); double e = Math.Sqrt(Math.Pow(truth[i].X - p.X, 2) + Math.Pow(truth[i].Z - p.Z, 2)); err.Add(e);
                if (shown) { double sx = p.X - lx, sz = p.Z - lz; if (sx * vx + sz * vz < -0.02 * Math.Sqrt(vx * vx + vz * vz)) back++; if (sp > 0 && Math.Abs(sx) + Math.Abs(sz) < 1e-5) freeze++; } lx = p.X; lz = p.Z; shown = true;
            }
            err.Sort(); double mean = err.Average(), p99 = err[(int)(err.Count * 0.99)]; A($"移动平滑 [{delay * 2 + jitter} ms 往返，抖动 {jitter}，丢包 {loss:P0}]", p99 < 0.35 && back < frames / 200, $"平均误差 {mean * 100:0.0} 厘米，99% 在 {p99 * 100:0.0} 厘米内，回跳 {back}/{frames} 帧，显示延后 {clock.Delay * 1000:0} ms，丢弃迟到包 {line.Stale}");
        }
    }
}
