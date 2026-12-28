using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkinShop
{
    /// <summary>成套的头盔和背包。只换样子：戴着头盔、背着包时才显示，盖住原来的模型；摘掉、换掉或关掉成套，原来的样子立刻回来。</summary>
    internal sealed class Gear : MonoBehaviour
    {
        public const int Helmet = 900001, Pack = 900002; public bool Ready { get; private set; } public int Triangles { get; private set; }
        private Look look; private int type; private Transform socket; private bool lite, dead; private GameObject root; private readonly List<Renderer> hidden = new List<Renderer>(); private readonly List<UnityEngine.Object> trash = new List<UnityEngine.Object>(); private Material lamp; private Color lampC; private static Material source;

        /// <summary>隔一会儿看一眼主角身上穿着什么。</summary>
        public static void Tick(CharacterMainControl me, Look want)
        {
            var m = me != null ? me.characterModel : null; if (m != null) Fit(m, want);
        }
        public static void Fit(CharacterModel m, Look want) { Fit(m.HelmatSocket, Helmet, want); Fit(m.BackpackSocket, Pack, want); }
        public static void Fit(Transform socket, int type, Look want) { if (socket == null) return; foreach (Transform item in socket) if (!item.name.StartsWith("HeadCollider") && !item.name.StartsWith("~")) On(item, socket, type, want); }
        /// <summary>给一件头盔或背包换样子。socket 是它挂着的地方。</summary>
        public static void On(Transform item, Transform socket, int type, Look want)
        {
            var g = item.GetComponent<Gear>(); bool lite = Here.Level is LevelManager lm && lm.IsRaidMap; if (g != null && (want == null || g.look.Key != want.Key || g.lite != lite)) { DestroyImmediate(g); g = null; }
            if (g == null && want != null && item.GetComponentsInChildren<Renderer>().Any(r => r.enabled)) { g = item.gameObject.AddComponent<Gear>(); g.look = want; g.type = type; g.socket = socket; g.lite = lite; g.Build(); }
        }
        private async void Build()
        {
            try
            {
                await GunModel.Prepare(type, lite); var sheets = await Crystal.Ready(look); await Gloss.Warm(); await Shine.Raise(Enumerable.Range(0, Crystal.Groups).Select(g => Crystal.Probe(g, look))); if (dead || this == null) return; var model = GunModel.Clear(type, lite); if (model == null) return;
                if (source == null) { var body = GunModel.About(238).Body; source = ItemStatsSystem.ItemAssetsCollection.GetPrefab(238).ItemGraphic.GetComponentsInChildren<MeshRenderer>(true).First(r => r.name == body).sharedMaterial; }
                var old = GetComponentsInChildren<Renderer>().Where(r => r.enabled && !r.name.StartsWith("~")).ToArray(); if (old.Length == 0) return; var ms = Crystal.Materials(source, sheets, look, trash); var wear = Crystal.Wear(sheets, trash); var style = Style.Of(look); float dim = look.Template == 3 && type == Helmet ? 0.7f : 1; if (dim < 1) foreach (int g in new[] { 1, 3 }) if (ms[g] != null) { if (ms[g].HasProperty("_Tint")) ms[g].SetColor("_Tint", ms[g].GetColor("_Tint") * dim); if (ms[g].HasProperty("_BaseColor")) ms[g].SetColor("_BaseColor", ms[g].GetColor("_BaseColor") * dim); if (ms[g].HasProperty("_EmissionColor")) ms[g].SetColor("_EmissionColor", ms[g].GetColor("_EmissionColor") * dim); }      // 头顶正对俯视镜头，浅色的压三成，不然像灯泡
                if (dim < 1) foreach (int g in new[] { 0, 6, 7, 9 }) if (ms[g] != null) ms[g].SetColor("_Tint", ms[g].GetColor("_Tint") * 0.55f);      // 钢脊和边框正对头顶的灯
                lamp = ms[2]; lampC = lamp.GetColor("_EmissionColor");
                await System.Threading.Tasks.Task.Yield(); if (dead || this == null) return; root = new GameObject("~gear"); root.SetActive(false); var t = root.transform; t.SetParent(transform, false); t.SetPositionAndRotation(socket.position, socket.rotation); Vector3 a = socket.lossyScale, b = transform.lossyScale; t.localScale = new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
                var spent = System.Diagnostics.Stopwatch.StartNew(); foreach (var p in model.Parts) for (int g = 0; g < p.Groups.Length; g++)
                    {
                        var mesh = p.Groups[g]; if (mesh == null || g == 3 && !look.Fine || g == Crystal.Scuff || ms[g] == null) continue; var o = new GameObject("~" + p.Name + g) { layer = old[0].gameObject.layer }; o.transform.SetParent(t, false); o.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = o.AddComponent<MeshRenderer>(); mr.sharedMaterial = ms[g]; mr.renderingLayerMask = old[0].renderingLayerMask; mr.shadowCastingMode = g >= 2 && g < 6 ? ShadowCastingMode.Off : ShadowCastingMode.On; mr.reflectionProbeUsage = ReflectionProbeUsage.Simple; mr.probeAnchor = dim < 1 ? Shine.Soft(Crystal.Probe(g, look)) : Shine.Anchor(Crystal.Probe(g, look)); mr.lightProbeUsage = LightProbeUsage.Off;
                        if (g == 4 && !(lite && !Weld.Off)) Gloss.Add(o, mesh, 0.55f * (dim < 1 ? 0.22f : 1) * style.GlossPower * (look.Fine ? 1 : 0.55f), style.Gloss, lite ? null : wear, trash); Triangles += (int)mesh.GetIndexCount(0) / 3;
                        if (spent.ElapsedMilliseconds >= 5) { await System.Threading.Tasks.Task.Yield(); if (dead || this == null) return; spent.Restart(); }
                    }
                if (lite) Weld.Far(t, trash); root.SetActive(true); foreach (var r in old) if (r != null) { r.enabled = false; hidden.Add(r); } Ready = true;
            }
            catch (Exception e) { Debug.LogError("[SkinShop] 头盔背包没换成，保留原样：" + e); Undo(); }
        }
        private void Update() { if (lamp != null) { float k = 0.8f + 0.2f * Mathf.Sin(Time.time * 2.1f); lamp.SetColor("_EmissionColor", lampC * k); } }
        private void Undo() { if (root != null) DestroyImmediate(root); foreach (var r in hidden) if (r != null) r.enabled = true; hidden.Clear(); foreach (var x in trash) if (x != null) Destroy(x); trash.Clear(); }
        private void OnDestroy() { dead = true; Undo(); }
    }
}
