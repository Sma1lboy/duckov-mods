using System.Collections.Generic;
using System.Linq;
using Duckov.UI;
using Motion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SkinShop
{
    /// <summary>让手里的枪活起来：开火后坐、换弹、检视。只有玩家自己的枪。姿势只存在于画面里（见 Frame），不改任何数值。
    /// 零件按名字找（~bolt、~mag……），所以 StormGun 和 PlainGun 都能用；原版枪没有零件，只有整枪的动作。</summary>
    internal class GunAct : MonoBehaviour
    {
        /// <summary>测试用：逐项关掉，量各花多少时间。</summary>
        internal static bool NoBrass = false, NoFlash = false; public static GunAct Now; public bool Inspecting => look >= 0; public float Look => look; public float Weight => blend.X; public string Phase = ""; public float Zoomed => zoom.X; private bool hurry;
        public Temper T; private ItemAgent_Gun gun; private CharacterMainControl me; private CharacterModel model; private Transform body, arm, wing; private int last; private float shotAt = -9, look = -1; private Health health;
        // 开火：退、抬、偏、倾、身子
        private Spring back, up, yaw, roll, lean;
        // 换弹和检视的动作目标，由弹簧去追，所以有前摇、有过冲、有余震
        private Spring px, py, pz, rx, ry, rz, reach, blend, turn, tilt, bank, zoom; private float slide, load = -1; private bool dry, wasLoading; private readonly HashSet<string> done = new HashSet<string>();
        private class Bit { public Transform T; public Vector3 At; public Quaternion Rot; } private class Rig { public Transform Root; public Bit Bolt, Charge, Mag, Trigger, Hammer, Recoil; public float Len; } private readonly List<Rig> rigs = new List<Rig>(); private float findAt;
        private Vector3 gunAt, bodyAt; private Quaternion gunRot, bodyRot, armRot, wingRot; private Vector3 armAt, wingAt, bodySize; private float side = 1; private bool posed; private float bolt, handle, magHide; public float BoltNow => bolt; private Vector3 magPos, magTurn;
        private static Camera eye; private Vector3 camAt; private Quaternion camRot; private float camFov, camNear; private Volume haze; private bool camSet; private DepthOfField dof;

        /// <summary>每 0.1 秒看一次：主角手里是枪就装上，换枪就换掉。</summary>
        public static void Tick(ItemAgent_Gun g)
        {
            if (Now != null && Now.gun == g) return; if (Now != null) DestroyImmediate(Now); if (g == null || !Config.Now.GunLife) return; Frame.Hook(); Now = g.gameObject.AddComponent<GunAct>(); Now.Begin(g);
        }
        public static void Stop() { if (Now != null) DestroyImmediate(Now); Hands.Stop(); Hands.StopMates(); Frame.Unhook(); Litter.Clear(); if (eye != null) Destroy(eye.gameObject); eye = null; }

        private void Begin(ItemAgent_Gun g)
        {
            gun = g; me = g.Holder; model = me.characterModel; health = me.Health; T = Temper.Of(g.Item.TypeID); body = model.transform; last = g.BulletCount;
            // 手臂：枪挂点往上走，直到和另一只手共同的那一节为止
            Transform Root(Transform s, Transform other) { var t = s; while (t.parent != null && t.parent != body && !other.IsChildOf(t.parent)) t = t.parent; return t; }
            if (model.RightHandSocket != null && model.LefthandSocket != null) { arm = Root(model.RightHandSocket, model.LefthandSocket); wing = Root(model.LefthandSocket, model.RightHandSocket); }
            back = new Spring(0, T.Hz, T.Damp); up = new Spring(0, T.Hz * 0.9f, T.Damp); yaw = new Spring(0, T.Hz * 1.1f, T.Damp); roll = new Spring(0, T.Hz * 0.8f, T.Damp * 0.9f); lean = new Spring(0, T.Hz * 0.62f, 0.6f);
            px = py = pz = new Spring(0, 4.2f, 0.58f); rx = ry = rz = new Spring(0, 3.8f, 0.55f); reach = new Spring(0, 5f, 0.85f); blend = new Spring(0, 3.6f, 0.93f); turn = new Spring(0, 2.0f, 0.68f); tilt = bank = new Spring(0, 2.4f, 0.6f); zoom = new Spring(0, 1.9f, 0.95f); if (!Calm.On) { rx.X = 46; py.X = -0.2f; rz.X = -22; pz.X = -0.1f; }      // 掏枪：从身侧甩上来，过头一点再回正
            g.OnShootEvent += Shot; Frame.OnPose += Pose; Frame.OnBack += Restore; RenderPipelineManager.beginCameraRendering += CamIn; RenderPipelineManager.endCameraRendering += CamOut; if (health != null) health.OnHurtEvent.AddListener(Hurt);
        }
        private void OnDestroy()
        {
            Restore(); CamBack(); Light(0); Haze(false); Woods(false); if (Fx.View == eye) Fx.View = null; if (gun != null) gun.OnShootEvent -= Shot; Frame.OnPose -= Pose; Frame.OnBack -= Restore; RenderPipelineManager.beginCameraRendering -= CamIn; RenderPipelineManager.endCameraRendering -= CamOut; if (health != null) health.OnHurtEvent.RemoveListener(Hurt); if (Now == this) Now = null;
            if (casings != null) casings.enabled = true;
        }

        // ---- 开火 ----
        /// <summary>给弹簧一脚，让它大约冲到 peak。</summary>
        private static void Kick(ref Spring s, float hz, float damp, float peak) { float w = hz * 2 * Mathf.PI, z = damp, r = Mathf.Sqrt(1 - z * z), g = Mathf.Exp(-z / r * Mathf.Acos(z)); s.V += peak * w / g * 0.75f; s.X += peak * 0.25f; }
        private ParticleSystemRenderer casings;
        private void Shot()
        {
            shotAt = Time.time; slide = 1; Cancel(); if (Calm.On) { Brass(); return; }
            float n = 1 + Random.Range(-0.12f, 0.12f), tame = Mathf.Lerp(1, 0.6f, me.AdsValue); float room(float x, float p) => Mathf.Clamp01(1.7f - Mathf.Abs(x) / p);      // 连射时别越堆越高
            Kick(ref back, T.Hz, T.Damp, T.Back * n * tame * room(back.X, T.Back)); Kick(ref up, T.Hz * 0.9f, T.Damp, T.Up * n * tame * room(up.X, T.Up)); Kick(ref yaw, T.Hz * 1.1f, T.Damp, T.Yaw * Random.Range(-1f, 1f) * tame); Kick(ref roll, T.Hz * 0.8f, T.Damp, T.Roll * Random.Range(-0.4f, 1f) * tame); Kick(ref lean, T.Hz * 0.62f, 0.6f, T.Body * tame * room(lean.X, T.Body));
            if (T.Cam > 0) { var f = gun.muzzle.forward; CameraShaker.Shake((-f + Vector3.Cross(Vector3.up, f) * Random.Range(-0.35f, 0.35f)) * T.Cam, CameraShaker.CameraShakeTypes.recoil); }
            Brass(); if (!NoFlash && T.FlashLen > 0 && GetComponent<Skinned>() == null) Flash.Fire(gun, T);
        }
        private void Brass()
        {
            if (NoBrass || T.ShellLen <= 0 || !Temper.Own(gun.Item.TypeID)) return; var e = gun.transform.Find("ShellEmitter"); if (e == null) return; if (casings == null) { casings = e.GetComponent<ParticleSystemRenderer>(); if (casings != null) casings.enabled = false; }      // 换成自己的壳
            var r = gun.transform; var v = r.right * T.Shell.x + Vector3.up * T.Shell.y + r.forward * T.Shell.z; v *= Random.Range(0.8f, 1.2f); v += me.Velocity * 0.6f; var like = GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(x => x.name[0] != '~' && x.sharedMaterial != null && x.sharedMaterial.shader.name == "SodaCraft/SodaLit"); if (like != null) Litter.I.Brass(e.position, r.rotation, v, T.ShellLen, T.ShellWide, like.sharedMaterial);
        }

        // ---- 检视 ----
        private void Hurt(DamageInfo _) => Cancel();
        private void Cancel() { if (look >= 0) { look = -1; Phase = ""; hurry = true; } }
        private bool Free() => me != null && gun != null && !FirstPerson.Holds(gun) && !gun.IsReloading() && !me.Running && !me.Dashing && me.AdsValue < 0.1f && !(me.CurrentAction != null && me.CurrentAction.Running) && (health == null || !health.IsDead) && View.ActiveView == null;
        public bool Inspect() { if (look >= 0 || !Free() || Time.time - shotAt < 0.25f) return false; look = 0; done.Clear(); Blockers(); Snd.Play("cloth", gameObject); return true; }
        private static bool Pressed() { var k = Keyboard.current; var g = Gamepad.current; return InputManager.InputActived && (k != null && k[Config.Now.InspectKey].wasPressedThisFrame || g != null && g.dpad.up.isPressed && g.rightStickButton.wasPressedThisFrame); }
        private bool Once(string k) => done.Add(k);
        /// <summary>几个时刻各是多少，中间平滑过渡。</summary>
        private static float K(float t, params float[] k) { if (t <= k[0]) return k[1]; for (int i = 2; i < k.Length; i += 2) if (t < k[i]) return Mathf.SmoothStep(k[i - 1], k[i + 1], (t - k[i - 2]) / (k[i] - k[i - 2])); return k[k.Length - 1]; }

        private void Update()
        {
            if (gun == null || me == null) return; if (Pressed()) { if (look >= 0) Cancel(); else Inspect(); }
            if (look >= 0 && (!Free() || me.Velocity.magnitude > 0.6f)) Cancel(); if (Time.unscaledTime > findAt) { findAt = Time.unscaledTime + 0.4f; Find(); }
        }

        /// <summary>找零件。只在枪安静的时候记原位，免得记到半路上的位置。</summary>
        private void Find()
        {
            rigs.RemoveAll(r => r.Root == null); if (gun.IsReloading() || Time.time - shotAt < 0.4f || load >= 0) return;
            foreach (var root in GetComponentsInChildren<Transform>(true).Where(t => (t.name == "~near" || t.name == "~far") && !rigs.Any(r => r.Root == t)).ToArray())
            {
                Bit B(string n) { var t = root.Find(n); return t == null ? null : new Bit { T = t, At = t.localPosition, Rot = t.localRotation }; } var q = new Rig { Root = root, Bolt = B("~bolt"), Charge = B("~charge"), Mag = B("~mag"), Trigger = B("~trigger"), Hammer = B("~hammer"), Recoil = B("~recoil") }; if (q.Recoil != null) { var m = q.Recoil.T.GetComponentInChildren<MeshFilter>(true); q.Len = m != null ? m.sharedMesh.bounds.max.z : 0.2f; } rigs.Add(q);
            }
        }

        // ---- 每帧 ----
        private void Pose()
        {
            if (gun == null || model == null || !gun.gameObject.activeInHierarchy) return; float dt = Mathf.Min(Time.deltaTime, 0.12f); bool own = rigs.Count > 0;
            back.Step(dt); up.Step(dt); yaw.Step(dt); roll.Step(dt); lean.Step(dt); slide = Mathf.MoveTowards(slide, 0, dt / T.Cycle); bolt = slide > 0.55f ? Mathf.InverseLerp(1, 0.55f, slide) : Mathf.SmoothStep(0, 1, slide / 0.55f); handle = 0; magPos = magTurn = Vector3.zero; magHide = 0; float want = 0; Vector3 hold = Vector3.zero;
            if (T.HoldOpen && gun.BulletCount <= 0) bolt = 1; px.To = py.To = pz.To = rx.To = ry.To = rz.To = 0;
            if (gun.IsReloading()) Reload(ref want, ref hold); else { if (wasLoading) { wasLoading = false; load = -1; done.Clear(); } if (look >= 0) Look1(dt, ref want, ref hold); }
            blend.To = look >= 0 ? 1 : 0; reach.To = want; foreach (var _ in new[] { 0 }) { px.Step(dt); py.Step(dt); pz.Step(dt); rx.Step(dt); ry.Step(dt); rz.Step(dt); reach.Step(dt); blend.Step(dt); turn.Step(dt); tilt.Step(dt); bank.Step(dt); }
            zoom.To = look >= 0 && !Calm.On ? 1 : 0; if (look >= 0) hurry = false; zoom.Step(hurry ? dt * 3 : dt); Woods(zoom.X > 0.3f); if (hurry) blend.Step(dt * 2); /* 被打断就赶紧把镜头还给玩家 */ Eye(); Light(Mathf.Clamp01(zoom.X));

            if (zoom.X > 0.25f && blocks.Count > 0 && !blocked) { blocked = true; foreach (var r in blocks) if (r != null) r.forceRenderingOff = true; }      // 要赶在引擎收集这一帧画什么之前
            // 第一人称的枪由那边的模组摆，我们再动一次枪根就会从画面里掉下去。只让枪机、弹匣、扳机这些零件照常动
            if (FirstPerson.Holds(gun)) { foreach (var r in rigs) if (r.Root != null && r.Root.gameObject.activeInHierarchy) Drive(r); return; }
            // 存原位
            gunAt = transform.localPosition; gunRot = transform.localRotation; bodyAt = body.localPosition; bodyRot = body.localRotation; bodySize = body.localScale; if (arm != null) { armRot = arm.localRotation; armAt = arm.localPosition; } if (wing != null) { wingRot = wing.localRotation; wingAt = wing.localPosition; } posed = true;
            if (Mathf.Abs(lean.X) > 0.01f) { var f = transform.forward; f.y = 0; body.rotation = Quaternion.AngleAxis(-lean.X, Vector3.Cross(Vector3.up, f.normalized)) * body.rotation; body.position -= f.normalized * lean.X * 0.009f; float q = Mathf.Clamp(lean.X * 0.007f, -0.05f, 0.09f); body.localScale = Vector3.Scale(bodySize, new Vector3(1 + q * 0.5f, 1 - q, 1 + q * 0.5f)); }     // 整只鸭子被顶一下：后退、后仰、压扁再弹回
            float w = Mathf.Clamp01(blend.X); var kick = Quaternion.Euler(-up.X, yaw.X, roll.X); var basePos = (own ? Vector3.zero : gunAt) + new Vector3(px.X, py.X, pz.X - back.X); var baseRot = gunRot * Quaternion.Euler(rx.X, ry.X, rz.X) * kick;
            var cam0 = GameCamera.Instance != null ? GameCamera.Instance.renderCamera.transform : null;
            if (w > 0.001f && cam0 != null) { var to = -cam0.forward; to.y = 0; to = Quaternion.Euler(0, 14, 0) * to; var f = me.CurrentAimDirection; f.y = 0; if (f.sqrMagnitude > 0.01f) body.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(f, to, Vector3.up) * w, Vector3.up) * body.rotation; }     // 转过来面对镜头
            transform.localPosition = basePos; transform.localRotation = baseRot; bool swap = load >= 0 && side > 0 && arm != null && wing != null;
            if (load >= 0 && arm != null)
            {
                // 弹匣翻到哪边，就用哪边的翅膀换；另一只托住护木，枪不会没人扶
                var p0 = transform.position; var q0 = transform.rotation; var to = transform.TransformPoint(hold); if (swap) Aim(wing, model.LefthandSocket, transform.TransformPoint(new Vector3(0, 0, T.Mid + 0.14f)), K(load, 0, 0, 0.1f, 1, 0.9f, 1, 1, 0)); Aim(arm, model.RightHandSocket, swap ? Vector3.Lerp(p0, to, Mathf.Clamp01(reach.X)) : p0, 1); transform.SetPositionAndRotation(p0, q0);
            }
            if (w > 0.001f)
            {
                var cam = GameCamera.Instance != null ? GameCamera.Instance.renderCamera.transform : null; if (cam != null)
                {
                    var (p, q) = Show(cam); var wp = Vector3.Lerp(transform.position, p, w); var wq = Quaternion.Slerp(transform.rotation, q, w); if (arm != null) Aim(arm, model.RightHandSocket, wp, w); transform.SetPositionAndRotation(wp, wq);
                }
            }
            if (reach.X > 0.01f && wing != null && !swap) Aim(wing, model.LefthandSocket, transform.TransformPoint(hold), Mathf.Clamp01(reach.X));
            foreach (var r in rigs) if (r.Root != null && r.Root.gameObject.activeInHierarchy) Drive(r);
        }
        /// <summary>检视时枪摆在哪：身前、朝着镜头。turn 0 是左面，180 是右面。</summary>
        private (Vector3, Quaternion) Show(Transform cam)
        {
            var flat = -cam.forward; flat.y = 0; flat.Normalize(); var view = Quaternion.LookRotation(Quaternion.AngleAxis(26, cam.right) * -flat, Vector3.up); var side = Quaternion.LookRotation(view * Vector3.left, view * Vector3.up); var q = Quaternion.AngleAxis(turn.X, view * Vector3.up) * side; q = Quaternion.AngleAxis(tilt.X, view * Vector3.right) * Quaternion.AngleAxis(bank.X, view * Vector3.forward) * q;
            var at = me.transform.position + Vector3.up * 0.66f + flat * 0.52f; var kick = new Vector3(px.X, py.X, pz.X); return (at - q * new Vector3(0, 0.07f, T.Mid) + q * kick, q * Quaternion.Euler(rx.X, ry.X, rz.X));
        }
        internal static void Aim(Transform bone, Transform tip, Vector3 to, float w) { var a = tip.position - bone.position; var b = to - bone.position; if (a.sqrMagnitude < 1e-6f || b.sqrMagnitude < 1e-6f) return; bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(a, b), w) * bone.rotation; bone.position += Vector3.ClampMagnitude(to - tip.position, 0.3f) * w; /* 翅膀短，够不着的那截伸出去 */ }

        private void Drive(Rig r)
        {
            float b = bolt * T.Travel, h = T.HandleTravel > 0 ? handle * T.HandleTravel : b; if (r.Bolt != null) r.Bolt.T.localPosition = r.Bolt.At + Vector3.back * b; if (r.Charge != null) r.Charge.T.localPosition = r.Charge.At + Vector3.back * h; if (r.Recoil != null) r.Recoil.T.localScale = new Vector3(1, 1, Mathf.Max(0.12f, 1 - b / r.Len)); if (r.Hammer != null) r.Hammer.T.localRotation = r.Hammer.Rot * Quaternion.Euler(-34 * Mathf.Clamp01(bolt * 2.5f), 0, 0);
            if (r.Trigger != null) r.Trigger.T.localRotation = r.Trigger.Rot * Quaternion.Euler(-14 * Mathf.Clamp01(1 - (Time.time - shotAt) / 0.14f), 0, 0); if (r.Mag != null && (load >= 0 || magHide > 0 || magPos != Vector3.zero || r.Mag.T.localScale.x < 0.5f)) { r.Mag.T.localPosition = r.Mag.At + magPos; r.Mag.T.localRotation = r.Mag.Rot * Quaternion.Euler(magTurn); r.Mag.T.localScale = magHide > 0.5f ? Vector3.zero : Vector3.one; }
        }
        private Transform ShownMag() => rigs.Where(r => r.Root != null && r.Root.gameObject.activeInHierarchy && r.Mag != null).Select(r => r.Mag.T).FirstOrDefault(); private Vector3 MagAt() => rigs.Where(r => r.Mag != null).Select(r => r.Mag.At).DefaultIfEmpty(new Vector3(0, 0, 0.2f)).First();

        /// <summary>换弹。p 是游戏自己的进度，动作拉长压短都跟着它，所以装弹时间不变。
        /// 还有子弹：左手拔下旧的、收起来、插上新的、拍一下。打空了：旧的直接甩掉，插上新的，再让枪机复位。</summary>
        private void Reload(ref float want, ref Vector3 hold)
        {
            var g = gun.GetReloadProgress(); float p = g.total > 0 ? Mathf.Clamp01(g.current / g.total) : 1; if (!wasLoading) { wasLoading = true; done.Clear(); dry = gun.BulletCount <= 0; Cancel(); Snd.Play("cloth", gameObject); var gc = GameCamera.Instance; side = gc != null && Vector3.Dot(transform.right, gc.renderCamera.transform.forward) > 0.12f ? -1 : 1; /* 弹匣朝镜头那边翻，俯视才看得见 */ }
            load = p; var mag = MagAt(); var grip = mag + new Vector3(0, -0.1f, 0); bool ak = T.MagTip > 0;
            // 整枪：先往反方向沉一下，再提起来侧过去，露出弹匣井
            rx.To = K(p, 0, 0, 0.05f, 5, 0.13f, -15, 0.62f, -13, 0.72f, -7, 0.9f, -4, 1, 0); rz.To = K(p, 0, 0, 0.05f, -8 * side, 0.15f, 62 * side, 0.64f, 52 * side, 0.76f, dry ? -34 * side : 14 * side, 0.9f, dry ? -28 * side : 4 * side, 1, 0); ry.To = K(p, 0, 0, 0.14f, -12 * side, 0.66f, -9 * side, 0.8f, 3 * side, 1, 0); px.To = K(p, 0, 0, 0.15f, -0.05f, 0.7f, -0.05f, 1, 0); py.To = K(p, 0, 0, 0.05f, -0.03f, 0.14f, 0.08f, 0.66f, 0.07f, 1, 0); pz.To = K(p, 0, 0, 0.05f, -0.05f, 0.15f, 0.09f, 0.66f, 0.07f, 0.8f, dry ? 0.05f : 0.02f, 1, 0);
            if (dry)
            {
                if (p > 0.15f && Once("rel")) { Snd.Play("release", gameObject); var m = ShownMag(); if (m != null && !Calm.On) { Litter.I.Mag(m, -transform.up * 1.5f + transform.forward * (ak ? 0.7f : 0.1f) + transform.right * Random.Range(-0.3f, 0.3f) + me.Velocity * 0.5f); } ry.V += 60; py.V += 0.35f; }
                magHide = p > 0.15f && p < 0.34f ? 1 : 0; want = K(p, 0.28f, 0, 0.36f, 1, 0.66f, 1, 0.72f, 0); hold = grip;
            }
            else
            {
                want = K(p, 0.04f, 0, 0.14f, 1, 0.38f, 1, 0.42f, 0.4f, 0.46f, 1, 0.7f, 1, 0.8f, 0); hold = grip; if (p > 0.18f && Once("out")) { Snd.Play("magout", gameObject); py.V -= 0.5f; rx.V += 40; } magHide = p > 0.36f && p < 0.42f ? 1 : 0;
            }
            float seat = 0.6f, from = dry ? 0.34f : 0.42f; if (p < 0.42f && !dry) { float a = K(p, 0.17f, 0, 0.24f, 1), d = K(p, 0.21f, 0, 0.36f, 1); magTurn = new Vector3(-T.MagTip * a, 0, 0); magPos = new Vector3(-0.03f * d, -0.3f * d * d, (ak ? 0.05f : 0) * a - 0.06f * d); }
            else if (p >= from && p < seat) { float u = Mathf.InverseLerp(from, seat, p), d = 1 - Mathf.SmoothStep(0, 1, u / 0.72f), a = 1 - Mathf.SmoothStep(0, 1, (u - 0.62f) / 0.38f); magTurn = new Vector3(-T.MagTip * a, 0, 0); magPos = new Vector3(-0.05f * d, -0.34f * d - 0.022f * a, (ak ? 0.045f : 0) * a - 0.05f * d); }
            hold += magPos; if (p >= seat && Once("in")) { Snd.Play("magin", gameObject); py.V += 1.1f; rx.V -= 95; pz.V -= 0.2f; }
            if (!dry) { if (p > 0.7f && Once("tap")) { Snd.Play("tap", gameObject); py.V += 0.65f; rz.V -= 70; rx.V -= 30; } if (p > 0.64f && p < 0.74f) hold = grip + new Vector3(0, -0.1f + 0.1f * Mathf.InverseLerp(0.65f, 0.7f, p), 0); return; }
            // 打空：枪机。AK 从头拉一次；M14 往后带一下松手；M7 拍挂机柄，枪机自己冲上去
            float slam = 0.9f; bool open = T.HoldOpen; bool slap = T.Slap; float pull = slap ? (open ? 1 : 0) : K(p, 0.75f, open ? 0.86f : 0, 0.83f, 1, slam, 1); if (p < slam) { bolt = open && p < 0.75f ? 0.9f : slap ? 0.9f : pull; if (!slap) handle = Mathf.Max(0, (pull - (open ? 0.86f : 0)) * (open ? 7 : 1)); }
            else { float u = (p - slam) / 0.03f; bolt = Mathf.Clamp01(1 - u); handle = bolt; if (Once("slam")) { Snd.Play("slam", gameObject); pz.V += 1.3f; rx.V += 75; rz.V += 45 * T.Handle; } } if (!slap && p > 0.76f && Once("pull")) { Snd.Play("pull", gameObject); pz.V -= 0.5f; rx.V -= 25; }
            if (slap && p > 0.87f && Once("tap")) { ry.V += 60; }
            var knob = slap ? new Vector3(-0.05f, 0.1f, T.Mid) : T.Knob + Vector3.back * handle * (T.HandleTravel > 0 ? T.HandleTravel : T.Travel); if (p > 0.72f && p < slam + 0.02f) { want = K(p, 0.7f, 0.2f, 0.77f, 1); hold = knob; }
        }

        /// <summary>检视：沉一下，举到眼前看一面，转腕看另一面，拉开枪机瞧一眼膛，松手复位，放下。</summary>
        private void Look1(float dt, ref float want, ref Vector3 hold)
        {
            look += dt * (look < 2.95f ? 0.7f : 0.9f); float t = look,      // 看的时候慢慢来，拉枪机才利落
                 s = T.Handle < 0 ? 180 : 0, e = 180 - s; if (t < 0.02f) { turn.Set(s); tilt.Set(0); bank.Set(0); }
            want = K(t, 0.25f, 0, 0.7f, 1, 1.75f, 1, 1.95f, 0.15f, 2.4f, 0.15f, 2.65f, 1); hold = new Vector3(0, 0, T.Mid + 0.17f); Phase = t < 0.7f ? "raise" : t < 1.9f ? "first" : t < 2.6f ? "turn" : t < 3.1f ? "second" : t < 4.3f ? "rack" : "down";
            turn.To = t < 1.85f ? s + (T.Handle < 0 ? -1 : 1) * K(t, 0.6f, -10, 1.85f, 13) : t < 2.0f ? s - (T.Handle < 0 ? -1 : 1) * 9 : e - (T.Handle < 0 ? -1 : 1) * K(t, 2.4f, -8, 4.4f, 10); tilt.To = K(t, 0.1f, 0, 0.7f, 9, 1.8f, -7, 2.25f, 17, 2.7f, 4, 3.0f, 15, 4.3f, 9, 4.9f, 0); bank.To = K(t, 0.2f, 0, 0.8f, 7, 1.8f, 1, 2.2f, -9, 2.8f, -4, 4.9f, 0);
            if (t > 1.9f && Once("cloth")) Snd.Play("cloth", gameObject); if (t > 2.95f) { want = K(t, 2.95f, 1, 3.2f, 1, 4.0f, 1, 4.2f, 0); hold = Vector3.Lerp(hold, T.Knob, Mathf.SmoothStep(0, 1, (t - 2.95f) / 0.2f)); }
            if (t > 3.2f && Once("pull")) { Snd.Play("pull", gameObject); pz.V -= 0.6f; rx.V -= 20; } const float slam = 3.92f; float empty = T.HoldOpen && gun.BulletCount <= 0 ? 1 : 0, b = t < slam ? K(t, 3.12f, 0, 3.2f, -0.02f, 3.42f, 1, 3.5f, 0.94f, slam, 0.97f) : Mathf.Clamp01(1 - (t - slam) / 0.045f) + (t < slam + 0.16f ? 0.05f * Mathf.Sin(Mathf.InverseLerp(slam + 0.045f, slam + 0.16f, t) * Mathf.PI) : 0); if (t > 3.1f && t < 4.2f) { bolt = Mathf.Max(b, 0); handle = Mathf.Max(b, 0); } if (empty > 0) bolt = Mathf.Max(bolt, 0.9f);
            if (t >= slam && Once("slam")) { Snd.Play("slam", gameObject); pz.V += 1.5f; rx.V += 60; ry.V += 40; } if (t > slam) want = K(t, slam, 0.6f, 4.15f, 0); if (t > 4.95f) { look = -1; Phase = ""; Snd.Play("cloth", gameObject); }
            hold += Vector3.back * handle * (T.HandleTravel > 0 ? T.HandleTravel : T.Travel);
        }

        private void Restore() { if (blocked) { blocked = false; foreach (var r in blocks) if (r != null) r.forceRenderingOff = false; } if (!posed) return; posed = false; if (this == null || gun == null) return; transform.localPosition = gunAt; transform.localRotation = gunRot; if (body != null) { body.localPosition = bodyAt; body.localRotation = bodyRot; body.localScale = bodySize; } if (arm != null) { arm.localRotation = armRot; arm.localPosition = armAt; } if (wing != null) { wing.localRotation = wingRot; wing.localPosition = wingAt; } }

        // ---- 补光 ----
        private SodaPointLight lamp, rimLamp; private bool lampTried;
        /// <summary>检视时在镜头这边打一盏柔光，枪的背光面也看得清。灯从枪口焰的预制体里借一个，关掉闪烁。</summary>
        private SodaPointLight Lamp() { var pf = gun.GunItemSetting.muzzleFxPfb; var src = pf != null ? pf.GetComponentInChildren<SodaPointLight>(true) : null; if (src == null) src = FindObjectOfType<SodaPointLight>(); if (src == null) return null; var g = Instantiate(src.gameObject); g.name = "SkinShop_Lamp"; foreach (var c in g.GetComponentsInChildren<MonoBehaviour>(true)) if (!(c is SodaPointLight)) DestroyImmediate(c); foreach (var c in g.GetComponentsInChildren<Animator>(true)) DestroyImmediate(c); g.SetActive(true); var l = g.GetComponent<SodaPointLight>(); l.enviromentTint = false; l.Hardness = 0.15f; l.FallOff = 1.4f; return l; }
        private void Light(float k)
        {
            if (k < 0.02f) { if (lamp != null) { Destroy(lamp.gameObject); if (rimLamp != null) Destroy(rimLamp.gameObject); lamp = rimLamp = null; } lampTried = false; return; } if (!lampTried) { lampTried = true; lamp = Lamp(); if (lamp != null) rimLamp = Lamp(); } if (lamp == null || eye == null) return;
            var e = eye.transform; var c = me.transform.position + Vector3.up * 0.7f; var back = -e.forward; back.y = 0; back.Normalize(); lamp.transform.position = c + back * 1.25f + Vector3.up * 0.75f - e.right * 0.5f; lamp.transform.localScale = Vector3.one * 2.6f; lamp.LightColor = new Color(1, 0.93f, 0.84f) * (0.9f * k); rimLamp.transform.position = c - back * 0.2f + Vector3.up * 1.2f + e.right * 1.1f; rimLamp.transform.localScale = Vector3.one * 2.0f; rimLamp.LightColor = new Color(0.55f, 0.75f, 1) * (0.7f * k);
        }

        // ---- 镜头 ----
        /// <summary>推近后的机位。零件用近的一层，也按它来挑。</summary>
        private void Eye()
        {
            var gc = GameCamera.Instance; if (gc == null) return; if (zoom.X < 0.01f) { Haze(false); if (eye != null && Fx.View == eye) Fx.View = null; return; } var c = gc.renderCamera; if (eye == null) { eye = new GameObject("SkinShop_Eye").AddComponent<Camera>(); eye.enabled = false; }
            float k = Mathf.SmoothStep(0, 1, zoom.X); var flat = c.transform.forward; flat.y = 0; flat.Normalize(); var at = me.transform.position + Vector3.up * 0.72f - flat * 0.35f; var rot = Quaternion.LookRotation(Quaternion.AngleAxis(27, c.transform.right) * flat, Vector3.up); float fov = 24, dist = Mathf.Max(2.35f, T.Len / (0.6f * 2 * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * c.aspect)); var to = at - rot * Vector3.forward * dist;
            // 视角差很多，距离按比例走，推得才匀
            float d0 = Vector3.Distance(c.transform.position, at), d = Mathf.Exp(Mathf.Lerp(Mathf.Log(d0 * Mathf.Tan(c.fieldOfView * 0.5f * Mathf.Deg2Rad)), Mathf.Log(dist * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad)), k)), f = Mathf.Lerp(c.fieldOfView, fov, k); var r = Quaternion.Slerp(c.transform.rotation, rot, k); var aim = Vector3.Lerp(c.transform.position + c.transform.forward * d0, at, Mathf.Clamp01(k * 1.6f)); eye.transform.SetPositionAndRotation(aim - r * Vector3.forward * (d / Mathf.Tan(f * 0.5f * Mathf.Deg2Rad)), r); eye.fieldOfView = f; if (Fx.View == null) Fx.View = eye; Haze(true);
        }
        /// <summary>检视用自己的景深，优先级压过游戏的：枪整把清楚，背景微微虚掉。</summary>
        private void Haze(bool on)
        {
            if (!on) { if (haze != null) { if (haze.profile != null) Destroy(haze.profile); Destroy(haze.gameObject); haze = null; dof = null; } return; }
            if (haze == null) { var data = GameCamera.Instance.renderCamera.GetComponent<UniversalAdditionalCameraData>(); int mask = data != null ? data.volumeLayerMask.value : 1, layer = 0; while (layer < 31 && (mask & 1 << layer) == 0) layer++; haze = new GameObject("SkinShop_Haze") { layer = layer }.AddComponent<Volume>(); haze.isGlobal = true; haze.priority = 5000; haze.profile = ScriptableObject.CreateInstance<VolumeProfile>(); dof = haze.profile.Add<DepthOfField>(true); dof.mode.Override(DepthOfFieldMode.Bokeh); dof.aperture.Override(5.6f); }
            haze.weight = Mathf.Clamp01(zoom.X * 3); float far = Vector3.Distance(eye.transform.position, transform.position); dof.focusDistance.Override(far); dof.focalLength.Override(Mathf.Clamp(26 * far, 1, 300));
        }
        private void CamIn(ScriptableRenderContext _, Camera c)
        {
            if (camSet || zoom.X < 0.01f || eye == null || GameCamera.Instance == null || c != GameCamera.Instance.renderCamera) return; camSet = true; camAt = c.transform.position; camRot = c.transform.rotation; camFov = c.fieldOfView; c.transform.SetPositionAndRotation(eye.transform.position, eye.transform.rotation); c.fieldOfView = eye.fieldOfView;
            camNear = c.nearClipPlane; c.nearClipPlane = Mathf.Max(camNear, (Vector3.Distance(eye.transform.position, me.transform.position + Vector3.up * 0.6f) - 1.15f) * Mathf.Clamp01(zoom.X * 1.4f));      // 镜头和人之间的树和墙直接切掉
        }
        private readonly List<Renderer> blocks = new List<Renderer>(); private bool blocked; public int Hidden => blocks.Count; public string HiddenNames => string.Join(",", blocks.Where(b => b != null).Select(b => b.name).Take(8));
        /// <summary>镜头到人之间的树冠、墙、招牌，推近时不画。下一帧开头就还原，碰撞不变。</summary>
        private void Blockers()
        {
            blocks.Clear(); woods.Clear(); var c = GameCamera.Instance != null ? GameCamera.Instance.renderCamera : null; if (c == null) return; var at = me.transform.position + Vector3.up * 0.75f; var back = -c.transform.forward; back.y = 0; back.Normalize(); var dir = Quaternion.AngleAxis(-27, c.transform.right) * back; dir = (back * Mathf.Cos(27 * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(27 * Mathf.Deg2Rad)).normalized; float feet = me.transform.position.y;
            foreach (var r in FindObjectsOfType<Renderer>()) { if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer || r.transform.IsChildOf(me.transform)) continue; var b = r.bounds; if (b.max.y < feet + 0.9f || b.size.x > 25 || b.size.z > 25) continue; b.Expand(0.7f); if (b.IntersectRay(new Ray(at + dir * 0.55f, dir), out var d) && d < 4.5f) blocks.Add(r); }
            // 地形自带的树不是物体，上面那步找不到；挡在人和镜头之间才算
            foreach (var t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null) continue; var size = t.terrainData.size; var root = t.transform.position; foreach (var q in t.terrainData.treeInstances) { var v = root + Vector3.Scale(q.position, size) - me.transform.position; v.y = 0; float ahead = Vector3.Dot(v, back); if (ahead > -0.5f && ahead < 5.5f && (v - back * ahead).magnitude < 2.4f) { woods.Add(t); break; } }
            }
        }
        private readonly List<Terrain> woods = new List<Terrain>(); private readonly Dictionary<Terrain, float> felled = new Dictionary<Terrain, float>(); public int Felled => felled.Count;
        /// <summary>推近时地形的树不画，镜头一收就还原。只在开头和结尾各改一次，不是每帧改。</summary>
        private void Woods(bool hide)
        {
            if (hide) { foreach (var t in woods) if (t != null && !felled.ContainsKey(t)) { felled[t] = t.treeDistance; t.treeDistance = 0; } }
            else if (felled.Count > 0) { foreach (var kv in felled) if (kv.Key != null) kv.Key.treeDistance = kv.Value; felled.Clear(); }
        }
        private void CamOut(ScriptableRenderContext _, Camera c) { if (camSet && GameCamera.Instance != null && c == GameCamera.Instance.renderCamera) CamBack(); }
        private void CamBack() { if (!camSet) return; camSet = false; var gc = GameCamera.Instance; if (gc == null) return; var c = gc.renderCamera; c.transform.SetPositionAndRotation(camAt, camRot); c.fieldOfView = camFov; c.nearClipPlane = camNear; }
    }
}
