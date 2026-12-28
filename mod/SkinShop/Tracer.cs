using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SkinShop
{
    /// <summary>弹道：笔直、干净的曳光。复制一份游戏原来的子弹，只给尾迹换颜色，再叠一根细亮芯；长度、速度、伤害、碰撞都和原来一样。</summary>
    internal class Tracer : MonoBehaviour
    {
        private static Transform box; public static Transform Box { get { if (box == null) { var g = new GameObject("SkinShop_Prefabs"); g.SetActive(false); DontDestroyOnLoad(g); box = g.transform; } return box; } }
        private static readonly Dictionary<string, Projectile> made = new Dictionary<string, Projectile>(); private static readonly Dictionary<string, Look> looks = new Dictionary<string, Look>(); private static readonly FieldInfo others = typeof(Projectile).GetField("otherTrails", BindingFlags.Instance | BindingFlags.NonPublic);
        public string Key; private Look look; private Projectile shot; private Vector3 from; private bool flying;

        public static Projectile Prefab(Projectile src, Look look)
        {
            if (src == null) src = Duckov.Utilities.GameplayDataSettings.Prefabs.DefaultBullet; if (src == null || src.GetComponent<Tracer>() != null) return src; string k = src.GetInstanceID() + "|" + look.Key; if (made.TryGetValue(k, out var p) && p != null) return p;
            p = Instantiate(src, Box); p.name = src.name + "_Storm"; looks[k] = look; p.gameObject.AddComponent<Tracer>().Key = k; var P = look.P; var more = others?.GetValue(p) as List<TrailRenderer>;
            foreach (var t in p.GetComponentsInChildren<TrailRenderer>(true))
            {
                // 亮芯必须登记进游戏的尾迹清单，子弹重复使用时才会一起清掉，不会拉出一条错线
                if (more != null) { var c = Instantiate(t, t.transform.parent); c.name = "core"; c.widthMultiplier = t.widthMultiplier * 0.32f; Paint(c, Color.Lerp(P.Bolt, Color.white, 0.75f), 6, 1); more.Add(c); }
                Paint(t, P.Bolt, 1.3f, 0.5f);
            }
            foreach (var l in p.GetComponentsInChildren<SodaPointLight>(true)) l.LightColor = Fx.Hot(P.Bolt, Mathf.Min(1, l.LightColor.maxColorComponent)); return made[k] = p;
        }
        private static void Paint(TrailRenderer t, Color c, float bright, float alpha)
        {
            var m = new Material(t.sharedMaterial) { hideFlags = HideFlags.HideAndDontSave }; if (m.HasProperty("_GlowColor")) { m.SetColor("_GlowColor", c); m.SetColor("_CenterColor", Fx.Hot(c, bright)); m.SetColor("_EmissionColor", Fx.Hot(c, bright * 0.4f)); } if (m.HasProperty("_NoiseAffactAlpha")) m.SetFloat("_NoiseAffactAlpha", 0);   // 去掉原版的噪点，线条更干净
            t.sharedMaterial = m; t.startColor = new Color(1, 1, 1, alpha); t.endColor = new Color(1, 1, 1, 0);
        }
        private void OnEnable() { shot = GetComponent<Projectile>(); looks.TryGetValue(Key ?? "", out look); flying = false; }
        private void LateUpdate() { if (!flying) { flying = true; from = transform.position; } }
        private void OnDisable()
        {
            if (!flying || look == null || !Fx.Any || shot == null) return; flying = false; var d = transform.position - from; float len = d.magnitude;
            if (len > 0.2f && len < shot.context.distance - 0.6f) Fx.I.Spark(transform.position, -d / len, look);
        }
    }
}
