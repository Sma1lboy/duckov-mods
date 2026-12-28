using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duckov.UI;
using Duckov.UI.Animations;
using ItemStatsSystem;
using Motion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TacticalLootUI
{
    /// <summary>
    /// 出击：选好目的地之后，检查、盖章、读图、进场字幕都在同一张画面上，不换页，不弹窗。
    /// 只是盖在游戏流程上面的画：确认和返回按的是原版的按钮，读图、付钱、存档都是游戏自己在做。分屏时不出现。
    /// </summary>
    internal class Deploy : MonoBehaviour
    {
        private enum Step { Off, Brief, Load, Wait, Go, Title }
        private static Deploy me; private Step step; private float at; private MapSelectionView view; private Button yes, no; private CanvasGroup all, old, pane; private RectTransform root, facts; private Image ground, shade, side, glow, flash; private Spring zoom = new Spring(1, Feel.Soft); private Vector2 cardMin, cardMax; private Rect uvCard, uvFull; private RectTransform slot; private readonly List<GameObject> cells = new List<GameObject>(); private bool wantYes, wantNo, pressed, told; /// <summary>玩家按了「进场」。</summary>
        public static void DropIn() { if (me != null && me.step == Step.Wait) me.pressed = true; }
         private float lastLoad;
        /// <summary>自己有开场镜头和字幕的地图，读图时把它置真，我们就不出入场字幕。用一次自动还原。</summary>
        public static bool Quiet; private RawImage map, duck; private RectTransform mapBox;
        private DuckStage stage; private RenderTexture still; private TextMeshProUGUI cap, title, record, sumCap, sum, status, key, sub; private Body duckBody, titleBody, statusBody, stampBody, keyBody, subBody; private RectTransform go, back; private Page page = new Page(0.035f); private Roll sumRoll; private readonly List<GameObject> made = new List<GameObject>(); private Spring push = new Spring(0, Feel.Soft); private string scene = "", place = ""; private float value; private bool arrived;
        private static readonly FieldInfo fYes = F<MapSelectionView>("btnConfirm"), fNo = F<MapSelectionView>("btnCancel"), fAsk = F<MapSelectionView>("confirmIndicatorFadeGroup"), fName = F<MapSelectionView>("destinationDisplayNameText"), fClick = F<SceneLoader>("pointerClickEventRecevier"), fCost = F<MapSelectionView>("confirmCostDisplay"), fDone = F<SceneLoader>("clicked");
        private static bool Clicked => SceneLoader.Instance != null && fDone != null && (bool)fDone.GetValue(SceneLoader.Instance);
        private static FieldInfo F<T>(string n) => typeof(T).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic);
        /// <summary>给测试看：走到哪一步。</summary>
        public static string State => me == null ? "Off" : me.step.ToString();

        public static void Ensure() { if (me == null && Ui.Font != null) Make(); }
        private static void Make()
        {
            var g = new GameObject("TacticalLootUI_Deploy") { hideFlags = HideFlags.HideAndDontSave }; DontDestroyOnLoad(g); var c = g.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 29000; var s = g.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(2560, 1440); s.matchWidthOrHeight = 1; g.AddComponent<GraphicRaycaster>(); me = g.AddComponent<Deploy>();
            try { me.Build(); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 出击画面没装上，保留原版: " + e); me.enabled = false; me.all.alpha = 0; }
        }

        private void Build()
        {
            all = gameObject.AddComponent<CanvasGroup>(); all.alpha = 0; all.blocksRaycasts = false; root = Ui.Node("root", transform).Fill(); ground = Ui.Img("bg", root, new Color(0.012f, 0.028f, 0.036f)); ground.rectTransform.Fill(); ground.raycastTarget = true;
            mapBox = Ui.Node("map", root).Fill(); map = mapBox.gameObject.AddComponent<RawImage>(); map.raycastTarget = false; shade = Ui.Img("shade", root, new Color(0.008f, 0.022f, 0.03f, 0.8f)); shade.rectTransform.Fill(); side = Ui.Img("side", root, new Color(0.008f, 0.022f, 0.03f, 0.8f), Ui.Edge); side.type = Image.Type.Simple; side.rectTransform.Fill(); side.transform.localScale = new Vector3(-1, 1, 1);
            glow = Ui.Img("glow", root, Ui.Alpha(Ui.Green, 0.2f), Ui.Radial); Mid(glow.rectTransform, -640, -120, 1500, 1500); duck = Ui.Node("duck", root).gameObject.AddComponent<RawImage>(); duck.raycastTarget = false; Mid(duck.rectTransform, -640, -40, 900, 1286); duckBody = Body.Of(duck).From(-140, 0, 0.94f).As(Feel.Soft).Around(0.5f, 0.1f);
            title = Ui.Label("title", root, "", 128, Color.white, TextAlignmentOptions.Left); title.fontStyle = FontStyles.Bold; Left(title.rectTransform, 1190, 176, 1300, 160); titleBody = Body.Of(title).From(110, 0).As(Feel.Pop).Around(0, 0.5f); cap = Ui.Label("cap", root, "", 30, Ui.Text, TextAlignmentOptions.Left); Left(cap.rectTransform, 1196, 132, 900, 44); sub = Ui.Label("sub", root, "", 34, Ui.Text, TextAlignmentOptions.Center); Mid(sub.rectTransform, 0, 318, 1800, 50); subBody = Body.Of(sub).From(0, -40); subBody.Shut();
            facts = Ui.Node("facts", root).Fill(); pane = facts.gameObject.AddComponent<CanvasGroup>(); record = Ui.Label("rec", facts, "", 28, Ui.Text, TextAlignmentOptions.Left); Left(record.rectTransform, 1196, 342, 1260, 44);
            sumCap = Ui.Label("sc", facts, "", 28, Ui.Text, TextAlignmentOptions.Left); Left(sumCap.rectTransform, 1196, 610, 700, 40); sum = Ui.Label("s", facts, "", 104, Color.white, TextAlignmentOptions.Left); sum.fontStyle = FontStyles.Bold; Left(sum.rectTransform, 1190, 642, 900, 124); sumRoll = new Roll(sum, "$ ");
            go = Push(Ui.L("出击", "DEPLOY"), 1196, 1196, 560, Ui.Green, new Color(0.02f, 0.09f, 0.07f), () => { if (step == Step.Brief) wantYes = true; }); back = Push(Ui.L("再准备一下", "Not yet"), 1780, 1196, 330, new Color(0.01f, 0.03f, 0.04f, 0.8f), Ui.Text, () => { if (step == Step.Brief) wantNo = true; }); kit = Push(Ui.L("配装", "Loadout"), 2134, 1196, 298, new Color(0.01f, 0.03f, 0.04f, 0.8f), Ui.Text, () => { if (step == Step.Brief && !SandMap.Market.Kit(entry)) kit.gameObject.SetActive(false); }); kit.gameObject.SetActive(false);
            slot = Ui.Node("slot", facts); slot.name = "Market_Slot_Brief"; Left(slot, 1992, 610, 440, 586); slot.gameObject.SetActive(false); /* 交易行在这里放没解决的提醒和补的按钮 */ page.Add(cap, 70, 0); page.Add(record, 70, 0); page.Add(sumCap, 70, 0); page.Add(sum, 70, 0).Around(0, 0.5f); page.Add(go, 0, -60); page.Add(back, 0, -60); page.Add(kit, 0, -60); page.Add(slot, 70, 0);
            status = Ui.Label("st", root, "", 32, Ui.Dim, TextAlignmentOptions.Center); Mid(status.rectTransform, 0, -668, 1600, 50); statusBody = Body.Of(status).From(0, -30); statusBody.Shut(); key = Ui.Label("key", root, "", 46, Color.white, TextAlignmentOptions.Center); key.fontStyle = FontStyles.Bold; Mid(key.rectTransform, 0, -664, 1600, 70); keyBody = Body.Of(key).From(0, -50, 0.8f); keyBody.Shut();
            var st = Ui.Label("stamp", root, Ui.L("准备就绪", "READY"), 170, Color.white, TextAlignmentOptions.Center); st.fontStyle = FontStyles.Bold; Mid(st.rectTransform, 0, -515, 1600, 210); st.transform.localRotation = Quaternion.Euler(0, 0, 4); stampBody = Body.Of(st).From(0, 0, 2.4f).As(Feel.Quick); stampBody.Shut(); flash = Ui.Img("flash", root, Color.clear); flash.rectTransform.Fill();
        }
        private static void Mid(RectTransform r, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = r.pivot = Vector2.one * 0.5f; r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); }
        /// <summary>横向以画面中线为准，宽屏窄屏都不会跑出去。</summary>
        private static void Left(RectTransform r, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = new Vector2(0.5f, 1); r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x - 1280, -y); r.sizeDelta = new Vector2(w, h); }
        private RectTransform Push(string words, float x, float y, float w, Color c, Color ink, UnityEngine.Events.UnityAction act)
        { var i = Ui.Img("btn", facts, c).Rounded(16); i.raycastTarget = true; Left(i.rectTransform, x, y, w, 108); var b = i.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.navigation = new Navigation { mode = Navigation.Mode.None }; b.onClick.AddListener(act); var lift = Ui.Img("lift", i.transform, new Color(1, 1, 1, 0.16f)).Rounded(16); lift.rectTransform.Fill(); var t = Ui.Label("t", i.transform, words, 40, ink, TextAlignmentOptions.Center); t.fontStyle = FontStyles.Bold; t.rectTransform.Fill(); Press.On(b, lift, 1.02f, 0.95f); i.gameObject.AddComponent<Clicky>(); return i.rectTransform; }

        // ---- 流程 ----
        private void OnEnable() { SceneLoader.onAfterSceneInitialize += Arrive; SceneLoader.onStartedLoadingScene += Home; }
        private void OnDisable() { SceneLoader.onAfterSceneInitialize -= Arrive; SceneLoader.onStartedLoadingScene -= Home; }
        /// <summary>回基地（点「继续」、撤离、阵亡之后）也用这张画面，读完直接进，不用再点一下。</summary>
        private void Home(SceneLoadingContext c)
        {
            try
            {
                if (step != Step.Off || Coop.On || !Pages.On(Pages.Map) || c.sceneName != Duckov.Utilities.GameplayDataSettings.SceneManagement.BaseScene.Name) return; Clear(); Reset(); home = true; arrived = false; To(Step.Load); place = Ui.L("基地", "base"); map.enabled = false;
                walk = MenuScene.Leave(); if (walk != null) { map.texture = walk; map.uvRect = new Rect(0, 0, 1, 1); map.color = Color.white; map.enabled = true; shade.color = side.color = glow.color = Color.clear; statusBody.Show(0.6f); page.Turn(false); pane.alpha = 0; return; } photo = RaidLog.Portrait(); duck.texture = photo; duck.enabled = photo != null; duckBody.Relay(() => Mid(duck.rectTransform, 0, -60, 900, 1286)); glow.rectTransform.anchoredPosition = new Vector2(0, -120); title.alignment = TextAlignmentOptions.Center; titleBody.Around(0.5f, 0.5f); titleBody.Relay(() => Mid(title.rectTransform, 0, 560, 2200, 160)); title.text = Ui.L("回到基地", "Back to base"); pane.alpha = 0; duckBody.From(0, -90, 0.94f); duckBody.Show(); titleBody.Show(0.05f); statusBody.Show(0.2f);
            }
            catch (Exception e) { Debug.LogError("[TacticalLootUI] 回基地画面 " + e); step = Step.Off; }
        }
        private Func<bool> rise; private RectTransform kit; private MapSelectionEntry entry; private Texture walk; private float door = 1; private bool home; private Texture2D photo;
        private void Reset() { foreach (var p in base_) if (p.Key != null) p.Key.color = Ui.Alpha(p.Key.color, p.Value); shade.color = new Color(0.008f, 0.022f, 0.03f, 0.8f); duckBody.Touch(1, 0); push.Set(0); push.To = 0; flash.color = Color.clear; glow.color = Ui.Alpha(Ui.Green, 0.2f); side.color = new Color(0.008f, 0.022f, 0.03f, 0.8f); titleBody.Touch(1, 0); pane.alpha = 1; home = false; soft = false; zoom.Set(1); cardMin = cardMax = Vector2.zero; uvCard = uvFull = map.uvRect; Grow(0); duckBody.From(-140, 0, 0.94f); }
        private void Arrive(SceneLoadingContext _) => arrived = true;
        private void To(Step s) { step = s; at = Time.unscaledTime; }

        private void LateUpdate() { if (rise == null) return; try { if (!rise()) rise = null; } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 抬镜头 " + e.Message); rise = null; } }
        private void Update()
        {
            if (SceneLoader.IsSceneLoading) lastLoad = Time.unscaledTime; float dt = Runner.Delta, t = Time.unscaledTime - at; if (step == Step.Off) { if (all.alpha > 0) { all.alpha = Mathf.MoveTowards(all.alpha, 0, dt * 5); if (all.alpha <= 0) Clear(); } Watch(); return; }
            push.Step(dt); if (step == Step.Brief) Grow(dt); if (walk != null && step == Step.Load) door = MenuScene.I != null ? 1 : door + Mathf.Min(dt, 0.05f) * 0.014f; mapBox.localScale = walk != null ? Vector3.one * door : Vector3.one * (1.04f + 0.03f * Mathf.Sin(Time.unscaledTime * 0.12f) + 0.1f * push.X); if (flash.color.a > 0) flash.color = Ui.Alpha(flash.color, Mathf.MoveTowards(flash.color.a, 0, dt * 2.4f));
            if (step != Step.Title && step != Step.Go) all.alpha = Mathf.MoveTowards(all.alpha, 1, dt * 7);
            switch (step)
            {
                case Step.Brief:
                    var pad = Gamepad.current; var kb = Keyboard.current; if (t > 0.35f) { if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) || pad != null && pad.buttonSouth.wasPressedThisFrame) wantYes = true; else if (kb != null && kb.escapeKey.wasPressedThisFrame || pad != null && pad.buttonEast.wasPressedThisFrame) wantNo = true; }
                    if (wantYes && t > 0.3f && yes.gameObject.activeSelf) { wantYes = false; yes.onClick.Invoke(); break; } if (wantNo && yes.gameObject.activeSelf) { wantNo = false; no.onClick.Invoke(); }
                    if (view == null || !view.open) { Cancel(); break; } if (Asking(view)) break; Cancel(); break; // 原版把确认框收了，说明退回去了
                case Step.Load:
                    status.text = Ui.L("正在前往 ", "Heading to ") + place + Dots(); if (home && arrived) { To(Step.Title); if (walk == null) { Words(); subBody.Show(0.15f); } else { title.text = ""; rise = Coop.On ? null : MenuScene.Rise(); } statusBody.Hide(); duckBody.Hide(); break; } if (!SceneLoader.IsSceneLoading) { if (t > 6 && Time.unscaledTime - lastLoad > 25) Cancel(); break; } // 场景读完之后，关卡自己还要初始化几秒
                    if (home) { if (Ready()) SceneLoader.Instance.NotifyPointerClick(null); if (t > 90) Cancel(); break; } if (Ready()) { To(Step.Wait); statusBody.Hide(); key.text = Ui.L("按任意键，进场", "Press any key to drop in"); keyBody.Show(0.05f); UiSound.Play("target", 1.2f); } break;
                case Step.Wait:
                    key.alpha = Calm.On ? 1 : 0.72f + 0.28f * Mathf.Cos(t * 3.4f); if (AnyKey()) pressed = true; if (!pressed && !arrived) { if (Clicked && !told) { told = true; Debug.Log("[TacticalLootUI] 出击：读图器说已经点过，但没有按键"); } break; } To(Step.Go); keyBody.Hide(); stampBody.Hide(); push.To = 3f; flash.color = new Color(0.8f, 1, 0.94f, 0.42f); UiSound.Play("launch"); duckBody.Touch(1.1f, 0); titleBody.Touch(1.06f, 0); break;
                case Step.Go:
                    shade.color = Ui.Alpha(shade.color, Mathf.MoveTowards(shade.color.a, 0.5f, dt * 0.5f)); glow.color = Ui.Alpha(glow.color, Mathf.MoveTowards(glow.color.a, 0.12f, dt * 0.3f)); if (!arrived && Ready() && SceneLoader.IsSceneLoading) SceneLoader.Instance.NotifyPointerClick(null); /* 按早了会被读图器清掉，所以等它收下为止 */ if (arrived) { To(Step.Title); duckBody.From(0, 0, 1.4f); duckBody.Hide(); if (Quiet) { Quiet = false; title.text = ""; } else { UiSound.Play("arrive"); Words(); subBody.Show(0.15f); } } else if (t > 60) Cancel(); break;
                case Step.Title:
                    // 底图让开，字留在画面中间，游戏已经能操作了
                    float open = walk != null ? Mathf.Clamp01((t - 0.05f) / 0.4f) : Mathf.Clamp01((t - 0.55f) / 0.7f); if (walk != null && rise == null) mapBox.localScale = Vector3.one * (door * (1 + 1.5f * t * t)); /* 拿不到镜头时：直接穿过门 */ Ground(1 - open); bool busy = View.ActiveView != null; /* 一打开别的页面，字马上让开 */ if (busy || t > (home ? 1.9f : 3.1f)) { all.alpha = Mathf.MoveTowards(all.alpha, 0, dt * (busy ? 12 : 2.6f)); if (all.alpha <= 0) { step = Step.Off; Clear(); } } break;
            }
        }
        private void Ground(float a) { a = a * a * (3 - 2 * a); foreach (Transform c in root) { if (c == title.transform || c == sub.transform || walk != null && (c == shade.transform || c == side.transform || c == glow.transform)) continue; var g = c.GetComponent<Graphic>(); if (g == null) continue; if (!base_.TryGetValue(g, out float full)) base_[g] = full = g.color.a; g.color = Ui.Alpha(g.color, full * a); } }
        private readonly Dictionary<Graphic, float> base_ = new Dictionary<Graphic, float>();
        private static string Dots() => new string('·', 1 + (int)(Time.unscaledTime * 2.5f) % 3);
        private static bool Ready() { var r = SceneLoader.Instance != null ? fClick?.GetValue(SceneLoader.Instance) as Component : null; return r != null && r.gameObject.activeSelf; }
        private static bool AnyKey() { var k = Keyboard.current; var p = Gamepad.current; var m = Mouse.current; return k != null && k.anyKey.wasPressedThisFrame || m != null && m.leftButton.wasPressedThisFrame || p != null && (p.buttonSouth.wasPressedThisFrame || p.startButton.wasPressedThisFrame); }
        private static bool Asking(MapSelectionView v) => fAsk?.GetValue(v) is FadeGroup f && f != null && (f.IsShown || f.IsShowingInProgress);

        private void Watch()
        {
            if (!(View.ActiveView is MapSelectionView v) || Coop.On || !Pages.On(Pages.Map)) return; if (!Asking(v)) return; view = v; yes = fYes?.GetValue(v) as Button; no = fNo?.GetValue(v) as Button; if (yes == null || no == null) { enabled = false; return; }
            if (!hooked.Contains(yes)) { hooked.Add(yes); yes.onClick.AddListener(Confirmed); } // 原版还没准备好收「确认」时，先记下玩家点了哪个
            var ask = (FadeGroup)fAsk.GetValue(v); old = ask.GetComponent<CanvasGroup>(); ask.transform.localScale = Vector3.zero; /* 原版那条「即将前往」不露面 */ try { Brief(v); } catch (Exception e) { Debug.LogError("[TacticalLootUI] 出击画面 " + e); enabled = false; all.alpha = 0; all.blocksRaycasts = false; }
        }
        private readonly HashSet<Button> hooked = new HashSet<Button>();
        private void Confirmed()
        {
            if (step != Step.Brief) return; To(Step.Load); all.blocksRaycasts = false; arrived = pressed = told = false; if (SceneLoader.Instance != null) fDone?.SetValue(SceneLoader.Instance, false); /* 上次读图留下的「点过了」要清掉 */ zoom.Set(1); Grow(0); page.Turn(false); foreach (var g in made) if (g != null) { var b = g.GetComponent<Body>(); if (b != null) b.Hide(); } Freeze(); stampBody.Show(0.1f); flash.color = new Color(0.12f, 0.88f, 0.56f, 0.3f); push.To = 1; glow.color = Ui.Alpha(Ui.Green, 0.3f);
            // 标题和角色收到正中，读图时只剩这两样
            duckBody.Relay(() => Mid(duck.rectTransform, 0, 40, 700, 1000)); duckBody.Bump(0.16f); shade.color = Ui.Alpha(shade.color, 0.66f); glow.rectTransform.anchoredPosition = new Vector2(0, -120); title.alignment = TextAlignmentOptions.Center; titleBody.Around(0.5f, 0.5f); titleBody.Relay(() => Mid(title.rectTransform, 0, 560, 2200, 160)); titleBody.Bump(0.08f); statusBody.Show(0.35f);
        }
        private void Cancel() { MapSkin.Step(view, false); step = Step.Off; all.blocksRaycasts = false; page.Turn(false); push.To = 0; UiSound.Play("close"); }

        /// <summary>角色定格成一张图：换场景时舞台和模型都会没，画面不能断。</summary>
        private void Freeze() { if (!(duck.texture is RenderTexture rt)) return; still = new RenderTexture(rt.width, rt.height, 0, RenderTextureFormat.ARGB32); Graphics.Blit(rt, still); duck.texture = still; if (stage != null) Destroy(stage.gameObject); stage = null; }
        private void Clear() { slot.gameObject.SetActive(false); cells.Clear(); all.alpha = 0; all.blocksRaycasts = false; foreach (var g in made) if (g != null) Destroy(g); made.Clear(); duck.texture = null; duck.enabled = false; map.texture = null; if (walk != null) { MenuScene.Done(walk); walk = null; } if (photo != null) Destroy(photo); photo = null; if (stage != null) Destroy(stage.gameObject); stage = null; if (still != null) { still.Release(); Destroy(still); still = null; } foreach (var b in new[] { stampBody, keyBody, statusBody, subBody, duckBody, titleBody }) b.Shut(); page.Reset(); }

        // ---- 出击前检查 ----
        private void Brief(MapSelectionView v)
        {
            Clear(); Reset(); To(Step.Brief); all.blocksRaycasts = true; all.alpha = 1; wantYes = wantNo = false;
            place = (fName?.GetValue(v) as TextMeshProUGUI)?.text ?? ""; entry = v.GetComponentsInChildren<MapSelectionEntry>(true).FirstOrDefault(e => SceneInfoCollection.GetSceneInfo(e.SceneID)?.DisplayName == place); scene = entry != null ? entry.SceneID : ""; var face = entry != null ? entry.GetComponent<Image>() : null; bool known = MapSkin.Source(entry, out var pic, out var part); if (!known) pic = entry == null ? null : entry.FullScreenImage != null ? entry.FullScreenImage : face != null ? face.sprite : null; map.enabled = pic != null; if (pic != null) { map.texture = pic.texture; Cover(pic); } From(entry, face, known, part);
            duckBody.Relay(() => Mid(duck.rectTransform, -640, -40, 900, 1286)); glow.rectTransform.anchoredPosition = new Vector2(-640, -120); titleBody.Relay(() => Left(title.rectTransform, 1190, 176, 1300, 160)); titleBody.Around(0, 0.5f); title.alignment = TextAlignmentOptions.Left; title.text = place; cap.text = Ui.L("目的地", "Destination");
            stage = new GameObject("TacticalLootUI_Deploy_Stage").AddComponent<DuckStage>(); stage.Zoom = 1.1f; stage.Drop = 0.05f; duck.texture = stage.Setup(1050, 1500); var who = CharacterMainControl.Main; if (who != null) stage.Copy(who); duck.enabled = true;
            value = RaidLog.Carried(); sumCap.text = Ui.L("带进去的总价值", "Value at risk"); sumRoll.Set(0); sumRoll.To(value, 0.7f); slot.gameObject.SetActive(true); kit.gameObject.SetActive(SandMap.Market.Can); History(); Checks(who, false); MapSkin.Step(v, true); duckBody.Show(0.2f); titleBody.Show(0.22f); page.Turn(true, 0.24f); UiSound.Play("open");
        }
        /// <summary>地图从玩家点的那张卡片长到整屏，别的东西跟着它浮出来。</summary>
        private void From(MapSelectionEntry e, Image face, bool known, Rect part)
        {
            uvFull = map.uvRect; zoom.Set(1); soft = SandMap.Of(e) != null && !Calm.On; if (soft) { cardMin = cardMax = Vector2.zero; uvCard = uvFull; zoom.X = 0; zoom.V = 0; zoom.To = 1; Grow(0); return; } /* 沙盘上没有卡片可长，镜头推进去的同时淡进来 */ if (e == null || face == null || face.sprite == null || Calm.On) { Grow(0); return; } var c = e.GetComponentInParent<Canvas>().rootCanvas; var cam = c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera; var q = new Vector3[4]; ((RectTransform)e.transform).GetWorldCorners(q); Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, q[0]), b = RectTransformUtility.WorldToScreenPoint(cam, q[2]); var full = ((RectTransform)transform).rect.size; float px = full.y / Screen.height;
            cardMin = a * px; cardMax = b * px - full; var u = face.sprite.textureRect; var tex = face.sprite.texture; uvCard = known ? part : new Rect(u.x / tex.width, u.y / tex.height, u.width / tex.width, u.height / tex.height); zoom.X = 0; zoom.V = 0; zoom.To = 1; Grow(0);
        }
        private void Grow(float dt)
        {
            zoom.Step(dt); float z = zoom.X, k = Mathf.Clamp01(z); if (z >= 0.999f && zoom.Still(0.001f)) { zoom.Set(1); z = k = 1; } mapBox.offsetMin = Vector2.LerpUnclamped(cardMin, Vector2.zero, z); mapBox.offsetMax = Vector2.LerpUnclamped(cardMax, Vector2.zero, z);
            map.uvRect = new Rect(Mathf.Lerp(uvCard.x, uvFull.x, k), Mathf.Lerp(uvCard.y, uvFull.y, k), Mathf.Lerp(uvCard.width, uvFull.width, k), Mathf.Lerp(uvCard.height, uvFull.height, k)); ground.color = Ui.Alpha(ground.color, k); shade.color = Ui.Alpha(shade.color, 0.8f * k); side.color = Ui.Alpha(side.color, 0.8f * k); glow.color = Ui.Alpha(glow.color, 0.2f * k); if (soft) map.color = new Color(1, 1, 1, k);
        }
        private bool soft;
        private void Cover(Sprite s) { var u = s.textureRect; var tex = s.texture; float w = u.width, h = u.height, want = ((RectTransform)transform).rect.width / Mathf.Max(1, ((RectTransform)transform).rect.height), have = w / h, cw = have > want ? h * want : w, ch = have > want ? h : w / want; map.uvRect = new Rect((u.x + (w - cw) / 2) / tex.width, (u.y + (h - ch) / 2) / tex.height, cw / tex.width, ch / tex.height); map.color = Color.white; }

        /// <summary>你在这张图的战绩，全部来自自己打过的局。没来过就直说。</summary>
        private void History()
        {
            var past = RaidLog.Past(scene); int n = past.Count, outs = past.Count(r => !r.dead); if (n == 0) { record.text = Ui.L("第一次来，还没有战绩", "First time here"); return; }
            record.text = Ui.L($"来过 {n} 次，撤出 {outs} 次　　最多一次带出 ", $"{n} raids, {outs} extracted    best haul ") + $"<color=#1FE08F>$ {past.Where(r => !r.dead).Select(r => r.value).DefaultIfEmpty(0).Max():N0}</color>";
            var finds = past.SelectMany(RaidLog.Finds).GroupBy(f => f.type).Select(g => (type: g.Key, value: g.Max(f => f.value), n: g.Count())).OrderByDescending(f => f.value).Take(6).ToList(); if (finds.Count == 0) return;
            var c = Ui.Label("fc", facts, Ui.L("在这里带出过的好东西", "Best things you brought out"), 26, Ui.Dim, TextAlignmentOptions.Left); Left(c.rectTransform, 1196, 404, 700, 36); Enter(c, 0.14f);
            for (int i = 0; i < finds.Count; i++) { var m = ItemAssetsCollection.GetMetaData(finds[i].type); var pf = ItemAssetsCollection.GetPrefab(finds[i].type); var tone = Ui.OfRarity(Ui.RarityOf(pf)); var b = Ui.Img("f" + i, facts, new Color(0.03f, 0.06f, 0.07f, 0.8f)).Rounded(); Left(b.rectTransform, 1196 + i * 136, 448, 124, 124); Ui.Img("t", b.transform, Ui.Alpha(tone, 0.6f), Ui.Down).rectTransform.Fill(); var ic = Ui.Img("i", b.transform, Color.white, m.icon); ic.preserveAspect = true; ic.rectTransform.Fill(14, 14, 14, 14); Enter(b, 0.16f + i * 0.03f); }
        }
        /// <summary>带了什么、缺什么。缺的说人话，用琥珀色；够的不啰嗦。</summary>
        /// <summary>交易行帮玩家补完东西后会叫这个：总价值接着滚，六个小格当场换成新的。</summary>
        private void Market_Changed() { if (step != Step.Brief) return; value = RaidLog.Carried(); sumRoll.To(value, 0.5f); foreach (var c in cells) if (c != null) { made.Remove(c); c.SetActive(false); Destroy(c); } cells.Clear(); Checks(CharacterMainControl.Main, true); }
        private void Checks(CharacterMainControl who, bool again)
        {
            if (who == null || who.CharacterItem == null) return; var bag = new List<Item>(); void Dig(Inventory v) { if (v != null) foreach (var i in v) if (i != null) { bag.Add(i); if (i.Inventory != null) Dig(i.Inventory); } } Dig(who.CharacterItem.Inventory); foreach (var s in who.CharacterItem.Slots) if (s != null && s.Content != null) bag.Add(s.Content);
            var gun = new[] { who.PrimWeaponSlot(), who.SecWeaponSlot() }.Where(s => s != null && s.Content != null).Select(s => s.Content).FirstOrDefault(); var rows = new List<(string cap, string text, bool bad)>();
            if (gun == null) rows.Add((Ui.L("武器", "Weapon"), Ui.L("没带枪", "None"), true)); else { string cal = gun.Constants != null ? gun.Constants.GetString("Caliber") : ""; int spare = bag.Where(i => i.Tags.Contains("Bullet") && i.Constants != null && i.Constants.GetString("Caliber") == cal).Sum(i => i.StackCount); rows.Add((Ui.L("武器", "Weapon"), gun.DisplayName, false)); rows.Add((Ui.L("备弹", "Spare ammo"), spare == 0 ? Ui.L("一发都没有", "None") : spare + Ui.L(" 发", ""), spare < 60)); }
            var head = who.GetHelmatItem(); var vest = who.GetArmorItem(); string Plate(Item i) => i == null ? "" : Ui.L($"{Armors.Level(i)} 级", $"Lv.{Armors.Level(i)}") + (i.UseDurability && i.MaxDurability > 0 && i.Durability < i.MaxDurability * 0.6f ? Ui.L($"，剩 {i.Durability / i.MaxDurability * 100:0}%", $", {i.Durability / i.MaxDurability * 100:0}%") : "");
            rows.Add((Ui.L("头盔 / 护甲", "Helmet / armor"), (head == null ? Ui.L("没戴", "none") : Plate(head)) + " / " + (vest == null ? Ui.L("没穿", "none") : Plate(vest)), head == null || vest == null)); int heal = bag.Count(i => i.Tags.Any(x => x != null && x.name == "Healing")); rows.Add((Ui.L("药品", "Medicine"), heal == 0 ? Ui.L("没带药", "None") : heal + Ui.L(" 件", ""), heal == 0));
            float eat = who.MaxEnergy > 0 ? who.CurrentEnergy / who.MaxEnergy : 1, drink = who.MaxWater > 0 ? who.CurrentWater / who.MaxWater : 1; rows.Add((Ui.L("饱食 / 水分", "Food / water"), $"{eat * 100:0}% / {drink * 100:0}%", eat < 0.4f || drink < 0.4f)); float kg = who.CharacterItem.TotalWeight, max = who.MaxWeight; rows.Add((Ui.L("负重", "Weight"), $"{kg:0.0} / {max:0} kg", max > 0 && kg > max * 0.7f));
            for (int i = 0; i < Mathf.Min(6, rows.Count); i++) { var b = Ui.Img("c" + i, facts, rows[i].bad ? Ui.Alpha(Ui.Amber, 0.09f) : new Color(0.01f, 0.03f, 0.04f, 0.72f)).Rounded(14); Left(b.rectTransform, 1196 + i % 3 * 260, 800 + i / 3 * 132, 248, 118); cells.Add(b.gameObject); Ui.Label("c", b.transform, rows[i].cap, 24, Ui.Dim).rectTransform.At(20, 16, 214, 32); var t = Ui.Label("t", b.transform, rows[i].text, 32, rows[i].bad ? Ui.Amber : Color.white, TextAlignmentOptions.Left); t.fontStyle = FontStyles.Bold; t.enableAutoSizing = true; t.fontSizeMin = 20; t.fontSizeMax = 32; t.overflowMode = TextOverflowModes.Ellipsis; t.rectTransform.At(20, 52, 214, 46); if (again) made.Add(b.gameObject); else Enter(b, 0.2f + i * 0.035f); } if (again) return;
            var cost = (fCost?.GetValue(view) as Component); if (cost != null && cost.gameObject.activeSelf) { var l = Ui.Label("cost", facts, Ui.L("这一趟要付路费，出击时扣", "This trip has a fee, paid on deploy"), 26, Ui.Amber, TextAlignmentOptions.Left); Left(l.rectTransform, 1196, 1090, 900, 40); Enter(l, 0.4f); }
        }
        private void Enter(Component c, float delay) { made.Add(c.gameObject); var b = Body.Of(c).From(60, 0); b.Shut(); b.Show(delay + 0.18f); }

        /// <summary>进场字幕：地点、第几天几点、天气。</summary>
        private void Words() { string when = ""; try { when = Ui.L($"第 {GameClock.Day} 天　{GameClock.Hour:00}:{GameClock.Minut:00}", $"Day {GameClock.Day}   {GameClock.Hour:00}:{GameClock.Minut:00}"); } catch (Exception e) { Debug.LogWarning("[TacticalLootUI] 时间 " + e.Message); } sub.text = home ? when : when + Ui.L("　　身上 ", "     carrying ") + $"$ {value:N0}"; titleBody.Relay(() => Mid(title.rectTransform, 0, 430, 2200, 180)); titleBody.Touch(1, 0); }
    }

    /// <summary>我们自己画的按钮，悬停和点击也要有声音。</summary>
    internal class Clicky : MonoBehaviour, IPointerEnterHandler, IPointerDownHandler { public void OnPointerEnter(PointerEventData e) => UiSound.Play("hover"); public void OnPointerDown(PointerEventData e) => UiSound.Play("press"); }

    /// <summary>本地多人有没有在玩。没装那个模组就是没有。</summary>
    internal static class Coop { private static FieldInfo f; private static bool looked; public static bool On { get { if (!looked) { looked = true; foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { var g = a.GetType("LocalCoop.Coop", false)?.GetField("Active", BindingFlags.Public | BindingFlags.Static); if (g != null) { f = g; break; } } /* 认类型不认程序集名：那个模组以后叫 Coop */ } return f != null && (bool)f.GetValue(null); } } }
}
