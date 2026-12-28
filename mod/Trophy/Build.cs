using System;
using System.Collections.Generic;
using System.Linq;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Trophy
{
    /// <summary>屋子本身：墙、地板、灯。全部用代码搭，和靶场同一套着色器。</summary>
    internal sealed partial class Room
    {
        private Transform land; private Material paint; private readonly Dictionary<(Color, bool), Material> pots = new Dictionary<(Color, bool), Material>(); private VolumeProfile air; private SodaPointLight bulb; public Transform Land => land; private const float Back1 = 6;
        private Vector3 Put(float x, float z, float y = 0) => Far + turn * new Vector3(x, y, z);
        public static Color Hex(int v) => new Color((v >> 16) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);

        private void Build()
        {
            if (Ui.Font == null) Ui.Font = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>().Where(t => t.gameObject.scene.IsValid()).Select(t => t.font).FirstOrDefault(f => f != null); if (Ui.GlassMat == null) Ui.GlassMat = Resources.FindObjectsOfTypeAll<LeTai.Asset.TranslucentImage.TranslucentImage>().Where(g => g.gameObject.scene.IsValid()).Select(g => g.material).FirstOrDefault(m => m != null);
            var f = GameCamera.Instance.renderCamera.transform.forward; f.y = 0; turn = Quaternion.LookRotation(f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward); land = new GameObject("land").transform; land.SetParent(transform, false); land.SetPositionAndRotation(Far, turn);
            var src = FindObjectsOfType<MeshRenderer>().Where(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "SodaCraft/SodaLit").Select(r => r.sharedMaterial).FirstOrDefault(); paint = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            foreach (var t in new[] { "_MainTex", "_NormalMap", "_MetallicSmoothness", "_EmissionMap", "_CoverageAlbedo", "_CoverageNormal", "_CoverageMask" }) if (paint.HasProperty(t)) paint.SetTexture(t, null); paint.shaderKeywords = new string[0]; foreach (var t in new[] { "_Coverageon", "_CoverageLevel", "_TempratureLerp", "_OverlayMethod", "_ORGNormalIntensity", "_ORGSmoothIntensity", "_ORGMetallicIntensity", "_Metallic" }) if (paint.HasProperty(t)) paint.SetFloat(t, 0); if (paint.HasProperty("_CoverageColor")) paint.SetColor("_CoverageColor", new Color(1, 1, 1, 0)); if (paint.HasProperty("_EmissionColor")) paint.SetColor("_EmissionColor", Color.black); if (paint.HasProperty("_Smoothness")) paint.SetFloat("_Smoothness", 0.15f);
            bulb = FindObjectsOfType<SodaPointLight>().FirstOrDefault(); Weather();

            Color wall = Hex(0x9A958A), panel = Hex(0x625E58), wood = Hex(0x9C7E62), dark = Hex(0x2B2522), cream = Hex(0xB9A98F); float mid = (Rgt - Lft) / 2, all = Rgt + Lft;
            Box("ground", mid, 1, all + 4, 14, -0.5f, 0.98f, dark, "Ground"); int n = 0; for (float x = -Lft; x < Rgt; x += 0.62f) for (float z = -5.4f - n % 3 * 1.1f; z < Back1; z += 3.3f) { n++; float a = Mathf.Max(z, -5.4f), b = Mathf.Min(z + 3.28f, Back1); if (b - a < 0.1f) continue; Box("plank", x + 0.31f, (a + b) / 2, 0.605f, b - a, -0.005f, 0.05f, Shade(wood, 0.72f + n * 37 % 11 * 0.022f), null); } // 木地板，一条条错缝
            Box("back", mid, Back1 + 0.4f, all + 2, 0.8f, 5, 10, wall, "Wall"); Box("skirt", mid, Back1 - 0.04f, all, 0.1f, 0.14f, 0.28f, dark, null); Box("beam", mid, Back1 - 0.4f, all, 0.8f, 4.22f, 0.3f, dark, null);
            Box("side", -Lft - 5, 0.5f, 10, 13, 5, 10, panel, "Wall"); Box("side", Rgt + 5, 0.5f, 10, 13, 5, 10, panel, "Wall"); Solid(mid, -4.6f, all, 0.6f, 2);
            Box("rug", 0, 1.1f, 9.6f, 3.6f, 0.028f, 0.03f, Hex(0x6A2F2A), null); Box("rug", 0, 1.1f, 9.1f, 3.1f, 0.034f, 0.03f, Hex(0x7E3B33), null); Bench(-6.4f, 0.2f, wood, dark); Bench(6.4f, 0.2f, wood, dark); Plant(-Lft + 0.8f, 1.6f, cream, dark); Plant(Rgt - 0.9f, 3.6f, cream, dark); Lamp(-3, 0.8f, 9, Warm * 0.8f, 3); Lamp(3, 0.8f, 9, Warm * 0.8f, 3);
        }
        /// <summary>暖一点、暗一点的屋里光。阳光、雾、镜头角度原版都读后期体积，放一个优先的就行，拆掉就恢复。</summary>
        private void Weather()
        {
            var old = FindObjectOfType<Volume>(); var g = new GameObject("air"); g.transform.SetParent(land, false); if (old != null) g.layer = old.gameObject.layer; var v = g.AddComponent<Volume>(); v.isGlobal = true; v.priority = 9999; air = ScriptableObject.CreateInstance<VolumeProfile>(); var fog = air.Add<SodaCraft.SunFogTD>(); fog.enable.Override(true); fog.clipPlanes.Override(new Vector2(900, 1000));
            var l = air.Add<SodaCraft.LightControl>(); l.enable.Override(true); l.skyColor.Override(new Color(0.8f, 0.74f, 0.68f)); l.equatorColor.Override(new Color(0.68f, 0.61f, 0.55f)); l.groundColor.Override(new Color(0.42f, 0.32f, 0.25f)); l.sunColor.Override(new Color(1, 0.86f, 0.7f)); l.sunIntensity.Override(1.1f); l.fowColor.Override(Color.white); l.SodaLightTint.Override(Color.white); l.sunRotation.Override(Quaternion.LookRotation(turn * new Vector3(0.35f, -0.9f, 0.75f)).eulerAngles);
            var d = air.Add<UnityEngine.Rendering.Universal.DepthOfField>(); d.mode.Override(UnityEngine.Rendering.Universal.DepthOfFieldMode.Off); d.gaussianMaxRadius.Override(1.5f); d.highQualitySampling.Override(true); focus = d; air.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true); air.Add<UnityEngine.Rendering.Universal.WhiteBalance>(true); var bl = air.Add<UnityEngine.Rendering.Universal.Bloom>(); bl.threshold.Override(1.4f); bl.intensity.Override(0.25f); bl.clamp.Override(5); air.Add<UnityEngine.Rendering.Universal.SplitToning>(true); air.Add<UnityEngine.Rendering.Universal.LiftGammaGain>(true); air.Add<UnityEngine.Rendering.Universal.ShadowsMidtonesHighlights>(true); /* 原版按时辰调色，清早整片发紫，屋里一律归零 */ v.sharedProfile = air;
        }
        private UnityEngine.Rendering.Universal.DepthOfField focus;
        /// <summary>把比 at 远一段的地方虚掉。k 为 0 就是全清楚。</summary>
        public void Blur(float k, float at) { if (focus == null) return; focus.mode.value = k > 0.01f ? UnityEngine.Rendering.Universal.DepthOfFieldMode.Gaussian : UnityEngine.Rendering.Universal.DepthOfFieldMode.Off; focus.gaussianStart.Override(at + Mathf.Lerp(9, 0.9f, k)); focus.gaussianEnd.Override(at + Mathf.Lerp(14, 3f, k)); }
        public static readonly Color Warm = new Color(1, 0.86f, 0.68f);
        public SodaPointLight Lamp(float x, float z, float size, Color c, float y) { if (bulb == null) return null; var l = Instantiate(bulb, land); l.name = "lamp"; l.transform.localPosition = new Vector3(x, y, z); l.transform.localScale = Vector3.one * size; l.enviromentTint = false; l.LightColor = c; l.gameObject.SetActive(true); return l; }
        public static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1);
        public Material Pot(Color c, bool glow = false)
        {
            if (pots.TryGetValue((c, glow), out var m)) return m; m = pots[(c, glow)] = new Material(paint); foreach (var p in new[] { "_Tint", "_MaskTint", "_BaseColor" }) if (m.HasProperty(p)) m.SetColor(p, c); if (glow && m.HasProperty("_EmissionColor")) { if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", Texture2D.whiteTexture); m.SetColor("_EmissionColor", c); } return m;
        }
        public GameObject Box(string name, float x, float z, float w, float l, float y, float h, Color c, string layer, bool glow = false)
        { var g = Shape(PrimitiveType.Cube, new Vector3(x, y, z), new Vector3(w, h, l), Vector3.zero, c, glow); g.name = name; if (layer != null) { g.AddComponent<BoxCollider>(); g.layer = LayerMask.NameToLayer(layer); } return g; }
        public GameObject Shape(PrimitiveType kind, Vector3 at, Vector3 size, Vector3 turned, Color c, bool glow = false) { var g = GameObject.CreatePrimitive(kind); DestroyImmediate(g.GetComponent<Collider>()); g.transform.SetParent(land, false); g.transform.localPosition = at; g.transform.localEulerAngles = turned; g.transform.localScale = size; g.GetComponent<Renderer>().sharedMaterial = Pot(c, glow); return g; }
        /// <summary>看不见的墙。</summary>
        public void Solid(float x, float z, float w, float l, float h) { var g = new GameObject("solid") { layer = LayerMask.NameToLayer("Wall") }; g.transform.SetParent(land, false); g.transform.localPosition = new Vector3(x, h / 2, z); g.AddComponent<BoxCollider>().size = new Vector3(w, h, l); }
        private void Bench(float x, float z, Color top, Color leg) { Box("bench", x, z, 1.9f, 0.62f, 0.46f, 0.12f, top, null); foreach (int q in new[] { -1, 1 }) Box("leg", x + q * 0.72f, z, 0.12f, 0.5f, 0.2f, 0.4f, leg, null); Solid(x, z, 1.9f, 0.62f, 0.8f); }
        private void Plant(float x, float z, Color pot, Color soil) { Shape(PrimitiveType.Cylinder, new Vector3(x, 0.3f, z), new Vector3(0.62f, 0.3f, 0.62f), Vector3.zero, pot); Shape(PrimitiveType.Cylinder, new Vector3(x, 0.6f, z), new Vector3(0.54f, 0.01f, 0.54f), Vector3.zero, soil); for (int k = 0; k < 11; k++) { float a = k * 137.5f, up = 34 + k * 53 % 38, len = 0.8f + k * 29 % 7 * 0.07f; var q = Quaternion.Euler(0, a, 0) * Quaternion.Euler(90 - up, 0, 0); var g = Shape(PrimitiveType.Sphere, new Vector3(x, 0.62f, z) + q * Vector3.up * len * 0.5f, new Vector3(0.17f, len, 0.05f), q.eulerAngles, Shade(Hex(0x4F7A48), 0.75f + k % 4 * 0.13f)); g.name = "leaf"; } Solid(x, z, 0.7f, 0.7f, 1); }
        /// <summary>墙上的射灯：一根短杆、一个灯头，灯口发亮。真正照在东西上的光由 Pool 放。</summary>
        public void Spot(float x, bool lit) { float z = Back1 - 1.05f; Shape(PrimitiveType.Cylinder, new Vector3(x, 3.98f, z), new Vector3(0.05f, 0.12f, 0.05f), Vector3.zero, Hex(0x1E1C1B)); var h = new Vector3(-38, 0, 0); var at = new Vector3(x, 3.8f, z + 0.02f); Shape(PrimitiveType.Cylinder, at, new Vector3(0.22f, 0.17f, 0.22f), h, Hex(0x262322)); if (lit) Shape(PrimitiveType.Cylinder, at + Quaternion.Euler(h) * Vector3.down * 0.172f, new Vector3(0.17f, 0.004f, 0.17f), h, new Color(3.4f, 2.8f, 2f), true); }
        /// <summary>打在一件东西正面的一团光。</summary>
        public void Pool(Vector3 at, float size, float power) => Lamp(at.x, at.z - 0.35f, size, Warm * power, at.y + 0.18f);
        /// <summary>贴在后面的一片柔光。通透的东西靠它才看得到里面。</summary>
        public SpriteRenderer Halo(Vector3 at, float w, float h, Color c) { var s = new GameObject("halo").AddComponent<SpriteRenderer>(); s.sprite = Ui.Radial; s.color = c; s.transform.SetParent(land, false); s.transform.localPosition = at; var b = s.sprite.bounds.size; s.transform.localScale = new Vector3(w / b.x, h / b.y, 1); return s; }

        // ---- 墙上的字 ----
        /// <summary>贴在墙上或架子上的一块牌子。单位是厘米，左上角为原点。</summary>
        public RectTransform Plate(Vector3 at, float w, float h, float solid, float pitch = 0)
        {
            var g = new GameObject("plate", typeof(Canvas)); var c = g.GetComponent<Canvas>(); c.renderMode = RenderMode.WorldSpace; var r = (RectTransform)g.transform; r.SetParent(land, false); r.localPosition = at; r.localRotation = Quaternion.Euler(pitch, 0, 0); r.localScale = Vector3.one * 0.01f; r.sizeDelta = new Vector2(w, h); r.pivot = new Vector2(0.5f, 0.5f);
            var box = Ui.Node("box", r); box.Fill(); if (solid > 0) { var i = Ui.Img("glass", box, new Color(0.05f, 0.045f, 0.045f, solid)).Rounded(8); i.pixelsPerUnitMultiplier = 2.2f; i.rectTransform.Fill(); } return box;
        }
        public TextMeshProUGUI Write(Transform on, string s, float x, float y, float w, float size, Color c, TextAlignmentOptions how = TextAlignmentOptions.TopLeft, bool bold = false) { var t = Ui.Label("w", on, s, size, c, how); t.rectTransform.At(x, y, w, size * 1.3f); if (bold) t.fontStyle = FontStyles.Bold; return t; }
    }
}
