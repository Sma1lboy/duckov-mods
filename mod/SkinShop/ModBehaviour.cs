using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI.MainMenu;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SkinShop
{
    /// <summary>皮肤商城。看玩家手里拿的是什么枪，装了皮肤就换上；敌人手里的同款枪不变。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        /// <summary>枪的型号 → 装备的皮肤。</summary>
        internal static readonly Dictionary<int, Look> Worn = new Dictionary<int, Look>();
        /// <summary>成套头盔背包的样子，空就是不穿。</summary>
        internal static Look Suit; private float gearAt; /// <summary>分屏额外玩家的：第几位 → 枪 → 皮肤。</summary>
        internal static readonly Dictionary<int, Dictionary<int, Look>> Mates = new Dictionary<int, Dictionary<int, Look>>(); internal static readonly Dictionary<int, Look> MateSuit = new Dictionary<int, Look>();
        internal static Look Of(int who, int gun) => (who == 0 ? Worn : Mates.TryGetValue(who, out var d) ? d : null) is Dictionary<int, Look> on && on.TryGetValue(GunModel.Main(gun), out var l) ? l : null;
        private float next;
        /// <summary>测试直接指定皮肤时，存档里的装备不再盖过来。</summary>
        internal static bool Manual; public static void Wear(int gun, int template, bool fine, float wear, int seed) { Manual = true; Put(gun, template, fine, wear, seed); }
        private static void Put(int gun, int template, bool fine, float wear, int seed) => Worn[gun] = new Look { Template = template, Fine = fine, Wear = wear, Seed = seed };
        public static void Strip(int gun) => Worn.Remove(gun);

        private void OnEnable() { Config.Reload(); if (Config.Now.GunSounds) Snd.Warm(); PlainGun.On.Clear(); if (Config.Now.PlainGuns) foreach (var id in Config.Now.NewGuns ?? new int[0]) PlainGun.On.Add(id); Health.OnDead += Killed; Vault.Hook(); Showcase.Warm(); LocalizationManager.OnSetLanguage += Words; Words(LocalizationManager.CurrentLanguage); }
        private void OnDisable()
        {
            LocalizationManager.OnSetLanguage -= Words; Vault.Unhook(); foreach (var g in new[] { spot, tab, menu, ShopView.Instance != null ? ShopView.Instance.gameObject : null }) if (g != null) Destroy(g); Thumbs.Clear(); Showcase.Forget(); Health.OnDead -= Killed; foreach (var s in FindObjectsOfType<Skinned>(true)) DestroyImmediate(s); foreach (var s in FindObjectsOfType<PlainGun>(true)) DestroyImmediate(s); foreach (var s in FindObjectsOfType<Gear>(true)) DestroyImmediate(s); if (Fx.Any) Destroy(Fx.I.gameObject); Cache.Clear(); Crystal.Clear(); Sound.Clear(); Shine.Clear(); Rake.Clear(); GunAct.Stop(); Flash.Clear();
        }
        // ---------- 入口：仓库旁的售货机、仓库界面的按钮、主菜单 ----------
        private const string NameKey = "SkinShop_Interact"; private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; private GameObject spot, tab, menu; private ContinueButton vanilla; private float doorAt, menuAt, skinWait, arriveAt = -1; private static bool onArrive; private static string Label => Ui.L("皮肤商城", "Skin Shop");
        private void Words(SystemLanguage _) { LocalizationManager.SetOverrideText(NameKey, Label); if (tab != null) Destroy(tab); if (menu != null) MenuWords(); }
        private void Doors()
        {
            if (Vault.InBase)
            {
                if (ShopView.Instance == null) ShopView.Create(); if (spot == null) Spot(); if (tab == null) Tab(); if (!onArrive) return; if (arriveAt < 0) { arriveAt = Time.unscaledTime + 1; return; } if (Time.unscaledTime > arriveAt && Duckov.UI.View.ActiveView == null) { onArrive = false; arriveAt = -1; ShopView.Show(); }
            }
            else arriveAt = -1;
        }
        private void Spot()
        {
            var host = FindObjectsOfType<InteractableBase>().FirstOrDefault(i => i.name == "PerkWeaponShop" && i.transform.parent != null && i.transform.parent.name == "SaleMachine"); if (host == null) return; var go = new GameObject("SkinShop_Interact"); go.SetActive(false); go.transform.SetParent(host.transform, false); var it = go.AddComponent<InteractableBase>(); var others = typeof(InteractableBase).GetField("otherInterablesInGroup", Any); if (others.GetValue(it) == null) others.SetValue(it, new List<InteractableBase>()); it.InteractName = NameKey; it.OnInteractStartEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); it.OnInteractTimeoutEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); it.OnInteractFinishedEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); it.OnInteractFinishedEvent.AddListener((c, i) => ShopView.Show()); it.MarkerActive = false; typeof(InteractableBase).GetField("interactMarkerVisible", Any).SetValue(it, false); go.SetActive(true);
            var list = others.GetValue(host) as List<InteractableBase> ?? new List<InteractableBase>(); list.RemoveAll(x => x == null); list.Add(it); others.SetValue(host, list); host.interactableGroup = true; if (!host.overrideInteractName) host.InteractName = "UI_Trade"; spot = go;
        }
        private void Tab()
        {
            var loot = Duckov.UI.LootView.Instance; if (loot == null || ShopView.Instance == null) return; var b = Ui.Button("open", loot.transform, Label, 25, () => ShopView.Show()); b.face.color = new Color(0.05f, 0.1f, 0.12f, 0.85f); var r = b.Rect; r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0); r.anchoredPosition = new Vector2(-66, 58); /* 右上角那一排已经被交易行、配装、清点占满，放到仓库面板下面的空处 */ r.sizeDelta = new Vector2(180, 58); b.gameObject.AddComponent<OnlyAtStash>(); tab = b.gameObject;
        }
        /// <summary>主菜单里的一行：继续游戏，到基地后直接打开。菜单还没露面时就加好，第一帧就占着位置，「战术界面」换皮时连它一起换；菜单已经在屏幕上时，等换完再复制。排在「本地多人」「交易行」后面。换语言只改字，不删了重建。</summary>
        private void Menu()
        {
            if (menu != null) { menuAt = Time.unscaledTime + 0.25f; return; } if (vanilla == null) { menuAt = Time.unscaledTime + 0.25f; vanilla = FindObjectOfType<ContinueButton>(true); skinWait = Time.unscaledTime + 3; if (vanilla != null) { onArrive = false; menuAt = 0; } return; }
            bool shown = vanilla.gameObject.activeInHierarchy, skin = vanilla.GetComponentsInParent<MonoBehaviour>(true).Any(m => m != null && m.GetType().Name == "MenuSkin"); if (shown && !skin && Time.unscaledTime < skinWait) return;
            var list = vanilla.transform.parent; var src = list.Find("Mods") ?? list.Find("Settings"); if (src == null) { menuAt = Time.unscaledTime + 0.25f; return; } menu = Instantiate(src.gameObject, list); menu.name = "SkinShop"; menu.transform.SetSiblingIndex((list.Find("Market") ?? list.Find("LocalCoop") ?? vanilla.transform).GetSiblingIndex() + 1);
            foreach (var m in menu.GetComponentsInChildren<MonoBehaviour>(true)) { if (m == null || m is Graphic || m is Button || m is LayoutElement || m is LayoutGroup) continue; var n = m.GetType().FullName; if (n.StartsWith("Unity") || new[] { "Shadow", "Modifier", "Hover", "Punch", "Anim", "Fade" }.Any(n.Contains)) continue; Destroy(m); }
            MenuWords(); var main = vanilla.GetComponentInChildren<Button>(true); var b = menu.GetComponentInChildren<Button>(true); b.onClick = new Button.ButtonClickedEvent(); b.onClick.AddListener(() => { if (!Duckov.Scenes.MultiSceneCore.GetVisited("Base")) return; onArrive = true; main.onClick.Invoke(); });
        }
        private void MenuWords() { foreach (var t in menu.GetComponentsInChildren<TextMeshProUGUI>(true)) t.text = Label; }

        private void Update()
        {
            try { Vault.Tick(); if (Time.unscaledTime > doorAt) { doorAt = Time.unscaledTime + 0.5f; Doors(); } } catch (Exception e) { Debug.LogError("[SkinShop] 入口 " + e); doorAt = Time.unscaledTime + 10; }
            if (Time.unscaledTime > menuAt && Here.Level == null) try { Menu(); } catch (Exception e) { Debug.LogError("[SkinShop] 主菜单 " + e); menuAt = Time.unscaledTime + 10; }
            if (Time.unscaledTime > gearAt) { gearAt = Time.unscaledTime + 0.4f; try { foreach (var (who, duck) in SkinShop.Mates.All()) Gear.Tick(duck, who == 0 ? Suit : MateSuit.TryGetValue(who, out var set) ? set : null); } catch (Exception e) { Debug.LogError("[SkinShop] 头盔背包 " + e); gearAt = Time.unscaledTime + 10; } }
            Lag.Frame(Show.Now != null || ShopView.Instance != null && ShopView.Instance.open); if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.1f; ItemAgent_Gun mine = null;
            foreach (var (who, duck) in SkinShop.Mates.All())
            {
                if (!(duck.CurrentHoldItemAgent is ItemAgent_Gun a) || a.Item == null) continue; if (who == 0) mine = a;
                try { var look = Of(who, a.Item.TypeID); if (look != null) Skinned.Put(a.gameObject, a.Item.TypeID, look); else { var s = a.GetComponent<Skinned>(); if (s != null) Destroy(s); } PlainGun.Tick(a, look != null); } catch (Exception e) { Debug.LogError("[SkinShop] " + e); }
            }
            try { GunAct.Tick(mine); var m0 = Here.Me; Hands.Tick(m0, m0 != null ? m0.CurrentHoldItemAgent : null); } catch (Exception e) { Debug.LogError("[SkinShop] " + e); }
        }
        private void Killed(Health h, DamageInfo d)
        {
            if (h == null || d.fromCharacter == null) return; Look look = null; foreach (var (who, duck) in SkinShop.Mates.All()) if (duck == d.fromCharacter) look = Of(who, d.fromWeaponItemID); if (look == null) return; var c = h.TryGetCharacter(); if (c == d.fromCharacter) return;
            try { if (Config.Now.KillLightning) Fx.I.Strike(c != null ? c.transform.position : d.damagePoint, look); var g = d.fromCharacter.GetGun(); var s = g != null ? g.GetComponent<Skinned>() : null; if (s != null) { s.Kills++; s.Heat = 1; } } catch (Exception e) { Debug.LogError("[SkinShop] 击杀特效 " + e.Message); }
        }
    }
    /// <summary>只在打开仓库时出现，搜别的箱子时不显示。</summary>
    internal sealed class OnlyAtStash : MonoBehaviour { private CanvasGroup g; private void Awake() => g = gameObject.AddComponent<CanvasGroup>(); private void Update() { var v = Duckov.UI.LootView.Instance; bool on = v != null && v.open && v.TargetInventory == PlayerStorage.Inventory && Vault.InBase; g.alpha = on ? 1 : 0; g.blocksRaycasts = on; } }
}
