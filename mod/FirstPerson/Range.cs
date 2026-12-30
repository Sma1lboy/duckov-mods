using System;
using System.Linq;
using System.Reflection;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using ItemStatsSystem.Items;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FirstPerson
{
    /// <summary>
    /// 第一人称射程加远：在 ItemAgent_Gun.BulletDistance 的取值处做 Harmony 后置加倍率，
    /// 让子弹飞距、半程衰减距离、准星距离色、瞄头判定与 Recoil.Meet 同步生效。
    /// - 仅对玩家自己手里当前拿着的枪且正在第一人称时生效，切回俯视立即恢复；敌人、队友、佣兵与未手持枪不变。
    /// - 不改物品属性，不写存档；改枪台/靶场显示（Gunsmith.Field.Label 与 Rack.Ten1）保持枪本身射程。
    /// - 取值热路径零反射、零堆分配；FirstPersonCamera 没装或版本变了时安静不生效，停用模组完整撤掉补丁。
    /// </summary>
    internal sealed class Range : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const string HarmonyId = "FirstPerson.Range";
        const string ShotgunTag = "GunType_SHT";

        static Harmony harmony;
        static bool patched;
        static bool failed;
        static bool gunsmithPatched;
        static bool localCoopBound;
        static int suppress;

        // FirstPersonCamera 绑定（仅在安装与切枪/换镜时访问控制器，热路径只调缓存委托）
        static Func<bool> isFirst;
        static Func<object> getController;
        static PropertyInfo pInstance;
        static FieldInfo fInstance;
        static MethodInfo mScopeMag;
        static MethodInfo mIntegratedMag;
        static MethodInfo mCurrentMag;
        static FieldInfo fCurrentScopeId;

        static object boundController;
        static Func<int, float> getScopeMag;
        static Func<int, float> getIntegratedMag;
        static Func<float> getCurrentMag;
        static Func<bool> overrideRequested, enemyRangeActive;
        static MethodInfo activeGetter;
        static AccessTools.FieldRef<float> requestedDistance;

        // 读取本地玩家（装了 LocalCoop 时取 Scope.RealMain，避免分屏副玩家借用第一人称射程）
        static Func<CharacterMainControl> getRealMain = DefaultMain;

        // 热路径缓存（按手持物品与瞄具引用比较，零分配）
        static Item cachedItem;
        static bool cachedIsShotgun;
        static Slot cachedScopeSlot;
        static Item cachedScopeItem;
        static float cachedAdsMult = RangeRule.HipMultiplier;
        static bool cachedScopeUnknown;
        static float nextUnknownRetry;
        static int cachedCapFrame = -1;
        static float cachedActiveDist = RangeRule.DefaultMapActiveDistance;

        float nextTry;

        internal static void Attach(GameObject host)
        {
            if (host != null && host.GetComponent<Range>() == null)
                host.AddComponent<Range>();
        }

        internal static void Detach(GameObject host)
        {
            if (host != null)
            {
                var r = host.GetComponent<Range>();
                if (r != null) Destroy(r);
            }
            Uninstall();
        }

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
            if (patched || failed) return;
            if (Time.unscaledTime < nextTry) return;
            nextTry = Time.unscaledTime + 1f;
            TryInstall();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ClearCache();
            if (patched) TryBindOptional();
        }

        static CharacterMainControl DefaultMain() => CharacterMainControl.Main;

        static void TryInstall()
        {
            if (patched || failed) return;
            var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "FirstPersonCamera");
            if (asm == null) return;

            try
            {
                var api = asm.GetType("FirstPersonCamera.FirstPersonCameraAPI");
                var mIsFirst = api?.GetMethod("IsFirstPersonMode", Any, null, Type.EmptyTypes, null);
                if (mIsFirst == null || !mIsFirst.IsStatic || mIsFirst.ReturnType != typeof(bool))
                {
                    failed = true;
                    return;
                }
                var firstDel = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), mIsFirst, false);
                if (firstDel == null)
                {
                    failed = true;
                    return;
                }

                var getter = AccessTools.PropertyGetter(typeof(ItemAgent_Gun), nameof(ItemAgent_Gun.BulletDistance));
                if (getter == null || getter.ReturnType != typeof(float))
                {
                    failed = true;
                    return;
                }

                var ctl = asm.GetType("FirstPersonCamera.FirstPersonCameraController");
                pInstance = ctl?.GetProperty("Instance", Any);
                fInstance = pInstance == null ? ctl?.GetField("Instance", Any) : null;
                getController = null;
                if (pInstance?.GetGetMethod(true) is MethodInfo mInst && mInst.IsStatic && !mInst.ReturnType.IsValueType)
                    getController = Delegate.CreateDelegate(typeof(Func<object>), mInst, false) as Func<object>;

                mScopeMag = FindMethod(ctl, "GetScopeMagnification", typeof(float), typeof(int));
                mIntegratedMag = FindMethod(ctl, "GetGunIntegratedMagnification", typeof(float), typeof(int));
                mCurrentMag = FindMethod(ctl, "GetCurrentMagnification", typeof(float));
                fCurrentScopeId = ctl?.GetField("currentScopeTypeID", Any);

                BindEnemyDistance(asm, ctl);
                isFirst = firstDel;
                harmony = new Harmony(HarmonyId);
                harmony.Patch(getter, postfix: new HarmonyMethod(typeof(Range).GetMethod(nameof(AfterBulletDistance), Any)));
                patched = true;
                ClearCache();
                TryBindOptional();
            }
            catch
            {
                // FirstPersonCamera 版本不兼容时安静不生效，不刷报错
                Uninstall();
                failed = true;
            }
        }

        // 与前置 ResolveActiveDistance 的启用条件保持一致。只读已生效的运行时选项，
        // 不主动唤醒 NPC，不写地图管理器，也不在属性读取时查设置文件。
        static void BindEnemyDistance(Assembly asm, Type ctl)
        {
            try
            {
                var native = asm.GetType("FirstPersonCamera.EnemySpawnDistanceNative");
                var enabled = native?.GetProperty("IsOverrideRequested", Any)?.GetGetMethod(true);
                var distance = native?.GetField("requestedDistance", Any);
                var active = ctl?.GetProperty("IsFirstPersonEnemyRangeActive", Any)?.GetGetMethod(true);
                if (enabled == null || !enabled.IsStatic || enabled.ReturnType != typeof(bool) ||
                    distance == null || !distance.IsStatic || distance.FieldType != typeof(float) ||
                    active == null || active.IsStatic || active.ReturnType != typeof(bool)) return;
                requestedDistance = AccessTools.StaticFieldRefAccess<float>(distance);
                overrideRequested = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), enabled);
                activeGetter = active;
            }
            catch { ClearEnemyDistance(); } // 前置不提供此接口时用地图原值。
        }

        static void ClearEnemyDistance()
        {
            overrideRequested = enemyRangeActive = null;
            activeGetter = null;
            requestedDistance = null;
        }

        static float EffectiveDistance()
        {
            var sap = SetActiveByPlayerDistance.Instance;
            if (sap == null || sap.Distance <= 0f) return RangeRule.DefaultMapActiveDistance;
            if (enemyRangeActive != null && overrideRequested != null && overrideRequested() && enemyRangeActive())
            {
                float distance = requestedDistance();
                if (distance > 0.001f && distance <= 200f) return distance;
            }
            return sap.Distance;
        }

        static MethodInfo FindMethod(Type t, string name, Type ret, params Type[] args)
        {
            if (t == null) return null;
            var m = t.GetMethod(name, Any, null, args, null);
            return m != null && !m.IsStatic && m.ReturnType == ret ? m : null;
        }

        /// <summary>可选联动：LocalCoop 分屏主角识别、Gunsmith 靶场面板射程原样显示。</summary>
        static void TryBindOptional()
        {
            if (!localCoopBound)
            {
                var coopAsm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a =>
                {
                    var n = a.GetName().Name;
                    return n == "Coop" || n == "LocalCoop";
                });
                if (coopAsm != null)
                {
                    var scope = coopAsm.GetType("LocalCoop.Scope");
                    var prop = scope?.GetProperty("RealMain", Any);
                    if (prop?.GetGetMethod(true) is MethodInfo m && m.IsStatic && m.ReturnType == typeof(CharacterMainControl))
                    {
                        var del = Delegate.CreateDelegate(typeof(Func<CharacterMainControl>), m, false) as Func<CharacterMainControl>;
                        if (del != null) getRealMain = del;
                    }
                    localCoopBound = true;
                }
            }

            if (!gunsmithPatched && harmony != null)
            {
                var gsAsm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Gunsmith");
                if (gsAsm != null)
                {
                    try
                    {
                        var fieldType = gsAsm.GetType("Gunsmith.Field");
                        var pre = new HarmonyMethod(typeof(Range).GetMethod(nameof(EnterSuppress), Any));
                        var fin = new HarmonyMethod(typeof(Range).GetMethod(nameof(ExitSuppress), Any));
                        PatchSuppress(fieldType, "Label", pre, fin);
                        PatchSuppress(fieldType, "Ten1", pre, fin);
                    }
                    catch
                    {
                        // Gunsmith 内部方法变动时安静跳过
                    }
                    gunsmithPatched = true;
                }
            }
        }

        static void PatchSuppress(Type t, string name, HarmonyMethod pre, HarmonyMethod fin)
        {
            if (t == null) return;
            var m = t.GetMethod(name, Any, null, Type.EmptyTypes, null);
            if (m != null) harmony.Patch(m, prefix: pre, finalizer: fin);
        }

        static void EnterSuppress() => suppress++;
        static void ExitSuppress() { if (suppress > 0) suppress--; }

        static void Uninstall()
        {
            if (harmony != null)
            {
                try { harmony.UnpatchAll(HarmonyId); } catch { }
                harmony = null;
            }
            patched = false;
            failed = false;
            gunsmithPatched = false;
            localCoopBound = false;
            suppress = 0;
            ClearEnemyDistance();
            isFirst = null;
            getController = null;
            pInstance = null;
            fInstance = null;
            mScopeMag = null;
            mIntegratedMag = null;
            mCurrentMag = null;
            fCurrentScopeId = null;
            boundController = null;
            getScopeMag = null;
            getIntegratedMag = null;
            getCurrentMag = null;
            getRealMain = DefaultMain;
            ClearCache();
        }

        static void ClearCache()
        {
            enemyRangeActive = null;
            boundController = null;
            cachedItem = null;
            cachedIsShotgun = false;
            cachedScopeSlot = null;
            cachedScopeItem = null;
            cachedAdsMult = RangeRule.HipMultiplier;
            cachedScopeUnknown = false;
            nextUnknownRetry = 0f;
            cachedCapFrame = -1;
            cachedActiveDist = RangeRule.DefaultMapActiveDistance;
        }

        static void AfterBulletDistance(ItemAgent_Gun __instance, ref float __result)
        {
            if (suppress > 0 || !patched || __instance == null || __result <= 0f) return;
            var main = getRealMain();
            if (main == null || !ReferenceEquals(__instance.Holder, main) || !ReferenceEquals(main.GetGun(), __instance)) return;
            if (!isFirst()) return;

            var item = __instance.Item;
            if (item == null) return;

            if (!ReferenceEquals(item, cachedItem))
                RefreshGun(__instance, item);
            if (cachedIsShotgun) return;

            var scope = cachedScopeSlot != null ? cachedScopeSlot.Content : null;
            if (!ReferenceEquals(scope, cachedScopeItem) || (cachedScopeUnknown && Time.unscaledTime >= nextUnknownRetry))
                RefreshScope(item, scope);

            int frame = Time.frameCount;
            if (frame != cachedCapFrame)
            {
                cachedCapFrame = frame;
                cachedActiveDist = EffectiveDistance();
            }

            __result = RangeRule.Apply(__result, __instance.AdsValue, cachedAdsMult, cachedActiveDist);
        }

        static void RefreshGun(ItemAgent_Gun gun, Item item)
        {
            cachedItem = item;
            cachedIsShotgun = IsShotgun(gun, item);
            cachedScopeSlot = item.Slots != null ? item.Slots.GetSlot("Scope") : null;
            cachedScopeItem = null;
            cachedScopeUnknown = false;
            cachedAdsMult = RangeRule.HipMultiplier;
            if (!cachedIsShotgun)
                RefreshScope(item, cachedScopeSlot != null ? cachedScopeSlot.Content : null);
        }

        static bool IsShotgun(ItemAgent_Gun gun, Item item)
        {
            var tags = item.Tags;
            if (tags != null)
            {
                foreach (var t in tags)
                    if (t != null && t.name == ShotgunTag) return true;
            }
            return gun.ShotCount > 1;
        }

        static void RefreshScope(Item gunItem, Item scopeItem)
        {
            cachedScopeItem = scopeItem;
            cachedScopeUnknown = false;
            EnsureControllerDelegates();

            float mag = ResolveMagnification(gunItem, scopeItem, out bool unknown);
            cachedAdsMult = RangeRule.AdsMultiplier(mag);
            cachedScopeUnknown = unknown;
            if (unknown) nextUnknownRetry = Time.unscaledTime + 0.5f;
        }

        static void EnsureControllerDelegates()
        {
            object ctl = null;
            if (getController != null) ctl = getController();
            else if (pInstance != null) ctl = pInstance.GetValue(null);
            else if (fInstance != null) ctl = fInstance.GetValue(null);

            if (ctl == null)
            {
                boundController = null;
                enemyRangeActive = null;
                getScopeMag = null;
                getIntegratedMag = null;
                getCurrentMag = null;
                return;
            }
            if (ReferenceEquals(ctl, boundController)) return;

            boundController = ctl;
            enemyRangeActive = activeGetter != null
                ? Delegate.CreateDelegate(typeof(Func<bool>), ctl, activeGetter, false) as Func<bool> : null;
            getScopeMag = mScopeMag != null ? Delegate.CreateDelegate(typeof(Func<int, float>), ctl, mScopeMag, false) as Func<int, float> : null;
            getIntegratedMag = mIntegratedMag != null ? Delegate.CreateDelegate(typeof(Func<int, float>), ctl, mIntegratedMag, false) as Func<int, float> : null;
            getCurrentMag = mCurrentMag != null ? Delegate.CreateDelegate(typeof(Func<float>), ctl, mCurrentMag, false) as Func<float> : null;
        }

        static float ResolveMagnification(Item gunItem, Item scopeItem, out bool unknown)
        {
            unknown = false;
            if (scopeItem != null)
            {
                int scopeId = scopeItem.TypeID;
                if (getScopeMag != null)
                {
                    float m = getScopeMag(scopeId);
                    if (m > 0f) return m;
                }
                if (getCurrentMag != null && boundController != null && fCurrentScopeId != null)
                {
                    if ((int)fCurrentScopeId.GetValue(boundController) == scopeId)
                    {
                        float cur = getCurrentMag();
                        if (cur > 1.01f) return cur;
                    }
                }
                unknown = true;
                return RangeRule.FallbackScopeMagnification(ReadScopeAimDistanceGain(scopeItem));
            }

            if (getIntegratedMag != null)
            {
                float integrated = getIntegratedMag(gunItem.TypeID);
                if (integrated > 1f) return integrated;
            }
            return 1f;
        }

        static float ReadScopeAimDistanceGain(Item scopeItem)
        {
            var mods = scopeItem.Modifiers;
            if (mods == null) return 0f;
            float sum = 0f;
            foreach (var m in mods)
            {
                if (m != null && m.Key == "ADSAimDistanceFactor" && m.Value > 0f)
                    sum += m.Value;
            }
            return sum;
        }
    }
}
