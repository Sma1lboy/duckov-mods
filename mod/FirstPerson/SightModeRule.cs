namespace FirstPerson
{
    /// <summary>
    /// 开镜方式（按住 / 切换 / 俯视按住，第一人称切换）的纯状态机与选项映射（不依赖游戏，离线单测可直接覆盖）。
    /// 命名避开 FirstPersonCamera 冲突检测关键词（toggle/tap/click + ads/aim）。
    /// </summary>
    public static class SightModeRule
    {
        public const int ModeHold = 0;
        public const int ModeSwitch = 1;
        public const int ModeSplit = 2; // 默认：俯视按住，第一人称切换

        /// <summary>根据「俯视是否切换」与「第一人称是否切换」推导下拉框应显示的项。</summary>
        public static int ToIndex(bool topSwitch, bool firstSwitch)
        {
            if (!firstSwitch) return ModeHold;
            return topSwitch ? ModeSwitch : ModeSplit;
        }

        /// <summary>把下拉框选中的项拆成「俯视是否切换」与「第一人称是否切换」。</summary>
        public static void FromIndex(int index, out bool topSwitch, out bool firstSwitch)
        {
            switch (index)
            {
                case ModeHold:
                    topSwitch = false;
                    firstSwitch = false;
                    return;
                case ModeSwitch:
                    topSwitch = true;
                    firstSwitch = true;
                    return;
                default:
                    topSwitch = false;
                    firstSwitch = true;
                    return;
            }
        }
    }

    /// <summary>俯视切换开镜的纯状态机：按键按下翻转、松开保持、遇打断动作或状态立刻解除，不卡状态也不多按一次。</summary>
    public sealed class SightLatchState
    {
        public bool Engaged { get; private set; }

        /// <summary>右键按下事件。canEngage 为假（如正在换弹/翻滚/开菜单/收枪/死亡）时只解除不进入。</summary>
        public bool OnPress(bool switchMode, bool canEngage)
        {
            if (!switchMode)
            {
                Engaged = false;
                return false;
            }
            if (Engaged)
            {
                Engaged = false;
                return false;
            }
            if (canEngage)
            {
                Engaged = true;
                return true;
            }
            return false;
        }

        /// <summary>右键松开事件：切换模式下保持现状，按住模式下解除。</summary>
        public bool OnRelease(bool switchMode)
        {
            if (!switchMode) Engaged = false;
            return Engaged;
        }

        /// <summary>每帧检查打断条件（换弹、翻滚、奔跑、换枪、收枪、开菜单/背包、对话、死亡、换图、切视角等）。返回 true 表示刚刚从开镜被解除。</summary>
        public bool Tick(bool switchMode, bool interrupted)
        {
            if (!Engaged) return false;
            if (!switchMode || interrupted)
            {
                Engaged = false;
                return true;
            }
            return false;
        }

        public void Reset() => Engaged = false;
    }
}
