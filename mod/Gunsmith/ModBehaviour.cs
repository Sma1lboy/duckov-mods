using System;
using Duckov.UI;
using ItemStatsSystem;
using UnityEngine;

namespace Gunsmith
{
    /// <summary>改枪台。借原版改枪页的壳：谁能打开、返回键、分屏归属都还是游戏原来的，只有里面的内容换成自己的。不是枪的东西照旧用原版页。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        private ItemCustomizeView view; private Bench bench; private float next; private Item broken; private readonly Doors doors = new Doors();
        // 原版内容缩没了，关页面时它还要淡出一小会儿。等淡完再还原，不然会闪出原版页。
        private static readonly System.Collections.Generic.Dictionary<Transform, Vector3> late = new System.Collections.Generic.Dictionary<Transform, Vector3>(); private static float due; private static bool alive;
        internal static void Unhide(System.Collections.Generic.Dictionary<Transform, Vector3> what, bool fading) { if (fading && alive) { foreach (var h in what) late[h.Key] = h.Value; due = Time.unscaledTime + 0.8f; } else foreach (var h in what) if (h.Key != null) h.Key.localScale = h.Value; }
        private static void Put() { foreach (var h in late) if (h.Key != null) h.Key.localScale = h.Value; late.Clear(); }
        private void OnEnable() => alive = true;
        private void LateUpdate()
        {
            if (late.Count > 0 && (Time.unscaledTime > due || view != null && view.open)) Put();
            if (view == null) { if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.5f; if (!LevelManager.LevelInited) return; /* 不问 Instance：没有关卡时它每次都翻遍场景，约 4 毫秒 */ view = FindObjectOfType<ItemCustomizeView>(true); if (view == null) return; }
            Errand.Tick(view); bool want = view.open && view.Target != null && view.Target != broken && view.Target.GetComponent<ItemSetting_Gun>() != null;
            if (bench != null && bench.Failed) { broken = bench.Real; want = false; }
            if (bench != null && (!want || bench.Real != view.Target)) { Destroy(bench.gameObject); bench = null; }
            if (!view.open) broken = null; if (!want || bench != null) return;
            try { bench = Bench.Open(view); } catch (Exception e) { Debug.LogError("[Gunsmith] 打不开，改用原版页: " + e); broken = view.Target; if (bench != null) Destroy(bench.gameObject); bench = null; foreach (Transform t in view.transform) if (t.name == "Gunsmith") Destroy(t.gameObject); }
        }
        private void Update() { doors.Tick(); Mend.Hand(); }
        private void OnDisable() { alive = false; Put(); doors.Close(); if (bench != null) Destroy(bench.gameObject); bench = null; view = null; }
    }
}
