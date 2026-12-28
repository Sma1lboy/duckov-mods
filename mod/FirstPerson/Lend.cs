using System; using System.Collections.Generic; using System.Reflection;
namespace FirstPerson
{
    /// <summary>借参数的规则，不依赖游戏。第一人称模组给没调过的枪一份空白参数，枪会摆在画面中间、没有手；这里从同类枪那份抄过来，只动内存里的对象，不写它的文件。</summary>
    public static class Lend
    {
        // 它自带的预设里，几乎空白的最多改了 31 项，真正调过的最少改了 106 项（工坊 3785095584，2026-12-24 版）。它换了参数表要重新量
        public const int Tuned = 64;

        /// <summary>每类枪借哪一把的。前面的没有就用后面的。</summary>
        public static int[] Donors(IEnumerable<string> tags)
        {
            foreach (var t in tags) switch (t)
            {
                case "GunType_AR": return new[] { 238, 240 };
                case "GunType_BR": return new[] { 787, 683 };
                case "GunType_SMG": return new[] { 655, 258 };
                case "GunType_PST": return new[] { 254, 784 };
                case "GunType_SNP": return new[] { 780, 782 };
                case "GunType_SHT": return new[] { 250, 1386 };
                case "GunType_MAG": return new[] { 407, 780 };
                case "GunType_ARR": return new[] { 1298, 357 };
                case "GunType_Rocket": return new[] { 327 };
            }
            return new[] { 238, 240 };
        }

        public static bool Same(object a, object b) => a is float x && b is float y ? Math.Abs(x - y) < 1e-5f : Equals(a, b);
        public static List<FieldInfo> Fields(Type t) { var l = new List<FieldInfo>(); foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) if (f.Name != "gunTypeId" && !f.IsInitOnly && (f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool))) l.Add(f); return l; }
        public static int Changed(object p, object blank, List<FieldInfo> fs) { int n = 0; foreach (var f in fs) if (!Same(f.GetValue(p), f.GetValue(blank))) n++; return n; }
        /// <summary>把空白的项填上，玩家自己动过的项留着。返回填了几项。</summary>
        public static int Fill(object p, object donor, object blank, List<FieldInfo> fs)
        {
            int n = 0; foreach (var f in fs) { var d = f.GetValue(donor); if (Same(f.GetValue(p), f.GetValue(blank)) && !Same(d, f.GetValue(blank))) { f.SetValue(p, d); n++; } }
            return n;
        }
    }
}
