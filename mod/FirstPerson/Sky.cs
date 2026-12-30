using System;
using System.Collections.Generic;
using System.Reflection;
using Duckov.Options;
using Duckov.Options.UI;
using Duckov.Scenes;
using Duckov.Weathers;
using SodaCraft.Localizations;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace FirstPerson
{
    /// <summary>
    /// 第一人称程序化卡通低多边形天空：
    /// 挂接 URP ScriptableRenderPass（事件 250，紧跟前置模组的 SphericalSkyCaptureRenderPass 249 之后），
    /// 把纯代码生成的天空穹顶、炽白太阳/弯月、夜空闪烁星星与三层 3D 雕塑感低多边形云朵，直接按相机真实视野与分辨率
    /// 画进前置模组自带的 HDR+24位深度天空目标（主镜头 sphericalSkyTexture、倍镜 sphericalScopeSkyTexture），
    /// 同时把 RenderSettings.skybox 同步为匹配配色的 Skybox/Procedural 兜底。
    /// 零额外 RenderTexture 显存、零立方体贴图缝隙、倍镜放大依然锐利；切回俯视、进室内/地下/基地、关开关或停用时完整还原。
    /// </summary>
    [DefaultExecutionOrder(32000)]
    internal class Sky : MonoBehaviour
    {
        internal const string OptionKey = "FirstPerson_Sky";

        internal static float CloudColorInterval = 0.06f;
        internal static bool ForceHideInBase = true;

        internal Type Controller;
        internal Func<object> Me;
        internal Func<bool> First;

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        FieldInfo scopeCamField;
        FieldInfo mainSkyTexField;
        FieldInfo scopeSkyTexField;
        MethodInfo tryGetSkyTargetMethod;
        MethodInfo noteSkyRenderedMethod;
        PropertyInfo sphReadyProp;

        bool applied;
        Camera savedCam;
        CameraClearFlags origClearFlags;
        Color origBgColor;
        Material origSkybox;
        Camera savedScope;
        CameraClearFlags scopeClear;
        Color scopeBg;
        Vector3 savedAimPos, savedCharPos;
        readonly int[] fades = { PropViewRange, PropViewFadeRange, PropStartFadeHeight, PropHeightFadeRange };
        readonly int[] vectors = { PropOcAimPos, PropOcAimDir, PropOcCharPos, PropOcCharDir };
        readonly float[] oldFades = new float[4];
        readonly Vector4[] oldVectors = new Vector4[4];
        int lastSceneHandle = -1;
        string lastSubSceneId;

        Material skyboxMat;
        Material domeMat, cloudMat, glowMat, discMat;
        SkyRenderPass skyPass;
        SkyFallbackPass fallbackPass;
        bool gpuReady, gpuFailed;

        Mesh domeMesh;
        Vector3[] domeDirs;
        Color[] domeColors;

        Mesh starMesh;
        Color[] starColors;
        Vector3[] starDirs;
        Color[] starBaseColors;
        float[] starPhases;
        float[] starSpeeds;
        int starCount;

        Mesh sunDiscMesh, moonOccMesh;
        Color[] sunDiscColors, moonOccColors;
        Mesh sunGlowMesh, moonGlowMesh;
        Color[] sunGlowColors, moonGlowColors;
        Mesh crescentMesh;
        Color[] crescentColors;

        // 三层 3D 低多边形云：远景雾化地平云带 + 中景多峰雕塑积云 + 阴雨/风暴专用厚重云幕
        CloudLayer horizonClouds;
        CloudLayer heroClouds;
        CloudLayer overcastCanopy;

        readonly SkyModel.Smoother smoother = new SkyModel.Smoother();
        SkyModel.State currentState;
        float cloudDriftDeg;
        const float DomeColorInterval = 0.05f;
        const float StarColorInterval = 0.033f;
        float nextDomeColorAt;
        float nextStarColorAt;
        SkyModel.State lastDomeState;
        bool hasDomeState;
        float lastHour = -1f;
        bool forceSnap = true;
        bool linearSpace;
        bool drawSunNow, drawMoonNow, drawCanopyNow;
        Matrix4x4 sunGlowM, sunDiscM, moonGlowM, moonOccM, moonBodyM, heroM, horM, canopyM;

        internal static bool IsActiveNow;
        internal static string LastReason = "init";
        internal static int RenderedFrames;
        internal static int ScopeRenderedFrames;

        static readonly int PropSrcBlend = Shader.PropertyToID("_SrcBlend");
        static readonly int PropDstBlend = Shader.PropertyToID("_DstBlend");
        static readonly int PropCull = Shader.PropertyToID("_Cull");
        static readonly int PropZWrite = Shader.PropertyToID("_ZWrite");
        static readonly int PropZTest = Shader.PropertyToID("_ZTest");
        static readonly int PropSunFogColor = Shader.PropertyToID("SunFogColor");
        static readonly int PropSkyTint = Shader.PropertyToID("_SkyTint");
        static readonly int PropGroundColor = Shader.PropertyToID("_GroundColor");
        static readonly int PropExposure = Shader.PropertyToID("_Exposure");
        static readonly int PropAtmosphereThickness = Shader.PropertyToID("_AtmosphereThickness");
        static readonly int PropSunSize = Shader.PropertyToID("_SunSize");
        static readonly int PropViewRange = Shader.PropertyToID("ViewRange");
        static readonly int PropViewFadeRange = Shader.PropertyToID("ViewFadeRange");
        static readonly int PropStartFadeHeight = Shader.PropertyToID("StartFadeHeight");
        static readonly int PropHeightFadeRange = Shader.PropertyToID("HeightFadeRange");
        static readonly int PropOcAimPos = Shader.PropertyToID("OC_AimPos");
        static readonly int PropOcAimDir = Shader.PropertyToID("OC_AimViewDir");
        static readonly int PropOcCharPos = Shader.PropertyToID("OC_CharacterPos");
        static readonly int PropOcCharDir = Shader.PropertyToID("OC_CharacterViewDir");

        bool occApplied;
        bool occSavedFadeEnabled = true;
        bool occSavedAimActive = true;
        bool occSavedCharActive = true;
        int occDeactivateAtFrame;
        OcclusionFadeManager occMgr;
        internal static bool OcclusionSuppressed;

        void OnEnable()
        {
            linearSpace = QualitySettings.activeColorSpace == ColorSpace.Linear;
            SceneManager.activeSceneChanged += OnSceneChanged;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            forceSnap = true; hasDomeState = false;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            Restore();
            RestoreOcclusionFade();
            IsActiveNow = false;
            LastReason = "disabled";
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            Restore();
            RestoreOcclusionFade();
            DisposeGpu();
            IsActiveNow = false;
        }

        void OnSceneChanged(Scene _, Scene __)
        {
            Restore();
            RestoreOcclusionFade();
            smoother.Reset();
            forceSnap = true;
            lastSceneHandle = -1;
            lastSubSceneId = null;
        }

        void LateUpdate()
        {
            bool inFirst = First != null && First() && LevelManager.Instance != null && LevelManager.LevelInited;
            UpdateOcclusionFade(inFirst && SkyOption.Enabled);
            var cam = Camera.main;
            if (!ShouldShow(cam, out string reason))
            {
                LastReason = reason;
                if (applied) Restore();
                IsActiveNow = false;
                return;
            }

            if (gpuFailed) { LastReason = "gpu_failed"; return; }
            if (!gpuReady && !InitGpu())
            {
                gpuFailed = true;
                LastReason = "gpu_init_failed";
                return;
            }

            int scHandle = SceneManager.GetActiveScene().handle;
            string subId = MultiSceneCore.Instance != null ? MultiSceneCore.ActiveSubSceneID : null;
            if (applied && (savedCam != cam || scHandle != lastSceneHandle || subId != lastSubSceneId))
            {
                Restore();
                smoother.Reset();
                forceSnap = true;
            }

            lastSceneHandle = scHandle;
            lastSubSceneId = subId;

            var input = SampleGameInput(cam);
            float hourJump = lastHour >= 0f ? Mathf.Abs(Mathf.DeltaAngle(lastHour * 15f, input.Hour * 15f)) / 15f : 0f;
            lastHour = input.Hour;
            bool fastChange = forceSnap || hourJump > 0.04f;

            float dt = Time.deltaTime;
            currentState = smoother.Step(input, dt, forceSnap);
            cloudDriftDeg = (cloudDriftDeg + currentState.WindSpeed * (fastChange && !forceSnap ? Mathf.Max(dt, hourJump * 0.55f) : dt)) % 360f;

            UpdateProceduralGeometry(currentState, fastChange);
            ApplyToCameras(cam, currentState);

            IsActiveNow = true;
            LastReason = "active";
            forceSnap = false;
        }

        void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (!IsActiveNow || !gpuReady || camera == null) return;
            var mainCam = Camera.main;
            var scopeCam = GetScopeCamera();
            bool isMain = camera == mainCam;
            bool isScope = scopeCam != null && camera == scopeCam;
            if (!isMain && !isScope) return;

            var urpData = camera.GetUniversalAdditionalCameraData();
            if (urpData == null || urpData.scriptableRenderer == null) return;

            if (TryGetSphericalSkyTarget(camera, out var skyRT) && skyRT != null)
            {
                skyPass.Target = skyRT;
                skyPass.Camera = camera;
                skyPass.IsScope = isScope;
                urpData.scriptableRenderer.EnqueuePass(skyPass);
            }
            else if (!IsSphericalReady())
            {
                fallbackPass.Camera = camera;
                fallbackPass.IsScope = isScope;
                urpData.scriptableRenderer.EnqueuePass(fallbackPass);
            }
        }

        bool ShouldShow(Camera cam, out string reason)
        {
            if (!SkyOption.Enabled) { reason = "option_off"; return false; }
            if (Push.Busy) { reason = "push_busy"; return false; }
            if (cam == null || First == null || !First()) { reason = "not_first_person"; return false; }
            if (LevelManager.Instance == null || !LevelManager.LevelInited) { reason = "level_not_ready"; return false; }

            if (CharacterMainControl.Main == null || CharacterMainControl.Main.Health == null || CharacterMainControl.Main.Health.IsDead) { reason = "no_player"; return false; }
            if (ForceHideInBase && LevelManager.Instance.IsBaseLevel) { reason = "base"; return false; }

            if (MultiSceneCore.Instance != null)
            {
                var sub = MultiSceneCore.Instance.GetSubSceneInfo();
                if (sub != null && sub.IsInDoor) { reason = "subscene_indoor"; return false; }
                if (SkyModel.IsIndoorSceneName(MultiSceneCore.ActiveSubSceneID)) { reason = "subscene_name_indoor"; return false; }
            }

            if (SkyModel.IsIndoorSceneName(SceneManager.GetActiveScene().name)) { reason = "scene_name_indoor"; return false; }

            reason = "ok";
            return true;
        }

        void ApplyToCameras(Camera cam, SkyModel.State state)
        {
            if (!applied)
            {
                savedCam = cam;
                origClearFlags = cam.clearFlags;
                origBgColor = cam.backgroundColor;
                origSkybox = RenderSettings.skybox;
                applied = true;
            }

            if (skyboxMat != null)
            {
                skyboxMat.SetColor(PropSkyTint, ToUnityColor(SkyModel.RGB.Lerp(state.MidSky, state.Zenith, 0.45f)));
                skyboxMat.SetColor(PropGroundColor, ToUnityColor(state.HorizonMist));
                skyboxMat.SetFloat(PropExposure, Mathf.Lerp(1.1f, 0.45f, state.NightWeight));
                skyboxMat.SetFloat(PropAtmosphereThickness, Mathf.Lerp(0.85f, 1.35f, state.DuskWeight));
                skyboxMat.SetFloat(PropSunSize, state.SunVisibility * 0.045f);
                if (RenderSettings.skybox != skyboxMat)
                    RenderSettings.skybox = skyboxMat;
            }

            if (cam.clearFlags != CameraClearFlags.Skybox)
                cam.clearFlags = CameraClearFlags.Skybox;

            Color bg = ToUnityColor(state.HorizonMist);
            cam.backgroundColor = bg;

            var scopeCam = GetScopeCamera();
            if (savedScope != scopeCam)
            {
                RestoreScope();
                savedScope = scopeCam;
                if (savedScope != null) { scopeClear = scopeCam.clearFlags; scopeBg = scopeCam.backgroundColor; }
            }
            if (scopeCam != null)
            {
                if (scopeCam.clearFlags != CameraClearFlags.Skybox)
                    scopeCam.clearFlags = CameraClearFlags.Skybox;
                scopeCam.backgroundColor = bg;
            }
        }

        void RestoreScope()
        {
            if (savedScope != null)
            {
                savedScope.clearFlags = scopeClear;
                savedScope.backgroundColor = scopeBg;
            }
            savedScope = null;
        }

        void Restore()
        {
            if (!applied) return;
            applied = false;
            try
            {
                if (skyboxMat != null && RenderSettings.skybox == skyboxMat)
                    RenderSettings.skybox = origSkybox;
                if (savedCam != null)
                {
                    savedCam.clearFlags = origClearFlags;
                    savedCam.backgroundColor = origBgColor;
                }
                RestoreScope();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[FirstPerson] 天空还原异常: " + e.Message);
            }
            savedCam = null;
            origSkybox = null;
        }

        void UpdateOcclusionFade(bool inFirst)
        {
            if (!inFirst)
            {
                if (occApplied) RestoreOcclusionFade();
                return;
            }

            var mgr = OcclusionFadeManager.Instance;
            if (occApplied && mgr != occMgr)
                RestoreOcclusionFade();

            if (!occApplied)
            {
                occMgr = mgr;
                occSavedFadeEnabled = OcclusionFadeManager.FadeEnabled;
                occSavedAimActive = mgr != null && mgr.aimOcclusionFadeChecker != null && mgr.aimOcclusionFadeChecker.gameObject.activeSelf;
                occSavedCharActive = mgr != null && mgr.characterOcclusionFadeChecker != null && mgr.characterOcclusionFadeChecker.gameObject.activeSelf;
                for (int i = 0; i < 4; i++)
                {
                    oldFades[i] = Shader.GetGlobalFloat(fades[i]);
                    oldVectors[i] = Shader.GetGlobalVector(vectors[i]);
                }
                if (mgr != null && mgr.aimOcclusionFadeChecker != null) savedAimPos = mgr.aimOcclusionFadeChecker.transform.localPosition;
                if (mgr != null && mgr.characterOcclusionFadeChecker != null) savedCharPos = mgr.characterOcclusionFadeChecker.transform.localPosition;
                occDeactivateAtFrame = Time.frameCount + 2;
                occApplied = true;
            }

            OcclusionFadeManager.FadeEnabled = false;
            var farAway = new Vector3(-99999f, -99999f, -99999f);
            if (occMgr != null)
            {
                if (occMgr.aimOcclusionFadeChecker != null)
                {
                    occMgr.aimOcclusionFadeChecker.transform.position = farAway;
                    if (Time.frameCount >= occDeactivateAtFrame && occMgr.aimOcclusionFadeChecker.gameObject.activeSelf)
                        occMgr.aimOcclusionFadeChecker.gameObject.SetActive(false);
                }
                if (occMgr.characterOcclusionFadeChecker != null)
                {
                    occMgr.characterOcclusionFadeChecker.transform.position = farAway;
                    if (Time.frameCount >= occDeactivateAtFrame && occMgr.characterOcclusionFadeChecker.gameObject.activeSelf)
                        occMgr.characterOcclusionFadeChecker.gameObject.SetActive(false);
                }
            }

            Shader.SetGlobalFloat(PropViewRange, 0f);
            Shader.SetGlobalFloat(PropViewFadeRange, 0f);
            Shader.SetGlobalFloat(PropStartFadeHeight, 99999f);
            Shader.SetGlobalFloat(PropHeightFadeRange, 0f);
            Shader.SetGlobalVector(PropOcAimPos, new Vector4(-99999f, -99999f, -99999f, 1f));
            Shader.SetGlobalVector(PropOcCharPos, new Vector4(-99999f, -99999f, -99999f, 1f));
            Shader.SetGlobalVector(PropOcAimDir, new Vector4(0f, -1f, 0f, 0f));
            Shader.SetGlobalVector(PropOcCharDir, new Vector4(0f, -1f, 0f, 0f));
            OcclusionSuppressed = true;
        }

        void RestoreOcclusionFade()
        {
            if (!occApplied) return;
            occApplied = false;
            OcclusionSuppressed = false;
            try
            {
                OcclusionFadeManager.FadeEnabled = occSavedFadeEnabled;
                for (int i = 0; i < 4; i++)
                {
                    Shader.SetGlobalFloat(fades[i], oldFades[i]);
                    Shader.SetGlobalVector(vectors[i], oldVectors[i]);
                }
                if (occMgr != null)
                {
                    var aim = occMgr.aimOcclusionFadeChecker;
                    if (aim != null) { aim.transform.localPosition = savedAimPos; aim.gameObject.SetActive(occSavedAimActive); }
                    var body = occMgr.characterOcclusionFadeChecker;
                    if (body != null) { body.transform.localPosition = savedCharPos; body.gameObject.SetActive(occSavedCharActive); }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[FirstPerson] 遮挡淡出还原异常: " + e.Message);
            }
            occMgr = null;
        }

        Camera GetScopeCamera()
        {
            if (Controller == null || Me == null) return null;
            scopeCamField ??= Controller.GetField("proceduralScopeCamera", Any);
            var me = Me();
            return me != null && scopeCamField != null ? scopeCamField.GetValue(me) as Camera : null;
        }

        bool IsSphericalReady()
        {
            if (Controller == null || Me == null) return false;
            sphReadyProp ??= Controller.GetProperty("IsSphericalFarClipReady", Any);
            var me = Me();
            return me != null && sphReadyProp != null && sphReadyProp.GetValue(me) is bool b && b;
        }

        bool TryGetSphericalSkyTarget(Camera camera, out RenderTexture target)
        {
            target = null;
            if (Controller == null || Me == null) return false;
            var me = Me();
            if (me == null) return false;
            tryGetSkyTargetMethod ??= Controller.GetMethod("TryGetSphericalSkyPassTarget", Any);
            if (tryGetSkyTargetMethod != null)
            {
                object[] args = { camera, null };
                if (tryGetSkyTargetMethod.Invoke(me, args) is bool ok && ok && args[1] is RenderTexture rt && rt != null && rt.IsCreated())
                {
                    target = rt;
                    return true;
                }
                return false;
            }
            mainSkyTexField ??= Controller.GetField("sphericalSkyTexture", Any);
            scopeSkyTexField ??= Controller.GetField("sphericalScopeSkyTexture", Any);
            var f = camera == Camera.main ? mainSkyTexField : scopeSkyTexField;
            if (f?.GetValue(me) is RenderTexture rt2 && rt2 != null && rt2.IsCreated())
            {
                target = rt2;
                return true;
            }
            return false;
        }

        void NoteSkyRendered(Camera camera)
        {
            if (Controller == null || Me == null) return;
            var me = Me();
            if (me == null) return;
            noteSkyRenderedMethod ??= Controller.GetMethod("NoteSphericalSkyPassRendered", Any);
            noteSkyRenderedMethod?.Invoke(me, new object[] { camera });
        }

        SkyModel.Input SampleGameInput(Camera cam)
        {
            var inp = new SkyModel.Input
            {
                Hour = (float)GameClock.TimeOfDay.TotalHours % 24f,
                MorningStart = 5f,
                DuskStart = 16f,
                NightStart = 19f,
                Weather = SkyModel.WeatherKind.Sunny
            };

            var tod = TimeOfDayController.Instance;
            if (tod != null)
            {
                inp.MorningStart = tod.morningStart;
                inp.DuskStart = tod.dawnStart;
                inp.NightStart = tod.nightStart;
                inp.Weather = MapWeather(tod.CurrentWeather);
            }
            else
            {
                inp.Weather = MapWeather(WeatherManager.GetWeather());
            }

            var sun = RenderSettings.sun;
            if (sun != null && sun.isActiveAndEnabled)
            {
                inp.HasSunLight = true;
                Vector3 toSky = -sun.transform.forward;
                inp.SunLightToSky = new SkyModel.Vec3(toSky.x, toSky.y, toSky.z);
                inp.SunLightColor = FromUnityColor(sun.color);
                inp.SunLightIntensity = sun.intensity;
            }

            inp.HasAmbient = true;
            inp.AmbientSky = FromUnityColor(RenderSettings.ambientSkyColor);
            inp.AmbientEquator = FromUnityColor(RenderSettings.ambientEquatorColor);
            inp.AmbientGround = FromUnityColor(RenderSettings.ambientGroundColor);

            Color sunFog = Shader.GetGlobalColor(PropSunFogColor);
            if (sunFog.maxColorComponent > 0.015f)
            {
                inp.HasFogColor = true;
                inp.FogColor = linearSpace
                    ? new SkyModel.RGB(Mathf.LinearToGammaSpace(Mathf.Max(0f, sunFog.r)), Mathf.LinearToGammaSpace(Mathf.Max(0f, sunFog.g)), Mathf.LinearToGammaSpace(Mathf.Max(0f, sunFog.b)))
                    : FromUnityColor(sunFog);
            }
            else if (RenderSettings.fog && RenderSettings.fogColor.maxColorComponent > 0.02f)
            {
                inp.HasFogColor = true;
                inp.FogColor = FromUnityColor(RenderSettings.fogColor);
            }

            return inp;
        }

        static SkyModel.WeatherKind MapWeather(Weather w)
        {
            switch (w)
            {
                case Weather.Cloudy: return SkyModel.WeatherKind.Cloudy;
                case Weather.Rainy: return SkyModel.WeatherKind.Rainy;
                case Weather.Snow: return SkyModel.WeatherKind.Snow;
                case Weather.Stormy_I: return SkyModel.WeatherKind.StormI;
                case Weather.Stormy_II: return SkyModel.WeatherKind.StormII;
                default: return SkyModel.WeatherKind.Sunny;
            }
        }

        // ==================== GPU 初始化与 URP Pass ====================

        bool InitGpu()
        {
            var colShader = Shader.Find("Hidden/Internal-Colored");
            if (colShader == null)
            {
                Debug.LogWarning("[FirstPerson] 找不到 Hidden/Internal-Colored，天空停用");
                return false;
            }

            var procSky = Shader.Find("Skybox/Procedural");
            if (procSky != null)
            {
                skyboxMat = new Material(procSky) { name = "FirstPerson_Skybox", hideFlags = HideFlags.HideAndDontSave };
            }

            domeMat = MakeColorMat(colShader, "FirstPerson_SkyDome", BlendMode.One, BlendMode.Zero, CullMode.Off, 0, CompareFunction.Always);
            cloudMat = MakeColorMat(colShader, "FirstPerson_SkyCloud", BlendMode.One, BlendMode.Zero, CullMode.Off, 1, CompareFunction.LessEqual);
            glowMat = MakeColorMat(colShader, "FirstPerson_SkyGlow", BlendMode.SrcAlpha, BlendMode.One, CullMode.Off, 0, CompareFunction.Always);
            discMat = MakeColorMat(colShader, "FirstPerson_SkyDisc", BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, CullMode.Off, 0, CompareFunction.Always);

            BuildDomeMesh();
            BuildStarMesh();
            BuildSunMoonMeshes();

            // 1. 远景柔和地平云带（仰角 2°..11°，强雾化自然融入树线，倍镜里也有层次）
            horizonClouds = BuildCloudLayer(seed: 224737, count: 28, minElevDeg: 2.2f, maxElevDeg: 11.5f, radius: 84f, scaleRange: new Vector2(7.0f, 11.5f), flatFactor: 0.16f, subDiv: 1, mode: CloudMode.Horizon);
            // 2. 晴天主角多峰雕塑积云（集中在 11°..44° 观景带，不压顶部 HUD 文字）
            heroClouds = BuildCloudLayer(seed: 104729, count: 30, minElevDeg: 11.0f, maxElevDeg: 44.0f, radius: 64f, scaleRange: new Vector2(4.6f, 7.6f), flatFactor: 0.16f, subDiv: 1, mode: CloudMode.Hero);
            // 3. 阴天/下雨/风暴专用厚重层云幕布（晴天完全不画，阴雨/风暴铺开翻涌云海）
            overcastCanopy = BuildCloudLayer(seed: 519233, count: 42, minElevDeg: 13.0f, maxElevDeg: 82.0f, radius: 76f, scaleRange: new Vector2(6.2f, 10.2f), flatFactor: 0.20f, subDiv: 1, mode: CloudMode.Canopy);

            skyPass = new SkyRenderPass(this);
            fallbackPass = new SkyFallbackPass(this);

            gpuReady = true;
            Debug.Log($"[FirstPerson] 天空初始化完成：主云 {heroClouds.Mesh.triangles.Length / 3} 面，远云 {horizonClouds.Mesh.triangles.Length / 3} 面，阴雨云幕 {overcastCanopy.Mesh.triangles.Length / 3} 面，星 {starCount} 颗");
            return true;
        }

        static Material MakeColorMat(Shader s, string name, BlendMode src, BlendMode dst, CullMode cull, int zWrite, CompareFunction zTest)
        {
            var m = new Material(s) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetInt(PropSrcBlend, (int)src);
            m.SetInt(PropDstBlend, (int)dst);
            m.SetInt(PropCull, (int)cull);
            m.SetInt(PropZWrite, zWrite);
            m.SetInt(PropZTest, (int)zTest);
            return m;
        }

        void DisposeGpu()
        {
            foreach (var o in new UnityEngine.Object[] { skyboxMat, domeMat, cloudMat, glowMat, discMat, domeMesh, starMesh, sunDiscMesh, moonOccMesh, sunGlowMesh, moonGlowMesh, crescentMesh, heroClouds?.Mesh, horizonClouds?.Mesh, overcastCanopy?.Mesh })
                if (o != null) Destroy(o);
            skyboxMat = domeMat = cloudMat = glowMat = discMat = null;
            domeMesh = starMesh = sunDiscMesh = moonOccMesh = sunGlowMesh = moonGlowMesh = crescentMesh = null;
            heroClouds = horizonClouds = overcastCanopy = null;
            skyPass = null;
            fallbackPass = null;
            gpuReady = false;
        }

        void DrawSkyToCommandBuffer(CommandBuffer cmd, Camera cam, bool isScope)
        {
            Quaternion rot = cam.transform.rotation;
            Matrix4x4 view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.Rotate(Quaternion.Inverse(rot));
            float aspect = cam.targetTexture != null && cam.targetTexture.height > 0
                ? (float)cam.targetTexture.width / cam.targetTexture.height
                : (cam.pixelHeight > 0 ? (float)cam.pixelWidth / cam.pixelHeight : cam.aspect);
            Matrix4x4 proj = Matrix4x4.Perspective(cam.fieldOfView, aspect, 0.5f, 200f);

            cmd.SetViewProjectionMatrices(view, proj);

            // 1. 天空渐变穹顶
            cmd.DrawMesh(domeMesh, Matrix4x4.identity, domeMat, 0, 0);

            // 2. 夜空闪烁星星
            if (currentState.StarVisibility > 0.01f)
                cmd.DrawMesh(starMesh, Matrix4x4.identity, glowMat, 0, 0);

            // 3. 太阳（仅晴天可见；阴/雨/风暴严格不画）
            if (drawSunNow)
            {
                cmd.DrawMesh(sunGlowMesh, sunGlowM, glowMat, 0, 0);
                cmd.DrawMesh(sunDiscMesh, sunDiscM, discMat, 0, 0);
            }

            // 4. 月亮（先遮掉月牙暗面的星星，再画弯月）
            if (drawMoonNow)
            {
                cmd.DrawMesh(moonOccMesh, moonOccM, discMat, 0, 0);
                cmd.DrawMesh(moonGlowMesh, moonGlowM, glowMat, 0, 0);
                cmd.DrawMesh(crescentMesh, moonBodyM, discMat, 0, 0);
            }

            // 5. 三层 3D 低多边形云朵（24 位硬件深度测试）
            cmd.DrawMesh(horizonClouds.Mesh, horM, cloudMat, 0, 0);
            cmd.DrawMesh(heroClouds.Mesh, heroM, cloudMat, 0, 0);
            if (drawCanopyNow)
                cmd.DrawMesh(overcastCanopy.Mesh, canopyM, cloudMat, 0, 0);

            if (isScope) ScopeRenderedFrames++;
            else RenderedFrames++;
        }

        sealed class SkyRenderPass : ScriptableRenderPass
        {
            readonly Sky owner;
            internal RenderTexture Target;
            internal Camera Camera;
            internal bool IsScope;

            internal SkyRenderPass(Sky owner)
            {
                this.owner = owner;
                renderPassEvent = (RenderPassEvent)250;
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                var rt = Target;
                var cam = Camera;
                if (rt == null || !rt.IsCreated() || cam == null || !IsActiveNow) return;

                var cmd = CommandBufferPool.Get("FirstPerson_SkyPass");
                try
                {
                    cmd.SetRenderTarget(rt);
                    cmd.SetViewport(new Rect(0f, 0f, rt.width, rt.height));
                    cmd.ClearRenderTarget(true, true, Color.black, 1f);
                    owner.DrawSkyToCommandBuffer(cmd, cam, IsScope);

                    var renderer = renderingData.cameraData.renderer;
                    cmd.SetRenderTarget(renderer.cameraColorTargetHandle, renderer.cameraDepthTargetHandle);
                    var desc = renderingData.cameraData.cameraTargetDescriptor;
                    cmd.SetViewport(new Rect(0f, 0f, desc.width, desc.height));
                    cmd.SetViewProjectionMatrices(renderingData.cameraData.GetViewMatrix(), renderingData.cameraData.GetProjectionMatrix());

                    context.ExecuteCommandBuffer(cmd);
                    owner.NoteSkyRendered(cam);
                }
                finally
                {
                    CommandBufferPool.Release(cmd);
                }
            }
        }

        sealed class SkyFallbackPass : ScriptableRenderPass
        {
            readonly Sky owner;
            internal Camera Camera;
            internal bool IsScope;

            internal SkyFallbackPass(Sky owner)
            {
                this.owner = owner;
                renderPassEvent = RenderPassEvent.BeforeRenderingSkybox;
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                var cam = Camera;
                if (cam == null || !IsActiveNow) return;
                var cmd = CommandBufferPool.Get("FirstPerson_SkyFallback");
                try
                {
                    owner.DrawSkyToCommandBuffer(cmd, cam, IsScope);
                    cmd.SetViewProjectionMatrices(renderingData.cameraData.GetViewMatrix(), renderingData.cameraData.GetProjectionMatrix());
                    context.ExecuteCommandBuffer(cmd);
                }
                finally
                {
                    CommandBufferPool.Release(cmd);
                }
            }
        }

        // ==================== 网格生成 ====================

        void BuildDomeMesh()
        {
            float[] elevs = { -90f, -45f, -20f, -10f, -5f, -2f, 0f, 2f, 5f, 9f, 14f, 20f, 28f, 38f, 50f, 64f, 78f, 90f };
            const int Segs = 48;
            int rings = elevs.Length;
            int vCount = rings * (Segs + 1);
            var verts = new Vector3[vCount];
            domeDirs = new Vector3[vCount];
            domeColors = new Color[vCount];

            const float R = 100f;
            int idx = 0;
            for (int r = 0; r < rings; r++)
            {
                float er = elevs[r] * Mathf.Deg2Rad;
                float cy = Mathf.Sin(er), cr = Mathf.Cos(er);
                for (int s = 0; s <= Segs; s++)
                {
                    float az = s * (Mathf.PI * 2f / Segs);
                    var dir = new Vector3(Mathf.Sin(az) * cr, cy, Mathf.Cos(az) * cr);
                    domeDirs[idx] = dir;
                    verts[idx] = dir * R;
                    domeColors[idx] = Color.black;
                    idx++;
                }
            }

            var tris = new int[(rings - 1) * Segs * 6];
            int t = 0;
            for (int r = 0; r < rings - 1; r++)
            {
                int row0 = r * (Segs + 1), row1 = (r + 1) * (Segs + 1);
                for (int s = 0; s < Segs; s++)
                {
                    int a = row0 + s, b = row0 + s + 1, c = row1 + s, d = row1 + s + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            }

            domeMesh = new Mesh { name = "FirstPerson_SkyDome", hideFlags = HideFlags.HideAndDontSave };
            domeMesh.vertices = verts;
            domeMesh.colors = domeColors;
            domeMesh.triangles = tris;
            domeMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 250f);
        }

        void BuildStarMesh()
        {
            starCount = 480;
            var rng = new System.Random(7331);
            var verts = new Vector3[starCount * 5];
            starColors = new Color[starCount * 5];
            starDirs = new Vector3[starCount];
            starBaseColors = new Color[starCount];
            starPhases = new float[starCount];
            starSpeeds = new float[starCount];
            var tris = new int[starCount * 12];

            const float R = 95f;
            const float Golden = 2.39996323f;
            for (int i = 0; i < starCount; i++)
            {
                float u = (i + 0.35f + (float)rng.NextDouble() * 0.3f) / starCount;
                float y = Mathf.Lerp(0.14f, 0.992f, u);
                float rad = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float az = i * Golden + (float)(rng.NextDouble() - 0.5) * 0.25f;
                Vector3 dir = new Vector3(Mathf.Sin(az) * rad, y, Mathf.Cos(az) * rad).normalized;
                starDirs[i] = dir;

                Vector3 right = Vector3.Cross(Mathf.Abs(dir.y) > 0.98f ? Vector3.right : Vector3.up, dir).normalized;
                Vector3 up = Vector3.Cross(dir, right).normalized;

                bool bright = i % 11 == 0;
                float sz = bright ? Mathf.Lerp(0.38f, 0.62f, (float)rng.NextDouble()) : Mathf.Lerp(0.16f, 0.30f, (float)rng.NextDouble());

                float tintPick = (float)rng.NextDouble();
                Color c = tintPick < 0.22f ? new Color(0.82f, 0.94f, 1.15f, 1f)
                        : tintPick < 0.40f ? new Color(1.12f, 0.98f, 0.80f, 1f)
                        : new Color(1.04f, 1.04f, 1.08f, 1f);
                if (bright) c *= 1.35f;
                c.a = bright ? 1f : Mathf.Lerp(0.50f, 0.90f, (float)rng.NextDouble());
                starBaseColors[i] = c;
                starPhases[i] = (float)rng.NextDouble() * Mathf.PI * 2f;
                starSpeeds[i] = Mathf.Lerp(1.1f, 3.0f, (float)rng.NextDouble());

                Vector3 center = dir * R;
                int v0 = i * 5;
                verts[v0] = center;
                verts[v0 + 1] = center + right * sz;
                verts[v0 + 2] = center + up * sz;
                verts[v0 + 3] = center - right * sz;
                verts[v0 + 4] = center - up * sz;

                int t0 = i * 12;
                tris[t0 + 0] = v0; tris[t0 + 1] = v0 + 1; tris[t0 + 2] = v0 + 2;
                tris[t0 + 3] = v0; tris[t0 + 4] = v0 + 2; tris[t0 + 5] = v0 + 3;
                tris[t0 + 6] = v0; tris[t0 + 7] = v0 + 3; tris[t0 + 8] = v0 + 4;
                tris[t0 + 9] = v0; tris[t0 + 10] = v0 + 4; tris[t0 + 11] = v0 + 1;
            }

            starMesh = new Mesh { name = "FirstPerson_SkyStars", hideFlags = HideFlags.HideAndDontSave };
            starMesh.vertices = verts;
            starMesh.colors = starColors;
            starMesh.triangles = tris;
            starMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 250f);
        }

        void BuildSunMoonMeshes()
        {
            // 双环太阳圆盘：中心炽白 + 外缘暖金，告别呆板哑光贴纸感
            sunDiscMesh = CreateSunDiscMesh("FirstPerson_SkySunDisc", out sunDiscColors);
            moonOccMesh = CreateDiscMesh("FirstPerson_SkyMoonOcc", out moonOccColors);
            sunGlowMesh = CreateGlowMesh("FirstPerson_SkySunGlow", out sunGlowColors);
            moonGlowMesh = CreateGlowMesh("FirstPerson_SkyMoonGlow", out moonGlowColors);

            const int CS = 22;
            var cv = new Vector3[(CS + 1) * 2];
            crescentColors = new Color[cv.Length];
            var ct = new int[CS * 6];
            for (int i = 0; i <= CS; i++)
            {
                float t = (float)i / CS;
                float ang = Mathf.Lerp(-Mathf.PI * 0.62f, Mathf.PI * 0.62f, t);
                Vector2 outer = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float pinch = Mathf.Sin(t * Mathf.PI);
                Vector2 inner = Vector2.Lerp(outer, new Vector2(Mathf.Cos(ang) * 0.52f + 0.08f, Mathf.Sin(ang) * 0.86f), pinch);
                cv[i * 2] = new Vector3(outer.x, outer.y, 0f);
                cv[i * 2 + 1] = new Vector3(inner.x, inner.y, 0f);
            }
            int ck = 0;
            for (int i = 0; i < CS; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                ct[ck++] = a; ct[ck++] = c; ct[ck++] = b;
                ct[ck++] = b; ct[ck++] = c; ct[ck++] = d;
            }
            crescentMesh = new Mesh { name = "FirstPerson_SkyMoon", hideFlags = HideFlags.HideAndDontSave };
            crescentMesh.vertices = cv; crescentMesh.colors = crescentColors; crescentMesh.triangles = ct;
        }

        static Mesh CreateSunDiscMesh(string name, out Color[] cols)
        {
            const int S = 20;
            var dv = new Vector3[1 + S * 2];
            cols = new Color[dv.Length];
            var dt = new int[S * 3 + S * 6];
            dv[0] = Vector3.zero;
            for (int i = 0; i < S; i++)
            {
                float a = i * Mathf.PI * 2f / S;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                dv[1 + i] = new Vector3(ca * 0.68f, sa * 0.68f, 0f);
                dv[1 + S + i] = new Vector3(ca, sa, 0f);
            }
            int k = 0;
            for (int i = 0; i < S; i++)
            {
                int n = (i + 1) % S;
                dt[k++] = 0; dt[k++] = 1 + i; dt[k++] = 1 + n;
                dt[k++] = 1 + i; dt[k++] = 1 + S + i; dt[k++] = 1 + S + n;
                dt[k++] = 1 + i; dt[k++] = 1 + S + n; dt[k++] = 1 + n;
            }
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.vertices = dv; m.colors = cols; m.triangles = dt;
            return m;
        }

        static Mesh CreateDiscMesh(string name, out Color[] cols)
        {
            const int S = 18;
            var dv = new Vector3[S + 1];
            cols = new Color[S + 1];
            var dt = new int[S * 3];
            dv[0] = Vector3.zero;
            for (int i = 0; i < S; i++)
            {
                float a = i * Mathf.PI * 2f / S;
                dv[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                dt[i * 3] = 0; dt[i * 3 + 1] = i + 1; dt[i * 3 + 2] = (i + 1) % S + 1;
            }
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.vertices = dv; m.colors = cols; m.triangles = dt;
            return m;
        }

        static Mesh CreateGlowMesh(string name, out Color[] cols)
        {
            const int GS = 24;
            float[] radii = { 0.28f, 0.58f, 1.0f };
            var gv = new Vector3[1 + GS * radii.Length];
            cols = new Color[gv.Length];
            var gt = new int[GS * 3 + (radii.Length - 1) * GS * 6];
            gv[0] = Vector3.zero;
            for (int r = 0; r < radii.Length; r++)
                for (int i = 0; i < GS; i++)
                {
                    float a = i * Mathf.PI * 2f / GS;
                    gv[1 + r * GS + i] = new Vector3(Mathf.Cos(a) * radii[r], Mathf.Sin(a) * radii[r], 0f);
                }
            int k = 0;
            for (int i = 0; i < GS; i++) { gt[k++] = 0; gt[k++] = 1 + i; gt[k++] = 1 + (i + 1) % GS; }
            for (int r = 0; r < radii.Length - 1; r++)
            {
                int b0 = 1 + r * GS, b1 = 1 + (r + 1) * GS;
                for (int i = 0; i < GS; i++)
                {
                    int n = (i + 1) % GS;
                    gt[k++] = b0 + i; gt[k++] = b1 + i; gt[k++] = b1 + n;
                    gt[k++] = b0 + i; gt[k++] = b1 + n; gt[k++] = b0 + n;
                }
            }
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.vertices = gv; m.colors = cols; m.triangles = gt;
            return m;
        }

        // ==================== 三层 3D 低多边形卡通云生成器 ====================

        enum CloudMode { Hero, Horizon, Canopy }

        sealed class CloudLayer
        {
            public CloudMode Mode;
            public Mesh Mesh;
            public Vector3[] BaseVerts;
            public Vector3[] Verts;
            public Vector3[] Normals;
            public float[] Heights;
            public float[] FacetJitter;
            public int[] ClusterOfVert;
            public Color[] Colors;
            public Vector3[] ClusterCenters;
            public Vector3[] ClusterDirs;
            public float[] ClusterThresholds;
            public float[] ClusterScaleNow;
            public float LastCoverage = -1f;
            public float RefreshAt;
        }

        static CloudLayer BuildCloudLayer(int seed, int count, float minElevDeg, float maxElevDeg, float radius, Vector2 scaleRange, float flatFactor, int subDiv, CloudMode mode)
        {
            var rng = new System.Random(seed);
            BuildUnitIcosphere(subDiv, out var unitV, out var unitT);

            var baseVerts = new List<Vector3>();
            var normals = new List<Vector3>();
            var heights = new List<float>();
            var facetJitter = new List<float>();
            var clusterOf = new List<int>();
            var tris = new List<int>();

            var centers = new Vector3[count];
            var dirs = new Vector3[count];
            var thresholds = new float[count];

            const float Golden = 2.39996323f;
            for (int c = 0; c < count; c++)
            {
                float u = (c + 0.5f) / count;
                float az = c * Golden + (float)(rng.NextDouble() - 0.5) * 0.28f;
                float elevDeg = Mathf.Lerp(minElevDeg, maxElevDeg, Mathf.Pow(u, mode == CloudMode.Canopy ? 0.92f : 0.88f)) + (float)(rng.NextDouble() - 0.5) * 2.5f;
                elevDeg = Mathf.Clamp(elevDeg, minElevDeg, maxElevDeg);
                float er = elevDeg * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(az) * Mathf.Cos(er), Mathf.Sin(er), Mathf.Cos(az) * Mathf.Cos(er)).normalized;
                float dist = radius * Mathf.Lerp(0.92f, 1.08f, (float)rng.NextDouble());

                centers[c] = dir * dist;
                dirs[c] = dir;
                thresholds[c] = (float)c / count;

                // 切面坐标系：主角云略微朝向地平线微微倾斜，仰视也能清晰看到立体蓬松的受光云顶与阴影云底！
                Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                if (right.sqrMagnitude < 0.01f) right = Vector3.right;
                Vector3 horizOut = Vector3.Cross(right, Vector3.up).normalized;
                Quaternion yawSpin = Quaternion.AngleAxis((float)(rng.NextDouble() * 360.0), Vector3.up);
                Vector3 axX = yawSpin * right;
                Vector3 axZ = yawSpin * horizOut;
                Vector3 axY = Vector3.up;
                if (mode == CloudMode.Hero)
                {
                    // 仰角越高的云微微朝观察者倾斜 10°..22°，彻底告别仰望只看到一张平底饼的问题！
                    float tiltDeg = Mathf.Lerp(6f, 22f, Mathf.InverseLerp(12f, 44f, elevDeg));
                    Quaternion tilt = Quaternion.AngleAxis(-tiltDeg, right);
                    axX = tilt * axX; axY = tilt * axY; axZ = tilt * axZ;
                }

                float baseScale = Mathf.Lerp(scaleRange.x, scaleRange.y, (float)rng.NextDouble());
                float stretchX = mode == CloudMode.Horizon ? Mathf.Lerp(1.8f, 2.5f, (float)rng.NextDouble())
                               : mode == CloudMode.Canopy ? Mathf.Lerp(1.4f, 2.1f, (float)rng.NextDouble())
                               : Mathf.Lerp(1.35f, 1.85f, (float)rng.NextDouble());
                float stretchY = mode == CloudMode.Horizon ? Mathf.Lerp(0.32f, 0.46f, (float)rng.NextDouble())
                               : mode == CloudMode.Canopy ? Mathf.Lerp(0.38f, 0.56f, (float)rng.NextDouble())
                               : Mathf.Lerp(0.72f, 0.98f, (float)rng.NextDouble());
                float stretchZ = mode == CloudMode.Canopy ? Mathf.Lerp(1.1f, 1.6f, (float)rng.NextDouble())
                               : Mathf.Lerp(0.85f, 1.25f, (float)rng.NextDouble());

                // 雕塑感多峰积云剪影：1 高耸主峰 + 2 不对称副肩 + 3~4 阶梯翼团 + 1 前景体块（绝不是单个圆土豆！）
                int puffCount = mode == CloudMode.Hero ? 8 : 6;
                var puffOffsets = new Vector3[puffCount];
                var puffScales = new Vector3[puffCount];
                if (mode == CloudMode.Hero)
                {
                    float asym = rng.Next(2) == 0 ? 1f : -1f;
                    // 高耸主峰（偏一侧更有自然美术构成）
                    puffOffsets[0] = new Vector3(asym * baseScale * 0.14f, baseScale * stretchY * 0.42f, 0f);
                    puffScales[0] = new Vector3(baseScale * 0.78f, baseScale * stretchY * 0.95f, baseScale * stretchZ * 0.75f);
                    // 较高左/右副峰
                    puffOffsets[1] = new Vector3(-asym * baseScale * 0.72f, baseScale * stretchY * 0.28f, baseScale * 0.08f);
                    puffScales[1] = new Vector3(baseScale * 0.68f, baseScale * stretchY * 0.76f, baseScale * stretchZ * 0.68f);
                    puffOffsets[2] = new Vector3(asym * baseScale * 0.84f, baseScale * stretchY * 0.20f, -baseScale * 0.10f);
                    puffScales[2] = new Vector3(baseScale * 0.62f, baseScale * stretchY * 0.66f, baseScale * stretchZ * 0.64f);
                    // 外展低翼（拉出经典平底卡通云横向舒展感）
                    puffOffsets[3] = new Vector3(-asym * baseScale * 1.38f, baseScale * stretchY * 0.10f, baseScale * 0.05f);
                    puffScales[3] = new Vector3(baseScale * 0.54f, baseScale * stretchY * 0.44f, baseScale * stretchZ * 0.52f);
                    puffOffsets[4] = new Vector3(asym * baseScale * 1.46f, baseScale * stretchY * 0.08f, -baseScale * 0.06f);
                    puffScales[4] = new Vector3(baseScale * 0.50f, baseScale * stretchY * 0.40f, baseScale * stretchZ * 0.48f);
                    // 拖尾小团
                    puffOffsets[5] = new Vector3(-asym * baseScale * 1.92f, baseScale * stretchY * 0.05f, 0f);
                    puffScales[5] = new Vector3(baseScale * 0.36f, baseScale * stretchY * 0.28f, baseScale * stretchZ * 0.36f);
                    // 前后饱满体块（增加 3D 立体纵深）
                    puffOffsets[6] = new Vector3(0f, baseScale * stretchY * 0.18f, baseScale * stretchZ * 0.42f);
                    puffScales[6] = new Vector3(baseScale * 0.64f, baseScale * stretchY * 0.56f, baseScale * stretchZ * 0.52f);
                    puffOffsets[7] = new Vector3(asym * baseScale * 0.32f, baseScale * stretchY * 0.16f, -baseScale * stretchZ * 0.38f);
                    puffScales[7] = new Vector3(baseScale * 0.58f, baseScale * stretchY * 0.50f, baseScale * stretchZ * 0.48f);
                }
                else
                {
                    puffOffsets[0] = new Vector3(0f, baseScale * stretchY * 0.20f, 0f);
                    puffScales[0] = new Vector3(baseScale * 0.96f, baseScale * stretchY * 0.90f, baseScale * stretchZ * 0.88f);
                    for (int p = 1; p < puffCount; p++)
                    {
                        float side = (p % 2 == 1 ? 1f : -1f) * (0.50f + 0.38f * ((p + 1) / 2));
                        float ox = side * baseScale * stretchX * 0.46f + (float)(rng.NextDouble() - 0.5) * baseScale * 0.20f;
                        float oz = (float)(rng.NextDouble() - 0.5) * baseScale * stretchZ * 0.80f;
                        float sz = Mathf.Lerp(0.55f, 0.85f, (float)rng.NextDouble()) * (1f - 0.10f * (p / 2));
                        float oy = baseScale * stretchY * (0.05f + (float)rng.NextDouble() * 0.16f) * sz;
                        puffOffsets[p] = new Vector3(ox, oy, oz);
                        puffScales[p] = new Vector3(baseScale * sz * 1.02f, baseScale * stretchY * sz * 0.82f, baseScale * stretchZ * sz * 0.92f);
                    }
                }

                float minY = float.MaxValue, maxY = float.MinValue;
                int clusterVertStart = baseVerts.Count;

                for (int p = 0; p < puffCount; p++)
                {
                    var perturbed = new Vector3[unitV.Length];
                    for (int vi = 0; vi < unitV.Length; vi++)
                    {
                        Vector3 v = unitV[vi];
                        float jitter = 1f + 0.11f * Mathf.Sin(v.x * 5.3f + p * 2.1f + c) * Mathf.Cos(v.z * 4.7f + c * 1.7f);
                        v *= jitter;
                        if (v.y < 0f) v.y *= flatFactor;
                        Vector3 lp = new Vector3(v.x * puffScales[p].x, v.y * puffScales[p].y, v.z * puffScales[p].z) + puffOffsets[p];
                        if (lp.y < minY) minY = lp.y;
                        if (lp.y > maxY) maxY = lp.y;
                        perturbed[vi] = lp;
                    }

                    for (int ti = 0; ti < unitT.Length; ti += 3)
                    {
                        Vector3 aL = perturbed[unitT[ti]];
                        Vector3 bL = perturbed[unitT[ti + 1]];
                        Vector3 cL = perturbed[unitT[ti + 2]];

                        Vector3 aW = axX * aL.x + axY * aL.y + axZ * aL.z;
                        Vector3 bW = axX * bL.x + axY * bL.y + axZ * bL.z;
                        Vector3 cW = axX * cL.x + axY * cL.y + axZ * cL.z;

                        Vector3 faceN = Vector3.Cross(bW - aW, cW - aW).normalized;
                        // 每个切面极轻微的稳定明暗变化（±3%），强化低多边形手塑切面感
                        float fj = ((float)rng.NextDouble() - 0.5f) * 0.065f;
                        int i0 = baseVerts.Count;
                        baseVerts.Add(aW); baseVerts.Add(bW); baseVerts.Add(cW);
                        normals.Add(faceN); normals.Add(faceN); normals.Add(faceN);
                        heights.Add(aL.y); heights.Add(bL.y); heights.Add(cL.y);
                        facetJitter.Add(fj); facetJitter.Add(fj); facetJitter.Add(fj);
                        clusterOf.Add(c); clusterOf.Add(c); clusterOf.Add(c);
                        tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
                    }
                }

                float spanY = Mathf.Max(0.01f, maxY - minY);
                for (int vi = clusterVertStart; vi < heights.Count; vi++)
                    heights[vi] = Mathf.Clamp01((heights[vi] - minY) / spanY);
            }

            var orderRng = new System.Random(seed ^ 0x5A5A);
            for (int i = count - 1; i > 0; i--)
            {
                int j = orderRng.Next(i + 1);
                float tmp = thresholds[i]; thresholds[i] = thresholds[j]; thresholds[j] = tmp;
            }

            var layer = new CloudLayer
            {
                Mode = mode,
                BaseVerts = baseVerts.ToArray(),
                Verts = new Vector3[baseVerts.Count],
                Normals = normals.ToArray(),
                Heights = heights.ToArray(),
                FacetJitter = facetJitter.ToArray(),
                ClusterOfVert = clusterOf.ToArray(),
                Colors = new Color[baseVerts.Count],
                ClusterCenters = centers,
                ClusterDirs = dirs,
                ClusterThresholds = thresholds,
                ClusterScaleNow = new float[count],
                Mesh = new Mesh { name = "FirstPerson_SkyCloud_" + mode, hideFlags = HideFlags.HideAndDontSave }
            };
            layer.Mesh.indexFormat = baseVerts.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            layer.Mesh.MarkDynamic();
            layer.Mesh.vertices = layer.Verts;
            layer.Mesh.colors = layer.Colors;
            layer.Mesh.triangles = tris.ToArray();
            layer.Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 250f);
            return layer;
        }

        static void BuildUnitIcosphere(int subdivisions, out Vector3[] verts, out int[] tris)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var vList = new List<Vector3>
            {
                new Vector3(-1, t, 0).normalized, new Vector3(1, t, 0).normalized,
                new Vector3(-1, -t, 0).normalized, new Vector3(1, -t, 0).normalized,
                new Vector3(0, -1, t).normalized, new Vector3(0, 1, t).normalized,
                new Vector3(0, -1, -t).normalized, new Vector3(0, 1, -t).normalized,
                new Vector3(t, 0, -1).normalized, new Vector3(t, 0, 1).normalized,
                new Vector3(-t, 0, -1).normalized, new Vector3(-t, 0, 1).normalized
            };
            var tList = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            var midCache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (midCache.TryGetValue(key, out int idx)) return idx;
                idx = vList.Count;
                vList.Add(((vList[a] + vList[b]) * 0.5f).normalized);
                midCache[key] = idx;
                return idx;
            }

            for (int s = 0; s < subdivisions; s++)
            {
                midCache.Clear();
                var next = new List<int>(tList.Count * 4);
                for (int i = 0; i < tList.Count; i += 3)
                {
                    int a = tList[i], b = tList[i + 1], c = tList[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.Add(a); next.Add(ab); next.Add(ca);
                    next.Add(b); next.Add(bc); next.Add(ab);
                    next.Add(c); next.Add(ca); next.Add(bc);
                    next.Add(ab); next.Add(bc); next.Add(ca);
                }
                tList = next;
            }

            verts = vList.ToArray();
            tris = tList.ToArray();
        }

        // ==================== 每帧几何与顶点色更新 ====================

        static bool StateChanged(SkyModel.State a, SkyModel.State b)
        {
            return Mathf.Abs(a.Zenith.R - b.Zenith.R) + Mathf.Abs(a.Zenith.G - b.Zenith.G) + Mathf.Abs(a.Zenith.B - b.Zenith.B)
                 + Mathf.Abs(a.Horizon.R - b.Horizon.R) + Mathf.Abs(a.Horizon.G - b.Horizon.G) + Mathf.Abs(a.Horizon.B - b.Horizon.B)
                 + Mathf.Abs(a.SunVisibility - b.SunVisibility) + Mathf.Abs(a.MoonVisibility - b.MoonVisibility)
                 + Mathf.Abs(a.StormFlash - b.StormFlash) > 0.0025f
                || SkyModel.Vec3.Dot(a.SunDir, b.SunDir) < 0.99992f
                || SkyModel.Vec3.Dot(a.MoonDir, b.MoonDir) < 0.99992f;
        }

        void UpdateProceduralGeometry(SkyModel.State st, bool fastChange)
        {
            float now = Time.unscaledTime;
            bool domeDue = fastChange || !hasDomeState || now >= nextDomeColorAt || StateChanged(st, lastDomeState);
            if (domeDue)
            {
                UpdateDomeColors(st);
                lastDomeState = st;
                hasDomeState = true;
                nextDomeColorAt = now + DomeColorInterval;
            }
            if (st.StarVisibility > 0.01f && (fastChange || now >= nextStarColorAt))
            {
                UpdateStarColors(st);
                nextStarColorAt = now + StarColorInterval;
            }

            Quaternion heroRot = Quaternion.Euler(0f, cloudDriftDeg, 0f);
            Quaternion horRot = Quaternion.Euler(0f, cloudDriftDeg * 0.52f + 27f, 0f);
            Quaternion canRot = Quaternion.Euler(0f, cloudDriftDeg * 1.25f + 113f, 0f);
            heroM = Matrix4x4.Rotate(heroRot);
            horM = Matrix4x4.Rotate(horRot);
            canopyM = Matrix4x4.Rotate(canRot);

            drawCanopyNow = st.CanopyCoverage > 0.04f;

            // 云层各自限频，关掉的雨云不能让晴天的两层每帧重算。旋转仍逐帧更新。
            void Refresh(CloudLayer layer, Quaternion rotation, float coverage, float blend, float phase)
            {
                if (!fastChange && now < layer.RefreshAt && layer.LastCoverage >= 0) return;
                layer.RefreshAt = now + CloudColorInterval * (fastChange ? phase : 1f);
                UpdateCloudLayer(layer, st, rotation, coverage, blend);
            }
            Refresh(horizonClouds, horRot, Mathf.Clamp01(st.CloudCoverage + 0.14f), 0.80f, 0.35f);
            Refresh(heroClouds, heroRot, st.CloudCoverage, 0.36f, 0.70f);
            if (drawCanopyNow) Refresh(overcastCanopy, canRot, st.CanopyCoverage, 0.52f, 1f);

            Vector3 sunDir = ToVec3(st.SunDir);
            Vector3 moonDir = ToVec3(st.MoonDir);

            drawSunNow = st.SunVisibility > 0.02f && sunDir.y > -0.12f;
            if (drawSunNow)
            {
                Quaternion q = Quaternion.LookRotation(-sunDir, Vector3.up);
                float sunScale = Mathf.Lerp(3.8f, 5.2f, st.DuskWeight);
                float glowScale = sunScale * Mathf.Lerp(2.7f, 4.0f, st.DuskWeight);
                sunGlowM = Matrix4x4.TRS(sunDir * 91f, q, Vector3.one * glowScale);
                sunDiscM = Matrix4x4.TRS(sunDir * 90f, q, Vector3.one * sunScale);
                if (domeDue)
                {
                    FillGlow(sunGlowMesh, sunGlowColors, ToLinear(st.SunGlowColor, st.SunVisibility * 0.42f));
                    FillSunDisc(sunDiscMesh, sunDiscColors, ToLinear(st.SunCoreColor, st.SunVisibility), ToLinear(st.SunEdgeColor, st.SunVisibility));
                }
            }

            drawMoonNow = st.MoonVisibility > 0.02f && moonDir.y > -0.04f;
            if (drawMoonNow)
            {
                Quaternion q = Quaternion.LookRotation(-moonDir, Vector3.up) * Quaternion.Euler(0f, 0f, 22f);
                const float moonScale = 3.8f;
                moonGlowM = Matrix4x4.TRS(moonDir * 91.5f, q, Vector3.one * (moonScale * 3.6f));
                moonOccM = Matrix4x4.TRS(moonDir * 91.6f, q, Vector3.one * (moonScale * 0.95f));
                moonBodyM = Matrix4x4.TRS(moonDir * 90.2f, q, Vector3.one * moonScale);
                if (domeDue)
                {
                    FillGlow(moonGlowMesh, moonGlowColors, ToLinear(st.MoonGlowColor, st.MoonVisibility * 0.42f));
                    Color moonSkyOcc = EvalSkyLinear(st, moonDir); moonSkyOcc.a = st.MoonVisibility;
                    FillDisc(moonOccMesh, moonOccColors, moonSkyOcc);
                    FillCrescent(ToLinear(st.MoonColor, st.MoonVisibility));
                }
            }
        }

        void UpdateDomeColors(SkyModel.State st)
        {
            for (int i = 0; i < domeDirs.Length; i++)
                domeColors[i] = EvalSkyLinear(st, domeDirs[i]);
            domeMesh.SetColors(domeColors);
        }

        SkyModel.RGB EvalSkyRGB(SkyModel.State st, Vector3 dir)
        {
            float y = dir.y;
            SkyModel.RGB c;
            if (y >= 0f)
            {
                if (y < 0.09f)
                {
                    float t = SkyModel.SmoothStep(0f, 0.09f, y);
                    c = SkyModel.RGB.Lerp(st.HorizonMist, st.Horizon, t);
                }
                else if (y < 0.38f)
                {
                    float t = SkyModel.SmoothStep(0.09f, 0.38f, y);
                    c = SkyModel.RGB.Lerp(st.Horizon, st.MidSky, t);
                }
                else
                {
                    float t = SkyModel.SmoothStep(0.38f, 0.88f, y);
                    c = SkyModel.RGB.Lerp(st.MidSky, st.Zenith, t);
                }
            }
            else
            {
                float t = SkyModel.SmoothStep(0f, -0.28f, y);
                c = SkyModel.RGB.Lerp(st.HorizonMist, st.BelowHorizon, t);
            }

            // 紧致清透的太阳方向辉光（白天气氛清新不泛绿，黄昏才铺开暖金晚霞）
            if (st.SunGlowVis > 0.01f && y > -0.14f)
            {
                Vector3 sd = ToVec3(st.SunDir);
                float dot = Mathf.Clamp01(Vector3.Dot(dir, sd));
                float widePow = Mathf.Lerp(10.0f, 3.6f, st.DuskWeight);
                float wide = Mathf.Pow(dot, widePow) * Mathf.Lerp(0.14f, 0.56f, st.DuskWeight);
                float tight = Mathf.Pow(dot, 40.0f) * Mathf.Lerp(0.30f, 0.50f, st.DuskWeight);
                float hMask = SkyModel.SmoothStep(-0.10f, 0.05f, y);
                float k = (wide + tight) * st.SunGlowVis * hMask;
                c = c + st.SunGlowColor * k;
            }

            if (st.MoonVisibility > 0.02f && y > -0.08f)
            {
                Vector3 md = ToVec3(st.MoonDir);
                float dot = Mathf.Clamp01(Vector3.Dot(dir, md));
                float halo = Mathf.Pow(dot, 16f) * 0.20f * st.MoonVisibility * (1f - st.Overcast * 0.85f);
                c = c + st.MoonGlowColor * halo;
            }

            return c;
        }

        Color EvalSkyLinear(SkyModel.State st, Vector3 dir) => ToLinear(EvalSkyRGB(st, dir), 1f);

        void UpdateStarColors(SkyModel.State st)
        {
            float t = Time.unscaledTime;
            float vis = st.StarVisibility;
            for (int i = 0; i < starCount; i++)
            {
                float hMask = SkyModel.SmoothStep(0.12f, 0.34f, starDirs[i].y);
                float tw = 0.62f + 0.38f * Mathf.Sin(t * starSpeeds[i] + starPhases[i]);
                float a = starBaseColors[i].a * vis * hMask * tw;
                Color bc = starBaseColors[i];
                Color center = linearSpace ? new Color(bc.r * bc.r, bc.g * bc.g, bc.b * bc.b, a) : new Color(bc.r, bc.g, bc.b, a);
                Color edge = new Color(center.r, center.g, center.b, 0f);
                int v0 = i * 5;
                starColors[v0] = center;
                starColors[v0 + 1] = edge;
                starColors[v0 + 2] = edge;
                starColors[v0 + 3] = edge;
                starColors[v0 + 4] = edge;
            }
            starMesh.SetColors(starColors);
        }

        void UpdateCloudLayer(CloudLayer layer, SkyModel.State st, Quaternion rot, float coverage, float horizonBlendMax)
        {
            Vector3 moonDir = ToVec3(st.MoonDir);
            Vector3 sunDir = ToVec3(st.SunDir);
            bool avoidMoon = st.MoonVisibility > 0.25f && layer.Mode != CloudMode.Canopy;
            bool avoidSun = st.SunVisibility > 0.55f && st.Overcast < 0.30f && layer.Mode != CloudMode.Canopy;

            bool rescale = layer.Mode != CloudMode.Canopy || Mathf.Abs(coverage - layer.LastCoverage) > 0.004f || layer.LastCoverage < 0f;
            bool changed = layer.LastCoverage < 0;
            if (rescale)
            {
                layer.LastCoverage = coverage;
                int cCount = layer.ClusterCenters.Length;
                for (int ci = 0; ci < cCount; ci++)
                {
                    float s = SkyModel.SmoothStep(layer.ClusterThresholds[ci] - 0.14f, layer.ClusterThresholds[ci] + 0.14f, coverage);
                    if (layer.Mode == CloudMode.Canopy)
                        s *= Mathf.Lerp(0.82f, 1.12f, coverage);
                    else
                        s *= Mathf.Lerp(1.0f, 1.20f, st.Overcast);

                    Vector3 wDir = rot * layer.ClusterDirs[ci];
                    if (avoidMoon)
                    {
                        float dMoon = Vector3.Dot(wDir, moonDir);
                        if (dMoon > 0.92f) s *= SkyModel.SmoothStep(0.98f, 0.92f, dMoon);
                    }
                    if (avoidSun)
                    {
                        float dSun = Vector3.Dot(wDir, sunDir);
                        if (dSun > 0.945f) s *= SkyModel.SmoothStep(0.99f, 0.945f, dSun);
                    }
                    // 杜绝极小 1~2 像素残留白碎渣：低于 0.22 直接收零，0.22..1.0 平滑展开
                    float scale = s < 0.22f ? 0f : s;
                    if (Mathf.Abs(layer.ClusterScaleNow[ci] - scale) < 0.0005f) continue;
                    layer.ClusterScaleNow[ci] = scale;
                    changed = true;
                }

            }
            if (changed)
            {
                int vLen = layer.BaseVerts.Length;
                for (int i = 0; i < vLen; i++)
                {
                    int ci = layer.ClusterOfVert[i];
                    float s = layer.ClusterScaleNow[ci];
                    if (s <= 0f)
                        layer.Verts[i] = Vector3.zero;
                    else
                        layer.Verts[i] = layer.ClusterCenters[ci] + layer.BaseVerts[i] * s;
                }
                layer.Mesh.SetVertices(layer.Verts);
            }

            Vector3 lightDir = st.NightWeight > 0.55f ? moonDir : sunDir;
            // 同一朵云的方向、雾和轮廓光只算一次。每个三角形共享面法线，顶点仍按各自高度着色。
            Vector3 localLight = Quaternion.Inverse(rot) * lightDir;
            int previous = -1;
            float rim = 0, storm = 0, mist = 0, emerge = 0;
            SkyModel.RGB backdrop = default;
            for (int face = 0; face < layer.Normals.Length; face += 3)
            {
                int ci = layer.ClusterOfVert[face];
                float sc = layer.ClusterScaleNow[ci];
                if (sc <= 0f) continue;
                if (previous != ci)
                {
                    previous = ci;
                    Vector3 dir = rot * layer.ClusterDirs[ci];
                    float align = Mathf.Clamp01(Vector3.Dot(dir, lightDir));
                    rim = align * align * align * (st.SunGlowVis * 0.78f + st.MoonVisibility * 0.32f);
                    storm = st.Storminess * 0.24f * (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(ci * 1.9f)));
                    float elev = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
                    mist = (1f - SkyModel.SmoothStep(2.0f, 16.5f, elev)) * horizonBlendMax;
                    emerge = SkyModel.SmoothStep(0.22f, 0.45f, sc);
                    if (sc < 0.45f || layer.Mode == CloudMode.Canopy) backdrop = EvalSkyRGB(st, dir);
                }
                Vector3 normal = layer.Normals[face];
                float key = SkyModel.SmoothStep(-0.35f, 0.58f, Vector3.Dot(normal, localLight));
                float up = SkyModel.SmoothStep(-0.55f, 0.55f, normal.y);
                float shade = key * 0.48f + up * 0.30f - 0.04f + layer.FacetJitter[face];
                for (int i = face; i < face + 3; i++)
                {
                    float h = layer.Heights[i];
                    float t = Mathf.Clamp01(shade + h * 0.28f);
                    if (layer.Mode == CloudMode.Canopy) t = t * 0.78f + 0.04f;
                    var c = t < 0.5f ? SkyModel.RGB.Lerp(st.CloudShade, st.CloudMid, t * 2f)
                                      : SkyModel.RGB.Lerp(st.CloudMid, st.CloudLit, (t - 0.5f) * 2f);
                    c = SkyModel.RGB.Lerp(c, st.CloudRim, Mathf.Clamp01(rim * (0.25f + 0.75f * h) * 0.70f + storm * (1f - up)));
                    if (layer.Mode == CloudMode.Canopy) c = SkyModel.RGB.Lerp(c, backdrop, 0.24f);
                    c = SkyModel.RGB.Lerp(c, st.HorizonMist, mist);
                    if (sc < 0.45f) c = SkyModel.RGB.Lerp(backdrop, c, emerge);
                    layer.Colors[i] = ToLinear(c, 1f);
                }
            }
            layer.Mesh.SetColors(layer.Colors);
        }

        static void FillSunDisc(Mesh m, Color[] cols, Color core, Color edge)
        {
            const int S = 20;
            cols[0] = core;
            for (int i = 0; i < S; i++)
            {
                cols[1 + i] = Color.Lerp(core, edge, 0.35f);
                cols[1 + S + i] = edge;
            }
            m.SetColors(cols);
        }

        static void FillDisc(Mesh m, Color[] cols, Color c)
        {
            for (int i = 0; i < cols.Length; i++) cols[i] = c;
            m.SetColors(cols);
        }

        static void FillGlow(Mesh m, Color[] cols, Color c)
        {
            cols[0] = c;
            const int GS = 24;
            float[] alphas = { 0.48f, 0.14f, 0f };
            for (int r = 0; r < alphas.Length; r++)
            {
                Color rc = new Color(c.r, c.g, c.b, c.a * alphas[r]);
                for (int i = 0; i < GS; i++) cols[1 + r * GS + i] = rc;
            }
            m.SetColors(cols);
        }

        void FillCrescent(Color c)
        {
            for (int i = 0; i < crescentColors.Length; i++) crescentColors[i] = c;
            crescentMesh.SetColors(crescentColors);
        }

        Color ToLinear(SkyModel.RGB rgb, float a)
        {
            if (!linearSpace) return new Color(rgb.R, rgb.G, rgb.B, a);
            return new Color(Mathf.GammaToLinearSpace(rgb.R), Mathf.GammaToLinearSpace(rgb.G), Mathf.GammaToLinearSpace(rgb.B), a);
        }

        static Color ToUnityColor(SkyModel.RGB rgb) => new Color(rgb.R, rgb.G, rgb.B, 1f);
        static SkyModel.RGB FromUnityColor(Color c) => new SkyModel.RGB(c.r, c.g, c.b);
        static Vector3 ToVec3(SkyModel.Vec3 v) => new Vector3(v.X, v.Y, v.Z);
    }

    /// <summary>游戏设置页里的「第一人称：天空」开关，默认开，紧挨着「开镜后坐强度」。沿用原版设置行毛玻璃圆角样式。</summary>
    internal class SkyOption : OptionsProviderBase
    {
        static string L(string zh, string en) => LocalizationManager.CurrentLanguage == SystemLanguage.ChineseSimplified || LocalizationManager.CurrentLanguage == SystemLanguage.ChineseTraditional ? zh : en;

        static bool cached = true;
        static bool loaded;
        internal static bool Enabled
        {
            get
            {
                if (!loaded) { cached = OptionsManager.Load(Sky.OptionKey, 1) != 0; loaded = true; }
                return cached;
            }
        }

        public override string Key => Sky.OptionKey;
        public override string[] GetOptions() => new[] { L("关", "Off"), L("开", "On") };
        public override string GetCurrentOption() => GetOptions()[Enabled ? 1 : 0];
        public override void Set(int index)
        {
            cached = index != 0;
            loaded = true;
            OptionsManager.Save(Key, cached ? 1 : 0);
        }

        const string Row = "FP_Sky";
        static float next;
        static OptionsPanel panel;

        public static void Ensure()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.5f;
            if (panel != null || CharacterMainControl.Main != null && !GameManager.Paused) return;
            panel = FindObjectOfType<OptionsPanel>(true);
            if (panel == null) return;

            var page = panel.transform.Find("ScrollView/Viewport/Content/Common");
            var src = page != null ? page.Find("UI_RunInputMode") : null;
            if (src == null || page.Find(Row) != null) return;

            Name(default);
            LocalizationManager.OnSetLanguage -= Name;
            LocalizationManager.OnSetLanguage += Name;

            var field = typeof(OptionsUIEntry_Dropdown).GetField("provider", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("OptionsUIEntry_Dropdown.provider");

            var box = new GameObject("box");
            box.SetActive(false);
            box.transform.SetParent(page, false);
            var row = Instantiate(src.gameObject, box.transform);
            row.name = Row;
            foreach (var p in row.GetComponents<OptionsProviderBase>()) DestroyImmediate(p);
            field.SetValue(row.GetComponent<OptionsUIEntry_Dropdown>(), row.AddComponent<SkyOption>());
            row.transform.SetParent(page, false);
            var anchor = page.Find("FP_Recoil") ?? src;
            row.transform.SetSiblingIndex(anchor.GetSiblingIndex() + 1);
            Destroy(box);
        }

        static void Name(SystemLanguage _) => LocalizationManager.SetOverrideText("Options_" + Sky.OptionKey, L("第一人称：天空", "First person: sky"));

        public static void Undo()
        {
            LocalizationManager.OnSetLanguage -= Name;
            if (panel != null)
            {
                var r = panel.transform.Find("ScrollView/Viewport/Content/Common/" + Row);
                if (r != null) Destroy(r.gameObject);
            }
            panel = null;
            loaded = false;
        }
    }
}
