using System;
using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.Economy;
using Duckov.MiniMaps;
using Duckov.Scenes;
using ItemStatsSystem;
using Saves;
using UnityEngine;

namespace Contracts
{
    /// <summary>一张图里的总管：发单子、盯进度、放事件、结账。换图时丢掉重来，跟着一局走的在 Trip 里。</summary>
    internal sealed class Raid : MonoBehaviour
    {
        public static Raid Me; public readonly Run Run = Trip.Run; public List<Job> Offers = new List<Job>(); public List<Beat> Beats = new List<Beat>(); public List<Place> Places = new List<Place>(); public List<(Place place, CountDownArea area)> Exits = new List<(Place, CountDownArea)>(); public Drop Air; public Item Thing; public CharacterMainControl Prey; public Leak Leak = Trip.Leak; public uint Seed; public Board3 Board; public Hud Hud; public int Leaks, Lured; public Vector3 LastLeak;
        private readonly Dictionary<string, CharacterMainControl> preys = new Dictionary<string, CharacterMainControl>(); private readonly HashSet<int> opened = new HashSet<int>(); private SimplePointOfInterest mark; private Dice dice; private float ready = -1, look; private int carrier; private bool laying; private Light glint; private Vector3 thingAt;
        /// <summary>进图多久了（从单子递上来算）。</summary>
        public float Age => ready < 0 ? 0 : Time.time - ready; public CharacterMainControl Bearer { get; private set; }
        /// <summary>人已经撤出来或者死了：牌子全收，不再暴露、不再放事件。</summary>
        public bool Over { get; private set; }
        /// <summary>有人正在撤离圈里倒计时。</summary>
        public bool Leaving => EvacuationCountdownUI.Instance != null && Peek.Get(EvacuationCountdownUI.Instance, "target") is CountDownArea t && t != null && t.enabled || Exits.Any(e => e.area != null && e.area.isActiveAndEnabled && Peek.Get(e.area, "countingDown", false));
        private MiniMapSettings.MapEntry entry; /// <summary>这张图的小地图图片。</summary>
        public MiniMapSettings.MapEntry Entry { get { if (sceneOfEntry != Spot.Scene && MiniMapSettings.Instance != null) { sceneOfEntry = Spot.Scene; entry = MiniMapSettings.Instance.maps.FirstOrDefault(m => m != null && m.sceneID == Spot.Scene && m.sprite != null); } return entry; } }
        /// <summary>人在另一个子场景里（地下室、室内），或者正在换。</summary>
        public bool Away => home != null && Spot.Scene != home; private string home, sceneOfEntry; private float seek;
        private float Now => LevelManager.Instance != null ? LevelManager.Instance.LevelTime : 0;

        private void Awake()
        {
            Me = this; Seed = Ahead.Seed(RaidUtilities.CurrentRaid.ID); dice = new Dice(Seed ^ 0xA5A5u); LevelManager.OnEvacuated += Out; RaidUtilities.OnRaidEnd += Ended; Health.OnDead += Killed; InteractableLootbox.OnStartLoot += Looted; Run.changed += Turned; MultiSceneCore.OnSubSceneLoaded += Came;
        }
        private void OnDestroy() { LevelManager.OnEvacuated -= Out; RaidUtilities.OnRaidEnd -= Ended; Health.OnDead -= Killed; InteractableLootbox.OnStartLoot -= Looted; Run.changed -= Turned; MultiSceneCore.OnSubSceneLoaded -= Came; Marks.Drop(mark); if (Hud != null) Destroy(Hud.gameObject); if (Board != null) Destroy(Board.gameObject); if (Air != null) Destroy(Air.gameObject); foreach (var q in Squads) if (q != null) Destroy(q.gameObject); if (Moving != null) Destroy(Moving.gameObject); Marks.Drop(prizeMark); if (glint != null) Destroy(glint.gameObject); Signals.Clear(); if (Me == this) Me = null; }

        private void Update()
        {
            if (!LevelManager.LevelInited || !LevelManager.AfterInit || CharacterMainControl.Main == null) return; if (ready < 0) { ready = Time.time + 1.5f; return; } if (Time.time < ready) return; if (MultiSceneCore.Instance == null || MultiSceneCore.Instance.IsLoading) return; if (Hud == null) Begin(); if (Over) return;
            if (!Away) foreach (var b in Beats) if (b.at > 0 && Now >= b.at - b.warn) { b.at = -1; Fire(b); }
            if (Time.time > look) { look = Time.time + 0.2f; Watch(); Rich(); if (!Away) Late(); } if (Run.state == State.Holding && Settings.Now.leak && Leak.Tick(Time.time)) Expose();
        }

        private void Begin()
        {
            // g 是空的：不认识的图，只把带过来的单子做完，不发新的，也不放事件
            var g = Land.Here; home = Spot.Scene; var from = CharacterMainControl.Main.transform.position; Places = g?.Places().ToList() ?? new List<Place>(); var fixedExits = g?.Exits(); foreach (var p in Places) p.far = Land.Flat(Land.Of(p), from); Exits = fixedExits ?? Land.Exits(Places); foreach (var e in Exits) e.place.far = Land.Flat(Land.Of(e.place), from);
            Hud = Hud.Make(); Trip.Keep(Hud.gameObject); Board = Board3.Make(); if (Trip.Open) Carry(); if (g != null && !Trip.Event) Beats = Plan.Make(Seed, Settings.Now.strength, g.Beats.Where(k => k == "drop" ? Settings.Now.drop : k == "squad" ? Settings.Now.squad : k != "exit" || Settings.Now.exit).ToList()); if (g != null && Settings.Now.prize && !Trip.Prize) Treasure().Forget(); if (g != null && Settings.Now.jobs && Run.state == State.None) { Offers = Core.Board.Deal(Seed, EXPManager.Level, Places.Where(p => p.far > 25 && Reach(p, from)).ToList(), Exits.Select(e => e.place).ToList(), Leaders()); var booked = Ahead.Take(g.Id); if (booked != null) Booked(booked, from); else if (Settings.Now.offer) Hud.Offer(Offers.Count); }
            Log.Info($"{MultiSceneCore.MainSceneID}：地方 {Places.Count}，出口 {Exits.Count}，单子 {string.Join("、", Offers.Select(j => j.Title(true) + " " + j.pay))}，事件 {string.Join("、", Beats.Select(b => b.kind + "@" + b.at.ToString("0")))}");
        }

        /// <summary>
        /// 同一局里从别的图过来，单子接着算：东西在身上、人已经干掉、走哪个口都行的，在这张图撤离照样给钱。
        /// 要做的事留在上一张图了就作废，当场说清楚。
        /// </summary>
        private void Carry()
        {
            var j = Run.job; if (j.kind == Kind.Fetch) { seek = Time.time + 4; Regain(); return; } // 分屏时另一个人的包晚一点才读好，等几秒
            if (j.kind == Kind.Leave && (j.only || j.any)) { j.any = true; Goon(); } else if (j.kind == Kind.Hunt && Run.killed) Goon(); else Void();
        }
        private void Regain() { var i = Trip.Targets().FirstOrDefault(); if (i == null) { if (Time.time > seek) { seek = 0; Void(); } return; } seek = 0; Thing = i; Trip.Dress(i, Run.job); Goon(); if (Leak.next > 0) Leak.next = Mathf.Max(Leak.next, Time.time + Leak.first); }
        private void Goon() { Hud.Track(); Hud.Say(Text.L("悬赏还算数", "Bounty still on"), Run.state == State.Active && Run.job.kind == Kind.Leave ? Text.L("在这里搜够再撤离", "Keep searching, then get out") : Text.L("从这里活着撤离就能领钱", "Get out alive from here to get paid"), 5, "paper"); }
        private void Void() { var k = Run.job.kind; Run.Dead(); Hud.Say(Text.L("悬赏作废了", "Bounty void"), k == Kind.Fetch ? Text.L("目标物没带过来", "You left the item behind") : k == Kind.Hunt ? Text.L("目标还在上一张图", "The target is on the last map") : Text.L("没从说好的地方撤离", "You did not leave through the agreed exit"), 6, "paper", Hud.Bad); }
        /// <summary>换了子场景：原来那边的出口可能重建过，这边也可能有自己的出口，重新认一遍。</summary>
        private void Came(MultiSceneCore c, UnityEngine.SceneManagement.Scene s) { if (Hud == null || Land.Here?.Exits() != null) return; Exits.RemoveAll(e => e.area == null && !e.place.always); foreach (var e in Land.Exits(Places)) if (Exits.All(x => x.area != e.area)) Exits.Add(e); }
        /// <summary>出发前挑好的那张：对上这张图里的地方，直接接下。这局走不到原定的地方，就换到最近的一处，并说清楚。</summary>
        private void Booked(Job j, Vector3 from)
        {
            if (j.kind == Kind.Leave) { var e = Exits.Select(x => x.place).FirstOrDefault(p => p.id == j.at.id); if (e == null) return; j.at = e; }
            else { var want = Places.FirstOrDefault(p => p.id == j.at.id); if (want == null) return; if (!Reach(want, from)) { var near = Places.Where(p => p.far > 25 && Reach(p, from)).OrderBy(p => Land.Flat(Land.Of(p), Land.Of(want))).FirstOrDefault(); if (near == null) return; want = near; Hud.Say(Text.L("取货点换了", "Pickup moved"), Text.L("改到" + want.zh, "Now at " + want.en), 5, "fetch"); } j.at = want; }
            int same = Offers.FindIndex(o => o.kind == j.kind); if (same >= 0) Offers[same] = j; else Offers.Add(j); Take(j);
        }
        /// <summary>从出生点真的走得到，才拿来发单。隔着锁着的门、断开的路都不算。</summary>
        private static bool Reach(Place p, Vector3 from) { int walks = 0; for (int i = 0; i < 25 && walks < 3; i++) if (Land.Snap(Land.Of(p) + Quaternion.Euler(0, i * 45, 0) * Vector3.forward * (i == 0 ? 0 : (1 + (i - 1) / 8) * p.r / 3), out var at, 2) && Land.Linked(from, at)) { walks++; if (Land.Near(from, at)) return true; } Log.Info("走不到 " + p.zh + "，这局不发那里的单子"); return false; }
        // ---------- 能悬赏的人 ----------
        /// <summary>原版带队的敌人。</summary>
        private List<Mark> Leaders()
        {
            preys.Clear(); var l = new List<Mark>(); void Put(string id, CharacterMainControl c, string zh, string en, int crew) { if (c == null || c.Health == null || c.Health.IsDead) return; var at = c.transform.position; float far = Land.Flat(at, CharacterMainControl.Main.transform.position); if (far < 30) return; preys[id] = c; l.Add(new Mark { id = id, zh = zh, en = en, whereZh = Land.Name(at, Places, true), whereEn = Land.Name(at, Places, false), hp = Mathf.RoundToInt(c.Health.MaxHealth) + crew * 30, far = far }); }
            foreach (var r in FindObjectsOfType<CharacterSpawnerRoot>()) { var alive = r.CreatedCharacters.Where(c => c != null && c.Health != null && !c.Health.IsDead && c.characterPreset != null && Team.IsEnemy(Teams.player, c.Team) && c.Team != Teams.lab && c.Team != Teams.wolf && c.Team != Teams.all).ToList(); if (alive.Count < 2) continue; var top = alive.OrderByDescending(c => c.characterPreset.isBoss).ThenByDescending(c => c.Health.MaxHealth).First(); var n = top.characterPreset.DisplayName; Put("npc" + r.SpawnerGuid, top, top.characterPreset.isBoss ? n : n + "头目", top.characterPreset.isBoss ? n : "the " + n + " leader", alive.Count); }
            return l.OrderBy(m => m.id, StringComparer.Ordinal).ToList();
        }

        // ---------- 接单 ----------
        public bool Take(Job j)
        {
            if (!Run.Take(j)) return false; Sfx.Play("take", 0.9f); 
            if (j.kind == Kind.Fetch) { mark = Marks.Area(Land.Of(j.at), j.at.r, Text.Key("Job", "悬赏：" + j.Title(true), "Bounty: " + j.Title(false)), Hud.Gold); Lay(j).Forget(); }
            else if (j.kind == Kind.Leave) mark = Marks.Point(Land.Of(j.at), Text.Key("Job", "悬赏：从这里撤离", "Bounty: leave here"), Hud.Gold);
            else if (preys.TryGetValue(j.who.id, out var c) && c != null) { Prey = c; var d = Leak.Blur(dice); mark = Marks.Area(c.transform.position + new Vector3(d.x, 0, d.z), 26, Text.Key("Job", "悬赏：" + j.Title(true), "Bounty: " + j.Title(false)), Hud.Gold); }
            Hud.Track(); return true;
        }
        /// <summary>把目标物放到那个地方：优先放在某只箱子边上，一小团光提示。</summary>
        private async UniTaskVoid Lay(Job j)
        {
            laying = true; try
            {
                var mid = Land.Of(j.at); var at = mid; var near = Land.Boxes().Where(b => Vector3.Distance(b.transform.position, mid) < j.at.r).ToList(); bool ok = false; int walks = 0; for (int k = 0; k < 60 && !ok; k++) { var from = near.Count > 0 && k < 40 ? dice.Of(near).transform.position : mid; var p = from + Quaternion.Euler(0, dice.In(0, 360), 0) * Vector3.forward * dice.In(1.1f, 2.4f); ok = Land.Snap(p, out at, 0.6f) && Land.Linked(CharacterMainControl.Main.transform.position, at) && (walks++ >= 8 || Land.Near(CharacterMainControl.Main.transform.position, at)); } if (!ok) Land.Snap(mid, out at, 6);
                var i = await ItemAssetsCollection.InstantiateAsync(j.thing); if (this == null || i == null) { if (i != null) i.DestroyTree(); return; } Trip.Dress(i, j); i.Drop(at + Vector3.up * 0.15f, false, Vector3.zero, 0); Thing = i; thingAt = at;
                glint = new GameObject("Contracts_Glint").AddComponent<Light>(); Trip.Stay(glint.gameObject); glint.transform.position = at + Vector3.up * 1.1f; glint.color = Hud.Gold; glint.range = 4.5f; glint.intensity = 2.5f; glint.shadows = LightShadows.None;
            }
            catch (Exception e) { Debug.LogException(e); } finally { laying = false; }
        }

        // ---------- 盯进度 ----------
        public CharacterMainControl Holder() { if (Thing == null) return null; var root = Thing.GetRoot(); foreach (var p in People.All) if (p.CharacterItem != null && root == p.CharacterItem) return p; var bag = PetProxy.PetInventory; return bag != null && (Thing.InInventory == bag || bag.Any(x => x != null && x == root)) ? CharacterMainControl.Main : null; }
        private void Watch()
        {
            if (glint != null) glint.intensity = Thing != null && Run.state == State.Active ? 2 + Mathf.Sin(Time.time * 2.6f) * 1.1f : 0; if (Run.job == null) return;
            if (seek > 0) { Regain(); if (seek > 0) return; }
            if (Run.job.kind == Kind.Fetch && !laying) { var h = Holder(); Bearer = h; Run.Hold(h != null); if (Thing == null && (Run.state == State.Active || Run.state == State.Holding)) { Run.Dead(); } else if (h == null && Thing != null && glint != null) { var a = Thing.ActiveAgent; if (a != null) glint.transform.position = a.transform.position + Vector3.up * 1.1f; } }
        }
        /// <summary>离目标多远、往哪走。拿到东西以后指向最近的出口。</summary>
        public bool Goal(Vector3 p, out Vector3 at)
        {
            at = default; if (Run.job == null) return false; bool leave = Run.job.kind == Kind.Leave && !Run.job.any; if (Away && (Run.state == State.Active || leave)) return false; /* 另一个子场景里的坐标对不上 */ var near = Exits.Where(e => e.place.always || e.area != null && e.area.isActiveAndEnabled).OrderBy(e => Land.Flat(Land.Of(e.place), p)).Select(e => (Vector3?)Land.Of(e.place)).FirstOrDefault();
            switch (Run.state) { case State.Holding: at = near ?? p; return near != null; case State.Ready: at = leave ? Land.Of(Run.job.at) : near ?? p; return leave || near != null; case State.Active: if (Run.job.kind == Kind.Hunt) { if (mark == null) return false; at = mark.transform.position; } else if (Run.job.kind == Kind.Leave && !leave) { at = near ?? p; return near != null; } else { at = Land.Of(Run.job.at); if (Run.job.kind == Kind.Fetch && Thing != null && Vector3.Distance(p, thingAt) < 9) at = Thing.ActiveAgent != null ? Thing.ActiveAgent.transform.position : thingAt; } return true; } return false;
        }
        private void Turned(State s)
        {
            Hud?.Track(); if (s == State.Holding) { Leak.Start(Time.time); Marks.Drop(mark); mark = null; Sfx.Play("got", 0.8f); Hud?.Say(Text.L("拿到了", "Secured"), Settings.Now.leak ? Text.L("位置会不时暴露，带它撤离", "Your position will leak. Get it out") : Text.L("带它撤离", "Get it out"), 4, "fetch"); }
            else if (s == State.Active && Leak.next > 0) { Leak.Stop(); Hud?.Say(Text.L("目标物离手", "Item dropped"), Text.L("捡回来才算数", "Pick it back up"), 3); }
            else if (s == State.Ready) { if (Run.job.kind == Kind.Hunt) { Marks.Drop(mark); mark = null; } Sfx.Play("got", 0.8f); Hud?.Say(Run.job.kind == Kind.Hunt ? Text.L("目标已倒下", "Target down") : Text.L("搜够了", "Search done"), Run.job.kind == Kind.Hunt ? Text.L("活着撤离就能领钱", "Get out alive to get paid") : Text.L("去" + Run.job.at.zh, "Go to " + Run.job.at.en), 4); }
            else if (s == State.Lost) { Leak.Stop(); Marks.Drop(mark); mark = null; }
        }
        /// <summary>漏一次位置：响一声，地上推开一圈光；敌人听到的是偏了几米的点。</summary>
        private void Expose()
        {
            var h = Holder(); if (h == null) return; Leaks++; var d = Leak.Blur(dice); var at = h.transform.position + new Vector3(d.x, 0, d.z); Sfx.Play("leak", 1f); Hud.Leaked(at); Pulse.At(h.transform); Marks.Flash(at, 15, Text.Key("Leak", "你在这里暴露过", "Your position leaked here"), Hud.Bad, 14); Shout(at, h.transform.position).Forget(); LastLeak = at; if (carrier != 0) Signals.End(carrier); carrier = Signals.Say("carrier", at, 15, 0, (int)Run.job.pay);
        }
        private void Looted(InteractableLootbox b) { if (b == null || !opened.Add(b.GetInstanceID()) || b.GetComponent<Duckov.Utilities.LootBoxLoader>() == null || !b.Interacting) return; var who = Peek.Get(b, "interactCharacter") as CharacterMainControl; if (who != null && !People.Mine(who)) return; Run.Box(); Hud?.Track(); }
        private void Killed(Health h, DamageInfo info) { if (Prey == null || h != Prey.Health) return; Prey = null; if (People.Mine(info.fromCharacter)) Run.Kill(); else if (Run.state == State.Active) { Run.Dead(); Hud?.Say(Text.L("被人抢先了", "Beaten to it"), Text.L("目标死在别人手里，这单作废", "Someone else got the target"), 4); } }

        // ---------- 事件 ----------
        private void Fire(Beat b)
        {
            Trip.Event = true;
            var d = new Dice(b.seed); var me = CharacterMainControl.Main; if (me == null) return; var here = me.transform.position; Spot Named(Vector3 at) => new Spot { at = at, zh = Land.Name(at, Places, true), en = Land.Name(at, Places, false) }; var s = Settings.Now;
            if (b.kind == "drop" && s.drop && Air == null) { var spot = Land.Open(d, Places, Exits.Select(e => Land.Of(e.place)).ToList()); if (spot == null) Log.Info("没有合适的落点，这局不投"); else Call(spot, b.warn, b.seed); }
            else if (b.kind == "squad" && s.squad) { var gate = Far(d, here); if (gate != null && Places.Count > 0) Enter(Named(gate.Value), Land.Of(d.Of(Places.Where(p => p.worth > 1).DefaultIfEmpty(Places[0]).ToList())), 3, b.warn, false, b.seed); }
            else if (b.kind == "exit" && s.exit && Moving == null) { var open = Exits.Where(e => e.area != null && e.area.isActiveAndEnabled).ToList(); if (open.Count == 0) return; var old = d.Of(open); var pool = Land.Gates().Where(g => Land.Flat(g, Land.Of(old.place)) > 60 && Land.Flat(g, here) > 35 && Land.Near(here, g)).ToList(); if (pool.Count > 0) Shift(old.area, Named(d.Of(pool)), 75); }
        }
        /// <summary>进场的路口：离玩家够远，走得到。</summary>
        private Vector3? Far(Dice d, Vector3 here) { var l = Land.Gates().Where(g => Land.Flat(g, here) > 70 && Land.Near(here, g)).ToList(); return l.Count == 0 ? (Vector3?)null : d.Of(l); }
        public Squad Enter(Spot at, Vector3 goal, int size, float wait, bool hunt, uint seed)
        {
            var q = Squad.Send(at, goal, size, wait, hunt, seed); Squads.Add(q); if (hunt) { Sfx.Play("notice", 0.75f); Hud.Say(Text.L("搜捕队进场", "Hunters entering"), Text.L($"{size} 人，从{at.zh}过来", $"{size} men, from {at.en}"), 5, "squad", Hud.Bad); return q; } float gone = Time.time + wait + 14; Hud.Tell(new News { icon = "squad", color = Hud.Bad, title = () => q.came ? Text.L("佣兵已经进场", "Mercs are in") : Text.L("佣兵小队要进场", "Merc squad inbound"), text = () => Text.L($"{q.size0} 人，从{q.zh}过来", $"{q.size0} men, from {q.en}"), at = () => q.from, left = () => q.came ? 0 : q.left, over = () => q == null || Time.time > gone }); return q;
        }
        public Reroute Shift(CountDownArea old, Spot to, float wait)
        {
            Moving = Reroute.Begin(old, to, wait); if (Moving == null) return null; var m = Moving; var place = new Place { id = $"exit_{to.at.x:0}_{to.at.z:0}", zh = to.zh + "的撤离点", en = En.Exit(to.en), x = to.at.x, y = to.at.y, z = to.at.z, exit = true }; Exits.Add((place, m.now)); if (Run.job != null && Run.job.kind == Kind.Leave) Run.job.any = true; // 出口变了，单子不为难人
            float gone = Time.time + wait + 12; Hud.Tell(new News { icon = "leave", color = Ui2.Go, title = () => m.done ? Text.L("旧撤离点已关闭", "Old exit closed") : Text.L("撤离点要改道", "Exit is moving"), text = () => Text.L("新的在" + m.zh, "New one " + En.Near(m.en)), at = () => to.at, left = () => m.done ? 0 : m.left, over = () => m == null || Time.time > gone }); return m;
        }
        public void Moved(Reroute r) { Exits.RemoveAll(e => e.area == null || e.area == r.was); }
        public List<Squad> Squads = new List<Squad>(); public Reroute Moving; public int Waves { get => Trip.Waves; set => Trip.Waves = value; }
        private News airNews;
        public void Call(Spot s, float wait, uint seed) { Air = Drop.Send(s, wait, EXPManager.Level, seed); var d = Air; airNews = new News { icon = "chute", title = () => d.step >= Drop.Step.Down ? Text.L("空投已落地", "Airdrop is down") : Text.L("空投正在飞来", "Airdrop inbound"), text = () => Text.L("落在" + d.zh, "Landing " + En.Near(d.en)), at = () => d.at, left = () => d.step >= Drop.Step.Down ? 0 : d.left, over = () => d == null }; Hud.Tell(airNews); }
        public void Landed(Drop d) { Hud?.Tell(airNews); Draw(d).Forget(); }
        private async UniTaskVoid Draw(Drop d) { var r = await Lure.Call(d.at, d.at, 85, 6, 40); Lured = r.n; if (d != null) d.Heard(r.at); }
        private async UniTaskVoid Shout(Vector3 at, Vector3 feet) { var r = await Lure.Call(at, feet, 75, 5, 26); Lured = r.n; Calls++; if (Me == this) AIMainBrain.MakeSound(new AISound { pos = r.at, radius = 60, fromTeam = Teams.player, soundType = SoundTypes.alert }); }
        public int Calls { get; private set; }
        public void Opened(Drop d) => Hud?.Done(airNews, Text.L("空投已被打开", "Crate opened"), Text.L("别在这久留", "Do not linger"));

        // ---------- 一件值钱的东西 ----------
        public Item Prize; public InteractableLootbox PrizeBox; private Inventory prizeIn; /* 箱子会跟着子场景卸掉，里面的东西不会 */ private SimplePointOfInterest prizeMark; private int prizeSignal;
        /// <summary>挑一件值钱的放进某个箱子。原版箱子里可能有更贵的，所以不说「最」。地图上只圈出大概范围。</summary>
        private async UniTaskVoid Treasure()
        {
            try
            {
                var here = CharacterMainControl.Main.transform.position; var pick = Core.Prize.Pick(Seed ^ 0x77u, EXPManager.Level, Drop.Pool()); if (pick == null) return; var d = new Dice(Seed ^ 0x1234u); var boxes = Land.Boxes().Where(b => Land.Flat(b.transform.position, here) > 60 && Mathf.Abs(b.transform.position.y - here.y) < 30 && Land.Linked(here, b.transform.position)).OrderBy(b => b.transform.position.x).ThenBy(b => b.transform.position.z).ToList(); var rich = boxes.Where(b => Places.Any(p => p.worth > 1 && Vector3.Distance(Land.Of(p), b.transform.position) < p.r + 14)).ToList(); if (rich.Count > 0 && d.F < 0.6f) boxes = rich; if (boxes.Count == 0) return; var box = d.Of(boxes); for (int k = 0; k < 6 && !Land.Near(here, box.transform.position); k++) box = d.Of(boxes); var inv = box.Inventory; await UniTask.WaitWhile(() => inv != null && inv.Loading); var i = await ItemAssetsCollection.InstantiateAsync(pick.id); if (i == null) return; if (this == null || box == null || inv == null) { i.DestroyTree(); return; }
                i.FromInfoKey = "Contracts_Prize"; if (inv.GetFirstEmptyPosition() < 0 || inv.GetFirstEmptyPosition() >= inv.Capacity) inv.SetCapacity(inv.Capacity + 1); if (!inv.AddItem(i)) { i.DestroyTree(); return; } Prize = i; PrizeBox = box; prizeIn = inv; Trip.Prize = true; var (x, z) = Leak.Blur(d); var at = box.transform.position + new Vector3(x, 0, z); prizeMark = Marks.Area(at, 26, Text.Key("Prize", "有人看见过：" + i.DisplayName, "Spotted: " + i.DisplayName), new Color(0.75f, 0.5f, 1f)); prizeSignal = Signals.Say("prize", at, 26, 0, i.GetTotalRawValue());
                var name = i.DisplayName; Hud.Say(Text.L("有人看见一件值钱的", "Something valuable was spotted"), name + " · " + Land.Name(at, Places, Text.Zh), 6, "gem", new Color(0.8f, 0.62f, 1f)); // 说一句就收，之后只留在地图上
            }
            catch (Exception e) { Debug.LogException(e); }
        }
        private void Rich() { if (prizeSignal == 0) return; if (Prize != null && prizeIn != null && Prize.InInventory == prizeIn) return; Signals.End(prizeSignal); prizeSignal = 0; Marks.Drop(prizeMark); prizeMark = null; bool mine = Prize != null && People.All.Any(p => p.CharacterItem != null && Prize.GetRoot() == p.CharacterItem); if (mine) { Sfx.Play("got", 0.8f); Hud.Say(Text.L("那件值钱的到手了", "You found the spotted loot"), Prize.DisplayName, 4, "gem"); } else Hud.Say(Text.L("那件值钱的被拿走了", "The spotted loot is gone"), Text.L("有人比你先到", "Someone got there first"), 4); }
        private void Late() { if (!Settings.Now.pressure) return; int w = Pressure.Due(Now, Waves, Settings.Now.strength); if (w < 0) return; Waves++; var d = new Dice(Seed + (uint)w * 31 + 5); var here = CharacterMainControl.Main.transform.position; var g = Far(d, here); if (g != null) Enter(new Spot { at = g.Value, zh = Land.Name(g.Value, Places, true), en = Land.Name(g.Value, Places, false) }, here, Pressure.Size(w), 20, true, d.Next()); }

        // ---------- 结账 ----------
        /// <summary>游戏在写存档之前发这个事件，所以钱、物资和背包写在同一次存档里，读档不会多给也不会少给。</summary>
        private void Out(EvacuationInfo info)
        {
            Over = true;
            if (Run.job == null || Run.state == State.None || Run.state == State.Lost || Run.state == State.Paid) return; var exit = Exits.OrderBy(e => Land.Flat(Land.Of(e.place), info.position)).Select(e => e.place.id).FirstOrDefault(); bool had = Holder() != null; bool ok = Run.Out(exit); if (Thing != null && (had || ok && Run.job.kind == Kind.Fetch)) { Trip.Scrap(Thing); Thing = null; }
            if (ok) { EconomyManager.Add(Run.job.pay); Pack(Run.job).Forget(); Stats.Won(Run.job.pay); } else Stats.Fail(); Receipt.Show(Run.job, ok);
        }
        /// <summary>物资直接进仓库的待领区。预制体早就载入了，这里当场做出来，不等。</summary>
        private static async UniTaskVoid Pack(Job j) { foreach (var g in j.goods) for (int k = 0; k < g.n; k++) { var i = ItemAssetsCollection.InstantiateSync(g.id); if (i != null) { i.Inspected = true; PlayerStorage.Push(i, true); } } await UniTask.CompletedTask; }
        private void Ended(RaidUtilities.RaidInfo r) { Over = true; if (!r.dead) return; Trip.Scrap(Thing); Thing = null; /* 原版随后才把身上的东西装进墓碑，目标物不跟进去 */ if (Run.job != null && (Run.state == State.Active || Run.state == State.Holding || Run.state == State.Ready)) { Run.Dead(); Stats.Fail(); Receipt.Show(Run.job, false); } }
    }

    /// <summary>把附近的敌人真的引过来：让他们换到那一带去搜，过一阵再放回原处。他们仍然要看见你才会开枪。</summary>
    internal sealed class Lure : MonoBehaviour
    {
        private readonly List<(AICharacterController ai, Vector3 home, float range, float chase)> pulled = new List<(AICharacterController, Vector3, float, float)>(); private float until, kick; private Vector3 goal; private static readonly HashSet<AICharacterController> busy = new HashSet<AICharacterController>();
        /// <summary>返回叫到几个人、叫他们去哪。动静要从那里发，不然他们会去墙那边找。</summary>
        /// <param name="feet">人（或箱子）真正在的地方：叫他们去的地方必须从这里走得到。</param>
        public static async UniTask<(int n, Vector3 at)> Call(Vector3 at, Vector3 feet, float reach, int most, float sec)
        {
            if (!Land.Snap(feet, out var own, 14)) own = feet; var round = await Land.Flood(own, 70); if (Raid.Me == null) return (0, at); at = round == null ? own : Land.Roomy(at, own, round); /* 不知道哪里走得到，就只敢用人脚下 */ var close = await Land.Flood(at, reach * 1.8f); if (Raid.Me == null) return (0, at); busy.RemoveWhere(a => a == null);
            var near = FindObjectsOfType<CharacterMainControl>().Where(c => c.aiCharacterController != null && c.Team != Teams.all && Team.IsEnemy(Teams.player, c.Team) && !c.name.StartsWith("Rival_") && Vector3.Distance(c.transform.position, at) < reach && !busy.Contains(c.aiCharacterController) && CanCome(c) && Land.In(close, c.transform.position)).OrderBy(c => Vector3.Distance(c.transform.position, at)).Take(most).ToList(); if (near.Count == 0) return (0, at);
            var l = new GameObject("Contracts_Lure").AddComponent<Lure>(); l.until = Time.time + sec; l.goal = at;
            // 原版每帧把跟班的巡逻点改回队长身边，所以叫到跟班就要连队长一起叫
            var all = near.Select(c => c.aiCharacterController).ToList(); foreach (var a in all.ToList()) { var boss = a.group != null && a.group.hasLeader ? a.group.LeaderAI : null; if (boss != null && boss != a && !all.Contains(boss) && !busy.Contains(boss) && CanCome(boss.CharacterMainControl) && Land.In(close, boss.transform.position)) all.Add(boss); }
            // 听到动静后原版按 traceTargetChance 二选一：走向声音的位置，或者另一条分支。那条分支里的走动围着一个没填的人走，当场失败、每帧重来，人就站在原地。所以叫来的人都走前一条
            foreach (var a in all) { busy.Add(a); l.pulled.Add((a, a.patrolPosition, a.patrolRange, a.traceTargetChance)); a.patrolPosition = at; a.patrolRange = Mathf.Min(a.patrolRange, 3); a.traceTargetChance = 1; } return (all.Count, at);
        }
        /// <summary>
        /// 来不了的不叫，把名额留给能来的：离玩家太远的原版让他休眠；听力是 0 的在装箱子埋伏（精英敌人的「拟态」），等人靠近才动；
        /// 移动开关关着的是跟着本体走的分身；走速是 0 的是炮台。
        /// </summary>
        private static bool CanCome(CharacterMainControl c)
        {
            if (c == null || !c.isActiveAndEnabled || c.Health == null || c.Health.IsDead) return false; var a = c.aiCharacterController; if (a == null || !a.isActiveAndEnabled || a.hearingAbility <= 0.01f || c.movementControl == null || !c.movementControl.MovementEnabled || c.CharacterWalkSpeed <= 0.1f) return false;
            var sleep = Duckov.Utilities.SetActiveByPlayerDistance.Instance; var who = LevelManager.Instance != null && LevelManager.Instance.ControllingCharacter != null ? LevelManager.Instance.ControllingCharacter : CharacterMainControl.Main; return sleep == null || who == null || Vector3.Distance(who.transform.position, c.transform.position) < sleep.Distance - 3;
        }
        /// <summary>没进警觉的每秒再告诉他一次，进了警觉原版自己会走过来。看见人的不插手，让他打。</summary>
        private void Update()
        {
            if (Time.time > until || Raid.Me == null) { Destroy(gameObject); return; } if (Time.time < kick) return; kick = Time.time + 1;
            foreach (var (a, _, _, chase) in pulled) { if (a == null || !a.isActiveAndEnabled) continue; if (a.searchedEnemy != null) { a.traceTargetChance = chase; continue; } a.traceTargetChance = 1; if (Astray(a)) { Fixed++; a.MoveToPos(goal); continue; } if (!a.alert && !a.noticed && Land.Flat(a.transform.position, goal) > 9) Tell(a); }
        }
        /// <summary>高台、窄道上找不到一圈都敞开的地方，追查还是可能挑到墙那边的点。他手上的路已经算好了，长得离谱就改指到走得到的那一点。没拉直的路本来就虚高一到两倍，所以放宽到四倍再加 60 米。</summary>
        private bool Astray(AICharacterController a) { var c = Peek.Get(a, "pathControl") as AI_PathControl; if (c == null || c.path == null || Land.Flat(a.transform.position, goal) < 4) return false; return c.path.GetTotalLength() > Land.Flat(a.transform.position, goal) * 4 + 60; }
        /// <summary>纠正过几次，测试看。</summary>
        public static int Fixed;
        /// <summary>
        /// 直接让他听见，不看听力和距离。刚被唤醒的人状态图从头走，进巡逻时原版会把「察觉」清掉，那一刻的动静等于白听；听力差的也听不见。
        /// 以前是给他硬塞一条路，可巡逻里夹着随机等待，换目标又会先折回脚下那块地的中心，人就来回走。
        /// </summary>
        private void Tell(AICharacterController a) { if (hear == null) return; try { hear.Invoke(a, new object[] { new AISound { pos = goal, radius = 10000, fromTeam = Teams.player, soundType = SoundTypes.alert } }); } catch (System.Exception e) { Log.Info("告诉敌人失败：" + e.Message); } }
        private static readonly System.Reflection.MethodInfo hear = typeof(AICharacterController).GetMethod("OnSound", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        private void OnDestroy() { foreach (var (a, home, range, chase) in pulled) { busy.Remove(a); if (a == null) continue; a.patrolPosition = home; a.patrolRange = range; a.traceTargetChance = chase; } }
    }

    /// <summary>战绩跟着存档走，和钱写在一起。</summary>
    internal static class Stats
    {
        public static int Done => SavesSystem.Load<int>("Contracts_Done"); public static long Earned => SavesSystem.Load<long>("Contracts_Earned"); public static int Streak => SavesSystem.Load<int>("Contracts_Streak");
        public static void Won(long pay) { SavesSystem.Save("Contracts_Done", Done + 1); SavesSystem.Save("Contracts_Earned", Earned + pay); SavesSystem.Save("Contracts_Streak", Streak + 1); } public static void Fail() => SavesSystem.Save("Contracts_Streak", 0);
    }
    /// <summary>位置暴露时，从人脚下推开的一圈光。</summary>
    internal sealed class Pulse : MonoBehaviour
    {
        private Decal ring; private Transform who; private float t; public static void At(Transform who) { for (int i = 0; i < 3; i++) { var p = new GameObject("CT_pulse").AddComponent<Pulse>(); p.who = who; p.t = -i * 0.22f; p.ring = Models.Ground("ring", who.position, 0.1f, Color.clear, p.transform); } }
        private void Update() { t += Time.deltaTime; if (t > 1.9f || who == null) { Destroy(gameObject); return; } float k = Mathf.Clamp01(t / 1.9f), e = 1 - Mathf.Pow(1 - k, 3); ring.transform.position = who.position + Vector3.up * 0.12f; ring.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 30, e); ring.Paint(new Color(1, 0.42f, 0.3f, t < 0 ? 0 : 0.75f * (1 - k) * (1 - k))); }
    }
}
