using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Duckov.MiniMaps;
using Duckov.Options;
using Duckov.Options.UI;
using Duckov.Scenes;
using Duckov.UI;
using Duckov.Utilities;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace FirstPerson
{
    /// <summary>
    /// 第一人称场景提示管理器（零 FindObjectsOfType + 严格时间预算分帧扫描，单帧扫描耗时 < 1ms）：
    /// 1. 门洞/山洞/地下/跨图通道的空间浮标（只在场景/子场景切换后按 0.35ms/帧预算遍历场景树一次）
    /// 2. 按键互动提示屏内收敛（从 GameplayUIManager/Canvas 根直接缓存活跃 InteractHUD）+ 准星近距注视预提示
    /// 3. 走进命名区域时的单行地名轻提示（读 MultiSceneCore 与 PointsOfInterests 静态表，带滞回与冷却）
    /// 4. 撤离点 3D 范围边界与方向标（仅 60 米内显示；标点指路已标撤离点时不重复；动态撤离点走事件+低频增量探测）
    /// 俯视下直接返回，一律不扫描、不碰 InteractHUD、不画任何内容。
    /// </summary>
    [DefaultExecutionOrder(31000)] // 晚于 InteractHUD (0)、FirstPersonCamera (10000)、Push (29000)
    internal sealed class SceneCues : MonoBehaviour
    {
        internal Func<bool> First;

        // ---- 性能观测（供实机基准测试读取） ----
        internal static float LastScanMaxMs;
        internal static string LastScanWorstStage = "-";
        internal static int ScanSteps;
        internal static float TotalScanMs;
        internal static float FrameUpdateMaxMs;
        internal static void ResetBench() { LastScanMaxMs = 0f; LastScanWorstStage = "-"; ScanSteps = 0; TotalScanMs = 0f; FrameUpdateMaxMs = 0f; }

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const int MaxPortalPills = 4;
        const int MaxExitInView = 2;
        const float ExitCueMaxDistance = 60f;
        const double ScanBudgetMs = 0.30; // 严控单帧扫描时间预算，留足余量确保 < 1.0ms

        static readonly string[] ContractsBoxNames = { "TL_job", "TL_air" };

        // ---- 场景缓存 ----
        sealed class PortalEntry
        {
            public Component Source;
            public Transform AnchorTransform;
            public Vector3 LocalOffset;
            public Collider OwnCollider;
            public InteractableBase Interactable;
            public Func<string> LabelGetter;
            public bool IsWalkIn;
            public CueRules.LosState Los;
            public Vector3 WorldPos => AnchorTransform != null ? AnchorTransform.TransformPoint(LocalOffset) : Vector3.zero;
        }

        sealed class ExitEntry
        {
            public CountDownArea Area;
            public Collider TriggerCol;
            public Vector3 Center;
            public float Radius;
            public bool IsBox;
            public Vector2 BoxHalf;
            public Quaternion BoxRot;
            public Func<string> LabelGetter;
            public ExitRing Visual;
        }

        sealed class PillView
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Image Bg;
            public Image Glyph;
            public TextMeshProUGUI MainText;
            public TextMeshProUGUI SubText;
            public float LastW, LastH;
            public string LastMain, LastSub;
            public float CurrentAlpha;

            public void Hide()
            {
                CurrentAlpha = 0f;
                if (Group != null) Group.alpha = 0f;
                if (Root != null && Root.gameObject.activeSelf) Root.gameObject.SetActive(false);
            }

            public void Layout(string main, string sub, Color glyphColor, Sprite glyphSprite, bool rotateGlyph = false, float glyphDeg = 0f)
            {
                if (main != LastMain || sub != LastSub)
                {
                    LastMain = main;
                    LastSub = sub;
                    MainText.text = main;
                    bool hasSub = !string.IsNullOrEmpty(sub);
                    SubText.gameObject.SetActive(hasSub);
                    if (hasSub) SubText.text = sub;

                    float mw = MainText.GetPreferredValues(main, 520f, 48f).x;
                    float sw = hasSub ? SubText.GetPreferredValues(sub, 200f, 36f).x : 0f;
                    bool isToast = MainText.fontSize >= 25f;
                    float glyphW = glyphSprite != null ? (isToast ? 26f : 30f) : 0f;
                    float padL = isToast ? 22f : (glyphSprite != null ? 15f : 18f);
                    float padR = isToast ? 24f : 16f;
                    float gap = hasSub ? 10f : 0f;
                    float w = Mathf.Clamp(Mathf.Ceil(padL + glyphW + mw + gap + sw + padR), isToast ? 120f : 94f, 480f);
                    float h = isToast ? 48f : 42f;

                    Root.sizeDelta = new Vector2(w, h);
                    LastW = w;
                    LastH = h;

                    float x = padL;
                    if (glyphSprite != null)
                    {
                        Glyph.gameObject.SetActive(true);
                        Glyph.rectTransform.anchorMin = Glyph.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                        Glyph.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                        Glyph.rectTransform.anchoredPosition = new Vector2(x + 9f, 0f);
                        x += glyphW;
                    }
                    else
                    {
                        Glyph.gameObject.SetActive(false);
                    }

                    MainText.rectTransform.anchorMin = MainText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                    MainText.rectTransform.pivot = new Vector2(0f, 0.5f);
                    MainText.rectTransform.anchoredPosition = new Vector2(x, 0.5f);
                    MainText.rectTransform.sizeDelta = new Vector2(Mathf.Min(mw + 8f, w - x - padR - (hasSub ? sw + gap : 0f)), h);

                    if (hasSub)
                    {
                        SubText.rectTransform.anchorMin = SubText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                        SubText.rectTransform.pivot = new Vector2(1f, 0.5f);
                        SubText.rectTransform.anchoredPosition = new Vector2(-padR, 0.5f);
                        SubText.rectTransform.sizeDelta = new Vector2(sw + 6f, h);
                    }
                }

                if (glyphSprite != null)
                {
                    Glyph.sprite = glyphSprite;
                    Glyph.color = glyphColor;
                    Glyph.rectTransform.localRotation = rotateGlyph ? Quaternion.Euler(0f, 0f, glyphDeg) : Quaternion.identity;
                }
            }
        }

        // ---- 3D 撤离区地面双环 + 柔光立柱 + 渐变光幕（共享单材质 + MaterialPropertyBlock，建环 < 0.2ms） ----
        sealed class ExitRing
        {
            static Material sharedMat;
            static readonly int ColorPropId = Shader.PropertyToID("_Color");

            public GameObject Root;
            LineRenderer ring;
            LineRenderer upperRing;
            readonly List<LineRenderer> posts = new List<LineRenderer>(4);
            MeshRenderer veil;
            Mesh veilMesh;
            MaterialPropertyBlock veilMpb;
            float currentAlpha = -1f;

            static Material GetSharedMat()
            {
                if (sharedMat != null) return sharedMat;
                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                sharedMat = new Material(shader) { color = Color.white, hideFlags = HideFlags.HideAndDontSave };
                return sharedMat;
            }

            public static ExitRing Create(Vector3 center, float radius, bool isBox, Vector2 boxHalf, Quaternion boxRot)
            {
                var r = new ExitRing();
                r.Root = new GameObject("FP_ExitRing");
                r.Root.transform.position = center;

                var pts = BuildPerimeter(center, radius, isBox, boxHalf, boxRot, 24);
                var mat = GetSharedMat();

                var lineGo = new GameObject("Ring");
                lineGo.transform.SetParent(r.Root.transform, false);
                var lr = lineGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = true;
                lr.positionCount = pts.Length;
                lr.SetPositions(pts);
                lr.startWidth = lr.endWidth = 0.14f;
                lr.numCornerVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.sharedMaterial = mat;
                r.ring = lr;

                var upGo = new GameObject("UpperRing");
                upGo.transform.SetParent(r.Root.transform, false);
                var ulr = upGo.AddComponent<LineRenderer>();
                ulr.useWorldSpace = true;
                ulr.loop = true;
                ulr.positionCount = pts.Length;
                var upPts = new Vector3[pts.Length];
                for (int i = 0; i < pts.Length; i++) upPts[i] = pts[i] + Vector3.up * 1.15f;
                ulr.SetPositions(upPts);
                ulr.startWidth = ulr.endWidth = 0.075f;
                ulr.numCornerVertices = 2;
                ulr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ulr.receiveShadows = false;
                ulr.sharedMaterial = mat;
                r.upperRing = ulr;

                for (int k = 0; k < 4; k++)
                {
                    int idx = (k * pts.Length) / 4;
                    var pGo = new GameObject("Post_" + k);
                    pGo.transform.SetParent(r.Root.transform, false);
                    var plr = pGo.AddComponent<LineRenderer>();
                    plr.useWorldSpace = true;
                    plr.positionCount = 2;
                    plr.SetPosition(0, pts[idx]);
                    plr.SetPosition(1, pts[idx] + Vector3.up * 2.6f);
                    plr.startWidth = 0.09f;
                    plr.endWidth = 0.02f;
                    plr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    plr.receiveShadows = false;
                    plr.sharedMaterial = mat;
                    r.posts.Add(plr);
                }

                var veilGo = new GameObject("Veil");
                veilGo.transform.SetParent(r.Root.transform, false);
                var mf = veilGo.AddComponent<MeshFilter>();
                var mr = veilGo.AddComponent<MeshRenderer>();
                r.veilMesh = BuildVeilMesh(r.Root.transform, pts, 2.9f);
                mf.sharedMesh = r.veilMesh;
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                r.veil = mr;
                r.veilMpb = new MaterialPropertyBlock();

                r.SetAlpha(0f, false);
                return r;
            }

            static Vector3[] BuildPerimeter(Vector3 center, float radius, bool isBox, Vector2 half, Quaternion rot, int count)
            {
                var pts = new Vector3[count];
                int groundMask = GameplayDataSettings.Layers.groundLayerMask;
                if (groundMask == 0) groundMask = 1;

                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)count;
                    Vector3 world;
                    if (isBox)
                    {
                        float hx = Mathf.Max(1.2f, half.x), hz = Mathf.Max(1.2f, half.y);
                        float seg = t * 4f;
                        int edge = Mathf.FloorToInt(seg) % 4;
                        float u = (seg - Mathf.Floor(seg)) * 2f - 1f;
                        Vector3 local = edge switch
                        {
                            0 => new Vector3(u * hx, 0f, hz),
                            1 => new Vector3(hx, 0f, -u * hz),
                            2 => new Vector3(-u * hx, 0f, -hz),
                            _ => new Vector3(-hx, 0f, u * hz)
                        };
                        world = center + rot * local;
                    }
                    else
                    {
                        float ang = t * Mathf.PI * 2f;
                        float rad = Mathf.Max(1.5f, radius);
                        world = center + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                    }

                    if (Physics.Raycast(new Vector3(world.x, center.y + 4f, world.z), Vector3.down, out var hit, 12f, groundMask, QueryTriggerInteraction.Ignore))
                        world.y = hit.point.y + 0.06f;
                    else
                        world.y = center.y + 0.08f;

                    pts[i] = world;
                }
                return pts;
            }

            static Mesh BuildVeilMesh(Transform root, Vector3[] worldPts, float height)
            {
                int n = worldPts.Length;
                var verts = new Vector3[(n + 1) * 2];
                var cols = new Color[(n + 1) * 2];
                var tris = new int[n * 12];

                for (int i = 0; i <= n; i++)
                {
                    Vector3 p = root.InverseTransformPoint(worldPts[i % n]);
                    verts[i * 2] = p;
                    verts[i * 2 + 1] = p + Vector3.up * height;
                    cols[i * 2] = new Color(1f, 1f, 1f, 1f);
                    cols[i * 2 + 1] = new Color(1f, 1f, 1f, 0f);
                }
                int k = 0;
                for (int i = 0; i < n; i++)
                {
                    int b0 = i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                    tris[k++] = b0; tris[k++] = t0; tris[k++] = b1;
                    tris[k++] = b1; tris[k++] = t0; tris[k++] = t1;
                    tris[k++] = b0; tris[k++] = b1; tris[k++] = t0;
                    tris[k++] = b1; tris[k++] = t1; tris[k++] = t0;
                }
                var m = new Mesh { name = "FP_ExitVeil", hideFlags = HideFlags.HideAndDontSave };
                m.vertices = verts;
                m.colors = cols;
                m.triangles = tris;
                m.RecalculateBounds();
                return m;
            }

            public void SetAlpha(float a, bool inside)
            {
                bool on = a > 0.01f;
                if (Root != null && Root.activeSelf != on) Root.SetActive(on);
                if (!on) { currentAlpha = 0f; return; }
                float pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * (inside ? 3.2f : 1.7f));
                float eff = a * pulse;
                if (Mathf.Abs(eff - currentAlpha) < 0.01f) return;
                currentAlpha = eff;
                var c = CueGlass.ExitGreen;
                var lineCol = new Color(c.r, c.g, c.b, Mathf.Clamp01(eff * (inside ? 0.94f : 0.86f)));
                var upCol = new Color(c.r, c.g, c.b, Mathf.Clamp01(eff * (inside ? 0.68f : 0.50f)));
                var postBot = new Color(c.r, c.g, c.b, Mathf.Clamp01(eff * (inside ? 0.85f : 0.70f)));
                var postTop = new Color(c.r, c.g, c.b, 0f);
                var veilCol = new Color(c.r, c.g, c.b, Mathf.Clamp01(eff * (inside ? 0.44f : 0.34f)));
                ring.startColor = ring.endColor = lineCol;
                if (upperRing != null) upperRing.startColor = upperRing.endColor = upCol;
                for (int i = 0; i < posts.Count; i++)
                {
                    var p = posts[i];
                    if (p != null) { p.startColor = postBot; p.endColor = postTop; }
                }
                if (veil != null && veilMpb != null)
                {
                    veilMpb.SetColor(ColorPropId, veilCol);
                    veil.SetPropertyBlock(veilMpb);
                }
            }

            public void Dispose()
            {
                if (veilMesh != null) Destroy(veilMesh);
                veilMesh = null;
                if (Root != null) Destroy(Root);
                Root = null;
            }
        }

        // ---- UI 节点 ----
        Canvas canvas;
        RectTransform canvasRect;
        CanvasGroup rootGroup;
        readonly List<PillView> portalPills = new List<PillView>();
        readonly List<PillView> exitPills = new List<PillView>();
        PillView exitEdgePill;
        PillView aimPill;
        PillView areaToast;

        // ---- 时间预算分帧场景树扫描状态机（零 FindObjectsOfType，只在换图/换子场景后跑一次） ----
        string scannedSceneKey = "";
        int scannedHandle = -1;
        string scanSubId = "";
        string scanSceneDisplay = "";
        string scanGenericInteract = "";
        bool scanSubChanged;
        int scanStage = -1; // -1=空闲, 0=收集基础地名并入队根物体, 1=时间预算遍历场景树, 2=逐帧建撤离环

        readonly List<GameObject> rootBuf = new List<GameObject>(256);
        readonly List<GameObject> ddolRootBuf = new List<GameObject>(64);
        readonly List<MonoBehaviour> mbBuf = new List<MonoBehaviour>(8);
        readonly Stack<(Transform t, int childIdx, bool exitOnly)> walkStack = new Stack<(Transform, int, bool)>(512);
        readonly Stack<Transform> dynWalkStack = new Stack<Transform>(64);
        bool dynWalkLookForTp;

        readonly List<CueRules.AreaSpot> buildingAreas = new List<CueRules.AreaSpot>(32);
        readonly List<CountDownArea> dormantExits = new List<CountDownArea>(16);
        readonly Queue<CountDownArea> pendingExits = new Queue<CountDownArea>();
        readonly HashSet<int> seenDynChildIds = new HashSet<int>();
        readonly HashSet<int> probedPoiIds = new HashSet<int>();
        readonly Queue<Vector3> pendingPoiProbes = new Queue<Vector3>();
        readonly Collider[] overlapBuf = new Collider[24];

        float lateSimpleTpCheckAt = -1f; // 开局 2.5 秒后仅查一次动态刷出来的 SimpleTeleporter
        float nextExitPoll;              // 中途出现的限时/动态撤离点低频检查（6 秒一次，零 FindObjectsOfType）

        readonly List<PortalEntry> portals = new List<PortalEntry>();
        readonly List<ExitEntry> exits = new List<ExitEntry>();
        CueRules.AreaSpot[] areaSpots = Array.Empty<CueRules.AreaSpot>();
        readonly CueRules.AreaTracker areaTracker = new CueRules.AreaTracker();

        // 反射字段缓存（一次性解析）
        static FieldInfo slpSceneField, slpLocField, slpUseLocField, mstpTrigField, invTargetField;
        static bool coreFieldsReady;

        // 标点指路（DuckovPinGuide）反射缓存
        static bool pinTypesSearched;
        static Type pinModType, pinTrackType;
        static FieldInfo pinNavField, pinTargetsField, pinPoolField, pinHudRootField, pinTrackExitField, pinTrackExitSceneField;
        MonoBehaviour pinGuideMod;
        float nextPinModLookup;
        readonly List<Vector3> pinnedExitPositions = new List<Vector3>();

        // 地名轻提示状态
        string toastText;
        float toastStart = -999f;
        const float ToastFadeIn = 0.32f, ToastHold = 2.75f, ToastFadeOut = 0.55f;

        // InteractHUD 缓存（从 GameplayUIManager/Canvas 根直找并记住，没找到隔数秒再试）
        InteractHUD cachedInteractHud;
        float nextInteractHudLookup;
        InteractableBase lastInteractMaster;
        Vector2 smoothInteractScreen;
        bool hasSmoothInteract;

        // 外部模组 Canvas 缓存（从 DontDestroyOnLoad 根直找并记住，零 FindObjectsOfType）
        Canvas contractsCanvas;
        float nextContractsLookup;
        readonly List<Canvas> pinGuideCanvases = new List<Canvas>();
        float nextPinCanvasLookup;
        int lastPoiCount = -1;

        readonly List<CueRules.RectBox> obstacles = new List<CueRules.RectBox>();
        readonly Vector3[] cornersBuf = new Vector3[4];
        readonly RaycastHit[] rayBuf = new RaycastHit[16];
        readonly RaycastHit[] sphereBuf = new RaycastHit[12];
        bool wasActive;
        int interactLayerMask = -1;
        int wallLayerMask = -1;
        readonly Stopwatch sw = new Stopwatch();
        readonly Stopwatch frameSw = new Stopwatch();

        void OnEnable()
        {
            LocalizationManager.OnSetLanguage += OnLanguageChanged;
            PointsOfInterests.OnPointRegistered += OnPoiRegistered;
        }

        void OnDisable()
        {
            LocalizationManager.OnSetLanguage -= OnLanguageChanged;
            PointsOfInterests.OnPointRegistered -= OnPoiRegistered;
            ClearExits();
            if (canvas != null) Destroy(canvas.gameObject);
            canvas = null;
            canvasRect = null;
            rootGroup = null;
            portalPills.Clear();
            exitPills.Clear();
            exitEdgePill = null;
            aimPill = null;
            areaToast = null;
            wasActive = false;
            scanStage = -1;
            walkStack.Clear();
            dynWalkStack.Clear();
            hudWalkStack.Clear();
            hudSearching = false;
            pendingExits.Clear();
            pendingPoiProbes.Clear();
        }

        void OnPoiRegistered(MonoBehaviour poi)
        {
            if (!wasActive || poi == null) return;
            if (poi is SimplePointOfInterest sp && sp != null && !string.IsNullOrWhiteSpace(sp.DisplayName))
            {
                int id = sp.GetInstanceID();
                if (probedPoiIds.Add(id))
                    pendingPoiProbes.Enqueue(sp.transform.position);
            }
        }

        void OnLanguageChanged(SystemLanguage _)
        {
            scannedSceneKey = "";
            foreach (var p in portalPills) p.LastMain = null;
            foreach (var p in exitPills) p.LastMain = null;
            if (exitEdgePill != null) exitEdgePill.LastMain = null;
            if (aimPill != null) aimPill.LastMain = null;
            if (areaToast != null) areaToast.LastMain = null;
        }

        static void EnsureCoreFields()
        {
            if (coreFieldsReady) return;
            coreFieldsReady = true;
            slpSceneField = typeof(SceneLoaderProxy).GetField("sceneID", Any);
            slpLocField = typeof(SceneLoaderProxy).GetField("location", Any);
            slpUseLocField = typeof(SceneLoaderProxy).GetField("useLocation", Any);
            mstpTrigField = typeof(MultiSceneTeleporter).GetField("teleportOnTriggerEnter", Any);
            #pragma warning disable CS0612
            invTargetField = typeof(InvisibleTeleporter).GetField("target", Any);
            #pragma warning restore CS0612
        }

        static void EnsurePinGuideReflection()
        {
            if (pinTypesSearched) return;
            pinTypesSearched = true;
            try
            {
                var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "DuckovPinGuide");
                if (asm == null) return;
                pinModType = asm.GetType("DuckovPinGuide.ModBehaviour");
                pinTrackType = asm.GetType("DuckovPinGuide.Tracking");
                if (pinModType != null)
                {
                    pinNavField = pinModType.GetField("navigation", Any);
                    pinTargetsField = pinModType.GetField("targets", Any);
                    pinPoolField = pinModType.GetField("pool", Any);
                    var hudType = asm.GetType("DuckovPinGuide.PinHud");
                    if (hudType != null) pinHudRootField = hudType.GetField("root", Any);
                }
                if (pinTrackType != null)
                {
                    pinTrackExitField = pinTrackType.GetField("exit", Any);
                    pinTrackExitSceneField = pinTrackType.GetField("exitScene", Any);
                }
            }
            catch { }
        }

        void EnsureUi()
        {
            if (canvas != null) return;
            portalPills.Clear();
            exitPills.Clear();
            CueGlass.Borrow();
            canvas = CueGlass.MakeCanvas("FirstPerson_SceneCues", 12);
            DontDestroyOnLoad(canvas.gameObject);
            canvasRect = (RectTransform)canvas.transform;
            rootGroup = canvas.GetComponent<CanvasGroup>();
            rootGroup.alpha = 0f;

            for (int i = 0; i < MaxPortalPills; i++)
                portalPills.Add(MakePill("Portal_" + i, 12, 22f, 18f, 22f));

            for (int i = 0; i < MaxExitInView; i++)
                exitPills.Add(MakePill("Exit_" + i, 12, 22f, 18f, 18f));

            exitEdgePill = MakePill("ExitEdge", 14, 21f, 18f, 24f);
            aimPill = MakePill("AimFocus", 12, 21f, 18f, 16f);
            areaToast = MakePill("AreaToast", 18, 26f, 18f, 16f);
        }

        PillView MakePill(string name, int radius, float mainSize, float subSize, float glyphSize = 18f)
        {
            var bg = CueGlass.GlassPanel(name, canvas.transform, radius, 0.82f);
            var root = bg.rectTransform;
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            var cg = root.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            var glyph = CueGlass.Icon("glyph", root, CueGlass.Dot, CueGlass.TextMain, glyphSize);
            var main = CueGlass.Label("main", root, mainSize, CueGlass.TextMain, TextAlignmentOptions.Left, true);
            var sub = CueGlass.Label("sub", root, subSize, CueGlass.TextSub, TextAlignmentOptions.Right, false);

            var pv = new PillView { Root = root, Group = cg, Bg = bg, Glyph = glyph, MainText = main, SubText = sub };
            pv.Hide();
            return pv;
        }

        void SetVisible(bool on)
        {
            if (rootGroup != null) rootGroup.alpha = on ? 1f : 0f;
            if (!on)
            {
                foreach (var p in portalPills) p.Hide();
                foreach (var p in exitPills) p.Hide();
                exitEdgePill?.Hide();
                aimPill?.Hide();
                areaToast?.Hide();
                foreach (var ex in exits) ex.Visual?.SetAlpha(0f, false);
                hasSmoothInteract = false;
                lastInteractMaster = null;
                hasSmoothEdge = false;
            }
        }

        void RecordScan(string stageName)
        {
            sw.Stop();
            float ms = (float)sw.Elapsed.TotalMilliseconds;
            ScanSteps++;
            TotalScanMs += ms;
            if (ms > LastScanMaxMs)
            {
                LastScanMaxMs = ms;
                LastScanWorstStage = stageName;
            }
        }

        void LateUpdate()
        {
            // 俯视或开关关闭时直接返回，一律不扫描、不占帧时间
            bool shouldRun =
                First != null && First() &&
                SceneCuesOption.Enabled &&
                !SceneLoader.IsSceneLoading &&
                !GameManager.Paused &&
                Duckov.UI.View.ActiveView == null;

            CharacterMainControl main = shouldRun ? CharacterMainControl.Main : null;
            Camera cam = shouldRun ? Camera.main : null;
            if (!shouldRun || main == null || cam == null || (main.Health != null && main.Health.IsDead))
            {
                if (wasActive)
                {
                    SetVisible(false);
                    wasActive = false;
                }
                return;
            }

            frameSw.Restart();
            EnsureUi();
            EnsureCoreFields();
            EnsurePinGuideReflection();

            if (!wasActive)
            {
                wasActive = true;
                if (rootGroup != null) rootGroup.alpha = 1f;
            }

            if (interactLayerMask < 0)
            {
                int il = LayerMask.NameToLayer("Interactable");
                interactLayerMask = il >= 0 ? (1 << il) : ~0;
                int ignore = LayerMask.GetMask("Character", "DamageReceiver", "HeadCollider", "Interactable", "VisualOcclusion", "Ignore Raycast", "UI");
                wallLayerMask = ~ignore;
            }

            StepSceneScan();
            CollectObstacles();

            var activeInteractMaster = UpdateInteractHudAndAim(main, cam);
            UpdatePortals(main, cam, activeInteractMaster);
            UpdateAreaToast(main);
            UpdateExits(main, cam);

            frameSw.Stop();
            float fms = (float)frameSw.Elapsed.TotalMilliseconds;
            if (fms > FrameUpdateMaxMs) FrameUpdateMaxMs = fms;
        }

        // ---- 1. 时间预算分帧场景树遍历（零 FindObjectsOfType，单帧严控 < 0.5ms） ----

        static bool LooksLikeExitContainer(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("exit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("evac", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("extract", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("countdown", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void StepSceneScan()
        {
            string mainId = "";
            string subId = "";
            try { mainId = MultiSceneCore.MainSceneID ?? ""; } catch { }
            try { subId = MultiSceneCore.ActiveSubSceneID ?? ""; } catch { }
            int handle = SceneManager.GetActiveScene().handle;

            if (handle != scannedHandle || mainId != scannedSceneKey || subId != scanSubId)
            {
                scanSubChanged = !string.IsNullOrEmpty(scannedSceneKey) && !string.IsNullOrEmpty(subId);
                scannedHandle = handle;
                scannedSceneKey = mainId;
                scanSubId = subId;
                scanSceneDisplay = ResolveSceneDisplay(subId);
                if (string.IsNullOrEmpty(scanSceneDisplay) && MultiSceneCore.Instance != null)
                    scanSceneDisplay = MultiSceneCore.Instance.DisplayName;
                scanGenericInteract = "UI_Interact".ToPlainText();

                portals.Clear();
                ClearExits();
                dormantExits.Clear();
                seenDynChildIds.Clear();
                probedPoiIds.Clear();
                pendingPoiProbes.Clear();
                walkStack.Clear();
                dynWalkStack.Clear();
                buildingAreas.Clear();

                scanStage = 0;
                lateSimpleTpCheckAt = Time.unscaledTime + 2.5f;
                nextExitPoll = Time.unscaledTime + 6.0f;
            }

            // 正在执行一次性分帧扫描：每帧推进一小步，严格在 ScanBudgetMs (0.35ms) 内收手
            if (scanStage >= 0)
            {
                RunOneScanStage();
                return;
            }

            // 动态队列（补查 SimpleTeleporter 或新刷出的动态撤离点子树）：同样严格时间预算
            if (dynWalkStack.Count > 0)
            {
                sw.Restart();
                StepDynamicWalk();
                RecordScan(dynWalkLookForTp ? "LateSimpleTpWalk" : "DynExitWalk");
                return;
            }

            // 若有排队待建的撤离点光环，每帧建 1 个（共享单材质，< 0.2ms）
            if (pendingExits.Count > 0)
            {
                sw.Restart();
                BuildOnePendingExit();
                RecordScan("BuildExitRing");
                return;
            }

            // 新注册的 POI 事件探针：用局部球形重叠探测附近 CountDownArea（~0.02ms）
            if (pendingPoiProbes.Count > 0)
            {
                sw.Restart();
                int budget = 2;
                while (pendingPoiProbes.Count > 0 && budget-- > 0)
                    ProbeExitNear(pendingPoiProbes.Dequeue());
                RecordScan("ProbePoiExit");
                return;
            }

            // 开局 2.5 秒后仅补查一次动态刷出来的 SimpleTeleporter（如 SimpleTeleporterSpawner）
            if (lateSimpleTpCheckAt > 0f && Time.unscaledTime >= lateSimpleTpCheckAt)
            {
                lateSimpleTpCheckAt = -1f;
                sw.Restart();
                EnqueueDynamicContainerChildren(lookForTeleporters: true);
                StepDynamicWalk();
                RecordScan("LateSimpleTp");
                return;
            }

            // 中途可能动态刷新的撤离点（定时撤离点、悬赏改道撤离点）：低频增量检查（6 秒一次，零 FindObjectsOfType）
            if (Time.unscaledTime >= nextExitPoll)
            {
                nextExitPoll = Time.unscaledTime + 6.0f;
                sw.Restart();
                PollDynamicExits();
                RecordScan("PollExits");
            }
        }

        void RunOneScanStage()
        {
            sw.Restart();
            switch (scanStage)
            {
                case 0:
                    CollectBaseAreas(scanSubId, buildingAreas);
                    SeedSceneWalk();
                    scanStage = 1;
                    RecordScan("Stage0_Seed");
                    break;

                case 1:
                    int processed = 0;
                    while (walkStack.Count > 0)
                    {
                        var (t, childIdx, exitOnly) = walkStack.Pop();
                        if (t == null) continue;
                        bool active = t.gameObject.activeInHierarchy;

                        // childIdx == -2 表示首次访问该节点（先查组件，再分片压入子节点）
                        if (childIdx == -2)
                        {
                            if (exitOnly || !active)
                            {
                                t.GetComponents(mbBuf);
                                for (int i = 0; i < mbBuf.Count; i++)
                                {
                                    if (mbBuf[i] is CountDownArea cd && !dormantExits.Contains(cd))
                                        dormantExits.Add(cd);
                                }
                            }
                            else
                            {
                                t.GetComponents(mbBuf);
                                bool didHeavy = false;
                                for (int i = 0; i < mbBuf.Count; i++)
                                {
                                    var c = mbBuf[i];
                                    if (c == null) continue;
                                    if (c is MultiSceneTeleporter mstp) { AddMultiSceneTeleporter(mstp, scanSceneDisplay, scanGenericInteract); didHeavy = true; }
                                    else if (c is SimpleTeleporter stp) { AddSimpleTeleporter(stp, scanSceneDisplay, scanGenericInteract); didHeavy = true; }
                                    else if (c is SceneLoaderProxy slp) { AddSceneLoaderProxy(slp, scanSceneDisplay, scanGenericInteract); didHeavy = true; }
                                    #pragma warning disable CS0612
                                    else if (c is InvisibleTeleporter inv) { AddInvisibleTeleporter(inv, scanSceneDisplay, scanGenericInteract); didHeavy = true; }
                                    #pragma warning restore CS0612
                                    else if (c is OnTriggerEnterEvent ev) { InspectTriggerEvent(ev, scanSceneDisplay, scanGenericInteract); didHeavy = true; }
                                    else if (c is CountDownArea cd)
                                    {
                                        if (cd.enabled) EnqueueExitIfNew(cd);
                                        else if (!dormantExits.Contains(cd)) dormantExits.Add(cd);
                                    }
                                    else if (c is ShowLocationInMap sl && !string.IsNullOrWhiteSpace(sl.DisplayNameRaw))
                                    {
                                        string disp = sl.DisplayNameRaw;
                                        try { disp = sl.DisplayNameRaw.ToPlainText(); } catch { }
                                        TryAddAreaSpot(buildingAreas, "sl:" + sl.name, disp, sl.transform.position, 0f);
                                    }
                                }
                                if (didHeavy && sw.Elapsed.TotalMilliseconds >= ScanBudgetMs)
                                {
                                    int nextIdx = t.childCount - 1;
                                    if (nextIdx >= 0) walkStack.Push((t, nextIdx, false));
                                    break;
                                }
                            }
                            childIdx = t.childCount - 1;
                        }

                        // 分片压入子节点：即使单个父容器有数千子物体，也严格按时间预算切帧，绝不卡顿
                        int pushed = 0;
                        bool effExitOnly = exitOnly || !active;
                        while (childIdx >= 0)
                        {
                            var ch = t.GetChild(childIdx--);
                            if (effExitOnly)
                                walkStack.Push((ch, -2, true));
                            else if (ch.gameObject.activeSelf)
                                walkStack.Push((ch, -2, false));
                            else if (LooksLikeExitContainer(ch.name))
                                walkStack.Push((ch, -2, true));

                            pushed++;
                            if ((pushed & 15) == 0 && sw.Elapsed.TotalMilliseconds >= ScanBudgetMs)
                            {
                                if (childIdx >= 0) walkStack.Push((t, childIdx, effExitOnly));
                                goto DoneWalkStep;
                            }
                        }

                        processed++;
                        if ((processed & 3) == 0 && sw.Elapsed.TotalMilliseconds >= ScanBudgetMs)
                            break;
                    }
                DoneWalkStep:

                    if (walkStack.Count == 0)
                    {
                        areaSpots = buildingAreas.ToArray();
                        CueRules.ComputeRadii(areaSpots);
                        ApplySubSceneToast();
                        SnapshotDynamicContainerChildren();
                        scanStage = pendingExits.Count > 0 ? 2 : -1;
                    }
                    RecordScan("Stage1_WalkTree");
                    break;

                case 2:
                    BuildOnePendingExit();
                    if (pendingExits.Count == 0) scanStage = -1;
                    RecordScan("Stage2_BuildExitRing");
                    break;

                default:
                    scanStage = -1;
                    sw.Stop();
                    break;
            }
        }

        void SeedSceneWalk()
        {
            walkStack.Clear();
            int h1 = -1, h2 = -1;
            void AddScene(Scene s)
            {
                if (!s.IsValid() || !s.isLoaded) return;
                if (s.handle == h1 || s.handle == h2) return;
                if (h1 < 0) h1 = s.handle; else if (h2 < 0) h2 = s.handle;
                rootBuf.Clear();
                s.GetRootGameObjects(rootBuf);
                for (int i = rootBuf.Count - 1; i >= 0; i--)
                {
                    var go = rootBuf[i];
                    if (go == null) continue;
                    if (go.activeSelf) walkStack.Push((go.transform, -2, false));
                    else if (LooksLikeExitContainer(go.name)) walkStack.Push((go.transform, -2, true));
                }
            }

            // 栈为 LIFO：后压入 MainScene（体量小且挂着 SetActiveWithSceneParent 动态撤离点），开局前几帧就能扫出撤离点
            if (MultiSceneCore.ActiveSubScene.HasValue) AddScene(MultiSceneCore.ActiveSubScene.Value);
            AddScene(SceneManager.GetActiveScene());
            if (MultiSceneCore.MainScene.HasValue) AddScene(MultiSceneCore.MainScene.Value);
        }

        Transform GetActiveDynamicContainer()
        {
            var msc = MultiSceneCore.Instance;
            if (msc == null) return null;
            int idx = MultiSceneCore.ActiveSubScene.HasValue
                ? MultiSceneCore.ActiveSubScene.Value.buildIndex
                : SceneManager.GetActiveScene().buildIndex;
            if (idx < 0) return null;
            try { return msc.GetSetActiveWithSceneParent(idx); } catch { return null; }
        }

        void SnapshotDynamicContainerChildren()
        {
            var parent = GetActiveDynamicContainer();
            if (parent == null) return;
            for (int i = 0; i < parent.childCount; i++)
                seenDynChildIds.Add(parent.GetChild(i).GetInstanceID());
        }

        void EnqueueDynamicContainerChildren(bool lookForTeleporters)
        {
            dynWalkLookForTp = lookForTeleporters;
            var parent = GetActiveDynamicContainer();
            if (parent != null)
            {
                for (int i = parent.childCount - 1; i >= 0; i--)
                {
                    var ch = parent.GetChild(i);
                    if (ch == null || !ch.gameObject.activeSelf) continue;
                    if (seenDynChildIds.Add(ch.GetInstanceID()))
                        dynWalkStack.Push(ch);
                }
            }
            // SimpleTeleporterSpawner 也可能直接生成在当前活跃场景根部
            if (lookForTeleporters)
            {
                var s = MultiSceneCore.ActiveSubScene.HasValue ? MultiSceneCore.ActiveSubScene.Value : SceneManager.GetActiveScene();
                if (s.IsValid() && s.isLoaded)
                {
                    rootBuf.Clear();
                    s.GetRootGameObjects(rootBuf);
                    for (int i = rootBuf.Count - 1; i >= 0; i--)
                    {
                        var go = rootBuf[i];
                        if (go == null || !go.activeSelf) continue;
                        if (go.name.IndexOf("teleport", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            seenDynChildIds.Add(go.transform.GetInstanceID()))
                            dynWalkStack.Push(go.transform);
                    }
                }
            }
        }

        void StepDynamicWalk()
        {
            int processed = 0;
            while (dynWalkStack.Count > 0)
            {
                var t = dynWalkStack.Pop();
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                int cc = t.childCount;
                for (int i = cc - 1; i >= 0; i--)
                {
                    var ch = t.GetChild(i);
                    if (ch.gameObject.activeSelf) dynWalkStack.Push(ch);
                }

                t.GetComponents(mbBuf);
                for (int i = 0; i < mbBuf.Count; i++)
                {
                    var c = mbBuf[i];
                    if (c is CountDownArea cd)
                    {
                        if (cd.enabled) EnqueueExitIfNew(cd);
                        else if (!dormantExits.Contains(cd)) dormantExits.Add(cd);
                    }
                    else if (dynWalkLookForTp && c is SimpleTeleporter stp)
                    {
                        AddSimpleTeleporter(stp, scanSceneDisplay, scanGenericInteract);
                    }
                }

                processed++;
                if ((processed & 3) == 0 && sw.Elapsed.TotalMilliseconds >= ScanBudgetMs)
                    break;
            }
        }

        void ApplySubSceneToast()
        {
            if (scanSubChanged && MultiSceneCore.Instance != null)
            {
                var sub = MultiSceneCore.Instance.SubScenes?.FirstOrDefault(s => s != null && s.sceneID == scanSubId);
                if (sub != null && sub.IsInDoor && !string.IsNullOrWhiteSpace(sub.DisplayName))
                {
                    if (areaTracker.TryEnterSubScene(scanSubId, sub.DisplayName, Time.unscaledTime, out var tn))
                        TriggerToast(tn);
                    return;
                }
            }
            areaTracker.ResetForScene();
        }

        static string ResolveSceneDisplay(string sceneId)
        {
            if (string.IsNullOrEmpty(sceneId)) return "";
            try
            {
                var info = SceneInfoCollection.GetSceneInfo(sceneId);
                if (info != null && !string.IsNullOrWhiteSpace(info.DisplayName))
                    return info.DisplayName;
            }
            catch { }
            return "";
        }

        string ResolveLocationDisplay(string sceneId, string locName)
        {
            if (string.IsNullOrEmpty(locName) || MultiSceneCore.Instance == null) return "";
            var sub = MultiSceneCore.Instance.SubScenes?.FirstOrDefault(s => s != null && s.sceneID == sceneId);
            if (sub?.cachedLocations == null) return "";
            var loc = sub.cachedLocations.FirstOrDefault(l => l != null && l.path == locName);
            if (loc != null && !string.IsNullOrWhiteSpace(loc.DisplayNameRaw))
            {
                try { return loc.DisplayNameRaw.ToPlainText(); } catch { return loc.DisplayName; }
            }
            return "";
        }

        string NearestAreaName(Vector3 pos, float maxDist)
        {
            string best = "";
            float bestD = maxDist;
            for (int i = 0; i < areaSpots.Length; i++)
            {
                float d = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(areaSpots[i].X, areaSpots[i].Z));
                if (d < bestD) { bestD = d; best = areaSpots[i].Name; }
            }
            return best;
        }

        void AddPortalUnique(PortalEntry cand)
        {
            if (cand.AnchorTransform == null) return;
            Vector3 p = cand.WorldPos;
            for (int i = 0; i < portals.Count; i++)
            {
                if (Vector3.Distance(portals[i].WorldPos, p) < 1.8f)
                {
                    if (portals[i].Interactable == null && cand.Interactable != null)
                        portals[i] = cand;
                    return;
                }
            }
            portals.Add(cand);
        }

        static Vector3 ComputePortalOffset(Transform t, Collider col)
        {
            Vector3 p = t.position;
            float baseY = p.y;
            int groundMask = GameplayDataSettings.Layers.groundLayerMask;
            if (groundMask != 0 && Physics.Raycast(new Vector3(p.x, p.y + 4.5f, p.z), Vector3.down, out var gh, 10f, groundMask, QueryTriggerInteraction.Ignore))
                baseY = Mathf.Max(baseY, gh.point.y);
            if (col != null)
            {
                var b = col.bounds;
                float y = Mathf.Clamp(Mathf.Max(baseY + 1.45f, b.center.y + 0.65f), baseY + 1.25f, baseY + 2.25f);
                return t.InverseTransformPoint(new Vector3(b.center.x, y, b.center.z));
            }
            return t.InverseTransformPoint(new Vector3(p.x, baseY + 1.55f, p.z));
        }

        void AddMultiSceneTeleporter(MultiSceneTeleporter tp, string currentSceneDisplay, string genericInteract)
        {
            var col = tp.interactCollider != null ? tp.interactCollider : tp.GetComponentInChildren<Collider>();
            bool walkIn = false;
            try { if (mstpTrigField != null) walkIn = (bool)mstpTrigField.GetValue(tp); } catch { }
            var captured = tp;
            AddPortalUnique(new PortalEntry
            {
                Source = tp,
                AnchorTransform = tp.transform,
                LocalOffset = ComputePortalOffset(tp.transform, col),
                OwnCollider = col,
                Interactable = tp,
                IsWalkIn = walkIn,
                LabelGetter = () =>
                {
                    string tLoc = captured.Target.DisplayName;
                    if (string.IsNullOrWhiteSpace(tLoc))
                        tLoc = ResolveLocationDisplay(captured.Target.SceneID, captured.Target.LocationName);
                    string tScene = ResolveSceneDisplay(captured.Target.SceneID);
                    string iName = captured.overrideInteractName ? captured.GetInteractName() : "";
                    return CueRules.PickPortalLabel(tLoc, tScene, currentSceneDisplay, iName, genericInteract, CueGlass.L("入口", "Entrance"));
                }
            });
        }

        void AddSimpleTeleporter(SimpleTeleporter tp, string currentSceneDisplay, string genericInteract)
        {
            var col = tp.interactCollider != null ? tp.interactCollider : tp.GetComponentInChildren<Collider>();
            var captured = tp;
            AddPortalUnique(new PortalEntry
            {
                Source = tp,
                AnchorTransform = tp.transform,
                LocalOffset = ComputePortalOffset(tp.transform, col),
                OwnCollider = col,
                Interactable = tp,
                IsWalkIn = false,
                LabelGetter = () =>
                {
                    string dest = captured.target != null ? NearestAreaName(captured.target.position, 18f) : "";
                    string iName = captured.overrideInteractName ? captured.GetInteractName() : "";
                    return CueRules.PickPortalLabel(dest, "", currentSceneDisplay, iName, genericInteract, CueGlass.L("入口", "Entrance"));
                }
            });
        }

        #pragma warning disable CS0612
        void AddInvisibleTeleporter(InvisibleTeleporter tp, string currentSceneDisplay, string genericInteract)
        {
            var col = tp.GetComponentInChildren<Collider>();
            var captured = tp;
            AddPortalUnique(new PortalEntry
            {
                Source = tp,
                AnchorTransform = tp.transform,
                LocalOffset = ComputePortalOffset(tp.transform, col),
                OwnCollider = col,
                IsWalkIn = true,
                LabelGetter = () =>
                {
                    string dest = "";
                    try
                    {
                        var tf = invTargetField?.GetValue(captured) as Transform;
                        if (tf != null) dest = NearestAreaName(tf.position, 18f);
                    }
                    catch { }
                    return CueRules.PickPortalLabel(dest, "", currentSceneDisplay, "", genericInteract, CueGlass.L("入口", "Entrance"));
                }
            });
        }
        #pragma warning restore CS0612

        void AddSceneLoaderProxy(SceneLoaderProxy slp, string currentSceneDisplay, string genericInteract)
        {
            if (slp.GetComponentInParent<CountDownArea>() != null || slp.GetComponentInChildren<CountDownArea>() != null) return;
            var ib = slp.GetComponent<InteractableBase>() ?? slp.GetComponentInParent<InteractableBase>() ?? slp.GetComponentInChildren<InteractableBase>();
            var col = (ib != null ? ib.interactCollider : null) ?? slp.GetComponentInChildren<Collider>() ?? slp.GetComponentInParent<Collider>();
            var anchorT = ib != null ? ib.transform : slp.transform;
            var captured = slp;
            AddPortalUnique(new PortalEntry
            {
                Source = slp,
                AnchorTransform = anchorT,
                LocalOffset = ComputePortalOffset(anchorT, col),
                OwnCollider = col,
                Interactable = ib,
                IsWalkIn = ib == null,
                LabelGetter = () =>
                {
                    string sid = slpSceneField?.GetValue(captured) as string ?? "";
                    string locName = "";
                    if (slpUseLocField != null && (bool)slpUseLocField.GetValue(captured) && slpLocField != null)
                    {
                        var loc = (MultiSceneLocation)slpLocField.GetValue(captured);
                        locName = loc.DisplayName;
                    }
                    string sName = ResolveSceneDisplay(sid);
                    string iName = ib != null && ib.overrideInteractName ? ib.GetInteractName() : "";
                    return CueRules.PickPortalLabel(locName, sName, currentSceneDisplay, iName, genericInteract, CueGlass.L("入口", "Entrance"));
                }
            });
        }

        void InspectTriggerEvent(OnTriggerEnterEvent ev, string currentSceneDisplay, string genericInteract)
        {
            if (ev == null || ev.DoOnTriggerEnter == null) return;
            int n = ev.DoOnTriggerEnter.GetPersistentEventCount();
            for (int i = 0; i < n; i++)
            {
                var target = ev.DoOnTriggerEnter.GetPersistentTarget(i);
                string method = ev.DoOnTriggerEnter.GetPersistentMethodName(i) ?? "";
                if (target == null) continue;

                if (target is MultiSceneTeleporter mstp)
                {
                    var col = ev.GetComponent<Collider>();
                    var cap = mstp;
                    AddPortalUnique(new PortalEntry
                    {
                        Source = ev,
                        AnchorTransform = ev.transform,
                        LocalOffset = ComputePortalOffset(ev.transform, col),
                        OwnCollider = col,
                        Interactable = mstp,
                        IsWalkIn = true,
                        LabelGetter = () =>
                        {
                            string tLoc = cap.Target.DisplayName;
                            if (string.IsNullOrWhiteSpace(tLoc))
                                tLoc = ResolveLocationDisplay(cap.Target.SceneID, cap.Target.LocationName);
                            string tScene = ResolveSceneDisplay(cap.Target.SceneID);
                            return CueRules.PickPortalLabel(tLoc, tScene, currentSceneDisplay, "", genericInteract, CueGlass.L("入口", "Entrance"));
                        }
                    });
                }
                else if (target is SceneLoaderProxy slp && method.Contains("LoadScene"))
                {
                    var col = ev.GetComponent<Collider>();
                    var cap = slp;
                    AddPortalUnique(new PortalEntry
                    {
                        Source = ev,
                        AnchorTransform = ev.transform,
                        LocalOffset = ComputePortalOffset(ev.transform, col),
                        OwnCollider = col,
                        IsWalkIn = true,
                        LabelGetter = () =>
                        {
                            string sid = slpSceneField?.GetValue(cap) as string ?? "";
                            return CueRules.PickPortalLabel("", ResolveSceneDisplay(sid), currentSceneDisplay, "", genericInteract, CueGlass.L("入口", "Entrance"));
                        }
                    });
                }
                else if (target is SimpleTeleporter stp)
                {
                    var col = ev.GetComponent<Collider>();
                    var cap = stp;
                    AddPortalUnique(new PortalEntry
                    {
                        Source = ev,
                        AnchorTransform = ev.transform,
                        LocalOffset = ComputePortalOffset(ev.transform, col),
                        OwnCollider = col,
                        Interactable = stp,
                        IsWalkIn = true,
                        LabelGetter = () =>
                        {
                            string dest = cap.target != null ? NearestAreaName(cap.target.position, 18f) : "";
                            return CueRules.PickPortalLabel(dest, "", currentSceneDisplay, "", genericInteract, CueGlass.L("入口", "Entrance"));
                        }
                    });
                }
            }
        }

        static void TryAddAreaSpot(List<CueRules.AreaSpot> list, string id, string display, Vector3 pos, float radius)
        {
            if (string.IsNullOrWhiteSpace(display)) return;
            string name = display.Trim();
            if (name == "?" || name == "-") return;
            for (int i = 0; i < list.Count; i++)
            {
                float d = Vector2.Distance(new Vector2(list[i].X, list[i].Z), new Vector2(pos.x, pos.z));
                if (d < 10f || (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase) && d < 28f))
                    return;
            }
            list.Add(new CueRules.AreaSpot { Id = id, Name = name, X = pos.x, Z = pos.z, Radius = radius });
        }

        void CollectBaseAreas(string activeSubId, List<CueRules.AreaSpot> list)
        {
            list.Clear();

            // A. MultiSceneCore.SubScenes 的 cachedLocations（纯内存遍历）
            var msc = MultiSceneCore.Instance;
            if (msc != null && msc.SubScenes != null)
            {
                var sub = msc.SubScenes.FirstOrDefault(s => s != null && s.sceneID == activeSubId)
                       ?? msc.SubScenes.FirstOrDefault(s => s != null && s.cachedLocations != null && s.cachedLocations.Count > 0);
                if (sub?.cachedLocations != null)
                {
                    foreach (var loc in sub.cachedLocations)
                    {
                        if (loc == null || !loc.showInMap) continue;
                        if (!string.IsNullOrEmpty(loc.path) && loc.path.StartsWith("Exits/", StringComparison.OrdinalIgnoreCase)) continue;
                        string raw = loc.DisplayNameRaw;
                        if (string.IsNullOrWhiteSpace(raw)) continue;
                        string disp = raw;
                        try { disp = raw.ToPlainText(); } catch { }
                        TryAddAreaSpot(list, "loc:" + loc.path, disp, loc.position, 0f);
                    }
                }
            }

            // B. 游戏维护的静态 PointsOfInterests.Points（零 FindObjectsOfType 开销）
            int activeBuild = MultiSceneCore.ActiveSubScene.HasValue ? MultiSceneCore.ActiveSubScene.Value.buildIndex : -1;
            var pts = PointsOfInterests.Points;
            for (int i = 0; i < pts.Count; i++)
            {
                if (!(pts[i] is SimplePointOfInterest poi) || poi == null || !poi.gameObject.activeInHierarchy) continue;
                if (poi.GetComponentInParent<CharacterMainControl>() != null) continue;
                string goName = poi.name ?? "";
                if (goName.StartsWith("QuestMarker_", StringComparison.OrdinalIgnoreCase) ||
                    goName.StartsWith("MapElement", StringComparison.OrdinalIgnoreCase) ||
                    goName.StartsWith("Contracts", StringComparison.OrdinalIgnoreCase) ||
                    goName.StartsWith("PinGuide", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (activeBuild >= 0 && poi.OverrideScene >= 0 && poi.OverrideScene != activeBuild) continue;
                string disp = poi.DisplayName;
                if (string.IsNullOrWhiteSpace(disp) || disp.StartsWith("*")) continue;
                TryAddAreaSpot(list, "poi:" + goName + "@" + Mathf.RoundToInt(poi.transform.position.x), disp, poi.transform.position, poi.IsArea ? poi.AreaRadius : 0f);
            }
        }

        void ClearExits()
        {
            foreach (var e in exits) e.Visual?.Dispose();
            exits.Clear();
            pendingExits.Clear();
        }

        void EnqueueExitIfNew(CountDownArea cd)
        {
            if (cd == null || !cd.enabled || !cd.gameObject.activeInHierarchy) return;
            for (int i = 0; i < exits.Count; i++) if (exits[i].Area == cd) return;
            if (!pendingExits.Contains(cd))
                pendingExits.Enqueue(cd);
        }

        void ProbeExitNear(Vector3 pos)
        {
            int n = Physics.OverlapSphereNonAlloc(pos, 5.5f, overlapBuf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var c = overlapBuf[i];
                if (c == null) continue;
                var cd = c.GetComponent<CountDownArea>() ?? c.GetComponentInParent<CountDownArea>();
                if (cd != null && cd.enabled && cd.gameObject.activeInHierarchy)
                    EnqueueExitIfNew(cd);
            }
        }

        void PollDynamicExits()
        {
            // 1. 清理已失效的撤离点
            for (int i = exits.Count - 1; i >= 0; i--)
            {
                var a = exits[i].Area;
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy)
                {
                    exits[i].Visual?.Dispose();
                    exits.RemoveAt(i);
                }
            }

            // 2. 检查已知休眠/定时撤离点是否刚刚激活（纯内存检查，< 0.005ms）
            for (int i = dormantExits.Count - 1; i >= 0; i--)
            {
                var cd = dormantExits[i];
                if (cd == null) { dormantExits.RemoveAt(i); continue; }
                if (cd.enabled && cd.gameObject.activeInHierarchy)
                {
                    EnqueueExitIfNew(cd);
                    dormantExits.RemoveAt(i);
                }
            }

            // 3. 检查 SetActiveWithSceneParent 中新刷出的动态子节点（只扫未见过的 ID，严控时间预算）
            EnqueueDynamicContainerChildren(lookForTeleporters: false);
            if (dynWalkStack.Count > 0)
                StepDynamicWalk();

            // 4. 检查 PointsOfInterests 中新出现的撤离类地图标记（每次最多探 4 个，~0.03ms）
            var pts = PointsOfInterests.Points;
            int probed = 0;
            for (int i = 0; i < pts.Count && probed < 4; i++)
            {
                if (!(pts[i] is SimplePointOfInterest sp) || sp == null || !sp.gameObject.activeInHierarchy) continue;
                if (sp.name != "MapElement") continue;
                if (probedPoiIds.Add(sp.GetInstanceID()))
                {
                    ProbeExitNear(sp.transform.position);
                    probed++;
                }
            }
        }

        void BuildOnePendingExit()
        {
            while (pendingExits.Count > 0)
            {
                var cd = pendingExits.Dequeue();
                if (cd == null || !cd.enabled || !cd.gameObject.activeInHierarchy) continue;
                bool dup = false;
                for (int i = 0; i < exits.Count; i++) if (exits[i].Area == cd) { dup = true; break; }
                if (dup) continue;

                var col = cd.GetComponent<Collider>() ?? cd.GetComponentInChildren<Collider>();
                Vector3 center = col != null ? col.bounds.center : cd.transform.position;
                bool isBox = false;
                float radius = 3.2f;
                Vector2 boxHalf = new Vector2(2.8f, 2.8f);
                Quaternion boxRot = Quaternion.identity;

                if (col is SphereCollider sc)
                {
                    float scale = Mathf.Max(Mathf.Abs(sc.transform.lossyScale.x), Mathf.Abs(sc.transform.lossyScale.z));
                    radius = Mathf.Max(1.6f, sc.radius * scale);
                }
                else if (col is CapsuleCollider cc)
                {
                    float scale = Mathf.Max(Mathf.Abs(cc.transform.lossyScale.x), Mathf.Abs(cc.transform.lossyScale.z));
                    radius = Mathf.Max(1.6f, cc.radius * scale);
                }
                else if (col is BoxCollider bc)
                {
                    isBox = true;
                    var ls = bc.transform.lossyScale;
                    boxHalf = new Vector2(Mathf.Abs(bc.size.x * ls.x) * 0.5f, Mathf.Abs(bc.size.z * ls.z) * 0.5f);
                    boxRot = Quaternion.Euler(0f, bc.transform.eulerAngles.y, 0f);
                    radius = Mathf.Max(boxHalf.x, boxHalf.y);
                }
                else if (col != null)
                {
                    radius = Mathf.Max(1.8f, Mathf.Max(col.bounds.extents.x, col.bounds.extents.z));
                }

                // 直接从静态 PointsOfInterests.Points 匹配撤离点名称
                SimplePointOfInterest matchedPoi = null;
                float bestD = 7f;
                var pts = PointsOfInterests.Points;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (!(pts[i] is SimplePointOfInterest p) || p == null || string.IsNullOrWhiteSpace(p.DisplayName)) continue;
                    float d = Vector2.Distance(new Vector2(p.transform.position.x, p.transform.position.z), new Vector2(center.x, center.z));
                    if (d < bestD) { bestD = d; matchedPoi = p; }
                }

                var capPoi = matchedPoi;
                exits.Add(new ExitEntry
                {
                    Area = cd,
                    TriggerCol = col,
                    Center = center,
                    Radius = radius,
                    IsBox = isBox,
                    BoxHalf = boxHalf,
                    BoxRot = boxRot,
                    LabelGetter = () =>
                    {
                        if (capPoi != null && !string.IsNullOrWhiteSpace(capPoi.DisplayName))
                            return capPoi.DisplayName;
                        return CueGlass.L("撤离点", "Extraction");
                    },
                    Visual = ExitRing.Create(center, radius, isBox, boxHalf, boxRot)
                });
                return; // 每帧只建一个光环
            }
        }

        // ---- 2. 外部模组缓存（仅扫 DontDestroyOnLoad 根列表，零 FindObjectsOfType）与 PinGuide 去重 ----

        void RefreshDdolRoots()
        {
            ddolRootBuf.Clear();
            var ddol = gameObject.scene;
            if (ddol.IsValid() && ddol.isLoaded)
                ddol.GetRootGameObjects(ddolRootBuf);
        }

        void RefreshExternalRefs()
        {
            float now = Time.unscaledTime;
            bool loadedDdol = false;

            // Contracts_Hud：直接在 DontDestroyOnLoad 根物体中按名查找并记住（~0.01ms）
            if (contractsCanvas == null && now >= nextContractsLookup)
            {
                nextContractsLookup = now + 5.0f;
                sw.Restart();
                RefreshDdolRoots();
                loadedDdol = true;
                for (int i = 0; i < ddolRootBuf.Count; i++)
                {
                    var go = ddolRootBuf[i];
                    if (go != null && go.name == "Contracts_Hud")
                    {
                        contractsCanvas = go.GetComponent<Canvas>();
                        break;
                    }
                }
                RecordScan("FindContracts");
            }

            // PinGuide 实例：直接在 DontDestroyOnLoad 根物体中查找并记住（~0.02ms）
            if (pinModType != null && pinGuideMod == null && now >= nextPinModLookup)
            {
                nextPinModLookup = now + 6.0f;
                sw.Restart();
                if (!loadedDdol) { RefreshDdolRoots(); loadedDdol = true; }
                for (int i = 0; i < ddolRootBuf.Count; i++)
                {
                    var go = ddolRootBuf[i];
                    if (go == null) continue;
                    var comp = go.GetComponent(pinModType) as MonoBehaviour;
                    if (comp == null && go.GetComponent<Canvas>() == null)
                        comp = go.GetComponentInChildren(pinModType, false) as MonoBehaviour;
                    if (comp != null) { pinGuideMod = comp; break; }
                }
                RecordScan("FindPinGuide");
            }

            // PinGuide HUD 槽：优先直接读它自己的 pool 列表（~0.005ms），退化只看 DontDestroyOnLoad 根
            if (pinGuideMod != null && pinPoolField != null && pinHudRootField != null)
            {
                pinGuideCanvases.Clear();
                if (pinPoolField.GetValue(pinGuideMod) is IList pool)
                {
                    for (int i = 0; i < pool.Count; i++)
                    {
                        var item = pool[i];
                        if (item == null) continue;
                        if (pinHudRootField.GetValue(item) is GameObject root && root != null)
                        {
                            var c = root.GetComponent<Canvas>();
                            if (c != null) pinGuideCanvases.Add(c);
                        }
                    }
                }
            }
            else if (pinModType != null && now >= nextPinCanvasLookup)
            {
                int poiNow = PointsOfInterests.Points.Count;
                if (poiNow != lastPoiCount || pinGuideCanvases.Count == 0)
                {
                    lastPoiCount = poiNow;
                    nextPinCanvasLookup = now + 4.5f;
                    sw.Restart();
                    if (!loadedDdol) RefreshDdolRoots();
                    pinGuideCanvases.Clear();
                    for (int i = 0; i < ddolRootBuf.Count; i++)
                    {
                        var go = ddolRootBuf[i];
                        if (go != null && go.name == "PinGuide HUD")
                        {
                            var c = go.GetComponent<Canvas>();
                            if (c != null) pinGuideCanvases.Add(c);
                        }
                    }
                    RecordScan("FindPinCanvases");
                }
            }
        }

        void RefreshPinnedExitPositions()
        {
            pinnedExitPositions.Clear();
            if (pinGuideMod == null) return;
            try
            {
                if (pinNavField != null && !(bool)pinNavField.GetValue(pinGuideMod))
                    return; // 玩家把标点指路的导航关了

                // 1. 玩家在地图上右键追踪的撤离点（Tracking.exit）
                if (pinTrackExitField != null)
                {
                    var exPoi = pinTrackExitField.GetValue(null) as SimplePointOfInterest;
                    if (exPoi != null)
                    {
                        string exScene = pinTrackExitSceneField?.GetValue(null) as string;
                        string curSub = "";
                        try { curSub = MultiSceneCore.ActiveSubSceneID ?? ""; } catch { }
                        if (string.IsNullOrEmpty(exScene) || string.IsNullOrEmpty(curSub) ||
                            string.Equals(exScene, curSub, StringComparison.OrdinalIgnoreCase))
                            pinnedExitPositions.Add(exPoi.transform.position);
                    }
                }

                // 2. 玩家手动标在撤离点上的任意 MapMarkerPOI
                if (pinTargetsField != null && pinTargetsField.GetValue(pinGuideMod) is IList targets)
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        if (targets[i] is MapMarkerPOI m && m != null)
                            pinnedExitPositions.Add(m.Data.worldPosition);
                    }
                }
            }
            catch { }
        }

        bool IsExitMarkedByPinGuide(Vector3 exitCenter)
        {
            for (int i = 0; i < pinnedExitPositions.Count; i++)
            {
                var p = pinnedExitPositions[i];
                float dx = p.x - exitCenter.x, dz = p.z - exitCenter.z;
                if (dx * dx + dz * dz <= 16f * 16f) return true;
            }
            return false;
        }

        void CollectObstacles()
        {
            RefreshExternalRefs();

            obstacles.Clear();
            float w = Screen.width, h = Screen.height, s = Mathf.Max(0.5f, h / 1080f);

            // 准星核心保护区
            obstacles.Add(new CueRules.RectBox(w * 0.5f, h * 0.5f, 160f * s, 102f * s));
            // 顶部罗盘默认保留带
            obstacles.Add(new CueRules.RectBox(w * 0.5f, h - 36f * s, 580f * s, 72f * s));
            // 左上时钟+悬赏区 / 右上小地图区
            obstacles.Add(new CueRules.RectBox(150f * s, h - 98f * s, 290f * s, 188f * s));
            obstacles.Add(new CueRules.RectBox(w - 135f * s, h - 90f * s, 250f * s, 160f * s));
            // 底部完整 HUD 保护带（左下血条护甲、中下快捷栏、右下弹药与枪身）
            obstacles.Add(new CueRules.RectBox(w * 0.5f, 118f * s, w, 236f * s));
            obstacles.Add(new CueRules.RectBox(w * 0.72f, 240f * s, 440f * s, 180f * s));

            // 标点指路（3856017416）活跃标记
            for (int i = pinGuideCanvases.Count - 1; i >= 0; i--)
            {
                var c = pinGuideCanvases[i];
                if (c == null) { pinGuideCanvases.RemoveAt(i); continue; }
                if (!c.gameObject.activeInHierarchy) continue;
                var cg = c.GetComponent<CanvasGroup>();
                if (cg != null && cg.alpha < 0.05f) continue;
                var wp = c.transform.Find("Waypoint") as RectTransform;
                if (wp != null)
                {
                    var pos = wp.position;
                    obstacles.Add(new CueRules.RectBox(pos.x, pos.y, 96f * s, 100f * s));
                }
            }

            // 局内悬赏（Contracts）活跃牌子
            if (contractsCanvas != null && contractsCanvas.gameObject.activeInHierarchy)
            {
                foreach (Transform seat in contractsCanvas.transform)
                {
                    var scg = seat.GetComponent<CanvasGroup>();
                    if (scg != null && scg.alpha < 0.05f) continue;
                    for (int b = 0; b < ContractsBoxNames.Length; b++)
                    {
                        var r = seat.Find(ContractsBoxNames[b]) as RectTransform;
                        if (r != null && r.gameObject.activeInHierarchy)
                            AddRectObstacle(r, 8f * s);
                    }
                }
            }

            // 撤离倒计时条
            if (EvacuationCountdownUI.Instance != null && EvacuationCountdownUI.Instance.gameObject.activeInHierarchy)
            {
                var rt = EvacuationCountdownUI.Instance.transform as RectTransform;
                if (rt != null)
                {
                    var cg = EvacuationCountdownUI.Instance.GetComponentInChildren<CanvasGroup>();
                    if (cg == null || cg.alpha > 0.05f)
                        AddRectObstacle(rt, 10f * s);
                }
            }
        }

        void AddRectObstacle(RectTransform rt, float extraPad)
        {
            if (rt == null) return;
            rt.GetWorldCorners(cornersBuf);
            float minX = Mathf.Min(cornersBuf[0].x, cornersBuf[2].x);
            float maxX = Mathf.Max(cornersBuf[0].x, cornersBuf[2].x);
            float minY = Mathf.Min(cornersBuf[0].y, cornersBuf[2].y);
            float maxY = Mathf.Max(cornersBuf[0].y, cornersBuf[2].y);
            float bw = maxX - minX, bh = maxY - minY;
            if (bw < 6f || bh < 6f) return;
            if (maxY < 0f || minY > Screen.height || maxX < 0f || minX > Screen.width) return;
            obstacles.Add(new CueRules.RectBox((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, bw + extraPad, bh + extraPad));
        }

        // ---- 3. 互动提示屏内收敛（零 FindObjectsOfType + 0.35ms 时间预算）+ 准星近距预提示 ----

        readonly Stack<Transform> hudWalkStack = new Stack<Transform>(128);
        InteractHUD hudBestCandidate;
        bool hudSearching;

        void BeginInteractHudSearch()
        {
            hudWalkStack.Clear();
            hudBestCandidate = null;
            hudSearching = true;
            Transform gRoot = GameplayUIManager.Instance != null ? GameplayUIManager.Instance.transform.root : null;
            if (gRoot != null && gRoot.gameObject.activeSelf)
            {
                // 99% 情况下 InteractHUD 就在 GameplayUIManager 根下，直接压栈（0.001ms），无需扫 MainScene/DDOL
                hudWalkStack.Push(gRoot);
                return;
            }

            RefreshDdolRoots();
            for (int i = ddolRootBuf.Count - 1; i >= 0; i--)
            {
                var go = ddolRootBuf[i];
                if (go == null || !go.activeSelf) continue;
                if (canvas != null && go == canvas.gameObject) continue;
                if (go.name == "PinGuide HUD" || go.name == "Contracts_Hud") continue;
                if (go.GetComponent<Canvas>() != null || go.GetComponent<HUDManager>() != null)
                    hudWalkStack.Push(go.transform);
            }
        }

        void StepInteractHudSearch()
        {
            int processed = 0;
            while (hudWalkStack.Count > 0)
            {
                var t = hudWalkStack.Pop();
                if (t == null || !t.gameObject.activeInHierarchy) continue;

                var h = t.GetComponent<InteractHUD>();
                if (h != null)
                {
                    if (h.syncPosToTarget)
                    {
                        cachedInteractHud = h;
                        hudWalkStack.Clear();
                        hudSearching = false;
                        return;
                    }
                    hudBestCandidate ??= h;
                }

                int cc = t.childCount;
                for (int i = cc - 1; i >= 0; i--)
                {
                    var ch = t.GetChild(i);
                    if (ch.gameObject.activeSelf) hudWalkStack.Push(ch);
                }

                processed++;
                if (((processed & 3) == 0 || cc > 24) && sw.Elapsed.TotalMilliseconds >= ScanBudgetMs)
                    return;
            }

            cachedInteractHud = hudBestCandidate;
            hudSearching = false;
        }

        InteractableBase UpdateInteractHudAndAim(CharacterMainControl main, Camera cam)
        {
            var master = main.interactAction != null ? main.interactAction.MasterInteractableAround : null;

            // InteractHUD 找到就记住；没找到时按 0.35ms 预算分帧查找，失败后隔 3.5 秒再试
            if (cachedInteractHud == null || !cachedInteractHud.gameObject.activeInHierarchy)
            {
                float now = Time.unscaledTime;
                float wait = master != null ? 1.2f : 3.5f;
                if (hudSearching)
                {
                    sw.Restart();
                    StepInteractHudSearch();
                    RecordScan("FindInteractHUD");
                }
                else if (now >= nextInteractHudLookup)
                {
                    nextInteractHudLookup = now + wait;
                    sw.Restart();
                    BeginInteractHudSearch();
                    StepInteractHudSearch();
                    RecordScan("FindInteractHUD");
                }
            }

            bool hudVisible = cachedInteractHud != null && cachedInteractHud.master != null && cachedInteractHud.master.gameObject.activeInHierarchy && master != null;

            if (hudVisible)
            {
                if (cachedInteractHud.syncPosToTarget)
                {
                    Vector3 world = master.transform.TransformPoint(master.interactMarkerOffset);
                    Vector3 sp = cam.WorldToScreenPoint(world);
                    CueRules.InteractPlacement(sp.x, sp.y, sp.z, Screen.width, Screen.height, out float tx, out float ty, out _);

                    var targetPt = new Vector2(tx, ty);
                    if (!hasSmoothInteract || lastInteractMaster != master)
                    {
                        smoothInteractScreen = targetPt;
                        hasSmoothInteract = true;
                        lastInteractMaster = master;
                    }
                    else
                    {
                        float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 16f);
                        smoothInteractScreen = Vector2.Lerp(smoothInteractScreen, targetPt, k);
                    }

                    var parentRect = cachedInteractHud.transform.parent as RectTransform;
                    if (parentRect != null)
                    {
                        var parentCanvas = cachedInteractHud.GetComponentInParent<Canvas>();
                        Camera uiCam = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? parentCanvas.worldCamera : null;
                        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, smoothInteractScreen, uiCam, out var lp))
                            cachedInteractHud.transform.localPosition = lp;
                    }

                    float s = Mathf.Max(0.5f, Screen.height / 1080f);
                    obstacles.Add(new CueRules.RectBox(smoothInteractScreen.x, smoothInteractScreen.y, 240f * s, 96f * s));
                }
                else
                {
                    AddRectObstacle(cachedInteractHud.master, 10f);
                }

                aimPill.Hide();
                return master;
            }

            hasSmoothInteract = false;
            lastInteractMaster = null;

            UpdateAimFocusCue(main, cam);
            return null;
        }

        void UpdateAimFocusCue(CharacterMainControl main, Camera cam)
        {
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            InteractableBase hitIb = null;
            float hitDist = 4.2f;

            int count = Physics.SphereCastNonAlloc(ray, 0.14f, sphereBuf, hitDist, interactLayerMask, QueryTriggerInteraction.Collide);
            if (count > 0)
            {
                float bestRayD = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    var h = sphereBuf[i];
                    if (h.collider == null || h.distance < 0.35f || h.distance >= bestRayD) continue;
                    var ib = h.collider.GetComponent<InteractableBase>() ?? h.collider.GetComponentInParent<InteractableBase>();
                    if (ib == null || !ib.gameObject.activeInHierarchy || !ib.enabled) continue;
                    if (!ib.CheckInteractable()) continue;
                    if (ib is MultiSceneTeleporter || ib is SimpleTeleporter || HasPortalFor(ib)) continue;

                    Vector3 targetPt = ib.transform.TransformPoint(ib.interactMarkerOffset);
                    if (IsBlockedByWall(cam.transform.position, targetPt, h.collider, main.transform, 0.35f)) continue;

                    bestRayD = h.distance;
                    hitIb = ib;
                    hitDist = Vector3.Distance(main.transform.position, ib.transform.position);
                }
            }

            if (hitIb == null)
            {
                FadePillOut(aimPill);
                return;
            }

            string label = hitIb.GetInteractName();
            if (string.IsNullOrWhiteSpace(label)) label = CueGlass.L("互动", "Interact");
            string sub = $"{Mathf.Max(1, Mathf.RoundToInt(hitDist))}m";
            Color glyphColor = CueGlass.TextSub;
            if (hitIb.requireItem)
            {
                var req = hitIb.TryGetRequiredItem(main);
                string reqName = hitIb.GetRequiredItemName();
                if (!string.IsNullOrEmpty(reqName))
                    sub = req.hasItem ? reqName : CueGlass.L("需 ", "Need ") + reqName;
                glyphColor = req.hasItem ? CueGlass.ExitGreen : CueGlass.KeyAlert;
            }

            float s = Mathf.Max(0.5f, Screen.height / 1080f);
            aimPill.Layout(label, sub, glyphColor, CueGlass.Dot);
            var box = new CueRules.RectBox(
                Screen.width * 0.5f + (120f + aimPill.LastW * 0.5f) * s,
                Screen.height * 0.5f - 54f * s,
                aimPill.LastW * s,
                aimPill.LastH * s);
            CueRules.AvoidOverlap(ref box, obstacles, 40f * s, Screen.width - 40f * s, 250f * s, Screen.height - 96f * s, 8f * s);
            PlacePill(aimPill, box.Cx, box.Cy, 0.92f);
            obstacles.Add(box);
        }

        bool HasPortalFor(InteractableBase ib)
        {
            for (int i = 0; i < portals.Count; i++)
                if (portals[i].Interactable == ib) return true;
            return false;
        }

        // ---- 4. 门洞 / 山洞 / 通道空间浮标 ----

        readonly List<(PortalEntry entry, float dist, Vector3 screen, float alpha)> visiblePortals = new List<(PortalEntry, float, Vector3, float)>();

        void UpdatePortals(CharacterMainControl main, Camera cam, InteractableBase activeInteractMaster)
        {
            visiblePortals.Clear();
            float dt = Time.unscaledDeltaTime;
            Vector3 eye = cam.transform.position;
            Vector3 playerPos = main.transform.position;
            float w = Screen.width, h = Screen.height, s = Mathf.Max(0.5f, h / 1080f);

            for (int i = 0; i < portals.Count; i++)
            {
                var p = portals[i];
                if (p.Source == null || p.AnchorTransform == null || !p.AnchorTransform.gameObject.activeInHierarchy
                    || (p.Source is Behaviour source && !source.isActiveAndEnabled)
                    || (p.Interactable != null && !p.Interactable.isActiveAndEnabled))
                    continue;
                if (activeInteractMaster != null && p.Interactable == activeInteractMaster)
                {
                    p.Los.Step(false, dt);
                    continue;
                }

                Vector3 world = p.WorldPos;
                float dist = Vector3.Distance(playerPos, world);
                float distAlpha = CueRules.PortalFade(dist);
                if (distAlpha <= 0.01f)
                {
                    p.Los.Step(false, dt);
                    continue;
                }

                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0.2f || sp.x < -60f || sp.x > w + 60f || sp.y < -40f || sp.y > h + 40f)
                {
                    p.Los.Step(false, dt);
                    continue;
                }

                bool clear = !IsBlockedByWall(eye, world, p.OwnCollider, main.transform)
                          || !IsBlockedByWall(eye, world + Vector3.up * 0.55f, p.OwnCollider, main.transform)
                          || !IsBlockedByWall(eye, world - Vector3.up * 0.35f, p.OwnCollider, main.transform);
                float losAlpha = p.Los.Step(clear, dt);
                if (losAlpha <= 0.01f) continue;

                float total = distAlpha * losAlpha;
                if (total > 0.02f)
                    visiblePortals.Add((p, dist, sp, total));
            }

            visiblePortals.Sort((a, b) => a.dist.CompareTo(b.dist));
            int count = Mathf.Min(MaxPortalPills, visiblePortals.Count);

            for (int i = 0; i < MaxPortalPills; i++)
            {
                if (i >= count)
                {
                    FadePillOut(portalPills[i]);
                    continue;
                }
                var (entry, dist, sp, alpha) = visiblePortals[i];
                string name = entry.LabelGetter != null ? entry.LabelGetter() : CueGlass.L("入口", "Entrance");
                string sub = dist >= 2.6f ? $"{Mathf.RoundToInt(dist)}m" : "";
                var pill = portalPills[i];
                pill.Layout(name, sub, CueGlass.PortalWarm, CueGlass.Doorway);

                var box = new CueRules.RectBox(sp.x, sp.y + 22f * s, pill.LastW * s, pill.LastH * s);
                CueRules.AvoidOverlap(ref box, obstacles, 36f * s, w - 36f * s, 250f * s, h - 96f * s, 8f * s);
                float crossAlpha = CueRules.CrosshairFade(box.Cx, box.Cy, w * 0.5f, h * 0.5f, 44f * s, 108f * s, 0.62f);
                PlacePill(pill, box.Cx, box.Cy, alpha * crossAlpha * 0.94f);
                obstacles.Add(box);
            }
        }

        // ---- 5. 命名区域轻提示 ----

        void TriggerToast(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            toastText = name;
            toastStart = Time.unscaledTime;
        }

        void UpdateAreaToast(CharacterMainControl main)
        {
            Vector3 pos = main.transform.position;
            if (areaTracker.Step(areaSpots, pos.x, pos.z, Time.unscaledTime, out var entered))
                TriggerToast(entered);

            float elapsed = Time.unscaledTime - toastStart;
            float total = ToastFadeIn + ToastHold + ToastFadeOut;
            if (string.IsNullOrEmpty(toastText) || elapsed < 0f || elapsed >= total)
            {
                areaToast.Hide();
                return;
            }

            float a;
            if (elapsed < ToastFadeIn) a = CueRules.SmoothStep(0f, ToastFadeIn, elapsed);
            else if (elapsed < ToastFadeIn + ToastHold) a = 1f;
            else a = 1f - CueRules.SmoothStep(ToastFadeIn + ToastHold, total, elapsed);

            float s = Mathf.Max(0.5f, Screen.height / 1080f);
            areaToast.Layout(toastText, "", CueGlass.PortalWarm, CueGlass.Dot);

            float baseY = Screen.height - 96f * s;
            float slide = (1f - a) * 10f * s;
            var box = new CueRules.RectBox(Screen.width * 0.5f, baseY + slide, areaToast.LastW * s, areaToast.LastH * s);
            CueRules.AvoidOverlap(ref box, obstacles, 120f * s, Screen.width - 120f * s, Screen.height * 0.55f, Screen.height - 74f * s, 10f * s, preferDown: true);
            PlacePill(areaToast, box.Cx, box.Cy, a * 0.94f);
            obstacles.Add(box);
        }

        // ---- 6. 撤离点范围光环与方向提示（仅 60 米内；标点指路已标过时不重复显示） ----

        readonly List<(ExitEntry entry, float dist, Vector3 screen, bool inFront, bool pinned)> sortedExits = new List<(ExitEntry, float, Vector3, bool, bool)>();
        Vector2 smoothEdgePos;
        bool hasSmoothEdge;

        void UpdateExits(CharacterMainControl main, Camera cam)
        {
            if (exits.Count == 0)
            {
                for (int i = 0; i < exitPills.Count; i++) exitPills[i].Hide();
                exitEdgePill.Hide();
                hasSmoothEdge = false;
                return;
            }

            RefreshPinnedExitPositions();

            Vector3 pPos = main.transform.position;
            float w = Screen.width, h = Screen.height, s = Mathf.Max(0.5f, h / 1080f);
            sortedExits.Clear();

            for (int i = 0; i < exits.Count; i++)
            {
                var ex = exits[i];
                if (ex.Area == null || !ex.Area.enabled || !ex.Area.gameObject.activeInHierarchy)
                {
                    ex.Visual?.SetAlpha(0f, false);
                    continue;
                }

                float flatDist = Vector2.Distance(new Vector2(pPos.x, pPos.z), new Vector2(ex.Center.x, ex.Center.z));
                bool inside = flatDist <= ex.Radius + 0.6f;

                // 3D 范围光环与柔光边界：58 米内淡入，30 米内清晰可见，踩进去轻微提亮
                float ringAlpha = 1f - CueRules.SmoothStep(30f, 58f, flatDist);
                ex.Visual?.SetAlpha(ringAlpha, inside);

                if (flatDist >= ExitCueMaxDistance) continue; // 60 米外完全不显示方向与标牌

                bool pinned = IsExitMarkedByPinGuide(ex.Center);
                Vector3 labelWorld = ex.Center + Vector3.up * 2.4f;
                Vector3 sp = cam.WorldToScreenPoint(labelWorld);
                bool inView = sp.z > 0.3f && sp.x > 48f * s && sp.x < w - 48f * s && sp.y > 240f * s && sp.y < h - 96f * s;
                sortedExits.Add((ex, flatDist, sp, inView, pinned));
            }

            sortedExits.Sort((a, b) => a.dist.CompareTo(b.dist));

            // 60 米内且在视野前方、未被标点指路标过的撤离点：显示毛玻璃绿标
            int used = 0;
            bool insideAny = false;
            for (int i = 0; i < sortedExits.Count; i++)
            {
                var (ex, dist, sp, inView, pinned) = sortedExits[i];
                if (dist <= ex.Radius + 0.5f) { insideAny = true; continue; }
                if (pinned || !inView || used >= MaxExitInView) continue;

                float fade = CueRules.ExitCueFade(dist, 52f, ExitCueMaxDistance);
                if (fade <= 0.01f) continue;

                string name = ex.LabelGetter != null ? ex.LabelGetter() : CueGlass.L("撤离点", "Extraction");
                string sub = $"{Mathf.RoundToInt(dist)}m";
                var pill = exitPills[used++];
                pill.Layout(name, sub, CueGlass.ExitGreen, CueGlass.Dot);

                var box = new CueRules.RectBox(sp.x, sp.y + 34f * s, pill.LastW * s, pill.LastH * s);
                CueRules.AvoidOverlap(ref box, obstacles, 48f * s, w - 48f * s, 250f * s, h - 100f * s, 10f * s);
                float crossAlpha = CueRules.CrosshairFade(box.Cx, box.Cy, w * 0.5f, h * 0.5f, 44f * s, 110f * s, 0.72f);
                PlacePill(pill, box.Cx, box.Cy, fade * crossAlpha * 0.96f);
                obstacles.Add(box);
            }
            for (int i = used; i < exitPills.Count; i++)
                FadePillOut(exitPills[i]);

            // 60 米内最近且未被标点指路标过的撤离点不在视野内时：在安全外轨平滑给出箭头与距离
            int edgeIdx = -1;
            if (used == 0 && !insideAny)
            {
                for (int i = 0; i < sortedExits.Count; i++)
                {
                    if (!sortedExits[i].pinned) { edgeIdx = i; break; }
                }
            }

            if (edgeIdx >= 0)
            {
                var nearest = sortedExits[edgeIdx];
                float fade = CueRules.ExitCueFade(nearest.dist, 52f, ExitCueMaxDistance);
                Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                Vector3 right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                Vector3 to = nearest.entry.Center - pPos;

                CueRules.EdgeDirection(fwd.x, fwd.z, right.x, right.z, to.x, to.z, w, h, out float exX, out float exY, out float deg);
                string name = nearest.entry.LabelGetter != null ? nearest.entry.LabelGetter() : CueGlass.L("撤离点", "Extraction");
                string sub = $"{Mathf.RoundToInt(nearest.dist)}m";
                exitEdgePill.Layout(name, sub, CueGlass.ExitGreen, CueGlass.Chevron, rotateGlyph: true, glyphDeg: deg);

                var box = new CueRules.RectBox(exX, exY, exitEdgePill.LastW * s, exitEdgePill.LastH * s);
                CueRules.AvoidOverlap(ref box, obstacles, 48f * s, w - 48f * s, 260f * s, h - 102f * s, 10f * s);
                var targetPos = new Vector2(box.Cx, box.Cy);
                if (!hasSmoothEdge) { smoothEdgePos = targetPos; hasSmoothEdge = true; }
                else smoothEdgePos = Vector2.Lerp(smoothEdgePos, targetPos, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 11f));

                PlacePill(exitEdgePill, smoothEdgePos.x, smoothEdgePos.y, fade * 0.94f);
                obstacles.Add(new CueRules.RectBox(smoothEdgePos.x, smoothEdgePos.y, box.W, box.H));
            }
            else
            {
                hasSmoothEdge = false;
                FadePillOut(exitEdgePill);
            }
        }

        // ---- 辅助：零分配遮挡判断与标牌定位 ----

        bool IsBlockedByWall(Vector3 from, Vector3 to, Collider ignoreCol, Transform playerRoot, float endGrace = 0.35f)
        {
            Vector3 diff = to - from;
            float dist = diff.magnitude;
            if (dist <= endGrace + 0.25f) return false;
            int n = Physics.RaycastNonAlloc(from, diff / dist, rayBuf, dist - endGrace, wallLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = rayBuf[i].collider;
                if (c == null || c == ignoreCol) continue;
                if (playerRoot != null && c.transform.IsChildOf(playerRoot)) continue;
                if (ignoreCol != null && (c.transform.IsChildOf(ignoreCol.transform) || ignoreCol.transform.IsChildOf(c.transform))) continue;
                if (c.bounds.size.magnitude < 0.35f) continue;
                return true;
            }
            return false;
        }

        void PlacePill(PillView pv, float screenX, float screenY, float targetAlpha)
        {
            if (pv == null || pv.Root == null || canvasRect == null) return;
            if (!pv.Root.gameObject.activeSelf) pv.Root.gameObject.SetActive(true);
            pv.CurrentAlpha = Mathf.MoveTowards(pv.CurrentAlpha, targetAlpha, Time.unscaledDeltaTime * 7f);
            pv.Group.alpha = pv.CurrentAlpha;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, new Vector2(screenX, screenY), null, out var lp))
                pv.Root.anchoredPosition = lp;
        }

        void FadePillOut(PillView pv)
        {
            if (pv == null || pv.Root == null || !pv.Root.gameObject.activeSelf) return;
            pv.CurrentAlpha = Mathf.MoveTowards(pv.CurrentAlpha, 0f, Time.unscaledDeltaTime * 8f);
            pv.Group.alpha = pv.CurrentAlpha;
            if (pv.CurrentAlpha <= 0.01f) pv.Root.gameObject.SetActive(false);
        }
    }

    /// <summary>游戏设置页里的「第一人称：场景提示」开关，默认开启。照着 RecoilOption 复制一行。</summary>
    internal class SceneCuesOption : OptionsProviderBase
    {
        internal const string PrefKey = "FirstPerson_SceneCues";
        static float cachedAt = -99f;
        static bool cached = true;

        internal static bool Enabled
        {
            get
            {
                if (Time.unscaledTime - cachedAt > 0.6f)
                {
                    cachedAt = Time.unscaledTime;
                    cached = OptionsManager.Load(PrefKey, 1) != 0;
                }
                return cached;
            }
        }

        public override string Key => PrefKey;
        public override string[] GetOptions() => new[] { CueGlass.L("关", "Off"), CueGlass.L("开", "On") };
        public override string GetCurrentOption() => GetOptions()[Enabled ? 1 : 0];
        public override void Set(int index)
        {
            cached = index != 0;
            cachedAt = Time.unscaledTime;
            OptionsManager.Save(Key, cached ? 1 : 0);
        }

        const string Row = "FP_SceneCues";
        static float next;
        static OptionsPanel panel;

        public static void Ensure()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.5f;
            if (panel != null || (CharacterMainControl.Main != null && !GameManager.Paused)) return;
            panel = FindObjectOfType<OptionsPanel>(true);
            if (panel == null) return;
            var page = panel.transform.Find("ScrollView/Viewport/Content/Common");
            var src = page != null ? (page.Find("FP_Sky") ?? page.Find("FP_Recoil") ?? page.Find("UI_RunInputMode")) : null;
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
            field.SetValue(row.GetComponent<OptionsUIEntry_Dropdown>(), row.AddComponent<SceneCuesOption>());
            row.transform.SetParent(page, false);
            row.transform.SetSiblingIndex(src.GetSiblingIndex() + 1);
            Destroy(box);
        }

        static void Name(SystemLanguage _) =>
            LocalizationManager.SetOverrideText("Options_" + PrefKey, CueGlass.L("第一人称：场景提示", "First person: scene cues"));

        public static void Undo()
        {
            LocalizationManager.OnSetLanguage -= Name;
            if (panel != null)
            {
                var r = panel.transform.Find("ScrollView/Viewport/Content/Common/" + Row);
                if (r != null) Destroy(r.gameObject);
            }
            panel = null;
        }
    }
}
