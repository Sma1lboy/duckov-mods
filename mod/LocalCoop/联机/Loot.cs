using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Quests;
using Duckov.Scenes;
using Duckov.UI;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>
    /// 物品。箱子内容和地上的东西归房主，同翻一个箱子的规则在 Boxes.cs；
    /// 捡东西要房主批准，丢东西由房主生成。自己的旧尸体和自己任务的专属物品只在本机，别人看不见。
    /// </summary>
    internal static partial class World
    {
        // ---- 箱子编号：场景里的用原版按坐标算的键，运行时生成的由房主发号（负数区） ----
        private static readonly Func<InteractableLootbox, int> boxKey = AccessTools.MethodDelegate<Func<InteractableLootbox, int>>(AccessTools.Method(typeof(InteractableLootbox), "GetKey")); private static readonly AccessTools.FieldRef<InteractableLootbox, InteractableLootbox.LootBoxStates> BoxState = AccessTools.FieldRefAccess<InteractableLootbox, InteractableLootbox.LootBoxStates>("lootState");
        private struct BoxRef : IEquatable<BoxRef> { public bool Made; public int Key; public bool Equals(BoxRef o) => Made == o.Made && Key == o.Key; public override int GetHashCode() => Key * 2 + (Made ? 1 : 0); public override bool Equals(object o) => o is BoxRef b && Equals(b); public override string ToString() => (Made ? "生成#" : "场景#") + Key; }
        private static readonly Dictionary<int, InteractableLootbox> made = new Dictionary<int, InteractableLootbox>(); private static readonly HashSet<InteractableLootbox> own = new HashSet<InteractableLootbox>(); private static readonly Dictionary<int, (int kind, string preset)> madeKind = new Dictionary<int, (int, string)>(); private static int lastMade; private static Dictionary<int, InteractableLootbox> fixedBoxes;
        private static readonly HashSet<BoxRef> used = new HashSet<BoxRef>();

        private static bool RefOf(InteractableLootbox b, out BoxRef k)
        { k = default; if (b == null || own.Contains(b)) return false; foreach (var p in made) if (p.Value == b) { k = new BoxRef { Made = true, Key = p.Key }; return true; } if (b.gameObject.scene.name == null) return false; k = new BoxRef { Key = boxKey(b) }; return true; }
        private static InteractableLootbox BoxOf(BoxRef k)
        {
            if (k.Made) return made.TryGetValue(k.Key, out var m) ? m : null; for (int i = 0; i < 2; i++) { if (fixedBoxes == null || i == 1) { fixedBoxes = new Dictionary<int, InteractableLootbox>(); foreach (var b in UnityEngine.Object.FindObjectsOfType<InteractableLootbox>(true)) if (!own.Contains(b) && !made.ContainsValue(b)) fixedBoxes[boxKey(b)] = b; } if (fixedBoxes.TryGetValue(k.Key, out var x) && x != null) return x; } return null;
        }
        private static Writer Put(Writer w, BoxRef k) => w.Bool(k.Made).I32(k.Key); private static BoxRef ReadRef(Reader r) => new BoxRef { Made = r.Bool(), Key = r.I32() };

        private static void ReadBoxUsed(Reader r) { var k = ReadRef(r); bool empty = r.Bool(); r.End(); var b = BoxOf(k); if (b == null) return; var inv = b.Inventory; if (inv != null) inv.hasBeenInspectedInLootBox = true; if (empty && b.hideIfEmpty) b.hideIfEmpty.gameObject.SetActive(false); }

        private static void TellUsed(BoxRef k, bool empty, Mate only) { Put(Net.Begin(Msg.BoxUsed), k).Bool(empty); if (only != null) Net.Send(only, true); else Net.ToAll(true); }

        /// <summary>有箱子在局内生成：敌人的尸体等。墓碑只属于自己。</summary>
        public static void OnBoxMade(InteractableLootbox b, InteractableLootbox prefab)
        {
            if (!Net.Active || Travel.Trip == 0 || b == null || Applying) return; if (!Net.IsHost || prefab != null && prefab == GameplayDataSettings.Prefabs.LootBoxPrefab_Tomb) { own.Add(b); return; }
            int id = ++lastMade; made[id] = b; var name = ""; int kind = 0; if (prefab != null && prefab != InteractableLootbox.Prefab) { kind = 1; name = Trim(prefab.name); } madeKind[id] = (kind, name); SendMade(id, null);
        }
        private static void SendMade(int id, Mate only) { if (!made.TryGetValue(id, out var b) || b == null) return; var p = b.transform.position; var k = madeKind[id]; Net.Begin(Msg.BoxAdd).I32(id).U8(k.kind).Str(k.preset).Pos(p.x, p.y, p.z).Yaw(b.transform.eulerAngles.y).Bool(used.Contains(new BoxRef { Made = true, Key = id })); if (only != null) Net.Send(only, true); else Net.ToAll(true); }
        private static Dictionary<string, InteractableLootbox> boxPrefabs;
        private static void ReadBoxAdd(Reader r)
        {
            int id = r.I32(), kind = r.U8(); var name = r.Str(200); r.Pos(out var x, out var y, out var z); float yaw = r.Yaw(); bool seen = r.Bool(); r.End(); if (made.ContainsKey(id) || MultiSceneCore.Instance == null) return; if (made.Count > 2000) throw new BadPacket("箱子太多"); InteractableLootbox p = InteractableLootbox.Prefab;
            if (kind == 1) { if (boxPrefabs == null) { boxPrefabs = new Dictionary<string, InteractableLootbox>(); foreach (var q in Resources.FindObjectsOfTypeAll<InteractableLootbox>()) if (q.gameObject.scene.name == null) boxPrefabs[Trim(q.name)] = q; } if (boxPrefabs.TryGetValue(name, out var q2) && q2 != null) p = q2; }
            var b = UnityEngine.Object.Instantiate(p, new Vector3(x, y, z), Quaternion.Euler(0, yaw, 0)); makeLocal.Invoke(b, null); MultiSceneCore.MoveToActiveWithScene(b.gameObject, UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex); b.Inventory.hasBeenInspectedInLootBox = seen; made[id] = b;
        }
        private static readonly System.Reflection.MethodInfo makeLocal = AccessTools.Method(typeof(InteractableLootbox), "CreateLocalInventory");

        // ---- 地上的东西 ----
        private sealed class Ground { public uint Id; public InteractablePickup Pick; public Item Thing; public Vector3 At; public bool Settled; public double Born; }
        private static readonly Dictionary<uint, Ground> ground = new Dictionary<uint, Ground>(); private static readonly Dictionary<InteractablePickup, uint> groundIds = new Dictionary<InteractablePickup, uint>(); private static uint lastGround; private static double nextGround; private static readonly HashSet<uint> pending = new HashSet<uint>();
        public static int GroundCount => ground.Count; public static IEnumerable<InteractablePickup> GroundItems => ground.Values.Select(g => g.Pick);

        /// <summary>房主这边有东西落地。</summary>
        public static void OnDropped(DuckovItemAgent a)
        {
            if (!Net.Active || Travel.Trip == 0 || a == null || Applying) return; var p = a.GetComponent<InteractablePickup>(); if (p == null || groundIds.ContainsKey(p) || !Net.IsHost) return; if (a.Item.FromInfoKey == "Quest") return;
            var g = new Ground { Id = ++lastGround, Pick = p, Thing = a.Item, At = p.transform.position, Born = Net.Time }; ground[g.Id] = g; groundIds[p] = g.Id; if (Net.Others.Any(m => m.Loaded)) SendGround(g, null);
        }
        private static void SendGround(Ground g, Mate only) { if (g.Pick == null || g.Thing == null) return; var p = g.Pick.transform.position; Net.Begin(Msg.DropAdd).U32(g.Id).Pos(p.x, p.y, p.z).Yaw8(g.Pick.transform.eulerAngles.y); ItemWire.Write(Net.W, Gear.Take(g.Thing)); if (only != null) Net.Send(only, true); else foreach (var m in Net.Others) if (!m.Away && m.Loaded) Net.Send(m, true); }
        /// <returns>假表示交给房主去丢。</returns>
        public static bool OnDrop(Item i, Vector3 at, bool rigid, Vector3 dir, float angle)
        {
            if (!On || Net.IsHost || Applying || i == null || i.FromInfoKey == "Quest" && i.GetRoot() == i && i.InInventory == null) return true; if (!Net.Active) return true; if (!sure && sessions.Count > 0) { /* 可能刚从箱子里拿出来，先等房主确认拿到了再丢 */ i.Detach(); i.AgentUtilities.ReleaseActiveAgent(); waiting.Add((i, at, rigid, dir, angle)); return false; } i.Detach(); var n = Gear.Take(i); i.AgentUtilities.ReleaseActiveAgent(); i.DestroyTree(); Journal.BeforeGive(); Net.Begin(Msg.DropAsk).U32(++op).Pos(at.x, at.y, at.z).Yaw(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg).U8(Mathf.Clamp((int)(angle / 2), 0, 180)).Bool(rigid); ItemWire.Write(Net.W, n); Net.ToHost(true); return false;
        }
        private static void ReadDropAsk(Mate m, Reader r)
        {
            uint n = r.U32(); r.Pos(out var x, out var y, out var z); float yaw = r.Yaw(), angle = r.U8() * 2; bool rigid = r.Bool(); var node = ItemWire.Read(r, Gear.Known); r.End(); if (!m.Ops.Begin(n, out var old)) { if (old != null) Net.Link.Send(m.Peer, old, old.Length, true); return; }
            var at = new Vector3(x, y, z); var body = m.Body?.Duck; var safe = body != null ? body.transform.position : new Vector3(m.At.X, m.At.Y, m.At.Z); if (!m.Drops.Take(Net.Time)) throw new BadPacket("丢东西太快"); if ((at - safe).magnitude > 6) at = safe; if (Travel.Trip == 0 || !LevelManager.LevelInited) return; Gear.Make(node).Drop(at + Vector3.up * 0.2f, rigid, Quaternion.Euler(0, yaw, 0) * Vector3.forward, angle); Net.Begin(Msg.OpAck).U32(n); m.Ops.Finish(n, Net.W.ToArray()); Net.Send(m, true);
        }
        private static void ReadDropAdd(Reader r)
        {
            uint id = r.U32(); r.Pos(out var x, out var y, out var z); float yaw = r.Yaw8(); var node = ItemWire.Read(r, Gear.Known); r.End(); var at = new Vector3(x, y, z); if (ground.TryGetValue(id, out var g)) { g.At = at; return; } if (ground.Count > 5000) throw new BadPacket("地上东西太多"); if (MultiSceneCore.Instance == null) return;
            var i = Gear.Make(node); bool was = Applying; Applying = true; DuckovItemAgent a; try { a = i.Drop(at, false, Vector3.forward, 0); } finally { Applying = was; } if (a == null) return; a.transform.rotation = Quaternion.Euler(0, yaw, 0); var p = a.GetComponent<InteractablePickup>(); ground[id] = new Ground { Id = id, Pick = p, Thing = i, At = at, Born = Net.Time }; groundIds[p] = id;
        }
        private static void ReadDropGone(Reader r) { uint id = r.U32(); r.End(); if (!ground.TryGetValue(id, out var g) || pending.Contains(id)) return; ForgetGround(g); if (g.Thing != null) g.Thing.DestroyTree(); }
        private static void ForgetGround(Ground g) { ground.Remove(g.Id); if ((object)g.Pick != null) groundIds.Remove(g.Pick); pending.Remove(g.Id); }
        /// <returns>假表示先问房主。</returns>
        public static bool OnPick(InteractablePickup p, CharacterMainControl who)
        { if (!On || Net.IsHost || who != LocalCoop.Scope.RealMain || !groundIds.TryGetValue(p, out var id)) return true; p.StopInteract(); if (pending.Add(id)) { Net.Begin(Msg.PickAsk).U32(++op).U32(id); Net.ToHost(true); } return false; }
        private static void ReadPickAsk(Mate m, Reader r)
        {
            uint n = r.U32(), id = r.U32(); r.End(); if (!m.Ops.Begin(n, out var old)) { if (old != null) Net.Link.Send(m.Peer, old, old.Length, true); return; } var body = m.Body?.Duck; bool ok = On && ground.TryGetValue(id, out var g) && Alive(g) && body != null && !IsDown(m) && (g.Pick.transform.position - body.transform.position).magnitude < 5f;
            Net.Begin(ok ? Msg.PickOk : Msg.PickNo).U32(n).U32(id); if (ok) { var x = ground[id]; ItemWire.Write(Net.W, Gear.Take(x.Thing)); m.Ops.Finish(n, Net.W.ToArray()); Net.Send(m, true); ForgetGround(x); x.Thing.DestroyTree(); Net.Begin(Msg.DropGone).U32(id); Net.ToAll(true, null, m); } else { m.Ops.Finish(n, Net.W.ToArray()); Net.Send(m, true); }
        }
        private static bool Alive(Ground g) => g.Pick != null && g.Thing != null && g.Pick.ItemAgent != null && g.Pick.ItemAgent.Item == g.Thing && g.Thing.ActiveAgent == g.Pick.ItemAgent;
        private static void ReadPick(Reader r, bool ok)
        {
            uint n = r.U32(), id = r.U32(); var node = ok ? ItemWire.Read(r, Gear.Known) : null; r.End(); pending.Remove(id); ground.TryGetValue(id, out var g); if (!ok) { NotificationText.Push(Ui.L("已经被拿走了", "Already taken")); if (g != null) { ForgetGround(g); if (g.Thing != null) g.Thing.DestroyTree(); } return; } if (n <= lastPick) return; lastPick = n;
            var me = LocalCoop.Scope.RealMain; var i = Gear.Make(node); i.Inspected = true; var pick = g?.Pick; if (g != null) { ForgetGround(g); if (pick != null) { groundIds.Remove(pick); pick.gameObject.SetActive(false); } } // 装不下时原版会自己丢回地上，这里不能再丢一次
            if (me != null && me.PickupItem(i)) { if (pick != null) picked?.Invoke(pick, me); } if (g?.Thing != null) g.Thing.DestroyTree(); Journal.AfterTake();
        }
        private static uint lastPick; private static Action<InteractablePickup, CharacterMainControl> picked => (Action<InteractablePickup, CharacterMainControl>)AccessTools.Field(typeof(InteractablePickup), "OnPickupSuccess").GetValue(null);

        private static void HostGround()
        {
            if (Net.Time < nextGround) return; nextGround = Net.Time + 0.1; List<Ground> gone = null; foreach (var g in ground.Values) { if (!Alive(g)) { (gone = gone ?? new List<Ground>()).Add(g); continue; } if (!g.Settled && Net.Time - g.Born > 1.2) { g.Settled = Net.Time - g.Born > 3.5; if ((g.Pick.transform.position - g.At).sqrMagnitude > 0.01f) { g.At = g.Pick.transform.position; SendGround(g, null); } } }
            if (gone != null) foreach (var g in gone) { ForgetGround(g); Net.Begin(Msg.DropGone).U32(g.Id); Net.ToAll(true); }
        }
        private static void ClientGround() { foreach (var g in ground.Values) if (g.Pick != null && (g.Pick.transform.position - g.At).sqrMagnitude > 0.0004f) g.Pick.transform.position = Vector3.MoveTowards(g.Pick.transform.position, g.At, Time.deltaTime * 6); }

        private static void SendLoot(Mate m) { foreach (var id in made.Keys.ToList()) SendMade(id, m); foreach (var g in ground.Values) if (Alive(g) && g.Pick.gameObject.activeInHierarchy) SendGround(g, m); foreach (var k in used) if (!k.Made) { var b = BoxOf(k); if (b != null && b.Inventory != null) TellUsed(k, b.Inventory.IsEmpty(), m); } }
        private static void ClearLoot(bool all)
        { ClearBoxes(); fixedBoxes = null; own.RemoveWhere(b => b == null); if (!all && Net.IsHost) return; made.Clear(); madeKind.Clear(); used.Clear(); ground.Clear(); groundIds.Clear(); pending.Clear(); boxPrefabs = null; }
        private static void ReadAck(Reader r) { uint n = r.U32(); r.End(); Journal.AfterTake(); if (n > Acked) Acked = n; } public static uint Acked; public static uint Sent => op;
    }

    [HarmonyPatch(typeof(LootBoxLoader), "Setup")] internal static class NoLocalLoot { private static bool Prefix(ref UniTask __result) { if (!World.Borrowed) return true; __result = UniTask.CompletedTask; return false; } }
    [HarmonyPatch(typeof(InteractableLootbox), "CreateFromItem")] internal static class BoxMadeWatch { private static void Postfix(InteractableLootbox __result, InteractableLootbox prefab) => World.OnBoxMade(__result, prefab); }
    [HarmonyPatch(typeof(InteractablePickup), "OnInteractStart")] internal static class PickWatch { private static bool Prefix(InteractablePickup __instance, CharacterMainControl character) => World.OnPick(__instance, character); }
}
