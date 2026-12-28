using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.UI;
using ItemStatsSystem;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Trophy
{
    /// <summary>能凑近看的一样东西。</summary>
    internal abstract class Exhibit
    {
        /// <summary>在屋里的位置；人站在哪儿算走到它跟前；镜头离多远。</summary>
        public Vector3 At; public float Stand, Until = 99, Reach = 0.9f, Far = 3; public virtual string Title => ""; public virtual string Note => ""; public virtual string Act => ""; public virtual string Turn => ""; public virtual Color Tone => Ui.Text;
        public virtual void Come(float x) { } public virtual bool Slim => false; public virtual string Other => ""; public virtual string More => ""; public virtual void Swap() { } public virtual void Use() { } public virtual void Next(int way) { } public virtual void Tick(float dt, float near) { } public virtual void Drop() { }
    }

    /// <summary>
    /// 收藏室：在地图外搭一间屋子，人走进去逛。站定在一件东西跟前，镜头推过去；一走动就退回来。
    /// 物品只读。会用到背包、开枪的按键在这里全部关掉，出去时原样还回来。
    /// </summary>
    internal sealed partial class Room : MonoBehaviour
    {
        public static Room Now; private static readonly Vector3 Far = new Vector3(600, -3000, 0); private const float Tilt = 11, Away = 16; /// <summary>枪墙一半多宽、屋子左右各到哪里。枪多了屋子跟着加长。</summary>
        private float half = 7.5f; private float Lft => half + 7.4f; private float Rgt => half + 11.8f;
        private static readonly HashSet<string> Keep = new HashSet<string> { "MoveAxis", "Point", "Click", "RightClick", "MiddleClick", "TrackedDevicePosition", "TrackedDeviceOrientation", "Run", "Dash", "StopAction", "MousePos", "MouseDelta", "UI_Confirm", "UI_Cancel", "UI_Navigate", "Quack" };
        private CharacterMainControl duck; private Item held; private Vector3 from; private Quaternion turn; private readonly List<InputAction> muted = new List<InputAction>(); private readonly List<Exhibit> things = new List<Exhibit>(); private bool on, leaving, restored;

        private static bool Together { get { foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) foreach (var n in new[] { "LocalCoop.Coop", "NetCoop.Net" }) { var t = a.GetType(n); if (t == null) continue; var all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic; var v = t.GetField("Active", all)?.GetValue(null) ?? t.GetProperty("Active", all)?.GetValue(null); if (v is bool b && b) return true; } return false; } }
        public static async UniTask Go()
        {
            if (Now != null || LevelManager.Instance == null || !LevelManager.Instance.IsBaseLevel || CharacterMainControl.Main == null) return; if (Together) { NotificationText.Push(Ui.L("收藏室暂时只能一个人逛", "The trophy room is single-player for now")); return; }
            var r = Now = new GameObject("Trophy_Room").AddComponent<Room>(); r.enabled = false; try { await r.Enter(); } catch (Exception e) { Debug.LogError("[Trophy] 收藏室进不去: " + e); if (r != null) r.Shut(); }
        }

        // ---- 进和出 ----
        private async UniTask Enter()
        {
            duck = CharacterMainControl.Main; from = duck.transform.position; held = duck.CurrentHoldItemAgent != null ? duck.CurrentHoldItemAgent.Item : null; Curtain(); await Dark(1); if (this == null) return; if (View.ActiveView != null) View.ActiveView.Close(); Log.Open();
            foreach (var a in GameManager.MainPlayerInput.actions) if (a.enabled && !Keep.Contains(a.name)) { a.Disable(); muted.Add(a); } GameCamera.OnCameraPosUpdate += Aim; UIInputManager.OnCancelEarly += Back; SceneLoader.onStartedLoadingScene += Loading;
            duck.agentHolder.ChangeHoldItem(null); Plan(); Build(); await UniTask.Yield(); if (this == null) return; Fill(); HUDManager.RegisterHideToken(this); duck.SetPosition(Put(0, -1.9f)); Hud(); Air.Enter(); on = true; enabled = true; Snap(); await UniTask.Delay(250, true); if (this != null) await Dark(0);
        }
        private void Loading(SceneLoadingContext _) => Shut();
        private void Back(UIInputEventData e) { if (!on || e.Used) return; e.Use(); Leave().Forget(); }
        /// <summary>出去以后接着做一件事，比如打开交易行。</summary>
        public void Out(Action then) => Leave(then).Forget(); private UniTask Leave() => Leave(null);
        private async UniTask Leave(Action then) { if (leaving) return; leaving = true; AudioManager.Post("UI/click"); await Dark(1); if (this == null) return; Restore(); Snap(); await UniTask.Delay(120, true); if (this == null) return; try { then?.Invoke(); } catch (Exception e) { Debug.LogError("[Trophy] " + e); } await Dark(0); if (this != null) Destroy(gameObject); }
        /// <summary>马上关掉，不等黑场。换地图、停用模组时用。</summary>
        public void Shut() { Restore(); Destroy(gameObject); }
        private void Restore()
        {
            if (restored) return; restored = true; on = false; GameCamera.OnCameraPosUpdate -= Aim; UIInputManager.OnCancelEarly -= Back; SceneLoader.onStartedLoadingScene -= Loading; foreach (var a in muted) a.Enable(); muted.Clear(); HUDManager.UnregisterHideToken(this); Hide(false); Arm(true); Empty(); Air.Leave();
            if (duck != null && from != default) { try { if (held != null && !held.IsBeingDestroyed && held.GetRoot() == duck.CharacterItem) duck.agentHolder.ChangeHoldItem(held); } finally { duck.SetPosition(from); } }
            foreach (var t in things) t.Drop(); things.Clear(); if (hud != null) Destroy(hud.gameObject); if (land != null) Destroy(land.gameObject); foreach (var m in pots.Values) Destroy(m); pots.Clear(); Wipe(); if (paint != null) Destroy(paint); if (air != null) Destroy(air);
        }
        private void OnDestroy() { Restore(); if (curtain != null) Destroy(curtain.transform.root.gameObject); if (Now == this) Now = null; }
        private Image curtain; private void Curtain() { var c = Sheet("curtain", 32000); curtain = Ui.Img("black", c, Color.clear); curtain.rectTransform.Fill(); }
        private async UniTask Dark(float to) { while (curtain != null && Mathf.Abs(curtain.color.a - to) > 0.001f) { curtain.color = new Color(0, 0, 0, Mathf.MoveTowards(curtain.color.a, to, Mathf.Min(Time.unscaledDeltaTime, 0.05f) * 5)); await UniTask.Yield(); } }
        private static Transform Sheet(string name, int order) { var g = new GameObject("Trophy_" + name, typeof(Canvas), typeof(CanvasScaler)); var c = g.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order; var s = g.GetComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080); s.matchWidthOrHeight = 1; return g.transform; }

        // ---- 镜头：放低，平着看墙；凑近时推到东西跟前 ----
        private Spring near = new Spring(0, 1.15f, 0.98f), fx = new Spring(0, 1.5f, 0.98f), fy = new Spring(1.6f, 1.5f, 0.98f), fz = new Spring(5, 1.5f, 0.98f), away = new Spring(3, 1.5f, 0.98f); private Exhibit seen; private float still; private Spring proud = new Spring(0, 1.1f, 0.98f); /* 刚换上时抬高凑近，越过长桌看人手里的枪和墙上的空挂钩 */ private bool hush; /* 刚换上：镜头退回来看人，走动以后才再凑近 */ private Vector3 was; private (float p, float d) arm; private bool armed;
        private static readonly MethodInfo Bend = typeof(CameraArm).GetMethod("UpdateArm", BindingFlags.Instance | BindingFlags.NonPublic);
        private void Aim(GameCamera c, CharacterMainControl who)
        {
            if (restored || who != duck || duck == null || Mathf.Abs(duck.transform.position.y - Far.y) > 50) return; var me = land.InverseTransformPoint(duck.transform.position); float k = Mathf.Clamp01(near.X);
            var wide = new Vector3(Mathf.Clamp(me.x, -Lft + 4.4f, Rgt - 4.4f), 1.7f, Mathf.Lerp(me.z, 2.5f, 0.6f)); float h = Mathf.Clamp01(proud.X); wide = Vector3.Lerp(wide, new Vector3(me.x, 2.0f, me.z), h); c.transform.position = land.TransformPoint(Vector3.Lerp(wide, new Vector3(fx.X, fy.X, fz.X), k)); var a = c.mianCameraArm; if (!armed) { armed = true; arm = (a.pitch, a.distance); } a.pitch = Mathf.Lerp(Mathf.Lerp(Tilt, 28, h), 3, k); a.distance = Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Lerp(Away, 11.5f, h)), Mathf.Log(Mathf.Max(1, away.X)), k)); Bend?.Invoke(a, null); Hide(k > 0.45f);
        }
        private void Arm(bool back) { var c = GameCamera.Instance; if (!armed || c == null) return; armed = false; c.mianCameraArm.pitch = arm.p; c.mianCameraArm.distance = arm.d; Bend?.Invoke(c.mianCameraArm, null); }
        private void Snap() { var c = GameCamera.Instance; if (c != null) c.ForceSyncPos(); }
        /// <summary>镜头推到人前面去了，人就不画，免得挡住。</summary>
        private bool hidden; private readonly List<Renderer> skin = new List<Renderer>(); private void Hide(bool yes) { if (yes == hidden) return; hidden = yes; if (yes) { skin.Clear(); if (duck != null) skin.AddRange(duck.GetComponentsInChildren<Renderer>(true)); } foreach (var r in skin) if (r != null) r.forceRenderingOff = yes; }

        private void Update()
        {
            if (!on) return; if (duck == null || duck.Health.IsDead) { Shut(); return; } float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); var at = duck.transform.position; if (at.y < Far.y - 4) duck.SetPosition(Put(0, -1.9f)); var me = land.InverseTransformPoint(at); if ((at - was).sqrMagnitude > 0.12f * 0.12f) { was = at; still = 0; } else still += dt; // 站着也会微微抖，离开原地一小步才算走
            var best = things.Where(t => me.z > t.Stand && me.z < t.Until && Mathf.Abs(me.x - t.At.x) < t.Reach).OrderBy(t => Mathf.Abs(me.x - t.At.x)).FirstOrDefault(); if (still == 0) hush = false; bool want = best != null && still > 0.18f && !leaving && !hush; if (want && near.To == 0) { best.Come(me.x); if (best == seen) Words(); } if (want && best != seen) { seen = best; if (near.X < 0.05f) { fx.Set(best.At.x); fy.Set(best.At.y); fz.Set(best.At.z); away.Set(best.Far); } Words(); }
            near.To = want ? 1 : 0; if (seen != null) { fx.To = seen.At.x; fy.To = seen.At.y; fz.To = seen.At.z; away.To = seen.Far; } near.Step(dt); proud.To = hush ? 1 : 0; proud.Step(dt); fx.Step(dt); fy.Step(dt); fz.Step(dt); away.Step(dt); if (!want && near.X < 0.02f) seen = null; foreach (var t in things) t.Tick(dt, t == seen ? Mathf.Clamp01(near.X) : 0);
            if (want && !GameManager.Paused) { var k = Keyboard.current; var g = Gamepad.current; if (k != null && k.fKey.wasPressedThisFrame || g != null && g.buttonWest.wasPressedThisFrame) { if (seen.Act != "") { seen.Use(); AudioManager.Post("UI/click"); Words(); Body.Of(card).Bump(0.06f); near.To = hush ? 0 : 1; } } int way = (k != null && k.eKey.wasPressedThisFrame || g != null && g.rightShoulder.wasPressedThisFrame ? 1 : 0) - (k != null && k.qKey.wasPressedThisFrame || g != null && g.leftShoulder.wasPressedThisFrame ? 1 : 0); if (way != 0 && seen.Turn != "") { seen.Next(way); AudioManager.Post("UI/hover"); Words(); } }
            if (want && !GameManager.Paused && seen.Other != "" && (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame || Gamepad.current != null && Gamepad.current.dpad.up.wasPressedThisFrame)) { seen.Swap(); AudioManager.Post("UI/click"); Words(); } if (Gamepad.current != null && Gamepad.current.selectButton.wasPressedThisFrame) Leave().Forget(); face.alpha = Mathf.MoveTowards(face.alpha, want && near.X > 0.5f ? 1 : 0, dt * 6); help.alpha = Mathf.MoveTowards(help.alpha, near.To > 0 ? 0 : 0.85f, dt * 4); Rolls(me, dt); Shine(); Air.Tick(dt, leaving);
        }

        // ---- 屏幕上只有一块小牌子和一行提示 ----
        private Transform hud; public Transform Screen => hud; public float Scale => hud.GetComponent<Canvas>().scaleFactor; public bool OnRug(Vector3 at) { var p = land.InverseTransformPoint(at); return Mathf.Abs(p.x) < 4.8f && p.z > -0.7f && p.z < 2.9f; }
        private RectTransform card; private CanvasGroup face; private TextMeshProUGUI title, note, keys, help;
        private void Hud()
        {
            hud = Sheet("hud", 40); var g = Ui.Glass("card", hud, 0.5f, 20); card = g.rectTransform; card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0); card.anchoredPosition = new Vector2(0, 46); card.sizeDelta = new Vector2(620, 132); face = card.gameObject.AddComponent<CanvasGroup>(); face.alpha = 0;
            title = Ui.Label("t", card, "", 32, Ui.Text, TextAlignmentOptions.Center); title.fontStyle = FontStyles.Bold; title.rectTransform.At(20, 14, 580, 44); note = Ui.Label("n", card, "", 21, Ui.Dim, TextAlignmentOptions.Center); note.rectTransform.At(20, 56, 580, 30); keys = Ui.Label("k", card, "", 20, Ui.Text, TextAlignmentOptions.Center); keys.rectTransform.At(20, 90, 580, 30);
            help = Ui.Label("h", hud, Ui.L("走到东西跟前站住，就能凑近看　　Esc 出去", "Stand still in front of something to look closer      Esc to leave"), 20, Ui.Dim, TextAlignmentOptions.Center); var r = help.rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0); r.anchoredPosition = new Vector2(0, 40); r.sizeDelta = new Vector2(1200, 30); help.outlineWidth = 0;
        }
        private void Words()
        {
            if (seen == null || title == null) return; bool pad = Gamepad.current != null && (Keyboard.current == null || Gamepad.current.lastUpdateTime > Keyboard.current.lastUpdateTime); title.text = seen.Title; title.color = seen.Tone; note.text = seen.Note; var l = new List<string>(); if (seen.Act != "") l.Add((pad ? "X " : "F ") + seen.Act); if (seen.Turn != "") l.Add((pad ? "LB / RB " : "Q / E ") + seen.Turn); if (seen.Other != "") l.Add((pad ? "↑ " : "R ") + seen.Other); if (seen.More != "") l.Add(pad ? Ui.L("Y 去弄第一件", "Y get the first") : seen.More); keys.text = string.Join("　　", l);
            bool slim = seen.Slim; note.gameObject.SetActive(!slim); title.fontSize = slim ? 22 : 32; if (slim) { float a = title.preferredWidth, b = keys.preferredWidth, all = a + 34 + b; card.sizeDelta = new Vector2(all + 56, 50); card.anchoredPosition = new Vector2(0, 26); title.rectTransform.At(28, 8, a + 2, 34); keys.rectTransform.At(28 + a + 34, 10, b + 2, 30); return; } card.anchoredPosition = new Vector2(0, 46); title.rectTransform.At(20, 14, 580, 44); keys.rectTransform.At(20, 90, 580, 30);
            float w = Mathf.Max(420, Mathf.Max(title.preferredWidth, Mathf.Max(note.preferredWidth, keys.preferredWidth)) + 72); card.sizeDelta = new Vector2(w, keys.text == "" ? 100 : 132); foreach (var t in new[] { title, note, keys }) t.rectTransform.sizeDelta = new Vector2(w - 40, t.rectTransform.sizeDelta.y);
        }
    }
}
