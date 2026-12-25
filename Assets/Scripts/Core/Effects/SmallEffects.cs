using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // What the wordings in OracleParser.SmallFamilies.cs do.

    /// <summary>"You may pay {X}{R}. If you do, ...": the player chooses X while the ability resolves.</summary>
    internal sealed class PayAnyX : Effect
    {
        private const int Most = 30;
        private readonly string _cost;
        private readonly Effect _then;

        public PayAnyX(string cost, Effect then)
        {
            _cost = cost;
            _then = then;
        }

        /// <summary>For "any amount of {R}", or null.</summary>
        public string Symbol { get; set; }

        private Cost For(int x) => Cost.OfMana(Symbol == null ? _cost.Replace("{X}", "{" + x + "}") : string.Concat(Enumerable.Repeat(Symbol, x)));

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            // Paying nothing for X would be allowed, but does nothing on any of these cards.
            var possible = Enumerable.Range(1, Most).TakeWhile(x => context.Game.CouldPay(context.ControllerId, For(x), context.Source)).ToList();
            if (possible.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.X, context.ControllerId, $"{context.Source.Name}: pay {(Symbol == null ? _cost : "any amount of " + Symbol)}? Choose X.",
                new[] { new ChoiceOption("Pay nothing", value: 0) }.Concat(possible.Select(x => new ChoiceOption($"X = {x}", value: x))), context.Source.InstanceId);
            yield return ask;
            if (ask.Value == 0) yield break;
            var payment = new Outcome();
            foreach (var request in context.Game.Pay(context.ControllerId, For(ask.Value), $"Pay for X = {ask.Value}?", context.Source, payment)) yield return request;
            if (!payment.IsSuccess) yield break;
            context.Item.X = ask.Value;
            foreach (var request in _then.Run(context)) yield return request;
        }
    }

    /// <summary>"Choose an opponent", which is no target. Later sentences find them as <see cref="Chosen"/>.</summary>
    internal sealed class ChooseOpponent : Effect
    {
        private readonly PlayerSet _among;
        private readonly bool _isRandom;

        public ChooseOpponent(PlayerSet among, bool isRandom)
        {
            _among = among;
            _isRandom = isRandom;
        }

        public static PlayerSet Chosen => new PlayerSet("the chosen player", c => c.ChosenPlayerId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            context.ChosenPlayerId = null;
            var players = _among.Find(context);
            if (players.Count == 0) yield break;
            if (_isRandom)
            {
                context.ChosenPlayerId = players[context.State.Random.Next(players.Count)].PlayerId;
            }
            else
            {
                var ask = new ChoiceRequest(ChoiceType.Player, context.ControllerId, $"{context.Source.Name}: choose {(_among.Find(context).Any(p => p.PlayerId == context.ControllerId) ? "a player" : "an opponent")}.", players.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), context.Source.InstanceId);
                yield return ask;
                context.ChosenPlayerId = ask.Value;
            }
            context.Game.Write($"{context.Source.Name}: {context.State.GetPlayer(context.ChosenPlayerId.Value).Name} is chosen.");
        }
    }

    /// <summary>For bolster: a creature you control with the least toughness, or tied for it (701.39).</summary>
    internal sealed class ChooseWeakest : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            context.Selected.Clear();
            var creatures = context.Controller.Battlefield.Where(c => c.IsCreature).ToList();
            if (creatures.Count == 0) yield break;
            var least = creatures.Min(c => c.Toughness);
            var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: choose the creature that gets the counters.", creatures.Where(c => c.Toughness == least), "Choose {0}");
            yield return ask;
            context.Selected.Add(ask.CardId.Value);
        }
    }

    /// <summary>"For each suspended card you own and each permanent you control with a time counter on it, you may add or remove a time counter" (701.56).</summary>
    internal sealed class TimeTravel : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var cards = context.Controller.Battlefield.Concat(context.Controller.Exile.Where(c => !c.IsFaceDown))
                .Where(c => c.GetCounters(CounterType.Time) > 0).Select(c => (Card: c, Count: c.ZoneChangeCount)).ToList();
            foreach (var (card, count) in cards)
            {
                if (card.ZoneChangeCount != count) continue;
                var ask = new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: {card.Name} has {card.GetCounters(CounterType.Time)} time counters.", new[]
                {
                    new ChoiceOption("Remove one", value: 1), new ChoiceOption("Add one", value: 2), new ChoiceOption("Change nothing", value: 0)
                }, card.InstanceId);
                yield return ask;
                if (ask.Value == 0) continue;
                context.Game.AddCounters(card.InstanceId, CounterType.Time, ask.Value == 1 ? -1 : 1);
                // Suspend: "When the last is removed, cast it without paying its mana cost."
                if (card.Zone != ZoneType.Exile || card.GetCounters(CounterType.Time) > 0) continue;
                foreach (var request in new CastNow(new CardSet(card.Name, _ => new[] { card })) { Name = "Suspend" }.Run(context)) yield return request;
            }
        }
    }

    /// <summary>Paradigm: at the beginning of each of your first main phases, a copy of the exiled spell can be cast for free (702.192).</summary>
    internal sealed class CastCopyFromExile : Effect
    {
        private readonly CardInstance _card;

        /// <param name="card">The exiled card, or null for the one that the ability belongs to.</param>
        public CastCopyFromExile(CardInstance card = null) => _card = card;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var copy = context.Game.CopyInExile((_card ?? context.Source).InstanceId, context.ControllerId);
            foreach (var request in new CastNow(new CardSet(copy.Name, _ => new[] { copy })).Run(context)) yield return request;
            if (copy.Zone == ZoneType.Exile) context.State.StrayTokens.Add(copy);
        }
    }
}
