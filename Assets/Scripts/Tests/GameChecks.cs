using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Tests
{
    /// <summary>
    /// What has to be true in every game, whatever the cards are. The random games of the tests and of DotNet/Commander.Tools
    /// check it after every action.
    /// </summary>
    internal static class GameChecks
    {
        /// <summary>Whether it is under or over another card because of mutate, and so has no place of its own.</summary>
        private static bool IsPart(GameState state, CardInstance card) => card.Zone == ZoneType.Merged &&
            state.Cards.Any(h => h.MergedCards.Contains(card) && (h.Zone == ZoneType.Battlefield || h.Zone == ZoneType.PhasedOut));

        /// <summary>What has to be true whenever a player decides something. Null when everything is in order.</summary>
        /// <param name="state">The game.</param>
        /// <param name="isDraw">True when the loop guard has ended the game. Then several players may be left.</param>
        internal static string FindProblem(GameState state, bool isDraw = false)
        {
            var seen = new HashSet<int>();
            foreach (var card in state.Stack.Where(i => i.Kind == StackItemKind.Spell).Select(i => state.GetCard(i.SourceCardId)))
            {
                if (card.Zone != ZoneType.Stack || !seen.Add(card.InstanceId)) return $"{card} is on the stack but says {card.Zone}.";
            }
            foreach (var player in state.Players)
            {
                foreach (var zone in new[] { ZoneType.Library, ZoneType.Hand, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Command })
                {
                    foreach (var card in player.GetZone(zone))
                    {
                        if (card.Zone != zone || card.HasLeftGame) return $"{card} is listed in {zone} but says {card.Zone}.";
                        if (!seen.Add(card.InstanceId)) return $"{card} is in two places.";
                        if ((zone == ZoneType.Battlefield ? card.ControllerId : card.OwnerId) != player.PlayerId) return $"{card} is with the wrong player.";
                        if (player.HasLost && !state.IsGameOver) return $"{card} is still there although {player.Name} has left.";
                        if (state.GetPlayer(card.OwnerId).HasLost && !state.IsGameOver) return $"{card} is still there although its owner has left.";
                    }
                }
            }
            // A token does not count, because it is nowhere yet while its player chooses something "as it enters". A countered spell is off the stack while its owner decides where it goes.
            var lost = state.Cards.FirstOrDefault(c => !c.HasLeftGame && !c.IsToken && c.Zone != ZoneType.PhasedOut && !IsPart(state, c) && !seen.Contains(c.InstanceId) &&
                !(c.Zone == ZoneType.Stack && state.HeldEvents.Any(e => e.Contains(c))));
            if (lost != null) return $"{lost} is in no zone at all.";
            if (!state.IsGameOver && state.Stack.Any(i => state.GetPlayer(i.ControllerId).HasLost)) return "Something of a player who left is on the stack.";

            if (state.IsGameOver) return state.LivingPlayers.Count() > 1 && !isDraw ? "The game ended with several players left." : null;
            if (state.GetPlayer(state.DecisionPlayerId).HasLost) return "The game waits for somebody who has left.";
            if (state.LivingPlayers.Count() < 2) return "The game goes on with a single player.";
            if (state.Phase != TurnPhase.Combat && state.Combat != null) return "There is combat outside the combat phase.";
            foreach (var attack in state.Combat?.Attackers ?? Array.Empty<AttackingCreature>())
            {
                if (state.GetCard(attack.CardId).ControllerId != state.ActivePlayerId) return "Somebody attacks outside their turn.";
                if (attack.BlockerIds.Any(id => state.GetCard(id).ControllerId != attack.DefendingPlayerId)) return "Somebody blocks an attack on somebody else.";
                if (attack.BlockerIds.Append(attack.CardId).Any(id => state.GetCard(id).Zone != ZoneType.Battlefield)) return "Something fights that is not on the battlefield.";
            }

            // State-based actions and waiting triggers come before anybody gets priority.
            return state.Decision == DecisionType.Priority ? FindUncheckedState(state) : null;
        }

        private static string FindUncheckedState(GameState state)
        {
            if (state.Step == TurnStep.Untap) return "Somebody has priority in the untap step.";
            if (state.PendingTriggers.Count > 0) return "A triggered ability has not been put on the stack.";
            foreach (var player in state.LivingPlayers)
            {
                var canLose = !state.FindRules(RuleType.CannotLoseTheGame, player).Any();
                if (canLose && ((player.Life <= 0 && !state.FindRules(RuleType.SurvivesWithoutLife, player).Any()) || player.PoisonCounters >= MatchRules.OfficialPoison)) return $"{player.Name} should have lost.";
                if (canLose && player.CommanderDamageReceivedByCardId.Values.Any(d => d >= MatchRules.OfficialCommanderDamage)) return $"{player.Name} should have lost to a commander.";
                if (!state.FindRules(RuleType.IgnoresLegendRule, player).Any() && player.Battlefield.Where(c => c.Effective.HasType("Legendary")).GroupBy(c => c.Name).Any(g => g.Count() > 1)) return $"{player.Name} has the same legend twice.";
                if (player.Hand.Concat(player.Graveyard).Concat(player.Exile).Concat(player.Library).Any(c => c.IsToken && !state.Battlefield.Any(o => o.PreparedCopyId == c.InstanceId))) return "A token exists outside the battlefield.";
            }
            if (state.Battlefield.Count(c => c.Effective.HasType("World")) > 1) return "There are two worlds.";
            foreach (var card in state.Battlefield)
            {
                if (!card.Effective.IsPermanent) return $"{card} is an instant or sorcery on the battlefield.";
                if (card.IsCreature && card.Toughness <= 0) return $"{card} should have died with toughness {card.Toughness}.";
                if (card.IsCreature && card.DamageMarked > 0 && card.DamageMarked >= ActionRules.GetDamageToDie(card) && !card.HasKeyword(Keyword.Indestructible)) return $"{card} should have died of its damage.";
                if (card.IsPlaneswalker && card.Loyalty <= 0 && !state.FindRules(RuleType.SurvivesWithoutLoyalty, state.GetPlayer(card.ControllerId)).Any()) return $"{card} has no loyalty.";
                if (card.GetCounters(CounterType.PlusOnePlusOne) > 0 && card.GetCounters(CounterType.MinusOneMinusOne) > 0) return $"{card} has opposite counters.";
                if (card.IsAura && card.AttachedToId == null && card.AttachedToPlayerId == null) return $"{card} enchants nothing.";
                // Animate Dead enchants a card in a graveyard until its ability resolves.
                var hostZone = card.EnchantsOnly == null && card.Face.Behavior.Enchant?.Zone == ZoneType.Graveyard ? ZoneType.Graveyard : ZoneType.Battlefield;
                if (card.AttachedToId is int host && state.GetCard(host).Zone != hostZone) return $"{card} is attached to something that is gone.";
            }
            return null;
        }
    }
}
