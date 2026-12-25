using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Attacks, blocks and combat damage.
    public sealed partial class GameEngine
    {
        private void ExecuteDeclareAttackers(PlayerState player, DeclareAttackers action)
        {
            State.HasTakenTurnBasedActions = true;
            if (action.Attacks.Count == 0) return;

            var attackers = action.Attacks.Select(a =>
                new AttackingCreature(a.AttackerId, a.Target, ActionRules.GetDefendingPlayer(State, a.Target).Value)).ToList();
            var defenders = State.TurnOrderFrom(player.PlayerId).Select(p => p.PlayerId)
                .Where(id => attackers.Any(a => a.DefendingPlayerId == id));
            var forced = attackers.Where(a => ActionRules.HasToAttack(State.GetCard(a.CardId))).Select(a => a.CardId).ToList();
            State.Combat = new CombatState(attackers, defenders);
            State.Combat.HadToAttack.UnionWith(forced);
            State.Touch();

            _tapping = attackers;
            foreach (var card in attackers.Select(a => State.GetCard(a.CardId)))
            {
                if (!card.HasKeyword(Keyword.Vigilance)) SetTapped(card, true);
            }
            _tapping = null;
            // The attackers are tapped before the cost is paid, so they cannot be tapped for it.
            var tax = ActionRules.GetAttackTax(State, action.Attacks);
            if (tax > 0) StartProcess(player, PayToAttack(player, action, tax, attackers));
            else AnnounceAttack(player, action, attackers);
        }

        private IEnumerable<ChoiceRequest> PayToAttack(PlayerState player, DeclareAttackers action, int tax, List<AttackingCreature> attackers)
        {
            var payment = ActionRules.CreateAttackPayment(State, action, tax);
            foreach (var request in TapForCost(player, payment)) yield return request;
            SpendMana(player, payment.FindPayment());
            WriteLog($"{player.Name} pays {{{tax}}} to attack.");
            AnnounceAttack(player, action, attackers);
        }

        private void AnnounceAttack(PlayerState player, DeclareAttackers action, List<AttackingCreature> attackers)
        {
            Raise(new AttackersDeclared(player.PlayerId, action.Attacks), $"{player.Name}: {action.Describe(State)}.");

            foreach (var card in attackers.Select(a => State.GetCard(a.CardId)).Where(c => c.HasKeyword(Keyword.Decayed))) SacrificeAfterCombat(card);

            // Once for "whenever you attack", and once for each creature.
            Trigger(new TriggerEvent(TriggerType.Attacks) { PlayerId = player.PlayerId, Moment = attackers });
            foreach (var attack in attackers)
            {
                Trigger(new TriggerEvent(TriggerType.Attacks) { Card = State.GetCard(attack.CardId), PlayerId = attack.DefendingPlayerId, DoneTo = attack.Target.PlayerId, Moment = attackers });
            }
        }

        private void ExecuteDeclareBlockers(PlayerState player, DeclareBlockers action)
        {
            State.Combat.DefendersToDeclare.Remove(player.PlayerId);
            foreach (var block in action.Blocks)
            {
                State.Combat.Attackers.First(a => a.CardId == block.AttackerId).AddBlocker(block.BlockerId);
            }
            State.Touch();
            Raise(new BlockersDeclared(player.PlayerId, action.Blocks),
                action.Blocks.Count == 0 ? null : $"{player.Name}: {action.Describe(State)}.");

            // "Whenever this blocks" happens once, also when it blocks several attackers (509.3a).
            foreach (var blocker in action.Blocks.Select(b => b.BlockerId).Distinct().Select(State.GetCard))
            {
                Trigger(new TriggerEvent(TriggerType.Blocks) { Card = blocker, PlayerId = player.PlayerId });
            }
            foreach (var block in action.Blocks)
            {
                Trigger(new TriggerEvent(TriggerType.IsBlockedBy) { Card = State.GetCard(block.AttackerId), Source = State.GetCard(block.BlockerId), PlayerId = player.PlayerId });
            }
            foreach (var attacker in action.Blocks.Select(b => b.AttackerId).Distinct().Select(State.GetCard))
            {
                Trigger(new TriggerEvent(TriggerType.BecomesBlocked) { Card = attacker, PlayerId = player.PlayerId, Moment = action });
            }
        }

        /// <summary>
        /// What stops being a creature stops fighting, and what stops being a planeswalker or battle is not attacked any
        /// more. This is no state-based action, but permanents only change while something resolves or a step ends.
        /// </summary>
        private void RemoveNoncreaturesFromCombat()
        {
            if (State.Combat == null) return;
            var fighters = State.Combat.Attackers.SelectMany(a => new[] { a.CardId }.Concat(a.BlockerIds)).Where(id => !State.GetCard(id).IsCreature);
            var attacked = State.Combat.Attackers.Where(a => !a.HasLostTarget && a.Target.CardId != null).Select(a => a.Target.CardId.Value)
                .Where(id => !State.GetCard(id).IsPlaneswalker && !State.GetCard(id).IsBattle);
            foreach (var id in fighters.Concat(attacked).Distinct().ToList()) State.Combat.Remove(id);
        }

        /// <summary>The first strike step is left out when it would make no difference.</summary>
        private bool NeedsFirstStrikeStep() =>
            State.Combat.Attackers.SelectMany(a => new[] { a.CardId }.Concat(a.BlockerIds)).Select(State.GetCard).Any(HasFirstStrike);

        private static bool HasFirstStrike(CardInstance card) => card.HasKeyword(Keyword.FirstStrike) || card.HasKeyword(Keyword.DoubleStrike);

        private bool DealsDamageNow(CardInstance card) => State.Step == TurnStep.FirstStrikeDamage
            ? HasFirstStrike(card)
            : !State.Combat.FirstStrikers.Contains(card.InstanceId) || card.HasKeyword(Keyword.DoubleStrike);

        /// <summary>
        /// Lets the attacking player divide the damage of every creature that is blocked by several others. After that the defending
        /// players do it for creatures that block several attackers.
        /// </summary>
        /// <returns>False when the player has to decide first.</returns>
        private bool AssignCombatDamage()
        {
            foreach (var attack in State.Combat.Attackers.Where(a => a.Assignment == null && (a.BlockerIds.Count > 1 || ActionRules.DamagesAsUnblocked(State, a))))
            {
                var attacker = State.GetCard(attack.CardId);
                if (ActionRules.GetCombatDamage(State, attacker) <= 0 || !DealsDamageNow(attacker)) continue;
                if (_options.AutoAssignDamage)
                {
                    attack.Assignment = LegalActionGenerator.GetDefaultAssignment(State, attack);
                    continue;
                }
                State.AssigningCardId = attack.CardId;
                WaitFor(DecisionType.AssignDamage, State.GetPlayer(attacker.ControllerId));
                return false;
            }
            foreach (var blocker in State.Combat.Attackers.SelectMany(a => a.BlockerIds).Distinct().Where(id => !State.Combat.BlockerAssignments.ContainsKey(id)).Select(State.GetCard))
            {
                if (State.Combat.FindBlockedBy(blocker.InstanceId).Count() < 2 || ActionRules.GetCombatDamage(State, blocker) <= 0 || !DealsDamageNow(blocker)) continue;
                if (_options.AutoAssignDamage) continue; // The usual division counts when there is no other.
                State.AssigningCardId = blocker.InstanceId;
                WaitFor(DecisionType.AssignDamage, State.GetPlayer(blocker.ControllerId));
                return false;
            }
            return true;
        }

        /// <summary>All combat damage is worked out first and then dealt at once.</summary>
        private void DealCombatDamage()
        {
            var hits = new List<(CardInstance Source, GameTarget Target, int Amount)>();
            foreach (var attack in State.Combat.Attackers)
            {
                var attacker = State.GetCard(attack.CardId);
                if (DealsDamageNow(attacker))
                {
                    if (attack.IsBlocked)
                    {
                        var parts = attack.Assignment ?? LegalActionGenerator.GetDefaultAssignment(State, attack);
                        hits.AddRange(parts.Select(p => (attacker, p.Target, p.Amount)));
                    }
                    else if (ActionRules.CanDamageTarget(State, attack))
                    {
                        // Otherwise the attacked permanent or player is gone by now.
                        hits.Add((attacker, attack.Target, ActionRules.GetCombatDamage(State, attacker)));
                    }
                }
                attack.Assignment = null;
            }
            foreach (var blocker in State.Combat.Attackers.SelectMany(a => a.BlockerIds).Distinct().Select(State.GetCard).Where(DealsDamageNow))
            {
                var parts = State.Combat.BlockerAssignments.TryGetValue(blocker.InstanceId, out var chosen) ? chosen : LegalActionGenerator.GetDefaultAssignment(State, blocker.InstanceId);
                hits.AddRange(parts.Select(p => (blocker, p.Target, p.Amount)));
            }
            State.Combat.BlockerAssignments.Clear();

            if (State.Step == TurnStep.FirstStrikeDamage)
            {
                var fighters = State.Combat.Attackers.SelectMany(a => new[] { a.CardId }.Concat(a.BlockerIds));
                State.Combat.FirstStrikers.UnionWith(fighters.Where(id => HasFirstStrike(State.GetCard(id))));
            }
            DealDamageTogether(hits, isCombatDamage: true);
        }
    }
}
