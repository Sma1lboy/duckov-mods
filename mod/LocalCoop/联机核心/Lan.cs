using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace NetCoop.Core
{
    /// <summary>找到的一个局域网房间。</summary>
    public sealed class RoomInfo
    {
        public IPEndPoint At; public ulong Id; public int Protocol, Players, Max; public Stage Stage; public string Name = ""; public double Seen;
        public void Write(Writer w) => w.U16(Protocol).U64(Id).U8(Players).U8(Max).U8((int)Stage).Str(Name);
        /// <summary>协议号不同时只认前面几项。</summary>
        public static RoomInfo Read(Reader r)
        {
            var i = new RoomInfo { Protocol = r.U16(), Id = r.U64(), Players = r.U8(), Max = r.U8() }; int s = r.U8(); if (s > 2 || i.Players > 16 || i.Max > 16) throw new BadPacket("房间信息"); i.Stage = (Stage)s; i.Name = Proto.Clean(r.Str(128), 24); return i;
        }
    }

    /// <summary>
    /// 局域网开房和找房。只有房主监听，用一个端口同时回答询问和联机，防火墙只要放行一次；
    /// 客机向各网卡的广播地址询问，手填的地址走同一条询问。外网地址发来的包一律不理。
    /// </summary>
    public static class Lan
    {
        public const int Port = 27615, Ports = 4;
        /// <summary>测试时改成回环地址，不碰真实网卡，也不会弹防火墙。</summary>
        public static IPAddress Bind = IPAddress.Any;

        /// <summary>10、172.16 到 172.31、192.168、169.254 开头的内网地址，和本机。</summary>
        public static bool Private(IPAddress a)
        {
            if (a == null || a.AddressFamily != AddressFamily.InterNetwork) return false; var b = a.GetAddressBytes();
            return b[0] == 10 || b[0] == 127 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
        }

        /// <summary>开房：依次试几个固定端口，都被占用时抛出异常。</summary>
        public static UdpTransport Host(Func<RoomInfo> about)
        {
            for (int i = 0; ; i++)
                try { var t = UdpTransport.Host(Port + i, new Random().Next(), Bind); t.About = about; t.Timeout = 30; return t; }
                catch (SocketException) when (i < Ports - 1) { }
        }
        /// <summary>对方载入大地图时可能十几秒没有动静，所以等得久一些。</summary>
        public static UdpTransport Join(IPEndPoint at) { var t = UdpTransport.Join(at, new Random().Next(), Bind); t.Timeout = 30; return t; }

        /// <summary>「192.168.1.5」或「192.168.1.5:27616」。端口为 0 表示没写。只认内网地址。</summary>
        public static bool Parse(string s, out IPEndPoint at)
        {
            at = null; var p = (s ?? "").Trim().Replace('：', ':').Replace('。', '.').Split(':'); if (p.Length > 2 || p[0].Split('.').Length != 4 || !IPAddress.TryParse(p[0], out var ip) || !Private(ip)) return false; int port = 0;
            if (p.Length == 2 && (!int.TryParse(p[1], out port) || port < 1 || port > 65535)) return false; at = new IPEndPoint(ip, port); return true;
        }

        /// <summary>本机各网卡的内网地址和广播地址，有网关的（真正上网的那块）排在前面。</summary>
        public static List<(IPAddress me, IPAddress cast)> Cards()
        {
            var all = new List<(IPAddress me, IPAddress cast, bool gate)>();
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                try
                {
                    var p = n.GetIPProperties(); bool gate = p.GatewayAddresses.Any(g => g.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                    foreach (var u in p.UnicastAddresses) { if (!Private(u.Address)) continue; var a = u.Address.GetAddressBytes(); var m = u.IPv4Mask?.GetAddressBytes(); if (m == null || m.All(x => x == 0)) m = new byte[] { 255, 255, 255, 0 }; for (int i = 0; i < 4; i++) a[i] |= (byte)~m[i]; all.Add((u.Address, new IPAddress(a), gate)); }
                }
                catch (Exception e) when (e is NetworkInformationException || e is NotImplementedException || e is SocketException) { }
            }
            return all.OrderBy(x => x.gate ? 0 : 1).Select(x => (x.me, x.cast)).ToList();
        }
    }

    /// <summary>找房间。每秒问一次，三秒半没有回音就从列表里去掉。</summary>
    public sealed class LanFinder : IDisposable
    {
        private readonly Socket sock; private readonly ulong nonce; private readonly byte[] rx = new byte[2048]; private readonly Dictionary<ulong, RoomInfo> rooms = new Dictionary<ulong, RoomInfo>(); private double next, nextCards; private List<(IPAddress me, IPAddress cast)> cards = new List<(IPAddress, IPAddress)>(); private System.Threading.Tasks.Task<List<(IPAddress me, IPAddress cast)>> looking; private bool dead;
        private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); private double Now => clock.Elapsed.TotalSeconds;
        /// <summary>手填的地址，也一起问。</summary>
        public IPEndPoint Extra;
        public IEnumerable<RoomInfo> Rooms => rooms.Values.OrderBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Id);
        public IReadOnlyList<(IPAddress me, IPAddress cast)> Cards => cards;

        public LanFinder()
        {
            var b = new byte[8]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); nonce = BitConverter.ToUInt64(b, 0) | 1;
            sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, EnableBroadcast = true }; UdpTransport.Quiet(sock); sock.Bind(new IPEndPoint(Lan.Bind, 0));
        }
        public void Poll()
        {
            if (dead) return; double now = Now;
            // 查网卡可能要几十毫秒，放到后台
            if (looking != null && looking.IsCompleted) { if (looking.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) cards = looking.Result; looking = null; next = 0; }
            if (looking == null && now >= nextCards) { nextCards = now + 10; looking = System.Threading.Tasks.Task.Run(Lan.Cards); }
            if (now >= next) { next = now + 1; Ask(); }
            for (int i = 0; i < 200; i++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n; try { if (sock.Available == 0) break; n = sock.ReceiveFrom(rx, ref from); } catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset || e.SocketErrorCode == SocketError.MessageSize) { continue; } catch (SocketException) { break; }
                var at = (IPEndPoint)from; if (!Lan.Private(at.Address)) continue;
                try
                {
                    var r = new Reader(rx, 0, n); if (!UdpTransport.IsRoom(r, nonce)) continue; var info = RoomInfo.Read(r); info.At = at; info.Seen = now;
                    // 同一个房间可能从几块网卡都回了话：一直用先回的那个地址
                    if (rooms.TryGetValue(info.Id, out var old)) { if (!old.At.Equals(at) && now - old.Seen < 3) continue; } else if (rooms.Count >= 32) continue; rooms[info.Id] = info;
                }
                catch (BadPacket) { }
            }
            foreach (var k in rooms.Where(p => now - p.Value.Seen > 3.5).Select(p => p.Key).ToList()) rooms.Remove(k);
        }
        private void Ask()
        {
            var to = new HashSet<IPAddress> { IPAddress.Loopback }; if (!Lan.Bind.Equals(IPAddress.Loopback)) { to.Add(IPAddress.Broadcast); foreach (var c in cards) to.Add(c.cast); }
            var w = UdpTransport.AskRoom(nonce); foreach (var a in to) for (int i = 0; i < Lan.Ports; i++) Out(w, new IPEndPoint(a, Lan.Port + i));
            if (Extra != null) { if (Extra.Port != 0) Out(w, Extra); else for (int i = 0; i < Lan.Ports; i++) Out(w, new IPEndPoint(Extra.Address, Lan.Port + i)); }
        }
        private void Out(Writer w, IPEndPoint to) { try { sock.SendTo(w.Buf, 0, w.Len, SocketFlags.None, to); } catch (SocketException) { } }
        public void Dispose() { if (dead) return; dead = true; sock.Close(); }
    }
}
