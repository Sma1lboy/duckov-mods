using System.Collections.Generic;
using UnityEngine;

namespace SkinShop
{
    /// <summary>没上皮肤的枪身上那几块透明的地方：钻窗的碎片和玻璃、半透明弹匣。和皮肤的 Crystal 分开，皮肤换配色不影响这里。</summary>
    internal static class Pane
    {
        private const int Rows = 8; private const byte Brass = 11;
        public static bool Is(byte z) => z >= 7 && z != Brass;
        public static int GroupOf(byte z) => z switch { 7 => 1, 8 => 3, 9 => 4, 10 => 5, 12 => 2, _ => 0 };
        public static Vector2 Uv(byte z, Vector2 uv) => z == 7 || z == 8 ? uv : new Vector2((z + 0.5f) / 16, 0.5f);

        private static Texture2D metalC, metalM, shardC, shardM, shardE, brushC, brushM; private static Shader glass, film;
        private static Texture2D Tex(int w, int h, bool linear, System.Func<int, int, Color> f, FilterMode filter) { var t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = filter }; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) t.SetPixel(x, y, f(x, y)); t.Apply(); return t; }
        /// <summary>一次建一张，可以分帧。</summary>
        public static IEnumerable<int> Textures()
        {
            if (shardM != null) yield break; Color K(float v, float blue = 0.03f) => new Color(v, v * (1 + blue), v * (1 + blue * 3), 1);
            metalC = Tex(16, 1, false, (x, _) => x switch { GunModel.Paint => K(0.3f), GunModel.Steel => K(0.66f), GunModel.Polymer => K(0.075f), GunModel.Dark => K(0.03f), GunModel.Trim => K(0.92f, 0.01f), GunModel.GlowZ => new Color(0.32f, 0.7f, 1), Brass => new Color(0.96f, 0.72f, 0.36f), _ => K(0.8f) }, FilterMode.Point); yield return 0;
            metalM = Tex(16, 1, true, (x, _) => new Color(x == GunModel.Polymer ? 0.0f : 1, 1, 1, x == GunModel.Polymer ? 0.42f : x == GunModel.Dark ? 0.5f : x == GunModel.Paint ? 0.88f : 0.875f), FilterMode.Point);
            // 拉丝钢：横向细纹，长短深浅不一
            var rnd = new System.Random(9); var line = new float[256]; for (int i = 0; i < 256; i++) line[i] = (float)rnd.NextDouble(); float Grain(int x, int y) => Mathf.Lerp(line[y], Mathf.PerlinNoise(x * 0.035f, y * 0.9f), 0.45f);
            brushC = Tex(256, 256, false, (x, y) => K(0.6f + 0.2f * Grain(x, y), 0.02f), FilterMode.Trilinear); yield return 0; brushM = Tex(256, 256, true, (x, y) => new Color(1, 1, 1, 0.66f + 0.2f * Grain(x, y)), FilterMode.Trilinear); brushC.wrapMode = brushM.wrapMode = TextureWrapMode.Repeat; brushC.anisoLevel = brushM.anisoLevel = 8; yield return 0;
            shardC = Tex(64, Rows, false, (x, y) =>
            {
                if (y == 4) { float h = x / 63f; var f = new[] { new Color(1, 0.16f, 0.05f), new Color(1, 0.55f, 0.08f), new Color(0.35f, 0.95f, 0.7f), new Color(0.12f, 0.4f, 1), new Color(0.5f, 0.15f, 1) }; float p = h * 3.999f; int n = (int)p; var c = Color.Lerp(f[n], f[n + 1], p - n); c.a = 1; return c; }      // 色散：红橙到蓝紫
                return y switch { 0 => K(0.98f, 0.004f), 1 => K(0.88f, 0.02f), 2 => new Color(0.6f, 0.72f, 0.86f), 3 => new Color(0.2f, 0.24f, 0.31f), 6 => new Color(0.87f, 0.94f, 1), _ => K(1, 0) };
            }, FilterMode.Bilinear);
            shardE = Tex(64, Rows, false, (x, y) => { var c = shardC.GetPixel(x, y) * (y == 4 ? 1 : 0.06f); c.a = 1; return c; }, FilterMode.Bilinear);      // 色散自己带一点光，暗处也看得见
            shardM = Tex(4, 4, true, (_, __) => new Color(0.98f, 1, 1, 0.92f), FilterMode.Bilinear);
        }

        /// <summary>0 金属，1 碎片，2 发光，3 叠片，4 玻璃，5 烟色玻璃，6 拉丝钢。</summary>
        public static Material[] Materials(Material src, List<Object> trash)
        {
            foreach (var _ in Textures()) { } Material Solid(Texture2D c, Texture2D m, Texture2D e, float emit) { var x = new Material(src) { hideFlags = HideFlags.HideAndDontSave }; x.SetTexture("_MainTex", c); x.SetTexture("_NormalMap", null); x.SetTexture("_MetallicSmoothness", m); x.SetTexture("_EmissionMap", e); x.SetColor("_Tint", Color.white); x.SetColor("_MaskTint", Color.white); x.SetFloat("_Metallic", 1); x.SetFloat("_Smoothness", 1); x.SetColor("_EmissionColor", new Color(emit, emit, emit, 1)); trash.Add(x); return x; }
            if (glass == null) glass = Shader.Find("Universal Render Pipeline/Particles/Lit");
            if (film == null) film = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Material Clear(Color c, float smooth, int queue, bool lit = false) { var x = new Material(lit ? glass : film) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue }; x.SetOverrideTag("RenderType", "Transparent"); x.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); if (lit) x.EnableKeyword("_ALPHAPREMULTIPLY_ON"); x.SetFloat("_Surface", 1); x.SetFloat("_SrcBlend", lit ? 1 : 5); x.SetFloat("_DstBlend", 10); x.SetFloat("_ZWrite", 0); x.SetFloat("_Cull", 2); x.SetFloat("_Metallic", 0); x.SetFloat("_Smoothness", smooth); x.SetColor("_BaseColor", c); trash.Add(x); return x; }
            return new[] { Solid(metalC, metalM, null, 0), Solid(shardC, shardM, shardE, 0.4f), Solid(metalC, metalM, metalC, 0.6f), Clear(new Color(0.92f, 0.96f, 1, 0.12f), 0.97f, 3002, true), Clear(new Color(0.8f, 0.9f, 1, 0.02f), 0.985f, 3006), Clear(new Color(0.02f, 0.028f, 0.036f, 0.28f), 0.985f, 3005), Solid(brushC, brushM, null, 0) };
        }
    }
}
