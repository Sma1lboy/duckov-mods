using System;
using System.Collections.Generic;

namespace NetCoop.Core
{
    /// <summary>按用户编号收发消息的底层，例如 Steam。它自己保证可靠消息有序、不重复。</summary>
    public interface IPipe : IDisposable
    {
        /// <returns>假表示没能交出去。</returns>
        bool Send(ulong to, byte[] data, int len, bool reliable);
        bool Next(out ulong from, out byte[] data);
        /// <summary>这个人现在可以和我们说话吗，例如是不是房间成员。</summary>
        bool Allowed(ulong user);
        void Forget(ulong user);
        LinkStats Stats(ulong user);
        /// <summary>底层发现某人断了。</summary>
        event Action<ulong, string> Lost;
    }

    /// <summary>
    /// 在 IPipe 上建立连接。客机先用随机号报到，房主应答后才算连上。
    /// 同一个人换了新号来报到，说明他重连了：房主先断开旧连接，再当新连接处理，旧连接的包不会混进来。
    /// 每条消息第一个字节：0 数据，1 告别，2 报到，3 应答。
    /// </summary>
    public sealed class SessionTransport : ITransport
    {
        private const byte Data = 0, Bye = 1, Open = 2, Opened = 3; private const double ConnectTimeout = 15;
        private sealed class Peer { public int Id; public ulong User, Token; public bool Up; public double LastIn; public LinkStats S; }
        private readonly IPipe pipe; private readonly ulong host; private readonly Func<double> clock; private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>(); private readonly Writer w = new Writer(); private int next = 1; private bool dead; private double began, asked = -9;
        /// <summary>多久没动静算断开。对方载入大地图时可能十几秒没有动静。</summary>
        public double Silence = 30;
        public bool IsHost { get; } public event Action<int> Connected; public event Action<int, string> Disconnected; public event Action<int, byte[]> Received;

        public SessionTransport(IPipe pipe, bool isHost, ulong host, ulong token, Func<double> clock)
        { this.pipe = pipe; this.host = host; this.clock = clock; IsHost = isHost; began = clock(); pipe.Lost += OnLost; if (!isHost) peers[0] = new Peer { Id = 0, User = host, Token = token, LastIn = began }; }
        private Peer Of(ulong u) { foreach (var p in peers.Values) if (p.User == u) return p; return null; }
        /// <summary>先记下，轮到 Poll 再处理：不能在底层自己的回调里把它销毁。</summary>
        private void OnLost(ulong u, string why) => gone.Enqueue((u, why)); private readonly Queue<(ulong, string)> gone = new Queue<(ulong, string)>();

        public void Send(int peer, byte[] data, int len, bool reliable)
        {
            if (dead || !peers.TryGetValue(peer, out var p) || !p.Up) return; if (len > (reliable ? Limits.Reliable : Limits.Unreliable)) throw new ArgumentException("消息太大：" + len);
            w.Clear().U8(Data); w.Raw(data, 0, len); p.S.BytesOut += w.Len; p.S.PacketsOut++;
            // 可靠消息发不出去就不能装作发了：断开，由重连恢复到一致的状态
            if (!pipe.Send(p.User, w.Buf, w.Len, reliable) && reliable) Drop(p, "发送失败");
        }
        private void Tell(ulong to, byte kind, ulong token) { w.Clear().U8(kind).U64(token); pipe.Send(to, w.Buf, w.Len, true); }

        public void Poll()
        {
            if (dead) return; double now = clock();
            if (!IsHost && peers.TryGetValue(0, out var h) && !h.Up) { if (now - began > ConnectTimeout) { Drop(h, "连不上房主"); return; } if (now - asked > 1) { asked = now; Tell(host, Open, h.Token); } }
            for (int i = 0; i < 1280 && !dead && pipe.Next(out var from, out var d); i++) { if (d == null || d.Length < 1 || d.Length > Limits.Reliable + 1) continue; try { Take(from, d, now); } catch (BadPacket) { } }
            while (!dead && gone.Count > 0) { var (u, why) = gone.Dequeue(); var p = Of(u); if (p != null) Drop(p, why); }
            if (!dead) foreach (var p in new List<Peer>(peers.Values)) if (p.Up && now - p.LastIn > Silence) Drop(p, "连接超时");
        }
        private void Take(ulong from, byte[] d, double now)
        {
            var p = Of(from);
            if (IsHost && d[0] == Open)
            {
                var r = new Reader(d, 1, d.Length - 1); ulong token = r.U64(); r.End(); if (!pipe.Allowed(from)) return; if (p != null && p.Token != token) { Drop(p, "对方重新连接", false); p = null; } bool fresh = p == null;
                if (fresh) { if (peers.Count >= 8) return; p = new Peer { Id = next++, User = from, Token = token, Up = true }; peers[p.Id] = p; } p.LastIn = now; Tell(from, Opened, token); if (fresh && !dead) Connected?.Invoke(p.Id); return;
            }
            if (p == null) return; p.LastIn = now; p.S.BytesIn += d.Length; p.S.PacketsIn++;
            if (d[0] == Opened && !IsHost) { var r = new Reader(d, 1, d.Length - 1); if (r.U64() == p.Token && !p.Up) { p.Up = true; Connected?.Invoke(0); } return; }
            if (!p.Up) return; if (d[0] == Bye) { Drop(p, new Reader(d, 1, d.Length - 1).Str(400)); return; } if (d[0] != Data) return; var body = new byte[d.Length - 1]; Buffer.BlockCopy(d, 1, body, 0, body.Length); Received?.Invoke(p.Id, body);
        }
        private void Drop(Peer p, string why, bool forget = true) { if (!peers.Remove(p.Id)) return; p.Up = false; if (forget) pipe.Forget(p.User); Disconnected?.Invoke(p.Id, why); }
        private void SayBye(Peer p, string why) { w.Clear().U8(Bye).Str(why); pipe.Send(p.User, w.Buf, w.Len, true); }
        /// <summary>道别后不立刻关底层会话，否则还在路上的道别和拒绝原因会一起丢掉；没人说话时底层自己会收掉。</summary>
        public void Close(int peer, string why) { if (!peers.TryGetValue(peer, out var p)) return; if (p.Up) SayBye(p, why); Drop(p, why, false); }
        public LinkStats Stats(int peer) { if (!peers.TryGetValue(peer, out var p)) return default; var s = pipe.Stats(p.User); s.BytesIn = p.S.BytesIn; s.BytesOut = p.S.BytesOut; s.PacketsIn = p.S.PacketsIn; s.PacketsOut = p.S.PacketsOut; return s; }
        public ulong Identity(int peer) => peers.TryGetValue(peer, out var p) ? p.User : 0;
        public void Dispose() { if (dead) return; foreach (var p in peers.Values) if (p.Up) SayBye(p, "对方已离开"); dead = true; peers.Clear(); pipe.Lost -= OnLost; pipe.Dispose(); }
    }
}
