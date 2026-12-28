using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Duckov.Utilities;
using Motion;
using ItemStatsSystem;
using Saves;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TacticalLootUI
{
    /// <summary>
    /// 主菜单的背景：把基地的环境场景叠进来，鸭子坐在自己屋里。只要看得见的东西，场景里的脚本在第一次运行之前就全部拆掉，不会碰存档。
    /// 任何一步出错就整个撤掉，回到原版背景。
    /// </summary>
    internal class MenuScene : MonoBehaviour
    {
        private const string Place = "Base_SceneV2"; public static MenuScene I { get; private set; }
        /// <summary>几点钟的光。小于 0 用真实时钟。</summary>
        public static float Hour = -1; public bool Ready { get; private set; } /// <summary>场景和鸭子都搭好了，等菜单露面。</summary>
        public bool Built { get; private set; } public string Info = ""; public bool Broken { get; private set; }
        public Vector3 Seat = new Vector3(-3.75f, 0, -85.1f), Eye = new Vector3(-5.6f, 1.05f, -88.1f), Aim = new Vector3(-4.85f, 0.86f, -85.1f); public float Fov = 37, Turn = 212;
        private readonly List<(Behaviour b, bool on)> hushed = new List<(Behaviour, bool)>(); private readonly List<GameObject> hidden = new List<GameObject>(); private Camera cam; private Vector3 oldAt; private Quaternion oldRot; private float oldFov; private Scene scene; private Light sun; private Volume look; private Transform duck, gun; private Animator anim; private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        private readonly List<Renderer> shut = new List<Renderer>(); private readonly List<(Light l, float power, Color c)> lamps = new List<(Light, float, Color)>(); private (AmbientMode mode, Color sky, Color eq, Color ground, SphericalHarmonicsL2 probe, bool fog, float power) before; private bool took;

        public static void Begin() { if (I != null) return; new GameObject("TacticalLootUI_MenuScene").AddComponent<MenuScene>(); }
        private void Awake() { I = this; born = Time.frameCount; SavesSystem.OnSetFile += Switch; StartCoroutine(Guard(Build())); }
        /// <summary>协程里抛出的错误接住，撤掉场景，回到原版背景。</summary>
        private IEnumerator Guard(IEnumerator run) { var stack = new Stack<IEnumerator>(); stack.Push(run); while (stack.Count > 0) { object now; long w0 = System.Diagnostics.Stopwatch.GetTimestamp(); try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } now = stack.Peek().Current; Took(step, w0); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 主菜单场景没搭好，用原版背景: " + e); Broken = true; Undo(); yield break; } if (now is IEnumerator deeper) { stack.Push(deeper); continue; } yield return now; } }

        private IEnumerator Build()
        {
            idle = true; var go = FindObjectOfType<Duckov.UI.MainMenu.ContinueButton>(true); var veils = go != null ? go.GetComponentsInParent<CanvasGroup>(true) : new CanvasGroup[0]; while (!MenuSkin.Showing || go != null && (!go.gameObject.activeInHierarchy || veils.Any(q => q != null && (q.alpha < 0.99f || !q.interactable)))) yield return null; for (float t = 0; t < 0.7f; t += Time.unscaledDeltaTime) yield return null; idle = false; // 等「继续」能点了、菜单滑完了再搭，不耽误进游戏
            var old = Application.backgroundLoadingPriority; Application.backgroundLoadingPriority = ThreadPriority.Low; SceneManager.sceneLoaded += Strip; AsyncOperation op; try { op = SceneManager.LoadSceneAsync(Place, LoadSceneMode.Additive); } catch { SceneManager.sceneLoaded -= Strip; throw; } if (op == null) { SceneManager.sceneLoaded -= Strip; throw new MissingMemberException("没有场景 " + Place); }
            while (!op.isDone) yield return null; SceneManager.sceneLoaded -= Strip; if (!scene.IsValid()) throw new MissingMemberException("场景没叠进来"); yield return null; yield return Clean();
            yield return Duck(); whole = true; yield return Dress(); Application.backgroundLoadingPriority = old; Built = true; idle = true; while (!MenuSkin.Showing) yield return null; yield return null; idle = false; Mark("亮出来"); yield return Wake(); Mark("接管"); /* 标题那一屏还用原版的 */ yield return null; step = "拍旧背景"; cam = Camera.main ?? FindObjectOfType<Camera>(); if (cam != null) yield return Veil(); step = "接管镜头和灯"; yield return Take(); Ready = true; if (veil != null) StartCoroutine(Lift1()); step = "声音"; UiSound.Ambient("room", 0.35f);
        }
        /// <summary>场景刚放进来、脚本的 Start 还没跑的那一刻：只留画面、灯和粒子。</summary>
        private void Strip(Scene s, LoadSceneMode _)
        {
            if (s.name != Place) return; long w0 = System.Diagnostics.Stopwatch.GetTimestamp(); scene = s; mark = Time.realtimeSinceStartup; var roots = s.GetRootGameObjects();
            foreach (var g in roots) if (g.activeSelf) { if (g.name != "Fowblocks" && g.name != "Spawners" && g.name != "GasZone" && g.name != "TestScene") asleep.Add(g); g.SetActive(false); } Took("收起整个场景", w0); Mark("拆脚本");
        }
        private readonly List<GameObject> asleep = new List<GameObject>();
        /// <summary>换过去之前才亮出来，免得没轮到它时灯和影子先拖慢原版菜单。看不见的灯先关掉，一帧最多亮四毫秒。</summary>
        private IEnumerator Wake()
        {
            foreach (var g in asleep) if (g != null) foreach (var l in g.GetComponentsInChildren<Light>(true)) { var q = l.transform.position; if (l.type == LightType.Directional || q.x < -16 || q.x > 7 || q.z > -50) l.enabled = false; else if (l.shadows != LightShadows.None && (q - Seat).magnitude > 4.5f) l.shadows = LightShadows.None; } yield return null;
            float t0 = Time.realtimeSinceStartup; foreach (var g in asleep) { if (g != null) g.SetActive(true); if (Time.realtimeSinceStartup - t0 > 0.004f) { yield return null; t0 = Time.realtimeSinceStartup; } } asleep.Clear();
        }
        /// <summary>脚本都已经关掉，不会再跑；慢慢拆，每帧最多四毫秒。被别人要求必须在的，等那个先拆。</summary>
        private IEnumerator Clean()
        {
            int cut = 0; for (int pass = 0; pass < 4; pass++) { bool left = false; float t0 = Time.realtimeSinceStartup; foreach (var g in scene.GetRootGameObjects()) { var all = g.GetComponentsInChildren<MonoBehaviour>(true); for (int i = all.Length - 1; i >= 0; i--) { var b = all[i]; if (b == null || Fine(b)) continue; b.GetComponents(near); bool wanted = false; foreach (var c in near) if (c != null && c != b && Needs(c.GetType(), b.GetType())) { wanted = true; break; } if (wanted) { left = true; continue; } DestroyImmediate(b); cut++; if (Time.realtimeSinceStartup - t0 > 0.004f) { yield return null; t0 = Time.realtimeSinceStartup; } } } if (!left) break; }
            step = "关碰撞和声音"; float t1 = Time.realtimeSinceStartup; foreach (var g in asleep) { if (g == null) continue; foreach (var b in g.GetComponentsInChildren<Component>(true)) { if (b is Collider c) c.enabled = false; else if (b is AudioSource || b is Camera || b is Canvas || b is MonoBehaviour m0 && !Fine(m0)) ((Behaviour)b).enabled = false; else if (b is Renderer r0 && r0.sharedMaterial != null && r0.sharedMaterial.name.StartsWith("BuildingGrid")) r0.enabled = false; if (Time.realtimeSinceStartup - t1 > 0.004f) { yield return null; t1 = Time.realtimeSinceStartup; } } }
            Info += " 拆掉脚本 " + cut;
        }
        private static readonly List<Component> near = new List<Component>(); private static readonly Dictionary<Type, RequireComponent[]> asks = new Dictionary<Type, RequireComponent[]>();
        private static bool Fine(MonoBehaviour b) { var n = b.GetType().Name; return b is UniversalAdditionalLightData || n.StartsWith("SodaPointLight") || b is Volume || n.StartsWith("ProbeVolume") || n.StartsWith("ftrace"); }
        private static bool Needs(Type who, Type what) { if (!asks.TryGetValue(who, out var a)) asks[who] = a = who.GetCustomAttributes(typeof(RequireComponent), true).Cast<RequireComponent>().ToArray(); foreach (var q in a) if (q.m_Type0 != null && q.m_Type0.IsAssignableFrom(what) || q.m_Type1 != null && q.m_Type1.IsAssignableFrom(what) || q.m_Type2 != null && q.m_Type2.IsAssignableFrom(what)) return true; return false; }

        /// <summary>原版的默认脸是空的（眼睛和嘴都是 0 号空零件），给它一张普通的脸；原版填了的不动。</summary>
        private static CustomFaceSettingData Plain(CustomFaceSettingData f, CustomFaceData d)
        {
            if (f.eyeID == 0 || f.eyeInfo.scale <= 0) { if (f.eyeID == 0) f.eyeID = d.Eyes.GetNextOrPrevPrefab(0, 1).id; f.eyeInfo = new CustomFacePartInfo { radius = 0.23f, height = -0.02f, scale = 0.8f, distanceAngle = 38, color = new Color(0.12f, 0.12f, 0.14f) }; }
            if (f.mouthID == 0 || f.mouthInfo.scale <= 0) { if (f.mouthID == 0) f.mouthID = d.Mouths.GetNextOrPrevPrefab(1, 1).id; /* 1 号是尖的像鸡，2 号才是扁扁的鸭嘴 */ f.mouthInfo = new CustomFacePartInfo { radius = 0.23f, height = -0.06f, scale = 0.7f, color = new Color(1, 0.53f, 0.4f) }; }
            return f;
        }
        // ---- 鸭子：存档里的脸、装备和手上的枪；读不到就用默认的 ----
        private IEnumerator Duck()
        {
            Mark("-"); var stage = new GameObject("duck"); SceneManager.MoveGameObjectToScene(stage, scene); duck = stage.transform; duck.position = Seat + Vector3.up * 0.02f; duck.rotation = Quaternion.Euler(0, Turn, 0);
            var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(duck, false); var make = InstantiateAsync(GameplayDataSettings.Prefabs.DefaultCharacterModel, box.transform); while (!make.isDone) yield return null; var m = make.Result[0]; Mark("-"); Mark("鸭子模型"); yield return null; m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity; Mark("-"); var old = SavesSystem.IsOldGame();
            try { var face = SavesSystem.Load<CustomFaceSettingData>("CustomFace_MainCharacter"); if (!face.savedSetting) { var d = GameplayDataSettings.CustomFaceData; face = d.DefaultPreset.settings; Info += $" 默认脸 眼{face.eyeID}×{face.eyeInfo.scale:0.##} 眉{face.eyebrowID}×{face.eyebrowInfo.scale:0.##} 嘴{face.mouthID}×{face.mouthInfo.scale:0.##}"; face = Plain(face, d); Info += $" 换成 眼{face.eyeID} 嘴{face.mouthID}"; } m.SetFaceFromData(face); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 主菜单的脸 " + e.Message); }
            Mark("脸"); yield return null;
            if (old)
            {
                // 物品表第一次读很慢，先在后台读好；再只搬身上看得见的那几件，一帧一件，背包里的不碰
                var warm = Resources.LoadAsync<ItemAssetsCollection>("ItemAssetsCollection"); while (!warm.isDone) yield return null; Mark("物品表"); step = "物品表第一次用"; yield return Shelf(warm.asset as ItemAssetsCollection); yield return null; ItemStatsSystem.Data.ItemTreeData all = null; try { all = SavesSystem.Load<ItemStatsSystem.Data.ItemTreeData>("Item/", LevelManager.MainCharacterItemSaveKey); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 主菜单的装备读不出来，用默认鸭子 " + e.Message); } var root = all?.RootData; Mark("读存档"); bool hair = true, armed = false;
                if (root != null) foreach (var key in new[] { "PrimaryWeapon", "SecondaryWeapon", "Armor", "Helmat", "FaceMask", "Backpack" })
                {
                    var arm = key.EndsWith("Weapon"); if (arm && armed) continue; var pair = root.slotContents.Find(q => q.slot == key); if (pair == null) continue; var part = Branch(all, pair.instanceID); if (part == null) continue; step = key + " 物品"; var set = new Dictionary<int, Item>(); foreach (var e in part.entries) { var mold = ItemAssetsCollection.GetPrefab(e.typeID); if (mold == null) continue; var made1 = InstantiateAsync(mold); while (!made1.isDone) yield return null; var one = made1.Result[0]; if (one != null) { one.gameObject.SetActive(false); set[e.instanceID] = one; } yield return null; } if (!set.TryGetValue(pair.instanceID, out var it)) { foreach (var x in set.Values) Destroy(x.gameObject); continue; } step = key + " 装配件"; foreach (var e in part.entries) if (set.TryGetValue(e.instanceID, out var host) && host.Slots != null) foreach (var c in e.slotContents) if (set.TryGetValue(c.instanceID, out var child)) { try { host.Slots[c.slot]?.Plug(child, out _); } catch (Exception ex) { Debug.LogWarning("[TacticalLootUI] 主菜单的配件 " + ex.Message); } } yield return null; 
                    Transform at = arm ? m.RightHandSocket : key == "Armor" ? m.ArmorSocket : key == "Backpack" ? m.BackpackSocket : key == "Helmat" ? m.HelmatSocket : m.FaceMaskSocket; if (!arm && (key == "Helmat" || key == "FaceMask") && !it.Constants.GetBool("ShowHair".GetHashCode(), key == "FaceMask")) hair = false;
                    step = key + " 模型"; Transform g = null; if (it.ItemGraphic != null && at != null) { var born1 = InstantiateAsync(it.ItemGraphic, at); while (!born1.isDone) yield return null; var made = born1.Result[0]; made.transform.localPosition = Vector3.zero; made.transform.localRotation = Quaternion.identity; made.transform.localScale = Vector3.one; yield return null; step = key + " 配件模型"; try { made.Setup(it); } catch (Exception ex) { Debug.LogWarning("[TacticalLootUI] 主菜单的装备 " + it.TypeID + " " + ex.Message); } g = made.transform; } if (arm && g != null) { armed = true; gun = g; gun.name = "MenuGun"; Gun = it.TypeID; Info += " 枪 " + it.DisplayName; } if (key == "Helmat") helmet = g; else if (key == "Backpack") pack = g; yield return null; step = key + " 收尾"; foreach (var x in set.Values) if (x != null) Destroy(x.gameObject); Mark(key); yield return null;
                }
                if (!hair && m.CustomFace != null && m.CustomFace.hairSocket != null) m.CustomFace.hairSocket.gameObject.SetActive(false);
            }
            Mark("穿戴"); yield return null; var body = m.transform; step = "清鸭子脚本"; float t2 = Time.realtimeSinceStartup; for (int pass = 0; pass < 4; pass++) foreach (var c in body.GetComponentsInChildren<Component>(true).Reverse()) { if (Time.realtimeSinceStartup - t2 > 0.004f) { yield return null; t2 = Time.realtimeSinceStartup; } if (c != null && !(c is Transform) && !(c is MeshRenderer) && !(c is SkinnedMeshRenderer) && !(c is MeshFilter) && !(c is Animator)) DestroyImmediate(c); }
            body.SetParent(duck, false); body.gameObject.SetActive(true); Destroy(box); foreach (var r in body.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.On; r.renderingLayerMask = uint.MaxValue; if (r is SkinnedMeshRenderer k) k.updateWhenOffscreen = true; }
            anim = body.GetComponentInChildren<Animator>(true); if (anim != null) { anim.applyRootMotion = false; anim.updateMode = AnimatorUpdateMode.UnscaledTime; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; } foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            Mark("清脚本"); yield return null; Mark("-"); Sit(); Rag(); Mark("凳子");
        }
        /// <summary>
        /// 物品表读好了直接交给游戏。游戏自己第一次用时会再同步读一遍，逼着引擎把排队的载入一口气做完，要卡二十毫秒。
        /// 编号索引也分几帧建好再放进去；字段对不上就让它照原来的办法来。
        /// </summary>
        private static IEnumerator Shelf(ItemAssetsCollection all)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static; var have = typeof(ItemAssetsCollection).GetField("instanceCache", any); var index = typeof(ItemAssetsCollection).GetField("dic", any);
            if (all == null || have == null || index == null || index.FieldType != typeof(Dictionary<int, ItemAssetsCollection.Entry>)) { ItemAssetsCollection.GetPrefab(1); yield break; }
            if (index.GetValue(all) == null) { var d = new Dictionary<int, ItemAssetsCollection.Entry>(all.entries.Count); float t0 = Time.realtimeSinceStartup; for (int i = 0; i < all.entries.Count; i++) { var e = all.entries[i]; if (e != null) d[e.typeID] = e; if (Time.realtimeSinceStartup - t0 > 0.003f) { yield return null; t0 = Time.realtimeSinceStartup; } } if (index.GetValue(all) == null) index.SetValue(all, d); }
            if (!(have.GetValue(null) as ItemAssetsCollection)) have.SetValue(null, all);
        }
        private float mark; /// <summary>记下每一步花了多少毫秒，查卡顿用。</summary>
        private readonly Dictionary<string, float> cost = new Dictionary<string, float>(); private void Took(string what, long from) { float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000f / System.Diagnostics.Stopwatch.Frequency; if (!cost.TryGetValue(what, out var o) || ms > o) cost[what] = ms; }
        /// <summary>每一步自己在主线程上最长一口气干了多少毫秒，从长到短。和电脑忙不忙关系不大。</summary>
        public string Steps => string.Join("，", cost.OrderByDescending(p => p.Value).Take(8).Select(p => $"{p.Key} {p.Value:0.0}ms")); public float Longest => cost.Count > 0 ? cost.Values.Max() : 0;
        private string step = "开始", slow = ""; private float worst; /// <summary>搭的过程里超过 40 毫秒的帧，记下卡在哪一步。</summary>
        public string Slow => $"最慢 {worst * 1000:0}ms{slow}"; private bool idle; private void Update() { if (Ready || idle) return; float d = Time.unscaledDeltaTime; if (Time.frameCount > born + 1) { worst = Mathf.Max(worst, d); if (d > 0.04f) slow += $" [{step}后 {d * 1000:0}ms]"; } } private int born;
        private void Mark(string what) { if (what != "-") step = what; float now = Time.realtimeSinceStartup; if (mark > 0 && now - mark > 0.004f) Info += $" {what} {(now - mark) * 1000:0}ms"; mark = now; }
        /// <summary>手上那把枪的物品编号，没有就是 0。</summary>
        public int Gun { get; private set; }
        /// <summary>从整棵物品树里剪出一件和它身上的配件，弹匣里的子弹这类不要。</summary>
        private static ItemStatsSystem.Data.ItemTreeData Branch(ItemStatsSystem.Data.ItemTreeData all, int id) { var o = new ItemStatsSystem.Data.ItemTreeData { rootInstanceID = id }; var todo = new Queue<int>(); todo.Enqueue(id); while (todo.Count > 0 && o.entries.Count < 24) { int n = todo.Dequeue(); var e = all.entries.Find(q => q.instanceID == n); if (e == null) continue; o.entries.Add(new ItemStatsSystem.Data.ItemTreeData.DataEntry { instanceID = e.instanceID, typeID = e.typeID, variables = e.variables, slotContents = e.slotContents }); foreach (var c in e.slotContents) todo.Enqueue(c.instanceID); } return o.entries.Count > 0 ? o : null; }
        /// <summary>从屋里搬一张凳子给它坐。</summary>
        private void Sit() { var src = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true)).FirstOrDefault(r => r.name.StartsWith("Prfb_Indoors_Stool_02")); if (src == null || src.isPartOfStaticBatch) { Info += " 没有凳子"; return; } var c = chair = Instantiate(src.gameObject); SceneManager.MoveGameObjectToScene(c, scene); c.transform.rotation = Quaternion.Euler(0, Turn + 12, 0); c.transform.position = Seat; var b = c.GetComponent<MeshRenderer>().bounds; c.transform.position += new Vector3(Seat.x - b.center.x, Seat.y - b.min.y, Seat.z - b.center.z); stool = b.size.y; }
        private float stool;

        // ---- 接管镜头和灯 ----
        private IEnumerator Take()
        {
            if (cam == null) throw new MissingMemberException("主菜单里没有相机"); var t = cam.transform; oldAt = t.position; oldRot = t.rotation; oldFov = cam.fieldOfView; var home = SceneManager.GetActiveScene();
            foreach (var b in cam.GetComponentsInParent<Behaviour>(true).Concat(FindObjectsOfType<MainMenuCamera>())) if (b != null && (b.GetType().Name == "CinemachineBrain" || b is MainMenuCamera)) { hushed.Add((b, b.enabled)); b.enabled = false; }
            yield return null; foreach (var l in FindObjectsOfType<Light>()) if (l.gameObject.scene == home) { hushed.Add((l, l.enabled)); l.enabled = false; } foreach (var v in FindObjectsOfType<Volume>()) if (v.gameObject.scene == home) { hushed.Add((v, v.enabled)); v.enabled = false; } foreach (var v in FindObjectsOfType<Terrain>()) if (v.gameObject.scene == home) { hushed.Add((v, v.enabled)); v.enabled = false; }
            yield return null; foreach (var g in home.GetRootGameObjects()) foreach (var x in g.GetComponentsInChildren<Renderer>()) if (x.enabled) { x.enabled = false; shut.Add(x); } // 原版的机械臂、标题字
            yield return null; before = (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.ambientProbe, RenderSettings.fog, RenderSettings.ambientIntensity); took = true;
            foreach (var l in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true))) { if (l.type == LightType.Directional) l.enabled = false; else if (l.enabled) lamps.Add((l, l.intensity, l.color)); }
            foreach (var x in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true))) { var b = x.bounds; if (b.min.x > 9 || b.max.x < -18 || b.min.z > -44) x.enabled = false; else if (b.center.z > -79) x.shadowCastingMode = ShadowCastingMode.Off; } // 门外看得见的留着，别的不画
            yield return null; var s = new GameObject("sun"); SceneManager.MoveGameObjectToScene(s, scene); sun = s.AddComponent<Light>(); sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; s.AddComponent<UniversalAdditionalLightData>(); RenderSettings.sun = sun; RenderSettings.fog = false; RenderSettings.ambientMode = AmbientMode.Flat;
            yield return null; step = "调色"; var v0 = new GameObject("look"); SceneManager.MoveGameObjectToScene(v0, scene); look = v0.AddComponent<Volume>(); look.isGlobal = true; look.priority = 500; var p = look.profile = ScriptableObject.CreateInstance<VolumeProfile>(); var tone = p.Add<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES); var bloom = p.Add<Bloom>(); bloom.threshold.Override(1f); bloom.intensity.Override(0.5f); bloom.scatter.Override(0.65f); var edge = p.Add<Vignette>(); edge.intensity.Override(0.3f); edge.smoothness.Override(0.6f); grade = p.Add<ColorAdjustments>(); var far = p.Add<DepthOfField>(); far.mode.Override(DepthOfFieldMode.Gaussian); far.gaussianStart.Override(6f); far.gaussianEnd.Override(22f); far.gaussianMaxRadius.Override(1f);
            var extra = cam.GetUniversalAdditionalCameraData(); extra.renderPostProcessing = true; extra.volumeLayerMask = -1; cam.nearClipPlane = 0.05f; yield return null; step = "打光"; Light();
        }
        /// <summary>换背景之前先拍一张原来的盖在上面，慢慢化开。</summary>
        private IEnumerator Veil() { var box = FindObjectOfType<MenuSkin>(); if (box == null) yield break; old = new RenderTexture(Screen.width / 2, Screen.height / 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); var g = new GameObject("veilcam"); var c = g.AddComponent<Camera>(); c.CopyFrom(cam); c.targetTexture = old; c.depth = cam.depth - 1; var u = c.GetUniversalAdditionalCameraData(); u.renderPostProcessing = true; u.volumeLayerMask = cam.GetUniversalAdditionalCameraData().volumeLayerMask; g.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation); yield return new WaitForEndOfFrame(); Destroy(g); veil = Ui.Node("veil", box.transform).Fill().gameObject.AddComponent<UnityEngine.UI.RawImage>(); veil.raycastTarget = false; veil.texture = old; veil.transform.SetAsFirstSibling(); yield return null; }
        private IEnumerator Lift1() { yield return null; for (float a = 1; a > 0 && veil != null; a -= Mathf.Min(Time.unscaledDeltaTime, 0.05f) / 0.9f) { veil.color = new Color(1, 1, 1, a * a * (3 - 2 * a)); yield return null; } if (veil != null) Destroy(veil.gameObject); if (old != null) { old.Release(); Destroy(old); old = null; } }
        private UnityEngine.UI.RawImage veil; private RenderTexture old;
        private ColorAdjustments grade; private Color air;
        /// <summary>按钟点打光：早上从门外斜进来的暖白，中午亮，傍晚橙，夜里只剩屋里的灯。</summary>
        public void Light()
        {
            float h = Hour >= 0 ? Hour : (float)DateTime.Now.TimeOfDay.TotalHours; var at = new[] { 0f, 5.5f, 7.5f, 12f, 16.5f, 18.5f, 20.5f, 24f }; Color C(float r, float g, float b) => new Color(r, g, b); var tint = new[] { C(0.38f, 0.5f, 0.78f), C(0.5f, 0.58f, 0.8f), C(1, 0.82f, 0.6f), C(1, 0.96f, 0.88f), C(1, 0.86f, 0.64f), C(1, 0.55f, 0.32f), C(0.42f, 0.5f, 0.76f), C(0.38f, 0.5f, 0.78f) }; var power = new[] { 0.3f, 0.5f, 2.1f, 2.4f, 2.0f, 1.7f, 0.35f, 0.3f }; var film = new[] { C(0.62f, 0.76f, 1), C(0.74f, 0.85f, 1), C(1, 0.92f, 0.8f), C(1, 0.99f, 0.95f), C(1, 0.9f, 0.76f), C(1, 0.76f, 0.58f), C(0.7f, 0.8f, 1), C(0.62f, 0.76f, 1) }; var bright = new[] { -0.45f, -0.2f, 0.35f, 0.45f, 0.3f, 0.05f, -0.3f, -0.45f }; var lamp = new[] { 0.5f, 0.6f, 0.75f, 0.7f, 0.85f, 1.1f, 0.8f, 0.5f }; var fill = new[] { C(0.055f, 0.07f, 0.105f), C(0.08f, 0.095f, 0.13f), C(0.2f, 0.19f, 0.18f), C(0.25f, 0.25f, 0.24f), C(0.21f, 0.19f, 0.17f), C(0.16f, 0.115f, 0.11f), C(0.065f, 0.075f, 0.11f), C(0.055f, 0.07f, 0.105f) };
            int i = 0; while (i < at.Length - 2 && h >= at[i + 1]) i++; float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(at[i], at[i + 1], h)); sun.color = Color.Lerp(tint[i], tint[i + 1], k); sun.intensity = Mathf.Lerp(power[i], power[i + 1], k); RenderSettings.ambientLight = Color.Lerp(fill[i], fill[i + 1], k); grade.colorFilter.Override(Color.Lerp(film[i], film[i + 1], k)); grade.postExposure.Override(Mathf.Lerp(bright[i], bright[i + 1], k)); float on = Mathf.Lerp(lamp[i], lamp[i + 1], k); foreach (var (l, p0, _) in lamps) if (l != null) l.intensity = p0 * on; var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(RenderSettings.ambientLight); RenderSettings.ambientProbe = sh; air = RenderSettings.ambientLight; sun.transform.rotation = Quaternion.Euler(38, Mathf.Lerp(150, 215, Mathf.InverseLerp(6, 19, h)), 0);
        }

        private MenuDuck act; public MenuDuck Actor => act; private Vector2 lean; private float tick; private Transform rag;
        private void LateUpdate()
        {
            if (!Ready || pushing) { if (pushing) Walk(); return; } if (cam == null) return; float dt = Time.unscaledDeltaTime; if (Time.unscaledTime > tick) { tick = Time.unscaledTime + 20; Light(); } // 灯光跟着真实时钟慢慢变
            var m = Calm.On ? Vector2.zero : new Vector2(Mathf.Clamp(Input.mousePosition.x / Screen.width * 2 - 1, -1, 1), Mathf.Clamp(Input.mousePosition.y / Screen.height * 2 - 1, -1, 1)); lean = Vector2.Lerp(lean, m, 1 - Mathf.Exp(-Mathf.Min(dt, 0.05f) * 3.2f));
            var t = cam.transform; t.position = Eye + new Vector3(lean.x * 0.16f, lean.y * 0.07f, 0); t.LookAt(Aim + new Vector3(lean.x * 0.06f, lean.y * 0.03f, 0)); cam.fieldOfView = Fov; if (duck == null || !whole) return; duck.position = Seat + Vector3.up * Lift; duck.rotation = Quaternion.Euler(0, Turn, 0);
            if (act == null) { if (anim != null) { anim.SetInteger("VehicleType", 1); anim.SetInteger("HandState", 0); } act = new MenuDuck(duck, anim, bones, gun, cam) { Rag = rag, Skinned = skinned }; } act.Step(dt);
        }
        public float Lift = 0.2f; private bool skinned;
        public static void Hear() => I?.act?.Hear();

        // ---- 皮肤商城给的只读口子，没有就是素枪 ----
        private IEnumerator Dress()
        {
            var t = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "SkinShop")?.GetType("SkinShop.MenuLink"); if (t == null) yield break; bool Ask(string what, params object[] with) { try { return t.GetMethod(what)?.Invoke(null, with) is bool b && b; } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 主菜单的皮肤 " + (e.InnerException ?? e).Message); return false; } }
            yield return null; step = "套枪皮（皮肤商城）"; if (gun != null && Gun > 0) skinned = Ask("Gun", gun.gameObject, Gun); yield return null; step = "套头盔背包（皮肤商城）"; Ask("Gear", duck, helmet != null ? helmet.gameObject : null, pack != null ? pack.gameObject : null); yield return null; step = "收尾"; if (act != null) act.Skinned = skinned;
        }
        private Transform helmet, pack; private bool whole;
        /// <summary>换了存档槽位：换一只鸭子。</summary>
        private void Switch() { if (!Built || pushing || !scene.IsValid()) return; if (duck != null) Destroy(duck.gameObject); if (rag != null) Destroy(rag.gameObject); if (chair != null) Destroy(chair); act = null; whole = false; gun = helmet = pack = null; Gun = 0; skinned = false; bones.Clear(); duck = null; if (redo != null) StopCoroutine(redo); redo = StartCoroutine(Guard(Again())); }
        private Coroutine redo; private GameObject chair; private IEnumerator Again() { yield return Duck(); whole = true; yield return Dress(); }

        // ---- 点「继续」：镜头穿过门走进基地，读图期间一直在走 ----
        private bool pushing; private float walked; private Camera eye2; private RenderTexture film; private Vector3 from; private Quaternion fromRot;
        /// <summary>开始往门外走，返回镜头拍到的画面。没搭好就返回空，用原来的过场。</summary>
        public static Texture Leave()
        {
            var m = I; if (m == null || !m.Ready || m.cam == null || m.pushing || Calm.On) return null; m.film = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 }; var g = new GameObject("walker"); DontDestroyOnLoad(g); var c = m.eye2 = g.AddComponent<Camera>(); c.CopyFrom(m.cam); c.targetTexture = m.film; c.depth = -60; var u = c.GetUniversalAdditionalCameraData(); u.renderPostProcessing = true; u.volumeLayerMask = -1; u.antialiasing = m.cam.GetUniversalAdditionalCameraData().antialiasing; g.transform.SetPositionAndRotation(m.cam.transform.position, m.cam.transform.rotation); m.from = g.transform.position; m.fromRot = g.transform.rotation;
            DontDestroyOnLoad(m.gameObject); foreach (var x in m.scene.GetRootGameObjects()) { if (x.activeSelf) { DontDestroyOnLoad(x); m.kept.Add(x); } } m.pushing = true; m.hushed.Clear(); m.shut.Clear(); m.took = false; SceneLoader.onBeforeSetSceneActive += m.Hold; return m.film;
        }
        private readonly List<GameObject> kept = new List<GameObject>();
        private void Walk()
        {
            if (eye2 == null) return; walked += Mathf.Min(Time.unscaledDeltaTime, 0.05f); RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = air; RenderSettings.fog = false; if (sun != null) RenderSettings.sun = sun; // 幕布场景会把环境光换掉
            float a = Mathf.Clamp01(walked / 2.9f); a = a * a * (3 - 2 * a); var at = Vector3.Lerp(from, new Vector3(-5.02f, 1.22f, -83.9f + 1.5f * (1 - Mathf.Exp(-Mathf.Max(0, walked - 2.2f) / 4.5f))), a); // 先走到门前，读图时慢慢靠近；真基地好了由过场那边一口气推过去
            eye2.transform.SetPositionAndRotation(at, Quaternion.Slerp(fromRot, Quaternion.LookRotation(new Vector3(0, 0.02f, 1)), a)); eye2.fieldOfView = Mathf.Lerp(Fov, 44, a);
        }
        /// <summary>真基地马上要亮了：定住最后一帧，临时留着的屋子拆掉，不和真的叠在一起。</summary>
        private void Hold(SceneLoadingContext _) { SceneLoader.onBeforeSetSceneActive -= Hold; foreach (var g in kept) if (g != null) Destroy(g); kept.Clear(); if (eye2 != null) { eye2.targetTexture = null; Destroy(eye2.gameObject); } eye2 = null; Destroy(gameObject); }
        /// <summary>
        /// 真基地亮了：从门口那个机位出发，往后往上抬，转成游戏的俯视，再交还给游戏的镜头。
        /// 返回一个每帧调用的函数，走完返回假。拿不到游戏镜头就返回空。
        /// </summary>
        public static Func<bool> Rise()
        {
            var game = GameCamera.Instance != null ? GameCamera.Instance.renderCamera : null; if (game == null) return null; var g = new GameObject("TacticalLootUI_Rise"); var c = g.AddComponent<Camera>(); c.CopyFrom(game); c.targetTexture = null; c.depth = game.depth + 1; c.nearClipPlane = 0.05f; var u = c.GetUniversalAdditionalCameraData(); var v = game.GetUniversalAdditionalCameraData(); u.renderPostProcessing = v.renderPostProcessing; u.volumeLayerMask = v.volumeLayerMask; u.volumeTrigger = v.volumeTrigger; u.renderShadows = v.renderShadows; u.antialiasing = v.antialiasing;
            var p0 = new Vector3(-5.02f, 1.22f, -82.6f); var q0 = Quaternion.LookRotation(new Vector3(0, 0.02f, 1)); float f0 = 44, t = 0;
            return () =>
            {
                if (g == null) return false; if (game == null || t >= 1.5f || Duckov.UI.View.ActiveView != null) { Destroy(g); return false; } t += Mathf.Min(Time.unscaledDeltaTime, 0.05f); float k = Mathf.Clamp01(t / 1.5f); k = k * k * k * (k * (k * 6 - 15) + 10); var to = game.transform;
                // 按镜头对准的那一点来走：视角变窄的同时往后退，画面大小连贯
                var a0 = p0 + q0 * Vector3.forward * 3; var plane = new Plane(Vector3.up, new Vector3(0, 0.6f, 0)); var ray = new Ray(to.position, to.forward); var a1 = plane.Raycast(ray, out float far) ? ray.GetPoint(far) : to.position + to.forward * 20; float d1 = (a1 - to.position).magnitude, h0 = 3 * Mathf.Tan(f0 * 0.5f * Mathf.Deg2Rad), h1 = d1 * Mathf.Tan(game.fieldOfView * 0.5f * Mathf.Deg2Rad); float fov = Mathf.Lerp(f0, game.fieldOfView, k), h = Mathf.Lerp(h0, h1, k); var q = Quaternion.Slerp(q0, to.rotation, k); var aim = Vector3.Lerp(a0, a1, k); c.fieldOfView = fov; c.transform.SetPositionAndRotation(aim - q * Vector3.forward * (h / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad)), q); return true;
            };
        }
        /// <summary>那张画面用完了，由过场那边叫一声。</summary>
        public static void Done(Texture t) { if (t is RenderTexture r) { r.Release(); Destroy(r); } }
        private void Rag() { var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(g.GetComponent<Collider>()); g.name = "rag"; SceneManager.MoveGameObjectToScene(g, scene); g.transform.localScale = new Vector3(0.1f, 0.05f, 0.17f); var sh = Shader.Find("Universal Render Pipeline/Lit"); if (sh != null) { ragMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave }; ragMat.SetColor("_BaseColor", new Color(0.72f, 0.24f, 0.16f)); ragMat.SetFloat("_Smoothness", 0.05f); g.GetComponent<Renderer>().sharedMaterial = ragMat; } rag = g.transform; }
        private Material ragMat;

        public void Undo() { UiSound.Ambient("room", 0); SceneManager.sceneLoaded -= Strip; Built = false; Ready = false; foreach (var (b, on) in hushed) if (b != null) b.enabled = on; hushed.Clear(); foreach (var x in shut) if (x != null) x.enabled = true; shut.Clear(); if (took) { took = false; RenderSettings.ambientMode = before.mode; RenderSettings.ambientLight = before.sky; RenderSettings.ambientProbe = before.probe; RenderSettings.fog = before.fog; if (cam != null) { cam.transform.SetPositionAndRotation(oldAt, oldRot); cam.fieldOfView = oldFov; } } if (scene.IsValid() && scene.isLoaded && SceneManager.sceneCount > 1) SceneManager.UnloadSceneAsync(scene); if (veil != null) Destroy(veil.gameObject); }
        private void OnDestroy() { SceneManager.sceneLoaded -= Strip; SavesSystem.OnSetFile -= Switch; SceneLoader.onBeforeSetSceneActive -= Hold; if (old != null) { old.Release(); Destroy(old); } if (I == this) I = null; UiSound.Ambient("room", 0); if (look != null && look.profile != null) Destroy(look.profile); if (ragMat != null) Destroy(ragMat); }
    }
}
