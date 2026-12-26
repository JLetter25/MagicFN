using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // What keywords let somebody choose as a permanent enters. It is on the battlefield by now, so that everything that gives or takes abilities counts (614.12).
    public sealed partial class GameEngine
    {
        /// <summary>
        /// What enters together, and which of it comes from a hand. Such a card can still be revealed for another one that enters with it, but it
        /// cannot be moved for that (614.13a).
        /// </summary>
        private (IReadOnlyCollection<CardInstance> Cards, IReadOnlyCollection<CardInstance> FromHand) _arriving = (Array.Empty<CardInstance>(), Array.Empty<CardInstance>());

        /// <summary>Puts these cards onto the battlefield at the same time.</summary>
        /// <param name="enter">Gets a card, and the list that the card is added to.</param>
        /// <param name="whenDone">What is done with all that have entered, before anything triggers.</param>
        private IEnumerable<ChoiceRequest> EnterTogether(IReadOnlyList<CardInstance> cards, Func<CardInstance, List<CardInstance>, IEnumerable<ChoiceRequest>> enter, Action<IReadOnlyList<CardInstance>> whenDone = null)
        {
            var before = _arriving;
            _arriving = (cards, cards.Where(c => c.Zone == ZoneType.Hand).ToList());
            var entered = new List<CardInstance>();
            try
            {
                foreach (var card in cards)
                {
                    foreach (var request in enter(card, entered)) yield return request;
                }
            }
            finally
            {
                _arriving = before;
            }
            whenDone?.Invoke(entered);
            foreach (var card in entered) AnnounceEntering(card, entered);
        }

        /// <param name="card">Has just been put onto the battlefield.</param>
        /// <param name="gets">The counters that it enters with. More are added to them.</param>
        /// <param name="entered">What has entered together with it.</param>
        private IEnumerable<ChoiceRequest> ChooseAsItEnters(CardInstance card, EntersRule rule, List<(string Type, int Amount)> gets, IReadOnlyCollection<CardInstance> entered)
        {
            var canGetCounters = !CannotGetCounters(card, CounterType.PlusOnePlusOne);
            for (var riots = CountKeyword(card, Keyword.Riot); riots > 0; riots--)
            {
                var ask = ChoiceRequest.YesOrNo(card.ControllerId, $"{card.Name} has riot. How does it enter?", card.InstanceId, "With a +1/+1 counter", "With haste");
                if (canGetCounters) yield return ask;
                if (canGetCounters && ask.IsYes) gets.Add((CounterType.PlusOnePlusOne, 1));
                else ((IGameEffects)this).AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Keywords = new[] { Keyword.Haste } }, Duration.Permanent, card.ControllerId));
            }
            // 702.98a
            for (var unleashes = canGetCounters ? CountKeyword(card, Keyword.Unleash) : 0; unleashes > 0; unleashes--)
            {
                var ask = ChoiceRequest.YesOrNo(card.ControllerId, $"{card.Name} has unleash. With a +1/+1 counter on it, it can't block.", card.InstanceId, "Enter with a +1/+1 counter", "Enter without it");
                yield return ask;
                if (ask.IsYes) gets.Add((CounterType.PlusOnePlusOne, 1));
            }
            foreach (var amplify in rule?.Amplifies ?? Enumerable.Empty<int>())
            {
                foreach (var request in RevealToAmplify(card, amplify, gets)) yield return request;
            }
            if (rule?.Tribute > 0 && canGetCounters) foreach (var request in AskForTribute(card, rule.Tribute, entered)) yield return request;
        }

        /// <summary>Whether something gives new tokens a keyword that has to ask as they enter, as Tesak does for Dogs.</summary>
        private bool AsksAboutTokens() => State.Battlefield.Any(c => c.Effective.Statics.Any(s => s.Change?.Keywords?.Any(k => Keyword.Is(k, Keyword.Riot) || Keyword.Is(k, Keyword.Unleash)) == true));

        private static int CountKeyword(CardInstance card, string keyword) => card.Effective.Keywords.Count(k => Keyword.Is(k, keyword));

        /// <summary>Reveals cards that share a creature type with this creature. None of them may be entering at the same time (702.38a).</summary>
        private IEnumerable<ChoiceRequest> RevealToAmplify(CardInstance card, int each, List<(string Type, int Amount)> gets)
        {
            var player = State.GetPlayer(card.ControllerId);
            var possible = player.Hand.Where(c => c != card && !_arriving.Cards.Contains(c) && card.SharesCreatureType(c)).ToList();
            var revealed = new List<CardInstance>();
            foreach (var request in Picking.AnyNumber(player.PlayerId, $"{card.Name}: reveal cards from your hand? It enters with {Wording.Count(each, "+1/+1 counter")} for each.", possible, "Reveal {0}", "Reveal no more", revealed)) yield return request;
            if (revealed.Count == 0) yield break;
            WriteLog($"{player.Name} reveals {string.Join(", ", revealed.Select(c => c.Name))}.");
            gets.Add((CounterType.PlusOnePlusOne, each * revealed.Count));
        }

        /// <summary>An opponent may have the creature enter with more counters, which that player puts on it (702.104a).</summary>
        private IEnumerable<ChoiceRequest> AskForTribute(CardInstance card, int counters, IReadOnlyCollection<CardInstance> entered)
        {
            var opponents = State.TurnOrderFrom(card.ControllerId).Where(p => p.PlayerId != card.ControllerId).ToList();
            if (opponents.Count == 0) yield break;
            var who = new ChoiceRequest(ChoiceType.Player, card.ControllerId, $"{card.Name}: which opponent may pay tribute?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), card.InstanceId);
            yield return who;
            var opponent = State.GetPlayer(who.Value);
            var otherwise = card.Effective.Triggers.FirstOrDefault(t => t.Condition?.Text == Condition.TributeWasNotPaid.Text)?.Text.Replace("~", card.Name);
            var ask = ChoiceRequest.YesOrNo(opponent.PlayerId, $"{card.Name}: put {Wording.Count(counters, "+1/+1 counter")} on it?{(otherwise == null ? "" : $" If you don't: {otherwise}")}", card.InstanceId,
                "Pay tribute", "Don't pay it").OrSomebodyElse();
            yield return ask;
            WriteLog($"{opponent.Name} {(ask.IsYes ? "pays" : "doesn't pay")} tribute to {card.Name}.");
            if (!ask.IsYes) yield break;
            card.IsTributePaid = true;
            GiveOnEntering(card, new[] { (CounterType.PlusOnePlusOne, counters) }, entered, doneBy: opponent.PlayerId);
        }
    }
}
