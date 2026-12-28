using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>改装台那一包东西：离线烘好的灯层、深度、影子和字模。由 建模/改装台/ 里的脚本生成。读和解压在后台，贴图一帧传一张。</summary>
    internal static class Kit
    {
        private class Block { public int Kind, W, H, Mips, Len; public byte[] Data; }
        private static readonly Dictionary<string, Block> all = new Dictionary<string, Block>(); private static readonly Dictionary<string, Texture2D> tex = new Dictionary<string, Texture2D>(); private static Task coming;
        /// <summary>镜头、每层的亮度倍数、字模在哪。</summary>
        public static JObject Num { get; private set; } = new JObject();
        /// <summary>全部能用了没有。读坏了永远是假，过场自己会改走简单的样子。</summary>
        public static bool Ready { get; private set; } public static bool Broken { get; private set; }
        public static Task Warm() => coming ??= Bring();
        private static async Task Bring()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { Broken = true; return; }
            try
            {
                await Task.Run(Read); foreach (var kv in all.Where(x => x.Value.Kind >= 5).ToArray())
                {
                    var b = kv.Value; await Task.Yield(); using (Lag.Do("传台面贴图")) { var t = new Texture2D(b.W, b.H, TextureFormat.RGBA32, b.Mips, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = kv.Key }; t.LoadRawTextureData(b.Data); t.Apply(false, true); tex[kv.Key] = t; b.Data = null; }
                }
                Ready = true;
            }
            catch (Exception e) { Broken = true; Debug.LogError("[SkinShop] 改装台的资源读不了，过场走简单的样子：" + e); }
        }
        private static void Read()
        {
            using var r = new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("bench.set") ?? throw new FileNotFoundException("bench.set")); if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "DUCKSET1") throw new Exception("格式不对"); int n = r.ReadInt32(); var zips = new List<(Block b, byte[] z)>();
            for (int i = 0; i < n; i++) { var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32())); var b = new Block { Kind = r.ReadInt32(), W = r.ReadInt32(), H = r.ReadInt32(), Mips = r.ReadInt32(), Len = r.ReadInt32() }; all[name] = b; zips.Add((b, r.ReadBytes(r.ReadInt32()))); }
            Parallel.ForEach(zips, new ParallelOptions { MaxDegreeOfParallelism = 3 }, x => { var o = new byte[x.b.Len]; using var d = new DeflateStream(new MemoryStream(x.z), CompressionMode.Decompress); int at = 0, got; while (at < o.Length && (got = d.Read(o, at, o.Length - at)) > 0) at += got; if (at != o.Length) throw new EndOfStreamException(); x.b.Data = x.b.Kind >= 5 ? Unfold(x.b, o) : o; });
            Num = JObject.Parse(Encoding.UTF8.GetString(all["数"].Data));
        }
        // ---- 贴图：和 JPEG 同一个路子，打包那头在 pack.py 的 tex ----
        private static readonly int[] zz = Enumerable.Range(0, 64).OrderBy(i => i / 8 + i % 8).ThenBy(i => (i / 8 + i % 8) % 2 == 1 ? i / 8 : i % 8).ToArray(); private static readonly float[] cos = Enumerable.Range(0, 64).Select(i => (float)((i < 8 ? Math.Sqrt(0.125) : 0.5) * Math.Cos((2 * (i % 8) + 1) * (i / 8) * Math.PI / 16))).ToArray();
        /// <summary>解一个通道。at 走到下一个通道的开头。</summary>
        private static float[] Plane(byte[] d, ref int at, int w, int h)
        {
            int bw = (w + 7) / 8, bh = (h + 7) / 8, n = bw * bh; var q = new float[64]; for (int i = 0; i < 64; i++) q[i] = d[at++]; int many = BitConverter.ToInt32(d, at), big = at + 4; at = big + many * 2; var c = new float[n * 64]; for (int k = 0; k < 64; k++) { int z = zz[k]; float s = q[k]; int dc = 0; for (int b = 0; b < n; b++) { int v = (sbyte)d[at++]; if (v == 127) { v = BitConverter.ToInt16(d, big); big += 2; } if (k == 0) v = dc += v; if (v != 0) c[b * 64 + z] = v * s; } }
            var o = new float[w * h]; Parallel.For(0, bh, new ParallelOptions { MaxDegreeOfParallelism = 3 }, by =>
            {
                var t = new float[64]; for (int bx = 0; bx < bw; bx++)
                {
                    int b = (by * bw + bx) * 64, rows = 0; for (int r = 0; r < 8; r++) { int last = -1; for (int k = 7; k >= 0; k--) if (c[b + r * 8 + k] != 0) { last = k; break; } if (last < 0) { for (int x = 0; x < 8; x++) t[r * 8 + x] = 0; continue; } rows = r + 1; for (int x = 0; x < 8; x++) { float s = 0; for (int k = 0; k <= last; k++) s += c[b + r * 8 + k] * cos[k * 8 + x]; t[r * 8 + x] = s; } }
                    for (int y = 0; y < 8 && by * 8 + y < h; y++) for (int x = 0; x < 8 && bx * 8 + x < w; x++) { float s = 128; for (int r = 0; r < rows; r++) s += t[r * 8 + x] * cos[r * 8 + y]; o[(by * 8 + y) * w + bx * 8 + x] = s; }
                }
            }); return o;
        }
        /// <summary>解成显卡能直接用的四通道，带全部小图。加一点点噪声，暗处过渡才不会一圈一圈。</summary>
        private static byte[] Unfold(Block b, byte[] d)
        {
            int w = b.W, h = b.H, at = 0, cw = w / 2, ch = h / 2; float[] Y = null, B = null, R = null, A = null; if (b.Kind != 8) Y = Plane(d, ref at, w, h); if (b.Kind == 6 || b.Kind == 7) { B = Plane(d, ref at, cw, ch); R = Plane(d, ref at, cw, ch); } if (b.Kind >= 7) A = Plane(d, ref at, w, h);
            int size = 0; for (int x = w, y = h; ; x = Math.Max(1, x / 2), y = Math.Max(1, y / 2)) { size += x * y * 4; b.Mips++; if (x == 1 && y == 1) break; } var o = new byte[size]; var rnd = new System.Random(5); var noise = new float[4099]; for (int i = 0; i < noise.Length; i++) noise[i] = (float)rnd.NextDouble(); byte B8(float v) => v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)v;
            Parallel.For(0, h, new ParallelOptions { MaxDegreeOfParallelism = 3 }, y =>
            {
                int near = Math.Min(ch - 1, y / 2), next = Mathf.Clamp(near + (y % 2 == 0 ? -1 : 1), 0, ch - 1), e = y * 911; for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, p = i * 4; float n = noise[(e + x) % 4099], r = 255, g = 255, l = 255; if (Y != null) r = g = l = Y[i]; if (B != null) { int a = Math.Min(cw - 1, x / 2), c = Mathf.Clamp(a + (x % 2 == 0 ? -1 : 1), 0, cw - 1); float Mix(float[] m) => 0.5625f * m[near * cw + a] + 0.1875f * (m[near * cw + c] + m[next * cw + a]) + 0.0625f * m[next * cw + c]; r += (Mix(R) - 128) / 0.713f; l += (Mix(B) - 128) / 0.564f; g = (Y[i] - 0.299f * r - 0.114f * l) / 0.587f; }
                    o[p] = B8(r + n); o[p + 1] = B8(g + n); o[p + 2] = B8(l + n); o[p + 3] = A == null ? (byte)255 : B8(A[i] + 0.5f);
                }
            });
            for (int x = w, y = h, from = 0; x > 1 || y > 1;) { int nx = Math.Max(1, x / 2), ny = Math.Max(1, y / 2), to = from + x * y * 4; for (int v = 0; v < ny; v++) for (int u = 0; u < nx; u++) { int p0 = from + (Math.Min(y - 1, v * 2) * x + Math.Min(x - 1, u * 2)) * 4, dx = x > 1 ? 4 : 0, dy = y > 1 ? x * 4 : 0, q0 = to + (v * nx + u) * 4; for (int k = 0; k < 4; k++) o[q0 + k] = (byte)((o[p0 + k] + o[p0 + dx + k] + o[p0 + dy + k] + o[p0 + dx + dy + k] + 2) >> 2); } from = to; x = nx; y = ny; }
            return o;
        }
        public static Texture2D Tex(string n) => tex[n]; public static bool Has(string n) => all.ContainsKey(n); public static float N(string n) => (float)Num[n];
        public static float[] Floats(string n) { var d = all[n].Data; var o = new float[d.Length / 4]; Buffer.BlockCopy(d, 0, o, 0, d.Length); return o; }
        public static byte[] Bytes(string n) => all[n].Data; public static (int w, int h) Size(string n) => (all[n].W, all[n].H);
    }
}
