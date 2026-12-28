using System;
using System.Linq;
using System.Reflection;
using ItemStatsSystem;
using UnityEngine;

namespace LocalCoop
{
    /// <summary>护甲等级，读自「甲弹对抗」，没装时退回防护数值。算法和「战术界面」一致。</summary>
    internal static class Armors
    {
        private static bool looked; private static PropertyInfo armor; private static FieldInfo config;
        public static int Level(Item i)
        {
            if (!looked)
            {
                looked = true; var rt = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "DuckovArmorCombat")?.GetTypes().FirstOrDefault(t => t.Name == "Runtime" && t.GetField("Config") != null);
                config = rt?.GetField("Config"); armor = config?.FieldType.GetProperty("Armor");
            }
            var c = armor != null ? config.GetValue(null) : null;
            if (c != null) { var t = armor.GetValue(c); var a = new object[] { i.TypeID, null }; var m = armor.PropertyType.GetMethod("TryGetValue") ?? t?.GetType().GetMethod("TryGetValue"); if (t != null && m != null && (bool)m.Invoke(t, a)) return Convert.ToInt32(a[1]); }
            float s = Mathf.Max(i.GetStatValue("BodyArmor".GetHashCode()), i.GetStatValue("HeadArmor".GetHashCode())); return s > 0 ? Mathf.RoundToInt(s) : Mathf.Clamp(i.Quality, 0, 6);
        }
    }
}
