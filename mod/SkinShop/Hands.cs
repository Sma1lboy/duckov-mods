using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using Motion;
using UnityEngine;

namespace SkinShop
{
    /// <summary>近战和投掷的动作，只有玩家自己。和枪一样只在画面里摆姿势（见 Frame）：什么时候打中、多少伤害、扔多远都是游戏自己算的。</summary>
    internal partial class Hands : MonoBehaviour
    {
        public static Hands Now; public float Twist => twist.X; public float Wind => wind.X; public bool Stopped => stop > 0; public int Hits, Throws, Tracked; /// <summary>命中定格时，武器尖端偏离瞄准方向多少度（测试用）。</summary>
        public float Off = 999; public string Kind = "";
        private CharacterMainControl me; private CharacterModel model; private Transform body, arm, wing; private Vector3 wingAt; private Quaternion wingRot; private DuckovItemAgent held; private ItemAgent_MeleeWeapon blade; private SkillBase skill; private Animator[] anims;
        // 拧身、前倾、往前冲、压扁、蓄力、出手、掏出
        private Spring twist, lean, lunge, squash, wind, fling, draw; private float swT = 9, stop, heavy, hitAt; private bool posed; private Vector3 bodyAt, bodySize, armAt, heldAt; private Quaternion bodyRot, armRot, heldRot;

        public static void Tick(CharacterMainControl who, DuckovItemAgent item)
        {
            bool want = who != null && Config.Now.GunLife && Config.Now.HandLife; if (!want) { Stop(); StopMates(); return; }
            if (Now == null) { Frame.Hook(); var g = new GameObject("SkinShop_Hands"); DontDestroyOnLoad(g); Now = g.AddComponent<Hands>(); } if (Now.me != who || Now.model != who.characterModel) Now.Bind(who); if (Now.held != item) Now.Hold(item);
        }
        public static void Stop() { if (Now != null) DestroyImmediate(Now.gameObject); Now = null; }
        private void Awake() { Fresh(); Frame.OnPose += Pose; Frame.OnBack += Restore; Health.OnHurt += Hurt; CA_UseItem.OnItemUsedByPlayer += Done; InteractableBase.OnInteractStartStaticEvent += Touched; }
        private void OnDestroy() { Restore(); Frame.OnPose -= Pose; Frame.OnBack -= Restore; Health.OnHurt -= Hurt; CA_UseItem.OnItemUsedByPlayer -= Done; InteractableBase.OnInteractStartStaticEvent -= Touched; Unbind(); Listen(null); Quit(); DropArc(); foreach (var t in tracks) t.Drop(); tracks.Clear(); }
        private void Fresh() { twist = new Spring(0, 5.5f, 0.5f); lean = new Spring(0, 5, 0.55f); lunge = new Spring(0, 5, 0.6f); squash = new Spring(0, 6, 0.4f); wind = new Spring(0, 4, 0.8f); fling = new Spring(0, 6, 0.6f); draw = new Spring(0, 4.2f, 0.52f); }
        private void Unbind() { if (me != null && me.attackAction != null) me.attackAction.OnAttack -= Swing; if (stop > 0) Thaw(); me = null; }
        private void Bind(CharacterMainControl who)
        {
            Restore(); Unbind(); me = who; model = who.characterModel; body = model.transform; anims = model.GetComponentsInChildren<Animator>(); if (me.attackAction != null) me.attackAction.OnAttack += Swing; held = null; arm = wing = null; Fresh();
            Transform s = model.RightHandSocket, o = model.LefthandSocket; if (s != null && o != null) { arm = s; while (arm.parent != null && arm.parent != body && !o.IsChildOf(arm.parent)) arm = arm.parent; wing = o; while (wing.parent != null && wing.parent != body && !s.IsChildOf(wing.parent)) wing = wing.parent; }
        }
        private void Hold(DuckovItemAgent item)
        {
            Restore(); held = item; started = -1; blade = item as ItemAgent_MeleeWeapon; Kind = blade != null ? "melee" : ""; if (item == null || item.Item == null) return; heavy = Mathf.InverseLerp(0.3f, 4.5f, item.Item.UnitSelfWeight); marks.Clear(); FindTip(); if (Calm.On || item is ItemAgent_Gun) return;
            draw.Set(0); draw.X = 1; draw.V = 0; Snd.Play("cloth", me.gameObject);
        }

        // ---- 近战 ----
        private void Swing()
        {
            if (Calm.On || blade == null) return; swT = 0; float k = 1 + heavy; Kind = "melee"; fling.Set(0); wind.Set(0);
            twist = new Spring(twist.X, Mathf.Lerp(5, 3.2f, heavy), 0.55f); lean = new Spring(lean.X, Mathf.Lerp(5, 3.4f, heavy), 0.55f); lunge = new Spring(lunge.X, Mathf.Lerp(5, 3.6f, heavy), 0.65f); squash = new Spring(squash.X, 6.5f, 0.42f) { V = 0.9f * k };
        }
        private void Hurt(Health h, DamageInfo info)
        {
            if (puppet || me == null || blade == null || info.fromCharacter != me || blade.Item == null || info.fromWeaponItemID != blade.Item.TypeID || h == null || h == me.Health) return; Hits++; if (Calm.On || Time.time - hitAt < 0.05f) return; hitAt = Time.time;
            var p = info.damagePoint; var d = p - me.transform.position; d.y = 0; d.Normalize(); var side = Vector3.Cross(Vector3.up, d); Push(h, d); stop = Mathf.Lerp(0.045f, 0.11f, heavy); foreach (var a in anims) if (a != null) a.speed = 0.02f;
            CameraShaker.Shake((d * 0.5f + side) * Mathf.Lerp(0.03f, 0.13f, heavy), CameraShaker.CameraShakeTypes.meleeAttackHit); Snd.Play(heavy > 0.35f ? "thump" : "chop", me.gameObject);
            Fx.I.Pop(Fx.Star, p, new Color(1.6f, 1.45f, 1.1f, 1), 0.15f, Mathf.Lerp(0.55f, 1.2f, heavy), 0.11f, default, Random.Range(-60, 60)); int n = heavy > 0.35f ? 7 : 4; for (int i = 0; i < n; i++) { var v = (d * Random.Range(0.4f, 1.6f) + side * Random.Range(0.2f, 2.2f) + Vector3.up * Random.Range(0.3f, 1.8f)) * Mathf.Lerp(1.4f, 2.6f, heavy); Fx.I.Pop(Fx.Dot, p, new Color(1.5f, 1.1f, 0.6f, 1), Random.Range(0.05f, 0.1f), 0.02f, Random.Range(0.12f, 0.28f), v); }
        }
        private void Thaw() { stop = 0; if (anims != null) foreach (var a in anims) if (a != null) a.speed = 1; }

        // ---- 投掷 ----
        private void Listen(SkillBase s) { if (skill == s) return; if (skill != null) skill.OnSkillReleasedEvent -= Thrown; skill = s; if (skill != null) skill.OnSkillReleasedEvent += Thrown; }
        private void Thrown()
        {
            Throws++; Kind = "throw"; foreach (var g in FindObjectsOfType<Grenade>()) if (g.damageInfo.fromCharacter == me && !tracks.Any(t => t.G == g)) { tracks.Add(new Track(g, me)); Tracked++; }
            if (Calm.On) return; wind.To = 0; twist = new Spring(twist.X, 5, 0.5f) { V = 520 }; lean = new Spring(lean.X, 4.6f, 0.55f) { V = 260 }; lunge = new Spring(lunge.X, 4.6f, 0.6f) { V = 4.2f }; squash = new Spring(0, 6, 0.42f) { V = -1.1f }; fling = new Spring(1, 3.4f, 0.9f) { To = 0 }; Snd.Play("whip", me.gameObject); if (!puppet) CameraShaker.Shake(me.modelRoot.forward * 0.03f, CameraShaker.CameraShakeTypes.recoil);
        }

        private void Update()
        {
            if (stop > 0) { stop -= Time.unscaledDeltaTime; if (stop <= 0) Thaw(); } if (puppet) { if (!PuppetTick()) return; } else { if (me == null) return; var s = me.skillAction != null ? me.skillAction.CurrentRunningSkill : null; if (s is Skill_Grenade) Listen(s); bool aim = s is Skill_Grenade; wind.To = aim && !Calm.On ? 1 : 0; if (aim) Kind = "aim"; }
            for (int i = tracks.Count - 1; i >= 0; i--) if (!tracks[i].Step()) tracks.RemoveAt(i);
        }

        // ---- 每帧 ----
        private void Pose()
        {
            if (me == null || body == null || !body.gameObject.activeInHierarchy) return; float dt = Mathf.Min(Time.deltaTime, 0.1f); if (stop > 0) dt = 0; bool gun = held is ItemAgent_Gun && !(puppet && (acting || winding || this.busy.X > 0.02f || fling.X > 0.02f));
            PushPose(dt); LeafPose(dt); JigPose(dt); swT += dt; float t = swT, hit = blade != null ? Mathf.Max(0.06f, blade.DealDamageTime) : 0.1f, end = hit + Mathf.Lerp(0.07f, 0.13f, heavy); bool busy = blade != null && t < end; if (blade != null && !winding) twist.To = lean.To = lunge.To = 0; else { float w0 = wind.X; twist.To = -26 * w0; lean.To = -9 * w0; lunge.To = -0.05f * w0; }
            bool use = Use(dt); var f = me.CurrentAimDirection; f.y = 0; f = f.sqrMagnitude > 0.01f ? f.normalized : body.forward; bool hand = !use && TouchStep(dt, f); twist.Step(dt); lean.Step(dt); lunge.Step(dt);
            // 出手这一小段按时间直接走位：先往后拧，命中那刻正好扫过目标，再带过头；之后才交给弹簧收势
            if (busy) { float a = hit * 0.4f, w = Mathf.Lerp(40, 62, heavy), o = Mathf.Lerp(44, 92, heavy); twist.X = K(t, 0, 0, a, w, hit, w * 0.95f, end, -o);      /* 命中前憋着，定格时武器正落在目标附近，再甩过去 */      /* 原版挥砍从上往下看是顺时针，身子要跟着它转，反了会把武器藏到身后 */ lean.X = K(t, 0, 0, a, -6, hit, Mathf.Lerp(9, 20, heavy), end, Mathf.Lerp(11, 25, heavy)); lunge.X = K(t, 0, 0, a, -0.05f, hit, Mathf.Lerp(0.14f, 0.28f, heavy), end, Mathf.Lerp(0.16f, 0.32f, heavy)); twist.V = lean.V = lunge.V = 0; }
             squash.Step(dt); wind.Step(dt); fling.Step(dt); draw.Step(dt); bool still = !use && !hand && Mathf.Abs(twist.X) + Mathf.Abs(lean.X) < 0.05f && Mathf.Abs(draw.X) < 0.003f && wind.X < 0.01f && fling.X < 0.01f && Mathf.Abs(squash.X) < 0.001f; if (still) { Arc(false); return; }
            bodyAt = body.localPosition; bodyRot = body.localRotation; bodySize = body.localScale; if (arm != null) { armAt = arm.localPosition; armRot = arm.localRotation; } if (wing != null) { wingAt = wing.localPosition; wingRot = wing.localRotation; } if (held != null) { heldAt = held.transform.localPosition; heldRot = held.transform.localRotation; } posed = true;
            var right = Vector3.Cross(Vector3.up, f); float shake = wind.X > 0.95f ? Mathf.Sin(Time.time * 47) * 0.5f : 0;      // 蓄满了会绷着微微发抖
            body.rotation = Quaternion.AngleAxis(lean.X, right) * Quaternion.AngleAxis(-twist.X + shake, Vector3.up) * body.rotation; body.position += f * lunge.X; float q = Mathf.Clamp(squash.X, -0.09f, 0.12f); body.localScale = Vector3.Scale(bodySize, new Vector3(1 + q * 0.5f, 1 - q, 1 + q * 0.5f));
            if (hand) TouchHands(gun, f, right); else if (use && !gun) Reach(f, right); else if (arm != null && !gun)
            {
                float up = Mathf.Clamp01(wind.X), go = Mathf.Clamp01(fling.X); var from = body.position; if (up > 0.01f && go < 0.02f) GunAct.Aim(arm, model.RightHandSocket, from + Vector3.up * 1.02f - f * 0.32f + right * 0.34f, up); else if (go > 0.02f) GunAct.Aim(arm, model.RightHandSocket, from + Vector3.up * Mathf.Lerp(0.42f, 0.98f, go) + f * Mathf.Lerp(0.42f, 0.62f, go) - right * 0.12f, Mathf.Clamp01(go * 2.2f));
            }
            if (held != null && !gun && Mathf.Abs(draw.X) > 0.003f) { held.transform.localPosition = heldAt + new Vector3(0.05f, -0.26f, -0.18f) * draw.X; held.transform.localRotation = heldRot * Quaternion.Euler(78 * draw.X, 0, -24 * draw.X); }
            if (stop > 0 && blade != null && haveTip) { var w = blade.transform.TransformPoint(tip) - body.position; w.y = 0; Off = Vector3.SignedAngle(f, w, Vector3.up); }
            Arc(blade != null && t < hit + 0.2f && Mathf.Abs(draw.X) < 0.2f);
        }
        private void Restore() { PushBack(); LeafBack(); JigBack(); if (!posed) return; posed = false; if (body != null) { body.localPosition = bodyAt; body.localRotation = bodyRot; body.localScale = bodySize; } if (arm != null) { arm.localPosition = armAt; arm.localRotation = armRot; } if (wing != null) { wing.localPosition = wingAt; wing.localRotation = wingRot; } if (held != null) { held.transform.localPosition = heldAt; held.transform.localRotation = heldRot; } }

        // ---- 飞在空中的雷 ----
        private readonly List<Track> tracks = new List<Track>();
        /// <summary>一颗雷：尾迹、预计落点的圈。外圈一直是真实的爆炸范围，里面那圈随引信往里收，收到头就炸。</summary>
        private class Track
        {
            public readonly Grenade G; private readonly GameObject root; private readonly TrailRenderer trail; private readonly Transform ring, dot; private readonly MeshRenderer ringR, dotR; private readonly Vector3 land; private readonly float born = Time.time, fly, size; private float gone = -1; private Vector3 last; private readonly MaterialPropertyBlock b = new MaterialPropertyBlock();
            /// <summary>烟雾弹、捕兽夹放完效果物体还在，所以看它自己的「已经炸了」，不能只看还在不在。</summary>
            private static readonly System.Reflection.FieldInfo Boom = typeof(Grenade).GetField("exploded", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); private static Texture2D ringT;
            private static Texture2D Ring() { if (ringT != null) return ringT; const int n = 512; ringT = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; var px = new Color32[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float d = new Vector2((x + 0.5f) / n - 0.5f, (y + 0.5f) / n - 0.5f).magnitude * 2, a = Mathf.Clamp01(1.3f - Mathf.Abs(d - 0.96f) / 0.013f) * 0.9f + 0.13f * Mathf.Pow(Mathf.Clamp01((d - 0.6f) / 0.36f), 2.2f) * (d < 0.96f ? 1 : 0); px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a))); } ringT.SetPixels32(px); ringT.Apply(); return ringT; }
            public Track(Grenade g, CharacterMainControl me)
            {
                G = g; last = g.transform.position; root = new GameObject("SkinShop_Throw"); var t = new GameObject("trail"); t.transform.SetParent(root.transform, false); t.transform.position = last; trail = t.AddComponent<TrailRenderer>(); trail.enabled = !g.GetComponentsInChildren<Renderer>(true).Any(r => r is TrailRenderer || r is LineRenderer); /* 雷自己有尾迹就不叠 */ trail.time = 0.42f; trail.minVertexDistance = 0.06f; trail.widthCurve = new AnimationCurve(new Keyframe(0, 0.13f), new Keyframe(1, 0)); trail.sharedMaterial = Fx.Glow(Fx.Line); trail.startColor = new Color(1, 0.86f, 0.6f, 0.85f); trail.endColor = new Color(1, 0.6f, 0.3f, 0); trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; trail.numCapVertices = 2;
                var rb = g.GetComponent<Rigidbody>(); var v = rb != null ? rb.velocity : Vector3.zero; var p = last; var L = Duckov.Utilities.GameplayDataSettings.Layers; int mask = L.wallLayerMask | L.groundLayerMask; float s = 0; for (; s < 4; s += 0.03f) { var q = p + v * 0.03f; v += Physics.gravity * 0.03f; if (s > 0.05f && Physics.SphereCast(p, 0.12f, (q - p).normalized, out var h, (q - p).magnitude, mask, QueryTriggerInteraction.Ignore)) { p = h.point; break; } p = q; }
                land = Physics.Raycast(p + Vector3.up * 0.4f, Vector3.down, out var gr, 8, L.groundLayerMask, QueryTriggerInteraction.Ignore) ? gr.point : p; fly = Mathf.Max(0.15f, s); size = Mathf.Clamp(g.damageRange, 0.8f, 6);
                (Transform, MeshRenderer) Quad(string n, Texture2D tex) { var o = new GameObject(n); o.transform.SetParent(root.transform, false); o.AddComponent<MeshFilter>().sharedMesh = Fx.QuadMesh; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = Fx.Glow(tex); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; o.transform.position = land + Vector3.up * 0.06f; o.transform.rotation = Quaternion.Euler(90, 0, 0); return (o.transform, r); }
                (ring, ringR) = Quad("ring", Ring()); (dot, dotR) = Quad("fuse", Ring());
            }
            public bool Step()
            {
                float age = Time.time - born; if (G != null && !(bool)Boom.GetValue(G)) { last = G.transform.position; trail.transform.position = last; } else if (gone < 0) gone = Time.time; if (gone >= 0) { float k = (Time.time - gone) / 0.45f; if (k >= 1) { Drop(); return false; } Tint((1 - k) * 0.8f, 1 + 0.06f * k, 0); return true; }
                bool down = age > fly + 0.05f; var at = down ? new Vector3(last.x, land.y, last.z) : land; ring.position = Vector3.Lerp(ring.position, at + Vector3.up * 0.06f, down ? 0.2f : 1); dot.position = ring.position; float grow = Calm.On ? 1 : 1 - Mathf.Pow(1 - Mathf.Clamp01(age / 0.22f), 3), fuse = Mathf.Clamp01(age / Mathf.Max(0.3f, G.delayTime + (G.delayFromCollide ? fly : 0))); float beat = Calm.On ? 0 : 0.5f + 0.5f * Mathf.Sin(age * Mathf.Lerp(9, 30, fuse)); Tint(grow * (0.5f + 0.3f * beat * fuse), grow, Mathf.Lerp(1, 0.08f, fuse) * grow); return true;
            }
            private void Tint(float a, float s, float inner) { var c = new Color(2.1f, 1.05f, 0.45f, Mathf.Clamp01(a)); b.SetColor("_BaseColor", c); ringR.SetPropertyBlock(b); c.a *= inner > 0 ? 0.75f : 0; b.SetColor("_BaseColor", c); dotR.SetPropertyBlock(b); ring.localScale = Vector3.one * size * 2 * s; dot.localScale = Vector3.one * Mathf.Max(0.01f, size * 2 * inner); }
            public void Drop() { if (root != null) Destroy(root); }
        }
    }
}
