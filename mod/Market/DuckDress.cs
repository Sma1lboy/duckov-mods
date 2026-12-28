using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ItemStatsSystem;
using Market;
using Market.Core;
using Motion;
using UnityEngine;
using UnityEngine.Rendering;

namespace TacticalLootUI
{
    /// <summary>
    /// 影棚里给鸭子试衣服：照现在的角色复制一只，把身上的装备拿掉，再按方案一件件挂上去。
    /// 挂的是照编号临时造的模型，不在任何背包里，造完模型就销毁物品；真的角色和真的装备都不碰。
    /// </summary>
    internal partial class DuckStage
    {
        private static readonly int Hold = "Handheld".GetHashCode(), Hair = "ShowHair".GetHashCode(), Mouth = "ShowMouth".GetHashCode();
        private static readonly string[] Seen = { "Armor", "Backpack", "Helmat", "Headset", "FaceMask", "Gun" };
        private sealed class On { public string mark = ""; public GameObject go; public int id; public bool hair = true, mouth = true; public Spring pop = new Spring(1, Feel.Pop); }
        private readonly Dictionary<string, On> on = new Dictionary<string, On>(); private readonly Dictionary<string, Goods> want = new Dictionary<string, Goods>();
        private CharacterModel model; private Animator anim; private Transform hair, mouth; private float tall = 1.7f, paint; private int hand;
        private Spring turn = new Spring(0, Feel.Soft), eye = new Spring(0.5f, Feel.Soft), close = new Spring(1, Feel.Soft), hop = new Spring(0, Feel.Pop); private float spin, drift; private bool held; private Transform ground;
        /// <summary>正在换第几件，测试看。</summary>
        public int Left => Seen.Count(k => Mark(want.TryGetValue(k, out var g) ? g : null) != (on.TryGetValue(k, out var o) ? o.mark : "")); public bool Whole => model != null;

        public void Bare(CharacterMainControl who)
        {
            if (clone != null) Destroy(clone); on.Clear(); want.Clear(); model = null; var src = who != null ? who.characterModel : null; if (src == null) return;
            var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(pivot, false); clone = Instantiate(src.gameObject, box.transform); model = clone.GetComponent<CharacterModel>(); model.characterMainControl = null; hair = model.CustomFace != null ? model.CustomFace.hairSocket : null; mouth = model.CustomFace != null ? model.CustomFace.mouthPart.socket : null;
            foreach (var s in new[] { model.HelmatSocket, model.FaceMaskSocket, model.ArmorSocket, model.BackpackSocket, model.MeleeWeaponSocket, model.RightHandSocket, model.LefthandSocket }) if (s != null) foreach (Transform c in s.Cast<Transform>().ToList()) if (c.GetComponent<ItemAgent>() != null || c.GetComponent<ItemGraphicInfo>() != null) DestroyImmediate(c.gameObject);
            for (int pass = 0; pass < 4; pass++) foreach (var c in clone.GetComponentsInChildren<Component>(true).Reverse()) if (c != null && !(c is Transform) && !(c is MeshRenderer) && !(c is SkinnedMeshRenderer) && !(c is SpriteRenderer) && !(c is MeshFilter) && !(c is Animator) && c != model) DestroyImmediate(c);
            model.enabled = false; model.autoSyncRightHandRotation = false; if (hair != null) hair.gameObject.SetActive(true); if (mouth != null) mouth.gameObject.SetActive(true);
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false; anim = clone.GetComponentInChildren<Animator>(true); if (anim != null) { anim.applyRootMotion = false; anim.updateMode = AnimatorUpdateMode.UnscaledTime; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
            clone.transform.SetParent(pivot, false); clone.transform.localPosition = Vector3.zero; clone.transform.localRotation = Quaternion.identity; clone.SetActive(true); Destroy(box); Coat(); Floor();
            var rs = clone.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray(); tall = rs.Length > 0 ? Mathf.Clamp(rs.Max(r => r.bounds.max.y) - Far.y, 1f, 2.6f) : 1.7f; Pose(0); spin = 0; turn.Set(-40); turn.To = 0; Look(null);
        }
        /// <summary>脚下的地面和影子：一片淡淡的亮，两脚下面深一点。镜头推近时一起动，所以放在影棚里，不画在界面上。</summary>
        private void Floor()
        {
            if (ground != null) return; ground = new GameObject("ground").transform; ground.SetParent(transform, false); void Spot(float x, float z, float w, float d, Color c, int order) { var s = new GameObject("spot").AddComponent<SpriteRenderer>(); s.gameObject.layer = layer; s.transform.SetParent(ground, false); s.transform.localPosition = new Vector3(x, 0.002f * order - 0.01f, z); s.transform.localRotation = Quaternion.Euler(90, 0, 0); s.transform.localScale = new Vector3(w / 1.28f, d / 1.28f, 1); s.sprite = Ui.Glow; s.color = c; s.sortingOrder = order - 10; s.renderingLayerMask = uint.MaxValue; }
            Spot(0, 0, 4.2f, 3.4f, new Color(0.32f, 0.62f, 0.6f, 0.5f), 0); Spot(0, 0, 2.0f, 1.7f, new Color(0, 0.02f, 0.03f, 0.95f), 1); Spot(0, 0, 1.2f, 1.0f, new Color(0, 0, 0, 0.95f), 2);
        }
        /// <summary>照方案穿。只记下要什么，每帧换一件，换整套也不卡。</summary>
        public void Wear(Kit k)
        {
            Goods At(string s) => k?.worn.FirstOrDefault(p => p.slot == s)?.item; foreach (var s in Seen) want[s] = s == "Gun" ? At("PrimaryWeapon") ?? At("SecondaryWeapon") ?? At("MeleeWeapon") : At(s);
        }
        /// <summary>换了整套时跳一下。</summary>
        public void Hop() => hop.V += 1.6f;
        /// <summary>镜头推到正在换的那个部位；空是看全身。背包要转过去看。</summary>
        public void Look(string slot)
        {
            float yaw = -26, at = 0.47f, near = 1; switch (slot) { case "Helmat": case "FaceMask": case "Headset": at = 0.62f; near = 1.45f; yaw = -18; break; case "Armor": at = 0.42f; near = 1.4f; yaw = -10; break; case "Backpack": at = 0.47f; near = 1; yaw = 188; break; case "PrimaryWeapon": case "SecondaryWeapon": case "MeleeWeapon": at = 0.47f; near = 0.98f; yaw = -40; break; }
            eye.To = at; close.To = near; float now = basis + turn.X + spin; basis = yaw; spin = drift = 0; turn.X = Mathf.DeltaAngle(yaw, now); turn.To = 0; // 零点换了，画面从现在的角度接着转过去
        }
        private float basis = -26;
        public void Drag(float dx) { held = true; spin -= dx * 0.45f; drift = -dx * 0.45f / Mathf.Max(Time.unscaledDeltaTime, 0.004f); } public void Let() { held = false; drift = Mathf.Clamp(drift, -500, 500); }

        private static string Mark(Goods g) => g == null ? "" : g.id + "(" + string.Join(",", g.slots.Where(s => s.item != null).Select(s => s.k + "=" + Mark(s.item))) + ")";
        private void Update()
        {
            if (model == null) return; float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); foreach (var key in Seen) { var g = want.TryGetValue(key, out var w) ? w : null; if (!on.TryGetValue(key, out var o)) on[key] = o = new On(); if (Mark(g) == o.mark) continue; try { Swap(key, o, g); } catch (Exception e) { Debug.LogWarning("[Market] 试衣 " + key + " " + g?.id + "：" + e.Message); } o.mark = Mark(g); break; }
            if (!held) { spin += drift * dt; drift *= Mathf.Exp(-4 * dt); } turn.Step(dt); eye.Step(dt); close.Step(dt); hop.Step(dt); Pose(dt); if ((paint -= dt) <= 0) { paint = 0.25f; Coat(); }
        }
        private void LateUpdate() { if (model != null && model.RightHandSocket != null && hand != 0) model.RightHandSocket.rotation = pivot.rotation; } // 枪口朝着鸭子面对的方向，和游戏里一样
        private void Pose(float dt)
        {
            pivot.localRotation = Quaternion.Euler(0, basis + turn.X + spin, 0); if (clone != null) { float h = hop.X; clone.transform.localPosition = new Vector3(0, Mathf.Max(0, h) * 0.12f, 0); clone.transform.localScale = new Vector3(1 - h * 0.05f, 1 + h * 0.07f, 1 - h * 0.05f); }
            foreach (var o in on.Values) if (o.go != null) { o.pop.Step(dt); o.go.transform.localScale = Vector3.one * Mathf.Max(0.01f, o.pop.X); }
            float full = tall + 0.35f, dist = full * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / close.X; var at = Far + Vector3.up * (full * eye.X); cam.transform.position = at + new Vector3(0, dist * 0.13f, dist); cam.transform.LookAt(at);
        }
        private void Swap(string key, On o, Goods g)
        {
            if (o.go != null) { o.go.SetActive(false); Destroy(o.go); o.go = null; } o.id = 0; o.hair = o.mouth = true; if (key == "Gun") Grip(0); if (g != null)
            {
                Item it = null; try
                {
                    it = Bridge.Unpack(new Goods { id = g.id, slots = g.slots }); if (it != null)
                    {
                        var at = key == "Armor" ? model.ArmorSocket : key == "Backpack" ? model.BackpackSocket : key == "FaceMask" ? model.FaceMaskSocket : key == "Gun" ? model.RightHandSocket : model.HelmatSocket; if (key == "Helmat") { o.hair = it.Constants.GetBool(Hair); o.mouth = it.Constants.GetBool(Mouth, true); } if (key == "FaceMask") { o.hair = it.Constants.GetBool(Hair, true); o.mouth = it.Constants.GetBool(Mouth, true); }
                        if (at != null && it.ItemGraphic != null) { var made = ItemGraphicInfo.CreateAGraphic(it, at); o.go = made.gameObject; o.id = g.id; o.pop = new Spring(0.72f, Feel.Pop) { To = 1 }; foreach (var c in o.go.GetComponentsInChildren<Collider>(true)) c.enabled = false; foreach (var c in o.go.GetComponentsInChildren<ItemGraphicInfo>(true)) DestroyImmediate(c); /* 不再跟着物品变，下面销毁物品时配件模型才不会跟着没 */ if (key == "Gun") { Grip((it.AgentUtilities.GetPrefab(Hold) as DuckovItemAgent)?.handAnimationType is HandheldAnimationType h ? (int)h : 2); Skins.Gun(o.go, g.id); } }
                    }
                }
                finally { if (it != null) it.DestroyTree(); }
            }
            if (hair != null) hair.gameObject.SetActive(on.Values.All(x => x.hair)); if (mouth != null) mouth.gameObject.SetActive(on.Values.All(x => x.mouth)); if (key == "Helmat" || key == "Backpack") Skins.Suit(model); Coat();
        }
        private void Grip(int state) { hand = state; if (anim == null) return; foreach (var p in anim.parameters) { if (p.name == "HandState") anim.SetInteger("HandState", state); else if (p.name == "RightHandOut") anim.SetBool("RightHandOut", state != 0); } }
        /// <summary>只让影棚的相机看见。皮肤是过一会儿才换上来的，所以隔一会儿补一次。</summary>
        private void Coat() { if (clone == null) return; foreach (var t in clone.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.renderingLayerMask = uint.MaxValue; if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true; } }

        /// <summary>皮肤商城给别的模组用的接口。没装就保持原样。</summary>
        private static class Skins
        {
            private static bool looked; private static MethodInfo gunSkin, dressGun, suitSkin, dressBody;
            private static bool There { get { if (!looked) { looked = true; var t = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "SkinShop")?.GetType("SkinShop.Showcase"); gunSkin = t?.GetMethod("GunSkin"); dressGun = t?.GetMethod("DressGun"); suitSkin = t?.GetMethod("SuitSkin"); dressBody = t?.GetMethod("DressBody"); } return gunSkin != null && dressGun != null; } }
            public static void Gun(GameObject go, int id) { if (There) try { dressGun.Invoke(null, new object[] { go, id, gunSkin.Invoke(null, new object[] { Saves.SavesSystem.CurrentSlot, id, 0 }) }); } catch (Exception e) { Debug.LogWarning("[Market] 枪皮没穿上：" + e.Message); } }
            public static void Suit(CharacterModel m) { if (There && suitSkin != null && dressBody != null) try { dressBody.Invoke(null, new object[] { m, suitSkin.Invoke(null, new object[] { Saves.SavesSystem.CurrentSlot, 0 }) }); } catch (Exception e) { Debug.LogWarning("[Market] 成套头盔背包没穿上：" + e.Message); } }
        }
    }
}
