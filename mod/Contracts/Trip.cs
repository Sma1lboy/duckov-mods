using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Duckov.Scenes;
using ItemStatsSystem;
using UnityEngine;

namespace Contracts
{
    /// <summary>
    /// 跟着「一局」走、不跟着图走的东西。原版局内可以从一张图直接去另一张，还是同一局（RaidInfo 的 ID 不变），
    /// 但场景里的 Raid 会跟着旧图没掉。单子、暴露计时、这局发生过什么都放在这里，新图的 Raid 接着用，所以来回换图也不会多发单、多空投、多给钱。
    /// </summary>
    internal static class Trip
    {
        public static Run Run = new Run(); public static Leak Leak = Fresh(); /// <summary>来过几队搜捕队。</summary>
        public static int Waves; /// <summary>大事件、小事件和值钱的东西，一局各一次。</summary>
        public static bool Event, Minor, Prize; /// <summary>事件刷出来过多少敌人；记下的额外报酬是第几档（0 没有）和它叫什么。</summary>
        public static int Men, Bonus; public static string BonusName; /// <summary>这一局第一张图是什么时刻开始的（Time.time），还没进图是 NaN；上一队搜捕队是整局的第几秒来的。</summary>
        public static float Zero = float.NaN, Wave = float.NegativeInfinity;
        private static Leak Fresh() => new Leak { every = 28 };
        public static bool Open => Run.state == State.Active || Run.state == State.Holding || Run.state == State.Ready;
        /// <summary>原版开新的一局时才清。</summary>
        public static void Clear(RaidUtilities.RaidInfo _) { Run = new Run(); Leak = Fresh(); Waves = Men = Bonus = 0; Zero = float.NaN; Wave = float.NegativeInfinity; Event = Minor = Prize = false; }

        /// <summary>给借来的原版物品换上目标物的名字。名字不进存档，换图后要再来一次。</summary>
        public static void Dress(Item i, Job j) { i.MaxStackCount = 1; i.DisplayNameRaw = Text.Key("Thing", j.thingZh, j.thingEn); i.SetBool("ContractsTarget", true); i.Inspected = true; i.FromInfoKey = "Contracts_Thing"; }
        /// <summary>身上、宠物包（store 时加上仓库）里的目标物，套在别的包里的也算。</summary>
        public static List<Item> Targets(bool store = false)
        {
            var roots = People.All.Select(p => p.CharacterItem).Where(i => i != null).ToList(); foreach (var bag in new[] { PetProxy.PetInventory, store ? PlayerStorage.Inventory : null }) if (bag != null) roots.AddRange(bag.Where(i => i != null));
            return roots.SelectMany(r => r.GetAllChildren()).Where(i => i != null && i.GetBool("ContractsTarget")).Distinct().ToList();
        }
        /// <summary>
        /// 收走一件目标物。便携硬盘原版能叠三个，带回家以后玩家自己的可能已经叠进来：那就只扣掉一个、去掉标记，剩下的是他的。
        /// </summary>
        public static void Scrap(Item i)
        {
            if (i == null) return; if (i.StackCount <= 1) { i.Detach(); i.DestroyTree(); return; }
            var p = ItemAssetsCollection.GetPrefab(i.TypeID); if (p != null) { i.MaxStackCount = p.MaxStackCount; i.DisplayNameRaw = p.DisplayNameRaw; } i.StackCount -= 1; i.SetBool("ContractsTarget", false);
        }
        /// <summary>没有单子要它了，就从身上和仓库里收走：换图作废的、带着它退出再进的、别的漏网的。</summary>
        public static void Sweep(bool store) { if (Open && Run.job.kind == Kind.Fetch) return; var l = Targets(store); foreach (var i in l) Scrap(i); if (l.Count > 0) Log.Info("收走没用的目标物 " + l.Count + " 件"); }
        /// <summary>放进主场景：进地下室、进屋换的是子场景，留在子场景里会跟着没掉。</summary>
        public static void Keep(GameObject g) { if (MultiSceneCore.Instance != null) MultiSceneCore.MoveToMainScene(g); }
        /// <summary>跟着现在这个子场景走：人进了地下室就先藏起来、停住，出来接着。</summary>
        public static void Stay(GameObject g) { if (MultiSceneCore.Instance != null) MultiSceneCore.MoveToActiveWithScene(g, UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex); }
    }
}
