using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;

namespace Gunsmith
{
    /// <summary>右侧面板的「弹药」页：同口径的几种弹放一起，对没甲和 1 到 6 级甲各要几枪，再直说该带哪种。</summary>
    internal sealed partial class Bench
    {
        private static readonly int[] Vests = { 0, 32, 33, 2, 34, 35, 885 }; private sealed class Load1 { public Item Kind; public Round Round; public int[] Shots; public int Own; public double Price; public bool Sold; } private readonly List<Load1> loads = new List<Load1>(); private TextMeshProUGUI told;
        private static Vest VestOf(int type) { var v = type == 0 ? null : ItemAssetsCollection.GetPrefab(type); return v == null ? default : new Vest { Type = type, Level = v.Quality, Armor = v.Modifiers.Where(m => m.Key == "BodyArmor").Sum(m => m.Value), Max = v.MaxDurability }; }
        private Round RoundOf(Item b, Func<string, float> g)
        {
            float C(string k, float or = 0) { var e = b.Constants.GetEntry(k.GetHashCode()); return e == null ? or : e.GetFloat(); } var who = CharacterMainControl.Main; int n = Mathf.Max(1, Mathf.RoundToInt(g("ShotCount"))); float all = g("Damage") * C("damageMultiplier", 1) * (who != null ? who.GunDamageMultiplier : 1), one = all / n; if (g("Damage") > 1 && one < 1) one = 1;
            return new Round { Type = b.TypeID, Name = b.DisplayName, Pellets = n, Damage = one, Pierce = g("ArmorPiercing") + C("ArmorPiercingGain"), Crit = g("CritDamageFactor") + C("CritDamageFactorGain"), Rate = g("ShootSpeed") };
        }
        private void AmmoPage()
        {
            loads.Clear(); var rule = Rival.Rule; var sale = Bill.OnSale(); var vests = Vests.Select(VestOf).ToArray(); foreach (var b in Field.Bullets(Real)) { var r = RoundOf(b, baseline); bool sold = sale.TryGetValue(b.TypeID, out var at); loads.Add(new Load1 { Kind = b, Round = r, Shots = vests.Select(v => Impact.Shots(r, v, Field.Hp, false, rule)).ToArray(), Own = bags.Sum(i => i == null ? 0 : i.Where(x => x != null && x.TypeID == b.TypeID).Sum(x => x.StackCount)), Sold = sold, Price = sold ? at.price : b.Value }); }
            slotName.text = Ui.L("弹药", "Ammo"); slotPart.text = Ui.L("打倒一个 100 血的人要几枪，都打身体", "Shots to down 100 health, body only"); if (loads.Count == 0) { empty.text = Ui.L("这把枪不用子弹", "This gun takes no ammo"); return; }
            told = Ui.Label("told", list, Advice(), 19, Ui.Text); told.enableWordWrapping = true; told.lineSpacing = 6; Snug(told, 13); told.rectTransform.At(16, 4, 384, 104); float y = 112; Ui.Label("h0", list, Ui.L("甲", "Armor"), 16, Ui.Dim).rectTransform.At(18, y, 40, 26); for (int v = 0; v < Vests.Length; v++) Ui.Label("h", list, v == 0 ? Ui.L("无", "No") : v.ToString(), 16, Ui.Dim, TextAlignmentOptions.Center).rectTransform.At(Col(v), y, 48, 26); y += 30;
            bool live = Field.Can(Real); foreach (var l in loads)
            {
                var it = l; string note = l.Own > 0 ? Ui.L("有 " + l.Own + " 发", "Have " + l.Own) : l.Sold ? "$" + l.Price.ToString("N0") : Ui.L("商人没有", "Not in shops"); var s = Line1(l.Kind.DisplayName, "", note, 84, ref y, () => told.text = "<b>" + it.Kind.DisplayName + "</b>" + Ui.L("：", ": ") + Impact.Say(it.Shots, Zh) + "\n<color=#8FA1A4><size=17>" + More(it) + "</size></color>", live ? () => { if (!busy && !working) Field.Go(Real, bags, view, it.Kind.TypeID).Forget(); } : (Action)null);
                for (int v = 0; v < Vests.Length; v++) { int n = l.Shots[v], bare = Mathf.Max(1, l.Shots[0]); var c = Ui.Label("c", s.Root, n == 0 ? "×" : n.ToString(), 22, n == 0 || n > bare * 3 ? Bad : n <= Mathf.CeilToInt(bare * 1.5f) ? Good : Ui.Text, TextAlignmentOptions.Center); c.fontStyle = FontStyles.Bold; c.rectTransform.At(Col(v) - 4, 45, 48, 32); }
            }
            list.sizeDelta = new Vector2(0, y); if (live) { Foot(40); Ui.Label("tip", foot, Ui.L("点一种弹，拿它去靶场打两枪", "Click one to try it on the range"), 16, Ui.Dim, TextAlignmentOptions.Center).rectTransform.At(16, 2, 408, 28); }
        }
        private static float Col(int v) => 58 + v * 50;
        private string More(Load1 l) { float t = Impact.Seconds(l.Round, l.Shots[3]); return l.Shots[3] == 0 ? Ui.L("3 级甲打不动", "No damage through level 3") : Ui.L($"3 级甲 {l.Shots[3]} 枪，按住打 {t:0.0} 秒", $"Level 3: {l.Shots[3]} shots, {t:0.0}s") + Ui.L($"　约 ${l.Price * l.Shots[3]:N0}", $", about ${l.Price * l.Shots[3]:N0}"); }
        /// <summary>每级甲带哪种弹就够，相邻同一种的并成一句。</summary>
        private string Advice()
        {
            var loads = this.loads.Where(l => l.Own > 0 || l.Sold || Bazaar.There).ToList(); if (loads.Count == 0) loads = this.loads; var pick = Impact.Best(loads.Select(l => l.Shots).ToArray(), loads.Select(l => l.Price).ToArray()); var say = new List<string>();
            for (int a = 0; a < pick.Length;) { int b = a; while (b + 1 < pick.Length && pick[b + 1] == pick[a]) b++; string who = a == b ? a == 0 ? Ui.L("没甲", "No armor") : Ui.L(a + " 级甲", "Level " + a) : a == 0 ? b == pick.Length - 1 ? Ui.L("几级甲都", "Any armor") : Ui.L("没甲到 " + b + " 级", "Up to level " + b) : Ui.L(a + " 到 " + b + " 级甲", "Levels " + a + "–" + b); say.Add(who + (pick[a] < 0 ? Ui.L("：打不动", ": no damage") : Ui.L("：带 ", ": ") + loads[pick[a]].Kind.DisplayName + Ui.L(" 就够", ""))); a = b + 1; } return string.Join("\n", say);
        }
    }
}
