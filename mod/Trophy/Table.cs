using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.UI;
using Gunsmith;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Trophy
{
    /// <summary>
    /// 拆枪桌：把自己的一把枪拆开看。桌上的是照真枪另造的一把，真枪不动；算推荐用的也是另一把。
    /// 配件槽能看推荐，直接跳交易行；枪里面的零件只讲它是干什么的。
    /// </summary>
    internal sealed class Table : Exhibit
    {
        public const float Z = 2.25f, Top = 0.86f; private static readonly Vector3 Rest = new Vector3(0, Top + 0.34f, Z), Up = new Vector3(0, 1.8f, Z);
        private sealed class Bit { public string Key, Zh, En, SayZh, SayEn; public Slot Slot; public Transform T, Mid; public Vector3 Home, Off; public Spring S = new Spring(0, 1.7f, 0.62f); public float Wait; public bool Rang; public RectTransform Pill; public Image Back; public TextMeshProUGUI Word; public SpriteRenderer Spark; public Vector3 From; public Quaternion Turn; public float Phase, Dim = 1, Near; public List<(Renderer r, int i, MaterialPropertyBlock keep)> Skin = new List<(Renderer, int, MaterialPropertyBlock)>(); public bool Built => Key == "Mag" || Key == "Stock" || Key == "Barrel"; /* 和枪身做成一整块的，算原装，不算空 */ public float Wait2, Tall, Pull; public string Name => Ui.L(Zh, En); }
        private sealed class Pick { public int Type; public long Cost = -1; public string Name, Why, From; public bool Mine; /* Cost：现在就能买到时的准价；-1 是买不到 */ public List<string> Goals = new List<string>(); }
        private readonly Room room; private readonly Transform pivot; private readonly List<Bit> bits = new List<Bit>(); private List<Item> guns = new List<Item>(); private int at, on = -1, token, worn; private Bit hover; private float shell = 1; private readonly List<(Renderer r, int i, MaterialPropertyBlock keep)> body1 = new List<(Renderer, int, MaterialPropertyBlock)>(); private Ghost ghost, calc; private ItemAgent agent; private bool ready, busy, apart = true, dead; private float sway, show, side; private readonly SpriteRenderer shade; private readonly Dictionary<string, List<Pick>> known = new Dictionary<string, List<Pick>>(); private List<Pick> picks; private float scale = 1.35f, shift;
        private Item Real => guns.Count > 0 ? guns[at] : null; private Bit Now => on >= 0 && on < bits.Count ? bits[on] : null; private string keepKey;

        /// <summary>每个零件叫什么、干什么用、拆开时往哪边去。方向以枪为准：z 往枪口，y 往上，单位是米。</summary>
        private static readonly Dictionary<string, (string zh, string en, string say, string sayEn, Vector3 off)> Words = new Dictionary<string, (string, string, string, string, Vector3)>
        {
            ["Muzzle"] = ("枪口", "Muzzle", "拧在枪管最前面。管枪口往哪边跳，也管枪声传多远。", "Screws onto the barrel. Shapes the kick and how far the shot is heard.", new Vector3(0, 0, 0.2f)),
            ["Scope"] = ("瞄具", "Sight", "架在枪顶上。管开镜看多远、举枪要多久。", "Sits on top. Sets how far you see and how long aiming takes.", new Vector3(0, 0.25f, 0)),
            ["Stock"] = ("枪托", "Stock", "抵在肩上。后坐靠它吃掉，越厚实越稳，也越重。", "Rests on the shoulder and soaks up recoil. Heavier is steadier.", new Vector3(0, -0.02f, -0.2f)),
            ["Grip"] = ("前握把", "Foregrip", "左手抓的地方。管左右晃多少、举枪快不快。", "Where the off hand holds. Tames sideways sway and aiming speed.", new Vector3(0, -0.2f, 0.3f)),
            ["Tec"] = ("战术件", "Tactical", "挂在护木旁边，激光和手电都装这里。激光让腰射更准。", "Mounts on the handguard: lasers and lights. A laser tightens hip fire.", new Vector3(0, 0.17f, 0.3f)),
            ["Mag"] = ("弹匣", "Magazine", "装子弹的盒子。越大打得越久，换弹和举枪会慢一点。", "Holds the rounds. Bigger lasts longer but handles slower.", new Vector3(0, -0.2f, 0.02f)),
            ["Barrel"] = ("枪管", "Barrel", "子弹从这里加速出去。长的打得远，短的好转身。", "Where the bullet speeds up. Long reaches far, short turns fast.", new Vector3(0, 0.06f, 0.3f)),
            ["bolt"] = ("枪机", "Bolt", "来回跑的那块钢。推子弹上膛、闭锁、打完抽出弹壳。", "The steel that runs back and forth: feeds, locks, pulls the case.", new Vector3(0, 0.12f, 0)),
            ["charge"] = ("拉机柄", "Charging handle", "用手把枪机拉到底，第一发就上膛了。", "Pull it to rack the first round.", new Vector3(0, 0.12f, 0.08f)),
            ["recoil"] = ("复进簧", "Recoil spring", "把往后冲的枪机推回来，下一发才接得上。", "Pushes the bolt home so the next round can fire.", new Vector3(0, 0.12f, -0.24f)),
            ["hammer"] = ("击锤", "Hammer", "扣下扳机它就翻起来，砸在击针上。", "Swings up and strikes the firing pin.", new Vector3(0, -0.17f, -0.17f)),
            ["trigger"] = ("扳机", "Trigger", "食指扣的就是它。", "The part your finger pulls.", new Vector3(0, -0.15f, -0.05f)),
            ["sear"] = ("扳机组", "Trigger group", "勾住击锤，扣扳机的时候放开。单发、连发都在这里分。", "Holds the hammer back and lets go when you pull.", new Vector3(0, -0.24f, -0.11f)),
            ["rounds"] = ("子弹", "Rounds", "从下往上排，最上面那发先走。", "Stacked bottom to top; the top one goes first.", new Vector3(0, 0, 0.2f)),
            ["magspring"] = ("弹匣簧", "Magazine spring", "在弹匣底下往上顶，把子弹一发发送到枪机前面。", "Pushes the rounds up, one after another.", new Vector3(0, -0.08f, 0.27f)),
        };
        private static readonly string[] Order = { "Scope", "Muzzle", "Tec", "Grip", "Mag", "Stock" };

        public Table(Room r, Item held)
        {
            room = r; Stand = -0.6f; Until = 1.55f; Reach = 1.9f; Far = 6.3f; At = Up + new Vector3(0.5f, 0.02f, 0); Color wood = Room.Hex(0x8A6A4C), dark = Room.Hex(0x2B2522), mat = Room.Hex(0x3A4A44);
            r.Box("table", 0, Z, 4.6f, 1.15f, Top - 0.05f, 0.1f, wood, null); foreach (int a in new[] { -1, 1 }) { foreach (int b in new[] { -1, 1 }) r.Box("leg", a * 2.1f, Z + b * 0.44f, 0.12f, 0.12f, (Top - 0.1f) / 2, Top - 0.1f, dark, null); r.Box("rail", a * 2.1f, Z, 0.08f, 0.8f, 0.2f, 0.08f, dark, null); } r.Box("mat", 0, Z, 2.7f, 0.82f, Top + 0.006f, 0.012f, mat, null); r.Solid(0, Z, 4.6f, 1.15f, 1.2f);
            foreach (int q in new[] { -1, 1 }) { r.Box("cradle", q * 0.42f, Z, 0.05f, 0.16f, Top + 0.1f, 0.2f, Room.Hex(0x8A7048), null); } r.Box("tray", 1.75f, Z - 0.05f, 0.7f, 0.5f, Top + 0.03f, 0.05f, dark, null); for (int k = 0; k < 6; k++) r.Shape(PrimitiveType.Cylinder, new Vector3(1.55f + k % 3 * 0.2f, Top + 0.075f, Z - 0.15f + k / 3 * 0.2f), new Vector3(0.045f, 0.05f, 0.045f), new Vector3(90, k * 23, 0), Room.Hex(0xC09848)); r.Shape(PrimitiveType.Cylinder, new Vector3(-2.02f, Top + 0.09f, Z - 0.2f), new Vector3(0.2f, 0.09f, 0.2f), Vector3.zero, Room.Hex(0x59636A)); r.Box("cloth", -1.2f, Z - 0.28f, 0.42f, 0.34f, Top + 0.02f, 0.03f, Room.Hex(0x9A8A6A), null);
            Desk(r, -1.55f, Z + 0.22f, dark);
            r.Lamp(0, Z - 0.7f, 3.4f, Room.Warm * 1.5f, 2.2f); r.Lamp(0.2f, Z - 1.4f, 4.2f, Room.Warm * 0.7f, 1.6f); pivot = new GameObject("apart").transform; pivot.SetParent(r.Land, false); pivot.localPosition = Rest; pivot.localRotation = Quaternion.Euler(0, 90, 0); shade = r.Halo(new Vector3(0.7f, 1.8f, Z + 1.7f), 14, 10, Color.clear); shade.sprite = null; var tex = Texture2D.whiteTexture; shade.sprite = plain = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f, tex.width); shade.transform.localScale = new Vector3(16, 9, 1); shade.sortingOrder = -1;
            guns = Mine(held).Where(i => i.Slots != null && i.Slots.Count > 0).ToList(); if (guns.Count > 0) Load().Forget(); else At = Rest;
        }
        /// <summary>身上和仓库里的枪：手里的在前，然后是装备着的，再按价钱。</summary>
        public static List<Item> Mine(Item held)
        {
            var worn1 = CharacterMainControl.Main.CharacterItem.Slots.Where(q => q != null && q.Content != null).Select(q => q.Content); /* 原版那个查找不看身上装备着的 */ return worn1.Concat(ItemUtilities.FindAllBelongsToPlayer(i => i != null)).Distinct().Where(i => i.GetComponent<ItemSetting_Gun>() != null).OrderBy(i => i == held ? 0 : 1).ThenByDescending(i => i.PluggedIntoSlot != null).ThenByDescending(i => i.GetTotalRawValue()).ToList();
        }
        /// <summary>桌上一盏暖灯：底座、弯臂、灯罩，灯口朝着枪。</summary>
        private static void Desk(Room r, float x, float z, Color dark)
        {
            Color brass = Room.Hex(0xA8834A); void Rod(Vector3 a, Vector3 b, float w) { var g = r.Shape(PrimitiveType.Cylinder, (a + b) / 2, new Vector3(w, (b - a).magnitude / 2, w), Quaternion.FromToRotation(Vector3.up, b - a).eulerAngles, brass); g.name = "rod"; }
            Vector3 low = new Vector3(x, Top + 0.04f, z), mid = new Vector3(x - 0.16f, Top + 0.36f, z), top = new Vector3(x + 0.1f, Top + 0.66f, z - 0.02f); r.Shape(PrimitiveType.Cylinder, new Vector3(x, Top + 0.025f, z), new Vector3(0.28f, 0.022f, 0.28f), Vector3.zero, dark); Rod(low, mid, 0.026f); Rod(mid, top, 0.026f); r.Shape(PrimitiveType.Sphere, mid, Vector3.one * 0.05f, Vector3.zero, dark);
            var face = Quaternion.Euler(0, 0, 28); for (int k = 0; k < 4; k++) { float w = 0.13f + k * 0.05f; r.Shape(PrimitiveType.Cylinder, top + face * Vector3.down * (0.02f + k * 0.035f), new Vector3(w, 0.02f, w), face.eulerAngles, Room.Hex(0x3E5A4C)); } r.Shape(PrimitiveType.Cylinder, top + face * Vector3.down * 0.148f, new Vector3(0.25f, 0.004f, 0.25f), face.eulerAngles, new Color(3.6f, 2.7f, 1.6f), true); r.Lamp(x + 0.3f, z - 0.15f, 2f, Room.Warm * 2.6f, Top + 0.42f); r.Lamp(x + 0.9f, z - 0.4f, 2.6f, Room.Warm * 1.1f, Top + 0.9f);
        }
        private readonly Sprite plain;

        // ---- 摆上来，认出每个零件 ----
        private async UniTask Load()
        {
            if (busy) return; busy = true; ready = false; Clear(); var real = Real; try
            {
                ghost = await Ghost.Of(real); calc = await Ghost.Of(real); if (dead || ghost == null || calc == null) { Clear(); return; } agent = ghost.Gun.ActiveAgent != null ? ghost.Gun.ActiveAgent : ghost.Gun.CreateHandheldAgent(); if (agent == null) return; var t = agent.transform; t.SetParent(pivot, false); t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one; foreach (var b in agent.GetComponents<Behaviour>()) b.enabled = false;
                foreach (var x in agent.GetComponentsInChildren<Transform>(true)) x.gameObject.layer = 0; foreach (var x in agent.GetComponentsInChildren<Renderer>(true)) if (x is ParticleSystemRenderer || x is LineRenderer || x is TrailRenderer) x.enabled = false; worn = Skins.Here ? Skins.Worn(real.TypeID) : 0; Component skin = null; if (worn > 0) try { { skin = Skins.Dress(agent.gameObject, real.TypeID, Skins.All().First(o => o.Id == worn)); if (skin is Behaviour sb) sb.enabled = false; /* 皮肤自己会每帧摆枪机、按余弹少画子弹，桌上不要它动，弹匣总是满的 */ } } catch (Exception e) { Debug.LogWarning("[Trophy] 桌上的枪没穿上皮肤: " + e.Message); }
                for (float w = 0; skin != null && !Skins.Ready(skin) && w < 8; w += Time.unscaledDeltaTime) { await UniTask.Yield(); if (dead) return; } await UniTask.Yield(); if (dead || agent == null) return;
                foreach (var x in agent.GetComponentsInChildren<Transform>(true)) if (x.name == "~near") x.gameObject.SetActive(true); else if (x.name == "~far") x.gameObject.SetActive(false); Sort(); Skins1(); ready = true; if (keepKey != null) Select(bits.FindIndex(b => b.Key == keepKey)); keepKey = null;
            }
            catch (Exception e) { Debug.LogError("[Trophy] 枪拆不开: " + e); Clear(); }
            finally { busy = false; if (!dead && at < guns.Count && Real != real) Load().Forget(); }
        }
        private void Sort()
        {
            var root = agent.transform; var infos = agent.GetComponentsInChildren<ItemGraphicInfo>(true); var body = infos.LastOrDefault(g => g.ItemRefrence == ghost.Gun); var all = root.GetComponentsInChildren<Transform>(true); var box = Size(root, null); scale = Mathf.Min(1.8f, 2.95f / (box.size.z + 0.55f)); shift = -box.center.z * scale;
            foreach (var (path, slot) in Ghost.Slots(ghost.Gun).Where(s => !s.path.Contains("/")).OrderBy(s => { int k = Array.IndexOf(Order, s.path); return k < 0 ? 99 : k; }))
            {
                Transform t = null; if (slot.Content != null) t = infos.LastOrDefault(g => g.ItemRefrence == slot.Content)?.transform; if (t == null) t = all.LastOrDefault(x => x.name == "HideIf_" + path && x.gameObject.activeInHierarchy && x.GetComponentsInChildren<Renderer>().Any(r => r.enabled)); if (t == null && path == "Mag") t = all.LastOrDefault(x => x.name == "~mag" && x.gameObject.activeInHierarchy);
                Vector3 mid; float tall = 0.02f; if (t != null) { var z = Size(t, root); mid = z.center; tall = z.extents.y; } else { mid = Guess(path, box); if (body != null && body.socketsDictionary != null && body.socketsDictionary.TryGetValue(path, out var s) && s.socketPoint != null) mid = root.InverseTransformPoint(s.socketPoint.position); t = new GameObject("empty").transform; t.SetParent(root, false); t.localPosition = mid; }
                bool have = Words.TryGetValue(path, out var w); Add(path, slot, t, mid, have ? w.zh : slot.DisplayName, have ? w.en : slot.DisplayName, have ? w.say : "", have ? w.sayEn : "", have ? w.off : Away(mid, box), tall);
            }
            foreach (var x in all.Where(x => x != null && x.name.Length > 1 && x.name[0] == '~' && x.gameObject.activeInHierarchy && x.parent != null && (x.parent.name == "~near" || x.parent.name == "~mag"))) { var key = x.name.Substring(1); if (!Words.TryGetValue(key, out var w) || bits.Any(b => b.T == x)) continue; var z = Size(x, root); Add(key, null, x, z.center, w.zh, w.en, w.say, w.sayEn, w.off, z.extents.y); }
            int n = 0; foreach (var b in bits.OrderBy(b => b.Slot == null ? 1 : 0).ThenBy(b => -b.T.localPosition.y)) b.Wait = n++ * 0.055f;
        }
        private void Add(string key, Slot slot, Transform t, Vector3 mid, string zh, string en, string say, string sayEn, Vector3 off, float tall)
        {
            var b = new Bit { Key = key, Slot = slot, T = t, Home = t.localPosition, Off = off, Tall = tall, Zh = zh, En = en, SayZh = say, SayEn = sayEn }; b.Mid = new GameObject("mid").transform; b.Mid.SetParent(t, false); b.Mid.position = agent.transform.TransformPoint(mid); b.From = mid; b.Turn = t.localRotation; b.Phase = bits.Count * 1.7f; b.Spark = room.Halo(Vector3.zero, 0.34f, 0.34f, Color.clear); b.Spark.sortingOrder = 2; b.Spark.gameObject.SetActive(false); bits.Add(b);
        }
        private static Vector3 Away(Vector3 p, Bounds b) { var d = p - b.center; return Mathf.Abs(d.z) > b.extents.z * 0.7f ? new Vector3(0, 0, Mathf.Sign(d.z) * 0.2f) : new Vector3(0, d.y >= 0 ? 0.24f : -0.24f, 0); }
        private static Vector3 Guess(string key, Bounds b) { float z = 0, y = 0.1f; if (key.StartsWith("Mag")) { z = 0.1f; y = -0.6f; } else if (key == "Stock") z = -1.02f; else if (key == "Grip") { z = 0.42f; y = -0.1f; } else if (key == "Muzzle" || key == "Barrel") { z = 0.96f; y = 0.35f; } else if (key == "Scope") y = 0.85f; else if (key == "Tec") { z = 0.45f; y = 0.25f; } return b.center + new Vector3(0, y * b.extents.y, z * b.extents.z); }
        /// <summary>一块东西有多大，以 on 的坐标算。光效、粒子和离谱的大盒子不算。</summary>
        private static Bounds Size(Transform t, Transform on)
        {
            on = on ?? t; var all = new Bounds(); bool any = false; foreach (var r in t.GetComponentsInChildren<Renderer>()) { Bounds s; if (!r.enabled) continue; if (r is SkinnedMeshRenderer k && k.sharedMesh != null) s = k.localBounds; else { var f = r.GetComponent<MeshFilter>(); if (!(r is MeshRenderer) || f == null || f.sharedMesh == null || r.name[0] == '~' && f.sharedMesh.vertexCount < 40) continue; s = f.sharedMesh.bounds; } if (s.size.magnitude > 4) continue; var m = on.worldToLocalMatrix * r.transform.localToWorldMatrix; for (int i = 0; i < 8; i++) { var p = m.MultiplyPoint3x4(s.center + Vector3.Scale(s.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1))); if (!any) { any = true; all = new Bounds(p, Vector3.zero); } else all.Encapsulate(p); } }
            if (!any) all = new Bounds(on.InverseTransformPoint(t.position), Vector3.one * 0.05f); return all;
        }

        /// <summary>记下每个零件原来的颜色设定，变暗时在上面乘，恢复时原样放回。</summary>
        private void Skins1()
        {
            foreach (var x in agent.GetComponentsInChildren<Renderer>(true)) { if (!(x is MeshRenderer || x is SkinnedMeshRenderer)) continue; var on1 = bits.Where(b => x.transform.IsChildOf(b.T)).OrderByDescending(b => Deep(b.T)).FirstOrDefault(); for (int i = 0; i < x.sharedMaterials.Length; i++) { if (x.sharedMaterials[i] == null) continue; var m = new MaterialPropertyBlock(); x.GetPropertyBlock(m, i); (on1 != null ? on1.Skin : body1).Add((x, i, m)); } }
        }
        private static int Deep(Transform t) { int n = 0; for (; t != null; t = t.parent) n++; return n; }
        private static readonly int[] dyes = { Shader.PropertyToID("_Tint"), Shader.PropertyToID("_MaskTint"), Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_EmissionColor") }; private static readonly MaterialPropertyBlock work = new MaterialPropertyBlock();
        private static void Paint(List<(Renderer r, int i, MaterialPropertyBlock keep)> l, float k)
        {
            foreach (var (x, i, keep) in l) { if (x == null) continue; if (k > 0.995f) { x.SetPropertyBlock(keep.isEmpty ? null : keep, i); continue; } var m = x.sharedMaterials.Length > i ? x.sharedMaterials[i] : null; if (m == null) continue; x.SetPropertyBlock(keep.isEmpty ? null : keep, i); x.GetPropertyBlock(work, i); foreach (int d in dyes) if (m.HasProperty(d)) { var c = m.GetColor(d); work.SetColor(d, new Color(c.r * k, c.g * k, c.b * k, c.a)); } x.SetPropertyBlock(work, i); }
        }
        private static void Fade(Bit b, float dt, float to) { if (b.Dim == to) return; b.Dim = Mathf.MoveTowards(b.Dim, to, dt * 3); Paint(b.Skin, b.Dim); }

        // ---- 换成哪个更好 ----
        /// <summary>把游戏里装得上的配件挨个在另一把枪上试一遍，稳、快、远各挑一件最好的。每帧试两件，算过的记着。</summary>
        private async UniTask Weigh(Bit b)
        {
            int my = ++token; picks = null; Panel(); if (b?.Slot == null || calc == null) return; if (known.TryGetValue(b.Key, out var old)) { picks = old; Panel(); return; } var cal = calc; var slot = Ghost.Find(cal.Gun, b.Key); if (slot == null) return; var others = Ghost.Others(cal.Gun); int now = slot.Content != null ? slot.Content.TypeID : 0; var was = Ghost.Reader(cal.Gun); var best = new (int type, float score, List<Shift> shifts, double price)[Goal.All.Length]; int n = 0;
            foreach (var p in ItemAssetsCollection.Instance.entries.Select(e => e.prefab).Where(p => p != null && p.TypeID != now && p.Icon != null && p.Icon.name != "cross" && p.Value > 0 && !p.DisplayName.StartsWith("*") && !p.Stackable && p.Modifiers != null && p.Tags.Check(slot.requireTags, slot.excludeTags)).ToList())
            {
                var part = Ghost.Fresh(p.TypeID); if (part == null) continue; if (cal.Put(b.Key, part, out var off)) { var s = Reading.Compare(was, Ghost.Reader(cal.Gun), others); double price = Price.Of(part); for (int g = 0; g < best.Length; g++) { float k = Goal.All[g].Score(s); if (k > 0.01f && (k > best[g].score + 0.001f)) best[g] = (p.TypeID, k, s, price); } if (off != null) cal.Put(b.Key, off, out _); else cal.Put(b.Key, null, out _); }
                if (!part.IsBeingDestroyed) { part.AgentUtilities.ReleaseActiveAgent(); part.DestroyTree(); } if (++n % 2 == 0) { await UniTask.Yield(); if (dead || cal != calc) return; if (my != token) return; }
            }
            var sale = Bill.OnSale(); var l = new List<Pick>(); for (int g = 0; g < best.Length; g++)
            {
                var x = best[g]; if (x.type == 0) continue; var goal = Ui.L(new[] { "最稳", "最快", "打得最远" }[g], new[] { "Steadiest", "Fastest", "Longest reach" }[g]); var had = l.FirstOrDefault(q => q.Type == x.type); if (had != null) { had.Goals.Add(goal); continue; }
                bool mine = ItemUtilities.FindAllBelongsToPlayer(i => i != null && i.TypeID == x.type).Count > 0; string from = mine ? Ui.L("你有一件", "You own one") : sale.TryGetValue(x.type, out var o) ? o.shop.DisplayName + " " + o.price.ToString("N0") : Bazaar.There ? Ui.L("交易行约 ", "Market ~") + x.price.ToString("N0") : Ui.L("现在买不到", "Not for sale now"); long cost = mine ? 0 : Deal.Quote(x.type); if (cost < 0 && !mine && sale.TryGetValue(x.type, out var o2)) cost = o2.price; if (!mine && cost >= 0) from = Ui.L("现价 ", "Now ") + cost.ToString("N0"); if (!mine && cost < 0) from = ""; var pick = new Pick { Type = x.type, Cost = cost, Name = ItemAssetsCollection.GetMetaData(x.type).DisplayName, Mine = mine, From = from, Why = string.Join("　", Reading.Top(Goal.All[g].First(x.shifts), 3).Select(s => s.Trait.Brief(Zh) + " <color=#" + (s.Better ? "5FE0A0" : "F0A070") + ">" + Reading.Change(s) + "</color>")) }; pick.Goals.Add(goal); l.Add(pick);
            }
            known[b.Key] = l; if (my == token) { picks = l; Panel(); }
        }
        private static bool Zh => Ui.L("1", "0") == "1";
        /// <summary>点一下：去交易行，停在这一件上。</summary>
        private void Visit(int i) { if (picks == null || i < 0 || i >= picks.Count) return; var p = picks[i]; var gun = Real; if (gun == null || !Bazaar.There) return; Air.Play("home", 0.3f, 1, false, true); room.Out(() => Bazaar.Go(gun.TypeID, p.Type)); }
        /// <summary>按住：买下来装到真枪上。先成交再装，买到的一定在背包或仓库里；换下来的放回新件腾出的格子。价钱比写着的高就不买。</summary>
        private async UniTask Get(int i)
        {
            if (busy || buying || picks == null || i < 0 || i >= picks.Count) return; var p = picks[i]; var gun = Real; var key = Now?.Key; if (gun == null || key == null) return; if (!p.Mine && p.Cost < 0) { Say(Ui.L("现在买不到", "Not for sale now"), false); return; } buying = true; try
            {
                string why = p.Mine ? null : await Deal.Buy(p.Type, p.Cost, () => dead || gun.IsBeingDestroyed); if (dead || gun == null || gun.IsBeingDestroyed) return; var part = ItemUtilities.FindAllBelongsToPlayer(x => x != null && x.TypeID == p.Type && x.InInventory != null && (x.Slots == null || x.Slots.All(q => q.Content == null))).FirstOrDefault(); if (part == null) { Say(why ?? Ui.L("没拿到这件，钱没有扣", "Couldn't get it, you weren't charged"), false); return; }
                if (!p.Mine && why != null && !why.StartsWith(Ui.L("背包满", "Bag is full"))) { Say(why, false); return; } if (!Fit.Install(gun, key, part, out _)) { Say(p.Mine ? Ui.L("这件装不上", "It doesn't fit") : Ui.L("买到了，但没装上，东西在背包或仓库里", "Bought, but it didn't fit. It's in your bag or stash"), false); return; }
                Say(p.Mine ? Ui.L("装好了，没花钱", "Fitted, no cost") : Ui.L("装好了，花了 ", "Fitted for ") + p.Cost.ToString("N0"), true); Air.Play("home", 0.5f, 0.8f, false, true); known.Clear(); keepKey = key; await UniTask.Yield(); if (!dead) await Load();
            }
            catch (Exception e) { Debug.LogError("[Trophy] 买下装上 " + e); Say(Ui.L("没办成", "That didn't work"), false); }
            finally { buying = false; }
        }
        private bool buying; private float sayAt = -9; private string sayWhat; private bool sayGood; private void Say(string s, bool good) { sayWhat = s; sayGood = good; sayAt = Time.unscaledTime; Panel(); }

        // ---- 右边的说明 ----
        private RectTransform panel, tags; private CanvasGroup face; private TextMeshProUGUI name1, say, now1, head; private readonly List<(RectTransform r, Image bg, TextMeshProUGUI goal, TextMeshProUGUI name, TextMeshProUGUI why, TextMeshProUGUI from, Image bar, TextMeshProUGUI act)> rows = new List<(RectTransform, Image, TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI, Image, TextMeshProUGUI)>(); private static readonly Color Tile = new Color(1, 1, 1, 0.02f), TileOn = new Color(1, 1, 1, 0.07f);
        private void Make()
        {
            tags = Ui.Node("tags", room.Screen); tags.Fill(); tags.gameObject.AddComponent<CanvasGroup>().alpha = 0; var g = Ui.Glass("part", room.Screen, 0.55f, 20); panel = g.rectTransform; panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1, 0.5f); panel.anchoredPosition = new Vector2(-56, 20); panel.sizeDelta = new Vector2(480, 640); face = panel.gameObject.AddComponent<CanvasGroup>(); face.alpha = 0;
            name1 = Ui.Label("n", panel, "", 34, Ui.Text); name1.fontStyle = FontStyles.Bold; name1.rectTransform.At(28, 24, 424, 46); say = Ui.Label("s", panel, "", 20, Ui.Text); say.enableWordWrapping = true; say.lineSpacing = 6; say.rectTransform.At(28, 78, 424, 84); now1 = Ui.Label("w", panel, "", 20, Ui.Dim); now1.enableWordWrapping = true; now1.rectTransform.At(28, 168, 424, 56); head = Ui.Label("h", panel, "", 20, Ui.Text); head.fontStyle = FontStyles.Bold; head.rectTransform.At(28, 232, 424, 30);
            for (int i = 0; i < 3; i++) { var bg = Ui.Img("row", panel, Tile).Rounded(14); var r = bg.rectTransform; r.At(20, 270 + i * 142, 440, 132); var bar = Ui.Img("bar", r, new Color(0.12f, 0.62f, 0.42f, 0.5f)).Rounded(14); bar.rectTransform.At(0, 0, 0, 132); var act = Ui.Label("a", r, "", 18, Ui.Text); act.rectTransform.At(16, 100, 408, 26); var goal = Ui.Label("g", r, "", 17, Ui.Green); goal.rectTransform.At(16, 10, 230, 26); var from = Ui.Label("f", r, "", 17, Ui.Dim, TextAlignmentOptions.TopRight); from.rectTransform.At(180, 10, 244, 26); var nm = Ui.Label("n", r, "", 22, Ui.Text); nm.overflowMode = TextOverflowModes.Ellipsis; nm.rectTransform.At(16, 36, 408, 34); var why = Ui.Label("y", r, "", 18, Ui.Dim); why.overflowMode = TextOverflowModes.Ellipsis; why.rectTransform.At(16, 70, 408, 30); rows.Add((r, bg, goal, nm, why, from, bar, act)); }
        }
        private void Panel()
        {
            var b = Now; if (panel == null || b == null) return; name1.text = b.Name; say.text = Ui.L(b.SayZh, b.SayEn); bool slot = b.Slot != null; now1.text = !slot ? Ui.L("枪自带的，不能单独换", "Part of the gun, can't be swapped") : b.Slot.Content != null ? Ui.L("现在装的：", "Fitted: ") + "<color=#DBE5E5>" + b.Slot.Content.DisplayName + "</color>" : Ui.L("现在用的是原装，还没换过", "Using the factory part"); if (slot && b.Slot.Content == null && b.T.name == "empty" && !b.Built) now1.text = Ui.L("现在空着", "Empty now");
            if (Time.unscaledTime < sayAt + 5) { now1.text = "<color=#" + (sayGood ? "5FE0A0" : "F0A070") + ">" + sayWhat + "</color>"; } head.text = !slot ? "" : picks == null ? Ui.L("正在一件件试……", "Trying every part…") : picks.Count == 0 ? Ui.L("现在这样就是最好的", "Nothing beats what you have") : Ui.L("换成哪个更好", "What would be better"); for (int i = 0; i < rows.Count; i++) { bool show = slot && picks != null && i < picks.Count; rows[i].r.gameObject.SetActive(show); if (!show) continue; var p = picks[i]; rows[i].goal.text = (i + 1) + "　" + string.Join(Ui.L("、", ", "), p.Goals); rows[i].name.text = p.Name; rows[i].why.text = p.Why; rows[i].from.text = p.From; long lack = p.Mine ? 0 : p.Cost - (Duckov.Economy.EconomyManager.Money + Duckov.Economy.EconomyManager.Cash); rows[i].act.text = p.Mine ? Ui.L($"按住 {i + 1}：装上，不花钱", $"Hold {i + 1}: fit it, free") : p.Cost < 0 ? Ui.L("现在买不到", "Not for sale now") : lack > 0 ? Ui.L($"钱不够，还差 {lack:N0}", $"{lack:N0} short") : Ui.L($"按住 {i + 1}：花 {p.Cost:N0} 买下并装上", $"Hold {i + 1}: buy for {p.Cost:N0} and fit"); rows[i].act.color = p.Mine || p.Cost >= 0 && lack <= 0 ? Ui.Text : Ui.Dim; } int n = slot && picks != null ? picks.Count : 0; panel.sizeDelta = new Vector2(480, !slot ? 226 : 276 + n * 142 + (n > 0 ? 6 : 0));
        }
        private void Select(int i) { if (bits.Count == 0 || i < -1) return; on = (i + bits.Count) % bits.Count; Weigh(Now).Forget(); }
        private void Tag(Bit b)
        {
            bool slot = b.Slot != null; b.Back = Ui.Img("tag", tags, new Color(0.05f, 0.055f, 0.06f, slot ? 0.72f : 0.4f)).Rounded(slot ? 13 : 10); b.Pill = b.Back.rectTransform; b.Pill.anchorMin = b.Pill.anchorMax = Vector2.zero; b.Pill.pivot = new Vector2(0.5f, 0.5f); b.Word = Ui.Label("t", b.Pill, b.Name + (slot ? "　<color=#8FA1A4>" + (b.Slot.Content != null ? b.Slot.Content.DisplayName : b.T.name == "empty" && !b.Built ? Ui.L("空着", "empty") : Ui.L("原装", "factory")) + "</color>" : ""), slot ? 18 : 15, slot ? Ui.Text : Ui.Dim, TextAlignmentOptions.Center); b.Word.rectTransform.Fill(); b.Pill.sizeDelta = new Vector2(b.Word.preferredWidth + (slot ? 28 : 18), slot ? 34 : 25);
        }

        // ---- 每帧 ----
        public override void Tick(float dt, float near)
        {
            if (dead || guns.Count == 0) return; bool look = near > 0.35f; show = Mathf.MoveTowards(show, near > 0.75f && ready ? 1 : 0, dt * 4); float dark = Mathf.SmoothStep(0, 1, near * 1.3f); shade.color = new Color(0.035f, 0.028f, 0.022f, 0.7f * dark); room.Blur(near > 0.25f ? dark : 0, Far); if (panel == null && look) { Make(); Panel(); } if (panel != null) { side = Mathf.MoveTowards(side, Now != null ? 1 : 0, dt * 5); face.alpha = show * side; At = Up + new Vector3(Mathf.Lerp(0.02f, 0.5f, Mathf.SmoothStep(0, 1, side)), 0.02f, 0); tags.GetComponent<CanvasGroup>().alpha = show; } if (Skins.Here && !look && !busy && Real != null && Skins.Worn(Real.TypeID) != worn) { known.Clear(); Load().Forget(); }
            sway += dt; float k = Mathf.SmoothStep(0, 1, near); pivot.localPosition = Vector3.Lerp(Rest + Vector3.right * shift, Up + Vector3.right * shift, k); pivot.localRotation = Quaternion.Euler(0, 90 + (Calm.On ? 0 : Mathf.Sin(sway * 0.5f) * 3.5f * k), 0); pivot.localScale = Vector3.one * Mathf.Lerp(1.1f, scale, k); if (!ready || agent == null) return; bool open = look && apart; var cam = GameCamera.Instance != null ? GameCamera.Instance.renderCamera : null; float ui = room.Scale;
            shell = Mathf.MoveTowards(shell, Now != null && open ? 0.62f : 1, dt * 2.5f); Paint(body1, shell);
            foreach (var b in bits)
            {
                if (b.T == null) continue; if (open) b.Wait2 += dt; else b.Wait2 = 0; bool go = open && b.Wait2 > b.Wait + 0.15f; if (go != b.S.To > 0.5f) { b.S.To = go ? 1 : 0; if (b.Slot != null || go) Air.Play(go ? "part" : "home", 0.1f, 0.9f + b.Wait * 0.5f, false, true); } b.S.Step(dt); b.Pull = Mathf.MoveTowards(b.Pull, b == Now && open ? 1 : 0, dt * 3.2f); b.Near = Mathf.MoveTowards(b.Near, (b == Now || b == hover) && open ? 1 : 0, dt * 5); float pull = Mathf.SmoothStep(0, 1, b.Pull), away = Now != null && open ? 1 - pull : 0;
                var bob = Calm.On ? Vector3.zero : new Vector3(0, Mathf.Sin(sway * 1.1f + b.Phase), Mathf.Sin(sway * 0.8f + b.Phase * 1.3f) * 0.5f) * 0.009f * b.S.X; bool inner = b.T.parent != null && bits.Any(p => p != b && b.T.IsChildOf(p.T)); b.T.localRotation = b.Turn; b.T.localPosition = b.Home + b.T.parent.InverseTransformVector(agent.transform.TransformVector(b.Off * b.S.X + bob + Vector3.right * (0.3f * pull - (inner ? 0 : 0.1f * away))));
                if (pull > 0 && !Calm.On) b.T.RotateAround(b.Mid.position, Vector3.up, pull * (34 + Mathf.Sin(sway * 0.9f) * 9)); Fade(b, dt, b == Now || Now == null || !open || inner && bits.Any(p => p == Now && b.T.IsChildOf(p.T)) || Now != null && Now.T.IsChildOf(b.T) ? 1 : 0.38f);
                bool spark = b.Near > 0.01f && b.S.X > 0.4f; if (b.Spark.gameObject.activeSelf != spark) b.Spark.gameObject.SetActive(spark); if (spark) { b.Spark.transform.localPosition = room.Land.InverseTransformPoint(agent.transform.TransformPoint(b.From + Vector3.right * 0.09f)); b.Spark.color = new Color(1, 0.84f, 0.52f, b.Near * (0.5f + 0.3f * Mathf.Sin(sway * 5))); }
                if (tags == null) continue; if (b.Pill == null) Tag(b); if (cam == null) continue; var s = cam.WorldToScreenPoint(b.Mid.position); bool below = b.Off.y < -0.015f; var edge = cam.WorldToScreenPoint(b.Mid.position + Vector3.up * b.Tall * pivot.localScale.y); float gap = (edge.y - s.y) / ui + (b.Slot != null ? 26 : 18); b.Pill.anchoredPosition = new Vector2(s.x, s.y) / ui + new Vector2(0, below ? -gap : gap); bool sel = b == Now; b.Back.color = sel ? new Color(0.12f, 0.5f, 0.36f, 0.95f) : new Color(0.05f, 0.055f, 0.06f, b.Slot != null ? 0.72f : 0.4f); b.Pill.gameObject.SetActive(b.S.X > 0.4f && (b.Slot != null || sel || b == hover)); /* 小零件平时不写名字 */ if (sel) b.Pill.SetAsLastSibling();
            }
            if (near > 0.9f && tags != null && !GameManager.Paused) Mouse1(ui);
        }
        private bool mouse, spent; private int holding = -1; private float held1, downAt; /* 卡顿时按住也可能只隔两帧，所以轻点看真实时间，成交看逐帧累计，两头都不够就什么都不做 */ private void Mouse1(float ui)
        {
            var kb = Keyboard.current; var g = Gamepad.current; var m = Mouse.current; Vector2 at1 = m != null ? m.position.ReadValue() : new Vector2(-9, -9); if (m != null && m.delta.ReadValue().sqrMagnitude > 0) { Cursor.visible = true; mouse = true; } int over = -1; for (int i = 0; i < rows.Count; i++) { bool hit = mouse && rows[i].r.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rows[i].r, at1, null); rows[i].bg.color = hit ? TileOn : Tile; if (hit) over = i; }
            int press = -1; if (kb != null) for (int i = 0; i < 3; i++) if (kb[(Key)((int)Key.Digit1 + i)].isPressed) press = i; if (g != null && g.buttonNorth.isPressed) press = 0; if (over >= 0 && m.leftButton.isPressed) press = over; if (spent) { if (press < 0) spent = false; press = -1; holding = -1; held1 = 0; } /* 成交以后要先松手，再按才算新的一次 */ if (press >= 0 && (picks == null || press >= picks.Count)) press = -1;
            // 按住满 0.8 秒成交；不到就松手，当作点了一下，去交易行看看
            if (press != holding) { if (holding >= 0 && press < 0 && held1 < 0.3f && Time.unscaledTime - downAt < 0.3f) { int k = holding; holding = -1; held1 = 0; Visit(k); return; } holding = press; held1 = 0; downAt = Time.unscaledTime; } else if (press >= 0 && !buying) { held1 += Mathf.Min(Time.unscaledDeltaTime, 0.25f); if (held1 >= 0.8f) { spent = true; Get(press).Forget(); } } for (int i = 0; i < rows.Count; i++) rows[i].bar.rectTransform.sizeDelta = new Vector2(i == holding && !spent ? 440 * Mathf.Clamp01((held1 - 0.12f) / 0.68f) : 0, 132); if (Time.unscaledTime > sayAt + 5 && sayWhat != null) { sayWhat = null; Panel(); } if (m == null || !mouse || over >= 0) { hover = null; return; }
            Bit best = null; float far = 60 * ui; foreach (var b in bits) { if (b.Pill == null || b.S.X < 0.4f) continue; if (b.Pill.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(b.Pill, at1, null)) { best = b; break; } var s = GameCamera.Instance.renderCamera.WorldToScreenPoint(b.Mid.position); float d = Vector2.Distance(s, at1); if (d < far) { far = d; best = b; } } hover = best; if (best != null && m.leftButton.wasPressedThisFrame) { Select(bits.IndexOf(best)); Air.Play("part", 0.2f, 1, false, true); }
        }
        public override bool Slim => Real != null; public override string Title => Real == null ? Ui.L("拆枪桌", "Workbench") : Real.DisplayName; public override string Note => Real == null ? Ui.L("身上或仓库里有一把枪，就能在这里拆开看", "Own a gun and you can take it apart here") : Ui.L("照你的枪摆的一把，真枪没动", "A copy of your gun; the real one is untouched"); public override string Act => Real == null ? "" : apart ? Ui.L("装回去", "Put together") : Ui.L("拆开", "Take apart"); public override string Turn => Real == null ? "" : Ui.L("下一件", "next part"); public override string Other => guns.Count > 1 ? Ui.L("换一把枪", "another gun") : ""; public override string More => Real == null || !Bazaar.There ? "" : Ui.L("1 2 3 点一下去交易行", "1 2 3 tap for the market");
        public override void Use() { apart = !apart; if (!apart) on = -1; } public override void Next(int way) => Select(on < 0 ? way > 0 ? 0 : bits.Count - 1 : on + way); public override void Swap() { if (guns.Count < 2 || busy) return; at = (at + 1) % guns.Count; known.Clear(); Load().Forget(); }
        private void Clear() { token++; on = -1; hover = null; body1.Clear(); shell = 1; foreach (var b in bits) { if (b.Pill != null) UnityEngine.Object.Destroy(b.Pill.gameObject); if (b.Spark != null) UnityEngine.Object.Destroy(b.Spark.gameObject); } bits.Clear(); picks = null; agent = null; ghost?.Dispose(); calc?.Dispose(); ghost = calc = null; ready = false; }
        public override void Drop() { dead = true; Clear(); if (plain != null) UnityEngine.Object.Destroy(plain); }
    }
}
