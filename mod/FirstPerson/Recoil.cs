using System; using System.Collections.Generic; using System.Reflection; using Duckov.Options; using Duckov.Options.UI; using SodaCraft.Localizations; using UnityEngine;
namespace FirstPerson
{
    /// <summary>
    /// 开镜连射的后坐换成能练的枪线（见 Climb.cs）。它自己那份每发随机往左右翻，停火又不管玩家压没压都往回拉；这里等它推完，当场收回，换成我们的。
    /// 只管第一人称、开着镜、自己手里这把；腰射和俯视照旧。它的后坐开关关着就不动，它的强度滑条照样有用。
    /// </summary>
    [DefaultExecutionOrder(9000)] // 它在 10000 把 pitch、yaw 写进镜头
    internal class Recoil : MonoBehaviour
    {
        /// <summary>后坐强度的几档；随机圈的半径是原版开镜散布的百分之几，以及最小、最大（度）。圈在 Options 里存成 FirstPerson_Circle，放宽改它就行。</summary>
        internal const string StrengthKey = "FirstPerson_Recoil", CircleKey = "FirstPerson_Circle"; internal static readonly float[] Steps = { 0.5f, 0.75f, 1, 1.25f, 1.5f }; const float Sway = 2 /* 左右摆的幅度，原样的话枪线看着是直的 */, Circle = 1.2f, CircleMin = 0.03f, CircleMax = 0.15f;
        internal static float Strength = 1, Wide = Circle; static float read;
        internal static int Level => Mathf.Clamp(OptionsManager.Load(StrengthKey, 2), 0, Steps.Length - 1);
        internal static void Read() { if (Time.unscaledTime < read) return; read = Time.unscaledTime + 1; Strength = Steps[Level]; Wide = Mathf.Clamp(OptionsManager.Load(CircleKey, Circle), 0, 100); }

        internal Type Controller; internal Func<object> Me; internal Func<bool> First; const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        FieldInfo pitch, yaw, sumV, sumH, lastV, lastH, firing; MethodInfo loadFloat; bool off; readonly Climb climb = new Climb(); ItemAgent_Gun held; int shot; float at = -9, wait, rate = 8, p0, y0; bool known;

        void OnEnable() => ItemAgent_Gun.OnMainCharacterShootEvent += Shot; void OnDisable() => ItemAgent_Gun.OnMainCharacterShootEvent -= Shot;

        /// <summary>随机圈的半径（度）。跟着枪和配件的开镜散布走，减散布的配件照样有用。</summary>
        internal static float Radius(ItemAgent_Gun gun) { var i = gun.Item; float most = i.GetStatValue("MaxScatterADS".GetHashCode()) * i.GetStatValue("ScatterFactorADS".GetHashCode()); return Mathf.Clamp(most * Wide / 100, CircleMin, Mathf.Max(CircleMax, CircleMax * Wide / Circle)); }

        bool Ready()
        {
            if (off) return false; if (pitch != null) return true; FieldInfo F(string n) => Controller.GetField(n, Any); pitch = F("pitch"); yaw = F("yaw"); sumV = F("accumulatedRecoilV"); sumH = F("accumulatedRecoilH"); lastV = F("recentRecoilV"); lastH = F("recentRecoilH"); firing = F("isShooting");
            foreach (var t in Controller.Assembly.GetTypes()) if (t.Name == "OptionsHelper") loadFloat = t.GetMethod("LoadFloat", Any);
            if (pitch == null || yaw == null || sumV == null || sumH == null || lastV == null || lastH == null || firing == null || loadFloat == null) { off = true; pitch = null; Debug.LogWarning("[FirstPerson] 找不到它的后坐，开镜后坐照它原来的"); return false; } return true;
        }

        void Shot(ItemAgent_Gun gun)
        {
            var me = Me(); var main = CharacterMainControl.Main; if (me == null || main == null || gun != main.GetGun() || !First() || gun.AdsValue < 0.5f || !Ready()) return; Meet(gun);
            var vs = (List<float>)lastV.GetValue(me); var hs = (List<float>)lastH.GetValue(me); if (vs.Count == 0 || hs.Count != vs.Count) return; // 它的后坐开关关着
            int n = vs.Count - 1; float v = vs[n], h = hs[n]; vs.RemoveAt(n); hs.RemoveAt(n); Add(sumV, me, -v); Add(sumH, me, -h); Add(pitch, me, v); Add(yaw, me, -h);

            float gap = 1 / Mathf.Max(0.1f, gun.ShootSpeed); if (gun != held || Time.time - at > Mathf.Max(0.3f, gap * 2.2f)) shot = 0; else shot++; held = gun; at = Time.time; Read();
            float k = Strength * LevelManager.Rule.RecoilMultiplier * (float)loadFloat.Invoke(null, new object[] { "FirstPersonCamera_RecoilStrength", 0.1f }) / Mathf.Max(0.01f, gun.CharacterRecoilControl);
            float up = (Map(gun.RecoilVMin) + Map(gun.RecoilVMax)) / 2 * gun.RecoilScaleV * k, side = (Map(Mathf.Abs(gun.RecoilHMin)) + Map(Mathf.Abs(gun.RecoilHMax))) / 2 * gun.RecoilScaleH * k;
            var (a, b) = Route.At(gun.Item.TypeID, shot); a *= UnityEngine.Random.Range(0.94f, 1.06f); b += UnityEngine.Random.Range(-0.06f, 0.06f);
            wait = Mathf.Max(gun.RecoilRecoverTime, gap * 1.15f) + 0.05f; rate = 1 / Mathf.Max(0.1f, gun.RecoilRecoverTime); climb.Kick(up * a, side * Sway * b, Mathf.Min(gun.RecoilTime, gap * 0.6f));
        }
        static readonly FieldInfo bullet = typeof(ItemAgent_Gun).GetField("projInst", Any), way = typeof(Projectile).GetField("direction", Any), run = typeof(Projectile).GetField("velocity", Any);
        /// <summary>子弹从枪口平着飞，枪口比眼睛低，落点总在准星下面十几厘米。刚出膛、还没飞的时候，把它对到准星指着的那一点；随机圈偏了多少照留。霰弹一发好几颗，不管。</summary>
        void Meet(ItemAgent_Gun gun)
        {
            if (bullet == null || way == null || run == null || gun.ShotCount > 1) return; var b = bullet.GetValue(gun) as Projectile; var cam = Camera.main; if (b == null || cam == null || b.context.traceTarget != null || CoverSight.Handled(b)) return;
            var eye = cam.transform.position; var d = b.context.direction; var l = Duckov.Utilities.GameplayDataSettings.Layers; float far = Mathf.Max(5, gun.BulletDistance), near = far;
            foreach (var h in Physics.RaycastAll(eye, cam.transform.forward, far, l.damageReceiverLayerMask | l.wallLayerMask | l.groundLayerMask, QueryTriggerInteraction.Ignore)) if (h.distance < near && !h.collider.transform.IsChildOf(CharacterMainControl.Main.transform) && !Own(h.collider)) near = h.distance;
            var to = eye + d * Mathf.Max(3, near) - b.transform.position; if (Vector3.Angle(to, d) > 8) return; // 贴着东西开枪就照它原来的
            to.Normalize(); b.context.direction = to; way.SetValue(b, to); run.SetValue(b, ((Vector3)run.GetValue(b)).magnitude * to); b.transform.rotation = Quaternion.LookRotation(to, Vector3.up);
        }
        static bool Own(Collider c) { var r = c.GetComponent<DamageReceiver>(); return r != null && r.health != null && r.health == CharacterMainControl.Main.Health; }
        static void Add(FieldInfo f, object me, float d) => f.SetValue(me, (float)f.GetValue(me) + d);
        /// <summary>它把原版的后坐数值压成角度的那条曲线，照它的数算，配件减多少还是减多少。原版的枪都在 10 以内，后面几段只有个别模组枪用得到，取近似的封顶。</summary>
        static float Map(float x) => x <= 0 ? 0 : x <= 20 ? x * 0.2f : Mathf.Min(9, 4 + Mathf.Sqrt((x - 20) / 10) * 2);

        void LateUpdate()
        {
            var me = Me(); if (me == null || !First() || !Ready()) { known = false; climb.Clear(); return; } var main = CharacterMainControl.Main; if (main == null || main.GetGun() != held) climb.Clear();
            float p = (float)pitch.GetValue(me), y = (float)yaw.GetValue(me); bool calm = Time.time - at > ((bool)firing.GetValue(me) ? Mathf.Max(wait, 0.6f) : wait); // 帧率低时两发隔得比射速长，按着扳机就不回正
            if (known) { float up = p0 - p, right = Mathf.DeltaAngle(y0, y); if (Mathf.Abs(up) > 25 || Mathf.Abs(right) > 60) climb.Clear(); else climb.Mouse(up, right, calm); }
            var (u, r) = climb.Step(Time.deltaTime, calm, rate); if (u != 0 || r != 0) { p = Mathf.Clamp(p - u, -89, 89); y += r; pitch.SetValue(me, p); yaw.SetValue(me, y); } p0 = p; y0 = y; known = true;
        }
    }

    /// <summary>游戏设置页里的「开镜后坐强度」。照着「奔跑方式」那一行复制。</summary>
    internal class RecoilOption : OptionsProviderBase
    {
        static string L(string zh, string en) => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional ? zh : en;
        public override string Key => Recoil.StrengthKey;
        public override string[] GetOptions() => new[] { L("很轻", "Very light"), L("轻", "Light"), L("标准", "Standard"), L("重", "Heavy"), L("很重", "Very heavy") };
        public override string GetCurrentOption() => GetOptions()[Recoil.Level];
        public override void Set(int index) => OptionsManager.Save(Key, index);

        const string Row = "FP_Recoil"; static float next; static OptionsPanel panel;
        /// <summary>设置页在暂停菜单和主菜单里各有一份，换场景会重建。只在这两种时候找。</summary>
        public static void Ensure()
        {
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.5f; if (panel != null || CharacterMainControl.Main != null && !GameManager.Paused) return; panel = FindObjectOfType<OptionsPanel>(true); if (panel == null) return;
            var page = panel.transform.Find("ScrollView/Viewport/Content/Common"); var src = page != null ? page.Find("UI_RunInputMode") : null; if (src == null || page.Find(Row) != null) return; Name(default); LocalizationManager.OnSetLanguage -= Name; LocalizationManager.OnSetLanguage += Name;
            var field = typeof(OptionsUIEntry_Dropdown).GetField("provider", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException("OptionsUIEntry_Dropdown.provider");
            var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(page, false); var row = Instantiate(src.gameObject, box.transform); row.name = Row; // 先放进没激活的节点，换好选项它才开始运行
            foreach (var p in row.GetComponents<OptionsProviderBase>()) DestroyImmediate(p); field.SetValue(row.GetComponent<OptionsUIEntry_Dropdown>(), row.AddComponent<RecoilOption>()); row.transform.SetParent(page, false); row.transform.SetSiblingIndex(src.GetSiblingIndex() + 1); Destroy(box);
        }
        static void Name(SystemLanguage _) => LocalizationManager.SetOverrideText("Options_" + Recoil.StrengthKey, L("第一人称：开镜后坐强度", "First person: aimed recoil"));
        public static void Undo() { LocalizationManager.OnSetLanguage -= Name; if (panel != null) { var r = panel.transform.Find("ScrollView/Viewport/Content/Common/" + Row); if (r != null) Destroy(r.gameObject); } panel = null; }
    }
}
