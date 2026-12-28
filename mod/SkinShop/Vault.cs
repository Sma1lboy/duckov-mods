using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Duckov.Economy;
using ItemStatsSystem;
using Newtonsoft.Json;
using Saves;
using SkinShop.Core;
using UnityEngine;

namespace SkinShop
{
    /// <summary>皮肤记录和游戏之间的桥。记录在自己的文件里，每个存档位一份；游戏存档只多存一个编号，指向哪一版。钱和皮肤因此总在同一刻生效。</summary>
    internal static class Vault
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; private const string Inline = "SkinShop_State"; public static State S { get; private set; } public static string Error { get; private set; } public static event Action Changed; private static Store store; private static int slot = -1; private static LevelManager level; private static bool dirty; private static float commitAt = -1;
        public static Odds O => Config.Now.Odds;
        public static bool InBase => Here.Level is LevelManager lm && lm.IsBaseLevel && LevelManager.AfterInit && !SceneLoader.IsSceneLoading && PlayerStorage.Inventory != null && !PlayerStorage.Loading;
        /// <summary>能换皮肤的枪，从模型文件夹读。</summary>
        public static int[] Guns => GunModel.WithClear; public static string GunName(int type) => GunModel.About(type)?.Name is string own && own != "" ? own : ItemAssetsCollection.GetMetaData(type).DisplayName;
        public static Look LookOf(Skin k) => new Look { Line = k.Line, Template = k.color, Fine = k.fine, Wear = (float)k.wear, Seed = k.seed, Clear = true };

        public static void Hook() { SavesSystem.OnCollectSaveData += Collect; SavesSystem.OnSetFile += Drop; } public static void Unhook() { SavesSystem.OnCollectSaveData -= Collect; SavesSystem.OnSetFile -= Drop; Drop(); }
        private static void Drop() { S = null; level = null; dirty = false; commitAt = -1; Error = null; }
        public static void Tick()
        {
            var now = Here.Level; if (now == null || !LevelManager.AfterInit) return; if (level != now) { level = now; Load(); } if (S != null && Error == null && InBase) { Ticket(); if (!warmed) { warmed = true; Warm(); _ = ShopView.Ahead(); } } if (commitAt >= 0 && Time.unscaledTime >= commitAt) Commit();
        }
        private static void Load()
        {
            S = null; Error = null; dirty = false; slot = SavesSystem.CurrentSlot; _ = Guns; /* 先把清单读进来，读记录时要用 */ store = new Store(Path.Combine(Application.persistentDataPath, "SkinShop", "slot_" + slot));
            try { var spare = SavesSystem.Load<string>(Inline); S = (!string.IsNullOrEmpty(spare) ? JsonConvert.DeserializeObject<State>(spare) : store.Read(SavesSystem.Load<string>(Store.Key))) ?? Fresh(); } catch (Exception e) { Error = e.Message; Debug.LogError("[SkinShop] 皮肤记录读不出来，商城先关着，不会覆盖原来的：" + e); } Sync();
        }
        private static bool warmed;
        /// <summary>进了基地就在后台把模型读好、贴图画好，打开商城和第一次换皮肤都不用等。一样一样来，不和游戏抢。</summary>
        private static async void Warm()
        {
            try { var at = level; await System.Threading.Tasks.Task.Delay(1500); foreach (var g in Guns) { await GunModel.Prepare(g); await GunModel.Prepare(g, true); } var looks = Guns.Select(g => Craft.Of(Lines.Of(g).Id).Raw(g)).Distinct().ToList(); looks.AddRange(ModBehaviour.Worn.Values); foreach (var d in ModBehaviour.Mates.Values) looks.AddRange(d.Values); foreach (var l in looks) { if (level != at) { warmed = false; return; } await Craft.Of(l).Warm(l); } Debug.Log("[SkinShop] 后台准备好了 " + looks.Count + " 套贴图"); }
            catch (Exception e) { Debug.LogWarning("[SkinShop] 后台准备没做完，用到时再做：" + e.Message); }
        }
        private static State Fresh() { var s = Gacha.New(Gacha.Mix((ulong)DateTime.UtcNow.Ticks ^ (ulong)(slot + 1) * 7919UL), O); s.raid = RaidUtilities.CurrentRaid.ID; return s; }
        /// <summary>回到基地时看一眼上一局：是活着撤出来的，就送券。同一局只送一次。</summary>
        private static void Ticket() { var r = RaidUtilities.CurrentRaid; if (!r.valid || !r.ended || r.ID == S.raid) return; S.raid = r.ID; if (!r.dead && O.PerExtract > 0) { S.tickets += O.PerExtract; Duckov.UI.NotificationText.Push(Ui.L($"皮肤商城：撤离成功，送你 {O.PerExtract} 张抽取券", $"Skin shop: extracted, +{O.PerExtract} draw ticket")); } dirty = true; Changed?.Invoke(); }
        /// <summary>把装备着的皮肤交给换装那边。</summary>
        private static void Sync()
        {
            if (ModBehaviour.Manual) return; ModBehaviour.Worn.Clear(); ModBehaviour.Mates.Clear(); ModBehaviour.Suit = null; ModBehaviour.MateSuit.Clear(); if (S == null) return; void Fill(Dictionary<int, Look> to, Dictionary<int, int> from) { foreach (var kv in from) { var k = S.Find(kv.Value); if (k != null && Guns.Contains(kv.Key) && k.color >= 0 && k.Line == Lines.Of(kv.Key).Id) to[kv.Key] = LookOf(k); } } Look Set(int who) { var k = S.Suit(S.SuitBy(who)); return k == null || k.Line != Lines.Storm ? null : LookOf(k); }
            Fill(ModBehaviour.Worn, S.worn); ModBehaviour.Suit = Set(0); for (int who = 1; who < 4; who++) { var d = new Dictionary<int, Look>(); Fill(d, S.WornBy(who)); if (d.Count > 0) ModBehaviour.Mates[who] = d; var suit = Set(who); if (suit != null) ModBehaviour.MateSuit[who] = suit; }
        }

        private static void Collect()
        {
            if (S == null || Error != null || !dirty || slot != SavesSystem.CurrentSlot || level == null) return;
            try { SavesSystem.Save(Store.Key, store.Write(S)); if (!string.IsNullOrEmpty(SavesSystem.Load<string>(Inline))) SavesSystem.Save(Inline, ""); dirty = false; var main = Path.Combine(Application.persistentDataPath, SavesSystem.CurrentFilePath); try { store.Clean(Directory.GetFiles(Path.GetDirectoryName(main), Path.GetFileName(main) + "*")); } catch (Exception e) { Debug.LogWarning("[SkinShop] 清理旧记录：" + e.Message); } }
            catch (Exception e) { Debug.LogError("[SkinShop] 自己的文件写不进去，这次放进原版存档里：" + e); SavesSystem.Save(Inline, JsonConvert.SerializeObject(S)); }
        }
        /// <summary>整档保存：钱和皮肤一起落盘。</summary>
        public static void Commit() { commitAt = -1; if (!InBase || SavesSystem.IsSaving) { if (dirty && InBase) commitAt = Time.unscaledTime + 0.3f; return; } using (Lag.Do("存角色")) typeof(LevelManager).GetMethod("SaveMainCharacter", Any).Invoke(LevelManager.Instance, null); using (Lag.Do("收集存档")) SavesSystem.CollectSaveData(); using (Lag.Do("写存档")) SavesSystem.SaveFile(); }
        /// <summary>改了就立刻存。攒着等会儿再存的话，装备完马上出门或退回菜单，这次改动就丢了。</summary>
        private static void Touch() { dirty = true; Sync(); Commit(); Changed?.Invoke(); }

        public static long Funds => EconomyManager.Money + EconomyManager.Cash; public static long PriceOf(int n) => S == null ? 0 : O.Price * Math.Max(0, n - S.tickets);
        /// <summary>抽 n 次。先用券，不够的付现金。先在副本上抽好，付款成功才换上去，再立刻存盘；任何一步失败都等于没抽。返回空时 why 说明原因。</summary>
        public static List<Pull> Draw(int gun, int n, out string why)
        {
            why = null; if (S == null || Error != null || !InBase) { why = Ui.L("现在不能抽", "Not available now"); return null; } if (!Guns.Contains(gun)) { why = Ui.L("这把枪还没有皮肤", "No skin for this gun yet"); return null; } long cost = PriceOf(n); if (cost > Funds) { why = Ui.L($"还差 {cost - Funds:N0}", $"{cost - Funds:N0} short"); return null; }
            State copy; List<Pull> got; using (Lag.Do("算结果")) { copy = JsonConvert.DeserializeObject<State>(JsonConvert.SerializeObject(S)); got = Gacha.Draw(copy, O, gun, n); } copy.tickets -= Math.Min(n, copy.tickets); if (cost > 0 && !EconomyManager.Pay(new Cost(cost), true, true)) { why = Ui.L("付款没成功", "Payment failed"); return null; } S = copy; Touch(); return got;
        }
        public static Pull Buy(int gun, int color, bool fine) { if (S == null || Error != null || !InBase) return null; var copy = JsonConvert.DeserializeObject<State>(JsonConvert.SerializeObject(S)); var p = Gacha.Buy(copy, O, gun, color, fine); if (p == null) return null; S = copy; Touch(); return p; }
        /// <summary>who 是分屏里的第几位，0 是主角。</summary>
        public static void Wear(int gun, int id, int who = 0) { if (S == null || Error != null || !InBase) return; Gacha.Wear(S, gun, id, who); Touch(); }
        /// <summary>穿上或脱下成套的头盔背包。只换样子。</summary>
        public static void Dress(string set, bool on, int who = 0) { if (S == null || Error != null || !InBase) return; S.Dress(who, on && S.Suit(set) != null ? set : ""); Touch(); }
        public static void Flush() { if (commitAt >= 0) Commit(); }
    }
}
