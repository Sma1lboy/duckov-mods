using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Motion;
using UnityEngine;

namespace SkinShop
{
    /// <summary>开门、搜箱、捡东西、按开关时的手。只看游戏自己的互动开始和结束，用时、能不能开都不变。</summary>
    internal partial class Hands
    {
        private enum Job2 { None, Dig, Push, Scoop, Press } private Job2 touch; private Spring near = new Spring(0, 5, 0.75f); private Vector3 goal, tr, tl; private float touchT, digAt; private InteractableBase target; private bool opened; public string Touching => touch.ToString(); public float Near => near.X; public int Touches, Doors;

        /// <summary>游戏刚开始一次互动。瞬间就完的（捡东西、普通的门）也会经过这里。</summary>
        private void Touched(InteractableBase it)
        {
            if (puppet || me == null || it == null || me.interactAction == null || me.interactAction.InteractTarget != it) return; Touches++; var door = DoorOf(it); if (door != null) Swinging(door); if (Calm.On) return;
            target = it; touchT = 0; opened = false; digAt = 0; touch = it is InteractableLootbox && it.GetComponentInParent<PetProxy>() == null ? Job2.Dig : it is InteractablePickup ? Job2.Scoop : door != null ? Job2.Push : Job2.Press; var from = me.transform.position; var c = it.interactCollider != null ? it.interactCollider : it.GetComponent<Collider>(); var b = c != null ? c.bounds : new Bounds(it.transform.position, Vector3.one * 0.3f);
            var p = b.ClosestPoint(from + Vector3.up * 0.4f); if (touch == Job2.Scoop) p = it.transform.position; else if (touch == Job2.Dig) p = Vector3.Lerp(p, b.center, 0.35f); p.y = Mathf.Clamp(touch == Job2.Dig ? b.max.y : touch == Job2.Scoop ? b.min.y + 0.08f : from.y + 0.55f, from.y + 0.08f, from.y + 0.75f); goal = p; tr = from + Vector3.up * 0.45f; tl = tr;
            Jig(touch == Job2.Dig ? it.transform : null); if (touch == Job2.Push) { squash.V += 0.5f; Snd.Play("cloth", me.gameObject, 0.1f); } else if (touch == Job2.Scoop) squash.V += 1.1f;
        }
        private bool mateOn; private int mateOpen; private Door[] mateDoors = new Door[0]; private int OpenDoors => mateDoors.Count(d => d != null && d.IsOpen);
        /// <summary>队友在搜箱、开门、捡东西。不知道他对着什么，就当在正前方。</summary>
        private void MateTouch(int kind)
        {
            touch = kind == 7 ? Job2.Dig : kind == 8 ? Job2.Push : Job2.Scoop; target = null; opened = false; touchT = digAt = 0; var f = me.CurrentAimDirection; f.y = 0; f = f.sqrMagnitude > 0.01f ? f.normalized : me.modelRoot.forward; var from = me.transform.position; goal = from + f * 0.6f + Vector3.up * (kind == 7 ? 0.45f : kind == 8 ? 0.55f : 0.1f); tr = tl = from + Vector3.up * 0.45f; if (kind != 7) squash.V += kind == 8 ? 0.5f : 1.1f;
            /* 开门要先读条，读完门才动：不知道他推的是哪扇，身边随便哪扇动了就收手 */ mateDoors = kind != 8 ? new Door[0] : FindObjectsOfType<Door>().Where(d => d.Interact != null && (d.Interact.transform.position - from).sqrMagnitude < 6.25f).ToArray(); mateOpen = OpenDoors; mateOn = kind == 7 || mateDoors.Length > 0;
        }
        /// <summary>这一帧身子往哪歪、手往哪伸。返回 false 就是没在互动。</summary>
        private bool TouchStep(float dt, Vector3 f)
        {
            if (touch == Job2.None) return false; touchT += dt; var a = me.interactAction; bool on = puppet ? mateOn && (touch == Job2.Push ? touchT < 1.2f && OpenDoors == mateOpen : touchT < 180) : a != null && a.Running && a.InteractingTarget == target && target != null; if (!on && touch == Job2.Dig && target != null && touchT > OpenTime) { var v = Duckov.UI.LootView.Instance; on = v != null && v.open && (target.transform.position - me.transform.position).sqrMagnitude < 9; } /* 东西都认完了、界面还开着，就接着翻 */ float min = touch == Job2.Push ? 0.26f : touch == Job2.Scoop ? 0.2f : touch == Job2.Press ? 0.24f : 0.18f; if (me.useItemAction != null && me.useItemAction.Running || me.attackAction != null && me.attackAction.Running) { on = false; min = 0; }
            near.To = on || touchT < min ? 1 : 0; near.Step(dt); if (near.To == 0 && near.X < 0.02f) { touch = Job2.None; twist.To = lean.To = lunge.To = 0; return false; }
            var d = goal - me.transform.position; d.y = 0; float turn = d.sqrMagnitude > 0.01f ? Mathf.Clamp(Vector3.SignedAngle(f, d, Vector3.up), -75, 75) : 0, w = Mathf.Clamp01(near.To); var to = d.sqrMagnitude > 0.01f ? d.normalized : f; var side = Vector3.Cross(Vector3.up, to); float t = touchT; Vector3 r = goal + side * 0.13f, l = goal - side * 0.13f; float far = Mathf.Min(d.magnitude, 0.62f); var at = me.transform.position + to * far; at.y = goal.y; r = at + side * 0.13f; l = at - side * 0.13f;
            switch (touch)
            {
                case Job2.Dig:
                    if (!opened && t > OpenTime) { opened = true; squash.V += 0.9f; if (on) for (int i = 0; i < 6; i++) Fx.I.Pop(Fx.Dot, goal + Random.insideUnitSphere * 0.2f, new Color(0.8f, 0.7f, 0.55f, 0.35f), 0.07f, 0.16f, Random.Range(0.25f, 0.45f), Vector3.up * Random.Range(0.2f, 0.7f) + side * Random.Range(-0.6f, 0.6f)); }
                    float amp = t < 1.2f ? 1 : 0.6f, q = t * (t < 1.2f ? 12.5f : 7.5f), s0 = Mathf.Sin(q), c0 = Mathf.Cos(q); r += side * (0.1f + 0.1f * amp * s0) + to * (0.12f * amp * s0) + Vector3.up * (0.05f + 0.24f * amp * Mathf.Max(0, c0)); l += -side * (0.1f - 0.1f * amp * s0) - to * (0.12f * amp * s0) + Vector3.up * (0.05f + 0.24f * amp * Mathf.Max(0, -c0));
                    turn += 20 * amp * s0; lean.To = w * (17 + 5 * amp * Mathf.Sin(q * 2)); lunge.To = w * 0.1f; if (on && t > digAt) { digAt = t + Mathf.PI / (t < 1.2f ? 12.5f : 7.5f); squash.V += 0.45f * amp; jolt.V += (++digs % 2 == 0 ? 1 : -1) * 1.5f * amp; if (t < 1.2f) { Snd.Play("cloth", me.gameObject, 0.25f); for (int i = 0; i < 3; i++) Fx.I.Pop(Fx.Dot, goal + Random.insideUnitSphere * 0.16f, new Color(0.85f, 0.74f, 0.56f, 0.4f), 0.05f, 0.13f, Random.Range(0.25f, 0.45f), Vector3.up * Random.Range(0.5f, 1.1f) + Random.insideUnitSphere * 0.5f); } }
                    break;
                case Job2.Push: { float k = K(t, 0, -0.35f, 0.07f, -0.35f, 0.15f, 1, 0.26f, 0.9f); if (on && t > 0.26f) k = 0.55f + 0.12f * Mathf.Sin(t * 13); lean.To = w * 17 * k; lunge.To = w * 0.24f * k; l += to * (0.22f * k - 0.1f) + side * 0.08f; r += to * (0.16f * k - 0.1f); } break;
                case Job2.Scoop: lean.To = w * 26; lunge.To = w * 0.12f; break;
                default: { float k = on && t > 0.24f ? 0.6f + 0.25f * Mathf.Sin(t * 9) : K(t, 0, 0, 0.12f, 1, 0.24f, 0.8f); lean.To = w * 8 * k; lunge.To = w * 0.07f * k; l += to * 0.12f * k + side * 0.1f; } break;
            }
            twist.To = -turn * w; float s = 1 - Mathf.Exp(-dt * 24); tr = Vector3.Lerp(tr, r, s); tl = Vector3.Lerp(tl, l, s); return true;
        }
        private float OpenTime => target != null ? target.InteractTime : 0;
        /// <summary>伸手。拿着枪时右手把枪压低，只用左手。</summary>
        private void TouchHands(bool gun, Vector3 f, Vector3 right)
        {
            float w = Mathf.Clamp01(near.X); if (wing != null) GunAct.Aim(wing, model.LefthandSocket, tl, w); if (arm == null) return;
            if (!gun && (touch == Job2.Dig || touch == Job2.Scoop || touch == Job2.Push)) GunAct.Aim(arm, model.RightHandSocket, tr, w); else if (gun && touch != Job2.Press) GunAct.Aim(arm, model.RightHandSocket, body.position + body.right * 0.36f + Vector3.up * 0.26f - body.forward * 0.02f, w * (touch == Job2.Dig ? 0.85f : 0.3f));
        }

        // ---- 箱子跟着颠：只在画面里，碰撞和位置下一帧开头就还原 ----
        private Transform jig; private Spring jolt = new Spring(0, 5.5f, 0.3f); private Vector3 jigAt, jigSize; private Quaternion jigRot; private bool jigOn; private int digs; public float Jolt => jig != null ? jolt.X : 0;
        private void Jig(Transform t) { JigBack(); jolt.Set(0); jig = t != null && t.GetComponentsInChildren<MeshRenderer>().All(r => !r.isPartOfStaticBatch) ? t : null; }
        private void JigPose(float dt)
        {
            if (jig == null) return; jolt.Step(dt); if (touch != Job2.Dig && jolt.Still(0.004f)) { jig = null; return; } jigAt = jig.localPosition; jigRot = jig.localRotation; jigSize = jig.localScale; jigOn = true; float x = Mathf.Clamp(jolt.X, -0.09f, 0.09f), up = Mathf.Abs(x);
            jig.rotation = Quaternion.AngleAxis(x * 75, me.transform.position - jig.position + Vector3.up * 0.01f) * jig.rotation; jig.position += Vector3.up * up * 0.45f; jig.localScale = Vector3.Scale(jigSize, new Vector3(1 - up * 0.4f, 1 + up * 0.9f, 1 - up * 0.4f));
        }
        private void JigBack() { if (!jigOn) return; jigOn = false; if (jig != null) { jig.localPosition = jigAt; jig.localRotation = jigRot; jig.localScale = jigSize; } }

        // ---- 门：开关还是半秒，只是带一点回弹 ----
        private class Leaf { public Door D; public Spring X; public List<Transform> Parts; public List<Door.DoorTransformInfo> Shut, Open; public Vector3[] At; public Quaternion[] Rot; public bool On; public float Since; }
        private readonly List<Leaf> leaves = new List<Leaf>(); private static readonly BindingFlags Hid = BindingFlags.Instance | BindingFlags.NonPublic; private static readonly FieldInfo fParts = typeof(Door).GetField("doorParts", Hid), fShut = typeof(Door).GetField("closeTransforms", Hid), fOpen = typeof(Door).GetField("openTransforms", Hid), fNow = typeof(Door).GetField("closedLerpValue", Hid);
        public float Leaf0 => leaves.Count > 0 ? leaves[0].X.X : -9;
        private static Door DoorOf(InteractableBase it) { var d = it.GetComponentInParent<Door>(); if (d == null) d = it.GetComponentInChildren<Door>(); return d != null && d.Interact == it ? d : FindObjectsOfType<Door>().FirstOrDefault(x => x.Interact == it); }
        private void Swinging(Door d)
        {
            if (Calm.On || fParts == null || fShut == null || fOpen == null || fNow == null || leaves.Any(x => x.D == d)) return; var p = (List<Transform>)fParts.GetValue(d); var s = (List<Door.DoorTransformInfo>)fShut.GetValue(d); var o = (List<Door.DoorTransformInfo>)fOpen.GetValue(d); if (p == null || s == null || o == null || s.Count != o.Count || s.Count == 0) return;
            leaves.Add(new Leaf { D = d, X = new Spring((float)fNow.GetValue(d), 1.7f, 0.5f), Parts = p, Shut = s, Open = o, At = new Vector3[s.Count], Rot = new Quaternion[s.Count], Since = Time.time });
        }
        private void LeafPose(float dt)
        {
            for (int k = leaves.Count - 1; k >= 0; k--)
            {
                var v = leaves[k]; if (v.D == null) { leaves.RemoveAt(k); continue; } float to = v.D.IsOpen ? 0 : 1; if (to != v.X.To) { if (v.X.Still(0.01f)) Doors++; v.X.To = to; v.Since = Time.time; } v.X.Step(dt); if (Time.time - v.Since > 0.8f && v.X.Still(0.003f)) { leaves.RemoveAt(k); continue; }
                for (int i = 0; i < v.Shut.Count; i++) { var t = v.Shut[i].target; if (t == null || t != v.Open[i].target) continue; v.At[i] = t.localPosition; v.Rot[i] = t.localRotation; t.localPosition = Vector3.LerpUnclamped(v.Open[i].localPosition, v.Shut[i].localPosition, Mathf.Clamp(v.X.X, -0.02f, 1.02f)); t.localRotation = Quaternion.SlerpUnclamped(v.Open[i].localRotation, v.Shut[i].localRotation, Mathf.Clamp(v.X.X, -0.16f, 1.04f)); } v.On = true;
            }
        }
        private void LeafBack() { foreach (var v in leaves) if (v.On) { v.On = false; if (v.D != null) for (int i = 0; i < v.Shut.Count; i++) { var t = v.Shut[i].target; if (t == null || t != v.Open[i].target) continue; t.localPosition = v.At[i]; t.localRotation = v.Rot[i]; } } }
    }
}
