using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Cysharp.Threading.Tasks;
using Duckov.MiniMaps;
using Duckov.Utilities;
using ItemStatsSystem;
using UnityEngine;

namespace Contracts
{
    /// <summary>
    /// 空投，一次一只：先预告大概位置，飞机从你头顶掠过、朝落点飞去，箱子挂着伞慢慢降，落地冒烟、出声，附近的敌人都会过来。
    /// 箱子是普通的战利品箱，谁先开谁拿；开它要站着等一会儿，还会一直响。
    /// </summary>
    internal sealed class Drop : MonoBehaviour
    {
        public enum Step { Warned, Falling, Down, Opened, Gone }
        public Step step; public Vector3 at; public float left; public string zh, en; public InteractableLootbox box; public int worth; public Item[] Put = new Item[0]; /// <summary>烟现在有多浓，0 到 1。</summary>
        public float Burning { get; private set; }
        private const float Fly = 14, Fall = 9.5f, High = 26, Speed = 42, Open = 6, Burn = 170; private int level, signal; private uint seed; private SimplePointOfInterest mark; private Transform rig, crate, chute, lid; private Renderer lamp; private Decal shade, plane, glow; private ParticleSystem smoke; private FMOD.Channel? engine, hiss; private Vector3 dir, near; private float lean; private float landed = -1, nextBeep, nextCall, tip, spin; private bool passed, opening; private Light light1; private Color smokeTone = new Color(0.93f, 0.33f, 0.2f, 1);

        public static Drop Send(Spot spot, float wait, int level, uint seed)
        {
            var d = new GameObject("Contracts_Drop").AddComponent<Drop>(); Trip.Stay(d.gameObject); d.at = spot.at; d.zh = spot.zh; d.en = spot.en; d.left = wait; d.level = level; d.seed = seed; var (lo, hi) = Core.Crate.Range(level); d.worth = (lo + hi) / 2;
            var dice = new Dice(seed); var (x, z) = Leak.Blur(dice); d.near = spot.at + new Vector3(x, 0, z); d.mark = Marks.Area(d.near, 24, Text.Key("Drop", "空投", "Airdrop"), new Color(1f, 0.55f, 0.25f, 0.9f)); d.signal = Signals.Say("drop", d.near, 24, wait, d.worth); d.spin = dice.In(0, 360); return d;
        }

        private void Update()
        {
            float dt = Time.deltaTime; left -= dt; if (step == Step.Warned && left <= Fall) Release(); if (left < Fly && left > -6) Pass(); if (step == Step.Falling) Sink(); if (landed >= 0) { landed += dt; Rest(dt); }
        }

        // ---------- 飞机 ----------
        /// <summary>航线穿过玩家此刻的位置和落点，所以影子掠过去的方向就是空投的方向。</summary>
        private void Pass()
        {
            if (plane == null)
            {
                if (passed) return; passed = true; var me = People.All.FirstOrDefault(); dir = me != null ? at - me.transform.position : Vector3.forward; dir.y = 0; if (dir.magnitude < 12) dir = Quaternion.Euler(0, spin, 0) * Vector3.forward; dir.Normalize(); plane = Models.Ground("plane", at, 30, new Color(0, 0, 0, 0), transform); plane.transform.rotation = Quaternion.LookRotation(dir); engine = Sfx.Play("plane", 0, 0.94f, true);
            }
            float along = (Fall - left) * Speed; var p = at + dir * along; p.y = at.y + 5f; plane.transform.position = p; float d = People.Near(p), k = Mathf.Clamp01(1 - d / 190); plane.Paint(new Color(0.01f, 0.02f, 0.05f, 0.5f * Mathf.Clamp01(1 - d / 120))); if (engine is FMOD.Channel c) { c.setVolume(k * k * 0.95f); var me = People.All.FirstOrDefault(); float away = me != null ? Mathf.Sign(Vector3.Dot(p - me.transform.position, dir)) * Mathf.Clamp01(d / 60) : 0; c.setPitch(0.96f - 0.09f * away); }
            if (left <= -5.5f) { if (engine is FMOD.Channel e) e.stop(); engine = null; Destroy(plane.gameObject); plane = null; }
        }

        // ---------- 降落 ----------
        private void Release()
        {
            step = Step.Falling; rig = new GameObject("rig").transform; rig.SetParent(transform, false); crate = Models.Crate(rig, out lamp, out lid); chute = Models.Chute(rig, 5.2f); crate.localRotation = Quaternion.Euler(0, spin, 0); shade = Models.Ground("shadow", at + Vector3.up * 0.06f, 5, new Color(0, 0, 0, 0), transform); Sfx.At("chute", at, 80, 0.8f); Signals.Move(signal, at, 6, left); Sink();
        }
        private void Sink()
        {
            float k = Mathf.Clamp01(left / Fall), h = High * k, sway = Mathf.Sin(Time.time * 1.15f) * 6 * Mathf.Clamp01(h / 4), roll = Mathf.Cos(Time.time * 0.9f) * 5 * Mathf.Clamp01(h / 4); rig.position = at + Vector3.up * h + new Vector3(Mathf.Sin(Time.time * 0.7f), 0, Mathf.Cos(Time.time * 0.6f)) * h * 0.05f; rig.rotation = Quaternion.Euler(sway, 0, roll); float open = Mathf.Clamp01((Fall - left) / 0.7f); chute.localScale = new Vector3(Mathf.SmoothStep(0.15f, 1, open), Mathf.SmoothStep(1.5f, 1, open), Mathf.SmoothStep(0.15f, 1, open)); shade.transform.localScale = Vector3.one * Mathf.Lerp(3.4f, 9, k); shade.Paint(new Color(0, 0, 0, Mathf.Lerp(0.6f, 0.12f, k))); if (left <= 0) Land();
        }
        private void Land()
        {
            step = Step.Down; landed = 0; lean = Free(); rig.position = at; rig.rotation = Quaternion.identity; Destroy(shade.gameObject); Models.Dust(at + Vector3.up * 0.15f, 1); Sfx.At("thud", at, 85); Shake(); glow = Models.Ground("pool", at + Vector3.up * 0.07f, 9, new Color(1, 0.35f, 0.2f, 0), transform);
            var wind = Quaternion.Euler(0, spin * 1.7f, 0) * Vector3.forward * 0.8f; smoke = Models.Smoke(transform, at + crate.rotation * new Vector3(-0.74f, 1.2f, 0.42f), smokeTone, wind); hiss = Sfx.Play("smoke", 0, 1, true); light1 = new GameObject("light").AddComponent<Light>(); light1.transform.SetParent(transform, false); light1.transform.position = at + Vector3.up * 2.2f; light1.color = new Color(1, 0.36f, 0.2f); light1.range = 11; light1.intensity = 0; light1.shadows = LightShadows.None;
            Marks.Drop(mark); mark = Marks.Point(at, Text.Key("Drop", "空投", "Airdrop"), new Color(1f, 0.55f, 0.25f)); Signals.Move(signal, at, 3, 0); Chest(); noise = at; if (Raid.Me != null) Raid.Me.Landed(this); else Call(95);
        }
        /// <summary>伞往哪边倒：挑一个宽敞、又不盖住人的方向。</summary>
        private float Free() { float best = spin, top = -1; for (int i = 0; i < 12; i++) { float a = spin + i * 30; var d = Quaternion.Euler(0, a, 0) * Vector3.forward; float room = Physics.SphereCast(at + Vector3.up * 1.2f, 0.5f, d, out var h, 8, LayerMask.GetMask("Wall", "HalfObsticle", "Default", "Ground"), QueryTriggerInteraction.Ignore) ? h.distance : 8; foreach (var p in People.All) { var o = p.transform.position - at; o.y = 0; if (o.magnitude < 12) room -= Mathf.Max(0, Vector3.Dot(o.normalized, d)) * 3; } if (room > top) { top = room; best = a; } } return best; }
        /// <summary>落点离得近时镜头轻轻顿一下。</summary>
        private void Shake() { float d = People.Near(at); if (d < 26) CameraShaker.Shake(Vector3.down * (0.35f * (1 - d / 26)), CameraShaker.CameraShakeTypes.explosion); }

        private void Chest() { box = Shell("Contracts_DropBox", transform, at, crate.rotation, Text.Key("DropBox", "空投箱", "Airdrop crate"), Open); Stock(box.Inventory).Forget(); }
        /// <summary>一只能翻的箱子的壳：互动范围、挡子弹的墙、开箱要站多久。空投箱和警报箱共用。</summary>
        internal static InteractableLootbox Shell(string obj, Transform parent, Vector3 at, Quaternion rot, string name, float open)
        {
            var go = Make.Obj(obj, parent, at, LayerMask.NameToLayer("Interactable"), false); go.transform.rotation = rot; var c = go.AddComponent<BoxCollider>(); c.isTrigger = true; c.center = Vector3.up * 0.6f; c.size = new Vector3(2.7f, 1.4f, 2.05f); var wall = Make.Obj("wall", go.transform, at, LayerMask.NameToLayer("Wall")); wall.transform.localRotation = Quaternion.identity; var w = wall.AddComponent<BoxCollider>(); w.center = Vector3.up * 0.55f; w.size = new Vector3(1.9f, 1.1f, 1.25f);
            var box = Make.Add<InteractableLootbox>(go, ("displayNameKey", name), ("needInspect", true), ("showPickAllButton", true), ("interactTime", open), ("finishWhenTimeOut", false), ("interactMarkerOffset", Vector3.up * 1.5f), ("overrideInteractName", true), ("_overrideInteractNameKey", name), ("interactCollider", c)); go.SetActive(true); return box;
        }
        private static List<Core.Crate.Thing> pool; public static List<Core.Crate.Thing> Pool()
        {
            if (pool != null) return pool; Tag T(string n) => GameplayDataSettings.Tags.AllTags.FirstOrDefault(x => x != null && x.name == n); var no = new[] { "Special", "Quest", "DestroyOnLootBox", "DestroyInBase", "Key", "SpecialKey", "Cash", "Formula", "Formula_Blueprint", "LockInDemo", "AdvancedDebuffMode", "Character" }.Select(T).Where(x => x != null).ToArray(); var ids = new HashSet<int>();
            foreach (var n in new[] { "Gun", "Armor", "Helmat", "Backpack", "Medic", "Injector", "Bullet", "Accessory", "Luxury", "Electric", "Computer", "Explosive", "Totem" }) { var t = T(n); if (t == null) continue; foreach (var i in ItemAssetsCollection.Search(new ItemFilter { requireTags = new[] { t }, excludeTags = no, minQuality = 2, maxQuality = 6 })) ids.Add(i); }
            pool = new List<Core.Crate.Thing>(); foreach (var i in ids.OrderBy(x => x)) { var p = ItemAssetsCollection.GetPrefab(i); if (p == null || p.Value <= 0 || !p.CanBeSold || string.IsNullOrEmpty(p.DisplayName) || p.DisplayName.StartsWith("*")) continue; pool.Add(new Core.Crate.Thing { id = i, value = p.Value, pack = p.Stackable ? Mathf.Clamp(p.MaxStackCount / 2, 1, 60) : 1 }); } return pool;
        }
        public static void Forget() => pool = null;
        private async UniTaskVoid Stock(Inventory inv)
        {
            inv.Loading = true; try
            {
                var list = Core.Crate.Fill(seed, level, Pool()); inv.SetCapacity(Mathf.Max(8, list.Count)); var made = new List<Item>(); foreach (var g in list) { var i = await ItemAssetsCollection.InstantiateAsync(g.id); if (i == null) continue; if (inv == null) { i.DestroyTree(); return; } if (i.Stackable) i.StackCount = g.n; i.FromInfoKey = "Contracts_DropBox"; if (inv.AddItem(i)) made.Add(i); else i.DestroyTree(); }
                Put = made.ToArray(); worth = made.Sum(i => i.GetTotalRawValue());
            }
            catch (System.Exception e) { Debug.LogException(e); } finally { if (inv != null) inv.Loading = false; }
        }

        // ---------- 落地以后 ----------
        private void Rest(float dt)
        {
            // 伞布塌下去，歪到一边
            if (chute != null) { tip = Mathf.Min(1, tip + dt / 1.9f); float e = 1 - (1 - tip) * (1 - tip), side = lean; chute.localScale = new Vector3(1 + e * 0.12f, Mathf.Lerp(1, 0.09f, e), 1 - e * 0.1f); chute.localPosition = Quaternion.Euler(0, side, 0) * Vector3.forward * (3.4f * e) + Vector3.up * Mathf.Lerp(0, -0.36f, e); var cord = chute.Find("cord"); if (cord != null && tip > 0.35f) cord.gameObject.SetActive(false); }
            bool lit = Mathf.Repeat(landed, 1.1f) < 0.55f && step == Step.Down; if (lamp != null) lamp.enabled = lit || step == Step.Down && landed < 0.2f; float burn = Mathf.Clamp01(landed / 1.5f) * Mathf.Clamp01((Burn - landed) / 12); Burning = burn; if (light1 != null) light1.intensity = burn * (lit ? 5.5f : 3.6f); if (glow != null) glow.Paint(new Color(1, 0.35f, 0.2f, burn * (lit ? 0.3f : 0.18f))); if (hiss is FMOD.Channel h) h.setVolume(Sfx.Loud(at, 26) * 0.3f * burn); if (landed > Burn && smoke != null && smoke.isEmitting) smoke.Stop();
            if (step == Step.Down && landed > nextBeep) { nextBeep = landed + 2.2f; Sfx.At("beep", at, 34, 0.5f); }
            if (box != null && box.Interacting && step == Step.Down) { if (!opening) { opening = true; nextCall = 0; } if (landed > nextCall) { nextCall = landed + 2; Call(45); Sfx.At("beep", at, 40, 0.8f); } } else opening = false;
            if (lid != null) { float want = box != null && box.Interacting && Peek.Get(box, "lootState") is System.Enum s && s.ToString() == "looting" ? 1 : 0; if (want > 0 && step == Step.Down) { step = Step.Opened; Marks.Drop(mark); mark = null; Signals.End(signal); Raid.Me?.Opened(this); } lid.localRotation = Quaternion.Slerp(lid.localRotation, Quaternion.Euler(step == Step.Opened ? 68 : 0, 0, 0), 1 - Mathf.Exp(-7 * dt)); }
        }
        /// <summary>原版的响声：听得见的敌人会过来看。</summary>
        /// <summary>动静从哪发：箱子贴墙时挪到旁边敞开的地方，见 Land.Roomy。</summary>
        private Vector3 noise; public void Heard(Vector3 from) { noise = from; Call(95); }
        private void Call(float reach) => AIMainBrain.MakeSound(new AISound { pos = noise, radius = reach, fromTeam = Teams.player, soundType = SoundTypes.alert, fromObject = gameObject });
        private void OnDisable() { if (engine is FMOD.Channel e) e.setVolume(0); if (hiss is FMOD.Channel h) h.setVolume(0); }
        private void OnDestroy() { Marks.Drop(mark); Signals.End(signal); if (engine is FMOD.Channel e) e.stop(); if (hiss is FMOD.Channel h) h.stop(); }
    }

    /// <summary>地图上的标记，用游戏自己的。</summary>
    internal static class Marks
    {
        private static Sprite dot; private static Sprite Dot { get { if (dot != null) return dot; var t = Models.Pool; return dot = Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.one * 0.5f); } }
        public static SimplePointOfInterest Area(Vector3 at, float r, string key, Color c) { var p = Point(at, key, c); p.IsArea = true; p.AreaRadius = r; p.Setup(null, key, false, Spot.Scene); return p; }
        public static SimplePointOfInterest Point(Vector3 at, string key, Color c, Sprite icon = null) { var p = SimplePointOfInterest.Create(at, Spot.Scene, key, icon ?? Dot); p.Color = c; p.ShadowColor = new Color(0, 0, 0, 0.5f); p.ScaleFactor = 1; return p; }
        /// <summary>在地图上留一会儿就消失的圈。</summary>
        public static void Flash(Vector3 at, float r, string key, Color c, float sec) => Object.Destroy(Area(at, r, key, c).gameObject, sec);
        public static void Drop(SimplePointOfInterest p) { if (p != null) Object.Destroy(p.gameObject); }
    }
}
