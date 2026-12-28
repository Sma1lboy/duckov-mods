using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using HarmonyLib;
using NetCoop.Core;
using UnityEngine;

namespace NetCoop
{
    /// <summary>倒地和救援，规则和本地多人一样：血量见底先倒地，队友按住互动 3.5 秒扶起，全员倒地才算失败。</summary>
    internal static partial class World
    {
        public const float ReviveTime = 3.5f, Reach = 1.9f; public static bool MeDown, Losing; private static bool falling, wasInvincible; private static GameObject block; private static double nextHelp;
        private sealed class Aid { public Mate By; public double Last; public float Part; } private static readonly Dictionary<int, Aid> aids = new Dictionary<int, Aid>();
        /// <summary>界面用：被扶的人和进度。</summary>
        public static readonly Dictionary<int, (int by, float part, double at)> Progress = new Dictionary<int, (int, float, double)>(); /// <summary>测试用：当作一直按着互动。</summary>
        public static bool ForceHelp;

        public static bool IsDown(Mate m) => m.Me ? MeDown || Losing : (m.Doing & (Doing.Down | Doing.Dead)) != 0;
        private static bool Here(Mate m) => m.Me || !m.Away && m.Loaded;

        /// <returns>真表示不死，改为倒地。</returns>
        public static bool Catch(Health h) { if (!On || Losing || h.IsDead || !h.IsMainCharacterHealth || !Net.Others.Any(Here)) return false; falling = true; return true; }

        private static void Fall()
        {
            falling = false; if (MeDown) return; var c = LocalCoop.Scope.RealMain; MeDown = true; Net.extra |= Doing.Down; wasInvincible = c.Health.Invincible; c.Health.SetInvincible(true); c.Health.SetHealth(1); if (View.ActiveView != null) View.ActiveView.Close();
            if (c.CurrentAction != null && c.CurrentAction.Running) c.CurrentAction.StopAction(); c.StoreHoldWeaponBeforeUse(); c.ChangeHoldItem(null); c.SetMoveInput(Vector3.zero); c.SetRunInput(false); c.mainDamageReceiver.gameObject.SetActive(false); c.characterModel.transform.localRotation = Quaternion.Euler(0, 0, 82); Ignore(c);
            block = new GameObject("NetCoop_Down"); InputManager.DisableInput(block); NotificationText.Push(Ui.L("你倒下了，等队友来扶", "You're down. Wait for a teammate")); Net.Log("自己倒地");
        }
        private static void GetUp(float part)
        {
            if (!MeDown) return; MeDown = false; Net.extra &= ~Doing.Down; var c = LocalCoop.Scope.RealMain; if (block != null) { InputManager.ActiveInput(block); Object.Destroy(block); block = null; } if (c == null) return;
            c.Health.SetInvincible(wasInvincible); c.Health.SetHealth(Mathf.Max(1, c.Health.MaxHealth * part)); c.mainDamageReceiver.gameObject.SetActive(true); c.characterModel.transform.localRotation = Quaternion.identity; c.SwitchToWeaponBeforeUse(); Net.Log("自己被扶起");
        }
        /// <summary>敌人放过倒地的人。</summary>
        private static void Ignore(CharacterMainControl c)
        { if (!Net.IsHost || c == null) return; foreach (var f in foes.Values) { var ai = f.Duck != null ? f.Duck.aiCharacterController : null; if (ai == null) continue; if (ai.searchedEnemy == c.mainDamageReceiver) ai.searchedEnemy = null; if (ai.aimTarget != null && ai.aimTarget.gameObject == c.mainDamageReceiver.gameObject) ai.aimTarget = null; } }

        /// <summary>脚边倒地的队友。</summary>
        public static Mate Reachable()
        { if (!On || MeDown || Losing) return null; var me = LocalCoop.Scope.RealMain.transform.position; Mate best = null; float d = Reach * Reach; foreach (var m in Net.Others) { if (!Here(m) || !IsDown(m) || m.Body?.Duck == null) continue; float s = (m.Body.Duck.transform.position - me).sqrMagnitude; if (s < d) { d = s; best = m; } } return best; }

        private static void TickDown()
        {
            if (falling) Fall(); if (!On) return; double now = Net.Time;
            if (now > nextHelp) { nextHelp = now + 0.15; var t = Reachable(); if (t != null && (ForceHelp || Pressing())) { if (Net.IsHost) Helped(Net.Me, t); else { Net.Begin(Msg.Help).U8(t.Index); Net.ToHost(false); } } }
            if (!Net.IsHost) return;
            foreach (var m in Net.Others) { bool d = IsDown(m); if (d && downSeen.Add(m.Index)) { Ignore(m.Body?.Duck); NotificationText.Push(m.Name + Ui.L(" 倒下了", " is down")); } else if (!d) downSeen.Remove(m.Index); }
            foreach (var p in aids.ToList())
            {
                var t = Net.Get(p.Key); if (t == null || !IsDown(t) || p.Value.Part <= 0 && now - p.Value.Last > 1) { aids.Remove(p.Key); continue; } bool on = now - p.Value.Last < 0.5; p.Value.Part = Mathf.Max(0, p.Value.Part + (on ? Time.deltaTime / ReviveTime : -Time.deltaTime * 0.5f));
                Progress[t.Index] = (p.Value.By.Index, p.Value.Part, now); if (p.Value.Part >= 1) { aids.Remove(p.Key); Net.Begin(Msg.Raise).U8(t.Index).U8(p.Value.By.Index); Net.ToAll(true); Net.Log(p.Value.By.Name + " 扶起了 " + t.Name); if (t.Me) GetUp(0.35f); else t.Doing &= ~Doing.Down; continue; }
                if (now > nextAid) { Net.Begin(Msg.Down).U8(t.Index).U8(p.Value.By.Index).Part(p.Value.Part); Net.ToAll(false); }
            }
            if (now > nextAid) nextAid = now + 0.15; if (!Losing && Net.Others.Any(Here) && Net.Mates.Where(Here).All(IsDown)) { Net.Begin(Msg.Lost); Net.ToAll(true); Lose(); }
        }
        private static double nextAid; private static readonly HashSet<int> downSeen = new HashSet<int>(); private static UnityEngine.InputSystem.InputAction interact;
        private static bool Pressing() { if (interact == null) interact = GameManager.MainPlayerInput.actions.FindAction("Interact"); return interact != null && interact.IsPressed() && View.ActiveView == null; }

        private static void Helped(Mate by, Mate target)
        {
            if (!IsDown(target) || IsDown(by) || by == target) return; var a = by.Duck; var b = target.Duck; if (a == null || b == null || (a.transform.position - b.transform.position).magnitude > Reach + 1.2f) return;
            if (!aids.TryGetValue(target.Index, out var x)) aids[target.Index] = x = new Aid(); x.By = by; x.Last = Net.Time;
        }
        private static void ReadHelp(Mate m, Reader r) { var t = Net.Get(r.U8()); r.End(); if (t != null && On) Helped(m, t); }
        private static void ReadRaise(Reader r) { int who = r.U8(), by = r.U8(); r.End(); Progress.Remove(who); if (Net.Me.Index == who) GetUp(0.35f); else { var m = Net.Get(who); if (m != null) m.Doing &= ~Doing.Down; } }

        /// <summary>全员倒地：每个人在自己机器上走原版的死亡流程，掉落和结算都写进各自的存档。</summary>
        private static void Lose()
        {
            if (Losing) return; Net.Log("全员倒地，这局失败"); var c = LocalCoop.Scope.RealMain; bool was = MeDown; Losing = true; if (was) { MeDown = false; if (block != null) { InputManager.ActiveInput(block); Object.Destroy(block); block = null; } } if (c == null) return;
            var h = c.Health; h.SetInvincible(false); c.mainDamageReceiver.gameObject.SetActive(true); Applying = true; try { h.Hurt(new DamageInfo(null) { damageValue = 99999, ignoreArmor = true, ignoreDifficulty = true, damagePoint = c.transform.position }); } finally { Applying = false; }
        }
        private static void ClearDown() { if (block != null) { InputManager.ActiveInput(block); Object.Destroy(block); block = null; } MeDown = Losing = falling = false; Net.extra = Doing.None; aids.Clear(); Progress.Clear(); downSeen.Clear(); }
    }

    /// <summary>脚边有倒地的队友时，互动键用来救人。</summary>
}
