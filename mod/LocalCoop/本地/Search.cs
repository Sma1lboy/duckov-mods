using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.Scenes;
using Duckov.Utilities;
using DuckShared;
using HarmonyLib;
using ItemStatsSystem;
using UnityEngine;

namespace LocalCoop
{
    /// <summary>
    /// 几个人同翻一个箱子。原版一个箱子只记一个互动的人，这里改成每人各记各的，箱子本身不再被占住。
    /// 谁占哪件由 SearchBoard 判定，规则和联机共用。物品编号用 Unity 的实例号，时间用游戏时间，暂停时大家一起停。
    /// </summary>
    internal static class Search
    {
        private class Hand { public InteractableLootbox Box; public float Time; public bool Open; }
        private class Shared { public InteractableLootbox Box; public Inventory Inv; public readonly SearchBoard Board = new SearchBoard(); public readonly Dictionary<int, Item> Items = new Dictionary<int, Item>(); public int Seen = -1; }
        private static readonly Dictionary<Player, Hand> hands = new Dictionary<Player, Hand>(); private static readonly Dictionary<Inventory, Shared> boxes = new Dictionary<Inventory, Shared>(); private static readonly List<int> done = new List<int>();
        private static double Now => Time.timeAsDouble;
        public static void Reset() { hands.Clear(); foreach (var s in boxes.Values) foreach (var i in s.Items.Values) if (i != null && i.Inspecting) i.Inspecting = false; boxes.Clear(); }

        // ---- 走到箱子前按互动 ----
        /// <summary>这次互动归不归这里管。玩家 1 在基地用键鼠开仓库时仍走原版界面。</summary>
        public static bool Mine(CharacterMainControl c, InteractableBase t, out Player p, out InteractableLootbox box) { box = t as InteractableLootbox; p = Coop.Live && box != null ? LootPanel.For(c) : null; return p != null; }
        public static bool Holding(CharacterMainControl c, out Player p) { p = Coop.Live ? Coop.Of(c) : null; return p != null && hands.ContainsKey(p); }
        public static bool Begin(Player p, InteractableLootbox b)
        {
            if (b.Inventory == null || b.requireItem && !b.TryGetRequiredItem(p.Duck).hasItem) return false; if (b.requireItem && b.whenToUseRequireItem == InteractableBase.WhenToUseRequireItemTypes.OnStartInteract && !Spend(p, b)) return false;
            hands[p] = new Hand { Box = b }; b.OnInteractStartEvent?.Invoke(p.Duck, b); return true;
        }
        /// <returns>假表示这次互动该结束了。</returns>
        public static bool Step(Player p, float dt)
        {
            var h = hands[p]; var b = h.Box; if (b == null || b.Inventory == null || !b.gameObject.activeInHierarchy) return false;
            if (!h.Open)
            {
                h.Time += dt; if (h.Time < b.InteractTime || b.Inventory.Loading) return true; if (b.requireItem && !(b.whenToUseRequireItem == InteractableBase.WhenToUseRequireItemTypes.None ? Unlock(b) : Spend(p, b))) return false;
                h.Open = true; b.OnInteractTimeoutEvent?.Invoke(p.Duck, b); p.Panel.Show(b); Tick(); return true;
            }
            return p.Panel.Open && p.Panel.Box == b && boxes.TryGetValue(b.Inventory, out var s) && !s.Board.AllDone;
        }
        /// <summary>互动停了。没搜完就停说明被打断，界面一起关上；搜完了界面留着慢慢拿。</summary>
        public static void End(Player p)
        { if (!hands.TryGetValue(p, out var h)) return; hands.Remove(p); if (h.Open && h.Box != null && p.Panel.Open && p.Panel.Box == h.Box && h.Box.Inventory != null && boxes.TryGetValue(h.Box.Inventory, out var s) && !s.Board.AllDone) p.Panel.Close(); }
        public static Progress Bar(Player p) { var h = hands[p]; bool on = !h.Open && h.Box != null && h.Box.InteractTime > 0; return new Progress { inProgress = on, total = on ? h.Box.InteractTime : 1, current = h.Time }; }

        private static bool Spend(Player p, InteractableLootbox b) => (bool)AccessTools.Method(typeof(InteractableBase), "UseRequiredItem").Invoke(b, new object[] { p.Duck });
        private static bool Unlock(InteractableLootbox b)
        { var used = AccessTools.Field(typeof(InteractableBase), "requireItemUsed"); if ((bool)used.GetValue(b)) return true; used.SetValue(b, true); b.OnRequiredItemUsedEvent?.Invoke(); if (MultiSceneCore.Instance != null) MultiSceneCore.Instance.inLevelData[(int)AccessTools.Field(typeof(InteractableBase), "requireItemDataKeyCached").GetValue(b)] = true; return true; }

        // ---- 每帧：谁开着哪个箱子以界面为准，关箱、走开、倒地都会关界面 ----
        public static void Tick()
        {
            foreach (var p in Coop.Players) if (p.PanelOpen && p.Panel.Box != null && p.Panel.Box.Inventory != null && !boxes.ContainsKey(p.Panel.Box.Inventory)) boxes[p.Panel.Box.Inventory] = new Shared { Box = p.Panel.Box, Inv = p.Panel.Box.Inventory };
            if (boxes.Count == 0) return; List<Inventory> gone = null;
            foreach (var kv in boxes)
            {
                var s = kv.Value; if (s.Box == null || s.Inv == null) { (gone = gone ?? new List<Inventory>()).Add(kv.Key); continue; } int here = 0;
                foreach (var p in Coop.Players) if (Looking(p, s.Inv)) { here++; s.Board.Open(p.Index); } else s.Board.Close(p.Index);
                Match(s); done.Clear(); if (here > 0) s.Board.Advance(Now, done); foreach (int id in done) if (s.Items.TryGetValue(id, out var i) && i != null) i.Inspected = true;
                if (s.Seen != s.Board.Version) { s.Seen = s.Board.Version; foreach (var e in s.Board.Snapshot()) if (s.Items.TryGetValue(e.Id, out var i) && i != null && i.Inspecting != (e.Who >= 0)) i.Inspecting = e.Who >= 0; foreach (var p in Coop.Players) if (Looking(p, s.Inv)) p.Panel.Refresh(); }
                if (s.Board.AllDone && !s.Inv.hasBeenInspectedInLootBox) { s.Inv.hasBeenInspectedInLootBox = true; s.Box.SetMarkerUsed(); }
                if (here == 0) { (gone = gone ?? new List<Inventory>()).Add(kv.Key); (AccessTools.Field(typeof(InteractableLootbox), "OnStopLoot").GetValue(null) as System.Action<InteractableLootbox>)?.Invoke(s.Box); s.Box.CheckHideIfEmpty(); }
            }
            if (gone != null) foreach (var g in gone) boxes.Remove(g);
        }
        private static bool Looking(Player p, Inventory v) => p.PanelOpen && p.Alive && p.Panel.Box != null && p.Panel.Box.Inventory == v;
        private static readonly List<(int, double, bool)> now = new List<(int, double, bool)>();
        private static void Match(Shared s) { now.Clear(); s.Items.Clear(); foreach (var i in s.Inv) { if (i == null) continue; int id = i.GetInstanceID(); if (s.Items.ContainsKey(id)) continue; s.Items[id] = i; now.Add((id, GameplayDataSettings.LootingData.GetInspectingTime(i), !i.NeedInspection)); } s.Board.Sync(now); }

        // ---- 给界面 ----
        /// <summary>谁在搜这件、搜到哪了。没人搜返回假。</summary>
        public static bool Look(Item i, out Player who, out float progress)
        { who = null; progress = 0; if (i == null || i.InInventory == null || !boxes.TryGetValue(i.InInventory, out var s) || !s.Board.TryGet(i.GetInstanceID(), out var e) || e.Who < 0 || e.Who >= Coop.Players.Count) return false; who = Coop.Players[e.Who]; progress = s.Board.Progress(e.Id, Now); return true; }
        /// <summary>改成先搜这一件。</summary>
        public static void Pick(Player p, Item i)
        {
            if (i == null || i.InInventory == null || !boxes.TryGetValue(i.InInventory, out var s)) return; Match(s); if (s.Board.Claim(p.Index, i.GetInstanceID(), Now)) { Hud.Snd(p, "UI/hover"); Tick(); return; }
            if (Look(i, out var who, out _) && who != p) Hud.Say(p, who.Name + Ui.L(" 正在搜这件", " is searching this one"));
        }
    }

    // ---- 箱子的互动改走这里 ----
    [HarmonyPatch(typeof(InteractableLootbox), "IsInteractable")] internal static class BoxForAll { private static void Postfix(InteractableLootbox __instance, ref bool __result) { if (!__result && Coop.Live && __instance.Inventory != null) __result = true; } }
    [HarmonyPatch(typeof(CA_Interact), "OnStart")] internal static class BoxBegin
    { private static bool Prefix(CA_Interact __instance, ref InteractableBase ___interactingTarget, ref bool __result) { var t = __instance.InteractTarget; if (!Search.Mine(__instance.characterController, t, out var p, out var b)) return true; __result = Search.Begin(p, b); if (__result) ___interactingTarget = b; return false; } }
    [HarmonyPatch(typeof(CA_Interact), "OnUpdateAction")] internal static class BoxStep
    { private static bool Prefix(CA_Interact __instance, float deltaTime) { if (!Search.Holding(__instance.characterController, out var p)) return true; if (!Search.Step(p, deltaTime)) __instance.StopAction(); return false; } }
    [HarmonyPatch(typeof(CA_Interact), "OnStop")] internal static class BoxEnd
    { private static bool Prefix(CA_Interact __instance) { if (!Search.Holding(__instance.characterController, out var p)) return true; Search.End(p); return false; } }
    [HarmonyPatch(typeof(CA_Interact), "GetProgress")] internal static class BoxBar
    { private static bool Prefix(CA_Interact __instance, ref Progress __result) { if (!Search.Holding(__instance.characterController, out var p)) return true; __result = Search.Bar(p); return false; } }
}
