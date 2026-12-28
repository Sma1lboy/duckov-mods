using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using NetCoop.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NetCoop
{
    /// <summary>敌人只在房主那边生成和思考；客机不刷怪，按房主的消息摆放替身。</summary>
    internal static partial class World
    {
        private sealed class Foe { public ushort Id; public CharacterMainControl Duck; public string Preset; public readonly HashSet<int> Known = new HashSet<int>(); public byte[] Look = new byte[0]; public ItemNode Gear; public int Held = 255; public double NextLook; }
        private static readonly Dictionary<ushort, Foe> foes = new Dictionary<ushort, Foe>(); private static readonly Dictionary<CharacterMainControl, ushort> foeIds = new Dictionary<CharacterMainControl, ushort>(); private static ushort lastFoe;
        private static readonly Dictionary<ushort, Body> foeBodies = new Dictionary<ushort, Body>(); private static RemoteClock foeClock = new RemoteClock(); private static readonly Queue<Action> toBuild = new Queue<Action>(); private static readonly HashSet<ushort> goneEarly = new HashSet<ushort>();
        private const float Near = 95f, Far = 115f; private const double FoeStep = 1 / 12.0; private static double nextFoes; private const ushort MateBase = 0xFF00;
        public static int FoeCount => Net.IsHost ? foes.Count : foeBodies.Count; public static IEnumerable<Body> FoeBodies => foeBodies.Values;

        // ---- 角色编号：玩家 0xFF00 起，敌人由房主发号，0 是没有 ----
        private static ushort Who(CharacterMainControl c)
        {
            if (c == null) return 0; if (c == LocalCoop.Scope.RealMain) return (ushort)(MateBase + Net.Me.Index); var b = Body.Of(c); if (b != null) return b.Mate != null ? (ushort)(MateBase + b.Mate.Index) : b.Foe; return foeIds.TryGetValue(c, out var id) ? id : (ushort)0;
        }
        private static CharacterMainControl Find(ushort who)
        {
            if (who == 0) return null; if (who >= MateBase) { var m = Net.Get(who - MateBase); return m?.Duck; }
            return Net.IsHost ? foes.TryGetValue(who, out var f) ? f.Duck : null : foeBodies.TryGetValue(who, out var b) ? b.Duck : null;
        }

        // ---- 房主 ----
        /// <summary>原版或别的模组造好一个角色后调用。</summary>
        public static void OnSpawned(CharacterRandomPreset preset, CharacterMainControl c)
        {
            if (!Net.Active || !Net.IsHost || Travel.Trip == 0 || c == null || preset == null || foeIds.ContainsKey(c)) return; do lastFoe++; while (lastFoe == 0 || lastFoe >= MateBase || foes.ContainsKey(lastFoe));
            foes[lastFoe] = new Foe { Id = lastFoe, Duck = c, Preset = Trim(preset.name) }; foeIds[c] = lastFoe;
        }
        private static string Trim(string n) { while (n.EndsWith("(Clone)")) n = n.Substring(0, n.Length - 7); return n; }
        private static bool Shared(Foe f) => f.Duck != null && f.Duck != LevelManager.Instance.PetCharacter && f.Duck.gameObject.activeInHierarchy && !f.Duck.Health.IsDead;

        private static void HostFoes()
        {
            double now = Net.Time; if (now < nextFoes) return; nextFoes = now + FoeStep; List<ushort> dead = null;
            foreach (var f in foes.Values)
            {
                if (f.Duck == null) { (dead = dead ?? new List<ushort>()).Add(f.Id); continue; } if (f.Known.Count == 0 || now < f.NextLook && Body.HeldBy(f.Duck) == f.Held || !Shared(f)) continue; /* 掏枪收枪马上告诉别人，其余 0.7 秒看一次 */ f.NextLook = now + 0.7;
                if (Refresh(f)) { Net.Begin(Msg.FoeGear).U16(f.Id); ItemWire.Write(Net.W, f.Gear); Net.W.U8(f.Held); foreach (var m in Net.Others) if (f.Known.Contains(m.Index)) Net.Send(m, true); }
            }
            if (dead != null) foreach (var id in dead) { Gone(foes[id]); foes.Remove(id); foreach (var k in foeIds.Where(p => p.Value == id).Select(p => p.Key).ToList()) foeIds.Remove(k); }
            foreach (var m in Net.Others)
            {
                if (m.Away || !m.Loaded || !m.HasAt || m.Place != Net.Me.Place) continue; var at = new Vector3(m.At.X, m.At.Y, m.At.Z); int n = 0; Writer w = null;
                foreach (var f in foes.Values)
                {
                    bool on = Shared(f); float d = on ? (f.Duck.transform.position - at).sqrMagnitude : float.MaxValue; bool known = f.Known.Contains(m.Index);
                    if (!known && d < Near * Near) { Introduce(f, m); known = true; } else if (known && d > Far * Far) { f.Known.Remove(m.Index); Net.Begin(Msg.FoeGone).U16(f.Id); Net.Send(m, true); known = false; }
                    if (!known) continue; if (w == null) { w = foeW.Clear().U8((int)Msg.FoeMove).U32((uint)(ulong)(now * 1000)).U8(0); n = 0; }
                    var c = f.Duck; var p = c.transform.position; w.U16(f.Id).Pos(p.x, p.y, p.z).Yaw8(c.modelRoot.eulerAngles.y).Part(c.Health.CurrentHealth / Mathf.Max(1, c.Health.MaxHealth)).U16((int)Net.Watch(c)); n++;
                    if (w.Len > Limits.Unreliable - 20 || n == 255) { w.Buf[5] = (byte)n; Net.Send(m, false, w); w = null; }
                }
                if (w != null) { w.Buf[5] = (byte)n; Net.Send(m, false, w); }
            }
        }
        private static readonly Writer foeW = new Writer();
        private static bool Refresh(Foe f)
        { var look = Gear.Look(f.Duck.CharacterItem); var sig = Gear.Pack(look); int held = Body.HeldBy(f.Duck); if (held == f.Held && sig.SequenceEqual(f.Look)) return false; f.Look = sig; f.Gear = look; f.Held = held; return true; }
        private static void Introduce(Foe f, Mate m)
        {
            f.Known.Add(m.Index); Refresh(f); var c = f.Duck; var p = c.transform.position; var h = c.Health; Net.Begin(Msg.FoeAdd).U16(f.Id).Str(f.Preset).Str(c.characterPreset != null ? c.characterPreset.nameKey : "").U8((int)c.Team).Pos(p.x, p.y, p.z).Yaw(c.modelRoot.eulerAngles.y).F32(h.MaxHealth).Part(h.CurrentHealth / Mathf.Max(1, h.MaxHealth)).F32(c.CharacterOriginWalkSpeed).F32(c.CharacterOriginRunSpeed);
            ItemWire.Write(Net.W, f.Gear); Net.W.U8(f.Held); Net.Send(m, true);
        }
        private static void Gone(Foe f) { foreach (var m in Net.Others) if (f.Known.Contains(m.Index)) { Net.Begin(Msg.FoeGone).U16(f.Id); Net.Send(m, true); } f.Known.Clear(); }

        // ---- 客机 ----
        private static Dictionary<string, CharacterRandomPreset> presets; private static readonly AccessTools.FieldRef<CharacterRandomPreset, CharacterModel> ModelOf = AccessTools.FieldRefAccess<CharacterRandomPreset, CharacterModel>("characterModel");
        private static readonly AccessTools.FieldRef<CharacterRandomPreset, bool> PlayerFace = AccessTools.FieldRefAccess<CharacterRandomPreset, bool>("usePlayerPreset"); private static readonly AccessTools.FieldRef<CharacterRandomPreset, CustomFacePreset> FaceOf = AccessTools.FieldRefAccess<CharacterRandomPreset, CustomFacePreset>("facePreset");
        private static CharacterRandomPreset Preset(string name, string key)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                if (presets == null) { presets = new Dictionary<string, CharacterRandomPreset>(); foreach (var p in Resources.FindObjectsOfTypeAll<CharacterRandomPreset>()) { var n = Trim(p.name); if (!presets.ContainsKey(n) || p.name == n) presets[n] = p; } }
                if (presets.TryGetValue(name, out var x) && x != null) return x; if (pass == 0) { presets = null; continue; }
                // 别的模组会在房主那边临时造新敌人（比如精英），名字通常是原名加后缀：用最像的原版敌人代替，显示名照旧
                x = presets.Where(p => p.Value != null && name.StartsWith(p.Key)).OrderByDescending(p => p.Key.Length).Select(p => p.Value).FirstOrDefault() ?? presets.Values.FirstOrDefault(p => p != null && p.nameKey == key); if (x == null) return null;
                x = UnityEngine.Object.Instantiate(x); x.name = name; if (key.Length > 0) x.nameKey = key; presets[name] = x; return x;
            }
            return null;
        }

        private static void ReadFoeAdd(Reader r)
        {
            ushort id = (ushort)r.U16(); var name = r.Str(200); var key = r.Str(200); int team = r.U8(); r.Pos(out var x, out var y, out var z); float yaw = r.Yaw(), max = r.F32(1e7f), hp = r.Part(), walk = r.F32(100), run = r.F32(100); var look = ItemWire.Read(r, Gear.KnownOrBody); int held = r.U8(); r.End();
            if (id == 0 || id >= MateBase || !Enum.IsDefined(typeof(Teams), team)) throw new BadPacket("敌人"); if (foeBodies.ContainsKey(id)) return; goneEarly.Remove(id); if (foeBodies.Count + toBuild.Count > 600) throw new BadPacket("敌人太多"); int era = age;
            toBuild.Enqueue(() => { if (era == age && !goneEarly.Remove(id)) BuildFoe(id, name, key, (Teams)team, new Vector3(x, y, z), yaw, Mathf.Max(1, max), hp, walk, run, look, held).Forget(); });
        }
        private static int age;
        private static async UniTaskVoid BuildFoe(ushort id, string name, string key, Teams team, Vector3 at, float yaw, float max, float hp, float walk, float run, ItemNode look, int held)
        {
            try
            {
                var p = Preset(name, key); if (p == null) { Net.Log("本机没有这种敌人：" + name); return; } var item = ItemAssetsCollection.InstantiateSync(GameplayDataSettings.ItemAssets.DefaultCharacterItemTypeID); int era = age; Stat(item, "WalkSpeed", walk); Stat(item, "RunSpeed", run); item.SetInt("Exp", p.exp);
                var b = new Body { Foe = id, MaxHp = max, Clock = foeClock }; b.Dress(item, look); var c = await LevelManager.Instance.CharacterCreator.CreateCharacter(item, ModelOf(p), at, Quaternion.identity); if (c == null) return; if (era != age || goneEarly.Remove(id)) { UnityEngine.Object.Destroy(c.gameObject); return; }
                c.characterPreset = p; c.dropBoxOnDead = false; c.isBossCharacter = p.isBoss; c.isVehicle = false; c.SetRelatedScene(SceneManager.GetActiveScene().buildIndex, false); c.SetTeam(team); c.Health.hasSoul = p.hasSoul; c.Health.isZombie = p.isZombie; c.Health.showHealthBar = p.showHealthBar; c.Health.CanDieIfNotRaidMap = true; c.AudioVoiceType = p.voiceType; c.FootStepMaterialType = p.footstepMaterialType;
                if (PlayerFace(p)) c.characterModel.SetFaceFromData(LevelManager.Instance.CustomFaceManager.LoadMainCharacterSetting()); else c.characterModel.SetFaceFromPreset(FaceOf(p));
                b.Bind(c, yaw); foeBodies[id] = b; b.SetHealth(hp); b.Hold(held); if (foeLast.TryGetValue(id, out var s)) { b.Line.Push(s); foeLast.Remove(id); }
            }
            catch (Exception e) { Debug.LogError("[NetCoop] 敌人 " + name + " 没造出来: " + e); }
        }
        private static void Stat(Item i, string n, float v) { var s = i.GetStat(n.GetHashCode()); if (s != null) s.BaseValue = v; }
        private static readonly Dictionary<ushort, Snap> foeLast = new Dictionary<ushort, Snap>();

        private static void ReadFoeMove(Reader r)
        {
            double t = r.U32() / 1000.0; int n = r.U8(); foeClock.Heard(t, Net.Time, FoeStep);
            for (int i = 0; i < n; i++)
            {
                ushort id = (ushort)r.U16(); r.Pos(out var x, out var y, out var z); float yaw = r.Yaw8(), hp = r.Part(); var doing = (Doing)r.U16(); var s = new Snap { T = t, X = x, Y = y, Z = z, Yaw = yaw }; if (!foeBodies.TryGetValue(id, out var b)) { if (foeLast.Count < 1000) foeLast[id] = s; continue; } if (!b.Line.Push(s)) continue;
                b.Now = doing; b.AimAt = new Vector3(x, y + 0.6f, z) + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 8; if (Net.Time > b.HpHold) b.SetHealth(hp);
            }
            r.End();
        }
        private static void ReadFoeGone(Reader r) { ushort id = (ushort)r.U16(); r.End(); foeLast.Remove(id); if (foeBodies.TryGetValue(id, out var b)) { b.Remove(); foeBodies.Remove(id); } else goneEarly.Add(id); }
        private static void ReadFoeGear(Reader r) { ushort id = (ushort)r.U16(); var look = ItemWire.Read(r, Gear.KnownOrBody); int held = r.U8(); r.End(); void Wear() { if (foeBodies.TryGetValue(id, out var b)) b.Restyle(look, held); } if (toBuild.Count > 0) { int era = age; toBuild.Enqueue(() => { if (era == age) Wear(); }); } else Wear(); }   // 替身还在排队造：跟在后面换，丢掉的话它会一直空着手

        private static void ClientFoes()
        {
            for (int i = 0; i < 2 && toBuild.Count > 0; i++) toBuild.Dequeue()(); float dt = Time.deltaTime; List<ushort> lost = null;
            foreach (var p in foeBodies) if (p.Value.Duck == null) (lost = lost ?? new List<ushort>()).Add(p.Key); else p.Value.Tick(dt); if (lost != null) foreach (var id in lost) foeBodies.Remove(id);
        }
        private static void ClearFoes() { age++; foes.Clear(); foeIds.Clear(); foreach (var b in foeBodies.Values) b.Remove(); foeBodies.Clear(); toBuild.Clear(); foeLast.Clear(); goneEarly.Clear(); foeClock = new RemoteClock(); presets = null; }

        // ---- 距离判断按最近的玩家算 ----
        /// <summary>所有还站着的人，本机的和远程的。</summary>
        public static IEnumerable<CharacterMainControl> Standing() { foreach (var m in Net.Mates) { var c = m.Duck; if (c != null && !IsDown(m)) yield return c; } }
        public static float NearestSqr(Vector3 at) { float d = (LocalCoop.Scope.RealMain.transform.position - at).sqrMagnitude; foreach (var m in Net.Mates) if (m.Body != null && m.Body.Duck != null) d = Mathf.Min(d, (m.Body.Duck.transform.position - at).sqrMagnitude); return d; }
        public static readonly HashSet<OnTriggerEnterEvent> SpawnTriggers = new HashSet<OnTriggerEnterEvent>();
    }

    [HarmonyPatch(typeof(CharacterRandomPreset), "CreateCharacterAsync")] internal static class SpawnWatch
    {
        private static bool Prefix(CharacterRandomPreset __instance, ref UniTask<CharacterMainControl> __result, out bool __state)
        { __state = true; if (!World.Borrowed || !LevelManager.LevelInited) return true; __state = false; Net.Log("客机不生成 " + __instance.name); __result = UniTask.FromResult<CharacterMainControl>(null); return false; }
        private static void Postfix(CharacterRandomPreset __instance, ref UniTask<CharacterMainControl> __result, bool __state) { if (__state && Net.Active && Net.IsHost && Travel.Trip != 0) __result = Then(__instance, __result); }
        private static async UniTask<CharacterMainControl> Then(CharacterRandomPreset p, UniTask<CharacterMainControl> made) { var c = await made; World.OnSpawned(p, c); return c; }
    }
    /// <summary>客机的刷怪点不工作。</summary>
    [HarmonyPatch(typeof(CharacterSpawnerRoot), "Update")] internal static class NoSpawner { private static bool Prefix() => !World.Borrowed; }
    [HarmonyPatch(typeof(CharacterSpawnerRoot), "Awake")] internal static class SpawnerTrigger { private static void Postfix(CharacterSpawnerRoot __instance) { if (__instance.needTrigger && __instance.trigger != null) World.SpawnTriggers.Add(__instance.trigger); } }
    /// <summary>踩进刷怪区的可以是任何一名玩家。</summary>
    [HarmonyPatch(typeof(OnTriggerEnterEvent), "OnEvent")] internal static class MateTrigger
    { private static void Postfix(OnTriggerEnterEvent __instance, GameObject other, bool enter) { if (!enter || !Net.Active || !Net.IsHost || !World.SpawnTriggers.Contains(__instance)) return; var b = Body.Of(other.GetComponent<CharacterMainControl>()); if (b != null && b.Mate != null) __instance.DoOnTriggerEnter?.Invoke(); } }
    /// <summary>「直接追玩家」的敌人改追最近的、没倒地的人。</summary>
}
