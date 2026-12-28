using System;
using System.Linq;
using Duckov.Options;
using LeTai.Asset.TranslucentImage;
using TMPro;
using UnityEngine;

namespace TacticalLootUI
{
    /// <summary>哪些页用我们的界面。设置里随时能改，换图、回菜单时才生效，免得一页开着的时候一半新一半旧。</summary>
    internal static class Pages
    {
        public const string Hud = "TL_Page_Hud", Loot = "TL_Page_Loot", Map = "TL_Page_Map", Closure = "TL_Page_Closure", Menu = "TL_Page_Menu", Base = "TL_Page_Base";
        private static readonly string[] keys = { Hud, Loot, Map, Closure, Menu, Base }; private static bool[] on = { true, true, true, true, true, true };
        public static bool On(string key) => on[Array.IndexOf(keys, key)];
        public static bool Saved(string key) => OptionsManager.Load(key, 1) == 1;
        public static void Refresh() => on = keys.Select(Saved).ToArray();
        /// <summary>字体和毛玻璃材质平时由先出现的那一页顺手记下。那一页关掉时，从原版节点上借，别的页才不会缺字。</summary>
        public static void Borrow(Transform from)
        {
            if (from == null) return; if (Ui.GlassMat == null) Ui.GlassMat = from.GetComponentsInChildren<TranslucentImage>(true).Select(g => g.material).FirstOrDefault(m => m != null);
            if (Ui.Font == null) { var fonts = from.GetComponentsInChildren<TextMeshProUGUI>(true).Where(t => t.font != null).Select(t => t.font).ToList(); Ui.Font = fonts.FirstOrDefault(f => f.name.Contains("Resource")) ?? fonts.FirstOrDefault(); }
        }
    }

    /// <summary>设置里的一行：这一页用我们的，还是原版。</summary>
    internal abstract class PageOption : OptionsProviderBase
    {
        public override string[] GetOptions() => new[] { Ui.L("开", "On"), Ui.L("原版（换图后生效）", "Vanilla (after next load)") };
        public override string GetCurrentOption() => GetOptions()[Pages.Saved(Key) ? 0 : 1];
        public override void Set(int index) => OptionsManager.Save(Key, index == 0 ? 1 : 0);
    }
    internal class HudPage : PageOption { public override string Key => Pages.Hud; }
    internal class LootPage : PageOption { public override string Key => Pages.Loot; }
    internal class MapPage : PageOption { public override string Key => Pages.Map; }
    internal class ClosurePage : PageOption { public override string Key => Pages.Closure; }
    internal class MenuPage : PageOption { public override string Key => Pages.Menu; }
    internal class BasePage : PageOption { public override string Key => Pages.Base; }
}
