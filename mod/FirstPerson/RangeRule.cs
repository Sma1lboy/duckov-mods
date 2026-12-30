using System;

namespace FirstPerson
{
    /// <summary>
    /// 第一人称射程加远的纯算式（不依赖游戏，离线单测可直接覆盖）。
    /// - 第一人称基础（腰射）：1.3 倍。
    /// - 开镜时按镜子光学倍率对数递增，8 倍镜为 2.0 倍，随开镜进度 AdsValue (0..1) 平滑过渡。
    /// - 霰弹枪不加（由调用方排除）。
    /// - 最终射程不超过当前地图敌人启用距离减 5 米（缺省按 100 米计即 95 米），且绝不比原射程短。
    /// </summary>
    public static class RangeRule
    {
        public const float HipMultiplier = 1.3f;
        public const float MaxScopeGain = 0.7f; // 8 倍镜满开镜：1.3 + 0.7 = 2.0 倍
        public const float MinMagnification = 1f;
        public const float MaxMagnification = 12f; // 超过 8 倍的模组镜温和封顶（12x 约 2.14 倍）
        public const float ActiveMargin = 5f;
        public const float DefaultMapActiveDistance = 100f;
        public const float UnknownScopeDefaultMagnification = 1.2f;

        /// <summary>按镜子光学倍率算满开镜倍率：1x=1.30，1.2x=1.36，2x=1.53，2.5x=1.61，4x=1.77，8x=2.00。</summary>
        public static float AdsMultiplier(float magnification)
        {
            if (float.IsNaN(magnification) || float.IsInfinity(magnification) || magnification <= MinMagnification)
                return HipMultiplier;
            float m = Math.Min(magnification, MaxMagnification);
            float t = (float)(Math.Log(m) / Math.Log(8.0));
            return HipMultiplier + MaxScopeGain * t;
        }

        /// <summary>
        /// 未知瞄具的稳妥兜底：优先按瞄具配件自身对 ADSAimDistanceFactor 的正向加成估算倍率，
        /// 无加成或数值异常时退回 1.2x（红点档），结果限制在 [1.2, 8]。
        /// </summary>
        public static float FallbackScopeMagnification(float scopeAimDistanceGain)
        {
            if (float.IsNaN(scopeAimDistanceGain) || float.IsInfinity(scopeAimDistanceGain) || scopeAimDistanceGain <= 0.05f)
                return UnknownScopeDefaultMagnification;
            float est = 1f + scopeAimDistanceGain * 6f;
            if (est < UnknownScopeDefaultMagnification) return UnknownScopeDefaultMagnification;
            if (est > 8f) return 8f;
            return est;
        }

        /// <summary>按原射程、开镜进度 [0..1]、满开镜倍率与当前地图敌人启用距离，算最终射程。</summary>
        public static float Apply(float baseDistance, float adsValue, float adsMultiplier, float mapActiveDistance)
        {
            if (baseDistance <= 0f || float.IsNaN(baseDistance) || float.IsInfinity(baseDistance))
                return baseDistance;
            float a = adsValue < 0f ? 0f : (adsValue > 1f ? 1f : adsValue);
            float targetAds = adsMultiplier < HipMultiplier ? HipMultiplier : adsMultiplier;
            float mult = HipMultiplier + (targetAds - HipMultiplier) * a;
            float boosted = baseDistance * mult;
            float active = mapActiveDistance > 0f && !float.IsNaN(mapActiveDistance) && !float.IsInfinity(mapActiveDistance)
                ? mapActiveDistance
                : DefaultMapActiveDistance;
            float cap = active - ActiveMargin;
            if (boosted > cap) boosted = cap;
            return boosted < baseDistance ? baseDistance : boosted;
        }
    }
}
