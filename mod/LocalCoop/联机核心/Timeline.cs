using System;
using System.Collections.Generic;

namespace NetCoop.Core
{
    /// <summary>一个时刻的姿态。</summary>
    public struct Snap { public double T; public float X, Y, Z, Yaw; }

    /// <summary>
    /// 把断断续续的位置包变成平滑的移动：按发送时间排队，显示稍早一点的画面。
    /// 迟到和重复的丢弃，断流时顺着速度推一小段后停住，相差太远当作瞬移。
    /// </summary>
    public sealed class Timeline
    {
        /// <summary>断流时越往后猜得越慢：对方可能已经撞墙停下，猜多了要退回来。</summary>
        private static double Ahead(double d) => 0.1 * (1 - Math.Exp(-d / 0.1));
        public const double MaxGuess = 0.2; public const float Jump = 6f;
        private readonly List<Snap> q = new List<Snap>(); private Snap shown; private bool has;
        public int Stale, Starved; public int Count => q.Count; public double Newest => q.Count > 0 ? q[q.Count - 1].T : double.NegativeInfinity;

        public void Clear() { q.Clear(); has = false; }
        public bool Push(Snap p)
        {
            if (q.Count > 0 && p.T <= q[q.Count - 1].T) { Stale++; return false; }
            if (q.Count > 0) { var l = q[q.Count - 1]; if (Far(l, p) > Jump) { q.Clear(); has = false; } }
            q.Add(p); if (q.Count > 64) q.RemoveAt(0); return true;
        }

        /// <summary>取某个时刻的姿态，vx、vz 是当时的水平速度。</summary>
        public bool Sample(double t, float dt, out Snap p, out float vx, out float vz)
        {
            p = shown; vx = vz = 0; if (q.Count == 0) return false; while (q.Count > 2 && q[1].T <= t) q.RemoveAt(0);
            Snap a = q[0], want; bool guess = false;
            if (q.Count == 1 || t <= a.T) want = a;
            else
            {
                var b = q[1]; double span = Math.Max(1e-4, b.T - a.T), k = (t - a.T) / span; if (k > 1) { guess = true; Starved++; k = 1 + Ahead(Math.Min(t - b.T, MaxGuess)) / span; }
                float f = (float)k; want = new Snap { X = a.X + (b.X - a.X) * f, Y = a.Y + (b.Y - a.Y) * Math.Min(f, 1f), Z = a.Z + (b.Z - a.Z) * f, Yaw = Turn(a.Yaw, b.Yaw, Math.Min(f, 1f)) };
                if (!guess || t - b.T < MaxGuess) { vx = (b.X - a.X) / (float)span; vz = (b.Z - a.Z) / (float)span; }
            }
            want.T = t;
            // 推测和真实位置有出入时慢慢靠过去，不直接跳
            if (has && Far(shown, want) < Jump) { float max = (float)Math.Sqrt(vx * vx + vz * vz) * dt * 1.6f + 1.5f * dt, d = Far(shown, want); if (d > max && d > 1e-4f) { float f = Math.Max(max / d, 1 - (float)Math.Exp(-dt * 18)); want.X = shown.X + (want.X - shown.X) * f; want.Y = shown.Y + (want.Y - shown.Y) * f; want.Z = shown.Z + (want.Z - shown.Z) * f; } }
            // 推过头时原地等真实位置追上来，不往回拉；差太多才纠正
            if (has && Far(shown, want) < 1f) { float sx = want.X - shown.X, sz = want.Z - shown.Z, v2 = vx * vx + vz * vz, back = sx * vx + sz * vz; if (v2 > 0.25f && back < 0) { want.X -= vx * back / v2; want.Z -= vz * back / v2; } }
            p = shown = want; has = true; return true;
        }
        public static float Far(Snap a, Snap b) { float x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z; return (float)Math.Sqrt(x * x + y * y + z * z); }
        public static float Turn(float a, float b, float k) { float d = ((b - a) % 360 + 540) % 360 - 180; return ((a + d * k) % 360 + 360) % 360; }
    }

    /// <summary>估计对端时钟，并按抖动决定显示要晚多少。</summary>
    public sealed class RemoteClock
    {
        public const double Least = 0.08, Most = 0.35;
        private double offset, dev; private bool has; public double Delay { get; private set; } = 0.1;
        /// <param name="sent">对端写在包里的时刻。</param>
        /// <param name="interval">对端的发包间隔。</param>
        public void Heard(double sent, double now, double interval)
        {
            double o = now - sent; if (!has || Math.Abs(o - offset) > 1.5) { offset = o; dev = 0; has = true; return; }
            double e = o - offset; offset += e * 0.02; dev += (Math.Abs(e) - dev) * 0.05; double want = Math.Max(Least, Math.Min(Most, interval * 1.2 + dev * 4)); Delay += (want - Delay) * (want > Delay ? 0.1 : 0.01);
        }
        public double ShowAt(double now) => now - offset - Delay; public bool Ready => has;
    }

    /// <summary>核对别人报来的位置：按一段时间内的总路程看，不会因为包挤在一起误判。</summary>
    public sealed class SpeedCheck
    {
        private readonly float limit, slack; private double credit; private Snap last; private bool has; public int Refused;
        public SpeedCheck(float metersPerSecond, float slackMeters) { limit = metersPerSecond; slack = slackMeters; credit = slackMeters; }
        /// <summary>房主让他瞬移时先调用。</summary>
        public void Allow() => has = false;
        /// <summary>他说明过的瞬移：从新位置重新算起。</summary>
        public void MoveTo(Snap p, double now) { last = p; last.T = now; has = true; credit = slack; Since = double.NaN; }
        /// <summary>从什么时候开始连续超速，NaN 表示正常。</summary>
        public double Since { get; private set; } = double.NaN;
        public bool Accept(Snap p, double now)
        {
            if (!has) { last = p; last.T = now; has = true; credit = slack; return true; }
            credit = Math.Min(slack + limit, credit + (now - last.T) * limit); last.T = now; float dx = p.X - last.X, dz = p.Z - last.Z, d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d > credit) { Refused++; if (double.IsNaN(Since)) Since = now; return false; } credit -= d; last = p; last.T = now; Since = double.NaN; return true;
        }
    }

    /// <summary>限流：每秒最多多少次，允许短时间攒一点。</summary>
    public sealed class Rate
    {
        private readonly double perSecond, burst; private double have, at = double.NaN; public Rate(double perSecond, double burst) { this.perSecond = perSecond; this.burst = have = burst; }
        public bool Take(double now) { if (!double.IsNaN(at)) have = Math.Min(burst, have + (now - at) * perSecond); at = now; if (have < 1) return false; have--; return true; }
    }
}
