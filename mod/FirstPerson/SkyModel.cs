using System;

namespace FirstPerson
{
    /// <summary>
    /// 纯数据与色彩计算层：把游戏里的时间、天气、环境光、太阳光、雾色，平滑算成一整套卡通低多边形天空参数。
    /// 不依赖 Unity 运行时对象，可以直接在规则单元测试里跑完所有时段、天气和过渡边界。
    /// </summary>
    internal static class SkyModel
    {
        internal struct RGB
        {
            public float R, G, B;
            public RGB(float r, float g, float b) { R = r; G = g; B = b; }
            public float Luma => R * 0.299f + G * 0.587f + B * 0.114f;
            public float Max => Math.Max(R, Math.Max(G, B));
            public static RGB operator +(RGB a, RGB b) => new RGB(a.R + b.R, a.G + b.G, a.B + b.B);
            public static RGB operator *(RGB a, float s) => new RGB(a.R * s, a.G * s, a.B * s);
            public static RGB operator *(RGB a, RGB b) => new RGB(a.R * b.R, a.G * b.G, a.B * b.B);
            public static RGB Lerp(RGB a, RGB b, float t)
            {
                t = Clamp01(t);
                return new RGB(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
            }
            public RGB Clamp(float lo, float hi) => new RGB(ClampF(R, lo, hi), ClampF(G, lo, hi), ClampF(B, lo, hi));
            public RGB SoftCap(float knee = 1.15f)
            {
                float m = Max;
                if (m <= knee || m <= 1e-4f) return Clamp(0f, knee);
                float s = (knee + (m - knee) / (1f + (m - knee))) / m;
                return new RGB(R * s, G * s, B * s).Clamp(0f, knee + 0.6f);
            }
        }

        internal struct Vec3
        {
            public float X, Y, Z;
            public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
            public float Mag => (float)Math.Sqrt(X * X + Y * Y + Z * Z);
            public Vec3 Norm()
            {
                float m = Mag;
                return m > 1e-5f ? new Vec3(X / m, Y / m, Z / m) : new Vec3(0f, 1f, 0f);
            }
            public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static Vec3 LerpNorm(Vec3 a, Vec3 b, float t)
            {
                t = Clamp01(t);
                return new Vec3(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t).Norm();
            }
        }

        internal enum WeatherKind
        {
            Sunny = 0,
            Cloudy = 1,
            Rainy = 2,
            Snow = 3,
            StormI = 4,
            StormII = 5
        }

        internal struct Input
        {
            public float Hour;
            public float MorningStart;
            public float DuskStart;
            public float NightStart;
            public WeatherKind Weather;
            public bool HasSunLight;
            public Vec3 SunLightToSky;
            public RGB SunLightColor;
            public float SunLightIntensity;
            public bool HasAmbient;
            public RGB AmbientSky;
            public RGB AmbientEquator;
            public RGB AmbientGround;
            public bool HasFogColor;
            public RGB FogColor;
        }

        internal struct State
        {
            public RGB Zenith;
            public RGB MidSky;
            public RGB Horizon;
            public RGB BelowHorizon;
            public RGB HorizonMist;
            public RGB SunCoreColor;      // 太阳炽白中心
            public RGB SunEdgeColor;      // 太阳暖金外缘
            public RGB SunGlowColor;      // 紧致暖白光晕（不发绿）
            public RGB MoonColor;
            public RGB MoonGlowColor;
            public RGB CloudLit;          // 低多边形受光顶面
            public RGB CloudMid;          // 低多边形侧过渡面
            public RGB CloudShade;        // 低多边形清透冷调云底
            public RGB CloudRim;          // 太阳/风暴边缘高光
            public Vec3 SunDir;
            public Vec3 MoonDir;
            public float SunVisibility;   // 太阳圆盘可见度（阴/雨/风暴严格为 0）
            public float SunGlowVis;      // 太阳方向柔光可见度（阴天仍可有一丝方向亮感）
            public float MoonVisibility;
            public float StarVisibility;
            public float CloudCoverage;   // 晴天积云比例
            public float CanopyCoverage;  // 阴/雨/风暴的厚重层云幕布比例（晴天为 0）
            public float CloudSoftness;
            public float WindSpeed;
            public float Storminess;
            public float StormFlash;
            public float NightWeight;
            public float DuskWeight;
            public float Overcast;
        }

        internal class Smoother
        {
            public bool Ready;
            public State Current;
            float wCloudy, wRain, wSnow, wStorm1, wStorm2;
            float flashTimer, flashVal;

            public void Reset()
            {
                Ready = false;
                wCloudy = wRain = wSnow = wStorm1 = wStorm2 = 0f;
                flashTimer = 2.5f;
                flashVal = 0f;
            }

            public State Step(Input inp, float dt, bool snap = false)
            {
                dt = ClampF(dt, 0f, 0.25f);
                float alphaW = snap || !Ready ? 1f : 1f - (float)Math.Exp(-dt * 1.4f);
                float alphaC = snap || !Ready ? 1f : 1f - (float)Math.Exp(-dt * 2.4f);
                float alphaD = snap || !Ready ? 1f : 1f - (float)Math.Exp(-dt * 3.0f);

                wCloudy = LerpF(wCloudy, inp.Weather == WeatherKind.Cloudy ? 1f : 0f, alphaW);
                wRain = LerpF(wRain, inp.Weather == WeatherKind.Rainy ? 1f : 0f, alphaW);
                wSnow = LerpF(wSnow, inp.Weather == WeatherKind.Snow ? 1f : 0f, alphaW);
                wStorm1 = LerpF(wStorm1, inp.Weather == WeatherKind.StormI ? 1f : 0f, alphaW);
                wStorm2 = LerpF(wStorm2, inp.Weather == WeatherKind.StormII ? 1f : 0f, alphaW);

                if (wStorm2 > 0.35f && !snap)
                {
                    flashTimer -= dt;
                    if (flashTimer <= 0f)
                    {
                        flashVal = 0.50f + 0.35f * (float)Math.Abs(Math.Sin(inp.Hour * 97.3f + flashTimer * 13.7f));
                        flashTimer = 3.8f + 4.2f * (float)Math.Abs(Math.Sin(inp.Hour * 41.1f + 1.3f));
                    }
                    flashVal = Math.Max(0f, flashVal - dt * 2.8f);
                }
                else
                {
                    flashVal = 0f;
                }

                State target = Evaluate(inp, wCloudy, wRain, wSnow, wStorm1, wStorm2, flashVal * wStorm2);
                if (snap || !Ready)
                {
                    Current = target;
                    Ready = true;
                    return Current;
                }

                Current.Zenith = RGB.Lerp(Current.Zenith, target.Zenith, alphaC);
                Current.MidSky = RGB.Lerp(Current.MidSky, target.MidSky, alphaC);
                Current.Horizon = RGB.Lerp(Current.Horizon, target.Horizon, alphaC);
                Current.BelowHorizon = RGB.Lerp(Current.BelowHorizon, target.BelowHorizon, alphaC);
                Current.HorizonMist = RGB.Lerp(Current.HorizonMist, target.HorizonMist, alphaC);
                Current.SunCoreColor = RGB.Lerp(Current.SunCoreColor, target.SunCoreColor, alphaC);
                Current.SunEdgeColor = RGB.Lerp(Current.SunEdgeColor, target.SunEdgeColor, alphaC);
                Current.SunGlowColor = RGB.Lerp(Current.SunGlowColor, target.SunGlowColor, alphaC);
                Current.MoonColor = RGB.Lerp(Current.MoonColor, target.MoonColor, alphaC);
                Current.MoonGlowColor = RGB.Lerp(Current.MoonGlowColor, target.MoonGlowColor, alphaC);
                Current.CloudLit = RGB.Lerp(Current.CloudLit, target.CloudLit, alphaC);
                Current.CloudMid = RGB.Lerp(Current.CloudMid, target.CloudMid, alphaC);
                Current.CloudShade = RGB.Lerp(Current.CloudShade, target.CloudShade, alphaC);
                Current.CloudRim = RGB.Lerp(Current.CloudRim, target.CloudRim, alphaC);
                Current.SunDir = Vec3.LerpNorm(Current.SunDir, target.SunDir, alphaD);
                Current.MoonDir = Vec3.LerpNorm(Current.MoonDir, target.MoonDir, alphaD);
                Current.SunVisibility = LerpF(Current.SunVisibility, target.SunVisibility, alphaC);
                Current.SunGlowVis = LerpF(Current.SunGlowVis, target.SunGlowVis, alphaC);
                Current.MoonVisibility = LerpF(Current.MoonVisibility, target.MoonVisibility, alphaC);
                Current.StarVisibility = LerpF(Current.StarVisibility, target.StarVisibility, alphaC);
                Current.CloudCoverage = LerpF(Current.CloudCoverage, target.CloudCoverage, alphaW);
                Current.CanopyCoverage = LerpF(Current.CanopyCoverage, target.CanopyCoverage, alphaW);
                Current.CloudSoftness = LerpF(Current.CloudSoftness, target.CloudSoftness, alphaW);
                Current.WindSpeed = LerpF(Current.WindSpeed, target.WindSpeed, alphaW);
                Current.Storminess = LerpF(Current.Storminess, target.Storminess, alphaW);
                Current.StormFlash = target.StormFlash;
                Current.NightWeight = LerpF(Current.NightWeight, target.NightWeight, alphaC);
                Current.DuskWeight = LerpF(Current.DuskWeight, target.DuskWeight, alphaC);
                Current.Overcast = LerpF(Current.Overcast, target.Overcast, alphaW);
                return Current;
            }
        }

        internal static State Evaluate(Input inp, float wCloudy, float wRain, float wSnow, float wStorm1, float wStorm2, float stormFlash)
        {
            float hour = ((inp.Hour % 24f) + 24f) % 24f;
            float morning = inp.MorningStart > 0.1f ? inp.MorningStart : 5f;
            float dusk = inp.DuskStart > morning + 1f ? inp.DuskStart : 16f;
            float night = inp.NightStart > dusk + 0.5f ? inp.NightStart : 19f;

            // 1. 连续平滑的时段权重
            float dawnCenter = morning + 0.9f;
            float duskCenter = (dusk + night) * 0.5f;

            float wDawn = Bell(hour, morning - 0.8f, dawnCenter, morning + 2.6f);
            float wDusk = Bell(hour, dusk - 0.7f, duskCenter, night + 0.7f);

            float dayIn = SmoothStep(morning + 0.4f, morning + 2.4f, hour);
            float dayOut = 1f - SmoothStep(dusk - 0.4f, duskCenter + 0.6f, hour);
            float wDay = Clamp01(dayIn * dayOut);

            float nightAfterDusk = SmoothStep(duskCenter + 0.2f, night + 0.6f, hour);
            float nightBeforeDawn = 1f - SmoothStep(morning - 0.6f, dawnCenter + 0.4f, hour);
            float wNight = Clamp01(Math.Max(nightAfterDusk, nightBeforeDawn));

            float sumT = Math.Max(0.0001f, wDawn + wDay + wDusk + wNight);
            wDawn /= sumT; wDay /= sumT; wDusk /= sumT; wNight /= sumT;

            // 2. 鸭科夫卡通低多边形调色盘：
            // 天顶压深一点钴蓝（既像风之杖/看火人一样通透，又让顶部白色时钟与罗盘字清晰锐利）
            var dayZen = new RGB(0.09f, 0.33f, 0.76f);
            var dayMid = new RGB(0.28f, 0.61f, 0.92f);
            var dayHor = new RGB(0.72f, 0.85f, 0.93f);
            var dayLow = new RGB(0.50f, 0.60f, 0.64f);

            var dawnZen = new RGB(0.14f, 0.28f, 0.60f);
            var dawnMid = new RGB(0.54f, 0.50f, 0.70f);
            var dawnHor = new RGB(0.98f, 0.72f, 0.50f);
            var dawnLow = new RGB(0.52f, 0.44f, 0.48f);

            var duskZen = new RGB(0.11f, 0.19f, 0.46f);
            var duskMid = new RGB(0.54f, 0.33f, 0.48f);
            var duskHor = new RGB(1.02f, 0.56f, 0.28f);
            var duskLow = new RGB(0.48f, 0.34f, 0.32f);

            var nightZen = new RGB(0.015f, 0.032f, 0.100f);
            var nightMid = new RGB(0.040f, 0.074f, 0.168f);
            var nightHor = new RGB(0.088f, 0.132f, 0.220f);
            var nightLow = new RGB(0.048f, 0.068f, 0.112f);

            RGB zen = dayZen * wDay + dawnZen * wDawn + duskZen * wDusk + nightZen * wNight;
            RGB mid = dayMid * wDay + dawnMid * wDawn + duskMid * wDusk + nightMid * wNight;
            RGB hor = dayHor * wDay + dawnHor * wDawn + duskHor * wDusk + nightHor * wNight;
            RGB low = dayLow * wDay + dawnLow * wDawn + duskLow * wDusk + nightLow * wNight;

            // 三阶低多边形云色（亮顶 / 中侧面 / 清透冷底），拉出 30% 立体切面反差，彻底告别纸片感！
            RGB cLit = new RGB(1.18f, 1.15f, 1.07f) * wDay
                     + new RGB(1.16f, 0.88f, 0.64f) * wDawn
                     + new RGB(1.24f, 0.78f, 0.42f) * wDusk
                     + new RGB(0.24f, 0.34f, 0.54f) * wNight;
            RGB cMid = new RGB(0.92f, 0.95f, 1.00f) * wDay
                     + new RGB(0.86f, 0.70f, 0.72f) * wDawn
                     + new RGB(0.84f, 0.52f, 0.52f) * wDusk
                     + new RGB(0.14f, 0.20f, 0.35f) * wNight;
            RGB cShd = new RGB(0.58f, 0.70f, 0.88f) * wDay
                     + new RGB(0.46f, 0.42f, 0.62f) * wDawn
                     + new RGB(0.42f, 0.28f, 0.48f) * wDusk
                     + new RGB(0.07f, 0.11f, 0.22f) * wNight;
            RGB cRim = new RGB(1.38f, 1.32f, 1.16f) * wDay
                     + new RGB(1.36f, 0.96f, 0.56f) * wDawn
                     + new RGB(1.48f, 0.90f, 0.38f) * wDusk
                     + new RGB(0.48f, 0.62f, 0.88f) * wNight;

            // 3. 吸收游戏当前场景的环境光（白天轻度借色调，夜晚压低避免把星空冲亮）
            if (inp.HasAmbient)
            {
                var aSky = inp.AmbientSky.SoftCap(1.0f);
                var aEq = inp.AmbientEquator.SoftCap(1.0f);
                var aGnd = inp.AmbientGround.SoftCap(0.95f);
                float ambW = LerpF(0.20f, 0.05f, wNight);
                if (aSky.Max > 0.02f)
                {
                    zen = RGB.Lerp(zen, RGB.Lerp(zen, aSky, 0.50f), ambW);
                    mid = RGB.Lerp(mid, RGB.Lerp(mid, aEq.Max > 0.02f ? aEq : aSky, 0.50f), ambW);
                }
                if (aGnd.Max > 0.02f)
                {
                    low = RGB.Lerp(low, aGnd, LerpF(0.32f, 0.12f, wNight));
                }
            }

            // 4. 天气调制（阴、雨、雪、风暴 I / II 视觉层次彻底拉开）
            float dayBright = ClampF(1f - wNight * 0.72f, 0.25f, 1f);
            float storminess = Clamp01(wStorm1 * 0.80f + wStorm2 * 1.0f);
            float overcast = Clamp01(wCloudy * 0.68f + wRain * 0.94f + wSnow * 0.78f + storminess * 0.98f);

            // 阴天：真正的银灰蓝多云阴天，去饱和、云层大面积覆盖
            if (wCloudy > 0.001f)
            {
                float k = wCloudy * 0.76f;
                zen = RGB.Lerp(zen, new RGB(0.36f, 0.43f, 0.52f) * dayBright, k);
                mid = RGB.Lerp(mid, new RGB(0.54f, 0.60f, 0.67f) * dayBright, k);
                hor = RGB.Lerp(hor, new RGB(0.70f, 0.74f, 0.78f) * dayBright, k);
                cLit = RGB.Lerp(cLit, new RGB(0.92f, 0.94f, 0.97f) * dayBright, k);
                cMid = RGB.Lerp(cMid, new RGB(0.74f, 0.78f, 0.84f) * dayBright, k);
                cShd = RGB.Lerp(cShd, new RGB(0.48f, 0.54f, 0.64f) * dayBright, k);
            }

            // 下雨：厚重压低的青灰雨云幕布，地平线带薄雨雾，不发黑、绝不露太阳
            if (wRain > 0.001f)
            {
                float k = wRain * 0.88f;
                zen = RGB.Lerp(zen, new RGB(0.24f, 0.30f, 0.38f) * dayBright, k);
                mid = RGB.Lerp(mid, new RGB(0.38f, 0.44f, 0.51f) * dayBright, k);
                hor = RGB.Lerp(hor, new RGB(0.54f, 0.60f, 0.65f) * dayBright, k);
                low = RGB.Lerp(low, new RGB(0.40f, 0.46f, 0.50f) * dayBright, k);
                cLit = RGB.Lerp(cLit, new RGB(0.64f, 0.70f, 0.76f) * dayBright, k);
                cMid = RGB.Lerp(cMid, new RGB(0.46f, 0.52f, 0.60f) * dayBright, k);
                cShd = RGB.Lerp(cShd, new RGB(0.28f, 0.34f, 0.43f) * dayBright, k);
                cRim = RGB.Lerp(cRim, new RGB(0.72f, 0.78f, 0.84f) * dayBright, k);
            }

            // 下雪：冷银灰白雾天
            if (wSnow > 0.001f)
            {
                float k = wSnow * 0.80f;
                zen = RGB.Lerp(zen, new RGB(0.44f, 0.52f, 0.62f) * dayBright, k);
                mid = RGB.Lerp(mid, new RGB(0.66f, 0.72f, 0.80f) * dayBright, k);
                hor = RGB.Lerp(hor, new RGB(0.82f, 0.86f, 0.90f) * dayBright, k);
                cLit = RGB.Lerp(cLit, new RGB(0.94f, 0.96f, 1.00f) * dayBright, k);
                cMid = RGB.Lerp(cMid, new RGB(0.76f, 0.81f, 0.88f) * dayBright, k);
                cShd = RGB.Lerp(cShd, new RGB(0.54f, 0.60f, 0.70f) * dayBright, k);
            }

            // 风暴 I / II：地平线无缝贴合鸭科夫暖紫红/酒红风暴雾，向上过渡到深邃紫罗兰天顶；云带发光紫红边光，绝不压成黑团！
            if (storminess > 0.001f)
            {
                float sDay = ClampF(1f - wNight * 0.38f, 0.58f, 1f);
                float deep = Clamp01(wStorm2);
                var stZen = RGB.Lerp(new RGB(0.20f, 0.09f, 0.30f), new RGB(0.14f, 0.05f, 0.25f), deep) * sDay;
                var stMid = RGB.Lerp(new RGB(0.44f, 0.22f, 0.48f), new RGB(0.38f, 0.14f, 0.44f), deep) * sDay;
                // 暖酒红/玫瑰紫地平线，直接衔接到树线处的游戏风暴雾
                var stHor = RGB.Lerp(new RGB(0.62f, 0.34f, 0.52f), new RGB(0.62f, 0.24f, 0.48f), deep) * sDay;
                var stLow = RGB.Lerp(new RGB(0.36f, 0.19f, 0.32f), new RGB(0.34f, 0.14f, 0.28f), deep) * sDay;

                // 风暴云拉开明暗反差：暗紫云心 + 妖异高亮紫红受光顶/云底边缘
                var stCLit = RGB.Lerp(new RGB(0.74f, 0.44f, 0.76f), new RGB(0.70f, 0.34f, 0.74f), deep) * sDay;
                var stCMid = RGB.Lerp(new RGB(0.48f, 0.25f, 0.54f), new RGB(0.42f, 0.18f, 0.50f), deep) * sDay;
                var stCShd = RGB.Lerp(new RGB(0.28f, 0.14f, 0.38f), new RGB(0.24f, 0.10f, 0.34f), deep) * sDay;
                var stCRim = RGB.Lerp(new RGB(0.90f, 0.48f, 0.90f), new RGB(0.96f, 0.44f, 0.94f), deep) * sDay;

                float k = Clamp01(storminess * 0.95f);
                zen = RGB.Lerp(zen, stZen, k);
                mid = RGB.Lerp(mid, stMid, k);
                hor = RGB.Lerp(hor, stHor, k);
                low = RGB.Lerp(low, stLow, k);
                cLit = RGB.Lerp(cLit, stCLit, k);
                cMid = RGB.Lerp(cMid, stCMid, k);
                cShd = RGB.Lerp(cShd, stCShd, k);
                cRim = RGB.Lerp(cRim, stCRim, k);

                if (stormFlash > 0.001f)
                {
                    var flashTint = new RGB(0.94f, 0.72f, 1.12f);
                    mid = RGB.Lerp(mid, flashTint, stormFlash * 0.22f);
                    cRim = RGB.Lerp(cRim, flashTint, stormFlash * 0.48f);
                    cLit = RGB.Lerp(cLit, flashTint, stormFlash * 0.28f);
                }
            }

            // 5. 地平线与远处雾 / SunFog 无缝衔接（在风暴和晴天都精准融合树线雾色）
            RGB mist = hor;
            if (inp.HasFogColor && inp.FogColor.Max > 0.015f)
            {
                var fog = inp.FogColor.SoftCap(1.02f);
                float fogBlend = LerpF(0.55f, 0.76f, overcast);
                mist = RGB.Lerp(hor, fog, fogBlend);
                hor = RGB.Lerp(hor, mist, 0.68f);
                low = RGB.Lerp(low, mist * 0.78f, 0.62f);
            }

            // 6. 太阳与月亮沿同一东升西落黄道弧运动（白天太阳划过天空，夜晚弯月在同一片天域升起！）
            float sunAzRad = -1.0f;
            float lightElevRad = 0.78f;
            if (inp.HasSunLight)
            {
                var ld = inp.SunLightToSky.Norm();
                float horiz = (float)Math.Sqrt(ld.X * ld.X + ld.Z * ld.Z);
                if (horiz > 0.05f) sunAzRad = (float)Math.Atan2(ld.X, ld.Z);
                lightElevRad = (float)Math.Asin(ClampF(ld.Y, -0.95f, 0.95f));
            }

            float daySpan = Math.Max(4f, night - morning);
            float dayProg = (hour - morning) / daySpan;
            float sunArcSin = (float)Math.Sin(ClampF(dayProg, -0.15f, 1.15f) * Math.PI);
            // 正午略微控制在 42°~54° 仰角，既大气又不死压在顶部罗盘文字上
            float peakElev = Math.Max(0.58f, Math.Min(0.86f, lightElevRad * 0.86f));
            float arcElev = LerpF(-0.08f, peakElev, Clamp01(sunArcSin));
            if (dayProg < 0f || dayProg > 1f) arcElev = -0.18f;
            float azShift = (ClampF(dayProg, 0f, 1f) - 0.5f) * 1.25f;
            var sunDir = DirFromAzElev(sunAzRad + azShift, arcElev);

            // 月亮沿同一片天空东升西落（夜半 23h~2h 正在画面前方优雅高悬）
            float nightSpan = 24f - daySpan;
            float nightHours = hour >= night ? hour - night : hour + (24f - night);
            float nightProg = ClampF(nightHours / Math.Max(2f, nightSpan), 0f, 1f);
            float moonElev = LerpF(0.22f, 0.58f, (float)Math.Sin(nightProg * Math.PI));
            float moonAz = sunAzRad + (nightProg - 0.5f) * 0.78f;
            var moonDir = DirFromAzElev(moonAz, moonElev);

            // 太阳本体严格只在晴天出现（阴天、下雨、下雪、风暴 I/II 绝不露出硬边太阳圆盘！）
            float sunAbove = SmoothStep(-0.04f, 0.08f, sunDir.Y);
            float weatherDiscBlock = (1f - SmoothStep(0.15f, 0.50f, wCloudy))
                                   * (1f - SmoothStep(0.05f, 0.30f, wRain))
                                   * (1f - SmoothStep(0.08f, 0.35f, wSnow))
                                   * (1f - SmoothStep(0.05f, 0.30f, storminess));
            float sunVis = Clamp01(sunAbove * (1f - wNight * 0.96f) * weatherDiscBlock);
            float sunGlowVis = Clamp01(sunAbove * (1f - wNight * 0.95f) * (1f - wRain * 0.92f) * (1f - storminess * 0.96f) * (1f - wCloudy * 0.68f));

            float moonBlock = (1f - SmoothStep(0.10f, 0.45f, wRain)) * (1f - SmoothStep(0.08f, 0.38f, storminess)) * (1f - wCloudy * 0.60f);
            float moonVis = Clamp01(SmoothStep(0.18f, 0.72f, wNight) * moonBlock);
            float starVis = Clamp01(SmoothStep(0.32f, 0.82f, wNight) * (1f - overcast * 0.94f));

            // 炽白发光太阳核心 + 暖金外缘 + 清透不发绿的紧致光晕
            RGB sunCore = new RGB(3.20f, 3.05f, 2.65f) * wDay
                        + new RGB(3.00f, 2.15f, 1.40f) * wDawn
                        + new RGB(3.20f, 1.80f, 0.90f) * wDusk
                        + new RGB(1.20f, 0.80f, 0.50f) * wNight;
            RGB sunEdge = new RGB(2.15f, 1.82f, 1.12f) * wDay
                        + new RGB(2.10f, 1.24f, 0.66f) * wDawn
                        + new RGB(2.35f, 1.05f, 0.42f) * wDusk
                        + new RGB(0.85f, 0.52f, 0.30f) * wNight;
            // 白天光晕用干净暖白（高蓝通道），绝不把蓝天染成浑浊黄绿色！
            RGB sunGlow = new RGB(1.12f, 1.08f, 1.00f) * wDay
                        + new RGB(1.26f, 0.82f, 0.52f) * wDawn
                        + new RGB(1.48f, 0.72f, 0.30f) * wDusk
                        + new RGB(0.36f, 0.28f, 0.24f) * wNight;

            var moonCol = new RGB(2.05f, 2.08f, 2.20f);
            var moonGlow = new RGB(0.42f, 0.58f, 0.92f);

            // 晴天 36% 舒展低多边形积云；阴/雨/风暴激活厚重多层幕布云（CanopyCoverage）
            float coverage = ClampF(0.36f + wCloudy * 0.44f + wRain * 0.58f + wSnow * 0.50f + storminess * 0.62f, 0.30f, 0.99f);
            float canopy = Clamp01(wCloudy * 0.65f + wRain * 0.96f + wSnow * 0.82f + storminess * 1.00f);
            float softness = Clamp01(wCloudy * 0.40f + wRain * 0.78f + wSnow * 0.58f + storminess * 0.92f);
            float wind = 0.42f + wCloudy * 0.32f + wRain * 1.05f + wSnow * 0.48f + storminess * 2.20f;

            return new State
            {
                Zenith = zen.Clamp(0f, 1.4f),
                MidSky = mid.Clamp(0f, 1.4f),
                Horizon = hor.Clamp(0f, 1.4f),
                BelowHorizon = low.Clamp(0f, 1.4f),
                HorizonMist = mist.Clamp(0f, 1.4f),
                SunCoreColor = sunCore.Clamp(0f, 4.0f),
                SunEdgeColor = sunEdge.Clamp(0f, 3.0f),
                SunGlowColor = sunGlow.Clamp(0f, 1.8f),
                MoonColor = moonCol,
                MoonGlowColor = moonGlow,
                CloudLit = cLit.Clamp(0f, 1.6f),
                CloudMid = cMid.Clamp(0f, 1.35f),
                CloudShade = cShd.Clamp(0f, 1.15f),
                CloudRim = cRim.Clamp(0f, 1.9f),
                SunDir = sunDir,
                MoonDir = moonDir,
                SunVisibility = sunVis,
                SunGlowVis = sunGlowVis,
                MoonVisibility = moonVis,
                StarVisibility = starVis,
                CloudCoverage = coverage,
                CanopyCoverage = canopy,
                CloudSoftness = softness,
                WindSpeed = wind,
                Storminess = storminess,
                StormFlash = stormFlash,
                NightWeight = wNight,
                DuskWeight = Clamp01(wDusk + wDawn * 0.85f),
                Overcast = overcast
            };
        }

        internal static bool IsIndoorSceneName(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;
            string s = sceneName.ToLowerInvariant();
            return s.Contains("cave")
                || s.Contains("underground")
                || s.Contains("cellar")
                || s.Contains("indoor")
                || s.Contains("coldstorage")
                || s.Contains("shootingrange")
                || s.Contains("jlab")
                || s.Contains("stormzone_b1")
                || s.Contains("stormzone_b2")
                || s.Contains("stormzone_b3")
                || s.Contains("stormzone_b4")
                || s.Contains("_sub_");
        }

        static Vec3 DirFromAzElev(float azRad, float elevRad)
        {
            float c = (float)Math.Cos(elevRad);
            return new Vec3((float)Math.Sin(azRad) * c, (float)Math.Sin(elevRad), (float)Math.Cos(azRad) * c).Norm();
        }

        static float Bell(float x, float a, float peak, float b)
        {
            if (x <= a || x >= b) return 0f;
            if (x < peak) return SmoothStep(a, peak, x);
            return 1f - SmoothStep(peak, b, x);
        }

        internal static float SmoothStep(float a, float b, float x)
        {
            if (Math.Abs(b - a) < 1e-5f) return x >= b ? 1f : 0f;
            float t = Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        internal static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        internal static float ClampF(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        internal static float LerpF(float a, float b, float t) => a + (b - a) * Clamp01(t);
    }
}
