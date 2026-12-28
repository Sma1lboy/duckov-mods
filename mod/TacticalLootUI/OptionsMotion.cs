using System.Collections.Generic;
using System.Reflection;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>设置页的动效：换标签时，底色从上一个标签那边滑过来，内容朝同一个方向换页；按钮有按下的手感。</summary>
    internal class OptionsMotion : MonoBehaviour
    {
        private static readonly FieldInfo mark = typeof(OptionsPanel_TabButton).GetField("selectedIndicator", BindingFlags.Instance | BindingFlags.NonPublic), content = typeof(OptionsPanel_TabButton).GetField("tab", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly List<(GameObject mark, GameObject tab)> tabs = new List<(GameObject, GameObject)>(); private int shown = -1;

        /// <summary>可以重复调用：别的模组晚一点加的标签和选项也接手。</summary>
        public static void On(Transform panel)
        {
            var m = panel.GetComponent<OptionsMotion>(); if (m == null) m = panel.gameObject.AddComponent<OptionsMotion>(); m.tabs.Clear();
            foreach (var t in panel.GetComponentsInChildren<OptionsPanel_TabButton>(true)) if (mark?.GetValue(t) is GameObject g && content?.GetValue(t) is GameObject c && g != null && c != null) m.tabs.Add((g, c));
            foreach (var b in panel.GetComponentsInChildren<Button>(true)) Press.On(b); foreach (var d in panel.GetComponentsInChildren<TMP_Dropdown>(true)) Press.On(d, grow: 1.01f, sink: 0.975f);
        }
        private void OnDisable() => shown = -1;
        private void LateUpdate()
        {
            int now = -1; for (int i = 0; i < tabs.Count; i++) if (tabs[i].mark != null && tabs[i].mark.activeSelf) { now = i; break; } if (now < 0 || now == shown) return;
            if (shown >= 0) { float way = now > shown ? 1 : -1; Body.Of(tabs[now].mark.transform).From(-60 * way, 0).Replay(); if (tabs[now].tab != null) Body.Of(tabs[now].tab.transform).From(70 * way, 0).Replay(); }
            shown = now;
        }
    }
}
