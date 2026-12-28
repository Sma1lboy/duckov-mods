using ItemStatsSystem;
using Motion;
using UnityEngine;

namespace SkinShop
{
    /// <summary>打药、包扎、吃喝的动作。跟着游戏的进度条走，用多久、回多少都不变；中途取消就收手。</summary>
    internal partial class Hands
    {
        private enum Job { None, Needle, Wrap, Eat, Drink } private Job job; private Spring busy = new Spring(0, 4, 0.85f); private Vector3 rt, lt; private float beat, started; private int bites; private bool tapped, stuck, pulled; public string Using => job.ToString(); public float Busy => busy.X; public int Used;
        private static Job Of(Item i) { if (i == null) return Job.None; var t = i.Tags; return t.Contains("Injector") ? Job.Needle : t.Contains("Drink") ? Job.Drink : t.Contains("Food") || i.TypeID == 20 || i.TypeID == 88 ? Job.Eat : Job.Wrap; }
        private void Done(Item i)
        {
            if (puppet || me == null) return; Used++; Cheer();
        }
        private void Cheer()
        {
            if (Calm.On) return; squash.V = -1.5f; lean.V -= 60; var p = me.transform.position + Vector3.up * 0.5f; for (int k = 0; k < 7; k++) { var o = Random.insideUnitSphere * 0.32f; Fx.I.Pop(Fx.Dot, p + o, new Color(0.45f, 1.25f, 0.65f, 0.8f), 0.05f, 0.015f, Random.Range(0.45f, 0.85f), Vector3.up * Random.Range(0.5f, 1.1f)); }
        }
        private static float K(float t, params float[] k) { if (t <= k[0]) return k[1]; for (int i = 2; i < k.Length; i += 2) if (t < k[i]) return Mathf.SmoothStep(k[i - 1], k[i + 1], (t - k[i - 2]) / (k[i] - k[i - 2])); return k[k.Length - 1]; }
        /// <summary>定这一帧手该在哪、身子怎么歪。返回 false 就是没在用东西。</summary>
        private bool Use(float dt)
        {
            var a = me.useItemAction; bool on = puppet ? acting : a != null && a.Running && !Calm.On && held != null && !(held is ItemAgent_Gun); busy.To = on ? 1 : 0; busy.Step(dt); if (!on) { if (busy.X < 0.02f) job = Job.None; return busy.X > 0.02f; }
            if (job == Job.None || started < 0) { job = Of(puppet ? actItem : held.Item); if (job == Job.None) job = Job.Wrap; started = Time.time; bites = 0; tapped = stuck = pulled = false; rt = new Vector3(0.3f, 0.5f, 0.2f); lt = new Vector3(-0.3f, 0.45f, 0.15f); }
            float t, all; if (puppet) { t = Time.time - actFrom; all = actSecs; } else { var g = a.GetProgress(); t = g.current; all = g.total; } float p = all > 0 ? Mathf.Clamp01(t / all) : 0; Vector3 r, l = new Vector3(-0.26f, 0.42f, 0.2f);      // x 右，y 上，z 前
            switch (job)
            {
                case Job.Needle:
                    r = p < 0.24f ? new Vector3(0.05f, 0.8f, 0.36f) : p < 0.36f ? new Vector3(0.46f, 0.98f, 0.04f) : p < 0.84f ? new Vector3(-0.16f + 0.006f * Mathf.Sin(t * 60), 0.52f, 0.2f) : new Vector3(0.4f, 0.72f, 0.36f);
                    l = p < 0.24f ? new Vector3(-0.06f, 0.76f, 0.34f) : new Vector3(-0.3f, 0.4f, 0.1f); twist.To = K(p, 0.2f, 0, 0.34f, -20, 0.4f, 24, 0.8f, 18, 0.88f, -12, 1, 0); lean.To = K(p, 0, 0, 0.12f, -5, 0.34f, -7, 0.4f, 11, 0.82f, 8, 0.9f, -4, 1, 0);
                    if (p > 0.13f && !tapped) { tapped = true; Snd.Play("tick", me.gameObject); squash.V += 0.35f; } if (p > 0.38f && !stuck) { stuck = true; Snd.Play("stick", me.gameObject); squash.V += 1.3f; } if (p > 0.84f && !pulled) { pulled = true; squash.V -= 0.8f; }
                    break;
                case Job.Wrap:
                    float w = t * 7.5f; r = new Vector3(0.1f + 0.36f * Mathf.Cos(w), 0.55f + 0.16f * Mathf.Sin(w), 0.42f); l = new Vector3(-0.1f + 0.36f * Mathf.Cos(w + 2.8f), 0.5f + 0.16f * Mathf.Sin(w + 2.8f), 0.38f); lean.To = K(p, 0, 0, 0.12f, 14, 0.86f, 12, 1, 0); twist.To = 20 * Mathf.Sin(w);
                    if (Time.time > beat) { beat = Time.time + 0.84f; squash.V += 0.35f; Snd.Play("cloth", me.gameObject, 0.3f); }
                    break;
                default:
                    bool drink = job == Job.Drink; float every = drink ? 0.62f : 0.5f, c = Mathf.Repeat(t, every) / every; bool up = drink ? p > 0.1f && p < 0.9f : c > 0.35f && c < 0.8f; r = up ? new Vector3(0.05f, drink ? 0.8f : 0.72f, 0.3f) : new Vector3(0.14f, 0.52f, 0.36f); lean.To = drink ? K(p, 0.05f, 0, 0.18f, -17, 0.88f, -19, 1, 0) : up ? -4 : 7; twist.To = 0;
                    int n = (int)(t / every); if (n > bites && p < 0.92f) { bites = n; squash.V += drink ? 0.55f : 0.75f; }
                    break;
            }
            float k = 1 - Mathf.Exp(-dt * (job == Job.Needle && p > 0.36f && p < 0.42f ? 42 : 17)); rt = Vector3.Lerp(rt, r, k); lt = Vector3.Lerp(lt, l, k); return true;
        }
        private void Reach(Vector3 f, Vector3 right)
        {
            if (busy.X < 0.02f) return; float w = Mathf.Clamp01(busy.X); Vector3 At(Vector3 v) => body.position + right * v.x + Vector3.up * v.y + f * v.z; if (wing != null && (job == Job.Wrap || job == Job.Needle)) GunAct.Aim(wing, model.LefthandSocket, At(lt), w); if (arm != null) GunAct.Aim(arm, model.RightHandSocket, At(rt), w);
        }
    }
}
