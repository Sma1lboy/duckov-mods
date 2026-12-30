using System;

namespace FirstPerson
{
    /// <summary>
    /// 空格翻滚的曲线与数学计算（不依赖游戏，离线单元测试可直接覆盖）。
    /// u ∈ [0, 1] 是原版 CA_Dash 的进度（总时长与原版翻滚一致）；
    /// rebound ∈ [0, 1] 是落地后的短暂回弹余韵。
    /// 镜头绝不整圈翻转，幅度克制不晕；四个方向（前/后/左/右）镜头与枪械动作各自鲜明。
    /// </summary>
    public static class RollCurve
    {
        public struct Pose
        {
            public float CamX, CamY, CamZ;
            public float CamPitch, CamYaw, CamRoll;
            public float GunX, GunY, GunZ;
            public float GunPitch, GunYaw, GunRoll;

            public static Pose Lerp(Pose a, Pose b, float t) => new Pose
            {
                CamX = a.CamX + (b.CamX - a.CamX) * t,
                CamY = a.CamY + (b.CamY - a.CamY) * t,
                CamZ = a.CamZ + (b.CamZ - a.CamZ) * t,
                CamPitch = a.CamPitch + (b.CamPitch - a.CamPitch) * t,
                CamYaw = a.CamYaw + (b.CamYaw - a.CamYaw) * t,
                CamRoll = a.CamRoll + (b.CamRoll - a.CamRoll) * t,
                GunX = a.GunX + (b.GunX - a.GunX) * t,
                GunY = a.GunY + (b.GunY - a.GunY) * t,
                GunZ = a.GunZ + (b.GunZ - a.GunZ) * t,
                GunPitch = a.GunPitch + (b.GunPitch - a.GunPitch) * t,
                GunYaw = a.GunYaw + (b.GunYaw - a.GunYaw) * t,
                GunRoll = a.GunRoll + (b.GunRoll - a.GunRoll) * t,
            };
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        static float Smoother(float t) { t = Clamp01(t); return t * t * t * (t * (t * 6f - 15f) + 10f); }
        static float InvLerp(float a, float b, float v) => Clamp01((v - a) / (b - a));

        /// <summary>
        /// 翻滚进行中（u ∈ [0, 1]）。
        /// right: +1 向右翻滚，-1 向左翻滚；fwd: +1 向前翻滚，-1 向后翻滚。
        /// sickMode: 游戏「晕动症友好模式」打开时，镜头位移与转角压到极小，手部动作保留。
        /// </summary>
        public static Pose Sample(float u, float right, float fwd, bool sickMode)
        {
            u = Clamp01(u);
            float len = (float)Math.Sqrt(right * right + fwd * fwd);
            if (len > 1e-4f) { right /= len; fwd /= len; } else { right = 0f; fwd = 1f; }

            // 三个阶段：起步下沉(0..0.24) -> 随方向倾倒推进(0.24..0.70) -> 蹬地抬身落地(0.70..1.0)
            float enter = Smoother(InvLerp(0f, 0.24f, u));
            float exit = Smoother(InvLerp(0.70f, 1.0f, u));
            float body = enter * (1f - exit);

            // 推进段里的一点自然重心起伏，让动作有重量感
            float apex = (float)Math.Sin(Math.PI * InvLerp(0.10f, 0.90f, u));
            // 枪械比镜头略早收进、落地时顺势往上端起
            float gunEnter = Smoother(InvLerp(0f, 0.18f, u));
            float gunExit = Smoother(InvLerp(0.68f, 1.0f, u));
            float tuck = gunEnter * (1f - gunExit);

            // 落地末端（u = 0.84..1.0）带出抬头/抬枪的回弹起势，和 Rebound(0) 精确连续
            float landUp = Smoother(InvLerp(0.84f, 1.0f, u));

            float wF = Math.Max(0f, fwd);
            float wB = Math.Max(0f, -fwd);
            float wR = Math.Max(0f, right);
            float wL = Math.Max(0f, -right);

            // --- 镜头动作（幅度克制：俯仰 <= 15°、侧倾 <= 14°、下沉 <= 0.36m，绝不整圈翻转） ---
            float drop = -(0.35f * wF + 0.26f * wB + 0.30f * (wL + wR)) / Math.Max(1f, wF + wB + wL + wR);
            float camY = drop * body + 0.022f * landUp;
            float camX = (0.085f * wR - 0.085f * wL) * body;
            float camZ = (0.055f * wF - 0.065f * wB) * body;

            // Unity 左手系：+Pitch 低头，-Pitch 抬头；+Roll 逆时针（头向左歪），-Roll 顺时针（头向右歪）
            float camPitch = (12.5f * wF - 7.5f * wB + 4.5f * (wL + wR)) * body
                             + (2.5f * wF - 1.5f * wB) * apex * (1f - exit)
                             - 1.8f * landUp;
            float camRoll = (13.5f * wL - 13.5f * wR - 5.5f * wF + 3.5f * wB) * body;
            float camYaw = (-3.0f * wL + 3.0f * wR) * apex * (1f - exit);

            // --- 手与枪动作（收近胸口、随方向偏转、落地端起） ---
            float gunX = (-0.065f * wF + 0.025f * wB + 0.085f * wL - 0.095f * wR) * tuck;
            float gunY = (-0.135f * wF - 0.085f * wB - 0.115f * wL - 0.125f * wR) * tuck + 0.016f * landUp;
            float gunZ = (-0.130f * wF - 0.155f * wB - 0.110f * wL - 0.110f * wR) * tuck;

            float gunPitch = (22f * wF - 13f * wB + 11f * wL + 13f * wR) * tuck - 2.6f * landUp;
            float gunYaw = (-20f * wF + 7f * wB - 18f * wL + 20f * wR) * tuck;
            float gunRoll = (20f * wF - 10f * wB + 25f * wL - 25f * wR) * tuck;

            return ScaleForSickMode(new Pose
            {
                CamX = camX, CamY = camY, CamZ = camZ,
                CamPitch = camPitch, CamYaw = camYaw, CamRoll = camRoll,
                GunX = gunX * 0.72f, GunY = gunY * 0.58f, GunZ = gunZ * 0.55f,
                GunPitch = gunPitch * 0.55f, GunYaw = gunYaw * 0.75f, GunRoll = gunRoll * 0.75f
            }, sickMode);
        }

        /// <summary>
        /// 落地回弹收尾（t ∈ [0, 1]，约 0.16 秒）：从 Sample(1.0) 的抬升顶点阻尼回正到 0，零跳变。
        /// </summary>
        public static Pose Rebound(float t, bool sickMode)
        {
            t = Clamp01(t);
            float env = 1f - Smoother(t);
            float wave = (float)Math.Cos(t * Math.PI * 1.15f) * env;
            float settle = (float)Math.Max(-0.22, wave);

            return ScaleForSickMode(new Pose
            {
                CamY = 0.022f * settle,
                CamPitch = -1.8f * settle,
                GunY = 0.016f * 0.58f * settle,
                GunPitch = -2.6f * 0.55f * settle,
            }, sickMode);
        }

        static Pose ScaleForSickMode(Pose p, bool sickMode)
        {
            if (!sickMode) return p;
            const float cp = 0.14f, cr = 0.12f, gp = 0.83f;
            p.CamX *= cp; p.CamY *= cp; p.CamZ *= cp;
            p.CamPitch *= cr; p.CamYaw *= cr; p.CamRoll *= cr;
            p.GunX *= gp; p.GunY *= gp; p.GunZ *= gp;
            p.GunPitch *= gp; p.GunYaw *= gp; p.GunRoll *= gp;
            return p;
        }
    }
}
