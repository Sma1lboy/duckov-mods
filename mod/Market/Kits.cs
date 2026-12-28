using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Economy;
using Duckov.UI;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using ItemStatsSystem.Items;
using Market.Core;
using Newtonsoft.Json;
using Saves;
using UnityEngine;

namespace Market
{
    /// <summary>
    /// 一键配装的游戏侧。每次出击自动记下带了什么；穿的时候从背包和仓库里找，换下来的回仓库。
    /// 方案里只有种类和数量，没有任何真东西，所以存在自己的文件里（persistentDataPath/Market/kits_N.json），丢了、旧了都不影响存档。
    /// 搬动全在一帧里做完：每一步都是「先放好再拿下一件」，放不下的回仓库，仓库满了进原版的待领取柜。
    /// </summary>
    internal static partial class Kits
    {
        private sealed class Book { /* 2：配装页改成整页那一版，格式只加不改 */ public int version; public List<Kit> sorties = new List<Kit>(), saved = new List<Kit>(); /* 上一局搜到的，回基地告诉交易行 */ public string map; public List<int> finds = new List<int>(); /* 见过的种类，在几局里搜到过；现有的都算见过。没记过为空 */ public Dictionary<int, int> known; } private static Book book; private static int bookSlot = -1; private static bool fresh; public const int MostSaved = 12, MostSorties = 3;
        public static bool Again; /* 结算页点了「照原样再来一套」，回基地就穿 */ public static event Action Changed;
        private static string PathOf => System.IO.Path.Combine(Application.persistentDataPath, "Market", "kits_" + SavesSystem.CurrentSlot + ".json");
        private static Book Now { get { if (book != null && bookSlot == SavesSystem.CurrentSlot) return book; bookSlot = SavesSystem.CurrentSlot; book = null; foreach (var f in new[] { PathOf, PathOf + ".bak" }) if (book == null && File.Exists(f)) try { book = JsonConvert.DeserializeObject<Book>(File.ReadAllText(f)); } catch (Exception e) { Debug.LogWarning("[Market] 配装读不出来：" + e.Message); } if (book == null && File.Exists(PathOf)) try { File.Copy(PathOf, PathOf + ".broken", true); } catch { } /* 读不出来的那份另存一份，不会被空的盖掉 */ book = book ?? new Book(); book.sorties = Clean(book.sorties); book.saved = Clean(book.saved); return book; } }
        private static void Write() { try { var f = PathOf; Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f)); if (Now.version < 2) { if (File.Exists(f)) File.Copy(f, f + ".v1", true); Now.version = 2; } /* 第一次写之前，把旧版那份留着 */ File.WriteAllText(f + ".tmp", JsonConvert.SerializeObject(Now)); if (File.Exists(f)) File.Replace(f + ".tmp", f, f + ".bak"); else File.Move(f + ".tmp", f); } catch (Exception e) { Debug.LogError("[Market] 配装写不进去：" + e.Message); } Changed?.Invoke(); }
        public static IReadOnlyList<Kit> Sorties => Now.sorties; public static IReadOnlyList<Kit> Saved => Now.saved; public static Kit Last => Now.sorties.FirstOrDefault();

        public static void Hook() { RaidUtilities.OnNewRaid += NewRaid; SavesSystem.OnCollectSaveData += Remember; LevelManager.OnAfterLevelInitialized += Landed; LevelManager.OnEvacuated += Out; } public static void Unhook() { RaidUtilities.OnNewRaid -= NewRaid; SavesSystem.OnCollectSaveData -= Remember; LevelManager.OnAfterLevelInitialized -= Landed; LevelManager.OnEvacuated -= Out; }
        private static void NewRaid(RaidUtilities.RaidInfo _) => fresh = true;
        private static void Landed() { if (!fresh || LevelManager.Instance == null || !LevelManager.Instance.IsRaidMap) return; fresh = false; try { var k = Snap(); if (k.Empty) return; var s = SceneInfoCollection.GetSceneInfo(Duckov.Scenes.MultiSceneCore.MainSceneID); k.name = s != null ? s.DisplayName : ""; k.map = Duckov.Scenes.MultiSceneCore.MainSceneID; var list = Now.sorties; list.RemoveAll(x => x.Mark == k.Mark); list.Insert(0, k); while (list.Count > MostSorties) list.RemoveAt(list.Count - 1); Write(); } catch (Exception e) { Debug.LogError("[Market] 记出击装备：" + e); } }

        /// <summary>撤离：带出来比带进去多的，记成这张图的收获。</summary>
        private static void Out(EvacuationInfo _) { try { var last = Last; if (last == null || Me == null) return; var had = last.brought.ToDictionary(b => b.id, b => b.n); foreach (var p in last.worn) foreach (var g in p.item.Tree()) had[g.id] = (had.TryGetValue(g.id, out var h) ? h : 0) + g.n; var got = new List<int>(); foreach (var g in Me.Inventory.Where(i => i != null).GroupBy(i => i.TypeID)) { int more = g.Sum(Count) - (had.TryGetValue(g.Key, out var h) ? h : 0); if (more > 0) for (int i = 0; i < Math.Min(more, 5); i++) got.Add(g.Key); } Now.map = Duckov.Scenes.MultiSceneCore.MainSceneID; if (Now.known != null) Core.Spare.See(Now.known, got); Now.finds = got; Write(); } catch (Exception e) { Debug.LogError("[Market] 记收获：" + e); } }
        /// <summary>把上一局的收获交给交易行，只交一次。</summary>
        /// <summary>这一种在几局里见过。第一次问时，把现在有的都记成见过。</summary>
        public static int Seen(int id) { Meet(); return Now.known.TryGetValue(id, out var n) ? n : 0; } private static void Meet() { if (Now.known != null || !Bridge.InBase) return; var had = Now.finds; Now.known = Belongings().Select(o => o.id).Distinct().Where(i => !had.Contains(i)).ToDictionary(i => i, i => 2); Core.Spare.See(Now.known, had); Write(); }
        public static void Tell(Engine en) { if (Now.finds.Count == 0) return; en.Found(Now.map, Now.finds); Now.finds = new List<int>(); Write(); }
        public static bool Stays(Item i) => Stay(i);

        // ---- 局内估一估：出门时仓库里有什么，还差多少钱 ----
        private static List<Own> stash; private static int stashSlot = -1;
        /// <summary>在基地每次存档时记一份仓库清单（只记种类和数量），阵亡结算页要用。身上的不算，那些丢了。</summary>
        private static void Remember() { try { if (!Bridge.InBase) return; Meet(); stash = Belongings().Where(o => o.slot == null && !o.bag).ToList(); foreach (var o in stash) o.tag = null; stashSlot = SavesSystem.CurrentSlot; } catch (Exception e) { Debug.LogWarning("[Market] 记仓库：" + e.Message); } }
        /// <summary>照这一套再来，仓库凑不齐的有几样、大约多少钱。没记过仓库时返回 -1。</summary>
        public static (int n, long cost) Guess(Kit k)
        { if (stash == null || stashSlot != SavesSystem.CurrentSlot) return (-1, 0); var own = new List<Own>(stash); if (Me != null) { foreach (var s in Me.Slots) if (s != null && s.Content != null) own.Add(Read(s.Content, s.Key, false)); foreach (var i in Me.Inventory) if (i != null) own.Add(Read(i, null, true)); } foreach (var o in own) o.tag = null; var f = Fitting.Of(k, own, Like); return (f.Lacks.GroupBy(r => r.id).Count(), (long)f.Lacks.Sum(r => Unit(r.id) * r.Lack)); }

        // ---- 读身上 ----
        private static Item Me => CharacterMainControl.Main != null ? CharacterMainControl.Main.CharacterItem : null;
        /// <summary>留在背包里不动的：任务物品、钥匙、粘在身上的、现金。</summary>
        private static bool Stay(Item i) => i.Sticky || i.TypeID == EconomyManager.CashItemID || i.Tags.Contains("Quest") || i.Tags.Contains("Key") || i.Tags.Contains("SpecialKey");
        public static Kit Snap()
        {
            var k = new Kit { id = Guid.NewGuid().ToString("N").Substring(0, 8), when = DateTime.Now.ToString("MM-dd HH:mm") }; if (Me == null) return k;
            foreach (var s in Me.Slots) if (s != null && s.Content != null) { var g = Kit.Bare(Bridge.Pack(s.Content)); if (s.Content.GetComponent<ItemSetting_Gun>() == null) g.bag.Clear(); k.worn.Add(new Kit.Piece { slot = s.Key, item = g }); } else if (s != null) k.empty.Add(s.Key);
            foreach (var g in Me.Inventory.Where(i => i != null).GroupBy(i => i.TypeID)) { var l = new Kit.Load { id = g.Key, n = g.Sum(Count) }; k.brought.Add(l); if (!Stay(g.First()) && Useful(g.Key)) k.bag.Add(new Kit.Load { id = l.id, n = l.n }); } return k;
        }
        /// <summary>打仗用得上的才算配装：枪、弹、甲、药、吃喝、投掷物、配件、工具、图腾。收藏品和材料不算，不会花钱去补一支钢笔。</summary>
        private static bool Useful(int id) { var d = Bridge.Def(id); if (d == null) return false; var k = Kinds.Of(d); return k.group != "misc" && k.group != "key" && (k.group != "stuff" || k.sub == "tool" && !d.Has("Material") || k.sub == "totem"); }
        private static float Guard(Item p) => p.Modifiers == null ? 0 : p.Modifiers.Where(m => m.Key == "HeadArmor" || m.Key == "BodyArmor").Sum(m => m.Value);
        private static int Count(Item i) => i.Stackable ? i.StackCount : 1; private static double Dur(Item i) => i.UseDurability && i.MaxDurability > 0 ? Mathf.Clamp01(i.Durability / i.MaxDurability) : 1;
        private static Own Read(Item i, string slot, bool bag)
        { var o = new Own { id = i.TypeID, n = Count(i), d = Dur(i), slot = slot, bag = bag, tag = i }; void Down(Item x, string at) { if (x.Slots != null) foreach (var s in x.Slots) if (s != null && s.Content != null) { o.parts[at + s.Key] = s.Content.TypeID; Down(s.Content, at + s.Key + "/"); } } Down(i, ""); if (i.GetComponent<ItemSetting_Gun>() != null && i.Inventory != null) foreach (var g in i.Inventory.Where(b => b != null).GroupBy(b => b.TypeID)) o.parts["#" + g.Key] = g.Sum(Count); return o; }
        /// <summary>身上、背包和仓库里的东西。装着东西的背包排在后面用；安全箱不动。</summary>
        public static List<Own> Belongings()
        { var l = new List<Own>(); if (Me == null) return l; foreach (var s in Me.Slots) if (s != null && s.Content != null) l.Add(Read(s.Content, s.Key, false)); foreach (var i in Me.Inventory) if (i != null) l.Add(Read(i, null, true)); if (PlayerStorage.Inventory != null) foreach (var i in PlayerStorage.Inventory) if (i != null && !i.NeedInspection) l.Add(Read(i, null, false)); if (later != null) foreach (var i in later) if (Loose1(i)) l.Add(Read(i, null, false)); foreach (var t in PlayerStorage.IncomingItemBuffer) try { var o = Read(t); if (o != null) l.Add(o); } catch (Exception e) { Debug.LogWarning("[Market] 待领取柜：" + e.Message); } return l.OrderBy(o => o.tag is Item i && Packed(i)).ToList(); }
        /// <summary>原版待领取柜里的一件：仓库满了，东西会进那里。</summary>
        private static Own Read(ItemTreeData t)
        {
            var root = t?.RootData; if (root == null) return null; var o = new Own { id = root.typeID, n = Math.Max(1, root.StackCount), tag = t }; var p = ItemAssetsCollection.GetPrefab(o.id); if (p == null) return null; if (p.UseDurability && p.MaxDurability > 0) { var v = root.variables.FirstOrDefault(x => x.Key == "Durability"); if (v != null) o.d = Mathf.Clamp01(v.GetFloat() / p.MaxDurability); }
            void Down(ItemTreeData.DataEntry e, string at) { foreach (var s in e.slotContents) { var x = t.GetEntry(s.instanceID); if (x == null) continue; o.parts[at + s.slot] = x.typeID; Down(x, at + s.slot + "/"); } } Down(root, ""); if (p.GetComponent<ItemSetting_Gun>() != null) foreach (var g in root.inventory.Select(i => t.GetEntry(i.instanceID)).Where(x => x != null).GroupBy(x => x.typeID)) o.parts["#" + g.Key] = g.Sum(x => Math.Max(1, x.StackCount)); return o;
        }
        /// <summary>拿到手里：仓库或背包里的直接取；待领取柜里的当场生成并销掉那一条。多出来的放回去。</summary>
        private static Item Grab(Own o, int n)
        { if (o.tag is Item i) return i == null ? null : Take(i, n); if (!(o.tag is ItemTreeData t)) return null; int at = PlayerStorage.IncomingItemBuffer.IndexOf(t); if (at < 0) return null; var task = ItemTreeData.InstantiateAsync(t); if (task.Status != UniTaskStatus.Succeeded) return null; var x = task.GetAwaiter().GetResult(); if (x == null) return null; PlayerStorage.IncomingItemBuffer.RemoveAt(at); o.tag = x; var one = Take(x, n); if (one != x) Home(x); return one; }
        private static bool Packed(Item i) => i.Tags.Contains("Backpack") && i.PluggedIntoSlot == null && i.Inventory != null && i.Inventory.Any(x => x != null);

        /// <summary>第二种能不能顶第一种：同一个槽、同一小类；枪要同口径，甲和头盔等级最多差两级。越小越像。</summary>
        public static double Like(int want, int other, string slot)
        {
            if (want == other) return 0; var a = ItemAssetsCollection.GetPrefab(want); var b = ItemAssetsCollection.GetPrefab(other); if (a == null || b == null) return -1; var da = Bridge.Def(want); var db = Bridge.Def(other); if (da == null || db == null || Kinds.Of(da) != Kinds.Of(db) || Kinds.Of(da).sub == "x" && slot == null) return -1;
            if (slot != null) { var s = Me?.Slots?.GetSlot(slot); if (s == null || !b.Tags.Check(s.requireTags, s.excludeTags)) return -1; } var kind = Kinds.Of(da); if (!(kind.group == "ammo" || kind.group == "gun" && kind.sub != "throw" || kind.sub == "Armor" || kind.sub == "Helmat" || kind.sub == "Backpack" || kind.sub == "heal")) return -1; if (Guard(a) > 0 && Guard(b) < Guard(a) - 1.5f) return -1; if (da.gun && da.caliber != db.caliber) return -1; int gap = Math.Abs(Kinds.Level(da) - Kinds.Level(db)); if (gap > 2) return -1; return gap + Math.Abs(Math.Log((db.value + 1.0) / (da.value + 1))) * 0.3;
        }
        public static Fitting Check(Kit k) => Fitting.Of(k, Belongings(), Like);

        // ---- 价钱 ----
        /// <summary>这一套值多少：按交易行均价，没有的按原版价。</summary>
        public static long Worth(Kit k) => (long)(k.worn.Sum(p => p.item.Tree().Sum(g => Unit(g.id) * g.n)) + k.bag.Sum(b => Unit(b.id) * b.n));
        public static double Unit(int id) { var e = Bridge.Prices?.cat.Get(id); return e != null ? Bridge.Prices.Mean(e) : ItemAssetsCollection.GetMetaData(id).priceEach; }
        /// <summary>现在能从哪买：交易行的每一家，和场景里的商人。</summary>
        private static List<Supply> Sources(int id)
        {
            var l = new List<Supply>(); if (Bridge.Open) { var e = Bridge.Eng.cat.Get(id); if (e != null) foreach (var o in Bridge.Eng.Offers(e, Ui.Zh)) if (o.parts.Length == 0 && o.dur >= 0.6) l.Add(new Supply { id = id, each = o.price, gives = 1, most = o.left, source = o }); }
            foreach (var shop in Shops()) foreach (var x in shop.entries) { if (x == null || x.ItemTypeID != id || !x.Show || x.CurrentStock <= 0 || !EconomyManager.IsUnlocked(id)) continue; var i = shop.GetItemInstanceDirect(id); if (i == null) continue; long p = shop.ConvertPrice(i); int n = Math.Max(1, Count(i)); l.Add(new Supply { id = id, each = (double)p / n, cost = p, gives = n, most = x.CurrentStock, source = shop }); } return l;
        }
        private static List<StockShop> shops; private static float shopsAt = -99; private static List<StockShop> Shops() { if (shops == null || Time.unscaledTime > shopsAt + 5 || shops.Any(s => s == null)) { shopsAt = Time.unscaledTime; shops = UnityEngine.Object.FindObjectsOfType<StockShop>().Where(s => s.entries != null).ToList(); } return shops; }

        /// <summary>一样缺的东西：缺多少、去哪买、多少钱、有没有便宜些的替代。</summary>
        public sealed class Gap { public Fitting.Row row; public int id, n, got; public long cost; public List<Supply> buy = new List<Supply>(); public int cheap; public long cheapCost; public bool Can => got >= n; public bool Market => buy.Any(b => b.source is Offer); public bool Shop => buy.Any(b => b.source is StockShop); }
        public static List<Gap> Gaps(Fitting f)
        {
            var l = new List<Gap>(); foreach (var g in f.Lacks.GroupBy(r => r.id)) { var r = g.First(); var x = new Gap { row = r, id = g.Key, n = g.Sum(q => q.Lack) }; x.buy = Supply.Fill(Sources(x.id), x.n, out x.got, out x.cost); if (!x.Can) { x.buy.Clear(); x.cost = 0; } Cheaper(x); l.Add(x); } return l;
        }
        private static void Cheaper(Gap x)
        {
            if (Bridge.Eng == null || x.row.kind == Fitting.Kind.Part) return; double best = x.Can ? x.cost * 0.75 : double.PositiveInfinity; if (x.Can && x.cost < 300) return; foreach (var c in Bridge.Eng.cat.all.Values.Where(e => e.CanBuy && e.Id != x.id && e.Fair < (x.Can ? Unit(x.id) : double.PositiveInfinity)).Select(e => (e, k: Like(x.id, e.Id, x.row.kind == Fitting.Kind.Worn ? x.row.slot : null))).Where(c => c.k >= 0).OrderBy(c => c.k).Take(8))
            { Supply.Fill(Sources(c.e.Id), x.n, out var got, out var cost); if (got < x.n || cost >= best) continue; x.cheap = c.e.Id; x.cheapCost = cost; return; }
        }
        /// <summary>把方案里的一种东西整个换成另一种。枪换了，旧枪的配件就不要了。</summary>
        public static Kit Swap(Kit k, Fitting.Row at, int to)
        {
            var n = JsonConvert.DeserializeObject<Kit>(JsonConvert.SerializeObject(k)); if (at.kind == Fitting.Kind.Worn) { var p = n.worn.First(w => w.slot == at.slot); if (to == 0) n.worn.Remove(p); else p.item = new Goods { id = to, bag = p.item.bag }; return n; }
            if (at.kind == Fitting.Kind.Part) { Cut(n.worn.First(w => w.slot == at.slot).item, at.path); return n; } foreach (var w in n.worn) { foreach (var c in w.item.bag) if (c.item.id == at.id) c.item.id = to; if (to == 0) w.item.bag.RemoveAll(c => c.item.id == 0); } foreach (var b in n.bag) if (b.id == at.id) b.id = to; n.bag = n.bag.Where(b => b.id != 0).GroupBy(b => b.id).Select(g => new Kit.Load { id = g.Key, n = g.Sum(b => b.n) }).ToList(); return n;
        }
        private static void Cut(Goods g, string path) { int i = path.IndexOf('/'); var head = i < 0 ? path : path.Substring(0, i); var s = g.slots.FirstOrDefault(x => x.k == head); if (s == null) return; if (i < 0) g.slots.Remove(s); else Cut(s.item, path.Substring(i + 1)); }

        public static bool Busy { get; private set; }
        /// <summary>把这一套缺的买齐。缺什么当场重算，不信页面上的旧清单：连点或者刚从别处买过，都不会再买一份。比页面上写的贵了就不买。</summary>
        public static UniTask<string> Buy(Kit plan, long most)
        {
            if (Busy) return UniTask.FromResult(Buying); var g = Gaps(Check(plan)).Where(x => x.Can).ToList(); long cost = g.Sum(x => x.cost); return cost > most ? UniTask.FromResult(Ui.L($"涨到 {cost:N0} 了，再看一眼", $"The price is now {cost:N0}, check again")) : Buy(g);
        }
        public static string Buying => Ui.L("正在买，稍等", "Still buying, one moment");
        /// <summary>照清单买。先看钱够不够买全部；买到的进背包或仓库。返回没买到的说明，空表示都到手了。</summary>
        private static async UniTask<string> Buy(List<Gap> gaps)
        {
            if (Busy) return Buying; long all = gaps.Sum(g => g.cost); if (all > 0 && !new Cost(all).Enough) return Ui.L($"钱不够，还差 {all - EconomyManager.Money - EconomyManager.Cash:N0}", $"Short by {all - EconomyManager.Money - EconomyManager.Cash:N0}"); Busy = true; var hush = new Hush(); var miss = new List<string>();
            try
            {
                foreach (var g in gaps) foreach (var b in g.buy)
                    { if (!Bridge.InBase) return Ui.L("离开基地了，没买完", "Left the base before finishing"); if (b.source is Offer o) { var no = Bridge.Buy(o, b.take); if (no != null) miss.Add(ItemAssetsCollection.GetMetaData(g.id).DisplayName); } else if (b.source is StockShop s) for (int i = 0; i < b.take; i++) { for (int w = 0; w < 120 && s != null && s.Busy; w++) await UniTask.Yield(); if (s == null || !await s.Buy(g.id)) { miss.Add(ItemAssetsCollection.GetMetaData(g.id).DisplayName); break; } } }
            }
            catch (Exception e) { Debug.LogError("[Market] 配装补货：" + e); miss.Add("…"); }
            finally { Busy = false; hush.Dispose(); } return miss.Count == 0 ? null : Ui.L("没买到：", "Couldn't buy: ") + string.Join(Ui.L("、", ", "), miss.Distinct());
        }

        /// <summary>搬一大批东西时，原版会一件弹一条「已存入自提柜」。这段时间的提示收成一句。</summary>
        internal sealed class Hush : IDisposable
        {
            private static readonly System.Reflection.FieldInfo field = typeof(NotificationText).GetField("pendingTexts", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic); private readonly string[] had; private readonly int buffer = PlayerStorage.IncomingItemBuffer.Count; private static Queue<string> Pending => field?.GetValue(null) as Queue<string>;
            public Hush() { had = Pending?.ToArray(); } public void Dispose() { var q = Pending; if (q == null || had == null) return; q.Clear(); foreach (var t in had) q.Enqueue(t); int n = PlayerStorage.IncomingItemBuffer.Count - buffer; if (n > 0) NotificationText.Push(Ui.L($"仓库满了，{n} 件先放在自提柜", $"Stash is full. {n} item(s) went to the pickup locker")); }
        }
        // ---- 穿 ----
        private static List<Item> later; /* 换下来的先拿着，全换完再一起放回仓库：腾出来的格子才算得上 */
        private static bool Loose1(Item i) => i != null && !i.IsBeingDestroyed && i.InInventory == null && i.PluggedIntoSlot == null && (!i.Stackable || i.StackCount > 0);
        private static void Home(Item i) { if (i == null) return; if (later == null) { ItemUtilities.SendToPlayerStorage(i); return; } i.Detach(); if (!later.Contains(i)) later.Add(i); }
        /// <summary>从一叠里拿 n 个。整叠都要就直接拿走。</summary>
        private static Item Take(Item i, int n) { if (!i.Stackable || i.StackCount <= n) { i.Detach(); return i; } var x = ItemAssetsCollection.InstantiateSync(i.TypeID); if (x == null) return null; i.StackCount -= n; x.StackCount = n; x.Inspected = true; return x; }
        /// <summary>按方案穿好。缺的跳过。返回还差几样。</summary>
        public static int Wear(Kit kit) { if (Me == null || !Bridge.InBase) return kit.worn.Count + kit.bag.Count; var no = Refuse(kit); if (no != null) { NotificationText.Push(no); return Check(kit).Lacks.Count(); }
            using (new Hush()) { later = new List<Item>(); try { return Dress(kit); } finally { var l = later; later = null; foreach (var i in l) if (Loose1(i)) try { ItemUtilities.SendToPlayerStorage(i); } catch (Exception e) { Debug.LogError("[Market] 放回仓库：" + e); } } } }
        private static int Dress(Kit kit)
        {
            var bag = Me.Inventory; var keep = kit.bag.ToDictionary(b => b.id, b => b.n); foreach (var p in kit.worn) foreach (var c in p.item.bag) keep[c.item.id] = (keep.TryGetValue(c.item.id, out var q) ? q : 0) + c.item.n;
            var first = Check(kit); var pack = first.rows.FirstOrDefault(r => r.kind == Fitting.Kind.Worn && r.slot == "Backpack"); bool swapPack = pack != null && pack.from.Count > 0 && pack.from[0].o.slot != "Backpack" || Extras(kit).Any(x => x.Key == "Backpack"); var spare = new HashSet<Item>(first.rows.Where(r => r.kind != Fitting.Kind.Bag && r.kind != Fitting.Kind.Mag).SelectMany(r => r.from).Select(x => x.o.tag as Item).Where(x => x != null));
            void Clear(bool all) { var have = new Dictionary<int, int>(); foreach (var i in bag.Where(i => i != null).ToList()) { if (Stay(i) || spare.Contains(i) || !all && Rests(kit, i)) continue; int id = i.TypeID, had = have.TryGetValue(id, out var h) ? h : 0; if (!all && keep.TryGetValue(id, out var need) && had < need) { have[id] = had + Count(i); continue; } Home(i); } }
            Clear(swapPack); // 换背包时，背包里的东西会跟着旧包走，所以先全放回仓库
            foreach (var r in first.rows.Where(r => r.kind == Fitting.Kind.Worn).OrderByDescending(r => r.slot == "Backpack")) { if (r.from.Count == 0) continue; var o = r.from[0].o; var s = Me.Slots.GetSlot(r.slot); if (s == null || o.tag is Item on && s.Content == on) continue; var it = Grab(o, 1); if (it == null) continue; if (!s.CanPlug(it)) { Home(it); continue; } if (!s.Plug(it, out var old)) { Home(it); continue; } if (old != null) Home(old); if (r.slot == "Backpack") Clear(false); }
            // 换下来的枪还拿在手里时，换成新的
            var me = CharacterMainControl.Main; var two = Check(kit); foreach (var r in two.rows.Where(r => r.kind == Fitting.Kind.Part && r.from.Count > 0)) { var host = Me.Slots.GetSlot(r.slot)?.Content; if (host == null || host.TypeID != r.host.id) continue; var s = Find(host, r.path); if (s == null) continue; var one = Grab(r.from[0].o, 1); if (one == null) continue; if (!s.Plug(one, out var old)) { Home(one); continue; } if (old != null) Home(old); }
            foreach (var p in kit.worn) { var gun = Me.Slots.GetSlot(p.slot)?.Content; var set = gun != null && gun.TypeID == p.item.id ? gun.GetComponent<ItemSetting_Gun>() : null; if (set != null) foreach (var c in p.item.bag) Load(gun, set, c.item.id); }
            foreach (var x in Extras(kit)) Home(x.Unplug()); // 这一套里空着的槽，身上多出来的脱下来回仓库
            Shrink(bag); // 换了小背包：先按新的格数收好再往里装。不然原版会在这一帧末尾把装不下的扔在地上
            foreach (var b in kit.bag) { int have = bag.Where(i => i != null && i.TypeID == b.id).Sum(Count); foreach (var o in Loose(b.id)) { if (have >= b.n) break; var x = Grab(o, Math.Min(b.n - have, o.n)); if (x == null) continue; int n = Count(x); if (!bag.AddAndMerge(x)) { Home(x); break; } have += n; } }
            if (me != null && (me.CurrentHoldItemAgent == null || me.CurrentHoldItemAgent.Item == null || me.CurrentHoldItemAgent.Item.GetComponent<ItemSetting_Gun>() == null)) try { me.SwitchToFirstAvailableWeapon(); } catch { } /* 阵亡回来手里是铲子，补好枪就换上 */ Bridge.Dirty(); Changed?.Invoke(); return Check(kit).Lacks.Count();
        }
        /// <summary>仓库和待领取柜里的这种东西，好的、零头先用。</summary>
        private static List<Own> Loose(int id) => Belongings().Where(o => o.id == id && !o.bag && o.slot == null).OrderByDescending(o => o.d).ThenBy(o => o.n).ToList();
        private static ItemStatsSystem.Items.Slot Find(Item host, string path) { ItemStatsSystem.Items.Slot s = null; foreach (var k in path.Split('/')) { s = host?.Slots?.GetSlot(k); if (s == null) return null; host = s.Content; } return s; }
        /// <summary>把弹匣压满：先清掉别的弹，再从背包、仓库里拿。</summary>
        private static void Load(Item gun, ItemSetting_Gun set, int ammo)
        {
            if (gun.Inventory == null) return; var prefab = ItemAssetsCollection.GetPrefab(ammo); if (prefab == null || prefab.Constants.GetString("Caliber") != gun.Constants.GetString("Caliber")) return; foreach (var x in gun.Inventory.Where(i => i != null && i.TypeID != ammo).ToList()) Home(x); int need = set.Capacity - gun.Inventory.Where(i => i != null).Sum(Count);
            foreach (var o in Loose(ammo).Concat(Belongings().Where(q => q.id == ammo && q.bag))) { if (need <= 0) break; var x = Grab(o, Math.Min(need, o.n)); if (x == null) continue; need -= Count(x); if (!gun.Inventory.AddAndMerge(x)) { Home(x); break; } } typeof(ItemSetting_Gun).GetField("_bulletCountCache", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(set, -1); set.SetTargetBulletType(ammo); _ = set.BulletCount;
        }

        // ---- 临出发补一样 ----
        /// <summary>再带 n 个这种东西要怎么弄：仓库能拿几个，剩下的买要多少钱。买不够时 ok 为假。</summary>
        public static (int have, int buy, long cost, bool ok) Quote(int id, int n) { int have = Math.Min(n, Loose(id).Sum(o => o.n)), buy = n - have; if (buy == 0) return (have, 0, 0, true); Supply.Fill(Sources(id), buy, out var got, out var cost); return (have, buy, cost, got >= buy); }
        /// <summary>照上面的办：先从仓库拿，不够的买，都放进背包。返回空表示办好了。</summary>
        public static async UniTask<string> Fetch(int id, int n, long most)
        {
            if (Me == null || !Bridge.InBase || Busy) return Ui.L("现在不行", "Not now"); var bag = Me.Inventory; int before = bag.Where(i => i != null && i.TypeID == id).Sum(Count); var q = Quote(id, n); if (q.buy > 0) { if (!q.ok) return Ui.L("买不到了", "Not for sale any more"); if (q.cost > most) return Ui.L($"涨到 {q.cost:N0} 了，再看一眼", $"The price is now {q.cost:N0}, check again"); var g = new Gap { id = id, n = q.buy }; g.buy = Supply.Fill(Sources(id), q.buy, out g.got, out g.cost); var why = await Buy(new List<Gap> { g }); if (why != null) return why; if (!Bridge.InBase) return null; }
            using (new Hush()) { int have = bag.Where(i => i != null && i.TypeID == id).Sum(Count); foreach (var o in Loose(id)) { if (have >= before + n) break; var x = Grab(o, Math.Min(before + n - have, o.n)); if (x == null) continue; int k = Count(x); if (!bag.AddAndMerge(x)) { Home(x); return Ui.L("背包满了", "Bag is full"); } have += k; } } Bridge.Dirty(); Changed?.Invoke(); return null;
        }
        /// <summary>这把枪补哪种弹：身上在用的优先，其次仓库里最多的，再其次出击常带的普通弹。</summary>
        public static int AmmoFor(Item gun)
        { var cal = gun.Constants.GetString("Caliber"); bool Fits(int id) { var d = Bridge.Def(id); return d != null && d.Has("Bullet") && d.caliber == cal; } var on = gun.Inventory?.FirstOrDefault(i => i != null); if (on != null && Fits(on.TypeID)) return on.TypeID; var mine = Me.Inventory.Where(i => i != null && Fits(i.TypeID)).OrderByDescending(Count).FirstOrDefault(); if (mine != null) return mine.TypeID; var st = Belongings().Where(o => o.slot == null && Fits(o.id)).GroupBy(o => o.id).OrderByDescending(g => g.Sum(o => o.n)).FirstOrDefault(); if (st != null) return st.Key; var e = Bridge.Eng?.cat.all.Values.Where(x => x.CanBuy && Fits(x.Id) && Sources(x.Id).Count > 0).OrderBy(x => Math.Abs(Kinds.Level(x.def) - 3)).ThenBy(x => x.Fair).FirstOrDefault(); return e?.Id ?? 0; }
        /// <summary>带哪种药：仓库里有的，挑回得多的；没有就买得起的急救箱这一档。</summary>
        public static int MedFor() { var st = Belongings().Where(o => o.slot == null && !o.bag && Bridge.Def(o.id) is ItemDef d && Kinds.Of(d).sub == "heal").OrderByDescending(o => Bridge.Def(o.id).value).FirstOrDefault(); if (st != null) return st.id; long funds = EconomyManager.Money + EconomyManager.Cash; var e = Bridge.Eng?.cat.all.Values.Where(x => x.CanBuy && Kinds.Of(x.def).sub == "heal" && Unit(x.Id) < Math.Max(100, funds * 0.05) && Sources(x.Id).Count > 0).OrderByDescending(x => x.def.value).FirstOrDefault(); return e?.Id ?? 0; }

        // ---- 存方案 ----
        public static string Save(string name) { if (Now.saved.Count >= MostSaved) return Ui.L($"最多存 {MostSaved} 套", $"Up to {MostSaved} kits"); var k = Snap(); if (k.Empty) return Ui.L("身上什么都没有", "Nothing equipped"); k.name = name; Now.saved.Insert(0, k); Write(); return null; }
        public static void Keep(Kit k, string name) { var c = JsonConvert.DeserializeObject<Kit>(JsonConvert.SerializeObject(k)); c.name = name; c.id = Guid.NewGuid().ToString("N").Substring(0, 8); if (Now.saved.Count < MostSaved) { Now.saved.Insert(0, c); Write(); } } public static void Drop(Kit k) { Now.saved.Remove(k); Now.sorties.Remove(k); Write(); } public static void Rename(Kit k, string n) { n = (n ?? "").Trim(); if (n == "") return; k.name = n.Length > 16 ? n.Substring(0, 16) : n; Write(); }
        /// <summary>给一套起个名：主枪的名字。</summary>
        public static string Title(Kit k) { var g = k.worn.FirstOrDefault(p => p.slot == "PrimaryWeapon") ?? k.worn.FirstOrDefault(p => p.slot == "SecondaryWeapon") ?? k.worn.FirstOrDefault(); return g != null ? ItemAssetsCollection.GetMetaData(g.item.id).DisplayName : Ui.L("一套", "Kit"); }
    }
}
