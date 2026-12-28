using System;
using System.Collections;
using System.IO;
using System.Linq;
using Motion;
using TacticalLootUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gunsmith
{
    /// <summary>拍照：面板收走，换成暗色影棚，枪放大，台面有倒影，主光慢慢扫过枪身。拍的就是看到的，只去掉按钮。</summary>
    internal sealed partial class Bench
    {
        private bool posing, taking; private RectTransform shoot, keys; private RawImage scene, mirror, thumb; private Image flash; private TextMeshProUGUI plate, fitted; private CanvasGroup pageFade; private Spring drop = new Spring(0, Feel.Soft); private float thumbAt = -9; private static Texture2D studio;
        public static string Album => Path.Combine(Application.persistentDataPath, "Gunsmith", "photos");

        private void Pose(bool on)
        {
            if (on == posing || ghost == null || busy || working || taking) return; if (on && sideOpen) Step1(); posing = on; if (shoot == null) Darkroom(); stage.Posing = on; pageFade.interactable = pageFade.blocksRaycasts = !on; shoot.gameObject.SetActive(true); Snd("UI/click"); stage.Home();
            plate.text = Ghost.Plain(Real); var on1 = Real.Slots.Where(s => s != null && s.Content != null).Select(s => s.Content.DisplayName).ToList(); fitted.text = on1.Count == 0 ? Ui.L("光枪", "Bare gun") : string.Join("　", on1); thumb.gameObject.SetActive(false);
        }
        private void Darkroom()
        {
            pageFade = page.gameObject.AddComponent<CanvasGroup>(); scene = Ui.Node("studio", root).gameObject.AddComponent<RawImage>(); scene.rectTransform.Fill(); scene.texture = Studio(); scene.raycastTarget = false; scene.color = Color.clear; scene.transform.SetSiblingIndex(1); mirror = Ui.Node("mirror", root).gameObject.AddComponent<RawImage>(); mirror.rectTransform.Fill(); mirror.raycastTarget = false; mirror.uvRect = new Rect(0, 1, 1, -1); mirror.transform.SetSiblingIndex(2); mirror.color = Color.clear;
            shoot = Ui.Node("shoot", root).Fill(); shoot.gameObject.AddComponent<CanvasGroup>().alpha = 0; plate = Ui.Label("name", shoot, "", 52, Ui.Text); plate.fontStyle = FontStyles.Bold; plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = plate.rectTransform.pivot = Vector2.zero; plate.rectTransform.sizeDelta = new Vector2(1200, 70); fitted = Ui.Label("parts", shoot, "", 21, Ui.Dim); fitted.overflowMode = TextOverflowModes.Ellipsis; fitted.rectTransform.anchorMin = fitted.rectTransform.anchorMax = fitted.rectTransform.pivot = Vector2.zero; fitted.rectTransform.sizeDelta = new Vector2(1200, 32);
            keys = Ui.Node("keys", shoot).Fill(); Key1(Ui.L("返回", "Back"), 0, () => Pose(false)); Key1(Ui.L("拍一张", "Take photo"), 1, Snap); thumb = Ui.Node("thumb", shoot).gameObject.AddComponent<RawImage>(); thumb.raycastTarget = true; var h = thumb.gameObject.AddComponent<Button>(); h.onClick.AddListener(() => Application.OpenURL("file:///" + Album.Replace('\\', '/'))); thumb.gameObject.SetActive(false); flash = Ui.Img("flash", shoot, Color.clear); flash.rectTransform.Fill();
        }
        private void Key1(string text, int n, Action go) { var b = Push(keys, text, go); var r = (RectTransform)b.transform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0); r.name = "key" + n; }
        /// <summary>影棚底：中间一团柔光，往四周和地面收暗。带一点噪点，不出色带。</summary>
        private static Texture2D Studio()
        {
            if (studio != null) return studio; const int W = 960, H = 540; var p = new Color32[W * H]; var rnd = new System.Random(3);
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float u = (x - W * 0.5f) / W, v = y / (float)H, glow = Mathf.Exp(-(u * u * 9 + (v - 0.62f) * (v - 0.62f) * 11)), warm = Mathf.Exp(-((u + 0.36f) * (u + 0.36f) * 14 + (v - 0.8f) * (v - 0.8f) * 8)), floor = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.33f, 0.2f, v)), pool = floor * Mathf.Exp(-(u * u * 10 + (v - 0.2f) * (v - 0.2f) * 60)), n = (float)(rnd.NextDouble() - 0.5) * 1.6f;
                float r = 9 + glow * 30 + warm * 30, g = 12 + glow * 44 + warm * 20, b = 16 + glow * 52 + warm * 10; float k = 1 - floor * 0.55f; p[y * W + x] = new Color32((byte)Mathf.Clamp(r * k + pool * 20 + n, 0, 255), (byte)Mathf.Clamp(g * k + pool * 26 + n, 0, 255), (byte)Mathf.Clamp(b * k + pool * 29 + n, 0, 255), 255);
            }
            studio = new Texture2D(W, H, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; studio.SetPixels32(p); studio.Apply(); return studio;
        }
        private void Posed()
        {
            if (shoot == null) return; float dt = Runner.Delta, want = posing ? 1 : 0; pageFade.alpha = Mathf.MoveTowards(pageFade.alpha, 1 - want, dt * 5); float a = Mathf.MoveTowards(scene.color.a, want, dt * 3.5f); scene.color = new Color(1, 1, 1, a); stage.Darkness = a; shoot.GetComponent<CanvasGroup>().alpha = a; if (!posing && a <= 0) { shoot.gameObject.SetActive(false); mirror.enabled = false; return; }
            float k = page.localScale.x; var size = root.rect.size; plate.transform.localScale = fitted.transform.localScale = Vector3.one * k; plate.rectTransform.anchoredPosition = new Vector2(64, 84) * k; fitted.rectTransform.anchoredPosition = new Vector2(66, 52) * k; foreach (RectTransform r in keys) { int n = r.name[3] - '0'; r.localScale = Vector3.one * k; r.sizeDelta = new Vector2(n == 1 ? 170 : 120, 56); r.anchoredPosition = new Vector2(-(n == 1 ? 196 : 60), 56) * k; }
            if (posing) { stage.Gap = new Vector2(0.13f, 0.87f); stage.Rise = new Vector2(0.2f, 0.98f); } mirror.enabled = picture.enabled; mirror.texture = stage.Alone; { int over = picture.transform.GetSiblingIndex(), at = mirror.transform.GetSiblingIndex(); if (stage.Backed != at > over) mirror.transform.SetSiblingIndex(over); /* 带背景的那张不透明，会盖住倒影 */ } float low = stage.Silhouette(-1, 2).x; mirror.rectTransform.anchoredPosition = new Vector2(0, (2 * low - 1 - 0.012f) * size.y); mirror.color = new Color(0.6f, 0.75f, 0.85f, a * 0.13f * Mathf.Clamp01(1.4f - Mathf.Abs(stage.Tilt) / 24));
            flash.color = new Color(1, 1, 1, Mathf.MoveTowards(flash.color.a, 0, dt * 3)); if (!thumb.gameObject.activeSelf) return; drop.Step(dt); float t = drop.X, w = Mathf.LerpUnclamped(size.x, 360 * k, t); thumb.rectTransform.anchorMin = thumb.rectTransform.anchorMax = thumb.rectTransform.pivot = Vector2.one; thumb.rectTransform.sizeDelta = new Vector2(w, w * size.y / size.x); thumb.rectTransform.anchoredPosition = Vector2.LerpUnclamped(Vector2.zero, new Vector2(-48, -48) * k, t); thumb.rectTransform.localRotation = Quaternion.Euler(0, 0, -2.5f * t); thumb.color = new Color(1, 1, 1, Mathf.Clamp01((thumbAt + 6 - Time.unscaledTime) * 2)); if (Time.unscaledTime > thumbAt + 6) thumb.gameObject.SetActive(false);
        }
        private void Snap() { if (posing && !taking) StartCoroutine(Take()); }
        private IEnumerator Take()
        {
            taking = true; keys.gameObject.SetActive(false); thumb.gameObject.SetActive(false); flash.color = Color.clear; toastBody.Shut(); yield return null; Texture2D shot = null, full = null; string file = null; for (int i = 0; i < 5 && full == null; i++) { yield return new WaitForEndOfFrame(); full = ScreenCapture.CaptureScreenshotAsTexture(); } /* 有录像软件同时截图时会失败，下一帧再来 */
            try
            {
                if (full == null) throw new Exception("截不到画面"); var c = new Vector3[4]; root.GetWorldCorners(c); var cv = root.GetComponentInParent<Canvas>().rootCanvas; var cam = cv.renderMode == RenderMode.ScreenSpaceOverlay ? null : cv.worldCamera; Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, c[0]), q = RectTransformUtility.WorldToScreenPoint(cam, c[2]); int x = Mathf.Clamp(Mathf.RoundToInt(p.x), 0, full.width - 1), y = Mathf.Clamp(Mathf.RoundToInt(p.y), 0, full.height - 1), w = Mathf.Clamp(Mathf.RoundToInt(q.x - p.x), 1, full.width - x), h = Mathf.Clamp(Mathf.RoundToInt(q.y - p.y), 1, full.height - y);
                shot = new Texture2D(w, h, TextureFormat.RGB24, false); shot.SetPixels(full.GetPixels(x, y, w, h)); shot.Apply(); Destroy(full); Directory.CreateDirectory(Album); string name = string.Concat(Ghost.Plain(Real).Split(Path.GetInvalidFileNameChars())); file = Path.Combine(Album, name + " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".png"); File.WriteAllBytes(file, shot.EncodeToPNG());
            }
            catch (Exception e) { Debug.LogError("[Gunsmith] 照片没存下: " + e); file = null; }
            keys.gameObject.SetActive(true); taking = false; if (file == null) { Say(Ui.L("照片没存下", "Couldn't save the photo")); yield break; }
            Snd("UI/confirm"); if (thumb.texture != null) Destroy(thumb.texture); thumb.texture = shot; thumb.gameObject.SetActive(true); drop.Set(0); drop.To = 1; thumbAt = Time.unscaledTime; flash.color = new Color(1, 1, 1, 0.85f); Say(Ui.L("存好了，点照片打开文件夹", "Saved. Click the photo to open the folder"));
        }
        private void Unpose() { if (thumb != null && thumb.texture != null) Destroy(thumb.texture); }
    }
}
