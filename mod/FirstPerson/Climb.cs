using System; using System.Collections.Generic;
namespace FirstPerson
{
    /// <summary>开镜连射的后坐：每发把视线推一段，记着玩家还欠多少没压掉，停火只还这部分。只算数，不依赖游戏。单位是度，上和右为正。</summary>
    public class Climb
    {
        struct Axis
        {
            public float Left, Owe, Big; // 这一发还没推完的；玩家没压掉的（负数是提前多压了一点，留给下一发抵）；最近一发多大
            public void Kick(float d) { Left += d; Big = Math.Max(Big * 0.8f, Math.Abs(d)); }
            /// <summary>玩家自己动了 d。往回压就抵账，提前压最多抵一发半；顺着后坐的方向动，是他自己要看那边，不记。</summary>
            public void Mouse(float d, float side)
            {
                float owe = Owe * side; d *= side; if (d < 0) owe = Math.Max(Math.Min(owe, -1.5f * Big), owe + d); else if (owe < 0) owe = Math.Min(0, owe + d); Owe = owe * side;
            }
        }
        Axis v, h; float speed, side = 1, strayed; public float OweUp => v.Owe; public float OweRight => h.Owe;
        /// <summary>开了一枪：在 time 秒里推完。</summary>
        public void Kick(float up, float right, float time) { v.Kick(up); h.Kick(right); speed = 1 / Math.Max(0.01f, time); if (Math.Abs(h.Owe) < 1e-3f && right != 0) side = Math.Sign(right); strayed = 0; }
        /// <summary>玩家这一格自己转了多少。回正的时候往别处看，就不再拉他。</summary>
        public void Mouse(float up, float right, bool calm) { if (calm) { strayed += Math.Max(0, up) + Math.Max(0, right * Math.Sign(h.Owe)); if (strayed > 0.35f) v.Owe = h.Owe = 0; } v.Mouse(up, 1); if (h.Owe != 0) side = Math.Sign(h.Owe); h.Mouse(right, side); }
        /// <summary>这一格视线该推多少。calm：停火够久，开始回正。</summary>
        public (float up, float right) Step(float dt, bool calm, float rate)
        {
            float k = Math.Min(1, dt * speed), u = Push(ref v, k, dt), r = Push(ref h, k, dt);
            if (calm && v.Left == 0 && h.Left == 0) { float e = 1 - (float)Math.Exp(-rate * dt); if (v.Owe < 0) v.Owe = 0; if (h.Owe * side < 0) h.Owe = 0; float a = v.Owe * e, b = h.Owe * e; v.Owe -= a; h.Owe -= b; u -= a; r -= b; if (v.Owe < 0.002f) v.Owe = 0; if (Math.Abs(h.Owe) < 0.002f) h.Owe = 0; }
            return (u, r);
        }
        static float Push(ref Axis a, float k, float dt) { if (a.Left == 0) return 0; float whole = Math.Max(Math.Abs(a.Left), a.Big) * k, d = Math.Abs(a.Left) <= whole ? a.Left : Math.Sign(a.Left) * whole; a.Left -= d; a.Owe += d; return d; }
        public void Clear() { v = h = default; strayed = 0; }
    }

    /// <summary>每把枪自己的枪线：第几发往上多少、往左右多少，都是倍数，乘上枪和配件自己的后坐数值。每次一样，能练。</summary>
    public static class Route
    {
        // 上：平均是 1。左右：正数往右，1 就是这把枪左右后坐的平均大小
        static readonly Dictionary<int, (float[] up, float[] right)> known = new Dictionary<int, (float[], float[])>
        {
            // AK-103：头几发猛抬，先偏右一点，再大幅甩到左边，又甩回右边
            [238] = (new[] { 0.8f, 1.1f, 1.3f, 1.3f, 1.25f, 1.2f, 1.15f, 1.1f, 1.05f, 1, 1, 0.95f, 0.95f, 0.9f }, new[] { 0.1f, 0.3f, 0.5f, 0.6f, 0.4f, -0.2f, -0.7f, -1.1f, -1.3f, -1.3f, -1.1f, -0.8f, -0.4f, 0, 0.6f, 1.1f, 1.4f, 1.5f, 1.4f, 1.1f, 0.7f, 0.3f, -0.3f, -0.8f, -1.1f, -1.1f, -0.9f, -0.5f, -0.1f, 0.2f }),
            // M7：一路往右上走，十发以后折回左边
            [788] = (new[] { 1.05f, 1.2f, 1.25f, 1.15f, 1.05f, 1, 0.95f, 0.9f, 0.9f, 0.95f }, new[] { 0.15f, 0.3f, 0.45f, 0.6f, 0.75f, 0.75f, 0.7f, 0.55f, 0.35f, 0, -0.35f, -0.6f, -0.8f, -0.8f, -0.7f, -0.4f, 0, 0.3f, 0.5f, 0.5f }),
            // MP5：轻，几乎直着上，小幅左右摆
            [655] = (new[] { 0.7f, 0.85f, 1, 1.05f, 1.05f }, new[] { -0.3f, -0.6f, -0.7f, -0.3f, 0.4f, 0.8f, 0.9f, 0.5f, -0.2f, -0.7f, -0.9f, -0.6f, 0, 0.6f, 0.8f, 0.6f, 0.1f, -0.4f, -0.6f, -0.4f }),
            // M107：一发一跳，左一下右一下，右边重
            [407] = (new[] { 1f }, new[] { 0.9f, -0.5f, 1.1f, -0.4f, 0.8f, -0.7f, 1, -0.5f, 0.9f, -0.6f }),
        };
        static float At(float[] a, int i) => i < a.Length ? a[i] : a[a.Length / 2 + (i - a.Length) % (a.Length - a.Length / 2)];
        public static (float up, float right) At(int gun, int shot)
        {
            if (known.TryGetValue(gun, out var k)) return (At(k.up, shot), At(k.right, shot));
            // 没单独写的枪：由型号定下偏向、摆幅和快慢，同一把枪永远一样
            var r = new Random(gun * 7919 + 17); float lean = (float)r.NextDouble() * 0.5f - 0.25f, turn = 7 + (float)r.NextDouble() * 6, start = (float)(r.NextDouble() * Math.PI * 2), wide = 0.7f + (float)r.NextDouble() * 0.5f;
            return (shot == 0 ? 0.85f : shot < 5 ? 1.15f : 0.97f, lean + wide * (float)Math.Sin(start + shot * Math.PI * 2 / turn));
        }
    }
}
