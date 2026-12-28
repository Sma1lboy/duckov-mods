using System.Collections.Generic;
using System.Linq;
using Motion;
using SkinShop.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>商城首页：每款皮肤一张竖幅，并排放着，指到哪张哪张变宽，点进去是它的宣传页。</summary>
    public sealed partial class ShopView
    {
        private bool home = true; private RectTransform hall; private string hallOf = ""; private Trio trio; private readonly List<Panel> panels = new List<Panel>(); private Image blink; private float blinkAt = 9; private int slide;
        private class Panel { public RectTransform Box; public RawImage Pic; public Btn B; public Spring W; public Hover Over; }
        private static IEnumerable<Line> Shelf => Vault.Guns.Select(g => Lines.Of(g)).Where(l => l != null).Distinct();
        /// <summary>大格子才有首页和宣传页；有哪款缺标题字就都不用，免得一半新一半旧。</summary>
        private bool Grand => !cell && !tall && Kit.Ready && Shelf.All(l => Kit.Has("题_" + l.Id + "_白")); private bool AtHome => tab == 0 && home && Grand;
        private static string GunsOf(Line l) => string.Join(L("、", ", "), Vault.Guns.Where(g => Lines.Of(g) == l).Select(g => Vault.GunName(g)));

        private void SyncHome(bool on)
        {
            if (!on) { if (hall != null) hall.gameObject.SetActive(false); return; } string key = string.Join(",", Shelf.Select(l => l.Id)) + "|" + W + "|" + H + "|" + Ui.Zh; if (hall != null && hallOf == key) { hall.gameObject.SetActive(true); return; } DropHome(); hallOf = key; MakeHome();
        }
        private void DropHome() { panels.Clear(); if (hall != null) { hall.gameObject.SetActive(false); Destroy(hall.gameObject); hall = null; } trio = null; }
        private void MakeHome()
        {
            hall = Ui.Node("home", box).Fill(); hall.SetSiblingIndex(0); var lines = Shelf.ToArray(); trio = Trio.Make(hall, lines.Select(l => (l, Vault.Guns.First(g => Lines.Of(g) == l), 0)).ToArray()); const float top = 92, foot = 96; float high = H - top - foot;
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i]; var card = Ui.Img("card", hall, new Color(0.01f, 0.014f, 0.02f, 1), 28); card.raycastTarget = true; card.gameObject.AddComponent<Mask>().showMaskGraphic = true; var im = Ui.Node("im", card.transform).Fill().gameObject.AddComponent<RawImage>(); im.texture = trio.Out(i); im.raycastTarget = false; var low = Ui.Img("low", card.transform, new Color(0.004f, 0.006f, 0.010f, 0.9f), 0, Fall(false)).rectTransform; low.anchorMin = Vector2.zero; low.anchorMax = new Vector2(1, 0.46f); low.offsetMin = low.offsetMax = Vector2.zero;
                var b = Ui.Button("line" + i, card.transform, "", 22, () => Enter(l), 28); b.Rect.Fill(); b.face.color = new Color(1, 1, 1, 0); var t = Kit.Tex("题_" + l.Id + "_白"); float th = l.Id == Lines.Storm ? 128 : 158, tw = th * t.width / t.height; foreach (var n in new[] { "白", "彩" }) { var ti = Ui.Node("title", card.transform).gameObject.AddComponent<RawImage>(); var r = ti.rectTransform; r.anchorMin = r.anchorMax = r.pivot = Vector2.zero; r.anchoredPosition = new Vector2(18, 74); r.sizeDelta = new Vector2(tw, th); ti.texture = Kit.Tex("题_" + l.Id + "_" + n); ti.color = n == "白" ? Color.white : Style.Of(l.Id, trio.ToneOf(i)).Glow; ti.raycastTarget = false; }
                var sub = Ui.Label("sub", card.transform, L("", l.En + "  ·  ") + GunsOf(l) + "  ·  " + L($"{l.Tones.Length} 个配色", $"{l.Tones.Length} colours"), 24, Ui.Alpha(Color.white, 0.82f)); var sr = sub.rectTransform; sr.anchorMin = Vector2.zero; sr.anchorMax = new Vector2(1, 0); sr.pivot = Vector2.zero; sr.offsetMin = new Vector2(32, 30); sr.offsetMax = new Vector2(-20, 68);
                panels.Add(new Panel { Box = card.rectTransform, Pic = im, B = b, W = new Spring(1, Feel.Soft), Over = b.gameObject.AddComponent<Hover>() });
            }
            float x = 0; foreach (var (name, k) in new[] { (L("我的皮肤", "Collection"), 1), (L("碎片兑换", "Exchange"), 2) }) { var g = Ui.Glass("go", hall, 16); g.rectTransform.At(x, H - 72, 210, 64); var b = Ui.Button("go" + k, g.transform, name, 27, () => Turn(k), 16); b.Rect.Fill(); x += 226; } Spread(0, top, high);
        }
        private bool On(Panel p) => p.Over.On || nav.Active && nav.At == p.B;
        private void Spread(float dt, float top, float high)
        {
            float sum = 0; for (int i = 0; i < panels.Count; i++) { var p = panels[i]; p.W.To = On(p) ? 1.42f : panels.Any(On) ? 0.82f : 1; if (dt > 0) p.W.Step(dt); sum += p.W.X; } float x = 0, room = W - 18 * (panels.Count - 1); foreach (var p in panels) { float w = room * p.W.X / sum; p.Box.At(x, top, w, high); p.Pic.uvRect = Fit(w / high, trio.Aspect); x += w + 18; }
        }
        /// <summary>进一款的宣传页。手里正看着的枪就是这款的话不换。</summary>
        private void Enter(Line l, int from = 1) { if (Kind.Id != l.Id) { gun = Vault.Guns.First(g => Lines.Of(g)?.Id == l.Id); tint = Today; } home = false; slide = from; blinkAt = 0; Sound.Play("tick", 0.35f); Refresh(); }
        /// <summary>左右换到下一款。</summary>
        private void Step(int by) { var all = Shelf.ToArray(); if (all.Length < 2) return; int i = System.Array.FindIndex(all, l => l.Id == Kind.Id); Enter(all[(i + by + all.Length) % all.Length], by); }
        private void TickHome()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime); if (hall != null && hall.gameObject.activeSelf) Spread(dt, 92, H - 188);
            // 换页时暗一下再亮起来，整页跟着滑过来一点，带回弹
            if (blinkAt > 1) return; if (blink == null) { blink = Ui.Img("blink", box, Color.black); blink.rectTransform.Fill(-60, -60, -60, -60); } blink.transform.SetSiblingIndex(0); blinkAt += dt / 0.45f; blink.color = new Color(0.004f, 0.006f, 0.010f, Mathf.Clamp01(1 - blinkAt) * 0.96f); if (poster != null) { float k = Calm.On ? 0 : Mathf.Exp(-blinkAt * 5) * Mathf.Cos(blinkAt * 7); poster.anchoredPosition = new Vector2(slide * 90 * k, 0); if (blinkAt >= 1) poster.anchoredPosition = Vector2.zero; }
        }
    }
    /// <summary>鼠标是不是在上面。</summary>
    internal sealed class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler { public bool On { get; private set; } public void OnPointerEnter(PointerEventData e) => On = true; public void OnPointerExit(PointerEventData e) => On = false; private void OnDisable() => On = false; }

    /// <summary>首页那几张竖幅的画面：一座影棚，几处布景隔开摆着，相机一格画一处轮着来，几张都在动，花的只是一张的时间。</summary>
    internal sealed class Trio : MonoBehaviour
    {
        private class Set { public int Gun, Tone; public Look Look; public Hall Hall; public Transform G; public Rake.Coat Coat; public RenderTexture Out; public bool Asked; }
        private const int Wide = 700, High = 740; private Stage st; private readonly List<Set> sets = new List<Set>(); private readonly List<Object> trash = new List<Object>(); private int turn; private float t; public float Aspect => Wide / (float)High; public RenderTexture Out(int i) => sets[i].Out; public int ToneOf(int i) => sets[i].Tone;
        public static Trio Make(Transform parent, (Line line, int gun, int tone)[] what)
        {
            var o = new GameObject("trio").AddComponent<Trio>(); o.transform.SetParent(parent, false); o.st = Stage.Make(Wide, High); for (int i = 0; i < what.Length; i++)
            {
                var (l, g, tone) = what[i]; var s = new Set { Gun = g, Tone = tone, Look = new Look { Line = l.Id, Template = tone, Fine = true, Wear = 0.01f, Seed = 7, Clear = true } }; s.Out = i == 0 ? o.st.Out : new RenderTexture(o.st.Out.descriptor) { filterMode = FilterMode.Bilinear }; if (i > 0) o.trash.Add(s.Out); s.Hall = new Hall(o.st, o.trash); s.Hall.Dress(s.Look); s.Hall.Root.gameObject.SetActive(true); s.Hall.Tint = Color.Lerp(ShopView.Hue(l, tone), Color.white, 0.12f); s.G = o.st.Gun(g, s.Look, At(i)); Preview.Centre(s.G, g); o.sets.Add(s);
            }
            return o;
        }
        private static Vector3 At(int i) => new Vector3((i - 1) * 12, 0, 0);
        private void Update()
        {
            if (st == null || sets.Count == 0) return; t += Calm.On ? 0 : Mathf.Min(0.05f, Time.unscaledDeltaTime); int i = turn++ % sets.Count; var s = sets[i]; float sway = 16 * Mathf.Sin(t * 0.42f + i * 1.9f); s.G.localRotation = Quaternion.AngleAxis(48, Vector3.forward) * Quaternion.Euler(0, 90 + sway, 0); var c = st.Cam.transform; var o = st.transform.position + At(i); float far = 2.45f * Preview.Long(s.Gun) * (Preview.Long(s.Gun) > 1.05f ? 1 : 1.17f); c.position = o + new Vector3(0, 0.16f, -1).normalized * far; c.LookAt(o); c.position += c.up * (-0.05f * far);
            if (!s.Asked && s.G.GetComponentInChildren<Skinned>(true) is Skinned k && k.Ready) { s.Asked = true; _ = Rake.Of(s.Gun, s.G); } if (s.Coat == null && Rake.Has(s.Gun)) s.Coat = new Rake.Coat(s.Gun, s.G, s.Look, s.Hall, st.Layer, trash); float up = s.Look.Line == "xray" ? 1.45f : 1; /* 片房本来就暗，和另两张并排时提一提 */ s.Coat?.Sync(s.Hall, up, sway, Calm.On ? -1 : Mathf.Repeat(t / 1.3f + i * 1.4f, 4.6f), 1.2f); s.Hall.Light(up, s.Coat?.Pale ?? 0); s.Hall.Sync(up, sway / 50, 0); Shine.Lum = Mathf.Lerp(0.85f, 0.30f, s.Coat?.Pale ?? 0) * up; Shine.Dim(true); st.Cam.targetTexture = s.Out;
        }
        private void OnEnable() { if (st == null) return; st.gameObject.SetActive(true); Fx.View = st.Cam; } private void OnDisable() { if (st == null) return; st.gameObject.SetActive(false); if (Fx.View == st.Cam) Fx.View = null; Shine.Lum = 1; }
        private void OnDestroy() { if (st != null) { st.Cam.targetTexture = null; Destroy(st.gameObject); } foreach (var x in trash) { if (x is RenderTexture r && r != null) r.Release(); if (x != null) Destroy(x); } }
    }
}
