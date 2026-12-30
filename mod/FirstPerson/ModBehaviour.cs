using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Reflection; using ItemStatsSystem; using UnityEngine;
namespace FirstPerson
{
    /// <summary>接在工坊的 FirstPersonCamera（3785095584）上：别的模组加的枪它没有参数，照同类枪借一份，再按两把枪瞄准线的高低左右挪正；我们换过外形的枪由 Fix 摆正。没装它就什么都不做。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        Type api, controller; float next; bool off; object done; Hands hands; Roll roll; SceneCues cues; Sky sky; View view; Push push; DefaultView defaultView; ControlHint controlHint; Recoil recoil; Laser laser;
        void OnEnable() { if (defaultView == null) defaultView = gameObject.AddComponent<DefaultView>(); if (controlHint == null) { controlHint = gameObject.AddComponent<ControlHint>(); controlHint.DefaultView = defaultView; } Range.Attach(gameObject); CoverSight.Attach(gameObject); SightStyle.Attach(gameObject); } Func<bool> isFirst; readonly Fix fix = new Fix(); readonly Style style = new Style(); readonly Dictionary<int, int> lent = new Dictionary<int, int>(); readonly HashSet<int> lentAim = new HashSet<int>(); readonly Dictionary<int, Vector2?> lines = new Dictionary<int, Vector2?>();

        void LateUpdate()
        {
            if (!off) { if (controller != null) { RecoilOption.Ensure(); SightModeOption.Ensure(); SkyOption.Ensure(); SceneCuesOption.Ensure(); } try { Clean.Frame(); Size(); } catch (Exception e) { off = true; Debug.LogError("[FirstPerson] 停用: " + e); } } if (off || Time.unscaledTime < next) return; next = Time.unscaledTime + 0.1f;
            try { Look(); } catch (Exception e) { off = true; Debug.LogError("[FirstPerson] 和第一人称模组对不上，停用: " + (e.InnerException ?? e)); }
        }

        /// <summary>枪挂在鸭子手上，角色换了模型、调了大小，枪就跟着一起变大变小，照门和准星全离开画面正中。第一人称里枪一律按原来的大小；回到俯视、换枪、停用时还回去。</summary>
        void Size()
        {
            var main = CharacterMainControl.Main; var gun = main != null && api != null && controller != null && First() ? main.GetGun() : null; var t = gun != null ? gun.transform : null;
            if (sized != t) { SizeBack(); if (t != null) { sized = t; sizedWas = t.localScale; } } if (t == null || t.parent == null) return;
            var s = t.parent.lossyScale; if (Mathf.Min(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) < 1e-3f) return; var want = new Vector3(sizedWas.x / s.x, sizedWas.y / s.y, sizedWas.z / s.z); if (t.localScale != want) t.localScale = want;
        }
        void SizeBack() { if (sized != null) sized.localScale = sizedWas; sized = null; } Transform sized; Vector3 sizedWas;

        internal static void Restore(string part, Action undo)
        {
            try { undo(); }
            catch (Exception e) { Debug.LogError("[FirstPerson] 还原失败 " + part + ": " + e); }
        }

        void Remove<T>(ref T component) where T : MonoBehaviour
        {
            var old = component;
            component = null;
            if (old == null) return;
            Restore(typeof(T).Name, () => { old.enabled = false; Destroy(old); });
        }

        void OnDisable()
        {
            Restore("开镜模式", () => SightStyle.Detach(gameObject));
            Restore("掩体", () => CoverSight.Detach(gameObject));
            Restore("射程", () => Range.Detach(gameObject));
            Restore("枪身缩放", SizeBack);
            Restore("瞄具位置", fix.Undo);
            Restore("持枪姿势", style.Undo);
            Restore("视角效果", Clean.Undo);
            Remove(ref view);
            Remove(ref push);
            Remove(ref defaultView);
            Remove(ref controlHint);
            Remove(ref recoil);
            Remove(ref laser);
            Remove(ref cues);
            Remove(ref sky);
            Remove(ref roll);
            Remove(ref hands);
            Restore("后坐选项", RecoilOption.Undo);
            Restore("入口提示选项", SceneCuesOption.Undo);
            Restore("天空选项", SkyOption.Undo);
            Restore("转枪按键", Spin.Undo);
            done = null;
            next = 0;
        }

        void Look()
        {
            if (api == null) { next = Time.unscaledTime + 2; api = Find("FirstPersonCameraAPI"); if (api == null) return; if (api.GetMethod("GetCurrentWeaponProfile") == null) { off = true; return; /* 老的那个第一人称模组，没有按枪存的参数 */ } controller = Find("FirstPersonCameraController"); if (controller == null || api.GetMethod("IsFirstPersonMode") == null) { off = true; return; } if (controller.GetMethod("IsProceduralScopeDoubleRenderLensAttachmentType", Any) is MethodInfo lens && lens.IsStatic) Clean.Lens = (Func<int, bool>)Delegate.CreateDelegate(typeof(Func<int, bool>), lens); }
            var main = CharacterMainControl.Main; var gun = main != null ? main.GetGun() : null; bool first = First(); if (push == null) { push = gameObject.AddComponent<Push>(); push.First = First; }
            if (cues == null) { cues = gameObject.AddComponent<SceneCues>(); cues.First = First; }
            if (sky == null) { sky = gameObject.AddComponent<Sky>(); sky.Controller = controller; sky.Me = () => Me; sky.First = First; }
            if (view == null) { view = gameObject.AddComponent<View>(); view.Controller = controller; view.Me = () => Me; view.First = First; }
            DefaultView.TryInstall(); if (!first || main == null) Clean.Undo(); if (gun == null || !first) { fix.Undo(); return; }
            var p = api.GetMethod("GetCurrentWeaponProfile").Invoke(null, null); if (p == null) return;
            int id = gun.Item.TypeID; var type = p.GetType(); if ((int)type.GetField("gunTypeId").GetValue(p) != id) return; // 刚换枪，它还没换过来
            var me = Me; if (!Clean.Alive(me)) { Clean.Undo(); return; } Spin.Look(controller, me, Any); Clean.Look(controller, me, Any, main); if (hands == null) { hands = gameObject.AddComponent<Hands>(); hands.Controller = controller; hands.Me = () => Me; view.Hands = hands; hands.View = view; roll = gameObject.AddComponent<Roll>(); roll.Controller = controller; roll.Me = () => Me; roll.First = First; roll.Hands = hands; recoil = gameObject.AddComponent<Recoil>(); recoil.Controller = controller; recoil.Me = () => Me; recoil.First = First; laser = gameObject.AddComponent<Laser>(); laser.Controller = controller; laser.Me = () => Me; laser.First = First; } if (!ReferenceEquals(p, done)) style.Undo(); if (!ReferenceEquals(p, done)) { fix.Undo(); done = p; Borrow(p, type, me, gun, id); }
            int source = lent.TryGetValue(id, out int b) ? b : id;
            fix.Look(p, gun, id, lentAim.Contains(id) ? source : null, (Vector3)controller.GetField("adsWeaponCamSpaceOffset", Any).GetValue(me));
            style.Look(p, gun.Item.Tags.Select(t => t.name), Hands.Single(gun), source, PistolHands.IsPistol(gun)); Recoil.Read(); style.Ring(Recoil.Radius(gun));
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
