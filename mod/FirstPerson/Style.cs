using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using Newtonsoft.Json.Linq; using UnityEngine;
namespace FirstPerson
{
    /// <summary>持枪的样子：腰射、跑步、换弹、开镜快慢，按三角洲行动的公开视频一项项对出来的。逐项看：和它自带预设一样的才换，玩家调过的那一项不动。只改内存里手上这把枪，换枪就还原。</summary>
    internal class Style
    {
        /// <summary>所有枪都一样的。闪避还是原版的动作，它另外加的镜头下沉、枪侧倒和抖动收掉。</summary>
        static readonly Dictionary<string, float> All = new Dictionary<string, float>
        {
            ["cameraSlidePositionY"] = -0.06f, ["cameraSlideShakePosition"] = 0, ["cameraSlideShakeRotation"] = 0, ["slideRotationZ"] = 4, ["slidePositionX"] = 0, ["slidePositionY"] = -0.03f, ["slideWeaponShakePositionX"] = 0.002f, ["slideWeaponShakePositionY"] = 0.002f,
            ["muzzleDirectionSpreadEnabled"] = 0, // 它让枪口乱晃来表示散布，还因此藏掉准星。关了准星就回来，散布照游戏自己的
            ["sprintLeftHandDetachEnabled"] = 0, // 跑步两只手都不离枪
            ["cameraSprintPositionBobX"] = 0.03f, ["cameraSprintPositionBobY"] = 0.08f, // 它默认上下晃 9 厘米，看着晕
        };
        /// <summary>长枪端着时放多低。想换档改这一个数：低 -0.125，更低 -0.155，最低 -0.19。</summary>
        const float Low = -0.155f;
        /// <summary>长枪。枪从右下斜着指向画面中间，最高处低于画面正中，看得见机匣、护木和左手；跑起来竖在右边；换弹时枪抬高、往右倒，露出左侧和弹匣，左手下去换。</summary>
        static readonly Dictionary<string, float> Long = new Dictionary<string, float>
        {
            ["hipPositionX"] = 0.225f, ["hipPositionY"] = Low, ["hipPositionZ"] = -0.01f, ["hipRotationX"] = -5.5f, ["hipRotationY"] = -7.5f, ["hipRotationZ"] = -2,
            ["sprintPositionX"] = 0.17f, ["scopeSprintPositionX"] = 0.17f, ["sprintPositionY"] = -0.16f, ["scopeSprintPositionY"] = -0.16f, ["sprintRotationZ"] = 14, ["scopeSprintRotationZ"] = 14, ["adsEnterDuration"] = 0.28f, ["adsExitDuration"] = 0.24f,
            ["reloadPositionX"] = -0.045f, ["reloadPositionY"] = 0.075f, ["reloadPositionZ"] = 0.08f, ["reloadRotationX"] = -17, ["reloadRotationY"] = -9, ["reloadRotationZ"] = -32, ["reloadTouchEnabled"] = 1,
        };
        /// <summary>手枪：两手端在中间偏右，枪口低于画面正中。</summary>
        static readonly Dictionary<string, float> Pistol = new Dictionary<string, float>
        {
            ["hipPositionX"] = 0.11f, ["hipPositionY"] = -0.055f, ["hipPositionZ"] = 0.14f, ["hipRotationX"] = -3, ["hipRotationY"] = -5, ["hipRotationZ"] = 0, ["adsEnterDuration"] = 0.20f, ["adsExitDuration"] = 0.18f,
        };
        static readonly string[] LongTypes = { "GunType_AR", "GunType_BR", "GunType_SMG", "GunType_SHT", "GunType_SNP", "GunType_MAG" };
        /// <summary>一发一发压的枪：它每压一发都把枪落回去再抬起来，像在点头。它那几套换弹姿势全清零，抬枪由 Hands.Raise 做，抬着不动直到压满。</summary>
        static readonly Dictionary<string, float> Single = new[] { "reload", "shotgunSecondReload", "adsReload", "adsShotgunSecondReload" }.SelectMany(k => new[] { "PositionX", "PositionY", "PositionZ", "RotationX", "RotationY", "RotationZ" }.Select(x => k + x)).ToDictionary(k => k, k => 0f);
        internal static IEnumerable<KeyValuePair<string, float>> For(IEnumerable<string> tags) { var t = tags.ToList(); return t.Any(LongTypes.Contains) ? All.Concat(Long) : t.Contains("GunType_PST") ? All.Concat(Pistol) : All; }

        object held; readonly List<(FieldInfo f, object old, object put)> set = new List<(FieldInfo, object, object)>();

        /// <summary>base0：这把枪的参数是从哪把借来的，没借就是它自己。</summary>
        public void Look(object p, IEnumerable<string> tags, bool single, int base0)
        {
            if (ReferenceEquals(p, held)) return; Undo();
            if (!Preset.Get(p.GetType(), base0, out var was)) return; held = p;
            var blank = Activator.CreateInstance(p.GetType()); int kept = 0;
            foreach (var kv in single ? For(tags).Where(q => !Single.ContainsKey(q.Key)).Concat(Single) : For(tags))
            {
                var f = p.GetType().GetField(kv.Key) ?? throw new MissingFieldException(kv.Key); var now = f.GetValue(p); var from = was?[kv.Key] is JToken t ? Num(t.ToObject(f.FieldType)) : Num(f.GetValue(blank));
                if (Mathf.Abs(Num(now) - from) > 1e-3f) { kept++; continue; } var v = f.FieldType == typeof(bool) ? (object)(kv.Value != 0) : kv.Value; f.SetValue(p, v); set.Add((f, now, v));
            }
            Debug.Log($"[FirstPerson] 持枪换了 {set.Count} 项，玩家调过的 {kept} 项没动");
        }
        static float Num(object o) => o is bool b ? (b ? 1 : 0) : Convert.ToSingle(o);
        /// <summary>还原。中途被玩家在编辑器里改过的留着。</summary>
        public void Undo() { foreach (var (f, old, put) in set) if (Equals(f.GetValue(held), put)) f.SetValue(held, old); set.Clear(); held = null; }
    }

    /// <summary>它加的「按 J 把枪转一圈」默认关掉。玩家给这个动作换过按键，就是自己想要，留着。原版没有这个动作，闪避不受影响。</summary>
    internal static class Spin
    {
        const string Option = "FirstPersonCamera_WeaponSpinKeyCode"; static float next; static bool off;
        public static void Look(Type controller, object me, BindingFlags any)
        {
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 1; var load = controller.Assembly.GetTypes().First(t => t.Name == "OptionsHelper").GetMethod("LoadKeyCode", any);
            bool want = (KeyCode)load.Invoke(null, new object[] { Option, KeyCode.J }) == KeyCode.J; var key = controller.GetField("weaponSpinKey", any); var at = controller.GetField("weaponSpinNextKeyRefresh", any);
            if (want) { key.SetValue(me, KeyCode.None); at.SetValue(me, float.MaxValue); if (!off) Debug.Log("[FirstPerson] 按 J 转枪已关掉，给它换个按键就能用"); } else if (off) at.SetValue(me, 0f); off = want;
        }
        public static void Undo(Type controller, object me, BindingFlags any) { if (off && me != null) controller.GetField("weaponSpinNextKeyRefresh", any).SetValue(me, 0f); off = false; next = 0; }
    }
}
