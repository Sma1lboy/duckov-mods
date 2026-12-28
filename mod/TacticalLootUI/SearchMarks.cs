using System;
using ItemStatsSystem;
using UnityEngine;

namespace TacticalLootUI
{
    /// <summary>
    /// 几个人同翻一个箱子时，多人模组从这里告诉搜索页「这件正被谁搜」。没人接时按原来的单人样子走。
    /// 只用游戏和 Unity 的类型，外面用反射赋值即可，不必引用本模组。计时不归这里管：谁占哪件、什么时候搜完由多人模组判定。
    /// </summary>
    public static class SearchMarks
    {
        /// <summary>正在搜这件的玩家号，没人搜返回 -1。接上它就算接管显示。</summary>
        public static Func<Item, int> Who;
        /// <summary>搜到哪了，0 到 1。每帧都会问。</summary>
        public static Func<Item, float> Progress;
        /// <summary>玩家的颜色和角上的短标签（P2、名字首字）。</summary>
        public static Func<int, Color> Paint; public static Func<int, string> Tag;
        /// <summary>玩家点了一件还没搜出来的东西。</summary>
        public static Action<Item> Pick;
        public static void Clear() { Who = null; Progress = null; Paint = null; Tag = null; Pick = null; }
    }
}
