using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace LocalCoop
{
    /// <summary>手柄归属：一把手柄只控制一名玩家，断开后等待重连或换一把。</summary>
    internal static class Devices
    {
        private static InputActionAsset asset; private static ReadOnlyArray<InputDevice>? before; private static bool autoSwitch; private static CharacterInputControl muted;

        /// <summary>原版输入只保留键盘和鼠标，手柄全部由本模组分配。</summary>
        public static void Claim()
        {
            var pi = GameManager.MainPlayerInput; if (pi == null || asset != null) return;
            asset = pi.actions; before = asset.devices; autoSwitch = pi.neverAutoSwitchControlSchemes; pi.neverAutoSwitchControlSchemes = true;
            asset.devices = new ReadOnlyArray<InputDevice>(new InputDevice[] { Keyboard.current, Mouse.current }.Where(d => d != null).ToArray());
            InputSystem.onDeviceChange += Changed;
        }
        public static void Release()
        {
            InputSystem.onDeviceChange -= Changed; if (asset != null) asset.devices = before; asset = null; muted = null;
            var pi = GameManager.MainPlayerInput; if (pi != null) pi.neverAutoSwitchControlSchemes = autoSwitch;
        }

        /// <summary>1 号玩家用手柄时，关掉原版的键鼠角色操作（菜单和暂停仍可用键盘）。</summary>
        public static void MuteVanilla()
        {
            var c = CharacterInputControl.Instance; if (c == null || c == muted || Coop.Players[0].Keyboard) return;
            muted = c; c.enabled = false; AccessTools.Method(typeof(CharacterInputControl), "UnregisterEvent").Invoke(c, null);
        }

        private static void Changed(InputDevice d, InputDeviceChange c)
        {
            if (!(d is Gamepad g)) return;
            if (c == InputDeviceChange.Removed || c == InputDeviceChange.Disconnected)
            { foreach (var p in Coop.Players) if (p.Pad == g) { p.Lost = true; Debug.Log("[LocalCoop] " + p.Name + " 手柄断开"); } }
            else if (c == InputDeviceChange.Reconnected || c == InputDeviceChange.Added)
            { foreach (var p in Coop.Players) if (p.Pad == g) p.Lost = false; }
        }

        public static bool AnyLost { get { foreach (var p in Coop.Players) if (p.Lost) return true; return false; } }

        /// <summary>断开的玩家可以换一把没人用的手柄，按 A 接上。</summary>
        public static void Reclaim()
        {
            foreach (var p in Coop.Players)
            {
                if (!p.Lost) continue;
                foreach (var g in Gamepad.all) if (g.buttonSouth.wasPressedThisFrame && !Coop.Players.Any(q => q.Pad == g && !q.Lost)) { p.Pad = g; p.PadName = Label(g); p.Lost = false; Debug.Log("[LocalCoop] " + p.Name + " 重新连上 " + p.PadName); break; }
            }
        }

        public static string Label(Gamepad g)
        {
            string s = ((g.displayName ?? "") + " " + (g.layout ?? "")).ToLowerInvariant();
            if (s.Contains("dualsense")) return "PS5"; if (s.Contains("dualshock") || s.Contains("ps4")) return "PS4"; if (s.Contains("switch") || s.Contains("pro controller")) return "Switch Pro";
            return s.Contains("xinput") || s.Contains("xbox") ? "Xbox" : string.IsNullOrEmpty(g.displayName) ? Ui.L("手柄", "Gamepad") : g.displayName;
        }
    }
}
