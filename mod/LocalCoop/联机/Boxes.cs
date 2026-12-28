using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.UI;
using Duckov.Utilities;
using DuckShared;
using HarmonyLib;
using ItemStatsSystem;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>
    /// 几个人同翻一个箱子。谁占哪件、搜没搜完、东西归谁，都由房主判定。
    /// 客机照常在原版界面里拖放，每帧比对出「拿了哪件、放了什么」报给房主；一次报告要么整体成立，要么整体退回。
    /// </summary>
    internal static partial class World
    {
        private enum Act : byte { Take, Give, Edit, Put, Move }
        private struct Step { public Act Do; public int Uid, N; public uint Hash; public ItemNode Node; }
        /// <summary>一件东西和它里面的每一件，记下当时的数量。退回时靠它算清楚谁多了什么。</summary>
        private struct Bit { public Item Thing; public int Type, Count; public bool Stack; }

        // ---- 签名：不含数量和是否搜过，它们单独处理 ----
        private static ItemNode Plain(Item i, bool count = false) { var n = Gear.Take(i); Strip(n); if (!count) n.Vars.RemoveAll(v => v.Key == "Count"); return n; }
        private static void Strip(ItemNode n) { n.Seen = false; n.Uid = 0; foreach (var s in n.Slots) Strip(s.Value); foreach (var s in n.Bag) Strip(s.Value); }
        private static uint HashOf(ItemNode n) { uint h = 2166136261; foreach (var b in Gear.Pack(n)) h = (h ^ b) * 16777619; return h; }
        private static uint HashOf(Item i) => HashOf(Plain(i));
        private static void Flat(Item i, List<Bit> to) { foreach (var x in i.GetAllChildren()) to.Add(new Bit { Thing = x, Type = x.TypeID, Count = x.StackCount, Stack = x.Stackable }); if (!to.Any(b => b.Thing == i)) to.Add(new Bit { Thing = i, Type = i.TypeID, Count = i.StackCount, Stack = i.Stackable }); }

        // ================= 房主 =================
        private sealed class Crate
        {
            public BoxRef Ref; public InteractableLootbox Box; public Inventory Inv; public readonly SearchBoard Board = new SearchBoard(); public Dictionary<int, Item> Items = new Dictionary<int, Item>(); public Dictionary<Item, int> Ids = new Dictionary<Item, int>();
            public readonly HashSet<Mate> Remote = new HashSet<Mate>(); public readonly Dictionary<Mate, double> Late = new Dictionary<Mate, double>(); public int Seen = -1; public byte[] Sent; public double Next;
        }
        private static readonly Dictionary<BoxRef, Crate> shared = new Dictionary<BoxRef, Crate>(); private static int lastUid; private static readonly List<int> found = new List<int>(); private static readonly List<(int, double, bool)> rows = new List<(int, double, bool)>();

        private static bool Looking(Inventory v) => v != null && LootView.Instance != null && LootView.Instance.open && LootView.Instance.TargetInventory == v && !MeDown;
        private static Crate Share(BoxRef k, InteractableLootbox b) { if (!shared.TryGetValue(k, out var s)) shared[k] = s = new Crate { Ref = k, Box = b, Inv = b.Inventory }; return s; }
        /// <summary>给箱子里的东西编号，并告诉占用表现在有什么。</summary>
        private static void Number(Crate s)
        {
            var ids = new Dictionary<Item, int>(); var items = new Dictionary<int, Item>(); rows.Clear();
            foreach (var i in s.Inv) { if (i == null || ids.ContainsKey(i)) continue; if (!s.Ids.TryGetValue(i, out int id)) id = ++lastUid; ids[i] = id; items[id] = i; rows.Add((id, GameplayDataSettings.LootingData.GetInspectingTime(i), !i.NeedInspection)); } s.Ids = ids; s.Items = items; s.Board.Sync(rows);
        }
        private static void ReadBoxOpen(Mate m, Reader r)
        {
            var k = ReadRef(r); r.End(); var b = BoxOf(k); var body = m.Body?.Duck;
            if (!On || b == null || b.Inventory == null || body == null || IsDown(m) || (b.transform.position - body.transform.position).magnitude > 7f || !b.gameObject.activeInHierarchy) { Shut(m, k, true); Net.Log(m.Name + " 开不了 " + k + (b == null ? "：没有这个箱子" : "")); return; } Hand(m, k, b).Forget();
        }
        private static void Shut(Mate m, BoxRef k, bool say) { Put(Net.Begin(Msg.BoxDeny), k).Bool(say); Net.Send(m, true); }
        /// <summary>客机打开了箱子，在房主这边触发：原版的 OnStartLoot 只认本机的人，而且会打开界面，不能借用。别的模组可能用反射订阅，不要改名。</summary>
        public static event Action<InteractableLootbox> GuestOpened;
        private static async UniTaskVoid Hand(Mate m, BoxRef k, InteractableLootbox b)
        { float t = Time.realtimeSinceStartup; while (b != null && b.Inventory.Loading && Time.realtimeSinceStartup - t < 5) await UniTask.Yield(); if (!On || b == null || m.Away) return; var s = Share(k, b); s.Remote.Add(m); s.Late.Remove(m); s.Board.Open(m.Index); Number(s); s.Board.Advance(Net.Time, found); SendContents(s, m); SendMarks(s); try { GuestOpened?.Invoke(b); } catch (Exception e) { Debug.LogError("[NetCoop] GuestOpened 的订阅者出错: " + e); } }

        private static void WriteContents(Crate s, Writer w)
        { w.U16(Mathf.Clamp(s.Inv.Capacity, 0, ItemWire.MaxPos + 1)).Bool(s.Inv.NeedInspection); int n = 0; for (int i = 0; i < s.Inv.Content.Count && i <= ItemWire.MaxPos; i++) if (s.Inv.Content[i] != null) n++; w.Var((uint)n); for (int i = 0; i < s.Inv.Content.Count && i <= ItemWire.MaxPos; i++) { var x = s.Inv.Content[i]; if (x == null) continue; w.Var((uint)i).Var((uint)s.Ids[x]); ItemWire.Write(w, Plain(x, true)); } }
        private static void SendContents(Crate s, Mate m) { Put(Net.Begin(Msg.BoxData), s.Ref).U32(m.Ops.Last); WriteContents(s, Net.W); Net.Send(m, true); }
        private static readonly Writer signW = new Writer();
        private static void Spread(Crate s, bool force) { WriteContents(s, signW.Clear()); var now = signW.ToArray(); if (!force && s.Sent != null && now.SequenceEqual(s.Sent)) return; s.Sent = now; foreach (var m in s.Remote) SendContents(s, m); }
        private static void SendMarks(Crate s)
        {
            s.Seen = s.Board.Version; double now = Net.Time; foreach (var e in s.Board.Snapshot()) if (s.Items.TryGetValue(e.Id, out var i) && i != null && i.Inspecting != e.Who >= 0) i.Inspecting = e.Who >= 0; if (s.Remote.Count == 0) return;
            Put(Net.Begin(Msg.BoxMarks), s.Ref).Var((uint)s.Board.Count); foreach (var e in s.Board.Snapshot()) { Net.W.Var((uint)e.Id).U8(e.Done ? 254 : e.Who < 0 ? 255 : e.Who); if (!e.Done && e.Who >= 0) Net.W.F32((float)Math.Max(0, now - e.Start)).F32((float)e.Length); } foreach (var m in s.Remote) Net.Send(m, true);
        }
        private static void HostBoxes()
        {
            var view = LootView.Instance; if (view != null && view.open && view.TargetInventory != null && hostBox != null && hostBox.Inventory == view.TargetInventory && RefOf(hostBox, out var hk)) Share(hk, hostBox); if (shared.Count == 0) return; List<BoxRef> gone = null;
            foreach (var p in shared)
            {
                var s = p.Value; if (s.Box == null || s.Inv == null) { foreach (var m in s.Remote) Shut(m, s.Ref, false); (gone = gone ?? new List<BoxRef>()).Add(p.Key); continue; }
                foreach (var m in s.Remote.ToList()) { var d = m.Body?.Duck; if (!m.Away && !IsDown(m) && (d == null || (d.transform.position - s.Box.transform.position).magnitude < 12)) continue; if (!m.Away) Shut(m, s.Ref, false); Leave(s, m); }
                bool me = Looking(s.Inv); if (me) s.Board.Open(0); else s.Board.Close(0); Number(s); found.Clear(); if (me || s.Remote.Count > 0) s.Board.Advance(Net.Time, found); foreach (int id in found) if (s.Items.TryGetValue(id, out var i) && i != null) i.Inspected = true;
                if (Net.Time > s.Next) { s.Next = Net.Time + 0.1; if (s.Remote.Count > 0) Spread(s, false); } if (s.Seen != s.Board.Version) SendMarks(s);
                if (s.Board.AllDone && !s.Inv.hasBeenInspectedInLootBox) { s.Inv.hasBeenInspectedInLootBox = true; s.Box.SetMarkerUsed(); }
                foreach (var l in s.Late.Where(l => Net.Time > l.Value).Select(l => l.Key).ToList()) s.Late.Remove(l); if (me || s.Remote.Count > 0 || s.Late.Count > 0) continue;
                used.Add(s.Ref); s.Box.CheckHideIfEmpty(); TellUsed(s.Ref, s.Inv.IsEmpty(), null); (gone = gone ?? new List<BoxRef>()).Add(p.Key);
            }
            if (gone != null) foreach (var g in gone) shared.Remove(g);
        }
        /// <summary>他不看了：放开占着的那件。路上可能还有他刚做的操作，再认五秒。</summary>
        private static void Leave(Crate s, Mate m) { s.Remote.Remove(m); s.Board.Close(m.Index); s.Late[m] = Net.Time + 5; }
        private static void ReadBoxClose(Mate m, Reader r) { var k = ReadRef(r); r.End(); if (shared.TryGetValue(k, out var s) && s.Remote.Contains(m)) Leave(s, m); }
        private static void ReadBoxClaim(Mate m, Reader r) { var k = ReadRef(r); int uid = (int)r.Var(); r.End(); if (shared.TryGetValue(k, out var s) && s.Remote.Contains(m) && !s.Board.Claim(m.Index, uid, Net.Time)) SendMarks(s); }

        private static void ReadBoxOps(Mate m, Reader r)
        {
            var k = ReadRef(r); uint n = r.U32(); int c = r.Count(400); var steps = new List<Step>();
            for (int i = 0; i < c; i++)
            {
                var t = new Step { Do = (Act)r.U8() }; if (t.Do != Act.Put) t.Uid = r.Count(int.MaxValue); if (t.Do == Act.Take || t.Do == Act.Edit) t.Hash = r.U32(); if (t.Do == Act.Take || t.Do == Act.Give) { t.N = r.Count(1000000); if (t.N < 1) throw new BadPacket("数量"); }
                if (t.Do == Act.Put || t.Do == Act.Move) t.N = r.Count(ItemWire.MaxPos); if (t.Do == Act.Put || t.Do == Act.Edit) t.Node = ItemWire.Read(r, Gear.Known); if (t.Do > Act.Move) throw new BadPacket("箱子操作"); steps.Add(t);
            }
            r.End(); if (!m.Ops.Begin(n, out var old)) { if (old != null) Net.Link.Send(m.Peer, old, old.Length, true); return; }
            bool ok = shared.TryGetValue(k, out var s) && s.Box != null && s.Inv != null && (s.Remote.Contains(m) || s.Late.ContainsKey(m)); if (ok) { Number(s); ok = Fits(s, steps); }
            if (!ok) { Net.Begin(Msg.BoxNo).U32(n); m.Ops.Finish(n, Net.W.ToArray()); Net.Send(m, true); Rejected++; if (s != null && s.Remote.Contains(m)) SendContents(s, m); return; }
            bool was = Applying; Applying = true; List<Item> fresh; try { fresh = Carry(s, steps); } finally { Applying = was; } Number(s); Net.Begin(Msg.BoxOk).U32(n).Var((uint)fresh.Count); foreach (var f in fresh) Net.W.Var((uint)s.Ids[f]).U32(HashOf(f)); m.Ops.Finish(n, Net.W.ToArray()); Net.Send(m, true); Spread(s, true); s.Next = Net.Time + 0.1;
        }
        public static int Rejected;
        /// <summary>先整体核对，全都成立才动手。</summary>
        private static bool Fits(Crate s, List<Step> steps)
        {
            var left = new Dictionary<int, int>(); foreach (var t in steps)
            {
                if (t.Do == Act.Put) continue; if (!s.Items.TryGetValue(t.Uid, out var i) || i == null) { if (t.Do == Act.Move) continue; return false; } if (t.Do == Act.Move) continue; if (!s.Board.TryGet(t.Uid, out var e) || !e.Done) return false; if (!left.TryGetValue(t.Uid, out int have)) have = i.StackCount;
                if (t.Do == Act.Take) { if (HashOf(i) != t.Hash || have < t.N) return false; have -= t.N; } else if (t.Do == Act.Give) { if (!i.Stackable || have <= 0 || have + t.N > i.MaxStackCount) return false; have += t.N; } else if (HashOf(i) != t.Hash || i.TypeID != t.Node.Type) return false; left[t.Uid] = have;
            }
            return true;
        }
        /// <returns>新放进来和改过的东西，按报告里的顺序。</returns>
        private static List<Item> Carry(Crate s, List<Step> steps)
        {
            var inv = s.Inv; var fresh = new List<Item>(); foreach (var t in steps)
            { if (t.Do == Act.Take) { var i = s.Items[t.Uid]; if (t.N >= i.StackCount) { i.Detach(); i.DestroyTree(); s.Items.Remove(t.Uid); } else i.StackCount -= t.N; } else if (t.Do == Act.Give) s.Items[t.Uid].StackCount += t.N; }
            var moves = steps.Where(t => t.Do == Act.Move && s.Items.TryGetValue(t.Uid, out var i) && i != null).Select(t => (i: s.Items[t.Uid], at: t.N, from: inv.GetIndex(s.Items[t.Uid]))).ToList(); foreach (var v in moves) v.i.Detach(); var lost = new List<(Item i, int from)>(); foreach (var v in moves) if (inv.GetItemAt(v.at) != null || !inv.AddAt(v.i, v.at)) lost.Add((v.i, v.from)); foreach (var v in lost) if (inv.GetItemAt(v.from) != null || !inv.AddAt(v.i, v.from)) Settle(inv, v.i, 0);
            foreach (var t in steps)
            {
                if (t.Do == Act.Put) { var i = Gear.Make(t.Node); i.Inspected = true; Settle(inv, i, t.N); fresh.Add(i); }
                else if (t.Do == Act.Edit) { var o = s.Items[t.Uid]; int at = inv.GetIndex(o), id = s.Ids[o]; o.Detach(); o.DestroyTree(); var i = Gear.Make(t.Node); i.Inspected = true; Settle(inv, i, at); s.Items[t.Uid] = i; s.Ids.Remove(o); s.Ids[i] = id; fresh.Add(i); }
            }
            return fresh;
        }
        /// <summary>放到想要的格子；被占了就放第一个空格，满了就加一格。永远放得进去。</summary>
        private static void Settle(Inventory inv, Item i, int at)
        { if (at >= inv.Capacity) inv.SetCapacity(at + 1); if (inv.GetItemAt(at) == null && inv.AddAt(i, at)) return; int e = inv.GetFirstEmptyPosition(); if (e < 0 || e >= inv.Capacity) { e = inv.Capacity; inv.SetCapacity(e + 1); } if (!inv.AddAt(i, e)) Debug.LogError("[NetCoop] 放不进箱子 " + i.TypeID); }

        // ================= 客机 =================
        private sealed class Held { public Item Thing; public int Uid, At, Count; public uint HostHash, Mine; public List<Bit> Bits = new List<Bit>(); }
        private sealed class Flown { public uint Op; public bool Complex; public List<Bit> Before = new List<Bit>(), After = new List<Bit>(); public List<Held> Fresh = new List<Held>(); }
        private sealed class Session { public BoxRef Ref; public InteractableLootbox Box; public Inventory Inv; public bool Granted, Closing, SeenOpen, Stale; /// <summary>刚被退回，等房主发来最新内容。这期间不比对，也不让点。</summary>
            public bool Resync; public double Asked, Deep; public uint LastOp; public List<Held> Base = new List<Held>(); public readonly List<Flown> Flying = new List<Flown>(); public readonly SearchBoard Board = new SearchBoard(); }
        private static readonly List<Session> sessions = new List<Session>(); private static uint op; private static InteractableLootbox hostBox; public static int Undone;
        private static Session Mine => sessions.LastOrDefault(s => !s.Closing);
        /// <summary>还没确认的东西被丢出去时先压在这里，确认后再丢。</summary>
        private static readonly List<(Item i, Vector3 at, bool rigid, Vector3 dir, float angle)> waiting = new List<(Item, Vector3, bool, Vector3, float)>(); private static bool Unsure => sessions.Any(s => s.Flying.Count > 0);

        /// <summary>开始开箱。客机先问房主要内容，拿到之前保持「载入中」，原版会等在那里。</summary>
        public static void OnOpen(InteractableLootbox b, CharacterMainControl who)
        {
            if (!On || who != LocalCoop.Scope.RealMain || !RefOf(b, out var k) || b.Inventory == null) return; if (Net.IsHost) { hostBox = b; return; } CloseMine(); sessions.RemoveAll(s => s.Ref.Equals(k) && s.Flying.Count == 0);
            sessions.Add(new Session { Ref = k, Box = b, Inv = b.Inventory, Asked = Net.Time }); b.Inventory.Loading = true; Put(Net.Begin(Msg.BoxOpen), k); Net.ToHost(true);
        }
        private static void CloseMine() { foreach (var s in sessions) { if (s.Closing) continue; s.Closing = true; if (s.Inv != null) s.Inv.Loading = false; if (s.Granted) Report(s, true); Put(Net.Begin(Msg.BoxClose), s.Ref); Net.ToHost(true); } }
        private static void ClientBox()
        {
            for (int n = sessions.Count - 1; n >= 0; n--)
            {
                var s = sessions[n]; if (s.Inv == null || s.Box == null) { Undo(s, true); sessions.RemoveAt(n); continue; } if (s.Closing) { if (s.Granted && s.Flying.Count == 0 && !Report(s, true)) sessions.RemoveAt(n); else if (!s.Granted) sessions.RemoveAt(n); continue; }
                if (!s.Granted) { if (Net.Time - s.Asked > 6) { s.Box.StopInteract(); CloseMine(); NotificationText.Push(Ui.L("房主没有回应，箱子打不开", "The host did not answer")); } continue; }
                bool open = Looking(s.Inv); if (open) s.SeenOpen = true; bool deep = Net.Time > s.Deep; if (deep) s.Deep = Net.Time + 0.15; bool dirty = Report(s, deep); if (s.Stale && !s.Resync && !dirty && s.Flying.Count == 0) { s.Stale = false; Put(Net.Begin(Msg.BoxOps), s.Ref).U32(s.LastOp = ++op).Var(0); s.Flying.Add(new Flown { Op = op }); Net.ToHost(true); }
                if (!open && (s.SeenOpen || Net.Time - s.Asked > 3 && BoxState(s.Box) == InteractableLootbox.LootBoxStates.closed)) CloseMine(); else if (MeDown && LootView.Instance != null && LootView.Instance.open) LootView.Instance.Close();
            }
            Block(sessions.Any(s => s.Resync && !s.Closing)); if (waiting.Count > 0 && !Unsure) { var all = waiting.ToList(); waiting.Clear(); sure = true; try { foreach (var d in all) if (d.i != null) OnDrop(d.i, d.at, d.rigid, d.dir, d.angle); } finally { sure = false; } }
        }

        /// <summary>比对箱子现在的样子和上次房主认可的样子，把变化报上去。</summary>
        /// <param name="deep">也查里面的配件变没变，比较慢。</param>
        /// <returns>真表示还有变化没报上去：前一个操作没确认，要等。</returns>
        /// <param name="probe">不为空时只把差别记进去，什么都不发。</param>
        private static bool Report(Session s, bool deep, Flown probe = null)
        {
            var inv = s.Inv; if (inv.Loading || s.Resync && probe == null) return false; var here = new Dictionary<Item, int>(); for (int i = 0; i < inv.Content.Count; i++) if (inv.Content[i] != null) here[inv.Content[i]] = i; var next = new List<Held>(); var takes = new List<(Step, Held)>(); var moves = new List<Step>(); var rest = new List<Step>(); var before = new List<Bit>(); var after = new List<Bit>(); var fresh = new List<Held>();
            foreach (var h in s.Base)
            {
                if (h.Thing == null || !here.TryGetValue(h.Thing, out int at)) { takes.Add((new Step { Do = Act.Take, Uid = h.Uid, Hash = h.HostHash, N = h.Count }, h)); continue; } here.Remove(h.Thing); int now = h.Thing.StackCount; uint sig = deep ? HashOf(h.Thing) : h.Mine; if (now == h.Count && sig == h.Mine && at == h.At) { next.Add(h); continue; }
                var x = new Held { Thing = h.Thing, Uid = h.Uid, At = at, Count = now, HostHash = h.HostHash, Mine = sig }; Flat(h.Thing, x.Bits); next.Add(x); if (at != h.At) moves.Add(new Step { Do = Act.Move, Uid = h.Uid, N = at }); if (now == h.Count && sig == h.Mine) continue; before.AddRange(h.Bits); after.AddRange(x.Bits);
                if (sig != h.Mine) { rest.Add(new Step { Do = Act.Edit, Uid = h.Uid, Hash = h.HostHash, Node = Plain(h.Thing, true) }); fresh.Add(x); } else rest.Add(new Step { Do = now < h.Count ? Act.Take : Act.Give, Uid = h.Uid, Hash = h.HostHash, N = Math.Abs(now - h.Count) });
            }
            foreach (var p in here.OrderBy(p => p.Value)) { var x = new Held { Thing = p.Key, Uid = -1, At = p.Value, Count = p.Key.StackCount, Mine = HashOf(p.Key) }; Flat(p.Key, x.Bits); next.Add(x); fresh.Add(x); after.AddRange(x.Bits); rest.Add(new Step { Do = Act.Put, N = Mathf.Min(p.Value, ItemWire.MaxPos), Node = Plain(p.Key, true) }); }
            if (takes.Count + moves.Count + rest.Count == 0) return false; if (probe != null) { foreach (var (_, h) in takes) before.AddRange(h.Bits); probe.Before = before; probe.After = after; return true; } bool complex = rest.Count > 0; if (s.Flying.Any(f => f.Complex) || complex && Unsure) return true; if (complex) Journal.BeforeGive(); s.Base = next;
            if (!complex) { foreach (var (t, h) in takes) Tell(s, new List<Step> { t }, new Flown { Before = h.Bits }); if (moves.Count > 0) Tell(s, moves, new Flown()); return false; }
            foreach (var (t, h) in takes) before.AddRange(h.Bits); Tell(s, takes.Select(t => t.Item1).Concat(rest.OrderBy(t => t.Do)).Concat(moves).ToList(), new Flown { Complex = true, Before = before, After = after, Fresh = fresh.OrderBy(f => rest.FindIndex(t => t.Do == Act.Edit && t.Uid == f.Uid) is int e && e >= 0 ? e : int.MaxValue).ToList() }); return false;
        }
        private static void Tell(Session s, List<Step> steps, Flown f)
        {
            f.Op = s.LastOp = ++op; s.Flying.Add(f); Put(Net.Begin(Msg.BoxOps), s.Ref).U32(f.Op).Var((uint)steps.Count);
            foreach (var t in steps) { Net.W.U8((int)t.Do); if (t.Do != Act.Put) Net.W.Var((uint)t.Uid); if (t.Do == Act.Take || t.Do == Act.Edit) Net.W.U32(t.Hash); if (t.Do == Act.Take || t.Do == Act.Give || t.Do == Act.Put || t.Do == Act.Move) Net.W.Var((uint)t.N); if (t.Do == Act.Put || t.Do == Act.Edit) ItemWire.Write(Net.W, t.Node); } Net.ToHost(true);
        }
        private static Session Flight(uint n, out Flown f) { foreach (var s in sessions) { f = s.Flying.FirstOrDefault(x => x.Op == n); if (f != null) return s; } f = null; return null; }
        private static void ReadBoxOk(Reader r)
        {
            uint n = r.U32(); int c = r.Count(400); var ids = new List<(int, uint)>(); for (int i = 0; i < c; i++) ids.Add((r.Count(int.MaxValue), r.U32())); r.End(); if (n > Acked) Acked = n; Journal.AfterTake(); var s = Flight(n, out var f); if (s == null) return; s.Flying.Remove(f); for (int i = 0; i < Math.Min(c, f.Fresh.Count); i++) { f.Fresh[i].Uid = ids[i].Item1; f.Fresh[i].HostHash = ids[i].Item2; }
        }
        private static void ReadBoxNo(Reader r)
        {
            uint n = r.U32(); r.End(); if (n > Acked) Acked = n; var s = Flight(n, out var f); if (s == null) return; s.Flying.Remove(f); Unreported(s); bool was = Applying; Applying = true; try { Undo(f, false); } finally { Applying = was; } Rebase(s); s.Resync = true; Undone++; Journal.AfterTake(); NotificationText.Push(Ui.L("慢了一步，已经被别人拿走了", "Too late, someone else took it")); Duckov.AudioManager.Post("UI/click");
        }

        private static GameObject cover; private static bool sure;
        /// <summary>重新对齐的一小会儿挡住点击，通常不到一帧。</summary>
        private static void Block(bool on)
        { if (cover == null) { if (!on) return; var c = Ui.Canvas("Shield", 30000); c.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>(); var i = Ui.Img("all", c.transform, Color.clear); i.rectTransform.Fill(); i.raycastTarget = true; cover = c.gameObject; UnityEngine.Object.DontDestroyOnLoad(cover); } if (cover.activeSelf != on) cover.SetActive(on); }

        // ---- 退回 ----
        /// <summary>还没报给房主的改动先退回。退回和重新对齐之间也可能有人动手，漏掉一件就会变成两件。</summary>
        private static void Unreported(Session s) { var f = new Flown(); if (!Report(s, true, f)) return; bool was = Applying; Applying = true; try { Undo(f, false); } finally { Applying = was; } Undone++; }
        /// <summary>把箱子现在的样子当作新的起点。</summary>
        private static void Rebase(Session s)
        {
            var next = new List<Held>(); var inv = s.Inv; for (int i = 0; i < inv.Content.Count; i++) { var x = inv.Content[i]; if (x == null) continue; var o = s.Base.FirstOrDefault(h => h.Thing == x); var n = new Held { Thing = x, Uid = o?.Uid ?? -1, HostHash = o?.HostHash ?? 0, At = i, Count = x.StackCount, Mine = HashOf(x) }; Flat(x, n.Bits); next.Add(n); } s.Base = next;
        }
        /// <summary>箱子这边没有悬着的事：都报了，都有答复，也对齐了。</summary>
        public static bool Settled => sessions.All(s => s.Flying.Count == 0 && !s.Resync && !(s.Granted && Report(s, false, new Flown())));

        /// <summary>
        /// 房主没认这次操作：从箱子里拿出来的销毁（它还在房主的箱子里），放进去的拿回来。
        /// 能叠的按数量算，因为可能已经并进身上的另一叠；不能叠的认准那一件。
        /// </summary>
        /// <param name="cut">断线了，不知道房主认没认。只销毁拿到的，不拿回放出去的：宁可少一件，不多出一件。</param>
        private static void Undo(Flown f, bool cut)
        {
            var me = LocalCoop.Scope.RealMain; var body = me != null ? me.CharacterItem : null; var net = new Dictionary<int, int>(); foreach (var b in f.Before) if (b.Stack) net[b.Type] = (net.TryGetValue(b.Type, out int v) ? v : 0) + b.Count; foreach (var b in f.After) if (b.Stack) net[b.Type] = (net.TryGetValue(b.Type, out int v) ? v : 0) - b.Count;
            var stay = new HashSet<Item>(f.After.Select(b => b.Thing)); var was = new HashSet<Item>(f.Before.Select(b => b.Thing));
            if (!cut) foreach (var b in f.After) if (!b.Stack && !was.Contains(b.Thing) && b.Thing != null && (b.Thing.ParentItem == null || was.Contains(b.Thing.ParentItem))) Back(b.Thing);
            foreach (var b in f.Before) if (!b.Stack && !stay.Contains(b.Thing) && b.Thing != null) { foreach (var x in b.Thing.GetAllChildren().ToList()) if (x != b.Thing && !was.Contains(x) && !cut) Back(x); b.Thing.Detach(); b.Thing.DestroyTree(); }
            foreach (var p in net)
            {
                int owe = p.Value; if (owe < 0) { if (cut) continue; while (owe < 0) { var i = ItemAssetsCollection.InstantiateSync(p.Key); i.StackCount = Math.Min(-owe, i.MaxStackCount); i.Inspected = true; owe += i.StackCount; Back(i); } continue; } if (owe == 0) continue;
                var mine = f.Before.Where(b => b.Type == p.Key && b.Thing != null && !stay.Contains(b.Thing)).Select(b => b.Thing).Concat(waiting.Where(w => w.i != null).SelectMany(w => w.i.GetAllChildren().Append(w.i))).Concat(body != null ? body.GetAllChildren() : new List<Item>()).Where(i => i != null && i.TypeID == p.Key).Distinct().ToList();
                foreach (var i in mine) { if (owe <= 0) break; int k = Math.Min(owe, i.StackCount); owe -= k; if (k == i.StackCount) { i.Detach(); i.DestroyTree(); } else i.StackCount -= k; } if (owe > 0) Debug.LogWarning("[NetCoop] 退回时少了 " + owe + " 个 " + p.Key);
            }
        }
        private static void Undo(Session s, bool cut) { bool was = Applying; Applying = true; try { for (int i = s.Flying.Count - 1; i >= 0; i--) Undo(s.Flying[i], cut); s.Flying.Clear(); } finally { Applying = was; } }
        private static void Back(Item i) { i.Detach(); var me = LocalCoop.Scope.RealMain; if (me == null || me.CharacterItem == null) return; if (me.CharacterItem.Inventory.AddAndMerge(i)) return; bool was = Applying; Applying = false; try { i.Drop(me, true); } finally { Applying = was; } }

        // ---- 收房主的内容 ----
        private static void ReadBoxData(Reader r)
        {
            var k = ReadRef(r); uint ack = r.U32(); int cap = r.U16(); bool need = r.Bool(); if (cap > ItemWire.MaxPos + 1) throw new BadPacket("箱子容量"); int n = r.Count(ItemWire.MaxPos + 1); var list = new List<(int at, int uid, ItemNode node)>(); var spots = new HashSet<int>(); var ids = new HashSet<int>(); for (int i = 0; i < n; i++) { int at = r.Count(ItemWire.MaxPos), uid = r.Count(int.MaxValue); if (!spots.Add(at) || !ids.Add(uid)) throw new BadPacket("格子重复"); list.Add((at, uid, ItemWire.Read(r, Gear.Known))); } r.End();
            var s = sessions.LastOrDefault(x => x.Ref.Equals(k) && !x.Closing); if (s == null || s.Inv == null) return; if (s.Resync) { if (ack < s.LastOp || s.Flying.Count > 0) return; Unreported(s); } else if (s.Granted && (ack < s.LastOp || s.Flying.Count > 0 || Report(s, true) || s.Flying.Count > 0)) { if (ack >= s.LastOp) s.Stale = true; return; } s.Stale = s.Resync = false; Show(s, cap, need, list); s.Granted = true; s.Inv.Loading = false;
        }
        /// <summary>照房主的样子摆。没变的东西保留原来那个物品，正在拖的、选中的都不受影响。</summary>
        private static void Show(Session s, int cap, bool need, List<(int at, int uid, ItemNode node)> list)
        {
            bool was = Applying; Applying = true; var inv = s.Inv; var next = new List<Held>(); try
            {
                if (!s.Granted) { inv.Loading = false; inv.DestroyAllContent(); s.Base.Clear(); } inv.NeedInspection = need; var old = new Dictionary<int, Held>(); foreach (var h in s.Base) if (h.Thing != null && h.Uid >= 0) old[h.Uid] = h; var place = new List<(Item i, int at)>(); int top = cap;
                foreach (var (at, uid, node) in list)
                {
                    int count = 1; foreach (var v in node.Vars) if (v.Key == "Count" && v.Type == Value.Int) count = v.I; var bare = Bare(node); uint hash = HashOf(bare); top = Mathf.Max(top, at + 1); Item i; if (old.TryGetValue(uid, out var h) && h.HostHash == hash && h.Thing.TypeID == node.Type) { i = h.Thing; old.Remove(uid); if (i.Stackable && i.StackCount != count) i.StackCount = Mathf.Clamp(count, 1, i.MaxStackCount); if (inv.GetIndex(i) != at) place.Add((i, at)); }
                    else { var spare = new List<Item>(); i = Gear.Make(node, spare); foreach (var x in spare) x.DestroyTree(); i.Inspected = !need; place.Add((i, at)); } next.Add(new Held { Thing = i, Uid = uid, At = at, Count = i.StackCount, HostHash = hash });
                }
                var keep = new HashSet<Item>(next.Select(h => h.Thing)); foreach (var x in inv.Content.Where(x => x != null && !keep.Contains(x)).ToList()) { x.Detach(); x.DestroyTree(); } foreach (var p in place) if (p.i.InInventory == inv) p.i.Detach(); if (inv.Capacity != Mathf.Max(1, top)) inv.SetCapacity(Mathf.Max(1, top)); foreach (var p in place) inv.AddAt(p.i, p.at);
                foreach (var h in next) { h.At = inv.GetIndex(h.Thing); h.Mine = HashOf(h.Thing); Flat(h.Thing, h.Bits); } s.Base = next; Paint(s);
            }
            finally { Applying = was; }
        }
        private static ItemNode Bare(ItemNode n) { var c = new ItemNode { Type = n.Type }; foreach (var v in n.Vars) if (v.Key != "Count") c.Vars.Add(v); c.Slots.AddRange(n.Slots); c.Bag.AddRange(n.Bag); return c; }
        private static void ReadBoxMarks(Reader r)
        {
            var k = ReadRef(r); int n = r.Count(ItemWire.MaxPos + 1); double now = Net.Time - Net.Rtt / 2000; var all = new List<SearchBoard.Entry>(); for (int i = 0; i < n; i++) { var e = new SearchBoard.Entry { Id = r.Count(int.MaxValue), Who = SearchBoard.Nobody }; int w = r.U8(); if (w == 254) e.Done = true; else if (w != 255) { if (w >= Proto.MaxPlayers) throw new BadPacket("玩家号"); e.Who = w; e.Start = now - r.F32(3600); e.Length = r.F32(3600); } all.Add(e); } r.End();
            var s = sessions.LastOrDefault(x => x.Ref.Equals(k) && !x.Closing); if (s == null) return; s.Board.Load(all); if (s.Granted) Paint(s);
        }
        private static void Paint(Session s)
        { foreach (var h in s.Base) { if (h.Thing == null || h.Uid < 0 || h.Thing.InInventory != s.Inv || !s.Board.TryGet(h.Uid, out var e)) continue; if (h.Thing.Inspected != e.Done) h.Thing.Inspected = e.Done; if (h.Thing.Inspecting != e.Who >= 0) h.Thing.Inspecting = e.Who >= 0; } if (s.Granted && s.Board.AllDone) s.Inv.hasBeenInspectedInLootBox = true; }
        private static void ReadBoxDeny(Reader r) { var k = ReadRef(r); bool say = r.Bool(); r.End(); var s = Mine; if (s == null || !s.Ref.Equals(k)) return; bool view = Looking(s.Inv); s.Inv.Loading = false; s.Box.StopInteract(); if (view) LootView.Instance.Close(); CloseMine(); if (say) NotificationText.Push(Ui.L("箱子打不开", "Can't open this")); }

        // ================= 原版的计时和给界面的接口 =================
        /// <summary>搜索由占用表计时，原版那套跳过。</summary>
        /// <returns>假表示已经处理。</returns>
        public static bool OnSearch(InteractableLootbox b)
        { if (!On || BoxState(b) != InteractableLootbox.LootBoxStates.looting || b.Inventory == null || !RefOf(b, out _)) return true; var t = Board(b.Inventory); if (!Looking(b.Inventory) || t != null && t.Count > 0 && t.AllDone || b.Inventory.IsEmpty()) b.StopInteract(); return false; }
        /// <summary>原版一停手就算整箱搜过，这里要真的全部搜完才算。</summary>
        public static bool Searched(InteractableLootbox b, bool before) => !On || !RefOf(b, out _) ? true : before || b.Inventory.All(i => i == null || !i.NeedInspection);
        private static SearchBoard Board(Inventory v) { if (v == null) return null; if (Net.IsHost) { foreach (var s in shared.Values) if (s.Inv == v) return s.Board; return null; } var m = Mine; return m != null && m.Granted && m.Inv == v ? m.Board : null; }
        private static bool Spot(Item i, out SearchBoard.Entry e)
        { e = default; var t = On && i != null ? Board(i.InInventory) : null; if (t == null) return false; int id = -1; if (Net.IsHost) { foreach (var s in shared.Values) if (s.Ids.TryGetValue(i, out int n)) { id = n; break; } } else { var h = Mine.Base.FirstOrDefault(x => x.Thing == i); if (h != null) id = h.Uid; } return id >= 0 && t.TryGet(id, out e); }
        public static int Who(Item i) => Spot(i, out var e) && !e.Done ? e.Who : -1;
        public static float Part(Item i) => Spot(i, out var e) ? Board(i.InInventory).Progress(e.Id, Net.Time) : 0;
        public static void Pick(Item i)
        {
            if (!Spot(i, out var e) || e.Done) return; if (e.Who >= 0 && e.Who != Net.Me.Index) { NotificationText.Push((Net.Get(e.Who)?.Name ?? "?") + Ui.L(" 正在搜这件", " is searching this one")); return; }
            if (Net.IsHost) { foreach (var s in shared.Values) if (s.Inv == i.InInventory) s.Board.Claim(0, e.Id, Net.Time); } else { Put(Net.Begin(Msg.BoxClaim), Mine.Ref).Var((uint)e.Id); Net.ToHost(true); }
        }
        /// <summary>「战术界面」的搜索页会问谁在搜哪件。没装它时，原版也会显示正在搜索的样子，只是分不出是谁。</summary>
        public static void BindMarks(bool on)
        {
            if (bound == on) return; bound = on; try
            {
                var t = AccessTools.TypeByName("TacticalLootUI.SearchMarks"); if (t == null) return; if (!on) { t.GetMethod("Clear").Invoke(null, null); return; } void Set(string n, Delegate d) => t.GetField(n).SetValue(null, d);
                Set("Who", new Func<Item, int>(Who)); Set("Progress", new Func<Item, float>(Part)); Set("Paint", new Func<int, Color>(i => Ui.PlayerColor[Mathf.Clamp(i, 0, 3)])); Set("Tag", new Func<int, string>(i => "P" + (i + 1))); Set("Pick", new Action<Item>(Pick));
            }
            catch (Exception e) { Debug.LogWarning("[NetCoop] 接不上战术界面的搜索页: " + e.Message); }
        }
        private static bool bound;
        private static void ClearBoxes()
        { BindMarks(false); Block(false); foreach (var s in sessions) { if (s.Inv != null) s.Inv.Loading = false; Undo(s, true); } sessions.Clear(); bool was = Applying; Applying = true; foreach (var w in waiting) if (w.i != null) Back(w.i); waiting.Clear(); Applying = was; foreach (var s in shared.Values) foreach (var i in s.Items.Values) if (i != null && i.Inspecting) i.Inspecting = false; shared.Clear(); hostBox = null; }
    }

    [HarmonyPatch(typeof(InteractableLootbox), "OnUpdate")] internal static class BoxSearch { private static bool Prefix(InteractableLootbox __instance) => World.OnSearch(__instance); }
    [HarmonyPatch(typeof(InteractableLootbox), "OnInteractStart")] internal static class BoxOpenWatch { private static void Postfix(InteractableLootbox __instance, CharacterMainControl interactCharacter) => World.OnOpen(__instance, interactCharacter); }
    [HarmonyPatch(typeof(InteractableLootbox), "OnInteractStop")] internal static class BoxStop
    { private static void Prefix(InteractableLootbox __instance, out bool __state) => __state = __instance.Inventory != null && __instance.Inventory.hasBeenInspectedInLootBox; private static void Postfix(InteractableLootbox __instance, bool __state) { if (__instance.Inventory != null) __instance.Inventory.hasBeenInspectedInLootBox = World.Searched(__instance, __state); } }
}
