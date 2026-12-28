using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov.Economy;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using Newtonsoft.Json;
using UnityEngine;

namespace Gunsmith
{
    /// <summary>方案存在自己的文件里（persistentDataPath/Gunsmith/plans.json），不进游戏存档，所有存档位共用。先写临时文件再替换，断电最多丢这一次。</summary>
    internal static class Shelf
    {
        public const int Most = 30; private sealed class Book { public int Version = 1; public List<Plan> Plans = new List<Plan>(); public List<string> Taken = new List<string>(); }
        private static Book book; private static bool broken; private static string Dir => Path.Combine(Application.persistentDataPath, "Gunsmith"); private static string Main => Path.Combine(Dir, "plans.json");
        private static Book Now
        {
            get
            {
                if (book != null) return book; foreach (var f in new[] { Main, Main + ".bak" }) if (File.Exists(f)) try { book = JsonConvert.DeserializeObject<Book>(File.ReadAllText(f)); if (book?.Plans != null) break; book = null; } catch (Exception e) { Debug.LogError("[Gunsmith] 方案文件读不出来 " + f + ": " + e.Message); if (f == Main) broken = true; }
                book ??= new Book(); book.Taken ??= new List<string>(); foreach (var p in book.Plans) p.Sort(); if (broken && File.Exists(Main)) try { File.Copy(Main, Main + ".坏" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); } catch { } Take(); return book;
            }
        }
        public static List<Plan> For(int gun) => Now.Plans.Where(p => p.Gun == gun).ToList();
        /// <returns>失败的原因，成功返回空。</returns>
        public static string Add(Plan p) { if (For(p.Gun).Count >= Most) return "full"; Now.Plans.Add(p.Sort()); return Save() ? null : "disk"; }
        public static bool Drop(Plan p) => Now.Plans.Remove(p) && Save(); public static bool Rename(Plan p, string name) { name = (name ?? "").Trim(); if (name == "") return false; p.Name = name.Length > 16 ? name.Substring(0, 16) : name; return Save(); }
        public static void Forget() => book = null;
        private static bool Save()
        { try { Directory.CreateDirectory(Dir); var t = Main + ".tmp"; File.WriteAllText(t, JsonConvert.SerializeObject(Now, Formatting.Indented)); if (File.Exists(Main)) File.Replace(t, Main, Main + ".bak"); else File.Move(t, Main); return true; } catch (Exception e) { Debug.LogError("[Gunsmith] 方案写不进去: " + e.Message); return false; } }

        // ---- 类塔式改枪（3779006796）存过的方案，只读一遍搬过来，不改它的文件。删掉的不会再冒出来 ----
        private sealed class Old { public string name = ""; public int gunTypeID; public List<OldSlot> slots = new List<OldSlot>(); } private sealed class OldSlot { public string slotKey = ""; public int itemTypeID; }
        private static void Take()
        {
            var f = Path.Combine(Application.persistentDataPath, "TarkovGunPlans.json"); if (!File.Exists(f)) return; try
            {
                int n = 0; foreach (var o in JsonConvert.DeserializeObject<List<Old>>(File.ReadAllText(f)) ?? new List<Old>())
                { if (o == null || o.gunTypeID <= 0 || o.slots == null) continue; var p = new Plan { Name = string.IsNullOrWhiteSpace(o.name) ? "旧方案" : o.name.Trim(), Gun = o.gunTypeID, Parts = o.slots.Where(s => s != null).Select(s => new Plan.Part(s.slotKey, s.itemTypeID)).ToList() }.Sort(); var mark = p.Name + "|" + Code.Write(p); if (book.Taken.Contains(mark)) continue; book.Taken.Add(mark); if (book.Plans.Any(q => q.Same(p)) || book.Plans.Count(q => q.Gun == p.Gun) >= Most) continue; book.Plans.Add(p); n++; }
                if (n > 0) { Debug.Log("[Gunsmith] 搬来旧方案 " + n + " 套"); Save(); }
            }
            catch (Exception e) { Debug.LogWarning("[Gunsmith] 旧方案没读出来: " + e.Message); }
        }
    }

    /// <summary>把一套方案和手上的东西对一遍：哪些已经装着，哪些仓库里有，哪些要买，哪些弄不到。只算账，不动任何东西。</summary>
    internal sealed class Bill
    {
        internal enum Kind { Keep, Have, Buy, Lack, Misfit, Strip }
        internal sealed class Row { public string Path; public int Type; public Kind Kind; public Item Mine; public StockShop Shop; public long Price; public string Slot; }
        public readonly List<Row> Rows = new List<Row>(); public Plan Plan; public long Total => Rows.Where(r => r.Kind == Kind.Buy).Sum(r => r.Price); public int Count(Kind k) => Rows.Count(r => r.Kind == k); public bool Nothing => Rows.All(r => r.Kind == Kind.Keep);

        /// <summary>现在能买到的配件，每种取最便宜的商人。</summary>
        public static Dictionary<int, (StockShop shop, long price)> OnSale()
        {
            var all = new Dictionary<int, (StockShop, long)>(); foreach (var shop in UnityEngine.Object.FindObjectsOfType<StockShop>()) foreach (var e in shop.entries)
            { if (e == null || !e.Show || e.CurrentStock <= 0 || !EconomyManager.IsUnlocked(e.ItemTypeID)) continue; var i = shop.GetItemInstanceDirect(e.ItemTypeID); if (i == null) i = ItemAssetsCollection.GetPrefab(e.ItemTypeID); if (i == null || i.Slots == null && i.Stackable) continue; long p = shop.ConvertPrice(i); if (!all.TryGetValue(e.ItemTypeID, out var had) || p < had.Item2) all[e.ItemTypeID] = (shop, p); }
            return all;
        }
        public static Bill Of(Item gun, Plan plan, List<Inventory> bags)
        {
            var b = new Bill { Plan = plan.Sort() }; var sale = OnSale(); var left = sale.ToDictionary(s => s.Key, s => s.Value.shop.entries.Where(e => e != null && e.ItemTypeID == s.Key).Sum(e => e.CurrentStock)); var used = new HashSet<Item>(); var changed = new HashSet<string>(); var now = Ghost.Slots(gun).ToDictionary(s => s.path, s => s.slot);
            bool Moved(string path) { int cut = path.LastIndexOf('/'); return cut >= 0 && (changed.Contains(path.Substring(0, cut)) || Moved(path.Substring(0, cut))); }
            foreach (var p in plan.Parts) if (now.TryGetValue(p.Path, out var s) && !Moved(p.Path) && s.Content != null && s.Content.TypeID == p.Type) used.Add(s.Content); else changed.Add(p.Path); foreach (var s in now) if (s.Value.Content != null && plan.At(s.Key) == 0) changed.Add(s.Key);
            // 要从这把枪上拆下来的，也能挪去别的槽
            var spare = new List<Item>(); foreach (var inv in bags) if (inv != null) foreach (var i in inv) if (i != null && !i.IsBeingDestroyed) spare.Add(i); foreach (var s in now) if (s.Value.Content != null && changed.Contains(s.Key) && !used.Contains(s.Value.Content)) spare.Add(s.Value.Content);
            foreach (var p in plan.Parts)
            {
                var r = new Row { Path = p.Path, Type = p.Type }; b.Rows.Add(r); var pf = ItemAssetsCollection.GetPrefab(p.Type); var slot = SlotIn(gun, plan, p.Path); r.Slot = slot != null ? Ghost.NameOf(slot) : p.Path.Split('/').Last(); if (!changed.Contains(p.Path)) { r.Kind = Kind.Keep; continue; }
                if (pf == null || slot == null || !pf.Tags.Check(slot.requireTags, slot.excludeTags)) { r.Kind = Kind.Misfit; continue; }
                r.Mine = spare.Where(i => i.TypeID == p.Type && !used.Contains(i)).OrderBy(i => i.InInventory == null).ThenBy(i => i.Slots == null ? 0 : i.Slots.Count(x => x.Content != null)).FirstOrDefault(); if (r.Mine != null) { used.Add(r.Mine); r.Kind = Kind.Have; continue; }
                if (sale.TryGetValue(p.Type, out var o) && left[p.Type] > 0) { left[p.Type]--; r.Kind = Kind.Buy; r.Shop = o.shop; r.Price = o.price; } else r.Kind = Kind.Lack;
            }
            foreach (var s in now) if (s.Value.Content != null && plan.At(s.Key) == 0 && !Moved(s.Key)) b.Rows.Add(new Row { Path = s.Key, Type = s.Value.Content.TypeID, Kind = Kind.Strip, Mine = s.Value.Content, Slot = Ghost.NameOf(s.Value) }); return b;
        }
        /// <summary>方案里那个槽长什么样。子槽要看方案选的父件，不看现在装的。</summary>
        private static Slot SlotIn(Item gun, Plan plan, string path) { int cut = path.LastIndexOf('/'); if (cut < 0) return gun.Slots?.GetSlot(path); var host = ItemAssetsCollection.GetPrefab(plan.At(path.Substring(0, cut))); return host == null || host.Slots == null ? null : host.Slots.GetSlot(path.Substring(cut + 1)); }

        /// <summary>
        /// 照清单做完。一件一件来：买到一件就装一件，任何时候停下，买到的都在枪上或背包里，钱货两清。
        /// stop：界面关了就停。返回没做成的件数；broke 表示钱不够，一件都没买。
        /// </summary>
        public async UniTask<(int failed, bool broke)> Do(Item gun, List<Inventory> bags, bool buy, Func<bool> stop, Action<Row> each)
        {
            if (buy && Total > 0 && !EconomyManager.IsEnough(new Cost(Total))) return (Rows.Count, true); int bad = 0; var home = PlayerStorage.Inventory != null ? PlayerStorage.Inventory : bags.FirstOrDefault();
            // 先拆：方案里空着的，和要挪到别的槽、或者跟着旧父件走的
            foreach (var r in Rows.Where(r => r.Kind == Kind.Strip).OrderByDescending(r => r.Path.Count(c => c == '/'))) if (Ghost.Find(gun, r.Path)?.Content == r.Mine) { if (Fit.Remove(gun, r.Path, home)) each?.Invoke(r); else bad++; }
            foreach (var r in Rows.Where(r => r.Kind == Kind.Have && r.Mine != null && r.Mine.InInventory == null)) { var at = Ghost.Slots(gun).FirstOrDefault(s => s.slot.Content == r.Mine).path; if (at != null) Fit.Remove(gun, at, home); }
            foreach (var r in Rows.Where(r => r.Kind == Kind.Have || r.Kind == Kind.Buy).OrderBy(r => r.Path.Count(c => c == '/')).ThenBy(r => r.Kind == Kind.Buy))
            {
                if (stop()) return (bad + 1, false); var part = r.Mine; if (r.Kind == Kind.Buy) { if (!buy) continue; part = await Purchase(r); if (part == null) { bad++; continue; } if (stop() || gun == null || gun.IsBeingDestroyed) return (bad + 1, false); }
                if (Fit.Install(gun, r.Path, part, out var why)) each?.Invoke(r); else { bad++; Debug.LogWarning($"[Gunsmith] {r.Path} 没装上: {why}"); }
            }
            return (bad + Rows.Count(r => r.Kind == Kind.Lack || r.Kind == Kind.Misfit), false);
        }
        /// <summary>走原版商人的购买：扣钱、减库存、给东西都是它做，这里只接住买到的那件。</summary>
        private static async UniTask<Item> Purchase(Row r)
        { if (r.Shop == null) return null; Item got = null; void Catch(StockShop s, Item i) { if (s == r.Shop && i != null && i.TypeID == r.Type) got = i; } StockShop.OnItemPurchased += Catch; try { for (int i = 0; i < 120 && r.Shop.Busy; i++) await UniTask.Yield(); return await r.Shop.Buy(r.Type) ? got : null; } catch (Exception e) { Debug.LogError("[Gunsmith] 购买出错: " + e); return got; } finally { StockShop.OnItemPurchased -= Catch; } }
    }

    /// <summary>去交易行找配件的这一趟：关掉交易行就回到改枪台，接着看同一张清单。中途开了别的页面、枪没了，就算了。</summary>
    internal static class Errand
    {
        private static Item gun; private static Plan plan; private static List<Inventory> bags; private static bool out1; private static float at;
        public static void Leave(Item g, Plan p, List<Inventory> b) { gun = g; plan = p; bags = b.ToList(); out1 = false; at = Time.unscaledTime; } public static void Drop() { gun = null; plan = null; bags = null; }
        public static void Tick(Duckov.UI.ItemCustomizeView view)
        {
            if (plan == null || view == null || view.open) return; var v = Duckov.UI.View.ActiveView; if (gun == null || gun.IsBeingDestroyed || SceneLoader.IsSceneLoading) { Drop(); return; } if (v != null) { if (v.GetType().FullName == "Market.MarketView") out1 = true; else Drop(); return; }
            if (!out1) { if (Time.unscaledTime > at + 2) Drop(); return; } if (!gun.IsInPlayerCharacter() && !gun.IsInPlayerStorage()) { Drop(); return; } out1 = false; view.Setup(gun, bags.Where(b => b != null).ToList()); view.Open();
        }
        /// <summary>页面打开时问一声：是不是从交易行回来的。</summary>
        public static Plan Back(Item g) { var p = g == gun ? plan : null; Drop(); return p; }
    }

    /// <summary>离线交易行（mod/Market）的跳转。没装、没开放时都返回假，改枪台只用商人。</summary>
    internal static class Bazaar
    {
        private static bool looked; private static MethodInfo item, parts; private static MethodInfo Get(string n) { foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "Market") return a.GetType("Market.MarketLink")?.GetMethod(n, new[] { typeof(int) }); return null; }
        public static bool There { get { if (!looked) { looked = true; item = Get("Item"); parts = Get("Parts"); } return parts != null; } }
        public static void Again() => looked = false;
        /// <summary>打开交易行：有这件就停在这件上，否则列出这把枪能装的。</summary>
        public static bool Go(int gun, int part) { if (!There) return false; try { return part > 0 && item != null && (bool)item.Invoke(null, new object[] { part }) || (bool)parts.Invoke(null, new object[] { gun }); } catch (Exception e) { Debug.LogWarning("[Gunsmith] 打不开交易行: " + e.Message); return false; } }
    }
}
