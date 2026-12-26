using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Attacks, blocks and combat damage.
    public sealed partial class GameEngine
    {
        private void ExecuteDeclareAttackers(PlayerState player, DeclareAttackers action)
        {
            if (action.PaysByHand && ActionRules.GetAttackTax(State, action.Attacks) is Cost price && ActionRules.CreateAttackPayment(State, action, price) is var payment && ManaByHand.IsWanted(State, player, payment))
            {
                StartProcess(player, PayByHandToAttack(player, action, payment));
                return;
            }
            var attackers = BeginAttack(player, action);
            if (attackers.Count == 0) return;
            // The attackers are tapped before the cost is paid, so they cannot be tapped for it.
            var tax = ActionRules.GetAttackTax(State, action.Attacks);
            if (tax != null || CanFormBands(attackers) || attackers.Any(a => FindAttackOffers(State.GetCard(a.CardId)).Any())) StartProcess(player, PayToAttack(player, action, tax, attackers));
            else AnnounceAttack(player, action, attackers);
        }

        /// <summary>The attack is declared, but not paid for yet.</summary>
        private List<AttackingCreature> BeginAttack(PlayerState player, DeclareAttackers action)
        {
            State.HasTakenTurnBasedActions = true;
            if (action.Attacks.Count == 0)
            {
                Trigger(new TriggerEvent(TriggerType.AttackersWereDeclared) { PlayerId = player.PlayerId });
                return new List<AttackingCreature>();
            }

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
                if (ActionRules.TapsToAttack(State, card)) SetTapped(card, true);
            }
            _tapping = null;
            return attackers;
        }

        /// <summary>
        /// The player makes some of the mana for the attack themselves. That comes before everything else, because until it is paid they can take the
        /// attack back. The mana that they have made stays in their pool.
        /// </summary>
        private IEnumerable<ChoiceRequest> PayByHandToAttack(PlayerState player, DeclareAttackers action, Announcement payment)
        {
            var (price, agreed) = (Wording.DescribePayment(string.Join(" and ", payment.Costs.Select(c => c.Text))), new Outcome());
            foreach (var request in AskToPay(() => payment, $"{price} to attack?", price, CreateCancel(), agreed)) yield return request;
            if (!agreed.IsSuccess) yield break;
            foreach (var request in PayForCombat(player, payment, "to attack")) yield return request;
            // The cost stays the same, but what was sacrificed for the mana does not attack (508.1k).
            action = new DeclareAttackers(player.PlayerId, action.Attacks.Where(a => State.GetCard(a.AttackerId) is var card && card.Zone == ZoneType.Battlefield && card.ControllerId == player.PlayerId).ToArray());
            var attackers = BeginAttack(player, action);
            if (attackers.Count > 0) foreach (var request in PayToAttack(player, action, null, attackers)) yield return request;
        }

        private IEnumerable<ChoiceRequest> PayToAttack(PlayerState player, DeclareAttackers action, Cost tax, List<AttackingCreature> attackers)
        {
            foreach (var request in FormBands(player, attackers)) yield return request;
            if (tax != null) foreach (var request in PayForCombat(player, ActionRules.CreateAttackPayment(State, action, tax), "to attack")) yield return request;
            // Then what the player may pay as a creature attacks (508.1g). "When you do" triggers together with "whenever this creature attacks" (508.2b).
            foreach (var attack in attackers)
            {
                var card = State.GetCard(attack.CardId);
                foreach (var offer in FindAttackOffers(card).ToList())
                {
                    // It needs a source and a controller like any ability, but it never goes on the stack.
                    var item = new StackItem(State.NextId++, StackItemKind.Ability, player.PlayerId, card)
                    {
                        SourceSnapshot = new CardSnapshot(card), Trigger = new TriggerEvent(TriggerType.Attacks) { Card = card, PlayerId = attack.DefendingPlayerId, DoneTo = attack.Target.PlayerId, Moment = attackers }
                    };
                    foreach (var request in offer.AsItAttacks.Run(new EffectContext(this, item, Array.Empty<GameTarget>()))) yield return request;
                }
            }
            AnnounceAttack(player, action, attackers);
        }

        private IEnumerable<StaticAbility> FindAttackOffers(CardInstance card) =>
            card.Effective.Statics.Where(s => s.AsItAttacks != null && s.Condition?.IsMet(new EffectContext(State, card, card.ControllerId)) != false);

        /// <summary>Pays what cards ask for attacks and blocks.</summary>
        private IEnumerable<ChoiceRequest> PayForCombat(PlayerState player, Announcement payment, string why)
        {
            foreach (var request in ChooseLife(player, payment, why)) yield return request;
            foreach (var request in TapForCost(player, payment)) yield return request;
            SpendMana(player, payment.FindPayment());
            PayLife(player, payment.Costs.Sum(c => c.Life) + payment.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol);
            WriteLog($"{player.Name} pays {string.Join(" and ", payment.Costs.Select(c => c.Text))} {why}.");
        }

        /// <summary>For Phyrexian mana the player chooses between mana and life, if both are possible.</summary>
        private static IEnumerable<ChoiceRequest> ChooseLife(PlayerState player, Announcement payment, string why)
        {
            var choices = payment.GetPhyrexianChoices(0).ToList();
            payment.PhyrexianPaidWithLife = choices.FirstOrDefault();
            if (choices.Count < 2) yield break;
            var ask = new ChoiceRequest(ChoiceType.PhyrexianPayment, player.PlayerId, $"How do you want to pay {payment.Mana.Text} {why}?", choices.Select(n =>
                new ChoiceOption(n == 0 ? "Pay all of it with mana" : $"Pay {n * ManaCost.LifePerPhyrexianSymbol} life for {Wording.Count(n, "symbol")}", value: n)), payment.Card.InstanceId);
            yield return ask;
            payment.PhyrexianPaidWithLife = ask.Value;
        }

        private void AnnounceAttack(PlayerState player, DeclareAttackers action, List<AttackingCreature> attackers)
        {
            Raise(new AttackersDeclared(player.PlayerId, action.Attacks), $"{player.Name}: {action.Describe(State)}.");
            foreach (var band in attackers.Where(a => a.Band != null).GroupBy(a => a.Band)) WriteLog($"{NameAll(band)} attack as a band.");

            foreach (var card in attackers.Select(a => State.GetCard(a.CardId)).Where(c => c.HasKeyword(Keyword.Decayed))) SacrificeAfterCombat(card);

            player.AttackedInLastTurn.UnionWith(action.Attacks.Where(a => a.Target.PlayerId != null).Select(a => a.Target.PlayerId.Value));
            player.AttacksInThisCombat.AddRange(action.Attacks.Where(a => a.Target.PlayerId != null).Select(a => (a.AttackerId, State.GetCard(a.AttackerId).ZoneChangeCount, a.Target.PlayerId.Value)));
            // Once for "whenever you attack", and once for each creature.
            Trigger(new TriggerEvent(TriggerType.Attacks) { PlayerId = player.PlayerId, Moment = attackers });
            foreach (var attack in attackers)
            {
                Trigger(new TriggerEvent(TriggerType.Attacks)
                {
                    Card = State.GetCard(attack.CardId), PlayerId = attack.DefendingPlayerId, DoneTo = attack.Target.PlayerId, IsToPlaneswalker = attack.IsAtPlaneswalker, Moment = attackers
                });
            }
            Trigger(new TriggerEvent(TriggerType.AttackersWereDeclared) { PlayerId = player.PlayerId });
        }

        private void ExecuteDeclareBlockers(PlayerState player, DeclareBlockers action)
        {
            var tax = ActionRules.GetBlockTax(State, action.Blocks);
            if (tax != null && action.PaysByHand && ActionRules.CreateBlockPayment(State, action, tax) is var payment && ManaByHand.IsWanted(State, player, payment))
            {
                StartProcess(player, PayByHandToBlock(player, action, payment));
                return;
            }
            State.Combat.DefendersToDeclare.Remove(player.PlayerId);
            if (tax != null) StartProcess(player, PayToBlock(player, action, tax));
            else AnnounceBlocks(player, action);
        }

        /// <summary>See <see cref="PayByHandToAttack"/>.</summary>
        private IEnumerable<ChoiceRequest> PayByHandToBlock(PlayerState player, DeclareBlockers action, Announcement payment)
        {
            var (price, agreed) = (Wording.DescribePayment(payment.Costs[0].Text), new Outcome());
            foreach (var request in AskToPay(() => payment, $"{price} to block?", price, CreateCancel(), agreed)) yield return request;
            if (!agreed.IsSuccess) yield break;
            State.Combat.DefendersToDeclare.Remove(player.PlayerId);
            foreach (var request in PayForCombat(player, payment, "to block")) yield return request;
            // What was sacrificed for the mana does not block (509.1g), and nobody blocks what is gone.
            bool IsThere(int id) => State.GetCard(id).Zone == ZoneType.Battlefield;
            AnnounceBlocks(player, new DeclareBlockers(player.PlayerId, action.Blocks.Where(b => IsThere(b.BlockerId) && State.GetCard(b.BlockerId).ControllerId == player.PlayerId && State.Combat.Attackers.Any(a => a.CardId == b.AttackerId)).ToArray()));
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
            // Whoever blocks one of a band blocks all of it.
            var blocks = action.Blocks.SelectMany(b => AddBlocks(b.BlockerId, State.Combat.Attackers.First(a => a.CardId == b.AttackerId))).ToArray();
            State.Touch();
            Raise(new BlockersDeclared(player.PlayerId, blocks), blocks.Length == 0 ? null : $"{player.Name}: {new DeclareBlockers(player.PlayerId, blocks).Describe(State)}.");

            // "Whenever this blocks" happens once, also when it blocks several attackers (509.3a).
            foreach (var blocker in blocks.Select(b => b.BlockerId).Distinct().Select(State.GetCard))
            {
                Trigger(new TriggerEvent(TriggerType.Blocks) { Card = blocker, PlayerId = player.PlayerId });
            }
            TriggerBlocks(player.PlayerId, blocks, blocks.Select(b => b.AttackerId), action);
        }

        /// <summary>
        /// What stops being a creature stops fighting, and what stops being a planeswalker or battle is not attacked any
        /// more. This is no state-based action, but permanents only change while something resolves or a step ends.
        /// </summary>
        private void RemoveNoncreaturesFromCombat()
        {
            if (State.Combat == null) return;
            var fighters = State.Combat.Fighters.Where(id => !State.GetCard(id).IsCreature);
            var attacked = State.Combat.Attackers.Where(a => !a.HasLostTarget && a.Target.CardId != null).Select(a => a.Target.CardId.Value)
                .Where(id => !State.GetCard(id).IsPlaneswalker && !State.GetCard(id).IsBattle);
            foreach (var id in fighters.Concat(attacked).Distinct().ToList()) State.Combat.Remove(id);
        }

        /// <summary>Without first strike and double strike there is only one step for damage (510.4).</summary>
        private bool NeedsFirstStrikeStep() => State.Combat.Fighters.Select(State.GetCard).Any(HasFirstStrike);

        private static bool HasFirstStrike(CardInstance card) => ActionRules.HasFirstStrike(card);
        private bool DealsDamageNow(CardInstance card) => ActionRules.DealsDamageNow(State, card);
        private bool IsPlaneswalker(GameTarget target) => target.CardId is int id && State.GetCard(id).IsPlaneswalker;

        /// <summary>
        /// Lets the attacking player divide the damage of every creature that is blocked by several others. After that the defending
        /// players do it for creatures that block several attackers. Trample over planeswalkers comes last of the attackers, because it
        /// counts what the others deal to the same planeswalker. In the same way a creature with trample counts what the others deal to a
        /// blocker that they share. See <see cref="CombatDivision"/>. With banding it is the other player (<see cref="Banding"/>). What the defending
        /// player divides comes first, because creatures with trample may count that, too.
        /// </summary>
        /// <returns>False when the player has to decide first.</returns>
        private bool AssignCombatDamage()
        {
            foreach (var attack in State.Combat.Attackers.Where(a => a.Assignment == null && a.IsBlocked && (a.BlockerIds.Count > 1 || ActionRules.CanGoBeyondBlockers(State, a)))
                .Concat(State.Combat.Attackers.Where(a => a.Assignment == null && !a.IsBlocked && ActionRules.TramplesOverPlaneswalker(State, a)))
                .OrderBy(a => Banding.IsLeftToDefender(State, a) ? 0 : ActionRules.TramplesOverPlaneswalker(State, a) ? 3 : a.BlockerIds.Count > 1 || ActionRules.DamagesAsUnblocked(State, a) ? 2 : 1).ToList())
            {
                var attacker = State.GetCard(attack.CardId);
                if (ActionRules.GetCombatDamage(State, attacker) <= 0 || !DealsDamageNow(attacker)) continue;
                if (_options.AutoAssignDamage || !ActionRules.CanDivideDamage(State, attack))
                {
                    attack.Assignment = LegalActionGenerator.GetDefaultAssignment(State, attack);
                    continue;
                }
                State.AssigningCardId = attack.CardId;
                WaitFor(DecisionType.AssignDamage, State.GetPlayer(Banding.FindDivider(State, attack.CardId)));
                return false;
            }
            foreach (var blocker in State.Combat.Attackers.SelectMany(a => a.BlockerIds).Distinct().Where(id => !State.Combat.BlockerAssignments.ContainsKey(id)).Select(State.GetCard))
            {
                if (State.Combat.FindBlockedBy(blocker.InstanceId).Count() < 2 || ActionRules.GetCombatDamage(State, blocker) <= 0 || !DealsDamageNow(blocker)) continue;
                if (_options.AutoAssignDamage)
                {
                    State.Combat.BlockerAssignments[blocker.InstanceId] = LegalActionGenerator.GetDefaultAssignment(State, blocker.InstanceId);
                    continue;
                }
                State.AssigningCardId = blocker.InstanceId;
                WaitFor(DecisionType.AssignDamage, State.GetPlayer(Banding.FindDivider(State, blocker.InstanceId)));
                return false;
            }
            return true;
        }

        /// <summary>
        /// Asks how much each one gets, beginning with what goes beyond the blockers. Only what is allowed is offered: nothing goes beyond
        /// them before each has enough to die (702.19b), and the last one gets what is left.
        /// </summary>
        private IEnumerable<ChoiceRequest> DivideDamage(PlayerState player, int creatureId)
        {
            var creature = State.GetCard(creatureId);
            var attack = State.Combat.Attackers.FirstOrDefault(a => a.CardId == creatureId);
            var shares = ActionRules.GetDamageShares(State, creatureId).OrderByDescending(s => s.Level).ToList();
            var left = ActionRules.GetCombatDamage(State, creature);
            var parts = new List<DamageAssignment>();
            var isBeyond = false;
            var isShared = attack != null && CombatDivision.IsShared(State, attack);
            for (var i = 0; i < shares.Count; i++)
            {
                var (target, needs, level) = shares[i];
                var least = isBeyond ? needs : 0;
                var most = Math.Max(0, left - shares.Skip(i + 1).Where(s => isBeyond || s.Level < level).Sum(s => s.Needs));
                var amounts = i == shares.Count - 1 ? new List<int> { left }
                    : isShared ? CombatDivision.FindAmounts(State, attack, parts, target, shares.Skip(i + 1).Select(s => s.Target).ToList(), left)
                    : Enumerable.Range(least, Math.Max(1, most - least + 1)).ToList();
                var share = amounts.DefaultIfEmpty(most).Last();
                if (amounts.Count > 1)
                {
                    var name = State.NameOf(target);
                    var numbers = amounts.Select(n => new ChoiceOption($"{n} for {name}{(level == 0 && n > 0 && n == needs ? " (lethal)" : "")}", value: n));
                    var ask = new ChoiceRequest(ChoiceType.CombatDamage, player.PlayerId, $"{creature.Name}: how much of the {left} damage {(level > 0 ? "goes on to" : "for")} {name}?", numbers.Concat(new[] { CreateCancel() }), creatureId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break; // Then the usual divisions are offered again.
                    share = ask.Value;
                }
                isBeyond |= level > 0 && share > 0;
                if (share > 0) parts.Add(new DamageAssignment(target, share));
                left -= share;
            }
            if (attack != null) attack.Assignment = parts;
            else State.Combat.BlockerAssignments[creatureId] = parts;
        }

        /// <summary>All combat damage is worked out first and then dealt at once.</summary>
        private void DealCombatDamage()
        {
            var hits = new List<DamagePart>();
            foreach (var attack in State.Combat.Attackers)
            {
                var attacker = State.GetCard(attack.CardId);
                if (DealsDamageNow(attacker))
                {
                    if (attack.IsBlocked || attack.Assignment != null)
                    {
                        var parts = attack.Assignment ?? LegalActionGenerator.GetDefaultAssignment(State, attack);
                        hits.AddRange(parts.Select(p => new DamagePart(attacker, p.Target, p.Amount)));
                    }
                    else if (ActionRules.CanDamageTarget(State, attack))
                    {
                        // Otherwise the attacked permanent or player is gone by now.
                        hits.Add(new DamagePart(attacker, attack.Target, ActionRules.GetCombatDamage(State, attacker)));
                    }
                }
                attack.Assignment = null;
            }
            foreach (var blocker in State.Combat.Attackers.SelectMany(a => a.BlockerIds).Distinct().Select(State.GetCard).Where(DealsDamageNow))
            {
                var parts = State.Combat.BlockerAssignments.TryGetValue(blocker.InstanceId, out var chosen) ? chosen : LegalActionGenerator.GetDefaultAssignment(State, blocker.InstanceId);
                hits.AddRange(parts.Select(p => new DamagePart(blocker, p.Target, p.Amount)));
            }
            State.Combat.BlockerAssignments.Clear();

            if (State.Step == TurnStep.FirstStrikeDamage)
            {
                State.Combat.FirstStrikers.UnionWith(State.Combat.Fighters.Where(id => HasFirstStrike(State.GetCard(id))));
            }
            DealDamage(hits, isCombatDamage: true);
        }
    }
}
