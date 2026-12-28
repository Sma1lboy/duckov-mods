using System;
using System.Reflection;
using ItemStatsSystem;
using UnityEngine;

/// <summary>
/// 接入「多格物品」用的小文件，整个抄进自己的工程即可，不需要引用 GridItems.dll。
/// 没装或停用时，一律按原版「一件一格」回答。用法见 mod/GridItems/README.md。
/// </summary>
internal static class GridShim
{
    private static bool looked; private static int seen; private static float again; private static Type api;
    private static Func<Inventory, bool> isGrid; private static Func<Inventory, int> columns, cells; private static Func<Item, Vector2Int> size, foot; private static Func<Item, bool> turned, rotate; private static Func<Inventory, int, Item> itemAt;
    private static Func<Inventory, Item, bool> canFit, restore; private static Func<Inventory, Item, int, bool, int, int> check; private static Func<Inventory, Item, int, bool, int, bool> place; private static Func<Inventory, int, bool> attach, fitsIn;

    private static bool Ready
    {
        get
        {
            if (looked) return api != null; if (Time.unscaledTime < again) return false; again = Time.unscaledTime + 1; // 取程序集清单很贵，没装时一秒只看一次，不能每格每帧都看
            var all = AppDomain.CurrentDomain.GetAssemblies(); if (all.Length == seen) return false; seen = all.Length;
            foreach (var a in all) if (a.GetName().Name == "GridItems" && a.GetType("GridItems.Api") is Type t)
                {
                    T F<T>(string n) where T : Delegate => (T)Delegate.CreateDelegate(typeof(T), t.GetMethod(n, BindingFlags.Static | BindingFlags.Public) ?? throw new MissingMethodException(n));
                    try { isGrid = F<Func<Inventory, bool>>("IsGrid"); columns = F<Func<Inventory, int>>("Columns"); cells = F<Func<Inventory, int>>("Cells"); size = F<Func<Item, Vector2Int>>("Size"); foot = F<Func<Item, Vector2Int>>("Footprint"); turned = F<Func<Item, bool>>("IsTurned"); rotate = F<Func<Item, bool>>("Rotate"); itemAt = F<Func<Inventory, int, Item>>("ItemAt"); canFit = F<Func<Inventory, Item, bool>>("CanFit"); restore = F<Func<Inventory, Item, bool>>("Restore"); check = F<Func<Inventory, Item, int, bool, int, int>>("Check"); place = F<Func<Inventory, Item, int, bool, int, bool>>("Place"); attach = F<Func<Inventory, int, bool>>("Attach"); fitsIn = F<Func<Inventory, int, bool>>("FitsIn"); api = t; }
                    catch (Exception e) { Debug.LogError("[GridShim] 多格物品的接口对不上，按单格处理: " + e.Message); } looked = true; break;
                }
            return api != null;
        }
    }

    /// <summary>这个容器现在是不是格子栏。</summary>
    public static bool Is(Inventory v) => v != null && Ready && isGrid(v);
    /// <summary>每行几格，不是格子栏时返回 0。</summary>
    public static int Columns(Inventory v) => Is(v) ? columns(v) : 0;
    /// <summary>正常可用的格数，不含溢出行。</summary>
    public static int Cells(Inventory v) => Is(v) ? cells(v) : v != null ? v.Capacity : 0;
    public static Vector2Int Size(Item i) => i != null && Ready ? size(i) : Vector2Int.one;
    public static Vector2Int Footprint(Item i) => i != null && Ready ? foot(i) : Vector2Int.one;
    public static bool Turned(Item i) => i != null && Ready && turned(i);
    public static bool Rotate(Item i) => i != null && Ready && rotate(i);
    public static Item ItemAt(Inventory v, int cell) => Is(v) ? itemAt(v, cell) : v != null && cell >= 0 ? v.GetItemAt(cell) : null;
    /// <summary>整件放得进去吗，不考虑合并。</summary>
    public static bool CanFit(Inventory v, Item i) => Is(v) ? canFit(v, i) : v != null && v.GetFirstEmptyPosition() >= 0;
    /// <summary>格子栏里现有的东西重排后，能不能全部装进前 cells 格。</summary>
    public static bool FitsIn(Inventory v, int cells) => Is(v) && fitsIn(v, cells);
    /// <summary>0 不行，1 放下，2 合并，3 对调。只对格子栏有意义。</summary>
    public static int Check(Inventory v, Item i, int index, bool turned, int cell) => Is(v) ? check(v, i, index, turned, cell) : 0;
    public static bool Place(Inventory v, Item i, int index, bool turned, int cell) => Is(v) && place(v, i, index, turned, cell);
    /// <summary>按上次的位置放回来；不是格子栏时等于普通放入。</summary>
    public static bool Restore(Inventory v, Item i) { if (Is(v)) return restore(v, i); if (v == null || v.GetFirstEmptyPosition() < 0) return false; i.Detach(); return v.AddItem(i); }
    /// <summary>额外玩家的容器：0 背包，1 安全箱，2 箱子。没装本模组时返回假。</summary>
    public static bool Attach(Inventory v, int kind) => v != null && Ready && attach(v, kind);
}
