using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.Buffs;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>
    /// 战斗。子弹在开枪的人那边是真的，在别人那边只是画面。客机打中敌人报给房主，房主核对后结算并把结果发给大家；
    /// 敌人打中客机由房主判定，伤害发给本人，用原版流程结算护甲、流血和耐久。
    /// </summary>
    internal static partial class World
    {
        /// <summary>正在播放只有画面的子弹或爆炸，任何伤害都不算。</summary>
        public static bool Hollow; /// <summary>正在执行房主给出的结果，不再拦截。</summary>
        public static bool Applying; private static bool quiet; public const int HollowMark = -4242;
        public static bool On => Net.Active && Travel.Trip != 0 && Net.Stage == Stage.Raid && LevelManager.LevelInited;
        public static readonly int[] Tally = new int[8];   // 0 报命中 1 房主接受 2 房主拒绝 3 我挨打 4 收到伤害结果 5 收到死亡 6 播放别人的子弹 7 打在刚死的敌人身上

        // ---- 伤害信息 ----
        private static void Write(Writer w, DamageInfo d)
        {
            w.U8((d.isFromBuffOrEffect ? 1 : 0) | (d.ignoreArmor ? 2 : 0) | (d.ignoreDifficulty ? 4 : 0) | (d.isExplosion ? 8 : 0) | (d.damageType == DamageTypes.realDamage ? 16 : 0)).F32(Fin(d.damageValue)).F32(Fin(d.damageFactorToZombie)).F32(Fin(d.critDamageFactor)).F32(Fin(d.critRate)).F32(Fin(d.armorPiercing)).F32(Fin(d.armorBreak)).F32(Fin(d.buffChance)).F32(Fin(d.bleedChance)).I32(d.fromWeaponItemID).I32(d.buff != null ? d.buff.ID : 0);
            w.Pos(d.damagePoint.x, d.damagePoint.y, d.damagePoint.z).Yaw8(d.damageNormal.sqrMagnitude > 0 ? Mathf.Atan2(d.damageNormal.x, d.damageNormal.z) * Mathf.Rad2Deg : 0); int n = Mathf.Min(8, d.elementFactors?.Count ?? 0); w.U8(n); for (int i = 0; i < n; i++) w.U8((int)d.elementFactors[i].elementType).F32(Fin(d.elementFactors[i].factor));
        }
        private static float Fin(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0 : Mathf.Clamp(v, -1e6f, 1e6f);
        private static DamageInfo ReadDamage(Reader r, CharacterMainControl from)
        {
            int f = r.U8(); var d = new DamageInfo(from) { isFromBuffOrEffect = (f & 1) != 0, ignoreArmor = (f & 2) != 0, ignoreDifficulty = (f & 4) != 0, isExplosion = (f & 8) != 0, damageType = (f & 16) != 0 ? DamageTypes.realDamage : DamageTypes.normal }; d.damageValue = r.F32(1e6f); d.damageFactorToZombie = r.F32(100); d.critDamageFactor = r.F32(1000); d.critRate = r.F32(1000); d.armorPiercing = r.F32(1000); d.armorBreak = r.F32(10000); d.buffChance = r.F32(1000); d.bleedChance = r.F32(1000); d.fromWeaponItemID = r.I32(); d.buff = BuffOf(r.I32());
            if (d.damageValue < 0 || d.critDamageFactor < 0 || d.armorBreak < 0 || d.damageFactorToZombie < 0) throw new BadPacket("伤害为负"); r.Pos(out var x, out var y, out var z); d.damagePoint = new Vector3(x, y, z); d.damageNormal = Quaternion.Euler(0, r.Yaw8(), 0) * Vector3.forward; int n = r.U8(); if (n > 8) throw new BadPacket("元素"); if (d.elementFactors == null) d.elementFactors = new List<ElementFactor>();
            for (int i = 0; i < n; i++) { int t = r.U8(); if (!Enum.IsDefined(typeof(ElementTypes), t)) throw new BadPacket("元素"); float k = r.F32(100); if (k < 0) throw new BadPacket("元素"); d.elementFactors.Add(new ElementFactor((ElementTypes)t, k)); } return d;
        }
        private static Dictionary<int, Buff> buffs; private static Buff BuffOf(int id) { if (id == 0) return null; if (buffs == null) { buffs = new Dictionary<int, Buff>(); foreach (var b in Resources.FindObjectsOfTypeAll<Buff>()) if (b.gameObject.scene.name == null) buffs[b.ID] = b; } return buffs.TryGetValue(id, out var x) ? x : null; }

        // ---- 谁挨打 ----
        /// <returns>假表示这次伤害已经处理，原版不再执行。</returns>
        public static bool OnHurt(Health h, DamageInfo d, ref bool result)
        {
            if (!On || Applying) return true; if (Hollow) { result = false; return false; } var to = h.TryGetCharacter(); var from = d.fromCharacter; var body = Body.Of(to); bool mine = from != null && from == LocalCoop.Scope.RealMain;
            if (to == null) return true; bool fromMate = mine || Body.Of(from)?.Mate != null;
            if (Net.IsHost)
            {
                if (body == null || body.Mate == null) return !(to == LocalCoop.Scope.RealMain && fromMate && !mine);
                if (fromMate && from != to) { result = false; return false; }   // 没有队友伤害
                if (from == null && !d.isExplosion || d.isFromBuffOrEffect) { result = false; return false; }   // 场景危害和增益在本人那边算
                if (IsDown(body.Mate)) { result = false; return false; } Net.Begin(Msg.HitYou).U16(Who(from)); Write(Net.W, d); Net.Send(body.Mate, true); result = true; return false;
            }
            if (to == LocalCoop.Scope.RealMain) { if (fromMate && !mine) { result = false; return false; } return true; }
            result = false; if (body == null || body.Foe == 0 || !mine || d.isFromBuffOrEffect) return body == null;
            Tally[0]++; Net.Begin(Msg.HitAsk).U16(body.Foe); Write(Net.W, d); Net.ToHost(true); result = true; return false;
        }
        /// <summary>替身身上的增益：房主转给本人，客机不管。</summary>
        public static bool OnBuff(CharacterMainControl c, Buff b, CharacterMainControl from)
        {
            if (!On || Applying) return true; if (Hollow) return false; var body = Body.Of(c); if (body == null) return true; if (!Net.IsHost || body.Mate == null || from == null || from == c || Body.Of(from)?.Mate != null || from == LocalCoop.Scope.RealMain || b == null || IsDown(body.Mate)) return false;
            Net.Begin(Msg.BuffYou).U16(Who(from)).I32(b.ID); Net.Send(body.Mate, true); return false;
        }

        private static void ReadHitAsk(Mate m, Reader r)
        {
            ushort id = (ushort)r.U16(); var body = m.Body?.Duck; var d = ReadDamage(r, body); r.End(); if (!On) return; if (!foes.TryGetValue(id, out var f) || f.Duck == null || f.Duck.Health.IsDead) { Tally[7]++; return; }   // 已经死了，来晚的一枪
            string no = null; var at = f.Duck.transform.position; if (body == null || IsDown(m)) no = "人不在场"; else if (!m.Hits.Take(Net.Time)) no = "太快"; else if (d.damageValue > 20000 || d.critDamageFactor > 100) no = "伤害过大"; else if (Flat(d.damagePoint - at) > 5f) no = "离敌人 " + Flat(d.damagePoint - at).ToString("0.0") + " 米"; else if (Flat(at - body.transform.position) > 130f) no = "太远";
            if (no != null) { Tally[2]++; if (Tally[2] % 20 == 1) Net.Log("不认 " + m.Name + " 的命中：" + no); return; } Tally[1]++; d.toDamageReceiver = f.Duck.mainDamageReceiver; f.Duck.mainDamageReceiver.Hurt(d); if (f.Duck != null && !f.Duck.Health.IsDead) f.Duck.AddBuff(GameplayDataSettings.Buffs.Pain, body);
        }
        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>房主这边有人受伤或死亡，告诉看得见的人。</summary>
        private static void HostHurt(Health h, DamageInfo d) => Tell(h, d, false); private static void HostDead(Health h, DamageInfo d) => Tell(h, d, true);
        private static void Tell(Health h, DamageInfo d, bool dead)
        {
            if (!On || !Net.IsHost || !dead && h.IsDead) return; var c = h.TryGetCharacter(); if (c == null || !foeIds.TryGetValue(c, out var id) || !foes.TryGetValue(id, out var f)) return; if (f.Known.Count == 0) return;
            Net.Begin(dead ? Msg.Dead : Msg.Hurt).U16(id).U16(Who(d.fromCharacter)).F32(Fin(d.finalDamage)).Bool(d.crit > 0).Pos(d.damagePoint.x, d.damagePoint.y, d.damagePoint.z).Yaw8(Mathf.Atan2(d.damageNormal.x, d.damageNormal.z) * Mathf.Rad2Deg).I32(d.fromWeaponItemID).Part(dead ? 0 : h.CurrentHealth / Mathf.Max(1, h.MaxHealth)).Bool(d.isFromBuffOrEffect); foreach (var m in Net.Others) if (f.Known.Contains(m.Index)) Net.Send(m, true); if (dead) f.Known.Clear();
        }
        private static void ReadResult(Reader r, bool dead)
        {
            ushort id = (ushort)r.U16(), who = (ushort)r.U16(); float final = r.F32(1e6f); bool crit = r.Bool(); r.Pos(out var x, out var y, out var z); float yaw = r.Yaw8(); int weapon = r.I32(); float hp = r.Part(); bool buff = r.Bool(); r.End(); if (!foeBodies.TryGetValue(id, out var b) || b.Duck == null) { if (dead) goneEarly.Add(id); return; }
            Tally[dead ? 5 : 4]++; var h = b.Duck.Health; var d = new DamageInfo(Find(who)) { damageType = DamageTypes.realDamage, ignoreArmor = true, ignoreDifficulty = true, damageValue = Mathf.Max(0.1f, final), critRate = crit ? 1 : 0, critDamageFactor = 1, damageFactorToZombie = 1, damagePoint = new Vector3(x, y, z), damageNormal = Quaternion.Euler(0, yaw, 0) * Vector3.forward, fromWeaponItemID = weapon, isFromBuffOrEffect = buff, toDamageReceiver = b.Duck.mainDamageReceiver };
            Applying = true;
            try
            {
                h.SetInvincible(false); h.CurrentHealth = dead ? 0.01f : hp * h.MaxHealth + final + 1; if (dead) { foeBodies.Remove(id); b.Release(); } h.Hurt(d);   // 用原版流程播放受击、伤害数字、命中标记，并推进本人的击杀任务和经验
                if (!dead) { b.SetHealth(hp); b.HpHold = Net.Time + 0.15; }
            }
            finally { Applying = false; }
        }
        private static void ReadHitYou(Reader r)
        {
            ushort who = (ushort)r.U16(); var from = Find(who); var d = ReadDamage(r, from); r.End(); var me = LocalCoop.Scope.RealMain; if (!On || me == null || me.Dashing) return; Tally[3]++; Applying = true; try { me.mainDamageReceiver.Hurt(d); } finally { Applying = false; }
        }
        private static void ReadBuffYou(Reader r) { var from = Find((ushort)r.U16()); var b = BuffOf(r.I32()); r.End(); var me = LocalCoop.Scope.RealMain; if (!On || me == null || b == null) return; Applying = true; try { me.AddBuff(b, from); } finally { Applying = false; } }

        // ---- 开枪：每帧攒成一包 ----
        private struct Round { public ushort Who; public Vector3 At, Dir; public float Speed, Reach; }
        private static readonly List<Round> rounds = new List<Round>();
        public static void OnBullet(ItemAgent_Gun g, Projectile p)
        { if (!On || p == null || g.Holder == null || rounds.Count > 200) return; ushort who = Who(g.Holder); if (who == 0 || Body.Is(g.Holder)) return; var c = p.context; rounds.Add(new Round { Who = who, At = p.transform.position, Dir = c.direction, Speed = c.speed, Reach = c.distance }); }
        private static void FlushRounds()
        {
            if (rounds.Count == 0) return; if (Net.IsHost) foreach (var m in Net.Others) { if (m.Away || !m.Loaded) continue; SendRounds(m, rounds.Where(x => x.Who >= MateBase || foes.TryGetValue(x.Who, out var f) && f.Known.Contains(m.Index)).ToList()); } else SendRounds(null, rounds); rounds.Clear();
        }
        private static void SendRounds(Mate to, List<Round> all)
        {
            for (int at = 0; at < all.Count; at += 50)
            { int n = Mathf.Min(50, all.Count - at); Net.Begin(Msg.Shot).U8(n); for (int i = at; i < at + n; i++) { var s = all[i]; Net.W.U16(s.Who).Pos(s.At.x, s.At.y, s.At.z).Yaw(Mathf.Atan2(s.Dir.x, s.Dir.z) * Mathf.Rad2Deg).U8((int)(Mathf.Clamp(s.Dir.y, -1, 1) * 127) + 128).U8(Mathf.Clamp(Mathf.RoundToInt(s.Speed), 1, 255)).U8(Mathf.Clamp(Mathf.RoundToInt(s.Reach), 1, 255)); } if (to != null) Net.Send(to, false); else Net.ToHost(false); }
        }
        private static void ReadShots(Mate from, Reader r)
        {
            int n = r.U8(); if (n > 50) throw new BadPacket("子弹"); var fired = new HashSet<ushort>(); var relay = from != null ? new List<Round>() : null;
            for (int i = 0; i < n; i++)
            {
                var s = new Round { Who = (ushort)r.U16() }; r.Pos(out s.At.x, out s.At.y, out s.At.z); float yaw = r.Yaw(); float up = (r.U8() - 128) / 127f; s.Speed = r.U8(); s.Reach = r.U8(); s.Dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward * Mathf.Sqrt(Mathf.Max(0, 1 - up * up)) + Vector3.up * up;
                if (from != null) { if (s.Who != MateBase + from.Index) throw new BadPacket("冒充别人开枪"); if (IsDown(from)) continue; relay.Add(s); } if (!On) continue; var c = Find(s.Who); if (c == null || c == LocalCoop.Scope.RealMain) continue; Ghost(c, s, fired.Add(s.Who));
            }
            r.End(); if (relay != null && relay.Count > 0) foreach (var m in Net.Others) if (m != from && !m.Away && m.Loaded) SendRounds(m, relay);
        }
        private static readonly Action<ItemAgent_Gun> sound = AccessTools.MethodDelegate<Action<ItemAgent_Gun>>(AccessTools.Method(typeof(ItemAgent_Gun), "PostShootSound")), kick = AccessTools.MethodDelegate<Action<ItemAgent_Gun>>(AccessTools.Method(typeof(ItemAgent_Gun), "StartVisualRecoil"));
        /// <summary>播放别人的一发子弹：飞行、枪口火光、声音、后坐动画，没有伤害。</summary>
        private static void Ghost(CharacterMainControl c, Round s, bool first)
        {
            Tally[6]++; var gun = c.GetGun(); var set = gun != null ? gun.GunItemSetting : null; var pfb = set != null && set.bulletPfb != null ? set.bulletPfb : GameplayDataSettings.Prefabs.DefaultBullet; var at = gun != null && gun.muzzle != null && (gun.muzzle.position - s.At).magnitude < 1.5f ? gun.muzzle.position : s.At;
            var p = LevelManager.Instance.BulletPool.GetABullet(pfb); p.transform.position = at; p.transform.rotation = Quaternion.LookRotation(s.Dir); p.Init(new ProjectileContext { direction = s.Dir, speed = s.Speed, distance = s.Reach, team = c.Team, fromCharacter = c, realFromCharacter = c, fromWeaponItemID = HollowMark, damage = 0, ignoreHalfObsticle = true, element_Physics = 1 });
            if (!first || gun == null || !gun.gameObject.activeInHierarchy) return; sound(gun); kick(gun); if (set.muzzleFxPfb != null) UnityEngine.Object.Instantiate(set.muzzleFxPfb, gun.muzzle.position, gun.muzzle.rotation).transform.SetParent(gun.muzzle); c.TriggerShootEvent(gun);
            if (Net.IsHost) AIMainBrain.MakeSound(new AISound { fromCharacter = c, fromObject = c.gameObject, pos = at, soundType = SoundTypes.combatSound, fromTeam = c.Team, radius = gun.SoundRange });
        }

        // ---- 动作：1 近战挥砍，2 嘎一声，3 开始用东西，4 举雷蓄力，5 停下，7 开始搜箱（到 5 为止），8 开门，9 捡东西。3 和 4 带物品编号，其余为 0。6 是投出，只由 Msg.Throw 带 ----
        public static void OnAct(CharacterMainControl c, int kind, int item = 0) { if (!On || Body.Is(c)) return; ushort who = Who(c); if (who == 0) return; if (kind > 2 && who < MateBase) return; Net.Begin(Msg.Act).U16(who).U8(kind).I32(item); if (!Net.IsHost) Net.ToHost(true); else foreach (var m in Net.Others) if (!m.Away && m.Loaded && (who >= MateBase || foes[who].Known.Contains(m.Index))) Net.Send(m, true); }
        private static void ReadAct(Mate from, Reader r)
        {
            ushort who = (ushort)r.U16(); int kind = r.U8(), item = r.I32(); r.End(); if (kind < 1 || kind > 9 || kind == 6 || kind > 2 && who < MateBase) throw new BadPacket("动作"); if ((kind != 3 && kind != 4) || !Gear.Known(item)) item = 0; if (from != null) { if (who != MateBase + from.Index) throw new BadPacket("冒充别人"); if (!from.Talk.Take(Net.Time)) return; Net.Begin(Msg.Act).U16(who).U8(kind).I32(item); Net.ToAll(true, null, from); }
            var c = Find(who); if (!On || c == null || c == LocalCoop.Scope.RealMain) return;
            if (who >= MateBase && kind != 2) Pose(c, kind, item); if (kind > 2) return;
            if (kind == 1) { c.characterModel.ForcePlayAttackAnimation(); var w = c.GetMeleeWeapon(); if (w != null) { Duckov.AudioManager.Post("SFX/Combat/Melee/attack_" + w.SoundKey.ToLower(), c.gameObject); if (w.slashFx != null) UnityEngine.Object.Instantiate(w.slashFx, c.transform.position + c.modelRoot.forward * c.characterModel.attackFxZOffset + Vector3.up * 0.6f, Quaternion.LookRotation(c.modelRoot.forward)).transform.SetParent(c.transform); } }
            else { Duckov.AudioManager.Post("Char/Voice/PlayerQuak", c.gameObject); if (Net.IsHost) AIMainBrain.MakeSound(new AISound { fromCharacter = c, fromObject = c.gameObject, pos = c.transform.position, soundType = SoundTypes.unknowNoise, fromTeam = c.Team, radius = 15 }); }
        }

        /// <summary>自己正在用东西或举着雷的人，停下时才补一条 5。</summary>
        private static readonly HashSet<CharacterMainControl> busy = new HashSet<CharacterMainControl>();
        public static void OnUse(CharacterMainControl c, int kind, Item item) { if (!On || c == null || Body.Is(c) || Who(c) < MateBase) return; digging = null; busy.Add(c); OnAct(c, kind, item != null ? item.TypeID : 0); }
        public static void OnUseEnd(CharacterMainControl c) { if (c != null && busy.Remove(c)) OnAct(c, 5); }
        /// <summary>我正在翻的箱子。读条完了界面还开着也算在翻；关上、走开、倒地或箱子没了，补一条 5。</summary>
        private static InteractableLootbox digging;
        private static void OnTouch(InteractableBase it)
        {
            var c = LocalCoop.Scope.RealMain; if (!On || c == null || it == null || c.interactAction.InteractTarget != it) return; var box = it as InteractableLootbox; int kind = box != null ? it.GetComponentInParent<PetProxy>() != null ? 0 : 7 : it is InteractablePickup ? 9 : IsDoor(it) ? 8 : 0; if (kind == 0) return; digging = box; OnAct(c, kind);
        }
        private static bool IsDoor(InteractableBase it) { var d = it.GetComponentInParent<Door>(); if (d == null) d = it.GetComponentInChildren<Door>(); return d != null && d.Interact == it || UnityEngine.Object.FindObjectsOfType<Door>().Any(x => x.Interact == it); }
        private static void TickTouch()
        {
            if (digging is null) return; var c = LocalCoop.Scope.RealMain; var a = c.interactAction; if (digging != null && !MeDown && (a.Running && a.InteractingTarget == digging || Looking(digging.Inventory) && Flat(digging.transform.position - c.transform.position) < 3)) return; digging = null; OnAct(c, 5);
        }
        private static Action<CharacterMainControl, int, int> pose; private static double nextPose;
        /// <summary>皮肤包给替身摆动作：编号同上，6 是投出。没装皮肤包就跳过。</summary>
        private static void Pose(CharacterMainControl c, int kind, int item)
        {
            if (pose == null) { if (Net.Time < nextPose) return; nextPose = Net.Time + 30; var m = AccessTools.TypeByName("SkinShop.Puppet")?.GetMethod("Do", new[] { typeof(CharacterMainControl), typeof(int), typeof(int) }); if (m != null) pose = Delegate.CreateDelegate(typeof(Action<CharacterMainControl, int, int>), m, false) as Action<CharacterMainControl, int, int>; if (pose == null) return; }
            try { pose(c, kind, item); } catch (Exception e) { Debug.LogError("[NetCoop] 皮肤包摆动作出错: " + e); }
        }

        // ---- 投掷物：各处都有画面，爆炸只由投出的人触发 ----
        public static Skill_Grenade Throwing;
        public static void OnLaunch(Grenade g, Vector3 at, Vector3 v, CharacterMainControl from)
        {
            if (!On || Throwing == null || from == null || Body.Is(from) || Throwing.createPickup) return; ushort who = Who(from); if (who == 0) return; int item = Throwing.fromItem != null ? Throwing.fromItem.TypeID : 0; Net.Begin(Msg.Throw).U16(who).I32(item).Pos(at.x, at.y, at.z).F32(Fin(v.x)).F32(Fin(v.y)).F32(Fin(v.z)).F32(Fin(g.delayTime)); if (!Net.IsHost) Net.ToHost(true); else Net.ToAll(true);
        }
        private static void ReadThrow(Mate from, Reader r)
        {
            ushort who = (ushort)r.U16(); int item = r.I32(); r.Pos(out var x, out var y, out var z); var v = new Vector3(r.F32(100), r.F32(100), r.F32(100)); float delay = Mathf.Clamp(r.F32(600), 0, 600); r.End(); if (from != null) { if (who != MateBase + from.Index) throw new BadPacket("冒充别人"); if (!from.Talk.Take(Net.Time)) return; Net.Begin(Msg.Throw).U16(who).I32(item).Pos(x, y, z).F32(v.x).F32(v.y).F32(v.z).F32(delay); Net.ToAll(true, null, from); }
            var c = Find(who); if (!On || c == null) return; if (who >= MateBase && c != LocalCoop.Scope.RealMain) Pose(c, 6, Gear.Known(item) ? item : 0); var s = item != 0 ? Gear.Known(item) ? ItemAssetsCollection.GetPrefab(item).GetComponent<ItemSetting_Skill>()?.Skill as Skill_Grenade : null : c.characterPreset != null ? c.characterPreset.skillPfb as Skill_Grenade : null; if (s == null || s.grenadePfb == null) return;
            var g = UnityEngine.Object.Instantiate(s.grenadePfb, new Vector3(x, y, z), Quaternion.identity); g.damageInfo = s.damageInfo; g.damageInfo.fromCharacter = c; g.createExplosion = false; g.delayFromCollide = s.delayFromCollide; g.delayTime = delay; g.isLandmine = s.isLandmine; g.landmineTriggerRange = s.landmineTriggerRange; g.damageRange = 0; g.Launch(new Vector3(x, y, z), v, c, false); g.SetWeaponIdInfo(item);
        }
        /// <returns>假表示不执行原版爆炸。</returns>
        public static bool OnBlast(Vector3 at, float radius, DamageInfo d, ExplosionFxTypes fx, float shake, bool self)
        {
            if (!On || Applying || Hollow) return true; if (quiet) return false; if (Net.IsHost) { TellBlast(at, radius, fx, shake, null); return true; }
            if (d.fromCharacter != null && d.fromCharacter == LocalCoop.Scope.RealMain) { Net.Begin(Msg.Blast).Pos(at.x, at.y, at.z).F32(Fin(radius)).U8((int)fx).F32(Fin(shake)).Bool(self); Write(Net.W, d); Net.ToHost(true); }
            ShowBlast(at, radius, fx, shake); return false;
        }
        private static void ShowBlast(Vector3 at, float radius, ExplosionFxTypes fx, float shake) { bool was = Hollow; Hollow = true; try { LevelManager.Instance.ExplosionManager.CreateExplosion(at, radius, new DamageInfo(null), fx, shake); } finally { Hollow = was; } }
        private static void TellBlast(Vector3 at, float radius, ExplosionFxTypes fx, float shake, Mate except) { Net.Begin(Msg.Blast).Pos(at.x, at.y, at.z).F32(Fin(radius)).U8((int)fx).F32(Fin(shake)); Net.ToAll(true, null, except); }
        private static void ReadBlast(Mate from, Reader r)
        {
            r.Pos(out var x, out var y, out var z); float radius = Mathf.Clamp(r.F32(1000), 0, 30); int fx = r.U8(); if (!Enum.IsDefined(typeof(ExplosionFxTypes), fx)) throw new BadPacket("爆炸"); float shake = Mathf.Clamp(r.F32(1000), 0, 3); var at = new Vector3(x, y, z); if (from == null) { r.End(); if (On) ShowBlast(at, radius, (ExplosionFxTypes)fx, shake); return; }
            bool self = r.Bool(); var body = from.Body?.Duck; var d = ReadDamage(r, body); r.End(); if (!On || body == null || !from.Hits.Take(Net.Time) || d.damageValue > 20000 || Flat(at - body.transform.position) > 130) return; TellBlast(at, radius, (ExplosionFxTypes)fx, shake, from); LevelManager.Instance.ExplosionManager.CreateExplosionQuietly(at, radius, d, (ExplosionFxTypes)fx, shake, self);
        }
        /// <summary>房主替客机结算爆炸，已经通知过别人，不再重复通知。</summary>
        private static void CreateExplosionQuietly(this ExplosionManager m, Vector3 at, float radius, DamageInfo d, ExplosionFxTypes fx, float shake, bool self) { telling = true; try { m.CreateExplosion(at, radius, d, fx, shake, self); } finally { telling = false; } }
        private static bool telling;

        // ---- 可破坏物 ----
        private static Dictionary<int, HealthSimpleBase> props; private static readonly HashSet<int> broken = new HashSet<int>(); private static readonly MethodInfo die = AccessTools.Method(typeof(HealthSimpleBase), "Dead");
        private static int KeyOf(HealthSimpleBase h) { var v = h.transform.position * 10f; return ("Prop_" + new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z))).GetHashCode(); }
        private static HealthSimpleBase Prop(int key) { if (props == null) { props = new Dictionary<int, HealthSimpleBase>(); foreach (var h in UnityEngine.Object.FindObjectsOfType<HealthSimpleBase>(true)) props[KeyOf(h)] = h; } return props.TryGetValue(key, out var x) ? x : null; }
        /// <returns>假表示交给房主。</returns>
        public static bool OnPropHurt(HealthSimpleBase h, DamageInfo d)
        { if (!On || Applying) return true; if (Hollow) return false; if (Net.IsHost) return true; if (d.fromCharacter != null && d.fromCharacter == LocalCoop.Scope.RealMain) { Net.Begin(Msg.PropHit).I32(KeyOf(h)); Write(Net.W, d); Net.ToHost(true); } return false; }
        private static void ReadPropHit(Mate m, Reader r) { var h = Prop(r.I32()); var body = m.Body?.Duck; var d = ReadDamage(r, body); r.End(); if (!On || h == null || body == null || !h.gameObject.activeInHierarchy || !m.Hits.Take(Net.Time) || Flat(h.transform.position - body.transform.position) > 130 || d.damageValue > 20000) return; h.dmgReceiver.Hurt(d); }
        private static void HostProp(HealthSimpleBase h, DamageInfo d) { if (!On || !Net.IsHost) return; int k = KeyOf(h); if (!broken.Add(k)) return; Net.Begin(Msg.PropDead).Var(1).I32(k); Net.ToAll(true); }
        private static void ReadPropDead(Reader r)
        { int n = r.Count(5000); for (int i = 0; i < n; i++) { var h = Prop(r.I32()); if (h == null || !h.dmgReceiver.gameObject.activeSelf) continue; quiet = Applying = true; try { die.Invoke(h, new object[] { new DamageInfo(null) }); } catch (Exception e) { Debug.LogException(e); } finally { quiet = Applying = false; } } r.End(); }
        private static void SendProps(Mate m) { if (broken.Count == 0) return; Net.Begin(Msg.PropDead).Var((uint)broken.Count); foreach (var k in broken) Net.W.I32(k); Net.Send(m, true); }

        private static void ClearCombat() { digging = null; busy.Clear(); rounds.Clear(); props = null; broken.Clear(); buffs = null; Hollow = Applying = quiet = false; }
        public static void Hook() { Health.OnHurt += HostHurt; Health.OnDead += HostDead; HealthSimpleBase.OnSimpleHealthDead += HostProp; InteractableBase.OnInteractStartStaticEvent += OnTouch; }
        public static void Unhook() { Health.OnHurt -= HostHurt; Health.OnDead -= HostDead; HealthSimpleBase.OnSimpleHealthDead -= HostProp; InteractableBase.OnInteractStartStaticEvent -= OnTouch; }
        public static bool SkipTell => telling;
    }

    [HarmonyPatch(typeof(DamageReceiver), "Hurt")] internal static class HollowHurt { private static bool Prefix(ref bool __result) { if (!World.Hollow) return true; __result = false; return false; } }
    [HarmonyPatch(typeof(DamageReceiver), "AddBuff")] internal static class HollowBuff { private static bool Prefix(ref bool __result) { if (!World.Hollow) return true; __result = false; return false; } }
    [HarmonyPatch(typeof(CharacterMainControl), "AddBuff")] internal static class BuffGate { private static bool Prefix(CharacterMainControl __instance, Buff buffPrefab, CharacterMainControl fromWho) => !Net.Active || World.OnBuff(__instance, buffPrefab, fromWho); }
    [HarmonyPatch(typeof(HealthSimpleBase), "OnHurt")] internal static class PropGate { private static bool Prefix(HealthSimpleBase __instance, DamageInfo dmgInfo) => World.OnPropHurt(__instance, dmgInfo); }
    [HarmonyPatch(typeof(Projectile), "Update")] internal static class HollowBullet
    { private static void Prefix(Projectile __instance, out bool __state) { __state = World.Hollow; if (__instance.context.fromWeaponItemID == World.HollowMark) World.Hollow = true; } private static void Finalizer(bool __state) => World.Hollow = __state; }
    [HarmonyPatch(typeof(ItemAgent_Gun), "ShootOneBullet")] internal static class BulletWatch { private static void Prefix(ref Projectile ___projInst) => ___projInst = null; private static void Postfix(ItemAgent_Gun __instance, Projectile ___projInst) => World.OnBullet(__instance, ___projInst); }
    [HarmonyPatch(typeof(CA_Attack), "OnStart")] internal static class SlashWatch { private static void Postfix(CA_Attack __instance, bool __result) { if (__result) World.OnAct(__instance.characterController, 1); } }
    [HarmonyPatch(typeof(CA_UseItem), "OnStart")] internal static class UseWatch { private static void Postfix(CA_UseItem __instance, bool __result, Item ___item) { if (__result) World.OnUse(__instance.characterController, 3, ___item); } }
    [HarmonyPatch(typeof(CA_UseItem), "OnStop")] internal static class UseEndWatch { private static void Postfix(CA_UseItem __instance) => World.OnUseEnd(__instance.characterController); }
    [HarmonyPatch(typeof(CA_Skill), "OnStart")] internal static class AimWatch { private static void Postfix(CA_Skill __instance, bool __result, CharacterSkillKeeper ___currentRunningSkillKeeper) { if (__result && ___currentRunningSkillKeeper?.Skill is Skill_Grenade g && g.fromItem != null) World.OnUse(__instance.characterController, 4, g.fromItem); } }
    [HarmonyPatch(typeof(CA_Skill), "OnStop")] internal static class AimEndWatch { private static void Postfix(CA_Skill __instance) => World.OnUseEnd(__instance.characterController); }
    [HarmonyPatch(typeof(CharacterMainControl), "Quack")] internal static class QuackWatch { private static void Postfix(CharacterMainControl __instance) => World.OnAct(__instance, 2); }
    [HarmonyPatch(typeof(Skill_Grenade), "OnRelease")] internal static class ThrowWatch { private static void Prefix(Skill_Grenade __instance) => World.Throwing = __instance; private static void Finalizer() => World.Throwing = null; }
    [HarmonyPatch(typeof(Grenade), "Launch")] internal static class LaunchWatch { private static void Postfix(Grenade __instance, Vector3 startPoint, Vector3 velocity, CharacterMainControl fromCharacter) => World.OnLaunch(__instance, startPoint, velocity, fromCharacter); }
    [HarmonyPatch(typeof(ExplosionManager), "CreateExplosion")] internal static class BlastGate { private static bool Prefix(Vector3 center, float radius, DamageInfo dmgInfo, ExplosionFxTypes fxType, float shakeStrength, bool canHurtSelf) => World.SkipTell || World.OnBlast(center, radius, dmgInfo, fxType, shakeStrength, canHurtSelf); }
}
