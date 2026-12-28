using System;
using System.Collections.Generic;
using System.IO;
using Duckov;
using UnityEngine;

namespace SkinShop
{
    /// <summary>自己合成的小音效：拔弹匣、插弹匣、拉枪机、枪机复位、弹壳落地、衣料。第一次用时算好写成 wav，用游戏自己的通道放，音量跟着游戏设置走。</summary>
    internal static class Snd
    {
        private const int Rate = 44100, Ver = 4; private static string dir; private static readonly Dictionary<string, string[]> files = new Dictionary<string, string[]>(); private static readonly Dictionary<string, float> last = new Dictionary<string, float>(); private static readonly System.Random rnd = new System.Random(5);
        /// <summary>gap：同一种声音至少隔多久，连射时弹壳声不糊成一片。</summary>
        public static void Play(string key, GameObject on, float gap = 0.03f)
        {
            if (!Config.Now.GunSounds) return; Warm(); if (last.TryGetValue(key, out var t) && Time.unscaledTime - t < gap) return; last[key] = Time.unscaledTime; string[] f; lock (files) if (!files.TryGetValue(key, out f)) return;      // 还没备好就不出声，绝不在主线程上现算
            try { AudioManager.PostCustomSFX(f[UnityEngine.Random.Range(0, f.Length)], on); } catch (Exception e) { Debug.LogWarning("[SkinShop] 声音 " + key + "：" + e.Message); lock (files) files.Remove(key); }
        }
        private static readonly string[] keys = { "release", "magout", "magin", "tap", "pull", "slam", "ting", "drop", "chop", "thump", "tick", "stick", "whip", "cloth" }; private static System.Threading.Tasks.Task warm; public static bool Ready => warm != null && warm.IsCompleted; public static int Count { get { lock (files) return files.Count; } }
        /// <summary>开局就在后台把所有声音合成好、写成文件。第一次用才算的话，那一下会卡住一两百毫秒。</summary>
        public static void Warm()
        {
            if (warm != null) return; dir = Path.Combine(Application.persistentDataPath, "SkinShop", "声音" + Ver); warm = System.Threading.Tasks.Task.Run(() => { try { Directory.CreateDirectory(dir); foreach (var k in keys) { var f = Make(k); lock (files) files[k] = f; } } catch (Exception e) { Debug.LogWarning("[SkinShop] 音效没备好，先不出声：" + e.Message); } });
        }
        private static string[] Make(string key)
        {
            var o = new string[3]; for (int i = 0; i < o.Length; i++) { o[i] = Path.Combine(dir, key + i + ".wav"); if (File.Exists(o[i])) continue; var part = o[i] + ".part"; Save(part, Wave(key, i)); File.Move(part, o[i]); } return o;      // 先写成半成品再改名，写到一半退出也不会留下坏文件
        }
        private static float Noise() => (float)rnd.NextDouble() * 2 - 1;
        /// <summary>一下金属响：几个不成倍数的频率一起衰减，加一点开头的噪声。</summary>
        private static void Clank(float[] b, float at, float hz, float decay, float gain, float noise)
        {
            float[] k = { 1, 1.47f, 2.09f, 2.56f, 3.63f, 4.8f }; int s = (int)(at * Rate); float lp = 0; for (int i = s; i < b.Length; i++) { float t = (i - s) / (float)Rate, v = 0; for (int j = 0; j < k.Length; j++) v += Mathf.Sin(2 * Mathf.PI * hz * k[j] * t + j * 1.3f) * Mathf.Exp(-t * decay * (1 + j * 0.5f)) / (1 + j * 0.55f); lp += (Noise() - lp) * 0.45f; b[i] += gain * (v * 0.4f + lp * noise * Mathf.Exp(-t * decay * 2.6f)) * Mathf.Min(1, t * 2500); }
        }
        /// <summary>一段摩擦：带通噪声，头尾淡。</summary>
        private static void Scrape(float[] b, float at, float len, float bright, float gain)
        {
            int s = (int)(at * Rate), n = (int)(len * Rate); float lo = 0, hi = 0; for (int i = 0; i < n && s + i < b.Length; i++) { float x = Noise(); lo += (x - lo) * bright; hi += (lo - hi) * 0.06f; float k = i / (float)n; b[s + i] += (lo - hi) * gain * Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.7f)) * (0.8f + 0.2f * Mathf.Sin(k * 60)); }
        }
        private static void Thud(float[] b, float at, float hz, float decay, float gain) { int s = (int)(at * Rate); for (int i = s; i < b.Length; i++) { float t = (i - s) / (float)Rate; b[i] += gain * Mathf.Sin(2 * Mathf.PI * hz * t * (1 + 0.5f * Mathf.Exp(-t * 40))) * Mathf.Exp(-t * decay) * Mathf.Min(1, t * 900); } }
        private static float[] Wave(string key, int take)
        {
            float p = 1 + (take - 1) * 0.06f; var b = new float[(int)(Rate * (key == "cloth" ? 0.4f : 0.5f))];
            switch (key)
            {
                case "release": Clank(b, 0.005f, 1900 * p, 60, 0.35f, 0.9f); break;                                                   // 按卡榫
                case "magout": Clank(b, 0.005f, 1500 * p, 55, 0.25f, 0.8f); Scrape(b, 0.02f, 0.16f, 0.35f, 0.7f); Thud(b, 0.01f, 170, 45, 0.25f); break;
                case "magin": Scrape(b, 0, 0.09f, 0.3f, 0.5f); Thud(b, 0.09f, 120 * p, 38, 0.6f); Clank(b, 0.092f, 980 * p, 42, 0.5f, 1); Clank(b, 0.115f, 1700 * p, 70, 0.22f, 0.6f); break;
                case "tap": Thud(b, 0.004f, 150 * p, 46, 0.55f); Clank(b, 0.005f, 820 * p, 60, 0.2f, 1.2f); break;
                case "pull": Clank(b, 0.004f, 1250 * p, 60, 0.28f, 0.7f); Scrape(b, 0.015f, 0.15f, 0.5f, 0.62f); Clank(b, 0.16f, 900 * p, 60, 0.4f, 0.9f); break;       // 拉到底
                case "slam": Scrape(b, 0, 0.045f, 0.6f, 0.6f); Thud(b, 0.04f, 140 * p, 40, 0.5f); Clank(b, 0.042f, 760 * p, 30, 0.62f, 1.2f); Clank(b, 0.058f, 1850 * p, 55, 0.22f, 0.4f); break;   // 复位
                case "ting": Clank(b, 0.002f, 4200 * p, 26, 0.12f, 0.1f); Clank(b, 0.11f + take * 0.02f, 4650 * p, 34, 0.06f, 0.05f); break;
                case "drop": Thud(b, 0.003f, 210 * p, 36, 0.4f); Clank(b, 0.004f, 1150 * p, 40, 0.28f, 1); Clank(b, 0.12f, 1300 * p, 55, 0.12f, 0.8f); break;
                case "chop": Thud(b, 0.002f, 190 * p, 50, 0.45f); Scrape(b, 0, 0.05f, 0.55f, 0.8f); Clank(b, 0.004f, 1300 * p, 75, 0.18f, 0.8f); break;                          // 刀砍中
                case "thump": Thud(b, 0.002f, 78 * p, 20, 0.95f); Thud(b, 0.006f, 170 * p, 42, 0.4f); Clank(b, 0.003f, 620 * p, 48, 0.25f, 1.1f); break;                    // 重家伙砸中
                case "tick": Clank(b, 0.002f, 3300 * p, 110, 0.14f, 0.3f); Clank(b, 0.09f, 3500 * p, 120, 0.1f, 0.3f); break;                                            // 弹针管
                case "stick": Thud(b, 0.002f, 210 * p, 70, 0.35f); Scrape(b, 0.01f, 0.22f, 0.2f, 0.4f); break;                                                  // 扎进去、推药
                case "whip": Scrape(b, 0, 0.2f, 0.3f, 1.1f); break;                                                                    // 甩手
                case "cloth": Scrape(b, 0, 0.3f, 0.12f, 0.8f); break;
            }
            return b;
        }
        private static void Save(string f, float[] b)
        {
            using var w = new BinaryWriter(File.Create(f)); void S(string s) => w.Write(System.Text.Encoding.ASCII.GetBytes(s)); S("RIFF"); w.Write(36 + b.Length * 2); S("WAVEfmt "); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); S("data"); w.Write(b.Length * 2); foreach (var x in b) w.Write((short)(Mathf.Clamp((float)Math.Tanh(x) * 0.5f, -1, 1) * 32000));
        }
    }
}
