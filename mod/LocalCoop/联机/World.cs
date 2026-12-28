using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.Quests;
using Duckov.Scenes;
using Duckov.UI;
using HarmonyLib;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>局内世界的同步：进出、门和开关、撤离。敌人、战斗、物品、倒地在同名的其他文件里。</summary>
    internal static partial class World
    {
        public static void Reset() { ClearFoes(); ClearCombat(); ClearLoot(true); ClearDown(); ClearZone(); doors = null; locks2 = null; privateKeys = null; SpawnTriggers.Clear(); op = 0; Acked = 0; lastPick = 0; evacuating = goingHome = false; }
        /// <summary>要离开这个场景了。sub 表示只是换子场景，主场景还在。</summary>
        public static void Leaving(bool home, bool sub = false)
        {
            if (Net.IsClient && home) Journal.Settle(); ClearZone(); doors = null; locks2 = null; privateKeys = null; if (sub) { rounds.Clear(); props = null; broken.Clear(); if (Net.IsHost) { foreach (var f in foes.Values) f.Known.Clear(); fixedBoxes = null; ClearBoxes(); } else { ClearFoes(); ClearLoot(true); } return; }
            ClearFoes(); ClearCombat(); ClearLoot(true); ClearDown(); SpawnTriggers.Clear(); evacuating = false;
        }

        // ---- 到场 ----
        /// <summary>现在这张图是房主的局：本机不刷怪、不生成物资。联机断开后，直到离开这张图都算。</summary>
        public static bool Borrowed { get { if (Net.IsClient && Travel.InTrip) { borrowed = LevelManager.Instance; return true; } return (object)borrowed != null && borrowed != null && borrowed == LevelManager.Instance; } }
        private static LevelManager borrowed;
        private static bool allHere, shield; private static double shieldUntil;
        public static void Arrived()
        {
            Journal.OnReady(); privateKeys = null; doors = null; locks2 = null; if (Travel.Trip == 0) return; if (Net.IsClient) Journal.Begin(Travel.RaidId); allHere = false; goingHome = false; var h = LocalCoop.Scope.RealMain.Health; if (!h.Invincible) { h.SetInvincible(true); shield = true; shieldUntil = Net.Time + 60; }
            if (Net.IsHost) foreach (var m in Net.Others) if (m.Loaded) GuestLoaded(m);
        }
        public static void GuestLoaded(Mate m)
        {
            if (!Net.IsHost || !m.Loaded || Travel.Trip == 0 || !LevelManager.AfterInit) return; foreach (var f in foes.Values) f.Known.Remove(m.Index); foreach (var s in shared.Values) if (s.Remote.Contains(m)) Leave(s, m); if (m.Place != Net.Here() && m.Place != Net.Me.Place) return; SendProps(m); SendLoot(m); Net.Log(m.Name + " 到场，地上 " + ground.Count + " 件，箱子 " + made.Count + " 个，敌人 " + foes.Count + " 只");
        }
        public static void OnMateBody(Mate m) { }

        public static void Tick()
        {
            if (Net.IsClient) Journal.Tick(); if (!Net.Active || Travel.Trip == 0 || !LevelManager.AfterInit || LocalCoop.Scope.RealMain == null) return;
            if (Net.IsHost && !allHere && Net.Me.Loaded && Net.Others.All(m => m.Away || m.Loaded)) { allHere = true; Net.Begin(Msg.AllReady); Net.ToAll(true); Release(); } if (shield && Net.Time > shieldUntil) Release();
            TickDown(); BindMarks(true); if (Net.IsHost) { HostFoes(); HostBoxes(); HostGround(); } else { ClientFoes(); ClientBox(); ClientGround(); ClientFlags(); } TickTouch(); FlushRounds();
        }
        /// <summary>全员到齐，撤掉载入期间的保护。</summary>
        public static void Release() { if (!shield) return; shield = false; if (!MeDown && LocalCoop.Scope.RealMain != null) LocalCoop.Scope.RealMain.Health.SetInvincible(false); Net.Log("全员到齐"); }

        // ---- 门、开关、已用过的钥匙 ----
        private static Dictionary<int, Door> doors; private static Dictionary<int, InteractableBase> locks2; private static HashSet<int> privateKeys; private static readonly MethodInfo doorKey = AccessTools.Method(typeof(Door), "GetKey"); private static readonly AccessTools.FieldRef<InteractableBase, int> lockKey = AccessTools.FieldRefAccess<InteractableBase, int>("requireItemDataKeyCached"); private static readonly AccessTools.FieldRef<InteractableBase, bool> lockUsed = AccessTools.FieldRefAccess<InteractableBase, bool>("requireItemUsed");
        private static readonly Dictionary<int, object> agreed = new Dictionary<int, object>(); private static double nextFlag;
        /// <summary>自己任务用的键，不参与同步。</summary>
        public static HashSet<int> PrivateKeys()
        {
            if (privateKeys != null) return privateKeys; privateKeys = new HashSet<int>(); foreach (var t in new[] { typeof(SpawnItemForTask), typeof(SpawnPrefabForTask) }) { var p = AccessTools.Property(t, "SpawnKey"); foreach (var o in UnityEngine.Object.FindObjectsOfType(t, true)) try { privateKeys.Add((int)p.GetValue(o)); } catch (TargetInvocationException) { } } return privateKeys;
        }
        public static void SetFlag(KeyValuePair<int, object> f)
        {
            var core = MultiSceneCore.Instance; if (core == null) return; agreed[f.Key] = f.Value; bool same = core.inLevelData.TryGetValue(f.Key, out var old) && old.Equals(f.Value); if (same) return; core.inLevelData[f.Key] = f.Value; if (!(f.Value is bool v) || !LevelManager.LevelInited) return;
            if (doors == null) { doors = new Dictionary<int, Door>(); foreach (var d in UnityEngine.Object.FindObjectsOfType<Door>(true)) doors[(int)doorKey.Invoke(d, null)] = d; locks2 = new Dictionary<int, InteractableBase>(); foreach (var i in UnityEngine.Object.FindObjectsOfType<InteractableBase>(true)) if (i.requireItem) locks2[lockKey(i)] = i; }
            if (doors.TryGetValue(f.Key, out var door) && door != null) { if (door.IsOpen == v) door.ForceSetClosed(v, true); } else if (v && locks2.TryGetValue(f.Key, out var x) && x != null && x.requireItem) { x.requireItem = false; lockUsed(x) = true; x.OnRequiredItemUsedEvent?.Invoke(); }
        }
        public static void Agree(IEnumerable<KeyValuePair<int, object>> all) { agreed.Clear(); foreach (var p in all) agreed[p.Key] = p.Value; }
        /// <summary>客机自己开了门、用了钥匙：把变化报给房主。</summary>
        private static void ClientFlags()
        {
            if (Net.Time < nextFlag || MultiSceneCore.Instance == null || MultiSceneCore.Instance.IsLoading) return; nextFlag = Net.Time + 0.1; List<KeyValuePair<int, object>> diff = null; foreach (var p in MultiSceneCore.Instance.inLevelData) if (p.Value is bool && !(agreed.TryGetValue(p.Key, out var o) && o.Equals(p.Value)) && !PrivateKeys().Contains(p.Key)) (diff = diff ?? new List<KeyValuePair<int, object>>()).Add(p);
            if (diff == null) return; foreach (var p in diff) { agreed[p.Key] = p.Value; Net.Begin(Msg.FlagAsk).I32(p.Key).Bool((bool)p.Value); Net.ToHost(true); }
        }
        private static void ReadFlagAsk(Mate m, Reader r) { int k = r.I32(); bool v = r.Bool(); r.End(); if (!On || !m.Talk.Take(Net.Time) || MultiSceneCore.Instance.inLevelData.Count > 20000) return; SetFlag(new KeyValuePair<int, object>(k, v)); }

        // ---- 撤离：还站着的人都要在圈里。每台机器各自显示倒数，成功只由房主决定 ----
        public static CountDownArea ZoneNow; public static readonly HashSet<int> ZoneIn = new HashSet<int>(); public static bool ZoneRunning; private static readonly MethodInfo begin = AccessTools.Method(typeof(CountDownArea), "BeginCountDown"), abort = AccessTools.Method(typeof(CountDownArea), "AbortCountDown"); private static readonly AccessTools.FieldRef<CountDownArea, bool> going = AccessTools.FieldRefAccess<CountDownArea, bool>("countingDown");
        public static void CheckZone(CountDownArea a, HashSet<CharacterMainControl> inside)
        {
            var zone = a.GetComponent<Collider>(); if (zone == null) return; int alive = 0, ready = 0; inside.Clear(); var who = new List<int>();
            foreach (var m in Net.Mates) { if (!Here(m) || IsDown(m)) continue; alive++; var c = m.Duck; if (c == null) continue; var at = c.transform.position + Vector3.up * 0.4f; if ((zone.ClosestPoint(at) - at).sqrMagnitude > 0.01f) continue; ready++; who.Add(m.Index); inside.Add(c); }
            bool all = alive > 0 && ready == alive; if (all && !going(a)) begin.Invoke(a, null); else if (!all && going(a)) abort.Invoke(a, null); if (ready > 0) { ZoneNow = a; ZoneIn.Clear(); ZoneIn.UnionWith(who); ZoneRunning = going(a); } else if (ZoneNow == a) ClearZone();
        }
        private static void ClearZone() { ZoneNow = null; ZoneIn.Clear(); ZoneRunning = false; }

        private static bool evacuating, goingHome;
        /// <summary>房主撤离成功：让客机各自按原版流程结算。</summary>
        private static void HostEvac(EvacuationInfo e) { if (!Net.Active || !Net.IsHost || Travel.Trip == 0 || evacuating) return; evacuating = true; Pickup(); Net.Begin(Msg.Evac).Str(e.subsceneID ?? "").Pos(e.position.x, e.position.y, e.position.z); Net.ToAll(true); Net.Log("撤离成功"); }
        /// <summary>倒地的人被一起带走，东西保留。</summary>
        private static void Pickup() { if (MeDown) GetUp(0.3f); }
        private static void ReadEvac(Reader r) { var sub = r.Str(200); r.Pos(out var x, out var y, out var z); r.End(); if (!Travel.InTrip || evacuating || Losing || !LevelManager.AfterInit) return; evacuating = true; CloseMine(); Pickup(); GoEvac(new EvacuationInfo(sub, new Vector3(x, y, z))).Forget(); }
        private static async UniTaskVoid GoEvac(EvacuationInfo e)
        {
            Net.Log("跟随撤离"); Journal.Settle(); try { LevelManager.Instance.NotifyEvacuated(e); await ClosureView.ShowAndReturnTask(1f); } catch (Exception x) { Debug.LogException(x); } if (LevelManager.Instance == null || LevelManager.Instance.IsBaseLevel || SceneLoader.IsSceneLoading) return;
            goingHome = true; Journal.Settle(); SceneLoader.Instance.LoadScene(SceneInfoCollection.BaseSceneID, Duckov.Utilities.GameplayDataSettings.SceneManagement.EvacuateScreenScene).Forget();
        }
        public static bool Evacuating => evacuating;

        /// <summary>不跟房主、自己回基地的几种情况：全灭、撤离结算后、和房主断开后。</summary>
        public static bool LetMeGo(bool home) => home && (Losing || goingHome);
        /// <summary>和房主断开后回自己的基地，身上的东西照原版「中途退出」保留。</summary>
        public static void GoHome() { if (LevelManager.Instance == null || LevelManager.Instance.IsBaseLevel || SceneLoader.IsSceneLoading) return; goingHome = true; if (LocalCoop.Scope.RealMain != null) LocalCoop.Scope.RealMain.Health.SetInvincible(true); SceneLoader.Instance.LoadBaseScene().Forget(); }

        // ---- 分发 ----
        public static bool FromGuest(Mate m, Msg k, Reader r)
        {
            switch (k)
            {
                case Msg.HitAsk: ReadHitAsk(m, r); return true; case Msg.Shot: if (m.Hits.Take(Net.Time)) ReadShots(m, r); return true; case Msg.Act: ReadAct(m, r); return true; case Msg.Throw: ReadThrow(m, r); return true; case Msg.Blast: ReadBlast(m, r); return true; case Msg.PropHit: ReadPropHit(m, r); return true;
                case Msg.BoxOpen: ReadBoxOpen(m, r); return true; case Msg.BoxOps: ReadBoxOps(m, r); return true; case Msg.BoxClaim: ReadBoxClaim(m, r); return true; case Msg.BoxClose: ReadBoxClose(m, r); return true; case Msg.DropAsk: ReadDropAsk(m, r); return true; case Msg.PickAsk: ReadPickAsk(m, r); return true; case Msg.Help: ReadHelp(m, r); return true; case Msg.FlagAsk: ReadFlagAsk(m, r); return true;
            }
            return false;
        }
        public static bool FromHost(Msg k, Reader r)
        {
            switch (k)
            {
                case Msg.FoeAdd: ReadFoeAdd(r); return true; case Msg.FoeGone: ReadFoeGone(r); return true; case Msg.FoeMove: ReadFoeMove(r); return true; case Msg.FoeGear: ReadFoeGear(r); return true; case Msg.Hurt: ReadResult(r, false); return true; case Msg.Dead: ReadResult(r, true); return true; case Msg.HitYou: ReadHitYou(r); return true; case Msg.BuffYou: ReadBuffYou(r); return true;
                case Msg.Shot: ReadShots(null, r); return true; case Msg.Act: ReadAct(null, r); return true; case Msg.Throw: ReadThrow(null, r); return true; case Msg.Blast: ReadBlast(null, r); return true; case Msg.PropDead: ReadPropDead(r); return true;
                case Msg.BoxData: ReadBoxData(r); return true; case Msg.BoxMarks: ReadBoxMarks(r); return true; case Msg.BoxOk: ReadBoxOk(r); return true; case Msg.BoxNo: ReadBoxNo(r); return true; case Msg.BoxDeny: ReadBoxDeny(r); return true; case Msg.BoxUsed: ReadBoxUsed(r); return true; case Msg.BoxAdd: ReadBoxAdd(r); return true; case Msg.DropAdd: ReadDropAdd(r); return true; case Msg.DropGone: ReadDropGone(r); return true; case Msg.PickOk: ReadPick(r, true); return true; case Msg.PickNo: ReadPick(r, false); return true; case Msg.OpAck: ReadAck(r); return true;
                case Msg.Raise: ReadRaise(r); return true; case Msg.Down: { int who = r.U8(), by = r.U8(); float p = r.Part(); r.End(); Progress[who] = (by, p, Net.Time); return true; } case Msg.Lost: r.End(); if (On) Lose(); return true; case Msg.Evac: ReadEvac(r); return true;
            }
            return false;
        }
        public static void SetOp(uint last) { op = last; Acked = last; lastPick = last; }
        public static void HookEvac() => LevelManager.OnEvacuated += HostEvac; public static void UnhookEvac() => LevelManager.OnEvacuated -= HostEvac;
    }

    [HarmonyPatch(typeof(CountDownArea), "OnCountdownSucceed")] internal static class ZoneDone { private static bool Prefix() => !(Net.IsClient && Travel.InTrip); }
    /// <summary>联机时暂停菜单和子弹时间不停下世界。</summary>
    [HarmonyPatch(typeof(TimeScaleManager), "Update")] internal static class NeverStop { private static void Postfix() { if (!Net.Active || Net.Others.All(m => m.Away)) return; Time.timeScale = 1; Time.fixedDeltaTime = 0.02f; } }
}
