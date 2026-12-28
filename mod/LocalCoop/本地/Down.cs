using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LocalCoop
{
    /// <summary>倒地和救援：血量见底先倒地，队友按住互动扶起；全员倒地才算这局失败。</summary>
    internal static class Down
    {
        public const float ReviveTime = 3.5f, Reach = 1.9f;
        private static bool losing; private static GameObject block; private static readonly HashSet<Player> pending = new HashSet<Player>(), helping = new HashSet<Player>();

        public static void Reset() { losing = false; pending.Clear(); helping.Clear(); if (block != null) Object.Destroy(block); block = null; }

        /// <summary>血量要归零时调用。返回真表示拦下，改为倒地。</summary>
        public static bool Catch(Health h)
        {
            if (losing || !Coop.Rules || !Coop.Raid || h.IsDead) return false; var p = Coop.Of(h.TryGetCharacter()); if (p == null) return false; pending.Add(p); return true;
        }

        public static void Tick(bool allowed)
        {
            if (!Coop.Rules) return;
            if (pending.Count > 0) { foreach (var p in pending.ToList()) if (!p.Downed && p.Duck != null) Fall(p); pending.Clear(); }
            if (!allowed) return; helping.Clear();
            foreach (var d in Coop.Players)
            {
                if (!d.Downed || d.Duck == null) continue; Player by = null;
                foreach (var q in Coop.Players) if (q.Alive && Near(q, d) && Holding(q) && !q.PanelOpen) { by = q; break; }
                if (by != null) { helping.Add(by); d.Revive += Time.deltaTime / ReviveTime; if (d.Revive >= 1f) Raise(d, 0.35f); } else d.Revive = Mathf.Max(0, d.Revive - Time.deltaTime * 0.5f);
            }
            if (!losing && Coop.Raid && Coop.Players.Where(p => p.Duck != null).All(p => p.Downed || p.Duck.Health.IsDead)) Lose();
        }
        public static bool Helping(Player p) => helping.Contains(p);
        private static bool Near(Player a, Player b) => (a.Duck.transform.position - b.Duck.transform.position).sqrMagnitude < Reach * Reach;
        private static bool Holding(Player p) { if (p.Pad != null) return p.Pad.buttonSouth.isPressed; var a = GameManager.MainPlayerInput.actions.FindAction("Interact"); return a != null && a.IsPressed(); }
        public static Player Reachable(Player p) { foreach (var d in Coop.Players) if (d.Downed && d.Duck != null && d != p && p.Alive && Near(p, d)) return d; return null; }
        /// <summary>脚边有倒地的队友时，互动键用来救人。</summary>
        public static bool TryRevive(Player p) => Reachable(p) != null;

        private static void Fall(Player p)
        {
            p.Downed = true; p.Revive = 0; var c = p.Duck; p.Panel?.Close(); Screens.Quit(p); p.WasInvincible = c.Health.Invincible; c.Health.SetInvincible(true); c.Health.SetHealth(1f);
            using (Scope.As(p)) { if (c.CurrentAction != null && c.CurrentAction.Running) c.CurrentAction.StopAction(); c.StoreHoldWeaponBeforeUse(); c.ChangeHoldItem(null); c.SetMoveInput(Vector3.zero); c.SetRunInput(false); }
            c.mainDamageReceiver.gameObject.SetActive(false); if (c.characterModel != null) c.characterModel.transform.localRotation = Quaternion.Euler(0, 0, 82);
            // 敌人放过倒地的人
            foreach (var ai in Object.FindObjectsOfType<AICharacterController>()) { if (ai.searchedEnemy == c.mainDamageReceiver) ai.searchedEnemy = null; if (ai.aimTarget != null && ai.aimTarget.gameObject == c.mainDamageReceiver.gameObject) ai.aimTarget = null; }
            if (p.IsMain) { block = new GameObject("LocalCoop_Down"); InputManager.DisableInput(block); }
            foreach (var q in Coop.Players) Hud.Say(q, q == p ? Ui.L("你倒下了，等队友来扶", "You're down. Wait for a teammate") : p.Name + Ui.L(" 倒下了", " is down"));
            Debug.Log("[LocalCoop] " + p.Name + " 倒地");
        }

        public static void Raise(Player p, float part)
        {
            if (!p.Downed) return; p.Downed = false; p.Revive = 0; var c = p.Duck; if (c == null) return; c.Health.SetInvincible(p.WasInvincible); c.Health.SetHealth(Mathf.Max(1f, c.Health.MaxHealth * part)); c.mainDamageReceiver.gameObject.SetActive(true);
            if (c.characterModel != null) c.characterModel.transform.localRotation = Quaternion.identity; using (Scope.As(p)) c.SwitchToWeaponBeforeUse();
            if (p.IsMain && block != null) { InputManager.ActiveInput(block); Object.Destroy(block); block = null; }
            Debug.Log("[LocalCoop] " + p.Name + " 被扶起，血量 " + c.Health.CurrentHealth);
        }

        /// <summary>全员倒地：队友的东西掉在原地，再让主角走原版的死亡流程。</summary>
        private static void Lose()
        {
            losing = true; Gear.MarkLost(); Debug.Log("[LocalCoop] 全员倒地，这局失败");
            foreach (var p in Coop.Players) if (p.Index > 0 && p.Duck != null) p.Duck.DropAllItems();
            var m = Coop.Players[0]; var h = m.Duck.Health; h.SetInvincible(false); var d = new DamageInfo(null) { damageValue = 99999f, ignoreArmor = true, ignoreDifficulty = true, damagePoint = m.Duck.transform.position }; h.Hurt(d);
        }
    }

    /// <summary>
    /// 只留给玩家 1 的三样，其余（商店、任务、工作台、建造、天赋……）谁都能用。
    /// 捏脸改的是存档主角的脸，小游戏机读键盘并搬动主角，载具只认主角，新手礼包是存档的一次性物品。
    /// </summary>
    internal static class Rules
    {
        private static readonly string[] onlyMain = { "Interact_CustomFace", "GamingConsole", "InteractableVehicle", "ItemStarterkit" };
        public static bool CanUse(InteractableBase t) { for (var k = t.GetType(); k != null && k != typeof(InteractableBase); k = k.BaseType) if (onlyMain.Contains(k.Name)) return false; return true; }
    }
}
