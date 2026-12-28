using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Cysharp.Threading.Tasks;
using Duckov.Scenes;
using Pathfinding;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Contracts
{
    /// <summary>图上的一个落点，带着离它最近的地名。</summary>
    internal sealed class Spot
    {
        public Vector3 at; public string zh, en; public static string Scene => string.IsNullOrEmpty(MultiSceneCore.ActiveSubSceneID) ? MultiSceneCore.MainSceneID : MultiSceneCore.ActiveSubSceneID;
    }

    /// <summary>
    /// 一张图要告诉我们的事：叫得出名字的地方。箱子、出口、路都现场去找。
    /// 以后接别的图，只要再写一个，把路口和地名报上来，别处都不用改。
    /// </summary>
    internal interface IGround { /* 出发前的单子用它认图 */ string Id { get; } bool Fits(string scene); IEnumerable<Place> Places(); /* 这张图能办的事件 */ IList<string> Beats { get; } /* 地图边上能进人、能当撤离点的路口，大概位置就行 */ IEnumerable<Vector3> Gates(); /* 出口有自己规则的图在这里报；空着就现场找原版的撤离圈 */ List<(Place place, CountDownArea area)> Exits() => null; }

    /// <summary>零号区。地名和坐标来自游戏里实测。</summary>
    internal sealed class GroundZero : IGround
    {
        public string Id => "ground"; public static IList<Place> Known => all.Select(p => new Place { id = p.id, zh = p.zh, en = p.en, x = p.x, y = p.y, z = p.z, r = p.r, worth = p.worth }).ToList();
        public bool Fits(string s) => s == "Level_GroundZero_1" || s == "Level_GroundZero_Main"; public IList<string> Beats { get; } = new[] { "drop", "squad", "exit" };
        private static Place P(string id, string zh, string en, float x, float y, float z, float r = 14, int worth = 1) => new Place { id = id, zh = zh, en = en, x = x, y = y, z = z, r = r, worth = worth };
        private static readonly Place[] all =
        {
            P("wood", "树林小路", "Forest Path", 271.6f, 0, 118.8f, 16), P("road", "公路营地", "Road Camp", 433.6f, 0, 278.4f, 22, 2), P("nw", "西北营地", "Northwest Camp", 276.4f, 0, 260.7f, 18), P("hill", "矮山", "Small Hill", 326, 15, 226, 13),
            P("gym", "健身狂人的家", "Gym Rat's Home", 466, 0.3f, 199, 12), P("cave", "山洞入口", "Cave Entrance", 322.6f, 0, 194, 12), P("north", "北山", "North Mountain", 194, 20, 265, 14, 2), P("tower", "信号塔", "Signal Tower", 486, 0, 156, 14), P("bunker", "地堡入口", "Bunker Entrance", 455, 0, 106, 14), P("bridge", "桥下", "Under the Bridge", 298, -8, 163, 16)
        };
        public IEnumerable<Place> Places() => all;
        private static readonly Vector3[] gates = { new Vector3(252, 0, 110), new Vector3(217, 0, 148), new Vector3(262, 0, 262), new Vector3(455, 0, 110), new Vector3(462, 0, 298), new Vector3(498, 0, 185), new Vector3(338, 0, 269) }; public IEnumerable<Vector3> Gates() => gates;
    }


    internal static class Land
    {
        private static readonly List<IGround> grounds = new List<IGround>
        {
            new GroundZero(),
        };
        /// <summary>别的图从这里登记。</summary>
        public static void Add(IGround g) => grounds.Insert(0, g);
        public static IGround Here { get { var s = MultiSceneCore.MainScene.HasValue ? MultiSceneCore.MainSceneID : null; return s == null ? null : grounds.FirstOrDefault(g => g.Fits(s) || g.Fits(MultiSceneCore.ActiveSubSceneID)); } }
        public static Vector3 Of(Place p) => new Vector3(p.x, p.y, p.z);

        /// <summary>贴到能走的地面上。</summary>
        public static bool Snap(Vector3 p, out Vector3 at, float far = 3) { at = p; if (AstarPath.active == null) return false; var n = AstarPath.active.GetNearest(p, NNConstraint.Walkable); if (n.node == null) return false; at = n.position; return Vector2.Distance(new Vector2(at.x, at.z), new Vector2(p.x, p.z)) < far && Mathf.Abs(at.y - p.y) < 3; }
        /// <summary>从玩家脚下走得过去。</summary>
        public static bool Linked(Vector3 a, Vector3 b) { if (AstarPath.active == null) return false; var x = AstarPath.active.GetNearest(a, NNConstraint.Walkable).node; var y = AstarPath.active.GetNearest(b, NNConstraint.Walkable).node; return x != null && y != null && PathUtilities.IsPathPossible(x, y); }
        /// <summary>真要走多远（米）；走不到是无穷。要当场寻路，别在大循环里用。</summary>
        public static float Walk(Vector3 a, Vector3 b) { if (!Linked(a, b)) return float.PositiveInfinity; Paths++; try { var p = ABPath.Construct(a, b, null); p.Claim(Mine); AstarPath.StartPath(p, true); p.BlockUntilCalculated(); float l = p.error ? float.PositiveInfinity : Straight(p); p.Release(Mine); return l; } catch (System.Exception e) { Log.Info("量路程出错，按直线算：" + e.Message); return Flat(a, b); } }
        private static readonly object Mine = new object(); public static int Paths;
        /// <summary>寻路给的是一串大三角形的中心，来回折，直接相加会虚高一倍到两倍；先拉直再量。</summary>
        private static float Straight(ABPath p)
        {
            var parts = Funnel.SplitIntoParts(p); Funnel.Simplify(parts, ref p.path); float sum = 0; Vector3? last = null; void To(Vector3 v) { if (last != null) sum += Vector3.Distance(last.Value, v); last = v; }
            foreach (var part in parts) if (part.type == Funnel.PartType.NodeSequence) foreach (var v in Funnel.Calculate(Funnel.ConstructFunnelPortals(p.path, part), false)) To(v); else { To(part.startPoint); To(part.endPoint); }
            return sum;
        }
        /// <summary>从一处往外扩散，走这么多米以内到得了的地方。一次问很多个点用这个，比一个个寻路便宜得多，也不会为走不到的点搜遍全图。米数按没拉直的路算，比真走的虚高一到两倍。算不出来（出错、太久）返回空，意思是「不知道」，别当成「哪儿都到不了」。</summary>
        public static async UniTask<HashSet<GraphNode>> Flood(Vector3 from, float meters)
        {
            // 在寻路线程里算，这边一帧一帧等，不能干等：机器忙的时候干等要一两百毫秒，画面会顿一下
            if (AstarPath.active == null) return null; Paths++; var world = AstarPath.active; var p = ConstantPath.Construct(from, (int)(meters * 1000)); p.Claim(Mine);
            try { AstarPath.StartPath(p, true); float end = Time.unscaledTime + Patience; while (!p.IsDone()) { await UniTask.Yield(); if (world == null || AstarPath.active != world) return null; if (Time.unscaledTime > end) { Log.Info("算走得到的范围太久，这次不按路程挑人"); return null; } } return p.error ? null : new HashSet<GraphNode>(p.allNodes); }
            catch (System.Exception e) { Log.Info("算走得到的范围出错，这次不按路程挑人：" + e.Message); return null; }
            finally { p.Release(Mine); }
        }
        public static float Patience = 3; // 最多等几秒，测试会调
        public static bool In(HashSet<GraphNode> near, Vector3 p) { if (near == null) return true; var n = AstarPath.active.GetNearest(p, NNConstraint.Walkable).node; return n != null && near.Contains(n); }
        /// <summary>隔着一堵墙也「走得到」，但可能要绕整张图。绕得太离谱的不算。</summary>
        public static bool Near(Vector3 a, Vector3 b) => Walk(a, b) <= Flat(a, b) * 3 + 80;
        /// <summary>周围一圈（3 米）有几个方向是敞开的，满分 12。只查网格的边，不寻路，便宜。</summary>
        public static int Room(Vector3 c) { var n = AstarPath.active != null ? AstarPath.active.GetNearest(c, NNConstraint.Walkable).node : null; if (n == null || !(n.Graph is IRaycastableGraph g)) return 12; int k = 0; for (int i = 0; i < 12; i++) if (!g.Linecast(c, c + Quaternion.Euler(0, i * 30, 0) * Vector3.forward * 3.2f)) k++; return k; }
        /// <summary>
        /// 给敌人一个好找的地方。原版追查时会在声音周围 3 米里随便挑一点走过去；声音贴着墙，就可能挑到墙那边，直线几米却要绕一千多米。
        /// 所以挪到离原处最近、一圈都敞开的地方，而且从人站的地方走得到。
        /// </summary>
        public static Vector3 Roomy(Vector3 at, Vector3 own, HashSet<GraphNode> close)
        {
            if (!Snap(at, out var hint, 14)) hint = own; var best = own; int top = -1;
            foreach (var mid in new[] { hint, own }) for (int ring = 0; ring <= 5; ring++) for (int i = 0; i < (ring == 0 ? 1 : 12); i++)
            {
                if (!Snap(mid + Quaternion.Euler(0, i * 30 + ring * 15, 0) * Vector3.forward * ring * 2, out var c, 1.5f)) continue; int k = Room(c); if (k <= top) continue;
                if (!In(close, c)) continue; best = c; top = k; if (k == 12) return c;
            }
            return best;
        }
        private static int Solid => ~LayerMask.GetMask("Interactable", "Character", "DamageReceiver", "HeadCollider", "Ignore Raycast", "UI", "TransparentFX");
        /// <summary>头上没有屋顶，周围也摆得下一只箱子加一顶伞。</summary>
        public static bool Clear(Vector3 at, float wide)
        {
            if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.up, 60, Solid, QueryTriggerInteraction.Ignore)) return false;
            for (int i = 0; i < 8; i++) { var d = Quaternion.Euler(0, i * 45, 0) * Vector3.forward * wide; if (!Snap(at + d, out _, 0.7f) || Physics.Raycast(at + Vector3.up * 0.9f, d, wide, Solid, QueryTriggerInteraction.Ignore) || Physics.Raycast(at + d + Vector3.up * 0.5f, Vector3.up, 60, Solid, QueryTriggerInteraction.Ignore)) return false; } return true;
        }
        /// <summary>空投落哪：离玩家 55 到 130 米、走得到、开阔、不贴着出口。找不到就这局不投。</summary>
        public static Spot Open(Dice d, IList<Place> places, IList<Vector3> exits, float min = 55, float max = 130)
        {
            var me = People.All.FirstOrDefault(); if (me == null) return null; var from = me.transform.position; var seeds = places.Select(Of).Concat(Boxes().Select(b => b.transform.position)).ToList(); if (seeds.Count == 0) return null;
            int walks = 0; for (int k = 0; k < 400; k++) { var seed = d.Of(seeds); var c = seed + Quaternion.Euler(0, d.In(0, 360), 0) * Vector3.forward * d.In(4, 18); float far = Vector3.Distance(c, from); if (far < min || far > max || !Snap(c, out var at, 1.5f) || exits.Any(e => Vector3.Distance(e, at) < 25) || !Clear(at, 2.4f) || !Linked(from, at) || walks++ < 12 && !Near(from, at)) continue; return new Spot { at = at, zh = Name(at, places, true), en = Name(at, places, false) }; } return null;
        }
        /// <summary>能用的路口：自己报的加上原版预备的，每个都现场挪到附近的开阔地上，挪不到就不要。</summary>
        public static List<Vector3> Gates() { var l = new List<Vector3>(); foreach (var g in (Here?.Gates() ?? Enumerable.Empty<Vector3>()).Concat(Vanilla())) for (int i = 0; i < 41; i++) { var p = g + Quaternion.Euler(0, i * 45, 0) * Vector3.forward * (i == 0 ? 0 : (1 + (i - 1) / 8) * 2.5f); if (!Snap(p, out var at, 1.5f) || !Clear(at, 2)) continue; if (l.All(x => Flat(x, at) > 15)) l.Add(at); break; } return l; }
        private static List<Vector3> Vanilla() => MultiSceneCore.Instance == null ? new List<Vector3>() : MultiSceneCore.Instance.SubScenes.Where(s => s.sceneID == Spot.Scene).SelectMany(s => s.cachedLocations).Where(l => l.path.StartsWith("Exits/")).Select(l => l.position).ToList();
        public static IEnumerable<InteractableLootbox> Boxes() => Object.FindObjectsOfType<Duckov.Utilities.LootBoxLoader>().Select(l => l.GetComponent<InteractableLootbox>()).Where(b => b != null && b.gameObject.activeInHierarchy);
        /// <summary>这一点叫什么：就在某处就说那处，离得远就说「某处北边」。</summary>
        public static string Name(Vector3 at, IList<Place> places, bool zh)
        {
            var p = places.OrderBy(x => Flat(Of(x), at)).FirstOrDefault(); if (p == null) return zh ? "地图中部" : "the map"; var o = at - Of(p); o.y = 0; if (o.magnitude < p.r + 4) return zh ? p.zh : p.en; return zh ? p.zh + Way(o, true) + "边" : Way(o, false) + " of " + p.en;
        }
        public static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        /// <summary>方向按小地图来：上北下南。</summary>
        public static string Way(Vector3 o, bool zh) { int i = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(o.x, o.z) * Mathf.Rad2Deg, 360) / 45) % 8; return (zh ? new[] { "北", "东北", "东", "东南", "南", "西南", "西", "西北" } : new[] { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" })[i]; }
        public static List<(Place place, CountDownArea area)> Exits(IList<Place> places)
        {
            var l = new List<(Place, CountDownArea)>(); foreach (var a in Object.FindObjectsOfType<CountDownArea>()) { var at = a.transform.position; string zh = Name(at, places, true), en = Name(at, places, false); if (!zh.Contains("撤离")) zh += "的撤离点"; l.Add((new Place { id = $"exit_{at.x:0}_{at.z:0}", zh = zh, en = En.Exit(en), x = at.x, y = at.y, z = at.z, exit = true }, a)); }
            foreach (var g in l.GroupBy(x => x.Item1.zh).Where(g => g.Count() > 1)) { var mid = g.Aggregate(Vector3.zero, (s, x) => s + Of(x.Item1)) / g.Count(); foreach (var x in g) { var o = Of(x.Item1) - mid; x.Item1.zh = Way(o, true) + "边" + x.Item1.zh; x.Item1.en = En.Side(Way(o, false), x.Item1.en); } } return l;
        }
    }
}
