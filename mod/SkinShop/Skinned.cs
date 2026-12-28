using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SkinShop.Core;
using UnityEngine;

namespace SkinShop
{
    /// <summary>
    /// 穿在一把枪上的皮肤，所有款共用的底子。商城、局内、小图、过场、击杀计数都只认它，不认具体哪一款。
    /// 规矩：材质没备好时 Ready 是假，原枪先留着显示，备好再换；删掉组件时原枪完整还原，自己建的材质和网格都删掉。
    /// </summary>
    internal abstract class Skinned : MonoBehaviour
    {
        public Look Look; public int Type; public float Heat; public bool Ready, Studio; public Transform Root; public int Kills, Triangles;
        /// <summary>只要近的一层：摆着看的枪不会离远，少建一层。</summary>
        public bool NearOnly { get; private set; } /// <summary>只是摆着看的：不许动那件物品本身，比如它的子弹和枪口火焰。</summary>
        public bool Display { get; private set; }
        /// <summary>里面的机关什么时候开始转（齿轮醒过来）。不填就是备好那一刻；过场把它拖到镜头推近时。</summary>
        public float WakeAt { get; set; } = -1;
        /// <summary>样子和型号都填好了，开始换。</summary>
        protected abstract void Begin();

        /// <summary>给一把枪穿上。已经穿着同一件就不重来。</summary>
        public static Skinned Put(GameObject on, int type, Look look, bool studio = false, bool nearOnly = false, bool display = false)
        {
            var s = on.GetComponent<Skinned>(); if (s != null) { if (s.Look != null && s.Look.Key == look.Key) return s; DestroyImmediate(s); }
            var make = Craft.Of(look.Line); if (make == null) return null; s = (Skinned)on.AddComponent(make.Component); s.Look = look; s.Type = type; s.Studio = studio; s.NearOnly = nearOnly; s.Display = display; s.Begin(); return s;
        }
    }

    /// <summary>
    /// 换了枪模以后，原版枪身的网格藏起来和还回去。别的模组切视角时会把枪上的网格全打开（enabled），所以两个开关都关：
    /// forceRenderingOff 让它当帧就画不出来，每帧再把 enabled 关回去，免得有人照着这把枪复制时连原枪一起带走。只看自己记着的那几块。
    /// </summary>
    internal static class Bare
    {
        public static void Hide(List<Renderer> l) { for (int i = 0; i < l.Count; i++) { var r = l[i]; if (r == null) continue; if (r.enabled) r.enabled = false; if (!r.forceRenderingOff) r.forceRenderingOff = true; } }
        public static void Show(List<Renderer> l) { foreach (var r in l) if (r != null) { r.enabled = true; r.forceRenderingOff = false; } }
    }

    /// <summary>一款皮肤怎么做：手里用哪个组件，贴图怎么提前备。加一款就写一个，登记到 All。</summary>
    internal abstract class Craft
    {
        /// <summary>款的编号 → 做法。编号和「款式.json」里的一致。没登记的款不上架。</summary>
        public static readonly Dictionary<string, Craft> All = new Dictionary<string, Craft> { [Lines.Storm] = new StormCraft(), ["amber"] = new RelicCraft("amber"), ["xray"] = new RelicCraft("xray") };
        public static Craft Of(string line) => line != null && All.TryGetValue(line, out var c) ? c : null; public static Craft Of(Look l) => Of(l.Line);
        /// <summary>继承 Skinned 的组件。</summary>
        public abstract Type Component { get; }
        /// <summary>在后台把这件要用的贴图备好。</summary>
        public abstract Task Warm(Look l);
        /// <summary>过场开头那把黑枪照谁的外形做。只借外形，贴图最好早就备好。</summary>
        public abstract Look Raw(int gun);
    }

    /// <summary>雷暴棱镜：通透钻面。</summary>
    internal sealed class StormCraft : Craft
    {
        public override Type Component => typeof(StormGun); public override Task Warm(Look l) => Bring(l);
        /// <summary>贴图和反射图都备好才算好。反射图一帧传一面，不在主线程等后台。</summary>
        private static async Task<Crystal.Sheets> Bring(Look l) { var o = await Crystal.Ready(l); await Shine.Raise(Enumerable.Range(0, Crystal.Groups).Select(g => Crystal.Probe(g, l))); return o; }
        public override Look Raw(int gun) => blank; private static readonly Look blank = new Look { Template = 3, Fine = true, Clear = true, Wear = 0, Seed = 1 };
    }
}
