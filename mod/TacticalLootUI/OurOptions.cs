using System;
using System.Reflection;
using Duckov.Options;
using Duckov.Options.UI;
using Motion;
using SodaCraft.Localizations;
using UnityEngine;

namespace TacticalLootUI
{
    /// <summary>设置页里我们自己加的几行。照着「奔跑方式」那一行复制，换成自己的选项。</summary>
    internal static class OurOptions
    {
        public static void Ensure(Transform panel)
        {
            var page = panel.Find("ScrollView/Viewport/Content/Common"); var src = page != null ? page.Find("UI_RunInputMode") : null; if (src == null) return;
            Name(LocalizationManager.CurrentLanguage); LocalizationManager.OnSetLanguage -= Name; LocalizationManager.OnSetLanguage += Name;
            Row<KillSoundOption>(page, src, "TL_KillSound"); Row<UiSoundOption>(page, src, "TL_UiSound"); Row<CalmOption>(page, src, "TL_ReduceMotion");
            if (SandArt.Exists) Row<MapPageOption>(page, src, "TL_MapPage"); // 上架包里没有沙盘，这一行就不出现
            Row<BasePage>(page, src, Pages.Base); Row<MenuPage>(page, src, Pages.Menu); Row<ClosurePage>(page, src, Pages.Closure); Row<MapPage>(page, src, Pages.Map); Row<LootPage>(page, src, Pages.Loot); Row<HudPage>(page, src, Pages.Hud);
        }
        private static void Row<T>(Transform page, Transform src, string name) where T : OptionsProviderBase
        {
            if (page.Find(name) != null) return; var field = typeof(OptionsUIEntry_Dropdown).GetField("provider", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException("OptionsUIEntry_Dropdown.provider");
            // 先放进没激活的节点再复制，换好选项之后它的脚本才开始运行
            var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(page, false); var row = UnityEngine.Object.Instantiate(src.gameObject, box.transform); row.name = name;
            foreach (var p in row.GetComponents<OptionsProviderBase>()) UnityEngine.Object.DestroyImmediate(p); field.SetValue(row.GetComponent<OptionsUIEntry_Dropdown>(), row.AddComponent<T>());
            row.transform.SetParent(page, false); row.transform.SetSiblingIndex(src.GetSiblingIndex() + 1); UnityEngine.Object.Destroy(box);
        }
        private static void Name(SystemLanguage _) { void Say(string key, string zh, string en) => LocalizationManager.SetOverrideText("Options_" + key, Ui.L("战术界面：" + zh, "Tactical: " + en)); Say(Pages.Hud, "局内 HUD 和击杀提示", "HUD and kill notices"); Say(Pages.Loot, "搜箱和背包", "Looting and backpack"); Say(Pages.Map, "选图和出击", "Map and deploy"); Say(Pages.Closure, "撤离结算", "Raid results"); Say(Pages.Menu, "主菜单和设置", "Main menu and settings"); Say(Pages.Base, "商店、任务等页面", "Shops, quests and more");
            LocalizationManager.SetOverrideText("Options_" + Calm.Key, Ui.L("减少动效", "Reduce motion")); LocalizationManager.SetOverrideText("Options_" + MenuSceneOption.Name, Ui.L("主菜单背景", "Main menu background")); LocalizationManager.SetOverrideText("Options_" + MapPageOption.Name, Ui.L("「去哪里」页（回基地后生效）", "Destination page (next time in base)")); LocalizationManager.SetOverrideText("Options_" + KillSound.Key, Ui.L("命中和击杀音效", "Hit and kill sounds")); LocalizationManager.SetOverrideText("Options_" + UiSound.Key, Ui.L("界面和开箱音效", "Interface and loot sounds")); }
    }

    /// <summary>减少动效：弹簧直接到位。</summary>
    internal class CalmOption : OptionsProviderBase
    {
        public override string Key => Calm.Key;
        public override string[] GetOptions() => new[] { Ui.L("关", "Off"), Ui.L("开", "On") };
        public override string GetCurrentOption() => GetOptions()[Calm.On ? 1 : 0];
        public override void Set(int index) => OptionsManager.Save(Key, index);
    }

    /// <summary>主菜单背景：鸭子的屋子，或者原版。屋子还会让菜单露面时顿一下，没收住之前默认用原版。</summary>
    internal class MenuSceneOption : OptionsProviderBase
    {
        public const string Name = "TL_MenuScene"; 
#pragma warning disable 0414 // 上架版里没人读它
        private static int now = -1;
#pragma warning restore 0414
        public static bool On => false;
        public override string Key => Name;
        public override string[] GetOptions() => new[] { Ui.L("原版", "Vanilla"), Ui.L("鸭子的屋子（试用）", "Duck's room (trial)") };
        public override string GetCurrentOption() => GetOptions()[On ? 1 : 0];
        public override void Set(int index) { now = index; OptionsManager.Save(Key, index); }
    }

    /// <summary>「去哪里」页：一整张沙盘，或者原来的卡片。</summary>
    internal class MapPageOption : OptionsProviderBase
    {
        public const string Name = "TL_MapPage"; private static int now = -1; public static bool On { get { if (now < 0) now = OptionsManager.Load(Name, 0); return now == 0; } }
        public override string Key => Name;
        public override string[] GetOptions() => new[] { Ui.L("沙盘地图", "Diorama map"), Ui.L("卡片", "Cards") };
        public override string GetCurrentOption() => GetOptions()[On ? 0 : 1];
        public override void Set(int index) { now = index; OptionsManager.Save(Key, index); }
    }

    /// <summary>界面音效的大小。选「原版」时完全不插手。</summary>
    internal class UiSoundOption : OptionsProviderBase
    {
        public override string Key => UiSound.Key;
        public override string[] GetOptions() => new[] { Ui.L("原版", "Vanilla"), Ui.L("小", "Low"), Ui.L("中", "Medium"), Ui.L("大", "High") };
        public override string GetCurrentOption() => GetOptions()[UiSound.Level];
        public override void Set(int index) { OptionsManager.Save(Key, index); UiSound.Play("find3"); }
    }

    /// <summary>命中和击杀音效的大小。选「原版」时我们的不响，游戏自带的照旧。</summary>
    internal class KillSoundOption : OptionsProviderBase
    {
        public override string Key => KillSound.Key;
        public override string[] GetOptions() => new[] { Ui.L("原版", "Vanilla"), Ui.L("小", "Low"), Ui.L("中", "Medium"), Ui.L("大", "High") };
        public override string GetCurrentOption() => GetOptions()[KillSound.Level];
        public override void Set(int index) { OptionsManager.Save(Key, index); KillSound.Play(KillSound.Kind.Kill); }
    }
}
