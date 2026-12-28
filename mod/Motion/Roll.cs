using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace Motion
{
    /// <summary>滚动的数字。先快后慢，到点必停在准数上，不会冲过头。改目标时从现在显示的数接着滚。滚动时不产生垃圾。</summary>
    internal sealed class Roll
    {
        private static readonly char[] buffer = new char[64]; private static readonly char comma = CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator is var s && s.Length > 0 ? s[0] : ',';
        private readonly TextMeshProUGUI label; private TextMeshProUGUI[] also = Array.Empty<TextMeshProUGUI>(); private readonly Func<int, string> words; private string before; private readonly bool plus; private float from, to, t = 1, time; private int shown = int.MinValue; private bool live, rough;
        public float Value { get; private set; }

        /// <param name="before">写在数字前面的字。</param><param name="plus">正数带加号。</param><param name="words">自己决定怎么写，比如时间；只在整数变化时调用。</param>
        public Roll(TextMeshProUGUI label, string before = "", bool plus = false, Func<int, string> words = null) { this.label = label; this.before = before; this.plus = plus; this.words = words; }
        /// <summary>同样的字再写到这些标签上，比如数字下面的影子。</summary>
        public Roll Also(params TextMeshProUGUI[] more) { also = more; return this; }
        public Roll Before(string s) { if (s != before) { before = s; shown = int.MinValue; Write(); } return this; }
        public void Set(float v) { from = to = Value = v; t = 1; Write(); }
        public void To(float v, float seconds = 0.45f)
        {
            if (v == to) { if (t >= 1) Write(); return; } if (Calm.On || seconds <= 0) { Set(v); return; }
            from = Value; to = v; t = 0; time = seconds; if (!live) { live = true; Runner.Add(this); }
        }
        internal bool Step(float dt)
        {
            if (label == null) return live = false; if (t < 1) { t = Mathf.Min(1, t + dt / time); float k = 1 - t; Value = t >= 1 ? to : to + (from - to) * k * k * k; Write(); }
            return live = t < 1;
        }
        private void Write()
        {
            int v = Mathf.RoundToInt(Value); if (label == null || v == shown && !(rough && t >= 1)) return; rough = t < 1; shown = v; if (words != null) { Put(before + words(v)); return; }
            if (t >= 1) { string s = Math.Abs((long)v).ToString("N0").Insert(0, before + (v < 0 ? "-" : plus ? "+" : "")); label.text = ""; Put(s); return; } // 停下时写成普通文字，别人读 text 才对
            int end = buffer.Length, i = end; long n = Math.Abs((long)v); int d = 0; do { if (d > 0 && d % 3 == 0) buffer[--i] = comma; buffer[--i] = (char)('0' + n % 10); n /= 10; d++; } while (n > 0);
            if (v < 0) buffer[--i] = '-'; else if (plus) buffer[--i] = '+'; for (int k = Mathf.Min(before.Length, i) - 1; k >= 0; k--) buffer[--i] = before[k];
            label.SetCharArray(buffer, i, end - i); foreach (var l in also) l.SetCharArray(buffer, i, end - i);
        }
        private void Put(string s) { label.text = s; foreach (var l in also) { l.text = ""; l.text = s; } }
    }
}
