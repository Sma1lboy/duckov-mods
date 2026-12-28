using System;
using Duckov.Scenes;
using UnityEngine;

namespace NetCoop
{
    /// <summary>联机合作。没有开房或加入时，所有补丁直接放行。</summary>
    [DefaultExecutionOrder(-40)]
    internal class NetRunner : MonoBehaviour
    {
        private GameObject host;
        private void OnEnable()
        {
            LevelManager.OnAfterLevelInitialized += Travel.OnLevelReady; MultiSceneCore.OnSubSceneLoaded += Sub; LevelManager.OnLevelBeginInitializing += Journal.OnLevelBegin; World.Hook(); World.HookEvac(); host = new GameObject("NetCoop"); DontDestroyOnLoad(host); host.AddComponent<Hud>(); Debug.Log("[NetCoop] 已加载");
        }
        private void OnDisable() { LevelManager.OnAfterLevelInitialized -= Travel.OnLevelReady; MultiSceneCore.OnSubSceneLoaded -= Sub; LevelManager.OnLevelBeginInitializing -= Journal.OnLevelBegin; World.Unhook(); World.UnhookEvac(); Net.Stop(null); Lobby.Shutdown(); LanRoom.Search(false); if (host != null) Destroy(host); }
        private void OnApplicationQuit() => Net.Stop(null);
        private static void Sub(MultiSceneCore c, UnityEngine.SceneManagement.Scene s) => Travel.OnSubScene();
        private void Update() { Net.Tick(); Lobby.Tick(); LanRoom.Tick(); LocalCoop.Hooks.Tick(); }
    }
}
