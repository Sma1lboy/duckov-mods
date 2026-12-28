using System;

namespace NetCoop.Core
{
    /// <summary>一条连接的状况，用于界面和测试报告。</summary>
    public struct LinkStats { public float RttMs, Loss; public long BytesOut, BytesIn; public int PacketsOut, PacketsIn, Resent, Waiting; }

    /// <summary>
    /// 传输通道。客机眼里只有一个对端：0 号，即房主；房主给每个客机一个大于 0 的编号，断开后不复用。
    /// 可靠消息按顺序到达且只到一次；不可靠消息可能丢失或乱序，但不会重复。事件只在 Poll 里触发。
    /// </summary>
    public interface ITransport : IDisposable
    {
        bool IsHost { get; }
        event Action<int> Connected;
        event Action<int, string> Disconnected;
        event Action<int, byte[]> Received;
        void Send(int peer, byte[] data, int len, bool reliable);
        void Poll();
        void Close(int peer, string why);
        LinkStats Stats(int peer);
        /// <summary>对端的身份，Steam 是 SteamID，局域网是对方的 IP。用于重连时认人。</summary>
        ulong Identity(int peer);
    }

    public static class Limits
    {
        /// <summary>单条可靠消息上限。Steam 的上限是 512 KB，这里更低，大块数据要自己分段。</summary>
        public const int Reliable = 256 * 1024;
        /// <summary>不可靠消息要能装进一个 UDP 包。</summary>
        public const int Unreliable = 1100;
    }
}
