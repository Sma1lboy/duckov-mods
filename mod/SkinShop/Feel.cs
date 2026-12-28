using System.Collections.Generic;
using UnityEngine;

namespace SkinShop
{
    /// <summary>一把枪的脾气。只管看起来怎么动，不碰伤害、射速、后坐力数值。</summary>
    internal class Temper
    {
        /// <summary>每发：往后退多少米、抬头几度、左右乱晃几度、侧倾几度；弹簧快慢和回弹；镜头多推多少；身子往后顶几度。</summary>
        public float Back = 0.12f, Up = 4, Yaw = 1.2f, Roll = 1.5f, Hz = 6, Damp = 0.45f, Cam = 0.03f, Body = 1.2f;
        /// <summary>枪机走一个来回的秒数；打空后挂不挂机；拉机柄在哪一侧（检视时先看另一侧）。</summary>
        public float Cycle = 0.09f; public bool HoldOpen; public int Handle = 1;
        /// <summary>枪口焰：长、宽、颜色、几个瓣、烟多浓。</summary>
        /// <summary>枪口焰比游戏的枪口再往前多少：原模没画消焰器的枪用。</summary>
        public float Tip;
        public float FlashLen = 0.5f, FlashWide = 0.3f, Smoke = 0.5f; public int Petals = 4; public Color Hot = new Color(1, 0.72f, 0.36f);
        /// <summary>弹壳：右、上、后的初速度，壳长和粗。</summary>
        public Vector3 Shell = new Vector3(2.4f, 1.8f, -0.4f); public float ShellLen = 0.05f, ShellWide = 0.0062f;
        /// <summary>弹匣怎么拔：直着往下，还是先往前翻出来（度）。</summary>
        public float MagTip; public float Mid = 0.2f; /// <summary>枪长，检视的机位按它算。</summary>
        public float Len = 1.05f; /// <summary>枪机和拉机柄各能走多远；拉机柄为 0 就是跟着枪机走。</summary>
        public float Travel = 0.07f, HandleTravel; /// <summary>左手拉哪里；打空后是拍挂机柄还是拉一下。</summary>
        public Vector3 Knob = new Vector3(0.05f, 0.14f, 0.2f); public bool Slap;

        private static readonly Temper common = new Temper { Back = 0.13f, Up = 3.2f, Yaw = 1, Roll = 1.2f, Hz = 7, Damp = 0.5f, Cam = 0.015f, Body = 0.8f, FlashLen = 0, Smoke = 0.25f };
        private static readonly Dictionary<int, Temper> all = new Dictionary<int, Temper>
        {
            // AK-103：重。慢悠悠地往后砸，枪口乱跳，火大烟多，壳子甩得远
            [238] = new Temper { Back = 0.24f, Up = 7, Yaw = 4.5f, Roll = 6, Hz = 5.2f, Damp = 0.4f, Cam = 0.05f, Body = 5, Cycle = 0.1f, Handle = 1, FlashLen = 0.62f, FlashWide = 0.42f, Petals = 4, Smoke = 0.8f, Hot = new Color(1, 0.62f, 0.26f), Shell = new Vector3(3.6f, 1.7f, 1.4f), ShellLen = 0.039f, ShellWide = 0.0057f, MagTip = 34, Travel = 0.068f, Knob = new Vector3(0.07f, 0.135f, 0.17f) },
            // M7：沉而脆。退得短、收得快，几乎不歪，火小而白
            [788] = new Temper { Back = 0.22f, Up = 3.5f, Yaw = 1.4f, Roll = 1.6f, Hz = 8.5f, Damp = 0.55f, Cam = 0.045f, Body = 3.2f, Cycle = 0.07f, HoldOpen = true, Handle = -1, FlashLen = 0.42f, FlashWide = 0.3f, Petals = 6, Smoke = 0.4f, Hot = new Color(1, 0.86f, 0.66f), Shell = new Vector3(2.6f, 2.3f, -0.6f), ShellLen = 0.051f, ShellWide = 0.006f, MagTip = 0, Travel = 0.08f, HandleTravel = 0.11f, Slap = true, Mid = 0.15f, Len = 1.22f, Knob = new Vector3(-0.03f, 0.21f, -0.05f) },
            // M14：一发一顿。整个人被顶一下，枪口高高抬起，再慢慢压回来
            [787] = new Temper { Back = 0.36f, Up = 13, Yaw = 3, Roll = 4, Hz = 3.4f, Damp = 0.5f, Cam = 0.11f, Body = 10, Cycle = 0.13f, HoldOpen = true, Handle = 1, FlashLen = 0.85f, FlashWide = 0.26f, Petals = 5, Smoke = 1, Hot = new Color(1, 0.7f, 0.34f), Shell = new Vector3(2.2f, 3.4f, 0.9f), ShellLen = 0.051f, ShellWide = 0.006f, MagTip = 26, Mid = 0.35f, Len = 1.34f, Travel = 0.115f, Knob = new Vector3(0.07f, 0.145f, 0.27f) },
            // StG 77A3：重心在后面，稳。退得短，几乎不抬头，顺滑
            [654] = new Temper { Back = 0.17f, Up = 2.6f, Yaw = 1.6f, Roll = 2.2f, Hz = 7.2f, Damp = 0.46f, Cam = 0.03f, Body = 2.6f, Cycle = 0.075f, HoldOpen = true, Handle = -1, FlashLen = 0.36f, FlashWide = 0.3f, Petals = 4, Smoke = 0.35f, Hot = new Color(1, 0.78f, 0.46f), Shell = new Vector3(3, 1.9f, 0.5f), ShellLen = 0.045f, ShellWide = 0.0053f, MagTip = 14, Mid = 0.0f, Travel = 0.085f, HandleTravel = 0.125f, Knob = new Vector3(-0.1f, 0.165f, 0.205f) },
        };
        static Temper() { var t = (Temper)all[654].MemberwiseClone(); t.Tip = 0.12f; all[653] = t; }     // StG 77 和 77A3 同一个脾气
        public static bool Own(int type) => all.ContainsKey(type);
        public static Temper Of(int type) => all.TryGetValue(type, out var t) ? t : common;
    }
}
