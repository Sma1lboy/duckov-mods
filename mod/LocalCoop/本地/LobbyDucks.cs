using System;
using System.Collections.Generic;
using System.Linq;
using Duckov.Utilities;
using HarmonyLib;
using ItemStatsSystem;
using Saves;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LocalCoop
{
    /// <summary>
    /// 匹配界面里的四只鸭子。主菜单没有角色，所以直接拿角色模型，按存档里的装备编号挂上外观，放到地图外各用一台相机拍。
    /// 不生成真的物品，不写任何存档。影棚光只在这几台相机渲染的那一刻生效。
    /// </summary>
    internal class LobbyDucks : MonoBehaviour
    {
        private class One { public Camera Cam; public RenderTexture Rt; public Transform Pivot; public GameObject Body; public float Top = 1.7f; }
        private readonly One[] all = new One[4]; private int layer = 31; private static readonly Vector3 Far = new Vector3(0, -3600, 0);

        public static LobbyDucks Make() { var g = new GameObject("LocalCoop_Ducks"); DontDestroyOnLoad(g); g.transform.position = Far; return g.AddComponent<LobbyDucks>(); }
        private void Awake() { for (int i = 31; i >= 8; i--) if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) { layer = i; break; } }

        public Texture Picture(int i) => all[i]?.Rt;
        public bool Has(int i) => all[i] != null && all[i].Body != null;
        /// <summary>给一个座位换上鸭子。worn 是装备栏名和编号，face 为空时用本机存档的脸。</summary>
        public void Load(int i, List<(string slot, int id)> worn, CustomFaceSettingData? face)
        {
            Drop(i); var o = all[i] = new One(); o.Pivot = new GameObject("duck" + i).transform; o.Pivot.SetParent(transform, false); o.Pivot.localPosition = new Vector3(i * 30, 0, 0);
            o.Rt = new RenderTexture(648, 876, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
            o.Cam = new GameObject("cam" + i).AddComponent<Camera>(); o.Cam.transform.SetParent(transform, false); o.Cam.cullingMask = 1 << layer; o.Cam.clearFlags = CameraClearFlags.SolidColor; o.Cam.backgroundColor = Color.clear; o.Cam.targetTexture = o.Rt; o.Cam.fieldOfView = 20; o.Cam.nearClipPlane = 0.1f; o.Cam.farClipPlane = 25; o.Cam.allowHDR = false; o.Cam.depth = -60 - i; o.Cam.enabled = false;
            var x = o.Cam.GetUniversalAdditionalCameraData(); x.volumeLayerMask = 0; x.renderPostProcessing = false; x.renderShadows = false;
            try { o.Body = Body(o.Pivot, worn, face); } catch (Exception e) { Debug.LogError("[LocalCoop] 匹配界面的鸭子 P" + (i + 1) + "：" + e); if (o.Body != null) Destroy(o.Body); o.Body = null; }
            if (o.Body == null) return; var rs = o.Body.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray(); if (rs.Length > 0) o.Top = Mathf.Clamp(rs.Max(r => r.bounds.max.y) - Far.y, 1f, 2.6f);
            const float High = 2.55f; float dist = High * 0.5f / Mathf.Tan(10f * Mathf.Deg2Rad), mid = High * (0.5f - 0.245f); // 脚踩在画面下方约四分之一处，上面留出跳起来的地方
            o.Cam.transform.localPosition = o.Pivot.localPosition + new Vector3(0, mid + 0.9f, dist); o.Cam.transform.LookAt(o.Pivot.position + Vector3.up * mid);
        }
        /// <summary>摆好这一帧的样子。y 是离地高度，squash 大于 0 压扁、小于 0 拉长。</summary>
        public void Pose(int i, bool on, float y, float squash, float turn)
        {
            var o = all[i]; if (o == null) return; on &= o.Body != null; if (o.Cam.enabled != on) o.Cam.enabled = on; if (o.Body != null && o.Body.activeSelf != on) o.Body.SetActive(on); if (!on) return;
            var p = o.Pivot.localPosition; p.y = y; o.Pivot.localPosition = p; o.Pivot.localRotation = Quaternion.Euler(0, 18 + turn, 0); float s = Mathf.Clamp(squash, -0.45f, 0.45f); o.Pivot.localScale = new Vector3(1 + s * 0.6f, 1 - s, 1 + s * 0.6f);
        }

        public static CustomFaceSettingData OwnFace() => SavesSystem.Load<CustomFaceSettingData>("CustomFace_MainCharacter");
        private GameObject Body(Transform pivot, List<(string slot, int id)> worn, CustomFaceSettingData? own)
        {
            var lm = GameplayDataSettings.Prefabs.LevelManagerPrefab; var src = lm != null ? Game.ModelPrefab(lm) : null; if (src == null) return null; var box = new GameObject("box"); box.SetActive(false); box.transform.SetParent(pivot, false); // 未激活的节点下，脚本一次都不会跑
            var m = Instantiate(src, box.transform); var go = m.gameObject;
            var face = own ?? OwnFace(); if (!face.savedSetting) face = GameplayDataSettings.CustomFaceData.DefaultPreset.settings; if (m.CustomFace != null) m.CustomFace.LoadFromData(face);
            bool hair = true, mouth = true; int hand = 0;
            foreach (var (slot, id) in worn)
            {
                var item = ItemAssetsCollection.GetPrefab(id); if (item == null) continue; var at = slot == "Armor" ? m.ArmorSocket : slot == "Helmat" || slot == "Headset" ? m.HelmatSocket : slot == "FaceMask" ? m.FaceMaskSocket : slot == "Backpack" ? m.BackpackSocket : slot == "PrimaryWeapon" ? m.RightHandSocket : null; if (at == null) continue;
                if (slot == "Helmat") { hair &= item.Constants.GetBool("ShowHair".GetHashCode()); mouth &= item.Constants.GetBool("ShowMouth".GetHashCode(), true); } if (slot == "FaceMask") { hair &= item.Constants.GetBool("ShowHair".GetHashCode(), true); mouth &= item.Constants.GetBool("ShowMouth".GetHashCode(), true); }
                var agent = item.AgentUtilities.GetPrefab(slot == "PrimaryWeapon" ? "Handheld" : "EquipmentModel"); GameObject look = agent != null ? Instantiate(agent.gameObject, at) : item.ItemGraphic != null ? Instantiate(item.ItemGraphic.gameObject, at) : null; if (look == null) continue; look.transform.localPosition = Vector3.zero; look.transform.localRotation = Quaternion.identity;
                if (slot == "PrimaryWeapon") hand = agent is DuckovItemAgent d ? (int)d.handAnimationType : 1;
            }
            if (m.CustomFace != null) { if (m.CustomFace.hairSocket != null) m.CustomFace.hairSocket.gameObject.SetActive(hair); if (m.CustomFace.mouthPart.socket != null) m.CustomFace.mouthPart.socket.gameObject.SetActive(mouth); }
            // 只留下看得见的东西
            for (int pass = 0; pass < 5; pass++) foreach (var c in go.GetComponentsInChildren<Component>(true).Reverse()) if (c != null && !(c is Transform) && !(c is Renderer && !(c is ParticleSystemRenderer) && !(c is TrailRenderer) && !(c is LineRenderer)) && !(c is MeshFilter) && !(c is Animator)) DestroyImmediate(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer; foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.renderingLayerMask = uint.MaxValue; if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true; }
            go.transform.SetParent(pivot, false); go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; Destroy(box);
            foreach (var a in go.GetComponentsInChildren<Animator>(true)) { a.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.updateMode = AnimatorUpdateMode.UnscaledTime; a.applyRootMotion = false; a.keepAnimatorStateOnDisable = true; if (hand > 0) foreach (var q in a.parameters) if (q.name == "HandState") a.SetInteger("HandState", hand); }
            return go;
        }

        public void Drop(int i) { var o = all[i]; if (o == null) return; if (o.Cam != null) { o.Cam.targetTexture = null; Destroy(o.Cam.gameObject); } if (o.Pivot != null) Destroy(o.Pivot.gameObject); if (o.Rt != null) { o.Rt.Release(); Destroy(o.Rt); } all[i] = null; }
        private void OnDestroy() { for (int i = 0; i < 4; i++) Drop(i); }

        // ---- 影棚光：做法和「战术界面」的立绘一样，渲染完立刻还原 ----
        private struct Saved { public Light Sun; public Color Color; public float Power; public Quaternion Rot; public AmbientMode Mode; public Color Sky, Eq, Ground, Unknown, Tint; public SphericalHarmonicsL2 Probe; public bool Fog; public float Near, FarFog; }
        private Saved saved; private bool lit; private Light sun; private bool Mine(Camera c) { foreach (var o in all) if (o != null && o.Cam == c) return true; return false; }
        private void OnEnable() { RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += End; }
        private void OnDisable() { RenderPipelineManager.beginCameraRendering -= Begin; RenderPipelineManager.endCameraRendering -= End; Back(); }
        private void Begin(ScriptableRenderContext _, Camera c)
        {
            if (lit || !Mine(c)) return; if (sun == null || !sun.isActiveAndEnabled) sun = RenderSettings.sun != null ? RenderSettings.sun : FindObjectsOfType<Light>().Where(l => l.type == LightType.Directional).OrderByDescending(l => l.intensity).FirstOrDefault();
            saved = new Saved { Sun = sun, Mode = RenderSettings.ambientMode, Sky = RenderSettings.ambientLight, Eq = RenderSettings.ambientEquatorColor, Ground = RenderSettings.ambientGroundColor, Probe = RenderSettings.ambientProbe, Fog = RenderSettings.fog, Unknown = Shader.GetGlobalColor("_SodaUnknowColor"), Tint = Shader.GetGlobalColor("SodaPointLight_EnviromentTint"), Near = Shader.GetGlobalFloat("SunFogNearDistance"), FarFog = Shader.GetGlobalFloat("SunFogFarDistance") };
            Shader.SetGlobalColor("_SodaUnknowColor", Color.white); Shader.SetGlobalColor("SodaPointLight_EnviromentTint", Color.white); Shader.SetGlobalFloat("SunFogNearDistance", 9000); Shader.SetGlobalFloat("SunFogFarDistance", 9900);
            if (sun != null) { saved.Color = sun.color; saved.Power = sun.intensity; saved.Rot = sun.transform.rotation; sun.color = new Color(1f, 0.97f, 0.92f); sun.intensity = 1.6f; sun.transform.rotation = Quaternion.LookRotation(new Vector3(0.5f, -0.6f, -0.8f)); }
            var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(0.5f, 0.54f, 0.58f)); RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.5f, 0.54f, 0.58f); RenderSettings.ambientProbe = sh; RenderSettings.fog = false; lit = true;
        }
        private void End(ScriptableRenderContext _, Camera c) { if (Mine(c)) Back(); }
        private void Back()
        {
            if (!lit) return; lit = false; if (saved.Sun != null) { saved.Sun.color = saved.Color; saved.Sun.intensity = saved.Power; saved.Sun.transform.rotation = saved.Rot; }
            RenderSettings.ambientMode = saved.Mode; RenderSettings.ambientLight = saved.Sky; RenderSettings.ambientEquatorColor = saved.Eq; RenderSettings.ambientGroundColor = saved.Ground; RenderSettings.ambientProbe = saved.Probe; RenderSettings.fog = saved.Fog; Shader.SetGlobalColor("_SodaUnknowColor", saved.Unknown); Shader.SetGlobalColor("SodaPointLight_EnviromentTint", saved.Tint); Shader.SetGlobalFloat("SunFogNearDistance", saved.Near); Shader.SetGlobalFloat("SunFogFarDistance", saved.FarFog);
        }
    }
}
