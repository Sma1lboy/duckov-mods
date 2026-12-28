using System;
using Duckov.UI;
using UnityEngine;

namespace TacticalLootUI
{
    /// <summary>给原版搜索界面和局内 HUD 换肤。只改显示：拖拽、快捷键、存档都走游戏原来的逻辑。</summary>
    public class ModBehaviour : Duckov.Modding.ModBehaviour
    {
        private LootView done;

        private HUDManager hud; private float nextHud;

        private void Update()
        {
            if (hud == null && menu == null && Time.unscaledTime > nextHud) // 主菜单里没有 HUD，满场找一遍要几十毫秒，动画会卡
            {
                nextHud = Time.unscaledTime + 0.5f; hud = FindObjectOfType<HUDManager>();
                if (hud != null && !Pages.On(Pages.Hud)) Pages.Borrow(hud.transform); else if (hud != null && hud.GetComponent<HudSkin>() == null) { hud.gameObject.AddComponent<HudSkin>(); Attach<KillFeed>(hud.gameObject); Attach<RaidFx>(hud.gameObject); }
            }
            if (sand) SandArt.Warm(); // 进了基地就在后台备底图，等打开那页时已经好了
            if (Time.unscaledTime > nextRaid) { nextRaid = Time.unscaledTime + 0.5f; Slow(); }
            var view = LootView.Instance;
            if (view == null || view == done) return;
            done = view; if (!Pages.On(Pages.Loot)) return;
            try { if (view.GetComponent<LootSkin>() == null) view.gameObject.AddComponent<LootSkin>(); }
            catch (Exception e) { Debug.LogError("[TacticalLootUI] 换肤失败，保留原版界面: " + e); }
        }

        private bool sand; private float nextRaid; private LevelManager level, tried; private ClosureView closure; private MapSelectionView maps; private LevelManager based; private MainMenu menu; private PauseMenu pause; private float readyAt;
        private void OnEnable() { Pages.Refresh(); RaidLog.Hook(); UiSound.Ensure(); SceneLoader.onAfterSceneInitialize += Black; SceneLoader.onStartedLoadingScene += Loading; }
        private bool dark; /// <summary>关卡备好了、画面还全黑的那一刻。</summary>
        private void Black(SceneLoadingContext _) { try { dark = true; Slow(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 读条里预备: " + e); } finally { dark = false; } }
        private void Loading(SceneLoadingContext _) { Pages.Refresh(); pause = null; /* 暂停菜单整局游戏只有一个，换图时再看一次要不要换 */ if (SandMap.Wanted) sand = true; } // 读条时就开始在后台解压底图

        private void Slow()
        {
            if (menu == null && LevelManager.Instance == null)
            { menu = FindObjectOfType<MainMenu>(); var box = Container(); // 趁它还没露面就挂上，第一帧就是换好的样子
              if (menu != null && box != null && !Pages.On(Pages.Menu)) Plain(box.transform.Find("Menu/OptionsPanel")); else if (menu != null && box != null && box.GetComponent<MenuSkin>() == null) { OptionsSkin.Apply(box.transform.Find("Menu/OptionsPanel")); Attach<MenuSkin>(box); } else if (box == null) menu = null; }
            var pm = PauseMenu.Instance; if (pm != null && pm != pause) { pause = pm; if (pm.GetComponent<PauseSkin>() != null) { } else if (!Pages.On(Pages.Menu)) Plain(pm.transform.Find("OptionsPanel")); else Attach<PauseSkin>(pm.gameObject); }
            var c = ClosureView.Instance; if (c != null && c != closure) { closure = c; if (Pages.On(Pages.Closure) && c.GetComponent<ClosureSkin>() == null) Attach<ClosureSkin>(c.gameObject); }
            if (c != null && c.open && !Pages.On(Pages.Closure)) RaidLog.Finish(false); // 用原版结算页时，战绩照样记
            Deploy.Ensure(); if (menu != null) return; if (based != LevelManager.Instance && LevelManager.LevelInited) { based = LevelManager.Instance; if (Pages.On(Pages.Base)) foreach (var v in FindObjectsOfType<View>(true)) if (BaseSkin.Wants(v) && v.GetComponent<BaseSkin>() == null) Attach<BaseSkin>(v.gameObject); } var mv = MapSelectionView.Instance; if (mv != null && mv != maps && LevelManager.LevelInited) { maps = mv; if (Pages.On(Pages.Map) && mv.GetComponent<MapSkin>() == null && mv.GetComponent<SandMap>() == null) { if (SandMap.Wanted) { Attach<SandMap>(mv.gameObject); sand = true; StartCoroutine(SandMap.Preload(mv, dark)); } else Attach<MapSkin>(mv.gameObject); } } var lm = LevelManager.Instance; if (lm == null || !LevelManager.LevelInited || CharacterMainControl.Main == null) { tried = null; return; }
            if (tried != lm) { tried = lm; readyAt = Time.unscaledTime + 1.5f; }
            if (level == lm && Time.unscaledTime < readyAt + 15) RaidLog.Settle(); if (level == lm || Time.unscaledTime < readyAt) return; level = lm;
            try { if (lm.IsRaidMap) RaidLog.Begin(); StartCoroutine(RaidLog.Shoot()); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 战绩 " + e); }
        }
        /// <summary>主菜单、暂停菜单用原版时，设置里我们那几行还是要在，不然关了就开不回来。</summary>
        private static void Plain(Transform panel) { try { if (panel == null) return; Pages.Borrow(panel); OurOptions.Ensure(panel); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 设置里的开关没加上: " + e); } }
        private static GameObject Container() { var canvas = GameObject.Find("Canvas"); var t = canvas != null ? canvas.transform.Find("MainMenuContainer") : null; return t != null ? t.gameObject : null; }
        private static void Attach<T>(GameObject to) where T : Component { try { to.AddComponent<T>(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] " + typeof(T).Name + " 没装上，保留原版: " + e); } }

        private void OnDisable()
        {
            RaidLog.Unhook(); SceneLoader.onAfterSceneInitialize -= Black; SceneLoader.onStartedLoadingScene -= Loading;
            // 已经换过的界面随关卡一起销毁；下次进图就是原版。
            if (done != null) { var s = done.GetComponent<LootSkin>(); if (s != null) s.enabled = false; }
            done = null;
        }
    }
}
