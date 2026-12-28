using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using ItemStatsSystem;
using UnityEngine;
using UnityEngine.UI;

namespace Gunsmith
{
    /// <summary>
    /// 进改枪台的两个入口。原版都留了位置但没有启用：右键菜单的「改装」对谁都不显示，高级工作台上的「改装」是关着的。
    /// 这里只把它们打开，停用本模组就关回去。工坊的类塔式改枪（3779006796）还开着时，右键菜单让给它。
    /// </summary>
    internal sealed class Doors
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo button = typeof(ItemOperationMenu).GetField("btn_Modify", Any), aimed = typeof(ItemOperationMenu).GetField("TargetDisplay", Any), group = typeof(InteractableBase).GetField("otherInterablesInGroup", Any);
        private readonly List<Workbench> opened = new List<Workbench>(); private readonly List<(InteractableBase host, Workbench guest)> joined = new List<(InteractableBase, Workbench)>(); private float next; private bool rival; private Type rivalType; private bool looked;

        public void Tick()
        {
            if (Time.unscaledTime > next) { next = Time.unscaledTime + 1; if (LevelManager.LevelInited) /* 不问 Instance，没有关卡时它会翻遍场景 */ { Rival(); /* 进了图再找，那时模组都加载完了 */ if (!LevelManager.Instance.IsRaidMap) Benches(); } }
            var m = ItemOperationMenu.Instance; if (rival || m == null || !m.open || !(button?.GetValue(m) is Button b) || b == null || b.gameObject.activeSelf) return;
            var gun = (aimed?.GetValue(m) as ItemDisplay)?.Target; if (gun != null && gun.GetComponent<ItemSetting_Gun>() != null && gun.Slots != null && gun.Slots.Count > 0 && (gun.IsInPlayerCharacter() || gun.IsInPlayerStorage())) b.gameObject.SetActive(true);
        }
        private void Rival()
        {
            if (!looked) { looked = true; rivalType = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "TarkovStyleGunMod")?.GetTypes().FirstOrDefault(t => typeof(Duckov.Modding.ModBehaviour).IsAssignableFrom(t)); } rival = rivalType != null && UnityEngine.Object.FindObjectOfType(rivalType) != null;
        }
        /// <summary>高级工作台是玩家自己造的，随时可能多一座，所以每秒看一次。</summary>
        private void Benches()
        {
            opened.RemoveAll(w => w == null); foreach (var a in UnityEngine.Object.FindObjectsOfType<Duckov.Buildings.Building>()) foreach (var w in a.GetComponentsInChildren<Workbench>(true))
            {
                if (w.gameObject.activeSelf || opened.Contains(w)) continue; var host = w.transform.parent == null ? null : w.transform.parent.GetComponentsInChildren<InteractableBase>().FirstOrDefault(i => i != w && i.interactableGroup); if (host == null || !(group?.GetValue(host) is List<InteractableBase> all)) continue;
                w.gameObject.SetActive(true); w.MarkerActive = false; w.transform.SetPositionAndRotation(host.transform.position, host.transform.rotation); if (w.interactCollider != null) w.interactCollider.enabled = false; if (!all.Contains(w)) { all.Add(w); joined.Add((host, w)); } opened.Add(w);
            }
        }
        public void Close() { foreach (var (h, w) in joined) if (h != null && group?.GetValue(h) is List<InteractableBase> all) all.Remove(w); foreach (var w in opened) if (w != null) w.gameObject.SetActive(false); joined.Clear(); opened.Clear(); looked = false; }
    }
}
