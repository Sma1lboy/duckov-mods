using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using ItemStatsSystem.Data;
using NetCoop.Core;
using Saves;
using UnityEngine;

namespace NetCoop
{
    /// <summary>
    /// 客机的对局日志：崩溃或掉线后，用它把当时身上的东西补回自己的存档。规则见 docs/联机合作-设计.md。
    /// 只在客机写。正常结算后删除。
    /// 这台电脑上每个人各记一份：0 号是存档主角，补进游戏存档；其余是分屏的额外玩家，补进各自的装备文件。
    /// </summary>
    internal static class Journal
    {
        private const uint Mark = 0x4A434E31; private const string SettledKey = "NetCoop_Settled";
        public static bool Open; public static ulong Raid; private static int slot; private static bool settling; private static double nextWrite; private const int People = 4; private static readonly byte[][] lastBody = new byte[People][]; private static readonly Dictionary<int, int>[] confirmed = new Dictionary<int, int>[People]; public static int Writes; public static string LastAct = "";
        private static string FileOf(int s, int who) => Path.Combine(Mods.Folder, "journal_" + s + (who == 0 ? "" : "_p" + (who + 1)) + ".bin");
        /// <summary>这个人的存档最后一次写入的时间和结算过的对局。</summary>
        private static long StampOf(int who) => who == 0 ? SaveStamp : LocalCoop.Gear.Written(who); private static ulong SettledOf(int who) => who == 0 ? SavesSystem.Load<ulong>(SettledKey) : LocalCoop.Gear.Settled(who);
        private static readonly long[] stamps = new long[People];
        /// <summary>这台电脑上的人。主角要用真正的主角：替额外玩家办事的时候，Main 指的是他。</summary>
        private static IEnumerable<(int who, CharacterMainControl duck)> Crew() { yield return (0, LocalCoop.Scope.RealMain); foreach (var p in LocalCoop.Coop.Players) if (p.Index > 0 && p.Index < People && !p.Busy) yield return (p.Index, p.Duck); }
        private static long SaveStamp => SavesSystem.KeyExisits("SaveTime") ? SavesSystem.Load<long>("SaveTime") : 0;

        // ---- 出击 ----
        public static void Begin(ulong raid)
        {
            if (Open && Raid == raid || raid == 0) return; Raid = raid; slot = SavesSystem.CurrentSlot; Fresh(); Array.Clear(confirmed, 0, People); for (int i = 1; i < People; i++) { var old = Load(slot, i); if (old != null && old.Raid != raid) Archive(slot, i, "没补回"); } Open = true; settling = false; Backup(); Write(true); Net.Log("对局日志已打开 " + raid.ToString("x"));
        }
        private static void Fresh() { for (int i = 0; i < People; i++) { stamps[i] = StampOf(i); lastBody[i] = null; } }
        private static void Backup()
        {
            try
            {
                var src = Path.Combine(SavesSystem.GetFullPathToSavesFolder(), SavesSystem.GetSaveFileName(slot)); if (!File.Exists(src)) return; var dir = Path.Combine(Mods.Folder, "backup"); Directory.CreateDirectory(dir); File.Copy(src, Path.Combine(dir, "Save_" + slot + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".sav"), true);
                foreach (var f in Directory.GetFiles(dir, "Save_" + slot + "_*.sav").OrderByDescending(f => f, StringComparer.Ordinal).Skip(5)) File.Delete(f);   // 只清理自己写的备份
            }
            catch (Exception e) { Debug.LogWarning("[NetCoop] 备份存档失败: " + e.Message); }
        }

        // ---- 局内 ----
        /// <summary>要把东西交给世界之前调用：只写已经确认属于自己、而且现在还在身上的。</summary>
        public static void BeforeGive() { if (Open) Write(false); }
        /// <summary>房主确认之后调用。</summary>
        public static void AfterTake() => nextWrite = 0;
        private static bool Quiet => World.Acked >= World.Sent;
        public static void Tick() { if (!Open || !Quiet || Net.Time < nextWrite && Crew().All(c => c.duck == null || confirmed[c.who] != null)) return;   // 有人刚入场就先替他完整写一次
            nextWrite = Net.Time + 4; Write(true); }

        private static void Write(bool full) { foreach (var (who, duck) in Crew()) Write(who, duck, full); }
        private static void Write(int who, CharacterMainControl c, bool full)
        {
            if (c == null || c.CharacterItem == null) return;
            try
            {
                if (full || confirmed[who] == null) { var all = confirmed[who] = new Dictionary<int, int>(); foreach (var i in c.CharacterItem.GetAllChildren()) all[i.GetInstanceID()] = i.StackCount; } var node = Snapshot(c.CharacterItem, full ? null : confirmed[who]); var body = Gear.Pack(node); if (lastBody[who] != null && body.SequenceEqual(lastBody[who])) return;
                var w = new Writer().U32(Mark).U64(Raid).U64(Net.Key).U64((ulong)stamps[who]).F32(c.Health.CurrentHealth).Bytes(body); Directory.CreateDirectory(Mods.Folder); var f = FileOf(slot, who); File.WriteAllBytes(f + ".tmp", w.ToArray()); if (File.Exists(f)) File.Replace(f + ".tmp", f, null); else File.Move(f + ".tmp", f); lastBody[who] = body; Writes++;
            }
            catch (Exception e) { Debug.LogError("[NetCoop] 写对局日志失败: " + e); }
        }
        /// <summary>
        /// 走游戏自己的存档转换，和正常存档得到同样的内容。
        /// had 不为空时，不在里面的（还没得到房主确认的）东西不写，数量取较小值：宁可少一件，不多出一件。
        /// </summary>
        private static ItemNode Snapshot(Item body, Dictionary<int, int> had)
        {
            var t = ItemTreeData.FromItem(body); var by = t.entries.ToDictionary(e => e.instanceID); return Node(t.rootInstanceID, by, had, 0);
        }
        private static ItemNode Node(int id, Dictionary<int, ItemTreeData.DataEntry> by, Dictionary<int, int> sure, int depth)
        {
            if (depth > ItemWire.MaxDepth || !by.TryGetValue(id, out var e)) return null; int had = 0; if (sure != null && depth > 0 && !sure.TryGetValue(id, out had)) return null; var n = new ItemNode { Type = e.typeID };
            foreach (var v in e.variables)
            {
                if (string.IsNullOrEmpty(v.Key)) continue; if (v.Key == "Inspected") { n.Seen = v.DataType == CustomDataType.Bool && v.GetBool(); continue; }
                if (n.Vars.Count >= ItemWire.MaxVars || !Gear.Pack(v, out var x)) { Debug.LogWarning("[NetCoop] 日志没带上物品 " + e.typeID + " 的变量 " + v.Key); continue; } if (sure != null && depth > 0 && v.Key == "Count" && x.Type == Value.Int) x.I = Mathf.Min(x.I, had); n.Vars.Add(x);
            }
            foreach (var c in e.slotContents) { var x = Node(c.instanceID, by, sure, depth + 1); if (x != null) n.Slots.Add(new KeyValuePair<string, ItemNode>(c.slot, x)); } foreach (var c in e.inventory) { var x = Node(c.instanceID, by, sure, depth + 1); if (x != null) n.Bag.Add(new KeyValuePair<int, ItemNode>(c.position, x)); } return n;
        }
        /// <summary>直接还原成存档格式，不用先把物品造出来，不认识的物品也原样保留。</summary>
        private static ItemTreeData Tree(ItemNode root) { var t = new ItemTreeData { rootInstanceID = 1 }; int next = 0; Grow(root, t, ref next); return t; }
        private static int Grow(ItemNode n, ItemTreeData t, ref int next)
        {
            var e = new ItemTreeData.DataEntry { instanceID = ++next, typeID = n.Type }; t.entries.Add(e); foreach (var v in n.Vars) e.variables.Add(v.Type == Value.Int ? new CustomData(v.Key, v.I) : v.Type == Value.Float ? new CustomData(v.Key, v.F) : v.Type == Value.Bool ? new CustomData(v.Key, v.I != 0) : v.Type == Value.Text ? new CustomData(v.Key, v.S) : new CustomData(v.Key, CustomDataType.Raw, v.B)); e.variables.Add(new CustomData("Inspected", n.Seen));
            foreach (var c in n.Slots) e.slotContents.Add(new ItemTreeData.SlotInstanceIDPair(c.Key, Grow(c.Value, t, ref next))); foreach (var c in n.Bag) e.inventory.Add(new ItemTreeData.InventoryDataEntry(c.Key, Grow(c.Value, t, ref next))); return e.instanceID;
        }

        // ---- 结算 ----
        /// <summary>接下来那次写盘就是结算：角色和「已结算」标记在同一次写入里，不会只成功一半。</summary>
        public static void Settle() { if (!Open) return; settling = true; SavesSystem.Save(SettledKey, Raid); LocalCoop.Gear.Settling = Raid; }
        /// <param name="ok">装备文件确实写成的玩家号。别的人的日志留着，下次再补。</param>
        public static void OnSaved(List<int> ok)
        {
            LocalCoop.Gear.Settling = 0; if (!Open || SavesSystem.CurrentSlot != slot) return; if (settling) { Close("正常结算", ok); return; } Fresh(); Write(Quiet);   // 局内别的原因写了存档，跟着更新时间
        }
        private static void Close(string why, List<int> ok) { Open = settling = false; LastAct = why; Net.Log("对局日志关闭：" + why); for (int i = 0; i < People; i++) if (i > 0 && !ok.Contains(i)) { if (File.Exists(FileOf(slot, i))) Net.Log(i + " 号的装备没写成，日志留着"); } else try { File.Delete(FileOf(slot, i)); } catch (Exception e) { Debug.LogWarning("[NetCoop] 删不掉日志: " + e.Message); } }

        // ---- 开机后补救 ----
        private sealed class Page { public ulong Raid, Key; public long Stamp; public float Hp; public ItemNode Items; }
        private static Page Load(int s, int who)
        {
            var f = FileOf(s, who); if (!File.Exists(f)) return null;
            try { var r = new Reader(File.ReadAllBytes(f)); if (r.U32() != Mark) throw new BadPacket("文件头"); var p = new Page { Raid = r.U64(), Key = r.U64(), Stamp = (long)r.U64(), Hp = r.F32() }; var b = r.Bytes(4 << 20); r.End(); p.Items = ItemWire.Read(new Reader(b), null); return p; }
            catch (Exception e) { Debug.LogError("[NetCoop] 对局日志坏了，不使用: " + e.Message); Archive(s, who, "坏"); return null; }
        }
        private static void Archive(int s, int who, string why) { var f = FileOf(s, who); try { if (File.Exists(f)) File.Move(f, f + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "." + why); } catch (Exception e) { Debug.LogWarning("[NetCoop] 归档日志失败: " + e.Message); } }
        /// <summary>重连时要出示的凭据和对局号。</summary>
        public static (ulong key, ulong raid) Ticket() { if (Open) return (Net.Key, Raid); var p = Load(SavesSystem.CurrentSlot, 0); return p == null ? (0, 0) : (p.Key, p.Raid); }

        /// <summary>关卡开始、角色还没读出来时调用。</summary>
        public static void OnLevelBegin()
        {
            if (Open) return; int s = SavesSystem.CurrentSlot; ulong saved = 0; for (int who = 0; who < People; who++) saved |= Mend(s, who); if (saved == 0) return; restored = true;
        }
        /// <summary>补一个人的。返回补好的对局号，没补就是 0。</summary>
        private static ulong Mend(int s, int who)
        {
            var p = Load(s, who); if (p == null) return 0; bool rejoin = Travel.InTrip && Travel.RaidId == p.Raid; var act = JournalRule.Decide(true, p.Raid, p.Stamp, StampOf(who), SettledOf(who), p.Items != null); if (who == 0) LastAct = act + (rejoin ? " 重连" : ""); Net.Log("发现上次的对局日志，" + who + " 号：" + act + (rejoin ? " 重连" : ""));
            if (act != JournalRule.Do.Restore) { Archive(s, who, act == JournalRule.Do.Archive ? "过期" : "空"); return 0; }
            ItemTreeData tree; try { tree = Tree(p.Items); } catch (Exception e) { Debug.LogError("[NetCoop] 日志里的东西还原不了: " + e); Archive(s, who, "失败"); return 0; }
            try { if (who > 0) LocalCoop.Gear.Restore(who, tree, Mathf.Max(1, p.Hp), p.Raid, !rejoin); else { SavesSystem.Save("Item/", "MainCharacterItemData", tree); SavesSystem.Save("MainCharacterHealth", Mathf.Max(1, p.Hp)); } }
            catch (Exception e) { Debug.LogError("[NetCoop] 补回时写不进去，日志留着，下次进关卡再试: " + e); return 0; }
            if (rejoin) return 0; if (who == 0) { SavesSystem.Save(SettledKey, p.Raid); SavesSystem.SaveFile(); } Archive(s, who, "已补回"); return p.Raid;
        }
        private static bool restored; public static void OnReady() { if (!restored) return; restored = false; Duckov.UI.NotificationText.Push(Ui.L("已补回上次联机掉线时身上的东西", "Restored what you carried when the last co-op raid was cut off")); }
    }

}
