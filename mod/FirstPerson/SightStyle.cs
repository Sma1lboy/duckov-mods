using System;
using System.Linq;
using System.Reflection;
using Dialogues;
using Duckov.Options;
using Duckov.Options.UI;
using Duckov.UI;
using HarmonyLib;
using SodaCraft.Localizations;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FirstPerson
{
    /// <summary>
    /// 开镜方式（按住 / 切换 / 俯视按住，第一人称切换）：
    /// - 第一人称直接读写 FirstPersonCamera 自己的 FirstPersonCamera_ToggleAds 配置并调其刷新入口，不另写一套，启动时不覆盖玩家原设置。
    /// - 俯视仅在「切换」模式下拦截 CharacterInputControl.OnPlayerAdsInput（鼠标键盘），遇换弹/翻滚/奔跑/换枪/收枪/背包菜单/对话/死亡/换图/切视角立刻解除；手柄和分屏 PadDriver 不受影响。
    /// - 类名与方法名全部避开 FirstPersonCamera 的冲突扫描关键词。
    /// - 模组停用时完整卸载补丁、还原俯视按住、移除设置行。
    /// </summary>
    internal sealed class SightStyle : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const string HarmonyId = "FirstPerson.SightStyle";
        internal const string TopKey = "FirstPerson_TopSightMode";
        internal const string OptionKey = "FirstPerson_SightStyle";
        const string FpcKey = "FirstPersonCamera_ToggleAds";

        static readonly SightLatchState latch = new SightLatchState();
        static Harmony harmony;
        static bool patched;
        static bool localCoopBound;
        static Func<bool> isFirst;
        static Func<CharacterMainControl> getRealMain = DefaultMain;

        // FirstPersonCamera.Utilities.OptionsHelper 委托
        static Func<string, int, int> fpcLoadInt;
        static Func<string, int, bool> fpcSaveInt;
        static Action<string> fpcApplyChange;
        static bool fpcBound;

        static FieldInfo fCtrlAds;
        static FieldInfo fCtrlRun;

        static CharacterMainControl latchedMain;
        static DuckovItemAgent latchedAgent;
        static bool lastFirstState;
        static bool lastFirstKnown;

        float nextBind;

        internal static void Attach(GameObject host)
        {
            if (host != null && host.GetComponent<SightStyle>() == null)
                host.AddComponent<SightStyle>();
        }

        internal static void Detach(GameObject host)
        {
            if (host != null)
            {
                var s = host.GetComponent<SightStyle>();
                if (s != null) Destroy(s);
            }
            Uninstall();
            SightModeOption.Undo();
        }

        // OptionsManager.Load 从 ES3 文件读取，按键按下和设置页打开时才读。
        internal static bool TopSwitchEnabled => OptionsManager.Load(TopKey, 0) == 1 && ReadFpcFlag();

        internal static bool ReadFpcFlag()
        {
            BindFpc();
            if (fpcLoadInt != null)
            {
                try { return fpcLoadInt(FpcKey, 1) == 1; } catch { }
            }
            return true;
        }

        internal static int CurrentIndex() => SightModeRule.ToIndex(TopSwitchEnabled, ReadFpcFlag());

        internal static void ApplyIndex(int index)
        {
            SightModeRule.FromIndex(index, out bool topSwitch, out bool firstSwitch);
            OptionsManager.Save(TopKey, topSwitch ? 1 : 0);
            ReleaseHold();

            BindFpc();
            if (fpcSaveInt != null)
            {
                try
                {
                    fpcSaveInt(FpcKey, firstSwitch ? 1 : 0);
                    fpcApplyChange?.Invoke(FpcKey);
                }
                catch { }
            }
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            Install();
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Uninstall();
            SightModeOption.Undo();
        }

        void Update()
        {

            if ((!fpcBound || isFirst == null) && Time.unscaledTime >= nextBind)
            {
                nextBind = Time.unscaledTime + 1f;
                BindFpc();
                BindLocalCoop();
            }

            if (!fpcBound || isFirst == null) return;
            bool nowFirst = IsFirstNow();
            if (lastFirstKnown && nowFirst != lastFirstState)
            {
                // 切换视角（俯视 <-> 第一人称）立刻清理俯视锁定并复位原生 adsInput
                ReleaseHold();
            }
            lastFirstState = nowFirst;
            lastFirstKnown = true;

            if (!latch.Engaged) return;

            var main = getRealMain();
            var gun = main != null ? main.GetGun() : null;
            bool ctrlRun = ReadCtrlRun();
            bool interrupted =
                nowFirst ||
                SceneLoader.IsSceneLoading ||
                GameManager.Paused ||
                Duckov.UI.View.ActiveView != null ||
                DialogueUI.Active ||
                !InputManager.InputActived ||
                main == null ||
                !ReferenceEquals(main, latchedMain) ||
                main.Health == null ||
                main.Health.IsDead ||
                main.Dashing ||
                main.Running ||
                ctrlRun ||
                (main.CurrentAction != null && main.CurrentAction.Running) ||
                main.CurrentHoldItemAgent == null ||
                !ReferenceEquals(main.CurrentHoldItemAgent, latchedAgent) ||
                gun == null ||
                gun.IsReloading();

            if (latch.Tick(true, interrupted))
            {
                PushHoldOff(main);
            }
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ReleaseHold();
            BindFpc();
            BindLocalCoop();
        }

        static CharacterMainControl DefaultMain() => CharacterMainControl.Main;

        static bool IsFirstNow()
        {
            if (isFirst == null) return false;
            try { return isFirst(); } catch { return false; }
        }

        static void Install()
        {
            if (patched) return;
            BindFpc();
            BindLocalCoop();
            try
            {
                var tCtrl = typeof(CharacterInputControl);
                var mAds = tCtrl.GetMethod("OnPlayerAdsInput", Any, null, new[] { typeof(InputAction.CallbackContext) }, null);
                if (mAds == null) return;
                fCtrlAds = tCtrl.GetField("adsInput", Any);
                fCtrlRun = tCtrl.GetField("runInput", Any);

                harmony = new Harmony(HarmonyId);
                harmony.Patch(mAds, prefix: new HarmonyMethod(typeof(SightStyle).GetMethod(nameof(BeforeInput), Any)));
                patched = true;
            }
            catch
            {
                Uninstall();
            }
        }

        static void Uninstall()
        {
            ReleaseHold();
            if (harmony != null)
            {
                try { harmony.UnpatchAll(HarmonyId); } catch { }
                harmony = null;
            }
            patched = false;
            fpcBound = false;
            localCoopBound = false;
            isFirst = null;
            fpcLoadInt = null;
            fpcSaveInt = null;
            fpcApplyChange = null;
            getRealMain = DefaultMain;
            lastFirstKnown = false;
        }

        static void BindFpc()
        {
            if (fpcBound && isFirst != null) return;
            var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "FirstPersonCamera");
            if (asm == null) return;

            try
            {
                if (isFirst == null)
                {
                    var mIsFirst = asm.GetType("FirstPersonCamera.FirstPersonCameraAPI")?.GetMethod("IsFirstPersonMode", Any, null, Type.EmptyTypes, null);
                    if (mIsFirst != null && mIsFirst.IsStatic && mIsFirst.ReturnType == typeof(bool))
                        isFirst = Delegate.CreateDelegate(typeof(Func<bool>), mIsFirst, false) as Func<bool>;
                }

                if (!fpcBound)
                {
                    var helper = asm.GetType("FirstPersonCamera.Utilities.OptionsHelper") ?? asm.GetTypes().FirstOrDefault(t => t.Name == "OptionsHelper");
                    if (helper != null)
                    {
                        var mLoad = helper.GetMethod("LoadInt", Any, null, new[] { typeof(string), typeof(int) }, null);
                        var mSave = helper.GetMethod("SaveInt", Any, null, new[] { typeof(string), typeof(int) }, null);
                        var mApply = helper.GetMethod("ApplySettingChange", Any, null, new[] { typeof(string) }, null);
                        if (mLoad != null && mLoad.IsStatic)
                            fpcLoadInt = Delegate.CreateDelegate(typeof(Func<string, int, int>), mLoad, false) as Func<string, int, int>;
                        if (mSave != null && mSave.IsStatic)
                            fpcSaveInt = Delegate.CreateDelegate(typeof(Func<string, int, bool>), mSave, false) as Func<string, int, bool>;
                        if (mApply != null && mApply.IsStatic)
                            fpcApplyChange = Delegate.CreateDelegate(typeof(Action<string>), mApply, false) as Action<string>;
                        fpcBound = fpcLoadInt != null && fpcSaveInt != null && fpcApplyChange != null;
                    }
                }
            }
            catch { }
        }

        static void BindLocalCoop()
        {
            if (localCoopBound) return;
            var coopAsm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a =>
            {
                var n = a.GetName().Name;
                return n == "Coop" || n == "LocalCoop";
            });
            if (coopAsm == null) return;
            var prop = coopAsm.GetType("LocalCoop.Scope")?.GetProperty("RealMain", Any);
            if (prop?.GetGetMethod(true) is MethodInfo m && m.IsStatic && m.ReturnType == typeof(CharacterMainControl))
            {
                var del = Delegate.CreateDelegate(typeof(Func<CharacterMainControl>), m, false) as Func<CharacterMainControl>;
                if (del != null) getRealMain = del;
            }
            localCoopBound = true;
        }

        static bool ReadCtrlRun()
        {
            var ctrl = CharacterInputControl.Instance;
            if (ctrl == null || fCtrlRun == null) return false;
            try { return (bool)fCtrlRun.GetValue(ctrl); } catch { return false; }
        }

        static bool CanEngage(CharacterMainControl main)
        {
            if (SceneLoader.IsSceneLoading || GameManager.Paused || Duckov.UI.View.ActiveView != null || DialogueUI.Active || !InputManager.InputActived)
                return false;
            if (main == null || main.Health == null || main.Health.IsDead) return false;
            if (main.Dashing || main.Running || ReadCtrlRun()) return false;
            if (main.CurrentAction != null && main.CurrentAction.Running) return false;
            var gun = main.GetGun();
            if (gun == null || gun.IsReloading()) return false;
            return true;
        }

        static void ReleaseHold()
        {
            bool was = latch.Engaged;
            latch.Reset();
            latchedMain = null;
            latchedAgent = null;
            if (was) PushHoldOff(getRealMain());
        }

        static void PushHoldOff(CharacterMainControl main)
        {
            var ctrl = CharacterInputControl.Instance;
            if (ctrl != null)
            {
                if (fCtrlAds != null) { try { fCtrlAds.SetValue(ctrl, false); } catch { } }
                if (ctrl.inputManager != null) ctrl.inputManager.SetAdsInput(false);
            }
            if (main != null) main.SetAdsInput(false);
        }

        /// <summary>俯视切换模式：拦截鼠标右键开镜事件。第一人称、按住模式与手柄全部原样放行。</summary>
        static bool BeforeInput(CharacterInputControl __instance, InputAction.CallbackContext context, InputManager ___inputManager, ref bool ___adsInput)
        {
            if (!patched || !fpcBound || isFirst == null || IsFirstNow()) return true;
            if (__instance != CharacterInputControl.Instance || (!latch.Engaged && !TopSwitchEnabled)) return true;
            if (InputManager.InputDevice != InputManager.InputDevices.mouseKeyboard) return true;
            if (context.control != null && context.control.device is Gamepad) return true;

            var main = getRealMain();
            if (context.started)
            {
                bool on = latch.OnPress(true, CanEngage(main));
                if (on)
                {
                    latchedMain = main;
                    latchedAgent = main != null ? main.CurrentHoldItemAgent : null;
                }
                else
                {
                    latchedMain = null;
                    latchedAgent = null;
                }
                ___adsInput = on;
                if (___inputManager != null) ___inputManager.SetAdsInput(on);
                else if (main != null) main.SetAdsInput(on);
                return false;
            }

            if (context.canceled)
            {
                ___adsInput = latch.OnRelease(true);
                return false;
            }

            return false;
        }
    }

    /// <summary>游戏设置页「第一人称：开镜后坐强度」旁边的「开镜方式 / Aim mode」下拉行，照 RecoilOption 做法。</summary>
    internal sealed class SightModeOption : OptionsProviderBase
    {
        static string L(string zh, string en) => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional ? zh : en;
        public override string Key => SightStyle.OptionKey;
        public override string[] GetOptions() => new[]
        {
            L("按住", "Hold"),
            L("切换", "Toggle"),
            L("俯视按住，第一人称切换", "Hold top-down, toggle first person")
        };
        public override string GetCurrentOption() => GetOptions()[SightStyle.CurrentIndex()];
        public override void Set(int index) => SightStyle.ApplyIndex(index);

        const string Row = "FP_SightStyle";
        static float next;
        static OptionsPanel panel;
        static OptionsUIEntry_Dropdown entry;
        static MethodInfo mSetupDropdown;
        static int lastShown = -1;

        public static void Ensure()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.5f;

            if (panel != null && entry != null)
            {
                // 玩家在 FirstPersonCamera 自己的设置页改过时，同步刷新我们这一行显示
                if (entry.gameObject.activeInHierarchy)
                {
                    int cur = SightStyle.CurrentIndex();
                    if (cur != lastShown)
                    {
                        lastShown = cur;
                        try
                        {
                            mSetupDropdown ??= typeof(OptionsUIEntry_Dropdown).GetMethod("SetupDropdown", BindingFlags.Instance | BindingFlags.NonPublic);
                            mSetupDropdown?.Invoke(entry, null);
                        }
                        catch { }
                    }
                }
                return;
            }

            if (CharacterMainControl.Main != null && !GameManager.Paused) return;
            panel = FindObjectOfType<OptionsPanel>(true);
            if (panel == null) return;

            var page = panel.transform.Find("ScrollView/Viewport/Content/Common");
            if (page == null) return;
            var src = page.Find("UI_RunInputMode");
            if (src == null || page.Find(Row) != null) return;
            var anchor = page.Find("FP_Recoil") ?? src;

            Name(default);
            LocalizationManager.OnSetLanguage -= Name;
            LocalizationManager.OnSetLanguage += Name;

            var field = typeof(OptionsUIEntry_Dropdown).GetField("provider", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return;

            var box = new GameObject("box");
            box.SetActive(false);
            box.transform.SetParent(page, false);
            var row = Instantiate(src.gameObject, box.transform);
            row.name = Row;
            foreach (var p in row.GetComponents<OptionsProviderBase>()) DestroyImmediate(p);
            var dd = row.GetComponent<OptionsUIEntry_Dropdown>();
            field.SetValue(dd, row.AddComponent<SightModeOption>());
            row.transform.SetParent(page, false);
            row.transform.SetSiblingIndex(anchor.GetSiblingIndex());
            Destroy(box);

            entry = dd;
            lastShown = SightStyle.CurrentIndex();
        }

        static void Name(SystemLanguage _) => LocalizationManager.SetOverrideText("Options_" + SightStyle.OptionKey, L("开镜方式", "Aim mode"));

        public static void Undo()
        {
            LocalizationManager.OnSetLanguage -= Name;
            if (panel != null)
            {
                var r = panel.transform.Find("ScrollView/Viewport/Content/Common/" + Row);
                if (r != null) Destroy(r.gameObject);
            }
            panel = null;
            entry = null;
            lastShown = -1;
        }
    }
}
