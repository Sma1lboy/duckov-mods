using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Duckov.Options;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;

namespace TacticalLootUI
{
    /// <summary>
    /// 界面音效。文件是自己合成的，编在 dll 里，接在游戏的「音效」总线上，跟着音效音量走。
    /// 原版按钮的悬停、点击声在同一帧停掉，换成我们的，所以所有界面（包括别的模组的）声音都是一套。选「原版」时完全不插手。
    /// </summary>
    [DefaultExecutionOrder(2000)]
    internal sealed class UiSound : MonoBehaviour
    {
        public const string Key = "InterfaceSound"; private static readonly float[] levels = { 0, 0.4f, 0.7f, 1f };
        private static UiSound me; private static readonly Dictionary<string, (Sound s, float last)> bank = new Dictionary<string, (Sound, float)>(); private static ChannelGroup bus; private static bool ready, failed, read; private static int level = 2;
        /// <summary>原版事件 → 换成哪个。空的只停不换。</summary>
        private static readonly (string path, string ours)[] swap = { ("UI/hover", "hover"), ("UI/click", "press"), ("UI/confirm", "press"), ("UI/destination_show", "target"), ("UI/destination_confirm", "stamp"), ("UI/sceneloader_click", "press"), ("UI/game_start", "stamp") };
        private static readonly EventDescription[] events = new EventDescription[swap.Length];
        /// <summary>给测试和录像用：放了什么、什么时候。</summary>
        public static Action<string, float, float> Played { get; set; }
        /// <summary>搜东西时，「稀有度与搜索音效」会借原版的几个界面音来响。这时只停不换，声音由我们按稀有度放。</summary>
        public static bool Looting;

        public static int Level { get { if (!read) { read = true; Load(Key); OptionsManager.OnOptionsChanged += Load; } return level; } }
        private static void Load(string key) { if (key == Key) try { level = Mathf.Clamp(OptionsManager.Load(Key, 2), 0, 3); } catch (Exception e) { UnityEngine.Debug.LogWarning("[界面音效] 读不到音量设置: " + e.Message); } }

        public static void Ensure() { if (me != null) return; var go = new GameObject("UiSound") { hideFlags = HideFlags.HideAndDontSave }; DontDestroyOnLoad(go); me = go.AddComponent<UiSound>(); }
        /// <param name="rest">同一种声音至少隔这么久。</param>
        public static void Play(string name, float pitch = 1, float volume = 1, float rest = 0.035f)
        {
            if (Level == 0 || failed) return;
            try
            {
                if (!ready && !Open()) return; var b = bank[name]; float now = Time.unscaledTime; if (now - b.last < rest && now >= b.last) return; bank[name] = (b.s, now);
                if (RuntimeManager.CoreSystem.playSound(b.s, bus, true, out var c) != RESULT.OK) return; c.setPitch(pitch); c.setVolume(volume * levels[level]); c.setPaused(false); Played?.Invoke(name, pitch, volume * levels[level]);
            }
            catch (Exception e) { failed = true; UnityEngine.Debug.LogWarning("[界面音效] 放不出来，改回原版: " + e.Message); }
        }
        private Channel loop; private float loopTo, loopNow; private bool looping;
        /// <summary>循环放一段底噪，慢慢进、慢慢出。音量给 0 就是停。界面音效选「原版」时不放。</summary>
        public static void Ambient(string name, float volume)
        {
            Ensure(); me.loopTo = volume; if (volume <= 0 || me.looping || Level == 0 || failed) return;
            try { if (!ready && !Open()) return; if (RuntimeManager.CoreSystem.playSound(bank[name].s, bus, true, out me.loop) != RESULT.OK) return; me.loop.setMode(MODE.LOOP_NORMAL); me.loop.setLoopCount(-1); me.loop.setVolume(me.loopNow = 0); me.loop.setPaused(false); me.looping = true; } catch (Exception e) { UnityEngine.Debug.LogWarning("[界面音效] 底噪 " + e.Message); }
        }
        private void Update() { if (!looping) return; float to = Level == 0 ? 0 : loopTo * levels[level]; loopNow = UnityEngine.Mathf.MoveTowards(loopNow, to, UnityEngine.Time.unscaledDeltaTime * 0.12f); loop.setVolume(loopNow); if (loopNow <= 0 && to <= 0) { loop.stop(); looping = false; } }
        /// <summary>玩家自己给「稀有度与搜索音效」放了 mp3 的，听玩家的。</summary>
        public static bool OwnLootSounds { get { if (own == null) { own = false; foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "ItemLevelAndSearchSoundMod") own = (a.GetType("ItemLevelAndSearchSoundMod.ModBehaviour")?.GetField("ItemValueLevelSound", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as System.Collections.ICollection)?.Count > 0; } return own.Value; } }
        private static bool? own;

        private static bool Open()
        {
            if (!RuntimeManager.IsInitialized) return false; var b = RuntimeManager.GetBus("bus:/Master/SFX"); b.lockChannelGroup(); RuntimeManager.StudioSystem.flushCommands(); if (b.getChannelGroup(out bus) != RESULT.OK) return false;
            var a = Assembly.GetExecutingAssembly(); foreach (var res in a.GetManifestResourceNames())
            {
                if (!res.StartsWith("ui.") || !res.EndsWith(".wav")) continue; using var s = a.GetManifestResourceStream(res); var data = new byte[s.Length]; int n = 0; while (n < data.Length) n += s.Read(data, n, data.Length - n);
                var info = new CREATESOUNDEXINFO { cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)data.Length }; var r = RuntimeManager.CoreSystem.createSound(data, MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._2D | MODE.LOOP_OFF, ref info, out var x); if (r != RESULT.OK) throw new Exception(res + " " + r); bank[res.Substring(3, res.Length - 7)] = (x, -9);
            }
            for (int i = 0; i < swap.Length; i++) if (RuntimeManager.StudioSystem.getEvent("event:/" + swap[i].path, out events[i]) != RESULT.OK) UnityEngine.Debug.Log("[界面音效] 没有原版事件 " + swap[i].path);
            return ready = true;
        }

        private void LateUpdate()
        {
            if (Level == 0 || failed) return;
            try
            {
                if (!ready && !Open()) return;
                for (int i = 0; i < events.Length; i++)
                {
                    if (!events[i].isValid() || events[i].getInstanceCount(out int n) != RESULT.OK || n == 0 || events[i].getInstanceList(out var all) != RESULT.OK) continue; bool fresh = false;
                    foreach (var x in all) { x.getPlaybackState(out var st); if (st == PLAYBACK_STATE.STOPPED || st == PLAYBACK_STATE.STOPPING) continue; x.stop(FMOD.Studio.STOP_MODE.IMMEDIATE); fresh = true; }
                    if (fresh && !(Looting && i > 1)) Play(swap[i].ours, 1, 1, i == 5 ? 0.6f : 0.05f);
                }
            }
            catch (Exception e) { failed = true; UnityEngine.Debug.LogWarning("[界面音效] 改回原版: " + e.Message); }
        }
    }
}
