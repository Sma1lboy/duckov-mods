using System;
using System.Collections.Generic;
using System.Linq;
using TacticalLootUI;
using UnityEngine;
using UnityEngine.Rendering;

namespace Trophy
{
    /// <summary>人物台：照玩家自己的样子摆一个，穿成套的头盔背包。第一样是现在身上的，后面是抽到过极品的配色。</summary>
    internal sealed class Figure : Exhibit
    {
        private readonly Transform pivot, helmet, pack; private readonly GameObject body; private readonly List<Renderer> own = new List<Renderer>(); private readonly List<GameObject> stubs = new List<GameObject>(); private readonly List<Shade> sets = new List<Shade> { null }; /* 第一个是空的：现在身上的 */ private int at; private float yaw = 180, spin;
        public Figure(Room room, CharacterMainControl who, Vector3 spot)
        {
            Stand = 2.4f; Reach = 1.2f; Far = 8.6f; At = spot + new Vector3(0, 1.18f, 0); room.Shape(PrimitiveType.Cylinder, spot + Vector3.up * 0.14f, new Vector3(2.1f, 0.14f, 2.1f), Vector3.zero, new Color(0.17f, 0.145f, 0.13f)); room.Shape(PrimitiveType.Cylinder, spot + Vector3.up * 0.285f, new Vector3(1.92f, 0.012f, 1.92f), Vector3.zero, new Color(0.5f, 0.34f, 0.22f)); room.Solid(spot.x, spot.z, 1.7f, 1.7f, 1); room.Spot(spot.x, true); room.Lamp(spot.x, spot.z + 0.7f, 3.4f, Room.Warm * 1.4f, 2.7f); room.Lamp(spot.x, spot.z - 1.6f, 3.6f, Room.Warm * 1.6f, 2.4f);
            pivot = new GameObject("figure").transform; pivot.SetParent(room.Land, false); pivot.localPosition = spot + Vector3.up * 0.3f; pivot.localScale = Vector3.one * 1.12f; pivot.localRotation = Quaternion.Euler(0, 180, 0);
            var src = who.characterModel; var box = new GameObject("box"); box.SetActive(false); body = UnityEngine.Object.Instantiate(src.gameObject, box.transform); helmet = Same(src.transform, src.HelmatSocket); pack = Same(src.transform, src.BackpackSocket); var hands = new[] { Same(src.transform, src.RightHandSocket), Same(src.transform, src.LefthandSocket), Same(src.transform, src.MeleeWeaponSocket) };
            for (int pass = 0; pass < 5; pass++) foreach (var c in body.GetComponentsInChildren<Component>(true).Reverse()) if (c != null && !(c is Transform) && !(c is MeshFilter) && !(c is Animator) && !(c is MeshRenderer) && !(c is SkinnedMeshRenderer)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var s in new[] { helmet, pack }) if (s != null) { foreach (var t in s.GetComponentsInChildren<Transform>(true).Where(t => t != null && t.name.StartsWith("~gear")).ToList()) if (t != null) UnityEngine.Object.DestroyImmediate(t.gameObject); foreach (var r in s.GetComponentsInChildren<Renderer>(true)) { r.enabled = true; own.Add(r); } } // 商城的成套外观是盖在上面的，先揭掉，要穿再重新套
            foreach (var h in hands) if (h != null) foreach (var t in h.Cast<Transform>().ToList()) UnityEngine.Object.DestroyImmediate(t.gameObject);
            foreach (var t in body.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0; foreach (var r in body.GetComponentsInChildren<Renderer>(true)) { r.forceRenderingOff = false; if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true; } body.transform.SetParent(pivot, false); body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity; body.SetActive(true); UnityEngine.Object.Destroy(box); foreach (var a in body.GetComponentsInChildren<Animator>(true)) { a.applyRootMotion = false; a.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.speed = 0.6f; a.SetFloat("MoveSpeed", 0); }
            sets.AddRange(Skins.Suits()); at = Mathf.Max(0, sets.FindIndex(s => s?.Id == Skins.Suit)); if (at == 0 && sets.Count > 1) at = 1; Put();
        }
        /// <summary>复制品里同一个位置的节点。</summary>
        private Transform Same(Transform root, Transform socket) { if (socket == null) return null; var path = new Stack<int>(); for (var t = socket; t != null && t != root; t = t.parent) path.Push(t.GetSiblingIndex()); var c = body.transform; foreach (var i in path) { if (i >= c.childCount) return null; c = c.GetChild(i); } return c; }
        private void Put()
        {
            foreach (var s in stubs) if (s != null) UnityEngine.Object.DestroyImmediate(s); stubs.Clear(); foreach (var r in own) if (r != null) r.forceRenderingOff = Now != null; if (Now == null) return;
            try { foreach (var (socket, hat) in new[] { (helmet, true), (pack, false) }) { if (socket == null) continue; var g = GameObject.CreatePrimitive(PrimitiveType.Cube); UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>()); g.name = "stub"; g.transform.SetParent(socket, false); g.transform.localScale = Vector3.one * 0.01f; stubs.Add(g); /* 商城把成套外观盖在「戴着的东西」上，这里垫一个小方块给它盖 */ var rest = socket.Cast<Transform>().Where(t => t != g.transform && !t.name.StartsWith("HeadCollider")).ToList(); foreach (var t in rest) t.SetParent(null, true); try { Skins.Fit(socket, hat, Now.Id); } finally { foreach (var t in rest) t.SetParent(socket, true); } } }
            catch (Exception e) { Debug.LogWarning("[Trophy] 成套外观没穿上: " + e.Message); foreach (var r in own) if (r != null) r.forceRenderingOff = false; }
        }
        private Shade Now => sets[at];
        public override string Title => Now == null ? Ui.L("现在身上的", "What you wear now") : Now.Name + Ui.L(" 成套", " set"); public override Color Tone => Now == null ? Ui.Text : Color.Lerp(Color.white, Now.Glow, 0.35f); public override string Note => Now == null ? !Skins.Here ? Ui.L("照你现在的样子摆的", "Dressed just like you are now") : sets.Count == 1 ? Ui.L("抽到极品，这里就能换成套的头盔和背包", "Exquisite skins unlock matching helmet and backpack") : "" : Ui.L("头盔和背包，只换样子", "Helmet and backpack, looks only");
        public override string Act => Now != null ? Skins.Suit == Now.Id ? Ui.L("穿着呢，按一下脱掉", "Wearing it, press to take off") : Ui.L("穿上", "Wear it") : ""; public override string Turn => sets.Count > 1 ? Ui.L("换一套看看", "next set") : "";
        public override void Use() { if (Now != null && !Skins.Suited(Skins.Suit == Now.Id ? "" : Now.Id)) Duckov.UI.NotificationText.Push(Ui.L("现在换不了", "Can't change that right now")); }
        public override void Next(int way) { at = (at + way + sets.Count) % sets.Count; Put(); }
        public override void Tick(float dt, float near) { if (near > 0.3f) { spin = Mathf.MoveTowards(spin, 26, dt * 30); yaw += spin * dt; } else { spin = 0; yaw = Mathf.LerpAngle(yaw, 180, 1 - Mathf.Exp(-dt * 4)); } pivot.localRotation = Quaternion.Euler(0, yaw, 0); }
    }
}
