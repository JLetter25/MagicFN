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
        /// <summary>More than anybody needs. Without it, endless mana would give an endless list of answers.</summary>
        private const int Most = 200;
        private readonly string _cost;
        private readonly Effect _then;

        public PayAnyX(string cost, Effect then)
        {
            _cost = cost;
            _then = then;
        }

        /// <summary>For "any amount of {R}", or null.</summary>
        public string Symbol { get; set; }

        /// <summary>For "a card with mana value X", which may be 0. Everywhere else paying nothing is allowed as well, but does nothing.</summary>
        public bool AllowsZero { get; set; }

        /// <summary>What a player could pay of a cost with a number in it.</summary>
        /// <param name="limit">For "where X is less than or equal to the amount of life you gained".</param>
        public static List<int> FindPayable(EffectContext c, int playerId, Func<int, Cost> cost, int limit = Most, int least = 1) =>
            Enumerable.Range(least, Math.Max(0, Math.Min(limit, Most) - least + 1)).TakeWhile(n => c.Game.CouldPay(playerId, cost(n), c.Source)).ToList();

        private Cost For(int x) => Cost.OfMana(Symbol == null ? _cost.Replace("{X}", "{" + x + "}") : string.Concat(Enumerable.Repeat(Symbol, x)));

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var possible = FindPayable(context, context.ControllerId, For, least: AllowsZero ? 0 : 1);
            if (AllowsZero && _then is WhenYouDo then)
            {
                possible = possible.Where(x =>
                {
                    context.Item.X = x;
                    return then.HasTargets(context);
                }).ToList();
                context.Item.X = 0;
            }
            if (possible.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.X, context.ControllerId, $"{context.Source.Name}: pay {(Symbol == null ? _cost : "any amount of " + Symbol)}? Choose X.",
                new[] { new ChoiceOption(AllowsZero ? "Don't" : "Pay nothing", value: -1) }.Concat(possible.Select(x => new ChoiceOption($"X = {x}", value: x))), context.Source.InstanceId);
            yield return ask;
            if (ask.Value < 0) yield break;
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

    /// <summary>"X is the mana value of a commander you own": with several of them, the player chooses first which one counts.</summary>
    internal sealed class ChooseCommander : Effect
    {
        private readonly Amount _value;

        /// <param name="value">What the mana value of the chosen one settles.</param>
        public ChooseCommander(Amount value) => _value = value;

        public static IEnumerable<CardInstance> Find(EffectContext c) => Find(c, c.ControllerId);

        /// <summary>The commanders that a player owns on the battlefield, whoever controls them, and in the command zone.</summary>
        public static IEnumerable<CardInstance> Find(EffectContext c, int playerId) =>
            c.State.Cards.Where(o => o.IsCommander && o.OwnerId == playerId && (o.Zone == ZoneType.Battlefield || o.Zone == ZoneType.Command));

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var options = Find(context).ToList();
            if (options.Select(o => o.ManaValue).Distinct().Count() < 2) yield break;
            var ask = new ChoiceRequest(ChoiceType.Card, context.ControllerId, $"{context.Source.Name}: X is the mana value of one of your commanders. Which one?",
                options.Select(o => new ChoiceOption($"{o.Name} (mana value {o.ManaValue})", o.InstanceId)));
            yield return ask;
            context.Settled[_value] = context.State.GetCard(ask.CardId.Value).ManaValue;
        }
    }

    /// <summary>"For each suspended card you own and each permanent you control with a time counter on it, you may add or remove a time counter" (701.56).</summary>
    internal sealed class TimeTravel : Effect
    {
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var cards = context.Controller.Battlefield.Where(c => c.GetCounters(CounterType.Time) > 0).Concat(context.Controller.Exile.Where(c => c.IsSuspended)).ToList();
            var changes = new List<(int CardId, int Change)>();
            foreach (var card in cards)
            {
                var ask = Ask(context, card);
                yield return ask;
                changes.Add((card.InstanceId, ask.Value));
            }
            foreach (var (cardId, change) in changes.Where(c => c.Change != 0)) context.Game.AddCounters(cardId, CounterType.Time, change);
        }

        /// <summary>The value of the answer is what changes: -1, 1 or 0.</summary>
        internal static ChoiceRequest Ask(EffectContext context, CardInstance card) => new ChoiceRequest(ChoiceType.Mode, context.ControllerId,
            $"{context.Source.Name}: {card.Name} has {card.GetCounters(CounterType.Time)} time counters.", new[]
            {
                new ChoiceOption("Remove one", value: -1), new ChoiceOption("Add one", value: 1), new ChoiceOption("Change nothing", value: 0)
            }, card.InstanceId);
    }

    /// <summary>Paradigm: at the beginning of each of your first main phases, a copy of the exiled spell can be cast for free (702.192).</summary>
    internal sealed class CastCopyFromExile : Effect
    {
        private readonly CardInstance _card;

        /// <param name="card">The exiled card, or null for the one that the ability belongs to.</param>
        public CastCopyFromExile(CardInstance card = null) => _card = card;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var copy = context.Game.CopyCard((_card ?? context.Source).InstanceId, context.ControllerId);
            foreach (var request in new CastNow(new CardSet(copy.Name, _ => new[] { copy })).Run(context)) yield return request;
            if (copy.Zone == ZoneType.Exile) context.State.StrayTokens.Add(copy);
        }
    }
}
