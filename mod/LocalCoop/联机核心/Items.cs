using System;
using System.Collections.Generic;

namespace NetCoop.Core
{
    /// <summary>物品上的一个变量。只有整数、小数、是非、文字和原始字节，都不会被当成程序类型解析。</summary>
    public struct Value { public string Key; public byte Type; public int I; public float F; public string S; public byte[] B; public const byte Int = 0, Float = 1, Bool = 2, Text = 3, Raw = 4; }

    /// <summary>一件物品和里面装的一切。Uid 由房主发，0 表示还没有。</summary>
    public sealed class ItemNode
    {
        public int Type; public uint Uid; public bool Seen;
        public readonly List<Value> Vars = new List<Value>();
        public readonly List<KeyValuePair<string, ItemNode>> Slots = new List<KeyValuePair<string, ItemNode>>();
        public readonly List<KeyValuePair<int, ItemNode>> Bag = new List<KeyValuePair<int, ItemNode>>();
        public int Size { get { int n = 1; foreach (var s in Slots) n += s.Value.Size; foreach (var b in Bag) n += b.Value.Size; return n; } }
        public int Count { get { foreach (var v in Vars) if (v.Key == "Count" && v.Type == Value.Int) return v.I; return 1; } }
    }

    /// <summary>物品的网络格式。数量、深度、文字长度都有上限。</summary>
    public static class ItemWire
    {
        public const int MaxNodes = 1500, MaxDepth = 8, MaxVars = 48, MaxSlots = 48, MaxPos = 1023, MaxKey = 64, MaxText = 4096;

        public static void Write(Writer w, ItemNode n) => Write(w, n, 0);
        private static void Write(Writer w, ItemNode n, int depth)
        {
            if (depth > MaxDepth) throw new ArgumentException("物品嵌套太深"); w.Var((uint)n.Type).Var(n.Uid).Bool(n.Seen).Var((uint)n.Vars.Count);
            foreach (var v in n.Vars)
            { w.Str(v.Key).U8(v.Type); switch (v.Type) { case Value.Int: w.I32(v.I); break; case Value.Float: w.F32(v.F); break; case Value.Bool: w.Bool(v.I != 0); break; case Value.Text: w.Str(v.S); break; default: w.Bytes(v.B); break; } }
            w.Var((uint)n.Slots.Count); foreach (var s in n.Slots) { w.Str(s.Key); Write(w, s.Value, depth + 1); }
            w.Var((uint)n.Bag.Count); foreach (var b in n.Bag) { w.Var((uint)b.Key); Write(w, b.Value, depth + 1); }
        }

        /// <param name="known">物品编号在本机是否存在。对不上就拒绝，不生成占位物品。</param>
        public static ItemNode Read(Reader r, Func<int, bool> known) { int left = MaxNodes; return Read(r, known, 0, ref left); }
        private static ItemNode Read(Reader r, Func<int, bool> known, int depth, ref int left)
        {
            if (depth > MaxDepth) throw new BadPacket("物品嵌套太深"); if (--left < 0) throw new BadPacket("物品太多");
            var n = new ItemNode { Type = r.Count(int.MaxValue), Uid = r.Var(), Seen = r.Bool() }; if (known != null && !known(n.Type)) throw new BadPacket("不认识的物品 " + n.Type);
            int c = r.Count(MaxVars); var keys = new HashSet<string>();
            for (int i = 0; i < c; i++)
            {
                var v = new Value { Key = r.Str(MaxKey), Type = (byte)r.U8() }; if (!keys.Add(v.Key)) throw new BadPacket("变量重复");
                switch (v.Type) { case Value.Int: v.I = r.I32(); break; case Value.Float: v.F = r.F32(); break; case Value.Bool: v.I = r.Bool() ? 1 : 0; break; case Value.Text: v.S = r.Str(MaxText); break; case Value.Raw: v.B = r.Bytes(MaxText); break; default: throw new BadPacket("变量类型"); }
                n.Vars.Add(v);
            }
            keys.Clear(); c = r.Count(MaxSlots); for (int i = 0; i < c; i++) { var k = r.Str(MaxKey); if (!keys.Add(k)) throw new BadPacket("插槽重复"); n.Slots.Add(new KeyValuePair<string, ItemNode>(k, Read(r, known, depth + 1, ref left))); }
            var at = new HashSet<int>(); c = r.Count(MaxPos + 1); for (int i = 0; i < c; i++) { int p = r.Count(MaxPos); if (!at.Add(p)) throw new BadPacket("格子重复"); n.Bag.Add(new KeyValuePair<int, ItemNode>(p, Read(r, known, depth + 1, ref left))); }
            return n;
        }
    }
}
