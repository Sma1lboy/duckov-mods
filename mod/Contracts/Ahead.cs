using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Duckov;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using Saves;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Contracts
{
    /// <summary>
    /// 「去哪里」页上今天的悬赏：出发前先挑一张，进了那张图自动接上，再点一次就不要了。只管下一局；去了别的图就作废，不罚。
    /// 位置由「战术界面」留好（节点 Bounty_Slot_Map），没装它或分屏时就不画，进图后照样能接。
    /// </summary>
    internal sealed class Ahead : MonoBehaviour
    {
        private const string Slot = "Bounty_Slot_Map", Key = "Contracts_Next"; private float look; private uint drawn; private readonly List<(Image tint, TextMeshProUGUI say)> cards = new List<(Image, TextMeshProUGUI)>(); private bool zh; private Page page; private bool open;
        private static uint Next => RaidUtilities.CurrentRaid.ID + 1;
        public static uint Seed(uint raid) => raid * 7919u + (uint)SavesSystem.CurrentSlot * 104729u + 17;
        internal static string MapName(Job j) => Text.L("零号区", "Ground Zero"); internal static string Scene(Job j) => "Level_GroundZero_Main";
        public static List<Job> Deal(uint raid) => Board.Ahead(Seed(raid), EXPManager.Level, GroundZero.Known);
        /// <summary>给第几局挑了哪一张；没挑是 -1。</summary>
        public static int Picked(uint raid) { var s = SavesSystem.Load<string>(Key); if (string.IsNullOrEmpty(s)) return -1; var p = s.Split('|'); return p.Length == 2 && p[0] == raid.ToString() && int.TryParse(p[1], out var i) ? i : -1; }
        public static void Pick(int i) => SavesSystem.Save(Key, Picked(Next) == i ? "" : Next + "|" + i);
        /// <summary>进图后取出来：图对得上才给。</summary>
        public static Job Take(string map) { int i = Picked(RaidUtilities.CurrentRaid.ID); if (i < 0) return null; var l = Deal(RaidUtilities.CurrentRaid.ID); return i < l.Count && l[i].map == map ? l[i] : null; }

        private void Update()
        {
            var v = View.ActiveView as MapSelectionView; if (v == null) { open = false; return; } if (!Settings.Now.on || !Settings.Now.jobs) return; if (Time.unscaledTime < look && open) return; look = Time.unscaledTime + 0.5f;
            var slot = v.transform.Find(Slot) as RectTransform; if (slot == null) { look = 0; return; } var mine = slot.Find("Contracts_Ahead"); if (mine == null || drawn != Next || zh != Text.Zh) { if (mine != null) Destroy(mine.gameObject); Draw(slot); } if (!open) { open = true; page.Reset(); page.Turn(true); Paint(); }
        }
        private void Draw(RectTransform slot)
        {
            Skin.Borrow(); drawn = Next; zh = Text.Zh; cards.Clear(); page = new Page(0.05f); open = false; var jobs = Deal(drawn); if (jobs.Count == 0) return; var root = Ui.Node("ahead", slot).Fill(); root.name = "Contracts_Ahead"; const float Gap = 20, H = 170; float w = (1736 - Gap * (jobs.Count - 1)) / jobs.Count;
            for (int n = 0; n < jobs.Count; n++)
            {
                int i = n; var j = jobs[n]; var g = Ui.Glass("card", root, 0.62f, 24); g.raycastTarget = true; g.rectTransform.At(n * (w + Gap), 0, w, H); var tint = Ui.Img("tint", g.transform, Color.clear, Ui.Round(24)); tint.type = Image.Type.Sliced; tint.rectTransform.Fill(); var glow = Ui.Img("glow", g.transform, new Color(1, 1, 1, 0), Ui.Round(24)); glow.type = Image.Type.Sliced; glow.rectTransform.Fill(); var t = g.transform;
                var icon = Ui.Img("icon", t, Hud.Gold, Icons.Of(j.kind == Kind.Fetch ? "fetch" : "leave")); icon.preserveAspect = true; icon.rectTransform.At(26, 26, 60, 60); var title = Skin.Word("title", t, 32, Color.white, TextAlignmentOptions.Left, true); title.text = j.Title(Text.Zh); title.enableAutoSizing = true; title.fontSizeMin = 24; title.fontSizeMax = 32; title.rectTransform.At(106, 20, w - 130, 40);
                var where = Skin.Word("where", t, 25, Ui.Text); where.text = MapName(j) + " · " + Line(j); where.rectTransform.At(106, 62, w - 130, 34);
                var pay = Skin.Word("pay", t, 36, Hud.Gold, TextAlignmentOptions.Left, true); pay.text = "¥" + j.pay.ToString("N0"); pay.rectTransform.At(26, 110, 170, 44); float x = 200; foreach (var good in j.goods) { var p = ItemAssetsCollection.GetPrefab(good.id); if (p == null) continue; var pic = Ui.Img("good", t, Color.white, p.Icon); pic.preserveAspect = true; pic.rectTransform.At(x, 110, 44, 44); x += 52; }
                var say = Skin.Word("say", t, 25, Ui.Dim, TextAlignmentOptions.Right, true); say.rectTransform.At(w - 226, 114, 200, 36); cards.Add((tint, say)); var b = g.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => { bool was = Picked(Next) == i; Pick(i); Sfx.Play(was ? "beep" : "take", 0.8f); Paint(); }); Press.On(b, glow); page.Add(g, 0, 60, 0.97f);
            }
            Paint();
        }
        internal static string Line(Job j) => j.kind == Kind.Fetch ? Text.Zh ? j.at.zh : j.at.en : Text.L($"先搜 {j.boxes} 个箱子", $"search {j.boxes} containers first");
        internal static List<Job> Coming => Deal(Next); internal static int Chosen => Picked(Next);
        private void Paint() { int k = Picked(Next); for (int i = 0; i < cards.Count; i++) { cards[i].tint.color = i == k ? Ui.Alpha(Ui.Green, 0.2f) : Color.clear; cards[i].say.text = i == k ? Text.L("已接，出发就做", "Taken") : Text.L("接下", "Take"); cards[i].say.color = i == k ? Color.white : Ui.Dim; } }
    }

    /// <summary>给别的模组画「下一局的悬赏」用，按名字反射调用（战术界面的沙盘地图页）。名字和字段顺序是约定，别改。</summary>
    public static class BountyLink
    {
        /// <summary>每张一行：序号 int、场景编号 string、标题 string、地点或条件 string、报酬 int、图标名 string（fetch 或 leave）、接了没有 bool、奖励物品编号 int[]。关掉或没有时是空的。</summary>
        public static object[][] Today()
        {
            if (!Settings.Now.on || !Settings.Now.jobs) return new object[0][]; int k = Ahead.Chosen;
            return Ahead.Coming.Select((j, i) => new object[] { i, Ahead.Scene(j), j.Title(Text.Zh), Ahead.Line(j), (int)j.pay, j.kind == Kind.Fetch ? "fetch" : "leave", i == k, j.goods.Select(g => g.id).ToArray() }).ToArray();
        }
        /// <summary>接第几张；再点一次就是不要。</summary>
        public static void Take(int i) { if (i >= 0 && i < Today().Length) Ahead.Pick(i); }
    }
}
