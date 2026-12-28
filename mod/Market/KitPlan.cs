using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using ItemStatsSystem.Stats;
using Market.Core;
using Newtonsoft.Json;
using UnityEngine;

namespace Market
{
    /// <summary>配装的草稿：换一个槽、加减带的东西、覆盖和排序、称重。全部只改方案，不碰真东西；真正搬动只有 Kits.Wear 和 Kits.Buy。</summary>
    internal static partial class Kits
    {
        public static Kit Copy(Kit k) => JsonConvert.DeserializeObject<Kit>(JsonConvert.SerializeObject(k));
        /// <summary>旧文件里缺的、空的字段补齐，别的照原样。</summary>
        private static List<Kit> Clean(List<Kit> l)
        {
            l = l ?? new List<Kit>(); l.RemoveAll(k => k == null); foreach (var k in l)
            { k.name = k.name ?? ""; k.when = k.when ?? ""; k.map = k.map ?? ""; k.empty = k.empty ?? new List<string>(); k.worn = k.worn ?? new List<Kit.Piece>(); k.bag = k.bag ?? new List<Kit.Load>(); k.brought = k.brought ?? new List<Kit.Load>(); k.worn.RemoveAll(p => p?.item == null || p.slot == null); k.bag.RemoveAll(b => b == null); if (string.IsNullOrEmpty(k.id) || l.Any(o => o != k && o.id == k.id)) k.id = Guid.NewGuid().ToString("N").Substring(0, 8); }
            return l;
        }

        // ---- 存、覆盖、排序 ----
        /// <summary>把一份草稿存成新方案。返回存好的那份；满了返回空。</summary>
        public static Kit Add(Kit k, string name) { if (Now.saved.Count >= MostSaved || k.Empty) return null; var c = Copy(k); c.id = Guid.NewGuid().ToString("N").Substring(0, 8); c.name = Short(name); c.when = DateTime.Now.ToString("MM-dd HH:mm"); Now.saved.Insert(0, c); Write(); return c; }
        private static string Short(string n) { n = (n ?? "").Trim(); return n.Length > 16 ? n.Substring(0, 16) : n; }
        /// <summary>用草稿盖掉一套：名字、编号、次序都不变。返回原来那套，撤销时交给 Undo。</summary>
        public static Kit Cover(Kit at, Kit k) { int i = Now.saved.IndexOf(at); if (i < 0 || k.Empty) return null; var c = Copy(k); c.id = at.id; c.name = at.name; c.map = at.map; c.when = DateTime.Now.ToString("MM-dd HH:mm"); Now.saved[i] = c; Write(); return at; }
        public static Kit Undo(Kit old) { int i = Now.saved.FindIndex(x => x.id == old.id); if (i < 0) return null; Now.saved[i] = old; Write(); return old; }
        public static void Move(Kit k, int by) { int i = Now.saved.IndexOf(k), to = Mathf.Clamp(i + by, 0, Now.saved.Count - 1); if (i < 0 || to == i) return; Now.saved.RemoveAt(i); Now.saved.Insert(to, k); Write(); }

        // ---- 改草稿。每次都返回新的一份，原来那份不动 ----
        /// <summary>一个槽换成 g；空表示这个槽不带。换枪时弹匣里的子弹跟着口径走。</summary>
        public static Kit Put(Kit k, string slot, Goods g)
        {
            var n = Copy(k); var was = n.worn.FirstOrDefault(p => p.slot == slot); n.empty.Remove(slot); if (g == null) { n.worn.RemoveAll(p => p.slot == slot); n.empty.Add(slot); return n; } g = Kit.Bare(g); if (was == null) n.worn.Add(new Kit.Piece { slot = slot, item = g }); else was.item = g; if (Bridge.Def(g.id)?.gun != true) { g.bag.Clear(); return n; }
            if (g.bag.Count == 0) { int ammo = was == null ? 0 : k.worn.First(p => p.slot == slot).item.bag.Select(c => c.item.id).FirstOrDefault(i => Bridge.Def(i)?.caliber == Bridge.Def(g.id).caliber); if (ammo == 0) ammo = Rounds(g.id); if (ammo != 0) g.bag.Add(new Cell { p = 0, item = new Goods { id = ammo, n = Magazine(g.id) } }); } return n;
        }
        /// <summary>带 n 个这种东西；0 就是不带。</summary>
        public static Kit Carry(Kit k, int id, int n) { var c = Copy(k); var b = c.bag.FirstOrDefault(x => x.id == id); if (n <= 0) c.bag.RemoveAll(x => x.id == id); else if (b != null) b.n = n; else c.bag.Add(new Kit.Load { id = id, n = n }); return c; }
        public static int Carried(Kit k, int id) => k.bag.FirstOrDefault(b => b.id == id)?.n ?? 0;
        private static int Magazine(int gun) { try { return Mathf.Max(1, ItemAssetsCollection.GetPrefab(gun).GetComponent<ItemSetting_Gun>().Capacity); } catch { return 30; } }
        /// <summary>这把枪配哪种弹：手上最多的；没有就挑买得到的里等级居中的。</summary>
        private static int Rounds(int gun)
        { var cal = Bridge.Def(gun)?.caliber; bool Fits(ItemDef d) => d != null && d.Has("Bullet") && d.caliber == cal; var mine = Belongings().Where(o => Fits(Bridge.Def(o.id))).GroupBy(o => o.id).OrderByDescending(g => g.Sum(o => o.n)).FirstOrDefault(); if (mine != null) return mine.Key; return Bridge.Eng?.cat.all.Values.Where(e => e.CanBuy && Fits(e.def)).OrderBy(e => Math.Abs(Kinds.Level(e.def) - 3)).ThenBy(e => e.Fair).FirstOrDefault()?.Id ?? 0; }

        // ---- 能选什么 ----
        /// <summary>换东西时的一行：手上有的，或者能买到的。</summary>
        public sealed class Choice { public int id, have; public Goods goods; public double dur = 1; public long cost; public bool own, on, bag, bazaar, none; /* none：现在哪都买不到 */ }
        /// <summary>一个槽能放什么。手上有的在前，等级高的在前；再列能买的，同级便宜的在前。</summary>
        public static (List<Choice> own, List<Choice> buy) Choices(Kit kit, string slot)
        {
            var own = new List<Choice>(); var buy = new List<Choice>(); var s = Me?.Slots?.GetSlot(slot); if (s == null) return (own, buy);
            bool Fits(int id) { var p = ItemAssetsCollection.GetPrefab(id); if (p == null || !p.Tags.Check(s.requireTags, s.excludeTags)) return false; return !s.ForbidItemsWithSameID || !kit.worn.Any(w => w.slot != slot && w.item.id == id && Me.Slots.GetSlot(w.slot)?.ForbidItemsWithSameID == true); }
            foreach (var g in Belongings().Where(o => Fits(o.id)).GroupBy(o => o.id + ":" + string.Join(",", o.parts.Where(p => p.Key[0] != '#').OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + p.Value))))
            { var best = g.OrderByDescending(o => o.slot == slot).ThenByDescending(o => o.d).First(); var goods = best.tag is Item i ? Kit.Bare(Bridge.Pack(i)) : new Goods { id = best.id }; if (Bridge.Def(best.id)?.gun != true) goods.bag.Clear(); own.Add(new Choice { id = best.id, goods = goods, own = true, have = g.Sum(o => o.n), dur = best.d, on = best.slot != null, bag = best.bag }); }
            var got = new HashSet<int>(own.Select(c => c.id)); foreach (var id in Sold()) if (!got.Contains(id) && Fits(id)) { var c = Priced(id, 1); if (c != null) { c.goods = new Goods { id = id }; buy.Add(c); } }
            return (own.OrderByDescending(c => Kinds.Level(Bridge.Def(c.id)) % 9).ThenByDescending(c => Unit(c.id)).ThenBy(c => c.id).ToList(), buy.OrderBy(c => Kinds.Level(Bridge.Def(c.id))).ThenBy(c => c.cost).ThenBy(c => c.id).ToList());
        }
        /// <summary>背包里带的几类：ammo 子弹（只列这套枪能用的）、med 药和吃喝、throw 投掷物、more 其他。</summary>
        public static readonly string[] Pockets = { "ammo", "med", "throw", "more" };
        public static string Pocket(int id) { var d = Bridge.Def(id); if (d == null) return "more"; var k = Kinds.Of(d); return k.group == "ammo" ? "ammo" : k.group == "med" ? "med" : k.sub == "throw" ? "throw" : "more"; }
        public static int Step(int id) { var d = Bridge.Def(id); return d == null || d.stack <= 1 ? 1 : Pocket(id) == "ammo" ? 30 : 1; }
        public static (List<Choice> own, List<Choice> buy) Stock(Kit kit, string pocket)
        {
            var cals = new HashSet<string>(kit.worn.Select(p => Bridge.Def(p.item.id)).Where(d => d?.gun == true).Select(d => d.caliber)); bool Fits(int id) { if (Pocket(id) != pocket) return false; if (pocket == "ammo") return cals.Count == 0 || cals.Contains(Bridge.Def(id).caliber) || Carried(kit, id) > 0; return pocket != "more" || Useful(id); }
            var own = Belongings().Where(o => o.slot == null && Fits(o.id) && !(o.tag is Item i && Stay(i))).GroupBy(o => o.id).Select(g => new Choice { id = g.Key, own = true, have = g.Sum(o => o.n), bag = g.All(o => o.bag) }).ToList(); var got = new HashSet<int>(own.Select(c => c.id)); var buy = new List<Choice>(); foreach (var id in kit.bag.Select(b => b.id).Concat(pocket == "more" ? new int[0] : Sold()).Distinct()) if (!got.Contains(id) && Fits(id)) { var c = Priced(id, Step(id)); if (c == null && Carried(kit, id) > 0) c = new Choice { id = id, none = true }; if (c != null) buy.Add(c); }
            int Order(int id) => Kinds.Of(Bridge.Def(id)).sub == "heal" ? 0 : 1; return (own.OrderBy(c => Order(c.id)).ThenByDescending(c => Kinds.Level(Bridge.Def(c.id)) % 9).ThenBy(c => c.id).ToList(), buy.OrderBy(c => Order(c.id)).ThenBy(c => Kinds.Level(Bridge.Def(c.id))).ThenBy(c => c.cost).ThenBy(c => c.id).ToList());
        }
        /// <summary>交易行和商人卖的种类。</summary>
        private static IEnumerable<int> Sold() { var l = new HashSet<int>(); if (Bridge.Open) foreach (var e in Bridge.Eng.cat.all.Values) if (e.CanBuy) l.Add(e.Id); foreach (var s in Shops()) foreach (var x in s.entries) if (x != null && x.Show && x.CurrentStock > 0) l.Add(x.ItemTypeID); return l; }
        private static Choice Priced(int id, int n) { var from = Supply.Fill(Sources(id), n, out var got, out var cost); return got < n ? null : new Choice { id = id, cost = cost, bazaar = from.Any(b => b.source is Offer) }; }

        // ---- 身上和方案的差别 ----
        /// <summary>存的时候就空着、身上却穿着的槽：穿这一套时会脱下来放回仓库。旧方案没记过空槽，不脱；粘在身上的、任务的不动。</summary>
        public static List<ItemStatsSystem.Items.Slot> Extras(Kit kit) => Me == null ? new List<ItemStatsSystem.Items.Slot>() : Me.Slots.Where(s => s != null && s.Content != null && !Stay(s.Content) && kit.empty.Contains(s.Key) && !kit.worn.Any(p => p.slot == s.Key)).ToList();
        /// <summary>穿完以后身上的样子：方案里的，加上没记过、留在身上的那些。</summary>
        public static Kit After(Kit kit) { var k = Copy(kit); if (Me == null) return k; var off = Extras(kit); foreach (var s in Me.Slots) if (s?.Content != null && !off.Contains(s) && !k.worn.Any(p => p.slot == s.Key)) { var g = Shape(s.Content); if (Bridge.Def(g.id)?.gun != true) g.bag.Clear(); k.worn.Add(new Kit.Piece { slot = s.Key, item = g }); } return k; }

        /// <summary>「现在身上」这一份和从它改出来的草稿。存成方案、覆盖时会换编号，就不算了。</summary>
        private const string Here = "here"; public static Kit Wearing() { var k = Snap(); k.id = Here; return k; }
        /// <summary>背包里的零碎（材料、收藏品这类）不写进方案。照身上这套改的时候页面没说要动它们，就留在背包里；换背包时才得先放回仓库。</summary>
        private static bool Rests(Kit kit, Item i) => kit.id == Here && !Useful(i.TypeID) && !kit.bag.Any(b => b.id == i.TypeID);
        private static bool Repack(Kit kit) { int on = Me.Slots.GetSlot("Backpack")?.Content?.TypeID ?? 0, to = kit.worn.FirstOrDefault(p => p.slot == "Backpack")?.item.id ?? (kit.empty.Contains("Backpack") ? 0 : on); return on != to; }

        /// <summary>仓库放不放得下换下来的。放不下就整套不穿，返回原因。buying：缺的马上会买来，也算换上。只多算不少算，所以说放得下就一定放得下。</summary>
        public static string Refuse(Kit kit, bool buying = false) { int n = Short(kit, buying); return n <= 0 ? null : Ui.L($"仓库放不下换下来的，还差 {n} 格，这一套先没穿", $"Your stash is {n} slots short for the replaced items. Nothing was changed"); }
        public static int Short(Kit kit, bool buying)
        {
            var st = PlayerStorage.Inventory; if (Me == null || st == null) return 0; var f = Check(kit); var used = new Dictionary<Item, int>(); foreach (var r in f.rows) foreach (var (o, n) in r.from) if (o.tag is Item i) used[i] = (used.TryGetValue(i, out var h) ? h : 0) + n; int home = 0;
            foreach (var s in Me.Slots) { var c = s?.Content; if (c == null || Stay(c) || used.ContainsKey(c)) continue; var r = f.rows.FirstOrDefault(x => x.kind == Fitting.Kind.Worn && x.slot == s.Key); if (r != null ? r.from.Count > 0 || buying : kit.empty.Contains(s.Key)) home++; }
            foreach (var r in f.rows.Where(r => r.host != null && r.host.from.Count > 0)) { if (!(r.host.from[0].o.tag is Item gun)) continue; if (r.kind == Fitting.Kind.Part) { if ((r.from.Count > 0 || buying && r.Lack > 0) && Find(gun, r.path)?.Content != null) home++; } else if (gun.Inventory != null) home += gun.Inventory.Count(b => b != null && b.TypeID != r.id); }
            bool repack = Repack(kit); foreach (var i in Me.Inventory) if (i != null && !Stay(i) && !used.ContainsKey(i) && (repack || !Rests(kit, i))) home++; if (home == 0) return 0; var (_, _, full, room) = Weigh(kit); home += Math.Max(0, full - room); int freed = used.Count(u => u.Key.InInventory == st && u.Value >= Count(u.Key)); return home - freed - (st.Capacity - st.GetItemCount());
        }
        /// <summary>身上就是这一套：该穿的穿着，该带的在背包里，也没有多出来的。</summary>
        public static bool On(Kit kit, Fitting f) => f.Ready && Extras(kit).Count == 0 && f.rows.All(r => r.kind == Fitting.Kind.Worn ? r.from[0].o.slot == r.slot : r.kind != Fitting.Kind.Bag || r.from.All(x => x.o.bag));

        /// <summary>背包变小后，先把超出的格子收进来，收不下的回仓库。</summary>
        private static void Shrink(Inventory bag)
        {
            var me = CharacterMainControl.Main; int cap = Mathf.RoundToInt(me.InventoryCapacity); if (cap >= bag.Capacity) return; var over = new List<Item>(); for (int i = cap; i <= bag.GetLastItemPosition(); i++) if (bag[i] != null) over.Add(bag[i]);
            foreach (var x in over) x.Detach(); bag.SetCapacity(cap); foreach (var x in over) if (!bag.AddAndMerge(x)) Home(x);
        }

        // ---- 称重、数格子 ----
        private static float Adds(Item p, string key) => p?.Modifiers == null ? 0 : p.Modifiers.Where(m => m.Key == key && m.Type == ModifierType.Add).Sum(m => m.Value);
        /// <summary>穿上这一套之后多重、能背多重、占几格、有几格。从现在身上的数推过去：减掉会换下来的，加上方案里的。</summary>
        public static (float kg, float max, int used, int room) Weigh(Kit kit)
        {
            var me = CharacterMainControl.Main; if (Me == null) return (0, 0, 0, 0); float kg = Me.TotalWeight, max = me.MaxWeight, room = me.InventoryCapacity; int used = 0; bool repack = Repack(kit);
            kit = After(kit); foreach (var s in Me.Slots) if (s?.Content != null) { kg -= s.Content.TotalWeight; max -= Adds(s.Content, "MaxWeight"); room -= Adds(s.Content, "InventoryCapacity"); } foreach (var i in Me.Inventory) if (i != null) { if (Stay(i) || !repack && Rests(kit, i)) used++; else kg -= i.TotalWeight; }
            float Of(int id, int n) => (ItemAssetsCollection.GetPrefab(id)?.UnitSelfWeight ?? 0) * n; foreach (var p in kit.worn) { foreach (var g in p.item.Tree()) kg += Of(g.id, g.n); var pre = ItemAssetsCollection.GetPrefab(p.item.id); max += Adds(pre, "MaxWeight"); room += Adds(pre, "InventoryCapacity"); }
            foreach (var b in kit.bag) { kg += Of(b.id, b.n); used += Mathf.CeilToInt(b.n / (float)Math.Max(1, Bridge.Def(b.id)?.stack ?? 1)); } return (Mathf.Max(0, kg), max, used, Mathf.RoundToInt(room));
        }
        /// <summary>甲和头盔的等级，没有是 0。</summary>
        public static int Tier(Kit k, string slot) { var p = k.worn.FirstOrDefault(w => w.slot == slot); var d = p != null ? Bridge.Def(p.item.id) : null; return d != null && Kinds.Graded(d) ? Kinds.Level(d) : 0; }
        /// <summary>仓库里（或身上）的那把真枪，去改枪台用。还没买到、在待领取柜里的返回空。</summary>
        public static Item Real(Fitting f, string slot) => f.rows.FirstOrDefault(r => r.kind == Fitting.Kind.Worn && r.slot == slot)?.from.Select(x => x.o.tag as Item).FirstOrDefault(i => i != null);
        public static Goods Shape(Item i) => Kit.Bare(Bridge.Pack(i)); public static List<Inventory> Bags() => new List<Inventory> { Me.Inventory, PlayerStorage.Inventory };
    }
}
