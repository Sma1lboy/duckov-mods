using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Contracts.Core
{
    // 事件清单：读进来、逐条检查、按局挑事件。纯 C#，不引用 Unity 和游戏。
    // 清单当成不可信输入：只有数据，位置只能是几个词，数字都有上下限，超了的事件整个不要（不自动夹到边界）。
    // 字段和上下限的说明在 mod/Contracts/事件方案.md。

    public sealed class Words { public string zh, en; public string Of(bool z) => z ? zh : en; }

    /// <summary>事件里的一步：用哪块积木、什么时候做、参数。参数已经查过范围。</summary>
    public sealed class Step
    {
        public string use, name; /* 等前面哪一步的哪个信号；on 空着就是事件一开始 */ public string on, signal; public float after; public readonly Dictionary<string, object> args = new Dictionary<string, object>();
        public float Num(string k, float other = 0) => args.TryGetValue(k, out var v) && v is float f ? f : other;
        public string Word(string k, string other = null) => args.TryGetValue(k, out var v) && v is string s ? s : other;
        public Words Text(string k) => args.TryGetValue(k, out var v) ? v as Words : null;
    }

    public sealed class Event
    {
        public string id, slot; public int needs, weight, percent = 100; public string[] maps, tags; public DateTime? from, to; public float at0, at1; public Words name; public List<Step> steps = new List<Step>();
        /// <summary>事件开始时就做的那几步里最长的预告。事件要提前这么久开始，时刻才对得上。</summary>
        public float Lead => steps.Where(s => s.on == null).Select(s => s.Num("warn")).DefaultIfEmpty(0).Max();
    }

    public sealed class Manifest
    {
        public long serial; public DateTime issued, expires; public string halt = ""; public HashSet<string> off = new HashSet<string>(); public List<Event> events = new List<Event>();
        /// <summary>被跳过的事件和原因，写日志用。</summary>
        public List<string> skipped = new List<string>();
    }

    /// <summary>积木的一个参数：n 数字，w 几个词里选一个，p 位置，t 中英文字。</summary>
    public sealed class Arg { public char kind; public float lo, hi; public bool must = true, whole; public string[] words; public int len; }
    public sealed class Block { public int batch; public string[] signals; public Dictionary<string, Arg> args = new Dictionary<string, Arg>(); public bool Placed => args.Values.Any(a => a.kind == 'p'); }

    /// <summary>模组认识的积木。清单里出现别的，那个事件整个跳过。</summary>
    public static class Blocks
    {
        /// <summary>这版模组做到第几批积木。事件的 needs 比它大就跳过。</summary>
        public const int Batch = 2;
        private static Arg N(float lo, float hi, bool must = true, bool whole = false) => new Arg { kind = 'n', lo = lo, hi = hi, must = must, whole = whole };
        private static Arg W(bool must, params string[] w) => new Arg { kind = 'w', words = w, must = must };
        private static Arg P(params string[] w) => new Arg { kind = 'p', words = w };
        private static Arg T(int len) => new Arg { kind = 't', len = len };
        private static Block B(int batch, string signals, params (string name, Arg arg)[] args) => new Block { batch = batch, signals = signals.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), args = args.ToDictionary(a => a.name, a => a.arg) };
        // 下限的来历：空投预告短于 14 秒飞机会从半路冒出来；改道并开太短人走不到新口；一队超过 4 人没测过；零号区 50 米外的敌人在休眠，叫的范围再大也没用
        public static readonly Dictionary<string, Block> All = new Dictionary<string, Block>
        {
            ["jobs"] = B(1, ""),
            ["drop"] = B(1, "warned down opened", ("where", P("open")), ("warn", N(30, 120))),
            ["squad"] = B(1, "in dead", ("from", P("gate")), ("to", P("rich", "box", "open", "place", "@")), ("size", N(1, 4, whole: true)), ("warn", N(20, 120))),
            ["exit.move"] = B(1, "open closed", ("wait", N(60, 180))),
            ["stash"] = B(1, "taken", ("where", P("rich", "box")), ("loot", W(true, "prize"))),
            ["mark"] = B(1, "", ("at", P("open", "gate", "rich", "box", "place", "@")), ("label", T(24)), ("r", N(10, 40, false)), ("ttl", N(5, 600, false))),
            ["say"] = B(1, "", ("title", T(24)), ("text", T(60)), ("tone", W(false, "info", "good", "bad")), ("icon", W(false, "paper", "fetch", "chute", "squad", "leave", "gem"))),
            ["lure"] = B(1, "", ("at", P("box", "place", "@")), ("reach", N(20, 85)), ("most", N(1, 6, whole: true)), ("sec", N(5, 40))),
            // 第 2 批
            ["box"] = B(2, "opened", ("where", P("open")), ("loot", W(true, "alarm")), ("open", N(2, 8))),
            ["exit.open"] = B(2, "open used closed", ("where", P("gate")), ("lasts", N(90, 300)), ("warn", N(30, 120))),
            ["reward"] = B(2, "", ("pay", W(true, "g1", "g2", "g3"))),
            ["pressure"] = B(1, "in", ("first", N(480, 1200)), ("gap", N(150, 600)), ("fast", N(150, 600)), ("size", N(2, 4, whole: true))),
        };
    }

    public static class Manifests
    {
        public const int MaxChars = 256 * 1024, MaxEvents = 64, MaxSteps = 12, MaxDays = 90;
        public static readonly string[] Slots = { "start", "main", "minor", "late" }, Tags = { "jobs", "prize", "drop", "squad", "exit", "pressure", "minor" };
        private static readonly string[] Keys = { "id", "needs", "slot", "weight", "maps", "tags", "window", "percent", "at", "name", "steps" }, Banned = { "http", "://", "www.", ".com", ".cn", ".net", ".org", ".gg", ".io", "@" }, Calm = { "jobs", "stash", "mark", "say" };
        private static readonly Regex Id = new Regex("^[a-z0-9-]{1,32}$"), Name = new Regex("^[a-z][a-z0-9]{0,15}$");

        /// <summary>模组自带的那份：和 0.3 写死在代码里的行为一样。连不上、关了联网、远程的坏了，都用它。</summary>
        public static readonly string OwnJson = @"{'format':1,'serial':0,'halt':'','off':[],'events':[
{'id':'bounty','needs':1,'slot':'start','weight':1,'maps':['*'],'tags':['jobs'],'steps':[{'use':'jobs'}]},
{'id':'spotted','needs':1,'slot':'start','weight':1,'maps':['*'],'tags':['prize'],'steps':[{'use':'stash','where':'rich','loot':'prize'}]},
{'id':'airdrop','needs':1,'slot':'main','weight':1,'maps':['*'],'tags':['drop'],'at':[150,270],'steps':[{'use':'drop','where':'open','warn':50}]},
{'id':'mercs','needs':1,'slot':'main','weight':1,'maps':['*'],'tags':['squad'],'at':[150,270],'steps':[{'use':'squad','from':'gate','to':'rich','size':3,'warn':50}]},
{'id':'reroute','needs':1,'slot':'main','weight':1,'maps':['*'],'tags':['exit'],'at':[150,270],'steps':[{'use':'exit.move','wait':75}]},
{'id':'race','needs':2,'slot':'main','weight':1,'maps':['*'],'tags':['prize','squad'],'at':[180,300],'name':{'zh':'抢箱','en':'Race for the loot'},'steps':[
 {'use':'stash','as':'box','where':'rich','loot':'prize'},
 {'use':'squad','as':'rivals','from':'gate','to':'@box','size':3,'warn':40},
 {'use':'say','tone':'bad','icon':'gem','title':{'zh':'有人盯上了那件值钱的','en':'Someone wants that loot'},'text':{'zh':'一队人正往那边赶，先到的先拿','en':'A squad is heading for it. First one there takes it'}}]},
{'id':'back-door','needs':2,'slot':'minor','weight':1,'maps':['*'],'tags':['exit','minor'],'at':[300,480],'name':{'zh':'限时撤离点','en':'Timed exit'},'steps':[
 {'use':'exit.open','as':'door','where':'gate','lasts':120,'warn':30},
 {'use':'reward','when':'@door.used','pay':'g1'}]},
{'id':'decoy','needs':2,'slot':'minor','weight':1,'maps':['*'],'tags':['minor'],'at':[240,420],'name':{'zh':'警报箱','en':'Alarm crate'},'steps':[
 {'use':'box','as':'box','where':'open','loot':'alarm','open':4},
 {'use':'mark','at':'@box','label':{'zh':'警报箱','en':'Alarm crate'}},
 {'use':'say','icon':'squad','title':{'zh':'附近有一只警报箱','en':'An alarm crate is nearby'},'text':{'zh':'打开它，周围的敌人会被引过去','en':'Open it and nearby enemies will come to it'}},
 {'use':'say','when':'@box.opened','tone':'bad','title':{'zh':'警报十五秒后响','en':'Alarm goes off in 15 seconds'},'text':{'zh':'趁现在离开','en':'Leave now'}},
 {'use':'lure','when':'@box.opened','after':15,'at':'@box','reach':85,'most':6,'sec':40}]},
{'id':'hunters','needs':1,'slot':'late','weight':1,'maps':['*'],'tags':['pressure'],'steps':[{'use':'pressure','first':480,'gap':210,'fast':150,'size':2}]}
]}".Replace('\'', '"');
        private static Manifest own; public static Manifest Own => own ?? (own = Read(OwnJson, null, 0, out _));

        /// <summary>
        /// 读一份清单。整份不能用返回空，why 是原因。个别事件不合格只丢那一个，记在 skipped 里。
        /// now 空着是自带的那份，不查日期和编号。minSerial 是手上那份的编号，比它旧的不要（防止拿旧清单顶替）。
        /// </summary>
        public static Manifest Read(string json, DateTime? now, long minSerial, out string why)
        {
            try { return Read1(json, now, minSerial, out why); } catch (Exception e) { why = "读不了：" + e.Message; return null; }
        }
        private static Manifest Read1(string json, DateTime? now, long minSerial, out string why)
        {
            why = null; if (string.IsNullOrEmpty(json) || json.Length > MaxChars) { why = "空的或者太大"; return null; }
            JObject root; using (var r = new JsonTextReader(new StringReader(json)) { MaxDepth = 8, DateParseHandling = DateParseHandling.None }) { root = JObject.Load(r, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }); while (r.Read()) if (r.TokenType != JsonToken.Comment) { why = "正文后面还有东西"; return null; } }
            if (!Int(root["format"], 1, 1, out _)) { why = "format 不是 1"; return null; }
            var m = new Manifest(); if (root["serial"] == null || root["serial"].Type != JTokenType.Integer || (m.serial = (long)root["serial"]) < 0) { why = "serial 不对"; return null; }
            if (now != null)
            {
                if (m.serial < minSerial) { why = "比手上那份旧"; return null; }
                if (!Time(root["issued"], out m.issued) || !Time(root["expires"], out m.expires)) { why = "日期不对"; return null; }
                if (m.issued > now.Value.AddDays(1)) { why = "发出时间在以后"; return null; } if (m.expires <= now.Value) { why = "过期了"; return null; } if ((m.expires - m.issued).TotalDays > MaxDays || m.expires <= m.issued) { why = "有效期超过 " + MaxDays + " 天"; return null; }
            }
            m.halt = Str(root["halt"]) ?? ""; if (m.halt != "" && m.halt != "remote" && m.halt != "all") { why = "halt 不对"; return null; }
            if (root["off"] != null) { if (!(root["off"] is JArray off) || off.Count > 64 || off.Any(t => Str(t) == null)) { why = "off 不对"; return null; } foreach (var t in off) m.off.Add((string)t); }
            if (!(root["events"] is JArray list) || list.Count > MaxEvents) { why = "events 不对或者超过 " + MaxEvents + " 个"; return null; }
            var ids = new HashSet<string>();
            foreach (var t in list)
            {
                string id = t is JObject ? Str(t["id"]) : null; if (id == null || !Id.IsMatch(id)) { why = "有事件的 id 不对"; return null; } if (!ids.Add(id)) { why = "id 重复：" + id; return null; }
                var bad = ReadEvent((JObject)t, id, out var e); if (bad != null) m.skipped.Add(id + "：" + bad); else m.events.Add(e);
            }
            if (m.halt == "") // 全停的那份可以一件事件都没有
            {
                if (!m.events.Any(e => e.slot == "main")) { why = "没有一件能用的大事件"; return null; }
                // 空投是最值钱的一种。它在大事件里占的份量过半，长期收入就超出规则测试卡的线
                foreach (var map in m.events.SelectMany(e => e.maps).Distinct()) { var main = m.events.Where(e => e.slot == "main" && (e.maps.Contains(map) || e.maps.Contains("*"))).ToList(); int all = main.Sum(e => e.weight), drop = main.Where(e => e.tags.Contains("drop")).Sum(e => e.weight); if (drop * 2 > all) { why = "空投在大事件里占的权重超过一半（" + map + "）"; return null; } }
            }
            return m;
        }

        private static string ReadEvent(JObject o, string id, out Event e)
        {
            e = new Event { id = id }; if (!Int(o["needs"], 1, 999, out e.needs)) return "needs 不对"; if (e.needs > Blocks.Batch) return "这版模组还不认识（needs " + e.needs + "）";
            foreach (var p in o.Properties()) if (!Keys.Contains(p.Name)) return "不认识的字段 " + p.Name;
            e.slot = Str(o["slot"]); if (!Slots.Contains(e.slot)) return "slot 不对"; if (!Int(o["weight"], 1, 10, out e.weight)) return "weight 要 1–10";
            if (!(o["maps"] is JArray maps) || maps.Count == 0 || maps.Count > 16 || maps.Any(t => Str(t) == null || (string)t != "*" && !Id.IsMatch((string)t))) return "maps 不对"; e.maps = maps.Select(t => (string)t).ToArray();
            if (!(o["tags"] is JArray tags) || tags.Count == 0 || tags.Any(t => !Tags.Contains(Str(t)))) return "tags 不对"; e.tags = tags.Select(t => (string)t).Distinct().ToArray();
            if (o["window"] != null) { if (!(o["window"] is JArray w) || w.Count != 2 || !Time(w[0], out var a) || !Time(w[1], out var b)) return "window 不对"; if ((b - a).TotalHours < 24) return "window 不到一天"; e.from = a; e.to = b; }
            if (o["percent"] != null && !Int(o["percent"], 0, 100, out e.percent)) return "percent 要 0–100";
            if (o["name"] != null) { var bad = BadText(o["name"], 24, out e.name); if (bad != null) return "name：" + bad; }
            if (!(o["steps"] is JArray steps) || steps.Count == 0 || steps.Count > MaxSteps) return "steps 要 1–" + MaxSteps + " 步";
            var seen = new Dictionary<string, string>();
            foreach (var t in steps)
            {
                if (!(t is JObject so)) return "有一步不是对象"; var use = Str(so["use"]); if (use == null || !Blocks.All.TryGetValue(use, out var b)) return "不认识的积木 " + use; if (b.batch > e.needs) return "积木 " + use + " 要 needs " + b.batch;
                var s = new Step { use = use };
                foreach (var p in so.Properties())
                {
                    if (p.Name == "use") continue;
                    if (p.Name == "as") { s.name = Str(p.Value); if (s.name == null || !Name.IsMatch(s.name) || seen.ContainsKey(s.name)) return use + " 的 as 不对"; continue; }
                    if (p.Name == "after") { if (!Num(p.Value, out s.after) || s.after < 0 || s.after > 120) return use + " 的 after 要 0–120"; continue; }
                    if (p.Name == "when") { var w = Str(p.Value); int dot = w == null ? -1 : w.IndexOf('.'); if (dot < 2 || w[0] != '@' || !seen.TryGetValue(w.Substring(1, dot - 1), out var whose) || !Blocks.All[whose].signals.Contains(w.Substring(dot + 1))) return use + " 的 when 不对"; s.on = w.Substring(1, dot - 1); s.signal = w.Substring(dot + 1); continue; }
                    if (!b.args.TryGetValue(p.Name, out var arg)) return use + " 不认识的参数 " + p.Name; var bad = ReadArg(arg, p.Value, seen, out var v); if (bad != null) return use + "." + p.Name + "：" + bad; s.args[p.Name] = v;
                }
                foreach (var a in b.args) if (a.Value.must && !s.args.ContainsKey(a.Key)) return use + " 缺 " + a.Key;
                if (use == "reward" && s.on == null) return "reward 要写 when"; if (s.name != null) seen[s.name] = use; e.steps.Add(s);
            }
            bool timed = e.slot == "main" || e.slot == "minor";
            if (timed) { if (!(o["at"] is JArray at) || at.Count != 2 || !Num(at[0], out e.at0) || !Num(at[1], out e.at1) || e.at0 < 150 || e.at1 < e.at0 || e.at1 > 1200) return "at 要在 150–1200 之间"; if (e.steps.Any(s => s.use == "jobs" || s.use == "pressure")) return "这个槽位不能用 jobs 和 pressure"; }
            else if (o["at"] != null) return "这个槽位不要 at";
            if (e.slot == "start" && e.steps.Any(s => !Calm.Contains(s.use))) return "进图就放的事件只能用 " + string.Join("、", Calm); // 开头两分半不放打扰人的
            if (e.slot == "late" && (e.steps.Count != 1 || e.steps[0].use != "pressure")) return "late 只能是一步 pressure";
            return null;
        }

        private static string ReadArg(Arg a, JToken t, Dictionary<string, string> seen, out object v)
        {
            v = null;
            if (a.kind == 'n') { if (!Num(t, out var f)) return "要数字"; if (f < a.lo || f > a.hi) return "要在 " + a.lo + "–" + a.hi + " 之间"; if (a.whole && f != (float)Math.Floor(f)) return "要整数"; v = f; return null; }
            if (a.kind == 't') { var bad = BadText(t, a.len, out var w); v = w; return bad; }
            var s = Str(t); if (s == null) return "要一个词"; v = s; if (a.kind == 'w') return a.words.Contains(s) ? null : "只能是 " + string.Join(" / ", a.words);
            if (s.StartsWith("@")) return a.words.Contains("@") && seen.TryGetValue(s.Substring(1), out var whose) && Blocks.All[whose].Placed ? null : "引用的步骤不对";
            if (s.StartsWith("place:")) return a.words.Contains("place") && Id.IsMatch(s.Substring(6)) ? null : "地名不对";
            return s != "@" && s != "place" && a.words.Contains(s) ? null : "位置只能是 " + string.Join(" / ", a.words);
        }

        /// <summary>文字要中英两份，不能带网址，也不能带能改字号颜色的标签。没问题返回空。</summary>
        public static string BadText(JToken t, int len, out Words w)
        {
            w = null; if (!(t is JObject o) || o.Count != 2) return "要 zh 和 en 两份"; string zh = Str(o["zh"]), en = Str(o["en"]); if (string.IsNullOrWhiteSpace(zh) || string.IsNullOrWhiteSpace(en)) return "要 zh 和 en 两份"; if (zh.Length > len || en.Length > len * 3) return "太长";
            foreach (var s in new[] { zh, en }) { if (s.Any(c => char.IsControl(c) || c == '<' || c == '>' || c == '{' || c == '}' || c == '\\' || c == '\u2028' || c == '\u2029')) return "有不许用的符号"; var low = s.ToLowerInvariant(); if (Banned.Any(low.Contains)) return "不许带网址"; }
            w = new Words { zh = zh, en = en }; return null;
        }

        private static string Str(JToken t) => t != null && t.Type == JTokenType.String ? (string)t : null;
        private static bool Int(JToken t, long lo, long hi, out int v) { v = 0; if (t == null || t.Type != JTokenType.Integer) return false; long x = (long)t; if (x < lo || x > hi) return false; v = (int)x; return true; }
        private static bool Num(JToken t, out float v) { v = 0; if (t == null || t.Type != JTokenType.Integer && t.Type != JTokenType.Float) return false; double x = (double)t; if (double.IsNaN(x) || double.IsInfinity(x) || Math.Abs(x) > 1e6) return false; v = (float)x; return true; }
        /// <summary>只收 UTC 的写法 2027-01-08T00:00:00Z，不收带偏移的。</summary>
        private static bool Time(JToken t, out DateTime v) { v = default; var s = Str(t); return s != null && DateTime.TryParseExact(s, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out v); }
    }

    /// <summary>这一局的情况：哪张图、强度、哪些种类开着（设置里开着而且这张图办得了）。</summary>
    public sealed class Ask { public string map; public int strength = 2, batch = Blocks.Batch; public ICollection<string> tags = Manifests.Tags; public DateTime now = DateTime.UtcNow; /* 本机掷的 0–99，灰度用，不上传 */ public int roll; }
    public sealed class Shot { public Event ev; public float at; public uint seed; }

    /// <summary>从清单里挑这一局的事件。同一个种子挑出来的一样，读档重来换不掉。</summary>
    public static class Schedule
    {
        public static bool Fits(Manifest m, Event e, Ask a)
        {
            if (m.halt == "all" && !e.tags.Contains("jobs")) return false; if (e.needs > a.batch || !e.maps.Contains("*") && !e.maps.Contains(a.map)) return false; if (e.tags.Any(t => !a.tags.Contains(t))) return false;
            if (m.off.Contains(e.id) || e.steps.Any(s => m.off.Contains(s.use))) return false; if (e.from != null && (a.now < e.from || a.now >= e.to)) return false;
            return e.percent >= 100 || Hash(a.roll + ":" + e.id) % 100 < e.percent;
        }
        private static uint Hash(string s) { uint h = 2166136261; foreach (char c in s) { h ^= c; h *= 16777619; } return h; }
        /// <summary>大事件的第一步就办不了（抢箱时那件值钱的已经被拿走）：换抽另一种大事件，不白用这局的名额。不和这局别的事件同类，时刻不变。没得换返回空。</summary>
        public static Shot Else(Manifest m, Ask a, Shot bad, IEnumerable<Shot> rest) { var pool = m.events.Where(e => e.slot == "main" && e != bad.ev && Fits(m, e, a) && !rest.Any(r => r.ev.tags.Intersect(e.tags).Any())).ToList(); if (pool.Count == 0) return null; var d = new Dice(bad.seed ^ 0x2545f491u); return new Shot { ev = Pick(d, pool), at = bad.at, seed = d.Next() }; }
        private static Event Pick(Dice d, List<Event> pool) => d.Of(pool.SelectMany(e => Enumerable.Repeat(e, e.weight)).ToList());

        /// <summary>
        /// 大事件至多一件，小事件至多一件。取数的顺序和原来的 Plan.Make 一样（先掷有没有，再挑哪件，再定时刻，再取它自己的种子），
        /// 所以自带清单挑出来的和 0.3 一样；小事件的数取在后面，不影响大事件。
        /// </summary>
        public static List<Shot> Timed(Manifest m, uint seed, Ask a)
        {
            var d = new Dice(seed ^ 0x5bd1e995u); var l = new List<Shot>(); var main = m.events.Where(e => e.slot == "main" && Fits(m, e, a)).ToList(); if (a.strength <= 0 || main.Count == 0) return l;
            Event big = null; if (d.F < (a.strength == 1 ? 0.45f : a.strength == 2 ? 0.8f : 1f)) { big = Pick(d, main); l.Add(new Shot { ev = big, at = d.In(big.at0, big.at1), seed = d.Next() }); }
            // 小事件不和大事件同一类（改道和限时后门不一起来），两件之间至少隔两分钟
            var minor = m.events.Where(e => e.slot == "minor" && Fits(m, e, a) && (big == null || !e.tags.Intersect(big.tags).Any())).ToList(); if (minor.Count == 0) return l;
            if (d.F < (a.strength == 1 ? 0.25f : a.strength == 2 ? 0.45f : 0.6f)) { var e = Pick(d, minor); var s = new Shot { ev = e, at = d.In(e.at0, e.at1), seed = d.Next() }; if (big == null || Math.Abs(s.at - l[0].at) >= 120) l.Add(s); }
            return l;
        }
        /// <summary>进图就放的，最多三件，不掷骰子。</summary>
        public static List<Event> Start(Manifest m, Ask a) => m.events.Where(e => e.slot == "start" && Fits(m, e, a)).Take(3).ToList();
        /// <summary>后段的搜捕队，一局用一件。</summary>
        public static Event Late(Manifest m, Ask a) => a.strength <= 0 ? null : m.events.FirstOrDefault(e => e.slot == "late" && Fits(m, e, a));
        /// <summary>现在该来第几队了；不该来是 -1。强度是几就最多几队。</summary>
        /// <summary>该来第几队了，没到点返回 -1。last 是上一队来的时刻：人在放不了搜捕队的地方待久了，攒下的几队也要一队一队隔开来。</summary>
        public static int Due(Event late, float now, int sent, int strength, float last = float.NegativeInfinity) { var s = late.steps[0]; float gap = strength >= 3 ? s.Num("fast") : s.Num("gap"); return strength > 0 && sent < strength && now >= s.Num("first") + sent * gap && now >= last + gap ? sent : -1; }
        /// <summary>换图后时刻已经过了的事件往后挪：最早从 from 开始预告，两件之间还是至少隔两分钟。</summary>
        public static void Push(List<Shot> l, float from) { foreach (var s in l) s.at = Math.Max(s.at, from + s.ev.Lead); if (l.Count == 2 && Math.Abs(l[0].at - l[1].at) < 120) { var later = l[0].at <= l[1].at ? l[1] : l[0]; later.at = Math.Min(l[0].at, l[1].at) + 120; } }
        public static int Men(Event late, int wave) => Math.Min(4, (int)late.steps[0].Num("size") + wave);
    }
}
