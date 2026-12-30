using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using UnityEngine; using UnityEngine.Rendering;
namespace FirstPerson
{
    /// <summary>
    /// 枪和手用自己的视野。第一人称模组里枪和场景共用 70 度，离眼睛近的枪尾、机匣盖被拉得又宽又长。
    /// 做法：视野变窄和「沿镜头方向把深度压扁」画出来一模一样，所以不加镜头，只把枪和手的每块网格换个矩阵再画一遍。原来那块改成只投影子。
    /// 枪的真实位置一点没动，弹道、瞄准、别的模组读到的都是原样；画面正中那条线压扁以后还在正中，瞄准线不会偏。
    /// </summary>
    [DefaultExecutionOrder(30000)] // 它在 10000 摆枪，我们的手在 20000
    internal class View : MonoBehaviour
    {
        /// <summary>竖着的视野（度）和整把枪往前推多少（米）。推远了，枪尾和照门的大小才差得少。</summary>
        internal static float HipFov = 48, HipPush = 0.12f, AimFov = 37, AimPush = 0.42f, RailPush = 0.70f, DotFov = 42, DotPush = 0.10f, GlassFov = 42, GlassPush = 0.13f;
        internal Type Controller; internal Func<object> Me; internal Hands Hands; internal static float Aim; internal static bool Tube, Rail; internal static Matrix4x4 Warp = Matrix4x4.identity;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static; FieldInfo aimed;
        readonly Dictionary<Renderer, ShadowCastingMode> mine = new Dictionary<Renderer, ShadowCastingMode>(); readonly List<MeshRenderer> all = new List<MeshRenderer>(); readonly List<Material> mats = new List<Material>(); readonly List<Renderer> gone = new List<Renderer>(); MaterialPropertyBlock block; Transform held;
        internal Guns.MagPart Mag; Renderer magFrom; Transform[] magWhole; Material dark; float look; bool told; Matrix4x4 magTo = Matrix4x4.identity;

        /// <summary>这把枪的弹匣：和枪身一块的拆成两块画，本来就单独的整个挪。换枪、换皮以后重新认。</summary>
        void Find(ItemAgent_Gun gun)
        {
            if (Time.unscaledTime < look) return; look = Time.unscaledTime + 0.5f; var m = Hands.Single(gun) ? null : Guns.GunFit.Magazine(gun); if (m == null && Mag == null && told) return; told = true; if (m != null && ReferenceEquals(m, Mag)) return; Mag = m; magFrom = m?.From != null ? m.From.GetComponent<Renderer>() : null; magWhole = m?.Whole.Select(f => f.transform).ToArray();
            Debug.Log("[FirstPerson] " + gun.name + (m == null ? " 没有能拿下来的弹匣，换弹只动手" : " 弹匣：" + m.How + "，插口 " + m.At.ToString("F3")));
        }

        // 原版迷雾按平面裁剪。仅在第一人称摄像机剔除之前，借用正常角色层
        // 绘制有明显高度差、在视距内而且有实际视线的活敌人。不调用 Show，
        // 不改 Hidden、AI、碰撞和伤害规则。每个相机绘制结束即还原。
        readonly Collider[] nearby = new Collider[192];
        readonly RaycastHit[] blockers = new RaycastHit[32];
        readonly List<CharacterMainControl> candidates = new List<CharacterMainControl>();
        readonly List<Renderer> body = new List<Renderer>();
        readonly List<GameObject> borrowed = new List<GameObject>();
        int hiddenLayer;
        int normalLayer;
        Camera borrowedCamera;
        FogOfWarManager fogManager;
        float nextFog;
        static readonly HarmonyLib.AccessTools.FieldRef<FogOfWarManager, float> FogDistance = ReadDistance();
        static HarmonyLib.AccessTools.FieldRef<FogOfWarManager, float> ReadDistance()
        {
            try { return HarmonyLib.AccessTools.FieldRefAccess<FogOfWarManager, float>("viewDistance"); }
            catch { return null; }
        }
        float nextScan;
        Vector3 lastScan;
        void OnEnable()
        {
            hiddenLayer = LayerMask.NameToLayer("SpecialCamera");
            normalLayer = LayerMask.NameToLayer("Character");
            RenderPipelineManager.beginCameraRendering += BeforeCull;
            RenderPipelineManager.endCameraRendering += AfterDraw;
        }

        // 前置模组 FirstPersonCamera 的 HideCustomFaceParts 对 CustomFaceInstance 的多个公开字段
        // （eyePart/eyebrowPart/hairSocket/tailPart/mainRenderers 等）误用了 GetProperty，反射返回 null；
        // 第一人称下触发换脸或重建面部部件后，新生成的眼球等网格仍保持开启，直接浮在镜头前。
        // 仅在第一人称主相机与倍镜相机裁剪前临时 forceRenderingOff，绘制结束即还原，
        // 不改动 enabled、不干扰立绘/俯视/其他相机，停用本模组后零残留。
        readonly List<Renderer> faceHidden = new List<Renderer>();
        readonly List<Renderer> faceScratch = new List<Renderer>();
        Camera faceCamera;
        Func<string, int, int> loadInt;
        bool loadIntLooked;
        float nextHideRead;
        bool hideFace = true, hideHair = true, hideEyes = true, hideEyebrows = true, hideMouth = true, hideTail = true;

        void AfterDraw(ScriptableRenderContext _, Camera camera)
        {
            if (camera == borrowedCamera) RestoreLayers();
            if (camera == faceCamera) RestoreFace();
        }

        void RestoreFace()
        {
            faceCamera = null;
            foreach (var r in faceHidden)
                if (r != null) r.forceRenderingOff = false;
            faceHidden.Clear();
        }

        void ReadHideOptions()
        {
            if (Time.unscaledTime < nextHideRead) return;
            nextHideRead = Time.unscaledTime + 0.5f;
            if (!loadIntLooked && Controller != null)
            {
                loadIntLooked = true;
                try
                {
                    var asm = Controller.Assembly;
                    var helper = asm.GetType("FirstPersonCamera.Utilities.OptionsHelper") ?? asm.GetTypes().FirstOrDefault(t => t.Name == "OptionsHelper");
                    var m = helper?.GetMethod("LoadInt", Any, null, new[] { typeof(string), typeof(int) }, null);
                    if (m != null && m.IsStatic)
                        loadInt = Delegate.CreateDelegate(typeof(Func<string, int, int>), m, false) as Func<string, int, int>;
                }
                catch { loadInt = null; }
            }
            if (loadInt == null) return;
            try
            {
                hideFace = loadInt("FirstPersonCamera_HideFace", 1) == 1;
                hideHair = loadInt("FirstPersonCamera_HideHair", 1) == 1;
                hideEyes = loadInt("FirstPersonCamera_HideFaceEyes", 1) == 1;
                hideEyebrows = loadInt("FirstPersonCamera_HideFaceEyebrows", 1) == 1;
                hideMouth = loadInt("FirstPersonCamera_HideFaceMouth", 1) == 1;
                hideTail = loadInt("FirstPersonCamera_HideFaceTail", 1) == 1;
            }
            catch { }
        }

        void HideFaceRenderer(Renderer r, Camera camera)
        {
            if (r == null || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || r is LineRenderer) return;
            faceCamera = camera;
            r.forceRenderingOff = true;
            faceHidden.Add(r);
        }

        void HideFaceTransform(Transform root, Camera camera)
        {
            if (root == null) return;
            faceScratch.Clear();
            root.GetComponentsInChildren(false, faceScratch);
            for (int i = 0; i < faceScratch.Count; i++) HideFaceRenderer(faceScratch[i], camera);
        }

        void HideFacePart(CustomFacePartUtility part, Camera camera)
        {
            var inst = part != null ? part.PartInstance : null;
            if (inst == null) return;
            if (inst.renderers != null)
                for (int i = 0; i < inst.renderers.Count; i++) HideFaceRenderer(inst.renderers[i], camera);
            HideFaceTransform(inst.transform, camera);
        }

        void HideFaceForCamera(CharacterMainControl main, Camera camera)
        {
            var model = main.characterModel;
            var face = model != null ? model.CustomFace : null;
            if (face == null) return;
            ReadHideOptions();
            if (hideEyes) HideFacePart(face.eyePart, camera);
            if (hideEyebrows) HideFacePart(face.eyebrowPart, camera);
            if (hideHair) { HideFacePart(face.hairPart, camera); HideFaceTransform(face.hairSocket, camera); }
            if (hideMouth) HideFacePart(face.mouthPart, camera);
            if (hideTail) HideFacePart(face.tailPart, camera);
            if (hideFace && face.mainRenderers != null)
                for (int i = 0; i < face.mainRenderers.Length; i++) HideFaceRenderer(face.mainRenderers[i], camera);
        }

        void RestoreLayers()
        {
            borrowedCamera = null;
            foreach (var go in borrowed)
                if (go != null && go.layer == normalLayer) go.layer = hiddenLayer;
            borrowed.Clear();
        }

        bool ClearRay(Vector3 eye, Vector3 point, Transform target, Transform player)
        {
            var direction = point - eye;
            float length = direction.magnitude;
            if (length < 0.15f) return false;
            int count = Physics.RaycastNonAlloc(eye, direction / length, blockers, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count >= blockers.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var col = blockers[i].collider;
                var t = col.transform;
                if (t.IsChildOf(target) || t.IsChildOf(player)) continue;
                // 农场山顶绳栏有两层封住空隙的移动碰撞盒。只有这种镂空栏杆交给正常深度测试；
                // 木桩本体仍写入深度，墙、门、楼板和其他未知碰撞体都保守阻挡。
                if (col.gameObject.layer == 0 && col.name.StartsWith("Col_RopeFence_", StringComparison.Ordinal)) continue;
                return false;
            }
            return true;
        }

        void BeforeCull(ScriptableRenderContext context, Camera camera)
        {
            if (borrowed.Count != 0) RestoreLayers();
            if (faceHidden.Count != 0) RestoreFace();
            if (!camera || First == null || !First()) return;
            var main = CharacterMainControl.Main;
            var mainCamera = Camera.main;
            if (mainCamera == null || main == null) return;
            var controlled = LevelManager.Instance != null ? LevelManager.Instance.ControllingCharacter : null;
            if (controlled != null && controlled != main) return;
            if (pip == null && Controller != null) pip = Controller.GetField("proceduralScopeCamera", Any);
            bool isFirstCamera = camera == mainCamera || (pip != null && Me != null && Me() is object cameraOwner && pip.GetValue(cameraOwner) as Camera == camera);
            if (!isFirstCamera) return;
            if (!main.Health || !main.Health.IsDead) HideFaceForCamera(main, camera);
            if (hiddenLayer < 0 || normalLayer < 0 || Push.Busy || !LevelManager.Instance || !LevelManager.Instance.IsRaidMap) return;
            if (!main.Health || main.Health.IsDead) return;
            if ((camera.cullingMask & (1 << normalLayer)) == 0 || (camera.cullingMask & (1 << hiddenLayer)) != 0) return;
            var eye = mainCamera.transform.position;
            var fow = fogManager;
            if (fow == null && Time.unscaledTime >= nextFog)
            {
                nextFog = Time.unscaledTime + 2f;
                fogManager = fow = FindObjectOfType<FogOfWarManager>();
            }
            float distance = Mathf.Min(main.ViewDistance, mainCamera.farClipPlane);
            if (fow != null && FogDistance != null && FogDistance(fow) > 0)
                distance = Mathf.Min(distance, FogDistance(fow));
            if (distance <= 0f) return;
            if (Time.unscaledTime >= nextScan || (lastScan-eye).sqrMagnitude > 4f)
            {
                lastScan = eye;
                nextScan = Time.unscaledTime + 0.12f;
                candidates.Clear();
                int count = Physics.OverlapSphereNonAlloc(eye, distance, nearby,
                    Duckov.Utilities.GameplayDataSettings.Layers.damageReceiverLayerMask, QueryTriggerInteraction.Collide);
                for (int i = 0; i < count; i++)
                {
                    var col = nearby[i]; nearby[i] = null;
                    if (col == null || !col.TryGetComponent<DamageReceiver>(out var receiver) || receiver.health == null) continue;
                    var actor = receiver.health.TryGetCharacter();
                    if (actor != null && actor != main && !candidates.Contains(actor) && Team.IsEnemy(main.Team, actor.Team))
                        candidates.Add(actor);
                }
            }

            foreach (var target in candidates)
            {
                if (target == null || !target.gameObject.activeInHierarchy || !target.Health || target.Health.IsDead ||
                    !target.Hidden || !target.characterModel || target.characterModel.invisable ||
                    !Team.IsEnemy(main.Team, target.Team)) continue;
                Vector3 feet = target.transform.position;
                if (Mathf.Abs(feet.y - main.transform.position.y) < 0.55f) continue;
                Vector3 chest = feet + Vector3.up * 0.70f;
                if ((chest-eye).sqrMagnitude > distance*distance) continue;
                var screen = camera.WorldToViewportPoint(chest);
                if (screen.z < 0.05f || screen.x < 0f || screen.x > 1f || screen.y < 0f || screen.y > 1f) continue;
                // 平台边沿可能只露出头部。用实际头部碰撞体核对遮挡，身体仍受深度测试裁剪。
                if (!ClearRay(eye, chest, target.transform, main.transform))
                {
                    var socket = target.characterModel.HelmatSocket;
                    var head = socket != null ? socket.GetComponentInChildren<HeadCollider>() : null;
                    if (head == null || !head.TryGetComponent<Collider>(out var hitbox) || !hitbox.enabled ||
                        !ClearRay(eye, hitbox.bounds.center, target.transform, main.transform)) continue;
                }
                target.GetComponentsInChildren(false, body);
                foreach (var r in body)
                {
                    if (r == null || !r.enabled || r.forceRenderingOff || r.gameObject.layer != hiddenLayer ||
                        (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) || r.TryGetComponent<Collider>(out _)) continue;
                    borrowedCamera = camera;
                    borrowed.Add(r.gameObject);
                    r.gameObject.layer = normalLayer;
                }
            }
        }

        // 戴上原版头灯时，将第一人称网格沿相机射线等比收进灯源后方。
        // 透视投影和镜片视野不变，世界照明、远处武器和其他摄像机不受影响。
        Transform lampSocket;
        Light headSpot;
        float nextLamp;
        float LampDepth(CharacterMainControl main)
        {
            var helmet = main.HelmatSlot()?.Content;
            var socket = main.characterModel != null ? main.characterModel.HelmatSocket : null;
            if (helmet == null || helmet.TypeID != 138 || socket == null)
            {
                lampSocket = null; headSpot = null;
                return 1f;
            }
            if (lampSocket != socket || (headSpot == null && Time.unscaledTime >= nextLamp))
            {
                lampSocket = socket;
                headSpot = null;
                nextLamp = Time.unscaledTime + 0.25f;
                foreach (var light in socket.GetComponentsInChildren<Light>(true))
                    if (light.type == LightType.Spot) { headSpot = light; break; }
            }
            return headSpot != null && headSpot.isActiveAndEnabled && headSpot.intensity > 0f ? 0.23f : 1f;
        }

        void LateUpdate()
        {
            var main = CharacterMainControl.Main; var gun = main != null ? main.GetGun() : null; var cam = Camera.main; var me = Me?.Invoke();
            if (gun != null && First != null) Keep(gun);
            if (Push.Busy || gun == null || cam == null || me == null || !First()) { Undo(); return; } if (held != gun.transform) { Undo(); held = gun.transform; look = 0; told = false; Mag = null; magFrom = null; magWhole = null; } Find(gun);
            aimed ??= Controller.GetField("adsPoseBlend", Any); Aim = aimed != null ? Mathf.Clamp01((float)aimed.GetValue(me)) : 0; float w = Mathf.SmoothStep(0, 1, Aim);
            var slot = gun.Item != null ? gun.Item.Slots?["Scope"] : null; int sight = slot != null && slot.Content != null ? slot.Content.TypeID : 0; bool dot = Clean.IsDot(sight), glass = Tube || sight != 0 && !dot; // 装了瞄具就凑近看，机瞄要推远才不挡
            float fov = Mathf.Lerp(HipFov, glass ? GlassFov : dot ? DotFov : AimFov, w), push = Mathf.Lerp(HipPush, glass ? GlassPush : dot ? DotPush : Rail ? RailPush : AimPush, w), k = Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Tan(fov * Mathf.Deg2Rad / 2);
            var eye = Matrix4x4.TRS(cam.transform.position, cam.transform.rotation, Vector3.one); Pin(me, gun); Glow.Update(cam.transform); var kick = Hands != null ? Hands.Kick : Matrix4x4.identity;
            var pose = Matrix4x4.Scale(new Vector3(1, 1, 1 / k)) * Matrix4x4.Translate(new Vector3(0, 0, push)) * kick * eye.inverse;
            float depth = LampDepth(main);
            var worldPose = eye * pose;
            Warp = depth == 1f ? worldPose : eye * Matrix4x4.Scale(Vector3.one * depth) * pose;
            magTo = Mag != null && Hands != null ? held.localToWorldMatrix * Hands.MagMove * held.worldToLocalMatrix : Matrix4x4.identity; bool moved = Mag != null && Hands != null && Hands.MagOut > 0.001f;
            tube ??= Controller.GetField("proceduralScopeRoot", Any); var own = tube?.GetValue(me) as GameObject; stub = own != null && own.activeInHierarchy && !own.transform.IsChildOf(gun.transform);
            gun.GetComponentsInChildren(false, all); foreach (var r in all) Draw(r, cam, moved);
            if (stub) { own.GetComponentsInChildren(false, all); stub = false; foreach (var r in all) Draw(r, cam, moved); } // 老编号的倍镜，镜筒和镜片是它另造的，不挂在枪下面。漏了它，枪往前推，镜筒留在眼前
            if (Hands != null) Hands.Draw(cam, held);
            Zoom(me, cam); Flash(gun.muzzle, worldPose);
        }
        internal Func<bool> First; bool stub; FieldInfo tube, lens, pip, times, now, wider;

        /// <summary>镜内画面贴满镜片，镜片在屏幕上多大，看着就放大多少。枪推远以后镜片小了，两倍镜只剩一倍。这里按镜片现在的大小倒推镜内镜头该开多宽，标几倍就是几倍。</summary>
        void Zoom(object me, Camera cam)
        {
            lens ??= Controller.GetField("proceduralScopeLensSurfaceRenderer", Any); pip ??= Controller.GetField("proceduralScopeCamera", Any); times ??= Controller.GetField("proceduralScopeMagnification", Any); now ??= Controller.GetField("currentWeaponAnimationProfile", Any);
            if (!(lens?.GetValue(me) is Renderer r) || r == null || !(pip?.GetValue(me) is Camera c) || c == null || !(times?.GetValue(me) is float x) || x < 1) return;
            var m = cam.transform.worldToLocalMatrix * Warp * r.transform.localToWorldMatrix; Vector2 At(Vector3 p) { p = m.MultiplyPoint3x4(p); return new Vector2(p.x, p.y) / p.z; } if (m.MultiplyPoint3x4(Vector3.zero).z < 0.01f) return;
            float size = Mathf.Max((At(Vector3.right * 0.05f) - At(Vector3.zero)).magnitude, (At(Vector3.up * 0.05f) - At(Vector3.zero)).magnitude) / 0.05f; // 镜片是半径为 1 的圆，边上正好是贴图的边
            var p = now?.GetValue(me); if (p != null) wider ??= p.GetType().GetField("scopeRenderFovScale"); float own = p != null && wider?.GetValue(p) is float f ? Mathf.Clamp(f, 0.25f, 4) : 1; c.fieldOfView = Mathf.Clamp(2 * Mathf.Atan(size / x * own) * Mathf.Rad2Deg, 1, 90);
        }

        void Draw(MeshRenderer r, Camera cam, bool moved)
        {
            if (!r.enabled || r.forceRenderingOff || r.name.Contains("HitMarker")) return; /* 激光落点的红点挂在枪下面，可它在场景里，不跟枪一起变 */ var f = r.GetComponent<MeshFilter>(); var mesh = f != null ? f.sharedMesh : null; if (mesh == null) return;
            if (r.shadowCastingMode != ShadowCastingMode.ShadowsOnly) { mine[r] = r.shadowCastingMode; r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; } else if (!mine.ContainsKey(r)) return; // 本来就只投影子的，不是给人看的
            if (stub && (mesh.name.StartsWith("Cylinder") || mesh.name.StartsWith("Cube"))) return; // 带等级的倍镜，原版只拿一根白圆筒占位。有另造的镜子时不画它，不然端着枪眼前就横着一根筒
            r.GetSharedMaterials(mats); block ??= new MaterialPropertyBlock(); if (r.HasPropertyBlock()) r.GetPropertyBlock(block); else block.Clear(); bool lit = Glow.On >= 0; var m = Warp * r.localToWorldMatrix; int subs = mesh.subMeshCount; bool split = moved && r == magFrom;
            if (moved && magWhole != null) foreach (var t in magWhole) if (t != null && r.transform.IsChildOf(t)) { m = Warp * magTo * r.localToWorldMatrix; break; }
            for (int i = 0; i < mats.Count; i++)
            {
                if (mats[i] == null) continue; if (lit) Glow.Put(block, mats[i]); var rp = new RenderParams(mats[i]) { camera = cam, layer = r.gameObject.layer, renderingLayerMask = r.renderingLayerMask, receiveShadows = r.receiveShadows, shadowCastingMode = ShadowCastingMode.Off, matProps = block, lightProbeUsage = lit ? LightProbeUsage.CustomProvided : LightProbeUsage.BlendProbes };
                if (split)
                {
                    int s = Mathf.Min(i, subs - 1); Graphics.RenderMesh(rp, Mag.Body, s, m); if (Mag.Mag.GetIndexCount(s) > 0) Graphics.RenderMesh(rp, Mag.Mag, s, Warp * magTo * r.localToWorldMatrix); if (i > 0 || Mag.Cap == null) continue;
                    if (dark == null) { dark = new Material(mats[i]); if (dark.HasProperty("_Tint")) dark.SetColor("_Tint", new Color(0.02f, 0.02f, 0.02f)); foreach (var n in new[] { "_Metallic", "_Smoothness" }) if (dark.HasProperty(n)) dark.SetFloat(n, 0); }
                    rp.material = dark; rp.matProps = null; Graphics.RenderMesh(rp, Mag.Cap, 0, Warp * held.localToWorldMatrix); continue;
                }
                Graphics.RenderMesh(rp, mesh, Mathf.Min(i, subs - 1), m);
            }
        }

        /// <summary>它有一层保护：开画前把枪钉回第一人称的位置，免得别的模组在最后关头挪枪。可这层保护退出第一人称就清掉，只有换枪才重新登记；切回来还是同一把枪时就没了，
        /// 皮肤商城给枪做的后坐动作会把枪拉回鸭子手上，看着像往右下掉了一截。这里发现没登记就替它登记。</summary>
        void Pin(object me, ItemAgent_Gun gun)
        {
            if (pinned == null) { if (noPin) return; pinned = Controller.GetField("fullRateViewModelGun", Any); pin = Controller.GetMethod("RefreshWeaponViewModelFullRateGuard", Any); if (pinned == null || pin == null) { noPin = true; pinned = null; Debug.LogWarning("[FirstPerson] 找不到它钉枪的那层保护，切换视角后枪可能会偏"); return; } }
            if (Time.unscaledTime < pinAt || ReferenceEquals(pinned.GetValue(me), gun)) return; pinAt = Time.unscaledTime + 0.2f; pin.Invoke(me, new object[] { gun });
        }
        FieldInfo pinned; MethodInfo pin; bool noPin; float pinAt;

        /// <summary>枪口的火光挂在真枪口上，跟着画面里的枪口走。真枪口不动，子弹从那里出。</summary>
        void Flash(Transform muzzle, Matrix4x4 pose) { if (muzzle == null) return; var at = pose.MultiplyPoint3x4(muzzle.position); foreach (Transform c in muzzle) if (c.GetComponentInChildren<ParticleSystem>() != null || c.GetComponent<Light>() != null) c.position = at; }

        /// <summary>它进、出第一人称时都把手里的网格一律打开，枪上本来藏着的（换过外形的原版枪身、装了配件该藏的零件）会露出来，和看得见的叠在一起。平时记着哪些是藏着的，切换后藏回去。
        /// 「~」开头的是皮肤商城的枪模，精细版和简化版由它自己换，不管；激光点一闪一闪，也不管。</summary>
        void Keep(ItemAgent_Gun gun)
        {
            bool now = First(); if (gun != kept) { kept = gun; was = now; off.Clear(); again = 0; noted = Time.unscaledTime + 0.3f; } if (now != was) { was = now; again = 20; }
            if (again > 0) { again--; foreach (var r in off) if (r != null && r.enabled) r.enabled = false; noted = Time.unscaledTime + 0.25f; return; }
            if (Time.unscaledTime < noted) return; noted = Time.unscaledTime + 0.25f; gun.GetComponentsInChildren(true, any); off.Clear(); if (!any.Exists(r => r.enabled && !r.name.StartsWith("FirstPerson_") && !r.name.StartsWith("FPC_"))) return; /* 拔枪那一下它会把整把枪先藏起来，这时候记就全记错了 */ foreach (var r in any) if (!r.enabled && r.name[0] != '~' && !r.name.StartsWith("FirstPerson_") && !r.name.StartsWith("FPC_") && !r.name.Contains("HitMarker")) off.Add(r);
        }
        readonly List<MeshRenderer> any = new List<MeshRenderer>(), off = new List<MeshRenderer>(); float noted; int again; bool was; ItemAgent_Gun kept;

        void Undo() { if (mine.Count == 0) { held = null; return; } foreach (var kv in mine) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value; mine.Clear(); held = null; Warp = Matrix4x4.identity; }
        void OnDisable() { RenderPipelineManager.beginCameraRendering -= BeforeCull; RenderPipelineManager.endCameraRendering -= AfterDraw; RestoreLayers(); RestoreFace(); candidates.Clear(); body.Clear(); faceScratch.Clear(); Undo(); if (dark != null) Destroy(dark); }
    }
}
