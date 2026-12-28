using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Reflection; using ItemStatsSystem; using UnityEngine;
namespace FirstPerson
{
    /// <summary>接在工坊的 FirstPersonCamera（3785095584）上：别的模组加的枪它没有参数，照同类枪借一份，再按两把枪瞄准线的高低左右挪正；我们换过外形的枪由 Fix 摆正。没装它就什么都不做。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        Type api, controller; float next; bool off; object done; Hands hands; View view; Push push; Func<bool> isFirst; readonly Fix fix = new Fix(); readonly Style style = new Style(); readonly Dictionary<int, int> lent = new Dictionary<int, int>(); readonly HashSet<int> lentAim = new HashSet<int>(); readonly Dictionary<int, Vector2?> lines = new Dictionary<int, Vector2?>();

        void LateUpdate()
        {
            if (off || Time.unscaledTime < next) return; next = Time.unscaledTime + 0.1f;
            try { Look(); } catch (Exception e) { off = true; Debug.LogError("[FirstPerson] 和第一人称模组对不上，停用: " + (e.InnerException ?? e)); }
        }

        void OnDisable() { try { fix.Undo(); style.Undo(); Clean.Undo(); if (view != null) Destroy(view); if (push != null) Destroy(push); push = null; if (hands != null) Destroy(hands); hands = null; view = null; if (controller != null) Spin.Undo(controller, Me, Any); } catch (Exception e) { Debug.LogError("[FirstPerson] 还原失败: " + e); } }

        void Look()
        {
            if (api == null) { next = Time.unscaledTime + 2; api = Find("FirstPersonCameraAPI"); if (api == null) return; if (api.GetMethod("GetCurrentWeaponProfile") == null) { off = true; return; /* 老的那个第一人称模组，没有按枪存的参数 */ } controller = Find("FirstPersonCameraController"); }
            var main = CharacterMainControl.Main; var gun = main != null ? main.GetGun() : null; bool first = First(); if (push == null) { push = gameObject.AddComponent<Push>(); push.First = First; } if (!first) Clean.Undo(); if (gun == null || !first) { fix.Undo(); return; }
            var p = api.GetMethod("GetCurrentWeaponProfile").Invoke(null, null); if (p == null) return;
            int id = gun.Item.TypeID; var type = p.GetType(); if ((int)type.GetField("gunTypeId").GetValue(p) != id) return; // 刚换枪，它还没换过来
            var me = Me; Spin.Look(controller, me, Any); Clean.Look(controller, me, Any, main); if (hands == null) { hands = gameObject.AddComponent<Hands>(); hands.Controller = controller; hands.Me = () => Me; view = gameObject.AddComponent<View>(); view.Controller = controller; view.Me = () => Me; view.Hands = hands; hands.View = view; view.First = First; } if (!ReferenceEquals(p, done)) style.Undo(); if (!ReferenceEquals(p, done)) { fix.Undo(); done = p; Borrow(p, type, me, gun, id); }
            int source = lent.TryGetValue(id, out int b) ? b : id;
            fix.Look(p, gun, id, lentAim.Contains(id) ? source : null, (Vector3)controller.GetField("adsWeaponCamSpaceOffset", Any).GetValue(me));
            style.Look(p, gun.Item.Tags.Select(t => t.name), Hands.Single(gun), source);
        }
        bool First() { isFirst ??= (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), api.GetMethod("IsFirstPersonMode")); return isFirst(); }
        object Me => controller.GetProperty("Instance", Any)?.GetValue(null) ?? controller.GetField("Instance", Any)?.GetValue(null);

        void Borrow(object p, Type type, object me, ItemAgent_Gun gun, int id)
        {
            var fs = Lend.Fields(type); var blank = Activator.CreateInstance(type); if (Lend.Changed(p, blank, fs) >= Lend.Tuned) return;
            var all = (IDictionary)controller.GetField("weaponAnimationProfiles", Any).GetValue(me);
            foreach (int from in Lend.Donors(gun.Item.Tags.Select(t => t.name)))
            {
                if (from == id || !all.Contains(from) || Lend.Changed(all[from], blank, fs) < Lend.Tuned) continue;
                bool mine = !Same(p, blank, type, "adsPositionX") || !Same(p, blank, type, "adsPositionY"); lent[id] = from; if (!mine) lentAim.Add(id); int n = Lend.Fill(p, all[from], blank, fs); Vector2 move = Vector2.zero;
                if (!mine && Line(gun.transform, gun.muzzle) is Vector2 a && Line(from) is Vector2 b) { move = b - a; Add(p, type, "adsPositionX", move.x); Add(p, type, "adsPositionY", move.y); }
                Debug.Log($"[FirstPerson] {id} {gun.Item.DisplayName} 没有参数，照 {from} 填了 {n} 项，开镜位置挪 {move.x:0.000},{move.y:0.000}"); return;
            }
        }

        static Type Find(string n) => AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "FirstPersonCamera").Select(a => a.GetType("FirstPersonCamera." + n)).FirstOrDefault(t => t != null);
        static bool Same(object p, object blank, Type t, string f) => Lend.Same(t.GetField(f).GetValue(p), t.GetField(f).GetValue(blank));
        static void Add(object p, Type t, string f, float v) { var x = t.GetField(f); x.SetValue(p, (float)x.GetValue(p) + v); }

        Vector2? Line(int id)
        {
            if (lines.TryGetValue(id, out var v)) return v; var item = ItemAssetsCollection.GetPrefab(id); var g = item != null ? item.AgentUtilities.GetPrefab("Handheld") as ItemAgent_Gun : null;
            return lines[id] = g != null ? Line(g.transform, g.GetSocket("Muzzle", false)) /* 不能用 muzzle，它没有时会往预制件里加节点 */ : null;
        }
        /// <summary>瞄准线：左右取枪口，高低取枪身最高处。枪自己的坐标，配件不算。ponytail: 用包围盒，照门特别矮或提把很高的枪会偏，看着不对的单独调。</summary>
        static Vector2? Line(Transform root, Transform muzzle)
        {
            if (muzzle == null) return null; float top = float.MinValue, big = 0; Matrix4x4 to = root.worldToLocalMatrix;
            foreach (var m in root.GetComponentsInChildren<MeshFilter>()) // 最大的那块网格就是枪身
            {
                var r = m.GetComponent<Renderer>(); if (m.sharedMesh == null || r == null || !r.enabled) continue; var b = m.sharedMesh.bounds; float size = Vector3.Scale(b.size, m.transform.lossyScale).magnitude; if (size <= big) continue; big = size; top = float.MinValue;
                for (int i = 0; i < 8; i++) top = Mathf.Max(top, to.MultiplyPoint3x4(m.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1)))).y);
            }
            return big > 0 ? new Vector2(root.InverseTransformPoint(muzzle.position).x, top) : (Vector2?)null;
        }
    }
}
