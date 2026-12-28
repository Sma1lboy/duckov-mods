using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Scenes;
using Duckov.UI;
using Duckov.UI.MainMenu;
using Duckov.Utilities;
using Duckov.Weathers;
using Eflatun.SceneReference;
using HarmonyLib;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>一起切图：出击前全员确认，客机等房主的关卡数据，落在同一个出生点。</summary>
    internal static class Travel
    {
        /// <summary>房主发来的关卡数据，客机载入子场景前写进游戏。</summary>
        private sealed class Level { public uint Trip; public string Sub, Spot; public Vector3 Start; public long Day; public double Seconds; public int Seed; public List<KeyValuePair<int, object>> Flags = new List<KeyValuePair<int, object>>(); }

        /// <summary>等全员确认时，要去的地方。空表示没有在等。</summary>
        public static string Asking; public static bool Voted; public static uint Trip; /// <summary>这一局的编号，从基地出发时由房主抽取，换图不变，两边都在载图之前定好。别的模组可能用反射读 Net.Active 和它，不要改名、改类型、改时机。</summary>
        public static ulong RaidId; private static bool granted, gated, cancelled; private static Level level; private static readonly HashSet<int> votes = new HashSet<int>(); private static MultiSceneLocation lastSpot; private static bool hasSpot;
        private static readonly Dictionary<int, object> sent = new Dictionary<int, object>(); private static double nextFlags, nextClock; private static Vector3 start; private static bool enteringBase; /// <summary>房主已经发令，正在进各自的基地。</summary>
        public static bool Entering => enteringBase;
        /// <summary>客机正在进或已经在房主的局里。</summary>
        public static bool InTrip => Net.Active && Trip != 0;

        public static void Reset() { Asking = null; Voted = false; Trip = 0; granted = gated = cancelled = false; level = null; votes.Clear(); sent.Clear(); hasSpot = false; OwnTime.On = false; World.Reset(); }

        // ---- 从主菜单进基地 ----
        /// <summary>房间里全员准备好后，由房主调用。</summary>
        public static void StartGame() { if (!Net.IsHost || Net.Stage != Stage.Room) return; Net.Stage = Stage.Base; Net.Begin(Msg.Stage).U8((int)Stage.Base); Net.ToAll(true); EnterBase(); Net.Touch(); }
        public static void EnterBase()
        {
            if (LevelManager.Instance != null || SceneLoader.IsSceneLoading) return; var b = UnityEngine.Object.FindObjectOfType<ContinueButton>(true); if (b == null) { Net.Log("找不到继续按钮"); return; }
            enteringBase = true; AccessTools.Method(typeof(ContinueButton), "OnButtonClicked").Invoke(b, null);
        }

        // ---- 出击前确认 ----
        /// <summary>等所有在线的人确认。房主可以取消。</summary>
        public static async UniTask<bool> Everyone(string sceneId)
        {
            if (!Net.Active || !Net.IsHost || !Net.Others.Any(m => !m.Away)) return true; if (Asking != null) return false; Asking = NameOf(sceneId); votes.Clear(); cancelled = false; Net.Begin(Msg.TravelAsk).Str(sceneId); Net.ToAll(true); Net.Log("等大家确认去 " + sceneId); Net.Touch();
            while (Net.Active && !cancelled && Net.Others.Any(m => !m.Away && !votes.Contains(m.Index))) await UniTask.Yield();
            bool ok = Net.Active && !cancelled; Asking = null; if (!ok && Net.Active) { Net.Begin(Msg.TravelOff); Net.ToAll(true); } Net.Touch(); return ok;
        }
        public static void Cancel() { if (Net.IsHost && Asking != null) cancelled = true; }
        public static void Vote() { if (Net.IsHost || Asking == null || Voted) return; Voted = true; Net.Begin(Msg.TravelVote); Net.ToHost(true); Net.Touch(); }
        public static string Waiting => string.Join(Ui.L("、", ", "), Net.Others.Where(m => !m.Away && !votes.Contains(m.Index)).Select(m => m.Name));
        public static string NameOf(string id) => SceneInfoCollection.GetSceneInfo(id)?.DisplayName ?? id;

        // ---- 收消息 ----
        public static void Greet(Mate m) { if (Trip == 0) return; SendTrip(m); if (Net.Me.Loaded && LevelManager.AfterInit) SendLevel(m); }
        public static void GuestLoaded(Mate m) => World.GuestLoaded(m);

        public static bool FromGuest(Mate m, Msg k, Reader r)
        {
            switch (k)
            {
                case Msg.TravelVote: r.End(); if (Asking != null) { votes.Add(m.Index); Net.Touch(); } return true;
                case Msg.SubAsk:
                    var spot = ReadSpot(r); r.End(); var core = MultiSceneCore.Instance; if (core == null || Net.Stage != Stage.Raid || !LevelManager.AfterInit || core.IsLoading || SceneLoader.IsSceneLoading) return true;
                    if (!core.SubScenes.Any(s => s.sceneID == spot.SceneID)) throw new BadPacket("子场景"); Net.Log(m.Name + " 带大家去 " + spot.SceneID); core.LoadAndTeleport(spot).Forget(); return true;
            }
            return World.FromGuest(m, k, r);
        }

        public static bool FromHost(Msg k, Reader r)
        {
            switch (k)
            {
                case Msg.TravelAsk: Asking = NameOf(r.Str(200)); r.End(); Voted = false; Net.Touch(); return true;
                case Msg.TravelOff: r.End(); Asking = null; Voted = false; Net.Touch(); return true;
                case Msg.Travel: Go(r); return true;
                case Msg.LevelData: ReadLevel(r); return true;
                case Msg.SubScene: var spot = ReadSpot(r); r.End(); if (InTrip && MultiSceneCore.Instance != null && LevelManager.AfterInit) { Net.Report(false); granted = true; try { MultiSceneCore.Instance.LoadAndTeleport(spot).Forget(); } finally { granted = false; } } return true;
                case Msg.Flag: int n = r.Count(4000); for (int i = 0; i < n; i++) World.SetFlag(ReadFlag(r)); r.End(); return true;
                case Msg.Clock: long day = r.I32(); double sec = r.F32(90000); r.End(); if (InTrip && LevelManager.AfterInit) OwnTime.Follow(day, sec); return true;
                case Msg.AllReady: r.End(); World.Release(); return true;
            }
            return World.FromHost(k, r);
        }

        /// <summary>局里要一起走时，还差谁。都站着、都到了 door 周围 range 米内返回空串，否则是给房主看的话。掉线的人不等。别的模组可能用反射调用，不要改名、改参数。</summary>
        public static string Blocker(Vector3 door, float range)
        {
            if (!Net.Active || !Net.IsHost || Trip == 0) return "";
            foreach (var m in Net.Mates)
            {
                if (m.Away) continue; if (!m.Loaded || !m.HasAt || m.Place != Net.Me.Place) return Ui.L("等 " + m.Name + " 进图", "Waiting for " + m.Name + " to load in");
                if (World.IsDown(m)) return Ui.L(m.Name + " 倒地了，先扶起来", m.Name + " is down. Revive them first"); float x = m.At.X - door.x, z = m.At.Z - door.z; if (x * x + z * z > range * range) return Ui.L("等 " + m.Name + " 到车边", "Waiting for " + m.Name + " to reach the vehicle");
            }
            return "";
        }
        /// <summary>房主这次进图最终站哪。别的模组可能改过出生点，所以取改完的，不取出生点标记的位置。</summary>
        public static Vector3? Born;

        private static MultiSceneLocation ReadSpot(Reader r) => new MultiSceneLocation { SceneID = r.Str(200), LocationName = r.Str(300) };
        private static void WriteSpot(MultiSceneLocation s) => Net.W.Str(s.SceneID).Str(s.LocationName);

        // ---- 切主场景 ----
        private static (string id, bool evac, bool circle, bool useSpot, MultiSceneLocation spot, bool save, int beacon) trip;
        private static void SendTrip(Mate only) { Net.Begin(Msg.Travel).U32(Trip).U64(RaidId).Str(trip.id).Bool(trip.evac).Bool(trip.circle).Bool(trip.useSpot).U8(trip.beacon); WriteSpot(trip.spot); W.Bool(trip.save); if (only != null) Net.Send(only, true); else Net.ToAll(true); }
        private static Writer W => Net.W;
        private static void Go(Reader r)
        {
            uint t = r.U32(); ulong raid = r.U64(); var id = r.Str(200); bool evac = r.Bool(), circle = r.Bool(), use = r.Bool(); int beacon = r.U8(); var spot = ReadSpot(r); bool save = r.Bool(); r.End(); if (SceneInfoCollection.GetSceneInfo(id) == null) throw new BadPacket("场景 " + id);
            GoWhenFree(++goOrder, t, raid, id, evac, circle, use, beacon, spot, save).Forget();
        }
        private static int goOrder;
        /// <summary>自己还在载入别的场景时先等着，只执行最新的一次。</summary>
        private static async UniTaskVoid GoWhenFree(int order, uint t, ulong raid, string id, bool evac, bool circle, bool use, int beacon, MultiSceneLocation spot, bool save)
        {
            while (Net.Active && (SceneLoader.IsSceneLoading || LevelManager.Instance != null && !LevelManager.AfterInit)) await UniTask.Yield(); if (!Net.Active || order != goOrder) return;
            Asking = null; Voted = false; bool home = id == SceneInfoCollection.BaseSceneID; if (home && (World.Evacuating || World.Losing || !InTrip)) return;   // 自己正在按原版流程回去
            Net.Log("跟随房主去 " + id); Net.Report(false); World.Leaving(home); if (home) { Trip = 0; level = null; } else { Trip = t; RaidId = raid; if (level != null && level.Trip != t) level = null; } LevelManager.loadLevelBeaconIndex = beacon;
            granted = true; try { SceneLoader.Instance.LoadScene(id, null, false, evac, circle, use, spot, save).Forget(); } finally { granted = false; }
        }

        /// <returns>假表示拦下原来的载入。</returns>
        public static bool OnLoadScene(SceneReference to, bool click, bool evac, bool circle, bool use, MultiSceneLocation spot, bool save, ref UniTask result)
        {
            if (!Net.Active || SceneLoader.IsSceneLoading) return true; if (to.Name == GameplayDataSettings.SceneManagement.MainMenuScene.Name) { Net.Stop(Ui.L("已离开联机", "Left co-op")); return true; }
            var id = SceneInfoCollection.GetSceneID(to) ?? ""; bool home = id == SceneInfoCollection.BaseSceneID;
            if (!Net.IsHost)
            {
                if (World.LetMeGo(home)) { World.Leaving(true); Trip = 0; level = null; Net.Report(false); return true; } if (granted || home && (enteringBase || Trip == 0)) { enteringBase = false; return true; }
                Net.Log("客机不能自己切图：" + id); NotificationText.Push(Ui.L("由房主选择去哪里", "The host picks the destination")); result = UniTask.CompletedTask; return false;
            }
            if (enteringBase && home) { enteringBase = false; return true; } if (World.LetMeGo(home)) { World.Leaving(true); Trip = 0; Net.Report(false); return true; }
            if (id.Length == 0) return true;
            if (!gated && LevelManager.Instance != null && LevelManager.Instance.IsBaseLevel && Net.Others.Any(m => !m.Away)) { result = Gated(to, click, evac, circle, use, spot, save, id); return false; }
            gated = false; if (!home && Trip == 0) RaidId = Net.NewKey(); Trip = home ? 0 : ++lastTrip; trip = (id, evac, circle, use, spot, save, LevelManager.loadLevelBeaconIndex); sent.Clear(); hasSpot = false; Born = null; World.Leaving(home); SendTrip(null); Net.Report(false); Net.Log("带大家去 " + id); return true;
        }
        private static uint lastTrip;
        private static async UniTask Gated(SceneReference to, bool click, bool evac, bool circle, bool use, MultiSceneLocation spot, bool save, string id)
        { if (!await Everyone(id)) return; gated = true; await SceneLoader.Instance.LoadScene(to, null, false, evac, circle, use, spot, save); }
        /// <summary>选图界面已经等过大家，后面的载入不用再等一遍。</summary>
        public static void PassGate() => gated = true;

        // ---- 子场景 ----
        /// <returns>假表示换成 result 里的流程。</returns>
        public static bool OnTeleport(MultiSceneCore core, MultiSceneLocation spot, ref UniTask<bool> result)
        {
            if (!Net.Active) return true;
            if (Net.IsHost) { lastSpot = spot; hasSpot = true; if (LevelManager.LevelInited && Trip != 0) { sent.Clear(); World.Leaving(false, true); Net.Begin(Msg.SubScene); WriteSpot(spot); Net.ToAll(true); Net.Report(false); } return true; }
            if (!InTrip || opening) return true;
            if (LevelManager.LevelInited && !granted) { Net.Begin(Msg.SubAsk); WriteSpot(spot); Net.ToHost(true); result = UniTask.FromResult(false); return false; }
            if (LevelManager.LevelInited) { World.Leaving(false, true); level = null; } result = WhenKnown(core, spot); return false;
        }
        private static readonly System.Reflection.MethodInfo boxKey = AccessTools.Method(typeof(LootBoxLoader), "GetKey");
        /// <summary>原版的箱子在子场景里，载入时房主的数据已经写好。有的图把箱子放在主场景，客机搭图时就自己掷过出不出现，和房主不一样，这里按房主的重摆。</summary>
        private static void Reroll(MultiSceneCore core)
        {
            int n = 0; foreach (var l in UnityEngine.Object.FindObjectsOfType<LootBoxLoader>(true)) if (core.inLevelData.TryGetValue((int)boxKey.Invoke(l, null), out var v) && v is bool on && l.gameObject.activeSelf != on) { l.gameObject.SetActive(on); n++; }
            if (n > 0) Net.Log("按房主的重摆了 " + n + " 只箱子");
        }
        private static bool opening;
        private static async UniTask<bool> WhenKnown(MultiSceneCore core, MultiSceneLocation spot)
        {
            float t0 = Time.realtimeSinceStartup; LevelManager.LevelInitializingComment = Ui.L("等房主生成地图……", "Waiting for the host's map..."); while (Net.Active && level == null && core != null && Time.realtimeSinceStartup - t0 < 90) await UniTask.Yield(); if (core == null) return false;
            if (level == null) { Net.Log("没等到关卡数据"); if (Net.Active) Net.Stop(Ui.L("没等到房主的地图数据", "Never received the host's map data")); }
            else
            {
                foreach (var f in level.Flags) core.inLevelData[f.Key] = f.Value; Reroll(core); World.Agree(level.Flags); OwnTime.Begin(level.Day, level.Seconds, level.Seed); if (level.Spot.Length > 0) spot = new MultiSceneLocation { SceneID = level.Sub, LocationName = level.Spot }; start = level.Start;
                Net.Log("收到关卡数据，等了 " + (Time.realtimeSinceStartup - t0).ToString("0.0") + " 秒，" + level.Flags.Count + " 项");
            }
            opening = true; try { return await core.LoadAndTeleport(spot); } finally { opening = false; }
        }

        /// <summary>子场景载入后：房主发送关卡数据，客机报到。</summary>
        public static void OnSubScene()
        {
            if (!Net.Active || Trip == 0) return; if (Net.IsHost) { start = Vector3.zero; SendLevel(); if (LevelManager.AfterInit) Arrive(); } else if (LevelManager.AfterInit) { level = null; Arrive(); }
        }
        private static void SendLevel(Mate only = null)
        {
            var core = MultiSceneCore.Instance; if (core == null) return; var spot = hasSpot ? lastSpot : default; if (hasSpot && only == null) { var t = spot.GetLocationTransform(); start = !LevelManager.LevelInited && Born is Vector3 at ? at : t != null ? t.position : LevelManager.Instance.MainCharacter.transform.position; } var w = WeatherManager.Instance;
            Net.Begin(Msg.LevelData).U32(Trip).Str(MultiSceneCore.ActiveSubSceneID ?? "").Str(spot.LocationName ?? "").Pos(start.x, start.y, start.z).I32((int)GameClock.Day).F32((float)GameClock.TimeOfDay.TotalSeconds).I32(w != null ? OwnTime.Seed(w) : 0);
            sent.Clear(); var skip = World.PrivateKeys(); foreach (var p in core.inLevelData) if (!skip.Contains(p.Key) && Plain(p.Value)) sent[p.Key] = p.Value; W.Var((uint)sent.Count); foreach (var p in sent) WriteFlag(p.Key, p.Value); if (only != null) Net.Send(only, true); else Net.ToAll(true); Net.Log("发出关卡数据，" + sent.Count + " 项，" + W.Len + " 字节");
        }
        private static void ReadLevel(Reader r)
        {
            var l = new Level { Trip = r.U32(), Sub = r.Str(200), Spot = r.Str(300) }; r.Pos(out l.Start.x, out l.Start.y, out l.Start.z); l.Day = r.I32(); l.Seconds = r.F32(90000); l.Seed = r.I32(); int n = r.Count(20000); for (int i = 0; i < n; i++) l.Flags.Add(ReadFlag(r)); r.End(); if (l.Trip == Trip) level = l;
        }
        private static bool Plain(object v) => v is bool || v is int || v is float;
        private static void WriteFlag(int k, object v) { W.I32(k); if (v is bool b) W.U8(b ? 1 : 0); else if (v is int i) W.U8(2).I32(i); else W.U8(3).F32((float)v); }
        private static KeyValuePair<int, object> ReadFlag(Reader r)
        { int k = r.I32(), t = r.U8(); object v; if (t <= 1) v = t == 1; else if (t == 2) v = r.I32(); else if (t == 3) v = r.F32(); else throw new BadPacket("关卡数据类型"); return new KeyValuePair<int, object>(k, v); }

        // ---- 到场 ----
        /// <summary>关卡完全载入后调用。</summary>
        public static void OnLevelReady()
        {
            if (!Net.Active || LevelManager.Instance == null) return; Net.Stage = LevelManager.Instance.IsRaidMap ? Stage.Raid : LevelManager.Instance.IsBaseLevel ? Stage.Base : Net.Stage; Net.ForgetLook(); level = null;
            if (Net.IsClient && !InTrip && Net.Stage == Stage.Raid) Net.Log("不在房主的局里"); Arrive();
        }
        private static void Arrive()
        {
            var main = LevelManager.Instance.MainCharacter; if (Net.Me == null || main == null) return;
            if (Net.IsClient && InTrip && start != Vector3.zero)
            {
                // 自己那个方向被挡（比如停着车）就转着找，都不行才和房主站同一点
                var at = start; for (int k = 0; k < 8 && at == start; k++) at = Ground(start + Quaternion.Euler(0, 120 * (Net.Me.Index - 1) + 45 * k, 0) * Vector3.forward * 1.3f, start); main.SetPosition(at);
            }
            World.Arrived(); Net.Report(true);
        }
        /// <summary>旁边是墙就退回中心点。</summary>
        public static Vector3 Ground(Vector3 want, Vector3 safe)
        {
            var d = want - safe; if (Physics.SphereCast(safe + Vector3.up * 0.8f, 0.3f, d.normalized, out _, d.magnitude + 0.2f, GameplayDataSettings.Layers.wallLayerMask, QueryTriggerInteraction.Ignore)) return safe;
            return Physics.Raycast(want + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, GameplayDataSettings.Layers.groundLayerMask, QueryTriggerInteraction.Ignore) ? hit.point : safe;
        }

        public static void Tick()
        {
            World.Tick(); if (!Net.IsHost || Trip == 0 || !LevelManager.AfterInit || MultiSceneCore.Instance == null || MultiSceneCore.Instance.IsLoading) return; double now = Net.Time;
            if (now > nextClock) { nextClock = now + 10; Net.Begin(Msg.Clock).I32((int)GameClock.Day).F32((float)GameClock.TimeOfDay.TotalSeconds); Net.ToAll(true); }
            if (now < nextFlags || sent.Count == 0) return; nextFlags = now + 0.2; List<KeyValuePair<int, object>> diff = null; HashSet<int> skip = null;
            foreach (var p in MultiSceneCore.Instance.inLevelData) { if (!Plain(p.Value) || sent.TryGetValue(p.Key, out var o) && o.Equals(p.Value)) continue; skip = skip ?? World.PrivateKeys(); if (!skip.Contains(p.Key)) (diff = diff ?? new List<KeyValuePair<int, object>>()).Add(p); }
            if (diff == null) return; Net.Begin(Msg.Flag).Var((uint)diff.Count); foreach (var p in diff) { sent[p.Key] = p.Value; WriteFlag(p.Key, p.Value); } Net.ToAll(true);
        }

        public static void HostLost(string why)
        {
            bool raid = InTrip, inside = Net.Me != null; if (inside || LevelManager.Instance != null) Return.Lost(); Net.Stop(Ui.L("和房主断开了：", "Lost the host: ") + why); if (raid) World.GoHome();
        }
    }

    /// <summary>客机在房主的局里显示房主的时间和天气，但存档里仍写自己的时间和天气种子。</summary>
    internal static class OwnTime
    {
        public static bool On; private static double shift; private static int seed;
        private static readonly AccessTools.FieldRef<GameClock, long> Days = AccessTools.FieldRefAccess<GameClock, long>("days"); private static readonly AccessTools.FieldRef<GameClock, double> Secs = AccessTools.FieldRefAccess<GameClock, double>("secondsOfDay");
        private static readonly AccessTools.FieldRef<WeatherManager, int> SeedOf = AccessTools.FieldRefAccess<WeatherManager, int>("seed"); private static readonly System.Reflection.MethodInfo setup = AccessTools.Method(typeof(WeatherManager), "SetupModules"); private const double DayLength = 86300.0;
        private static readonly AccessTools.FieldRef<WeatherManager, bool> Dirty = AccessTools.FieldRefAccess<WeatherManager, bool>("_weatherDirty");
        public static int Seed(WeatherManager w) => SeedOf(w); private static double Total => Days(GameClock.Instance) * DayLength + Secs(GameClock.Instance);
        private static void SetTotal(double t) { long d = (long)Math.Floor(t / DayLength); Days(GameClock.Instance) = d; Secs(GameClock.Instance) = t - d * DayLength; }

        public static void Begin(long day, double sec, int hostSeed)
        {
            if (GameClock.Instance == null) return; double mine = On ? Total - shift : Total; shift = day * DayLength + sec - mine; SetTotal(day * DayLength + sec); var w = WeatherManager.Instance; if (w != null) { if (!On) seed = SeedOf(w); SetSeed(w, hostSeed); } On = true;
        }
        /// <summary>校时。小偏差不管，免得时钟来回跳。</summary>
        public static void Follow(long day, double sec) { if (!On || GameClock.Instance == null) return; double host = day * DayLength + sec, d = host - Total; if (Math.Abs(d) < 90) return; shift += d; SetTotal(host); }
        private static void SetSeed(WeatherManager w, int s) { SeedOf(w) = s; setup.Invoke(w, null); Dirty(w) = true; }
        public static double Swap(double t) { double was = Total; SetTotal(t); return was; } public static double Mine => Total - shift; public static int MySeed => seed; public static void RawSeed(WeatherManager w, int s) => SeedOf(w) = s;
    }

    [HarmonyPatch(typeof(LevelManager), "GetPlayerStartLocation"), HarmonyPriority(Priority.Last)] internal static class BornAt
    { private static void Postfix((string sceneID, SubSceneEntry.Location locationData) __result) { if (Net.Active && Net.IsHost && __result.locationData != null) Travel.Born = __result.locationData.position; } }
    [HarmonyPatch(typeof(GameClock), "Save")] internal static class SaveOwnClock
    { private static void Prefix(out double __state) => __state = OwnTime.On ? OwnTime.Swap(OwnTime.Mine) : -1; private static void Finalizer(double __state) { if (__state >= 0) OwnTime.Swap(__state); } }
    [HarmonyPatch(typeof(WeatherManager), "Save")] internal static class SaveOwnWeather
    { private static void Prefix(WeatherManager __instance, out int __state) { __state = OwnTime.Seed(__instance); if (OwnTime.On) OwnTime.RawSeed(__instance, OwnTime.MySeed); } private static void Finalizer(WeatherManager __instance, int __state) => OwnTime.RawSeed(__instance, __state); }
    [HarmonyPatch(typeof(GameClock), "Load")] internal static class FreshClock { private static void Prefix() => OwnTime.On = false; }

    [HarmonyPatch(typeof(SceneLoader), "LoadScene", typeof(SceneReference), typeof(SceneReference), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(MultiSceneLocation), typeof(bool), typeof(bool))] internal static class LoadTogether
    { private static bool Prefix(SceneReference sceneReference, ref bool clickToConinue, bool notifyEvacuation, bool doCircleFade, bool useLocation, MultiSceneLocation location, bool saveToFile, ref UniTask __result) { if (Net.Active) clickToConinue = false; return Travel.OnLoadScene(sceneReference, clickToConinue, notifyEvacuation, doCircleFade, useLocation, location, saveToFile, ref __result); } }
    [HarmonyPatch(typeof(MultiSceneCore), "LoadAndTeleport", typeof(MultiSceneLocation))] internal static class TeleportTogether
    { private static bool Prefix(MultiSceneCore __instance, MultiSceneLocation location, ref UniTask<bool> __result) => Travel.OnTeleport(__instance, location, ref __result); }
    /// <summary>选图时先等大家确认，再扣路费。</summary>
    [HarmonyPatch(typeof(MapSelectionView), "WaitForConfirm")] internal static class ConfirmTogether
    {
        private static void Postfix(ref UniTask<bool> __result) { if (Net.Active && Net.IsHost) __result = Then(__result); }
        private static async UniTask<bool> Then(UniTask<bool> first) { if (!await first || !await Travel.Everyone(MapPick.Id)) return false; if (Net.Active) Travel.PassGate(); return true; }
    }
    [HarmonyPatch(typeof(MapSelectionView), "NotifyEntryClicked")] internal static class MapPick
    { public static string Id = ""; private static bool Prefix(MapSelectionEntry mapSelectionEntry) { Id = mapSelectionEntry.SceneID; if (!Net.IsClient) return true; NotificationText.Push(Ui.L("由房主选择去哪里", "The host picks the destination")); return false; } }
}
