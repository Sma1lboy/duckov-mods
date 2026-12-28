using System.Collections.Generic;
using ItemStatsSystem;
using UnityEngine;

#if LOCALCOOP
namespace LocalCoop
#else
namespace TacticalLootUI
#endif
{
    /// <summary>
    /// 一名玩家的击杀是怎么来的。只写游戏数据能证实的，拿不准就不写；不改伤害，也不改经验。
    /// 每人一份，每帧 Watch 一次，命中和击杀时各问一次。
    /// </summary>
    internal sealed class KillFacts
    {
        public enum Hit { None, Body, Head, Break }
        private readonly Dictionary<Health, float> armor = new Dictionary<Health, float>(), helmet = new Dictionary<Health, float>(); private readonly HashSet<Health> broken = new HashSet<Health>(); private readonly List<Health> gone = new List<Health>();
        private ItemAgent_Gun gun; private int left = -1; private float dashAt = -9, shotAt = -9, cleanAt;

        public void Watch(CharacterMainControl me)
        {
            if (me == null) return; if (me.Dashing) dashAt = Time.time; var g = me.GetGun(); int n = g != null ? g.BulletCount : -1; if (g == gun && n >= 0 && n < left) shotAt = Time.time; gun = g; left = n;
            if (Time.time < cleanAt) return; cleanAt = Time.time + 20; foreach (var d in new[] { armor, helmet }) { gone.Clear(); foreach (var k in d.Keys) if (k == null || k.IsDead) gone.Add(k); foreach (var k in gone) d.Remove(k); } broken.RemoveWhere(h => h == null || h.IsDead);
        }

        /// <summary>打中了什么。致命那一枪由 Kill 处理，这里返回 None。</summary>
        public Hit Struck(Health h, DamageInfo d)
        {
            if (h == null || h.IsDead) return Hit.None; bool snap = Snap(h, d); if (snap) broken.Add(h); return d.isFromBuffOrEffect || d.damageValue <= 1.01f ? Hit.None : snap ? Hit.Break : d.crit > 0 ? Hit.Head : Hit.Body;
        }
        /// <summary>这一下是不是把它挡在前面的护具打没了。以前见过还有耐久，或第一次见、而这一下确实磨了甲。</summary>
        private bool Snap(Health h, DamageInfo d)
        {
            var who = h.TryGetCharacter(); if (who == null || who.CharacterItem == null) return false; var a = d.crit > 0 ? who.GetHelmatItem() : who.GetArmorItem(); if (a == null || !a.UseDurability) return false;
            var seen = d.crit > 0 ? helmet : armor; bool known = seen.TryGetValue(h, out float was); seen[h] = a.Durability; return a.Durability <= 0 && (known ? was > 0 : d.armorBreak > 0);
        }

        /// <summary>按稀罕程度排好的加成，word 是说法，more 是数。</summary>
        public void Kill(Health h, DamageInfo d, CharacterMainControl me, CharacterMainControl who, bool boss, int chain, List<(string word, string more)> to)
        {
            to.Clear(); if (me == null || who == null) return; bool snap = Snap(h, d) | broken.Remove(h); armor.Remove(h); helmet.Remove(h);
            float far = Vector3.Distance(me.transform.position, who.transform.position); var item = d.fromWeaponItemID > 0 ? ItemAssetsCollection.GetPrefab(d.fromWeaponItemID) : null; bool shot = !d.isExplosion && !d.isFromBuffOrEffect && item != null && item.GetComponent<ItemSetting_Gun>() != null, knife = !d.isExplosion && !d.isFromBuffOrEffect && item != null && item.GetComponent<ItemSetting_MeleeWeapon>() != null; var g = me.GetGun(); bool same = shot && g != null && g.Item != null && g.Item.TypeID == d.fromWeaponItemID;
            void Add(string zh, string en, string more = "") => to.Add((Ui.L(zh, en), more));
            if (boss) Add("首领", "Boss"); if (chain == 2) Add("双杀", "Double kill"); else if (chain == 3) Add("三杀", "Triple kill"); else if (chain > 3) Add(chain + " 连杀", chain + " kill streak");
            if (d.crit > 0 && !d.isExplosion) Add("爆头", "Headshot");
            if (same && g.BulletCount == 0 && g.GunItemSetting.Capacity > 1 && LastRound(g, far)) Add("弹匣最后一发", "Last round");
            if (me.Health != null && !me.Health.IsDead && me.Health.CurrentHealth < me.Health.MaxHealth * 0.25f) Add("残血反杀", "Clutch", Ui.L($"剩 {Mathf.CeilToInt(me.Health.CurrentHealth)} 血", $"{Mathf.CeilToInt(me.Health.CurrentHealth)} HP left"));
            if (shot && h.MaxHealth > 1 && d.finalDamage >= h.MaxHealth - 0.01f) Add("一枪毙命", "One shot");
            if (snap) Add("破甲", "Armor broken"); if (Time.time - dashAt < 1f) Add("翻滚后击杀", "After a roll");
            if (shot && far >= 15) Add("远距离", "Long range", Ui.L($"{far:0} 米", $"{far:0} m"));
            if (knife) Add("近战", "Melee"); if (d.isExplosion) Add(item != null && item.GetComponent<ItemSetting_Skill>() != null ? "手雷" : "爆炸", item != null && item.GetComponent<ItemSetting_Skill>() != null ? "Grenade" : "Explosion");
            if (same && far >= 8 && g.AdsValue < 0.2f) Add("不开镜", "Hip fire"); if (shot && far <= 3.5f) Add("近距离", "Point blank");
        }
        /// <summary>弹匣空了不等于最后一发打中的：用子弹飞行时间倒推，这一发得正好是最后打出去的那发。</summary>
        private bool LastRound(ItemAgent_Gun g, float far) => Mathf.Abs(Time.time - far / Mathf.Max(1, g.BulletSpeed) - shotAt) < Mathf.Max(0.02f, 0.5f / Mathf.Max(1, g.ShootSpeed));
    }
}
