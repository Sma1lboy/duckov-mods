using System.Collections.Generic;
using System.Linq;
using ItemStatsSystem;
using Motion;
using UnityEngine;

namespace SkinShop
{
    /// <summary>给联机用的入口：队友在做什么动作，由联机模组告诉这里，姿势在本机重放。只认「谁、哪种动作、什么物品」。</summary>
    public static class Puppet
    {
        /// <param name="kind">1 挥近战，3 开始用东西，4 举雷蓄力，5 停下，6 投出去了，7 开始搜箱（到 5 为止），8 开门，9 捡东西</param>
        /// <param name="item">物品编号，不认识或用不上时是 0：只摆姿势，手里不放东西。</param>
        public static void Do(CharacterMainControl who, int kind, int item)
        {
            try { Hands.Act(who, kind, item); } catch (System.Exception e) { Debug.LogError("[SkinShop] 队友动作 " + kind + "：" + e); }
        }
    }

    internal partial class Hands
    {
        private static readonly Dictionary<CharacterMainControl, Hands> mates = new Dictionary<CharacterMainControl, Hands>(); public static int Mates => mates.Count; public static Hands Of(CharacterMainControl c) => (object)c != null && mates.TryGetValue(c, out var h) ? h : null;
        private bool puppet, acting, winding; private Item actItem; private float actFrom, actSecs, idle; private GameObject prop; private readonly List<Renderer> hid = new List<Renderer>(); public bool HasProp => prop != null && prop.GetComponentInChildren<Renderer>() != null;

        internal static void Act(CharacterMainControl who, int kind, int item)
        {
            if (who == null || who == CharacterMainControl.Main || who.characterModel == null || !Config.Now.GunLife || !Config.Now.HandLife || Calm.On && kind != 6) return; var h = Of(who);
            if (h == null) { if (kind == 5) return; Frame.Hook(); var g = new GameObject("SkinShop_Puppet"); DontDestroyOnLoad(g); h = g.AddComponent<Hands>(); h.puppet = true; mates[who] = h; }
            if (h.me != who || h.model != who.characterModel) h.Bind(who); h.Follow(); h.idle = Time.time; var it = item > 0 && (kind == 3 || kind == 4) ? ItemAssetsCollection.GetPrefab(item) : null;
            switch (kind)
            {
                case 1: h.Quit(); h.draw.Set(0); h.Swing(); break;
                case 3: h.Quit(); h.actItem = it; h.acting = true; h.actFrom = Time.time; h.actSecs = it != null ? Mathf.Clamp(it.UseTime, 0.2f, 30) : 2; h.started = -1; h.Prop(it); break;
                case 4: h.Quit(); h.winding = true; h.actFrom = Time.time; h.Prop(it); break;
                case 5: if (h.acting && Time.time - h.actFrom > h.actSecs * 0.92f) h.Cheer(); h.Quit(); break;
                case 7: case 8: case 9: h.Quit(); h.MateTouch(kind); break;
                case 6: h.Quit(); h.Thrown(); break;      // 紧跟着还会来一个 5，Quit 不碰甩手的弹簧，动作照样做完
            }
        }
        /// <summary>手上的武器换了就跟着换，不重放掏出的动作（换枪由联机那边换）。</summary>
        private void Follow() { var a = me != null ? me.CurrentHoldItemAgent : null; if (a == held) return; Hold(a); draw.Set(0); if (acting || winding) Hide(); }
        private void Hide() { if (held != null) foreach (var r in held.GetComponentsInChildren<Renderer>()) if (!r.forceRenderingOff) { r.forceRenderingOff = true; hid.Add(r); } }
        /// <summary>倒地或死了：联机那边会关掉替身的受击体。</summary>
        private bool Fallen => me.Health == null || me.Health.IsDead || me.mainDamageReceiver != null && !me.mainDamageReceiver.gameObject.activeSelf;
        private void Quit() { acting = winding = mateOn = false; actItem = null; if (prop != null) Destroy(prop); prop = null; foreach (var r in hid) if (r != null) r.forceRenderingOff = false; hid.Clear(); }
        /// <summary>手里放一个只看得见的东西：照物品自己的手持模型抄网格，不造物品，不碰背包。</summary>
        private void Prop(Item it)
        {
            Hide(); if (it == null || model.RightHandSocket == null) return;
            Component from = it.AgentUtilities != null ? it.AgentUtilities.GetPrefab(ItemExtensions.HandheldHash) : null; bool own = from != null && from.GetComponentInChildren<MeshRenderer>() != null; if (!own) from = Duckov.Utilities.GameplayDataSettings.Prefabs.HandheldAgentPrefab; if (from == null) return; prop = new GameObject("SkinShop_Prop"); prop.transform.SetParent(model.RightHandSocket, false); prop.layer = model.gameObject.layer; var root = from.transform;
            foreach (var r in from.GetComponentsInChildren<MeshRenderer>()) { var f = r.GetComponent<MeshFilter>(); if (f == null || f.sharedMesh == null || !r.enabled) continue; var o = new GameObject(r.name); o.layer = r.gameObject.layer; o.transform.SetParent(prop.transform, false); var m = root.worldToLocalMatrix * r.transform.localToWorldMatrix; o.transform.localPosition = m.GetColumn(3); o.transform.localRotation = m.rotation; o.transform.localScale = m.lossyScale; o.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh; o.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials; }
            // 大多数小物品拿在手上就是一张图标贴片，照通用手持架的摆法放
            if (!own) foreach (var r in from.GetComponentsInChildren<SpriteRenderer>(true)) { var o = new GameObject(r.name); o.layer = r.gameObject.layer; o.transform.SetParent(prop.transform, false); var m = root.worldToLocalMatrix * r.transform.localToWorldMatrix; o.transform.localPosition = m.GetColumn(3); o.transform.localRotation = m.rotation; o.transform.localScale = m.lossyScale; var s = o.AddComponent<SpriteRenderer>(); s.sharedMaterial = r.sharedMaterial; s.sprite = it.Icon; s.color = r.color; s.flipX = r.flipX; s.flipY = r.flipY; s.shadowCastingMode = r.shadowCastingMode; s.receiveShadows = r.receiveShadows; }
        }
        /// <summary>每帧：人没了、太久没动静就收掉；没收到「停下」也不会一直举着。</summary>
        private bool PuppetTick()
        {
            if (me == null || model == null || me.characterModel != model) { DropMate(); return false; } Follow(); if (acting && Time.time - actFrom > actSecs + 1.5f || winding && Time.time - actFrom > 60 || (acting || winding || mateOn) && Fallen) Quit(); wind.To = winding ? 1 : 0; if (acting || winding || touch != Job2.None || tracks.Count > 0) idle = Time.time; if (Time.time - idle > 6) { DropMate(); return false; } return true;
        }
        private void DropMate() { foreach (var k in mates.Where(p => p.Value == this).Select(p => p.Key).ToList()) mates.Remove(k); Destroy(gameObject); }
        internal static void StopMates() { foreach (var h in mates.Values.ToList()) if (h != null) DestroyImmediate(h.gameObject); mates.Clear(); }
    }
}
