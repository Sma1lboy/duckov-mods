using System;
using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using Motion;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Gunsmith
{
    /// <summary>地图外的小摄影棚：替身枪摆在这里，单独的相机拍到界面上。装拆动画也在这里演，只动模型，不碰物品。</summary>
    internal sealed class Stage : MonoBehaviour
    {
        private static readonly Vector3 Far = new Vector3(0, -4200, 0); 
        private Camera cam; private RenderTexture rt; private Transform pivot; private int layer = 31; private ItemAgent agent; private Item gun; private Bounds box = new Bounds(Vector3.zero, new Vector3(0.1f, 0.3f, 0.8f)); private int tick;
        private Spring yaw = new Spring(-98, Feel.Soft), pitch = new Spring(-7, Feel.Soft), far = new Spring(1, Feel.Soft), tx = new Spring(0, Feel.Soft), ty = new Spring(0, Feel.Soft), tz = new Spring(0, Feel.Soft), ox = new Spring(0, Feel.Soft), oy = new Spring(0, Feel.Soft), fov = new Spring(24, Feel.Soft), roll = new Spring(0, 5.5f, 0.3f), jolt = new Spring(0, 6f, 0.32f), push = new Spring(0, 7f, 0.5f); private float zoom = 1; private bool near;
        public Texture Picture => rt; public bool Ready => agent != null;

        public void Setup(int w, int h)
        {
            for (int i = 31; i >= 8; i--) if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) { layer = i; break; }
            transform.position = Far; pivot = new GameObject("pivot").transform; pivot.SetParent(transform, false); cam = new GameObject("cam").AddComponent<Camera>(); cam.transform.SetParent(transform, false);
            cam.cullingMask = 1 << layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.clear; cam.fieldOfView = 24; cam.nearClipPlane = 0.02f; cam.farClipPlane = 30; cam.allowHDR = false; cam.depth = -50;
            var x = cam.GetUniversalAdditionalCameraData(); x.volumeLayerMask = 0; x.renderPostProcessing = false; x.renderShadows = false; Size(w, h);
        }
        public void Size(int w, int h)
        {
            w = Mathf.Clamp(w, 64, 3840); h = Mathf.Clamp(h, 64, 2160); var kind = Backed ? RenderTextureFormat.RGB111110Float /* 没有透明通道，整张都不透明 */ : RenderTextureFormat.ARGB32; if (rt != null && rt.width == w && rt.height == h && rt.format == kind) return;
            Drop(ref rt, cam); rt = new RenderTexture(w, h, 24, kind) { antiAliasing = 4 }; cam.targetTexture = rt; cam.aspect = w / (float)h; Drop(ref rt2, twin); if (!Backed) return; rt2 = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; twin.targetTexture = rt2; twin.aspect = cam.aspect;
        }
        private static void Drop(ref RenderTexture t, Camera c) { if (c != null) c.targetTexture = null; if (t != null) { t.Release(); Destroy(t); } t = null; }

        // ---- 背景 ----
        // 琥珀、透视这些皮肤的颜色是「乘」在身后的画面上的，身后是空的就没有颜色。所以穿了皮肤时把背景也摆进来一起拍；倒影要透明底，另拍一张不带背景的。
        private Camera twin; private RenderTexture rt2; private Renderer wall, dark; private float darkness; private const float Deep = 28;
        public bool Backed { get; private set; } /// <summary>只有枪、透明底的那张，做倒影用。</summary>
        public Texture Alone => Backed ? rt2 : rt; /// <summary>工作台的墙，拍照的底。</summary>
        public Texture Wall; public Func<Texture> Dark; /// <summary>拍照的底盖上来多少，0 到 1。</summary>
        public float Darkness { set => darkness = value; }
        private void Back(bool on)
        {
            if (on && twin == null)
            {
                twin = new GameObject("twin").AddComponent<Camera>(); twin.transform.SetParent(cam.transform, false); twin.CopyFrom(cam); twin.targetTexture = null; twin.transform.localPosition = Vector3.zero; twin.transform.localRotation = Quaternion.identity; twin.farClipPlane = Deep - 2; twin.depth = cam.depth - 1; twin.enabled = false;
                var x = twin.GetUniversalAdditionalCameraData(); x.volumeLayerMask = 0; x.renderPostProcessing = false; x.renderShadows = false; wall = Board(Deep, Wall, false); dark = Board(Deep - 0.5f, null, true);
            }
            if (Backed == on) return; Backed = on; wall.gameObject.SetActive(on); dark.gameObject.SetActive(on); if (!on) twin.enabled = false; if (rt != null) Size(rt.width, rt.height);
        }
        private Renderer Board(float z, Texture t, bool fades)
        {
            var o = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(o.GetComponent<Collider>()); o.layer = layer; o.transform.SetParent(cam.transform, false); o.transform.localPosition = new Vector3(0, 0, z); var r = o.GetComponent<Renderer>(); r.shadowCastingMode = ShadowCastingMode.Off;
            var m = new Material(Shader.Find(fades ? "Universal Render Pipeline/Particles/Unlit" : "Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.HideAndDontSave }; m.SetTexture("_BaseMap", t); m.SetColor("_BaseColor", Color.white); if (fades) { m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetFloat("_Surface", 1); m.SetFloat("_SrcBlend", 5); m.SetFloat("_DstBlend", 10); m.SetFloat("_ZWrite", 0); m.renderQueue = 2990; /* 比所有玻璃都先画 */ } r.sharedMaterial = m; return r;
        }
        /// <summary>两块板正好铺满镜头，墙的裁法和 Cover 一样。</summary>
        private void Boards()
        {
            if (!Backed) return; twin.fieldOfView = cam.fieldOfView; twin.enabled = Posing || darkness > 0; foreach (var r in new[] { wall, dark }) { float h = 2 * r.transform.localPosition.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad); r.transform.localScale = new Vector3(h * cam.aspect, h, 1); }
            if (Wall != null) { float a = cam.aspect, t = Wall.width / (float)Wall.height; var m = wall.sharedMaterial; m.SetTextureScale("_BaseMap", a > t ? new Vector2(1, t / a) : new Vector2(a / t, 1)); m.SetTextureOffset("_BaseMap", a > t ? new Vector2(0, (1 - t / a) / 2) : new Vector2((1 - a / t) / 2, 0)); }
            dark.enabled = darkness > 0; if (!dark.enabled) return; if (dark.sharedMaterial.GetTexture("_BaseMap") == null) dark.sharedMaterial.SetTexture("_BaseMap", Dark?.Invoke()); dark.sharedMaterial.SetColor("_BaseColor", new Color(1, 1, 1, darkness));
        }

        // ---- 枪 ----
        public void Show(Item ghost)
        {
            if (gun != null) gun.onSlotContentChanged -= Changed; gun = ghost; gun.onSlotContentChanged += Changed; try { agent = ghost.ActiveAgent != null ? ghost.ActiveAgent : ghost.CreateHandheldAgent(); } catch (Exception e) { agent = ghost.ActiveAgent; Debug.LogWarning($"[Gunsmith] {ghost.TypeID} 的模型没搭全: {e}"); } /* 别的模组的枪挂点重名时原版会抛错，那时枪身已经在了，配件不显示但照样能改 */ if (agent == null) return; var t = agent.transform; t.SetParent(pivot, false); t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
            foreach (var b in agent.GetComponents<Behaviour>()) if (Vanilla(b)) b.enabled = false; Back(Skin()); Mend.Table(agent, gun); Dress(); Measure(); Home(true);
        }
        /// <summary>配件换了，枪身自带的瞄具可能要跟着切。这时枪声那些数还没重算，等到这一帧末尾再切。</summary>
        private void Changed(Item _, Slot __) => swap = true; private bool swap;
        /// <summary>只关游戏自己的开火、换弹那些脚本。别的模组靠枪上的脚本显示配件，关了配件就不见了。</summary>
        private static bool Vanilla(Behaviour b) { string n = b.GetType().Assembly.GetName().Name; return n.StartsWith("TeamSoda") || n.StartsWith("ItemStats") || n.StartsWith("Unity") || n == "Assembly-CSharp"; }
        /// <summary>配件换过以后，新出现的零件也要进摄影棚的图层，关掉粒子和射线。</summary>
        private void Dress()
        {
            if (agent == null) return; foreach (var t in agent.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (var r in agent.GetComponentsInChildren<Renderer>(true)) { if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) { if (!Glows(r)) r.enabled = false; continue; } r.shadowCastingMode = ShadowCastingMode.Off; r.renderingLayerMask = uint.MaxValue; }
            foreach (var l in agent.GetComponentsInChildren<Light>(true)) l.enabled = false;
        }
        private static bool Glows(Renderer r) => r.name.Length > 0 && r.name[0] == '~'; // 皮肤自己加的光效
        /// <summary>枪有多大。跳过粒子和离谱的包围盒，别的模组的枪可能带着特效。</summary>
        public void Measure()
        {
            if (agent == null) return; var all = agent.GetComponentsInChildren<Renderer>().Where(Solid) /* 不看 enabled：皮肤会关掉原枪身的显示，换上自己的 */ .Select(r => Local(r)).Where(b => b.size.magnitude > 0.005f && b.size.magnitude < 4 && b.center.magnitude < 4).ToList(); if (all.Count == 0) all.Add(box); var sum = all[0]; foreach (var b in all) sum.Encapsulate(b); box = sum; hull.Clear(); foreach (var b in all) for (int i = 0; i < 8; i++) hull.Add(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1)));
        }
        /// <summary>算大小的零件：普通网格和蒙皮网格（弓、炮台），不算光效。</summary>
        private static bool Solid(Renderer r) => !Glows(r) && (r is SkinnedMeshRenderer k ? k.sharedMesh != null : r is MeshRenderer && r.GetComponent<MeshFilter>()?.sharedMesh != null);
        private Bounds Local(Renderer r) { var k = r as SkinnedMeshRenderer; var m = agent.transform.worldToLocalMatrix * (k != null && k.rootBone != null ? k.rootBone : r.transform).localToWorldMatrix; var s = k != null ? k.localBounds : r.GetComponent<MeshFilter>().sharedMesh.bounds; var b = new Bounds(m.MultiplyPoint3x4(s.center), Vector3.zero); for (int i = 0; i < 8; i++) b.Encapsulate(m.MultiplyPoint3x4(s.center + Vector3.Scale(s.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1)))); return b; }
        /// <summary>分屏时这一页是谁开的，0 是主角。每个人给同一把枪穿的皮肤可以不一样。</summary>
        private static int Opener()
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic; var coop = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("LocalCoop.Coop")).LastOrDefault(t => t != null); if (coop?.GetProperty("Live", any)?.GetValue(null) as bool? != true) return 0;
            var p = coop.Assembly.GetType("LocalCoop.Screens")?.GetProperty("Owner", any)?.GetValue(null); var t1 = p?.GetType(); return (t1?.GetField("Index", any)?.GetValue(p) ?? t1?.GetProperty("Index", any)?.GetValue(p)) as int? ?? 0;
        }
        /// <summary>装了皮肤商城就把玩家给这把枪配的皮肤也穿上。没装、出错都保持原样。</summary>
        private bool Skin()
        {
            try
            {
                // 只碰它留给别的模组的 SkinShop.Showcase。没皮肤的枪也交给它，设置里开着新枪模时和手里的一样
                var shop = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "SkinShop")?.GetType("SkinShop.Showcase"); if (shop == null) return false;
                return shop.GetMethod("DressGun").Invoke(null, new object[] { agent.gameObject, gun.TypeID, shop.GetMethod("GunSkin").Invoke(null, new object[] { Saves.SavesSystem.CurrentSlot, gun.TypeID, Opener() }) }) as Component != null;
            }
            catch (Exception e) { Debug.LogWarning("[Gunsmith] 皮肤没穿上: " + e.Message); return false; }
        }

        // ---- 槽在枪上的哪里 ----
        // 原版按槽名把配件模型挂到枪模的挂点上，每次换件都整套重建，所以同一帧里要取最新的那个
        private ItemGraphicInfo GraphicOf(Item i) => agent == null || i == null ? null : agent.GetComponentsInChildren<ItemGraphicInfo>(true).LastOrDefault(g => g.ItemRefrence == i);
        private bool Point(Slot s, out ItemGraphicInfo.ItemGraphicSocket at) { at = default; var g = s != null ? GraphicOf(s.Master) : null; return g != null && g.socketsDictionary != null && g.socketsDictionary.TryGetValue(s.Key, out at) && at.socketPoint != null; }
        private bool Middle(Transform t, out Vector3 at) { at = default; if (t == null) return false; var rs = t.GetComponentsInChildren<Renderer>(true).Where(Solid).ToList(); if (rs.Count == 0) return false; var b = Local(rs[0]); foreach (var r in rs) b.Encapsulate(Local(r)); at = b.center; return b.size.magnitude < 3; }
        /// <summary>枪模没留挂点的槽，按种类放到大概的位置；弹匣本来就和枪身是一整块。不认识的返回假。</summary>
        private bool Guess(string key, out Vector3 at)
        {
            float z = 0, y = 0; bool known = true; if (key.StartsWith("Mag")) { z = 0.1f; y = -0.72f; } else if (key == "Stock") { z = -0.86f; y = 0.1f; } else if (key == "Grip") { z = 0.42f; y = -0.3f; } else if (key == "Muzzle" || key == "Barrel") { z = 0.94f; y = 0.35f; } else if (key == "Scope") { z = -0.05f; y = 0.85f; } else if (key == "Tec") { z = 0.45f; y = 0.2f; } else known = false;
            at = box.center + new Vector3(0, y * box.extents.y, z * box.extents.z); return known;
        }
        /// <summary>枪身坐标里的位置。装着的看模型中心，空的看原装件或挂点；枪模没给这个槽留位置就返回假。</summary>
        public bool Where(Slot s, out Vector3 at)
        {
            at = box.center; if (agent == null || s == null) return false; if (Middle(GraphicOf(s.Content)?.transform, out var m)) { at = m; return true; } if (!Point(s, out var p)) { var node = s.Master == gun ? agent.transform.Find("Sockets/" + s.Key) : null; if (!Guns.Mounts.Placed(node)) return Guess(s.Key, out at); at = agent.transform.InverseTransformPoint(node.position); return true; } /* 没登记的挂点也能告诉我们卡片放哪 */
            if (p.hideIfPluged != null && Middle(p.hideIfPluged.transform, out m)) { at = m; return true; } at = agent.transform.InverseTransformPoint(p.socketPoint.position); return true;
        }
        /// <summary>测试用：枪在画面里占的范围。</summary>
        public Rect OnScreen() { var a = Vector2.one * 9; var b = -a; foreach (var p in hull) { Vector2 v = cam.WorldToViewportPoint(agent.transform.TransformPoint(p)); a = Vector2.Min(a, v); b = Vector2.Max(b, v); } return Rect.MinMaxRect(a.x, a.y, b.x, b.y); }
        /// <summary>投到画面上，0 到 1，左下角为原点。</summary>
        public Vector3 Centre => box.center;
        public Vector2 Project(Vector3 local) { if (cam == null || agent == null) return Vector2.one * 0.5f; return cam.WorldToViewportPoint(agent.transform.TransformPoint(local)); }

        // ---- 镜头：以两块面板之间的空当为准，枪尽量完整地留在空当里 ----
        /// <summary>空当的左右边，占画面宽度的比例。由界面每帧告诉我们。</summary>
        public Vector2 Gap = new Vector2(0.22f, 0.97f), Rise = new Vector2(0, 1); private Vector2 gapWas, riseWas; private float Up(float y) => Mathf.Lerp(Rise.x, Rise.y, y); /* Rise：枪能用的上下范围，分屏时面板在下半边 */ private Vector3 target; private float yawTo, pitchTo, fovTo, reach = 1; private Vector2 spot; private readonly List<Vector3> hull = new List<Vector3>();
        private const float Side = -98;
        public void Home(bool now = false) { near = false; zoom = 1; target = box.center; yawTo = Side; pitchTo = -7; fovTo = 24; Frame(); if (now) { yaw.Set(yaw.To); pitch.Set(pitch.To); far.Set(far.To); fov.Set(fov.To); ox.Set(ox.To); oy.Set(oy.To); tx.Set(tx.To); ty.Set(ty.To); tz.Set(tz.To); } }
        /// <summary>对准枪上的一点。枪口、枪托在两头，就从那一头斜着看：这一头变近变大，另一头往远处收，枪不会伸到面板底下。</summary>
        public void Focus(Vector3 at)
        {
            near = true; zoom = 1; target = at; float along = Mathf.Clamp((at.z - box.center.z) / Mathf.Max(0.05f, box.extents.z), -1, 1), high = Mathf.Clamp((at.y - box.center.y) / Mathf.Max(0.05f, box.extents.y), -1, 1); bool behind = at.x > 0.045f; // 零件在背面才翻过去
            float tilt = Mathf.Abs(along) > 0.45f ? Mathf.Sign(along) * 34 : along * 24; yawTo = behind ? 82 + tilt : Side - tilt; pitchTo = high > 0.3f ? -15 : high < -0.3f ? 3 : -8; fovTo = 36; Frame();
        }
        /// <summary>零件换过，枪的大小变了，重新取景。</summary>
        public void Refit() { Measure(); if (!near) target = box.center; Frame(); }
        private void Frame()
        {
            if (cam == null) return; gapWas = Gap; riseWas = Rise; float mid = (Gap.x + Gap.y) / 2, wide = Gap.y - Gap.x; var turn = Quaternion.Euler(pitchTo, 0, 0) * Quaternion.Euler(0, yawTo, 0);
            if (near) { var d = turn * (target - box.center); spot = new Vector2(mid + Mathf.Clamp(d.x / Mathf.Max(0.05f, box.extents.z), -1, 1) * wide * 0.24f, Up(0.53f + Mathf.Clamp(d.y / Mathf.Max(0.05f, box.extents.y), -1, 1) * 0.12f)); reach = Fit(turn, spot, wide * 0.05f, Up(0.94f), Up(0.14f)); } else { spot = new Vector2(mid, Up(Posing ? 0.5f : 0.54f)); reach = Fit(turn, spot, -0.012f, Up(Posing ? 0.95f : 0.79f), Up(Posing ? 0.06f : 0.25f)); }
            tx.To = target.x; ty.To = target.y; tz.To = target.z; ox.To = spot.x - 0.5f; oy.To = spot.y - 0.5f; fov.To = fovTo; yaw.To = yaw.X + Mathf.DeltaAngle(yaw.X, yawTo); pitch.To = pitchTo; far.To = reach * zoom;
        }
        /// <summary>最近能站多近，枪的每个角都还在允许的范围里。over 是允许伸到面板底下多少。</summary>
        private float Fit(Quaternion turn, Vector2 at, float over, float top, float bottom)
        {
            float half = Mathf.Tan(fovTo * 0.5f * Mathf.Deg2Rad); var t = turn * target; var pts = hull.Select(p => turn * p - t).ToList();
            for (float d = 0.2f; d < 14; d *= 1.02f) { bool ok = true; foreach (var p in pts) { float z = d + p.z; if (z < 0.08f) { ok = false; break; } float x = at.x + p.x / (2 * z * half * cam.aspect), y = at.y + p.y / (2 * z * half); if (x < Gap.x - over || x > Gap.y + over || y > top || y < bottom) { ok = false; break; } } if (ok) return d; } return 3;
        }
        /// <summary>最近一次转枪的时间，界面据此让卡片先让开。</summary>
        public float Turned { get; private set; } = -9; /* 弹簧还在转也算 */ private bool Turning => Mathf.Abs(yaw.V) + Mathf.Abs(pitch.V) > 14;
        /// <summary>离平常那个侧面转开了多少度。</summary>
        public float Tilt => pitch.X; /// <summary>拍照：光比拉大，主光来回慢扫。</summary>
        public bool Posing;
        public float Astray => Mathf.Abs(Mathf.DeltaAngle(yaw.X, Side));
        /// <summary>枪在画面上某一段里最高、最低到哪。转到背面或斜着时，卡片按它让开。</summary>
        public Vector2 Silhouette(float x0, float x1) { float lo = 9, hi = -9; for (int b = 0; b + 7 < hull.Count; b += 8) { Vector2 a = Vector2.one * 9, z = -a; for (int i = 0; i < 8; i++) { Vector2 v = Project(hull[b + i]); a = Vector2.Min(a, v); z = Vector2.Max(z, v); } if (z.x < x0 || a.x > x1) continue; lo = Mathf.Min(lo, a.y); hi = Mathf.Max(hi, z.y); } return new Vector2(lo, hi); }
        public void Drag(Vector2 d) { if (d.sqrMagnitude > 0) Turned = Time.unscaledTime; yaw.To -= d.x * 0.32f; pitch.To = Mathf.Clamp(pitch.To - d.y * 0.22f, -62, 48); yawTo = yaw.To; pitchTo = pitch.To; /* 之后重新取景也保留手动转到的角度 */ }
        public void Zoom(float notch) { zoom = Mathf.Clamp(zoom * Mathf.Pow(0.88f, notch), 0.4f, 1.8f); far.To = reach * zoom; }

        // ---- 装拆的动作 ----
        private sealed class Slide { public Transform T; public Vector3 Home, Off; public float Time, Long; public bool Out, Hit; public GameObject Kill; }
        private readonly List<Slide> slides = new List<Slide>();
        private Vector3 Away(Vector3 at) { var d = at - box.center; var e = box.extents; float z = d.z / Mathf.Max(0.05f, e.z), y = d.y / Mathf.Max(0.05f, e.y), x = d.x / Mathf.Max(0.03f, e.x); if (Mathf.Abs(z) > 0.72f) return new Vector3(0, 0, Mathf.Sign(z)); if (Mathf.Abs(x) > 0.8f && Mathf.Abs(x) > Mathf.Abs(y)) return new Vector3(Mathf.Sign(x), 0, 0); return new Vector3(0, y >= 0 ? 1 : -1, 0); }
        /// <summary>配件从侧面滑进来。hard：装上时用，走得远，到位时枪震一下。</summary>
        public void SlideIn(Slot slot, bool hard)
        {
            Dress(); var g = GraphicOf(slot?.Content); if (g == null) { if (hard) Kick(1); return; } var m = g.transform; Where(slot, out var at); foreach (var old in slides.Where(s => s.T == m).ToList()) { m.localPosition = old.Home; slides.Remove(old); }
            var dir = agent.transform.TransformDirection(Away(at)); var off = (m.parent != null ? m.parent.InverseTransformDirection(dir) : dir) * (hard ? 0.24f : 0.07f); var s2 = new Slide { T = m, Home = m.localPosition, Off = off, Long = Calm.On ? 0.01f : hard ? 0.24f : 0.15f, Hit = hard }; slides.Add(s2); m.localPosition = s2.Home + off;
        }
        /// <summary>拆下的配件滑出去再消失。必须在真正拆掉替身配件之前调用，因为模型随后就没了。</summary>
        public void SlideOut(Slot slot)
        {
            Kick(0.6f); var m = GraphicOf(slot?.Content)?.transform; if (m == null || Calm.On) return; Where(slot, out var at); var box2 = new GameObject("off"); box2.SetActive(false); box2.transform.SetParent(m.parent, false); var c = Instantiate(m.gameObject, box2.transform);
            foreach (var b in c.GetComponentsInChildren<MonoBehaviour>(true)) if (b != null) DestroyImmediate(b); c.transform.localPosition = m.localPosition; c.transform.localRotation = m.localRotation; box2.SetActive(true); foreach (var t in box2.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            var dir = agent.transform.TransformDirection(Away(at)); slides.Add(new Slide { T = c.transform, Home = c.transform.localPosition, Off = box2.transform.InverseTransformDirection(dir) * 0.34f, Long = 0.26f, Out = true, Kill = box2 });
        }
        /// <summary>开一枪：往后顿一下，枪口跳一下。只是画面。</summary>
        public void Recoil() { if (Calm.On) return; roll.V += 20; jolt.V -= 0.16f; push.V += 0.9f; }
        private void Kick(float power) { if (Calm.On) return; roll.V += 46 * power; jolt.V += 0.42f * power; }

        private void LateUpdate()
        {
            if (cam == null) return; float dt = Runner.Delta; if (swap) { swap = false; if (Mend.Swap(agent, gun)) { Dress(); Refit(); } } if (agent != null && ++tick % 12 == 0) { if (tick == 120) Mend.Do(agent, gun.TypeID); /* 皮肤这时已经穿好 */ Dress(); }
            for (int i = slides.Count - 1; i >= 0; i--)
            {
                var s = slides[i]; if (s.T == null) { if (s.Kill != null) Destroy(s.Kill); slides.RemoveAt(i); continue; } s.Time += dt; float k = Mathf.Clamp01(s.Time / s.Long);
                if (s.Out) { s.T.localPosition = s.Home + s.Off * (k * k); float z = 1 - Mathf.Clamp01((k - 0.6f) / 0.4f); s.T.localScale = Vector3.one * Mathf.Max(0.001f, z); } else s.T.localPosition = s.Home + s.Off * (s.Hit ? 1 - k * k * k : (1 - k) * (1 - k));
                if (k < 1) continue; if (s.Out) Destroy(s.Kill); else { s.T.localPosition = s.Home; if (s.Hit) Kick(1); } slides.RemoveAt(i);
            }
            yaw.Step(dt); pitch.Step(dt); far.Step(dt); tx.Step(dt); ty.Step(dt); tz.Step(dt); ox.Step(dt); oy.Step(dt); fov.Step(dt); if (!near && Turning) Turned = Time.unscaledTime; if ((Gap - gapWas).sqrMagnitude > 1e-6f || (Rise - riseWas).sqrMagnitude > 1e-6f) Frame(); roll.Step(dt); jolt.Step(dt); push.Step(dt);
            pivot.localRotation = Quaternion.Euler(pitch.X, 0, roll.X * 0.12f) * Quaternion.Euler(0, yaw.X, 0); if (agent != null) agent.transform.localPosition = new Vector3(0, 0, -push.X); var at = pivot.TransformPoint(new Vector3(tx.X, ty.X, tz.X)); float half = Mathf.Tan(fov.X * 0.5f * Mathf.Deg2Rad), back = Mathf.Max(0.12f, far.X); cam.fieldOfView = Mathf.Clamp(fov.X, 10, 60); cam.transform.position = at + new Vector3(-ox.X * 2 * back * half * cam.aspect, -oy.X * 2 * back * half - jolt.X * 0.25f, -back); cam.transform.rotation = Quaternion.identity; Boards();
        }

        // ---- 打光：游戏的着色器只认主光和环境光，只在这台相机渲染的那一刻换成影棚光，渲染完立刻还原 ----
        private struct Saved { public Light sun; public Color color, sky, eq, ground, unknown, tint; public float power, near, far; public Quaternion rot; public AmbientMode mode; public SphericalHarmonicsL2 probe; public bool fog; }
        private Saved kept; private bool lit; private Light sunCache; private static readonly Color Air = new Color(0.17f, 0.19f, 0.21f);
        private void OnEnable() { RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += End; }
        private void OnDisable() { RenderPipelineManager.beginCameraRendering -= Begin; RenderPipelineManager.endCameraRendering -= End; Restore(); }
        private Light Sun() => sunCache != null && sunCache.isActiveAndEnabled ? sunCache : sunCache = RenderSettings.sun != null ? RenderSettings.sun : FindObjectsOfType<Light>().Where(l => l.type == LightType.Directional).OrderByDescending(l => l.intensity).FirstOrDefault();
        private void Begin(ScriptableRenderContext _, Camera c)
        {
            if (c != cam && (c != twin || twin == null) || lit) return; var s = Sun(); kept = new Saved { sun = s, mode = RenderSettings.ambientMode, sky = RenderSettings.ambientLight, eq = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor, probe = RenderSettings.ambientProbe, fog = RenderSettings.fog, unknown = Shader.GetGlobalColor("_SodaUnknowColor"), tint = Shader.GetGlobalColor("SodaPointLight_EnviromentTint"), near = Shader.GetGlobalFloat("SunFogNearDistance"), far = Shader.GetGlobalFloat("SunFogFarDistance") };
            Shader.SetGlobalColor("_SodaUnknowColor", Color.white); Shader.SetGlobalColor("SodaPointLight_EnviromentTint", Color.white); Shader.SetGlobalFloat("SunFogNearDistance", 9000); Shader.SetGlobalFloat("SunFogFarDistance", 9900);
            if (s != null) { kept.color = s.color; kept.power = s.intensity; kept.rot = s.transform.rotation; s.color = new Color(1f, 0.95f, 0.88f); s.intensity = Posing ? 1.75f : 1.35f; float sweep = Calm.On ? 0 : Mathf.Sin(Time.unscaledTime * 0.55f); s.transform.rotation = Posing ? Quaternion.Euler(40 + sweep * 9, 18 + sweep * 34, 0) : Quaternion.Euler(38, 34, 0); }
            var sh = new SphericalHarmonicsL2(); var air = Air * (Posing ? 0.5f : 0.8f); sh.AddAmbientLight(air); sh.AddDirectionalLight(new Vector3(-0.8f, 0.5f, -0.4f).normalized, new Color(0.95f, 0.62f, 0.36f), 0.5f); sh.AddDirectionalLight(new Vector3(0.9f, 0.3f, 0.2f).normalized, new Color(0.15f, 0.68f, 0.78f), Posing ? 1.15f : 0.85f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = air; RenderSettings.ambientProbe = sh; RenderSettings.fog = false; lit = true;
        }
        private void End(ScriptableRenderContext _, Camera c) { if (c == cam || c == twin) Restore(); }
        private void Restore()
        {
            if (!lit) return; lit = false; if (kept.sun != null) { kept.sun.color = kept.color; kept.sun.intensity = kept.power; kept.sun.transform.rotation = kept.rot; }
            RenderSettings.ambientMode = kept.mode; RenderSettings.ambientLight = kept.sky; RenderSettings.ambientEquatorColor = kept.eq; RenderSettings.ambientGroundColor = kept.ground; RenderSettings.ambientProbe = kept.probe; RenderSettings.fog = kept.fog;
            Shader.SetGlobalColor("_SodaUnknowColor", kept.unknown); Shader.SetGlobalColor("SodaPointLight_EnviromentTint", kept.tint); Shader.SetGlobalFloat("SunFogNearDistance", kept.near); Shader.SetGlobalFloat("SunFogFarDistance", kept.far);
        }
        private void OnDestroy() { if (gun != null) gun.onSlotContentChanged -= Changed; Drop(ref rt, cam); Drop(ref rt2, twin); foreach (var r in new[] { wall, dark }) if (r != null) Destroy(r.sharedMaterial); }
    }
}
