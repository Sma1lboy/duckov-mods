using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Saves;
using SkinShop.Core;
using UnityEngine;

namespace SkinShop
{
    /// <summary>
    /// 给别的模组用的接口：某个存档位里，这把枪、这个人现在穿着什么皮肤；再把它套到一个摆着的模型上。
    /// 读的那些主菜单里就能用，不写存档，不抽取，不计数。只有 WearGun 和 WearSuit 会真的换上并存盘。用反射调，签名不会改；返回的皮肤字符串原样传回来就行，不要自己拆。
    /// </summary>
    public static class Showcase
    {
        // ---------- 正在玩的这个存档：陈列、挑选、换上 ----------
        /// <summary>一个配色。Index 是它在这把枪里排第几，从 0 起；Id 是「款/配色」，不会变。</summary>
        public sealed class Tone { public int Index; public string Id, Name, Line; public Color Glow, Dot; }
        /// <summary>一件拥有的皮肤。Key 原样传给 DressGun、HangGun；Id 传给 WearGun。</summary>
        public sealed class Item { public int Id, Gun; public string Key, Name, Quality, Grade; public Tone Tone; public bool Fine; public float Wear; }

        /// <summary>记录读得出来、能用。没进游戏、读坏了都是假。</summary>
        public static bool Open => Vault.S != null && Vault.Error == null;
        /// <summary>有皮肤的枪，按商城里的顺序。和别的枪共用皮肤的不单独列。</summary>
        public static int[] Guns() => (int[])Vault.Guns.Clone();
        public static string GunName(int gun) => Vault.GunName(GunModel.Main(gun));
        /// <summary>这把枪有哪些配色。每把枪的个数不一样，不要写死。</summary>
        public static Tone[] Tones(int gun) { var l = Lines.Of(GunModel.Main(gun)); return l == null ? new Tone[0] : Enumerable.Range(0, l.Tones.Length).Select(i => Make(l, i)).ToArray(); }
        private static Tone Make(Line l, int i) { var p = Palette.Of(l.Id, i); var s = Style.Of(l.Id, i); return new Tone { Index = i, Id = l.Id + "/" + l.Tones[i].Id, Name = Ui.L(p.Zh, p.En), Line = Ui.L(l.Zh, l.En), Glow = s.Glow, Dot = s.Shard[0] }; }
        /// <summary>拥有的皮肤；gun 为 0 是全部。</summary>
        public static Item[] Owned(int gun = 0)
        {
            if (!Open) return new Item[0]; int own = gun == 0 ? 0 : GunModel.Main(gun); return Vault.S.owned.Where(k => (own == 0 || k.gun == own) && Vault.Guns.Contains(k.gun) && k.color >= 0 && k.Line == Lines.Of(k.gun).Id).Select(k => { var look = Vault.LookOf(k); var tone = Make(Lines.Get(k.Line), k.color); return new Item { Id = k.id, Gun = k.gun, Key = Pack(k), Name = tone.Name, Quality = look.QualityName, Grade = look.GradeName, Tone = tone, Fine = k.fine, Wear = (float)k.wear }; }).ToArray();
        }
        /// <summary>这把枪正在用的那件的编号，没有是 0。</summary>
        public static int WornId(int gun, int who = 0) => Open ? Vault.S.On(GunModel.Main(gun), who)?.id ?? 0 : 0;
        /// <summary>换上一件；id 为 0 是换回原版。会存盘，只在基地里有效。返回换成了没有。</summary>
        public static bool WearGun(int gun, int id, int who = 0) { int own = GunModel.Main(gun); if (!Open || !Vault.InBase || id != 0 && Vault.S.Find(id)?.gun != own) return false; Vault.Wear(own, id, who); return WornId(own, who) == id; }
        /// <summary>能穿的成套头盔背包：有那个配色的极品才有。</summary>
        public static Tone[] Suits() { var l = Lines.Get(Lines.Storm); return !Open || l == null ? new Tone[0] : Enumerable.Range(0, l.Tones.Length).Select(i => Make(l, i)).Where(t => Vault.S.Suit(t.Id) != null).ToArray(); }
        /// <summary>正在穿的成套，Tone.Id；没穿是空字符串。</summary>
        public static string WornSuit(int who = 0) => Open ? Vault.S.SuitBy(who) : "";
        /// <summary>穿上一套，传 Tone.Id；空字符串是脱下。会存盘，只在基地里有效。</summary>
        public static bool WearSuit(string id, int who = 0) { id ??= ""; if (!Open || !Vault.InBase) return false; Vault.Dress(id, id != "", who); return WornSuit(who) == id; }
        /// <summary>给一个挂着的头盔或背包换成某一套的样子，只是看，不算穿上。id 为空换回原样。</summary>
        public static void FitSuit(Transform socket, bool helmet, string id) { try { var k = Open ? Vault.S.Suit(id) : null; Gear.Fit(socket, helmet ? Gear.Helmet : Gear.Pack, k == null ? null : Vault.LookOf(k)); } catch (Exception e) { Warn("摆成套头盔背包", e); } }
        /// <summary>和 DressGun 一样，多建一层省面的远模型，按画面里枪有多大自己切换。一屋子挂很多把时用这个。</summary>
        public static Component HangGun(GameObject model, int gun, string skin) => Dress(model, gun, skin, false);

        // ---------- 任意存档位：只读 ----------
        /// <summary>这把枪正在用的皮肤；没有就是空。who：0 是主角，1 到 3 是分屏的额外玩家。</summary>
        public static string GunSkin(int slot, int gun, int who = 0) { try { int own = GunModel.Main(gun); var k = Peek(slot)?.On(own, who); return k != null && Vault.Guns.Contains(own) && k.color >= 0 && k.Line == Lines.Of(own).Id ? Pack(k) : null; } catch (Exception e) { Warn("读枪皮肤", e); return null; } }
        /// <summary>正在穿的成套头盔背包；没有就是空。</summary>
        public static string SuitSkin(int slot, int who = 0) { try { var s = Peek(slot); var k = s?.Suit(s.SuitBy(who)); return k == null || k.Line != Lines.Storm ? null : Pack(k); } catch (Exception e) { Warn("读头盔背包", e); return null; } }

        /// <summary>
        /// 套到一把摆着的枪上。model 是枪的模型根（物品的 ItemGraphic，或手里那把枪的物件）。skin 为空时换回没皮肤的样子：设置里开着新枪模就是新枪模，否则原样。
        /// 可以反复调，样子没变就什么都不做。皮肤第一次要在后台备一两秒，备好之前显示原来的枪。返回挂上去的组件，没换就是空。
        /// </summary>
        public static Component DressGun(GameObject model, int gun, string skin) => Dress(model, gun, skin, true);
        private static Component Dress(GameObject model, int gun, string skin, bool near)
        {
            if (model == null) return null; try
            {
                var look = Unpack(skin); if (look == null || !Vault.Guns.Contains(GunModel.Main(gun))) { var s = model.GetComponent<Skinned>(); if (s != null) UnityEngine.Object.DestroyImmediate(s); return PlainGun.Put(model, gun); }
                var p = model.GetComponent<PlainGun>(); if (p != null) UnityEngine.Object.DestroyImmediate(p); return Skinned.Put(model, gun, look, near, near, true);
            }
            catch (Exception e) { Warn("给摆着的枪穿皮肤", e); return null; }
        }
        /// <summary>给一个摆着的人穿上成套头盔背包；skin 为空就脱下。换了头盔或背包以后要再调一次。人没戴头盔、没背包时不会凭空多出来。</summary>
        public static void DressBody(CharacterModel body, string skin) { if (body == null) return; try { Gear.Fit(body, Unpack(skin)); } catch (Exception e) { Warn("给摆着的人穿头盔背包", e); } }
        internal static bool DressPieces(int slot, GameObject helmet, GameObject pack)
        {
            try { var look = Unpack(SuitSkin(slot)); if (look == null) return false; bool any = false; void One(GameObject g, int type) { if (g == null || g.transform.parent == null) return; Gear.On(g.transform, g.transform.parent, type, look); any |= g.GetComponent<Gear>() != null; } One(helmet, Gear.Helmet); One(pack, Gear.Pack); return any; }
            catch (Exception e) { Warn("给摆着的头盔背包换样子", e); return false; }
        }
        /// <summary>DressGun 返回的组件备好了没有。空的算备好。</summary>
        public static bool Ready(Component worn) => worn is Skinned s ? s == null || s.Ready : !(worn is PlainGun p) || p == null || p.Ready;

        private static void Warn(string what, Exception e) => Debug.LogWarning("[SkinShop] " + what + "没成，保持原样：" + e.Message);
        private static string Pack(Skin k) => string.Join("/", k.what, k.fine ? 1 : 0, k.wear.ToString("R", CultureInfo.InvariantCulture), k.seed);
        private static Look Unpack(string s) { if (string.IsNullOrEmpty(s)) return null; var p = s.Split('/'); if (p.Length != 6) return null; int tone = Lines.Get(p[1])?.IndexOf(p[2]) ?? -1; if (tone < 0) return null; return new Look { Line = p[1], Template = tone, Fine = p[3] == "1", Wear = float.Parse(p[4], CultureInfo.InvariantCulture), Seed = int.Parse(p[5]), Clear = true }; }

        private static readonly Dictionary<int, (string rev, State s)> read = new Dictionary<int, (string, State)>(); private static readonly Dictionary<int, (DateTime at, long size, string rev)> seen = new Dictionary<int, (DateTime, long, string)>();
        /// <summary>存档是纯文本，直接找那一行，比把整个存档解析一遍快得多。格式变了找不到时才用存档库读。</summary>
        private static string Revision(string full, string file)
        {
            string text; using (var r = new StreamReader(new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) text = r.ReadToEnd(); int i = text.IndexOf("\"" + Store.Key + "\"", StringComparison.Ordinal); if (i < 0) return null; var m = System.Text.RegularExpressions.Regex.Match(text.Substring(i, Math.Min(400, text.Length - i)), "\"value\"\\s*:\\s*\"([^\"]*)\""); if (m.Success) return m.Groups[1].Value;
            var disk = new ES3Settings(ES3.Location.File); return ES3.KeyExists(Store.Key, file, disk) ? ES3.Load<string>(Store.Key, file, disk) : null;
        }
        /// <summary>某个存档位现在的记录。正在玩的就是内存里那份，否则从磁盘读。游戏自带的按槽位读会给空槽位新建存档、坏了还会拿备份覆盖，所以不用它。</summary>
        private static State Peek(int slot)
        {
            using var lag = Lag.Do("读皮肤记录"); if (Here.Level != null && slot == SavesSystem.CurrentSlot && Vault.S != null) return Vault.S; string file = SavesSystem.GetFilePath(slot), full = Path.Combine(Application.persistentDataPath, file); var f = new FileInfo(full); if (!f.Exists) return null;
            if (!seen.TryGetValue(slot, out var was) || was.at != f.LastWriteTimeUtc || was.size != f.Length) { seen[slot] = was = (f.LastWriteTimeUtc, f.Length, Revision(full, file)); }
            if (string.IsNullOrEmpty(was.rev)) return null; if (read.TryGetValue(slot, out var got) && got.rev == was.rev) return got.s; var s = new Store(Path.Combine(Application.persistentDataPath, "SkinShop", "slot_" + slot)).Read(was.rev); read[slot] = (was.rev, s); return s;
        }
        /// <summary>开机时先把清单和读记录的那套准备好，菜单里第一次问就不会顿。</summary>
        internal static void Warm() { try { _ = Vault.Guns; Newtonsoft.Json.JsonConvert.DeserializeObject<State>(Newtonsoft.Json.JsonConvert.SerializeObject(new State())); Gloss.Warm(); _ = Fx.Arcs; Peek(SavesSystem.CurrentSlot); } catch (Exception e) { Warn("提前准备", e); } }
        internal static void Forget() { read.Clear(); seen.Clear(); }
    }

    /// <summary>主菜单的活场景用：当前存档位里玩家 1 穿着什么，就给摆着的东西套上。没有就返回假，保持原样。备好之前也是原样，不用等。</summary>
    public static class MenuLink
    {
        /// <summary>没皮肤的 M7、M14、StG 77 会换成新枪模（设置里能关），和局内一样，也返回真。</summary>
        public static bool Gun(GameObject gun, int typeID) => gun != null && Showcase.DressGun(gun, typeID, Showcase.GunSkin(SavesSystem.CurrentSlot, typeID)) != null;
        /// <summary>头盔、背包要已经挂在人身上，按它们的父节点摆。duck 目前用不到，留着以后用。</summary>
        public static bool Gear(Transform duck, GameObject helmet, GameObject backpack) => Showcase.DressPieces(SavesSystem.CurrentSlot, helmet, backpack);
    }
}
