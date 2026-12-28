using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace LocalCoop
{
    /// <summary>一名玩家。0 号是存档主角，1 到 3 号是额外角色。</summary>
    internal class Player
    {
        public int Index; public Gamepad Pad; public bool Ready;   // Pad 为空表示键鼠
        public bool Lost;                                          // 手柄断开
        public string PadName;
        public CharacterMainControl Duck;
        public Camera Cam;
        public InputManager Hands;                                 // 额外玩家专用：只存瞄准点和爆头标记，不启用
        public PadDriver Driver;
        public LootPanel Panel;
        public bool Downed; public float Revive, Glow; public bool WasInvincible;
        public bool Busy;                                          // 正在生成
        public Vector3 AimPoint, Shake;
        public bool IsMain => Index == 0;
        public bool Keyboard => Pad == null && !Lost;
        public Color Color => Ui.PlayerColor[Index];
        public string Name => Ui.L("玩家 ", "P") + (Index + 1);
        public bool Alive => Duck != null && !Downed && !Duck.Health.IsDead;
        /// <summary>正在自己的画面里用商店、任务这类界面。</summary>
        public bool InScreen => Screens.Confined && Screens.Owner == this;
        public bool PanelOpen => Panel != null && Panel.Open;
    }

    /// <summary>本局合作的总状态。没有从「本地多人」进入时 Active 为假，所有补丁直接放行。</summary>
    internal static class Coop
    {
        public static bool Active;
        public static readonly List<Player> Players = new List<Player>();
        private static LevelManager level;

        /// <summary>角色都在场，可以接管画面和输入。</summary>
        public static bool Live => Active && level != null && LevelManager.LevelInited && Players.Count > 1 && Players[0].Duck != null;
        /// <summary>规则由本机判定：倒地、撤离、敌人找谁。和 World.On 正好互补：在联机的局里归房主；只是连着房间、各在各的地方时，仍由本机管。</summary>
        public static bool Rules => Live && !NetCoop.World.On;
        /// <summary>还站着的人。</summary>
        public static IEnumerable<CharacterMainControl> Standing() { foreach (var p in Players) if (p.Alive) yield return p.Duck; }
        public static bool Raid => LevelManager.Instance != null && LevelManager.Instance.IsRaidMap;

        /// <summary>有占满整个屏幕的界面。缩在某人画面里的不算。</summary>
        public static bool FullScreenUi => GameManager.Paused || Duckov.UI.View.ActiveView != null && !Screens.Confined || Dialogues.DialogueUI.Active || CustomFaceUI.ActiveView != null || CameraMode.Active;
        /// <summary>所有人都要停下来看的界面：结算、对话。</summary>
        public static bool SharedUi => Duckov.UI.View.ActiveView is Duckov.UI.ClosureView || Dialogues.DialogueUI.Active;

        public static Player Of(CharacterMainControl c)
        {
            if (!Active || (object)c == null) return null;
            for (int i = 0; i < Players.Count; i++) if ((object)Players[i].Duck == (object)c) return Players[i];
            return null;
        }
        /// <summary>只认额外玩家。</summary>
        public static Player Extra(CharacterMainControl c) { var p = Of(c); return p != null && p.Index > 0 ? p : null; }

        public static void Begin(IEnumerable<Player> joined)
        {
            if (NetCoop.Net.Active) NetCoop.Net.Stop(null); End(); Players.AddRange(joined); for (int i = 0; i < Players.Count; i++) { Players[i].Index = i; Players[i].Driver = new PadDriver(Players[i]); }
            Active = Players.Count > 1; Devices.Claim();
            Debug.Log("[LocalCoop] 开始 " + Players.Count + " 人：" + string.Join("，", Players.Select(p => p.Name + "=" + (p.Pad != null ? p.Pad.displayName + "#" + p.Pad.deviceId : "键鼠"))));
        }

        public static void End()
        {
            Scope.Reset(); Leave(); Players.Clear(); if (Active) { Devices.Release(); PadPointer.Drop(); } Active = false; Gear.Forget();
        }

        /// <summary>离开关卡：画面和引用都清掉，玩家名单保留到下一张图。</summary>
        public static void Leave()
        {
            Search.Reset(); Screens.Reset(); PadPointer.Off(); Views.Clear(); Hud.Clear(); level = null;
            foreach (var p in Players) { if (p.Panel != null) p.Panel.Drop(); p.Panel = null; if (p.Hands != null) UnityEngine.Object.Destroy(p.Hands.gameObject); p.Hands = null; p.Duck = null; p.Cam = null; p.Downed = false; p.Revive = 0; p.Busy = false; }
        }

        public static void OnLevelReady() { if (Active) SpawnAll().Forget(); }

        private static async UniTaskVoid SpawnAll()
        {
            var lm = LevelManager.Instance; if (lm == null || lm.MainCharacter == null) return;
            Leave(); level = lm; Players[0].Duck = lm.MainCharacter;
            for (int i = 1; i < Players.Count; i++)
            {
                try { await Spawn(Players[i], lm); }
                catch (Exception e) { Debug.LogError("[LocalCoop] 玩家 " + (i + 1) + " 没能入场: " + e); }
                if (lm == null || !Active) return;
            }
            PackGrid.NewLevel(); Views.Build(); Hud.Build(); foreach (var p in Players) p.Panel = new LootPanel(p); Hud.MarkOnMap(); Screens.Source(Players[0]);
            Debug.Log("[LocalCoop] 全员入场");
        }

        private static async UniTask Spawn(Player p, LevelManager lm)
        {
            p.Busy = true; var main = lm.MainCharacter;
            var item = await Gear.Load(p); if (lm == null) { if (item != null) item.DestroyTree(); return; }
            var at = main.transform.position + Side(p.Index);
            var duck = await lm.CharacterCreator.CreateCharacter(item, Game.ModelPrefab(lm), at, main.transform.rotation);
            duck.name = "LocalCoop_P" + (p.Index + 1); SceneManager.MoveGameObjectToScene(duck.gameObject, main.gameObject.scene);
            p.Hands = new GameObject("LocalCoop_Hands" + p.Index) { hideFlags = HideFlags.DontSave }.AddComponent<InputManager>(); p.Hands.enabled = false; p.Hands.transform.SetParent(lm.transform); // 跟随关卡销毁
            p.Duck = duck; duck.SetTeam(Teams.player); duck.dropBoxOnDead = false;
            if (lm.IsBaseLevel) duck.DestroyItemsThatNeededToBeDestriedInBase();
            foreach (var s in duck.CharacterItem.Slots) if (s.Content != null) s.Content.Inspected = true;
            foreach (var i in duck.CharacterItem.Inventory) if (i != null) i.Inspected = true;
            var skill = lm.defaultSkill; if (skill != null) { var k = UnityEngine.Object.Instantiate(skill); k.transform.SetParent(duck.transform, false); duck.SetSkill(SkillTypes.characterSkill, k, k.gameObject); }
            if (LevelConfig.Instance != null) foreach (var b in LevelConfig.Instance.startBuffPrefabs) if (b != null) duck.AddBuff(b);
            if (duck.characterModel != null && duck.characterModel.CustomFace != null) duck.characterModel.CustomFace.LoadFromData(lm.CustomFaceManager.LoadMainCharacterSetting());
            duck.Health.showHealthBar = false; duck.Health.SetHealth(lm.IsBaseLevel ? duck.Health.MaxHealth : Gear.HealthOf(p, duck.Health.MaxHealth));
            if (duck.CurrentEnergy <= 0) duck.CurrentEnergy = duck.MaxEnergy; if (duck.CurrentWater <= 0) duck.CurrentWater = duck.MaxWater;
            using (Scope.As(p)) duck.SwitchToFirstAvailableWeapon();
            duck.SetPosition(Ground(at, main.transform.position)); p.Busy = false;
            Debug.Log("[LocalCoop] " + p.Name + " 入场，血量 " + duck.Health.CurrentHealth + "/" + duck.Health.MaxHealth + "，枪 " + (duck.PrimWeaponSlot()?.Content != null ? duck.PrimWeaponSlot().Content.DisplayName : "无"));
        }

        public static Vector3 Side(int i) => Quaternion.Euler(0, 90 + 120 * (i - 1), 0) * Vector3.forward * 1.1f;
        /// <summary>旁边是墙就退回主角脚下。</summary>
        public static Vector3 Ground(Vector3 want, Vector3 safe)
        {
            var d = want - safe; var mask = (int)GameplayDataSettings.Layers.wallLayerMask;
            if (Physics.SphereCast(safe + Vector3.up * 0.8f, 0.3f, d.normalized, out _, d.magnitude + 0.2f, mask, QueryTriggerInteraction.Ignore)) return safe;
            return Physics.Raycast(want + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, GameplayDataSettings.Layers.groundLayerMask, QueryTriggerInteraction.Ignore) ? hit.point : safe;
        }

        /// <summary>主角被传送或换子场景时，所有人一起走。</summary>
        public static void Gather(Vector3 pos)
        { for (int i = 1; i < Players.Count; i++) { var d = Players[i].Duck; if (d != null) d.SetPosition(Ground(pos + Side(i), pos)); } }

        public static float NearestSqr(Vector3 pos)
        { float m = float.MaxValue; foreach (var p in Players) if (p.Duck != null) m = Mathf.Min(m, (p.Duck.transform.position - pos).sqrMagnitude); return m; }
    }

    /// <summary>游戏私有成员。名字对不上时启动就会报错，不会悄悄失效。</summary>
    internal static class Game
    {
        public static readonly AccessTools.FieldRef<LevelManager, CharacterMainControl> Main = AccessTools.FieldRefAccess<LevelManager, CharacterMainControl>("mainCharacter");
        public static readonly AccessTools.FieldRef<LevelManager, CharacterMainControl> Controlling = AccessTools.FieldRefAccess<LevelManager, CharacterMainControl>("controllingCharacter");
        public static readonly AccessTools.FieldRef<LevelManager, InputManager> Hands = AccessTools.FieldRefAccess<LevelManager, InputManager>("inputManager");
        public static readonly AccessTools.FieldRef<LevelManager, CharacterModel> ModelPrefab = AccessTools.FieldRefAccess<LevelManager, CharacterModel>("characterModel");
        public static readonly AccessTools.FieldRef<InputManager, Vector3> AimPoint = AccessTools.FieldRefAccess<InputManager, Vector3>("inputAimPoint");
        public static readonly AccessTools.FieldRef<InputManager, bool> AimHead = AccessTools.FieldRefAccess<InputManager, bool>("aimingEnemyHead");
        public static readonly AccessTools.FieldRef<InputManager, bool> TriggerHeld = AccessTools.FieldRefAccess<InputManager, bool>("triggerInput");
        public static readonly AccessTools.FieldRef<InputManager, int> InputCool = AccessTools.FieldRefAccess<InputManager, int>("inputActiveCoolCounter");
        public static readonly AccessTools.FieldRef<GameCamera, float> OffX = AccessTools.FieldRefAccess<GameCamera, float>("offsetFromTargetX");
        public static readonly AccessTools.FieldRef<GameCamera, float> OffZ = AccessTools.FieldRefAccess<GameCamera, float>("offsetFromTargetZ");
        public static readonly AccessTools.FieldRef<GameCamera, float> MaxOff = AccessTools.FieldRefAccess<GameCamera, float>("maxAimOffset");
        public static readonly AccessTools.FieldRef<GameCamera, float> OffFactor = AccessTools.FieldRefAccess<GameCamera, float>("aimOffsetDistanceFactor");
        public static readonly AccessTools.FieldRef<SetActiveByPlayerDistance, List<GameObject>> Nearby = AccessTools.FieldRefAccess<SetActiveByPlayerDistance, List<GameObject>>("cachedListRef");
    }

    /// <summary>
    /// 游戏代码到处用「主角」判断玩家。处理额外玩家的一段同步代码时，临时把关卡里的主角换成该玩家，
    /// 这段代码里的换弹、负重、饥渴、互动、拾取就都按真正的玩家来算；出了这段立刻换回。
    /// </summary>
    internal static class Scope
    {
        private static Player now; private static LevelManager lm; private static CharacterMainControl main, ctrl; private static InputManager hands;
        public static Player Now => now;

        public static bool Enter(Player p, out Player before)
        {
            before = now; if (p == now || p == null || p.Index == 0 && now == null) return false;
            var l = LevelManager.Instance; if (l == null || p.Duck == null) return false;
            if (now == null) { lm = l; main = Game.Main(l); ctrl = Game.Controlling(l); hands = Game.Hands(l); }
            Set(p); return true;
        }
        private static void Set(Player p)
        {
            now = p == null || p.Index == 0 ? null : p; if (lm == null) { now = null; return; }
            Game.Main(lm) = now == null ? main : p.Duck; Game.Controlling(lm) = now == null ? ctrl : p.Duck; Game.Hands(lm) = now == null ? hands : p.Hands;
        }
        public static void Exit(Player before) => Set(before);
        public static void Reset() { if (now != null) Set(null); lm = null; pins = 0; }
        private static int pins;
        /// <summary>当前这段代码已经明确是替谁执行的。</summary>
        public static bool Pinned => pins > 0;

        public static CharacterMainControl RealMain => now != null ? main : CharacterMainControl.Main;

        public readonly struct Token : IDisposable { private readonly Player back; private readonly bool did, pin; public Token(Player b, bool d) { back = b; did = d; pin = true; pins++; } public void Dispose() { if (did) Exit(back); if (pin && pins > 0) pins--; } }
        public static Token As(Player p) { bool d = Enter(p, out var b); return new Token(b, d); }
        /// <summary>在额外玩家的代码里临时回到真正的主角，用于存档。</summary>
        public static Token Real() { var b = now; if (b == null) return new Token(null, false); Set(null); return new Token(b, true); }
    }
}
