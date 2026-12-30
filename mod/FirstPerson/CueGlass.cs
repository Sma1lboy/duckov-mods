using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using LeTai.Asset.TranslucentImage;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FirstPerson
{
    /// <summary>
    /// 沿用团队现有的毛玻璃小圆角视觉语言（对齐 TacticalLootUI / Contracts）：
    /// 借用游戏自带的 HanRounded 字体与 TranslucentImage 材质，无强调线、无色条、无分隔线、无粗选框。
    /// </summary>
    internal static class CueGlass
    {
        public static readonly Color GlassTint = new Color(0.032f, 0.068f, 0.086f, 1f);
        public static readonly Color FallbackBg = new Color(0.035f, 0.070f, 0.088f, 0.86f);
        public static readonly Color RimColor = new Color(0.86f, 0.96f, 0.98f, 0.30f);
        public static readonly Color TextMain = new Color(0.97f, 0.99f, 0.99f, 1f);
        public static readonly Color TextSub = new Color(0.84f, 0.92f, 0.94f, 0.98f);
        public static readonly Color ExitGreen = new Color(0.16f, 0.96f, 0.62f, 1f);
        public static readonly Color PortalWarm = new Color(0.98f, 0.87f, 0.56f, 1f);
        public static readonly Color KeyAlert = new Color(0.98f, 0.46f, 0.40f, 1f);

        public static TMP_FontAsset Font;
        public static Material GlassMat;

        static readonly Dictionary<int, Sprite> rounds = new Dictionary<int, Sprite>();
        static readonly Dictionary<int, Sprite> rims = new Dictionary<int, Sprite>();
        static Sprite chevron, dot, doorway;

        public static bool IsZh =>
            LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified ||
            LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional;

        public static string L(string zh, string en) => IsZh ? zh : en;

        public static void Borrow()
        {
            if (Font == null)
            {
                var hud = UnityEngine.Object.FindObjectOfType<HUDManager>(true);
                var all = hud != null
                    ? hud.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.font).Where(f => f != null).ToList()
                    : null;
                Font = all?.FirstOrDefault(f => f.name.Contains("HanRounded"))
                    ?? all?.FirstOrDefault(f => f.HasCharacter('入', true))
                    ?? all?.FirstOrDefault();
            }
            if (GlassMat == null)
            {
                GlassMat = Resources.FindObjectsOfTypeAll<TranslucentImage>()
                    .Where(g => g != null && g.gameObject.scene.IsValid())
                    .Select(g => g.material)
                    .FirstOrDefault(m => m != null);
            }
        }

        static float CornerAlpha(int x, int y, int n, float rad, float ring)
        {
            float px = Mathf.Max(rad - x - 0.5f, x + 0.5f - (n - rad), 0f);
            float py = Mathf.Max(rad - y - 0.5f, y + 0.5f - (n - rad), 0f);
            float d = rad - Mathf.Sqrt(px * px + py * py);
            if (px <= 0f || py <= 0f) d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y)) + 0.5f;
            d = Mathf.Min(d, rad);
            float a = Mathf.Clamp01(d + 0.5f);
            return ring > 0f ? a * Mathf.Clamp01(ring + 0.5f - d) : a;
        }

        static Sprite Make(int w, int h, Func<int, int, float> alpha, int border = 0)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(alpha(x, y))));
            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        public static Sprite Round(int r) =>
            rounds.TryGetValue(r, out var s) && s != null
                ? s
                : rounds[r] = Make(r * 2 + 8, r * 2 + 8, (x, y) => CornerAlpha(x, y, r * 2 + 8, r, 0f), r + 2);

        public static Sprite Rim(int r) =>
            rims.TryGetValue(r, out var s) && s != null
                ? s
                : rims[r] = Make(r * 2 + 8, r * 2 + 8, (x, y) => CornerAlpha(x, y, r * 2 + 8, r, 1.3f), r + 2);

        /// <summary>柔和圆点图标（地名/近景标记，SDF 抗锯齿）。</summary>
        public static Sprite Dot => dot ??= Make(32, 32, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(16f, 16f));
            return Mathf.Clamp01((6.4f - d) / 1.25f);
        });

        /// <summary>门洞/拱门小图标（入口/通道标牌，加厚 SDF 抗锯齿轮廓）。</summary>
        public static Sprite Doorway => doorway ??= Make(48, 48, (x, y) =>
        {
            float px = (x + 0.5f - 24f) / 18f;
            float py = (y + 0.5f - 24f) / 18f;
            static float ArchSdf(float ux, float uy, float r)
            {
                float dTop = Mathf.Sqrt(ux * ux + (uy - 0.12f) * (uy - 0.12f)) - r;
                float dSides = Mathf.Abs(ux) - r;
                float dBot = -0.82f - uy;
                return uy >= 0.12f ? dTop : Mathf.Max(dSides, dBot);
            }
            float outer = ArchSdf(px, py, 0.76f);
            float inner = ArchSdf(px, py, 0.32f);
            float band = Mathf.Max(outer, py > -0.82f ? -inner : -1f);
            return Mathf.Clamp01((0.03f - band) / 0.09f);
        });

        /// <summary>朝上的清晰指向箭头（实心厚实小箭头，1080p 下任意旋转角度都一目了然）。</summary>
        public static Sprite Chevron => chevron ??= Make(48, 48, (x, y) =>
        {
            float px = Math.Abs((x + 0.5f - 24f) / 18f);
            float py = (y + 0.5f - 24f) / 18f;
            Vector2 a = new Vector2(0f, 0.68f), b = new Vector2(0.68f, -0.34f), p = new Vector2(px, py);
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Vector2.Dot(ab, ab));
            float dist = Vector2.Distance(p, a + ab * t);
            return Mathf.Clamp01((0.21f - dist) / 0.08f);
        });

        public static Canvas MakeCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            var cg = go.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;
            return c;
        }

        public static RectTransform Node(string name, Transform parent)
        {
            var go = new GameObject("FP_" + name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            return r;
        }

        public static RectTransform Fill(this RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            return r;
        }

        public static Image GlassPanel(string name, Transform parent, int radius = 12, float blending = 0.80f)
        {
            Image bg;
            if (GlassMat != null)
            {
                var t = Node(name, parent).gameObject.AddComponent<TranslucentImage>();
                t.material = GlassMat;
                t.spriteBlending = blending;
                t.color = GlassTint;
                bg = t;
            }
            else
            {
                bg = Node(name, parent).gameObject.AddComponent<Image>();
                bg.color = FallbackBg;
            }
            bg.sprite = Round(radius);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var rim = Node("rim", bg.transform).gameObject.AddComponent<Image>();
            rim.sprite = Rim(radius);
            rim.type = Image.Type.Sliced;
            rim.color = RimColor;
            rim.raycastTarget = false;
            rim.rectTransform.Fill();
            return bg;
        }

        public static Image Icon(string name, Transform parent, Sprite sprite, Color color, float size)
        {
            var im = Node(name, parent).gameObject.AddComponent<Image>();
            im.sprite = sprite;
            im.color = color;
            im.preserveAspect = true;
            im.raycastTarget = false;
            im.rectTransform.sizeDelta = new Vector2(size, size);
            return im;
        }

        public static TextMeshProUGUI Label(string name, Transform parent, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        {
            var t = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (Font != null) t.font = Font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.margin = new Vector4(0f, -12f, 0f, -12f);
            t.raycastTarget = false;
            if (bold) t.fontStyle = FontStyles.Bold;
            return t;
        }
    }
}
