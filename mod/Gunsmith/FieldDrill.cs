using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duckov;
using Motion;
using Newtonsoft.Json;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Gunsmith
{
    /// <summary>假人这会儿在干什么。</summary>
    internal sealed class Act { public float Until, Dir = 1, Speed, Side; public int Post; public bool Hidden, Out; }

    /// <summary>
    /// 限时打靶，20 秒，场上总有两个，放倒一个再来一个。四种：立着不动、左右走、从掩体后探头、冲过来。
    /// 记放倒几个、命中率、从露面到打中第一枪要多久。每把枪每种各记一个最好成绩。
    /// </summary>
    internal sealed partial class Field
    {
        private const float Long = 20; private float drill = -1; private int downs, fired, struck, caught, course, ticked; private Dummy lastUp; private TextMeshProUGUI clock; private readonly List<float> react = new List<float>(); private readonly List<GameObject> posts = new List<GameObject>(); private static readonly float[] PostX = { -4.6f, 0, 4.6f }; private const float PostZ = 8;
        private string Slate => Path.Combine(Application.persistentDataPath, "Gunsmith", "range.json"); private static string Course(int c) => c == 0 ? Ui.L("立靶", "Still") : c == 1 ? Ui.L("走动", "Walking") : c == 2 ? Ui.L("探头", "Peeking") : Ui.L("冲过来", "Rushing");

        private void Pick(Keyboard k, Gamepad g)
        {
            int c = k == null ? -1 : k.digit1Key.wasPressedThisFrame ? 0 : k.digit2Key.wasPressedThisFrame ? 1 : k.digit3Key.wasPressedThisFrame ? 2 : k.digit4Key.wasPressedThisFrame ? 3 : k.gKey.wasPressedThisFrame ? course : -1; if (g != null) { if (g.dpad.left.wasPressedThisFrame && drill <= 0) { course = (course + 1) % 4; say.text = Ui.L("限时打靶：", "Timed: ") + Course(course) + Ui.L("，按上开始", ", press Up"); } if (g.dpad.up.wasPressedThisFrame) c = course; }
            if (c < 0) return; bool same = drill > 0 && c == course; if (drill > 0) { Finish(false); Label(); } if (!same) Begin(c);
        }
        private void Begin(int c)
        {
            Clear(); course = c; drill = Time.time + 3 + Long; downs = fired = struck = caught = 0; begun = false; react.Clear(); freeAt = quiet = 0; lastUp = null; ticked = -1; foreach (var d in dummies) { d.Loose(c > 0); d.Stand(false); } if (c == 2) foreach (float x in PostX) Post(x); say.text = Course(c) + Ui.L("，准备……", ", get ready..."); clock.gameObject.SetActive(true);
        }
        /// <summary>探头用的掩体：木板墙，前面码两排沙袋。</summary>
        private void Post(float x) { var a = Box("cover", x, PostZ, 1.7f, 0.3f, 0.75f, 1.5f, new Color(0.95f, 0.66f, 0.38f), "Wall"); posts.Add(a); foreach (float y in new[] { 0.35f, 0.95f }) posts.Add(Box("plank", x, PostZ - 0.18f, 1.8f, 0.08f, y, 0.16f, new Color(0.62f, 0.42f, 0.24f), null)); }
        /// <summary>露面到打中第一枪。场上有两个，轮到它之前的时间不算：从露面和上一个倒下里晚的那个算起。</summary>
        private void React(float seen) { if (drill > 0) react.Add(Time.time - Mathf.Max(seen, freeAt)); } private float freeAt, quiet; private bool begun;

        private void Rise()
        {
            var free = dummies.Where(d => d.Down && d != lastUp && (course == 0 || d.Vest.Level <= 3)).ToList(); if (free.Count == 0) return; var d1 = lastUp = free[UnityEngine.Random.Range(0, free.Count)]; d1.Stand(true); if (course == 0) { d1.Seen = Time.time; return; }
            var a = d1.Act = new Act { Dir = UnityEngine.Random.value < 0.5f ? -1 : 1 };
            if (course == 1) { a.Speed = UnityEngine.Random.Range(2.3f, 3.4f); a.Until = Time.time + UnityEngine.Random.Range(0.9f, 2f); d1.At = new Vector3(-a.Dir * 6.8f, 0, new[] { 6.4f, 9f, 11.6f }[UnityEngine.Random.Range(0, 3)]); d1.Seen = Time.time; }
            else if (course == 2) { var used = dummies.Where(x => x != d1 && !x.Down && x.Act != null).Select(x => x.Act.Post).ToList(); var open = Enumerable.Range(0, PostX.Length).Where(i => !used.Contains(i)).ToList(); a.Post = open[UnityEngine.Random.Range(0, open.Count)]; a.Hidden = true; a.Speed = 3.6f; a.Until = Time.time + UnityEngine.Random.Range(0.2f, 0.9f); d1.At = new Vector3(PostX[a.Post], 0, PostZ + 0.95f); }
            else { a.Speed = UnityEngine.Random.Range(4f, 5f); a.Until = Time.time + UnityEngine.Random.Range(0.4f, 0.9f); d1.At = new Vector3(UnityEngine.Random.Range(-6.5f, 6.5f), 0, 14.6f); d1.Seen = Time.time; }
        }
        private void Go1(Dummy d, float dt)
        {
            var a = d.Act; if (a == null || d.Down) return; var at = d.At;
            if (course == 1)
            {
                if (Time.time > a.Until || at.x * a.Dir > 7) { a.Dir = at.x * a.Dir > 7 || UnityEngine.Random.value < 0.6f ? -a.Dir : a.Dir; a.Until = Time.time + UnityEngine.Random.Range(0.7f, 2f); } at.x += a.Dir * a.Speed * dt; d.At = at; d.Pace(a.Dir * 90, a.Speed);
            }
            else if (course == 2)
            {
                if (Time.time > a.Until) { a.Out = !a.Out; if (a.Out) a.Dir = UnityEngine.Random.value < 0.5f ? -1 : 1; a.Until = Time.time + (a.Out ? UnityEngine.Random.Range(1.1f, 1.7f) : UnityEngine.Random.Range(0.6f, 1.3f)); } float to = a.Out ? a.Dir * 1.45f : 0, was = a.Side; a.Side = Mathf.MoveTowards(a.Side, to, a.Speed * dt); at.x = PostX[a.Post] + a.Side; d.At = at; bool still = Mathf.Approximately(was, a.Side); d.Pace(still ? 180 : Mathf.Sign(a.Side - was) * 90, still ? 0 : 3); bool hid = Mathf.Abs(a.Side) < 0.55f; if (a.Hidden && !hid) d.Seen = Time.time; if (hid) d.Seen = -1; a.Hidden = hid;
            }
            else
            {
                var me = land.InverseTransformPoint(duck.transform.position); me.y = 0; var way = me - at; if (way.magnitude < 1.4f) { caught++; d.Seen = -1; d.Stand(false); Body.Of(clock.rectTransform).Bump(0.2f); AudioManager.Post("UI/click"); return; } if (Time.time > a.Until) { a.Dir = -a.Dir; a.Until = Time.time + UnityEngine.Random.Range(0.4f, 0.9f); }
                var f = way.normalized; var go = (f + Vector3.Cross(Vector3.up, f) * a.Dir * (way.magnitude > 4 ? 0.55f : 0.1f)).normalized; at += go * a.Speed * dt; at.x = Mathf.Clamp(at.x, -7.6f, 7.6f); d.At = at; d.Pace(Mathf.Atan2(go.x, go.z) * Mathf.Rad2Deg, a.Speed);
            }
        }
        private void Drilling()
        {
            if (drill <= 0) return; float left = drill - Time.time; bool wait = left > Long; int n = Mathf.CeilToInt(wait ? left - Long : left); string tail = Ui.L(" 秒　放倒 ", "s   down ") + downs + (caught > 0 ? Ui.L("　被贴脸 ", "   reached you ") + caught : ""); clock.text = wait ? n.ToString() : left > 5 ? n + tail : $"<color=#F0A13A>{left:0.0}</color>" + tail; if (n != ticked) { ticked = n; if (wait || n <= 5) { AudioManager.Post("UI/click"); Body.Of(clock.rectTransform).Bump(0.12f); } }
            if (wait) return; if (!begun) { begun = true; say.text = Course(course) + Ui.L("，开始！", ", go!"); } if (left <= 0) { Finish(true); return; } for (int i = 0; i < 2 && dummies.Count(d => !d.Down) < 2; i++) Rise(); float dt = Mathf.Min(Time.deltaTime, 0.05f); foreach (var d in dummies) Go1(d, dt);
        }
        private void Finish(bool whole)
        {
            drill = -1; clock.gameObject.SetActive(false); foreach (var d in dummies) { d.Loose(false); d.Stand(true); } foreach (var p in posts) Destroy(p); posts.Clear(); if (!whole) return; int was = -1; var all = new Dictionary<string, int>(); string key = real.TypeID + (course == 0 ? "" : ":" + course);
            try { if (File.Exists(Slate)) all = JsonConvert.DeserializeObject<Dictionary<string, int>>(File.ReadAllText(Slate)) ?? all; if (all.TryGetValue(key, out var b)) was = b; if (downs > was) { all[key] = downs; Directory.CreateDirectory(Path.GetDirectoryName(Slate)); File.WriteAllText(Slate + ".tmp", JsonConvert.SerializeObject(all)); if (File.Exists(Slate)) File.Replace(Slate + ".tmp", Slate, null); else File.Move(Slate + ".tmp", Slate); } } catch (Exception e) { Debug.LogWarning("[Gunsmith] 打靶成绩没存下: " + e.Message); }
            say.text = Course(course) + Ui.L("：", ": ") + "<color=#1FE08F>" + Ui.L($"{Long:0} 秒放倒 {downs} 个", $"{downs} down in {Long:0}s") + "</color>" + (was < 0 ? "" : downs > was ? Ui.L($"，新纪录，原来 {was} 个", $", new best (was {was})") : downs == was ? Ui.L("，追平最好成绩", ", ties your best") : Ui.L($"，最好是 {was} 个", $", best is {was}")); float aim = Mathf.Min(100, 100f * struck / Mathf.Max(1, fired * Mathf.Max(1, gun != null ? gun.ShotCount : 1)));
            sum.text = (fired == 0 ? "" : Ui.L($"命中 {aim:0}%", $"{aim:0}% hit")) + (react.Count == 0 ? "" : Ui.L($"，平均 {react.Average():0.00} 秒打中第一枪", $", first hit in {react.Average():0.00}s")) + (caught > 0 ? Ui.L($"，被贴脸 {caught} 次", $", reached {caught}x") : ""); last = -9; quiet = Time.time + 5; Body.Of(say.rectTransform).Bump(0.14f); AudioManager.Post("UI/confirm");
        }
    }
}
