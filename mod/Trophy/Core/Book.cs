using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace Trophy.Core
{
    /// <summary>一件陈列：第一次带出来是哪天、哪张图、当时值多少。只是一笔记录，不是物品。</summary>
    public sealed class Piece { public int type, value; public string when = "", map = ""; }
    /// <summary>「战术界面」战绩簿里的一局。字段名照它的写。</summary>
    public sealed class Line { public bool dead; public string map = "", when = "", finds = ""; public float net; }

    /// <summary>一个存档位的收藏。不依赖游戏，规则都在这里。</summary>
    public sealed class Book
    {
        public int version = 1, raids, outs, seen; public bool counted; public uint raid; public long best; public string bestMap = "", bestWhen = ""; public float far; public int farGun; public string farWho = "";
        public Dictionary<int, int> shots = new Dictionary<int, int>(); public List<Piece> shelf = new List<Piece>(); public List<int> pins = new List<int>(); public const int Front = 3;

        /// <summary>一局结束。同一局只算一次。</summary>
        public bool End(uint id, bool dead) { if (counted && raid == id) return false; counted = true; raid = id; raids++; if (!dead) outs++; return true; }
        /// <summary>摆上去。已经有的不动，日期和价钱永远是第一次的。</summary>
        public bool Put(int type, string when, string map, int value) { if (type <= 0 || shelf.Any(p => p.type == type)) return false; shelf.Add(new Piece { type = type, when = when ?? "", map = map ?? "", value = Math.Max(0, value) }); return true; }
        /// <summary>摆到最前面，再按一次放回去。满三件时最早摆的那件让位。</summary>
        public void Pin(int type) { if (pins.Remove(type) || shelf.All(p => p.type != type)) return; pins.Add(type); while (pins.Count > Front) pins.RemoveAt(0); }
        /// <summary>架上的顺序：最值钱的一件进玻璃罩；前三个是自己挑的，没挑满用值钱的补；其余按价钱。</summary>
        public List<Piece> Order(int most, out Piece best)
        {
            best = shelf.OrderByDescending(p => p.value).ThenBy(p => p.type).FirstOrDefault(); var top = best; var rest = shelf.Where(p => p != top).OrderByDescending(p => p.value).ThenBy(p => p.type).ToList(); var front = pins.Select(t => rest.FirstOrDefault(p => p.type == t)).Where(p => p != null).ToList(); return front.Concat(rest.Except(front)).Take(most).ToList();
        }
        public void Rich(long net, string map, string when) { if (net <= best) return; best = net; bestMap = map ?? ""; bestWhen = when ?? ""; }
        public bool Far(float m, int gun, string who) { if (float.IsNaN(m) || m <= far) return false; far = m; farGun = gun; farWho = who ?? ""; return true; }
        public void Shoot(int gun) { shots.TryGetValue(gun, out int n); shots[gun] = n + 1; }
        /// <summary>开得最多的枪，没开过是 0。</summary>
        [JsonIgnore] public int Gun => shots.Count == 0 ? 0 : shots.OrderByDescending(k => k.Value).ThenBy(k => k.Key).First().Key;

        /// <summary>读战绩簿里还没看过的行。past 为真是第一次建册，把以前打过的局也算进来；之后只取每局净赚，局数自己数，不会算两遍。</summary>
        public int Read(IReadOnlyList<Line> lines, bool past, Func<int, bool> rare)
        {
            if (seen > lines.Count) seen = lines.Count; int from = seen; for (; seen < lines.Count; seen++)
            {
                var l = lines[seen]; if (l == null) continue; if (past) { raids++; if (!l.dead) outs++; } if (l.dead) continue; Rich((long)Math.Round(l.net), l.map, l.when);
                if (past) foreach (var x in (l.finds ?? "").Split(',')) { int k = x.IndexOf(':'); if (k > 0 && int.TryParse(x.Substring(0, k), out int t) && int.TryParse(x.Substring(k + 1), out int v) && rare(t)) Put(t, l.when, l.map, v); }
            }
            return seen - from;
        }
        /// <summary>这一局多出来的东西：结束时比开始时多的种类。</summary>
        public static IEnumerable<int> Gained(Dictionary<int, int> start, Dictionary<int, int> end) => end.Where(k => k.Value > (start.TryGetValue(k.Key, out int n) ? n : 0)).Select(k => k.Key);
    }

    /// <summary>存盘。先写临时文件再换上，换下来的留作备份。读不出来就报错并停手，绝不拿空的盖掉原来的。</summary>
    public sealed class Shelf
    {
        private readonly string path; public Shelf(string file) { path = file; }
        public Book Load(out bool fresh)
        {
            fresh = false; Exception why = null; foreach (var p in new[] { path, path + ".bak" }) { if (!File.Exists(p)) continue; try { return JsonConvert.DeserializeObject<Book>(File.ReadAllText(p, Encoding.UTF8)) ?? throw new InvalidDataException("空的"); } catch (Exception e) { why ??= e; } }
            if (why != null) throw new InvalidDataException("收藏记录读不出来：" + why.Message, why); fresh = true; return new Book();
        }
        public void Save(Book b)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); var tmp = path + ".tmp"; var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(b)); using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak"); else File.Move(tmp, path);
        }
        public void Forget() { foreach (var p in new[] { path, path + ".bak", path + ".tmp" }) if (File.Exists(p)) File.Delete(p); }
    }
}
