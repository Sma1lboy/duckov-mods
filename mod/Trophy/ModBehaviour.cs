using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SodaCraft.Localizations;
using TacticalLootUI;
using UnityEngine;
using UnityEngine.Events;

namespace Trophy
{
    /// <summary>收藏室。入口在基地仓库旁的自动售货机，和商店、皮肤商城并排。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        private const string Key = "Trophy_Interact"; private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; private static readonly FieldInfo others = typeof(InteractableBase).GetField("otherInterablesInGroup", Any); private GameObject spot; private InteractableBase machine, mine; private float next;
        private void OnEnable() { Log.Hook(); Air.Watch(); LocalizationManager.OnSetLanguage += Words; Words(LocalizationManager.CurrentLanguage); }
        private void OnDisable() { LocalizationManager.OnSetLanguage -= Words; Log.Unhook(); Air.Clear(); Air.DropRow(); if (Room.Now != null) Room.Now.Shut(); if (machine != null && others.GetValue(machine) is List<InteractableBase> all) all.Remove(mine); if (spot != null) Destroy(spot); }
        private void Words(SystemLanguage _) { LocalizationManager.SetOverrideText(Key, Ui.L("收藏室", "Trophy Room")); LocalizationManager.SetOverrideText("Options_" + Air.Key, Ui.L("收藏室的环境声和脚步", "Trophy room ambience")); }
        private void Update()
        {
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + 0.5f; try { Air.Row(); } catch (Exception e) { Debug.LogError("[Trophy] 设置 " + e); next = Time.unscaledTime + 30; } if (spot != null || !LevelManager.LevelInited /* 不问 Instance：没有关卡时它每次都翻遍场景，约 4 毫秒 */ || !LevelManager.Instance.IsBaseLevel || !LevelManager.AfterInit) return; try { Door(); } catch (Exception e) { Debug.LogError("[Trophy] 入口 " + e); next = Time.unscaledTime + 10; }
        }
        /// <summary>挂进售货机的选项里。原版的商店、皮肤商城都留着，谁先挂都一样。</summary>
        private void Door()
        {
            machine = FindObjectsOfType<InteractableBase>().FirstOrDefault(i => i.name == "PerkWeaponShop" && i.transform.parent != null && i.transform.parent.name == "SaleMachine"); if (machine == null) return;
            var go = new GameObject(Key); go.SetActive(false); go.transform.SetParent(machine.transform, false); mine = go.AddComponent<InteractableBase>(); if (others.GetValue(mine) == null) others.SetValue(mine, new List<InteractableBase>()); mine.InteractName = Key;
            mine.OnInteractStartEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); mine.OnInteractTimeoutEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); mine.OnInteractFinishedEvent ??= new UnityEvent<CharacterMainControl, InteractableBase>(); mine.OnInteractFinishedEvent.AddListener((c, i) => Room.Go().Forget()); mine.MarkerActive = false; typeof(InteractableBase).GetField("interactMarkerVisible", Any).SetValue(mine, false); go.SetActive(true);
            var list = others.GetValue(machine) as List<InteractableBase> ?? new List<InteractableBase>(); list.RemoveAll(x => x == null); list.Add(mine); others.SetValue(machine, list); machine.interactableGroup = true; if (!machine.overrideInteractName) machine.InteractName = "UI_Trade"; spot = go;
        }
    }
    internal static class Fire { public static async void Forget(this Cysharp.Threading.Tasks.UniTask t) { try { await t; } catch (Exception e) { Debug.LogError("[Trophy] " + e); } } }
}
