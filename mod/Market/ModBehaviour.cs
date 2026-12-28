using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Duckov.UI.MainMenu;
using SodaCraft.Localizations;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Market
{
    /// <summary>离线交易行。入口有三个：仓库旁的自动售货机、仓库界面上的按钮、主菜单。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        private const string NameKey = "Market_Interact"; private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; private GameObject spot, tab, tab2, tab3, menu; private ContinueButton vanilla; private float next, menuNext, skinWait; private static bool onArrive; private float arriveAt = -1; private int seenSlot;
        private void OnEnable() { Bridge.Folder = Path.GetDirectoryName(typeof(ModBehaviour).Assembly.Location); if (string.IsNullOrEmpty(Bridge.Folder) || !File.Exists(Path.Combine(Bridge.Folder, "prices.json"))) try { Bridge.Folder = info.path; } catch { } Bridge.Hook(); Market.Menu.Hook(); Kits.Hook(); Sortie.Hook(); Worth.Hook(); LocalizationManager.OnSetLanguage += Words; Words(LocalizationManager.CurrentLanguage); }
        private void OnDisable() { LocalizationManager.OnSetLanguage -= Words; Bridge.Unhook(); Market.Menu.Unhook(); Kits.Unhook(); Sortie.Unhook(); Worth.Unhook(); SellView.Remove(); KitView.Remove(); foreach (var g in new[] { spot, tab, tab2, tab3, menu, MarketView.Instance != null ? MarketView.Instance.gameObject : null }) if (g != null) Destroy(g); }
        private void Words(SystemLanguage _) { LocalizationManager.SetOverrideText(NameKey, Label(Math.Max(0, shownCount))); if (tab != null) Destroy(tab); seenSlot = -1; }

        private void Update()
        {
            try { Bridge.Tick(); Sortie.Tick(); Advice.Tick(); if (LevelManager.LevelInited) { Market.Menu.Tick(); KitView.Tick(); Worth.Tick(); } } catch (Exception e) { Debug.LogError("[Market] " + e); } if (Time.unscaledTime > menuNext && AtMenu) try { Menu(); } catch (Exception e) { Debug.LogError("[Market] 主菜单 " + e); menuNext = Time.unscaledTime + 10; } if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.5f;
            try { if (Bridge.InBase) Base(); else arriveAt = -1; } catch (Exception e) { Debug.LogError("[Market] 入口 " + e); next = Time.unscaledTime + 10; }
        }
        /// <summary>正停在主菜单那个场景。不能用「没有关卡」来判断：读图途中也没有关卡，而且问 LevelManager.Instance 会翻整个场景。</summary>
        private static bool AtMenu => !LevelManager.LevelInited && UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex == Duckov.Utilities.GameplayDataSettings.SceneManagement.MainMenuScene.BuildIndex;
        /// <summary>有东西等着领时，入口上带个数字。</summary>
        private int shownCount = -1; private static string Label(int n) => Ui.L("交易行", "Market") + (n > 0 ? $"（{n}）" : "");
        private void Count(int n) { if (n == shownCount && tab != null) return; shownCount = n; LocalizationManager.SetOverrideText(NameKey, Label(n)); if (tab != null) tab.GetComponent<Btn>().label.text = Label(n); }
        private void Base()
        {
            if (MarketView.Instance == null) MarketView.Create(); SellView.Create(); KitView.Create(); Count(Bridge.Waiting); if (spot == null) Spot(); if (tab == null) Tab(); if (tab3 != null) { int n = Hauls.Count; bool full = n == 0 && Hauls.Tight; if (tab3.activeSelf != (n > 0 || full)) tab3.SetActive(n > 0 || full); if (n > 0 || full) tab3.GetComponent<Btn>().label.text = full ? Ui.L("腾地方", "Free space") : Ui.L($"清点 {n} 件", $"Sort {n}"); } if (!onArrive) return; if (arriveAt < 0) { arriveAt = Time.unscaledTime + 1; return; } if (Time.unscaledTime > arriveAt && Duckov.UI.View.ActiveView == null) { onArrive = false; MarketView.Show(); }
        }
        /// <summary>给仓库旁的自动售货机加一个选项。</summary>
        private void Spot()
        {
            var host = FindObjectsOfType<InteractableBase>().FirstOrDefault(i => i.name == "PerkWeaponShop" && i.transform.parent != null && i.transform.parent.name == "SaleMachine"); if (host == null) return; var go = new GameObject("Market_Interact"); go.SetActive(false); go.transform.SetParent(host.transform, false); var it = go.AddComponent<InteractableBase>(); var others = typeof(InteractableBase).GetField("otherInterablesInGroup", Any); if (others.GetValue(it) == null) others.SetValue(it, new List<InteractableBase>()); it.InteractName = NameKey; it.OnInteractStartEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); it.OnInteractTimeoutEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); it.OnInteractFinishedEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); it.OnInteractFinishedEvent.AddListener((c, i) => MarketView.Show()); it.MarkerActive = false; typeof(InteractableBase).GetField("interactMarkerVisible", Any).SetValue(it, false); go.SetActive(true);
            var list = others.GetValue(host) as List<InteractableBase> ?? new List<InteractableBase>(); list.RemoveAll(x => x == null); list.Add(it); others.SetValue(host, list); host.interactableGroup = true; if (!host.overrideInteractName) host.InteractName = "UI_Trade"; spot = go;
        }
        /// <summary>仓库界面上的按钮。</summary>
        private void Tab()
        {
            var loot = Duckov.UI.LootView.Instance; if (loot == null || MarketView.Instance == null) return; var b = Ui.Button("open", loot.transform, Label(Math.Max(0, shownCount)), 25, () => MarketView.Show()); var bg = b.face; bg.color = new Color(0.05f, 0.1f, 0.12f, 0.85f); var r = b.Rect; r.anchorMin = r.anchorMax = r.pivot = Vector2.one; r.anchoredPosition = new Vector2(-88, -44); r.sizeDelta = new Vector2(200, 58); tab = b.gameObject; tab.AddComponent<OnlyAtStash>(); if (tab2 != null) Destroy(tab2); var c = Ui.Button("kits", loot.transform, Ui.L("配装", "Loadouts"), 25, () => MarketView.ShowKit()); c.face.color = bg.color; var q = c.Rect; q.anchorMin = q.anchorMax = q.pivot = Vector2.one; q.anchoredPosition = new Vector2(-88 - 212, -44); q.sizeDelta = new Vector2(140, 58); tab2 = c.gameObject; tab2.AddComponent<OnlyAtStash>(); if (tab3 != null) Destroy(tab3); var e = Ui.Button("haul", loot.transform, "", 25, () => MarketView.ShowHaul()); e.face.color = bg.color; var u = e.Rect; u.anchorMin = u.anchorMax = u.pivot = Vector2.one; u.anchoredPosition = new Vector2(-88 - 212 - 152, -44); u.sizeDelta = new Vector2(170, 58); tab3 = e.gameObject; tab3.AddComponent<OnlyAtStash>(); tab3.SetActive(false);
        }
        /// <summary>主菜单：读当前存档，到基地后直接打开。菜单还没露面时就加好，第一帧就占着位置，「战术界面」换皮时连它一起换；菜单已经在屏幕上时，等换完再复制。排在「本地多人」后面。换存档位、换语言只改字，不删了重建。</summary>
        private void Menu()
        {
            if (menu != null) { menuNext = Time.unscaledTime + 0.25f; if (seenSlot != Saves.SavesSystem.CurrentSlot) MenuWords(); return; } if (vanilla == null) { menuNext = Time.unscaledTime + 0.25f; vanilla = FindObjectOfType<ContinueButton>(true); skinWait = Time.unscaledTime + 3; if (vanilla != null) { onArrive = false; menuNext = 0; } return; }
            bool shown = vanilla.gameObject.activeInHierarchy, skin = vanilla.GetComponentsInParent<MonoBehaviour>(true).Any(m => m != null && m.GetType().Name == "MenuSkin"); if (shown && !skin && Time.unscaledTime < skinWait) return;
            var list = vanilla.transform.parent; var src = list.Find("Mods") ?? list.Find("Settings"); if (src == null) { menuNext = Time.unscaledTime + 0.25f; return; } menu = Instantiate(src.gameObject, list); menu.name = "Market"; menu.transform.SetSiblingIndex((list.Find("LocalCoop") ?? vanilla.transform).GetSiblingIndex() + 1);
            foreach (var m in menu.GetComponentsInChildren<MonoBehaviour>(true)) { if (m == null || m is Graphic || m is Button || m is LayoutElement || m is LayoutGroup) continue; var n = m.GetType().FullName; if (n.StartsWith("Unity") || new[] { "Shadow", "Modifier", "Hover", "Punch", "Anim", "Fade" }.Any(n.Contains)) continue; Destroy(m); }
            MenuWords(); var main = vanilla.GetComponentInChildren<Button>(true); var b = menu.GetComponentInChildren<Button>(true); b.onClick = new Button.ButtonClickedEvent(); b.onClick.AddListener(() => { if (!Duckov.Scenes.MultiSceneCore.GetVisited("Base")) return; main.onClick.Invoke(); onArrive = true; });
        }
        private void MenuWords() { seenSlot = Saves.SavesSystem.CurrentSlot; foreach (var t in menu.GetComponentsInChildren<TextMeshProUGUI>(true)) t.text = Label(Bridge.Peek()); }
    }
    /// <summary>只在打开仓库时出现，搜别的箱子时不显示。原版布局里英文标题长，会伸到按钮底下，那时整排往上让一行；装了「战术界面」的由它排版，不用让。</summary>
    internal sealed class OnlyAtStash : MonoBehaviour
    {
        private CanvasGroup g; private float home; private static float lift, next; private static readonly bool skinned = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "TacticalLootUI"); private void Awake() { g = gameObject.AddComponent<CanvasGroup>(); home = ((RectTransform)transform).anchoredPosition.y; }
        private void Update() { var v = Duckov.UI.LootView.Instance; bool on = v != null && v.open && v.TargetInventory == PlayerStorage.Inventory && Bridge.InBase; g.alpha = on ? 1 : 0; g.blocksRaycasts = on; if (!on || skinned) return; if (Time.unscaledTime > next) { next = Time.unscaledTime + 0.2f; lift = Crowded(v) ? 66 : 0; } var r = (RectTransform)transform; if (r.anchoredPosition.y != home + lift) r.anchoredPosition = new Vector2(r.anchoredPosition.x, home + lift); }
        /// <summary>标题的右边有没有碰到最左边那个按钮。</summary>
        private static bool Crowded(Duckov.UI.LootView v)
        {
            float left = float.MaxValue, right = float.MinValue; var c = new Vector3[4]; foreach (var b in v.GetComponentsInChildren<OnlyAtStash>()) { ((RectTransform)b.transform).GetWorldCorners(c); left = Mathf.Min(left, v.transform.InverseTransformPoint(c[0]).x); }
            foreach (var n in new[] { "lootTargetDisplayName", "lootTargetCapacityText" }) if (typeof(Duckov.UI.LootView).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(v) is TextMeshProUGUI t && t.isActiveAndEnabled && t.textInfo.characterCount > 0) right = Mathf.Max(right, v.transform.InverseTransformPoint(t.transform.TransformPoint(t.textBounds.max)).x); return right > left - 10;
        }
    }
}
