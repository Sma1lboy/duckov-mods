using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace SkinShop
{
    /// <summary>可以随便改的设置，存在存档目录旁的 SkinShop/config.json。没有就写一份默认的；改坏了用默认值，不覆盖原文件。</summary>
    internal class Config
    {
        [JsonProperty("击杀落雷")] public bool KillLightning = false;
        [JsonProperty("枪身电弧强度")] public float GunArcs = 1;
        [JsonProperty("枪口火焰大小")] public float MuzzleSize = 0.5f;
        [JsonProperty("贴图精度（1024 或 2048）")] public int TextureSize = 2048;

        [JsonProperty("抽取")] public Core.Odds Odds = new Core.Odds();
        [JsonProperty("音量（0 到 1）")] public float Volume = 0.8f;
        [JsonProperty("抽枪过场减少闪光")] public bool SoftFlash = false;
        [JsonProperty("抽枪默认跳过过场")] public bool SkipShow = false;
        [JsonProperty("枪的动作（开火后坐、换弹、检视）")] public bool GunLife = true;
        [JsonProperty("近战和投掷的动作")] public bool HandLife = true;
        [JsonProperty("动作音效")] public bool GunSounds = true;
        [JsonProperty("检视键")] public string InspectName = "J"; [JsonIgnore] public UnityEngine.InputSystem.Key InspectKey => Enum.TryParse<UnityEngine.InputSystem.Key>(InspectName, true, out var k) && k != UnityEngine.InputSystem.Key.None ? k : UnityEngine.InputSystem.Key.J;
        [JsonProperty("没有皮肤的枪也用新枪模")] public bool PlainGuns = true;
        [JsonProperty("用新枪模的枪（788 是 M7，787 是 M14，654 是 StG 77A3，653 是 StG 77，清空就用原来的）")] public int[] NewGuns = { 788, 787, 654, 653 };

        [JsonProperty("M14 木托开钻窗")] public bool DiamondStock = true;

        private static Config now; public static string PathOf => Path.Combine(Application.persistentDataPath, "SkinShop", "config.json");
        public static Config Now => now ??= Load();
        private static Config Load()
        {
            try
            {
                if (File.Exists(PathOf)) { var c = JsonConvert.DeserializeObject<Config>(File.ReadAllText(PathOf), new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace }) ?? new Config(); c.Odds = (c.Odds ?? new Core.Odds()).Checked(); c.Volume = Mathf.Clamp01(c.Volume); c.GunArcs = Mathf.Clamp(c.GunArcs, 0, 2); c.MuzzleSize = Mathf.Clamp(c.MuzzleSize, 0, 2); c.TextureSize = c.TextureSize < 1500 ? 1024 : 2048; return c; }
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf)); File.WriteAllText(PathOf, JsonConvert.SerializeObject(new Config(), Formatting.Indented));
            }
            catch (Exception e) { Debug.LogWarning("[SkinShop] 设置读不了，先用默认值：" + e.Message); }
            return new Config();
        }
        public static void Reload() => now = null;
    }
}
