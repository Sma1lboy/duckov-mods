using System;
using System.Collections.Generic;

namespace DuckShared
{
    /// <summary>
    /// 一个箱子里「谁在搜哪件、搜到哪了」。只有规则，不碰画面、不碰游戏类型、不读时钟，分屏和联机共用这一份。
    /// 物品用调用方分配的编号，玩家用 0 到 3，时间是调用方给的秒数，只要一直往前走就行。
    ///
    /// 判定端（分屏本机、联机房主）用 Open / Close / Sync / Claim / Release / Advance。
    /// 显示端（联机客机）只用 Load 整个覆盖，然后读；不要自己 Advance。
    /// 每次状态真的变了 Version 加一，据此发包或刷新界面。进度不算变化，它由开始时间和时长算出来。
    /// </summary>
    public sealed class SearchBoard
    {
        public const int Nobody = -1;
        /// <summary>一件物品的状态。Who 是正在搜它的人，没有就是 Nobody，此时 Start 没有意义。</summary>
        public struct Entry { public int Id; public bool Done; public int Who; public double Start, Length; }

        private readonly List<Entry> items = new List<Entry>(); private readonly SortedSet<int> open = new SortedSet<int>();
        public int Version { get; private set; }
        public int Count => items.Count;
        public Entry this[int i] => items[i];
        public IEnumerable<int> Openers => open;
        public bool IsOpen(int who) => open.Contains(who);
        /// <summary>全部搜完了。空箱子也算。</summary>
        public bool AllDone { get { foreach (var e in items) if (!e.Done) return false; return true; } }

        // ---- 查询 ----
        public bool TryGet(int id, out Entry e) { int i = Find(id); e = i < 0 ? default : items[i]; return i >= 0; }
        /// <summary>这个人占着的编号，没有返回假。</summary>
        public bool TryClaimOf(int who, out int id) { foreach (var e in items) if (e.Who == who) { id = e.Id; return true; } id = 0; return false; }
        /// <summary>0 到 1。没人在搜时是 0，搜完是 1。</summary>
        public float Progress(int id, double now) { int i = Find(id); if (i < 0) return 0; var e = items[i]; if (e.Done) return 1; if (e.Who == Nobody) return 0; return e.Length <= 0 ? 1 : (float)Math.Max(0, Math.Min(1, (now - e.Start) / e.Length)); }

        // ---- 判定 ----
        /// <summary>有人开箱。占哪件由下一次 Advance 决定，想立刻占就先开箱再 Claim。</summary>
        public void Open(int who) { if (who >= 0 && open.Add(who)) Version++; }
        /// <summary>关箱、走开、被打断、倒地、掉线都走这里：放开他占的那件，进度清零。</summary>
        public void Close(int who) { Release(who); if (open.Remove(who)) Version++; }
        /// <summary>只放开，不关箱。下一次 Advance 会再给他占一件。</summary>
        public void Release(int who) { for (int i = 0; i < items.Count; i++) if (items[i].Who == who) Free(i); }

        /// <summary>
        /// 把箱子现在的内容告诉它，按摆放顺序给。新出现的加进来，不在了的去掉，还在的保留占用和进度。
        /// 已搜过的只会变成已搜过，不会退回去。
        /// </summary>
        public void Sync(IReadOnlyList<(int id, double length, bool done)> now)
        {
            bool same = now.Count == items.Count; for (int i = 0; same && i < now.Count; i++) same = items[i].Id == now[i].id && (items[i].Done || !now[i].done); if (same) return;
            var old = new Dictionary<int, Entry>(items.Count); foreach (var e in items) old[e.Id] = e; items.Clear();
            foreach (var (id, length, done) in now) { if (!old.TryGetValue(id, out var e)) e = new Entry { Id = id, Who = Nobody, Length = length, Done = done }; else if (done && !e.Done) { e.Done = true; e.Who = Nobody; } if (Find(id) < 0) items.Add(e); }
            Version++;
        }

        /// <summary>改成搜这一件。别人占着、已经搜完、没开箱都会失败，失败时什么都不变。</summary>
        public bool Claim(int who, int id, double now)
        {
            int i = Find(id); if (i < 0 || !open.Contains(who)) return false; var e = items[i]; if (e.Done) return false; if (e.Who == who) return true; if (e.Who != Nobody) return false;
            Release(who); e.Who = who; e.Start = now; items[i] = e; Version++; return true;
        }

        /// <summary>
        /// 推进到 now：到时间的算搜完，编号放进 finished；手上空着的人按顺序占下一件没人占的。
        /// 接着搜的那件从上一件搜完的时刻算起，所以一帧很长也不会吃亏，也不会多得。
        /// </summary>
        public void Advance(double now, List<int> finished = null)
        {
            var free = new Dictionary<int, double>(); foreach (int p in open) if (!TryClaimOf(p, out _)) free[p] = now;
            while (true)
            {
                foreach (int p in open) { if (!free.TryGetValue(p, out double from)) continue; int n = items.FindIndex(e => !e.Done && e.Who == Nobody); if (n < 0) break; var e2 = items[n]; e2.Who = p; e2.Start = from; items[n] = e2; free.Remove(p); Version++; }
                int due = -1; for (int i = 0; i < items.Count; i++) if (items[i].Who != Nobody && !items[i].Done && items[i].Start + items[i].Length <= now && (due < 0 || items[i].Start + items[i].Length < items[due].Start + items[due].Length)) due = i; if (due < 0) return;
                var d = items[due]; if (open.Contains(d.Who)) free[d.Who] = d.Start + d.Length; d.Done = true; d.Who = Nobody; items[due] = d; finished?.Add(d.Id); Version++;
            }
        }

        // ---- 快照 ----
        public Entry[] Snapshot() => items.ToArray();
        /// <summary>用别处判定好的结果整个覆盖。开始时间要先换算成本机的时间。</summary>
        public void Load(IEnumerable<Entry> all) { items.Clear(); items.AddRange(all); Version++; }

        private int Find(int id) { for (int i = 0; i < items.Count; i++) if (items[i].Id == id) return i; return -1; }
        private void Free(int i) { var e = items[i]; e.Who = Nobody; e.Start = 0; items[i] = e; Version++; }
    }
}
