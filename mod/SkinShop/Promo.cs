using System.Collections.Generic;
using System.Linq;
using Motion;
using SkinShop.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>宣传页：整屏一张画。这款皮肤自己的布景、标题字，枪是真的，点配色当场换。小格子和竖屏还用原来那一栏。</summary>
    public sealed partial class ShopView
    {
        private bool Promo => tab == 0 && !home && Grand; private RectTransform poster, dock; private string posterOf = "", dockOf = ""; private IEnumerator<int> making; private RawImage inkTone; private Btn oddsBtn; private readonly List<(int gun, Btn b)> gunBtns = new List<(int, Btn)>(); private readonly List<Chip> chips = new List<Chip>();
        /// <summary>一张小枪图卡。选中的展开，写出名字和概率。</summary>
        private class Chip { public int C; public Btn B; public RawImage Pic; public CanvasGroup Words; public Spring W; }
        private const float Small = 108, Wide = 246, Tall = 96;
        private static string Pct(double v) => v >= 0.0995 ? (v * 100).ToString("0.#") + "%" : (v * 100).ToString("0.0#") + "%";
        private static string Slogan(string line) => line switch { Lines.Storm => L("碎钻封在枪身里，转一下亮一片", "Cut diamonds sealed in the frame. Turn it and it lights up"), "amber" => L("机芯封在琥珀里，迎着光看得见齿轮", "A clockwork heart sealed in amber. Hold it to the light"), "xray" => L("外壳是透的，每个零件怎么动都看得见", "A clear shell. Watch every part move"), _ => "" };

        /// <summary>页面只搭一次，之后换枪、换配色、付了钱都只改动到的地方。</summary>
        private void SyncPromo()
        {
            string key = Kind.Id + "|" + W + "|" + H + "|" + Ui.Zh; if (poster == null || posterOf != key) { DropPromo(); posterOf = key; poster = Ui.Node("poster", box).Fill(); poster.SetSiblingIndex(0); making = MakePromo(poster); return; } if (making == null) DressPromo();
        }
        private void DropPromo() { making = null; dockOf = ""; dock = null; chips.Clear(); gunBtns.Clear(); if (poster != null) { poster.gameObject.SetActive(false); Destroy(poster.gameObject); poster = null; } }
        /// <summary>一格搭一块，打开时不会顿。</summary>
        private IEnumerator<int> MakePromo(RectTransform r)
        {
            var kind = Kind; float full = page.rect.width, high = page.rect.height, ox = (full - W) / 2, oy = (high - H) / 2; const float left = 8; void Shade(string n, float x, float y, float w, float h, float a, bool side) => Ui.Img(n, r, new Color(0.004f, 0.006f, 0.010f, a), 0, Fall(side)).rectTransform.At(x, y, w, h); Shade("low", -ox, H + oy - 430, full, 430, 0.92f, false); Shade("side", -ox, -oy, full * 0.46f, high, 0.62f, true);
            var t = Kit.Tex("题_" + kind.Id + "_白"); float th = 226, tw = th * t.width / t.height; foreach (var n in new[] { "白", "彩" }) { var im = Ui.Node("title", r).At(left - 22, -6, tw, th).gameObject.AddComponent<RawImage>(); im.texture = Kit.Tex("题_" + kind.Id + "_" + n); im.raycastTarget = false; if (n == "彩") inkTone = im; } yield return 0;
            Ui.Label("slogan", r, L("", kind.En + ".  ") + Slogan(kind.Id), 27, Ui.Alpha(Color.white, 0.86f)).rectTransform.At(left + 6, 222, 1050, 40); var odds = Ui.Glass("odds", r, 14); odds.rectTransform.At(left + 4, 280, 176, 54); oddsBtn = Ui.Button("rates", odds.transform, L("概率和规则", "Odds & rules"), 24, () => { rates = !rates; Refresh(); }, 14); oddsBtn.Rect.Fill(); oddsBtn.label.margin = new Vector4(0, -14, 0, -14); oddsBtn.label.Snug(); var all = Ui.Glass("all", r, 14); all.rectTransform.At(left + 192, 280, 150, 54); Ui.Button("home", all.transform, L("全部皮肤", "All skins"), 24, () => Back(), 14).Rect.Fill(); yield return 0;
            if (Shelf.Count() > 1) foreach (int by in new[] { -1, 1 }) { int d = by; var g = Ui.Glass("arrow", r, 22); g.rectTransform.At(d < 0 ? left : W - 72, (H - 88) / 2 - 20, 64, 88); Ui.Button("arrow" + d, g.transform, d < 0 ? "‹" : "›", 44, () => Step(d), 22).Rect.Fill(); }
            float gx = left; foreach (int g0 in Vault.Guns.Where(g => Lines.Of(g)?.Id == kind.Id).ToArray()) { int g = g0; var gb = Ui.Glass("gun", r, 14); gb.rectTransform.At(gx, H - Tall - 106, 150, 54); var b = Ui.Button("gun" + g, gb.transform, Vault.GunName(g), 24, () => { if (gun == g) return; gun = g; Refresh(); }, 14); b.Rect.Fill(); gunBtns.Add((g, b)); gx += 160; } yield return 0;
            int many = kind.Tones.Length; var tray = Ui.Glass("tray", r, 20).rectTransform; tray.At(left, H - Tall - 40, 32 + (many - 1) * (Small + 8) + Wide, Tall + 32); yield return 0;
            for (int i = 0; i < many; i++)
            {
                int c = Cycle[i]; var b = Ui.Button("c" + c, tray, "", 22, () => { if (tint == c) return; tint = c; Refresh(); }, 14); var pane = Ui.Img("clip", b.transform, new Color(0.01f, 0.014f, 0.02f, 1), 12); pane.rectTransform.At(4, 4, Small - 8, Tall - 8); pane.gameObject.AddComponent<Mask>().showMaskGraphic = true; var im = Ui.Node("im", pane.transform).Fill().gameObject.AddComponent<RawImage>(); im.raycastTarget = false; im.uvRect = Fit((Small - 8) / (Tall - 8), 480f / 380);
                var words = Ui.Node("words", b.transform).At(Small + 6, 0, Wide - Small - 12, Tall).gameObject.AddComponent<CanvasGroup>(); words.blocksRaycasts = false; Ui.Label("n", words.transform, L(kind.Tones[c].Zh, kind.Tones[c].En), 27, Color.white, TextAlignmentOptions.Left, true).At1(Wide - Small - 12); Ui.Label("p", words.transform, Pct(O.Chance(kind, c)), 23, Ui.Alpha(Color.white, 0.82f)).rectTransform.At(0, 52, Wide - Small - 12, 32);
                chips.Add(new Chip { C = c, B = b, Pic = im, Words = words, W = new Spring(c == tint ? Wide : Small, Feel.Pop) }); if (i % 2 == 1) { Fan(0); yield return 0; }
            }
            Fan(0); dock = Ui.Glass("dock", r, 22).rectTransform; dock.At(W - 568, H - 184, 560, 176); yield return 0; DressPromo();
        }
        /// <summary>换成现在这把枪、这个配色、这些钱。</summary>
        private void DressPromo()
        {
            inkTone.color = Style.Of(Kind.Id, tint).Glow; pic.Tint = Hue(Kind, tint); oddsBtn.Select(rates); foreach (var (g, b) in gunBtns) b.Select(g == gun); foreach (var c in chips) { c.B.Select(c.C == tint); c.W.To = c.C == tint ? Wide : Small; var t = Thumbs.Of(gun, new Look { Line = Kind.Id, Template = c.C, Fine = true, Wear = 0.01f, Seed = 7, Clear = true }); if (c.Pic.texture != t) c.Pic.texture = t; }
            int left = Gacha.Left(S, O); string key = left + "|" + S.tickets + "|" + (Vault.PriceOf(1) <= Vault.Funds) + (Vault.PriceOf(10) <= Vault.Funds); if (key == dockOf) return; dockOf = key; for (int i = dock.childCount - 1; i >= 0; i--) if (dock.GetChild(i).name != "SS_rim") Destroy(dock.GetChild(i).gameObject);
            Ui.Label("pity", dock, L($"再抽 {left} 次以内必出极品", $"Exquisite guaranteed within {left}"), 24, Color.white, TextAlignmentOptions.Center).rectTransform.At(16, 14, 528, 40); Buy(dock, 1, 16, 68, 208, false); Buy(dock, 10, 236, 68, 308, true);
        }
        /// <summary>小图卡一张推着一张，展开和收起都带一点回弹。</summary>
        private void Fan(float dt) { float x = 16; for (int i = 0; i < chips.Count; i++) { var c = chips[i]; if (dt > 0) c.W.Step(dt); c.B.Rect.At(x, 16, c.W.X, Tall); c.Words.alpha = Mathf.Clamp01((c.W.X - Small) / (Wide - Small) * 1.6f - 0.6f); x += c.W.X + 8; } }
        private void TickPromo() { if (poster == null) return; if (making != null) using (Lag.Do("搭宣传页")) { if (!making.MoveNext()) making = null; } else if (chips.Any(c => !c.W.Still(0.2f))) Fan(Mathf.Min(0.05f, Time.unscaledDeltaTime)); }
    }
}
