using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.UI;
using Duckov.Utilities;
using FX;
using ItemStatsSystem;
using Motion;
using Saves;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Gunsmith
{
    /// <summary>伤害规则：装了「甲弹对抗」就调用它自己的算式，没装按原版。</summary>
    internal static class Rival
    {
        private static bool looked; private static Type math, run; private static System.Reflection.MethodInfo calc; private static object config, settings; private static System.Collections.Generic.IReadOnlyDictionary<int, float> ammo; private static System.Collections.Generic.IReadOnlyDictionary<int, int> armor; private static float k, n, m;
        public static ArmorRule Rule { get { try { return Look() ? Do : (ArmorRule)null; } catch (Exception e) { Debug.LogWarning("[Gunsmith] 甲弹对抗的规则读不到，按原版算: " + e.Message); config = null; return null; } } }
        private static bool Look()
        {
            if (!looked) { looked = true; var a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "DuckovArmorCombat"); if (a != null) { math = a.GetTypes().FirstOrDefault(t => t.Name == "CombatMath"); run = a.GetTypes().FirstOrDefault(t => t.Name == "Runtime"); calc = math?.GetMethod("Calculate"); } }
            if (run == null || calc == null) return false; config = run.GetField("Config")?.GetValue(null); if (config == null) return false; var t0 = config.GetType(); settings = t0.GetProperty("Settings").GetValue(config); var s = settings.GetType(); if (!(bool)s.GetField("enabled").GetValue(settings)) return false;
            ammo = t0.GetProperty("Ammo").GetValue(config) as IReadOnlyDictionary<int, float>; armor = t0.GetProperty("Armor").GetValue(config) as IReadOnlyDictionary<int, int>; k = (float)s.GetField("durabilityBaseK").GetValue(settings); n = (float)s.GetField("durabilityMidN").GetValue(settings); m = (float)s.GetField("durabilityLowM").GetValue(settings); return ammo != null && armor != null;
        }
        private static bool Do(Round r, Vest v, float left, out float scale, out float after)
        {
            scale = 1; after = left; if (!ammo.TryGetValue(r.Type, out var wear) || !armor.TryGetValue(v.Type, out var level) || v.Max <= 0) return false;
            var x = calc.Invoke(null, new object[] { r.Pierce, level, v.Armor, left, v.Max, wear, k, n, m }); var t = x.GetType(); scale = (float)Read(t, x, "DamageScale"); after = (float)Read(t, x, "RemainingDurability"); return true;
        }
        private static object Read(Type t, object o, string name) => t.GetField(name)?.GetValue(o) ?? t.GetProperty(name).GetValue(o);
    }

    /// <summary>
    /// 真靶场：在地图外搭一小块场地，人过去，手里拿的是枪的副本，打完回来接着改。
    /// 真枪、背包、子弹都不碰：原版在基地里开枪本来就不扣子弹不掉耐久，会用到背包的按键在这里全部关掉。
    /// </summary>
    internal sealed partial class Field : MonoBehaviour
    {
        private static readonly Vector3 Far = new Vector3(0, -3000, 0); public static Field Now;
        private static readonly HashSet<string> Keep = new HashSet<string> { "MoveAxis", "Point", "Click", "RightClick", "MiddleClick", "TrackedDevicePosition", "TrackedDeviceOrientation", "Run", "ADS", "Dash", "StopAction", "Aim", "Trigger", "MousePos", "MouseDelta", "ToggleView", "UI_Confirm", "UI_Cancel", "UI_Navigate", "Quack" };
        private CharacterMainControl duck; private Item real, copy, held; private List<Inventory> bags; private ItemCustomizeView view; private Vector3 from; private Quaternion turn; private readonly List<InputAction> muted = new List<InputAction>(); private readonly List<Dummy> dummies = new List<Dummy>(); private readonly List<Item> kinds = new List<Item>(); private int kind, want; private bool on, leaving; private Material paint; private ItemAgent_Gun gun;

        /// <summary>现在能不能去：在基地、只有一个人玩、这把枪能打。</summary>
        public static bool Can(Item g) => LevelManager.Instance != null && LevelManager.Instance.IsBaseLevel && Now == null && g != null && !Together && CharacterMainControl.Main != null && Bullets(g).Count > 0;
        /// <summary>收藏室模组的大门；没装就是空。</summary>
        internal static System.Reflection.MethodInfo Museum => LevelManager.Instance == null || !LevelManager.Instance.IsBaseLevel || GameObject.Find("Trophy_Interact") == null ? null : AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "Trophy")?.GetType("Trophy.Room")?.GetMethod("Go");
        internal static bool Together { get { foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) foreach (var n in new[] { "LocalCoop.Coop", "NetCoop.Net" }) { var t = a.GetType(n); if (t == null) continue; var all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic; var v = t.GetField("Active", all)?.GetValue(null) ?? t.GetProperty("Active", all)?.GetValue(null); if (v is bool b && b) return true; } return false; } }
        /// <summary>同口径、做完了的子弹，按穿甲从低到高。</summary>
        public static List<Item> Bullets(Item g)
        {
            int cal = "Caliber".GetHashCode(); string want = g.Constants.GetString(cal); if (string.IsNullOrEmpty(want)) return new List<Item>(); var tag = GameplayDataSettings.Tags.Bullet;
            return ItemAssetsCollection.Instance.entries.Select(e => e.prefab).Where(i => i != null && i.Icon != null && i.Icon.name != "cross" && !i.DisplayName.StartsWith("*") && i.Tags.Contains(tag) && i.Constants.GetString(cal) == want).OrderBy(i => i.Constants.GetFloat("ArmorPiercingGain".GetHashCode())).ThenBy(i => i.Value).ToList();
        }

        public static async UniTaskVoid Go(Item real, List<Inventory> bags, ItemCustomizeView view, int ammo = 0)
        {
            if (!Can(real)) return; var f = Now = new GameObject("Gunsmith_Field").AddComponent<Field>(); f.enabled = false; Item c = null;
            try { c = await Ghost.Copy(real); if (f == null || c == null || view == null || !view.open || view.Target != real) { if (c != null) c.DestroyTree(); if (f != null) Destroy(f.gameObject); return; } f.copy = c; f.real = real; f.bags = bags.Where(b => b != null).ToList(); f.view = view; f.want = ammo; await f.Enter(); }
            catch (Exception e) { Debug.LogError("[Gunsmith] 靶场进不去: " + e); if (f != null) { f.Restore(); Destroy(f.gameObject); } else if (c != null && !c.IsBeingDestroyed) c.DestroyTree(); }
        }

        // ---- 进和出 ----
        private async UniTask Enter()
        {
            duck = CharacterMainControl.Main; from = duck.transform.position; held = duck.CurrentHoldItemAgent != null ? duck.CurrentHoldItemAgent.Item : null; Build(); await UniTask.Yield(); if (this == null) return; if (!view.open || view.Target != real) { Destroy(gameObject); return; } /* 场地先在远处搭好再拉黑，黑的时间就短 */ Curtain(); await Dark(1); if (this == null) return; view.Close(); Clear1();
            kinds.AddRange(Bullets(copy)); int now = want != 0 ? want : copy.GetComponent<ItemSetting_Gun>().GetCurrentLoadedBullet()?.TypeID ?? 0; kind = kinds.FindIndex(i => i.TypeID == now); if (kind < 0) kind = kinds.FindIndex(i => bags.Any(b => b.Any(x => x != null && x.TypeID == i.TypeID))); if (kind < 0) kind = Mathf.Min(1, kinds.Count - 1);
            foreach (var a in GameManager.MainPlayerInput.actions) if (a.enabled && !Keep.Contains(a.name)) { a.Disable(); muted.Add(a); } GameCamera.OnCameraPosUpdate += Ahead; UIInputManager.OnCancelEarly += Back; SceneLoader.onStartedLoadingScene += Loading;
            duck.SetPosition(At(0, Stand1)); Hold(); Load(); Hud(); Snap(); on = true; enabled = true; await UniTask.Delay(50, true); if (this != null) await Dark(0);
        }
        /// <summary>靶子都在前面，镜头往前推一段。原版每帧重算位置，这里加上去不会越推越远。</summary>
        private void Ahead(GameCamera c, CharacterMainControl who) { if (restored || who != duck || duck == null || Mathf.Abs(duck.transform.position.y - Far.y) > 50) return; c.transform.position += turn * Vector3.forward * 4; }
        private void Snap() { var c = GameCamera.Instance; if (c != null) c.ForceSyncPos(); }
        private void Hold() { duck.agentHolder.ChangeHoldItem(copy); gun = duck.agentHolder.CurrentHoldGun; if (gun != null) gun.OnShootEvent += Shot; }
        private static readonly System.Reflection.FieldInfo Cache = typeof(ItemSetting_Gun).GetField("_bulletCountCache", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        /// <summary>装上当前选的弹种。一定先清空再改弹种：改弹种时原版会把枪里剩的退进玩家背包。</summary>
        private void Load()
        {
            var set = copy.GetComponent<ItemSetting_Gun>(); foreach (var i in copy.Inventory.Where(i => i != null).ToList()) { i.Detach(); i.DestroyTree(); } int id = kinds[kind].TypeID; set.SetTargetBulletType(id);
            var b = Ghost.Fresh(id); if (b.Stackable) b.StackCount = Mathf.Clamp(set.Capacity, 1, b.MaxStackCount); copy.Inventory.AddItem(b); Cache?.SetValue(set, -1);
        }
        private void Loading(SceneLoadingContext _) { Restore(); Destroy(gameObject); }
        private void Back(UIInputEventData e) { if (!on || e.Used) return; e.Use(); Leave().Forget(); }
        private async UniTaskVoid Leave()
        {
            if (leaving) return; leaving = true; await Dark(1); if (this == null) return; Restore(); Snap(); if (real != null && !real.IsBeingDestroyed && view != null && View.ActiveView == null) { view.Setup(real, bags.Where(b => b != null).ToList()); view.Open(); }
            for (float t = 0; t < 4 && !(view != null && view.open && Bench.Shown == real); t += Time.unscaledDeltaTime) { await UniTask.Yield(); if (this == null) return; } await UniTask.Delay(30, true); if (this == null) return; await Dark(0); if (this != null) Destroy(gameObject);
        }
        private bool restored;
        private void Restore()
        {
            if (restored) return; restored = true; on = false; GameCamera.OnCameraPosUpdate -= Ahead; UIInputManager.OnCancelEarly -= Back; SceneLoader.onStartedLoadingScene -= Loading; foreach (var a in muted) a.Enable(); muted.Clear(); if (gun != null) gun.OnShootEvent -= Shot;
            if (duck != null && from != default) { try { duck.agentHolder.ChangeHoldItem(held != null && !held.IsBeingDestroyed && held.GetRoot() == duck.CharacterItem ? held : null); } finally { duck.SetPosition(from); } }
            if (copy != null && !copy.IsBeingDestroyed) { copy.AgentUtilities.ReleaseActiveAgent(); copy.DestroyTree(); } copy = null; if (hud != null) Destroy(hud.gameObject); foreach (var d in dummies) d.Drop(); dummies.Clear(); if (land != null) Destroy(land.gameObject); if (paint != null) Destroy(paint); foreach (var m in pots.Values) Destroy(m); pots.Clear(); if (air != null) Destroy(air);
        }
        /// <summary>原版按远近加一层雾，地图外会整片发蓝。在这里放一个优先的后期体积，把雾推到看不见的地方。</summary>
        private UnityEngine.Rendering.VolumeProfile air; private void Clear1()
        {
            var old = FindObjectOfType<UnityEngine.Rendering.Volume>(); var g = new GameObject("air"); g.transform.SetParent(land, false); if (old != null) g.layer = old.gameObject.layer; var v = g.AddComponent<UnityEngine.Rendering.Volume>(); v.isGlobal = true; v.priority = 9999; air = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>(); var fog = air.Add<SodaCraft.SunFogTD>(); fog.enable.Override(true); fog.clipPlanes.Override(new Vector2(900, 1000)); v.sharedProfile = air;
        }
        private void OnDestroy() { Restore(); if (curtain != null) Destroy(curtain.transform.root.gameObject); if (Now == this) Now = null; }

        private Image curtain;
        private void Curtain() { var c = Sheet("curtain", 32000); curtain = Ui.Img("black", c, Color.black); curtain.rectTransform.Fill(); curtain.color = Color.clear; }
        private async UniTask Dark(float to) { while (curtain != null && Mathf.Abs(curtain.color.a - to) > 0.001f) { curtain.color = new Color(0, 0, 0, Mathf.MoveTowards(curtain.color.a, to, Mathf.Min(Time.unscaledDeltaTime, 0.05f) * 7)); await UniTask.Yield(); } }
        private static Transform Sheet(string name, int order) { var g = new GameObject("Gunsmith_" + name, typeof(Canvas), typeof(CanvasScaler)); var c = g.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order; var s = g.GetComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = 1; return g.transform; }

        // ---- 场地 ----
        private Transform land; private Vector3 At(float x, float z, float y = 0) => Far + turn * new Vector3(x, y, z);
        private void Build()
        {
            var f = GameCamera.Instance.renderCamera.transform.forward; f.y = 0; turn = Quaternion.LookRotation(f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward); land = new GameObject("land").transform; land.SetParent(transform, false); land.SetPositionAndRotation(Far, turn);
            var src = FindObjectsOfType<MeshRenderer>().Where(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "SodaCraft/SodaLit").Select(r => r.sharedMaterial).FirstOrDefault(); paint = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            foreach (var t in new[] { "_MainTex", "_NormalMap", "_MetallicSmoothness", "_EmissionMap", "_CoverageAlbedo", "_CoverageNormal", "_CoverageMask" }) if (paint.HasProperty(t)) paint.SetTexture(t, null); paint.shaderKeywords = new string[0]; foreach (var t in new[] { "_Coverageon", "_CoverageLevel", "_TempratureLerp", "_OverlayMethod", "_ORGNormalIntensity", "_ORGSmoothIntensity", "_ORGMetallicIntensity" }) if (paint.HasProperty(t)) paint.SetFloat(t, 0); if (paint.HasProperty("_MaskTint")) paint.SetColor("_MaskTint", Color.white); if (paint.HasProperty("_CoverageColor")) paint.SetColor("_CoverageColor", new Color(1, 1, 1, 0)); if (paint.HasProperty("_EmissionColor")) paint.SetColor("_EmissionColor", Color.black); if (paint.HasProperty("_Smoothness")) paint.SetFloat("_Smoothness", 0.12f); if (paint.HasProperty("_Metallic")) paint.SetFloat("_Metallic", 0);
            var wall = new Color(0.52f, 0.58f, 0.56f); var trim = new Color(0.30f, 0.34f, 0.34f); var wood = new Color(0.95f, 0.66f, 0.38f); var steel = new Color(0.42f, 0.45f, 0.47f); var paper = new Color(1.1f, 1.05f, 0.92f);
            Box("ground", 0, 5, 70, 60, -0.5f, 1, new Color(0.62f, 0.62f, 0.58f), "Ground"); foreach (float x in new[] { -17.6f, 0, 17.6f }) Box("lane", x, 8, 16.2f, 21, -0.47f, 1, x == 0 ? new Color(1.05f, 1.0f, 0.9f) : new Color(0.78f, 0.77f, 0.71f), null);
            // 屋子：后墙、两边墙，靠镜头这边只砌矮墙，不挡视线
            Box("back", 0, 19.2f, 56, 0.8f, 1.5f, 3f, wall, "Wall"); Box("foot", 0, 18.75f, 56, 0.12f, 0.2f, 0.4f, trim, null); foreach (int q in new[] { -1, 1 }) { Box("side", q * 27, 5, 0.8f, 30, 1.2f, 2.4f, wall, "Wall"); Box("near", q * 14.5f, -9, 25, 0.8f, 0.45f, 0.9f, wall, "Wall"); } Box("gate", 0, -9, 4.2f, 0.5f, 0.35f, 0.7f, trim, "Wall"); for (int k = 0; k < 7; k++) Box("rib", -24 + k * 8, 18.7f, 0.5f, 0.3f, 1.5f, 3f, trim, null);
            // 靶道之间码沙袋，挡住人；挡弹的沙袋在后墙前
            foreach (int q in new[] { -1, 1 }) { Bags(q * 8.8f, -1.5f, 17.5f, true, 2); Solid1(q * 8.8f, 8, 0.9f, 20, 1.2f); } Bags(-24, 24, 17.9f, false, 3); Solid1(0, 17.9f, 50, 1, 1.4f); Box("line", 0, Stand1 + 1.2f, 16, 0.14f, 0.035f, 0.02f, new Color(1.6f, 0.85f, 0.2f), null);
            foreach (int m in new[] { 5, 10, 15 }) { Box("mark", 0, Stand1 + m, 16, 0.05f, 0.034f, 0.02f, new Color(0.55f, 0.55f, 0.52f), null); foreach (int q in new[] { -1, 1 }) Write(m + "m", q * 7.2f, Stand1 + m - 0.6f, 8, new Color(0.85f, 0.92f, 0.94f)); }
            foreach (float x in new[] { -21.5f, -17.6f, -13.7f, 13.7f, 17.6f, 21.5f }) { Box("post", x, 12.5f, 0.12f, 0.12f, 0.8f, 1.6f, wood, null); Box("sheet", x, 12.4f, 1.3f, 0.06f, 1.5f, 1.7f, paper, null); for (int k = 0; k < 3; k++) Disc(x, 12.36f - k * 0.012f, 1.5f, 0.95f - k * 0.32f, k == 1 ? paper : new Color(0.16f, 0.17f, 0.19f)); }
            // 人身后：放弹药的长桌、木箱、铁桶
            Table(-4.6f, -5.2f, 4.4f, wood, steel); Table(5.2f, -5.2f, 3.4f, wood, steel); for (int k = 0; k < 4; k++) Box("ammo", -6 + k * 0.85f, -5.2f, 0.6f, 0.36f, 1.1f, 0.34f, k % 2 == 0 ? new Color(0.45f, 0.55f, 0.34f) : new Color(0.62f, 0.52f, 0.3f), null); foreach (var (x, z, y) in new[] { (-14f, -5.5f, 0f), (-12.6f, -5.3f, 0f), (-13.4f, -5.4f, 1.15f), (13.2f, -5.6f, 0f), (20f, -4.6f, 0f), (-21.5f, -3.8f, 0f) }) Crate(x, z, y, wood); foreach (var (x, z) in new[] { (15.2f, -5.4f), (16.3f, -5f), (-19.5f, -5.2f) }) Barrel(x, z, new Color(0.72f, 0.28f, 0.2f), steel);
            var lamp = FindObjectsOfType<SodaPointLight>().FirstOrDefault(); void Lamp(float x, float z, float size, Color c, float y = 1.8f) { if (lamp == null) return; var l = Instantiate(lamp, land); l.name = "lamp"; l.transform.localPosition = new Vector3(x, y, z); l.transform.localScale = Vector3.one * size; l.enviromentTint = false; l.LightColor = c; l.gameObject.SetActive(true); }
            var warm = new Color(1, 0.86f, 0.66f) * 0.6f; for (int i = 0; i < 5; i++) Lamp(-6 + i * 3, 6.8f, 6, warm); for (int i = 0; i < 3; i++) Lamp(-4.5f + i * 4.5f, 12.2f, 7, warm); Lamp(0, Stand1, 9, new Color(0.62f, 0.86f, 1) * 0.35f); Lamp(-17.6f, 9, 16, warm * 0.55f, 3); Lamp(17.6f, 9, 16, warm * 0.55f, 3); Lamp(-13, -4.6f, 13, warm * 0.9f, 3); Lamp(0, -5, 13, warm * 0.8f, 3); Lamp(14, -4.6f, 13, warm * 0.9f, 3);
            foreach (var (x, z) in new[] { (-10.4f, 15.6f), (10.4f, 15.6f), (-10.4f, 1.5f), (10.4f, 1.5f) }) { Stick(x, z, steel); Lamp(x, z, 5, warm * 1.2f, 2.6f); }
            var worn = new[] { 0, 33, 2, 34, 885 }; for (int i = 0; i < worn.Length; i++) dummies.Add(new Dummy(this, new Vector3(-6 + i * 3f, 0, 7.2f), worn[i])); worn = new[] { 0, 2, 35 }; for (int i = 0; i < worn.Length; i++) dummies.Add(new Dummy(this, new Vector3(-4.5f + i * 4.5f, 0, 12.6f), worn[i]));
        }
        private GameObject Box(string name, float x, float z, float w, float l, float y, float h, Color c, string layer)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; g.transform.SetParent(land, false); g.transform.localPosition = new Vector3(x, y, z); g.transform.localScale = new Vector3(w, h, l); Tint(g.GetComponent<Renderer>(), c); if (layer == null) DestroyImmediate(g.GetComponent<Collider>()); else g.layer = LayerMask.NameToLayer(layer); return g;
        }
        private readonly Dictionary<Color, Material> pots = new Dictionary<Color, Material>(); private void Tint(Renderer r, Color c) { if (!pots.TryGetValue(c, out var m)) { m = pots[c] = new Material(paint); if (m.HasProperty("_Tint")) { m.SetColor("_Tint", c); m.SetColor("_MaskTint", c); /* 没贴图时画面用的是后一个 */ } else m.SetColor("_BaseColor", c); } r.sharedMaterial = m; }
        private GameObject Shape(PrimitiveType kind, Vector3 at, Vector3 size, Vector3 turned, Color c) { var g = GameObject.CreatePrimitive(kind); DestroyImmediate(g.GetComponent<Collider>()); g.transform.SetParent(land, false); g.transform.localPosition = at; g.transform.localEulerAngles = turned; g.transform.localScale = size; Tint(g.GetComponent<Renderer>(), c); return g; }
        /// <summary>看不见的墙，挡人也挡子弹。</summary>
        private void Solid1(float x, float z, float w, float l, float h) { var g = new GameObject("solid") { layer = LayerMask.NameToLayer("Wall") }; g.transform.SetParent(land, false); g.transform.localPosition = new Vector3(x, h / 2, z); g.AddComponent<BoxCollider>().size = new Vector3(w, h, l); }
        /// <summary>一排沙袋，上下错开码。along 为真顺着靶道，from 到 to 是起止；为假横着，第三个数是离人多远。</summary>
        private void Bags(float a, float b, float c, bool along, int high)
        {
            float from = along ? b : a, to = along ? c : b; int n = 0; for (int k = 0; k < high; k++) for (float t = from + (k % 2) * 0.62f; t < to; t += 1.24f) { n++; float w = 1 + (n * 37 % 11 - 5) * 0.012f; var at = along ? new Vector3(a + (n * 53 % 7 - 3) * 0.02f, 0.2f + k * 0.34f, t + 0.6f) : new Vector3(t + 0.6f, 0.2f + k * 0.34f, c + (n * 53 % 7 - 3) * 0.02f); var tone = new Color(0.92f, 0.76f, 0.5f) * (0.86f + n * 29 % 5 * 0.05f); tone.a = 1; Shape(PrimitiveType.Capsule, at, new Vector3(0.62f * w, 0.66f, 0.42f), along ? new Vector3(90, 0, n * 17 % 9 - 4) : new Vector3(0, n * 17 % 9 - 4, 90), tone); }
        }
        private void Disc(float x, float z, float y, float d, Color c) => Shape(PrimitiveType.Cylinder, new Vector3(x, y, z), new Vector3(d, 0.006f, d), new Vector3(90, 0, 0), c);
        private void Table(float x, float z, float w, Color top, Color leg) { Box("table", x, z, w, 1.1f, 0.86f, 0.1f, top, null); foreach (int q in new[] { -1, 1 }) foreach (int e in new[] { -1, 1 }) Box("leg", x + q * (w / 2 - 0.12f), z + e * 0.42f, 0.1f, 0.1f, 0.41f, 0.82f, leg, null); Solid1(x, z, w, 1.1f, 1); }
        private void Crate(float x, float z, float y, Color c) { var edge = c * 0.72f; edge.a = 1; Box("crate", x, z, 1.08f, 1.08f, y + 0.55f, 1.06f, c, y == 0 ? "Wall" : null); foreach (int q in new[] { -1, 1 }) { foreach (int e in new[] { -1, 1 }) Box("edge", x + q * 0.52f, z + e * 0.52f, 0.14f, 0.14f, y + 0.56f, 1.12f, edge, null); Box("edge", x, z + q * 0.52f, 1.12f, 0.14f, y + 1.06f, 0.14f, edge, null); Box("edge", x + q * 0.52f, z, 0.14f, 1.12f, y + 1.06f, 0.14f, edge, null); } }
        private void Barrel(float x, float z, Color c, Color rim) { Shape(PrimitiveType.Cylinder, new Vector3(x, 0.6f, z), new Vector3(0.85f, 0.6f, 0.85f), Vector3.zero, c); foreach (float y in new[] { 0.42f, 0.8f, 1.19f }) Shape(PrimitiveType.Cylinder, new Vector3(x, y, z), new Vector3(0.9f, 0.025f, 0.9f), Vector3.zero, rim); Solid1(x, z, 0.85f, 0.85f, 1.2f); }
        /// <summary>三脚灯架。</summary>
        private void Stick(float x, float z, Color c) { Shape(PrimitiveType.Cylinder, new Vector3(x, 1.4f, z), new Vector3(0.08f, 1.2f, 0.08f), Vector3.zero, c); for (int k = 0; k < 3; k++) { var g = Shape(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.06f, 0.42f, 0.06f), new Vector3(38, k * 120, 0), c); g.transform.localPosition = new Vector3(x, 0.33f, z) + Quaternion.Euler(0, k * 120, 0) * Vector3.back * -0.26f; } Box("head", x, z, 0.7f, 0.22f, 2.7f, 0.42f, c, null); Shape(PrimitiveType.Cube, new Vector3(x, 2.7f, z - 0.12f), new Vector3(0.6f, 0.32f, 0.03f), Vector3.zero, new Color(3.2f, 2.8f, 2f)); }
        private void Write(string s, float x, float z, float size, Color c) { var t = new GameObject("text").AddComponent<TextMeshPro>(); t.transform.SetParent(land, false); t.transform.localPosition = new Vector3(x, 0.06f, z); t.transform.localRotation = Quaternion.Euler(90, 0, 0); t.font = Ui.Font; t.text = s; t.fontSize = size; t.color = c; t.alignment = TextAlignmentOptions.Center; t.rectTransform.sizeDelta = new Vector2(6, 2); }

        // ---- 假人 ----
        public const float Hp = 100; private const float Stand1 = 1.5f;
        internal sealed class Dummy
        {
            private readonly Field field; private readonly Transform root, pivot; private readonly List<GameObject> holes = new List<GameObject>(); public readonly Vest Vest; public readonly Transform Top; public float Left = Hp, Armor, Back = -1; private Spring tip = new Spring(0, 3.2f, 0.22f), lean = new Spring(0, 3.6f, 0.2f), size = new Spring(1, 3.4f, 0.5f); public int Shots, Hits; public float First = -1; private int frame = -1; public bool Down => Back > 0; /// <summary>这一次露面是什么时候，打中第一枪或躲回去就清掉。</summary>
            public float Seen = -1; public Vector3 At { get => root.localPosition; set => root.localPosition = value; } public Act Act; private readonly Vector3 home; private Animator[] moves = new Animator[0]; private readonly GameObject foot;
            public Dummy(Field f, Vector3 at, int vest)
            {
                field = f; home = at; root = new GameObject("dummy").transform; root.SetParent(f.land, false); root.localPosition = at; root.localRotation = Quaternion.Euler(0, 180, 0); pivot = new GameObject("pivot").transform; pivot.SetParent(root, false); var stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder); DestroyImmediate(stand.GetComponent<Collider>()); stand.transform.SetParent(root, false); stand.transform.localScale = new Vector3(1.15f, 0.05f, 1.15f); stand.transform.localPosition = new Vector3(0, 0.05f, 0); f.Tint(stand.GetComponent<Renderer>(), new Color(1.3f, 0.75f, 0.25f)); foot = stand;
                var v = vest != 0 ? ItemAssetsCollection.GetPrefab(vest) : null; if (v != null) { Vest = new Vest { Type = vest, Level = v.Quality, Armor = v.Modifiers.Where(m => m.Key == "BodyArmor").Sum(m => m.Value), Max = v.MaxDurability }; Armor = Vest.Max; }
                float head = 0.95f; try { head = Duck(v); } catch (Exception e) { Debug.LogWarning("[Gunsmith] 假人的样子没出来: " + e.Message); }
                var hit = new GameObject("hit"); hit.SetActive(false); hit.layer = LayerMask.NameToLayer("DamageReceiver"); hit.transform.SetParent(pivot, false); var c = hit.AddComponent<CapsuleCollider>(); c.center = Vector3.up; c.height = 1.96f; c.radius = 0.5f; var r = hit.AddComponent<DamageReceiver>(); r.useSimpleHealth = true; r.OnHurtEvent ??= new UnityEngine.Events.UnityEvent<DamageInfo>(); r.OnDeadEvent ??= new UnityEngine.Events.UnityEvent<DamageInfo>(); r.OnHurtEvent.AddListener(Hurt); hit.SetActive(true);
                var h = new GameObject("head") { layer = LayerMask.NameToLayer("HeadCollider") }; h.transform.SetParent(pivot, false); h.transform.localPosition = Vector3.up * head; h.AddComponent<SphereCollider>().radius = 0.41f; Top = new GameObject("top").transform; Top.SetParent(root, false); Top.localPosition = Vector3.up * 2.1f;
            }
            /// <summary>直接用游戏的鸭子模型，穿上真护甲；脚本全部拿掉，只留样子。</summary>
            private float Duck(Item vest)
            {
                var src = typeof(LevelManager).GetField("characterModel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(LevelManager.Instance) as CharacterModel; if (src == null) return 0.95f; var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(pivot, false); var m = Instantiate(src, box.transform); var go = m.gameObject;
                if (m.CustomFace != null) { var who = Resources.FindObjectsOfTypeAll<CharacterRandomPreset>().Where(p => p.FacePreset != null).OrderBy(p => p.name.StartsWith("EnemyPreset_Scav") ? 0 : 1).ThenBy(p => p.name, StringComparer.Ordinal).FirstOrDefault(); m.CustomFace.LoadFromData((who != null ? who.FacePreset : GameplayDataSettings.CustomFaceData.DefaultPreset).settings); if (m.CustomFace.hairSocket != null) m.CustomFace.hairSocket.gameObject.SetActive(true); if (m.CustomFace.mouthPart.socket != null) m.CustomFace.mouthPart.socket.gameObject.SetActive(true); } float head = m.HelmatSocket != null ? go.transform.InverseTransformPoint(m.HelmatSocket.position).y : 0.95f; var agent = vest != null ? vest.AgentUtilities.GetPrefab("EquipmentModel") : null; var look = agent != null ? agent.gameObject : vest != null && vest.ItemGraphic != null ? vest.ItemGraphic.gameObject : null; if (look != null && m.ArmorSocket != null) { var a = Instantiate(look, m.ArmorSocket); a.transform.localPosition = Vector3.zero; a.transform.localRotation = Quaternion.identity; }
                for (int pass = 0; pass < 5; pass++) foreach (var c in go.GetComponentsInChildren<Component>(true).Reverse()) if (c != null && !(c is Transform) && !(c is MeshFilter) && !(c is Animator) && !(c is MeshRenderer) && !(c is SkinnedMeshRenderer)) DestroyImmediate(c); foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
                go.transform.SetParent(pivot, false); go.transform.localPosition = Vector3.up * 0.1f; go.transform.localRotation = Quaternion.identity; Destroy(box); moves = go.GetComponentsInChildren<Animator>(true); foreach (var a in moves) { a.applyRootMotion = false; a.speed = 0.35f; } return Mathf.Clamp(head, 0.6f, 1.6f) + 0.1f;
            }
            private void Hurt(DamageInfo d)
            {
                if (Down || field.gun == null || Now != field) return; bool head = d.critRate > 0.99f || UnityEngine.Random.value < d.critRate; float power = d.elementFactors != null && d.elementFactors.Count > 0 ? d.elementFactors.Sum(e => e.factor) : 1; var r = new Round { Type = field.kinds[field.kind].TypeID, Damage = d.damageValue * power, Pierce = d.armorPiercing, Crit = d.critDamageFactor };
                var on = head ? default : Vest; float was = Armor, n = Impact.Hit(r, on, ref Armor, head, Rival.Rule); Left -= n; if (First < 0) First = Time.time; if (Seen > 0) { field.React(Seen); Seen = -1; } if (field.fired != frame) { frame = field.fired; Shots++; } Hits++; var look = GameplayDataSettings.UIStyle.GetElementDamagePopTextLook(ElementTypes.physics); PopText.Pop(n.ToString("0.#"), d.damagePoint + Vector3.up * 1.6f, look.color, head ? look.critSize : look.normalSize, head ? GameplayDataSettings.UIStyle.CritPopSprite : null);
                var way = d.damagePoint - field.duck.transform.position; way.y = 0; tip.V += 60 + n * 5; lean.V += Mathf.Clamp(pivot.InverseTransformPoint(d.damagePoint).x, -0.5f, 0.5f) * 160; Hole(d); field.Hit(this, n, head, way.magnitude, was > 0 && Armor <= 0 && on.Type != 0);
                if (Left > 0) { AudioManager.PostHitMarker(head); return; } AudioManager.PostKillMarker(head); tip.To = 86; Back = field.drill > 0 ? float.MaxValue : Time.time + 1.7f; field.Fell(this, Time.time - First);
            }
            private void Hole(DamageInfo d) { if (holes.Count > 40) { Destroy(holes[0]); holes.RemoveAt(0); } var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); DestroyImmediate(g.GetComponent<Collider>()); g.transform.SetParent(pivot, false); g.transform.position = d.damagePoint + (pivot.position + Vector3.up * pivot.InverseTransformPoint(d.damagePoint).y - d.damagePoint) * 0.35f; g.transform.localScale = Vector3.one * 0.09f; field.Tint(g.GetComponent<Renderer>(), new Color(1f, 0.45f, 0.12f)); holes.Add(g); }
            public void Tick(float dt)
            {
                if (Back > 0 && Time.time > Back) { Back = -1; tip.To = 0; Reset(); } tip.Step(dt); lean.Step(dt); if (tip.X > 88) { tip.X = 88; tip.V = -tip.V * 0.25f; } pivot.localRotation = Quaternion.Euler(-tip.X, 0, lean.X); size.To = Back == float.MaxValue && tip.X > 60 ? 0 : 1; size.Step(dt); pivot.localScale = Vector3.one * Mathf.Clamp(size.X, 0.001f, 1.25f); /* 限时打靶时倒下的缩进底座，一眼看得出该打谁 */
            }
            /// <summary>限时打靶用：立起来，或者放倒等着。</summary>
            public void Stand(bool up) { if (up) { Back = -1; tip.Set(0); lean.Set(0); Reset(); } else { Back = float.MaxValue; tip.To = 86; } }
            /// <summary>朝哪边、走多快。speed 为 0 是站着。用原版走和跑的动作。</summary>
            public void Pace(float yaw, float speed) { root.localRotation = Quaternion.RotateTowards(root.localRotation, Quaternion.Euler(0, yaw, 0), Time.deltaTime * 540); foreach (var a in moves) { a.speed = speed > 0 ? 1 : 0.35f; a.SetFloat("MoveSpeed", speed <= 0 ? 0 : speed < 3.8f ? 1 : 2); a.SetFloat("MoveDirX", 0); a.SetFloat("MoveDirY", 1); } }
            /// <summary>离开底座自己走，或者回到原位站好。</summary>
            public void Loose(bool on) { foot.SetActive(!on); Act = null; Seen = -1; if (!on) { root.localPosition = home; root.localRotation = Quaternion.Euler(0, 180, 0); Pace(180, 0); } }
            public void Reset() { Left = Hp; Armor = Vest.Max; Shots = Hits = 0; First = -1; frame = -1; foreach (var h in holes) Destroy(h); holes.Clear(); }
            public void Drop() { if (root != null) Destroy(root.gameObject); }
            public string Name => Vest.Type == 0 ? Ui.L("没穿甲", "No armor") : Ui.L(Vest.Level + " 级甲", "Lv " + Vest.Level);
        }

        // ---- 右上角的数据 ----
        private Transform hud; private TextMeshProUGUI ammo, say, sum, help; private readonly List<(RectTransform r, CanvasGroup g, TextMeshProUGUI n, TextMeshProUGUI where)> rows = new List<(RectTransform, CanvasGroup, TextMeshProUGUI, TextMeshProUGUI)>(); private readonly List<(float n, string where, float at)> log = new List<(float, string, float)>(); private readonly List<(Image bar, Image armor, TextMeshProUGUI name, RectTransform r)> tags = new List<(Image, Image, TextMeshProUGUI, RectTransform)>(); private int shots, landed; private float dealt, first = -1, last = -9; private Image panel; private Spring tall = new Spring(150, Feel.Soft);
        private static readonly Color Card = new Color(0.05f, 0.055f, 0.085f, 0.8f);
        private void Hud()
        {
            hud = Sheet("hud", 40); foreach (var d in dummies) { var r = Ui.Node("tag", hud); r.anchorMin = r.anchorMax = Vector2.zero; r.sizeDelta = new Vector2(110, 34); var n = Ui.Label("n", r, d.Name, 17, Ui.Text, TextAlignmentOptions.Center); n.rectTransform.At(0, 0, 110, 22); var back = Ui.Img("b", r, new Color(0, 0, 0, 0.45f)).Rounded(3); back.rectTransform.At(10, 24, 90, 6); var bar = Ui.Img("h", r, Ui.Text).Rounded(3); bar.rectTransform.At(10, 24, 90, 6); Image arm = null; if (d.Vest.Type != 0) { arm = Ui.Img("a", r, new Color(0.35f, 0.7f, 1f, 0.9f)).Rounded(3); arm.rectTransform.At(10, 32, 90, 4); } tags.Add((bar, arm, n, r)); }
            clock = Ui.Label("clock", hud, "", 46, Ui.Text, TextAlignmentOptions.Center); clock.fontStyle = FontStyles.Bold; var cr = clock.rectTransform; cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0.5f, 1); cr.anchoredPosition = new Vector2(0, -26); cr.sizeDelta = new Vector2(900, 64); clock.gameObject.SetActive(false); panel = Ui.Img("panel", hud, Card).Rounded(18); var p = panel.rectTransform; p.anchorMin = p.anchorMax = p.pivot = new Vector2(0, 1); p.anchoredPosition = new Vector2(40, -142); p.sizeDelta = new Vector2(380, 150); var name = Ui.Label("g", p, real.DisplayName, 28, Ui.Text); name.fontStyle = FontStyles.Bold; name.rectTransform.At(24, 18, 332, 38); ammo = Ui.Label("a", p, "", 18, Ui.Dim); ammo.rectTransform.At(24, 56, 332, 28);
            say = Ui.Label("s", p, "", 22, Ui.Text); say.enableWordWrapping = true; say.rectTransform.At(24, 96, 332, 62); for (int i = 0; i < 6; i++) { var r = Ui.Node("row", p); r.At(24, 200 + i * 34, 332, 32); var g = r.gameObject.AddComponent<CanvasGroup>(); g.alpha = 0; var n = Ui.Label("n", r, "", 22, Ui.Text); n.fontStyle = FontStyles.Bold; n.rectTransform.At(0, 0, 90, 30); var w = Ui.Label("w", r, "", 18, Ui.Dim, TextAlignmentOptions.TopRight); w.rectTransform.At(90, 3, 242, 28); rows.Add((r, g, n, w)); }
            sum = Ui.Label("m", p, "", 18, Ui.Dim); sum.fontSizeMax = 18; sum.fontSizeMin = 12; sum.enableAutoSizing = true; sum.rectTransform.At(24, 166, 332, 28); help = Ui.Label("h", hud, "", 20, Ui.Dim, TextAlignmentOptions.Center); var hr = help.rectTransform; hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(0.5f, 0); hr.anchoredPosition = new Vector2(0, 226); hr.sizeDelta = new Vector2(1200, 30); help.text = Ui.L("限时打靶：1 立靶　2 走动　3 探头　4 冲过来　　T 换子弹　R 重来　Esc 回去接着改　　不耗子弹", "Timed: 1 still   2 walking   3 peeking   4 rushing      T change ammo   R reset   Esc back to the bench   No ammo or durability is used"); Label();
        }
        private void Label() { ammo.text = kinds[kind].DisplayName + Ui.L("，穿甲 ", ", pierce ") + (gun != null ? gun.ArmorPiercing + gun.BulletArmorPiercingGain : 0).ToString("0.#"); say.text = Ui.L("打一枪看看", "Take a shot"); }
        private void Clear() { if (drill > 0) Finish(false); shots = landed = 0; dealt = 0; first = -1; last = -9; log.Clear(); foreach (var r in rows) r.g.alpha = 0; sum.text = ""; foreach (var d in dummies) if (!d.Down) d.Reset(); Label(); }
        private void Shot() { fired++; if (Time.time - last > 1.5f) { shots = landed = 0; dealt = 0; first = Time.time; } shots++; last = Time.time; Sum(); }
        private void Hit(Dummy d, float n, bool head, float far, bool broke)
        {
            landed++; struck++; dealt += n; log.Insert(0, (n, (head ? Ui.L("头", "Head") : Ui.L("身体", "Body")) + "　" + d.Name + "　" + far.ToString("0") + Ui.L(" 米", " m"), Time.time)); if (log.Count > rows.Count) log.RemoveAt(rows.Count);
            for (int i = 0; i < log.Count; i++) { rows[i].n.text = log[i].n.ToString("0.#"); rows[i].n.color = log[i].n <= 0 ? Ui.Amber : i == 0 ? Ui.Green : Ui.Text; rows[i].where.text = log[i].where; rows[i].g.alpha = 1 - i * 0.13f; } Body.Of(rows[0].r).Bump(0.12f); if (Time.time < quiet) return; if (broke) say.text = d.Name + Ui.L(" 打碎了", " broke"); else if (n <= 0) say.text = Ui.L("打不穿 " + d.Name + "，只磨掉一点甲", "Can't pierce " + d.Name + ", only wears it"); Sum();
        }
        private void Fell(Dummy d, float took) { downs++; freeAt = Time.time; if (drill > 0 || Time.time < quiet) return; say.text = $"<color=#1FE08F>" + Ui.L($"{d.Name}：{d.Shots} 枪打倒", $"{d.Name}: down in {d.Shots}") + "</color>" + (took > 0.01f ? Ui.L($"，用了 {took:0.00} 秒", $", {took:0.00}s") : ""); Body.Of(say.rectTransform).Bump(0.1f); }
        private void Sum() { if (Time.time < quiet) return; int pellets = Mathf.Max(1, gun != null ? gun.ShotCount : 1); float t = last - first; sum.text = Ui.L($"打了 {shots} 枪，中 {Mathf.Min(100, 100f * landed / Mathf.Max(1, shots * pellets)):0}%", $"{shots} shots, {Mathf.Min(100, 100f * landed / Mathf.Max(1, shots * pellets)):0}% hit") + (t > 0.3f ? Ui.L($"，每秒 {dealt / t:0} 伤害", $", {dealt / t:0} per second") : ""); }

        private void Update()
        {
            if (!on) return; Drilling(); if (duck == null || duck.Health.IsDead || copy == null) { Restore(); Destroy(gameObject); return; } float dt = Mathf.Min(Time.deltaTime, 0.05f); foreach (var d in dummies) d.Tick(dt); if (duck.transform.position.y < Far.y - 4) duck.SetPosition(At(0, Stand1));
            if (!leaving && View.ActiveView == null && !GameManager.Paused) { var k = Keyboard.current; var g = Gamepad.current; if (k != null && k.tKey.wasPressedThisFrame || g != null && g.dpad.right.wasPressedThisFrame) { kind = (kind + 1) % kinds.Count; Load(); Clear(); Body.Of(ammo.rectTransform).Bump(0.1f); AudioManager.Post("UI/click"); } if (k != null && k.rKey.wasPressedThisFrame || g != null && g.dpad.down.wasPressedThisFrame) Clear(); Pick(k, g); if (g != null && g.selectButton.wasPressedThisFrame) Leave().Forget(); if (duck.agentHolder.CurrentHoldItemAgent == null || duck.agentHolder.CurrentHoldItemAgent.Item != copy) Hold(); }
        }
        private void LateUpdate()
        {
            if (!on || hud == null) return; tall.To = log.Count > 0 ? 212 + 34 * log.Count : shots > 0 ? 200 : 150; tall.Step(Mathf.Min(Time.unscaledDeltaTime, 0.05f)); panel.rectTransform.sizeDelta = new Vector2(380, tall.X); for (int i = 0; i < log.Count; i++) rows[i].g.alpha = (1 - i * 0.13f) * Mathf.Clamp01((tall.X - 200 - i * 34) / 34); /* 框还没长到这一行就先不显示 */ var cam = GameCamera.Instance.renderCamera; float s = hud.GetComponent<Canvas>().scaleFactor; for (int i = 0; i < tags.Count; i++) { var d = dummies[i]; var p = cam.WorldToScreenPoint(d.Top.position); var t = tags[i]; t.r.anchoredPosition = new Vector2(p.x, p.y) / s; t.r.gameObject.SetActive(drill <= 0 || !d.Down && !(d.Act != null && d.Act.Hidden)); float h = Mathf.Clamp01(d.Left / Hp); t.bar.enabled = h > 0.001f; t.bar.rectTransform.sizeDelta = new Vector2(90 * h, 6); if (t.armor != null) { float a = Mathf.Clamp01(d.Armor / Mathf.Max(1, d.Vest.Max)); t.armor.enabled = a > 0.001f; t.armor.rectTransform.sizeDelta = new Vector2(90 * a, 4); } }
        }
    }
}
