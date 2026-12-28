using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duckov;
using Duckov.Modding;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>进门资料：游戏版本，以及所有会影响玩法的模组和它们的内容校验值。</summary>
    internal static class Mods
    {
        /// <summary>只改自己界面的模组，不要求一致。</summary>
        private static readonly HashSet<string> own = new HashSet<string> { "TacticalLootUI", "LastCall" };
        private static readonly Dictionary<string, (long stamp, ulong hash)> cache = new Dictionary<string, (long, ulong)>();
        public static string Folder => Path.Combine(Application.persistentDataPath, "NetCoop");

        /// <summary>以前单独的「联机合作」NetCoop，或测试时叫 Coop 的那份还开着。它们和本模组改同一批地方，同时开会打架，所以不进入合作。</summary>
        public static bool Clash { get { foreach (var m in ModManager.modInfos) if ((m.name == "Coop" || m.name == "NetCoop") && ModManager.IsModActive(m, out _)) return true; return false; } }
        public static string ClashText => Ui.L("旧的测试版「合作」或「联机合作」还开着。请在主菜单「模组」里停用，重启游戏后再来", "An old test version of this mod is still on. Turn it off under Mods in the main menu, then restart the game");

        public static Hello Mine(string name)
        {
            var h = new Hello { Protocol = Proto.Version, Game = GameMetaData.Instance.Version.ToString(), Name = name }; var skip = new HashSet<string>(own); var f = Path.Combine(Folder, "本地模组.txt");
            try { if (File.Exists(f)) foreach (var l in File.ReadAllLines(f)) if (l.Trim().Length > 0) skip.Add(l.Trim()); } catch (IOException e) { Debug.LogWarning("[NetCoop] 读不了 " + f + ": " + e.Message); }
            // 同一个模组可能有两份（工坊一份，Mods 目录一份），名字一样，游戏只加载其中一份：只报真正加载的那份
            foreach (var m in ModManager.modInfos) if (!skip.Contains(m.name) && ModManager.IsModActive(m, out var on) && on.info.path == m.path) {
                h.Mods.Add(new ModEntry { Name = m.name, Title = m.displayName + (string.IsNullOrEmpty(m.version) || m.version == "?" || (m.displayName ?? "").Contains(m.version) ? "" : " " + m.version), Hash = Mix(HashOf(m.path), m.version) });
                foreach (var t in tables) if (HasMap(Path.Combine(m.path, t))) h.Mods.Add(new ModEntry { Name = m.name + "/" + t, Title = m.displayName + Ui.L(" 的 ", ": ") + t, Hash = Table(m.name, m.path, t) });
            }
            return h;
        }

        /// <summary>模组自带的地图布局，也要一样：地图不同会站在墙里。不点名是哪个模组，这个 dll 是对外的。</summary>
        private static readonly string[] tables = { "layout.json", "layout_broken.json" };
        /// <summary>别的模组也可能有同名文件（比如界面布局），里面写着箱子和撤离点的才是地图。读不了的也算，宁可拦下。</summary>
        private static bool HasMap(string f) { try { return File.Exists(f) && IsMap(File.ReadAllText(f)); } catch (IOException) { return true; } }
        internal static bool IsMap(string text) => text.Contains("\"lootTables\"") && text.Contains("\"exits\"");
        /// <summary>模组自带的一份，加上玩家放在存档目录里覆盖它的一份。换行和空白不算差别。</summary>
        private static ulong Table(string mod, string dir, string file)
        {
            ulong h = Start; foreach (var f in new[] { Path.Combine(dir, file), Path.Combine(Application.persistentDataPath, mod, file) }) { string t = "-"; try { if (File.Exists(f)) t = File.ReadAllText(f); } catch (IOException e) { Debug.LogWarning("[NetCoop] 读不了 " + f + ": " + e.Message); t = "?"; } h = Mix(h, new string(t.Where(c => !char.IsWhiteSpace(c) && c != '\uFEFF').ToArray())); } return h;
        }
        private const ulong Start = 14695981039346656037; private static ulong Mix(ulong h, string s) { foreach (var b in System.Text.Encoding.UTF8.GetBytes((s ?? "") + "\n")) h = (h ^ b) * 1099511628211; return h; }

        /// <summary>文件夹里所有 dll 的 FNV-1a 校验值。只用来发现版本不同，不防有意伪造。</summary>
        private static ulong HashOf(string dir)
        {
            try
            {
                var files = Directory.GetFiles(dir, "*.dll", SearchOption.AllDirectories).OrderBy(x => Path.GetFileName(x), StringComparer.Ordinal).ToArray(); long stamp = files.Sum(x => File.GetLastWriteTimeUtc(x).Ticks ^ new FileInfo(x).Length); if (cache.TryGetValue(dir, out var c) && c.stamp == stamp) return c.hash;
                ulong h = Start; foreach (var x in files) foreach (var b in File.ReadAllBytes(x)) h = (h ^ b) * 1099511628211; cache[dir] = (stamp, h); return h;
            }
            catch (Exception e) { Debug.LogWarning("[NetCoop] 算不出模组校验值 " + dir + ": " + e.Message); return 0; }
        }
    }
}
