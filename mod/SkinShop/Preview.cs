using System.Collections.Generic;
using System.Linq;
using Motion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>能拖着转、滚轮拉近的大图。放一把或并排放两把。</summary>
    internal class Preview : MonoBehaviour, IDragHandler, IScrollHandler, IBeginDragHandler, IEndDragHandler
    {
        public Stage St; /// <summary>镜头往右让多少，枪就靠左多少，右边留给面板。</summary>
        public float Side; /// <summary>格子小时镜头再退远些，枪缩小，两头不会被裁掉。</summary>
        public float Back = 1; private readonly List<Transform> guns = new List<Transform>(); private const float One = 2.05f, Two = 2.8f; /// <summary>长枪镜头退远些才放得下，写在那把枪的 json 里。</summary>
        /// <summary>各枪前后长短不同，按自己的范围居中；没写「切段」的照 AK 摆。</summary>
        internal static void Centre(Transform pivot, int gun) { if (GunModel.About(gun)?.Cut is float[] c && c.Length == 2) pivot.GetChild(0).localPosition += Vector3.back * ((c[0] + c[1]) / 2 - 0.21f); }
        internal static float Long(int gun) => GunModel.About(gun) is GunModel.Sheet s && s.Far > 0 ? s.Far : 1; private float yaw = 64, vel, pitch = 0.16f, zoom = One, zoomTo = One, idle = 9, sway; private bool held; private MeshRenderer back; private MaterialPropertyBlock mpb; private Color glow, glowTo; private string shown = ""; private Spring pop = new Spring(1, Feel.Soft); private RawImage img; private Transform next; private Coroutine turn;
        public static Preview Make(Transform parent, int w, int h) { var r = Ui.Node("preview", parent); var p = r.gameObject.AddComponent<Preview>(); p.St = Stage.Make(w, h); p.St.Cam.backgroundColor = new Color(0, 0, 0, 0); p.img = r.gameObject.AddComponent<RawImage>(); p.img.texture = p.St.Out; p.img.raycastTarget = true; Fx.View = p.St.Cam; return p; }
        public RectTransform Rect => (RectTransform)transform;
        // ---- 宣传页：枪摆进这款皮肤自己的布景 ----
        private Hall hall; private bool scenic; private readonly List<Object> trash = new List<Object>(); private Color tint = Color.white; public Color Tint { set => tint = value; } private Rake.Coat coat; private Transform dressed; private int type; private Look worn; private float sweptAt = 1.2f; private Vector2 lean;
        /// <summary>开关布景。布景要等改装台那一包读好才有。</summary>
        public void Scenic(bool on) { scenic = on && Kit.Ready; if (scenic && hall == null) using (Lag.Do("搭宣传布景")) hall = new Hall(St, trash); if (hall != null) hall.Root.gameObject.SetActive(scenic); if (back != null) back.enabled = !scenic; }
        private void Scene(float dt)
        {
            if (worn != null) hall.Dress(worn); hall.Tint = Color.Lerp(hall.Tint, Color.Lerp(tint, Color.white, 0.12f), 1 - Mathf.Exp(-dt * 5)); if (guns.Count == 1 && guns[0] != null && dressed != guns[0] && Rake.Has(type)) { dressed = guns[0]; coat = new Rake.Coat(type, dressed, worn, hall, St.Layer, trash); } sweptAt += dt; if (sweptAt > 5.5f) sweptAt = 0; float k = sweptAt / 1.3f; if (dressed != null) coat?.Sync(hall, 1, Mathf.DeltaAngle(yaw, 90), Calm.On ? -1 : k, 1.3f); hall.Light(1, coat?.Pale ?? 0); hall.Sync(1, Mathf.DeltaAngle(yaw, 90) / 60 + lean.x, (pitch - 0.16f) * 0.5f + lean.y); Shine.Lum = Mathf.Lerp(0.85f, 0.30f, coat?.Pale ?? 0);
        }
        /// <summary>换上要看的枪。新枪准备好才换，不会闪一下空的。</summary>
        public void Set(int gun, params Look[] looks) { var key = gun + "|" + string.Join(",", looks.Select(l => l == null ? "-" : l.Key)); if (key == shown) return; shown = key; if (turn != null) StopCoroutine(turn); turn = StartCoroutine(Swap(gun, looks)); }
        private System.Collections.IEnumerator Swap(int gun, Look[] looks)
        {
            type = gun; worn = looks.Length == 1 ? looks[0] : null; zoomTo = (looks.Length == 1 ? One : Two) * Long(gun); glowTo = looks[0] == null ? new Color(0.3f, 0.36f, 0.42f) : Style.Of(looks[0]).Glow; if (guns.Count == 0 && looks[0] != null) { zoom = zoomTo; var plain = St.Gun(gun, null, Vector3.zero); Centre(plain, gun); plain.localRotation = Quaternion.Euler(0, yaw, 0); plain.localScale = Vector3.one; guns.Add(plain); }      // 皮肤要备一两秒，先摆一把原样的，左边不会空着
            if (next != null) Destroy(next.gameObject); next = new GameObject("next").transform; next.SetParent(St.transform, false); next.localPosition = Vector3.up * 60; var made = looks.Select(l => { var t = St.Gun(gun, l, Vector3.zero); Centre(t, gun); t.SetParent(next, false); return t; }).ToArray(); float t0 = Time.unscaledTime; while (Time.unscaledTime - t0 < 6 && made.Any(m => m.GetComponentInChildren<Skinned>(true) is Skinned s && !s.Ready || m.GetComponentInChildren<PlainGun>(true) is PlainGun p && !p.Ready)) yield return null;
            foreach (var g in guns) if (g != null) Destroy(g.gameObject); guns.Clear(); foreach (var m in made) { m.SetParent(St.transform, false); m.localRotation = Quaternion.Euler(0, yaw, 0); m.localScale = Vector3.one * 0.93f; guns.Add(m); } for (int i = 0; i < guns.Count; i++) guns[i].localPosition = guns.Count == 1 ? Vector3.zero : new Vector3(0, i == 0 ? 0.27f : -0.3f, 0); Destroy(next.gameObject); next = null; pop.Set(0.93f); pop.To = 1; turn = null;
        }
        public void OnBeginDrag(PointerEventData e) => held = true; public void OnEndDrag(PointerEventData e) => held = false;
        public void OnDrag(PointerEventData e) { idle = 0; float k = 0.32f * 1080f / Mathf.Max(400, Screen.height); yaw -= e.delta.x * k; vel = -e.delta.x * k / Mathf.Max(0.004f, Time.unscaledDeltaTime); pitch = Mathf.Clamp(pitch - e.delta.y * k * 0.012f, -0.5f, 0.9f); }
        /// <summary>手柄右摇杆转枪，扳机拉近推远。</summary>
        public void Pad(Vector2 stick, float near) { if (stick.magnitude > 0.2f) { idle = 0; vel = 0; yaw -= stick.x * 190 * Time.unscaledDeltaTime; pitch = Mathf.Clamp(pitch - stick.y * 0.9f * Time.unscaledDeltaTime, -0.5f, 0.9f); } if (Mathf.Abs(near) > 0.1f) zoomTo = Mathf.Clamp(zoomTo - near * 1.2f * Time.unscaledDeltaTime, 0.75f, 3.6f); }
        public void OnScroll(PointerEventData e) => zoomTo = Mathf.Clamp(zoomTo - e.scrollDelta.y * 0.1f, 0.75f, 3.6f);
        private void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime); if (!held)
            {   // 松手后带点惯性；放着不动就回到侧面，左右慢慢晃，不会停在枪口正对人的角度
                idle += dt; vel = Mathf.Lerp(vel, 0, 1 - Mathf.Exp(-dt * 3)); yaw += Mathf.Clamp(vel, -500, 500) * dt; if (idle > 4) { sway += Calm.On && scenic ? 0 : dt; float to = 90 + Mathf.Sin(sway * 0.42f) * (scenic ? 17 : 24); yaw += Mathf.DeltaAngle(yaw, to) * (1 - Mathf.Exp(-dt * Mathf.Min(1.8f, (idle - 4) * 0.8f))); pitch = Mathf.Lerp(pitch, 0.16f, 1 - Mathf.Exp(-dt)); }
            }
 zoom = Mathf.Lerp(zoom, zoomTo, 1 - Mathf.Exp(-dt * 9)); pop.Step(dt); foreach (var g in guns) if (g != null) { g.localRotation = (scenic ? Quaternion.AngleAxis(11, Vector3.forward) : Quaternion.identity) * Quaternion.Euler(0, yaw, 0); g.localScale = Vector3.one * pop.X; }
            var c = St.Cam.transform; var o = St.transform.position + new Vector3(0, -0.03f, 0); lean = scenic && !Calm.On ? new Vector2(Mathf.Sin(sway * 0.31f) * 0.12f, Mathf.Sin(sway * 0.23f + 1) * 0.08f) : Vector2.zero; float far = zoom * (scenic ? Long(type) > 1.05f ? 0.90f : 1.03f : Back); c.position = o + new Vector3(lean.x * 0.1f, pitch, -1).normalized * far; c.LookAt(o); c.position += c.right * ((scenic ? -0.045f : Side) * far) + c.up * (scenic ? -0.012f * far : 0);
            if (back == null) { mpb = new MaterialPropertyBlock(); back = new GameObject("back") { layer = St.Layer }.AddComponent<MeshRenderer>(); back.transform.SetParent(St.transform, false); back.gameObject.AddComponent<MeshFilter>().sharedMesh = Fx.QuadMesh; back.sharedMaterial = Fx.Glow(Fx.Dot); } glow = Color.Lerp(glow, glowTo, 1 - Mathf.Exp(-dt * 3)); mpb.SetColor("_BaseColor", new Color(glow.r * 0.2f, glow.g * 0.2f, glow.b * 0.2f, 1)); back.SetPropertyBlock(mpb); back.transform.rotation = c.rotation; back.transform.position = o + c.forward * 1.2f; back.transform.localScale = new Vector3(3.1f, 2f, 1) * (zoom * Back); back.enabled = !scenic; if (scenic && hall != null) Scene(dt); else { Shine.Lum = 1; St.Lum = 1; St.SunC = new Color(1, 0.97f, 0.92f); St.SunI = 0.42f; St.Air = new Color(0.32f, 0.35f, 0.39f); } Shine.Dim(true);
        }
        public void Show(bool on) { St.gameObject.SetActive(on); if (on) Fx.View = St.Cam; }
        private void OnEnable() { if (St == null) return; St.gameObject.SetActive(true); Fx.View = St.Cam; } private void OnDisable() { if (St == null) return; St.gameObject.SetActive(false); if (Fx.View == St.Cam) Fx.View = null; Shine.Lum = 1; }
        private void OnDestroy() { if (St == null) return; if (Fx.View == St.Cam) Fx.View = null; Shine.Lum = 1; foreach (var x in trash) if (x != null) Destroy(x); Destroy(St.gameObject); }
    }

    /// <summary>小图：按顺序在一个小影棚里拍，一把一张，拍过的留着。</summary>
    internal class Thumbs : MonoBehaviour
    {
        private static Thumbs me; private Stage st; private readonly Dictionary<string, RenderTexture> done = new Dictionary<string, RenderTexture>(); private readonly Queue<(int gun, Look look)> todo = new Queue<(int, Look)>();
        /// <summary>没拍好时先给一张空的，拍好会自己出现。</summary>
        public static RenderTexture Of(int gun, Look l) { if (me == null) { me = new GameObject("SkinShop_Thumbs").AddComponent<Thumbs>(); DontDestroyOnLoad(me.gameObject); } string k = gun + "|" + l.Key; if (me.done.TryGetValue(k, out var t) && t != null) return t; t = new RenderTexture(480, 380, 0, RenderTextureFormat.ARGB32) { useMipMap = false }; var old = RenderTexture.active; RenderTexture.active = t; GL.Clear(false, true, Color.clear); RenderTexture.active = old; me.done[k] = t; me.todo.Enqueue((gun, l)); if (!me.busy) me.StartCoroutine(me.Work()); return t; }
        private bool busy;
        private System.Collections.IEnumerator Work()
        {
            busy = true; if (st == null) { st = Stage.Make(480, 380); st.transform.position += Vector3.right * 400; st.Cam.backgroundColor = new Color(0, 0, 0, 0); } st.gameObject.SetActive(true); var wait = new Queue<(int gun, Look look, Transform g, Skinned s, float t0)>();
            while (todo.Count > 0 || wait.Count > 0)
            {
                while (todo.Count > 0 && wait.Count < 4) { var (gun, look) = todo.Dequeue(); var g = st.Gun(gun, look, Vector3.up * 40); Preview.Centre(g, gun); g.localRotation = Quaternion.Euler(0, 78, 0); wait.Enqueue((gun, look, g, g.GetComponentInChildren<Skinned>(true), Time.unscaledTime)); yield return null; }      // 几把同时备着，按顺序拍，不用一把一把干等
                var n = wait.Dequeue(); while (n.s != null && !n.s.Ready && Time.unscaledTime - n.t0 < 6) yield return null; n.g.localPosition = Vector3.zero; var o = st.transform.position + new Vector3(0, -0.115f, 0); st.Cam.fieldOfView = 37; st.Cam.transform.position = o + new Vector3(0, 0.12f, -1).normalized * 1.3f * Preview.Long(n.gun); st.Cam.transform.LookAt(o); for (int i = 0; i < 2; i++) yield return new WaitForEndOfFrame(); string k = n.gun + "|" + n.look.Key; if (done.TryGetValue(k, out var to) && to != null) Graphics.Blit(st.Out, to); ready.Add(k); n.g.localPosition = Vector3.up * 40; Destroy(n.g.gameObject);
            }
            st.gameObject.SetActive(false); busy = false;
        }
        private readonly HashSet<string> ready = new HashSet<string>(); /// <summary>这一张拍好了没有。</summary>
        public static bool Done(int gun, Look l) => me != null && me.ready.Contains(gun + "|" + l.Key);
        public static void Clear() { if (me == null) return; foreach (var t in me.done.Values) if (t != null) { t.Release(); Destroy(t); } if (me.st != null) Destroy(me.st.gameObject); Destroy(me.gameObject); me = null; }
    }
}
