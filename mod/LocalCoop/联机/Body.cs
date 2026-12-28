using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Utilities;
using ECM2;
using HarmonyLib;
using ItemStatsSystem;
using NetCoop.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NetCoop
{
    [Flags] internal enum Doing : ushort { None = 0, Moving = 1, Running = 2, Aiming = 4, Dashing = 8, Reloading = 16, Firing = 32, Down = 64, Dead = 128, Swimming = 256, Busy = 512, Hidden = 1024, Light = 2048 }

    /// <summary>
    /// 替身：别人控制的角色在本机的身体。有完整的模型、装备和受击体，但移动、动作、消耗都不在本机算，
    /// 只按收到的状态摆放。
    /// </summary>
    internal sealed class Body
    {
        private static readonly Dictionary<CharacterMainControl, Body> all = new Dictionary<CharacterMainControl, Body>();
        public static Body Of(CharacterMainControl c) => (object)c != null && all.TryGetValue(c, out var b) ? b : null;
        public static bool Is(CharacterMainControl c) => (object)c != null && all.Count > 0 && all.ContainsKey(c);
        public static IEnumerable<Body> All => all.Values;

        public CharacterMainControl Duck; public Mate Mate; public ushort Foe = 0; public readonly Timeline Line = new Timeline(); public RemoteClock Clock = new RemoteClock();
        public Doing Now; public Vector3 AimAt; public Vector2 Speed; public float Hp = 1, MaxHp = 100; public double HpHold; private bool dashing, reloading, down; private int held = 255; private readonly Dictionary<string, byte[]> worn = new Dictionary<string, byte[]>();
        private CharacterMovement mover;

        private static readonly AccessTools.FieldRef<Movement, CharacterMovement> Mover = AccessTools.FieldRefAccess<Movement, CharacterMovement>("characterMovement");
        private static readonly AccessTools.FieldRef<Movement, bool> Running = AccessTools.FieldRefAccess<Movement, bool>("running"), Moving = AccessTools.FieldRefAccess<Movement, bool>("moving");
        private static readonly AccessTools.FieldRef<Movement, Vector3> Heading = AccessTools.FieldRefAccess<Movement, Vector3>("currentMoveDirectionXZ");
        private static readonly AccessTools.FieldRef<CharacterActionBase, bool> ActionOn = AccessTools.FieldRefAccess<CharacterActionBase, bool>("running");
        private static readonly AccessTools.FieldRef<LevelManager, CharacterModel> ModelPrefab = AccessTools.FieldRefAccess<LevelManager, CharacterModel>("characterModel");
        private static readonly AccessTools.FieldRef<ItemAgent_Gun, ItemAgent_Gun.GunStates> GunState = AccessTools.FieldRefAccess<ItemAgent_Gun, ItemAgent_Gun.GunStates>("gunState");
        private static readonly Action<ItemAgent_Gun> recoil = AccessTools.MethodDelegate<Action<ItemAgent_Gun>>(AccessTools.Method(typeof(ItemAgent_Gun), "UpdateVisualRecoil"));

        /// <summary>给队友造一个身体。</summary>
        public static async UniTask<Body> ForMate(Mate m, Vector3 at, float yaw)
        {
            var lm = LevelManager.Instance; var item = ItemAssetsCollection.InstantiateSync(GameplayDataSettings.ItemAssets.DefaultCharacterItemTypeID); var b = new Body { Mate = m, MaxHp = m.MaxHp };
            b.Dress(item, m.Look); var duck = await lm.CharacterCreator.CreateCharacter(item, ModelPrefab(lm), at, Quaternion.identity); if (duck == null) return null;
            if (lm == null || LevelManager.Instance != lm) { UnityEngine.Object.Destroy(duck.gameObject); return null; }
            duck.name = "NetCoop_" + m.Index; if (lm.gameObject.scene.isLoaded) SceneManager.MoveGameObjectToScene(duck.gameObject, lm.gameObject.scene); duck.SetTeam(Teams.player); duck.dropBoxOnDead = false; b.Bind(duck, yaw);
            if (duck.characterModel.CustomFace != null && m.Face != null && CustomFaceSettingData.JsonToData(m.Face, out var face)) try { duck.characterModel.CustomFace.LoadFromData(face); } catch (Exception e) { Debug.LogWarning("[NetCoop] " + m.Name + " 的外观读不了: " + e.Message); }
            b.Hold(m.Held); return b;
        }

        public void Bind(CharacterMainControl duck, float yaw)
        { Duck = duck; mover = Mover(duck.movementControl); all[duck] = this; duck.modelRoot.rotation = Quaternion.Euler(0, yaw, 0); SetMax(MaxHp); }

        public void SetMax(float max) { MaxHp = max; if (Duck == null || Duck.CharacterItem == null) return; var s = Duck.CharacterItem.GetStat("MaxHealth".GetHashCode()); if (s != null && Mathf.Abs(Duck.Health.MaxHealth - max) > 0.5f) s.BaseValue += max - Duck.Health.MaxHealth; }

        /// <summary>换上收到的装备，只动变了的插槽。</summary>
        public void Dress(Item body, ItemNode look)
        {
            if (look == null || body == null) return; var want = look.Slots.ToDictionary(s => s.Key, s => s.Value);
            foreach (var slot in body.Slots.ToList())
            {
                want.TryGetValue(slot.Key, out var n); var sig = n != null ? Gear.Pack(n) : null; worn.TryGetValue(slot.Key, out var old); if (sig == null ? old == null : old != null && sig.SequenceEqual(old)) continue;
                if (slot.Content != null) { var x = slot.Unplug(); if (x != null) x.DestroyTree(); } worn.Remove(slot.Key); if (n == null) continue; var made = Gear.Make(n); if (slot.Plug(made, out _)) worn[slot.Key] = sig; else made.DestroyTree();
            }
        }
        public void Restyle(ItemNode look, int hold) { if (Duck == null) return; int h = held; Dress(Duck.CharacterItem, look); held = -99; Hold(hold == 255 ? h == 255 ? 255 : hold : hold); }

        /// <summary>手上拿什么：0 主武器，1 副武器，2 近战，255 空手。</summary>
        public void Hold(int h)
        {
            if (h == held || Duck == null) return; held = h; var c = Duck; var item = h == 0 ? c.PrimWeaponSlot()?.Content : h == 1 ? c.SecWeaponSlot()?.Content : h == 2 ? c.MeleeWeaponSlot()?.Content : null;
            if (c.CurrentHoldItemAgent != null ? c.CurrentHoldItemAgent.Item != item : item != null) c.agentHolder.ChangeHoldItem(item);
        }
        public static int HeldBy(CharacterMainControl c)
        { var a = c.CurrentHoldItemAgent; if (a == null || a.Item == null) return 255; return a.Item == c.PrimWeaponSlot()?.Content ? 0 : a.Item == c.SecWeaponSlot()?.Content ? 1 : a.Item == c.MeleeWeaponSlot()?.Content ? 2 : 255; }

        /// <summary>每帧按时间轴摆好位置、朝向和动画参数。</summary>
        public void Tick(float dt)
        {
            if (Duck == null || !Clock.Ready || !Line.Sample(Clock.ShowAt(Net.Time), dt, out var p, out var vx, out var vz)) return; Speed = new Vector2(vx, vz);
            // 不能每帧用 mover.SetPosition：它会把整个物体关掉再打开，身上所有组件的 Update 就永远轮不到（枪不显示、没有脚步和枪声、迷雾藏不住敌人）
            var at = new Vector3(p.X, p.Y, p.Z); mover.rigidbody.position = at; mover.transform.position = at; mover.velocity = new Vector3(vx, 0, vz); Duck.modelRoot.rotation = Quaternion.Euler(0, p.Yaw, 0); var mv = Duck.movementControl;
            bool go = Speed.sqrMagnitude > 0.04f; Moving(mv) = go; Running(mv) = go && (Now & Doing.Running) != 0; if (go) Heading(mv) = new Vector3(vx, 0, vz).normalized; Duck.SetAimPoint(AimAt); Duck.SetAdsInput((Now & Doing.Aiming) != 0);
            Flag(ref dashing, Doing.Dashing, on => { if (Duck.dashAction != null) { Duck.dashAction.characterController = Duck; ActionOn(Duck.dashAction) = on; } });
            Flag(ref reloading, Doing.Reloading, on => { var g = Duck.GetGun(); if (g != null) GunState(g) = on ? ItemAgent_Gun.GunStates.reloading : ItemAgent_Gun.GunStates.ready; });
            Flag(ref down, Doing.Down, on => { if (Duck.characterModel != null) Duck.characterModel.transform.localRotation = on ? Quaternion.Euler(0, 0, 82) : Quaternion.identity; Duck.mainDamageReceiver.gameObject.SetActive(!on); });
        }
        private void Flag(ref bool was, Doing bit, Action<bool> set) { bool on = (Now & bit) != 0; if (on != was) { was = on; set(on); } }
        public static void GunTick(ItemAgent_Gun g) => recoil(g);

        public void SetHealth(float part) { Hp = part; if (Duck != null && !Duck.Health.IsDead) Duck.Health.SetHealth(Mathf.Max(0.01f, part * Duck.Health.MaxHealth)); }

        /// <summary>不再当替身，交还给原版（死亡时用）。</summary>
        public void Release() { if ((object)Duck != null) all.Remove(Duck); }
        public void Remove() { if ((object)Duck != null) all.Remove(Duck); if (Duck != null) UnityEngine.Object.Destroy(Duck.gameObject); Duck = null; }
        public static void Clear() { foreach (var b in all.Values.ToList()) b.Remove(); all.Clear(); }
        /// <summary>场景已经卸掉的身体。</summary>
        public static void Sweep() { foreach (var k in all.Where(p => p.Key == null).Select(p => p.Key).ToList()) all.Remove(k); }
    }

    // ---- 替身不跑原版的更新 ----
}
