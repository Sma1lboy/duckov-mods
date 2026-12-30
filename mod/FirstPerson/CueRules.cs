using System;
using System.Collections.Generic;

namespace FirstPerson
{
    /// <summary>
    /// 第一人称场景提示的纯逻辑层（不依赖 Unity）：距离淡入淡出、视线防抖、准星避让、
    /// 交互提示屏内收敛、地名进出滞回与冷却、以及多模组标记防重叠排版。
    /// </summary>
    internal static class CueRules
    {
        public struct RectBox
        {
            public float Cx, Cy, W, H;
            public RectBox(float cx, float cy, float w, float h) { Cx = cx; Cy = cy; W = w; H = h; }
            public float Left => Cx - W * 0.5f;
            public float Right => Cx + W * 0.5f;
            public float Bottom => Cy - H * 0.5f;
            public float Top => Cy + H * 0.5f;
            public bool Overlaps(RectBox o, float pad = 0f) =>
                Math.Abs(Cx - o.Cx) < (W + o.W) * 0.5f + pad &&
                Math.Abs(Cy - o.Cy) < (H + o.H) * 0.5f + pad;
        }

        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        public static float SmoothStep(float a, float b, float x)
        {
            if (Math.Abs(b - a) < 1e-5f) return x >= b ? 1f : 0f;
            float t = Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// 撤离点方向/标牌的距离淡入淡出：只管 60 米内，更远完全隐藏不吵人，60→52 米平滑淡入。
        /// </summary>
        public static float ExitCueFade(float dist, float fadeInEnd = 52f, float maxDist = 60f)
        {
            if (dist < 0f || dist >= maxDist) return 0f;
            return 1f - SmoothStep(fadeInEnd, maxDist, dist);
        }

        /// <summary>
        /// 通道/门洞标牌的距离淡入淡出：远于 farEnd 完全隐藏，farEnd→farStart 淡入，
        /// nearEnd→nearStart 过近时轻退，避免贴脸糊满屏幕。
        /// </summary>
        public static float PortalFade(float dist, float nearStart = 0.55f, float nearEnd = 1.25f, float farStart = 9.0f, float farEnd = 15.0f)
        {
            if (dist >= farEnd || dist < 0f) return 0f;
            float far = 1f - SmoothStep(farStart, farEnd, dist);
            float near = SmoothStep(nearStart, nearEnd, dist);
            return far * (0.35f + 0.65f * near);
        }

        /// <summary>靠近屏幕中心准星时主动让淡，不挡瞄准视线。</summary>
        public static float CrosshairFade(float x, float y, float cx, float cy, float innerR = 46f, float outerR = 115f, float minAlpha = 0.24f)
        {
            float dx = x - cx, dy = y - cy;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            float k = SmoothStep(innerR, outerR, d);
            return minAlpha + (1f - minAlpha) * k;
        }

        /// <summary>视线遮挡滞回：隔墙不冒，擦过细柱或树枝时不闪烁。</summary>
        public struct LosState
        {
            public float Alpha;
            public float ClearFor;
            public float BlockedFor;

            public float Step(bool clear, float dt, float showDelay = 0.05f, float hideDelay = 0.16f)
            {
                dt = Clamp(dt, 0f, 0.2f);
                if (clear)
                {
                    BlockedFor = 0f;
                    ClearFor += dt;
                    if (ClearFor >= showDelay)
                        Alpha = Clamp01(Alpha + dt * 6.5f);
                }
                else
                {
                    ClearFor = 0f;
                    BlockedFor += dt;
                    if (BlockedFor >= hideDelay || Alpha < 0.02f)
                        Alpha = Clamp01(Alpha - dt * 7.5f);
                }
                return Alpha;
            }
        }

        /// <summary>
        /// 第一人称里交互提示（InteractHUD）的屏幕定位：
        /// 不允许跑到头顶、脚底或画面外，也绝不压住准星。
        /// 目标在视野内且位置舒服时顺着目标略偏移；在脚底/背后时收在准星右下方固定阅读位。
        /// </summary>
        public static void InteractPlacement(
            float projX, float projY, float projZ,
            float screenW, float screenH,
            out float outX, out float outY, out bool anchored)
        {
            float s = Math.Max(0.5f, screenH / 1080f);
            float cx = screenW * 0.5f, cy = screenH * 0.5f;
            float anchorX = cx + 158f * s;
            float anchorY = cy + 8f * s; // 抬到枪身上方右侧干净留白区，不压枪机与手臂

            float softMinX = screenW * 0.14f, softMaxX = screenW * 0.86f;
            float softMinY = screenH * 0.18f, softMaxY = screenH * 0.78f;

            if (projZ <= 0.08f || projX < softMinX || projX > softMaxX || projY < softMinY || projY > softMaxY)
            {
                outX = anchorX;
                outY = anchorY;
                anchored = true;
                return;
            }

            float minX = screenW * 0.20f, maxX = screenW * 0.80f;
            float minY = screenH * 0.26f, maxY = screenH * 0.70f;
            float x = Clamp(projX + 64f * s, minX, maxX);
            float y = Clamp(projY - 12f * s, minY, maxY);

            // 准星禁区：绝不压在正中准星上
            float clearX = 132f * s, clearY = 76f * s;
            if (Math.Abs(x - cx) < clearX && Math.Abs(y - cy) < clearY)
            {
                float side = projX < cx - 28f * s ? -1f : 1f;
                x = Clamp(cx + side * (clearX + 16f * s), minX, maxX);
            }

            outX = x;
            outY = y;
            anchored = false;
        }

        /// <summary>
        /// 选出通道标牌最真实的去处名称：只用游戏自己的地名/场景名/交互名，
        /// 跳过默认的“互动/Interact”，实在读不到就老老实实写“入口/Entrance”，绝不编造。
        /// </summary>
        public static string PickPortalLabel(
            string targetLocationName,
            string targetSceneName,
            string currentSceneName,
            string interactName,
            string genericInteract,
            string fallbackEntrance)
        {
            if (Usable(targetLocationName, genericInteract)) return targetLocationName.Trim();
            if (Usable(targetSceneName, genericInteract) && !string.Equals(targetSceneName.Trim(), (currentSceneName ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                return targetSceneName.Trim();
            if (Usable(interactName, genericInteract)) return interactName.Trim();
            if (Usable(targetSceneName, genericInteract)) return targetSceneName.Trim();
            return fallbackEntrance;
        }

        static bool Usable(string s, string generic)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            string t = s.Trim();
            if (t.StartsWith("*", StringComparison.Ordinal) || t.EndsWith("*", StringComparison.Ordinal)) return false;
            if (t == "?" || t == "-" || t.Equals("None", StringComparison.OrdinalIgnoreCase) || t.Equals("UI_Interact", StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrWhiteSpace(generic) && t.Equals(generic.Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
            if (t.Equals("互动", StringComparison.OrdinalIgnoreCase) || t.Equals("交互", StringComparison.OrdinalIgnoreCase) || t.Equals("Interact", StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        /// <summary>
        /// 撤离点不在画面前方时，计算它在屏幕边缘安全轨道上的位置和箭头朝向。
        /// 避开左上时钟/悬赏、正上罗盘、右上小地图、底部快捷栏。
        /// </summary>
        public static void EdgeDirection(
            float forwardX, float forwardZ,
            float rightX, float rightZ,
            float toX, float toZ,
            float screenW, float screenH,
            out float px, out float py, out float arrowDeg)
        {
            float len = (float)Math.Sqrt(toX * toX + toZ * toZ);
            if (len < 1e-4f) { px = screenW * 0.5f; py = screenH * 0.22f; arrowDeg = 180f; return; }
            float nx = toX / len, nz = toZ / len;
            float rx = nx * rightX + nz * rightZ;      // +右 -左
            float ry = nx * forwardX + nz * forwardZ;  // +前 -后

            float s = Math.Max(0.5f, screenH / 1080f);
            float padX = 112f * s;
            float padTop = 104f * s;
            float padBot = 264f * s; // 绝不掉进左下血条/底部快捷栏/右下弹药与枪模区
            float cx = screenW * 0.5f;
            float cy = (padBot + (screenH - padTop)) * 0.5f;
            float halfW = Math.Max(80f, screenW * 0.5f - padX);
            float halfH = Math.Max(80f, (screenH - padTop - padBot) * 0.5f);

            float dirLen = (float)Math.Sqrt(rx * rx + ry * ry);
            if (dirLen < 1e-4f) { rx = 0f; ry = -1f; dirLen = 1f; }
            rx /= dirLen; ry /= dirLen;

            float tx = Math.Abs(rx) > 1e-4f ? halfW / Math.Abs(rx) : 1e9f;
            float ty = Math.Abs(ry) > 1e-4f ? halfH / Math.Abs(ry) : 1e9f;
            float t = Math.Min(tx, ty);
            px = Clamp(cx + rx * t, padX, screenW - padX);
            py = Clamp(cy + ry * t, padBot, screenH - padTop);

            // 顶部中央留给罗盘与地名轻提示：贴边滑到罗盘两侧，绝不往天空中间掉
            float topKeepHalf = 340f * s;
            if (py > screenH - 165f * s && Math.Abs(px - cx) < topKeepHalf)
            {
                px = px < cx ? Math.Max(padX, cx - topKeepHalf) : Math.Min(screenW - padX, cx + topKeepHalf);
            }
            // 左上时钟/悬赏卡（高度约 210px）与右上小地图区顺边避让
            if (py > screenH - 220f * s && px < 320f * s)
                py = screenH - 220f * s;
            if (py > screenH - 195f * s && px > screenW - 280f * s)
                py = screenH - 195f * s;

            // 箭头精灵默认朝上（0 度为正上方，逆时针为正，与 Unity Z 旋转一致）
            arrowDeg = (float)(Math.Atan2(ry, rx) * 180.0 / Math.PI) - 90f;
        }

        /// <summary>
        /// 2D 防重叠排版：给定目标框和已有障碍物列表（标点指路、悬赏、罗盘、原版 HUD、已放好的己方标牌），
        /// 找一个不叠在一起的最近位置。
        /// </summary>
        public static bool AvoidOverlap(
            ref RectBox box,
            IList<RectBox> obstacles,
            float minX, float maxX, float minY, float maxY,
            float pad = 8f,
            bool preferDown = false)
        {
            float halfW = box.W * 0.5f, halfH = box.H * 0.5f;
            float loX = minX + halfW, hiX = maxX - halfW;
            float loY = minY + halfH, hiY = maxY - halfH;
            if (loX > hiX) loX = hiX = (minX + maxX) * 0.5f;
            if (loY > hiY) loY = hiY = (minY + maxY) * 0.5f;

            box.Cx = Clamp(box.Cx, loX, hiX);
            box.Cy = Clamp(box.Cy, loY, hiY);
            if (!Hits(box, obstacles, pad)) return true;

            float stepY = box.H + pad + 4f;
            float stepX = box.W * 0.65f + pad + 6f;
            float yDir = preferDown ? -1f : 1f;

            // 先试纯上下微调（视觉锚定最自然）
            for (int k = 1; k <= 4; k++)
            {
                var c1 = new RectBox(box.Cx, Clamp(box.Cy + yDir * stepY * k, loY, hiY), box.W, box.H);
                if (!Hits(c1, obstacles, pad)) { box = c1; return true; }
                var c2 = new RectBox(box.Cx, Clamp(box.Cy - yDir * stepY * k, loY, hiY), box.W, box.H);
                if (!Hits(c2, obstacles, pad)) { box = c2; return true; }
            }

            // 再试左右与斜向小圈展开
            for (int ring = 1; ring <= 4; ring++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    for (int dy = -ring; dy <= ring; dy++)
                    {
                        if (Math.Abs(dx) != ring && Math.Abs(dy) != ring) continue;
                        float nx = Clamp(box.Cx + dx * stepX, loX, hiX);
                        float ny = Clamp(box.Cy + dy * stepY, loY, hiY);
                        var cand = new RectBox(nx, ny, box.W, box.H);
                        if (!Hits(cand, obstacles, pad)) { box = cand; return true; }
                    }
                }
            }
            return false;
        }

        static bool Hits(RectBox b, IList<RectBox> obs, float pad)
        {
            if (obs == null) return false;
            for (int i = 0; i < obs.Count; i++)
                if (b.Overlaps(obs[i], pad)) return true;
            return false;
        }

        // ---- 地名进出滞回与防刷屏状态机 ----

        public struct AreaSpot
        {
            public string Id;
            public string Name;
            public float X, Z;
            public float Radius; // <= 0 表示自动按邻点间距推导
        }

        /// <summary>按邻点间距给没带半径的地标推导合理进入半径（12–24 米）。</summary>
        public static void ComputeRadii(AreaSpot[] spots)
        {
            if (spots == null || spots.Length == 0) return;
            for (int i = 0; i < spots.Length; i++)
            {
                if (spots[i].Radius > 1f)
                {
                    spots[i].Radius = Clamp(spots[i].Radius, 10f, 36f);
                    continue;
                }
                float nearest = 1e9f;
                for (int j = 0; j < spots.Length; j++)
                {
                    if (i == j) continue;
                    float dx = spots[i].X - spots[j].X, dz = spots[i].Z - spots[j].Z;
                    float d = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (d > 2f && d < nearest) nearest = d;
                }
                spots[i].Radius = nearest < 1e8f ? Clamp(nearest * 0.44f, 12f, 24f) : 18f;
            }
        }

        /// <summary>
        /// 追踪玩家进入有名字的区域：
        /// - 进出滞回（退出半径 = 进入半径 * 1.35）
        /// - 停留 0.55 秒才算走进，擦边路过不乱跳
        /// - 同一地名 45 秒内不重复弹，不同地名至少隔 7 秒（换子场景除外）
        /// </summary>
        public sealed class AreaTracker
        {
            public float DwellSeconds = 0.55f;
            public float SameAreaCooldown = 45f;
            public float GlobalCooldown = 7f;
            public float ExitMultiplier = 1.35f;

            string currentId;
            string pendingId;
            float pendingSince;
            float lastAnyToast = -999f;
            readonly Dictionary<string, float> lastShown = new Dictionary<string, float>();

            public string CurrentId => currentId;

            public void ResetForScene()
            {
                currentId = null;
                pendingId = null;
                pendingSince = 0f;
                lastAnyToast = -999f;
            }

            /// <summary>进入带名字的室内/子场景时，直接报一次子场景名。</summary>
            public bool TryEnterSubScene(string subSceneId, string subSceneName, float now, out string toastName)
            {
                toastName = null;
                ResetForScene();
                if (string.IsNullOrWhiteSpace(subSceneId) || string.IsNullOrWhiteSpace(subSceneName))
                    return false;
                if (lastShown.TryGetValue("sub:" + subSceneId, out float prev) && now - prev < SameAreaCooldown)
                {
                    currentId = "sub:" + subSceneId;
                    return false;
                }
                currentId = "sub:" + subSceneId;
                lastShown[currentId] = now;
                lastAnyToast = now;
                toastName = subSceneName.Trim();
                return true;
            }

            /// <summary>每帧或每 0.1 秒推进一次；刚稳定走进新地点时返回 true 并输出地名。</summary>
            public bool Step(AreaSpot[] spots, float px, float pz, float now, out string toastName)
            {
                toastName = null;
                if (spots == null || spots.Length == 0) return false;

                // 1. 找最近且落在进入半径里的地点
                int bestIdx = -1;
                float bestDist = float.MaxValue;
                int curIdx = -1;
                float curDist = float.MaxValue;

                for (int i = 0; i < spots.Length; i++)
                {
                    float dx = px - spots[i].X, dz = pz - spots[i].Z;
                    float d = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (spots[i].Id == currentId) { curIdx = i; curDist = d; }
                    if (d <= spots[i].Radius && d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }

                // 2. 如果仍在当前区域的退出滞回圈内，且没有明显更近的新地点，就保持不动
                if (curIdx >= 0)
                {
                    float exitR = spots[curIdx].Radius * ExitMultiplier;
                    if (curDist <= exitR)
                    {
                        if (bestIdx < 0 || bestIdx == curIdx || bestDist >= curDist * 0.72f)
                        {
                            pendingId = null;
                            return false;
                        }
                    }
                    else
                    {
                        currentId = null;
                    }
                }

                // 3. 不在任何区域里
                if (bestIdx < 0)
                {
                    pendingId = null;
                    return false;
                }

                var target = spots[bestIdx];
                if (target.Id == currentId)
                {
                    pendingId = null;
                    return false;
                }

                // 4. 停留确认
                if (pendingId != target.Id)
                {
                    pendingId = target.Id;
                    pendingSince = now;
                    return false;
                }
                if (now - pendingSince < DwellSeconds) return false;

                // 确认进入
                currentId = target.Id;
                pendingId = null;

                // 5. 冷却过滤
                if (now - lastAnyToast < GlobalCooldown) return false;
                if (lastShown.TryGetValue(target.Id, out float prev) && now - prev < SameAreaCooldown) return false;

                lastShown[target.Id] = now;
                lastAnyToast = now;
                toastName = target.Name;
                return !string.IsNullOrWhiteSpace(toastName);
            }
        }
    }
}
