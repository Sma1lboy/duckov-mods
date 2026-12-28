using System;
using Duckov.UI.Animations;
using UnityEngine;

namespace TacticalLootUI
{
    /// <summary>主角的命中和击杀反馈。画面、事实判断、声音在 ../共用/击杀，分屏也用同一套。</summary>
    internal class KillFeed : MonoBehaviour
    {
        private const float Chain = 4.5f; private KillBoard board; private HitMark hits; private HitMarker old; private CanvasGroup oldFade; private readonly KillFacts facts = new KillFacts(); private FadeGroup hud; private float last = -99; private int chain;

        private void Awake()
        {
            board = new KillBoard(transform, 216, 1, 5); hud = GetComponent<FadeGroup>(); old = GetComponentInChildren<HitMarker>(true); if (old == null) return;
            hits = new HitMark(old.transform.parent); oldFade = old.GetComponent<CanvasGroup>(); if (oldFade == null) oldFade = old.gameObject.AddComponent<CanvasGroup>(); oldFade.ignoreParentGroups = false; oldFade.alpha = 0; // 原版的命中标记还在走，只是不画
        }
        private void OnEnable() { Health.OnDead += Kill; Health.OnHurt += Hurt; }
        private void OnDisable() { Health.OnDead -= Kill; Health.OnHurt -= Hurt; if (oldFade != null) oldFade.alpha = 1; board?.Off(); hits?.Off(); }
        /// <summary>分屏时每人画面里各有一套，这套不出声。</summary>
        private bool On => hud == null || hud.IsShown;
        private static bool Mine(DamageInfo d, Health h) => h != null && !h.IsMainCharacterHealth && d.fromCharacter != null && d.fromCharacter.IsMainCharacter;

        private void Hurt(Health h, DamageInfo d)
        {
            try
            {
                if (!On || !Mine(d, h)) return; KillSound.Hush(); var k = facts.Struck(h, d); if (k == KillFacts.Hit.None) return; hits?.Show(k, false); KillSound.Play(k == KillFacts.Hit.Break ? KillSound.Kind.Break : k == KillFacts.Hit.Head ? KillSound.Kind.Head : KillSound.Kind.Hit);
                if (k == KillFacts.Hit.Break) board.Say(d.crit > 0 ? Ui.L("头盔击碎", "Helmet broken") : Ui.L("护甲击碎", "Armor broken"));
            }
            catch (Exception e) { Fail(e); }
        }
        private void Kill(Health h, DamageInfo d)
        {
            try
            {
                if (!On || !Mine(d, h)) return; var who = h.TryGetCharacter(); if (who == null) return; KillSound.Hush(); float now = Time.time; chain = now - last > Chain ? 1 : chain + 1; last = now;
                bool boss = who.characterPreset != null && who.characterPreset.GetCharacterIcon() == Duckov.Utilities.GameplayDataSettings.UIStyle.BossCharacterIcon; facts.Kill(h, d, d.fromCharacter, who, boss, chain, board.Facts); hits?.Show(KillFacts.Hit.None, true);
                board.Kill(who.characterPreset != null ? who.characterPreset.DisplayName : Ui.L("敌人", "Enemy"), who.CharacterItem != null ? who.CharacterItem.GetInt("Exp") : 0, d.crit > 0, boss);
            }
            catch (Exception e) { Fail(e); }
        }
        private void Fail(Exception e) { Debug.LogError("[TacticalLootUI] 击杀反馈 " + e); enabled = false; }

        private void LateUpdate() { facts.Watch(CharacterMainControl.Main); board.Tick(); if (hits == null || old == null) return; hits.Root.localPosition = old.transform.localPosition; hits.Tick(); }
    }
}
