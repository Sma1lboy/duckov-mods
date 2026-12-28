using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Duckov.Modding;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Contracts
{
    /// <summary>开关和强度。存在 LocalLow/TeamSoda/Duckov/Contracts/settings.json，删掉就回到默认。</summary>
    internal sealed class Settings
    {
        public bool on = true, jobs = true, leak = true, drop = true, squad = true, exit = true, prize = true, pressure = true, minor = true; /* 0 没有，1 少，2 平常，3 多 */ public int strength = 2; /* 进图后自动把单子递上来 */ public bool offer = true; /* 原版、工坊模组、我们自己的模组都没占 B；J 是枪模的检视 */ public string key = "B";
        public static Settings Now = new Settings(); public static string Home => Path.Combine(Application.persistentDataPath, "Contracts"); private static string File1 => Path.Combine(Home, "settings.json");
        public static Key Board => Enum.TryParse<Key>(Now.key, true, out var k) && k != Key.None ? k : Key.B;
        /// <summary>设置面板给的是旧式键名，换成新式的。认不出来就不改。</summary>
        public static bool Bind(KeyCode c) { var n = c.ToString().Replace("Alpha", "Digit").Replace("Keypad", "Numpad").Replace("Control", "Ctrl").Replace("Return", "Enter"); if (c == KeyCode.None || !Enum.TryParse<Key>(n, true, out var k) || k == Key.None) return false; Now.key = k.ToString(); Write(); return true; }
        private static KeyCode Old => Enum.TryParse<KeyCode>(Board.ToString().Replace("Digit", "Alpha").Replace("Numpad", "Keypad").Replace("Ctrl", "Control").Replace("Enter", "Return"), true, out var c) ? c : KeyCode.B;
        public static void Read() { try { if (!File.Exists(File1)) Write(); /* 没装设置面板的人要有文件可改 */ else Now = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(File1)) ?? new Settings(); } catch (Exception e) { Log.Warn("设置读不了，用默认的：" + e.Message); Now = new Settings(); } }
        /// <summary>接到工坊的 ModSetting 面板。没装或接口变了就跳过，仍可手改 settings.json。</summary>
        public static void Panel(ModInfo info)
        {
            try
            {
                var ui = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "ModSetting").SelectMany(a => a.GetTypes()).FirstOrDefault(t => t.GetMethod("AddToggle", BindingFlags.Public | BindingFlags.Static) != null); if (ui == null) return; var toggle = ui.GetMethod("AddToggle", BindingFlags.Public | BindingFlags.Static); var slider = ui.GetMethods().First(m => m.Name == "AddSlider" && m.GetParameters().Length > 6 && m.GetParameters()[4].ParameterType == typeof(int));
                void T(string k, string zh, string en, bool v, Action<bool> set) => toggle.Invoke(null, new object[] { info, "contracts_" + k, Text.L(zh, en), v, (Action<bool>)(b => { set(b); Write(); }) }); var n = Now;
                T("on", "局内悬赏与事件（下一局生效）", "Bounties and raid events (next raid)", n.on, b => Now.on = b); slider.Invoke(null, new object[] { info, "contracts_strength", Text.L("事件强度（0 没有 / 1 少 / 2 平常 / 3 多）", "Event strength (0 none / 1 few / 2 normal / 3 many)"), n.strength, 0, 3, (Action<int>)(v => { Now.strength = v; Write(); }), 5 });
                ui.GetMethods().FirstOrDefault(m => m.Name == "AddKeybindingWithDefault")?.Invoke(null, new object[] { info, "contracts_key", Text.L("打开悬赏单的键（手柄按住十字键下）", "Bounty board key (hold D-pad down on a pad)"), Old, KeyCode.B, (Action<KeyCode>)(c => Bind(c)) });
                T("jobs", "悬赏单", "Bounties", n.jobs, b => Now.jobs = b); T("leak", "拿着目标物会暴露位置", "Carrying the target leaks your position", n.leak, b => Now.leak = b); T("drop", "空投", "Airdrops", n.drop, b => Now.drop = b); T("squad", "佣兵进场", "Merc squads", n.squad, b => Now.squad = b); T("exit", "撤离点改道", "Moving exits", n.exit, b => Now.exit = b); T("prize", "标出一件值钱的东西", "Mark one valuable item", n.prize, b => Now.prize = b); T("pressure", "第八分钟起有搜捕队", "Hunters after 8 minutes", n.pressure, b => Now.pressure = b); T("minor", "小事件：限时撤离点、警报箱", "Small events: timed exit, alarm crate", n.minor, b => Now.minor = b);
            }
            catch (Exception e) { Log.Warn("设置面板没接上：" + e.Message); }
        }
        public static void Write() { try { Directory.CreateDirectory(Home); File.WriteAllText(File1, JsonConvert.SerializeObject(Now, Formatting.Indented)); } catch (Exception e) { Log.Warn("设置写不了：" + e.Message); } }
    }
}
