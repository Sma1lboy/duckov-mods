using System;
using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.MiniMaps;
using ItemStatsSystem;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Contracts
{
    /// <summary>一件正在进行的事件：做过的步骤留下的位置和东西，还在等信号的步骤。</summary>
    internal sealed class Play
    {
        public Core.Event ev; public uint seed; public Dice d; public readonly Dictionary<string, Vector3> at = new Dictionary<string, Vector3>(); public readonly Dictionary<string, object> made = new Dictionary<string, object>(); /* due 小于 0 是还在等信号 */ public readonly List<(Step st, float due)> wait = new List<(Step, float)>();
    }

    /// <summary>按清单跑事件的那一半：挑、开始、一步一步做、等信号。积木表和上下限在 Core/Events.cs。</summary>
    internal sealed partial class Raid
    {
        /// <summary>事件刷出来的敌人，一局最多这么多，同时活着的最多这么多。写死，清单改不了。</summary>
        private const int MostMen = 14, MostAlive = 10;
        private Core.Event late; private Manifest roster; private Ask asked; private readonly List<Play> plays = new List<Play>(); private readonly List<GameObject> props = new List<GameObject>(); private readonly List<SimplePointOfInterest> pins = new List<SimplePointOfInterest>();
        /// <summary>这一局能放哪些种类：设置里开着，这张图也办得了。</summary>
        private static Ask Today(IGround g) { var s = Settings.Now; var tags = new List<string>(); if (s.jobs) tags.Add("jobs"); if (s.prize) tags.Add("prize"); if (s.pressure) tags.Add("pressure"); if (s.minor) tags.Add("minor"); foreach (var k in g.Beats) if (k == "drop" ? s.drop : k == "squad" ? s.squad : k != "exit" || s.exit) tags.Add(k); return new Ask { map = g.Id, strength = s.strength, tags = tags }; }
        private Spot Named(Vector3 at) => new Spot { at = at, zh = Land.Name(at, Places, true), en = Land.Name(at, Places, false) };
        /// <summary>还能再来几个人。</summary>
        private int Room(int want) { int n = Mathf.Min(want, MostMen - Trip.Men, MostAlive - Squads.Where(q => q != null).Sum(q => q.Alive)); if (n > 0) Trip.Men += n; return n; }

        /// <summary>一件事件开始：按顺序做它的每一步，要等信号的先记下。哪一步找不到地方，后面的都不做了。取随机数的顺序别动，同一局要挑出同样的落点。</summary>
        private void Fire(Shot b, bool again = false)
        {
            if (b.ev.slot == "main") Trip.Event = true; else Trip.Minor = true; if (CharacterMainControl.Main == null) return;
            var p = new Play { ev = b.ev, seed = b.seed, d = new Dice(b.seed) }; plays.Add(p); int done = 0;
            foreach (var st in b.ev.steps)
            {
                if (st.on != null) p.wait.Add((st, -1)); else if (st.after > 0) p.wait.Add((st, Time.time + st.after)); else if (Do(p, st)) done++;
                else
                {
                    // 大事件还什么都没做、没预告就办不了：换抽另一种，只换一次
                    var alt = done == 0 && b.ev.slot == "main" && !again && roster != null ? Schedule.Else(roster, asked, b, Beats.Where(x => x != b)) : null;
                    if (alt != null) { plays.Remove(p); Log.Info(b.ev.id + " 这局办不了，改放 " + alt.ev.id); Fire(alt, true); return; }
                    Log.Info(b.ev.id + " 的 " + st.use + " 这局办不了，这件事件到此为止"); p.wait.Clear(); break;
                }
            }
        }

        /// <summary>等的信号来了没有；来了就过 after 秒做那一步。final 是撤离那一刻：只结算报酬，别的不做了。</summary>
        private void Steps(bool final = false)
        {
            foreach (var p in plays) for (int i = 0; i < p.wait.Count; i++)
                {
                    var (st, due) = p.wait[i]; if (final && st.use != "reward") continue;
                    if (due < 0) { if (!Happened(p, st)) continue; due = final ? 0 : Time.time + st.after; p.wait[i] = (st, due); }
                    if (Time.time < due) continue; p.wait.RemoveAt(i--); Do(p, st);
                }
        }
        private bool Happened(Play p, Step st)
        {
            if (!p.made.TryGetValue(st.on, out var m) || m == null) return false; var sig = st.signal;
            switch (m)
            {
                case Drop a: return sig == "warned" || sig == "down" && a.step >= Drop.Step.Down || sig == "opened" && a.step >= Drop.Step.Opened;
                case Squad q: return q.came && q.Men.Count > 0 && (sig == "in" || q.Alive == 0);
                case Reroute r: return sig == "open" || r.done;
                case Cache c: return c.opened;
                case Door g: return sig == "open" ? g.open : sig == "used" ? g.used : g.closed;
                case string _: return prizeSignal == 0; // stash：那件值钱的不在箱子里了
            }
            return false;
        }

        /// <summary>位置只能是这几个词，每个都现场找、现场验证走得到。找不到返回假。</summary>
        private bool Where(string w, Play p, Vector3 here, out Vector3 at)
        {
            at = default; if (string.IsNullOrEmpty(w)) return false; if (w[0] == '@') return p.at.TryGetValue(w.Substring(1), out at);
            if (w == "gate") { var g = Far(p.d, here); if (g == null) return false; at = g.Value; return true; }
            if (w == "rich") { if (Places.Count == 0) return false; at = Land.Of(p.d.Of(Places.Where(x => x.worth > 1).DefaultIfEmpty(Places[0]).ToList())); return true; }
            if (w == "open") { var s = Land.Open(p.d, Places, Exits.Select(e => Land.Of(e.place)).ToList()); if (s == null) return false; at = s.at; return true; }
            if (w == "box") { var l = Land.Boxes().Where(b => Land.Flat(b.transform.position, here) > 40 && Land.Linked(here, b.transform.position)).OrderBy(b => b.transform.position.x).ThenBy(b => b.transform.position.z).ToList(); if (l.Count == 0) return false; at = p.d.Of(l).transform.position; return true; }
            if (w.StartsWith("place:")) { var pl = Places.FirstOrDefault(x => x.id == w.Substring(6)); if (pl == null) return false; at = Land.Of(pl); return true; }
            return false;
        }

        /// <summary>做一步。数字来自清单，读进来时已经查过上下限。办不了返回假。</summary>
        private bool Do(Play p, Step st)
        {
            var me = CharacterMainControl.Main; if (me == null) return false; var here = me.transform.position; var d = p.d; object made = null; Vector3 at = default; bool placed = false;
            switch (st.use)
            {
                case "drop": { if (Air != null) return false; /* 一局一只 */ var spot = Land.Open(d, Places, Exits.Select(e => Land.Of(e.place)).ToList()); if (spot == null) return false; Call(spot, st.Num("warn"), p.seed); made = Air; at = spot.at; placed = true; break; }
                case "squad": { if (!Where(st.Word("from"), p, here, out at) || !Where(st.Word("to"), p, here, out var to)) return false; int n = Room((int)st.Num("size")); if (n <= 0) return false; made = Enter(Named(at), to, n, st.Num("warn"), false, p.seed); placed = true; break; }
                case "exit.move": { if (Moving != null) return false; var open = Exits.Where(e => e.area != null && e.area.isActiveAndEnabled).ToList(); if (open.Count == 0) return false; var old = d.Of(open); var pool = Land.Gates().Where(g => Land.Flat(g, Land.Of(old.place)) > 60 && Land.Flat(g, here) > 35 && Land.Near(here, g)).ToList(); if (pool.Count == 0) return false; at = d.Of(pool); made = Shift(old.area, Named(at), st.Num("wait")); placed = true; if (made == null) return false; break; }
                // 局中的事件不另放一件，用进图时放好的那件值钱的；它已经被拿走（或者设置里关了）就办不了
                case "stash": { if (prizeSignal == 0 || PrizeBox == null) return false; made = "prize"; at = PrizeBox.transform.position; placed = true; break; }
                case "mark": { if (!Where(st.Word("at"), p, here, out at)) return false; var w = st.Text("label"); var key = Text.Key("Ev_" + p.ev.id + "_" + p.ev.steps.IndexOf(st), w.zh, w.en); float r = st.Num("r"); var pin = r > 0 ? Marks.Area(at, r, key, Hud.Gold) : Marks.Point(at, key, Hud.Gold); float ttl = st.Num("ttl"); if (ttl > 0) Destroy(pin.gameObject, ttl); else pins.Add(pin); placed = true; break; }
                case "say": { var tone = st.Word("tone", "info"); Hud.Say(st.Text("title").Of(Text.Zh), st.Text("text").Of(Text.Zh), 6, st.Word("icon", "paper"), tone == "bad" ? Hud.Bad : tone == "good" ? Ui2.Go : (Color?)null); if (tone == "bad") Sfx.Play("notice", 0.75f); break; }
                case "lure": { if (!Where(st.Word("at"), p, here, out at)) return false; Pull(at, st.Num("reach"), (int)st.Num("most"), st.Num("sec")).Forget(); placed = true; break; }
                case "box": { var spot = Land.Open(d, Places, Exits.Select(e => Land.Of(e.place)).ToList(), 45, 120); if (spot == null) return false; var c = Cache.Put(spot, st.Num("open"), d.Next()); props.Add(c.gameObject); made = c; at = spot.at; placed = true; break; }
                case "exit.open":
                    {
                        var open = Exits.Where(e => e.area != null && e.area.isActiveAndEnabled).Select(e => Land.Of(e.place)).ToList(); var pool = Land.Gates().Where(g => open.All(o => Land.Flat(g, o) > 60) && Land.Flat(g, here) > 35 && Land.Near(here, g)).ToList(); if (pool.Count == 0) return false;
                        var to = Named(d.Of(pool)); var g2 = Door.Begin(to, st.Num("warn"), st.Num("lasts")); if (g2 == null) return false; props.Add(g2.gameObject); made = g2; at = to.at; placed = true;
                        Hud.Tell(new News { icon = "leave", color = Ui2.Go, title = () => g2.closed ? Text.L("限时撤离点关了", "Timed exit closed") : g2.open ? Text.L("限时撤离点开着", "Timed exit is open") : Text.L("限时撤离点要开了", "Timed exit opening"), text = () => Text.L("在" + to.zh + "，原来的撤离点不变", En.Near(to.en) + ". Old exits stay"), at = () => to.at, left = () => g2.closed ? 0 : g2.open ? g2.lasts : g2.left, over = () => g2 == null || g2.closed && Time.time > g2.shut + 8 }); break;
                    }
                // 只记下来，钱在撤离那一刻和悬赏一起给。一局只兑现一份，取高的
                case "reward": { int grade = st.Word("pay") == "g3" ? 3 : st.Word("pay") == "g2" ? 2 : 1; if (grade > Trip.Bonus) { Trip.Bonus = grade; Trip.BonusName = p.ev.name != null ? p.ev.name.Of(Text.Zh) : Text.L("额外报酬", "Bonus"); } break; }
                default: Log.Warn("还没做的积木：" + st.use); return false;
            }
            if (st.name != null) { p.made[st.name] = made; if (placed) p.at[st.name] = at; } return true;
        }
        private async UniTaskVoid Pull(Vector3 at, float reach, int most, float sec) { var r = await Lure.Call(at, at, reach, most, sec); Lured = r.n; Calls++; if (Me == this) AIMainBrain.MakeSound(new AISound { pos = r.at, radius = reach, fromTeam = Teams.player, soundType = SoundTypes.alert }); }

        /// <summary>撤离那一刻：是不是从限时撤离点走的，有没有记下的额外报酬。返回该给多少。</summary>
        private long Bonus(string exit, out string why)
        {
            why = null; foreach (var p in plays) foreach (var m in p.made.Values) if (m is Door g && g != null && g.open && g.place != null && g.place.id == exit) g.used = true;
            Steps(true); if (Trip.Bonus <= 0) return 0; why = Trip.BonusName; long pay = Core.Board.Money(Trip.Bonus, EXPManager.Level); Trip.Bonus = 0; return pay;
        }
        private void Strike() { foreach (var g in props) if (g != null) Destroy(g); foreach (var m in pins) Marks.Drop(m); }
    }

    /// <summary>
    /// 工坊的「零号区 随机事件玩法拓展」（3828966032，看的是 0.26.0）也在局里刷队伍。它有事件在跑时，我们的佣兵和搜捕队等它结束再来，牌子往下让一行。
    /// 认不出来（没装、它更新后改了名）就当没有。一秒看一次。Live 是它说的，Busy 是我们让不让。
    /// </summary>
    internal static class Neighbor
    {
        private static object flow; private static float look = -99; private static bool live;
        public static bool Live
        {
            get
            {
                if (Time.unscaledTime < look) return live; look = Time.unscaledTime + 1;
                try { if (flow == null) { var t = Peek.Type("零号区随机事件玩法拓展.ModBehaviour"); var c = t != null ? UnityEngine.Object.FindObjectOfType(t) : null; flow = c != null ? Peek.Get(c, "flow") : null; } live = flow != null && Peek.Get(flow, "Live", false); }
                catch (Exception) { live = false; flow = null; }
                return live;
            }
        }
        /// <summary>要不要让它：它刷出来的人没死光就一直算在跑，所以从第一次看到起最多让三分钟，过后这一局当它不存在。</summary>
        public static bool Busy { get { if (!Live) return false; if (since < 0) since = Time.time; return Time.time - since < Longest; } }
        private const float Longest = 180; private static float since = -1;
        public static void Forget() { flow = null; live = false; look = -99; since = -1; }
    }

    /// <summary>警报箱：一只不从天上掉的箱子，深灰带红色警示带，顶上一盏慢闪的红灯，和空投箱分得开。开它要站一会儿，打开以后响几声；引人是清单里的下一步。里面只有一只急救箱。</summary>
    internal sealed class Cache : MonoBehaviour
    {
        public InteractableLootbox box; public bool opened; private Light glow; private Renderer lamp; private Transform lid; private Vector3 at; private float since = -1, beep;
        public static Cache Put(Spot s, float open, uint seed)
        {
            var c = new GameObject("Contracts_Cache").AddComponent<Cache>(); Trip.Stay(c.gameObject); c.at = s.at; c.transform.position = s.at; var crate = Models.Crate(c.transform, out c.lamp, out c.lid); Models.Alarm(crate, c.lamp); if (c.lamp != null) { c.glow = new GameObject("glow").AddComponent<Light>(); c.glow.transform.SetParent(crate, false); c.glow.transform.localPosition = new Vector3(0.74f, 1.9f, 0.42f); c.glow.type = LightType.Point; c.glow.color = new Color(1, 0.16f, 0.1f); c.glow.range = 9; c.glow.shadows = LightShadows.None; } crate.localRotation = Quaternion.Euler(0, new Dice(seed).In(0, 360), 0);
            c.box = Drop.Shell("Contracts_CacheBox", c.transform, s.at, crate.rotation, Text.Key("Cache", "警报箱", "Alarm crate"), open); c.Stock(c.box.Inventory).Forget(); return c;
        }
        private async UniTaskVoid Stock(Inventory inv)
        {
            inv.Loading = true; try { inv.SetCapacity(8); var i = await ItemAssetsCollection.InstantiateAsync(16); if (i == null) return; if (inv == null) { i.DestroyTree(); return; } i.FromInfoKey = "Contracts_Cache"; if (!inv.AddItem(i)) i.DestroyTree(); }
            catch (Exception e) { Debug.LogException(e); } finally { if (inv != null) inv.Loading = false; }
        }
        private void Update()
        {
            if (!opened && box != null && box.Interacting && Peek.Get(box, "lootState") is Enum s && s.ToString() == "looting") { opened = true; since = Time.time; }
            bool lit = Mathf.Repeat(Time.time, opened ? 0.3f : 1.6f) < (opened ? 0.15f : 0.8f); /* 平时慢闪，打开后急闪 */ if (lamp != null) lamp.enabled = lit; if (glow != null) glow.intensity = Mathf.Lerp(glow.intensity, lit ? 3.2f : 0, 1 - Mathf.Exp(-14 * Time.deltaTime)); if (lid != null) lid.localRotation = Quaternion.Slerp(lid.localRotation, Quaternion.Euler(opened ? 68 : 0, 0, 0), 1 - Mathf.Exp(-7 * Time.deltaTime));
            if (opened && Time.time < since + 20 && Time.time > beep) { beep = Time.time + 1; Sfx.At("beep", at, 45, 0.8f); }
        }
    }

    /// <summary>限时撤离点：先预告，到点多开一个口，开一阵就关。原有的撤离点一个不动。有人正站在里面倒计时，就等他走完再关。</summary>
    internal sealed class Door : MonoBehaviour
    {
        public CountDownArea area; public Place place; public Vector3 at; public float left, lasts, shut; public bool open, used, closed; private string zh, en; private GameObject go; private SimplePointOfInterest mark; private int signal; private Sprite icon;
        public static Door Begin(Spot to, float warn, float lasts)
        {
            var maker = Duckov.Utilities.GameplayDataSettings.Prefabs.LevelManagerPrefab.GetComponent<ExitCreator>(); if (maker == null || maker.exitPrefab == null) return null; var r = new GameObject("Contracts_Door").AddComponent<Door>(); Trip.Stay(r.gameObject); r.at = to.at; r.zh = to.zh; r.en = to.en; r.left = warn; r.lasts = lasts; r.icon = Peek.Get<Sprite>(maker, "icon", null);
            r.mark = Marks.Point(to.at, Text.Key("Door", "限时撤离点", "Timed extraction"), Ui2.Go, r.icon); r.signal = Signals.Say("exit", to.at, 6, warn, 0); return r;
        }
        private void Update()
        {
            if (closed) return; float dt = Time.deltaTime;
            if (!open) { left -= dt; if (left > 0) return; var maker = Duckov.Utilities.GameplayDataSettings.Prefabs.LevelManagerPrefab.GetComponent<ExitCreator>(); go = Instantiate(maker.exitPrefab, at, Quaternion.identity); Duckov.Scenes.MultiSceneCore.MoveToActiveWithScene(go, SceneManager.GetActiveScene().buildIndex); area = go.GetComponentInChildren<CountDownArea>(true); if (area == null) { Log.Warn("限时撤离点没开成"); Close(); return; } open = true; place = new Place { id = $"door_{at.x:0}_{at.z:0}", zh = zh + "的限时撤离点", en = "the timed exit " + En.Near(en), x = at.x, y = at.y, z = at.z, exit = true }; if (Raid.Me != null) Raid.Me.Exits.Add((place, area)); Signals.Move(signal, at, 6, 0); Sfx.Play("notice", 0.6f); return; }
            lasts -= dt; if (lasts > 0) return; bool counting = area != null && Peek.Get(area, "countingDown", false); if (counting && People.Near(at) < 5) return;
            if (counting) typeof(CountDownArea).GetMethod("AbortCountDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(area, null); // 不收的话，倒计时会留在屏幕上
            Close();
        }
        private void Close() { open = false; closed = true; shut = Time.time; if (Raid.Me != null && area != null) Raid.Me.Exits.RemoveAll(e => e.area == area); if (go != null) Destroy(go); Marks.Drop(mark); mark = null; Signals.End(signal); }
        private void OnDestroy() { if (go != null) Destroy(go); Marks.Drop(mark); Signals.End(signal); }
    }
}
