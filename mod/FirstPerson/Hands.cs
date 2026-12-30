using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using UnityEngine;
namespace FirstPerson
{
    /// <summary>把它的两根方块手换成手套和袖子。护木在哪、装了握把手挪到哪，跟着它的方块；换弹和跑步的动作自己走，因为它的方块在中途会掉头。这里只把方块的网格清空，关掉就还原。网格全用代码搭，没用别人的模型。</summary>
    [DefaultExecutionOrder(20000)] // 它在 10000 摆手，要排在它后面
    internal class Hands : MonoBehaviour
    {
        internal Type Controller; internal Func<object> Me; const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        class Arm { public GameObject Block; public Mesh Old; public MeshRenderer BlockR; public Transform Hand, Sleeve; public bool Visible; public Mesh Mesh; public Transform Gun; public Vector3 Hold, Mag; public bool Known, Fist; public Vector3 Fore; public Component Grip; public float Load, Phase, Away, Loaded; }
        readonly Arm left = new Arm(), right = new Arm(); Material mat; Texture2D skin; static Mesh glove, sleeve, none; internal static Vector3 LeftShift = new Vector3(-0.022f, -0.035f, -0.13f), LeftTurn = new Vector3(0, 0, -60), LeftElbow = new Vector3(-0.17f, -0.60f, 0.28f), MagGuess = new Vector3(0, -0.02f, 0.17f), MagShift = new Vector3(-0.015f, -0.07f, 0.05f), GripMag = new Vector3(-0.02f, 0, -0.02f), MagTurn = Vector3.zero, ForeShift = new Vector3(-0.04f, -0.035f, -0.02f), MagPull = new Vector3(-0.05f, -0.34f, -0.05f), RightShift = new Vector3(0, -0.035f, -0.035f), RightTurn = new Vector3(75, 0, 0), RightElbow = new Vector3(0.30f, -0.60f, -0.30f); FieldInfo lf, rf, gf;
        internal static float Size = 1.25f; internal static Vector3 AimShift = new Vector3(-0.03f, 0.01f, 0), AimElbow = new Vector3(-0.34f, -0.50f, 0.15f);
        /// <summary>换弹时整把枪的小动作：抽弹匣往下一沉，插上往上一顶。只在画面里，见 View。</summary>
        internal Matrix4x4 RollKick = Matrix4x4.identity;
        Matrix4x4 reloadKick = Matrix4x4.identity;
        internal Matrix4x4 Kick => RollKick * reloadKick;
        static Mesh support, trigger;
        ItemAgent_Gun current; bool pistol; PistolHands.GripFit fit;
        /// <summary>弹匣离开插口多远（0 是插着）、挪到哪，枪自己的坐标。跟着左手。</summary>
        internal Matrix4x4 MagMove = Matrix4x4.identity; internal float MagOut; internal View View;

        void LateUpdate()
        {
            left.Visible = right.Visible = false;
            var me = Me?.Invoke(); if (me == null) return;
            if (lf == null) { lf = Controller.GetField("handBindingLeftBlock", Any); rf = Controller.GetField("handBindingRightBlock", Any); gf = Controller.GetField("handBindingBlockGunTransform", Any); if (lf == null || rf == null || gf == null) { enabled = false; Debug.LogWarning("[FirstPerson] 找不到它的手，手套不换"); return; } }
            var gun = gf.GetValue(me) as Transform;
            if (gun != (current != null ? current.transform : null))
            {
                current = gun != null ? gun.GetComponent<ItemAgent_Gun>() : null;
                pistol = PistolHands.IsPistol(current);
                if (pistol) fit = PistolHands.Measure(current);
                reloadKick = MagMove = Matrix4x4.identity;
                MagOut = raise = 0; fed = -9;
            }
            Pose(left, lf.GetValue(me) as GameObject, gun, true); Pose(right, rf.GetValue(me) as GameObject, gun, false);
        }

        void Pose(Arm a, GameObject block, Transform gun, bool isLeft)
        {
            if (block == null || gun == null) { a.Gun = null; return; } if (a.Block != block || a.Hand == null || a.Sleeve == null) Dress(a, block);
            var t = block.transform; var cam = Camera.main; if (cam == null) return; var eye = cam.transform; bool on = a.BlockR.enabled; Vector3 at, elbow; Quaternion face; // 都是枪自己的坐标
            if (isLeft)
            {
                var agent = gun.GetComponent<ItemAgent_Gun>(); var load = agent != null && agent.IsReloading() ? agent.GetReloadProgress() : default; bool loading = load.inProgress && load.total > 0;
                if (a.Gun != gun) { a.Gun = gun; a.Known = false; a.Load = a.Away = 0; var m = agent != null ? agent.GetSocket("Mag", false) : null; a.Mag = m != null ? gun.InverseTransformPoint(m.position) : MagGuess; }
                bool single = Single(agent); if (loading) a.Phase = Mathf.Clamp01(load.current / load.total); if (loading) fed = Time.time; if (single && Time.time < fed + 0.3f) loading = true; /* 两发之间有个空档，枪和手都别放下 */ raise = Mathf.MoveTowards(raise, single && loading ? 1 : 0, Time.deltaTime * 5);
                // 护木在哪听它的：方块伸进枪里的那一头。换弹、跑步时方块另有动作，用握着时记下的
                if (!loading && t.IsChildOf(gun)) { Vector3 p = t.TransformPoint(0, 0, 0.5f), q = t.TransformPoint(0, 0, -0.5f); a.Hold = gun.InverseTransformPoint(Vector3.Dot(p - q, eye.up) > 0 ? p : q); a.Known = true; if (a.Hold.z < -0.1f) Near(ref a.Hold, Guns.GunFit.Of(agent).Left, HoldOff, 0); /* 有的枪它把手放在枪尾上面，挡住照门 */ Foregrip(a, t, gun); }
                if (!a.Known) { a.Hold = new Vector3(0, 0.08f, 0.42f); }
                float dt = Time.deltaTime; a.Load = Mathf.MoveTowards(a.Load, loading ? 1 : 0, dt * 6); if (loading) a.Loaded = Time.time; /* 刚换完它的方块还在归位，不算松手 */ a.Away = Mathf.MoveTowards(a.Away, Time.time > a.Loaded + 0.6f && !t.IsChildOf(gun) ? 1 : 0, dt * 5);
                var fist = Quaternion.LookRotation(Vector3.up, Vector3.right) * Quaternion.Euler(MagTurn); var hold = a.Fist ? a.Fore + ForeShift : a.Hold + LeftShift * Mathf.Clamp01((a.Hold.z - 0.12f) / 0.2f); /* 手枪两手握在一起，不往后挪 */ var grip = a.Fist ? fist : Quaternion.Euler(LeftTurn); var (mag, down, slap) = single ? Feed(a.Phase) : Path(a.Phase); var part = View != null ? View.Mag : null; var pull = Pull(down, part) * a.Load; var grab = part != null ? part.At + part.Down * 0.15f + GripMag : a.Mag + MagShift; float k = Mathf.SmoothStep(0, 1, a.Load) * mag, away = Mathf.SmoothStep(0, 1, a.Away);
                at = Vector3.Lerp(hold, grab, k) + Vector3.up * -0.06f * Mathf.Sin(k * Mathf.PI) + pull - (part != null ? part.Down : Vector3.down) * (0.03f * slap * a.Load); MagOut = part != null ? down * a.Load : 0; MagMove = Matrix4x4.TRS(pull, Quaternion.identity, Vector3.one); face = Quaternion.Slerp(grip, fist, k);
                at += gun.InverseTransformVector(eye.TransformVector(new Vector3(-0.22f, -0.40f, -0.05f))) * away; elbow = eye.TransformPoint(Vector3.Lerp(LeftElbow, AimElbow, View.Aim * (1 - k))); if (part != null && part.At.z < 0.05f) elbow = Vector3.Lerp(elbow, eye.TransformPoint(-0.28f, -1.0f, -0.25f), k); /* 弹匣在握把后面的枪，手往回收，胳膊肘要压在画面下面，不然袖子会翘进来 */ at += AimShift * (View.Aim * (1 - k)); reloadKick = single ? Raise(eye.InverseTransformPoint(gun.position), a.Phase) : Knock(a.Phase, a.Load);
            }
            else { at = RightShift; Near(ref at, Guns.GunFit.Of(gun.GetComponent<ItemAgent_Gun>()).Right, GripOff, 0.12f); face = Quaternion.Euler(RightTurn); elbow = eye.TransformPoint(RightElbow); }
            a.Visible = on;
            if (!on) return;
            a.Mesh = glove;
            float scale = Size;
            Vector3 wristPoint = isLeft ? new Vector3(-0.030f, -0.045f, -0.025f) : new Vector3(0.010f, -0.050f, -0.020f);
            if (pistol)
            {
                a.Mesh = isLeft ? support : trigger;
                float change = isLeft ? Mathf.SmoothStep(0, 1, a.Load) * (Single(current) ? 1 : Path(a.Phase).mag) : 0;
                scale = Mathf.Clamp(fit.HalfW / 0.028f, 0.90f, 1.15f);
                Vector3 anchor = fit.Anchor + new Vector3(0, -0.008f, 0.016f);
                // 支撑手先向左让出握把，接着沿弹匣轴线走，避免横穿握枪手。
                at = Vector3.Lerp(anchor, at + new Vector3(0.040f, -0.003f, -0.018f), change);
                at.x -= 0.054f * Mathf.Sin(change * Mathf.PI);
                face = Quaternion.Slerp(Quaternion.Euler(fit.Rake, 0, 0), face, change);
                wristPoint = isLeft ? new Vector3(-0.051f,-0.085f,-0.024f) : new Vector3(0.043f,-0.077f,-0.061f);
                elbow = eye.TransformPoint(isLeft ? new Vector3(-0.39f,-0.59f,-0.10f) : new Vector3(0.36f,-0.59f,-0.17f));
            }
            a.Hand.SetPositionAndRotation(gun.TransformPoint(at), gun.rotation * face);
            Unscale(a.Hand, scale);
            var wrist = a.Hand.TransformPoint(wristPoint);
            a.Sleeve.SetPositionAndRotation(wrist, Quaternion.LookRotation((wrist - elbow).normalized, eye.up)); Unscale(a.Sleeve, 1.1f);
        }
        /// <summary>装了前握把，它把方块挂到握把下面，方块那一头伸出去老远，照着放手就掉到画面外了。改成量握把自己的模型：整只手握住最上面，虎口顶着护木；很扁的从底下托着。</summary>
        void Foregrip(Arm a, Transform block, Transform gun)
        {
            var g = block.GetComponentInParent<ItemGraphicInfo>(); if (g != null && g.transform == gun) g = null; if (g == null) { a.Grip = null; a.Fist = false; return; }
            if (a.Grip != g)
            {
                var lo = Vector3.one * 99; var hi = -lo; foreach (var f in g.GetComponentsInChildren<MeshFilter>()) { if (f.sharedMesh == null || f.name.StartsWith("FirstPerson_") || f.name.Contains("HitMarker") || f.sharedMesh == none) continue; var b = f.sharedMesh.bounds; for (int i = 0; i < 8; i++) { var p = gun.InverseTransformPoint(f.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1)))); lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); } }
                a.Grip = null; a.Fist = false; if (hi.x < lo.x) return; a.Grip = g; var size = hi - lo; a.Fist = size.y > 0.07f; a.Fore = new Vector3((lo.x + hi.x) / 2, a.Fist ? hi.y : lo.y + 0.01f, (lo.z + hi.z) / 2 - (a.Fist ? 0 : LeftShift.z));
                Debug.Log($"[FirstPerson] 前握把 {g.name} 大小 {size:F3}，{(a.Fist ? "握住" : "托着")}");
            }
            if (!a.Fist) a.Hold = a.Fore;
        }
        /// <summary>换弹走到几成时，手离护木多远（1 是到了弹匣）、弹匣抽出多少（1 是抽到画面外）、拍那一下。</summary>
        internal static (float mag, float down, float slap) Path(float p)
        {
            float S(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, p));
            return (S(0, 0.16f) * (1 - S(0.80f, 0.97f)), S(0.20f, 0.36f) * (1 - S(0.48f, 0.66f)), S(0.72f, 0.75f) * (1 - S(0.75f, 0.79f)) - 1.6f * S(0.67f, 0.71f) * (1 - S(0.71f, 0.74f))); // 插进去以后松开一点，再往上拍一下
        }
        /// <summary>一发一发压的枪：手从下面送一发上来，顶进去，再下去拿。</summary>
        internal static (float mag, float down, float slap) Feed(float p) { float S(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, p)); return (1, 0.4f * (1 - S(0.10f, 0.55f)) + 0.4f * S(0.80f, 1f), 0); }
        // 它的方块放得不对时听规范里的握点。两个差值是在 AK-103 上量的：我们的手套和握点差多少
        static readonly Vector3 HoldOff = new Vector3(-0.019f, 0.055f, 0.043f), GripOff = new Vector3(0, -0.005f, -0.035f);
        static void Near(ref Vector3 at, Guns.Got<Guns.Hand> fit, Vector3 off, float far) { if (fit.Has && Vector3.Distance(at, fit.Value.At + off) > far) at = fit.Value.At + off; }
        /// <summary>抽弹匣的路：先顺着插口抽出一截，再往下往外带出画面。插回去是倒着走。</summary>
        static Vector3 Pull(float down, Guns.MagPart part) { var along = part != null ? part.Down : Vector3.down; float a = Mathf.Clamp01(down / 0.35f), b = Mathf.Clamp01((down - 0.25f) / 0.75f); return along * (0.13f * a) + MagPull * b; }
        float raise, fed = -9; internal static bool Single(ItemAgent_Gun g) => g != null && g.GunItemSetting != null && g.GunItemSetting.reloadMode == ItemSetting_Gun.ReloadModes.singleBullet;
        /// <summary>一发一发压：枪抬高往右倒，停住，每顶进一发轻轻颠一下。</summary>
        Matrix4x4 Raise(Vector3 root, float p)
        {
            if (raise < 1e-3f) return Matrix4x4.identity; float e = Mathf.SmoothStep(0, 1, raise) * (1 - 0.5f * View.Aim), push = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.40f, 0.55f, p)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 0.85f, p)));
            return Matrix4x4.TRS(root + new Vector3(-0.045f, 0.075f + 0.010f * push, 0.08f) * e, Quaternion.Euler((-15 - 2 * push) * e, -8 * e, -30 * e), Vector3.one) * Matrix4x4.Translate(-root);
        }
        static Matrix4x4 Knock(float p, float on)
        {
            float B(float a, float b, float c) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, p)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(b, c, p))); float pull = B(0.20f, 0.27f, 0.40f) * on, seat = B(0.655f, 0.69f, 0.80f) * on;
            if (pull + seat < 1e-3f) return Matrix4x4.identity; var about = new Vector3(0.12f, -0.15f, 0.40f); var turn = Quaternion.Euler(4 * pull - 3 * seat, 0, 3 * pull - 3 * seat);
            return Matrix4x4.TRS(about + new Vector3(0, -0.012f * pull + 0.016f * seat, 0), turn, Vector3.one) * Matrix4x4.Translate(-about);
        }
        static void Unscale(Transform t, float size) { t.localScale = Vector3.one; var s = t.lossyScale; if (s.x > 1e-5f && s.y > 1e-5f && s.z > 1e-5f) t.localScale = new Vector3(size / s.x, size / s.y, size / s.z); }

        void Dress(Arm a, GameObject block)
        {
            Undress(a); a.Block = block; var f = block.GetComponent<MeshFilter>(); a.Old = f.sharedMesh; a.BlockR = block.GetComponent<MeshRenderer>();
            if (glove == null) { glove = Shape.Glove(); support = Shape.Pistol(true); trigger = Shape.Pistol(false); sleeve = Shape.Sleeve(); none = new Mesh { name = "空" }; }
            if (mat == null) { skin = Shape.Skin(); mat = new Material(a.BlockR.sharedMaterial) { name = "FirstPerson_Glove" }; mat.SetTexture("_MainTex", skin); foreach (var (n, v) in new[] { ("_Metallic", 0f), ("_Smoothness", 0.25f) }) if (mat.HasProperty(n)) mat.SetFloat(n, v); if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black); mat.DisableKeyword("_EMISSION"); }
            f.sharedMesh = none;
            a.Hand = Part("Glove"); a.Sleeve = Part("Sleeve");
        }

        // 仅保存变换，不给枪或角色挂渲染器，背包预览也不会复制袖子。
        Transform Part(string n)
        {
            var t = new GameObject("FirstPerson_" + n).transform;
            t.SetParent(transform, false);
            return t;
        }

        MaterialPropertyBlock props;
        internal void Draw(Camera cam, Transform weapon)
        {
            if (mat == null) return;
            props ??= new MaterialPropertyBlock();
            props.Clear();
            if (Glow.On >= 0) Glow.Put(props, mat);
            DrawArm(left, cam, weapon);
            DrawArm(right, cam, weapon);
        }

        void DrawArm(Arm a, Camera cam, Transform weapon)
        {
            if (!a.Visible || a.BlockR == null || !a.BlockR.enabled || !a.Block.activeInHierarchy ||
                current == null || current.transform != weapon) return;
            var rp = new RenderParams(mat) { camera = cam, layer = a.Block.layer,
                renderingLayerMask = a.BlockR.renderingLayerMask, matProps = props,
                receiveShadows = true, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                lightProbeUsage = Glow.On >= 0 ? UnityEngine.Rendering.LightProbeUsage.CustomProvided : UnityEngine.Rendering.LightProbeUsage.BlendProbes };
            Graphics.RenderMesh(rp, a.Mesh, 0, View.Warp * a.Hand.localToWorldMatrix);
            Graphics.RenderMesh(rp, sleeve, 0, View.Warp * a.Sleeve.localToWorldMatrix);
        }
        void Undress(Arm a) { if (a.Hand != null) Destroy(a.Hand.gameObject); if (a.Sleeve != null) Destroy(a.Sleeve.gameObject); if (a.Block != null && a.Old != null) a.Block.GetComponent<MeshFilter>().sharedMesh = a.Old; a.Block = null; a.Old = null; }
        void OnDisable() { Undress(left); Undress(right); if (mat != null) Destroy(mat); if (skin != null) Destroy(skin); mat = null; }
    }

    /// <summary>手套和袖子的网格。单位米，原点在掌心贴着护木底的地方，x 右 y 上 z 枪口。</summary>
    internal static class Shape
    {
        const int Sides = 12; enum C { Glove, Pad, Sleeve, Cuff }
        static readonly Color32[] Colors = { new Color32(205, 172, 122, 255), new Color32(112, 78, 50, 255), new Color32(104, 128, 150, 255), new Color32(62, 74, 90, 255) };
        /// <summary>四块料子：手套布、皮护片、袖子布、袖口。布有经纬，皮有细纹，两头压一道缝线。</summary>
        internal static Texture2D Skin()
        {
            const int N = 128; var t = new Texture2D(N * 4, N, TextureFormat.RGB24, true) { name = "FirstPerson_GloveSkin", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 }; var rnd = new System.Random(5); var px = new Color[N * 4 * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N * 4; x++)
            {
                int c = x / N, u = x % N; float k; float n = (float)rnd.NextDouble() - 0.5f;
                if (c == 1) k = 0.95f + 0.25f * (Mathf.PerlinNoise(u * 0.13f, y * 0.13f) - 0.5f) + 0.05f * n; // 皮
                else { bool over = (u / 3 + y / 3) % 2 == 0; k = (over ? 1.05f : 0.90f) + 0.10f * n; if (c == 2) k *= 1 + 0.18f * (Mathf.PerlinNoise(u * 0.03f + 9, y * 0.09f) - 0.5f) * 2; } // 布，袖子加一点褶
                if (c < 2 && (y % 32 == 5 || y % 32 == 6) && u % 6 < 4) k *= 0.72f; // 缝线
                Color q = Colors[c]; px[y * N * 4 + x] = q * Mathf.Clamp(k, 0, 1.25f);
            }
            t.SetPixels(px); t.Apply(true, true); return t;
        }

        class Made { public List<Vector3> V = new List<Vector3>(); public List<Vector2> U = new List<Vector2>(); public List<int> T = new List<int>(); public Mesh Mesh(string n) { var m = new Mesh { name = n }; m.SetVertices(V); m.SetUVs(0, U); m.SetTriangles(T, 0); m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents(); return m; } }
        /// <summary>沿一串点扫出来的软管，两头收圆。每点给横、竖两个半径；square 越大截面越方。</summary>
        static void Tube(Made m, C color, Vector3 side, float square, params (Vector3 p, float rx, float ry)[] k)
        {
            // 点加密成平滑曲线，两头各加两圈收口
            var ring = new List<(Vector3 p, float rx, float ry)>(); int seg = 4; Vector3 P(int i) => k[Mathf.Clamp(i, 0, k.Length - 1)].p;
            for (int i = 0; i < k.Length - 1; i++) for (int j = 0; j < seg; j++) { float t = j / (float)seg; ring.Add((Curve(P(i - 1), P(i), P(i + 1), P(i + 2), t), Mathf.Lerp(k[i].rx, k[i + 1].rx, t), Mathf.Lerp(k[i].ry, k[i + 1].ry, t))); }
            ring.Add(k[k.Length - 1]); var a = ring[0]; var b = ring[ring.Count - 1]; Vector3 da = (a.p - ring[1].p).normalized, db = (b.p - ring[ring.Count - 2].p).normalized; float ra = Mathf.Min(a.rx, a.ry), rb = Mathf.Min(b.rx, b.ry);
            foreach (var (o, s) in new[] { (0.5f, 0.86f), (0.87f, 0.5f), (1f, 0.02f) }) { ring.Insert(0, (a.p + da * ra * o, a.rx * s, a.ry * s)); ring.Add((b.p + db * rb * o, b.rx * s, b.ry * s)); }
            int first = m.V.Count; Vector3 sideNow = side;
            for (int i = 0; i < ring.Count; i++)
            {
                var d = (ring[Mathf.Min(i + 1, ring.Count - 1)].p - ring[Mathf.Max(i - 1, 0)].p).normalized; var x = Vector3.ProjectOnPlane(sideNow, d).normalized; sideNow = x; var y = Vector3.Cross(d, x);
                for (int s = 0; s < Sides; s++) { float w = s * Mathf.PI * 2 / Sides, c = Mathf.Cos(w), n = Mathf.Sin(w), q = Mathf.Pow(Mathf.Pow(Mathf.Abs(c), square) + Mathf.Pow(Mathf.Abs(n), square), -1f / square); m.V.Add(ring[i].p + x * (c * q * ring[i].rx) + y * (n * q * ring[i].ry)); m.U.Add(new Vector2(((int)color + 0.15f + 0.7f * Mathf.Abs(s - Sides / 2f) / (Sides / 2f)) / 4f, i / (float)(ring.Count - 1))); }
            }
            for (int i = 0; i < ring.Count - 1; i++) for (int s = 0; s < Sides; s++) { int p = first + i * Sides + s, q = first + i * Sides + (s + 1) % Sides; m.T.AddRange(new[] { p, q, p + Sides, q, q + Sides, p + Sides }); }
        }
        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) => 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>托着护木的手：掌在下面，四指从外侧绕上来，拇指搭在里侧朝前。绕 x 转 90 度就是握着握把的手。</summary>
        internal static Mesh Glove()
        {
            var m = new Made();
            Tube(m, C.Glove, V(1, 0, 0), 3.2f, (V(-0.004f, -0.026f, -0.046f), 0.034f, 0.017f), (V(0, -0.027f, 0), 0.040f, 0.019f), (V(0.002f, -0.026f, 0.044f), 0.036f, 0.016f)); // 掌
            Tube(m, C.Pad, V(1, 0, 0), 3.2f, (V(-0.002f, -0.041f, -0.030f), 0.026f, 0.008f), (V(0, -0.043f, 0.030f), 0.029f, 0.008f)); // 手背的护片
            for (int i = 0; i < 4; i++)
            {
                float z = 0.039f - 0.026f * i, l = i == 0 ? 0.94f : i == 3 ? 0.86f : 1f, r = i == 3 ? 0.0115f : 0.013f;
                Tube(m, C.Glove, V(0, 0, 1), 2.4f, (V(0.026f, -0.030f, z), r, r), (V(0.047f * l + 0.004f, -0.016f, z), r * 1.04f, r), (V(0.053f, 0.010f * l, z), r, r * 0.96f), (V(0.045f, 0.030f * l, z + 0.002f), r * 0.92f, r * 0.9f)); // 指
                Tube(m, C.Pad, V(0, 0, 1), 3f, (V(0.044f, -0.029f, z), r * 0.8f, 0.007f), (V(0.060f, -0.014f, z), r * 0.8f, 0.006f)); // 指节护片
            }
            Tube(m, C.Glove, V(0, 0, 1), 2.6f, (V(-0.020f, -0.030f, -0.026f), 0.019f, 0.017f), (V(-0.042f, -0.018f, -0.004f), 0.0175f, 0.0160f), (V(-0.046f, -0.004f, 0.022f), 0.0160f, 0.0145f), (V(-0.041f, 0.004f, 0.042f), 0.0145f, 0.0130f)); // 拇指
            Tube(m, C.Glove, V(1, 0, 0), 2.4f, (V(-0.008f, -0.030f, -0.020f), 0.030f, 0.018f), (V(-0.030f, -0.045f, -0.025f), 0.031f, 0.026f)); // 腕
            return m.Mesh("手套");
        }
        // 枪柄后上缘为虎口。两手的指节错开，左手托在右手下方，食指伸到护圈旁。
        internal static Mesh Pistol(bool left)
        {
            var m = new Made();
            float s = left ? -1 : 1;
            float dy = left ? -0.019f : 0;
            float dz = left ? 0.030f : 0;
            Vector3 At(float x, float y, float z) => V(s*x, y+dy, z+dz);
            Tube(m, C.Glove, Vector3.right, 2.8f,
                (At(0.043f,-0.076f,-0.060f),0.031f,0.028f),
                (At(0.033f,-0.042f,-0.039f),0.028f,0.034f),
                (At(0.037f,-0.035f,0.009f),0.019f,0.037f));
            Tube(m, C.Pad, Vector3.up, 2.6f,
                (At(0.061f,-0.056f,-0.044f),0.020f,0.005f),
                (At(0.055f,-0.038f,0.004f),0.025f,0.006f));
            for(int i=0; i<4; i++)
            {
                float y = -0.007f - 0.023f*i;
                float edge = i==3 ? 0.040f : 0.053f;
                if (!left && i==0)
                    Tube(m,C.Glove,Vector3.up,2.4f,
                        (At(0.037f,y,0.004f),0.012f,0.012f),
                        (At(0.039f,y,0.058f),0.012f,0.012f),
                        (At(0.031f,y-0.005f,0.096f),0.010f,0.010f));
                else
                    Tube(m,C.Glove,Vector3.up,2.4f,
                        (At(0.037f,y,0.002f),0.012f,0.013f),
                        (At(0.036f,y,edge-0.015f),0.012f,0.012f),
                        (At(0.016f,y,edge),0.012f,0.012f),
                        (At(-0.019f,y,edge-0.001f),0.011f,0.011f));
            }
            if (left)
                Tube(m,C.Glove,Vector3.up,2.4f,
                    (At(0.051f,-0.044f,-0.044f),0.019f,0.018f),
                    (At(0.048f,0.010f,0.005f),0.016f,0.015f),
                    (At(0.037f,0.019f,0.064f),0.012f,0.013f));
            else
                Tube(m,C.Glove,Vector3.up,2.4f,
                    (At(0.035f,-0.040f,-0.053f),0.026f,0.020f),
                    (At(0,-0.012f,-0.050f),0.018f,0.015f),
                    (At(-0.036f,-0.003f,-0.034f),0.015f,0.015f),
                    (At(-0.040f,0.007f,0.015f),0.013f,0.014f));
            return m.Mesh(left ? "托枪手" : "握枪手");
        }

        /// <summary>袖子：原点在手腕，往 -z 长到胳膊肘。</summary>
        internal static Mesh Sleeve()
        {
            var m = new Made(); Tube(m, C.Pad, V(1, 0, 0), 2.6f, (V(0, 0, 0.012f), 0.034f, 0.030f), (V(0, 0, -0.022f), 0.036f, 0.032f)); Tube(m, C.Cuff, V(1, 0, 0), 2.6f, (V(0, 0, -0.026f), 0.040f, 0.036f), (V(0, 0, -0.046f), 0.041f, 0.037f));
            var ps = new List<(Vector3, float, float)>(); for (int i = 0; i <= 14; i++) { float z = -0.044f - i * 0.036f, f = i % 3 == 1 ? 1.05f : i % 3 == 2 ? 0.97f : 1f, r = Mathf.Lerp(0.039f, 0.062f, i / 14f) * f; ps.Add((V(Mathf.Sin(i * 1.7f) * 0.0015f, Mathf.Cos(i * 2.3f) * 0.0015f, z), r, r * 0.92f)); } Tube(m, C.Sleeve, V(1, 0, 0), 2.2f, ps.ToArray()); return m.Mesh("袖子");
        }
    }
}
