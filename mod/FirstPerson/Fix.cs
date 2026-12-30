using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Threading.Tasks; using Newtonsoft.Json.Linq; using UnityEngine;
namespace FirstPerson
{
    /// <summary>工坊模组自带的预设原值，用来认出玩家动没动过。3 MB，放后台读，只读不写。</summary>
    internal static class Preset
    {
        static Task<Dictionary<int, JObject>> all;
        /// <summary>还没读完返回 false。这把枪没有预设时 was 是 null。</summary>
        public static bool Get(Type profile, int id, out JObject was)
        {
            was = null; if (all == null) { var file = Path.Combine(Path.GetDirectoryName(profile.Assembly.Location), "preset", "weapon_profiles.json"); all = Task.Run(() => JObject.Parse(File.ReadAllText(file))["profiles"].Cast<JObject>().ToDictionary(q => (int)q["gunTypeId"])); }
            if (!all.IsCompleted) return false; if (all.IsFaulted) throw all.Exception.GetBaseException(); all.Result.TryGetValue(id, out was); return true;
        }
    }

    /// <summary>开镜摆正：没装瞄具按瞄准线，装了瞄具只扶正。三种枪要管：我们换过外形的（预设是照原版外形调的）；预设里把枪侧过来的（没有机瞄的狙击枪、霰弹枪，它让枪歪着 30 多度）；别的模组加的、参数是借来的。瞄准线来自共用的枪械规范。只改内存；玩家自己调过的不动。</summary>
    internal class Fix
    {
        static readonly string[] Names = { "adsPositionX", "adsPositionY", "adsPositionZ", "adsRotationX", "adsRotationY", "adsRotationZ", "adsPositionLerpSpeed", "adsRotationLerpSpeed" };
        const float MoveSpeed = 24, TurnSpeed = 22, Eye = 0.23f; // 速度是它给步枪的常用值；Eye：照门离眼睛多远，米
        object held; FieldInfo[] fs; float[] old, put; bool ours, lent;
        FieldInfo image; float imageOld; bool leveled; readonly HashSet<int> theirs = new HashSet<int>(); // 玩家在游戏里当场调过的枪。每次切视角都会重新摆，得记住

        /// <summary>lentFrom：开镜位置是借来的，镜内画面跟出借那把枪的预设比。</summary>
        public void Look(object p, ItemAgent_Gun gun, int id, int? lentFrom, Vector3 basis)
        {
            if (!ReferenceEquals(p, held))
            {
                if (!Preset.Get(p.GetType(), lentFrom ?? id, out var was)) return; Undo(); held = p; lent = lentFrom.HasValue; fs = Names.Select(n => p.GetType().GetField(n) ?? throw new MissingFieldException(n)).ToArray(); old = Now(p);
                if (!lent && (was == null || !Names.Zip(old, (n, a) => (float?)was[n] is float x && Mathf.Abs(a - x) < 1e-4f).All(k => k))) { fs = null; Debug.Log($"[FirstPerson] {id} 的开镜姿势玩家调过，不动"); }
                if (theirs.Contains(id)) fs = null;
                // 工坊另转了一次镜片 UV。有的是配合侧着拿的枪，有的（MP5、Vector、野牛）枪没侧、画面却是歪的。装倍镜时枪都摆正了，画面也该是正的；玩家改过的不动。
                const string key = "scopeImageRotation";
                if (fs != null && (float?)was?[key] is float preset && Mathf.Abs(preset) > 0.5f
                    && p.GetType().GetField(key) is FieldInfo f && f.GetValue(p) is float current && Mathf.Abs(current - preset) < 1e-4f)
                { image = f; imageOld = current; }
            }
            if (fs == null) return;
            if (put != null && !Now(p).SequenceEqual(put)) { LevelImage(false); fs = null; ours = false; theirs.Add(id); return; } // 玩家正在用它的编辑器调，从此归玩家
            var fit = Guns.GunFit.Of(gun); var slot = gun.Item.Slots?["Scope"]; bool scoped = slot != null && slot.Content != null && !fit.BuiltIn.Contains("Scope"), written = fit.Aim.From == Guns.From.Written;
            bool tilted = Mathf.Abs(old[5]) > 5, line = fit.Aim.Has && fit.Aim.Value.Kind != "无" && (written || !scoped && (lent || tilted)), upright = !line && scoped && (Mathf.Abs(old[3]) > 0.1f || Mathf.Abs(old[4]) > 0.1f || Mathf.Abs(old[5]) > 0.1f); // 装了瞄具它自己会把镜片对到正中，只要别侧着
            LevelImage(scoped && !Clean.IsDot(slot.Content.TypeID));
            View.Tube = line && fit.Aim.Value.Kind == "镜"; // 做在枪身里的镜筒：眼睛凑到筒口，从筒里看出去
            View.Rail = line && written && fit.Aim.Value.Kind == "导轨"; // 没有机瞄，只能沿导轨看：枪再放低、推远，别拿枪身挡着前面
            if (!line && !upright) { if (ours) Set(p, old); ours = false; put = null; return; }
            float[] want; string how; float pitch = 0;
            if (upright) { want = new[] { 0, old[1], old[2], 0, 0, 0, MoveSpeed, TurnSpeed }; how = "装着瞄具，扶正"; }
            else { var a = fit.Aim.Value; var s = new Aim.Sight(a.Rear.y + (View.Rail ? 0.03f : 0), a.Rear.z, a.Front.y + (View.Rail ? 0.03f : 0), a.Front.z, View.Tube ? 0.10f : Eye, a.Rear.x); pitch = Aim.Pitch(s, scoped); var at = Aim.Place(s, pitch, basis.x, basis.y, basis.z); want = new[] { at[0], at[1], at[2], pitch, 0, 0, MoveSpeed, TurnSpeed }; how = a.Kind + "，" + fit.Aim.From; }
            if (put != null && want.SequenceEqual(put)) return;
            Set(p, want); put = want; if (!ours) Debug.Log($"[FirstPerson] {id} 开镜摆正（{how}）：{want[0]:0.000},{want[1]:0.000},{want[2]:0.000}，低头 {pitch:0.0} 度"); ours = true;
        }
        // 换倍镜和红点时枪姿可能完全一样。单独跟踪镜内旋转，玩家中途调过就交还给他。
        void LevelImage(bool want)
        {
            if (image == null || want == leveled) return;
            if ((float)image.GetValue(held) != (leveled ? 0f : imageOld)) { image = null; return; }
            image.SetValue(held, want ? 0f : imageOld); leveled = want;
        }

        /// <summary>换到别的枪、停用本模组时还原，再拿起来会重新摆。</summary>
        public void Undo() { LevelImage(false); image = null; leveled = false; View.Tube = View.Rail = false; if (ours && fs != null && put != null && Now(held).SequenceEqual(put)) Set(held, old); held = null; put = null; ours = false; }

        float[] Now(object p) => fs.Select(f => (float)f.GetValue(p)).ToArray(); void Set(object p, float[] v) { for (int i = 0; i < fs.Length; i++) fs[i].SetValue(p, v[i]); }
    }
}
