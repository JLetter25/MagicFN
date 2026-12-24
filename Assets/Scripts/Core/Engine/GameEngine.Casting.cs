using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Playing lands, making mana, casting spells, activating abilities, and paying for all of it.
    public sealed partial class GameEngine
    {
        private IEnumerable<ChoiceRequest> ExecutePlayLand(PlayerState player, PlayLand action)
        {
            var card = State.GetCard(action.CardId);
            player.LandsPlayedThisTurn++;
            return EnterBattlefield(card, player.PlayerId, false, action.FaceIndex,
                text: $"{player.Name} plays {card.GetFace(action.FaceIndex).Name}.");
        }

        private IEnumerable<ChoiceRequest> UseManaAbility(PlayerState player, CardInstance card, ManaOption option)
        {
            CardInstance sacrificed = null;
            if (option.Sacrifice != null)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{card.Name}: choose what to sacrifice for mana.",
                    ActionRules.GetSacrificesForMana(State, player, card, option), "Sacrifice {0}");
                yield return ask;
                sacrificed = State.GetCard(ask.CardId.Value);
            }

            // What the permanent looks like has to be known before it is tapped or sacrificed.
            var mana = ManaPlanner.GetMana(State, player, card, option).ToList();

            if (option.Cost != null && option.Cost.TryPay(player.ManaPool, new PaymentTerms { Purpose = ManaPurpose.Activate(card) }, out var payment))
            {
                player.ManaPool.Spend(payment);
            }
            if (option.TapsSource) SetTapped(card, true);
            ChangeLife(player, -option.LifeCost);

            foreach (var unit in mana) player.ManaPool.Add(unit);
            var types = mana.Select(u => u.Type).ToList();
            Raise(new ManaAdded(player.PlayerId, card.InstanceId, types),
                $"{player.Name} {(option.TapsSource ? "taps" : "uses")} {card.Name} for {ManaCost.Format(types)}.");
            DealDamage(card, GameTarget.Player(player.PlayerId), option.DamageToController, isCombatDamage: false);
            if (option.SacrificesSource) SacrificeCards(new[] { card });
            if (sacrificed != null) SacrificeCards(new[] { sacrificed });
        }

        // ---------------------------------------------------------------- Spells and activated abilities

        /// <summary>
        /// Asks for everything that is still open and only then moves the card and takes the payment. Until that
        /// point the player can take the spell back, and nothing has happened.
        /// </summary>
        private IEnumerable<ChoiceRequest> Cast(PlayerState player, CastSpell action)
        {
            var card = State.GetCard(action.CardId);
            var ways = ActionRules.GetWaysToCast(State, player, card, action).Where(w => w.FindProblem() == null &&
                ActionRules.GetGivenChoicesError(w, action.Targets, action.Modes, action.X, action.PhyrexianPaidWithLife) == null).ToList();
            var spell = ways[0];
            if (ways.Count > 1)
            {
                var options = ways.Select((w, i) => new ChoiceOption(DescribeWay(w), value: i)).Concat(new[] { CreateCancel() });
                var ask = new ChoiceRequest(ChoiceType.CastingOption, player.PlayerId, $"How do you want to cast {spell.Face.Name}?", options, card.InstanceId);
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                spell = ways[ask.Value];
            }

            var choices = new Outcome();
            foreach (var request in MakeChoices(spell, action.Modes, action.X, action.Targets, action.PhyrexianPaidWithLife, true, choices)) yield return request;
            if (!choices.IsSuccess) yield break;
            foreach (var request in TapForCost(player, spell)) yield return request;
            var payment = spell.FindPayment();
            if (payment == null) yield break;

            KeepPriority(player);
            player.ManaPool.Spend(payment);
            var isFromCommandZone = card.Zone == ZoneType.Command;
            MoveCard(card, ZoneType.Stack, faceIndex: action.FaceIndex);
            card.SpellX = spell.X;
            card.IsExiledFromStack = spell.Option?.IsFromGraveyard == true;
            if (isFromCommandZone) player.AddCommanderTax(card.InstanceId, CommanderTaxStep);

            var item = PutOnStack(spell, StackItemKind.Spell);
            item.ManaSpent = payment.Select(u => u.Type).ToList();
            item.CommanderTaxPaid = spell.Tax;
            item.CannotBeCountered = payment.Any(u => u.Restriction?.MakesUncounterable == true);
            item.CastingOption = spell.Option?.Name;
            PayCosts(spell);
            Raise(new SpellCast(item), $"{player.Name} casts {item.Describe()}{DescribeTargets(item)}" +
                (isFromCommandZone ? $" from the command zone (tax {spell.Tax})." : "."));
            Trigger(new TriggerEvent(TriggerType.CastSpell) { Card = card, PlayerId = player.PlayerId, Item = item });
            TriggerTargets(item);
        }

        private static string DescribeWay(Announcement way) =>
            way.Option == null ? $"{CastSpell.Normally} for {way.Mana.Text}"
            : way.Option.InsteadOfMana != null || way.Option.IsWithoutMana
                ? $"{way.Option.Name} {way.Option.InsteadOfMana?.Text}{(way.Option.Extra == null ? "" : " " + way.Option.Extra.Text)}"
                : $"{way.Option.Name} ({way.Option.Extra?.Text} more)";

        private IEnumerable<ChoiceRequest> Activate(PlayerState player, ActivateAbility action)
        {
            var card = State.GetCard(action.CardId);
            var ability = card.Effective.Activated[action.AbilityIndex];
            var announcement = Announcement.ForActivated(State, player, card, ability, action.TapsForMana);
            var choices = new Outcome();
            foreach (var request in MakeChoices(announcement, action.Modes, action.X, action.Targets, null, true, choices)) yield return request;
            if (!choices.IsSuccess) yield break;
            foreach (var request in TapForCost(player, announcement)) yield return request;
            var payment = announcement.FindPayment();
            if (payment == null) yield break;

            KeepPriority(player);
            player.ManaPool.Spend(payment);
            var item = PutOnStack(announcement, StackItemKind.Ability);
            item.ManaSpent = payment.Select(u => u.Type).ToList();
            if (ability.IsLoyalty || ability.IsOncePerTurn) card.UseOncePerTurn(ActionRules.GetLimitKey(ability));
            PayCosts(announcement);
            Raise(new AbilityActivated(item), $"{player.Name} uses {item.Describe()}{DescribeTargets(item)}");
            TriggerTargets(item);
        }

        private StackItem PutOnStack(Announcement announcement, StackItemKind kind)
        {
            var item = new StackItem(State.NextId++, kind, announcement.Player.PlayerId, announcement.Card, announcement.Ability)
            {
                Modes = announcement.Modes,
                X = announcement.X,
                Targets = announcement.Targets,
                TargetSpecs = announcement.TargetSpecs,
                TargetZoneChanges = announcement.Targets.Select(t => t.CardId is int id ? State.GetCard(id).ZoneChangeCount : 0).ToList(),
                SourceSnapshot = kind == StackItemKind.Ability ? new CardSnapshot(announcement.Card) : null
            };
            State.MutableStack.Add(item);
            State.Touch();
            return item;
        }

        private string DescribeTargets(StackItem item)
        {
            var names = item.Targets.Where(t => !t.IsNone).Select(t => DeclareAttackers.NameOf(State, t)).ToList();
            return names.Count == 0 ? "" : " targeting " + string.Join(" and ", names);
        }

        // ---------------------------------------------------------------- Choices on the way to the stack

        private static ChoiceOption CreateCancel() => new ChoiceOption("Cancel") { IsCancel = true };

        /// <summary>
        /// Modes, X, targets, Phyrexian mana, and what to sacrifice or discard, in this order. Choices that came
        /// along with the action are taken as they are.
        /// </summary>
        /// <param name="a">Gets the choices.</param>
        /// <param name="modes">Empty to ask.</param>
        /// <param name="x">Null to ask.</param>
        /// <param name="targets">Empty to ask.</param>
        /// <param name="phyrexianPaidWithLife">Null to ask.</param>
        /// <param name="canCancel">False for triggered abilities, which cannot be taken back.</param>
        /// <param name="outcome">Not successful when the player cancels or there is no legal choice.</param>
        private IEnumerable<ChoiceRequest> MakeChoices(Announcement a, IReadOnlyList<int> modes, int? x, IReadOnlyList<GameTarget> targets,
            int? phyrexianPaidWithLife, bool canCancel, Outcome outcome)
        {
            var name = a.Face?.Name ?? a.Card.Name;
            ChoiceRequest Request(ChoiceType type, string prompt, IEnumerable<ChoiceOption> options) => new ChoiceRequest(type, a.Player.PlayerId,
                $"{name}: {prompt}", canCancel ? options.Concat(new[] { CreateCancel() }) : options, a.Card.InstanceId);

            var impliedModes = ActionRules.GetImpliedModes(a.Ability, modes);
            a.Modes = impliedModes ?? new List<int>();
            while (impliedModes == null && a.Modes.Count < a.Ability.MaximumModes)
            {
                var options = a.GetPossibleModes().Except(a.Modes).Select(m => new ChoiceOption(a.Ability.Modes[m].Text, value: m)).ToList();
                if (options.Count == 0) break;
                if (a.Modes.Count >= a.Ability.MinimumModes) options.Add(new ChoiceOption("No more modes", value: -1));
                var ask = Request(ChoiceType.Mode, "choose a mode.", options);
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                if (ask.Value < 0) break;
                a.Modes.Add(ask.Value);
            }
            if (a.Ability != null && a.Modes.Count < a.Ability.MinimumModes) yield break;
            a.Modes.Sort(); // They happen in the order in which they are printed.

            if (x != null)
            {
                a.X = x.Value;
            }
            else if (a.HasX)
            {
                var ask = Request(ChoiceType.X, "choose X.", Enumerable.Range(0, a.GetMaximumX() + 1).Select(n => new ChoiceOption("X = " + n, value: n)));
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                a.X = ask.Value;
            }

            a.Targets = targets.Count == 0 ? new List<GameTarget>() : Targeting.FillUp(a.TargetSpecs, targets);
            foreach (var spec in targets.Count > 0 ? Array.Empty<TargetSpec>() : a.TargetSpecs)
            {
                // "Any number of" and "X" targets have a specification for each of them.
                if (spec.NeedsX > a.X || (spec.IsOptional && spec.IsDistinct && a.Targets.Count > 0 && a.Targets[a.Targets.Count - 1].IsNone && a.TargetSpecs[a.Targets.Count - 1].Cards == spec.Cards))
                {
                    a.Targets.Add(GameTarget.None);
                    continue;
                }
                var options = Targeting.GetLegalTargets(spec, a.Context, a.Targets).Select(CreateTargetOption).ToList();
                if (options.Count == 0 && (!spec.IsOptional || (spec.NeedsX > 0 && !spec.CanStop))) yield break;
                if (options.Count == 0)
                {
                    a.Targets.Add(GameTarget.None);
                    continue;
                }
                if (spec.IsOptional && (spec.NeedsX == 0 || spec.CanStop)) options.Add(new ChoiceOption("No target"));
                var ask = Request(ChoiceType.Target, $"choose {spec.Text}.", options);
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                a.Targets.Add(ask.Answer.Target);
            }

            var lifeChoices = a.GetPhyrexianChoices(a.X).ToList();
            a.PhyrexianPaidWithLife = phyrexianPaidWithLife ?? lifeChoices.FirstOrDefault();
            if (phyrexianPaidWithLife == null && lifeChoices.Count > 1)
            {
                var ask = Request(ChoiceType.PhyrexianPayment, "how do you want to pay for the Phyrexian mana?", lifeChoices.Select(n =>
                    new ChoiceOption(n == 0 ? "Pay all of it with mana" : $"Pay {n * ManaCost.LifePerPhyrexianSymbol} life for {n} symbol(s)", value: n)));
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                a.PhyrexianPaidWithLife = ask.Value;
            }

            foreach (var request in ChooseCostCards(a, canCancel, outcome)) yield return request;
        }

        private ChoiceOption CreateTargetOption(GameTarget target)
        {
            if (target.PlayerId is int playerId) return new ChoiceOption(State.GetPlayer(playerId).Name) { Target = target };
            var card = State.GetCard(target.CardId.Value);
            return new ChoiceOption($"{card.Name} ({State.GetPlayer(card.ControllerId).Name})", card.InstanceId) { Target = target };
        }

        /// <summary>Lets the player pick what to sacrifice, discard and exile. Nothing is paid yet.</summary>
        private IEnumerable<ChoiceRequest> ChooseCostCards(Announcement a, bool canCancel, Outcome outcome)
        {
            foreach (var cost in a.Costs)
            {
                var kinds = new (string Verb, int Count, Func<Cost, IEnumerable<CardInstance>> FindOptions, List<int> Chosen)[]
                {
                    ("Sacrifice", cost.Sacrifice == null ? 0 : cost.SacrificeCount, a.GetSacrificeOptions, a.CardsToSacrifice),
                    ("Discard", cost.DiscardCount, a.GetDiscardOptions, a.CardsToDiscard),
                    ("Exile", cost.ExileCount, a.GetExileOptions, a.CardsToExile)
                };
                foreach (var kind in kinds.SelectMany(k => Enumerable.Repeat(k, k.Count)))
                {
                    var cards = kind.FindOptions(cost).ToList();
                    if (cards.Count == 0) yield break;
                    var options = cards.Select(c => new ChoiceOption($"{kind.Verb} {c.Name}", c.InstanceId)).ToList();
                    if (canCancel) options.Add(CreateCancel());
                    var ask = new ChoiceRequest(ChoiceType.Card, a.Player.PlayerId,
                        $"{a.Card.Name}: choose what to {kind.Verb.ToLowerInvariant()} as a cost.", options, a.Card.InstanceId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    kind.Chosen.Add(ask.CardId.Value);
                }
            }
            outcome.IsSuccess = true;
        }

        // ---------------------------------------------------------------- Payment

        /// <summary>Uses mana abilities for what the pool is missing, if the player wanted that.</summary>
        private IEnumerable<ChoiceRequest> TapForCost(PlayerState player, Announcement announcement) =>
            (announcement.FindTaps() ?? Array.Empty<(CardInstance, ManaOption)>()).SelectMany(tap => UseManaAbility(player, tap.Card, tap.Option));

        /// <summary>Pays everything except mana.</summary>
        private void PayCosts(Announcement a)
        {
            var life = a.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol;
            foreach (var cost in a.Costs)
            {
                life += cost.Life;
                if (cost.TapsSource) SetTapped(a.Card, true);
                if (cost.IsLoyalty) ChangeCounters(a.Card, CounterType.Loyalty, cost.IsLoyaltyX ? -a.X : cost.Loyalty.Value);
                if (cost.RemovesCounterType != null) ChangeCounters(a.Card, cost.RemovesCounterType, -cost.RemovesCounterCount);
                if (cost.SacrificesSource) a.CardsToSacrifice.Add(a.Card.InstanceId);
                if (cost.DiscardsSource) a.CardsToDiscard.Add(a.Card.InstanceId);
            }
            ChangeLife(a.Player, -life);
            if (a.CardsToDiscard.Count > 0) DiscardCards(a.Player, a.CardsToDiscard.Select(State.GetCard).ToList());
            if (a.CardsToExile.Count > 0)
            {
                var exiled = a.CardsToExile.Select(State.GetCard).ToList();
                WriteLog($"{a.Player.Name} exiles {string.Join(", ", exiled.Select(c => c.Name))}.");
                MoveTogether(exiled, ZoneType.Exile);
            }
            if (a.CardsToSacrifice.Count > 0) SacrificeCards(a.CardsToSacrifice.Select(State.GetCard).ToList());
        }

        /// <summary>The player can tap permanents one by one, or pay right away and leave the tapping to the game.</summary>
        public IEnumerable<ChoiceRequest> Pay(int playerId, Cost cost, string question, CardInstance source, Outcome outcome)
        {
            var player = State.GetPlayer(playerId);
            while (!player.HasLost)
            {
                var isInPool = Announcement.ForPayment(State, player, source, cost).FindProblem() == null;
                var payment = Announcement.ForPayment(State, player, source, cost, tapsForMana: true);
                var canPay = payment.FindProblem() == null;
                var manaAbilities = isInPool ? new List<(CardInstance Card, ManaOption Option)>() : FindManaAbilities(player);
                if (!canPay && (payment.FindCostProblem() != null || !CouldPay(player, payment.Mana, manaAbilities))) yield break;

                var options = new List<ChoiceOption>();
                if (canPay) options.Add(new ChoiceOption("Pay " + cost.Text, value: -1));
                options.AddRange(manaAbilities.Select((m, i) => new ChoiceOption(TapForMana.Describe(m.Card, m.Option), m.Card.InstanceId, i + 1)));
                options.Add(new ChoiceOption("Don't pay"));
                var ask = new ChoiceRequest(ChoiceType.Payment, playerId, $"{source.Name}: {question}", options, source.InstanceId);
                yield return ask;
                if (ask.Value == 0) yield break;
                if (ask.Value > 0)
                {
                    var chosen = manaAbilities[ask.Value - 1];
                    foreach (var request in UseManaAbility(player, chosen.Card, chosen.Option)) yield return request;
                    continue;
                }

                foreach (var request in ChooseCostCards(payment, false, outcome)) yield return request;
                if (!outcome.IsSuccess) yield break;
                foreach (var request in TapForCost(player, payment)) yield return request;
                var mana = payment.FindPayment();
                outcome.IsSuccess = mana != null;
                if (mana == null) yield break;
                player.ManaPool.Spend(mana);
                PayCosts(payment);
                WriteLog($"{player.Name} pays {cost.Text} for {source.Name}.");
                yield break;
            }
        }

        /// <summary>Every mana ability the player can use now. Permanents that do the same are listed once.</summary>
        private List<(CardInstance Card, ManaOption Option)> FindManaAbilities(PlayerState player) =>
            player.Battlefield.SelectMany(c => c.Effective.ManaOptions.Select(o => (Card: c, Option: o)))
                .Where(m => ActionRules.GetManaError(State, player, m.Card, m.Option) == null)
                .GroupBy(m => TapForMana.Describe(m.Card, m.Option)).Select(g => g.First()).ToList();

        /// <summary>A rough check by numbers, so that players are not asked about costs far beyond their means.</summary>
        private bool CouldPay(PlayerState player, ManaCost mana, List<(CardInstance Card, ManaOption Option)> abilities)
        {
            if (abilities.Count == 0) return false;
            var available = player.Battlefield.Sum(card => card.Effective.ManaOptions.Where(o => ActionRules.GetManaError(State, player, card, o) == null)
                .Select(o => o.Produces.Count * Math.Max(0, o.CountOf?.Evaluate(new EffectContext(State, card, player.PlayerId)) ?? 1))
                .DefaultIfEmpty(0).Max());
            return player.ManaPool.Total + available >= mana.ManaValue;
        }
    }
}
