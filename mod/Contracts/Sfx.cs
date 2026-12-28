using System;
using System.Collections.Generic;
using System.Reflection;
using FMOD;
using FMODUnity;
using UnityEngine;

namespace Contracts
{
    /// <summary>自己合成的声音，编在 dll 里，走游戏的音效总线，跟着音效音量。</summary>
    internal static class Sfx
    {
        private static readonly Dictionary<string, Sound> sounds = new Dictionary<string, Sound>(); private static ChannelGroup bus; private static bool failed, open;
        /// <summary>给测试和录像用：放了什么、什么时候、多大声。</summary>
        public static Action<string, float, float> Played { get; set; }
        public static Channel? Play(string name, float volume = 1, float pitch = 1, bool loop = false)
        {
            Played?.Invoke(name, pitch, volume); if (failed) return null;
            try
            {
                if (!open) { if (!RuntimeManager.IsInitialized) return null; var b = RuntimeManager.GetBus("bus:/Master/SFX"); b.lockChannelGroup(); RuntimeManager.StudioSystem.flushCommands(); if (b.getChannelGroup(out bus) != RESULT.OK) return null; open = true; }
                if (!sounds.TryGetValue(name, out var s))
                {
                    using var f = Assembly.GetExecutingAssembly().GetManifestResourceStream("raid." + name + ".wav"); if (f == null) { Log.Warn("缺声音 " + name); return null; } var data = new byte[f.Length]; int n = 0; while (n < data.Length) n += f.Read(data, n, data.Length - n);
                    var info = new CREATESOUNDEXINFO { cbsize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)data.Length }; if (RuntimeManager.CoreSystem.createSound(data, MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._2D | (loop ? MODE.LOOP_NORMAL : MODE.LOOP_OFF), ref info, out s) != RESULT.OK) return null; sounds[name] = s;
                }
                if (RuntimeManager.CoreSystem.playSound(s, bus, true, out var c) != RESULT.OK) return null; c.setPitch(pitch); c.setVolume(volume); c.setPaused(false); return c;
            }
            catch (Exception e) { failed = true; Log.Warn("放不出声音：" + e.Message); return null; }
        }
        /// <summary>在某处响：按离玩家多远变小。</summary>
        public static void At(string name, Vector3 p, float reach, float volume = 1) { float v = Loud(p, reach) * volume; if (v > 0.02f) Play(name, v); }
        public static float Loud(Vector3 p, float reach) { float k = Mathf.Clamp01(1 - People.Near(p) / reach); return k * k; }
    }
}
