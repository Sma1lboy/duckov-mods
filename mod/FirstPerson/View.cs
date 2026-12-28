using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using UnityEngine; using UnityEngine.Rendering;
namespace FirstPerson
{
    /// <summary>
    /// 枪和手用自己的视野。第一人称模组里枪和场景共用 70 度，离眼睛近的枪尾、机匣盖被拉得又宽又长。
    /// 做法：视野变窄和「沿镜头方向把深度压扁」画出来一模一样，所以不加镜头，只把枪和手的每块网格换个矩阵再画一遍。原来那块改成只投影子。
    /// 枪的真实位置一点没动，弹道、瞄准、别的模组读到的都是原样；画面正中那条线压扁以后还在正中，瞄准线不会偏。
    /// </summary>
    [DefaultExecutionOrder(30000)] // 它在 10000 摆枪，我们的手在 20000
    internal class View : MonoBehaviour
    {
        /// <summary>竖着的视野（度）和整把枪往前推多少（米）。推远了，枪尾和照门的大小才差得少。</summary>
        internal static float HipFov = 48, HipPush = 0.12f, AimFov = 37, AimPush = 0.42f, RailPush = 0.70f, DotFov = 42, DotPush = 0.10f, GlassFov = 42, GlassPush = 0.13f;
        internal Type Controller; internal Func<object> Me; internal Hands Hands; internal static float Aim; internal static bool Tube, Rail; internal static Matrix4x4 Warp = Matrix4x4.identity;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static; FieldInfo aimed;
        readonly Dictionary<Renderer, ShadowCastingMode> mine = new Dictionary<Renderer, ShadowCastingMode>(); readonly List<MeshRenderer> all = new List<MeshRenderer>(); readonly List<Material> mats = new List<Material>(); readonly List<Renderer> gone = new List<Renderer>(); MaterialPropertyBlock block; Transform held;
        internal Guns.MagPart Mag; Renderer magFrom; Transform[] magWhole; Material dark; float look; bool told; Matrix4x4 magTo = Matrix4x4.identity;

        /// <summary>这把枪的弹匣：和枪身一块的拆成两块画，本来就单独的整个挪。换枪、换皮以后重新认。</summary>
        void Find(ItemAgent_Gun gun)
        {
            if (Time.unscaledTime < look) return; look = Time.unscaledTime + 0.5f; var m = Hands.Single(gun) ? null : Guns.GunFit.Magazine(gun); if (m == null && Mag == null && told) return; told = true; if (m != null && ReferenceEquals(m, Mag)) return; Mag = m; magFrom = m?.From != null ? m.From.GetComponent<Renderer>() : null; magWhole = m?.Whole.Select(f => f.transform).ToArray();
            Debug.Log("[FirstPerson] " + gun.name + (m == null ? " 没有能拿下来的弹匣，换弹只动手" : " 弹匣：" + m.How + "，插口 " + m.At.ToString("F3")));
        }

        void LateUpdate()
        {
            var main = CharacterMainControl.Main; var gun = main != null ? main.GetGun() : null; var cam = Camera.main; var me = Me?.Invoke();
            if (gun != null && First != null) Keep(gun);
            if (Push.Busy || gun == null || cam == null || me == null || !First()) { Undo(); return; } if (held != gun.transform) { Undo(); held = gun.transform; look = 0; told = false; Mag = null; magFrom = null; magWhole = null; } Find(gun);
            aimed ??= Controller.GetField("adsPoseBlend", Any); Aim = aimed != null ? Mathf.Clamp01((float)aimed.GetValue(me)) : 0; float w = Mathf.SmoothStep(0, 1, Aim);
            var slot = gun.Item != null ? gun.Item.Slots?["Scope"] : null; int sight = slot != null && slot.Content != null ? slot.Content.TypeID : 0; bool dot = Clean.IsDot(sight), glass = Tube || sight != 0 && !dot; // 装了瞄具就凑近看，机瞄要推远才不挡
            float fov = Mathf.Lerp(HipFov, glass ? GlassFov : dot ? DotFov : AimFov, w), push = Mathf.Lerp(HipPush, glass ? GlassPush : dot ? DotPush : Rail ? RailPush : AimPush, w), k = Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Tan(fov * Mathf.Deg2Rad / 2);
            var eye = Matrix4x4.TRS(cam.transform.position, cam.transform.rotation, Vector3.one); Pin(me, gun); Glow.Update(cam.transform); var kick = Hands != null ? Hands.Kick : Matrix4x4.identity;
            Warp = eye * Matrix4x4.Scale(new Vector3(1, 1, 1 / k)) * Matrix4x4.Translate(new Vector3(0, 0, push)) * kick * eye.inverse;
            magTo = Mag != null && Hands != null ? held.localToWorldMatrix * Hands.MagMove * held.worldToLocalMatrix : Matrix4x4.identity; bool moved = Mag != null && Hands != null && Hands.MagOut > 0.001f;
            gun.GetComponentsInChildren(false, all); foreach (var r in all) Draw(r, cam, moved); Flash(gun.muzzle);
        }
        internal Func<bool> First;

        void Draw(MeshRenderer r, Camera cam, bool moved)
        {
            if (!r.enabled || r.forceRenderingOff) return; var f = r.GetComponent<MeshFilter>(); var mesh = f != null ? f.sharedMesh : null; if (mesh == null) return;
            if (r.shadowCastingMode != ShadowCastingMode.ShadowsOnly) { mine[r] = r.shadowCastingMode; r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; } else if (!mine.ContainsKey(r)) return; // 本来就只投影子的，不是给人看的
            r.GetSharedMaterials(mats); block ??= new MaterialPropertyBlock(); if (r.HasPropertyBlock()) r.GetPropertyBlock(block); else block.Clear(); bool lit = Glow.On >= 0; var m = Warp * r.localToWorldMatrix; int subs = mesh.subMeshCount; bool split = moved && r == magFrom;
            if (moved && magWhole != null) foreach (var t in magWhole) if (t != null && r.transform.IsChildOf(t)) { m = Warp * magTo * r.localToWorldMatrix; break; }
            for (int i = 0; i < mats.Count; i++)
            {
                if (mats[i] == null) continue; if (lit) Glow.Put(block, mats[i]); var rp = new RenderParams(mats[i]) { camera = cam, layer = r.gameObject.layer, renderingLayerMask = r.renderingLayerMask, receiveShadows = r.receiveShadows, shadowCastingMode = ShadowCastingMode.Off, matProps = block, lightProbeUsage = lit ? LightProbeUsage.CustomProvided : LightProbeUsage.BlendProbes };
                if (split)
                {
                    int s = Mathf.Min(i, subs - 1); Graphics.RenderMesh(rp, Mag.Body, s, m); if (Mag.Mag.GetIndexCount(s) > 0) Graphics.RenderMesh(rp, Mag.Mag, s, Warp * magTo * r.localToWorldMatrix); if (i > 0 || Mag.Cap == null) continue;
                    if (dark == null) { dark = new Material(mats[i]); if (dark.HasProperty("_Tint")) dark.SetColor("_Tint", new Color(0.02f, 0.02f, 0.02f)); foreach (var n in new[] { "_Metallic", "_Smoothness" }) if (dark.HasProperty(n)) dark.SetFloat(n, 0); }
                    rp.material = dark; rp.matProps = null; Graphics.RenderMesh(rp, Mag.Cap, 0, Warp * held.localToWorldMatrix); continue;
                }
                Graphics.RenderMesh(rp, mesh, Mathf.Min(i, subs - 1), m);
            }
        }

        /// <summary>它有一层保护：开画前把枪钉回第一人称的位置，免得别的模组在最后关头挪枪。可这层保护退出第一人称就清掉，只有换枪才重新登记；切回来还是同一把枪时就没了，
        /// 皮肤商城给枪做的后坐动作会把枪拉回鸭子手上，看着像往右下掉了一截。这里发现没登记就替它登记。</summary>
        void Pin(object me, ItemAgent_Gun gun)
        {
            if (pinned == null) { if (noPin) return; pinned = Controller.GetField("fullRateViewModelGun", Any); pin = Controller.GetMethod("RefreshWeaponViewModelFullRateGuard", Any); if (pinned == null || pin == null) { noPin = true; pinned = null; Debug.LogWarning("[FirstPerson] 找不到它钉枪的那层保护，切换视角后枪可能会偏"); return; } }
            if (Time.unscaledTime < pinAt || ReferenceEquals(pinned.GetValue(me), gun)) return; pinAt = Time.unscaledTime + 0.2f; pin.Invoke(me, new object[] { gun });
        }
        FieldInfo pinned; MethodInfo pin; bool noPin; float pinAt;

        /// <summary>枪口的火光挂在真枪口上，跟着画面里的枪口走。真枪口不动，子弹从那里出。</summary>
        void Flash(Transform muzzle) { if (muzzle == null) return; var at = Warp.MultiplyPoint3x4(muzzle.position); foreach (Transform c in muzzle) if (c.GetComponentInChildren<ParticleSystem>() != null || c.GetComponent<Light>() != null) c.position = at; }

        /// <summary>它进、出第一人称时都把手里的网格一律打开，枪上本来藏着的（换过外形的原版枪身、装了配件该藏的零件）会露出来，和看得见的叠在一起。平时记着哪些是藏着的，切换后藏回去。
        /// 「~」开头的是皮肤商城的枪模，精细版和简化版由它自己换，不管；激光点一闪一闪，也不管。</summary>
        void Keep(ItemAgent_Gun gun)
        {
            bool now = First(); if (gun != kept) { kept = gun; was = now; off.Clear(); again = 0; noted = Time.unscaledTime + 0.3f; } if (now != was) { was = now; again = 20; }
            if (again > 0) { again--; foreach (var r in off) if (r != null && r.enabled) r.enabled = false; noted = Time.unscaledTime + 0.25f; return; }
            if (Time.unscaledTime < noted) return; noted = Time.unscaledTime + 0.25f; gun.GetComponentsInChildren(true, any); off.Clear(); foreach (var r in any) if (!r.enabled && r.name[0] != '~' && !r.name.StartsWith("FirstPerson_") && !r.name.StartsWith("FPC_") && !r.name.Contains("HitMarker")) off.Add(r);
        }
        readonly List<MeshRenderer> any = new List<MeshRenderer>(), off = new List<MeshRenderer>(); float noted; int again; bool was; ItemAgent_Gun kept;

        void Undo() { if (mine.Count == 0) { held = null; return; } foreach (var kv in mine) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value; mine.Clear(); held = null; Warp = Matrix4x4.identity; }
        void OnDisable() { Undo(); if (dark != null) Destroy(dark); }
    }
}
