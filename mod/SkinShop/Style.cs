using UnityEngine;

namespace SkinShop
{
    /// <summary>一个配色的全部长相：钻、金属、玻璃、光。每个配色有自己的性格，不是同一套换个色相。</summary>
    internal class Style
    {
        /// <summary>碎片的五种颜色，占比依次约 36%、22%、14%、8%、20%。最后一种通常是最暗的。</summary>
        public Color[] Shard; public Color Ridge, Flake; public Color[] Fire; public float RidgeGlow, Pulse;
        /// <summary>碎片周围的环境：黑块占多少、亮块多亮、最亮的灯多亮、黑块多黑。</summary>
        public float Dark = 0.26f, White = 1.2f, Hot = 3, Black = 0.02f; public Color Lamp = Color.white, Shade = new Color(0.88f, 0.96f, 1.12f);
        public Color Steel, Brush, Trim, Brass, Polymer, Bare; public float Chrome = 1, Metal = 1, Lift;      // Lift：骨架自己带一点亮，浅色骨架才不会发灰
        public Color Smoke, Glass, Gloss, Glow; public float GlowPower = 0.6f, GlossPower = 1;

        private static Color H(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f); private static Color K(float v) => new Color(v, v * 1.03f, v * 1.09f);
        private static readonly Color[] Rainbow = { new Color(1, 0.16f, 0.05f), new Color(1, 0.55f, 0.08f), new Color(0.35f, 0.95f, 0.7f), new Color(0.12f, 0.4f, 1), new Color(0.5f, 0.15f, 1) };
        /// <summary>顺序和 Palette.All 一致。</summary>
        public static readonly Style[] All =
        {
            // 雷青：深海蓝晶，棱线自己发光，会脉动，像通着电
            new Style { Shard = new[] { H(0x2FB6F2), H(0x0E63C8), H(0xA8F2FF), H(0x0B2F86), H(0x050D26) }, Ridge = H(0x7DF6FF), RidgeGlow = 1.5f, Pulse = 1, Flake = H(0x7FE6FF), Fire = new[] { H(0xFFFFFF), H(0x9FFBFF), H(0x38D8FF), H(0x3B6BFF), H(0x8B45FF) },
                Dark = 0.36f, White = 1.05f, Hot = 4, Black = 0.012f, Shade = new Color(0.4f, 0.8f, 1.6f), Steel = H(0x5D7796), Brush = H(0x4A6080), Trim = H(0xC9E6F5), Brass = H(0xB9D3E6), Polymer = H(0x0A1220), Bare = H(0xC4D2DE), Smoke = new Color(0.01f, 0.03f, 0.07f, 0.34f), Glass = new Color(0.4f, 0.8f, 1, 0.008f), Gloss = H(0xC8F4FF), Glow = H(0x22D4FF), GlowPower = 1.5f },
            // 紫电：紫水晶，深处近黑，镶银
            new Style { Shard = new[] { H(0xA977F5), H(0x6A35D6), H(0xE6D2FF), H(0x3B1390), H(0x12052E) }, Ridge = H(0xE3C8FF), RidgeGlow = 0.55f, Pulse = 0.6f, Flake = H(0xD6B4FF), Fire = new[] { H(0xFF7AE0), H(0xFFB3F0), H(0xE0D0FF), H(0x7A5CFF), H(0x3A2BFF) },
                Dark = 0.34f, White = 1.1f, Hot = 3.6f, Shade = new Color(0.8f, 0.6f, 1.5f), Steel = H(0x6E6684), Brush = H(0x5A5272), Trim = H(0xE4DEF0), Brass = H(0xCBBFE0), Polymer = H(0x120E1C), Bare = H(0xCFC9D8), Smoke = new Color(0.03f, 0.01f, 0.06f, 0.34f), Glass = new Color(0.8f, 0.7f, 1, 0.008f), Gloss = H(0xEADFFF), Glow = H(0x9A4DFF), GlowPower = 1.1f },
            // 赤霆：鸽血红，黑金属，暗处像烧着的炭
            new Style { Shard = new[] { H(0xE8203A), H(0xA00A22), H(0xFF8A70), H(0x5C0312), H(0x1C0106) }, Ridge = H(0xFFB08A), RidgeGlow = 0.6f, Pulse = 0.35f, Flake = H(0xFF8F8F), Fire = new[] { H(0xFFF0C0), H(0xFFC040), H(0xFF7A20), H(0xFF3040), H(0xC01060) },
                Dark = 0.36f, White = 1.15f, Hot = 4, Shade = new Color(1.5f, 0.5f, 0.5f), Lamp = new Color(1, 0.95f, 0.9f), Steel = H(0x3E3A3C), Brush = H(0x2E2A2C), Trim = H(0xD8B48A), Brass = H(0xE0A860), Polymer = H(0x120C0D), Bare = H(0xB8AEA8), Smoke = new Color(0.05f, 0.008f, 0.01f, 0.36f), Glass = new Color(1, 0.7f, 0.7f, 0.008f), Gloss = H(0xFFE4DC), Glow = H(0xFF4A20), GlowPower = 1.1f },
            // 霜白钻：最亮最透，黑块少，火彩全色
            new Style { Shard = new[] { H(0xF6FBFF), H(0xC9E3FF), H(0xE9F4FF), H(0x7FB4F2), H(0x2C4668) }, Ridge = Color.white, RidgeGlow = 0.12f, Flake = Color.white, Fire = Rainbow, Dark = 0.23f, White = 1.35f, Hot = 3.6f, Black = 0.03f, Shade = new Color(0.62f, 0.92f, 1.5f), Steel = H(0xEEF3FA), Brush = H(0xE2E9F2), Chrome = 1.45f, Lift = 0.05f, Trim = K(0.97f), Brass = H(0xF5B85C), Polymer = K(0.075f), Bare = H(0xE8DCCB), Smoke = new Color(0.02f, 0.028f, 0.036f, 0.26f), Glass = new Color(0.8f, 0.9f, 1, 0.008f), Gloss = Color.white, Glow = H(0x52B3FF) },
            // 墨金：黑曜石，裂缝里走金线，黑铬镶金
            new Style { Shard = new[] { H(0x17171B), H(0x0A0A0D), H(0x3A3A42), H(0xFFB93C), H(0x050506) }, Ridge = H(0xC98A28), RidgeGlow = 0.1f, Flake = H(0xFFD98A), Fire = new[] { H(0xFFF3C8), H(0xFFD060), H(0xFFA020), H(0xE07010), H(0x803808) },
                Dark = 0.3f, White = 1.5f, Hot = 9, Black = 0.01f, Lamp = new Color(1, 0.96f, 0.88f), Shade = new Color(1.1f, 1, 0.9f), Steel = H(0x2C2B2D), Brush = H(0x232224), Trim = H(0xFFC255), Brass = H(0xFFC04A), Polymer = H(0x0B0B0C), Bare = H(0xE0AE52), Chrome = 1.25f, Smoke = new Color(0.012f, 0.01f, 0.006f, 0.42f), Glass = new Color(1, 0.9f, 0.7f, 0.008f), Gloss = H(0xFFF0D0), Glow = H(0xFFAA30), GlowPower = 0.8f },
            // 樱粉：粉晶，柔和，几乎没有黑；珍珠白配玫瑰金，整把枪是浅色
            new Style { Shard = new[] { H(0xFFC6DA), H(0xFF9CC2), H(0xFFF0F5), H(0xF56BA4), H(0xB23C78) }, Ridge = H(0xFFF2F7), RidgeGlow = 0.22f, Flake = H(0xFFD9E8), Fire = new[] { H(0xFF6FA8), H(0xFFB08A), H(0xFFE6B0), H(0xD8B0FF), H(0x9A86FF) },
                Dark = 0.18f, White = 1.12f, Hot = 2.6f, Black = 0.2f, Lamp = new Color(1, 0.97f, 0.98f), Shade = new Color(1.25f, 0.8f, 1), Steel = H(0xFFFAF1), Brush = H(0xFFF3E6), Trim = H(0xFFB890), Brass = H(0xFFC49A), Polymer = H(0xFFF6EC), Bare = H(0xA98C88), Chrome = 1.9f, Metal = 0.22f, Lift = 0.24f, Smoke = new Color(0.7f, 0.35f, 0.5f, 0.07f), Glass = new Color(1, 0.8f, 0.9f, 0.008f), Gloss = H(0xFFF4F8), Glow = H(0xFF4F9A), GlowPower = 0.8f },
            // 极光：欧泊，奶白底里绿青紫三色成片换
            new Style { Shard = new[] { H(0x52F0B8), H(0x9A6BFF), H(0xE8FFF8), H(0x2FA8FF), H(0x123048) }, Ridge = H(0xEAFFFB), RidgeGlow = 0.4f, Pulse = 0.5f, Flake = H(0xBFFFEA), Fire = Rainbow, Dark = 0.26f, White = 1.2f, Hot = 3.4f, Shade = new Color(0.5f, 1.1f, 1.3f), Steel = H(0x8E9CB0), Brush = H(0x76869C), Trim = H(0xE6F4F2), Brass = H(0xC8E6DC), Polymer = H(0x0E1420), Bare = H(0xD0DAE2), Smoke = new Color(0.01f, 0.04f, 0.05f, 0.3f), Glass = new Color(0.7f, 1, 0.95f, 0.008f), Gloss = H(0xEFFFFB), Glow = H(0x48FFC0), GlowPower = 1.1f },
        };
        public static Style Of(Look l) => Of(l.Line, l.Template);
        /// <summary>别的款不用钻面那套参数，这里只给商城和过场要的颜色：圆点和亮光。</summary>
        public static Style Of(string line, int i)
        {
            if (line == Core.Lines.Storm) return All[Mathf.Clamp(i, 0, All.Length - 1)]; if (more.TryGetValue(line + i, out var s)) return s; var p = Palette.Of(line, i); return more[line + i] = new Style { Shard = new[] { p.Gem, p.Gem, p.Bolt, p.Gem, p.Gem }, Ridge = p.Bolt, Flake = p.Bolt, Fire = Rainbow, Glow = p.Bolt, Gloss = Color.white, Trim = p.Bolt, Steel = p.Gem };
        }
        private static readonly System.Collections.Generic.Dictionary<string, Style> more = new System.Collections.Generic.Dictionary<string, Style>();
    }
}
