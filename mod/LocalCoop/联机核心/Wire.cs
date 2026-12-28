using System;
using System.Text;

namespace NetCoop.Core
{
    /// <summary>包内容不合规矩。收到时丢弃整个包并记一次违规。</summary>
    public sealed class BadPacket : Exception { public BadPacket(string why) : base(why) { } }

    /// <summary>写包。小端，缓冲自动增长。</summary>
    public sealed class Writer
    {
        public byte[] Buf = new byte[256]; public int Len;
        private void Need(int n) { if (Len + n > Buf.Length) Array.Resize(ref Buf, Math.Max(Buf.Length * 2, Len + n)); }
        public Writer Clear() { Len = 0; return this; }
        public byte[] ToArray() { var a = new byte[Len]; Buffer.BlockCopy(Buf, 0, a, 0, Len); return a; }

        public Writer U8(int v) { Need(1); Buf[Len++] = (byte)v; return this; }
        public Writer Bool(bool v) => U8(v ? 1 : 0);
        public Writer U16(int v) { Need(2); Buf[Len++] = (byte)v; Buf[Len++] = (byte)(v >> 8); return this; }
        public Writer U32(uint v) { Need(4); for (int i = 0; i < 4; i++) Buf[Len++] = (byte)(v >> 8 * i); return this; }
        public Writer I32(int v) => U32((uint)v);
        public Writer U64(ulong v) => U32((uint)v).U32((uint)(v >> 32));
        public Writer F32(float v) => I32(BitConverter.SingleToInt32Bits(v));
        /// <summary>变长整数，小数字省字节。</summary>
        public Writer Var(uint v) { while (v >= 0x80) { U8((int)(v & 0x7F) | 0x80); v >>= 7; } return U8((int)v); }
        public Writer Str(string s)
        { var b = Encoding.UTF8.GetBytes(s ?? ""); Var((uint)b.Length); return Raw(b, 0, b.Length); }
        public Writer Bytes(byte[] b) { Var((uint)b.Length); return Raw(b, 0, b.Length); }
        public Writer Raw(byte[] b, int at, int n) { Need(n); Buffer.BlockCopy(b, at, Buf, Len, n); Len += n; return this; }

        /// <summary>坐标：水平精确到 1 厘米，范围正负 83 公里；高度精确到 2 厘米。共 8 字节。</summary>
        public Writer Pos(float x, float y, float z) { I24(Round(x * 100f)); I24(Round(z * 100f)); return U16((ushort)(short)Math.Max(-32768, Math.Min(32767, Round(y * 50f)))); }
        private static int Round(float v) => float.IsNaN(v) ? 0 : (int)Math.Round(Math.Max(-8388607f, Math.Min(8388607f, v)));
        private void I24(int v) { U8(v); U8(v >> 8); U8(v >> 16); }
        /// <summary>角度，2 字节。</summary>
        public Writer Yaw(float deg) => U16((ushort)(int)Math.Round((deg % 360f + 360f) % 360f / 360f * 65536f));
        /// <summary>角度，1 字节。</summary>
        public Writer Yaw8(float deg) => U8((byte)(int)Math.Round((deg % 360f + 360f) % 360f / 360f * 256f));
        /// <summary>0 到 1，1 字节。大于 0 的不会写成 0。</summary>
        public Writer Part(float v) => U8(v <= 0 || float.IsNaN(v) ? 0 : Math.Max(1, Math.Min(255, (int)Math.Round(v * 255f))));
    }

    /// <summary>读包。每次读取都检查边界，越界抛 BadPacket。</summary>
    public sealed class Reader
    {
        private readonly byte[] b; private int at; private readonly int end;
        public Reader(byte[] buf, int start, int len) { b = buf; at = start; end = start + len; }
        public Reader(byte[] buf) : this(buf, 0, buf.Length) { }
        public int Left => end - at;
        private void Need(int n) { if (n < 0 || n > end - at) throw new BadPacket("长度不足"); }

        public int U8() { Need(1); return b[at++]; }
        public bool Bool() { int v = U8(); if (v > 1) throw new BadPacket("布尔值"); return v == 1; }
        public int U16() { Need(2); int v = b[at] | b[at + 1] << 8; at += 2; return v; }
        public uint U32() { Need(4); uint v = (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24); at += 4; return v; }
        public int I32() => (int)U32();
        public ulong U64() { ulong lo = U32(); return lo | (ulong)U32() << 32; }
        /// <summary>小数，拒绝 NaN 和无穷。</summary>
        public float F32(float limit = 1e9f) { float v = BitConverter.Int32BitsToSingle(I32()); if (float.IsNaN(v) || Math.Abs(v) > limit) throw new BadPacket("小数超界"); return v; }
        public uint Var()
        { uint v = 0; for (int s = 0; s < 35; s += 7) { int x = U8(); if (s == 28 && x > 15) break; v |= (uint)(x & 0x7F) << s; if (x < 0x80) return v; } throw new BadPacket("变长整数"); }
        /// <summary>数量，超过上限就拒绝，避免按假数量分配内存。</summary>
        public int Count(int max) { uint v = Var(); if (v > max) throw new BadPacket("数量 " + v + " 超过 " + max); return (int)v; }
        public string Str(int maxBytes)
        {
            int n = Count(maxBytes); Need(n);
            try { var s = new UTF8Encoding(false, true).GetString(b, at, n); at += n; return s; } catch (ArgumentException) { throw new BadPacket("文字编码"); }
        }
        public byte[] Bytes(int max) { int n = Count(max); Need(n); var a = new byte[n]; Buffer.BlockCopy(b, at, a, 0, n); at += n; return a; }
        public void Pos(out float x, out float y, out float z) { x = I24() / 100f; z = I24() / 100f; y = (short)U16() / 50f; }
        private int I24() { Need(3); int v = b[at] | b[at + 1] << 8 | (sbyte)b[at + 2] << 16; at += 3; return v; }
        public float Yaw() => U16() / 65536f * 360f;
        public float Yaw8() => U8() / 256f * 360f;
        public float Part() => U8() / 255f;
        /// <summary>读完后应该没有剩余。</summary>
        public void End() { if (Left != 0) throw new BadPacket("多出 " + Left + " 字节"); }
    }
}
