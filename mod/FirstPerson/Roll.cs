using System;
using System.Reflection;
using Duckov.Options;
using Duckov.Utilities;
using HarmonyLib;
using UnityEngine;

namespace FirstPerson
{
    /// <summary>
    /// 第一人称空格翻滚（CA_Dash）的镜头、手枪/长枪收枪回弹动作，以及与原版 / BetterGunplay 的规则兼容。
    /// 排在 Hands(20000) 之后、Push(29000) 和 View(30000) 之前：
    /// - 不改 CA_Dash 的时长、速度、距离、无敌与体力消耗。
    /// - 镜头位移前做 SphereCast 防贴墙/下坡穿模。
    /// - 拦截 FirstPersonCamera 的 DualWieldSlideReloadContinuity.Begin（非双持时返回 false），
    ///   让翻滚开始时按原版正常取消换弹，使「不装 BetterGunplay 翻滚打断换弹」与「装 BetterGunplay 翻滚暂停、落地自动续换」两条规则都准确生效。
    /// </summary>
    [DefaultExecutionOrder(28000)]
    internal class Roll : MonoBehaviour
    {
        internal Type Controller;
        internal Func<object> Me;
        internal Func<bool> First;
        internal Hands Hands;

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const float ReboundSeconds = 0.16f;
        const float ChainBlendSeconds = 0.07f;
        const string HarmonyId = "FirstPerson.RollReloadRule";

        static readonly FieldInfo DashDirField = typeof(CA_Dash).GetField("dashDirection", Any);

        bool sickMode;
        bool wasDashing;
        float rollRight, rollFwd;
        float reboundAge = 99f;
        RollCurve.Pose lastPose, blendFrom;
        float chainBlend = 1f;

        static Harmony harmony;
        static bool reloadPatchInstalled;
        static Roll activeRoll;
        static PropertyInfo dualWieldActiveProp;

        void OnEnable()
        {
            activeRoll = this;
            RefreshSickMode("DisableCameraOffset");
            OptionsManager.OnOptionsChanged += RefreshSickMode;
            TryInstallReloadRulePatch();
        }

        void OnDisable()
        {
            OptionsManager.OnOptionsChanged -= RefreshSickMode;
            if (activeRoll == this) activeRoll = null;
            UninstallReloadRulePatch();
            if (Hands != null) Hands.RollKick = Matrix4x4.identity;
            wasDashing = false;
            reboundAge = 99f;
            lastPose = default;
        }

        void TryInstallReloadRulePatch()
        {
            if (reloadPatchInstalled || Controller == null) return;
            var contType = Controller.Assembly.GetType("FirstPersonCamera.DualWieldSlideReloadContinuity");
            var begin = contType?.GetMethod("Begin", Any);
            if (begin == null) return;
            dualWieldActiveProp = Controller.GetProperty("IsDualWieldRuntimeActive", Any);
            try
            {
                harmony ??= new Harmony(HarmonyId);
                harmony.Patch(begin, prefix: new HarmonyMethod(typeof(Roll), nameof(BeginReloadContinuityPrefix)));
                reloadPatchInstalled = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[FirstPerson] 翻滚换弹规则补丁安装失败：" + e.Message);
            }
        }

        static void UninstallReloadRulePatch()
        {
            if (!reloadPatchInstalled) return;
            try { harmony?.UnpatchAll(HarmonyId); } catch { }
            reloadPatchInstalled = false;
        }

        /// <summary>
        /// 阻止前置模组在普通单枪翻滚时偷偷吞掉 gun.CancleReload()：
        /// - 不装 BetterGunplay：翻滚照原版打断换弹；
        /// - 装了 BetterGunplay：翻滚按它期望正常打断，落地后由它自动接续换弹。
        /// </summary>
        static bool BeginReloadContinuityPrefix(CharacterMainControl __0, ref bool __result)
        {
            var r = activeRoll;
            // 前置在 Dash 的前缀调用 Begin，此时 Dashing 尚未置位。
            if (r == null || r.First == null || !r.First() || __0 == null ||
                __0 != CharacterMainControl.Main || !__0.IsMainCharacter) return true;
            try
            {
                var me = r.Me?.Invoke();
                if (me == null || dualWieldActiveProp == null || (bool)dualWieldActiveProp.GetValue(me))
                    return true; // 真双持仍放行前置的独立换弹逻辑
            }
            catch { return true; }
            __result = false;
            return false;
        }

        void RefreshSickMode(string key)
        {
            if (key != "DisableCameraOffset") return;
            try { sickMode = DisableCameraOffset.disableCameraOffset || OptionsManager.Load("DisableCameraOffset", 1) == 0; }
            catch { sickMode = DisableCameraOffset.disableCameraOffset; }
        }

        bool IsSickMode() => DisableCameraOffset.disableCameraOffset || sickMode;

        void LateUpdate()
        {
            if (!reloadPatchInstalled && Controller != null) TryInstallReloadRulePatch();

            var main = CharacterMainControl.Main;
            var cam = Camera.main;
            bool first = First != null && First();
            if (main == null || cam == null || !first)
            {
                wasDashing = false;
                reboundAge = 99f;
                lastPose = default;
                if (Hands != null) Hands.RollKick = Matrix4x4.identity;
                return;
            }

            var dash = main.dashAction;
            bool dashing = dash != null && dash.Running;

            if (dashing && !wasDashing)
            {
                CaptureDirection(main, dash, cam.transform);
                if (reboundAge < ReboundSeconds)
                {
                    blendFrom = lastPose;
                    chainBlend = 0f;
                }
                else
                {
                    blendFrom = default;
                    chainBlend = 1f;
                }
                reboundAge = 99f;
            }
            else if (!dashing && wasDashing)
            {
                reboundAge = 0f;
            }
            wasDashing = dashing;

            bool sick = IsSickMode();
            RollCurve.Pose pose;
            if (dashing)
            {
                var prog = dash.GetProgress();
                float u = prog.total > 1e-4f ? Mathf.Clamp01(prog.current / prog.total) : 0f;
                pose = RollCurve.Sample(u, rollRight, rollFwd, sick);
                if (chainBlend < 1f)
                {
                    chainBlend = Mathf.MoveTowards(chainBlend, 1f, Time.deltaTime / ChainBlendSeconds);
                    float w = chainBlend * chainBlend * (3f - 2f * chainBlend);
                    pose = RollCurve.Pose.Lerp(blendFrom, pose, w);
                }
            }
            else if (reboundAge < ReboundSeconds)
            {
                reboundAge += Time.deltaTime;
                pose = RollCurve.Rebound(reboundAge / ReboundSeconds, sick);
            }
            else
            {
                lastPose = default;
                if (Hands != null) Hands.RollKick = Matrix4x4.identity;
                return;
            }

            lastPose = pose;
            Apply(main, cam, pose, dashing);
        }

        void CaptureDirection(CharacterMainControl main, CA_Dash dash, Transform eye)
        {
            Vector3 dir = Vector3.zero;
            if (DashDirField != null)
            {
                try { dir = (Vector3)DashDirField.GetValue(dash); } catch { }
            }
            if (dir.sqrMagnitude < 1e-4f) dir = main.MoveInput;
            if (dir.sqrMagnitude < 1e-4f) dir = eye.forward;

            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            Vector3 flatFwd = new Vector3(eye.forward.x, 0f, eye.forward.z);
            Vector3 flatRight = new Vector3(eye.right.x, 0f, eye.right.z);
            if (flatDir.sqrMagnitude < 1e-4f || flatFwd.sqrMagnitude < 1e-4f)
            {
                rollRight = 0f; rollFwd = 1f; return;
            }
            flatDir.Normalize(); flatFwd.Normalize(); flatRight.Normalize();
            rollFwd = Vector3.Dot(flatDir, flatFwd);
            rollRight = Vector3.Dot(flatDir, flatRight);
            float m = Mathf.Sqrt(rollRight * rollRight + rollFwd * rollFwd);
            if (m > 1e-4f) { rollRight /= m; rollFwd /= m; } else { rollRight = 0f; rollFwd = 1f; }
        }

        void Apply(CharacterMainControl main, Camera cam, RollCurve.Pose pose, bool dashing)
        {
            var t = cam.transform;
            Vector3 pos0 = t.position;
            Quaternion rot0 = t.rotation;

            Vector3 camLocal = new Vector3(pose.CamX, pose.CamY, pose.CamZ);
            Vector3 worldDelta = rot0 * camLocal;
            worldDelta = ClampCameraOffset(main, pos0, worldDelta);

            Vector3 pos1 = pos0 + worldDelta;
            Quaternion rot1 = rot0 * Quaternion.Euler(pose.CamPitch, pose.CamYaw, pose.CamRoll);
            t.SetPositionAndRotation(pos1, rot1);

            if (Hands == null) return;

            // 落地回弹期间玩家若已开镜，立刻把枪械余韵淡出，保证瞄具第一时间居中对正
            float gunScale = dashing ? 1f : (1f - Mathf.SmoothStep(0f, 1f, View.Aim));
            Vector3 gunPos = new Vector3(pose.GunX, pose.GunY, pose.GunZ) * gunScale;
            Vector3 gunEuler = new Vector3(pose.GunPitch, pose.GunYaw, pose.GunRoll) * gunScale;

            // C0^-1 * C1 抵消镜头移动带来的视角漂移，再叠上收枪/抬枪动作 DeltaGun
            Matrix4x4 c0 = Matrix4x4.TRS(pos0, rot0, Vector3.one);
            Matrix4x4 c1 = Matrix4x4.TRS(pos1, rot1, Vector3.one);
            Matrix4x4 deltaCam = c0.inverse * c1;
            Vector3 pivot = new Vector3(0.04f, -0.18f, 0.24f);
            Matrix4x4 deltaGun = Matrix4x4.TRS(pivot + gunPos, Quaternion.Euler(gunEuler), Vector3.one) * Matrix4x4.Translate(-pivot);
            Hands.RollKick = deltaGun * deltaCam;
        }

        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>贴墙或陡下坡时，用球形扫掠截断镜头偏移，防止镜头穿进墙里或地里。</summary>
        static Vector3 ClampCameraOffset(CharacterMainControl main, Vector3 origin, Vector3 delta)
        {
            float dist = delta.magnitude;
            if (dist < 0.002f) return delta;
            int mask;
            try
            {
                var l = GameplayDataSettings.Layers;
                mask = l.wallLayerMask | l.groundLayerMask;
            }
            catch
            {
                return delta;
            }
            Vector3 dir = delta / dist;
            const float radius = 0.14f;
            const float margin = 0.04f;
            int n = Physics.SphereCastNonAlloc(origin, radius, dir, hits, dist + margin, mask, QueryTriggerInteraction.Ignore);
            float nearest = dist + margin;
            for (int i = 0; i < n; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(main.transform)) continue;
                var dr = col.GetComponent<DamageReceiver>();
                if (dr != null && dr.health != null && dr.health == main.Health) continue;
                if (hits[i].distance < nearest) nearest = hits[i].distance;
            }
            float allowed = Mathf.Max(0f, nearest - margin);
            return allowed < dist ? dir * allowed : delta;
        }
    }
}
