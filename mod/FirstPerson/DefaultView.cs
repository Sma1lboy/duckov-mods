using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FirstPerson
{
    /// <summary>
    /// 修正 FirstPersonCamera（3785095584）在进图、退出游戏机/捏脸台时强制切第一人称的问题：
    /// - Harmony 精准挂在 WaitForCharacterAndReinitialize、SpecificInteract_Start/Stop/InternalStopInteract、
    ///   FirstPersonCameraController.ToggleView 与 SetFirstPerson 上，不改写前置模组文件与配置。
    /// - 进游戏默认俯视，拦截自动切入时 EnableFirstPerson 根本不会跑，进图头几帧零闪烁。
    /// - 玩家按 F5（或改过的键）走 ToggleView 记住选择；同局内换图、撤离回基地、用完游戏机和捏脸台都保持玩家之前选的视角。
    /// - 不全局封死 SetFirstPerson，外部直接调用照常放行并记住。
    /// - 模组停用时完整卸载 Harmony 补丁。
    /// </summary>
    internal class DefaultView : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const string HarmonyId = "FirstPerson.DefaultView";

        static readonly ViewGuard guard = new ViewGuard();
        static Harmony harmony;
        static bool patched;
        static int autoEnterDepth;
        static int interactExitDepth;
        static PropertyInfo pIsFirst;
        static FieldInfo fIsFirst, fToggleKey;
        static MethodInfo mGetToggleKey;
        static Type apiType, controllerType;

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryInstall();
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Uninstall();
        }

        void Update()
        {
            if (!patched) TryInstall();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            string n = scene.name ?? "";
            if (n.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                guard.OnMainMenu();
            }
        }

        internal static void TryInstall()
        {
            if (patched) return;
            var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "FirstPersonCamera");
            if (asm == null) return;
            var ctl = asm.GetType("FirstPersonCamera.FirstPersonCameraController");
            var api = asm.GetType("FirstPersonCamera.FirstPersonCameraAPI");
            if (ctl == null) return;

            apiType = api;
            controllerType = ctl;
            pIsFirst = ctl.GetProperty("IsFirstPersonMode", Any);
            fIsFirst = ctl.GetField("isFirstPersonMode", Any);
            fToggleKey = ctl.GetField("toggleKey", Any);
            mGetToggleKey = api?.GetMethod("GetToggleKeyCode", Any);

            try
            {
                harmony = new Harmony(HarmonyId);
                var me = typeof(DefaultView);

                // 1. ToggleView：玩家按切换键时记住选择
                var mToggle = ctl.GetMethod("ToggleView", Any);
                if (mToggle != null)
                    harmony.Patch(mToggle, postfix: new HarmonyMethod(me.GetMethod(nameof(AfterToggle), Any)));

                // 2. SetFirstPerson(bool)：仅在自动切入上下文里按 WantFirst 拦截，不全局拦死
                var mSet = ctl.GetMethod("SetFirstPerson", Any, null, new[] { typeof(bool) }, null);
                if (mSet != null)
                    harmony.Patch(mSet, prefix: new HarmonyMethod(me.GetMethod(nameof(BeforeSetFirst), Any)));

                // 3. 进图自动切第一人称：ModBehaviour.<WaitForCharacterAndReinitialize>*.MoveNext
                var fpcMod = asm.GetType("FirstPersonCamera.ModBehaviour");
                var waitSm = fpcMod?.GetNestedTypes(Any).FirstOrDefault(t => t.Name.Contains("WaitForCharacterAndReinitialize"));
                var mWait = waitSm?.GetMethod("MoveNext", Any);
                if (mWait != null)
                    harmony.Patch(mWait, prefix: new HarmonyMethod(me.GetMethod(nameof(EnterAuto), Any)), finalizer: new HarmonyMethod(me.GetMethod(nameof(ExitAuto), Any)));

                // 4. 退出游戏机/捏脸台自动切第一人称
                foreach (var tn in new[]
                {
                    "FirstPersonCamera.Patches.SpecificInteract_StopInteract_EnterFirstPerson",
                    "FirstPersonCamera.Patches.SpecificInteract_InternalStopInteract_EnterFirstPerson"
                })
                {
                    var mStop = asm.GetType(tn)?.GetMethod("Prefix", Any);
                    if (mStop != null)
                        harmony.Patch(mStop, prefix: new HarmonyMethod(me.GetMethod(nameof(EnterAuto), Any)), finalizer: new HarmonyMethod(me.GetMethod(nameof(ExitAuto), Any)));
                }

                // 5. 进入游戏机/捏脸台时临时退出第一人称：不覆盖 WantFirst
                var mStart = asm.GetType("FirstPersonCamera.Patches.SpecificInteract_StartInteract_ExitFirstPerson")?.GetMethod("Postfix", Any);
                if (mStart != null)
                    harmony.Patch(mStart, prefix: new HarmonyMethod(me.GetMethod(nameof(EnterInteractExit), Any)), finalizer: new HarmonyMethod(me.GetMethod(nameof(ExitInteractExit), Any)));

                try { ActionHandoff.Install(harmony, ctl); }
                catch (Exception e) { Debug.LogWarning("[FirstPerson] 前置版本不匹配，保留原有翻滚输入: " + e.Message); }

                patched = true;
                Debug.Log("[FirstPerson] 默认俯视与视角记忆已接管（按 " + ViewGuard.FormatKey(GetToggleKey().ToString()) + " 切换第一人称）");
            }
            catch (Exception e)
            {
                Debug.LogError("[FirstPerson] 默认俯视补丁挂载失败: " + e);
                Uninstall();
            }
        }

        static void Uninstall()
        {
            if (harmony != null)
            {
                try { harmony.UnpatchAll(HarmonyId); } catch { }
                harmony = null;
            }
            ActionHandoff.Reset();
            patched = false;
            autoEnterDepth = 0;
            interactExitDepth = 0;
        }

        static void EnterAuto() => autoEnterDepth++;
        static Exception ExitAuto(Exception __exception) { if (autoEnterDepth > 0) autoEnterDepth--; return __exception; }

        static void EnterInteractExit() => interactExitDepth++;
        static Exception ExitInteractExit(Exception __exception) { if (interactExitDepth > 0) interactExitDepth--; return __exception; }

        static void AfterToggle(object __instance)
        {
            bool now = ReadIsFirst(__instance);
            guard.OnToggle(now);
        }

        static bool BeforeSetFirst(bool enable)
        {
            if (!enable) ActionHandoff.Reset();
            return guard.OnSetFirstPerson(enable, autoEnterDepth > 0, interactExitDepth > 0);
        }

        static bool ReadIsFirst(object instance)
        {
            if (instance == null) return false;
            if (pIsFirst != null) return (bool)pIsFirst.GetValue(instance);
            if (fIsFirst != null) return (bool)fIsFirst.GetValue(instance);
            return false;
        }

        internal static KeyCode GetToggleKey()
        {
            try
            {
                if (mGetToggleKey != null) return (KeyCode)mGetToggleKey.Invoke(null, null);
                if (controllerType != null)
                {
                    var inst = controllerType.GetProperty("Instance", Any)?.GetValue(null) ?? controllerType.GetField("Instance", Any)?.GetValue(null);
                    if (inst != null && fToggleKey != null) return (KeyCode)fToggleKey.GetValue(inst);
                }
            }
            catch { }
            return KeyCode.F5;
        }
    }

    /// <summary>
    /// 只在第一人称、主角手里的同一把枪上接续输入。与视角补丁同装同卸。
    /// 原版每帧先更新当前动作，再按能否奔跑更新移动。就在两者中间交还右键，
    /// 让下一次 UpdateAds 自己按枪和配件的 AdsSpeed 走，不改枪的属性或进度。
    /// </summary>
    internal static class ActionHandoff
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static Func<object> instance;
        static FieldInfo first, player, newInput, toggle, latched, processed, blocked, preferAim, slideFire;
        static FieldInfo position, rotation, pivot;
        static MethodInfo ui, unavailable, inspecting, wantsAim;
        static ItemAgent_Gun rolling, aiming;
        static bool queuedAim, queuedShot;
        static int dashFrame = -1, aimFrame = -1;
        static Vector3 fromPosition, fromRotation, fromPivot;

        internal static void Install(Harmony harmony, Type controller)
        {
            FieldInfo Field(string name) => controller.GetField(name, Any) ?? throw new MissingFieldException(name);
            MethodInfo Method(Type t, string name) => t.GetMethod(name, Any) ?? throw new MissingMethodException(name);
            HarmonyMethod Hook(string name) => new HarmonyMethod(Method(typeof(ActionHandoff), name));
            instance = (Func<object>)Delegate.CreateDelegate(typeof(Func<object>), Method(controller, "get_Instance"));
            first = Field("isFirstPersonMode");
            player = Field("mainCharacter");
            newInput = Field("useNewInputSystem");
            toggle = Field("toggleAdsEnabledOption");
            latched = Field("adsToggleLatched");
            processed = Field("adsToggleInputProcessedFrame");
            blocked = Field("adsBlockedBySlide");
            preferAim = Field("sprintAimOverrideActive");
            slideFire = Field("allowSlideFireOption");
            position = Field("weaponAnimationPosition");
            rotation = Field("weaponAnimationRotation");
            pivot = Field("sprintCameraPivotRotation");
            ui = Method(controller, "IsUiBlocking");
            unavailable = Method(controller, "get_ShouldCancelAdsForDualWield");
            inspecting = Method(controller, "get_IsInspectingWeapon");
            wantsAim = Method(controller, "IsWeaponAimRequested");
            harmony.Patch(Method(controller, "SetLocomotionAnimationState"), postfix: Hook(nameof(LeaveSprint)));
            harmony.Patch(Method(controller, "UpdateFireStancePoseLerps"), prefix: Hook(nameof(Blend)));
            harmony.Patch(Method(typeof(CharacterMainControl), "UpdateAction"), postfix: Hook(nameof(AfterAction)));
        }

        internal static void Reset()
        {
            rolling = aiming = null;
            queuedAim = queuedShot = false;
            dashFrame = aimFrame = -1;
        }

        static void AfterAction(CharacterMainControl __instance, float __0, ref float ___disableTriggerTimer, ref bool ___adsInput)
        {
            var me = __instance;
            if (me != CharacterMainControl.Main) return;
            bool dash = me.Dashing;
            bool continuing = aiming && aimFrame == Time.frameCount - 1 && aiming == me.GetGun();
            if (!dash && dashFrame < 0 && !me.Running && !(continuing && !___adsInput)) return;
            var c = instance();
            if (c == null || !(bool)first.GetValue(c) || (CharacterMainControl)player.GetValue(c) != me)
            {
                Reset();
                return;
            }
            var mouse = UnityEngine.InputSystem.Mouse.current;
            bool modern = (bool)newInput.GetValue(c);
            bool press = modern ? mouse != null && mouse.rightButton.wasPressedThisFrame : Input.GetMouseButtonDown(1);
            if (!dash && dashFrame < 0 && !(me.Running && press) && !continuing) return;
            var gun = me.GetGun();
            if (!gun || !InputManager.InputActived || me.Health.IsDead || (bool)ui.Invoke(c, null)
                || (bool)unavailable.Invoke(c, null) || (bool)inspecting.Invoke(c, null))
            {
                Reset();
                return;
            }

            int frame = Time.frameCount;
            bool click = (bool)toggle.GetValue(c);
            if (continuing && !dash && dashFrame < 0 && !me.Running)
            {
                // 点按模式松开时原版先清一次输入，前置到 LateUpdate 才重新写入。
                // 不让这一帧倒退，也不把第二次点击（取消）当成按住。
                if (click && !me.CurrentAction) ___adsInput = (bool)wantsAim.Invoke(c, null);
                return;
            }
            if (dash)
            {
                // 前置在翻滚的每一格都会清掉切换开镜。只记这次翻滚内的按下沿，连按两次取消。
                if (rolling != gun || dashFrame != frame - 1) Reset();
                rolling = gun;
                dashFrame = frame;
                queuedAim = click && (queuedAim ^ press);
                if (!me.DashCanControl && !(bool)slideFire.GetValue(c) && gun.GunState == ItemAgent_Gun.GunStates.ready)
                    queuedShot |= modern ? mouse != null && mouse.leftButton.wasPressedThisFrame : Input.GetMouseButtonDown(0);
                return;
            }

            bool aim, fire = false;
            if (dashFrame >= 0)
            {
                bool same = rolling == gun && dashFrame == frame - 1;
                bool request = queuedAim;
                fire = queuedShot;
                Reset();
                if (!same || me.CurrentAction || !me.CanUseHand()) return;

                // 不等松开再按。按住模式只认起身这一刻还在不在按，切换模式刚好在这一格点的也算一次。
                blocked.SetValue(c, false);
                if (click)
                {
                    latched.SetValue(c, request ^ press);
                    processed.SetValue(c, frame);
                }
                aim = (bool)wantsAim.Invoke(c, null);
                // 原版 Dash 给的是从起步算起的 0.6 秒禁火，翻滚本身只有 0.5 秒。
                // 只收掉此次翻滚剩下的尾巴。开启滑铲开火时由前置自己处理，不补第二枪。
                // 动作计时已经加过本帧，禁火计时还没减，先把两只表对齐。
                if (me.DashCanControl || (bool)slideFire.GetValue(c)) fire = false;
                else if (___disableTriggerTimer > 0 && ___disableTriggerTimer + me.dashAction.ActionTimer - __0 <= 0.601f)
                    ___disableTriggerTimer = 0;
            }
            else
            {
                aim = (bool)wantsAim.Invoke(c, null);
            }
            if (aim || fire) me.SetRunInput(false);
            if (aim)
            {
                preferAim.SetValue(c, true);
                // 此时前置仍然是上一帧的奔跑状态，SetAdsInput(true) 会被它改回 false。
                ___adsInput = true;
                if (!gun.IsReloading() && !me.CurrentAction)
                {
                    aiming = gun;
                    aimFrame = frame;
                    fromPosition = (Vector3)position.GetValue(c);
                    fromRotation = (Vector3)rotation.GetValue(c);
                    fromPivot = (Vector3)pivot.GetValue(c);
                }
            }
            if (fire && gun.GunState == ItemAgent_Gun.GunStates.ready && gun.BulletCount > 0)
                me.Trigger(true, true, false); // 只补这一次按下，射速、连发和弹药仍归枪的状态机。
        }

        static void LeaveSprint(ItemAgent_Gun __1, ref bool ___sprintToAdsActive)
        {
            if (aimFrame == Time.frameCount && aiming == __1) ___sprintToAdsActive = false;
        }

        // 前置先摆腰射/开镜基姿，再叠加跑动或滑铲。两层共用原版开镜进度，手和枪直接从上一姿势到镜内。
        static void Blend(ItemAgent_Gun __0, bool __2, ref float ___adsPoseBlend,
            ref float ___adsPositionVisualBlend, ref float ___adsRotationVisualBlend,
            ref Vector3 ___weaponAnimationPosition, ref Vector3 ___weaponAnimationRotation,
            ref Vector3 ___sprintCameraPivotRotation)
        {
            if (!aiming) return;
            if (aiming != __0 || !__2 || __0.IsReloading() || Time.frameCount > aimFrame + 1)
            {
                aiming = null;
                return;
            }
            aimFrame = Time.frameCount;
            float p = Mathf.Clamp01(__0.AdsValue);
            float w = Mathf.SmoothStep(0, 1, p);
            ___adsPoseBlend = p;
            ___adsPositionVisualBlend = ___adsRotationVisualBlend = w;
            ___weaponAnimationPosition = fromPosition * (1 - w);
            ___weaponAnimationRotation = fromRotation * (1 - w);
            ___sprintCameraPivotRotation = fromPivot * (1 - w);
            if (p >= 1) aiming = null;
        }
    }
}
