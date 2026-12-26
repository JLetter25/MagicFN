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
                new AttackingCreature(a.AttackerId, a.Target, ActionRules.GetDefendingPlayer(State, a.Target).Value, IsPlaneswalker(a.Target))).ToList();
            var defenders = State.TurnOrderFrom(player.PlayerId).Select(p => p.PlayerId)
                .Where(id => attackers.Any(a => a.DefendingPlayerId == id));
            var forced = attackers.Where(a => ActionRules.HasToAttack(State.GetCard(a.CardId))).Select(a => a.CardId).ToList();
            State.Combat = new CombatState(attackers, defenders);
            State.Combat.HadToAttack.UnionWith(forced);
            State.Combat.DeclaredPower = attackers.Sum(a => State.GetCard(a.CardId).Power);
            State.Touch();

            _tapping = attackers;
            foreach (var card in attackers.Select(a => State.GetCard(a.CardId)))
            {
                if (!card.HasKeyword(Keyword.Vigilance)) SetTapped(card, true);
            }
            _tapping = null;
            // The attackers are tapped before the cost is paid, so they cannot be tapped for it.
            var tax = ActionRules.GetAttackTax(State, action.Attacks);
            if (tax != null) StartProcess(player, PayToAttack(player, action, tax, attackers));
            else AnnounceAttack(player, action, attackers);
        }

        private IEnumerable<ChoiceRequest> PayToAttack(PlayerState player, DeclareAttackers action, Cost tax, List<AttackingCreature> attackers)
        {
            foreach (var request in PayForCombat(player, ActionRules.CreateAttackPayment(State, action, tax), "to attack")) yield return request;
            AnnounceAttack(player, action, attackers);
        }

        /// <summary>Pays what cards ask for attacks and blocks. For Phyrexian mana the player chooses between mana and life.</summary>
        private IEnumerable<ChoiceRequest> PayForCombat(PlayerState player, Announcement payment, string why)
        {
            var choices = payment.GetPhyrexianChoices(0).ToList();
            payment.PhyrexianPaidWithLife = choices.FirstOrDefault();
            if (choices.Count > 1)
            {
                var ask = new ChoiceRequest(ChoiceType.PhyrexianPayment, player.PlayerId, $"How do you want to pay {payment.Mana.Text} {why}?", choices.Select(n =>
                    new ChoiceOption(n == 0 ? "Pay all of it with mana" : $"Pay {n * ManaCost.LifePerPhyrexianSymbol} life for {Wording.Count(n, "symbol")}", value: n)), payment.Card.InstanceId);
                yield return ask;
                payment.PhyrexianPaidWithLife = ask.Value;
            }
            foreach (var request in TapForCost(player, payment)) yield return request;
            SpendMana(player, payment.FindPayment());
            PayLife(player, payment.Costs.Sum(c => c.Life) + payment.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol);
            WriteLog($"{player.Name} pays {string.Join(" and ", payment.Costs.Select(c => c.Text))} {why}.");
        }

        private void AnnounceAttack(PlayerState player, DeclareAttackers action, List<AttackingCreature> attackers)
        {
            Raise(new AttackersDeclared(player.PlayerId, action.Attacks), $"{player.Name}: {action.Describe(State)}.");

            foreach (var card in attackers.Select(a => State.GetCard(a.CardId)).Where(c => c.HasKeyword(Keyword.Decayed))) SacrificeAfterCombat(card);

            player.AttackedInLastTurn.UnionWith(action.Attacks.Where(a => a.Target.PlayerId != null).Select(a => a.Target.PlayerId.Value));
            player.AttacksInThisCombat.AddRange(action.Attacks.Where(a => a.Target.PlayerId != null).Select(a => (a.AttackerId, State.GetCard(a.AttackerId).ZoneChangeCount, a.Target.PlayerId.Value)));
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
            var tax = ActionRules.GetBlockTax(State, action.Blocks);
            if (tax != null) StartProcess(player, PayToBlock(player, action, tax));
            else AnnounceBlocks(player, action);
        }

        /// <summary>"You choose which creatures attack this turn." Whom they attack is up to their controller.</summary>
        private IEnumerable<ChoiceRequest> ChooseAttackers(int chooserId, PlayerState attacker)
        {
            var left = LegalActionGenerator.GetPossibleAttacks(State, attacker.PlayerId).Select(a => a.AttackerId).Distinct().Select(State.GetCard).ToList();
            var chosen = ActionRules.GetForcedAttackers(State, attacker.PlayerId).ToList();
            left.RemoveAll(chosen.Contains);
            for (var most = ActionRules.GetCombatLimit(State, "attack"); left.Count > 0 && chosen.Count < most;)
            {
                var names = chosen.Count == 0 ? "" : $" So far: {string.Join(", ", chosen.Select(c => c.Name))}.";
                var ask = ChoiceRequest.ForCards(chooserId, $"Which creatures of {attacker.Name} attack?{names}", left, "{0} attacks", chosen.Count == 0 ? "None" : "No more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(State.GetCard(ask.CardId.Value));
                left.Remove(State.GetCard(ask.CardId.Value));
            }
            if (chosen.Count > 1) chosen.RemoveAll(c => c.HasKeyword(Keyword.OnlyAttacksAlone));
            if (chosen.Count == 1 && chosen[0].HasKeyword(Keyword.CannotAttackAlone)) chosen.Clear();
            State.ChosenAttackers = chosen.Select(c => c.InstanceId).ToList();
            State.Touch();
            WriteLog($"{State.GetPlayer(chooserId).Name} chooses who attacks: {(chosen.Count == 0 ? "nobody" : string.Join(", ", chosen.Select(c => c.Name)))}.");
        }

        /// <summary>
        /// "You choose which creatures block this combat and how those creatures block", one creature after the other. Blocks that are not
        /// legal together have to be chosen once more, and after three tries the game leaves out what is too much.
        /// </summary>
        private IEnumerable<ChoiceRequest> ChooseBlocks(int chooserId, PlayerState defender)
        {
            string problem = null;
            for (var tries = 0; tries < 3; tries++)
            {
                var blocks = new List<BlockDeclaration>();
                foreach (var own in LegalActionGenerator.GetPossibleBlocks(State, defender.PlayerId).GroupBy(b => b.BlockerId).ToList())
                {
                    var (blocker, left) = (State.GetCard(own.Key), own.Select(b => State.GetCard(b.AttackerId)).ToList());
                    for (var i = 0; i < ActionRules.GetMostBlocks(blocker) && left.Count > 0; i++)
                    {
                        var ask = ChoiceRequest.ForCards(chooserId, $"{(problem == null ? "" : problem + " Choose again. ")}Which attacker does {blocker.Name} of {defender.Name} block?", left, "Block {0}", i == 0 ? "Don't block" : "Nothing more");
                        yield return ask;
                        if (ask.CardId == null) break;
                        blocks.Add(new BlockDeclaration(blocker.InstanceId, ask.CardId.Value));
                        left.Remove(State.GetCard(ask.CardId.Value));
                    }
                }
                var action = new DeclareBlockers(defender.PlayerId, blocks.ToArray());
                problem = ActionRules.GetBlockError(State, action);
                if (problem != null) continue;
                foreach (var request in FinishBlocks(defender, action)) yield return request;
                yield break;
            }
            foreach (var request in FinishBlocks(defender, LegalActionGenerator.GetSmallestBlock(State, defender.PlayerId))) yield return request;
        }

        private IEnumerable<ChoiceRequest> FinishBlocks(PlayerState player, DeclareBlockers action)
        {
            State.Combat.DefendersToDeclare.Remove(player.PlayerId);
            if (ActionRules.GetBlockTax(State, action.Blocks) is ManaCost tax) foreach (var request in PayToBlock(player, action, tax)) yield return request;
            else AnnounceBlocks(player, action);
        }

        private IEnumerable<ChoiceRequest> PayToBlock(PlayerState player, DeclareBlockers action, ManaCost tax)
        {
            foreach (var request in PayForCombat(player, ActionRules.CreateBlockPayment(State, action, tax), "to block")) yield return request;
            AnnounceBlocks(player, action);
        }

        private void AnnounceBlocks(PlayerState player, DeclareBlockers action)
        {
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

        private static bool HasFirstStrike(CardInstance card) => ActionRules.HasFirstStrike(card);
        private bool DealsDamageNow(CardInstance card) => ActionRules.DealsDamageNow(State, card);
        private bool IsPlaneswalker(GameTarget target) => target.CardId is int id && State.GetCard(id).IsPlaneswalker;

        /// <summary>
        /// Lets the attacking player divide the damage of every creature that is blocked by several others. After that the defending
        /// players do it for creatures that block several attackers. Trample over planeswalkers comes last of the attackers, because it
        /// counts what the others deal to the same planeswalker. In the same way a creature with trample counts what the others deal to a
        /// blocker that they share, so those are worked out one after the other.
        /// </summary>
        /// <returns>False when the player has to decide first.</returns>
        private bool AssignCombatDamage()
        {
            foreach (var attack in State.Combat.Attackers.Where(a => a.Assignment == null && a.BlockerIds.Count == 1 && DealsDamageNow(State.GetCard(a.CardId)) &&
                State.GetCard(a.CardId).HasKeyword(Keyword.Trample) && !ActionRules.DamagesAsUnblocked(State, a) && !ActionRules.TramplesOverPlaneswalker(State, a) &&
                State.Combat.FindBlockedBy(a.BlockerIds[0]).Skip(1).Any()))
            {
                attack.Assignment = LegalActionGenerator.GetDefaultAssignment(State, attack);
            }
            foreach (var attack in State.Combat.Attackers.Where(a => a.Assignment == null && (a.BlockerIds.Count > 1 || ActionRules.DamagesAsUnblocked(State, a) || ActionRules.TramplesOverPlaneswalker(State, a)))
                .OrderBy(a => ActionRules.TramplesOverPlaneswalker(State, a) ? 1 : 0).ToList())
            {
                var attacker = State.GetCard(attack.CardId);
                if (ActionRules.GetCombatDamage(State, attacker) <= 0 || !DealsDamageNow(attacker)) continue;
                if (_options.AutoAssignDamage || !ActionRules.CanDivideDamage(State, attack))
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
                    if (attack.IsBlocked || attack.Assignment != null)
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
