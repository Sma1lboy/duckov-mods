using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using FMOD;
using FMODUnity;
using UnityEngine;

namespace SkinShop
{
    /// <summary>自己合成的声音，接在游戏的「音效」总线上，跟着音效音量走。放不出来就安静，不影响别的。</summary>
    internal static class Sound
    {
        private static readonly Dictionary<string, FMOD.Sound> made = new Dictionary<string, FMOD.Sound>(); private static ChannelGroup bus; private static bool ready, failed;
        /// <summary>给测试和配声用：放了什么、音高、音量、什么时候。</summary>
        public static Action<string, float, float> Played { get; set; }
        /// <summary>打开商城时先把过场的声音读好，一格读一个，第一次抽取就不会顿一下。</summary>
        public static void Warm() { if (!failed && Config.Now.Volume > 0) _ = Lag.Spread("读声音", All()); }
        private static IEnumerable<int> All() { bool ok; try { ok = Bus(); } catch (Exception) { ok = false; } /* 这里不成不算坏，真要放时再试 */ if (!ok) yield break; yield return 0; foreach (var n in new[] { "pay", "hum", "roll", "servo", "clunk", "scan", "stamp", "power", "gate", "engrave", "good", "fine", "dive", "whip", "thud", "crest", "tick" }) { try { Get(n, n == "hum"); } catch (Exception) { yield break; } yield return 0; } }
        private static bool Bus() { if (ready) return true; if (!RuntimeManager.IsInitialized) return false; var b = RuntimeManager.GetBus("bus:/Master/SFX"); b.lockChannelGroup(); RuntimeManager.StudioSystem.flushCommands(); return ready = b.getChannelGroup(out bus) == RESULT.OK; }
        private static FMOD.Sound Get(string name, bool loop)
        {
            if (made.TryGetValue(name, out var s)) return s; using var f = Assembly.GetExecutingAssembly().GetManifestResourceStream("sound." + name + ".wav") ?? throw new FileNotFoundException(name); var data = new byte[f.Length]; int n = 0; while (n < data.Length) n += f.Read(data, n, data.Length - n);
            var info = new CREATESOUNDEXINFO { cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)data.Length }; var r = RuntimeManager.CoreSystem.createSound(data, MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._2D | (loop ? MODE.LOOP_NORMAL : MODE.LOOP_OFF), ref info, out s); if (r != RESULT.OK) throw new Exception(name + " " + r); return made[name] = s;
        }
        public static Channel Play(string name, float volume = 1, float pitch = 1, bool loop = false)
        {
            Played?.Invoke(name, pitch, volume); if (failed || Config.Now.Volume <= 0) return default;
            try
            {
                if (!Bus()) return default; var s = Get(name, loop);
                if (RuntimeManager.CoreSystem.playSound(s, bus, true, out var c) != RESULT.OK) return default; c.setPitch(pitch); c.setVolume(volume * Config.Now.Volume); c.setPaused(false); return c;
            }
            catch (Exception e) { failed = true; UnityEngine.Debug.LogWarning("[SkinShop] 声音放不出来：" + e.Message); return default; }
        }
        public static void Volume(Channel c, float v) { if (c.hasHandle()) c.setVolume(v * Config.Now.Volume); }
        public static void Stop(Channel c) { if (c.hasHandle()) c.stop(); }
        public static void Clear() { foreach (var s in made.Values) s.release(); made.Clear(); }
    }
}
