using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using Duckov.Utilities; using UnityEngine;
namespace FirstPerson
{
    /// <summary>
    /// 枪上的激光指向画面正中。配件自带的那条线，第一人称模组是顺着激光器的朝向画的：端枪时枪斜着，线就斜出去；抬头低头多一点、离墙近一点它还会整条关掉。
    /// 这里等它们都画完再摆一遍：从画面里看得见的那个激光器出发（枪是 View 另画的，和真枪位置不一样），到准星指着的地方，红点落在那里。只管自己手里的枪；俯视完全不碰。
    /// </summary>
    [DefaultExecutionOrder(31000)] // View 在 30000 算好画面里的枪在哪
    internal class Laser : MonoBehaviour
    {
        /// <summary>线多粗、落点多大：占画面高度的几分之几，远近看着一样粗。线算上两边的柔光，中间实的约占四成。开镜时线只留枪边一小截，点也缩小，不挡瞄准。</summary>
        internal static float Thin = 0.0115f, Dot = 0.0095f, AimDot = 0.0032f, Glow = 3.4f, Bright = 0.95f;
        internal Type Controller; internal Func<object> Me; internal Func<bool> First; const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        class Beam { public Component From; public LineRenderer Line; public GameObject Mark; public LayerMask Hit; public float Wide; public AnimationCurve Curve; public LineAlignment Face; public Vector3 Size; public float Ball; public bool Ours; public Material Mat; public Gradient Fade; public Color Core, Edge; }
        Material soft, halo; Texture2D softTex, haloTex; Transform spot; MeshRenderer spotR; Mesh disc; Color madeCore, madeEdge; readonly Gradient fade = new Gradient(), white = new Gradient(); readonly GradientColorKey[] hue = new GradientColorKey[2]; readonly GradientAlphaKey[] see = new GradientAlphaKey[3];
        readonly List<Beam> beams = new List<Beam>(); readonly RaycastHit[] hits = new RaycastHit[24]; readonly Vector3[] ends = new Vector3[2]; readonly Keyframe[] keys = new Keyframe[2]; readonly AnimationCurve wide = new AnimationCurve(), slim = new AnimationCurve(); readonly Keyframe[] thinner = new Keyframe[3]; LineRenderer air; Material solid; Transform held; float look; PropertyInfo inspecting; Func<bool> on; bool bound;

        void Find(ItemAgent_Gun gun)
        {
            if (gun.transform == held && Time.unscaledTime < look) return; look = Time.unscaledTime + 0.3f; if (gun.transform != held) { Undo(); beams.Clear(); held = gun.transform; }
            beams.RemoveAll(b => b.From == null || b.Line == null);
            foreach (var c in gun.GetComponentsInChildren<MonoBehaviour>(false))
            {
                if (!(c is TecLazer) && !(c is Accessory_Lazer) || beams.Any(b => b.From == c)) continue; var t = c.GetType(); var line = t.GetField("lineRenderer", Any)?.GetValue(c) as LineRenderer; if (line == null) continue;
                var mark = t.GetField("hitMarker", Any)?.GetValue(c) as GameObject; var hit = t.GetField("hitLayers", Any)?.GetValue(c); float ball = 0; if (mark != null) foreach (var f in mark.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh != null) ball = Mathf.Max(ball, Vector3.Scale(f.sharedMesh.bounds.size, f.transform.lossyScale).magnitude / 1.73f);
                beams.Add(new Beam { From = c, Line = line, Mark = mark, Hit = hit is LayerMask m && m != 0 ? m : (LayerMask)(GameplayDataSettings.Layers.damageReceiverLayerMask | GameplayDataSettings.Layers.wallLayerMask | GameplayDataSettings.Layers.groundLayerMask), Wide = line.widthMultiplier, Curve = line.widthCurve, Face = line.alignment, Mat = line.sharedMaterial, Fade = line.colorGradient, Core = Hue(line, mark, "_CenterColor"), Edge = Hue(line, mark, "_GlowColor"), Size = mark != null ? mark.transform.localScale : Vector3.one, Ball = ball });
            }
        }

        /// <summary>配件自己的激光是什么颜色：中间一种，两边光晕一种。亮得超过 1 的压回来，游戏画出来也是这么泛白的。没有这两项的取落点那个球的颜色。</summary>
        static Color Hue(LineRenderer line, GameObject mark, string name)
        {
            var c = line.startColor; var m = line.sharedMaterial; var ball = mark != null ? mark.GetComponentInChildren<Renderer>(true)?.sharedMaterial : null;
            if (m != null && m.HasProperty(name)) { c = m.GetColor(name); if (c.maxColorComponent > 1) return new Color(c.r / (1 + c.r), c.g / (1 + c.g), c.b / (1 + c.b)); } else if (ball != null && ball.HasProperty("_BaseColor")) c = ball.GetColor("_BaseColor");
            float top = Mathf.Max(c.maxColorComponent, 0.01f); return new Color(c.r / top, c.g / top, c.b / top);
        }

        /// <summary>线分两层。里面是实心的，写深度，赶在不透明的那一批里画：战争迷雾按深度盖画面，不写深度的东西后面要是天空，整条就没了。外面套一层柔光，半透明，横着中间实、两边虚。
        /// 落点是一圈细暗边加外面的光晕，亮草地前也认得出。</summary>
        bool Make(Color core, Color edge)
        {
            if (soft != null && core == madeCore && edge == madeEdge) return true; var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit"); var clear = Shader.Find("Sprites/Default"); if (shader == null || clear == null) return false; Scrap(); madeCore = core; madeEdge = edge; const int N = 64;
            softTex = new Texture2D(4, N, TextureFormat.RGBA32, true) { name = "FirstPerson_Beam", wrapMode = TextureWrapMode.Clamp }; for (int y = 0; y < N; y++) { float r = Mathf.Abs((y + 0.5f) / N * 2 - 1), k = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.26f, 0.5f, r)); var c = Color.Lerp(edge, core, k); c.a = Mathf.Max(k, 0.4f * Mathf.Pow(1 - r, 1.4f)); for (int x = 0; x < 4; x++) softTex.SetPixel(x, y, c); } softTex.Apply();
            haloTex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "FirstPerson_Spot", wrapMode = TextureWrapMode.Clamp }; float rim = 1 / Glow; for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float r = new Vector2((x + 0.5f) / N * 2 - 1, (y + 0.5f) / N * 2 - 1).magnitude, dark = 0.6f * Mathf.Clamp01(1 - Mathf.Abs(r - rim * 1.12f) / (rim * 0.42f)), glow = 0.6f * Mathf.Pow(Mathf.Clamp01(1 - r), 1.3f); var c = dark > glow ? edge * 0.12f : edge; c.a = Mathf.Max(dark, glow); haloTex.SetPixel(x, y, c); } haloTex.Apply();
            solid = new Material(shader) { name = "FirstPerson_Beam", renderQueue = 2500 }; solid.SetColor("_BaseColor", core * 1.35f); solid.SetFloat("_ZWrite", 1); solid.SetFloat("_Cull", 0); soft = new Material(clear) { name = "FirstPerson_BeamGlow", mainTexture = softTex }; halo = new Material(clear) { name = "FirstPerson_Spot", mainTexture = haloTex };
            var l = new GameObject("FirstPerson_BeamGlow"); DontDestroyOnLoad(l); air = l.AddComponent<LineRenderer>(); air.sharedMaterial = soft; air.useWorldSpace = true; air.alignment = LineAlignment.View; air.positionCount = 2; air.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; air.receiveShadows = false; air.enabled = false;
            const int S = 32; var v = new Vector3[S + 1]; var uv = new Vector2[S + 1]; var tri = new int[S * 3]; uv[0] = Vector2.one / 2; // 用圆的，方的四个角会在天空前露出一块
            for (int i = 0; i < S; i++) { float a = i * 2 * Mathf.PI / S; v[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a)); uv[i + 1] = (Vector2)v[i + 1] / 2 + uv[0]; tri[i * 3] = 0; tri[i * 3 + 1] = (i + 1) % S + 1; tri[i * 3 + 2] = i + 1; }
            disc = new Mesh { name = "FirstPerson_Spot", vertices = v, uv = uv, colors = Enumerable.Repeat(Color.white, S + 1).ToArray(), triangles = tri };
            var g = new GameObject("FirstPerson_Spot"); DontDestroyOnLoad(g); spot = g.transform; g.AddComponent<MeshFilter>().sharedMesh = disc; spotR = g.AddComponent<MeshRenderer>(); spotR.sharedMaterial = halo; spotR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; spotR.receiveShadows = false; spotR.enabled = false; hue[0] = new GradientColorKey(Color.white, 0); hue[1] = new GradientColorKey(Color.white, 1); return true;
        }
        void Scrap() { if (air != null) Destroy(air.gameObject); air = null; if (spot != null) Destroy(spot.gameObject); spot = null; spotR = null; foreach (var o in new UnityEngine.Object[] { solid, soft, halo, softTex, haloTex, disc }) if (o != null) Destroy(o); soft = halo = null; }

        void LateUpdate()
        {
            if (spotR != null) spotR.enabled = air.enabled = false; var main = CharacterMainControl.Main; var gun = main != null ? main.GetGun() : null; var cam = Camera.main; var me = Me(); if (gun == null || cam == null || me == null || !First() || Push.Busy) { Undo(); return; }
            Find(gun); if (beams.Count == 0) return; float tall = 2 * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2);
            if (!bound) { bound = true; inspecting = Controller.GetProperty("IsInspectingWeapon", Any); var m = Controller.Assembly.GetType("FirstPersonCamera.LaserPatchCore")?.GetMethod("GetLaserEnabled", Any); if (m != null) on = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), m); }
            bool show = main.IsAiming() && !gun.IsReloading() && !(inspecting?.GetValue(me) is bool i && i) && (on == null || on()); // 换弹、检视时枪不对着前面；它的开关激光键照样有用
            var eye = cam.transform; float w = Mathf.SmoothStep(0, 1, View.Aim); bool half = main.HasNearByHalfObsticle();
            foreach (var b in beams)
            {
                if (b.From == null || b.Line == null) continue; b.Ours = true; bool own = Make(b.Core, b.Edge); if (!show) { b.Line.enabled = false; if (b.Mark != null && b.Mark.activeSelf) b.Mark.SetActive(false); continue; }
                const float far = 200; bool hit = Meet(eye.position, eye.forward, far, b.Hit, main, half, out float d); var to = eye.position + eye.forward * (hit ? d : far); var from = View.Warp.MultiplyPoint3x4(b.Line.transform.position); float near = Vector3.Dot(from - eye.position, eye.forward);
                b.Line.enabled = near > 0.01f && (hit ? d : far) > near + 0.15f; b.Line.useWorldSpace = true; b.Line.alignment = LineAlignment.View; /* 原来是跟着激光器转的扁带子，斜着看枪边那截就没了 */ /* 线头不真画到落点：停在准星那条视线上离枪不远处，画面里是同一条线。真画到几十米外，两头粗细差三十多倍，枪边那截就断成虚线，还会被隔板切断 */ float tip = Mathf.Min(hit ? d : far, near * 1.5f); b.Line.positionCount = 2; ends[0] = from; ends[1] = Vector3.Lerp(from, eye.position + eye.forward * tip, Mathf.Lerp(1, 0.29f, w)); /* 开镜只画枪边一小截，不挡瞄准；这材质不认透明度，只能真的截短 */ tip = Vector3.Dot(ends[1] - eye.position, eye.forward); b.Line.SetPositions(ends);
                float thin = near * Thin * tall, thick = tip * Thin * tall, up = thick - thin; keys[0] = new Keyframe(0, thin, up, up); keys[1] = new Keyframe(1, thick, up, up); wide.keys = keys; b.Line.widthMultiplier = 1; b.Line.widthCurve = wide; /* 直着变粗；原来的曲线两头是平的，枪边那截会细到断成虚线 */
                if (own && b.Line.enabled)
                {
                    b.Line.sharedMaterial = solid; b.Line.colorGradient = white; const float Core = 0.40f; thinner[0] = new Keyframe(0, thin * Core * 0.45f, 0, 0); thinner[1] = new Keyframe(0.45f, Mathf.Lerp(thin, thick, 0.45f) * Core); thinner[2] = new Keyframe(1, thick * Core * (1 - w)); slim.keys = thinner; b.Line.widthCurve = slim; // 枪口那头细一点、淡一点；开镜时另一头也收掉
                    air.gameObject.layer = b.Line.gameObject.layer; air.SetPositions(ends); air.widthMultiplier = 1; air.widthCurve = wide; see[0] = new GradientAlphaKey(Bright * 0.3f, 0); see[1] = new GradientAlphaKey(Bright, 0.4f); see[2] = new GradientAlphaKey(Mathf.Lerp(Bright, 0, w), 1); fade.SetKeys(hue, see); air.colorGradient = fade; air.enabled = true;
                }
                if (b.Mark == null) continue; if (b.Mark.activeSelf != hit) b.Mark.SetActive(hit); if (!hit) continue; // 端着时点也贴在准星视线的近处，画面里还是正中：树叶没有碰撞，真放在树干上会被叶子盖住。开镜时放回原处，让准星挡着它
                float at = w < 0.5f ? Mathf.Min(d, near * 1.5f) : d, big = at * tall * Mathf.Lerp(Dot, AimDot, w); var spotAt = eye.position + eye.forward * at; b.Mark.transform.position = spotAt; if (b.Ball > 0) b.Mark.transform.localScale = b.Size * (big / b.Ball);
                if (!own || w >= 0.5f) continue; spot.SetPositionAndRotation(spotAt + eye.forward * (at * 0.03f), eye.rotation); spot.localScale = Vector3.one * (big / 2 * Glow); spotR.gameObject.layer = b.Mark.layer; spotR.enabled = true;
            }
        }

        /// <summary>准星指着的第一样东西有多远。自己的身体、贴着蹲的矮墙、看不见的人都穿过去，和原版的激光一样。</summary>
        bool Meet(Vector3 at, Vector3 way, float far, LayerMask layers, CharacterMainControl main, bool half, out float near)
        {
            near = far; bool any = false; int n = Physics.RaycastNonAlloc(at, way, hits, far, layers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i]; if (h.distance >= near) continue; var r = h.collider.GetComponent<DamageReceiver>(); if (half && (GameplayDataSettings.LayersData.IsLayerInLayerMask(h.collider.gameObject.layer, GameplayDataSettings.Layers.halfObsticleLayer) || r != null && r.isHalfObsticle)) continue;
                var who = r != null && r.health != null ? r.health.TryGetCharacter() : null; if (who != null && (who == main || who.characterModel != null && who.characterModel.invisable)) continue; near = h.distance; any = true;
            }
            return any;
        }

        /// <summary>回到俯视、换枪、停用：粗细、颜色、红点大小还回去，接着由它们自己画。</summary>
        void Undo()
        {
            foreach (var b in beams) { if (!b.Ours) continue; b.Ours = false; if (b.Line != null) { b.Line.widthCurve = b.Curve; b.Line.widthMultiplier = b.Wide; b.Line.alignment = b.Face; b.Line.sharedMaterial = b.Mat; b.Line.colorGradient = b.Fade; b.Line.useWorldSpace = false; b.Line.enabled = false; b.From?.GetType().GetField("localPoints", Any)?.SetValue(b.From, null); } if (b.Mark != null) { b.Mark.transform.localScale = b.Size; b.Mark.SetActive(false); } }
        }
        void OnDisable() => Undo();
        void OnDestroy() => Scrap();
    }
}
