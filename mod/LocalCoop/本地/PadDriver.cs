using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.ItemUsage;
using Duckov.Utilities;
using ItemStatsSystem;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LocalCoop
{
    /// <summary>
    /// 一把手柄操作一名角色。
    /// 左摇杆移动，右摇杆瞄准，RT 开火，LT 瞄准，A 互动，B 翻滚，X 换弹，Y 换武器，
    /// LB 快速治疗，RB 近战，按下左摇杆奔跑，按下右摇杆夜视，十字键：上背包，下叫一声，左右切换互动项或弹药。
    /// </summary>
    internal class PadDriver
    {
        private readonly Player p; private bool run, trigger; private Vector3 look = Vector3.forward; private float push, kick, kickBack, holdUntil;
        private static readonly Collider[] near = new Collider[48];
        public Vector2 Stick { get; private set; }                 // 右摇杆，镜头偏移用
        public CharacterMainControl Target { get; private set; }   // 辅助瞄准锁到的敌人
        public PadDriver(Player p) { this.p = p; }

        public void Kick(float h) { kick = Mathf.Clamp(kick + h * 0.02f, -9f, 9f); }

        public void Tick(bool allowed)
        {
            var c = p.Duck; var g = p.Pad; if (c == null || g == null) return;
            bool live = allowed && p.Alive && !p.Lost;
            if (!live || p.PanelOpen)
            {
                Rest(); if (live) p.Panel.Tick(g); return;
            }
            using (Scope.As(p))
            {
                Vector2 mv = g.leftStick.ReadValue(), rs = g.rightStick.ReadValue(); if (mv.magnitude < 0.18f) mv = Vector2.zero; if (rs.magnitude < 0.25f) rs = Vector2.zero; Stick = rs;
                var cam = p.Cam != null ? p.Cam.transform : null; if (cam == null) return;
                Vector3 f = cam.forward, r = cam.right; f.y = r.y = 0; f.Normalize(); r.Normalize(); var world = r * mv.x + f * mv.y;
                if (g.leftStickButton.wasPressedThisFrame) run = !run; if (mv == Vector2.zero) run = false;
                bool ads = g.leftTrigger.ReadValue() > 0.35f, fire = g.rightTrigger.ReadValue() > 0.35f; if (ads) run = false;
                c.SetMoveInput(world.magnitude > 0.02f ? world.normalized : Vector3.zero); c.SetRunInput(run); c.SetAdsInput(ads);
                Aim(c, r * rs.x + f * rs.y, rs.magnitude, world, ads);

                bool down = fire && !trigger, up = !fire && trigger; trigger = fire; Game.TriggerHeld(Hands) = fire;
                c.Trigger(fire, down, up); if (down) { run = false; c.Attack(); }
                if (c.skillAction.holdItemSkillKeeper.CheckSkillAndBinding())
                {
                    c.SetAimType(AimTypes.handheldSkill);
                    if (down && c.agentHolder.Skill != null && c.StartSkillAim(SkillTypes.itemSkill) && c.skillAction.CurrentRunningSkill != null && c.skillAction.CurrentRunningSkill.SkillContext.releaseOnStartAim) c.ReleaseSkill(SkillTypes.itemSkill);
                    else if (up) c.ReleaseSkill(SkillTypes.itemSkill);
                }
                else c.SetAimType(AimTypes.normalAim);

                if (g.buttonEast.wasPressedThisFrame) { if (c.GetCurrentRunningSkill() != null) c.CancleSkill(); else { c.TryCatchFishInput(); c.Dash(); } }
                if (g.buttonSouth.wasPressedThisFrame && !Down.TryRevive(p)) Interact(c);
                if (g.buttonWest.wasPressedThisFrame) c.TryToReload();
                if (g.buttonNorth.wasPressedThisFrame) c.SwitchWeapon(-1);
                if (g.leftShoulder.wasPressedThisFrame) QuickHeal(p);
                if (g.rightShoulder.wasPressedThisFrame) { if (c.GetMeleeWeapon() == null) c.SwitchToWeapon(-1); c.Attack(); }
                if (g.rightStickButton.wasPressedThisFrame) c.ToggleNightVision();
                if (g.dpad.down.wasPressedThisFrame) c.Quack();
                if (g.dpad.left.wasPressedThisFrame || g.dpad.right.wasPressedThisFrame) { int d = g.dpad.left.wasPressedThisFrame ? -1 : 1; if (Options(c) > 1) c.SwitchInteractSelection(d); else Ammo.Next(c, d); }
                if (g.dpad.up.wasPressedThisFrame) p.Panel?.Show(null);
            }
        }

        private InputManager Hands => LevelManager.Instance.InputManager;
        public static int Options(CharacterMainControl c) { var m = c.interactAction.MasterInteractableAround; return m != null && m.interactableGroup ? m.GetInteractableList().Count : 1; }

        private void Interact(CharacterMainControl c)
        {
            var t = c.GetInteractableTargetToInteract();
            if (p.Index > 0 && t != null && !Rules.CanUse(t)) { Hud.Say(p, Ui.L("这个只有玩家 1 能用", "Only P1 can use this")); return; } if (Screens.Opens(p, t) && Screens.Busy(p)) return; Screens.Talk(p);
            if (p.Index > 0 && t is InteractablePickup k && k.ItemAgent != null && k.ItemAgent.Item != null && k.ItemAgent.Item.Sticky) { Hud.Say(p, Ui.L("任务物品要由玩家 1 拿", "Quest items are for P1")); return; }
            c.Interact();
        }

        /// <summary>松开所有按键。</summary>
        public void Rest()
        {
            var c = p.Duck; if (c == null) return; run = false; Stick = Vector2.zero; Target = null;
            using (Scope.As(p)) { c.SetMoveInput(Vector3.zero); c.SetRunInput(false); c.SetAdsInput(false); if (trigger) c.Trigger(false, false, true); trigger = false; Game.TriggerHeld(Hands) = false; }
        }

        private void Aim(CharacterMainControl c, Vector3 stick, float mag, Vector3 move, bool ads)
        {
            if (mag > 0) { look = stick.normalized; push = mag; holdUntil = Time.time + 1.2f; }
            else if (move.magnitude > 0.1f && Time.time > holdUntil && !trigger && !ads) { look = move.normalized; push = 0.35f; }
            kick = Mathf.SmoothDamp(kick, 0, ref kickBack, 0.16f);
            var gun = c.GetGun(); float range = gun != null ? gun.BulletDistance : 8f; var from = c.transform.position; var dir = Quaternion.Euler(0, kick, 0) * look;
            var at = from + dir * Mathf.Clamp(range * Mathf.Clamp01(push) * 0.8f, 3f, 8f) + Vector3.up * 0.5f;
            Target = gun != null || c.GetMeleeWeapon() != null ? Lock(c, look, range, ads ? 9f : 14f) : null; bool head = false;
            if (Target != null)
            {
                var b = Target.mainDamageReceiver != null ? Target.mainDamageReceiver.GetComponent<Collider>() : null; at = b != null ? b.bounds.center : Target.transform.position + Vector3.up * 0.6f;
                // 手柄没有爆头判定用的准星：瞄准稳定时按一定比例算爆头
                head = ads && gun != null && gun.AdsValue > 0.95f && Random.value < 0.35f; at = from + Vector3.up * (at.y - from.y) + Quaternion.Euler(0, kick, 0) * Flat(at - from);
            }
            p.AimPoint = at; c.SetAimPoint(at); var h = Hands; Game.AimPoint(h) = at; Game.AimHead(h) = head;
        }
        private static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        private CharacterMainControl Lock(CharacterMainControl me, Vector3 dir, float range, float cone)
        {
            int n = Physics.OverlapSphereNonAlloc(me.transform.position, Mathf.Min(range, 22f), near, GameplayDataSettings.Layers.damageReceiverLayerMask); CharacterMainControl best = null; float score = float.MaxValue;
            int walls = (int)GameplayDataSettings.Layers.wallLayerMask;
            for (int i = 0; i < n; i++)
            {
                var d = near[i].GetComponent<DamageReceiver>(); if (d == null || d.health == null || d.IsDead || !Team.IsEnemy(me.Team, d.Team)) continue;
                var c = d.health.TryGetCharacter(); if (c == null || c.Hidden) continue; var to = Flat(c.transform.position - me.transform.position); float dist = to.magnitude; if (dist < 0.2f) continue;
                float a = Vector3.Angle(dir, to), allow = cone + Mathf.Atan(0.6f / dist) * Mathf.Rad2Deg; if (a > allow) continue;
                if (Physics.Linecast(me.transform.position + Vector3.up * 0.9f, c.transform.position + Vector3.up * 0.9f, walls, QueryTriggerInteraction.Ignore)) continue;
                float s = a + dist * 0.6f - (c == Target ? 5f : 0); if (s < score) { score = s; best = c; }
            }
            return best;
        }

        /// <summary>包里最合适的药：先止血类，再回血类。</summary>
        public static void QuickHeal(Player p)
        {
            var c = p.Duck; var inv = c.CharacterItem.Inventory;
            var med = inv.Where(i => i != null && i.UsageUtilities != null && i.GetComponent<Drug>() != null && i.UsageUtilities.IsUsable(i, c)).OrderBy(i => i.Value).FirstOrDefault();
            if (med == null) { Hud.Say(p, Ui.L("没有可用的药", "No usable meds")); return; }
            using (Scope.As(p)) c.UseItem(med);
        }
    }

    internal static class Ammo
    {
        /// <summary>换成包里另一种同口径子弹。</summary>
        public static void Next(CharacterMainControl c, int dir)
        {
            var gun = c.GetGun(); if (gun == null) return; var set = gun.GunItemSetting; var kinds = set.GetBulletTypesInInventory(c.CharacterItem.Inventory).Keys.OrderBy(k => k).ToList(); if (kinds.Count == 0) return;
            int i = kinds.IndexOf(set.TargetBulletID); int id = kinds[((i < 0 ? 0 : i + dir) + kinds.Count) % kinds.Count]; if (id == set.TargetBulletID && set.BulletCount > 0) return;
            var b = c.CharacterItem.Inventory.FirstOrDefault(x => x != null && x.TypeID == id); if (b != null) c.TryToReload(b);
        }
    }
}
