using System;
using Duckov.Scenes;
using TMPro;
using UnityEngine;

namespace LocalCoop
{
    /// <summary>本地多人。只有从「本地多人」进入时才生效，「继续」仍是原来的单人。</summary>
    [DefaultExecutionOrder(-50)]
    internal class LocalRunner : MonoBehaviour
    {
        private GameObject host, notice; private TextMeshProUGUI noticeText; private UnityEngine.UI.Image noticeBack; private bool pausedByUs;

        private void OnEnable()
        {
            LevelManager.OnAfterLevelInitialized += Ready; SceneLoader.onStartedLoadingScene += Loading; MainMenu.OnMainMenuAwake += Menu; MultiSceneCore.OnSubSceneLoaded += SubScene; Duckov.UI.View.OnActiveViewChanged += Screens.Changed; Health.OnDead += KillExp.Give;
            host = new GameObject("LocalCoop"); DontDestroyOnLoad(host); host.AddComponent<Lobby>(); host.AddComponent<Late>(); Debug.Log("[LocalCoop] 已加载");
        }
        private void OnDisable()
        {
            LevelManager.OnAfterLevelInitialized -= Ready; SceneLoader.onStartedLoadingScene -= Loading; MainMenu.OnMainMenuAwake -= Menu; MultiSceneCore.OnSubSceneLoaded -= SubScene; Duckov.UI.View.OnActiveViewChanged -= Screens.Changed; Health.OnDead -= KillExp.Give;
            foreach (var p in Coop.Players) if (p.Index > 0 && p.Duck != null) p.Duck.DestroyCharacter(); Coop.End(); Lobby.HardStop(); if (host != null) Destroy(host); if (notice != null) Destroy(notice);
        }

        private static void Ready() { Down.Reset(); Zone.Clear(); Gear.NewLevel(); Coop.OnLevelReady(); }
        private static void Loading(SceneLoadingContext c) { Lobby.OnLoadStarted(); if (Coop.Active) { foreach (var p in Coop.Players) p.Driver?.Rest(); Coop.Leave(); } }
        private static void Menu() { if (Coop.Active) { Debug.Log("[LocalCoop] 回到主菜单，结束合作"); Coop.End(); } }
        private static void SubScene(MultiSceneCore a, UnityEngine.SceneManagement.Scene b) => global::Coop.Teleported.Until = Time.unscaledTime + 3f;

        private void Update()
        {
            if (!Coop.Active) return; Notice(); if (!Coop.Live) { PadPointer.Tick(); return; } Devices.MuteVanilla(); bool play = !GameManager.Paused && !SceneLoader.IsSceneLoading && !Halt && !Coop.SharedUi;
            foreach (var p in Coop.Players)
            {
                if (p.Pad != null) { bool own = play && !Coop.FullScreenUi && !p.InScreen; p.Driver.Tick(own); if (!Halt && !p.Lost && p.Pad.startButton.wasPressedThisFrame && !SceneLoader.IsSceneLoading && (Duckov.UI.View.ActiveView == null || Screens.Confined)) { PauseMenu.Toggle(); break; } if (own && !p.PanelOpen && p.Pad.selectButton.wasPressedThisFrame && p.Alive && !Screens.Busy(p)) using (Scope.As(p)) Duckov.MiniMaps.UI.MiniMapView.Show(); }
                else if (play && p.PanelOpen) p.Panel.TickKeyboard();
            }
            Down.Tick(play); Search.Tick(); Screens.Tick(); PadPointer.Tick(); Hud.Tick();
        }

        /// <summary>有手柄断开就全停下来等。联机时世界停不下来，只停断开的那个人，其他人照常玩。</summary>
        private static bool Halt => Devices.AnyLost && !NetCoop.Net.Active;
        /// <summary>有手柄断开就暂停，直到重新连上或换一把。联机时只在屏幕上方提示。</summary>
        private void Notice()
        {
            bool lost = Devices.AnyLost; if (lost) { Devices.Reclaim(); lost = Devices.AnyLost; } if (Halt && Coop.Live && !GameManager.Paused && !SceneLoader.IsSceneLoading) { PauseMenu.Show(); pausedByUs = true; }
            if (!lost) { if (notice != null && notice.activeSelf) notice.SetActive(false); if (pausedByUs) { pausedByUs = false; if (GameManager.Paused) PauseMenu.Hide(); } return; }
            if (notice == null) { var c = Ui.Canvas("Notice", 31000); notice = c.gameObject; DontDestroyOnLoad(notice); noticeBack = Ui.Img("bg", c.transform, new Color(0, 0, 0, 0.82f)); noticeBack.rectTransform.Fill(); noticeText = Ui.Label("t", c.transform, "", 54, Color.white, TextAlignmentOptions.Center, true); noticeText.rectTransform.Fill(); }
            notice.SetActive(true); noticeBack.enabled = Halt; noticeText.alignment = Halt ? TextAlignmentOptions.Center : TextAlignmentOptions.Top; noticeText.margin = new Vector4(0, Halt ? 0 : 110, 0, 0); string who = ""; foreach (var p in Coop.Players) if (p.Lost) who += (who == "" ? "" : Ui.L("、", ", ")) + p.Name; noticeText.Set(who + Ui.L(" 的手柄断开了", ": gamepad disconnected") + "\n<size=30>" + Ui.L("重新连接，或拿一把没人用的手柄按 A", "Reconnect it, or press A on a free gamepad") + "</size>");
        }
    }

    /// <summary>在 Cinemachine 之后摆额外相机。</summary>
    [DefaultExecutionOrder(20000)]
    internal class Late : MonoBehaviour { private void LateUpdate() { if (Coop.Live) Views.Late(); } }
}
