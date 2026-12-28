using System;
using Duckov.Options;
using UnityEngine;

namespace Motion
{
    /// <summary>有回弹的弹簧。用解析解推进，帧率高低走出来的轨迹一样。改 To 就换目标，速度保留，所以随时能打断、反向。</summary>
    internal struct Spring
    {
        public float X, V, To; private readonly float w, z;
        /// <param name="hz">每秒晃几下。</param><param name="damp">0 一直晃，1 不回弹。</param>
        public Spring(float x, float hz, float damp) { X = To = x; V = 0; w = hz * Mathf.PI * 2; z = Mathf.Clamp(damp, 0.01f, 0.99f); }
        public Spring(float x, Feel f) : this(x, f.Hz, f.Damp) { }
        public void Step(float dt)
        {
            if (Calm.On) { X = To; V = 0; return; }
            float d = X - To, wd = w * Mathf.Sqrt(1 - z * z), b = (V + z * w * d) / wd, e = Mathf.Exp(-z * w * dt), c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt);
            X = To + e * (d * c + b * s); V = e * ((b * wd - z * w * d) * c - (d * wd + z * w * b) * s);
        }
        public void Set(float x) { X = To = x; V = 0; }
        /// <summary>离目标不到 near，也几乎不动了。</summary>
        public bool Still(float near) => Mathf.Abs(X - To) < near && Mathf.Abs(V) < near * 10;
        /// <summary>换手感，位置和速度不变。</summary>
        public Spring As(Feel f) => new Spring(X, f) { V = V, To = To };
    }

    /// <summary>三种手感，时间是走到目标附近大约要多久。</summary>
    internal readonly struct Feel
    {
        public readonly float Hz, Damp; public Feel(float hz, float damp) { Hz = hz; Damp = damp; }
        /// <summary>按钮和小数字，约 0.2 秒。</summary>
        public static readonly Feel Quick = new Feel(5.2f, 0.52f);
        /// <summary>一行、一张卡片，约 0.3 秒。</summary>
        public static readonly Feel Pop = new Feel(3.3f, 0.66f);
        /// <summary>整块面板、立绘，约 0.4 秒。</summary>
        public static readonly Feel Soft = new Feel(2.4f, 0.72f);
    }

    /// <summary>「减少动效」开关，存在游戏自己的 Options.ES3 里，所有模组读同一份。打开后弹簧直接到位，只留很短的淡入淡出。</summary>
    internal static class Calm
    {
        public const string Key = "ReduceMotion"; private static bool read, on;
        public static bool On { get { if (!read) { read = true; Load(Key); OptionsManager.OnOptionsChanged += Load; } return on; } }
        private static void Load(string key) { if (key != Key) return; try { on = OptionsManager.Load(Key, 0) != 0; } catch (Exception e) { Debug.LogWarning("[Motion] 读不到减少动效开关: " + e.Message); } }
    }
}
