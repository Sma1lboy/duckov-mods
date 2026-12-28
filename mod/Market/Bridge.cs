using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.BlackMarkets;
using Duckov.Economy;
using Duckov.Quests;
using Duckov.UI;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using ItemStatsSystem.Items;
using Market.Core;
using Saves;
using UnityEngine;

namespace Market
{
    /// <summary>规则和游戏之间的一层：读物品、扣钱、给货、上架扣物、跟着原版存档落盘。每笔买卖都在同一帧里做完，中间不等待，所以连点和存档都插不进来。</summary>
    internal static class Bridge
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic; private const string Inline = "Market_Inline";
        public static Engine Eng; public static string Error; public static string Folder; private static Store store; private static int slot; private static bool dirty; private static float commitAt = -1; private static Catalog catalog; private static SystemLanguage builtIn; private static LevelManager level;
        public static event Action Changed;
        /// <summary>第一个条件必须是 LevelInited：它只看登记过的关卡。LevelManager.Instance、AfterInit 和 CharacterMainControl.Main 在没有关卡时，每问一次都会把整个场景翻一遍，约 4 毫秒，主菜单里每帧问会掉一大半帧数。</summary>
        public static bool InBase => LevelManager.LevelInited && LevelManager.Instance != null && LevelManager.Instance.IsBaseLevel && LevelManager.AfterInit && !SceneLoader.IsSceneLoading && PlayerStorage.Inventory != null && !PlayerStorage.Loading;
        public static bool Open => Eng != null && Error == null && EXPManager.Level >= Engine.NeedLevel; public static int MaxListings => Engine.Slots(EXPManager.Level);
        private static bool Zh => Ui.Zh;

        // ---- 读物品 ----
        private static ItemDef Read(int id)
        {
            var p = ItemAssetsCollection.GetPrefab(id); if (p == null) return null; bool opens = p.UsageUtilities != null && p.UsageUtilities.behaviors.Any(b => b != null && (b is UseToCreateItem || b.GetType().Name == "SpawnEgg"));
            return new ItemDef { id = id, name = p.DisplayName ?? "", key = p.name, quality = p.Quality, value = p.Value, stack = Math.Max(1, p.MaxStackCount), pack = Math.Max(1, p.StackCount), dur = p.MaxDurability, repairable = p.Tags.Contains("Repairable"), sellable = p.CanBeSold, hasIcon = p.Icon != null, gun = p.GetComponent<ItemSetting_Gun>() != null, caliber = p.Constants.GetString("Caliber"), tags = p.Tags.Where(t => t != null).Select(t => t.name).ToArray(), opens = opens };
        }
        private static List<Part> Parts(Cost c) => (c.items ?? new Cost.ItemEntry[0]).Select(i => new Part(i.id, i.amount)).ToList();
        private static void BuildCatalog()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew(); var dyn = (System.Collections.IDictionary)typeof(ItemAssetsCollection).GetField("dynamicDic", Any).GetValue(null); var defs = new Dictionary<int, ItemDef>();
            foreach (var id in ItemAssetsCollection.Instance.entries.Select(e => e.typeID).Concat(dyn.Keys.Cast<int>()).Distinct()) try { var d = Read(id); if (d != null) defs[id] = d; } catch (Exception e) { Debug.LogWarning("[Market] 跳过物品 " + id + "：" + e.Message); }
            var scene = Resources.FindObjectsOfTypeAll<StockShop>().Where(s => s.gameObject.scene.IsValid()).ToList(); var shop = new List<(int, double)>();
            foreach (var p in StockShopDatabase.Instance.merchantProfiles) foreach (var e in p.entries) if (defs.TryGetValue(e.typeID, out var d)) shop.Add((e.typeID, d.value * (double)e.priceFactor)); foreach (var s in scene) foreach (var e in s.entries) if (defs.TryGetValue(e.ItemTypeID, out var d)) shop.Add((e.ItemTypeID, d.value * (double)e.PriceFactor));
            var over = new Dictionary<int, double>(); double factor = 0.5; foreach (var s in scene) { factor = Math.Max(factor, s.sellFactor); foreach (var o in s.overrideSellingPrice) over[o.typeID] = Math.Max(over.TryGetValue(o.typeID, out var v) ? v : 0, o.factor); }
            var recipes = new List<Recipe>(); foreach (var f in CraftingFormulaCollection.Instance.Entries) recipes.Add(new Recipe { kind = "合成", money = f.cost.money, input = Parts(f.cost), output = { new Part(f.result.id, f.result.amount) } }); foreach (var f in (DecomposeFormula[])typeof(DecomposeDatabase).GetField("entries", Any).GetValue(DecomposeDatabase.Instance)) if (f.valid) recipes.Add(new Recipe { kind = "拆解", input = { new Part(f.item, 1) }, output = Parts(f.result) });
            QuoteTable quotes = null; var file = Path.Combine(Folder ?? "", "prices.json"); if (File.Exists(file)) try { quotes = Newtonsoft.Json.JsonConvert.DeserializeObject<QuoteTable>(File.ReadAllText(file)); } catch (Exception e) { Debug.LogWarning("[Market] 价格表读不出来，全部用估价：" + e.Message); }
            catalog = Catalog.Build(defs.Values, shop, id => Math.Max(factor, over.TryGetValue(id, out var v) ? v : 0), recipes, quotes); builtIn = SodaCraft.Localizations.LocalizationManager.CurrentLanguage;
            var acc = catalog.all.Values.Where(e => e.CanBuy && e.cat == "acc").Select(e => ItemAssetsCollection.GetPrefab(e.Id)).ToList(); foreach (var e in catalog.all.Values.Where(e => e.CanBuy && e.def.gun)) { var p = ItemAssetsCollection.GetPrefab(e.Id); if (p.Slots != null) e.def.fits = p.Slots.Where(s => s != null).Select(s => acc.Where(a => { try { return a.Tags.Check(s.requireTags, s.excludeTags); } catch { return false; } }).Select(a => a.TypeID).ToArray()).ToArray(); }
            Debug.Log($"[Market] 价格表：{catalog.all.Count} 种能卖，{catalog.all.Values.Count(e => e.CanBuy)} 种能买，{catalog.all.Values.Count(e => e.FromQuote)} 种用挂单价，{watch.ElapsedMilliseconds} 毫秒");
        }

        // ---- 存读档 ----
        public static void Hook() { SavesSystem.OnCollectSaveData += Collect; SavesSystem.OnSetFile += Drop; }
        public static void Unhook() { SavesSystem.OnCollectSaveData -= Collect; SavesSystem.OnSetFile -= Drop; Drop(); }
        /// <summary>看价钱用的行情：在基地是现在的，出门后是出发那一刻的。只读。</summary>
        public static Engine Prices => Eng ?? old; private static Engine old;
        private static void Drop() { if (Eng != null) old = Eng; Eng = null; level = null; dirty = false; commitAt = -1; Error = null; }
        /// <summary>每次回到基地都从存档重新读，和原版一样，不拿内存里的旧状态接着用。</summary>
        public static void Tick()
        {
            if (level != null && LevelManager.Instance != level) Drop(); if (!InBase) return; if (level != LevelManager.Instance) { level = LevelManager.Instance; Load(); nextSync = Time.unscaledTime + 20; if (Eng != null && Error == null) { Kits.Tell(Eng); Sync(true); Announce(); } }
            if (Eng == null || Error != null) return; if (Time.unscaledTime >= nextSync) { nextSync = Time.unscaledTime + 20; Sync(); } if (commitAt >= 0 && Time.unscaledTime >= commitAt) Commit();
        }
        private static double told = -1; /// <summary>有新的新闻，进基地时说一次。</summary>
        private static void Announce() { var n = Eng.Hot; if (n == null || !Open || n.from == told) return; told = n.from; NotificationText.Push(Ui.L("交易行：", "Market: ") + Paper.Why(n) + Ui.L("，", ". ") + Paper.Head(n)); }
        private static float nextSync;
        private static void Load()
        {
            Error = null; Eng = null; dirty = false; slot = SavesSystem.CurrentSlot; store = new Store(Path.Combine(Application.persistentDataPath, "Market", "slot_" + slot));
            try
            {
                if (catalog == null || builtIn != SodaCraft.Localizations.LocalizationManager.CurrentLanguage) BuildCatalog(); var spare = SavesSystem.Load<string>(Inline); var s = !string.IsNullOrEmpty(spare) ? Newtonsoft.Json.JsonConvert.DeserializeObject<State>(spare) : store.Read(SavesSystem.Load<string>(Store.Key));
                if (s == null) { long raid = RaidUtilities.CurrentRaid.ID; s = new State { seed = Engine.Hash(0x4D4B, slot, raid, EXPManager.EXP), raid = raid, utc = DateTime.UtcNow.Ticks }; } Eng = new Engine(catalog, s);
            }
            catch (Exception e) { Error = e.Message; Eng = catalog != null ? new Engine(catalog, new State()) : null; Debug.LogError("[Market] 读取失败，交易行先关着，不会覆盖原来的记录：" + e); }
        }
        /// <summary>clock 为真时对一次游戏里的钟：只在进基地和打开界面时对，差不到两小时就不动，免得看着看着、存读一次价格就变。</summary>
        public static void Sync(bool clock = false)
        {
            var s = Eng.s; var want = new HashSet<int>(QuestManager.GetAllRequiredItems()); var w = ItemWishlist.Instance; if (w != null) foreach (var id in catalog.all.Keys) if (w.IsBuildingRequired(id)) want.Add(id); if (clock) { double now = ((GameClock.Now.TotalHours - s.clock) % 168 + 168) % 168, gap = Math.Abs(now - s.phase); if (s.phase < 0 || Math.Min(gap, 168 - gap) >= 2) s.phase = now; } Eng.World(want, Math.Max(0, s.phase));
            Eng.blackDemand.Clear(); var bm = BlackMarket.Instance; if (bm != null) { var f = typeof(BlackMarket.DemandSupplyEntry).GetField("priceFactor", Any); foreach (var d in bm.Demands) if (d.Remaining > 0) Eng.blackDemand[d.ItemID] = ItemAssetsCollection.GetMetaData(d.ItemID).priceEach * (double)(float)f.GetValue(d); foreach (var d in bm.Supplies) Eng.SeeBlackSupply(d.ItemID, ItemAssetsCollection.GetMetaData(d.ItemID).priceEach * (double)(float)f.GetValue(d)); }
            int claims = s.claims.Count(c => c.item != null); int sold = Eng.Sync(RaidUtilities.CurrentRaid.ID, DateTime.UtcNow); dirty = true; if (sold > 0) NotificationText.Push(Ui.L($"交易行：东西卖出去了，有 {s.Due:N0} 待领取", $"Market: items sold, {s.Due:N0} to collect")); else if (s.claims.Count(c => c.item != null) > claims) NotificationText.Push(Ui.L("交易行：有挂单到期，东西在待领取里", "Market: a listing expired. Collect the item")); foreach (var x in s.watch) if (!x.told && Cheapest(x.id) is double p && p <= x.price) { x.told = true; NotificationText.Push(Ui.L($"交易行：{ItemAssetsCollection.GetMetaData(x.id).DisplayName} 降到 {p:N0} 了", $"Market: {ItemAssetsCollection.GetMetaData(x.id).DisplayName} is down to {p:N0}")); } Changed?.Invoke();
        }

        // ---- 关注和「适合你」 ----
        public static double? Cheapest(int id) { var o = Eng.Offers(Eng.cat.Get(id)).FirstOrDefault(z => z.parts.Length == 0 && z.dur > 0.8); return o?.price; }
        public static Watch Watching(int id) => Eng.s.watch.FirstOrDefault(x => x.id == id);
        public static void Follow(int id, double price) { var x = Watching(id); if (x == null) Eng.s.watch.Add(x = new Watch { id = id }); x.price = Engine.Tick(Eng.cat.Get(id), price); x.told = Cheapest(id) is double p && p <= x.price; Touch(); }
        public static void Unfollow(int id) { Eng.s.watch.RemoveAll(x => x.id == id); Touch(); }
        /// <summary>现在用得上的东西：任务、建造、升级要的，自己枪的子弹，治疗药。数字小的排前面，20 到 29 是建造和升级。</summary>
        public static Dictionary<int, (int order, string why)> ForYou()
        {
            var d = new Dictionary<int, (int, string)>(); void Add(int id, int order, string why) { var e = Eng.cat.Get(id); if (e != null && e.CanBuy && !d.ContainsKey(id)) d[id] = (order, why); } foreach (var id in QuestManager.GetAllRequiredItems()) Add(id, 0, Ui.L("任务要", "Quest")); 
            var me = CharacterMainControl.Main != null ? CharacterMainControl.Main.CharacterItem : null; var guns = new List<Item>(); if (me != null) { foreach (var s in me.Slots) if (s != null && s.Content != null) guns.Add(s.Content); guns.AddRange(me.Inventory.Where(i => i != null)); } guns = guns.Where(i => i.GetComponent<ItemSetting_Gun>() != null).ToList(); if (guns.Count == 0) guns = Mine().Where(i => i.GetComponent<ItemSetting_Gun>() != null).ToList();
            var cal = new HashSet<string>(guns.Select(i => i.Constants.GetString("Caliber")).Where(c => !string.IsNullOrEmpty(c))); foreach (var e in Eng.cat.all.Values) { if (e.cat == "ammo" && e.def.caliber != null && cal.Contains(e.def.caliber)) Add(e.Id, 10 - Math.Min(6, Math.Max(0, e.def.quality)), Ui.L("你的枪能用", "Fits your gun")); else if (Kinds.Of(e.def).sub == "heal") Add(e.Id, 30, Ui.L("治疗", "Healing")); } 
            foreach (var id in Eng.wanted) Add(id, 20, Ui.L("建造要", "Build"));
            foreach (var t in UnityEngine.Object.FindObjectsOfType<Duckov.PerkTrees.PerkTree>()) foreach (var p in t.Perks) if (p != null && !p.Unlocked && !p.Unlocking && p.Requirement != null && p.Requirement.level <= EXPManager.Level && p.AreAllParentsUnlocked()) foreach (var i in p.Requirement.cost.items ?? new Cost.ItemEntry[0]) Add(i.id, 21, Ui.L("升级要", "Upgrade"));
            return d;
        }
        /// <summary>身上和仓库里的枪，每种一把。</summary>
        public static List<(int id, string name, string caliber)> Guns() { try { return Mine().Where(i => i.GetComponent<ItemSetting_Gun>() != null).GroupBy(i => i.TypeID).Select(g => (g.Key, g.First().DisplayName, g.First().Constants.GetString("Caliber") ?? "")).OrderBy(g => g.Key).ToList(); } catch (Exception e) { Debug.LogError("[Market] " + e); return new List<(int, string, string)>(); } }
        private static readonly Dictionary<int, HashSet<int>> fits = new Dictionary<int, HashSet<int>>();
        /// <summary>能装在这把枪上的、交易行有的配件。</summary>
        public static HashSet<int> Fits(int gun)
        {
            if (fits.TryGetValue(gun, out var got)) return got; var set = new HashSet<int>(); var p = ItemAssetsCollection.GetPrefab(gun); if (p != null && p.Slots != null) foreach (var e in Eng.cat.all.Values.Where(e => e.CanBuy && Kinds.Of(e.def).group == "acc")) { var a = ItemAssetsCollection.GetPrefab(e.Id); if (a != null && p.Slots.Any(s => { try { return s != null && a.Tags.Check(s.requireTags, s.excludeTags); } catch { return false; } })) set.Add(e.Id); } return fits[gun] = set;
        }
        /// <summary>分屏时，界面是不是玩家 1 以外的人开的。</summary>
        public static bool Extra => Coop && coop.Assembly.GetType("LocalCoop.Screens")?.GetProperty("ByExtra", Any)?.GetValue(null) as bool? == true;
        /// <summary>打开界面的人的手柄；键鼠时为空。</summary>
        public static UnityEngine.InputSystem.Gamepad Pad { get { if (!Coop) return UnityEngine.InputSystem.Gamepad.current; var o = coop.Assembly.GetType("LocalCoop.Screens")?.GetProperty("Owner", Any)?.GetValue(null); return o?.GetType().GetField("Pad", Any)?.GetValue(o) as UnityEngine.InputSystem.Gamepad; } }
        private static void Collect()
        {
            if (Eng == null || Error != null || !dirty || slot != SavesSystem.CurrentSlot || level == null) return;
            try { SavesSystem.Save(Store.Key, store.Write(Eng.s)); if (!string.IsNullOrEmpty(SavesSystem.Load<string>(Inline))) SavesSystem.Save(Inline, ""); dirty = false; var main = Path.Combine(Application.persistentDataPath, SavesSystem.CurrentFilePath); try { store.Clean(Directory.GetFiles(Path.GetDirectoryName(main), Path.GetFileName(main) + "*")); } catch (Exception e) { Debug.LogWarning("[Market] 清理旧记录：" + e.Message); } }
            catch (Exception e) { Debug.LogError("[Market] 自己的文件写不进去，这次放进原版存档里：" + e); SavesSystem.Save(Inline, Newtonsoft.Json.JsonConvert.SerializeObject(Eng.s)); }
        }
        /// <summary>搬过东西，稍后跟着整档保存一次。</summary>
        public static void Dirty() => Touch(); private static readonly Dictionary<int, ItemDef> read = new Dictionary<int, ItemDef>(); public static ItemDef Def(int id) { var e = Prices?.cat.Get(id); if (e != null) return e.def; if (!read.TryGetValue(id, out var d)) read[id] = d = Read(id); return d; }
        private static void Touch() { dirty = true; commitAt = Time.unscaledTime + 0.8f; Changed?.Invoke(); }
        /// <summary>和原版黑市一样整档保存：角色、仓库、钱、挂单一起落盘。</summary>
        public static void Commit()
        { commitAt = -1; if (!InBase || SavesSystem.IsSaving) return; var w = System.Diagnostics.Stopwatch.StartNew(); typeof(LevelManager).GetMethod("SaveMainCharacter", Any).Invoke(LevelManager.Instance, null); SavesSystem.CollectSaveData(); SavesSystem.SaveFile(); Debug.Log($"[Market] 已保存，{w.ElapsedMilliseconds} 毫秒"); }
        public static void Flush() { if (commitAt >= 0) Commit(); }

        // ---- 物品和记录互转 ----
        public static Goods Pack(Item i)
        {
            var g = new Goods { id = i.TypeID, n = i.Stackable ? i.StackCount : 1, d = i.UseDurability ? Mathf.Clamp01(i.Durability / i.MaxDurability) : 1 }; foreach (var v in i.Variables) g.vars.Add(new Var { k = v.Key, t = (int)v.DataType, v = Convert.ToBase64String(v.GetRawCopied()), s = v.Display });
            if (i.Slots != null) foreach (var s in i.Slots) if (s != null && s.Content != null) g.slots.Add(new Core.Slot { k = s.Key, item = Pack(s.Content) }); if (i.Inventory != null) { for (int p = 0; p <= i.Inventory.GetLastItemPosition(); p++) { var x = i.Inventory[p]; if (x != null) g.bag.Add(new Cell { p = p, item = Pack(x) }); } g.locks = new List<int>(i.Inventory.lockedIndexes); } return g;
        }
        /// <summary>还原成真的物品。所属模组没启用时返回空，记录原样留着。</summary>
        public static Item Unpack(Goods g)
        {
            if (g.Tree().Any(x => ItemAssetsCollection.GetPrefab(x.id) == null)) return null; var data = new ItemTreeData(); int next = 1; int Add(Goods x)
            {
                var e = new ItemTreeData.DataEntry { instanceID = next++, typeID = x.id, inventorySortLocks = new List<int>(x.locks) }; data.entries.Add(e); bool counted = false; foreach (var v in x.vars) { var raw = Convert.FromBase64String(v.v); if (v.k == "Count") { raw = BitConverter.GetBytes(x.n); counted = true; } e.variables.Add(new CustomData(v.k, (CustomDataType)v.t, raw) { Display = v.s }); } if (!counted && x.n > 1) e.variables.Add(new CustomData("Count", x.n));
                foreach (var s in x.slots) e.slotContents.Add(new ItemTreeData.SlotInstanceIDPair(s.k, Add(s.item))); foreach (var c in x.bag) e.inventory.Add(new ItemTreeData.InventoryDataEntry(c.p, Add(c.item))); return e.instanceID;
            }
            data.rootInstanceID = Add(g); var task = ItemTreeData.InstantiateAsync(data); if (task.Status != UniTaskStatus.Succeeded) throw new InvalidOperationException("物品没能当场生成"); var item = task.GetAwaiter().GetResult(); foreach (var x in item.GetAllChildren()) x.Inspected = true; return item;
        }
        private static void Give(Item i) { if (!ItemUtilities.SendToPlayerCharacterInventory(i)) ItemUtilities.SendToPlayerStorage(i); }

        // ---- 四种操作。返回空表示成功，否则是给玩家看的原因 ----
        public static List<Item> Mine() => ItemUtilities.FindAllBelongsToPlayer(i => i != null && i.TypeID != EconomyManager.CashItemID);
        /// <summary>钥匙、任务或建造正要用的，要按住才上架。</summary>
        public static bool Careful(Goods g) => g.Tree().Any(x => Eng.wanted.Contains(x.id) || Eng.cat.Get(x.id)?.def.Precious == true);
        public static string Refuse(Item i) { if (i.Tags.Contains("Quest")) return Ui.L("任务物品不能上架", "Quest items can't be listed"); if (!i.CanBeSold || Eng.cat.Get(i.TypeID) == null) return Ui.L("这个不能上架", "Can't be listed"); foreach (var x in i.GetAllChildren()) if (!x.CanBeSold || Eng.cat.Get(x.TypeID) == null) return Ui.L($"先拆下 {x.DisplayName}", $"Remove {x.DisplayName} first"); return null; }
        private static string Closed() => Error != null ? Ui.L("交易行记录读不出来，先停用", "Market records can't be read") : !InBase || Eng == null ? Ui.L("现在不能交易", "Not available now") : !Open ? Ui.L($"{Engine.NeedLevel} 级开放", $"Opens at level {Engine.NeedLevel}") : null;

        public static string Buy(Offer want, int n)
        {
            var no = Closed(); if (no != null) return no; var o = Eng.Recheck(want); if (o == null) return Ui.L("这份货刚被别人买走", "Someone else just bought it"); n = Mathf.Clamp(n, 1, o.left); long total = Engine.Total(o.price, n); if (!new Cost(total).Enough) return Ui.L("钱不够", "Not enough money"); var made = new List<Item>();
            try
            {
                for (int left = n; left > 0;) { var i = ItemAssetsCollection.InstantiateSync(o.id); made.Add(i); int k = i.Stackable ? Mathf.Min(left, i.MaxStackCount) : 1; if (i.Stackable) i.StackCount = k; left -= k; if (i.UseDurability) i.Durability = i.MaxDurability * (float)o.dur; i.Inspected = true; i.FromInfoKey = "UI_Trade"; foreach (var pid in o.parts) { var a = ItemAssetsCollection.InstantiateSync(pid); a.Inspected = true; a.FromInfoKey = "UI_Trade"; made.Add(a); var s = i.Slots?.FirstOrDefault(x => x != null && x.Content == null && x.CanPlug(a)); if (s != null && s.Plug(a, out _)) made.Remove(a); } }
                if (!EconomyManager.Pay(new Cost(total), true, true)) throw new InvalidOperationException("付款失败");
            }
            catch (Exception e) { foreach (var i in made) if (i != null) i.DestroyTree(); Debug.LogError("[Market] 购买取消：" + e); return Ui.L("没买成，钱没有扣", "Purchase failed. You were not charged"); }
            Eng.Took(o, n); foreach (var i in made) try { Give(i); } catch (Exception e) { Debug.LogError("[Market] 送货时有模组报错：" + e); if (i != null && i.InInventory == null && i.PluggedIntoSlot == null && i.StackCount > 0) Eng.s.claims.Add(Lost(i)); } Touch(); return null;
        }
        private static Claim Lost(Item i) { var c = new Claim { item = Pack(i), why = "buy", at = Eng.s.clock }; i.DestroyTree(); return c; }

        public static string List(Item i, int n, double price)
        {
            var no = Closed(); if (no != null) return no; if (i == null || !Mine().Contains(i)) return Ui.L("东西不在仓库或背包里了", "That item has moved"); no = Refuse(i); if (no != null) return no; if (Eng.s.listings.Count >= MaxListings) return Ui.L("摊位满了", "No free stall"); if (price <= 0) return Ui.L("先定个价", "Set a price first");
            var g = Pack(i); n = Mathf.Clamp(n, 1, g.n); if (!Eng.Sellable(g)) return Ui.L("这个不能上架", "Can't be listed"); if (n < g.n) { g.n = n; i.StackCount -= n; } else { i.Detach(); i.DestroyTree(); } Eng.List(g, price); Touch(); return null;
        }
        public static string Cancel(int no) { var why = Error != null || Eng == null || !InBase ? Closed() : null; if (why != null) return why; if (!Eng.Cancel(no)) return Ui.L("已经卖掉了", "Already sold"); Touch(); return null; }
        public static string Reprice(int no, double price) { var why = Error != null || Eng == null || !InBase ? Closed() : null; if (why != null) return why; if (!Eng.Reprice(no, price)) return Ui.L("已经卖掉了", "Already sold"); Touch(); return null; }
        /// <summary>领钱和退回的东西；不指定就全领。东西放不下的进原版的待领取柜。</summary>
        public static string Claim(Claim one = null)
        {
            if (Error != null || Eng == null || !InBase) return Closed(); var s = Eng.s; if (one != null && !s.claims.Contains(one)) return Ui.L("已经领过了", "Already collected"); int stuck = 0;
            foreach (var c in one != null ? new List<Claim> { one } : s.claims.Where(c => c.item != null).ToList()) { if (c.item == null) continue; Item i; try { i = Unpack(c.item); } catch (Exception e) { Debug.LogError("[Market] 领取：" + e); i = null; } if (i == null) { stuck++; continue; } s.money += c.money; s.claims.Remove(c); Give(i); }
            if (one == null) { long all = s.Due; if (all > 0 && EconomyManager.Add(all)) Eng.Collect(); } else { long part = one.item == null ? one.money : s.claims.Contains(one) ? 0 : one.money; if (part > 0 && EconomyManager.Add(part)) { if (one.item == null) s.claims.Remove(one); else s.money -= part; } }
            Touch(); return stuck > 0 ? Ui.L($"有 {stuck} 件属于没启用的模组，先替你留着", $"{stuck} item(s) belong to a disabled mod and stay here") : null;
        }
        /// <summary>只领钱，退回来的东西留着。返回领到多少。</summary>
        public static long Cashin() { if (Error != null || Eng == null || !InBase) return 0; long all = Eng.s.Due; if (all <= 0 || !EconomyManager.Add(all)) return 0; Eng.Collect(); Touch(); return all; }
        /// <summary>右键菜单里显示的原因；能上架返回空。</summary>
        public static string Blocked(Item i) => Closed() ?? (i.NeedInspection ? Ui.L("还没检查过", "Not inspected yet") : Refuse(i));
        public static string Listed() => Ui.L($"已上架，摊位 {Eng.s.listings.Count}/{MaxListings}", $"Listed. Stalls {Eng.s.listings.Count}/{MaxListings}");
        /// <summary>等着领的有几笔，入口上的小数字。</summary>
        public static int Waiting => Eng == null || Error != null ? 0 : Eng.s.claims.Count + Eng.s.listings.Count(l => l.due > 0) + (Eng.s.money > 0 ? 1 : 0);
        /// <summary>主菜单用：看一眼当前存档里有几笔等着领，不启动交易行。</summary>
        public static int Peek() { try { var s = new Store(Path.Combine(Application.persistentDataPath, "Market", "slot_" + SavesSystem.CurrentSlot)).Read(SavesSystem.Load<string>(Store.Key)); return s == null ? 0 : s.claims.Count + s.listings.Count(l => l.due > 0) + (s.money > 0 ? 1 : 0); } catch { return 0; } }
        private static Type coop; private static bool looked; public static bool Coop { get { if (!looked) { looked = true; /* 按类型找：合成版的程序集改叫 Coop，类型名没变 */ foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if ((coop = a.GetType("LocalCoop.Coop")) != null) break; } return coop != null && coop.GetProperty("Live", Any)?.GetValue(null) as bool? == true; } }
    }
}
