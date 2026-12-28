using System;
using System.Collections.Generic;
using System.Linq;
using Motion;
using UnityEngine;
using Random = UnityEngine.Random;

namespace TacticalLootUI
{
    /// <summary>主菜单里的鸭子：呼吸、眨眼、擦枪、打哈欠、看鼠标、查枪膛、把枪转一面。每段只给目标，由弹簧去追，所以随时能被打断。</summary>
    internal sealed class MenuDuck
    {
        public enum Act { Rest, Wipe, Yawn, Glance, Check, Show }
        public Act Now { get; private set; } public bool Skinned; /// <summary>测试点名要的下一段。</summary>
        public Act? Next; public Transform Gun, Rag;
        private readonly Transform duck, head, neck, chest, beak; private readonly Camera cam; private readonly Animator anim; private readonly Dictionary<Transform, (Quaternion q, Vector3 p, Vector3 s)> rest = new Dictionary<Transform, (Quaternion, Vector3, Vector3)>(); private readonly List<(Transform t, int axis)> eyes = new List<(Transform, int)>(); private readonly Transform[] arms = new Transform[2]; private readonly Vector3[] tips = new Vector3[2];
        private Spring yaw = new Spring(0, Feel.Soft), pitch = new Spring(0, Feel.Soft), roll = new Spring(0, Feel.Soft), open = new Spring(0, Feel.Soft), lift = new Spring(0, Feel.Soft), tilt = new Spring(0, Feel.Soft), turn = new Spring(0, new Feel(1.1f, 0.86f)), wipe = new Spring(0, Feel.Soft), kick = new Spring(0, Feel.Quick); private readonly Spring[] hl = { new Spring(HL.x, Feel.Soft), new Spring(HL.y, Feel.Soft), new Spring(HL.z, Feel.Soft) }, hr = { new Spring(HR.x, Feel.Soft), new Spring(HR.y, Feel.Soft), new Spring(HR.z, Feel.Soft) };
        private static readonly Vector3 HR = new Vector3(0.24f, 0.38f, 0.42f), HL = new Vector3(-0.2f, 0.4f, 0.42f), At = new Vector3(-0.1f, 0.3f, 0.4f), Lap = new Vector3(-0.27f, 0.3f, 0.3f); private static readonly Quaternion Flat = Quaternion.Euler(-7, 84, 0);
        private float t, gap = 2.2f, blinkAt = 1.4f, blink = 9, clock, shut; private int warm; private Vector3 middle; private readonly List<Act> bag = new List<Act>(); private Act last;

        public MenuDuck(Transform duck, Animator anim, Dictionary<string, Transform> b, Transform gun, Camera cam)
        {
            this.duck = duck; this.anim = anim; this.cam = cam; Gun = gun; Transform B(string n) => b.TryGetValue(n, out var x) ? x : null; head = B("Head"); neck = B("Spine.003"); chest = B("Spine.002"); beak = B("MouthSocket"); arms[0] = B("UpperArm.L"); arms[1] = B("UpperArm.R");
            foreach (var x in duck.GetComponentsInChildren<Transform>(true)) if (x.name == "LeftEye" || x.name == "RightEye") { int k = 0; float best = -1; for (int i = 0; i < 3; i++) { var a = Vector3.zero; a[i] = 1; float d = Mathf.Abs(Vector3.Dot(x.TransformDirection(a), Vector3.up)); if (d > best) { best = d; k = i; } } eyes.Add((x, k)); Keep(x); }
        }
        private void Keep(Transform x) { if (x != null) rest[x] = (x.localRotation, x.localPosition, x.localScale); }
        /// <summary>动作摆好坐姿之后记下来，动画机就可以关了。</summary>
        private bool Settle()
        {
            if (warm > 0) return true; warm = 1; if (anim != null) { anim.Update(0); anim.Update(0.6f); anim.Update(0.6f); } /* 坐下的过渡一次走完 */ foreach (var x in new[] { head, neck, chest, beak, arms[0], arms[1] }) Keep(x); if (anim != null) anim.enabled = false;
            for (int i = 0; i < 2; i++) if (arms[i] != null) { var w = arms[i].GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.StartsWith("Wings")); tips[i] = w != null ? arms[i].InverseTransformPoint(w.bounds.center) : Vector3.down; } Swap(Gun); return true;
        }
        /// <summary>换了枪或枪皮之后重新量中心，转的时候绕着枪身中间转。</summary>
        public void Swap(Transform gun) { Gun = gun; middle = Vector3.zero; if (gun == null) return; var rs = gun.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray(); if (rs.Length == 0) return; var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); middle = gun.InverseTransformPoint(b.center); }
        /// <summary>听见按钮响，抬头看一眼。手上正忙着转枪时不打断。</summary>
        public void Hear() { if (Calm.On || Now == Act.Show || Now == Act.Glance && t < 1) return; Go(Act.Glance); }
        private void Go(Act a) { if (a != Act.Rest) last = a; Now = a; t = 0; if (a == Act.Rest) gap = Random.Range(1.6f, 5.2f); if (a == Act.Glance) blinkAt = 0; }
        private void Pick()
        {
            if (Next is Act n) { Next = null; Go(n); return; } if (bag.Count == 0) { bag.AddRange(new[] { Act.Yawn, Act.Glance }); if (Gun != null) bag.AddRange(new[] { Act.Wipe, Act.Wipe, Act.Check, Act.Show }); if (Skinned) bag.Add(Act.Show); }
            var can = bag.Where(a => a != last).ToList(); var x = can.Count > 0 ? can[Random.Range(0, can.Count)] : bag[0]; bag.Remove(x); Go(x);
        }

        public void Step(float dt)
        {
            dt = Mathf.Min(dt, 0.05f); clock += dt; if (!Settle()) return; foreach (var k in rest) if (k.Key != null) { k.Key.localRotation = k.Value.q; k.Key.localPosition = k.Value.p; k.Key.localScale = k.Value.s; } if (!Calm.On) t += dt; if (Now == Act.Rest && (t > gap || Next != null)) Pick();
            float up = 0, side = 0, bow = 0, mouth = 0, raise = 0, lean = 0, face = 0, rag = 0; shut = 0; Vector3 l = HL, r = HR; var (lookYaw, lookPitch) = Look(); side = lookYaw * 0.18f; bow = lookPitch * 0.15f + 2 + Mathf.Sin(clock * 0.7f) * 1.2f; roll.To = Mathf.Sin(clock * 0.43f) * 1.5f;
            switch (Now)
            {
                case Act.Wipe:
                    rag = t < 4.4f ? 1 : 0; bool rub = t > 0.6f && t < 2f || t > 2.7f && t < 4.2f; float along = rub ? 0.5f + 0.5f * Mathf.Sin((t - 0.7f) * 6.4f) : 0.35f; float far = t > 2.3f ? -0.3f : -0.12f; l = new Vector3(Mathf.Lerp(far - 0.14f, far + 0.12f, along), 0.5f, 0.52f); bow = rub ? 9 : 3; side = 14 + along * 5; lean = rub ? 10 : 24; up = rub ? 0.02f : 0.07f; if (t > 4.8f) Go(Act.Rest); break;
                case Act.Yawn:
                    mouth = t > 0.55f && t < 2.3f ? 1 + 0.05f * Mathf.Sin(t * 21) : 0; shut = t > 0.5f && t < 2.6f ? 1 : 0; bow = t < 2.4f ? -15 : 6; roll.To = t < 2.4f ? 5 : 0; if (t > 0.4f && t < 2.5f) l = new Vector3(-0.04f, 0.66f, 0.42f); if (t > 2.9f && t < 3.5f) side = Mathf.Sin((t - 2.9f) * 21) * 13; if (t > 3.9f) Go(Act.Rest); break;
                case Act.Glance: side = lookYaw; bow = lookPitch; roll.To = lookYaw * -0.08f; if (t > 1.9f) Go(Act.Rest); break;
                case Act.Check:
                    up = 0.09f; lean = -34; bow = 14; side = -6; r = t < 0.7f ? HR : t < 1.35f ? new Vector3(0.02f, 0.5f, 0.42f) : t < 2.1f ? new Vector3(0.13f, 0.5f, 0.42f) : HR + Vector3.up * 0.06f; if (t > 2.1f && t - dt <= 2.1f) kick.V += 9; if (t > 2.6f) { bow = 24; lean = -20; } if (t > 3.7f) Go(Act.Rest); break;
                case Act.Show:
                    up = 0.15f; face = t > 0.35f && t < 4.3f ? 180 : 0; raise = 0.03f; bow = 9; side = t < 4.3f ? lookYaw * 0.35f : 0; lean = Mathf.Sin(t * 1.1f) * 9; l = HL + new Vector3(0, 0.12f, -0.04f); r = HR + new Vector3(0, 0.12f, -0.04f); if (t > 5.8f) Go(Act.Rest); break;
            }
            // 眨眼：间隔不等，偶尔连眨两下
            blinkAt -= dt; if (blinkAt <= 0) { blink = 0; blinkAt = Random.value < 0.2f ? 0.28f : Random.Range(1.9f, 5.6f); } blink += dt; float lid = Mathf.Max(shut * Mathf.Clamp01(open.X * 1.3f), blink < 0.17f ? Mathf.Sin(blink / 0.17f * Mathf.PI) : 0);
            yaw.To = side; pitch.To = bow; open.To = mouth; lift.To = up; tilt.To = lean; turn.To = face; wipe.To = rag; for (int i = 0; i < 3; i++) { hl[i].To = l[i]; hr[i].To = r[i] + (i == 1 ? raise : 0); hl[i].Step(dt); hr[i].Step(dt); } yaw.Step(dt); pitch.Step(dt); roll.Step(dt); open.Step(dt); lift.Step(dt); tilt.Step(dt); turn.Step(dt); wipe.Step(dt); kick.Step(dt);
            float air = Mathf.Sin(clock * 1.75f), deep = 1 + open.X * 2.2f; if (chest != null) chest.position += Vector3.up * (air * 0.006f * deep); if (neck != null) { neck.position += Vector3.up * (air * 0.004f * deep); Twist(neck, 0.3f); } Twist(head, 0.7f);
            foreach (var (e, k) in eyes) if (e != null) { var s = e.localScale; s[k] *= 1 - 0.92f * lid; e.localScale = s; } if (beak != null) { float o = Mathf.Clamp(open.X, 0, 1.15f); beak.localScale = Vector3.Scale(beak.localScale, Vector3.one * (1 + 0.45f * o)); }
            var lv = new Vector3(hl[0].X, hl[1].X, hl[2].X); Reach(1, duck.TransformPoint(new Vector3(hr[0].X, hr[1].X, hr[2].X))); Reach(0, duck.TransformPoint(lv)); // 枪挂在右手上，翅膀摆好了再放枪
            if (Gun != null) { var q0 = duck.rotation * Flat; var c0 = duck.TransformPoint(At) + q0 * Vector3.Scale(middle, Gun.lossyScale) + Vector3.up * (lift.X + air * 0.004f + kick.X * 0.012f); var q = duck.rotation * Quaternion.AngleAxis(turn.X, Vector3.up) * Flat * Quaternion.AngleAxis(tilt.X, Vector3.forward); Gun.rotation = q; Gun.position = c0 - q * Vector3.Scale(middle, Gun.lossyScale); }
            if (Rag != null) { float w = Mathf.Clamp01(wipe.X); Rag.position = duck.TransformPoint(Vector3.Lerp(Lap, lv + new Vector3(0, 0.0f, 0.045f), w)); Rag.rotation = Quaternion.Slerp(duck.rotation * Quaternion.Euler(12, 30, 0), Gun != null ? Gun.rotation : duck.rotation, w); if (Rag.gameObject.activeSelf != (Gun != null)) Rag.gameObject.SetActive(Gun != null); }
        }
        private void Twist(Transform x, float k) { if (x != null) x.rotation = Quaternion.AngleAxis(yaw.X * k, Vector3.up) * Quaternion.AngleAxis(pitch.X * k, duck.right) * Quaternion.AngleAxis(roll.X * k, duck.forward) * x.rotation; }
        /// <summary>鼠标指着的方向，换成头要转多少度。</summary>
        private (float yaw, float pitch) Look() { if (cam == null || head == null) return (0, 0); var m = Input.mousePosition; m.x = Mathf.Clamp(m.x, 0, Screen.width); m.y = Mathf.Clamp(m.y, 0, Screen.height); var to = cam.ScreenPointToRay(m).GetPoint(1.6f) - head.position; var d = duck.InverseTransformDirection(to.normalized); return (Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -52, 52), Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) * Mathf.Rad2Deg, -22, 24)); }
        private void Reach(int i, Vector3 to) { var a = arms[i]; if (a == null) return; a.rotation = Quaternion.FromToRotation(a.TransformPoint(tips[i]) - a.position, to - a.position) * a.rotation; }
    }
}
