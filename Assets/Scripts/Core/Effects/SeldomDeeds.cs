using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.SeldomDeeds.cs do.</summary>
    internal static class SeldomDeed
    {
        /// <summary>"Choose any number of creatures" for 0, and otherwise exactly that many. Without enough of them none is chosen.</summary>
        public static IEnumerable<ChoiceRequest> Choose(EffectContext c, CardFilter filter, int exactly)
        {
            var options = filter.FindIn(ZoneType.Battlefield, c).ToList();
            var chosen = new List<CardInstance>();
            if (exactly == 0)
            {
                foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, "choose how many", "Choose {0}", _ => options, chosen)) yield return request;
            }
            else if (options.Count >= exactly)
            {
                while (chosen.Count < exactly)
                {
                    var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose {filter.Text} ({chosen.Count + 1} of {exactly}).", options.Except(chosen), "Choose {0}");
                    yield return ask;
                    chosen.Add(c.State.GetCard(ask.CardId.Value));
                }
            }
            Select(c, chosen);
        }

        private static void Select(EffectContext c, IEnumerable<CardInstance> cards)
        {
            var ids = cards.Select(o => o.InstanceId).ToList();
            c.Selected.Clear();
            c.Selected.AddRange(ids);
        }

        /// <summary>Tokens for each opponent, which have to attack that opponent this turn.</summary>
        public static IEnumerable<ChoiceRequest> SendTokens(EffectContext c, CardDefinition token, int count)
        {
            var all = new List<CardInstance>();
            foreach (var opponent in PlayerSet.Opponents.Find(c))
            {
                var made = new List<int>();
                foreach (var request in c.CreateTokens(c.ControllerId, token, count, created: made)) yield return request;
                var tokens = made.Select(c.State.GetCard).ToList();
                c.Game.AddContinuousEffect(new ContinuousEffect(tokens, new Modification { Keywords = new[] { Keyword.MustAttackPlayer + opponent.PlayerId } }, Duration.EndOfTurn, c.ControllerId));
                all.AddRange(tokens);
            }
            Select(c, all);
        }

        /// <summary>For Eventide's Shadow. Later parts find the number as "that many".</summary>
        public static IEnumerable<ChoiceRequest> RemoveAnywhere(EffectContext c)
        {
            var count = 0;
            while (true)
            {
                var options = c.State.Battlefield.Where(o => o.Counters.Any(k => k.Value > 0)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: remove counters from which permanent ({count} so far)?", options, "{0}", "Done");
                yield return ask;
                if (!(ask.CardId is int id)) break;
                var card = c.State.GetCard(id);
                foreach (var (type, most) in card.Counters.Where(k => k.Value > 0).Select(k => (k.Key, k.Value)).ToList())
                {
                    var number = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: how many {type} counters do you remove from {card.Name}?",
                        Enumerable.Range(0, most + 1).Reverse().Select(n => new ChoiceOption(n == 0 ? "None" : n.ToString(), value: n)), c.Source.InstanceId);
                    yield return number;
                    if (number.Value == 0) continue;
                    c.Game.AddCounters(id, type, -number.Value);
                    count += number.Value;
                }
            }
            c.LastAmount = count;
        }

        public static IEnumerable<ChoiceRequest> DrawAndLose(EffectContext c, int count)
        {
            foreach (var request in new DrawCards(PlayerSet.You, count).Run(c)) yield return request;
            foreach (var request in new LoseLife(PlayerSet.You, count).Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> Distribute(EffectContext c, CardFilter filter, string type, Amount count)
        {
            var given = new Dictionary<int, int>();
            for (var left = count.Evaluate(c); left > 0; left--)
            {
                var options = filter.FindIn(ZoneType.Battlefield, c).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: who gets a {type} counter ({left} left)?", options, "{0}");
                yield return ask;
                given[ask.CardId.Value] = (given.TryGetValue(ask.CardId.Value, out var before) ? before : 0) + 1;
            }
            foreach (var pair in given) c.Game.AddCounters(pair.Key, type, pair.Value);
        }

        public static void MakeNextCheaper(EffectContext c, string text, CardFilter spells, int less)
        {
            if (less <= 0) return;
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { CostChange = new CostChange(spells ?? new CardFilter("spell"), Side.You, ManaCost.Parse("{" + less + "}")) { IsOnlyNext = true } }, Duration.EndOfTurn);
        }

        /// <summary>After surveil: the cards that were looked at and not put into the graveyard.</summary>
        public static IEnumerable<ChoiceRequest> ForEachKept(EffectContext c, Effect does)
        {
            var seen = c.State.History.Skip(c.EventsBefore).Where(e => e.Type == TriggerType.Surveils || e.Type == TriggerType.Scries).Sum(e => e.Amount);
            var gone = c.MovedCards.Count(m => m.From == ZoneType.Library && m.To == ZoneType.Graveyard);
            for (var i = seen - gone; i > 0; i--) foreach (var request in does.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> TransformAny(EffectContext c, CardFilter filter)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, "transform how many", "Transform {0}", _ => filter.FindIn(ZoneType.Battlefield, c), chosen)) yield return request;
            foreach (var card in chosen) c.Game.Transform(card.InstanceId);
        }

        public static IEnumerable<ChoiceRequest> PayOr(EffectContext c, Cost cost, string question, Effect then, Effect otherwise)
        {
            var payment = new Outcome();
            foreach (var request in c.Game.Pay(c.ControllerId, cost.For(c), question, c.Source, payment)) yield return request;
            if (payment.IsSuccess) c.Pay(payment.PaidCards);
            var next = payment.IsSuccess ? then : otherwise;
            if (next == null) yield break;
            foreach (var request in next.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> PlotOne(EffectContext c, CardFilter filter)
        {
            var options = c.Controller.Hand.Where(o => filter.Matches(o, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card becomes plotted?", options, "Plot {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            c.Game.MoveCard(id, ZoneType.Exile);
            c.Selected.Clear();
            c.Selected.Add(id);
            foreach (var request in new AllowPlaying(CardSet.Selected, Duration.Permanent) { Who = PlayerSet.OwnerOf(CardSet.Selected), OnlySpells = true, IsForLaterTurns = true, IsFree = true, IsSorcerySpeed = true, Name = "Plotted" }.Run(c)) yield return request;
        }

        /// <summary>For Desertion.</summary>
        public static IEnumerable<ChoiceRequest> CounterAndKeep(EffectContext c, int target, CardFilter kinds)
        {
            var item = StackTargets.Find(c, target);
            if (item == null || item.Kind != StackItemKind.Spell) yield break;
            var card = c.State.GetCard(item.SourceCardId);
            if (item.IsCopy || !kinds.Matches(card, c))
            {
                c.Game.CounterSpell(card.InstanceId);
                yield break;
            }
            c.Game.CounterInto(card.InstanceId, ZoneType.Exile);
            if (card.Zone == ZoneType.Exile) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
        }

        /// <summary>Cards that this spell or ability has just milled.</summary>
        public static IEnumerable<ChoiceRequest> TakeBuried(EffectContext c, CardFilter filter, int most, bool isUpTo, bool toHand, bool isTapped)
        {
            var options = c.MovedCards.Where(m => m.From == ZoneType.Library && m.To == ZoneType.Graveyard && m.Card.OwnerId == c.ControllerId).Select(m => c.State.GetCard(m.Card.CardId))
                .Where(o => o.Zone == ZoneType.Graveyard && filter.Matches(o, c)).Distinct().ToList();
            var chosen = new List<CardInstance>();
            while (chosen.Count < Math.Min(most, options.Count))
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you take?", options.Except(chosen), toHand ? "Put {0} into your hand" : "Put {0} onto the battlefield", isUpTo ? "None" : null);
                yield return ask;
                if (!(ask.CardId is int id)) break;
                chosen.Add(c.State.GetCard(id));
            }
            var ids = chosen.Select(o => o.InstanceId).ToList();
            if (toHand) c.Game.MoveCards(ids, ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefieldTogether(ids, _ => c.ControllerId, isTapped)) yield return request;
            Select(c, chosen);
        }
    }
}
