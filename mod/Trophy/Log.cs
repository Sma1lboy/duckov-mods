using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duckov.Utilities;
using ItemStatsSystem;
using Newtonsoft.Json;
using Saves;
using TacticalLootUI;
using Trophy.Core;
using UnityEngine;

namespace Trophy
{
    /// <summary>在局里只看不动：进图数一遍身上的东西，撤离时再数一遍。记录写在自己的文件夹，每个存档位一份，不进游戏存档。</summary>
    internal static class Log
    {
        /// <summary>从哪一级起算稀有。和格子的颜色同一套分级，5 是橙红，6 是红。</summary>
        public const int Rare = 5;
        public static Book Book { get; private set; } private static Shelf file; private static int slot = -1; private static bool broken;
        private static uint begun; private static bool on; private static Dictionary<int, int> start = new Dictionary<int, int>(); private static double worth; private static (Dictionary<int, (int n, int value)> all, double worth, string map, string when)? leaving;
        private static string Root => Application.persistentDataPath; private static string Lines => Path.Combine(Root, "TacticalLootUI", "slot_" + SavesSystem.CurrentSlot + "_raids.jsonl");

        public static void Hook() { LevelManager.OnAfterLevelInitialized += Landed; LevelManager.OnEvacuated += Leave; RaidUtilities.OnRaidEnd += Ended; Health.OnDead += Killed; ItemAgent_Gun.OnMainCharacterShootEvent += Shot; SavesSystem.OnSetFile += Drop; SavesSystem.OnSaveDeleted += Forget; }
        public static void Unhook() { LevelManager.OnAfterLevelInitialized -= Landed; LevelManager.OnEvacuated -= Leave; RaidUtilities.OnRaidEnd -= Ended; Health.OnDead -= Killed; ItemAgent_Gun.OnMainCharacterShootEvent -= Shot; SavesSystem.OnSetFile -= Drop; SavesSystem.OnSaveDeleted -= Forget; Drop(); }
        private static void Drop() { Book = null; slot = -1; on = false; leaving = null; broken = false; }
        private static void Forget() { try { new Shelf(PathOf(SavesSystem.CurrentSlot)).Forget(); } catch (Exception e) { Debug.LogWarning("[Trophy] 删档时没清干净: " + e.Message); } Drop(); }
        private static string PathOf(int n) => Path.Combine(Root, "Trophy", "slot_" + n + ".json");

        /// <summary>翻开这个存档位的册子。读不出来就一直不写，原文件留着。</summary>
        public static bool Open()
        {
            if (Book != null && slot == SavesSystem.CurrentSlot) return true; if (broken && slot == SavesSystem.CurrentSlot) return false; Drop(); slot = SavesSystem.CurrentSlot; file = new Shelf(PathOf(slot));
            try { Book = file.Load(out bool fresh); if (fresh) { int n = Book.Read(Past(), true, t => RareType(t)); if (n > 0) Debug.Log($"[Trophy] 补进以前的 {n} 局"); Save(); } return true; } catch (Exception e) { broken = true; Book = null; Debug.LogError("[Trophy] " + e); return false; }
        }
        private static bool RareType(int t) { var i = ItemAssetsCollection.GetPrefab(t); return i != null && Ui.RarityOf(i) >= Rare; }
        /// <summary>「战术界面」的战绩簿。它算的净赚就是结算页上写的数，两边保持一样；没装就用自己算的。</summary>
        private static List<Line> Past()
        {
            var l = new List<Line>(); try { if (File.Exists(Lines)) foreach (var x in File.ReadAllLines(Lines)) { Line one = null; try { one = JsonConvert.DeserializeObject<Line>(x); } catch (Exception) { } l.Add(one); } } catch (Exception e) { Debug.LogWarning("[Trophy] 战绩簿读不出来: " + e.Message); } return l;
        }
        public static void Pin(int type) { if (Book == null) return; Book.Pin(type); Save(); }
        private static void Save() { if (Book == null) return; try { file.Save(Book); } catch (Exception e) { Debug.LogError("[Trophy] 没存下来: " + e); } }

        // ---- 一局 ----
        private static bool Raid => LevelManager.Instance != null && LevelManager.Instance.IsRaidMap;
        private static void Landed() { try { if (!Open() || !Raid) return; var r = RaidUtilities.CurrentRaid; if (on && begun == r.ID) return; on = true; begun = r.ID; leaving = null; var all = Count(); start = all.ToDictionary(k => k.Key, k => k.Value.n); worth = Worth(); } catch (Exception e) { Debug.LogError("[Trophy] 进图 " + e); } }
        private static void Leave(EvacuationInfo _) { try { if (!on || !Raid) return; var s = SceneInfoCollection.GetSceneInfo(Duckov.Scenes.MultiSceneCore.MainSceneID); leaving = (Count(), Worth(), s != null ? s.DisplayName : "", DateTime.Now.ToString("yyyy/MM/dd")); } catch (Exception e) { Debug.LogError("[Trophy] 撤离 " + e); } }
        /// <summary>换地图也会触发撤离，所以等到这一局真的结束才算数。</summary>
        private static void Ended(RaidUtilities.RaidInfo r)
        {
            try
            {
                if (!on || begun != r.ID || !Open()) return; on = false; var got = r.dead ? null : leaving; leaving = null; if (!r.dead && got == null) return; if (!Book.End(r.ID, r.dead)) return;
                if (got is (Dictionary<int, (int n, int value)> all, double worth, string map, string when) g) { foreach (var t in Book.Gained(start, g.all.ToDictionary(k => k.Key, k => k.Value.n)).Where(RareType).ToList()) if (Book.Put(t, g.when, g.map, g.all[t].value)) News.Add(t); var past = Past(); if (past.Count > Book.seen) Book.Read(past, false, t => false); else Book.Rich((long)(g.worth - worth), g.map, g.when); }
                Save();
            }
            catch (Exception e) { Debug.LogError("[Trophy] 一局结束 " + e); }
        }
        /// <summary>刚摆上去、还没去看过的。</summary>
        public static readonly HashSet<int> News = new HashSet<int>();
        private static void Shot(ItemAgent_Gun g) { if (on && Raid && Book != null && g != null && g.Item != null) Book.Shoot(g.Item.TypeID); }
        private static void Killed(Health h, DamageInfo d)
        {
            try { if (!on || Book == null || !Raid || h == null || h.IsMainCharacterHealth || d.isExplosion || d.isFromBuffOrEffect || d.fromCharacter == null || !d.fromCharacter.IsMainCharacter) return; var who = h.TryGetCharacter(); if (who == null || ItemAssetsCollection.GetPrefab(d.fromWeaponItemID)?.GetComponent<ItemSetting_Gun>() == null) return; Book.Far(Vector3.Distance(who.transform.position, d.fromCharacter.transform.position), d.fromWeaponItemID, who.characterPreset != null ? who.characterPreset.DisplayName : ""); }
            catch (Exception e) { Debug.LogWarning("[Trophy] 最远一枪 " + e.Message); }
        }
        private static IEnumerable<Item> Top()
        {
            var me = CharacterMainControl.Main; if (me == null || me.CharacterItem == null) yield break; foreach (var s in me.CharacterItem.Slots) if (s != null && s.Content != null) yield return s.Content; if (me.CharacterItem.Inventory != null) foreach (var i in me.CharacterItem.Inventory) if (i != null) yield return i; if (PetProxy.PetInventory != null) foreach (var i in PetProxy.PetInventory) if (i != null) yield return i;
        }
        private static double Worth() => Top().Sum(i => (double)Price.Of(i));
        private static Dictionary<int, (int n, int value)> Count()
        {
            var all = new Dictionary<int, (int, int)>(); void Add(Item i) { int n = i.Stackable ? i.StackCount : 1; all.TryGetValue(i.TypeID, out var had); all[i.TypeID] = (had.Item1 + n, Mathf.Max(had.Item2, Price.Of(i) / Mathf.Max(1, n))); if (i.Slots != null) foreach (var s in i.Slots) if (s != null && s.Content != null) Add(s.Content); if (i.Inventory != null) foreach (var x in i.Inventory) if (x != null) Add(x); } foreach (var i in Top()) Add(i); return all;
        }
    }
}
