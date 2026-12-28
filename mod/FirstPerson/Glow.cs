using UnityEngine;
namespace FirstPerson
{
    /// <summary>只照手里的枪和手的补光。不加灯，场景和敌人照不到：枪是 View 自己画的，这里给它单独一份环境光，左上方一道柔光，右后方一道淡的轮廓光。
    /// 亮度跟着现场走：太阳、天光多亮就给多少，头顶有遮挡时不算太阳，所以夜里和室内会跟着暗，不会自己发亮。</summary>
    internal static class Glow
    {
        /// <summary>整体、柔光、轮廓光各是现场亮度的几倍；Metal 是金属感留多少（枪的贴图全按金属做，周围没东西可反射就是一片黑）。</summary>
        internal static float Base = 0.14f, Key = 0.48f, Rim = 0.45f, Metal = 0.75f, On = 1;
        static float night, open = 1, want = 1, look; static readonly int[] A = { Shader.PropertyToID("unity_SHAr"), Shader.PropertyToID("unity_SHAg"), Shader.PropertyToID("unity_SHAb") }, B = { Shader.PropertyToID("unity_SHBr"), Shader.PropertyToID("unity_SHBg"), Shader.PropertyToID("unity_SHBb") }; static readonly int C = Shader.PropertyToID("unity_SHC"), M = Shader.PropertyToID("_Metallic");
        static readonly Vector4[] a = new Vector4[3], b = new Vector4[3]; static Vector4 c; internal static float Level;

        /// <summary>夜里的补光颜色（偏蓝绿）和强度，相对现场亮度。</summary>
        internal static Color Moon = new Color(0.55f, 0.95f, 1f); internal static float Night = 0.10f, NightRim = 0.38f;
        static float metal = 0.75f, lamp, lampAt; static int scenes = -1; static SodaPointLight[] soda = new SodaPointLight[0]; static Light[] real = new Light[0]; static readonly System.Reflection.FieldInfo Ball = typeof(SodaPointLight).GetField("lightRenderer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        /// <summary>开着手电、站在灯下，补光就回到白天那套，按灯有多亮算。全场找灯要几十毫秒，换场景时才找一次。</summary>
        static void Lamps(Vector3 at)
        {
            int now = UnityEngine.SceneManagement.SceneManager.sceneCount * 31 + UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle; if (now != scenes) { scenes = now; soda = Object.FindObjectsOfType<SodaPointLight>(true); real = Object.FindObjectsOfType<Light>(true); lampAt = 0; }
            if (Time.unscaledTime > lampAt)
            {
                lampAt = Time.unscaledTime + 0.15f; var me = CharacterMainControl.Main; float sum = me != null && me.FlashLight ? 0.45f : 0;
                foreach (var l in soda) if (l != null && l.isActiveAndEnabled && Ball?.GetValue(l) is Renderer b && b != null && b.enabled) { float far = b.bounds.extents.x, d = Vector3.Distance(at, l.transform.position); if (d < far) sum += Mathf.Min(1, l.LightColor.maxColorComponent) * Mathf.Pow(1 - d / far, l.FallOff); }
                foreach (var l in real) if (l != null && l.isActiveAndEnabled && l.type != LightType.Directional) { float d = Vector3.Distance(at, l.transform.position); if (d < l.range && (l.type != LightType.Spot || Vector3.Angle(l.transform.forward, at - l.transform.position) < l.spotAngle / 2)) sum += Mathf.Min(1, l.intensity) * (1 - d / l.range); }
                want2 = Mathf.Clamp01(sum) * 0.8f;
            }
            lamp = Mathf.MoveTowards(lamp, want2, Time.deltaTime * 2);
        }
        static float want2;
        /// <summary>每格算一次。</summary>
        internal static void Update(Transform eye)
        {
            if (Time.unscaledTime > look) { look = Time.unscaledTime + 0.2f; want = Physics.Raycast(eye.position, Vector3.up, 25, Duckov.Utilities.GameplayDataSettings.Layers.wallLayerMask | Duckov.Utilities.GameplayDataSettings.Layers.groundLayerMask, QueryTriggerInteraction.Ignore) ? 0 : 1; } open = Mathf.MoveTowards(open, want, Time.deltaTime * 2);
            Color sky = RenderSettings.ambientSkyColor, mid = RenderSettings.ambientEquatorColor, low = RenderSettings.ambientGroundColor; var s = RenderSettings.sun; Color sun = s != null && s.isActiveAndEnabled ? s.color * s.intensity * open : Color.black; Color all = sky * 0.5f + mid * 0.3f + low * 0.2f + sun * 0.35f;
            float grey = all.grayscale; Level = grey; night = Mathf.MoveTowards(night, TimeOfDayController.Instance != null && TimeOfDayController.Instance.AtNight ? 1 : 0, Time.deltaTime * 0.3f); if (night > 0) Lamps(eye.position); else lamp = 0;
            Color day = all * Mathf.Lerp(0.425f, 0.3f, open) + new Color(grey, grey, grey) * 0.5f; // 颜色跟着现场，但别太染
            float dark = night * (1 - lamp); Color fill = Color.Lerp(day, Moon * (grey * Night), dark), rim = Color.Lerp(day, Moon * (grey * NightRim), dark); metal = Mathf.Lerp(Metal, 0.95f, dark); float own = Mathf.Lerp(1, 0.55f, dark); // 夜里画面整个压暗过，枪也得跟着暗，只留一道淡淡的边
            var sh = new UnityEngine.Rendering.SphericalHarmonicsL2(); sh.AddAmbientLight((sky * 0.3f + mid * 0.5f + low * 0.2f) * own); sh.AddDirectionalLight(Vector3.up, sky, 0.35f * own); sh.AddAmbientLight(fill * (Base * On)); sh.AddDirectionalLight(eye.TransformDirection(new Vector3(-0.55f, 0.75f, -0.45f)).normalized, fill, Key * On); sh.AddDirectionalLight(eye.TransformDirection(new Vector3(0.85f, 0.35f, 0.45f)).normalized, rim, Rim * On);
            for (int i = 0; i < 3; i++) { a[i] = new Vector4(sh[i, 3], sh[i, 1], sh[i, 2], sh[i, 0] - sh[i, 6]); b[i] = new Vector4(sh[i, 4], sh[i, 5], sh[i, 6] * 3, sh[i, 7]); } c = new Vector4(sh[0, 8], sh[1, 8], sh[2, 8], 1);
        }
        internal static void Put(MaterialPropertyBlock p, Material m) { for (int i = 0; i < 3; i++) { p.SetVector(A[i], a[i]); p.SetVector(B[i], b[i]); } p.SetVector(C, c); if (On > 0 && m.HasProperty(M)) p.SetFloat(M, m.GetFloat(M) * metal); }
    }
}
