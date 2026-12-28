using System;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>「多人」的第一页：这台电脑，还是局域网。两边玩法不一样的地方写在这里。只管画和指着哪边，选中后做什么由大厅定。</summary>
    internal sealed class Choice
    {
        private sealed class Side { public RectTransform Box; public Image Bg, Icon; public TextMeshProUGUI Head, Sub, Body; public Spring Pop = new Spring(1, Feel.Quick); }
        private const float W = 1010, H = 600; private readonly RectTransform page; private readonly Side[] sides = new Side[2]; private Spring slide = new Spring(1, Feel.Soft); private Vector2? mouse;
        /// <summary>指着哪边：0 这台电脑，1 局域网。</summary>
        public int At { get; private set; }

        public Choice(RectTransform root, Action<int> pick)
        {
            page = Ui.Node("choice", root).Pin(0.5f, 0.5f, 0, 0, 2 * W + 60, H);
            sides[0] = Make(0, LobbyArt.Pad, Ui.L("这台电脑", "This PC"), Ui.L("2 到 4 人，一个屏幕分格", "2-4 players, one split screen"),
                Ui.L("每人一把手柄，其中一人可以用键鼠\n有人按暂停，大家一起停\n经验都算给存档主角\n不用联网", "One gamepad each, or keyboard and mouse for one\nAnyone can pause for everyone\nAll XP goes to the save's main character\nNo network needed"), pick);
            sides[1] = Make(1, LobbyArt.Remote, Ui.L("局域网", "Local network"), Ui.L("每台电脑一个人，最多 4 台", "One player per PC, up to 4 PCs"),
                Ui.L("要用键盘鼠标，还不支持手柄\n不能暂停，开着菜单游戏也照常走\n经验各算各的\n每台都要装同一版模组", "Keyboard and mouse only, no gamepads yet\nNo pausing, the game runs on behind menus\nEveryone earns their own XP\nEvery PC needs the same mod version"), pick);
            page.Show(false);
        }
        private Side Make(int i, Sprite icon, string head, string sub, string body, Action<int> pick)
        {
            var s = new Side { Bg = Ui.Img("pick" + i, page, Color.white).Rounded(44) }; s.Bg.raycastTarget = true; s.Box = s.Bg.rectTransform; s.Box.Pin(0.5f, 0.5f, (i * 2 - 1) * (W / 2 + 30), 0, W, H); Ui.Outline(s.Box, Ui.Line, 44);
            var b = s.Bg.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(() => pick(i));
            s.Icon = Ui.Img("icon", s.Box, Color.white, icon); s.Icon.type = Image.Type.Simple; s.Icon.preserveAspect = true; s.Icon.rectTransform.At(W - 56 - 210, 50, 210, 140);
            s.Head = Ui.Label("h", s.Box, head, 84, Color.white, TextAlignmentOptions.Left, true); s.Head.rectTransform.At(60, 56, 680, 110); s.Sub = Ui.Label("s", s.Box, sub, 40, Color.white, TextAlignmentOptions.Left, true); s.Sub.rectTransform.At(62, 200, W - 124, 60);
            s.Body = Ui.Label("b", s.Box, body, 32, Color.white); s.Body.lineSpacing = 40; s.Body.rectTransform.At(62, 306, W - 124, H - 346); return s;
        }

        /// <returns>真表示换了一边。</returns>
        public bool Point(int to) { to = Mathf.Clamp(to, 0, 1); if (to == At) return false; At = to; return true; }

        /// <summary>选完往上走，下一页从下面上来。</summary>
        public void Tick(float dt, bool open)
        {
            slide.To = open ? 0 : 1; slide.Step(dt); bool see = open || slide.X < 0.98f; page.Show(see); if (!open) mouse = null; if (!see) return; page.anchoredPosition = new Vector2(0, 1400 * slide.X);
            var m = Mouse.current; if (open && m != null) { var at = m.position.ReadValue(); /* 鼠标动过才算，停在那里的不抢手柄和键盘的选择 */ if (mouse is Vector2 was && (at - was).sqrMagnitude > 1) for (int i = 0; i < 2; i++) if (RectTransformUtility.RectangleContainsScreenPoint(sides[i].Box, at)) At = i; mouse = at; }
            for (int i = 0; i < 2; i++)
            {
                var s = sides[i]; bool on = i == At; s.Pop.To = on ? 1.02f : 0.98f; s.Pop.Step(dt); s.Box.localScale = Vector3.one * s.Pop.X;
                s.Bg.color = on ? Ui.Green : new Color(0.035f, 0.085f, 0.1f, 0.97f); s.Head.color = s.Icon.color = on ? Ui.Ink : Color.white; s.Sub.color = s.Body.color = on ? Ui.Ink : Ui.Text;
            }
        }
    }
}
