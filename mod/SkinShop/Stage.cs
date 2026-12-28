using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SkinShop
{
    /// <summary>影棚：在地图外单独打光拍枪，商城预览和开箱都用它。灯光只在这台相机渲染的一刻替换，随后还原。</summary>
    internal class Stage : MonoBehaviour
    {
        private static int made; private static readonly Vector3 Far = new Vector3(0, -3200, 0); public Camera Cam; public RenderTexture Out; /// <summary>灯光亮度，过场里压暗再亮起来。</summary>
        public float Lum = 1, Glare = 0.3f; /// <summary>主光和环境光。改装台上按台子的灯来，平时用默认的。Sun 不填就跟着镜头走。</summary>
        public Color SunC = new Color(1, 0.97f, 0.92f), Air = new Color(0.32f, 0.35f, 0.39f); public float SunI = 0.42f; public Quaternion? Sun; private Bloom bloom; private Volume volume; private int layer = 30; public int Layer => layer; private Light sun, own; private AmbientMode mode; private Color sky; private SphericalHarmonicsL2 probe; private bool fog, lit; private static readonly string[] Tints = { "_SodaUnknowColor", "SodaPointLight_EnviromentTint" }; private readonly Color[] kept = new Color[2]; private float near, far;

        /// <summary>按两倍尺寸渲染再缩小，细倒角才不会出锯齿。</summary>
        public static Stage Make(int w, int h)
        {
            var s = new GameObject("SkinShop_Stage").AddComponent<Stage>(); DontDestroyOnLoad(s.gameObject); for (int i = 31; i >= 8; i--) if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) { s.layer = i; break; }
            s.transform.position = Far + Vector3.right * (400 * (made++ % 16)); s.Out = new RenderTexture(w * 2, h * 2, 24, RenderTextureFormat.DefaultHDR) { filterMode = FilterMode.Bilinear }; s.Cam = new GameObject("cam").AddComponent<Camera>(); s.Cam.transform.SetParent(s.transform, false); s.Cam.cullingMask = 1 << s.layer; s.Cam.clearFlags = CameraClearFlags.SolidColor; s.Cam.backgroundColor = new Color(0.028f, 0.034f, 0.042f); s.Cam.targetTexture = s.Out; s.Cam.fieldOfView = 24; s.Cam.nearClipPlane = 0.05f; s.Cam.farClipPlane = 60; s.Cam.allowHDR = true; s.Cam.depth = -40;
            var u = s.Cam.GetUniversalAdditionalCameraData(); u.renderPostProcessing = true; u.volumeLayerMask = 1 << s.layer; u.volumeTrigger = s.Cam.transform; u.renderShadows = false; u.antialiasing = AntialiasingMode.None;
            var v = new GameObject("volume") { layer = s.layer }; v.transform.SetParent(s.transform, false); v.AddComponent<BoxCollider>().size = Vector3.one * 80; v.GetComponent<BoxCollider>().isTrigger = true; s.volume = v.AddComponent<Volume>(); s.volume.isGlobal = false; var p = s.volume.profile; var b = p.Add<Bloom>(true); b.threshold.value = 1.3f; b.intensity.value = 0.3f; s.bloom = b; b.scatter.value = 0.5f; b.clamp.value = 6; var t = p.Add<Tonemapping>(true); t.mode.value = TonemappingMode.Neutral; return s;
        }
        private void OnEnable() { RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += End; }
        private void OnDisable() { RenderPipelineManager.beginCameraRendering -= Begin; RenderPipelineManager.endCameraRendering -= End; Restore(); }
        private void Begin(ScriptableRenderContext _, Camera c)
        {
            if (c != Cam || lit) return; bloom.intensity.value = Glare; if (sun == null || !sun.isActiveAndEnabled) sun = RenderSettings.sun != null ? RenderSettings.sun : FindObjectsOfType<Light>().Where(l => l.type == LightType.Directional).OrderByDescending(l => l.intensity).FirstOrDefault();
            if (own == null) { own = new GameObject("key").AddComponent<Light>(); own.transform.SetParent(transform, false); own.type = LightType.Directional; own.enabled = false; }
            mode = RenderSettings.ambientMode; sky = RenderSettings.ambientLight; probe = RenderSettings.ambientProbe; fog = RenderSettings.fog; for (int i = 0; i < 2; i++) { kept[i] = Shader.GetGlobalColor(Tints[i]); Shader.SetGlobalColor(Tints[i], Color.white); } near = Shader.GetGlobalFloat("SunFogNearDistance"); far = Shader.GetGlobalFloat("SunFogFarDistance"); Shader.SetGlobalFloat("SunFogNearDistance", 9000); Shader.SetGlobalFloat("SunFogFarDistance", 9900);
            if (sun != null) { keep = (sun.color, sun.intensity, sun.transform.rotation); sun.color = SunC; sun.intensity = SunI * Lum; sun.transform.rotation = Sun ?? Cam.transform.rotation * Quaternion.Euler(38, 32, 0); }
            var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(Air * Lum); RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Air * Lum; RenderSettings.ambientProbe = sh; RenderSettings.fog = false; lit = true;
        }
        private (Color c, float i, Quaternion r) keep;
        private void End(ScriptableRenderContext _, Camera c) { if (c == Cam) Restore(); }
        private void Restore()
        {
            if (!lit) return; lit = false; if (sun != null) { sun.color = keep.c; sun.intensity = keep.i; sun.transform.rotation = keep.r; } RenderSettings.ambientMode = mode; RenderSettings.ambientLight = sky; RenderSettings.ambientProbe = probe; RenderSettings.fog = fog; for (int i = 0; i < 2; i++) Shader.SetGlobalColor(Tints[i], kept[i]); Shader.SetGlobalFloat("SunFogNearDistance", near); Shader.SetGlobalFloat("SunFogFarDistance", far);
        }

        /// <summary>摆一把枪。look 为空就是没皮肤的样子，和手里拿的一样：开着新枪模就换新枪模，没备好时先是原来的枪。返回的节点以枪的中心为轴，可以直接转。</summary>
        public Transform Gun(int type, Look look, Vector3 at)
        {
            var pivot = new GameObject("gun").transform; pivot.SetParent(transform, false); pivot.localPosition = at; var src = ItemAssetsCollection.GetPrefab(type).ItemGraphic; var box = new GameObject("box"); box.SetActive(false); var g = Instantiate(src.gameObject, box.transform);       // 先放进未激活的节点，脚本一次都不会运行
            for (int k = 0; k < 4; k++) foreach (var c in g.GetComponentsInChildren<Component>(true).Reverse()) if (c != null && !(c is Transform) && !(c is MeshFilter) && !(c is MeshRenderer)) DestroyImmediate(c);
            foreach (var t in g.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = layer; if (t.name.StartsWith("ShowIf_")) t.gameObject.SetActive(false); else if (t.name.StartsWith("HideIf_")) t.gameObject.SetActive(true); } g.transform.SetParent(pivot, false); g.transform.localPosition = new Vector3(0, -0.06f, -0.21f); g.transform.localRotation = Quaternion.identity; Destroy(box);
            if (look != null) Skinned.Put(g, type, look, true); else PlainGun.Put(g, type); return pivot;
        }
        private void OnDestroy() { if (Cam != null) Cam.targetTexture = null; if (Out != null) { Out.Release(); Destroy(Out); } if (volume != null) Destroy(volume.profile); }
    }
}
