using System.Collections.Generic;
using System.Linq;
using Duckov;
using Motion;
using NetCoop.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using D = LocalCoop.Ui;

namespace NetCoop
{
    /// <summary>
    /// 大厅里管联机的那一半：从下面滑上来的房间列表，和有人敲门时落下来的条子。
    /// 座位卡片由大厅画，本机和远程的人坐同一排；这里只管开房、找房、同意、准备和离开。
    /// </summary>
    internal sealed class Room
    {
        public static bool MenuReady => LocalCoop.Lobby.MenuReady; public static bool Shown => LocalCoop.Lobby.Shown; public static void Open() => LocalCoop.Lobby.OpenOnline();
        /// <summary>已经坐进房间。</summary>
        public static bool Inside => Net.Active && Net.Me != null;
        /// <summary>大厅现在归联机管。</summary>
        public bool On { get; private set; }
        public bool ListOpen => On && !Inside;
        /// <summary>列表露出多少，0 到 1。卡片按它退下去，不和面板叠在一起。</summary>
        public float Out => Mathf.Clamp01(1 - slide.X);
        private float pad;   // 有人在这里按了手柄的 A，说明要用键鼠

        private sealed class Knob { public RectTransform Box; public Image Bg; public Button B; public TextMeshProUGUI T; public Spring Pop = new Spring(1, Feel.Quick); public bool Hot; }
        private sealed class Line { public Knob K; public TextMeshProUGUI Info; public RoomInfo Room; public Spring In = new Spring(0, Feel.Pop); }
        private const float W = 1760, H = 800; private readonly RectTransform panel, plate; private readonly Line[] lines = new Line[4]; private readonly Knob create, steam, dial, yes, no; private readonly TextMeshProUGUI empty, who; private readonly TMP_InputField ip;
        private Spring slide = new Spring(1, Feel.Soft), drop = new Spring(1, Feel.Pop); private int pick = -1; private bool moved; private float typed; private string asker = "";

        public Room(RectTransform root)
        {
            var bg = D.Rounded(D.Img("rooms", root, new Color(0.035f, 0.085f, 0.1f, 0.97f)), 44); bg.raycastTarget = true; panel = bg.rectTransform.Pin(0.5f, 0.5f, 0, 0, W, H); D.Outline(panel, D.Line, 44);
            D.Label("h", panel, Ui.L("局域网", "Local network"), 60, Color.white, TextAlignmentOptions.Left, true).rectTransform.At(56, 34, 700, 80); D.Label("h2", panel, Ui.L("附近的房间　　每台电脑一个人，用键盘鼠标", "Rooms on this network      One player per PC, keyboard and mouse"), 30, Ui.Dim, TextAlignmentOptions.Left, true).rectTransform.At(58, 122, 900, 44);
            for (int i = 0; i < lines.Length; i++) { int n = i; var l = lines[i] = new Line { K = Make(panel, "NC_room", 56 + (W - 112) / 2, 176 + 44 + i * 100, W - 112, 88, () => Enter(n)) }; l.K.T.alignment = TextAlignmentOptions.Left; l.K.T.rectTransform.At(32, 14, 760, 60); l.Info = D.Label("i", l.K.Box, "", 28, Ui.Dim, TextAlignmentOptions.Right); l.Info.rectTransform.At(800, 14, W - 112 - 832, 60); }
            empty = D.Label("e", panel, Ui.L("正在找……朋友开了房间就会出现在这里", "Searching... Your friend's room will show up here"), 36, Ui.Dim, TextAlignmentOptions.Center); empty.rectTransform.At(56, 176, W - 112, 380);
            create = Make(panel, "NC_knob", 56 + 250, H - 90, 500, 108, Create); steam = Make(panel, "NC_knob", 580 + 200, H - 90, 400, 108, Second); create.T.Set(Ui.L("开房间", "Create room")); steam.T.Set(Ui.L("用 Steam 开房", "Steam room")); if (!Lobby.Offered) { steam.Box.Show(false); create.Box.sizeDelta = new Vector2(924, 108); create.Box.anchoredPosition = new Vector2(56 + 462, 90 - H); }
            D.Label("ipt", panel, Ui.L("找不到时填房主的地址", "Not listed? Enter the host's address"), 26, Ui.Dim, TextAlignmentOptions.Left).rectTransform.At(1020, H - 182, 690, 36); var box = D.Rounded(D.Img("ip", panel, new Color(0, 0, 0, 0.45f)), 20); box.raycastTarget = true; box.rectTransform.At(1020, H - 136, 470, 84); var view = D.Node("view", box.transform); view.Fill(22, 8, 22, 8); view.gameObject.AddComponent<RectMask2D>();
            var hint = D.Label("hint", view, "192.168.1.23", 34, Ui.Alpha(Ui.Dim, 0.45f), TextAlignmentOptions.Left); hint.rectTransform.Fill(); var text = D.Label("text", view, "", 34, Color.white, TextAlignmentOptions.Left); text.rectTransform.Fill(); box.gameObject.SetActive(false); ip = box.gameObject.AddComponent<TMP_InputField>(); ip.textViewport = view; ip.textComponent = text; ip.placeholder = hint; ip.fontAsset = text.font; ip.pointSize = 34; ip.characterLimit = 21; ip.lineType = TMP_InputField.LineType.SingleLine; ip.customCaretColor = true; ip.caretColor = Ui.Green; ip.navigation = new Navigation { mode = Navigation.Mode.None }; ip.onSubmit.AddListener(_ => Dial()); box.gameObject.SetActive(true);
            dial = Make(panel, "NC_dial", 1510 + 97, H - 94, 194, 84, Dial); dial.T.Set(Ui.L("查找", "Find"));

            var p = D.Rounded(D.Img("knock", root, Color.white), 34); p.raycastTarget = true; plate = p.rectTransform.Pin(0.5f, 1, 0, 0, 1240, 132); who = D.Label("who", plate, "", 38, Ui.Ink, TextAlignmentOptions.Left, true); who.rectTransform.At(40, 16, 640, 100); who.enableAutoSizing = true; who.fontSizeMin = 22; who.fontSizeMax = 38;
            yes = Make(plate, "NC_knob", 820, 66, 240, 88, () => Answer(true)); no = Make(plate, "NC_knob", 1080, 66, 240, 88, () => Answer(false)); yes.T.Set(Ui.L("同意", "Accept")); no.T.Set(Ui.L("拒绝", "Decline")); panel.Show(false); plate.Show(false);
        }
        private static Knob Make(Transform parent, string name, float x, float y, float w, float h, UnityEngine.Events.UnityAction act)
        {
            var k = new Knob { Box = D.Node("k", parent) }; k.Box.name = name; k.Box.anchorMin = k.Box.anchorMax = new Vector2(0, 1); k.Box.pivot = Vector2.one * 0.5f; k.Box.anchoredPosition = new Vector2(x, -y); k.Box.sizeDelta = new Vector2(w, h);
            k.Bg = D.Rounded(k.Box.gameObject.AddComponent<Image>(), 24); k.Bg.raycastTarget = true; k.B = k.Box.gameObject.AddComponent<Button>(); k.B.transition = Selectable.Transition.None; k.B.navigation = new Navigation { mode = Navigation.Mode.None }; k.B.onClick.AddListener(() => { k.Pop.V -= 3; act(); });
            k.T = D.Label("t", k.Box, "", 40, Color.white, TextAlignmentOptions.Center, true); k.T.rectTransform.Fill(); return k;
        }

        public void Enter() { On = true; pad = 0; pick = -1; moved = false; LanRoom.Problem = Lobby.Problem = ""; LanRoom.Search(!Net.Active); }
        /// <summary>回到第一页。</summary>
        public void Leave() { On = false; LanRoom.Search(false); }

        // ---- 操作 ----
        private static bool Free => LocalCoop.Lobby.Playable && !Lobby.Busy;
        private void Enter(int i) { if (!Free || Net.Active || lines[i].Room == null) return; pick = -1; LanRoom.Join(lines[i].Room); AudioManager.Post("UI/confirm"); }
        private void Dial() { typed = Time.unscaledTime; if (!Free || Net.Active) return; LanRoom.Ask(ip.text); AudioManager.Post("UI/click"); }
        private static void Answer(bool ok) { Net.Answer(ok); AudioManager.Post(ok ? "UI/confirm" : "UI/click"); }
        private void Main()
        {
            if (!Free) return; if (Net.Pending.Count > 0) { Answer(true); return; } if (!Net.Active) { if (pick >= 0) Enter(pick); else Create(); return; }
            if (Net.Me != null && !Net.Me.Ready) { Net.SetReady(true); AudioManager.Post("UI/confirm"); }
        }
        private void Create() { if (!Free || Net.Active) return; LanRoom.Create(); AudioManager.Post("UI/confirm"); }
        private void Second() { if (!Net.Active) { if (Free && Lobby.Ready) Lobby.Create(); } else if (Inside && !LanRoom.On) Lobby.Invite(); }
        private void Move(int d) { if (Net.Active) return; moved = true; pick = Mathf.Clamp(pick + d, -1, lines.Count(l => l.Room != null) - 1); AudioManager.Post("UI/click"); }
        /// <summary>退一步：取消准备，离开房间，最后回到第一页。</summary>
        private void Back() { AudioManager.Post("UI/click"); if (Inside && Net.Me.Ready) Net.SetReady(false); else if (Net.Active) Net.Stop(null); else Leave(); }

        public void Input()
        {
            if (ip.isFocused) typed = Time.unscaledTime; bool typing = Time.unscaledTime - typed < 0.2f; var k = Keyboard.current;
            if (k != null && !typing)
            {
                if (k.upArrowKey.wasPressedThisFrame) Move(-1); if (k.downArrowKey.wasPressedThisFrame) Move(1); if (k.tabKey.wasPressedThisFrame) Second(); if (k.backspaceKey.wasPressedThisFrame && Net.Pending.Count > 0) Answer(false);
                if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) Main(); if (k.escapeKey.wasPressedThisFrame) { Back(); return; }
            }
            // 原版没有任何手柄操作，分屏那套手柄操作还没接进联机：让手柄准备了，进去也动不了
            foreach (var g in Gamepad.all) { if (g.buttonSouth.wasPressedThisFrame) { pad = Time.unscaledTime + 4; AudioManager.Post("UI/click"); } if (g.buttonEast.wasPressedThisFrame) { Back(); return; } }
        }

        // ---- 画 ----
        public string Status(out Color c)
        {
            string bad = Net.LastWord != "" ? Net.LastWord : LanRoom.Problem != "" ? LanRoom.Problem : Lobby.Problem; c = Color.white;
            if (Time.unscaledTime < pad) { c = Ui.Amber; return Ui.L("局域网还不支持手柄，请用键盘鼠标", "Gamepads do not work over the network yet. Use keyboard and mouse"); } if (Lobby.Busy) return Ui.L("正在连 Steam……", "Contacting Steam..."); if (!Net.Active) { c = Ui.Amber; return bad; } if (!Inside) return Net.Waiting ? Ui.L("找到了，等房主点「同意」", "Found it. Waiting for the host to accept") : Ui.L("正在联系房主……", "Contacting the host...");
            if (Net.Stage != Stage.Room) return Net.Me.Ready ? "" : Ui.L("他们已经在基地了，准备好就进去", "They are already at base. Ready up to join"); if (Net.Mates.Count < 2 && LanRoom.Problem != "") { c = Ui.Amber; return LanRoom.Problem; } if (Net.Mates.Count < 2) return LanRoom.On ? Ui.L("等朋友进来", "Waiting for friends") : Ui.L("邀请好友进来", "Invite a friend");
            var wait = Net.Mates.Where(m => !m.Ready).Select(m => "P" + (m.Index + 1)).ToList(); return wait.Count == 0 ? "" : Ui.L("等 ", "Waiting for ") + string.Join(Ui.L("、", ", "), wait);
        }
        /// <summary>状态下面的小字：朋友找不到房间时要用的东西。</summary>
        public string Hint()
        {
            if (!Inside || Net.Mates.Count > 1 || Net.Stage != Stage.Room) return ""; if (!LanRoom.On) return Ui.L("没弹出窗口时，让好友在 Steam 里右键你的名字，点「加入游戏」", "No window? Ask your friend to right-click your name in Steam and pick Join Game");
            return Ui.L("本机地址 ", "This PC: ") + (LanRoom.Mine == "" ? "…" : LanRoom.Mine) + Ui.L("　　Windows 问防火墙时点「允许访问」", "      If Windows asks about the firewall, click Allow access");
        }
        public static string NameOf(Mate m) { float ms = m.Me ? 0 : Net.IsHost ? (m.Peer >= 0 ? Net.Link.Stats(m.Peer).RttMs : 0) : m.Index == 0 ? Net.Rtt : 0; return m.Name + (ms > 0 ? "　" + ms.ToString("0") + " ms" : ""); }

        public void Tick(float dt)
        {
            LanRoom.Search(On && !Net.Active); bool open = ListOpen; slide.To = open ? 0 : 1; slide.Step(dt); bool see = slide.X < 0.98f || open; panel.Show(see);
            if (see) { panel.anchoredPosition = new Vector2(0, 40 - 1300 * slide.X); PaintList(dt); }
            bool ask = Inside && Net.Pending.Count > 0; if (ask) { asker = Net.Pending[0].Name + "　<size=70%>" + Net.Pending[0].Where + "</size>\n<size=80%>" + Ui.L("想加入", "wants to join") + "</size>"; who.Set(asker); } drop.To = ask ? 0 : 1; drop.Step(dt); plate.Show(ask || drop.X < 0.98f); plate.anchoredPosition = new Vector2(0, -40 + 240 * drop.X);
            if (plate.gameObject.activeSelf) { Paint(yes, dt, true, true); Paint(no, dt, true, false); yes.T.color = Color.white; no.T.color = Ui.Ink; yes.Bg.color = new Color(0.05f, 0.55f, 0.35f); no.Bg.color = new Color(0, 0, 0, 0.12f); }
        }
        private static void Paint(Knob k, float dt, bool can, bool hot)
        {
            bool over = can && UnityEngine.InputSystem.Mouse.current != null && RectTransformUtility.RectangleContainsScreenPoint(k.Box, UnityEngine.InputSystem.Mouse.current.position.ReadValue()); if ((hot || over) != k.Hot) { k.Hot = hot || over; if (k.Hot) k.Pop.V += 0.9f; } k.Pop.To = k.Hot ? 1.025f : 1; k.Pop.Step(dt); k.Box.localScale = Vector3.one * k.Pop.X;
            k.B.interactable = can; k.Bg.color = !can ? new Color(1, 1, 1, 0.04f) : hot ? Ui.Green : new Color(1, 1, 1, over ? 0.17f : 0.09f); k.T.color = !can ? Ui.Alpha(Ui.Dim, 0.6f) : hot ? Ui.Ink : Color.white;
        }
        private void PaintList(float dt)
        {
            // 有房间就先指着它，免得两个人各开各的
            var rooms = LanRoom.Finder != null ? LanRoom.Finder.Rooms.Take(lines.Length).ToList() : new List<RoomInfo>(); if (LanRoom.Finder != null) { if (rooms.Count > 0 && lines[0].Room == null) LanRoom.Problem = ""; if (!moved) pick = rooms.Count > 0 ? 0 : -1; else if (pick >= rooms.Count) pick = rooms.Count - 1; } bool free = Free && !Net.Active; empty.Show(LanRoom.Finder != null && rooms.Count == 0); int shown = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                var l = lines[i]; var r = i < rooms.Count ? rooms[i] : null; if (LanRoom.Finder != null || !Net.Active) l.Room = r; else r = l.Room;   // 正在连接时列表停在原样
                l.K.Box.Show(r != null); if (r == null) { l.In.Set(0); continue; } l.In.To = 1; l.In.Step(dt); Paint(l.K, dt, free, i == pick); l.K.Box.localScale = Vector3.one * (1 + (l.K.Pop.X - 1) * 0.35f) * (0.94f + 0.06f * l.In.X); l.K.Box.anchoredPosition = new Vector2(l.K.Box.anchoredPosition.x, -(220 + i * 100) - 26 * (1 - l.In.X)); shown++;
                l.K.T.Set(r.Name); l.Info.color = i == pick && free ? Ui.Ink : Ui.Dim; l.Info.Set((r.Protocol != Proto.Version ? Ui.L("模组版本不同", "Different mod version") : r.Stage == Stage.Raid ? Ui.L("在局里，只有原来的人能回去", "In a raid, only its players can rejoin") : r.Players >= r.Max ? Ui.L("满员", "Full") : r.Stage == Stage.Base ? Ui.L("在基地", "At base") : Ui.L("等人", "Waiting")) + "　　" + r.Players + " / " + r.Max + "　　" + r.At.Address);
            }
            Paint(create, dt, free, free && pick < 0); Paint(steam, dt, free && Lobby.Ready, false); Paint(dial, dt, free, false);
        }
    }
}
