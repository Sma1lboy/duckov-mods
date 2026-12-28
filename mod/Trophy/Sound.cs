using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Duckov.Options;
using Duckov.Options.UI;
using FMOD;
using FMODUnity;
using TacticalLootUI;
using UnityEngine;

namespace Trophy
{
    /// <summary>屋里的声音：很轻的底噪、偶尔一声木头响、踩木地板。自己合成的，接在游戏的「音效」总线上。放不出来就安静，不影响别的。</summary>
    internal static class Air
    {
        public const string Key = "TrophyAmbience"; private static readonly float[] levels = { 0, 0.5f, 1 }; private static bool read; private static int level = 1; private static readonly Dictionary<string, FMOD.Sound> made = new Dictionary<string, FMOD.Sound>(); private static ChannelGroup bus; private static bool ready, failed; private static Channel room; private static float fade, creak; private static int foot;
        /// <summary>给测试用：放了什么、多大声。</summary>
        public static Action<string, float> Played { get; set; } public static bool Humming { get { bool on = false; return room.hasHandle() && room.isPlaying(out on) == RESULT.OK && on; } }
        public static int Level { get { if (!read) { read = true; Load(Key); OptionsManager.OnOptionsChanged += Load; } return level; } }
        private static void Load(string key) { if (key == Key) try { level = Mathf.Clamp(OptionsManager.Load(Key, 1), 0, 2); } catch (Exception e) { UnityEngine.Debug.LogWarning("[Trophy] 读不到声音设置: " + e.Message); } }
        public static Channel Play(string name, float volume, float pitch = 1, bool loop = false, bool always = false)
        {
            float k = always ? 1 : levels[Level]; if (failed || k <= 0) return default; try
            {
                if (!ready) { if (!RuntimeManager.IsInitialized) return default; var b = RuntimeManager.GetBus("bus:/Master/SFX"); b.lockChannelGroup(); RuntimeManager.StudioSystem.flushCommands(); if (b.getChannelGroup(out bus) != RESULT.OK) return default; ready = true; }
                if (!made.TryGetValue(name, out var s)) { using var f = Assembly.GetExecutingAssembly().GetManifestResourceStream("sound." + name + ".wav") ?? throw new FileNotFoundException(name); var data = new byte[f.Length]; int n = 0; while (n < data.Length) n += f.Read(data, n, data.Length - n); var info = new CREATESOUNDEXINFO { cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)data.Length }; var r = RuntimeManager.CoreSystem.createSound(data, MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._2D | (loop ? MODE.LOOP_NORMAL : MODE.LOOP_OFF), ref info, out s); if (r != RESULT.OK) throw new Exception(name + " " + r); made[name] = s; }
                if (RuntimeManager.CoreSystem.playSound(s, bus, true, out var c) != RESULT.OK) return default; c.setPitch(pitch); c.setVolume(volume * k); c.setPaused(false); Played?.Invoke(name, volume * k); return c;
            }
            catch (Exception e) { failed = true; UnityEngine.Debug.LogWarning("[Trophy] 声音放不出来：" + e.Message); return default; }
        }
        public static void Enter() { fade = 0; creak = 9; room = Play("room", 0, 1, true); CharacterSoundMaker.OnFootStepSound += Step; }
        /// <summary>out1 是正在往外走，跟着黑场一起淡掉。</summary>
        public static void Tick(float dt, bool out1) { fade = Mathf.MoveTowards(fade, out1 ? 0 : 1, dt / (out1 ? 0.25f : 1.6f)); if (Level > 0 && !room.hasHandle() && !out1) room = Play("room", 0, 1, true); if (room.hasHandle()) room.setVolume(0.16f * fade * levels[Level]); if ((creak -= dt) > 0) return; creak = UnityEngine.Random.Range(14f, 32f); if (!out1) Play("creak" + UnityEngine.Random.Range(1, 4), 0.07f, UnityEngine.Random.Range(0.85f, 1.1f)); }
        public static void Leave() { CharacterSoundMaker.OnFootStepSound -= Step; if (room.hasHandle()) room.stop(); room = default; }
        /// <summary>原版自己的脚步照响，这里在下面垫一层木地板。踩在地毯上更闷更轻。</summary>
        private static void Step(Vector3 at, CharacterSoundMaker.FootStepTypes type, CharacterMainControl who) { var r = Room.Now; if (r == null || who == null || !who.IsMainCharacter) return; bool soft = r.OnRug(at), run = type == CharacterSoundMaker.FootStepTypes.runLight || type == CharacterSoundMaker.FootStepTypes.runHeavy; foot = (foot + UnityEngine.Random.Range(1, 4)) % 4; Play("step" + (foot + 1), (soft ? 0.12f : 0.26f) * (run ? 1.3f : 1), UnityEngine.Random.Range(0.93f, 1.07f) * (soft ? 0.78f : 1)); }
        public static void Clear() { Leave(); foreach (var s in made.Values) s.release(); made.Clear(); }

        // ---- 设置页里的一行：照着「奔跑方式」复制，换成自己的选项 ----
        // 找设置页要翻遍场景，所以只在换了场景后的几秒里找，找到的行还在就不再翻
        private static readonly List<GameObject> rows = new List<GameObject>(); private static float until; private static void Loaded(UnityEngine.SceneManagement.Scene _, UnityEngine.SceneManagement.LoadSceneMode __) => until = Time.unscaledTime + 3;
        public static void Watch() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += Loaded; until = Time.unscaledTime + 3; }
        public static void Row()
        {
            if (Time.unscaledTime > until && rows.Count > 0 && rows.TrueForAll(r => r != null)) return; rows.RemoveAll(r => r == null);
            foreach (var panel in UnityEngine.Object.FindObjectsOfType<OptionsPanel>(true))
            {
                var page = panel.transform.Find("ScrollView/Viewport/Content/Common"); var src = page != null ? page.Find("UI_RunInputMode") : null; if (src == null || page.Find("TL_Trophy") != null) continue; var field = typeof(OptionsUIEntry_Dropdown).GetField("provider", BindingFlags.Instance | BindingFlags.NonPublic); if (field == null) return;
                var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(page, false); var row = UnityEngine.Object.Instantiate(src.gameObject, box.transform); row.name = "TL_Trophy"; rows.Add(row); foreach (var p in row.GetComponents<OptionsProviderBase>()) UnityEngine.Object.DestroyImmediate(p); field.SetValue(row.GetComponent<OptionsUIEntry_Dropdown>(), row.AddComponent<AirOption>()); row.transform.SetParent(page, false); row.transform.SetSiblingIndex(src.GetSiblingIndex() + 1); UnityEngine.Object.Destroy(box); // 先放进没激活的节点，换好选项它的脚本才开始跑
            }
        }
        public static void DropRow() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Loaded; rows.Clear(); foreach (var o in Resources.FindObjectsOfTypeAll<AirOption>()) if (o != null && o.gameObject.scene.IsValid()) UnityEngine.Object.Destroy(o.gameObject); }
    }
    internal sealed class AirOption : OptionsProviderBase
    {
        public override string Key => Air.Key; public override string[] GetOptions() => new[] { Ui.L("关", "Off"), Ui.L("轻", "Soft"), Ui.L("明显", "Clear") }; public override string GetCurrentOption() => GetOptions()[Air.Level]; public override void Set(int index) { OptionsManager.Save(Key, index); Air.Play("step1", 0.3f); }
    }
}
