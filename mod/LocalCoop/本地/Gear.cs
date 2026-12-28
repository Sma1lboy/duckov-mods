using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Utilities;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using Saves;
using UnityEngine;

namespace LocalCoop
{
    /// <summary>
    /// 玩家 2 到 4 的随身物品，存在 persistentDataPath/LocalCoop/，按存档位和玩家号分开，不碰游戏存档。
    /// 游戏收集存档数据时一起记下，游戏写盘时一起写盘，两边不会错开，也就不会刷出或弄丢物品。
    /// </summary>
    internal static class Gear
    {
        private class Bag { public ItemTreeData Tree; public float Health; public bool Lost; /// <summary>这次存盘刚收集到的。旧记录不重写，也不算已结算。</summary>
            public bool Fresh; }
        private static readonly Dictionary<int, Bag> kept = new Dictionary<int, Bag>(); private static int slot = -1;

        public static string Folder => Path.Combine(Application.persistentDataPath, "LocalCoop");
        public static string FileOf(int save, int player) => Path.Combine(Folder, "save" + save + "_p" + (player + 1) + ".es3");
        public static bool Has(int player) => File.Exists(FileOf(SavesSystem.CurrentSlot, player));
        public static void Forget() { kept.Clear(); slot = -1; lost = false; }
        /// <summary>这局全灭，装备丢了。下次入场若还是空身就补一套基础装备；自己存进仓库的不补。</summary>
        public static void MarkLost() => lost = true; public static void NewLevel() => lost = false; private static bool lost;

        public static float HealthOf(Player p, float max) => kept.TryGetValue(p.Index, out var b) && b.Health > 0 ? Mathf.Min(b.Health, max) : max;

        public static async UniTask<Item> Load(Player p)
        {
            if (slot != SavesSystem.CurrentSlot) { kept.Clear(); slot = SavesSystem.CurrentSlot; }
            if (!kept.TryGetValue(p.Index, out var bag))
            {
                var f = FileOf(slot, p.Index);
                foreach (var path in new[] { f, f + ".bak" })
                {
                    if (!File.Exists(path)) continue;
                    try { var set = OnDisk(path); bag = new Bag { Tree = ES3.Load<ItemTreeData>("item", set), Health = ES3.Load("health", 0f, set), Lost = ES3.Load("lost", false, set) }; if (bag.Tree != null && bag.Tree.RootData != null) { kept[p.Index] = bag; break; } bag = null; }
                    catch (Exception e) { Debug.LogError("[LocalCoop] 读不出 " + path + "，尝试备份: " + e.Message); bag = null; }
                }
            }
            // 文件在却读不出来：留一份原样的，免得下次存盘把它盖掉
            var own = FileOf(slot, p.Index); if (bag == null && File.Exists(own)) try { File.Copy(own, own + ".bad" + DateTime.Now.ToString("yyyyMMddHHmmss")); } catch (Exception e) { Debug.LogError("[LocalCoop] 备份失败: " + e.Message); }
            Item item = bag != null ? await ItemTreeData.InstantiateAsync(bag.Tree) : null; bool fresh = item == null;
            if (fresh) item = await ItemAssetsCollection.InstantiateAsync(GameplayDataSettings.ItemAssets.DefaultCharacterItemTypeID);
            if (fresh || bag.Lost && Naked(item)) Starter(item);
            return item;
        }

        /// <summary>只看一眼某名玩家穿着什么，给匹配界面画鸭子用：装备栏名和物品编号。不生成物品，也不改任何记录。</summary>
        public static List<(string slot, int id)> Look(int player)
        {
            var fresh = new List<(string, int)> { ("PrimaryWeapon", 254), ("Backpack", 37), ("Armor", 32), ("Helmat", 41) }; ItemTreeData tree = null;
            try { if (player == 0) tree = SavesSystem.Load<ItemTreeData>("Item/", "MainCharacterItemData"); else { var f = FileOf(SavesSystem.CurrentSlot, player); if (!File.Exists(f)) return fresh; tree = ES3.Load<ItemTreeData>("item", OnDisk(f)); } } catch (Exception e) { Debug.LogWarning("[LocalCoop] 看不到 P" + (player + 1) + " 的装备: " + e.Message); }
            var list = new List<(string, int)>(); if (tree?.RootData == null) return player == 0 ? list : fresh; foreach (var s in tree.RootData.slotContents) { var e = tree.GetEntry(s.instanceID); if (e != null) list.Add((s.slot, e.typeID)); } return list;
        }

        /// <summary>游戏把 ES3 的默认位置设成内存缓存，读写自己的文件都必须指明是磁盘。</summary>
        private static ES3Settings OnDisk(string path) => new ES3Settings(path) { location = ES3.Location.File };

        /// <summary>和游戏同时记下每个人身上的东西。</summary>
        public static void Collect()
        {
            foreach (var b in kept.Values) b.Fresh = false;
            if (!Coop.Active || !LevelConfig.SaveCharacter) return;
            foreach (var p in Coop.Players)
            {
                if (p.Index == 0 || p.Busy || p.Duck == null || p.Duck.CharacterItem == null) continue;
                try { kept[p.Index] = new Bag { Tree = ItemTreeData.FromItem(p.Duck.CharacterItem), Health = p.Downed ? p.Duck.Health.MaxHealth * 0.3f : p.Duck.Health.CurrentHealth, Lost = lost, Fresh = true }; } catch (Exception e) { Debug.LogError("[LocalCoop] 记录 " + p.Name + " 物品失败: " + e); }
            }
        }

        /// <summary>下一次写盘是哪一局联机的结算，0 表示不是。和装备写在同一个文件里，补救时每个人只看自己的标记。</summary>
        public static ulong Settling;
        /// <summary>写盘。返回这次确实写成的玩家号，联机日志只能删这些人的。</summary>
        public static List<int> Flush()
        {
            var ok = new List<int>(); if (!Coop.Active || kept.Count == 0 || slot != SavesSystem.CurrentSlot) return ok;
            foreach (var kv in kept)
            {
                if (!kv.Value.Fresh) continue; var f = FileOf(slot, kv.Key); try { Put(f, kv.Value, Settling != 0 ? Settling : Settled(kv.Key)); kv.Value.Fresh = false; ok.Add(kv.Key); }
                catch (Exception e) { Debug.LogError("[LocalCoop] 写 " + f + " 失败，保留旧文件: " + e.Message); }
            }
            return ok;
        }
        private static void Put(string f, Bag b, ulong raid)
        {
            Directory.CreateDirectory(Folder); var tmp = f + ".tmp"; if (File.Exists(tmp)) File.Delete(tmp); var set = OnDisk(tmp); ES3.Save("item", b.Tree, set); ES3.Save("health", b.Health, set); ES3.Save("lost", b.Lost, set); ES3.Save("written", DateTime.UtcNow.Ticks, set); ES3.Save("raid", raid, set);
            if (File.Exists(f)) File.Replace(tmp, f, f + ".bak"); else File.Move(tmp, f);
        }

        // ---- 给联机日志用 ----
        private static T Peek<T>(int player, string key, T none) { var f = FileOf(SavesSystem.CurrentSlot, player); if (!File.Exists(f)) return none; try { return ES3.Load(key, none, OnDisk(f)); } catch (Exception e) { Debug.LogWarning("[LocalCoop] 读不出 " + f + " 的 " + key + ": " + e.Message); return none; } }
        /// <summary>这个人的文件最后一次写入的时间。旧模组写的文件没有这一项，用文件自己的修改时间；没有文件算 0。</summary>
        public static long Written(int player) { long t = Peek(player, "written", 0L); var f = FileOf(SavesSystem.CurrentSlot, player); return t != 0 || !File.Exists(f) ? t : File.GetLastWriteTimeUtc(f).Ticks; }
        /// <summary>这个人最后结算的是哪一局。</summary>
        public static ulong Settled(int player) => Peek(player, "raid", 0UL);
        /// <summary>把日志里的东西补回来。write 为假时只放进内存：马上要重连回同一局，日志还要接着用。
        /// 先放内存再写文件：写不进去会抛出，但他仍带着补回的东西入场，下次存盘再写。</summary>
        public static void Restore(int player, ItemTreeData tree, float health, ulong raid, bool write)
        { if (slot != SavesSystem.CurrentSlot) { kept.Clear(); slot = SavesSystem.CurrentSlot; } var b = kept[player] = new Bag { Tree = tree, Health = health, Fresh = write }; if (!write) return; Put(FileOf(slot, player), b, raid); b.Fresh = false; }

        /// <summary>身上什么都没有。</summary>
        private static bool Naked(Item c) => c.GetAllChildren().Count(i => i != c) == 0;

        public static void Starter(Item body)
        {
            var all = ItemAssetsCollection.Instance.entries.Where(e => e.prefab != null && e.prefab.Icon != null && e.prefab.Value > 0 && !e.prefab.DisplayName.StartsWith("*")).Select(e => e.prefab).OrderBy(i => i.Value).ToList(); var tags = GameplayDataSettings.Tags; int cal = "Caliber".GetHashCode(); var inv = body.Inventory; if (inv.Capacity < 12) inv.SetCapacity(12);
            Item Make(Item prefab, int count = 1) { var i = ItemAssetsCollection.InstantiateSync(prefab.TypeID); if (i.Stackable) i.StackCount = Mathf.Min(count, i.MaxStackCount); i.Inspected = true; if (i.UseDurability) i.Durability = i.MaxDurability; return i; }
            void Wear(Item prefab) { if (prefab == null) return; var i = Make(prefab); Kit.Tag(i); foreach (var s in body.Slots) if (s.Content == null && s.CanPlug(i)) { s.Plug(i, out _); return; } if (!inv.AddItem(i)) i.DestroyTree(); }
            // 固定一套低级装备；游戏更新改了编号时，按类别找最便宜的顶上
            Item Pick(int id, System.Func<Item, bool> kind) => all.FirstOrDefault(i => i.TypeID == id && kind(i)) ?? all.FirstOrDefault(i => i.Quality >= 1 && i.Quality <= 2 && kind(i));
            var ammo = all.Where(i => i.Tags.Contains(tags.Bullet)).ToList(); var gun = Pick(254, g => g.GetComponent<ItemSetting_Gun>() != null && g.Tags.Contains(tags.Gun) && g.UseDurability && ammo.Any(b => b.Constants.GetString(cal) == g.Constants.GetString(cal)));
            Wear(gun); Wear(Pick(305, i => i.GetComponent<ItemSetting_MeleeWeapon>() != null)); Wear(Pick(37, i => i.Tags.Contains(tags.Backpack))); Wear(Pick(32, i => i.Tags.Contains(tags.Armor))); Wear(Pick(41, i => i.Tags.Contains(tags.Helmat)));
            if (gun != null)
            {
                var b = Pick(594, x => x.Tags.Contains(tags.Bullet) && x.Constants.GetString(cal) == gun.Constants.GetString(cal)); var worn = body.Slots.Select(s => s.Content).FirstOrDefault(i => i != null && i.TypeID == gun.TypeID);
                if (b != null) { if (worn != null && worn.Inventory != null) worn.Inventory.AddItem(Make(b, worn.GetComponent<ItemSetting_Gun>().Capacity)); for (int i = 0; i < 3; i++) inv.AddItem(Make(b, 30)); }
            }
            // 子弹会和捡来的叠在一起，没法带记号，所以给最便宜的一种；药只给一个带记号的急救包
            var kit = Pick(17, x => x.GetComponent<Duckov.ItemUsage.Drug>() != null && !x.Stackable); if (kit != null) { var m = Make(kit); Kit.Tag(m); inv.AddItem(m); }
            Debug.Log("[LocalCoop] 基础装备：" + string.Join("，", body.GetAllChildren().Where(i => i != body).Select(i => i.DisplayName + "#" + i.TypeID + (i.Stackable ? "x" + i.StackCount : ""))));
        }
    }
}
