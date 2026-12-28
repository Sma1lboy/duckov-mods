using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>把当前角色模型复制一份放到地图外，用单独的相机拍到界面里。原角色完全不动。</summary>
    internal partial class DuckStage : MonoBehaviour
    {
        private static readonly Vector3 Far = new Vector3(0, -3000, 0);
        private Camera cam; private RenderTexture rt; private Transform pivot; private GameObject clone; private int layer = 31;
        public readonly Dictionary<string, Transform> Points = new Dictionary<string, Transform>();
        public string Info = ""; public float Zoom = 1, Drop = 0;

        // 角色的着色器只认主光和环境光。只在这台相机渲染的那一刻换成影棚光，渲染完立刻还原，地图里的光照不受影响。
        private struct Saved { public Light sun; public Color color; public float power; public Quaternion rot; public AmbientMode mode; public Color sky; public SphericalHarmonicsL2 probe; public bool fog; public Color eq, ground, unknown, tint; public float near, far; }
        private Saved saved; private bool lit;
        private void OnEnable() { RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += End; }
        private void OnDisable() { RenderPipelineManager.beginCameraRendering -= Begin; RenderPipelineManager.endCameraRendering -= End; Restore(); }
        private void Begin(ScriptableRenderContext _, Camera c)
        {
            if (c != cam || lit) return;
            saved = new Saved { mode = RenderSettings.ambientMode, sky = RenderSettings.ambientLight, probe = RenderSettings.ambientProbe, fog = RenderSettings.fog, sun = Sun() };
            saved.eq = RenderSettings.ambientEquatorColor; saved.ground = RenderSettings.ambientGroundColor; saved.unknown = Shader.GetGlobalColor("_SodaUnknowColor"); saved.tint = Shader.GetGlobalColor("SodaPointLight_EnviromentTint"); saved.near = Shader.GetGlobalFloat("SunFogNearDistance"); saved.far = Shader.GetGlobalFloat("SunFogFarDistance");
            Shader.SetGlobalColor("_SodaUnknowColor", Color.white); Shader.SetGlobalColor("SodaPointLight_EnviromentTint", Color.white); Shader.SetGlobalFloat("SunFogNearDistance", 9000); Shader.SetGlobalFloat("SunFogFarDistance", 9900);
            if (saved.sun != null) { saved.color = saved.sun.color; saved.power = saved.sun.intensity; saved.rot = saved.sun.transform.rotation; saved.sun.color = new Color(0.93f, 0.97f, 1f); saved.sun.intensity = 1.5f; saved.sun.transform.rotation = Quaternion.LookRotation(new Vector3(0.62f, -0.62f, -0.72f)); }
            var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(0.36f, 0.43f, 0.46f)); sh.AddDirectionalLight(new Vector3(0.9f, 0.25f, -0.3f).normalized, new Color(0.05f, 0.75f, 0.72f), 0.7f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.36f, 0.43f, 0.46f); RenderSettings.ambientProbe = sh; RenderSettings.fog = false; lit = true; Goggles(true);
        }
        private void End(ScriptableRenderContext _, Camera c) { if (c == cam) Restore(); }
        private void Restore()
        {
            if (!lit) return; lit = false; Goggles(false);
            if (saved.sun != null) { saved.sun.color = saved.color; saved.sun.intensity = saved.power; saved.sun.transform.rotation = saved.rot; }
            RenderSettings.ambientMode = saved.mode; RenderSettings.ambientLight = saved.sky; RenderSettings.ambientProbe = saved.probe; RenderSettings.fog = saved.fog;
            RenderSettings.ambientEquatorColor = saved.eq; RenderSettings.ambientGroundColor = saved.ground; Shader.SetGlobalColor("_SodaUnknowColor", saved.unknown); Shader.SetGlobalColor("SodaPointLight_EnviromentTint", saved.tint); Shader.SetGlobalFloat("SunFogNearDistance", saved.near); Shader.SetGlobalFloat("SunFogFarDistance", saved.far);
        }
        // 夜视和热成像是挂在渲染器上的，对所有镜头都生效，会把立绘变成灰底。拍立绘的那一刻关掉，拍完还原
        private static readonly System.Reflection.FieldInfo[] heat = { typeof(NightVisionVisual).GetField("thermalCharacterRednerFeature", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), typeof(NightVisionVisual).GetField("thermalBackgroundRednerFeature", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) };
        private NightVisionVisual goggles; private float nextGoggles; private readonly bool[] wasOn = new bool[2]; private float wasHot;
        private void Goggles(bool shoot)
        {
            if (shoot && goggles == null && Time.unscaledTime >= nextGoggles) { nextGoggles = Time.unscaledTime + 1; goggles = FindObjectOfType<NightVisionVisual>(); } if (goggles == null) return; if (shoot) { wasHot = Shader.GetGlobalFloat("ThermalOn"); Shader.SetGlobalFloat("ThermalOn", 0); } else Shader.SetGlobalFloat("ThermalOn", wasHot);
            for (int i = 0; i < 2; i++) { var f = heat[i]?.GetValue(goggles) as UnityEngine.Rendering.Universal.ScriptableRendererFeature; if (f == null) continue; if (shoot) { wasOn[i] = f.isActive; if (f.isActive) f.SetActive(false); } else if (wasOn[i]) f.SetActive(true); }
        }
        private Light sunCache;
        private Light Sun()
        {
            if (sunCache != null && sunCache.isActiveAndEnabled) return sunCache;
            return sunCache = RenderSettings.sun != null ? RenderSettings.sun : FindObjectsOfType<Light>().Where(l => l.type == LightType.Directional).OrderByDescending(l => l.intensity).FirstOrDefault();
        }

        public Texture Setup(int w, int h)
        {
            for (int i = 31; i >= 8; i--) if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) { layer = i; break; }
            transform.position = Far; pivot = new GameObject("pivot").transform; pivot.SetParent(transform, false);
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam = new GameObject("cam").AddComponent<Camera>(); cam.transform.SetParent(transform, false);
            cam.cullingMask = 1 << layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.clear; cam.targetTexture = rt; cam.fieldOfView = 20; cam.nearClipPlane = 0.1f; cam.farClipPlane = 40; cam.allowHDR = false; cam.depth = -50;
            var extra = cam.GetUniversalAdditionalCameraData(); extra.volumeLayerMask = 0; extra.renderPostProcessing = false; extra.renderShadows = false; // 不吃地图的昼夜、迷雾设置
            return rt;
        }

        public void Copy(CharacterMainControl who)
        {
            if (clone != null) Destroy(clone);
            Points.Clear(); var src = who.characterModel; if (src == null) return;
            // 先放进未激活的节点，复制品的脚本一次都不会运行
            var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(pivot, false);
            clone = Instantiate(src.gameObject, box.transform);
            // 眼睛、嘴、身体的颜色记在渲染器的 PropertyBlock 里，复制时不会带过来，要自己抄一遍；刚复制完，两边的顺序一样
            var from = src.GetComponentsInChildren<Renderer>(true); var to = clone.GetComponentsInChildren<Renderer>(true); var tone = new MaterialPropertyBlock(); if (from.Length == to.Length) for (int i = 0; i < from.Length; i++) if (from[i].HasPropertyBlock()) { from[i].GetPropertyBlock(tone); to[i].SetPropertyBlock(tone); }
            Point("Helmat", src.transform, src.HelmatSocket); Point("FaceMask", src.transform, src.FaceMaskSocket); Point("Armor", src.transform, src.ArmorSocket); Point("Backpack", src.transform, src.BackpackSocket);
            for (int pass = 0; pass < 4; pass++)
                foreach (var c in clone.GetComponentsInChildren<Component>(true).Reverse())
                    if (c != null && !(c is Transform) && !(c is Renderer && !(c is ParticleSystemRenderer) && !(c is TrailRenderer) && !(c is LineRenderer)) && !(c is MeshFilter) && !(c is Animator)) DestroyImmediate(c);
            foreach (var t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.renderingLayerMask = uint.MaxValue; if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true; }
            foreach (var a in clone.GetComponentsInChildren<Animator>(true)) { a.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.updateMode = AnimatorUpdateMode.UnscaledTime; a.applyRootMotion = false; }
            clone.transform.SetParent(pivot, false); clone.transform.localPosition = Vector3.zero; clone.transform.localRotation = Quaternion.identity; clone.SetActive(true); Destroy(box);
            pivot.localRotation = Quaternion.Euler(0, 24, 0);
            var rs = clone.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            Info = rs.Length + " 个部件";
            float top = 1.7f; if (rs.Length > 0) { top = rs.Max(r => r.bounds.max.y) - Far.y; Info += " top=" + top.ToString("0.00"); }
            top = Mathf.Clamp(top, 1f, 3f); float mid = top * 0.5f, dist = top * 0.7f * Zoom / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            cam.transform.localPosition = new Vector3(0, mid + top * 0.22f, dist); cam.transform.LookAt(Far + Vector3.up * (mid - top * Drop));
        }

        private void Point(string key, Transform root, Transform socket)
        {
            if (socket == null) return; var path = new Stack<int>();
            for (var t = socket; t != null && t != root; t = t.parent) path.Push(t.GetSiblingIndex());
            var c = clone.transform; foreach (var i in path) { if (i >= c.childCount) return; c = c.GetChild(i); }
            Points[key] = c;
        }

        public bool Viewport(string key, out Vector2 p)
        { p = default; if (!Points.TryGetValue(key, out var t) || t == null) return false; p = cam.WorldToViewportPoint(t.position); return true; }

        private void OnDestroy() { if (cam != null) cam.targetTexture = null; if (rt != null) { rt.Release(); Destroy(rt); } }
    }
}
