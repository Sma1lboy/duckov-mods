using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ItemStatsSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>玩家 2 到 4 的背包和「多格物品」接上。没装那个模组时，这里什么都不做。</summary>
    internal static class PackGrid
    {
        private static bool looked; private static Type api; private static readonly Dictionary<Inventory, (int want, int frame)> settle = new Dictionary<Inventory, (int, int)>(); private static readonly HashSet<Inventory> plain = new HashSet<Inventory>();
        private static Action<RectTransform, Item, Vector2, Vector2> icon;
        public static bool Installed { get { Look(); return api != null; } }
        private static void Look()
        {
            if (looked) return; looked = true; api = AccessTools.TypeByName("GridItems.Api"); var m = api != null ? AccessTools.Method(AccessTools.TypeByName("GridItems.IconFit"), "Apply") : null;
            if (m != null) try { icon = (Action<RectTransform, Item, Vector2, Vector2>)Delegate.CreateDelegate(typeof(Action<RectTransform, Item, Vector2, Vector2>), m); } catch (Exception e) { Debug.LogWarning("[LocalCoop] 图标转正用不了: " + e.Message); }
        }
        public static void NewLevel() { looked = false; settle.Clear(); plain.Clear(); }

        /// <summary>
        /// 背包该变成格子栏时变过去。刚进图时容量会分几步涨到位，等它稳定 10 帧再换算，免得东西被当成放不下。
        /// 旧存档里一格一件的东西由它重新安放，装不下的进溢出行，只能往外拿。
        /// </summary>
        /// <returns>真表示还在等，这一帧别动背包。</returns>
        public static bool Wait(Inventory inv, int want)
        {
            if (!Installed || GridShim.Is(inv) || plain.Contains(inv)) return false;
            if (!LevelManager.LevelInited || !settle.TryGetValue(inv, out var s) || s.want != want) { settle[inv] = (want, Time.frameCount); if (want > inv.Capacity) inv.SetCapacity(want); return true; }
            if (Time.frameCount - s.frame < 10) return true; settle.Remove(inv); if (GridShim.Attach(inv, 0)) Debug.Log("[LocalCoop] 背包改成格子栏 " + GridShim.Cells(inv) + " 格，" + inv.GetItemCount() + " 件"); else plain.Add(inv); return false;
        }

        /// <summary>图标摆进占的那块地方。</summary>
        public static void Icon(RectTransform t, Item i, Vector2 area)
        {
            if (icon != null) try { icon(t, i, area, Vector2.zero); return; } catch (Exception e) { icon = null; Debug.LogWarning("[LocalCoop] 图标转正出错: " + e.Message); }
            bool r = GridShim.Turned(i); t.anchorMin = t.anchorMax = t.pivot = Vector2.one * 0.5f; t.anchoredPosition = Vector2.zero; t.sizeDelta = r ? new Vector2(area.y, area.x) : area; t.localRotation = Quaternion.Euler(0, 0, r ? -90 : 0);
        }
        public static IEnumerable<Item> Under(Inventory v, int at, Vector2Int f) { int w = GridShim.Columns(v); var seen = new HashSet<Item>(); for (int y = 0; y < f.y; y++) for (int x = 0; x < f.x; x++) { var i = GridShim.ItemAt(v, at + y * w + x); if (i != null && seen.Add(i)) yield return i; } }
        public static Vector2Int Foot(Item i, bool turned) { var s = GridShim.Size(i); return turned ? new Vector2Int(s.y, s.x) : s; }
        public static int Used(Inventory v) { int n = 0; foreach (var i in v) if (i != null) { var f = GridShim.Footprint(i); n += f.x * f.y; } return n; }
    }
}
