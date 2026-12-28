using System.Collections.Generic;
using FOW;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LocalCoop
{
    /// <summary>分屏：2 人左右，3 到 4 人田字格。每个画面一台相机，跟着自己的角色。</summary>
    internal static class Views
    {
        private static readonly List<GameObject> made = new List<GameObject>(); private static readonly Dictionary<Player, Vector2> off = new Dictionary<Player, Vector2>(); private static readonly Dictionary<Camera, Player> owner = new Dictionary<Camera, Player>();
        private static Camera main; private static Rect mainRect; private static bool built;
        private static readonly int OcViewDir = Shader.PropertyToID("OC_CharacterViewDir"), OcPos = Shader.PropertyToID("OC_CharacterPos"), OcAimDir = Shader.PropertyToID("OC_AimViewDir"), OcAim = Shader.PropertyToID("OC_AimPos"), OcHeight = Shader.PropertyToID("StartFadeHeight"), CharPos = Shader.PropertyToID("CharacterPos");
        private class Eye { public Player P; public FogOfWarRevealer3D Fow; public Transform Body, Aim; }
        private static readonly List<Eye> eyes = new List<Eye>();

        public static Rect RectOf(int i, int n) => n <= 1 ? new Rect(0, 0, 1, 1) : n == 2 ? new Rect(i * 0.5f, 0, 0.5f, 1) : new Rect(i % 2 * 0.5f, i < 2 ? 0.5f : 0, 0.5f, 0.5f);
        public static Rect RectOf(Player p) => RectOf(p.Index, Coop.Players.Count);
        /// <summary>左右分屏时画面变窄，竖直视角放宽一点补偿。</summary>
        public static float Widen(float fov) => Coop.Players.Count == 2 ? 2f * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.22f) * Mathf.Rad2Deg : fov;

        public static void Build()
        {
            Clear(); var gc = LevelManager.Instance.GameCamera; main = gc.renderCamera; mainRect = main.rect; built = true; whole = false;
            foreach (var p in Coop.Players)
            {
                if (p.Index == 0) p.Cam = main;
                else
                {
                    if (p.Duck == null) continue;
                    var go = Object.Instantiate(main.gameObject); go.name = "LocalCoop_Cam" + (p.Index + 1); go.tag = "Untagged"; made.Add(go); foreach (Transform t in go.transform) Object.Destroy(t.gameObject);
                    foreach (var m in go.GetComponents<MonoBehaviour>()) if (!(m is UniversalAdditionalCameraData || m is LeTai.Asset.TranslucentImage.TranslucentImageSource)) Object.DestroyImmediate(m);
                    var al = go.GetComponent<AudioListener>(); if (al != null) Object.DestroyImmediate(al);
                    p.Cam = go.GetComponent<Camera>(); p.Cam.depth = main.depth + p.Index; made.Add(AddEar(p));
                }
                p.Cam.rect = RectOf(p); owner[p.Cam] = p; off[p] = Vector2.zero;
            }
            var hv = Object.FindObjectOfType<PlayerHurtVisual>(); hurtGlow = hv != null ? AccessTools.Field(typeof(PlayerHurtVisual), "volume").GetValue(hv) as Volume : null; night = GameManager.NightVision;
            var fow = LevelManager.Instance.FogOfWarManager; var occ = OcclusionFadeManager.Instance;
            for (int i = 1; i < Coop.Players.Count; i++)
            {
                var p = Coop.Players[i]; if (p.Duck == null) continue; var e = new Eye { P = p };
                if (fow != null && fow.mainVis != null) { var v = Object.Instantiate(fow.mainVis.gameObject, fow.mainVis.transform.parent); v.name = "LocalCoop_Fow" + (i + 1); made.Add(v); e.Fow = v.GetComponent<FogOfWarRevealer3D>(); }
                if (occ != null) { e.Body = Copy(occ.characterOcclusionFadeChecker.gameObject, i); e.Aim = Copy(occ.aimOcclusionFadeChecker.gameObject, i); }
                eyes.Add(e);
            }
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }
        private static Transform Copy(GameObject g, int i) { var c = Object.Instantiate(g, g.transform.parent); c.name = "LocalCoop_" + g.name + (i + 1); made.Add(c); return c.transform; }
        /// <summary>FMOD 支持多个听者，每名额外玩家放一个，枪声按最近的人算。</summary>
        private static GameObject AddEar(Player p) { var g = new GameObject("LocalCoop_Ear" + (p.Index + 1)); g.transform.SetParent(p.Duck.transform, false); g.transform.localPosition = Vector3.up * 2f; g.AddComponent<FMODUnity.StudioListener>(); return g; }

        public static void Clear()
        {
            if (built) RenderPipelineManager.beginCameraRendering -= BeforeCamera; built = false;
            foreach (var g in made) if (g != null) Object.Destroy(g); made.Clear(); eyes.Clear(); owner.Clear(); off.Clear(); if (main != null) main.rect = mainRect; main = null; hurtGlow = null; night = null;
        }

        /// <summary>原版相机在 LateUpdate 里由 Cinemachine 摆好，额外相机照它的角度和距离跟自己的角色。</summary>
        public static void Late()
        {
            if (!built || main == null) return; Whole(Coop.FullScreenUi); var gc = LevelManager.Instance.GameCamera; var vt = gc.mainVCam.transform; var arm = vt.position - gc.transform.position;
            foreach (var p in Coop.Players)
            {
                if (p.Index == 0 || p.Cam == null || p.Duck == null) continue; var gun = p.Duck.GetGun(); float ads = p.Duck.AdsValue;
                var o = off[p] = Offset(p, off[p], Mathf.Lerp(5f, 5f * (gun != null ? gun.ADSAimDistanceFactor : 1.25f), ads), 0.5f, Time.deltaTime); var t = p.Cam.transform; Flat(vt, out var f, out var r);
                p.Shake = Vector3.Lerp(p.Shake, Vector3.zero, 1f - Mathf.Exp(-14f * Time.deltaTime)); t.rotation = vt.rotation; t.position = p.Duck.transform.position + Vector3.up * 0.5f + f * o.y + r * o.x + arm + p.Shake;
                p.Cam.fieldOfView = Widen(Mathf.Lerp(gc.defaultFOV, gc.adsFOV, ads)); p.Cam.nearClipPlane = main.nearClipPlane; p.Cam.farClipPlane = main.farClipPlane;
            }
            foreach (var p in Coop.Players) p.Glow = PlayerHurtVisual.hurtVisualOn ? Mathf.MoveTowards(p.Glow, 0, Time.deltaTime * 4f) : 0;
            foreach (var e in eyes) Look(e, gc);
        }
        /// <summary>整屏界面打开时，背景只留玩家 1 的画面并铺满，原版的背景模糊才正常。</summary>
        private static void Whole(bool on) { if (on == whole) return; whole = on; foreach (var p in Coop.Players) if (p.Cam != null) { if (p.Index == 0) p.Cam.rect = on ? mainRect : RectOf(p); else p.Cam.enabled = !on; } }
        private static bool whole;
        private static void Flat(Transform t, out Vector3 f, out Vector3 r) { f = t.forward; f.y = 0; f.Normalize(); r = t.right; r.y = 0; r.Normalize(); }

        /// <summary>镜头朝瞄准方向偏移。返回右、前两个方向的距离。</summary>
        public static Vector2 Offset(Player p, Vector2 now, float max, float factor, float dt)
        {
            var cam = p.Cam; Vector2 want; float sink = 0;
            if (cam == null) return now; var px = cam.pixelRect; Vector3 mid = Plane(p, px.center), top = Plane(p, new Vector2(px.center.x, px.yMax)), low = Plane(p, new Vector2(px.center.x, px.yMin)), c = Vector3.MoveTowards(mid, (top + low) * 0.5f, 5f); sink = Vector3.Distance(c, mid);
            if (p.Keyboard && InputManager.InputActived && !p.PanelOpen)
            { Flat(cam.transform, out var f, out var r); var v = Vector3.ClampMagnitude(Plane(p, LevelManager.Instance.InputManager.AimScreenPoint) - c, max); want = new Vector2(Vector3.Dot(v, r), Vector3.Dot(v, f)) * factor; }
            else want = p.Driver != null && !p.Keyboard ? p.Driver.Stick * max * factor : Vector2.zero;
            want.y -= sink; return Vector2.Lerp(now, want, Mathf.Clamp01(dt * 6f));
        }
        private static Vector3 Plane(Player p, Vector2 screen)
        { var pl = new Plane(Vector3.up, p.Duck.transform.position + Vector3.up * 0.5f); var ray = p.Cam.ScreenPointToRay(screen); return pl.Raycast(ray, out var d) ? ray.GetPoint(d) : p.Duck.transform.position; }

        private static void Look(Eye e, GameCamera gc)
        {
            var d = e.P.Duck; if (d == null || e.P.Cam == null) return; var fm = LevelManager.Instance.FogOfWarManager;
            if (e.Fow != null && fm != null && fm.mainVis != null)
            {
                bool all = !LevelManager.Instance.IsRaidMap || !LevelManager.Rule.FogOfWar; float t = Mathf.Clamp01(d.NightVisionAbility + (d.FlashLight ? 0.3f : 0f)), ang = d.ViewAngle * Mathf.Lerp(TimeOfDayController.NightViewAngleFactor, 1f, t), sense = d.SenseRange * Mathf.Lerp(TimeOfDayController.NightSenseRangeFactor, 1f, t), dist = Mathf.Max(d.ViewDistance * Mathf.Lerp(TimeOfDayController.NightViewDistanceFactor, 1f, t), sense - 2.5f);
                if (all) { ang = 360; sense = dist = 50; } if (e.P.Downed) { ang = 360; sense = dist = Mathf.Min(sense, 4f); } var v = e.Fow; float dt = Time.deltaTime;
                v.ViewAngle = Mathf.MoveTowards(v.ViewAngle, ang, 180f * dt); v.UnobscuredRadius = Mathf.MoveTowards(v.UnobscuredRadius, sense, 15f * dt); v.ViewRadius = Mathf.MoveTowards(v.ViewRadius, dist, 30f * dt); v.ObstacleMask = fm.mainVis.ObstacleMask;
                var dir = d.GetCurrentAimPoint() - d.transform.position; dir.y = 0; v.transform.position = d.transform.position + Vector3.up * fm.mianVisYOffset; if (dir.sqrMagnitude > 0.01f) v.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }
            if (e.Body != null) Point(e.Body, d.transform.position, e.P.Cam); if (e.Aim != null) Point(e.Aim, e.P.AimPoint, e.P.Cam);
        }
        private static void Point(Transform t, Vector3 at, Camera cam) { t.position = at; t.rotation = Quaternion.LookRotation(cam.transform.position - at); }

        /// <summary>迷雾的世界边界要盖住所有人。</summary>
        public static void FogBounds(FogOfWarManager m)
        {
            Vector3 lo = Vector3.one * 1e6f, hi = -lo; foreach (var p in Coop.Players) if (p.Duck != null) { lo = Vector3.Min(lo, p.Duck.transform.position); hi = Vector3.Max(hi, p.Duck.transform.position); }
            var c = (lo + hi) * 0.5f; c = new Vector3(Mathf.Round(c.x), Mathf.Round(c.y), Mathf.Round(c.z)); m.fogOfWar.UpdateWorldBounds(c, new Vector3(128f + (hi.x - lo.x) * 0.5f, 1f, 128f + (hi.z - lo.z) * 0.5f));
        }

        /// <summary>遮挡淡出用的是全局着色器参数，每台相机渲染前换成自己角色的。</summary>
        private static void BeforeCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (!owner.TryGetValue(cam, out var p) || p.Duck == null) return; Lens(p); if (!OcclusionFadeManager.FadeEnabled) return; var pos = p.Duck.transform.position; var aim = p.Index == 0 ? LevelManager.Instance.InputManager.InputAimPoint : p.AimPoint; var eye = cam.transform.position;
            Shader.SetGlobalVector(OcPos, pos); Shader.SetGlobalVector(OcViewDir, (pos - eye).normalized); Shader.SetGlobalVector(OcAim, aim); Shader.SetGlobalVector(OcAimDir, (aim - eye).normalized); Shader.SetGlobalFloat(OcHeight, pos.y + 0.25f); Shader.SetGlobalVector(CharPos, pos);
        }

        // ---- 受伤红边和夜视原本是全屏一份，按相机切换 ----
        private static Volume hurtGlow; private static NightVisionVisual night; private static readonly AccessTools.FieldRef<NightVisionVisual, int> nightType = AccessTools.FieldRefAccess<NightVisionVisual, int>("nightVisionType");
        private static int NightOf(Player p) { int n = p.Duck != null ? Mathf.RoundToInt(p.Duck.NightVisionType) : 0; return n >= night.nightVisionTypes.Length ? 1 : Mathf.Max(0, n); }
        private static void Lens(Player p)
        {
            if (hurtGlow != null) hurtGlow.weight = p.Glow; if (night == null) return; int want = NightOf(p); if (nightType(night) != want) { nightType(night) = want; night.Refresh(); } if (want > 0) night.nightVisionLight.position = p.Duck.transform.position + Vector3.up * 2f;
        }

        public static bool OffScreen(Vector3 w)
        { foreach (var p in Coop.Players) { if (p.Cam == null || !p.Alive) continue; var v = p.Cam.WorldToViewportPoint(w); if (v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1) return false; } return true; }
    }
}
