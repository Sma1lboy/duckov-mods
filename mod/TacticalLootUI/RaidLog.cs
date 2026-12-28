using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duckov;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using Saves;
using UnityEngine;

namespace TacticalLootUI
{
    /// <summary>记录一局：带进去什么、带出来什么、杀了几个。只读游戏数据；战绩和立绘存在自己的文件夹，不写进存档。</summary>
    internal static class RaidLog
    {
        public class Row { public Sprite icon; public string name; public int type, rarity, count; public float value; public bool gained; }
        [Serializable] public class Record { public bool dead; public string map; public float value, net; public int kills, seconds, level; public string when, scene, finds; }

        public static List<Row> Items = new List<Row>(), Kept = new List<Row>(); public static bool Dead; public static float Value, KeptValue, Net, Seconds; public static int Kills; public static long Exp;
        private static uint raid; private static bool begun, ended; private static double startVanilla, startMarket = -1; private static List<(Item item, int stack)> startItems = new List<(Item, int)>(); private static Dictionary<int, int> startCount = new Dictionary<int, int>();

        public static void Hook() { Unhook(); Health.OnDead += OnKill; RaidUtilities.OnRaidDead += OnRaidDead; LevelManager.OnEvacuated += OnOut; SavesSystem.OnSaveDeleted += OnSaveDeleted; SavesSystem.OnCollectSaveData += Note; }
        public static void Unhook() { Health.OnDead -= OnKill; RaidUtilities.OnRaidDead -= OnRaidDead; LevelManager.OnEvacuated -= OnOut; SavesSystem.OnSaveDeleted -= OnSaveDeleted; SavesSystem.OnCollectSaveData -= Note; }

        /// <summary>进图后调用；同一局换地图不会重置。</summary>
        public static bool Begin()
        {
            var info = RaidUtilities.CurrentRaid; if (begun && info.ID == raid) return false;
            begun = true; ended = false; raid = info.ID; if (killRaid != raid) { killRaid = raid; Kills = 0; } var all = Collect(null, null); startVanilla = Raw().Sum(i => (double)Price.Round(Price.Vanilla(i))); startItems = Raw().Select(i => (i, i.Stackable ? i.StackCount : 1)).ToList(); startMarket = -1; Settle(); startCount = all.GroupBy(r => r.type).ToDictionary(g => g.Key, g => g.Sum(r => r.count)); return true;
        }
        /// <summary>最后一枪是谁打的。阵亡那一刻记下，之后人没了、枪换了都不影响。</summary>
        public sealed class Blow { public string Who = "", With = ""; public float Far = -1, Left = -1, Exit = -1; public bool Head, Self; }
        public static Blow Last1; private static void Fell(DamageInfo d)
        {
            var b = new Blow(); var me = CharacterMainControl.Main; var by = d.fromCharacter; b.Head = d.crit > 0; if (me == null) return; Vector3 at = me.transform.position;
            if (by != null && by.IsMainCharacter) b.Self = true; else if (by != null) { b.Who = by.characterPreset != null ? by.characterPreset.DisplayName : Ui.L("敌人", "Enemy"); b.Far = Vector3.Distance(by.transform.position, at); if (by.Health != null && by.Health.MaxHealth > 0 && !by.Health.IsDead) b.Left = by.Health.CurrentHealth / by.Health.MaxHealth; }
            if (d.isExplosion) b.With = Ui.L("爆炸", "explosion"); else if (d.isFromBuffOrEffect) b.With = Ui.L("流血、中毒一类的持续伤害", "bleeding or poison"); else { var m = ItemAssetsCollection.GetMetaData(d.fromWeaponItemID); if (m.id > 0) b.With = m.DisplayName; }
            foreach (var z in UnityEngine.Object.FindObjectsOfType<CountDownArea>()) if (z.enabled) { var v = z.transform.position - at; v.y = 0; if (b.Exit < 0 || v.magnitude < b.Exit) b.Exit = v.magnitude; } Last1 = b;
        }
        private static void OnKill(Health h, DamageInfo d) { if (h != null && h.IsMainCharacterHealth) { try { Fell(d); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 最后一枪 " + e.Message); } } if (d.fromCharacter != null && (d.fromCharacter.IsMainCharacter || d.fromCharacter.name.StartsWith("LocalCoop")) && h != null && !h.IsMainCharacterHealth) { var id = RaidUtilities.CurrentRaid.ID; if (id != killRaid) { killRaid = id; Kills = 0; } Kills++; } }
        private static uint killRaid; // 进图头一两秒就有击杀时，Begin 还没跑，先按这一局记着
        /// <summary>撤离触发的那一刻。有结算页时才亮相，换地图不算。分屏有自己的一套。</summary>
        private static void OnOut(EvacuationInfo _) { try { if (Moment.Playing || Duckov.UI.ClosureView.Instance == null || Coop.On || !Pages.On(Pages.Closure)) return; Moment.Out(Collect(null, null).Sum(r => r.value)); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 撤离瞬间 " + e.Message); } }
        private static void OnRaidDead(RaidUtilities.RaidInfo _) { try { Finish(true); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 阵亡记录 " + e); } }
        private static void OnSaveDeleted() { try { foreach (var f in new[] { JsonPath, PngPath, BookPath, NowPath }) if (File.Exists(f)) File.Delete(f); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] " + e.Message); } }

        /// <summary>阵亡时在清空背包之前调用；撤离时在结算页打开时调用。</summary>
        public static void Finish(bool dead)
        {
            if (ended) return; ended = true; Dead = dead; var info = RaidUtilities.CurrentRaid; Seconds = Mathf.Max(0, info.totalTime); Exp = Math.Max(0, info.expGained);
            Kept = new List<Row>(); Items = Collect(dead ? Kept : null, dead ? Kept : null); Value = Items.Sum(r => r.value); KeptValue = Kept.Sum(r => r.value); Net = Earned(dead, dead ? KeptValue : Value);
            var left = new Dictionary<int, int>(startCount);
            foreach (var r in Items.Concat(Kept)) { left.TryGetValue(r.type, out int had); r.gained = r.count > had; left[r.type] = Mathf.Max(0, had - r.count); }
            Items = Merge(Items); Kept = Merge(Kept);
            try { Directory.CreateDirectory(Dir); var rec = new Record { scene = Duckov.Scenes.MultiSceneCore.MainSceneID, finds = dead ? "" : string.Join(",", Items.Where(r => r.gained).Take(6).Select(r => r.type + ":" + Mathf.RoundToInt(r.value / Mathf.Max(1, r.count)))), dead = dead, map = MapName(), value = dead ? KeptValue : Value, net = Net, kills = Kills, seconds = (int)Seconds, level = EXPManager.Level, when = DateTime.Now.ToString("yyyy/MM/dd HH:mm") }; File.WriteAllText(JsonPath, JsonUtility.ToJson(rec)); File.AppendAllText(BookPath, JsonUtility.ToJson(rec) + "\n"); }
            catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 战绩没存下来: " + e.Message); }
        }
        public static void Reset() => ended = false;
        public static string MapName() { var s = SceneInfoCollection.GetSceneInfo(Duckov.Scenes.MultiSceneCore.MainSceneID); return s != null ? s.DisplayName : ""; }

        private static List<Row> Merge(List<Row> l) => l.GroupBy(r => (r.type, r.name)).Select(g => { var f = g.First(); f.count = g.Sum(r => r.count); f.value = g.Sum(r => r.value); f.gained = g.Any(r => r.gained); return f; }).OrderByDescending(r => r.value).ToList();

        /// <summary>身上、背包和安全箱。protectedTo / safeTo 不为空时，阵亡不掉的分开放。</summary>
        /// <summary>身上最外面一层的东西，里面装的不拆开。</summary>
        private static IEnumerable<Item> Raw()
        {
            var me = CharacterMainControl.Main; if (me == null || me.CharacterItem == null) yield break; foreach (var s in me.CharacterItem.Slots) if (s != null && s.Content != null) yield return s.Content; if (me.CharacterItem.Inventory != null) foreach (var i in me.CharacterItem.Inventory) if (i != null) yield return i; if (PetProxy.PetInventory != null) foreach (var i in PetProxy.PetInventory) if (i != null) yield return i;
        }
        /// <summary>
        /// 开局总值的交易行口径。行情可能比我们晚一点准备好，所以头几秒里再试；东西已经动过就不补了，那一局的净赚两头都按原版价算，免得一头一个口径。
        /// </summary>
        public static void Settle()
        {
            if (startMarket >= 0 || startItems.Count == 0) return; double sum = 0; foreach (var (i, n) in startItems) { if (i == null || (i.Stackable ? i.StackCount : 1) != n) { startItems.Clear(); return; } double v = Price.Market(i); if (v < 0) return; sum += Price.Round(v); } startMarket = sum; startItems.Clear();
        }
        private static float Earned(bool dead, float now)
        {
            if (startMarket >= 0) return now - (float)startMarket; if (Price.Priced) { Debug.Log("[TacticalLootUI] 开局时行情还没好，这一局的净赚按原版价算"); var safe = dead ? new List<Row>() : null; oldPrice = true; try { var l = Collect(safe, safe); return (dead ? safe : l).Sum(r => r.value) - (float)startVanilla; } finally { oldPrice = false; } } return now - (float)startVanilla;
        }
        private static bool oldPrice;
        private static int Worth(Item i) => oldPrice ? Price.Round(Price.Vanilla(i)) : Price.Of(i);
        private static List<Row> Collect(List<Row> protectedTo, List<Row> safeTo)
        {
            var rows = new List<Row>(); var me = CharacterMainControl.Main; if (me == null || me.CharacterItem == null) return rows; var stay = GameplayDataSettings.Tags.DontDropOnDeadInSlot;
            foreach (var s in me.CharacterItem.Slots) if (s != null && s.Content != null) Add(protectedTo != null && (s.Content.Sticky || s.Content.Tags.Contains(stay)) ? protectedTo : rows, s.Content);
            if (me.CharacterItem.Inventory != null) foreach (var i in me.CharacterItem.Inventory) if (i != null) Add(protectedTo != null && i.Sticky ? protectedTo : rows, i);
            if (PetProxy.PetInventory != null) foreach (var i in PetProxy.PetInventory) if (i != null) Add(safeTo ?? rows, i);
            return rows;
        }
        private static void Add(List<Row> to, Item i)
        {
            float v = Worth(i);
            if (i.Tags.Contains("Backpack") && i.Inventory != null) foreach (var x in i.Inventory) if (x != null) { v -= Worth(x); Add(to, x); }
            v = Mathf.Max(0, v); to.Add(new Row { icon = i.Icon, name = i.DisplayName, type = i.TypeID, rarity = Ui.RarityOf(i), count = i.Stackable ? i.StackCount : 1, value = v });
        }

        // ---- 主菜单用的战绩和立绘 ----
        private static string Dir => Path.Combine(Application.persistentDataPath, "TacticalLootUI");
        private static string JsonPath => Path.Combine(Dir, "slot_" + SavesSystem.CurrentSlot + ".json");
        private static string BookPath => Path.Combine(Dir, "slot_" + SavesSystem.CurrentSlot + "_raids.jsonl");
        /// <summary>在这张图打过的每一局。一行一局，坏了一行只丢那一行。</summary>
        public static List<Record> Past(string scene)
        {
            var l = new List<Record>(); try { if (File.Exists(BookPath)) foreach (var x in File.ReadAllLines(BookPath)) { if (x.Length < 3) continue; try { var r = JsonUtility.FromJson<Record>(x); if (r != null && r.scene == scene) l.Add(r); } catch (Exception) { } } } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 战绩簿读不出来: " + e.Message); } return l;
        }
        /// <summary>那一局带出来的好东西：物品和单价。</summary>
        public static IEnumerable<(int type, float value)> Finds(Record r) { foreach (var x in (r.finds ?? "").Split(',')) { int k = x.IndexOf(':'); if (k > 0 && int.TryParse(x.Substring(0, k), out int t) && int.TryParse(x.Substring(k + 1), out int v)) yield return (t, v); } }
        /// <summary>现在身上东西的总价值。</summary>
        // 在基地存档时顺手记一下身上值多少，主菜单上写。只写自己的文件夹
        [Serializable] private class NowBook { public float value; } private static string NowPath => Path.Combine(Dir, "slot_" + SavesSystem.CurrentSlot + "_now.json");
        private static void Note() { try { if (LevelManager.Instance == null || !LevelManager.Instance.IsBaseLevel || !LevelManager.AfterInit || CharacterMainControl.Main == null) return; Directory.CreateDirectory(Dir); File.WriteAllText(NowPath, JsonUtility.ToJson(new NowBook { value = Carried() })); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 身上价值没记下来: " + e.Message); } }
        /// <summary>主菜单「继续」下面那行。没有记录的就不写。</summary>
        public static string Summary()
        {
            var l = new List<string>(); var last = Last(); if (last != null && !string.IsNullOrEmpty(last.map)) l.Add(last.map); try { if (File.Exists(NowPath)) { var n = JsonUtility.FromJson<NowBook>(File.ReadAllText(NowPath)); if (n != null && n.value > 0) l.Add(Ui.L("身上 ", "Carrying ") + "$ " + n.value.ToString("N0")); } } catch (Exception) { }
            int run = 0; try { if (File.Exists(BookPath)) foreach (var x in File.ReadAllLines(BookPath).Reverse()) { if (x.Length < 3) continue; var r = JsonUtility.FromJson<Record>(x); if (r == null || r.dead) break; run++; } } catch (Exception) { } if (run >= 2) l.Add(Ui.L($"连撤 {run} 局", $"{run} in a row")); return string.Join("  ", l);
        }
        public static float Carried() => Collect(null, null).Sum(r => r.value);
        private static string PngPath => Path.Combine(Dir, "slot_" + SavesSystem.CurrentSlot + ".png");
        public static Record Last() { try { return File.Exists(JsonPath) ? JsonUtility.FromJson<Record>(File.ReadAllText(JsonPath)) : null; } catch { return null; } }
        public static Texture2D Portrait()
        {
            try { if (!File.Exists(PngPath)) return null; var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; if (t.LoadImage(File.ReadAllBytes(PngPath))) return t; UnityEngine.Object.Destroy(t); } catch { } return null;
        }
        /// <summary>给当前角色拍一张透明底立绘。</summary>
        public static IEnumerator Shoot()
        {
            var me = CharacterMainControl.Main; if (me == null || me.characterModel == null) yield break;
            var stage = new GameObject("TacticalLootUI_Shoot").AddComponent<DuckStage>(); stage.Zoom = 1.1f; stage.Drop = 0.05f; var rt = (RenderTexture)stage.Setup(700, 1000);
            try { stage.Copy(me); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 立绘 " + e.Message); UnityEngine.Object.Destroy(stage.gameObject); yield break; }
            for (int i = 0; i < 20; i++) yield return null; yield return new WaitForEndOfFrame();
            if (stage == null || rt == null) yield break; // 刚进图就切走了
            var old = RenderTexture.active; var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false); RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = old;
            try { Directory.CreateDirectory(Dir); File.WriteAllBytes(PngPath, t.EncodeToPNG()); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 立绘没存下来: " + e.Message); }
            UnityEngine.Object.Destroy(t); UnityEngine.Object.Destroy(stage.gameObject);
        }
        public static string Clock(float s) => s >= 3600 ? $"{(int)s / 3600}:{(int)s / 60 % 60:00}:{(int)s % 60:00}" : $"{(int)s / 60:00}:{(int)s % 60:00}";
    }
}
