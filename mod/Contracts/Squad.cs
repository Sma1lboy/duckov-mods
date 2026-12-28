using System.Collections.Generic;
using System.Linq;
using Contracts.Core;
using Cysharp.Threading.Tasks;
using Duckov;
using Duckov.MiniMaps;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Contracts
{
    /// <summary>
    /// 后来进场的一队人：从远处的路口走进来，往一个大概的地方搜。用的是原版的人和原版的脑子，看不见就不知道你在哪。
    /// 搜捕队（hunt）每隔一阵收到一次偏了十几米的消息，会慢慢围过来，但不会直奔你。
    /// </summary>
    internal sealed class Squad : MonoBehaviour
    {
        public readonly List<CharacterMainControl> Men = new List<CharacterMainControl>(); public Vector3 from, goal; public float left; public bool hunt, came; public string zh, en; private int size, signal; public int size0 => size; private SimplePointOfInterest mark; private float nextWord, tell; private Dice dice; private CharacterRandomPreset clone;
        public int Alive => Men.Count(m => m != null && m.Health != null && !m.Health.IsDead);
        public static Squad Send(Spot at, Vector3 goal, int size, float wait, bool hunt, uint seed)
        {
            var s = new GameObject("Contracts_Squad").AddComponent<Squad>(); Trip.Stay(s.gameObject); s.from = at.at; s.zh = at.zh; s.en = at.en; s.goal = goal; s.size = size; s.left = wait; s.hunt = hunt; s.dice = new Dice(seed); s.mark = Marks.Area(at.at, 22, Text.Key("Squad", "有人进场", "Hostiles entering"), Hud.Bad); s.signal = Signals.Say("squad", at.at, 22, wait, 0); return s;
        }
        private void Update()
        {
            left -= Time.deltaTime; if (!came) { if (left <= 0) { came = true; tell = Time.time + 25; Enter().Forget(); } return; } if (mark != null && Time.time > tell) { Marks.Drop(mark); mark = null; Signals.End(signal); }
            if (Time.time < nextWord) return; nextWord = Time.time + (hunt ? 30 : 8); if (!hunt) return; var me = People.All.FirstOrDefault(); if (me == null) return; var (x, z) = Leak.Blur(dice); goal = me.transform.position + new Vector3(x, 0, z) * 1.4f; Order();
        }
        private void Order() { if (Land.Snap(goal, out var at, 12)) goal = at; foreach (var m in Men) if (m != null && !m.Health.IsDead && m.aiCharacterController != null) m.aiCharacterController.patrolPosition = goal; }
        private static CharacterRandomPreset Pick(int level) { var all = Resources.FindObjectsOfTypeAll<CharacterRandomPreset>().Where(p => p != null && !p.name.Contains("(Clone)")).GroupBy(p => p.name).ToDictionary(g => g.Key, g => g.First()); foreach (var n in new[] { level < 8 ? "EnemyPreset_USEC_Low" : level < 20 ? "EnemyPreset_USEC_Farm" : "EnemyPreset_USEC_HiddenWareHouse", "EnemyPreset_USEC_Farm", "EnemyPreset_USEC_Low", "EnemyPreset_Scav" }) if (all.TryGetValue(n, out var p)) return p; return null; }
        private async UniTaskVoid Enter()
        {
            var p = Pick(EXPManager.Level); if (p == null) { Log.Warn("找不到能进场的人"); return; } clone = Instantiate(p); clone.name = p.name; clone.setActiveByPlayerDistance = false; clone.patrolRange = hunt ? 7 : 12; clone.isBoss = false; int scene = SceneManager.GetActiveScene().buildIndex; // 几个人陆续进来，中途人进了地下室也算在原来那层
            for (int i = 0; i < size; i++)
            {
                Land.Snap(from + Quaternion.Euler(0, i * 137, 0) * Vector3.forward * (i == 0 ? 0 : 1.8f), out var at, 4); var d = goal - from; d.y = 0; var m = await clone.CreateCharacterAsync(at, d.normalized, scene, null, i == 0); if (m == null) continue; if (this == null) { Destroy(m.gameObject); return; } Men.Add(m); await UniTask.Delay(300, true);
            }
            Order();
        }
        private void OnDestroy() { Marks.Drop(mark); Signals.End(signal); if (clone != null) Destroy(clone); }
    }

    /// <summary>
    /// 撤离点改道：先告诉你新地方，两个口一起开着一阵，旧的才关。有人正站在旧口里倒计时，就等他走完。任何时候图上至少有一个开着的口。
    /// </summary>
    internal sealed class Reroute : MonoBehaviour
    {
        public CountDownArea was, now; public float left; public string zh, en; public bool done; private int signal; private SimplePointOfInterest mark;
        public static Reroute Begin(CountDownArea old, Spot to, float wait)
        {
            var maker = Duckov.Utilities.GameplayDataSettings.Prefabs.LevelManagerPrefab.GetComponent<ExitCreator>(); if (old == null || maker == null || maker.exitPrefab == null) return null; var r = new GameObject("Contracts_Reroute").AddComponent<Reroute>(); Trip.Stay(r.gameObject); r.was = old; r.left = wait; r.zh = to.zh; r.en = to.en;
            var go = Instantiate(maker.exitPrefab, to.at, Quaternion.identity); Duckov.Scenes.MultiSceneCore.MoveToActiveWithScene(go, SceneManager.GetActiveScene().buildIndex); r.now = go.GetComponentInChildren<CountDownArea>(true); if (r.now == null) { Destroy(go); Destroy(r.gameObject); return null; }
            r.mark = Marks.Point(to.at, Text.Key("NewExit", "新的撤离点", "New extraction"), Ui2.Go, Peek.Get<Sprite>(maker, "icon", null)); r.signal = Signals.Say("exit", to.at, 6, 0, 0); return r;
        }
        private void Update()
        {
            if (done) return; left -= Time.deltaTime; if (left > 0) return; if (now == null || !now.isActiveAndEnabled) { done = true; Log.Warn("新口没开成，旧口留着"); return; } bool counting = was != null && Peek.Get(was, "countingDown", false); if (counting && People.Near(was.transform.position) < 5) return; done = true; if (was == null) return;
            if (counting) typeof(CountDownArea).GetMethod("AbortCountDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(was, null); // 不收的话，倒计时会留在屏幕上
            var at = was.transform.position; was.gameObject.SetActive(false); foreach (var p in FindObjectsOfType<SimplePointOfInterest>()) if (p != mark && p.name == "MapElement" && Land.Flat(p.transform.position, at) < 2) p.gameObject.SetActive(false); Raid.Me?.Moved(this);
        }
        private void OnDestroy() => Signals.End(signal);
    }
    internal static class Ui2 { public static readonly Color Go = new Color(0.12f, 0.88f, 0.56f); }
}
