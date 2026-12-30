using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.Utilities;
using HarmonyLib;
using SkinShop;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FirstPerson
{
    /// <summary>
    /// 第一人称矮掩体视线穿透：
    /// 敌人躲在沙袋、矮墙、木箱、路障这类矮掩体后时，只要玩家眼睛沿子弹真实方向（含散布/霰弹单颗弹丸）
    /// 没有碰到该矮掩体看得见的 3D 模型，就把该矮掩体放进这颗子弹的 damagedObjects，同时把枪口弹道收敛到
    /// 眼睛真正瞄着的后方目标。
    /// - 看得见的沙袋本体挡住的部分仍打不穿；墙、门、车、地形永不放行；原版已放行的情况照旧。
    /// - 模型不可读（mesh.isReadable == false）时通过 MeshRead.Of 从 GPU 读回顶点与索引并建静态 BVH 缓存；
    ///   读不到时（如无画面模式）退回 Mesh.bounds 局部包围盒。
    /// - 仅对主角、第一人称生效；俯视和敌人规则完全不变。
    /// </summary>
    internal sealed class CoverSight : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        const string HarmonyId = "FirstPerson.CoverSight";
        const float MaxConvergeAngleDeg = 12f;

        /// <summary>运行开关（默认开；测试做改前/改后对照时可临时关掉）。</summary>
        internal static bool Active = true;

        struct VisualPart
        {
            public Transform Transform;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Mesh Mesh;
            public CoverMath.MeshBvh Bvh; // null 表示回退到 Mesh.bounds 局部包围盒
        }

        static Harmony harmony;
        static bool patched;
        static bool failed;
        static bool localCoopBound;
        static Func<bool> isFirst;
        static Func<CharacterMainControl> getRealMain = DefaultMain;

        // 零反射字段访问委托（安装时一次解析）
        static AccessTools.FieldRef<Projectile, Vector3> fProjDir;
        static AccessTools.FieldRef<Projectile, Vector3> fProjVel;
        static AccessTools.FieldRef<Projectile, List<GameObject>> fProjDamaged;

        // 缓存：Mesh -> BVH（跨场景复用，因为同一类沙袋/木箱共享同一个 Mesh 资产），Collider -> 视觉部件（换场景清空）
        static readonly Dictionary<Mesh, CoverMath.MeshBvh> meshBvhCache = new Dictionary<Mesh, CoverMath.MeshBvh>();
        static readonly HashSet<Mesh> meshReadFailed = new HashSet<Mesh>();
        static readonly Dictionary<int, VisualPart[]> colliderVisualCache = new Dictionary<int, VisualPart[]>();

        // 复用的射线缓冲区（热路径零堆分配）
        static readonly RaycastHit[] eyeHits = new RaycastHit[64];
        static readonly RaycastHit[] muzzleHits = new RaycastHit[64];
        static readonly Collider[] overlapCols = new Collider[32];

        static Projectile lastHandledBullet;
        static int lastHandledFrame = -1;

        float nextTry;

        internal static void Attach(GameObject host)
        {
            if (host != null && host.GetComponent<CoverSight>() == null)
                host.AddComponent<CoverSight>();
        }

        internal static void Detach(GameObject host)
        {
            if (host != null)
            {
                var c = host.GetComponent<CoverSight>();
                if (c != null) Destroy(c);
            }
            Uninstall();
        }

        /// <summary>供 Recoil.Meet 检查：这颗子弹已由 CoverSight 按视觉掩体收敛过，不要再用纯碰撞体射线覆盖方向。</summary>
        internal static bool Handled(Projectile b) => b != null && ReferenceEquals(b, lastHandledBullet) && lastHandledFrame == Time.frameCount;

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
            colliderVisualCache.Clear();
            meshBvhCache.Clear();
            meshReadFailed.Clear();
            lastHandledBullet = null;
            if (patched) TryBindLocalCoop();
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
                var firstDel = Delegate.CreateDelegate(typeof(Func<bool>), mIsFirst, false) as Func<bool>;
                if (firstDel == null)
                {
                    failed = true;
                    return;
                }

                var mShoot = typeof(ItemAgent_Gun).GetMethod("ShootOneBullet", Any, null, new[] { typeof(Vector3), typeof(Vector3), typeof(Vector3) }, null);
                if (mShoot == null)
                {
                    failed = true;
                    return;
                }

                fProjDir = AccessTools.FieldRefAccess<Projectile, Vector3>("direction");
                fProjVel = AccessTools.FieldRefAccess<Projectile, Vector3>("velocity");
                fProjDamaged = AccessTools.FieldRefAccess<Projectile, List<GameObject>>("damagedObjects");
                if (fProjDir == null || fProjVel == null || fProjDamaged == null)
                {
                    failed = true;
                    return;
                }

                isFirst = firstDel;
                harmony = new Harmony(HarmonyId);
                var post = new HarmonyMethod(typeof(CoverSight).GetMethod(nameof(AfterShootOneBullet), Any)) { priority = Priority.Low };
                harmony.Patch(mShoot, postfix: post);
                patched = true;
                TryBindLocalCoop();
            }
            catch
            {
                Uninstall();
                failed = true;
            }
        }

        static void TryBindLocalCoop()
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

        static void Uninstall()
        {
            if (harmony != null)
            {
                try { harmony.UnpatchAll(HarmonyId); } catch { }
                harmony = null;
            }
            patched = false;
            failed = false;
            localCoopBound = false;
            isFirst = null;
            getRealMain = DefaultMain;
            lastHandledBullet = null;
            lastHandledFrame = -1;
            colliderVisualCache.Clear();
        }

        static void AfterShootOneBullet(ItemAgent_Gun __instance, Projectile ___projInst)
        {
            if (!Active || !patched || __instance == null || ___projInst == null) return;
            var main = getRealMain();
            if (main == null || !ReferenceEquals(__instance.Holder, main) || !ReferenceEquals(main.GetGun(), __instance)) return;
            if (!isFirst()) return;

            var cam = Camera.main;
            if (cam == null || ___projInst.context.traceTarget != null) return;

            var damaged = fProjDamaged(___projInst);
            if (damaged == null) return;

            Vector3 eye = cam.transform.position;
            Vector3 bulletDir = ___projInst.context.direction;
            float dirLen = bulletDir.magnitude;
            if (dirLen < 1e-5f) return;
            bulletDir /= dirLen;

            float far = Mathf.Max(5f, __instance.BulletDistance);
            var layers = GameplayDataSettings.Layers;
            int halfMask = (int)layers.halfObsticleLayer;
            int dmgMask = (int)layers.damageReceiverLayerMask;
            int eyeMask = dmgMask | (int)layers.wallLayerMask | (int)layers.groundLayerMask | halfMask | (int)layers.blockBulletLayers;

            // 1. 沿眼睛 -> 子弹真实方向（含散布/单颗霰弹弹丸）射线检查沿途物体
            int count = Physics.RaycastNonAlloc(eye, bulletDir, eyeHits, far, eyeMask, QueryTriggerInteraction.Ignore);
            if (count == eyeHits.Length) return; // 不完整的碰撞集不能用于排除掩体
            SortHits(eyeHits, count);

            float eyeStopDist = far;
            bool crossedCover = false;
            for (int i = 0; i < count; i++)
            {
                var h = eyeHits[i];
                var col = h.collider;
                if (col == null || IsSelf(col, main)) continue;

                if (IsHalfObstacle(col, halfMask, dmgMask))
                {
                    if (HitsVisibleModel(col, eye, bulletDir, eyeStopDist, out float visDist))
                    {
                        // 视线确实打中了矮掩体看得见的模型：不放行，停在模型表面
                        if (visDist < eyeStopDist) eyeStopDist = visDist;
                        break;
                    }
                    // 视线没碰到看得见的模型：放行此矮掩体，继续看后面的敌人
                    crossedCover = true;
                    AddUnique(damaged, col.gameObject);
                    continue;
                }

                // 非矮掩体（敌人、墙、门、车、地形、盾牌）：在此停止，绝不放行
                // 近身无遮挡时不要用掩体的 12 度上限覆盖原先的 8 度保护。
                // 此时未改子弹，也不向 damagedObjects 添加角色。首帧碰撞仍由游戏处理。
                if (h.distance < CoverMath.MinAimDistance && col.TryGetComponent<DamageReceiver>(out var actor) &&
                    CoverMath.UseOriginalAim(h.distance, crossedCover, actor.health != null && actor.health.TryGetCharacter() != null))
                    return;
                eyeStopDist = h.distance;
                break;
            }

            // 2. 把子弹从枪口收敛到眼睛真正瞄着的点（同时覆盖开镜、腰射与每颗霰弹弹丸）
            Vector3 muzzlePos = ___projInst.transform.position;
            Vector3 flyDir = bulletDir;
            float muzzleToTarget = eyeStopDist;
            if (CoverMath.TryConverge(
                ToVec(eye), ToVec(bulletDir), eyeStopDist, ToVec(muzzlePos), MaxConvergeAngleDeg,
                out CoverMath.Vec3 conv, out float convDist))
            {
                flyDir = new Vector3(conv.X, conv.Y, conv.Z);
                muzzleToTarget = convDist;
                ___projInst.context.direction = flyDir;
                fProjDir(___projInst) = flyDir;
                float speed = fProjVel(___projInst).magnitude;
                if (speed > 0.01f) fProjVel(___projInst) = flyDir * speed;
                ___projInst.transform.rotation = Quaternion.LookRotation(flyDir, Vector3.up);
                lastHandledBullet = ___projInst;
                lastHandledFrame = Time.frameCount;
            }

            // 3. 枪口比眼睛低：即使眼睛射线完全没碰矮掩体碰撞体，枪口弹道（带球半径）也可能擦到矮掩体
            //    对弹道沿途碰到的矮掩体，只要眼睛射线没碰到它看得见的模型，同样放行
            // 二次扫掠沿完整视线复核。首次命中三角形时，距离换算的舍入误差可能让同一面被误判为透明。
            int coverCheckMask = halfMask | dmgMask;
            Vector3 castStart = ___projInst.context.firstFrameCheck ? ___projInst.context.firstFrameCheckStartPoint : muzzlePos;
            Vector3 aimPoint = eye + bulletDir * Mathf.Max(CoverMath.MinAimDistance, eyeStopDist);
            Vector3 castVec = aimPoint - castStart;
            float castDist = castVec.magnitude;
            if (castDist > 0.05f)
            {
                Vector3 castDir = castVec / castDist;
                float rad = Mathf.Max(___projInst.radius, 0.06f);
                int mCount = Physics.SphereCastNonAlloc(castStart, rad, castDir, muzzleHits, castDist, coverCheckMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < mCount; i++)
                {
                    var col = muzzleHits[i].collider;
                    if (col == null || IsSelf(col, main)) continue;
                    if (!IsHalfObstacle(col, halfMask, dmgMask)) continue;
                    if (damaged.Contains(col.gameObject)) continue;
                    if (!HitsVisibleModel(col, eye, bulletDir, far, out _))
                        damaged.Add(col.gameObject);
                }

                // 起点本身贴在矮掩体碰撞体内时 SphereCast 可能漏检，再补一次小半径 OverlapSphere
                int oCount = Physics.OverlapSphereNonAlloc(castStart, rad + 0.05f, overlapCols, coverCheckMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < oCount; i++)
                {
                    var col = overlapCols[i];
                    if (col == null || IsSelf(col, main)) continue;
                    if (!IsHalfObstacle(col, halfMask, dmgMask)) continue;
                    if (damaged.Contains(col.gameObject)) continue;
                    if (!HitsVisibleModel(col, eye, bulletDir, far, out _))
                        damaged.Add(col.gameObject);
                }
            }
        }

        static void SortHits(RaycastHit[] arr, int n)
        {
            for (int i = 1; i < n; i++)
            {
                var key = arr[i];
                int j = i - 1;
                while (j >= 0 && arr[j].distance > key.distance)
                {
                    arr[j + 1] = arr[j];
                    j--;
                }
                arr[j + 1] = key;
            }
        }

        static void AddUnique(List<GameObject> list, GameObject go)
        {
            if (go != null && !list.Contains(go)) list.Add(go);
        }

        static bool IsSelf(Collider col, CharacterMainControl main)
        {
            if (col.transform.IsChildOf(main.transform)) return true;
            var dr = col.GetComponent<DamageReceiver>();
            return dr != null && dr.health != null && dr.health == main.Health;
        }

        static bool IsHalfObstacle(Collider col, int halfMask, int dmgMask)
        {
            int bit = 1 << col.gameObject.layer;
            if ((halfMask & bit) != 0) return true;
            if ((dmgMask & bit) != 0)
            {
                var dr = col.GetComponent<DamageReceiver>();
                if (dr != null && dr.isHalfObsticle) return true;
            }
            return false;
        }

        /// <summary>检测眼睛射线是否真的碰到该矮掩体看得见的模型；找不到任何可见模型时保守返回 true（不放行）。</summary>
        static bool HitsVisibleModel(Collider col, Vector3 eye, Vector3 dir, float maxDist, out float bestDist)
        {
            bestDist = maxDist;
            var parts = GetVisualParts(col);
            if (parts == null || parts.Length == 0)
                return true; // 保守：找不到模型不放行

            bool anyVisible = false;
            bool hit = false;
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i];
                if (p.Transform == null || p.Renderer == null || !p.Renderer.enabled || !p.Renderer.gameObject.activeInHierarchy || p.Mesh == null)
                    continue;
                if (p.Filter == null || p.Filter.sharedMesh != p.Mesh) return true;
                anyVisible = true;

                // 世界射线变到模型局部坐标
                Matrix4x4 w2l = p.Transform.worldToLocalMatrix;
                Vector3 lOrigin = w2l.MultiplyPoint3x4(eye);
                Vector3 lDirRaw = w2l.MultiplyVector(dir);
                float lScale = lDirRaw.magnitude;
                if (lScale < 1e-6f) return true;
                Vector3 lDir = lDirRaw / lScale;
                float lMax = bestDist * lScale;

                Bounds mb = p.Mesh.bounds;
                var oV = ToVec(lOrigin);
                var dV = ToVec(lDir);
                if (!CoverMath.RayHitsAabb(oV, dV, ToVec(mb.min), ToVec(mb.max), lMax, out float tBox))
                    continue;

                if (p.Bvh != null)
                {
                    if (p.Bvh.Raycast(oV, dV, lMax, out float lHit))
                    {
                        float wDist = lHit / lScale;
                        if (wDist < bestDist) bestDist = wDist;
                        hit = true;
                    }
                }
                else
                {
                    // 仅在无画面模式等 GPU 读回不可用时退回模型局部包围盒
                    float wDist = tBox / lScale;
                    if (wDist < bestDist) bestDist = wDist;
                    hit = true;
                }
            }

            return !anyVisible || hit;
        }

        static VisualPart[] GetVisualParts(Collider col)
        {
            int key = col.GetInstanceID();
            if (colliderVisualCache.TryGetValue(key, out var cached))
                return cached;

            var list = new List<VisualPart>(4);
            CollectFromRoot(col.transform, false, default, list);

            // 有的矮掩体把碰撞体和模型并列挂在同一个预制件根节点下
            if (list.Count == 0 && col.transform.parent != null)
            {
                var parent = col.transform.parent;
                var mfs = parent.GetComponentsInChildren<MeshFilter>(false);
                if (mfs.Length > 0 && mfs.Length <= 16)
                {
                    Bounds expanded = col.bounds;
                    expanded.Expand(0.4f);
                    CollectFromRoot(parent, true, expanded, list);
                }
            }

            var arr = list.ToArray();
            colliderVisualCache[key] = arr;
            return arr;
        }

        static void CollectFromRoot(Transform root, bool filterBounds, Bounds refBounds, List<VisualPart> dst)
        {
            var filters = root.GetComponentsInChildren<MeshFilter>(false);
            for (int i = 0; i < filters.Length; i++)
            {
                var mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                if (filterBounds && !mr.bounds.Intersects(refBounds)) continue;
                dst.Add(new VisualPart
                {
                    Transform = mf.transform,
                    Filter = mf,
                    Renderer = mr,
                    Mesh = mf.sharedMesh,
                    Bvh = GetOrBuildBvh(mf.sharedMesh)
                });
            }
        }

        static CoverMath.MeshBvh GetOrBuildBvh(Mesh mesh)
        {
            if (mesh == null) return null;
            if (meshBvhCache.TryGetValue(mesh, out var bvh)) return bvh;
            if (meshReadFailed.Contains(mesh)) return null;

            var mr = MeshRead.Of(mesh);
            if (mr == null || mr.P == null || mr.T == null || mr.T.Length < 3)
            {
                meshReadFailed.Add(mesh);
                return null;
            }

            var verts = new CoverMath.Vec3[mr.P.Length];
            for (int i = 0; i < mr.P.Length; i++)
            {
                var p = mr.P[i];
                verts[i] = new CoverMath.Vec3(p.x, p.y, p.z);
            }
            bvh = CoverMath.MeshBvh.Build(verts, mr.T);
            if (bvh == null)
            {
                meshReadFailed.Add(mesh);
                return null;
            }
            meshBvhCache[mesh] = bvh;
            return bvh;
        }

        static CoverMath.Vec3 ToVec(Vector3 v) => new CoverMath.Vec3(v.x, v.y, v.z);
    }
}
