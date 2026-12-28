using System.Collections.Generic;
using System.Linq;
using Duckov;
using Duckov.Scenes;
using Duckov.UI.MainMenu;
using HarmonyLib;
using Saves;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LocalCoop
{
    /// <summary>
    /// 主菜单的「多人」和大厅：按 A（键鼠按回车）加入，加入顺序就是玩家号；再按 A 准备，B 取消或离开。
    /// 至少两人且全部准备好，倒数三秒后才读档。这里只管规则，画面在 LobbyView。
    /// 第一页先选「这台电脑」还是「局域网」（Choice）。局域网的找房和开房在 NetCoop.Room，进了房间，远程的人坐进同一排卡片。局域网每台电脑先只坐一个人。
    /// </summary>
    internal class Lobby : MonoBehaviour
    {
        private class Seat { public Gamepad Pad; public bool Ready; public bool Keys => Pad == null; }
        public static bool Pending; private static Lobby me;

        private readonly List<Seat> seats = new List<Seat>(); private Canvas canvas; private LobbyView view; private LobbyDucks ducks; private readonly Dictionary<Gamepad, float> buzz = new Dictionary<Gamepad, float>(); private ContinueButton vanilla; private GameObject entry; private float countdown = -1, search, skinWait; private bool started; private float openedAt;
        private bool Up => canvas != null && canvas.gameObject.activeSelf; public static bool Shown => me != null && me.Up; public static bool MenuReady => me != null && me.entry != null;
        /// <summary>local：选了「这台电脑」。没选、也不在局域网里，就是停在第一页。</summary>
        private NetCoop.Room room; private bool online, local; private Choice choice; private float aside = 1; private bool Choosing => !local && !room.On; public static bool OnLan => me != null && me.Up && me.room.On; private readonly string[] dressed = new string[4]; private bool told;
        /// <summary>直接打开联机那一面：收到 Steam 邀请时用。</summary>
        public static void OpenOnline() { if (me == null || LevelManager.Instance != null) return; if (me.Up && me.view != null) { if (!me.room.On) me.room.Enter(); } else { me.online = true; me.Open(true); } }

        private void Awake() { me = this; SodaCraft.Localizations.LocalizationManager.OnSetLanguage += Name; }
        private void OnDestroy() => SodaCraft.Localizations.LocalizationManager.OnSetLanguage -= Name;
        private bool zh;
        private void Name(SystemLanguage _) { zh = Ui.Zh; if (entry != null) foreach (var t in entry.GetComponentsInChildren<TextMeshProUGUI>(true)) t.text = Ui.L("多人", "Co-op"); }
        public static void HardStop() { if (me != null) { if (me.canvas != null) Destroy(me.canvas.gameObject); me.Clean(); if (me.entry != null) Destroy(me.entry); } Pending = false; }

        private void Update()
        {
            if (vanilla == null) { if (canvas != null) { Destroy(canvas.gameObject); canvas = null; } if (view != null) Clean(); if (LevelManager.Instance != null || Time.unscaledTime < search) return; search = Time.unscaledTime + 0.5f; vanilla = FindObjectOfType<ContinueButton>(true); skinWait = Time.unscaledTime + 3f; started = false; return; }
            if (entry == null) { AddEntry(); return; }
            if (zh != Ui.Zh) Name(default);   // 按钮加得早，那时语言可能还没读好
            if (!Up) { if (!started && !SceneLoader.IsSceneLoading && vanilla.isActiveAndEnabled) foreach (var g in Gamepad.all) if (g.startButton.wasPressedThisFrame) { Open(false); break; } return; }
            if (NetCoop.Travel.Entering && !started) StartCoroutine(Go()); if (!started && room.On) { if (Time.unscaledTime - openedAt > 0.2f) room.Input(); } else if (Choosing) Choose(); else Input(); if (view == null) return; Countdown(); Paint(); Hush();
        }

        /// <summary>从「继续」复制一行放在它下面。菜单还没露面时就加好，第一帧就占着位置，「战术界面」换皮时会连它一起换；菜单已经在屏幕上时，等换完再复制，样子才一致。</summary>
        private void AddEntry()
        {
            bool seen = vanilla.gameObject.activeInHierarchy, skin = vanilla.GetComponentsInParent<MonoBehaviour>(true).Any(m => m != null && m.GetType().Name == "MenuSkin"); if (seen && !skin && Time.unscaledTime < skinWait) return;
            var list = vanilla.transform.parent; var src = list.Find("Mods") ?? list.Find("Settings") ?? vanilla.transform; entry = Instantiate(src.gameObject, list); entry.name = "LocalCoop"; entry.transform.SetSiblingIndex(vanilla.transform.GetSiblingIndex() + 1);
            foreach (var m in entry.GetComponentsInChildren<MonoBehaviour>(true)) { var t = m != null ? m.GetType() : null; if (t == null || m is Graphic || m is Button || m is LayoutElement || m is LayoutGroup || m is TMP_Text) continue; var n = t.FullName; if (n.StartsWith("Unity") || n.Contains("Shadow") || n.Contains("Modifier") || n.Contains("Hover") || n.Contains("Punch") || n.Contains("Anim") || n.Contains("Fade")) continue; Destroy(m); }
            Name(default); var b = entry.GetComponentInChildren<Button>(true); b.onClick = new Button.ButtonClickedEvent(); b.onClick.AddListener(() => Open(false)); vanilla.GetComponentInChildren<Button>(true).onClick.AddListener(() => Pending = false); Debug.Log("[LocalCoop] 主菜单入口已加，" + (skin ? "跟随战术界面" : "原版样式"));
        }

        public void Open(bool net)
        {
            if (opening) return; online = net; local = false; Coop.End(); Pending = false; seats.Clear(); countdown = -1; if (Application.isBatchMode) Reveal(); else StartCoroutine(Backdrop());
        }
        public static bool Playable => !NetCoop.Mods.Clash && SavesSystem.IsOldGame() && MultiSceneCore.GetVisited("Base");
        private void Close() { room.Leave(); seats.Clear(); countdown = -1; Clean(); }

        private void Build()
        {
            canvas = Ui.Canvas("Lobby", 900); canvas.gameObject.AddComponent<GraphicRaycaster>(); if (!Application.isBatchMode) ducks = LobbyDucks.Make(); view = new LobbyView((RectTransform)canvas.transform, ducks); choice = new Choice(view.Above, Pick); room = new NetCoop.Room(view.Above); view.Landed = i => { if (!room.On && i < seats.Count) Buzz(seats[i].Pad); };
        }
        /// <summary>一帧准备一只，打开界面时不卡。每次打开都重新看一遍装备。</summary>
        private void Dress()
        {
            if (ducks == null) return; for (int i = 0; i < 4; i++)
            {
                var m = room.On && NetCoop.Room.Inside ? NetCoop.Net.Get(i) : null; if (room.On && NetCoop.Room.Inside && m == null) continue; bool far = m != null && !m.Me; if (far && m.Worn == null) { if (dressed[i] != null) { ducks.Drop(i); dressed[i] = null; } continue; }
                string want = far ? "远程" + m.GetHashCode() + "/" + m.Dressed : "本机" + (m != null ? 0 : i); if (dressed[i] == want) continue; dressed[i] = want; CustomFaceSettingData? face = null; if (far && CustomFaceSettingData.JsonToData(m.Face, out var f)) face = f; ducks.Load(i, far ? m.Worn : Gear.Look(m != null ? 0 : i), face); return;
            }
        }
        private void Clean() { room?.Leave(); foreach (var g in buzz.Keys) if (g.added) g.ResetHaptics(); buzz.Clear(); if (ducks != null) Destroy(ducks.gameObject); ducks = null; if (canvas != null) Destroy(canvas.gameObject); canvas = null; view = null; System.Array.Clear(dressed, 0, 4); }

        // ---- 只震动刚加入的那把手柄，短短一下 ----
        private void Buzz(Gamepad g) { if (g == null || !g.added) return; g.SetMotorSpeeds(0.25f, 0.55f); buzz[g] = Time.unscaledTime + 0.12f; }
        private void Hush() { if (buzz.Count == 0) return; foreach (var g in buzz.Where(b => Time.unscaledTime > b.Value).Select(b => b.Key).ToList()) { if (g.added) g.ResetHaptics(); buzz.Remove(g); } }

        private RenderTexture blurred; private bool opening;
        /// <summary>主菜单的相机不出模糊图，这里截一帧菜单，逐级缩小再放大，当毛玻璃背景。</summary>
        private System.Collections.IEnumerator Backdrop()
        {
            opening = true; yield return new WaitForEndOfFrame(); var shot = ScreenCapture.CaptureScreenshotAsTexture(); var t = RenderTexture.GetTemporary(shot.width / 2, shot.height / 2); t.filterMode = FilterMode.Bilinear; Graphics.Blit(shot, t); Destroy(shot);
            foreach (int d in new[] { 4, 8, 16, 32, 64, 32, 16 }) { var n = RenderTexture.GetTemporary(Screen.width / d, Screen.height / d); n.filterMode = FilterMode.Bilinear; Graphics.Blit(t, n); RenderTexture.ReleaseTemporary(t); t = n; }
            if (blurred == null) blurred = new RenderTexture(Screen.width / 8, Screen.height / 8, 0) { filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave }; Graphics.Blit(t, blurred); RenderTexture.ReleaseTemporary(t); opening = false; Reveal();
        }
        private void Reveal() { if (vanilla == null) return; if (canvas == null) Build(); view.Open(blurred); canvas.gameObject.SetActive(true); openedAt = Time.unscaledTime; told = false; aside = 1; if (online) room.Enter(); }

        /// <summary>第一页的按键。鼠标由 Choice 自己认。</summary>
        private void Choose()
        {
            if (started || Time.unscaledTime - openedAt < 0.2f) return; int to = -1; bool go = false, back = false; var k = Keyboard.current;
            if (k != null) { if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) to = 0; if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) to = 1; go = k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame; back = k.escapeKey.wasPressedThisFrame; }
            foreach (var g in Gamepad.all) { if (g.dpad.left.wasPressedThisFrame || g.leftStick.left.wasPressedThisFrame) to = 0; if (g.dpad.right.wasPressedThisFrame || g.leftStick.right.wasPressedThisFrame) to = 1; go |= g.buttonSouth.wasPressedThisFrame; back |= g.buttonEast.wasPressedThisFrame; }
            if (to >= 0 && choice.Point(to)) AudioManager.Post("UI/click"); if (go) Pick(choice.At); else if (back) Close();
        }
        private void Pick(int i) { if (!Up || started || !Choosing) return; if (i == 1) room.Enter(); else local = true; openedAt = Time.unscaledTime; AudioManager.Post("UI/pop"); }

        private void Input()
        {
            if (started || Time.unscaledTime - openedAt < 0.2f) return; foreach (var s in seats.ToList()) if (s.Pad != null && !s.Pad.added) { seats.Remove(s); countdown = -1; }
            bool back = false; foreach (var g in Gamepad.all) { if (g.buttonSouth.wasPressedThisFrame || g.startButton.wasPressedThisFrame) Yes(seats.FirstOrDefault(s => s.Pad == g), g); if (g.buttonEast.wasPressedThisFrame) back |= No(seats.FirstOrDefault(s => s.Pad == g)); }
            for (int i = 0; i < seats.Count; i++) { var g = seats[i].Pad; if (g != null ? g.allControls.Any(c => c is UnityEngine.InputSystem.Controls.ButtonControl b && !c.synthetic && b.wasPressedThisFrame) : Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) view.Wiggle(i); }
            var k = Keyboard.current; if (k != null) { if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) Yes(seats.FirstOrDefault(s => s.Keys), null); if (k.escapeKey.wasPressedThisFrame) back |= No(seats.FirstOrDefault(s => s.Keys)); } if (back) { local = false; AudioManager.Post("UI/click"); }
        }
        private void Yes(Seat s, Gamepad g)
        {
            if (!Playable) return; if (s != null) { if (!s.Ready) { s.Ready = true; AudioManager.Post("UI/confirm"); } return; } if (seats.Count >= 4) return;
            // 键鼠只能当玩家 1：游戏的鼠标瞄准和存档主角绑在一起
            var n = new Seat { Pad = g }; if (g == null) { if (seats.Count > 0) { foreach (var o in seats) o.Ready = false; } seats.Insert(0, n); } else seats.Add(n); countdown = -1; AudioManager.Post("UI/pop");
        }
        /// <returns>真表示没加入的人按了返回，且没人在场，退回第一页。</returns>
        private bool No(Seat s) { countdown = -1; if (s == null) return seats.Count == 0; if (s.Ready) s.Ready = false; else seats.Remove(s); AudioManager.Post("UI/click"); return false; }

        private bool AllReady => room.On ? NetCoop.Room.Inside && NetCoop.Net.Stage == NetCoop.Core.Stage.Room && NetCoop.Net.Mates.Count >= 2 && NetCoop.Net.Mates.All(m => m.Ready) : seats.Count >= 2 && seats.All(s => s.Ready);
        private void Countdown()
        {
            if (started) return; if (!AllReady || !Playable) { countdown = -1; return; } if (countdown < 0) { countdown = 3f; return; } countdown -= Time.unscaledDeltaTime; if (countdown <= 0) { started = true; StartCoroutine(Go()); }
        }
        private System.Collections.IEnumerator Go()
        {
            started = true; bool net = room.On; view.Wipe(); AudioManager.Post("UI/game_start"); while (view != null && !view.Covered && !SceneLoader.IsSceneLoading) yield return null; if (vanilla == null || view == null) { started = false; yield break; }
            if (net)
            {
                // 房主发令，客机等他的令。等不到就回到房间
                if (NetCoop.Net.IsHost && !NetCoop.Travel.Entering) NetCoop.Travel.StartGame(); for (float t = 0; t < 6 && NetCoop.Net.Active && !NetCoop.Travel.Entering && !SceneLoader.IsSceneLoading; t += Time.unscaledDeltaTime) yield return null;
                if (!NetCoop.Travel.Entering && !SceneLoader.IsSceneLoading) { started = false; countdown = -1; if (view != null) view.Open(blurred); yield break; }
            }
            else
            {
                joined = seats.Select((s, i) => new Player { Index = i, Pad = s.Pad, Ready = true, PadName = s.Pad != null ? Devices.Label(s.Pad) : Ui.L("键盘鼠标", "Keyboard + mouse") }).ToList(); Pending = true;
                AccessTools.Method(typeof(ContinueButton), "OnButtonClicked").Invoke(vanilla, null);
            }
            float quiet = 0; var warn = FindObjectOfType<Duckov.Modding.UI.ModChangedWarning>(true); var fade = warn != null ? AccessTools.Field(typeof(Duckov.Modding.UI.ModChangedWarning), "fadeGroup").GetValue(warn) as Duckov.UI.Animations.FadeGroup : null; yield return null;
            // 模组清单变过时，原版会先弹一个只认鼠标的提示，这里让手柄也能确认
            while ((Pending || net) && vanilla != null && !SceneLoader.IsSceneLoading)
            {
                if (fade != null && fade.IsShown)
                {
                    if (canvas != null) canvas.gameObject.SetActive(false);
                    quiet = 0; bool yes = Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame, no = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame; foreach (var g in Gamepad.all) { yes |= g.buttonSouth.wasPressedThisFrame; no |= g.buttonEast.wasPressedThisFrame; }
                    if (yes || no) AccessTools.Method(typeof(Duckov.Modding.UI.ModChangedWarning), yes ? "OnContinueButtonClicked" : "OnCancelButtonClicked").Invoke(warn, null);
                }
                else if ((quiet += Time.unscaledDeltaTime) > 1.5f) break; yield return null;
            }
            // 盖住的画面留到读图画面起来，中间不露出菜单
            if (SceneLoader.IsSceneLoading) for (float t = 0; t < 1.2f && vanilla != null; t += Time.unscaledDeltaTime) yield return null; else { Pending = false; joined = null; if (net) NetCoop.Net.Stop(null); } Clean(); seats.Clear(); started = false;
        }
        private static List<Player> joined;
        /// <summary>真正开始读档的那一刻才进入合作状态。</summary>
        public static void OnLoadStarted() { if (Pending && joined != null) { Pending = false; Coop.Begin(joined); joined = null; } }

        private void Paint()
        {
            Dress(); float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f); bool net = room.On && NetCoop.Room.Inside; if (!net) told = false;
            if (net && !told) { told = true; NetCoop.Net.ShareDress(Gear.Look(0), LobbyDucks.OwnFace().DataToJson()); }
            view.Vacant = net ? Ui.L("等人联机", "Waiting") : null; view.Legend(Choosing ? LobbyView.Keys.Pick : !room.On ? LobbyView.Keys.Local : !net ? LobbyView.Keys.List : NetCoop.LanRoom.On ? LobbyView.Keys.Lan : LobbyView.Keys.Steam); view.Hint(room.On ? room.Hint() : "");
            if (!started) { if (view.Count(countdown)) AudioManager.Post("UI/click"); } view.Note(Ui.L("存档 ", "Save ") + SavesSystem.CurrentSlot);
            if (net) for (int i = 0; i < 4; i++) { var m = NetCoop.Net.Get(i); view.Set(i, m == null ? default : new LobbyView.Seat { From = m.Me ? LobbyView.Source.Keys : LobbyView.Source.Remote, Who = m, Name = NetCoop.Room.NameOf(m), Ready = m.Ready }); }
            else for (int i = 0; i < 4; i++) { var s = i < seats.Count ? seats[i] : null; view.Set(i, s == null ? default : new LobbyView.Seat { From = s.Keys ? LobbyView.Source.Keys : LobbyView.Source.Pad, Who = s, Name = s.Keys ? Ui.L("键盘鼠标", "Keyboard") : Devices.Label(s.Pad) + Same(s), Ready = s.Ready }); }
            var wait = seats.Select((s, i) => (s, i)).Where(x => !x.s.Ready).Select(x => "P" + (x.i + 1)); if (room.On && Playable) { view.Status(countdown >= 0 || started ? "" : room.Status(out var tone), room.Status(out tone).Length > 0 ? tone : Color.white); }
            else view.Status(NetCoop.Mods.Clash ? NetCoop.Mods.ClashText : !Playable ? Ui.L("这个存档还没到基地，先单人玩过序章", "Reach the base in single player first") : countdown >= 0 || started ? "" : seats.Count == 0 ? "" : seats.Count < 2 ? Ui.L("再来一个人！", "One more player!") : Ui.L("等 ", "Waiting for ") + string.Join(Ui.L("、", ", "), wait), !Playable ? Ui.Amber : Color.white);
            choice.Tick(dt, Choosing); aside = Mathf.MoveTowards(aside, Choosing ? 1 : 0, dt * 4); room.Tick(dt); view.Aside = Mathf.Max(room.Out, aside * aside * (3 - 2 * aside)); view.Tick(dt);
        }
        private string Same(Seat s) { var like = Gamepad.all.Where(g => Devices.Label(g) == Devices.Label(s.Pad)).ToList(); return like.Count > 1 ? " #" + (like.IndexOf(s.Pad) + 1) : ""; }
    }
}
