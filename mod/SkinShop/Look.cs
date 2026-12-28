using UnityEngine;

namespace SkinShop
{
    /// <summary>一件皮肤的长相：配色、做工（极品或优品）、磨损、花纹种子，四样互相独立，抽到时定死。同一组数永远画出同一把枪。</summary>
    internal class Look
    {
        public int Template, Seed; public bool Fine; public bool Clear { get; set; } public float Wear; /// <summary>哪一款。Template 是这一款里的第几个配色。</summary>
        public string Line { get; set; } = Core.Lines.Storm;   // Wear 0–1，页面显示成 0–100
        public Palette P => Palette.Of(Line, Template); public string LineName => Core.Lines.Get(Line) is Core.Line l ? Zh ? l.Zh : l.En : "";
        public string Key => Line + "/" + Template + "/" + Seed + "/" + Fine + "/" + Wear.ToString("0.0000") + (Clear ? "c" : "");

        private float Rnd(int k) => (float)new System.Random(Seed * 31 + k).NextDouble();
        /// <summary>镭射膜铺在哪一段：中心和半宽，沿枪身的米数。</summary>
        public float FilmAt => Mathf.Lerp(0.0f, 0.48f, Rnd(1)); public float FilmWide => Mathf.Lerp(0.09f, 0.42f, Rnd(2) * Rnd(2));
        public float Film(float z) => Mathf.SmoothStep(0, 1, Mathf.Clamp01((FilmWide - Mathf.Abs(z - FilmAt)) / 0.09f + 0.5f));
        /// <summary>花纹的客观描述，按镭射膜真正盖住的比例说，不夸大。</summary>
        public string Pattern
        {
            get
            {
                float Cover(float a, float b) { float s = 0; for (int i = 0; i < 20; i++) s += Film(Mathf.Lerp(a, b, i / 19f)); return s / 20; } float body = Cover(-0.03f, 0.277f), hand = Cover(0.35f, 0.51f); string zh, en;
                if (body > 0.8f && hand > 0.8f) (zh, en) = ("镭射铺满全枪", "Laser film on the whole gun"); else if (body > 0.75f) (zh, en) = ("镭射铺满机匣", "Laser film across the receiver"); else if (hand > 0.7f) (zh, en) = ("镭射集中在护木", "Laser film on the handguard"); else if (body > 0.35f) (zh, en) = ("镭射盖住半截机匣", "Laser film on half the receiver"); else (zh, en) = ("镭射只有一小段", "A short strip of laser film"); return Zh ? zh : en;
            }
        }
        private static bool Zh => SodaCraft.Localizations.LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || SodaCraft.Localizations.LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional;
        /// <summary>成色五档：0 原封，1 微痕，2 久战，3 斑驳，4 残锋。</summary>
        public int Grade => Config.Now.Odds.GradeOf(Wear);
        public string QualityName => Fine ? Zh ? "极品" : "Exquisite" : Zh ? "优品" : "Standard";
        public string GradeName => Zh ? new[] { "原封", "微痕", "久战", "斑驳", "残锋" }[Grade] : new[] { "Sealed", "Marked", "Veteran", "Battered", "Relic" }[Grade];
    }

    /// <summary>配色：换的是钻石、镭射和镶边的颜色。颜色故意少，越统一越好看。</summary>
    internal class Palette
    {
        public string Zh, En; public Color Body, Gem, Trim, Bolt, PrismA, PrismB; public float Film, HueA, HueB; public bool Aurora;   // HueA–HueB：镭射色只在这一段色相里来回滑，压住主色不花
        private static Color H(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        /// <summary>雷暴棱镜的写在下面，别的款按清单里的名字和颜色现凑一份。</summary>
        public static Palette Of(string line, int i)
        {
            if (line == Core.Lines.Storm) return All[Mathf.Clamp(i, 0, All.Length - 1)]; if (more.TryGetValue(line + i, out var p)) return p; var l = Core.Lines.Get(line); if (l == null) return All[0]; var t = l.Tones[Mathf.Clamp(i, 0, l.Tones.Length - 1)]; Color dot = Hex(t.Dot), glow = Hex(t.Glow); return more[line + i] = new Palette { Zh = t.Zh, En = t.En, Body = dot, Gem = dot, Trim = glow, Bolt = glow, PrismA = dot, PrismB = glow, HueB = 0.1f, Film = 0 };
        }
        private static readonly System.Collections.Generic.Dictionary<string, Palette> more = new System.Collections.Generic.Dictionary<string, Palette>(); internal static Color Hex(string s) => ColorUtility.TryParseHtmlString("#" + s, out var c) ? c : Color.gray;
        public static readonly Palette[] All =
        {
            new Palette { Zh = "雷青", En = "Cyan Volt", Body = H(0x16283F), Gem = H(0x3FA9E8), Trim = H(0xB9C4CF), Bolt = H(0x35D6FF), PrismA = H(0x2A6BFF), PrismB = H(0x5CF2E4), HueA = 0.46f, HueB = 0.72f, Film = 0.4f },
            new Palette { Zh = "紫电", En = "Violet Arc", Body = H(0x261A44), Gem = H(0x8A58E8), Trim = H(0xB4B0C4), Bolt = H(0xA05CFF), PrismA = H(0x5A2BFF), PrismB = H(0xE07CF0), HueA = 0.6f, HueB = 0.93f, Film = 0.4f },
            new Palette { Zh = "赤霆", En = "Red Thunder", Body = H(0x34121A), Gem = H(0xE02A3C), Trim = H(0xD9B26A), Bolt = H(0xFF4A2E), PrismA = H(0xC4102E), PrismB = H(0xFF8A4A), HueA = 0.9f, HueB = 1.12f, Film = 0.3f },
            new Palette { Zh = "霜白钻", En = "Frost Diamond", Body = H(0x8C98A8), Gem = H(0xF4F9FF), Trim = H(0xE2C27C), Bolt = H(0x7FD0FF), PrismA = H(0xCFE4FF), PrismB = H(0xFFFFFF), HueA = 0.5f, HueB = 0.92f, Film = 0.36f },
            new Palette { Zh = "墨金", En = "Ink & Gold", Body = H(0x17171B), Gem = H(0x32323A), Trim = H(0xE8B54A), Bolt = H(0xFFC246), PrismA = H(0x24242A), PrismB = H(0x6E5524), HueA = 0.09f, HueB = 0.15f, Film = 0.5f },
            new Palette { Zh = "樱粉", En = "Pink Static", Body = H(0x5A2F48), Gem = H(0xFF8FBE), Trim = H(0xF0C3AE), Bolt = H(0xFF74C0), PrismA = H(0xFF6FA8), PrismB = H(0xFFD0EC), HueA = 0.76f, HueB = 1.06f, Film = 0.42f },
            new Palette { Zh = "极光", En = "Aurora", Body = H(0x141C30), Gem = H(0xBFE8FF), Trim = H(0xCDD6E4), Bolt = H(0xBFF6FF), PrismA = H(0x36FFB0), PrismB = H(0xC04CFF), HueA = 0.3f, HueB = 0.95f, Film = 0.7f, Aurora = true },
        };
        /// <summary>沿枪身走的颜色。极光款从绿到青到紫渐变，其余只有一个颜色。</summary>
        public Color BoltAt(float t) => Aurora ? Color.HSVToRGB(Mathf.Lerp(0.38f, 0.86f, Mathf.Repeat(t, 1)), 0.72f, 1) : Bolt;
        public Color GemAt(float t) => Aurora ? Color.HSVToRGB(Mathf.Lerp(0.4f, 0.84f, t), 0.5f, 1) : Gem;
    }
}
