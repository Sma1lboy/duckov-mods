using System;
using System.Collections.Generic;
using System.Linq;
using NetCoop.Core;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetCoop
{
    /// <summary>配色、文案和绘制小工具，风格和「战术界面」一致。</summary>
    internal static class Ui
    {
        public static readonly Color Green = Hex(0x1FE08F), Amber = Hex(0xF0A13A), Red = Hex(0xFF5C4D), Text = Hex(0xDBE5E5), Dim = Hex(0x8FA1A4);
        public static readonly Color Line = new Color(0.63f, 0.76f, 0.78f, 0.24f), Dark = new Color(0.024f, 0.05f, 0.06f, 0.88f), Ink = new Color(0.02f, 0.09f, 0.07f);
        public static readonly Color[] PlayerColor = { Hex(0x1FE08F), Hex(0x4FA8FF), Hex(0xFFB03A), Hex(0xE86BD0) };
        private static TMP_FontAsset font;
        public static TMP_FontAsset Font { get { if (font == null) { var all = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>(); font = all.FirstOrDefault(t => t.font != null && t.font.name.Contains("Resource"))?.font ?? all.FirstOrDefault(t => t.font != null)?.font; } return font; } }

        private static Color Hex(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        public static Color Alpha(Color c, float a) { c.a = a; return c; }
        public static bool Zh => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional;
        public static string L(string zh, string en) => Zh ? zh : en;
        /// <summary>被拒绝的原因，写清楚哪里不一样。</summary>
        /// <param name="who">空表示对来人说「你」；给房主看时填来人的名字。</param>
        public static string Why(Refusal k, List<string> d, string who = null)
        {
            string At(int i) => i < d.Count ? d[i] : "?"; bool host = who != null; string you = host ? who : L("你", "you"), me = host ? L("你", "you") : L("房主", "the host");
            string Old() => int.TryParse(At(0), out var a) && int.TryParse(At(1), out var b) && a != b ? L("。旧的是", ". Older: ") + (a < b ? me : you) + L("，在 Steam 里更新「小男孩的多人合作」，两边一样再进", ". Update Sma1lboy's Co-op in Steam so both match") : "";
            // 标题最后是版本号：能比出新旧就直说谁要更新
            Version Ver(string s) => Version.TryParse(s.Substring(s.LastIndexOf(' ') + 1), out var v) ? v : null; string Who(string a, string b) { var x = Ver(a); var y = Ver(b); return x == null || y == null || x == y ? "" : L("，要更新的是", ", to update: ") + (x < y ? me : you); }
            switch (k)
            {
                case Refusal.Protocol: return L("「小男孩的多人合作」版本不同：", "Sma1lboy's Co-op version differs: ") + me + " " + At(0) + L("，", ", ") + you + " " + At(1) + Old();
                case Refusal.Game: return L("游戏版本不同：", "Game version differs: ") + me + " " + At(0) + L("，", ", ") + you + " " + At(1) + L("。在 Steam 里更新到一样", ". Update both in Steam");
                case Refusal.Banned: return L("房主没有同意你加入", "The host declined your request");
                case Refusal.Full: return L("房间满了", "The room is full");
                case Refusal.Busy: return L("这一局已经开始，等他们回来再进", "A raid is in progress. Join when they are back");
                case Refusal.Mods:
                    string List(char c) => string.Join(L("、", ", "), d.Where(x => x.Length > 1 && x[0] == c).Select(x => x.Substring(1))); var t = new List<string>(); if (List('-') != "") t.Add(you + L("这边没有：", " lacks: ") + List('-')); if (List('+') != "") t.Add(me + L("这边没有：", " lacks: ") + List('+'));
                    for (int i = 0; i < d.Count; i++) if (d[i].Length > 1 && d[i][0] == '~') { string a = d[i].Substring(1), b = i + 1 < d.Count && d[i + 1].StartsWith("=") ? d[i + 1].Substring(1) : a; t.Add(a == b ? a + L(" 两边文件不一样，换成同一个包", ": files differ, install the same pack") : me + L("是 ", " has ") + a + L("，", ", ") + you + L("是 ", " has ") + b + Who(a, b)); }
                    return L("模组不一样，进不了房。", "Mods differ, can't join. ") + string.Join(L("；", "; "), t);
            }
            return L("房主拒绝了连接", "The host refused the connection");
        }

        private static Sprite ring, disc, edge;
        /// <summary>细圆环，用于准星和脚下标记。</summary>
        public static Sprite Ring => ring != null ? ring : ring = Make(128, 128, (x, y) => { float d = new Vector2(x - 63.5f, y - 63.5f).magnitude; return Mathf.Clamp01(1.5f - Mathf.Abs(d - 56f) / 3f); });
        public static Sprite Disc => disc != null ? disc : disc = Make(64, 64, (x, y) => Mathf.Clamp01(31f - new Vector2(x - 31.5f, y - 31.5f).magnitude));
        public static Sprite Edge => edge != null ? edge : edge = Make(64, 1, (x, y) => 1f - x / 63f);
        private static Sprite Make(int w, int h, Func<int, int, float> alpha)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; var px = new Color32[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(alpha(x, y))));
            t.SetPixels32(px); t.Apply(); var s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect); s.hideFlags = HideFlags.HideAndDontSave; return s;
        }

        /// <summary>独立的全屏画布，按 2560x1440 设计。</summary>
        public static Canvas Canvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject("NC_" + name, typeof(RectTransform)); go.transform.SetParent(parent, false); go.layer = 5; var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order;
            var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(2560, 1440); s.matchWidthOrHeight = 0.5f; return c;
        }
        public static RectTransform Node(string name, Transform parent) { var go = new GameObject("NC_" + name, typeof(RectTransform)) { layer = 5 }; var r = (RectTransform)go.transform; r.SetParent(parent, false); return r; }
        public static RectTransform Fill(this RectTransform r, float l = 0, float t = 0, float rt = 0, float b = 0) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(l, b); r.offsetMax = new Vector2(-rt, -t); return r; }
        /// <summary>左上角为原点。</summary>
        public static RectTransform At(this RectTransform r, float x, float y, float w, float h) => r.Pin(0, 1, x, -y, w, h);
        /// <summary>钉在父节点的某个角或边上，锚点同时是自身的轴心。</summary>
        public static RectTransform Pin(this RectTransform r, float ax, float ay, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(ax, ay); r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); return r; }
        public static Image Img(string name, Transform parent, Color c, Sprite s = null) { var i = Node(name, parent).gameObject.AddComponent<Image>(); i.color = c; i.sprite = s; i.raycastTarget = false; return i; }
        public static TextMeshProUGUI Label(string name, Transform parent, string text, float size, Color c, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, bool bold = false)
        {
            var t = Node(name, parent).gameObject.AddComponent<TextMeshProUGUI>(); if (Font != null) t.font = Font;
            t.text = text; t.fontSize = size; t.color = c; t.alignment = align; t.raycastTarget = false; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow; if (bold) t.fontStyle = FontStyles.Bold; return t;
        }
        public static Image[] Outline(Transform parent, Color c, float w = 2f)
        {
            var all = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                all[i] = Img("line" + i, parent, c); var r = all[i].rectTransform; bool h = i < 2; float e = i % 2;
                r.anchorMin = h ? new Vector2(0, e) : new Vector2(e, 0); r.anchorMax = h ? new Vector2(1, e) : new Vector2(e, 1); r.pivot = h ? new Vector2(0.5f, e) : new Vector2(e, 0.5f); r.anchoredPosition = Vector2.zero; r.sizeDelta = h ? new Vector2(0, w) : new Vector2(w, 0);
            }
            return all;
        }
        /// <summary>长名字自动缩小，不用省略号：游戏字体下那样会整行不显示。</summary>
        public static TextMeshProUGUI Fit(this TextMeshProUGUI t, float min) { t.enableAutoSizing = true; t.fontSizeMax = t.fontSize; t.fontSizeMin = min; return t; }
        public static void Set(this TextMeshProUGUI t, string s) { if (t.text != s) t.text = s; }
        public static void Show(this Component c, bool on) { if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on); }
    }
}
