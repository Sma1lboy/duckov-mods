using System;
using System.Linq;
using Duckov.UI;
using SodaCraft.Localizations;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Contracts
{
    /// <summary>局内悬赏与事件。只在认识的图里、只在出击时工作；停用时立刻收干净。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        private Raid raid; private LevelManager level; private Ahead ahead; private float sweep;
        private void OnEnable() { Settings.Read(); People.Reset(); Trip.Zero = float.NaN; Trip.Wave = float.NegativeInfinity; /* 停用期间开的新局没清过 */ ahead = gameObject.AddComponent<Ahead>(); LocalizationManager.OnSetLanguage += Text.Refresh; RaidUtilities.OnNewRaid += Trip.Clear; }
        private void OnDisable() { LocalizationManager.OnSetLanguage -= Text.Refresh; RaidUtilities.OnNewRaid -= Trip.Clear; if (raid != null) { Trip.Scrap(raid.Thing); Destroy(raid.gameObject); } Trip.Run.Dead(); if (LevelManager.Instance != null) Trip.Sweep(false); if (ahead != null) Destroy(ahead); Text.Clear(); Drop.Forget(); }
        /// <summary>手柄的入口：按住十字键下半秒。分屏里别的键都有用了，视图键是地图；十字键下短按只是叫一声，不冲突。</summary>
        private readonly System.Collections.Generic.Dictionary<Gamepad, float> down = new System.Collections.Generic.Dictionary<Gamepad, float>();
        private bool Held(Seat s, Gamepad g) { if (g == null) return false; if (!g.dpad.down.isPressed || s.Busy && !Board3.Mine(s)) { down[g] = -1; return false; } if (g.dpad.down.wasPressedThisFrame) { down[g] = Time.unscaledTime; return false; } if (!down.TryGetValue(g, out var at) || at < 0 || Time.unscaledTime - at < 0.5f) return false; down[g] = -1; return true; }
        protected override void OnAfterSetup() => Settings.Panel(info);
        /// <summary>每张图收两次没用的目标物：刚到时一次，再等分屏的人和仓库都读完一次。</summary>
        private void Tidy(LevelManager now)
        {
            if (now == null || !LevelManager.AfterInit || SceneLoader.IsSceneLoading || sweep == float.MaxValue) return; if (sweep < 0) sweep = Time.unscaledTime + 1; if (Time.unscaledTime < sweep) return; bool home = LevelManager.LevelInited && now.IsBaseLevel; if (home && (PlayerStorage.Inventory == null || PlayerStorage.Loading)) return;
            if (home && Trip.Open) Trip.Run.Dead(); /* 局内退回主菜单再继续：那一局没撤出来，单子作废，不然下面不收目标物 */
            Trip.Sweep(home); sweep = again ? float.MaxValue : Time.unscaledTime + 5; again = !again;
        }
        private bool again;
        private void Update()
        {
            try
            {
                var now = LevelManager.LevelInited ? LevelManager.Instance : null; /* 没有关卡时别碰 Instance：主菜单里它每次都翻一遍整个场景 */ if (now != level) { level = now; if (raid != null) Destroy(raid.gameObject); raid = null; People.Reset(); sweep = -1; again = false; if (now != null && now.IsRaidMap && float.IsNaN(Trip.Zero)) Trip.Zero = Time.time - now.LevelTime; /* 这一局的第一张图，不管这张图放不放事件 */ }
                if (raid == null && Settings.Now.on && now != null && LevelManager.LevelInited && LevelManager.AfterInit && now.IsRaidMap && !SceneLoader.IsSceneLoading && (Land.Here != null || Trip.Open)) { raid = new GameObject("Contracts_Raid").AddComponent<Raid>(); Trip.Keep(raid.gameObject); }
                Tidy(now);
                if (raid == null || raid.Hud == null) return; var seats = People.Seats; if (Keyboard.current != null && Keyboard.current[Settings.Board].wasPressedThisFrame) Board3.Toggle(seats.FirstOrDefault(s => !s.Pads)); foreach (var s in seats) if (Held(s, s.Pad ?? (seats.Count == 1 ? Gamepad.current : null))) { Board3.Toggle(s); break; }
            }
            catch (Exception e) { Debug.LogException(e); enabled = false; }
        }
    }
}
