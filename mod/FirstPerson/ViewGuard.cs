using System;

namespace FirstPerson
{
    /// <summary>
    /// 默认俯视与视角记忆的纯状态机（不依赖游戏，离线单元测试可直接覆盖）：
    /// - 进游戏、回主菜单后重进，默认都是俯视（WantFirst = false）。
    /// - FirstPersonCamera 每次进场景（WaitForCharacterAndReinitialize）和退出游戏机/捏脸台
    ///   （SpecificInteract_*StopInteract_EnterFirstPerson）都会无条件调用 SetFirstPerson(true)。
    ///   只在这些自动切入路径上按 WantFirst 决定放行还是拦截：WantFirst=false 时当场拦住，一帧都不会闪进第一人称；
    ///   WantFirst=true 时正常放行，回到玩家之前的视角。
    /// - 玩家按切换键走 ToggleView 路径，或外部显式调用 SetFirstPerson，都不拦并记住玩家的选择。
    /// - 进游戏机/捏脸台时前置模组临时退出第一人称（SpecificInteract_StartInteract_ExitFirstPerson），不改写 WantFirst。
    /// </summary>
    public class ViewGuard
    {
        public bool WantFirst { get; private set; }

        public void OnMainMenu() => WantFirst = false;

        public void OnToggle(bool nowFirst) => WantFirst = nowFirst;

        /// <summary>
        /// 在 SetFirstPerson(enable) 执行前决定是否放行。
        /// isAutoEnter: 来自进图自动切入或退出游戏机/捏脸台自动切入。
        /// isInteractExit: 来自进入游戏机/捏脸台时临时退出第一人称。
        /// 返回 true 表示放行 SetFirstPerson，false 表示拦截（不执行 EnableFirstPerson，零闪烁）。
        /// </summary>
        public bool OnSetFirstPerson(bool enable, bool isAutoEnter, bool isInteractExit)
        {
            if (isAutoEnter)
            {
                if (enable && !WantFirst) return false;
                return true;
            }
            if (isInteractExit)
            {
                return true; // 临时退出第一人称以使用游戏机/捏脸台，保留 WantFirst
            }
            WantFirst = enable;
            return true;
        }

        /// <summary>把 Unity KeyCode 的名字格式化成游戏右上角按键提示里干净易读的标签。</summary>
        public static string FormatKey(string keyName)
        {
            if (string.IsNullOrEmpty(keyName) || keyName == "None") return "-";
            if (keyName.StartsWith("Alpha") && keyName.Length == 6) return keyName.Substring(5);
            if (keyName.StartsWith("Keypad")) return "Num" + keyName.Substring(6);
            switch (keyName)
            {
                case "LeftControl":
                case "RightControl": return "Ctrl";
                case "LeftShift":
                case "RightShift": return "Shift";
                case "LeftAlt":
                case "RightAlt": return "Alt";
                case "BackQuote": return "`";
                case "Minus": return "-";
                case "Equals": return "=";
                case "LeftBracket": return "[";
                case "RightBracket": return "]";
                case "Backslash": return "\\";
                case "Semicolon": return ";";
                case "Quote": return "'";
                case "Comma": return ",";
                case "Period": return ".";
                case "Slash": return "/";
                case "Mouse0": return "LMB";
                case "Mouse1": return "RMB";
                case "Mouse2": return "MMB";
                case "Mouse3": return "M4";
                case "Mouse4": return "M5";
                default: return keyName;
            }
        }
    }
}
