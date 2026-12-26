using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What spells and abilities do with attackers and blockers that were already declared.</summary>
    internal static class BlockScripts
    {
        /// <summary>
        /// For "remove it from combat. Creatures it was blocking that had become blocked by only that creature this combat become unblocked."
        /// It does not help them that the others who blocked them are gone by now.
        /// </summary>
        /// <param name="countsEffects">False when only another creature keeps an attacker blocked, and not an effect that did it without one.</param>
        internal static void LeaveBlocks(EffectContext c, CardInstance creature, bool countsEffects)
        {
            var open = c.State.Combat?.FindBlockedBy(creature.InstanceId).Where(a => !a.WasBlockedByAnother(creature.InstanceId) && !(countsEffects && a.WasBlockedByEffect)).Select(a => a.CardId).ToList();
            c.Game.RemoveFromCombat(creature.InstanceId);
            if (open != null) c.Game.BecomeUnblocked(open);
        }

        /// <summary>The same, and then it blocks an attacking creature of your choice. That may be the one that it has just blocked.</summary>
        internal static IEnumerable<ChoiceRequest> BlockAnew(EffectContext c, CardSet cards, bool countsEffects, bool isOptional)
        {
            var creature = cards.Find(c).FirstOrDefault();
            if (creature == null) yield break;
            LeaveBlocks(c, creature, countsEffects);
            var attackers = c.State.Combat?.Attackers.Where(a => a.DefendingPlayerId == creature.ControllerId).Select(a => c.State.GetCard(a.CardId)).ToList();
            if (attackers == null || attackers.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"Which creature does {creature.Name} block?", attackers, "{0}", isOptional ? "None" : null);
            yield return ask;
            if (ask.CardId is int id) c.Game.LetBlock(creature.InstanceId, new[] { id });
        }

        /// <summary>Two blocking creatures change places, if each of them could block what the other blocks. (Sorrow's Path)</summary>
        internal static void SwapBlocks(EffectContext c, CardSet first, CardSet second)
        {
            var (one, two) = (first.Find(c).FirstOrDefault(), second.Find(c).FirstOrDefault());
            if (one == null || two == null) return;
            var (ofOne, ofTwo) = (FindBlocked(c.State, one), FindBlocked(c.State, two));
            if (!CouldBlock(c.State, one, ofTwo) || !CouldBlock(c.State, two, ofOne)) return;
            c.Game.RemoveFromCombat(one.InstanceId);
            c.Game.RemoveFromCombat(two.InstanceId);
            c.Game.LetBlock(one.InstanceId, ofTwo.Select(a => a.CardId).ToList());
            c.Game.LetBlock(two.InstanceId, ofOne.Select(a => a.CardId).ToList());
        }

        /// <summary>Two attackers exchange those who block them, but for whoever blocks both. The creatures have been blocking all along, so they do not block again. (General Jarkeld)</summary>
        internal static void SwapBlockers(EffectContext c, CardSet first, CardSet second)
        {
            var (one, two) = (FindAttack(c.State, first.Find(c)), FindAttack(c.State, second.Find(c)));
            if (one == null || two == null || !CouldBeBlocked(c.State, one, two.BlockerIds) || !CouldBeBlocked(c.State, two, one.BlockerIds)) return;
            var (ofOne, ofTwo) = (one.BlockerIds.Except(two.BlockerIds).ToList(), two.BlockerIds.Except(one.BlockerIds).ToList());
            foreach (var id in ofOne) c.Game.StopBlocking(id, one.CardId);
            foreach (var id in ofTwo) c.Game.StopBlocking(id, two.CardId);
            foreach (var id in ofOne) c.Game.LetBlock(id, new[] { two.CardId });
            foreach (var id in ofTwo) c.Game.LetBlock(id, new[] { one.CardId });
        }

        private static AttackingCreature FindAttack(GameState state, IEnumerable<CardInstance> cards) => state.Combat?.Attackers.FirstOrDefault(a => cards.Any(o => o.InstanceId == a.CardId));

        private static List<AttackingCreature> FindBlocked(GameState state, CardInstance blocker) => state.Combat.FindBlockedBy(blocker.InstanceId).ToList();

        /// <summary>
        /// Whether a creature could block all of these. Evasion counts, and how many it can block, but not what it would have to pay. In a band one
        /// is enough. If there is nothing left to block, it could.
        /// </summary>
        private static bool CouldBlock(GameState state, CardInstance blocker, IReadOnlyList<AttackingCreature> attacks)
        {
            var bands = attacks.GroupBy(a => a.Band ?? a.CardId).ToList();
            return bands.Count <= ActionRules.GetMostBlocks(blocker) && bands.All(b => b.Any(a => CanBlock(state, blocker.InstanceId, a)));
        }

        /// <summary>Whether all of these could block it together.</summary>
        private static bool CouldBeBlocked(GameState state, AttackingCreature attack, IReadOnlyList<int> blockerIds) => blockerIds.Count == 0 ||
            (blockerIds.All(id => CanBlock(state, id, attack)) && ActionRules.GetCrowdError(state, attack.DefendingPlayerId, state.GetCard(attack.CardId), blockerIds.Count) == null);

        private static bool CanBlock(GameState state, int blockerId, AttackingCreature attack) =>
            ActionRules.GetBlockerError(state, attack.DefendingPlayerId, new BlockDeclaration(blockerId, attack.CardId)) == null;

        /// <summary>"Exchange its power and the power of target creature it's blocking until end of combat." What else changes them counts after that.</summary>
        internal static void ExchangePower(EffectContext c, CardSet with)
        {
            if (!c.IsSourceStillThere || !(with.Find(c).FirstOrDefault() is CardInstance other)) return;
            var (own, theirs) = (c.Source.Power, other.Power);
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { c.Source }, new Modification { SetPower = theirs }, Duration.EndOfCombat, c.ControllerId));
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { other }, new Modification { SetPower = own }, Duration.EndOfCombat, c.ControllerId));
        }

        /// <summary>
        /// The opponent who attacks gets control of this creature until end of combat, and it attacks one of those whom that opponent attacks. It was
        /// never declared, so nothing triggers for it. (Tahngarth, First Mate)
        /// </summary>
        internal static IEnumerable<ChoiceRequest> JoinAttack(EffectContext c)
        {
            var player = c.State.GetPlayer(c.Trigger.PlayerId.Value);
            if (!c.IsSourceStillThere || player.HasLost) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"Give {player.Name} control of {c.Source.Name} until end of combat? It attacks one of those whom {player.Name} attacks.", c.Source.InstanceId, "Give control", "Keep it");
            yield return ask;
            if (!ask.IsYes) yield break;
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { c.Source }, new Modification(), Duration.EndOfCombat, c.ControllerId) { NewControllerId = player.PlayerId });
            if (c.Source.ControllerId != player.PlayerId) yield break;
            var targets = c.State.Combat?.Attackers.Where(a => !a.HasLostTarget && a.CardId != c.Source.InstanceId && c.State.GetCard(a.CardId).ControllerId == player.PlayerId).Select(a => a.Target)
                .Where(t => t.PlayerId != null || c.State.GetCard(t.CardId.Value).IsPlaneswalker).Distinct().ToList();
            if (targets == null || targets.Count == 0) yield break;
            var whom = new ChoiceRequest(ChoiceType.Target, c.ControllerId, $"Whom does {c.Source.Name} attack?", targets.Select(t => new ChoiceOption(c.State.NameOf(t), t.CardId, t.PlayerId ?? 0) { Target = t }), c.Source.InstanceId);
            yield return whom;
            c.Game.PutIntoAttack(c.Source.InstanceId, whom.Answer.Target);
        }

        /// <summary>How many times the ability that is resolving has been activated this turn. A permanent that has left and come back is another one.</summary>
        internal static int CountActivations(EffectContext c)
        {
            var ability = c.Item.ManaAbility ?? c.Item.Ability;
            return c.State.History.Count(e => e.Card == c.Source && e.Snapshot?.ZoneChangeCount == c.Item.SourceSnapshot.ZoneChangeCount &&
                (e.Type == TriggerType.ActivatesAbility ? e.Item.Ability == ability : e.Type == TriggerType.ActivatesManaAbility && e.ManaAbility == ability));
        }
    }
}
