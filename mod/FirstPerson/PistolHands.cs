using System;
using System.Collections.Generic;
using UnityEngine;

namespace FirstPerson
{
    /// <summary>
    /// 手枪/左轮识别与枪柄几何测量：
    /// - 识别 GunType_PST，以及短枪管/手枪类的 GunType_MAG（如沙鹰、左轮，不误伤 ASh-12/M107 这类长枪）。
    /// - 量出真实枪柄的虎口位置（Anchor）、半宽（HalfW）、前后上下边界与倾斜角（Rake），供双手据枪时定位。
    /// </summary>
    internal static class PistolHands
    {
        internal struct GripFit
        {
            public Vector3 Anchor; // 枪柄虎口（后上方贴近套筒底）在枪局部坐标的位置
            public float HalfW;    // 枪柄半宽（米）
            public float BackZ;    // 枪柄后沿 Z
            public float FrontZ;   // 枪柄前沿 Z
            public float BottomY;  // 枪柄底沿 Y
            public float TopY;     // 枪柄虎口 Y
            public float Rake;     // 枪柄向后倾斜角度（度，正值表示下部靠后）
        }

        static readonly Dictionary<int, GripFit> cache = new Dictionary<int, GripFit>();
        static readonly List<Vector3> verts = new List<Vector3>(2048);

        internal static bool IsPistol(ItemAgent_Gun gun)
        {
            if (gun == null || gun.Item == null) return false;
            var tags = gun.Item.Tags;
            if (tags == null) return false;
            bool isMag = false;
            foreach (var t in tags)
            {
                if (t == null) continue;
                if (t.name == "GunType_PST") return true;
                if (t.name == "GunType_MAG") isMag = true;
            }
            if (!isMag) return false;
            // GunType_MAG 同时包含沙鹰/左轮与 ASh-12/M107 等大口径长枪，按枪管长与名称区分
            var mz = gun.GetSocket("Muzzle", false);
            if (mz != null)
            {
                float mzZ = gun.transform.InverseTransformPoint(mz.position).z;
                if (mzZ > 0.05f && mzZ < 0.44f) return true;
                if (mzZ >= 0.44f) return false;
            }
            string n = (gun.name + " " + gun.Item.DisplayName).ToLowerInvariant();
            return n.Contains("desert") || n.Contains("沙") || n.Contains("revolver") || n.Contains("左轮") || n.Contains("pistol");
        }

        internal static GripFit Measure(ItemAgent_Gun gun)
        {
            var fallback = DefaultFit();
            if (gun == null) return fallback;
            int id = gun.Item != null ? gun.Item.TypeID : gun.GetInstanceID();
            if (cache.TryGetValue(id, out var cached)) return cached;

            var root = gun.transform;
            var item = gun.Item;
            verts.Clear();

            float allMinY = float.MaxValue, allMaxY = float.MinValue;
            float allMinZ = float.MaxValue, allMaxZ = float.MinValue;

            foreach (var mf in gun.GetComponentsInChildren<MeshFilter>(false))
            {
                var r = mf.GetComponent<Renderer>();
                if (r == null || !r.enabled || mf.sharedMesh == null) continue;
                string nm = mf.name;
                if (nm.StartsWith("FirstPerson_", StringComparison.Ordinal) ||
                    nm.StartsWith("FPC_", StringComparison.Ordinal) ||
                    nm.Contains("HitMarker") || nm.Contains("PointLight")) continue;
                var owner = mf.GetComponentInParent<ItemGraphicInfo>();
                if (owner != null && item != null && owner.ItemRefrence != null && owner.ItemRefrence != item) continue;

                var to = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Vector3[] pts = null;
                try
                {
                    if (mf.sharedMesh.isReadable) pts = mf.sharedMesh.vertices;
                    else
                    {
                        var raw = SkinShop.MeshRead.Of(mf.sharedMesh);
                        pts = raw?.P;
                    }
                }
                catch { pts = null; }

                if (pts != null && pts.Length > 0)
                {
                    int step = pts.Length > 1800 ? pts.Length / 1800 : 1;
                    for (int i = 0; i < pts.Length; i += step)
                    {
                        var p = to.MultiplyPoint3x4(pts[i]);
                        if (Mathf.Abs(p.x) > 0.25f || Mathf.Abs(p.y) > 0.35f || Mathf.Abs(p.z) > 0.65f) continue;
                        verts.Add(p);
                        if (p.y < allMinY) allMinY = p.y;
                        if (p.y > allMaxY) allMaxY = p.y;
                        if (p.z < allMinZ) allMinZ = p.z;
                        if (p.z > allMaxZ) allMaxZ = p.z;
                    }
                }
                else
                {
                    var b = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1));
                        var p = to.MultiplyPoint3x4(c);
                        verts.Add(p);
                        if (p.y < allMinY) allMinY = p.y;
                        if (p.y > allMaxY) allMaxY = p.y;
                        if (p.z < allMinZ) allMinZ = p.z;
                        if (p.z > allMaxZ) allMaxZ = p.z;
                    }
                }
            }

            if (verts.Count < 12 || allMaxY - allMinY < 0.04f)
            {
                cache[id] = fallback;
                return fallback;
            }

            // 枪柄位于枪身下半段靠后的区域（y 在底沿到总高 58% 之间，z 在后沿到原点前方 0.055m 内）
            float gripCutY = Mathf.Lerp(allMinY, allMaxY, 0.56f);
            float gripMaxZ = Mathf.Min(allMaxZ, Mathf.Max(0.055f, allMinZ + 0.14f));
            float gMinY = float.MaxValue, gMaxY = float.MinValue;
            float gMinZ = float.MaxValue, gMaxZ = float.MinValue;
            float sumAbsX = 0f; int countX = 0;
            float upperZSum = 0f; int upperN = 0;
            float lowerZSum = 0f; int lowerN = 0;

            float midY = Mathf.Lerp(allMinY, gripCutY, 0.5f);
            for (int i = 0; i < verts.Count; i++)
            {
                var p = verts[i];
                if (p.y > gripCutY || p.z > gripMaxZ) continue;
                if (p.y < gMinY) gMinY = p.y;
                if (p.y > gMaxY) gMaxY = p.y;
                if (p.z < gMinZ) gMinZ = p.z;
                if (p.z > gMaxZ) gMaxZ = p.z;
                if (Mathf.Abs(p.x) > 0.004f) { sumAbsX += Mathf.Abs(p.x); countX++; }
                if (p.y >= midY) { upperZSum += p.z; upperN++; }
                else { lowerZSum += p.z; lowerN++; }
            }

            if (gMaxY <= gMinY || gMaxZ <= gMinZ)
            {
                cache[id] = fallback;
                return fallback;
            }

            // 计算虎口高度（套筒/枪机底下约 0.045m，且不超出枪柄上沿）与半宽
            float topY = Mathf.Clamp(Mathf.Min(gMaxY + 0.008f, allMaxY - 0.046f), gMinY + 0.045f, allMaxY - 0.032f);
            float backZ = Mathf.Clamp(gMinZ, -0.14f, 0.02f);
            float frontZ = Mathf.Clamp(gMaxZ, backZ + 0.032f, backZ + 0.085f);
            float centerZ = Mathf.Lerp(backZ, frontZ, 0.48f);
            float halfW = countX > 4 ? Mathf.Clamp((sumAbsX / countX) * 1.22f, 0.014f, 0.032f) : 0.019f;

            float rake = 14f;
            if (upperN > 3 && lowerN > 3)
            {
                float dz = (upperZSum / upperN) - (lowerZSum / lowerN);
                float dy = Mathf.Max(0.025f, (gripCutY - allMinY) * 0.5f);
                rake = Mathf.Clamp(Mathf.Atan2(dz, dy) * Mathf.Rad2Deg, 6f, 24f);
            }

            var fit = new GripFit
            {
                Anchor = new Vector3(0f, topY, centerZ),
                HalfW = halfW,
                BackZ = backZ,
                FrontZ = frontZ,
                BottomY = gMinY,
                TopY = topY,
                Rake = rake
            };
            cache[id] = fit;
            return fit;
        }

        static GripFit DefaultFit() => new GripFit
        {
            Anchor = new Vector3(0f, 0.005f, -0.025f),
            HalfW = 0.019f,
            BackZ = -0.055f,
            FrontZ = 0.008f,
            BottomY = -0.105f,
            TopY = 0.005f,
            Rake = 14f
        };
    }
}
