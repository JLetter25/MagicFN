using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.LastMiddleSingles.cs do when it takes more than a few lines.</summary>
    internal static class LastMiddleSingles
    {
        // ---------------------------------------------------------------- How permanents enter

        /// <summary>For Mystic Reflection. What the original looks like is only looked up when something enters, and when it has left by then, it is what it last was.</summary>
        public static void NextEnterAsCopies(EffectContext c, CardSet original, CardFilter who)
        {
            if (!(original.Find(c).FirstOrDefault() is CardInstance card)) return;
            var (state, changes, now) = (c.State, card.ZoneChangeCount, card.FaceToCopy);
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"The next time one or more {who.Text} enter this turn, they enter as copies of {card.Name}.")
            {
                Rule = new RuleChange(RuleType.NextEnterAsCopies)
                {
                    Cards = who,
                    Original = () => card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == changes ? card.FaceToCopy
                        : state.Moves.Where(o => o.Card.CardId == card.InstanceId && o.Card.ZoneChangeCount == changes).Select(o => o.Card.Face).DefaultIfEmpty(now).Last()
                }
            }, Duration.EndOfTurn);
        }

        // ---------------------------------------------------------------- Planeswalkers

        /// <summary>"~ deals damage to a creature or player." That is no target, so it is chosen only now, and may be somebody who can't be a target.</summary>
        public static IEnumerable<ChoiceRequest> HurtSomebody(EffectContext c, Amount amount)
        {
            var options = c.State.TurnOrderFrom(c.ControllerId).OrderBy(p => p.PlayerId == c.ControllerId).Select(p => new ChoiceOption(p.Name) { Target = GameTarget.Player(p.PlayerId) })
                .Concat(c.State.Battlefield.Where(o => o.IsCreature).OrderBy(o => o.ControllerId == c.ControllerId).Select(o => new ChoiceOption(o.Name, o.InstanceId) { Target = GameTarget.Card(o.InstanceId) }));
            var ask = new ChoiceRequest(ChoiceType.Target, c.ControllerId, $"{c.Source.Name}: choose a creature or player.", options, c.Source.InstanceId);
            yield return ask;
            c.Game.DealDamage(c.Source.InstanceId, ask.Answer.Target, amount.Evaluate(c));
        }

        /// <summary>For Comet, Stellar Pup: only the ability that says so can be used more often, and only on this planeswalker.</summary>
        public static void UseAgain(EffectContext c, string text, int times)
        {
            if (!c.IsSourceStillThere) return;
            var (id, changes) = (c.Source.InstanceId, c.Source.ZoneChangeCount);
            for (var i = 0; i < times; i++)
            {
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text)
                {
                    Rule = new RuleChange(RuleType.LoyaltyOnceMore)
                    {
                        Player = Side.You, OnlyAbility = c.Item?.Ability?.Text, Cards = new CardFilter("it") { Where = (card, _) => card.InstanceId == id && card.ZoneChangeCount == changes }
                    }
                }, Duration.EndOfTurn);
            }
        }

        // ---------------------------------------------------------------- What a token remembers

        /// <summary>The cards that were exiled to create this token. For a copy of the token there are none.</summary>
        public static IEnumerable<CardInstance> FindExiledForToken(EffectContext c)
        {
            var token = c.Remember(c.Source);
            return c.State.LinkedExiles.Where(l => l.IsForToken && l.SourceId == token.CardId && l.SourceZoneChanges == token.ZoneChangeCount).Select(l => l.Find(c.State)).Where(card => card != null);
        }

        // ---------------------------------------------------------------- Paid while it resolves

        /// <summary>"You may pay {G} up to three times. When you pay this cost one or more times, choose up to that many." The second ability triggers once, whatever was paid.</summary>
        public static IEnumerable<ChoiceRequest> PayOften(EffectContext c, Cost cost, int most, string text, Mode[] modes)
        {
            var times = 0;
            while (times < most)
            {
                var outcome = new Outcome();
                foreach (var request in c.Game.Pay(c.ControllerId, cost, times == 0 ? $"pay {cost.Text}? You may pay it up to {most} times." : $"pay {cost.Text} again? You have paid it {times} of {most} times.", c.Source, outcome)) yield return request;
                if (!outcome.IsSuccess) break;
                times++;
            }
            if (times > 0) foreach (var request in new WhenYouDo(text, modes) { Number = (0, Math.Min(times, modes.Length)) }.Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Three zones at once

        /// <summary>
        /// "Choose a card name. Search target opponent's graveyard, hand, and library for up to four cards with that name and exile them. Then
        /// that player shuffles." Nobody has to find a card.
        /// </summary>
        public static IEnumerable<ChoiceRequest> ExileNamed(EffectContext c, PlayerSet who, string kind, int most)
        {
            var names = ChooseCardName.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, kind);
            yield return names;
            var name = names.Answer.Label;
            c.Game.Write($"{c.Controller.Name} names {name}.");
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;

            // A split card has two names (709.4a). Whoever cannot search libraries still searches the other two zones.
            bool HasName(CardInstance card) => card.Name == name || (card.Definition.Layout == "split" && card.Definition.HasName(name));
            var canSearch = Searching.IsPossible(c, c.Controller);
            var library = canSearch ? Searching.FindCards(c, c.Controller, player) : Enumerable.Empty<CardInstance>();
            var left = new (IEnumerable<CardInstance> Cards, string Name)[] { (player.Graveyard, "graveyard"), (player.Hand, "hand"), (library, "library") }
                .SelectMany(zone => zone.Cards.Where(HasName).Select(o => (Card: o, Place: zone.Name))).ToList();
            var found = new List<int>();
            while (left.Count > 0 && found.Count < most)
            {
                // Those in the same zone are all alike.
                var options = left.GroupBy(o => o.Place).Select(g => new ChoiceOption($"Exile {name} from the {g.Key}", g.First().Card.InstanceId)).Append(new ChoiceOption(found.Count == 0 ? "Exile nothing" : "Exile nothing more"));
                var ask = new ChoiceRequest(ChoiceType.Card, c.ControllerId, $"{c.Source.Name}: which {name} of {player.Name} do you exile?{(most == int.MaxValue ? "" : $" ({found.Count} of {most} chosen)")}", options, c.Source.InstanceId);
                yield return ask;
                if (!(ask.CardId is int id)) break;
                found.Add(id);
                left.RemoveAll(o => o.Card.InstanceId == id);
            }
            if (canSearch) c.Game.ReportSearch(c.ControllerId, player.PlayerId);
            c.Game.MoveCards(found, ZoneType.Exile);
            c.Game.Write($"{c.Controller.Name} exiles {Wording.Count(found.Count, "card")} named {name}.");
            c.Game.Shuffle(player.PlayerId);
        }

        // ---------------------------------------------------------------- What an opponent chooses

        /// <summary>For Burning-Rune Demon: two cards from the library, and an opponent chooses which of them goes into the hand. The other one goes into the graveyard.</summary>
        public static IEnumerable<ChoiceRequest> FindTwoAndKeepOne(EffectContext c, bool notThis)
        {
            var (you, found) = (c.Controller, new List<CardInstance>());
            foreach (var request in SingleCards.Search(c, you, you, "exactly two cards with different names", o => !notThis || o.Name != c.Source.Name, 2, found, hasDifferentNames: true, isAllOrNothing: true)) yield return request;
            if (found.Count > 0)
            {
                c.Game.Write($"{you.Name} reveals {string.Join(", ", found.Select(o => o.Name))}.");
                foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                if (c.ChosenPlayerId is int opponent)
                {
                    var ask = ChoiceRequest.ForCards(opponent, $"{c.Source.Name}: choose the card that goes into {you.Name}'s hand. The other one goes into their graveyard.", found, "Choose {0}");
                    yield return ask;
                    c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
                    found.RemoveAll(o => o.InstanceId == ask.CardId);
                    c.Game.MoveCards(found.Select(o => o.InstanceId).ToList(), ZoneType.Graveyard);
                }
            }
            c.Game.Shuffle(you.PlayerId);
        }
    }
}
