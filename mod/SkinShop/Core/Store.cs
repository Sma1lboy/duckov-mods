using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace SkinShop.Core
{
    /// <summary>
    /// 存盘，做法和「交易行」一样。每次写一个新文件（文件名就是编号），写稳了再把编号记进原版存档；原版存档落盘的那一刻两边一起生效。
    /// 中途断电：原版存档还指着上一个编号，上一个文件也还在，钱和皮肤仍然对得上。读旧备份存档时，也能找回当时那一份。
    /// </summary>
    public sealed class Store
    {
        public const string Key = "SkinShop_Revision"; private readonly string dir; public Store(string folder) { dir = folder; }
        private string PathOf(string rev) => Path.Combine(dir, rev + ".json");
        public string Write(State s)
        {
            Directory.CreateDirectory(dir); string rev = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8), tmp = PathOf(rev) + ".tmp"; var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(s));
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); } File.Move(tmp, PathOf(rev)); return rev;
        }
        /// <summary>没有编号返回空：说明这个存档还没开过皮肤商城。有编号却读不出来会抛错，绝不悄悄当成空的。</summary>
        public State Read(string rev)
        {
            if (string.IsNullOrEmpty(rev)) return null; var p = PathOf(rev); if (!File.Exists(p)) { var root = Path.GetDirectoryName(dir); p = Directory.Exists(root) ? Directory.GetFiles(root, rev + ".json", SearchOption.AllDirectories).FirstOrDefault() : null; if (p == null) throw new FileNotFoundException("皮肤记录不见了：" + rev); } // 存档被复制到别的档位时，去别的档位找
            return JsonConvert.DeserializeObject<State>(File.ReadAllText(p, Encoding.UTF8)) ?? throw new InvalidDataException("皮肤记录是空的：" + rev);
        }
        /// <summary>清掉旧文件：留最近 20 个，再加上原版备份存档还指着的。</summary>
        public void Clean(IEnumerable<string> saves)
        {
            if (!Directory.Exists(dir)) return; var files = Directory.GetFiles(dir, "*.json").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).ToList(); if (files.Count <= 40) return; var text = saves.Where(File.Exists).Select(p => File.ReadAllText(p)).ToList();
            foreach (var f in files.Skip(20)) { var rev = Path.GetFileNameWithoutExtension(f); if (!text.Any(t => t.Contains(rev))) File.Delete(f); }
        }
        public void Forget() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
