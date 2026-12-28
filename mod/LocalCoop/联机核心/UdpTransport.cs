using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace NetCoop.Core
{
    /// <summary>模拟的网络状况，在发送端生效，单程计算。</summary>
    public sealed class Rough { public float DelayMs, JitterMs, Loss; public bool Any => DelayMs > 0 || JitterMs > 0 || Loss > 0; }

    /// <summary>局域网通道，测试时只绑回环地址。只收内网地址的包，内容不加密。可靠部分按片确认、超时重发、按序交付。</summary>
    public sealed class UdpTransport : ITransport
    {
        private const uint Magic = 0x4E434F31; private const int Chunk = 1000, Window = 256, Mtu = 1300, AckBatch = 16; private const double ConnectTimeout = 10; public double Timeout = 12;
        private enum Kind : byte { Hello = 1, Welcome, Data, Bye, Ask, Room }

        private sealed class Piece { public uint Seq; public bool Last; public byte[] Data; public double Sent = -1; public int Tries; }
        private sealed class Link
        {
            public int Id; public IPEndPoint At; public ulong Token; public bool Up;
            public uint NextSeq = 1, NextOut = 1; public readonly List<Piece> Out = new List<Piece>();
            public readonly SortedDictionary<uint, Piece> In = new SortedDictionary<uint, Piece>(); public readonly List<byte[]> Parts = new List<byte[]>(); public int PartsLen;
            public ushort Packet; public readonly HashSet<ushort> Got = new HashSet<ushort>(); public readonly Queue<ushort> GotOrder = new Queue<ushort>(); public readonly List<ushort> NewAcks = new List<ushort>(), OldAcks = new List<ushort>(); public bool AckDue; public readonly Dictionary<ushort, (double at, List<uint> seqs)> Flying = new Dictionary<ushort, (double, List<uint>)>();
            public double LastIn, LastOut, Rtt = 0.1, Var = 0.05; public LinkStats S; public int Lost, Judged;
        }

        private readonly Socket sock; private readonly Dictionary<int, Link> links = new Dictionary<int, Link>(); private readonly byte[] rx = new byte[2048]; private readonly Writer w = new Writer();
        private readonly List<(double at, long order, IPEndPoint to, byte[] data)> held = new List<(double, long, IPEndPoint, byte[])>(); private long order; private readonly Random dice; private int nextId = 1; private volatile bool dead; private double began;
        private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); private double Now => clock.Elapsed.TotalSeconds;
        public Rough Rough = new Rough(); public int Port => ((IPEndPoint)sock.LocalEndPoint).Port; public bool IsHost { get; }
        public event Action<int> Connected; public event Action<int, string> Disconnected; public event Action<int, byte[]> Received;

        /// <summary>回答局域网询问时报什么。空表示不回答。</summary>
        public Func<RoomInfo> About; private readonly Rate asks = new Rate(40, 80);
        public static UdpTransport Host(int port, int seed = 1, IPAddress bind = null) => new UdpTransport(true, port, seed, bind);
        public static UdpTransport Join(int port, int seed = 2) => Join(new IPEndPoint(IPAddress.Loopback, port), seed);
        public static UdpTransport Join(IPEndPoint at, int seed, IPAddress bind = null)
        {
            var t = new UdpTransport(false, 0, seed, bind); var rnd = new byte[8]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(rnd);
            t.links[0] = new Link { Id = 0, At = at, Token = BitConverter.ToUInt64(rnd, 0) | 1, LastIn = t.Now }; return t;
        }
        private UdpTransport(bool host, int port, int seed, IPAddress bind)
        {
            IsHost = host; dice = new Random(seed); sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            sock.ReceiveBufferSize = sock.SendBufferSize = 1 << 20; Quiet(sock); try { sock.Bind(new IPEndPoint(bind ?? IPAddress.Loopback, port)); } catch { sock.Close(); throw; } began = Now;
        }
        /// <summary>Windows 会把「对方端口没开」报成接收错误，关掉它，靠超时判断。</summary>
        internal static void Quiet(Socket s) { try { s.IOControl(unchecked((int)0x9800000C), new byte[4], null); } catch (Exception e) when (e is SocketException || e is NotSupportedException || e is PlatformNotSupportedException || e is InvalidOperationException) { } }
        internal static Writer AskRoom(ulong nonce) => new Writer().U32(Magic).U8((int)Kind.Ask).U64(nonce);
        internal static bool IsRoom(Reader r, ulong nonce) => r.U32() == Magic && r.U8() == (int)Kind.Room && r.U64() == nonce;

        public void Send(int peer, byte[] data, int len, bool reliable)
        {
            if (dead || !links.TryGetValue(peer, out var l) || !l.Up) return;
            if (len > (reliable ? Limits.Reliable : Limits.Unreliable)) throw new ArgumentException("消息太大：" + len);
            if (!reliable) { Packet(l, null, data, len); return; }
            for (int at = 0; at == 0 || at < len; at += Chunk)
            { int n = Math.Min(Chunk, len - at); var d = new byte[n]; Buffer.BlockCopy(data, at, d, 0, n); l.Out.Add(new Piece { Seq = l.NextSeq++, Last = at + Chunk >= len, Data = d }); }
            Pump(l, Now, true);   // 新消息马上发，不等下一帧
        }

        public void Poll()
        {
            if (dead) return; double now = Now;
            while (true)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n;
                try { if (sock.Available == 0) break; n = sock.ReceiveFrom(rx, ref from); }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset || e.SocketErrorCode == SocketError.MessageSize) { continue; } // 对端端口关了，靠超时处理
                catch (SocketException) { break; }
                if (!Lan.Private(((IPEndPoint)from).Address)) continue;
                try { Take((IPEndPoint)from, new Reader(rx, 0, n), n, now); } catch (BadPacket) { }
                if (dead) return;
            }
            foreach (var l in new List<Link>(links.Values))
            {
                if (!l.Up)
                {
                    if (now - began > ConnectTimeout) { Drop(l, "连不上房主", false); continue; }
                    if (now - l.LastOut > 0.25) { l.LastOut = now; w.Clear().U32(Magic).U8((int)Kind.Hello).U64(l.Token); Emit(l.At, w); }
                    continue;
                }
                if (now - l.LastIn > Timeout) { Drop(l, "连接超时", false); continue; }
                Judge(l, now); Pump(l, now, false);
            }
        }

        /// <summary>发出还没发过的、和超时没确认的片。</summary>
        private void Pump(Link l, double now, bool freshOnly)
        {
            double rto = Math.Max(0.06, Math.Min(1.0, l.Rtt + 4 * l.Var)); var batch = new List<Piece>(); int size = 0, seen = 0;
            foreach (var p in l.Out)
            {
                if (++seen > Window) break; if (freshOnly && p.Sent >= 0) continue; if (p.Sent >= 0 && now - p.Sent < rto * Math.Min(4, 1 + p.Tries * 0.5)) continue;
                if (size + p.Data.Length + 8 > Mtu - 110) { Packet(l, batch, null, 0); batch = new List<Piece>(); size = 0; }
                if (p.Sent >= 0) { l.S.Resent++; p.Tries++; } p.Sent = now; batch.Add(p); size += p.Data.Length + 8;
            }
            if (batch.Count > 0) Packet(l, batch, null, 0); else if (freshOnly) return; else if (l.AckDue || now - l.LastOut > 0.5) Packet(l, null, null, 0);
        }

        private void Take(IPEndPoint from, Reader r, int size, double now)
        {
            if (r.U32() != Magic) return; var kind = (Kind)r.U8(); ulong token = r.U64(); if (kind == Kind.Ask) { r.End(); if (IsHost && About != null && asks.Take(now)) { var i = About(); if (i != null) { w.Clear().U32(Magic).U8((int)Kind.Room).U64(token); i.Write(w); Emit(from, w); } } return; } Link l = null; foreach (var x in links.Values) if (x.At.Equals(from)) { l = x; break; }
            if (IsHost && kind == Kind.Hello)
            {
                if (l != null && l.Token != token) { Drop(l, "对端重新连接", false); l = null; }
                bool fresh = l == null; if (fresh) { if (links.Count >= 8) return; l = new Link { Id = nextId++, At = from, Token = token, Up = true }; links[l.Id] = l; }
                l.LastIn = now; w.Clear().U32(Magic).U8((int)Kind.Welcome).U64(token); Emit(from, w); if (fresh) Connected?.Invoke(l.Id); return;
            }
            if (l == null || l.Token != token) return; l.LastIn = now; l.S.BytesIn += size; l.S.PacketsIn++;
            if (kind == Kind.Welcome) { if (!l.Up) { l.Up = true; Connected?.Invoke(l.Id); } return; }
            if (kind == Kind.Bye) { Drop(l, r.Str(400), false); return; }
            if (kind != Kind.Data || !l.Up) return;
            var id = (ushort)r.U16(); bool want = r.Bool(); int acks = r.U8(); for (int i = 0; i < acks; i++) Ack(l, (ushort)r.U16(), now);
            if (want) { l.AckDue = true; l.NewAcks.Add(id); } if (!Fresh(l, id)) return;
            int pieces = r.U8();
            for (int i = 0; i < pieces; i++) { uint seq = r.U32(); bool last = r.Bool(); var d = r.Bytes(Chunk); if (seq >= l.NextOut && seq < l.NextOut + Window * 4 && !l.In.ContainsKey(seq)) l.In[seq] = new Piece { Seq = seq, Last = last, Data = d }; }
            byte[] loose = r.Bool() ? r.Bytes(Limits.Unreliable) : null; r.End();
            while (l.Up && l.In.TryGetValue(l.NextOut, out var p))
            {
                l.In.Remove(l.NextOut++); l.Parts.Add(p.Data); l.PartsLen += p.Data.Length; if (l.PartsLen > Limits.Reliable) { Drop(l, "消息过大", true); return; }
                if (!p.Last) continue; var all = new byte[l.PartsLen]; int at = 0; foreach (var x in l.Parts) { Buffer.BlockCopy(x, 0, all, at, x.Length); at += x.Length; } l.Parts.Clear(); l.PartsLen = 0; Received?.Invoke(l.Id, all); if (dead) return;
            }
            if (loose != null && l.Up) Received?.Invoke(l.Id, loose);
            // 一次收到很多包时提前确认：一个包装不下太多包号
            if (l.Up && l.NewAcks.Count >= AckBatch) Packet(l, null, null, 0);
        }

        /// <summary>记下收到的包号，重复的返回假。</summary>
        private static bool Fresh(Link l, ushort id)
        {
            if (!l.Got.Add(id)) return false; l.GotOrder.Enqueue(id); if (l.GotOrder.Count > 2048) l.Got.Remove(l.GotOrder.Dequeue()); return true;
        }
        private static void Ack(Link l, ushort id, double now)
        {
            if (!l.Flying.TryGetValue(id, out var f)) return; l.Flying.Remove(id); l.Judged++; double rtt = now - f.at; l.Var += (Math.Abs(rtt - l.Rtt) - l.Var) * 0.2; l.Rtt += (rtt - l.Rtt) * 0.12;
            if (f.seqs != null) foreach (var s in f.seqs) { int i = l.Out.FindIndex(p => p.Seq == s); if (i >= 0) l.Out.RemoveAt(i); }
        }
        private static void Judge(Link l, double now)
        { List<ushort> old = null; foreach (var f in l.Flying) if (now - f.Value.at > 2) (old = old ?? new List<ushort>()).Add(f.Key); if (old != null) foreach (var k in old) { l.Flying.Remove(k); l.Lost++; l.Judged++; } }

        private void Packet(Link l, List<Piece> pieces, byte[] loose, int len)
        {
            double now = Now; var id = ++l.Packet; List<uint> seqs = null; bool want = pieces != null || loose != null || now - l.LastOut > 0.4; // 纯确认包不要求回音，否则两边会互相确认个没完
            w.Clear().U32(Magic).U8((int)Kind.Data).U64(l.Token).U16(id).Bool(want).U8(l.NewAcks.Count + l.OldAcks.Count);
            foreach (var a in l.NewAcks) w.U16(a); foreach (var a in l.OldAcks) w.U16(a); l.OldAcks.Clear(); l.OldAcks.AddRange(l.NewAcks); l.NewAcks.Clear(); w.U8(pieces?.Count ?? 0);   // 每个包号报两次，确认包丢一个也没关系
            if (pieces != null) { seqs = new List<uint>(); foreach (var p in pieces) { w.U32(p.Seq).Bool(p.Last).Bytes(p.Data); seqs.Add(p.Seq); } }
            w.Bool(loose != null); if (loose != null) { w.Var((uint)len); w.Raw(loose, 0, len); }
            if (want) l.Flying[id] = (now, seqs);
            l.LastOut = now; l.AckDue = false; l.S.BytesOut += w.Len; l.S.PacketsOut++; Emit(l.At, w);
        }
        /// <summary>模拟的在途包由单独线程按时放出，不受帧率影响；真实网络也不等我们的帧。</summary>
        private void Ferry()
        {
            while (!dead)
            {
                lock (held) { double now = Now; held.Sort((a, b) => a.at != b.at ? a.at.CompareTo(b.at) : a.order.CompareTo(b.order)); int k = 0; while (k < held.Count && held[k].at <= now) { Out(held[k].to, held[k].data, held[k].data.Length); k++; } held.RemoveRange(0, k); }
                System.Threading.Thread.Sleep(1);
            }
        }
        private System.Threading.Thread ferry;
        private void Emit(IPEndPoint to, Writer p)
        {
            if (!Rough.Any) { Out(to, p.Buf, p.Len); return; } if (dice.NextDouble() < Rough.Loss) return;
            lock (held) held.Add((Now + (Rough.DelayMs + dice.NextDouble() * Rough.JitterMs) / 1000.0, order++, to, p.ToArray()));
            if (ferry == null) { ferry = new System.Threading.Thread(Ferry) { IsBackground = true }; ferry.Start(); }
        }
        private void Out(IPEndPoint to, byte[] d, int n) { try { sock.SendTo(d, 0, n, SocketFlags.None, to); } catch (SocketException) { } catch (ObjectDisposedException) { } }

        private void Drop(Link l, string why, bool tell)
        { if (!links.Remove(l.Id)) return; if (tell) { w.Clear().U32(Magic).U8((int)Kind.Bye).U64(l.Token).Str(why); for (int i = 0; i < 3; i++) Out(l.At, w.Buf, w.Len); } l.Up = false; Disconnected?.Invoke(l.Id, why); }
        public void Close(int peer, string why)
        { if (!links.TryGetValue(peer, out var l)) return; double until = Now + 0.4; while (l.Up && l.Out.Count > 0 && Now < until && !dead) { Poll(); System.Threading.Thread.Sleep(2); } Drop(l, why, true); }
        public LinkStats Stats(int peer)
        { if (!links.TryGetValue(peer, out var l)) return default; var s = l.S; s.RttMs = (float)(l.Rtt * 1000); s.Loss = l.Judged > 0 ? (float)l.Lost / l.Judged : 0; s.Waiting = l.Out.Count; return s; }
        public ulong Identity(int peer) => links.TryGetValue(peer, out var l) ? BitConverter.ToUInt32(l.At.Address.GetAddressBytes(), 0) : 0;
        public string Where(int peer) => links.TryGetValue(peer, out var l) ? l.At.Address.ToString() : ""; public IPEndPoint HostAt => !IsHost && links.TryGetValue(0, out var l) ? l.At : null;
        public void Dispose() { if (dead) return; foreach (var l in new List<Link>(links.Values)) { Disconnected = null; Drop(l, "对方已离开", l.Up); } dead = true; sock.Close(); }
    }
}
