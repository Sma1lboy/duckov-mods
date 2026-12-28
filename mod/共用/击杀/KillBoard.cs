using System.Collections.Generic;
using System.Linq;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

#if LOCALCOOP
namespace LocalCoop
#else
namespace TacticalLootUI
#endif
{
    /// <summary>
    /// 击杀反馈：骷髅排成一排，下面逐行打字：「+经验 击杀 名字」，再一行一条加成。经验按行分段滚到游戏真正给的数，不写倍率。
    /// 整段约两秒半。中途又有击杀时，上一段立刻收尾，新的接上，数字接着滚。
    /// </summary>
    internal sealed class KillBoard
    {
        private const float Gap = 0.14f, Type = 0.1f, Stay = 0.8f, Drop = 0.12f, Last = 0.45f, Tall = 46, Left = -170; private const int MaxMarks = 7;
        private static readonly Color Orange = new Color(1f, 0.76f, 0.3f), Gold = new Color(1f, 0.8f, 0.3f), Boss = new Color(1f, 0.42f, 0.34f);
        /// <summary>一段字和它身后的柔影。影子是同样的字放粗、抹软、往四边错开几份叠出来的，跟着字形走，不是底板。</summary>
        private sealed class Ink
        {
            private static readonly Vector2[] ring = { new Vector2(-4, 0), new Vector2(4, 0), new Vector2(0, 4), new Vector2(0, -5), new Vector2(-3, -3), new Vector2(3, -3) }; public readonly TextMeshProUGUI Face; public readonly TextMeshProUGUI[] Shade = new TextMeshProUGUI[ring.Length]; private float alpha = -1; private int seen = -1;
            public Ink(KillBoard own, string name, float size) { for (int i = 0; i < ring.Length; i++) { Shade[i] = own.Text1(name + "s", own.under, size, Soft); Shade[i].color = Color.black; } Face = own.Text1(name, own.root, size, Sharp); Alpha = 0; }
            /// <summary>影子不跟着变色，所以去掉颜色标记。</summary>
            public void Write(string s, string plain) { Face.text = s; foreach (var t in Shade) t.text = plain; }
            public float Alpha { get => alpha; set { if (alpha == value) return; alpha = value; Face.alpha = value; foreach (var t in Shade) { t.alpha = value * 0.42f; t.enabled = value > 0; } } }
            public int Seen { get => seen; set { if (seen == value) return; seen = value; Face.maxVisibleCharacters = value; foreach (var t in Shade) t.maxVisibleCharacters = value; } }
            public Vector2 At { set { Face.rectTransform.anchoredPosition = value; for (int i = 0; i < ring.Length; i++) Shade[i].rectTransform.anchoredPosition = value + ring[i]; } }
        }
        private sealed class Row { public Ink T; public Spring Y; public int Letters; public bool Begun, Leaving; public float Alpha; }
        private sealed class Mark { public RectTransform R; public Image Glow; public float At; public bool Big; public Spring X, Size; }
        private readonly RectTransform root, under; private readonly CanvasGroup group; private readonly Row[] rows; private readonly Ink exp; private readonly Roll roll; private readonly Body expBody; private readonly List<Mark> marks = new List<Mark>(); private readonly List<(string word, string more)> facts = new List<(string, string)>();
        private float at = -99, expWide; private int count, sum, before; private bool settled = true, note; public bool Loud = true;
        public List<(string word, string more)> Facts => facts; public bool Showing => group.alpha > 0;
        /// <summary>正在显示的各行，给测试看。</summary>
        public string Text { get { string s = ""; for (int i = 0; i < count; i++) if (rows[i].Begun && !rows[i].Leaving) s += (s == "" ? "" : " | ") + (i == 0 && !note ? "+" + Mathf.RoundToInt(roll.Value).ToString("N0") + " " : "") + rows[i].T.Face.text; return s; } }

        /// <param name="y">离画面底边多高。</param><param name="lines">最多几行，含第一行。</param>
        public KillBoard(Transform pane, float y, float scale, int lines)
        {
            root = Ui.Node("kills", pane); root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0); root.anchoredPosition = new Vector2(0, y); root.sizeDelta = new Vector2(900, 116 + lines * Tall); root.localScale = Vector3.one * scale;
            group = root.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0; group.blocksRaycasts = group.interactable = false; rows = new Row[lines]; under = Ui.Node("under", root); under.anchorMin = Vector2.zero; under.anchorMax = Vector2.one; under.offsetMin = under.offsetMax = Vector2.zero;
            for (int i = 0; i < lines; i++) rows[i] = new Row { T = new Ink(this, "t" + i, i == 0 ? 40 : 33), Y = new Spring(0, Feel.Pop) };
            exp = new Ink(this, "e", 42); exp.Face.color = Ui.Alpha(Orange, 0); exp.At = new Vector2(Left, Line(0)); roll = new Roll(exp.Face, plus: true).Also(exp.Shade); roll.Set(0); expBody = Body.Of(exp.Face).Around(0, 0.5f);
        }
        private static Material sharp, soft;
        /// <summary>正面的字：细黑边。</summary>
        private static Material Sharp(TMP_FontAsset font) { if (sharp == null) { sharp = Base(font); sharp.SetFloat("_OutlineWidth", 0.16f); sharp.SetFloat("_FaceDilate", 0.12f); sharp.SetFloat("_UnderlaySoftness", 0.35f); ShaderUtilities.UpdateShaderRatios(sharp); } return sharp; }
        /// <summary>身后的影：放粗、抹软。</summary>
        private static Material Soft(TMP_FontAsset font) { if (soft == null) { soft = Base(font); soft.SetFloat("_OutlineWidth", 0.3f); soft.SetFloat("_FaceDilate", 0.35f); soft.SetFloat("_OutlineSoftness", 0.35f); soft.SetFloat("_UnderlaySoftness", 0.7f); ShaderUtilities.UpdateShaderRatios(soft); } return soft; }
        private static Material Base(TMP_FontAsset font)
        {
            var ready = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && m.name.EndsWith("Atlas Material Shadow") && m.name.StartsWith(font.material.name.Split(' ')[0]) && m.mainTexture == font.material.mainTexture); // 游戏自带的带影子那一份，打包时留着影子的着色器
            var x = new Material(ready != null ? ready : font.material) { hideFlags = HideFlags.HideAndDontSave }; x.EnableKeyword("UNDERLAY_ON"); x.EnableKeyword("OUTLINE_ON"); x.SetColor("_UnderlayColor", new Color(0, 0, 0, 0.9f)); x.SetFloat("_UnderlayOffsetX", 0); x.SetFloat("_UnderlayOffsetY", -0.1f); x.SetFloat("_UnderlayDilate", 0.8f); x.SetColor("_OutlineColor", new Color(0, 0, 0, 0.9f)); return x;
        }
        private static float Line(float i) => -116 - i * Tall;
        private TextMeshProUGUI Text1(string name, Transform to, float size, System.Func<TMP_FontAsset, Material> look)
        {
            var t = Ui.Label(name, to, "", size, Color.white, TextAlignmentOptions.Left); t.fontStyle = FontStyles.Bold; var r = t.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 1); r.pivot = new Vector2(0, 0.5f); r.sizeDelta = new Vector2(700, 48);
            t.fontSharedMaterial = look(t.font); t.UpdateMeshPadding(); return t;
        }

        /// <summary>加成先由 KillFacts 写进 Facts，再调这里。</summary>
        public void Kill(string name, int gain, bool head, bool boss)
        {
            before = Showing && !note ? sum : 0; if (!Showing || note) { roll.Set(gain > 0 ? Mathf.Max(1, gain / 10) : 0); Clear(); } sum = before + gain; note = false; at = Time.unscaledTime; settled = false; count = Mathf.Min(rows.Length, 1 + facts.Count); group.alpha = Mathf.Max(group.alpha, 0.01f);
            Begin(0, Ui.L("击杀 ", "Killed ") + name); for (int i = 1; i < count; i++) Begin(i, facts[i - 1].word + (facts[i - 1].more != "" ? "  <color=#FFC24D>" + facts[i - 1].more + "</color>" : "")); for (int i = count; i < rows.Length; i++) { rows[i].T.Alpha = rows[i].Alpha = 0; rows[i].Leaving = true; }
            string widest = "+"; foreach (char c in Mathf.Max(sum, 1).ToString("N0")) widest += char.IsDigit(c) ? '8' : c; expWide = 24 + exp.Face.GetPreferredValues(widest).x; // 按最宽的数字留位置，滚动时不碰到后面的字
            expBody.Bump(boss ? 0.2f : 0.1f); AddMark(head, boss); if (Loud) KillSound.Play(KillSound.Kind.Kill, head ? 1.08f : boss ? 0.9f : 1);
        }
        /// <summary>单独一句，比如「护甲击碎」。击杀正在演时不打断。</summary>
        public void Say(string s) { if (Showing && !note) return; Clear(); note = true; settled = true; at = Time.unscaledTime; count = 1; roll.Set(0); expWide = 0; Begin(0, s); group.alpha = Mathf.Max(group.alpha, 0.01f); for (int i = 1; i < rows.Length; i++) rows[i].T.Alpha = rows[i].Alpha = 0; }
        private void Begin(int i, string s) { var r = rows[i]; r.T.Write(s, System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", "")); r.T.Seen = 0; r.T.Face.ForceMeshUpdate(); r.Letters = r.T.Face.textInfo.characterCount; r.Begun = r.Leaving = false; r.Alpha = 0; r.T.Alpha = 0; r.Y.Set(Line(i)); }
        private void Clear() { foreach (var m in marks) if (m.R != null) Object.Destroy(m.R.gameObject); marks.Clear(); }

        private void AddMark(bool head, bool boss)
        {
            if (marks.Count >= MaxMarks) { Object.Destroy(marks[0].R.gameObject); marks.RemoveAt(0); } var c = boss ? Boss : head ? Gold : Color.white; var r = Ui.Node("k", root); r.anchorMin = r.anchorMax = new Vector2(0.5f, 1); r.pivot = Vector2.one * 0.5f; r.sizeDelta = new Vector2(66, 66);
            var glow = Ui.Img("g", r, Ui.Alpha(c, 0), Ui.Radial); glow.rectTransform.Fill(-46, -46, -46, -46); Ui.Img("b", r, new Color(0, 0, 0, 0.7f), Ui.Skull).rectTransform.Fill(-5, -3, -5, -7); Ui.Img("s", r, c, Ui.Skull).rectTransform.Fill();
            var m = new Mark { R = r, Glow = glow, At = Time.unscaledTime, Big = boss, X = new Spring(0, Feel.Pop), Size = new Spring(2f, Feel.Quick) { To = 1 } }; marks.Add(m); for (int i = 0; i < marks.Count; i++) marks[i].X.To = Left + 34 + i * 74; m.X.Set(m.X.To); r.anchoredPosition = new Vector2(m.X.X, -40); r.localScale = Vector3.one * 2;
        }

        public void Tick()
        {
            float now = Time.unscaledTime, t = now - at, dt = Runner.Delta, gap = Calm.On ? 0 : Gap, type = Calm.On ? 0.001f : Type, end = (count - 1) * gap + type + (note ? 1f : Stay), over = end + (Calm.On ? 0 : (count - 1) * Drop) + (note ? 0 : Last);
            if (group.alpha <= 0) { if (marks.Count > 0) Clear(); return; }
            group.alpha = Mathf.MoveTowards(group.alpha, t < over ? 1 : 0, dt * (t < over ? 16 : 6)); int gone = 0;
            for (int i = 0; i < count; i++)
            {
                var r = rows[i]; float mine = t - i * gap; if (mine < 0) continue;
                if (!r.Begun)
                {
                    r.Begun = true; if (!note) { roll.To(before + Mathf.RoundToInt((sum - before) * (i + 1f) / count), Gap + 0.08f); if (i > 0) { expBody.Bump(0.05f); if (Loud) KillSound.Play(KillSound.Kind.Tick, 1 + 0.09f * i); } }
                }
                int see = Mathf.Min(r.Letters, Mathf.CeilToInt(r.Letters * mine / type)); r.T.Seen = see;
                if (i > 0 && !r.Leaving && t >= end + (Calm.On ? 0 : (i - 1) * Drop)) r.Leaving = true; if (r.Leaving) gone++; // 加成从最上面一条开始走，下面的往上补
                r.Y.To = Line(r.Leaving ? i - gone + 0.4f : i - gone); r.Y.Step(dt); r.Alpha = Mathf.MoveTowards(r.Alpha, r.Leaving ? 0 : 1, dt * (r.Leaving ? 10 : 30)); r.T.Alpha = r.Alpha; r.T.At = new Vector2(Left + (i == 0 ? expWide : 0), r.Y.X);
            }
            float ea = note ? 0 : rows[0].Alpha; exp.Alpha = ea; if (!settled && t >= (count - 1) * gap + type) { settled = true; if (count > 1 && Loud) KillSound.Play(KillSound.Kind.Settle); }
            foreach (var m in marks) { m.X.Step(dt); m.Size.Step(dt); float a = now - m.At, g = 0.6f * Mathf.Clamp01(a / 0.1f) * Mathf.Clamp01(1 - (a - 0.1f) / 0.45f); m.R.localScale = Vector3.one * m.Size.X * (m.Big ? 1.25f : 1); m.R.anchoredPosition = new Vector2(m.X.X, -40); if (m.Glow.color.a != g) m.Glow.color = Ui.Alpha(m.Glow.color, g); }
        }
        public void Off() { Clear(); group.alpha = 0; }
    }

    /// <summary>准星上的命中标记：命中是四道白短线；爆头金色、更长；破甲四片往外崩；击杀红色、转着合拢。都很短，不挡视线。</summary>
    internal sealed class HitMark
    {
        private readonly RectTransform root; private readonly Image[] arms = new Image[4], dark = new Image[4]; private Spring open = new Spring(0, Feel.Quick), turn = new Spring(0, Feel.Quick); private float at = -9, life; private KillFacts.Hit kind; private bool dead;
        private static readonly Color Head = new Color(1f, 0.76f, 0.26f), Shard = new Color(0.5f, 0.8f, 1f), Dead = new Color(1f, 0.32f, 0.26f);
        public RectTransform Root => root;
        public HitMark(Transform parent) { root = Ui.Node("hits", parent); root.anchorMin = root.anchorMax = root.pivot = Vector2.one * 0.5f; root.sizeDelta = Vector2.zero; foreach (var set in new[] { dark, arms }) for (int i = 0; i < 4; i++) { set[i] = Ui.Img("arm", root, Color.clear); var r = set[i].rectTransform; r.anchorMin = r.anchorMax = Vector2.one * 0.5f; r.pivot = new Vector2(0.5f, 0.5f); r.localRotation = Quaternion.Euler(0, 0, 45 + i * 90); } On(false); }
        private void On(bool on) { for (int i = 0; i < 4; i++) arms[i].enabled = dark[i].enabled = on; }

        public void Show(KillFacts.Hit k, bool kill)
        {
            if (k == KillFacts.Hit.None && !kill || dead && !kill && Time.unscaledTime - at < 0.22f) return; kind = k; dead = kill; at = Time.unscaledTime; life = kill ? 0.42f : k == KillFacts.Hit.Break ? 0.34f : k == KillFacts.Hit.Head ? 0.26f : 0.18f;
            open.X = kill ? 66 : k == KillFacts.Hit.Break ? 20 : 18; open.V = 0; open.To = kill ? 34 : k == KillFacts.Hit.Break ? 56 : k == KillFacts.Hit.Head ? 36 : 28; turn.X = kill ? 40 : 0; turn.V = 0; turn.To = 0; On(true);
        }
        public void Tick()
        {
            float t = Time.unscaledTime - at; if (t >= life) { if (arms[0].enabled) On(false); return; } float dt = Runner.Delta; open.Step(dt); turn.Step(dt);
            var c = dead ? Dead : kind == KillFacts.Hit.Head ? Head : kind == KillFacts.Hit.Break ? Shard : Color.white; c.a = Mathf.Clamp01((life - t) / (life * 0.45f)); bool shard = kind == KillFacts.Hit.Break && !dead; float len = dead ? 34 : kind == KillFacts.Hit.Head ? 26 : shard ? 15 : 17, wide = dead ? 7 : shard ? 9 : kind == KillFacts.Hit.Head ? 6 : 4.5f; var edge = new Color(0, 0, 0, c.a * 0.55f); root.localRotation = Quaternion.Euler(0, 0, turn.X);
            for (int i = 0; i < 4; i++) { var r = arms[i].rectTransform; var b = dark[i].rectTransform; arms[i].color = c; dark[i].color = edge; r.sizeDelta = new Vector2(wide, len); b.sizeDelta = new Vector2(wide + 4, len + 4); r.anchoredPosition = b.anchoredPosition = r.localRotation * Vector3.up * open.X; }
        }
        public void Off() { at = -9; On(false); }
    }
}
