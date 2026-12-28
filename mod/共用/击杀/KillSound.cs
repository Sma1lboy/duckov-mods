using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Duckov.Options;
using FMOD;
using FMODUnity;
using UnityEngine;

#if LOCALCOOP
namespace LocalCoop
#else
namespace TacticalLootUI
#endif
{
    /// <summary>
    /// 命中和击杀的声音。文件是自己合成的，编在 dll 里；接到游戏的「音效」总线上播放，跟着音效音量走，不碰原版的声音事件。
    /// 打开时，原版那几个命中音在同一帧就停掉，不会叠在一起；关掉时原版照旧。
    /// </summary>
    internal sealed class KillSound : MonoBehaviour
    {
        public enum Kind { Hit, Head, Break, Kill, Tick, Settle }
        public const string Key = "HitKillSound"; private static readonly float[] levels = { 0, 0.4f, 0.7f, 1f };
        private static readonly string[] names = { "hit", "head", "break", "kill", "tick", "settle" }; private static readonly float[] rest = { 0.05f, 0.07f, 0.15f, 0.09f, 0.03f, 0.1f }; // 同一种声音至少隔这么久，连射时不刺耳
        private static readonly string[] vanilla = { "event:/SFX/Combat/Marker/hitmarker", "event:/SFX/Combat/Marker/hitmarker_head", "event:/SFX/Combat/Marker/killmarker", "event:/SFX/Combat/Marker/killmarker_head" };
        private static KillSound me; private static readonly Sound[] sounds = new Sound[6]; private static readonly float[] last = new float[6]; private static ChannelGroup bus; private static bool ready, failed, read; private static int level = 2; private static bool hush;
        /// <summary>给测试和录像用：放了什么、什么时候。</summary>
        public static Action<string, float, float> Played { get; set; }

        public static int Level { get { if (!read) { read = true; Load(Key); OptionsManager.OnOptionsChanged += Load; } return level; } }
        private static void Load(string key) { if (key == Key) try { level = Mathf.Clamp(OptionsManager.Load(Key, 2), 0, 3); } catch (Exception e) { UnityEngine.Debug.LogWarning("[击杀音效] 读不到音量设置: " + e.Message); } }

        public static void Play(Kind k, float pitch = 1, float volume = 1)
        {
            if (Level == 0 || failed) return; int i = (int)k; float now = Time.unscaledTime; if (now - last[i] < rest[i]) return; last[i] = now;
            try
            {
                if (!ready && !Open()) return; pitch *= UnityEngine.Random.Range(0.97f, 1.03f); if (RuntimeManager.CoreSystem.playSound(sounds[i], bus, true, out var c) != RESULT.OK) return;
                c.setPitch(pitch); c.setVolume(volume * levels[level]); c.setPaused(false); Played?.Invoke(names[i], pitch, volume * levels[level]);
            }
            catch (Exception e) { failed = true; UnityEngine.Debug.LogWarning("[击杀音效] 放不出来，改回原版: " + e.Message); }
        }
        /// <summary>这一帧有命中或击杀：把原版的提示音停掉。放在帧末做，原版先放还是后放都一样。</summary>
        public static void Hush() { if (Level == 0 || failed) return; if (me == null) { var go = new GameObject("KillSound") { hideFlags = HideFlags.HideAndDontSave }; DontDestroyOnLoad(go); me = go.AddComponent<KillSound>(); } hush = true; }

        private static bool Open()
        {
            if (!RuntimeManager.IsInitialized) return false; var b = RuntimeManager.GetBus("bus:/Master/SFX"); b.lockChannelGroup(); RuntimeManager.StudioSystem.flushCommands(); if (b.getChannelGroup(out bus) != RESULT.OK) return false;
            var a = Assembly.GetExecutingAssembly(); for (int i = 0; i < names.Length; i++)
            {
                using var s = a.GetManifestResourceStream("kill." + names[i] + ".wav") ?? throw new FileNotFoundException(names[i]); var data = new byte[s.Length]; int n = 0; while (n < data.Length) n += s.Read(data, n, data.Length - n);
                var info = new CREATESOUNDEXINFO { cbsize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)data.Length }; var r = RuntimeManager.CoreSystem.createSound(data, MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._2D | MODE.LOOP_OFF, ref info, out sounds[i]); if (r != RESULT.OK) throw new Exception(names[i] + " " + r);
            }
            return ready = true;
        }
        private void LateUpdate()
        {
            if (!hush) return; hush = false; try { foreach (var p in vanilla) if (RuntimeManager.StudioSystem.getEvent(p, out var d) == RESULT.OK && d.getInstanceList(out var all) == RESULT.OK) foreach (var x in all) x.stop(FMOD.Studio.STOP_MODE.IMMEDIATE); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[击杀音效] 停不掉原版命中音: " + e.Message); }
        }
    }
}
