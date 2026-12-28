using System;
using System.Collections.Generic;
using System.Linq;

namespace NetCoop.Core
{
    /// <summary>消息编号。改动任何一条消息的格式，都要把 Proto.Version 加一。</summary>
    public enum Msg : byte
    {
        // 房间
        Hello = 1, Welcome, Refuse, Roster, Ready, Stage, Ping, Pong, Say, Wait, Dress,
        // 玩家
        Move = 20, Look, Act, Correct, Jump,
        // 切图
        TravelAsk = 40, TravelVote, TravelOff, Travel, LevelData, LevelReady, AllReady, SubScene, SubAsk, Flag, FlagAsk, Clock, Evac,
        // 敌人
        FoeAdd = 60, FoeGone, FoeMove, FoeGear, Shot, HitAsk, Hurt, Dead, HitYou, BuffYou, Blast, Throw, PropHit, PropDead,
        // 物品
        BoxOpen = 80, BoxDeny, BoxData, BoxMarks, BoxOps, BoxOk, BoxNo, BoxClaim, BoxClose, BoxUsed, BoxAdd, DropAsk, DropAdd, DropGone, PickAsk, PickOk, PickNo, OpAck,
        // 胜负
        Down = 100, Help, Raise, Lost
    }

    public enum Stage : byte { Room = 0, Base = 1, Raid = 2 }
    public enum Refusal : byte { Protocol = 1, Game, Mods, Full, Busy, Banned }

    public sealed class ModEntry { public string Name, Title; public ulong Hash; }

    /// <summary>进门时交的资料。</summary>
    public sealed class Hello
    {
        public int Protocol; public string Game, Name; /// <summary>重连凭据，第一次进门时为 0。</summary>
        public ulong Key; public ulong Raid; public uint LastOp; public readonly List<ModEntry> Mods = new List<ModEntry>();
        public void Write(Writer w)
        { w.U8((int)Msg.Hello).U16(Protocol).Str(Game).Str(Name).U64(Key).U64(Raid).U32(LastOp).Var((uint)Mods.Count); foreach (var m in Mods) w.Str(m.Name).Str(m.Title).U64(m.Hash); }
        /// <summary>协议号不同就不再往下读：后面的格式可能不一样。</summary>
        public static Hello Read(Reader r)
        {
            var h = new Hello { Protocol = r.U16() }; if (h.Protocol != Proto.Version) return h; h.Game = r.Str(64); h.Name = Proto.Clean(r.Str(128), 24); h.Key = r.U64(); h.Raid = r.U64(); h.LastOp = r.U32();
            int n = r.Count(300); for (int i = 0; i < n; i++) h.Mods.Add(new ModEntry { Name = r.Str(200), Title = Proto.Clean(r.Str(400), 60), Hash = r.U64() }); r.End(); return h;
        }
    }

    public static class Proto
    {
        public const int Version = 7, MaxPlayers = 4;

        /// <summary>名字里的换行、控制字符和富文本标签去掉。</summary>
        public static string Clean(string s, int max)
        { var t = new string((s ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim(); if (t.Length > max) t = t.Substring(0, char.IsHighSurrogate(t[max - 1]) ? max - 1 : max); return t.Length == 0 ? "?" : t; }

        /// <summary>核对来人。返回空表示放行，否则是拒绝原因和给人看的明细。</summary>
        public static (Refusal why, List<string> detail)? Check(Hello guest, Hello host)
        {
            if (guest.Protocol != host.Protocol) return (Refusal.Protocol, new List<string> { host.Protocol.ToString(), guest.Protocol.ToString() });
            if (guest.Game != host.Game) return (Refusal.Game, new List<string> { host.Game, guest.Game });
            var diff = new List<string>(); var mine = new Dictionary<string, ModEntry>(); foreach (var m in host.Mods) mine[m.Name] = m; var theirs = new Dictionary<string, ModEntry>(); foreach (var m in guest.Mods) theirs[m.Name] = m;
            // 前缀：- 来人缺少，+ 来人多出，~ 内容不同（房主的），紧跟一条 = 是来人的，名字里带版本号
            foreach (var m in mine.Values) if (!theirs.TryGetValue(m.Name, out var o)) diff.Add("-" + m.Title); else if (o.Hash != m.Hash) { diff.Add("~" + m.Title); diff.Add("=" + o.Title); }
            foreach (var m in theirs.Values) if (!mine.ContainsKey(m.Name)) diff.Add("+" + m.Title);
            return diff.Count == 0 ? ((Refusal, List<string>)?)null : (Refusal.Mods, diff);
        }
    }

    /// <summary>对局日志是否该补进存档。</summary>
    public static class JournalRule
    {
        public enum Do { Nothing, Restore, Archive }
        /// <param name="saveStamp">存档现在的保存时间。</param>
        /// <param name="entryStamp">出击时记下的保存时间。</param>
        /// <param name="settled">存档里记着的、最近一次已结算的对局。</param>
        public static Do Decide(bool hasJournal, ulong raid, long entryStamp, long saveStamp, ulong settled, bool hasItems)
        {
            if (!hasJournal) return Do.Nothing; if (settled == raid) return Do.Archive;   // 已经结算，只是没来得及删
            if (saveStamp != entryStamp) return Do.Archive;                                 // 之后单人玩过，不能倒回去
            return hasItems ? Do.Restore : Do.Archive;
        }
    }

    /// <summary>
    /// 房主对每名玩家的操作记账，保证每个操作只做一次。客机按序号递增发送，断线重发同一序号时返回上次的结果。
    /// </summary>
    public sealed class OpLedger
    {
        private readonly Dictionary<uint, byte[]> done = new Dictionary<uint, byte[]>(); private readonly Queue<uint> order = new Queue<uint>(); public uint Last { get; private set; }
        /// <returns>真表示第一次见到，应当执行；假时 reply 是上次的答复，可能为空。</returns>
        public bool Begin(uint op, out byte[] reply) { reply = null; if (op == 0) throw new BadPacket("操作序号"); if (done.TryGetValue(op, out reply)) return false; if (op <= Last) return false; Last = op; return true; }
        public void Finish(uint op, byte[] reply) { done[op] = reply; order.Enqueue(op); if (order.Count > 64) done.Remove(order.Dequeue()); }
        /// <summary>重连时，对方没收到答复的操作。</summary>
        public IEnumerable<byte[]> After(uint seen) => order.Where(o => o > seen).Select(o => done[o]).Where(b => b != null);
    }
}
