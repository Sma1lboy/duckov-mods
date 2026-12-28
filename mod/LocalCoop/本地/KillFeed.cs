using UnityEngine;

namespace LocalCoop
{
    /// <summary>
    /// 谁击杀都给存档主角经验，数目和原版一样，只算最后一击。
    /// 原版只在「击杀者是主角」时发。玩家 2 到 4 的代码执行期间主角会临时换成他自己，那时原版已经发过，这里不再发。
    /// </summary>
    internal static class KillExp
    {
        public static void Give(Health h, DamageInfo d)
        { var c = h.TryGetCharacter(); var p = Coop.Of(d.fromCharacter); if (p == null || p.Index == 0 || d.fromCharacter.IsMainCharacter || h.team == Teams.player || c == null || c.CharacterItem == null) return; Duckov.EXPManager.AddExp(c.CharacterItem.GetInt("Exp")); }
    }

    /// <summary>每人画面里各自的命中和击杀反馈，和「战术界面」是同一套，在 ../共用/击杀。四分屏时画面矮，只留三行。</summary>
    internal class KillFeed
    {
        private const float Chain = 4.5f; private readonly KillBoard board; private readonly HitMark hits; private readonly KillFacts facts = new KillFacts(); private readonly Player p; private float last = -99; private int chain;
        /// <summary>上一帧的经验，用来算这次击杀真正到账多少。</summary>
        private static long expSeen; public static void SeeExp() => expSeen = Duckov.EXPManager.EXP;
        private static int Gained() { long now = Duckov.EXPManager.EXP; int d = (int)System.Math.Max(0, now - expSeen); expSeen = now; return d; }
        public int Kills { get; private set; }
        public string Text => board.Text;

        public KillFeed(Player p, Transform pane, Transform cross, bool small) { this.p = p; board = new KillBoard(pane, small ? 112 : 236, small ? 0.6f : 0.7f, small ? 3 : 5) /* 两人时夹在消息和互动提示之间，四格时夹在互动提示和读条之间 */; hits = new HitMark(cross); }
        public void Hurt(Health h, DamageInfo d)
        {
            KillSound.Hush(); var k = facts.Struck(h, d); if (k == KillFacts.Hit.None) return; hits.Show(k, false); KillSound.Play(k == KillFacts.Hit.Break ? KillSound.Kind.Break : k == KillFacts.Hit.Head ? KillSound.Kind.Head : KillSound.Kind.Hit);
            if (k == KillFacts.Hit.Break) board.Say(d.crit > 0 ? Ui.L("头盔击碎", "Helmet broken") : Ui.L("护甲击碎", "Armor broken"));
        }
        public void Kill(Health h, DamageInfo d)
        {
            var who = h.TryGetCharacter(); if (who == null) return; Kills++; KillSound.Hush(); float now = Time.time; chain = now - last > Chain ? 1 : chain + 1; last = now;
            bool boss = who.characterPreset != null && who.characterPreset.GetCharacterIcon() == Duckov.Utilities.GameplayDataSettings.UIStyle.BossCharacterIcon; facts.Kill(h, d, d.fromCharacter, who, boss, chain, board.Facts); hits.Show(KillFacts.Hit.None, true);
            board.Kill(who.characterPreset != null ? who.characterPreset.DisplayName : Ui.L("敌人", "Enemy"), Gained(), d.crit > 0, boss);
        }
        public void Tick() { facts.Watch(p.Duck); board.Tick(); hits.Tick(); }
    }
}
