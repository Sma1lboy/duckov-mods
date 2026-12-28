using System;
using System.Collections.Generic;
using System.Linq;

namespace Market.Core
{
    /// <summary>两级分类、固定的次序、搜索。每件东西恰好属于一个大类里的一个小类，分不出来的归「其他」。</summary>
    public static class Kinds
    {
        public sealed class Name { public string id, zh, en; public Name(string i, string z, string e) { id = i; zh = z; en = e; } }
        private static Name N(string i, string z, string e) => new Name(i, z, e);
        public static readonly Name[] Groups = { N("ammo", "子弹", "Ammo"), N("gun", "武器", "Weapons"), N("acc", "配件", "Parts"), N("gear", "护具", "Gear"), N("med", "医疗", "Meds"), N("stuff", "材料收藏", "Goods"), N("key", "钥匙", "Keys"), N("misc", "其他", "Other") };
        private static readonly Name rest = N("x", "其他", "Other");
        private static readonly Dictionary<string, Name[]> subs = new Dictionary<string, Name[]>
        {
            ["ammo"] = new[] { N("SMG", "S 弹", "S"), N("AR", "AR 弹", "AR"), N("BR", "L 弹", "L"), N("SNP", "狙击弹", "Sniper"), N("SHT", "霰弹", "Shotgun"), N("MAG", "MAG 弹", "MAG"), N("ARR", "箭矢", "Arrows"), N("Rocket", "火箭弹", "Rockets"), N("PWS", "能量弹", "Energy"), rest },
            ["gun"] = new[] { N("GunType_PST", "手枪", "Pistols"), N("GunType_SMG", "冲锋枪", "SMGs"), N("GunType_AR", "步枪", "Rifles"), N("GunType_BR", "射手步枪", "Battle rifles"), N("GunType_SNP", "狙击枪", "Snipers"), N("GunType_SHT", "霰弹枪", "Shotguns"), N("GunType_MAG", "大口径", "Magnums"), N("GunType_ARR", "弓", "Bows"), N("GunType_Rocket", "火箭筒", "Launchers"), N("melee", "近战", "Melee"), N("throw", "投掷物", "Throwables"), rest },
            ["acc"] = new[] { N("Scope", "瞄具", "Scopes"), N("Muzzle", "枪口", "Muzzles"), N("Grip", "握把", "Grips"), N("Stock", "枪托", "Stocks"), N("Magazine", "弹匣", "Magazines"), N("TecEquip", "战术挂件", "Tactical"), rest },
            ["gear"] = new[] { N("Helmat", "头盔", "Helmets"), N("Armor", "护甲", "Armor"), N("FaceMask", "面罩", "Masks"), N("Headset", "耳机", "Headsets"), N("Backpack", "背包", "Backpacks"), N("Continer", "收纳箱", "Cases"), rest },
            ["med"] = new[] { N("heal", "治疗", "Healing"), N("inject", "针剂", "Injectors"), N("food", "食物和水", "Food & water"), rest },
            ["stuff"] = new[] { N("elec", "电子", "Electronics"), N("tool", "工具", "Tools"), N("mat", "材料日用", "Materials"), N("lux", "收藏品", "Valuables"), N("totem", "图腾", "Totems"), rest },
            ["key"] = new[] { N("normal", "普通钥匙", "Keys"), N("special", "特殊钥匙", "Special keys") }, ["misc"] = new[] { rest },
        };
        public static Name[] Subs(string group) => subs[group]; public static Name Sub(string group, string id) => subs[group].First(s => s.id == id); public static Name Group(string id) => Groups.First(g => g.id == id);

        /// <summary>口径属于子弹的哪个小类。</summary>
        public static string Ammo(string caliber) { var c = caliber == "PWL" ? "PWS" : caliber; return subs["ammo"].Any(x => x.id == c) ? c : "x"; }
        public static (string group, string sub) Of(ItemDef d)
        {
            string First(string g) => subs[g].Select(x => x.id).FirstOrDefault(d.Has) ?? "x";
            if (d.Has("Key") || d.Has("SpecialKey")) return ("key", d.Has("SpecialKey") || d.Has("ColorCard") || d.Has("Special") ? "special" : "normal"); if (d.Has("Bullet")) return ("ammo", Ammo(d.caliber)); if (d.Has("MeleeWeapon")) return ("gun", "melee"); if (d.gun || d.Has("Gun")) return ("gun", First("gun")); if (d.Has("Explosive")) return ("gun", "throw");
            if (d.Has("Accessory")) return ("acc", First("acc")); if (First("gear") != "x") return ("gear", First("gear")); if (d.Has("Medic") && ((d.name ?? "").Contains("维修") || (d.en ?? "").Contains("Repair"))) return ("stuff", "tool"); /* 有的模组把护甲维修包也标成药 */ if (d.Has("Injector")) return ("med", "inject"); if (d.Has("Healing")) return ("med", "heal"); if (d.Has("Food") || d.Has("Drink") || d.Has("Fish")) return ("med", "food"); if (d.Has("Medic")) return ("med", "x");
            if (d.Has("Totem")) return ("stuff", "totem"); if (d.Has("Electric") || d.Has("Computer")) return ("stuff", "elec"); if (d.Has("Luxury") || d.Has("Gem") || d.Has("Collection")) return ("stuff", "lux"); if (d.Has("Tool")) return ("stuff", "tool"); if (d.Has("Material") || d.Has("Daily")) return ("stuff", "mat"); return ("misc", "x");
        }
        /// <summary>等级。子弹是生锈、普通、穿甲、高级穿甲……护甲和头盔就是防护等级。特殊物品的品质是 9 以上，排最后。</summary>
        public static int Level(ItemDef d) => d.quality < 0 ? 0 : Math.Min(d.quality, 9);
        /// <summary>护甲和头盔能按等级选。</summary>
        public static bool Graded(ItemDef d) { var k = Of(d); return k.group == "gear" && (k.sub == "Armor" || k.sub == "Helmat") && d.quality >= 1 && d.quality <= 8; }
        private static int Place(ItemDef d) { var k = Of(d); return Array.FindIndex(Groups, g => g.id == k.group) * 100 + Array.FindIndex(subs[k.group], s => s.id == k.sub); }

        public enum Sort { Kind, High, Low, Level, Deal, Worth }
        public sealed class Item { public Entry e; public double price, usual; /* usual 是七日均价 */ public bool sold; }
        /// <summary>
        /// 排一次，得到固定的次序。没人在卖的放在各组最后；同价同级按物品编号，所以每次打开都一样。
        /// 之后价格怎么变都不重排，界面只在原地更新数字。
        /// </summary>
        public static List<Item> Order(IEnumerable<Item> items, Sort how)
        {
            var list = items.OrderBy(i => how == Sort.Kind ? Place(i.e.def) : 0).ThenBy(i => i.sold ? 0 : 1); switch (how)
            {
                case Sort.Kind: list = list.ThenBy(i => Level(i.e.def)).ThenBy(i => i.price); break; case Sort.High: list = list.ThenByDescending(i => i.price); break; case Sort.Low: list = list.ThenBy(i => i.price); break;
                case Sort.Level: list = list.ThenByDescending(i => Level(i.e.def) > 8 ? 0 : Level(i.e.def)).ThenBy(i => i.price); break; case Sort.Deal: list = list.ThenBy(i => i.price / Math.Max(1, i.usual)); break; default: list = list.ThenByDescending(i => i.price * i.e.def.stack); break;
            }
            return list.ThenBy(i => i.e.Id).ToList();
        }

        // ---- 搜索：名字、口径、小类、等级都能搜，空格分开的每个词都要中 ----
        private static readonly string[] cn = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };
        private static string Flat(string s) => (s ?? "").ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("　", "");
        private static string Digits(string s) { for (int i = 1; i < cn.Length; i++) s = s.Replace(cn[i] + "级", i + "级"); return s; }
        public static bool Match(string query, ItemDef d, string shown)
        {
            var k = Of(d); var g = Group(k.group); var u = Sub(k.group, k.sub); string level = Level(d) <= 8 ? Level(d) + "级" : ""; string extra = k.sub == "Armor" ? level + "甲" + level + "护甲" + level + "防弹衣" : k.sub == "Helmat" ? level + "头盔" + level + "头" : level + u.zh; string all = Digits(Flat(shown + "|" + d.name + "|" + d.en + "|" + g.zh + "|" + g.en + "|" + u.zh + "|" + u.en + "|" + d.caliber + "|" + extra + "|lv" + Level(d) + "|lv." + Level(d)));
            if (all.Contains(Digits(Flat(query)))) return true; var words = query.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries); return words.Length > 1 && words.All(w => all.Contains(Digits(Flat(w))));
        }
    }
}
