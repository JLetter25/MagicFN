using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>An effect that only one wording needs and that never asks anything. The parser says what it does.</summary>
    internal sealed class Act : SimpleEffect
    {
        private readonly Action<EffectContext> _do;

        public Act(Action<EffectContext> act)
        {
            _do = act;
        }

        protected override void Apply(EffectContext context) => _do(context);
    }

    /// <summary>The same for an effect that asks something.</summary>
    internal sealed class Script : Effect
    {
        private readonly Func<EffectContext, IEnumerable<ChoiceRequest>> _run;

        public Script(Func<EffectContext, IEnumerable<ChoiceRequest>> run)
        {
            _run = run;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context) => _run(context);
    }

    /// <summary>"You may repeat this process any number of times."</summary>
    internal sealed class RepeatWhileWanted : Effect
    {
        /// <summary>Nobody needs more, and it keeps a bot from going on forever.</summary>
        private const int Maximum = 100;
        private readonly Effect _effect;

        public RepeatWhileWanted(Effect effect)
        {
            _effect = effect;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            for (var i = 0; i < Maximum; i++)
            {
                foreach (var request in _effect.Run(context)) yield return request;
                if (context.Controller.Library.Count == 0) yield break;
                var again = ChoiceRequest.YesOrNo(context.ControllerId, $"{context.Source.Name}: repeat this process?", context.Source.InstanceId);
                yield return again;
                if (!again.IsYes) yield break;
            }
        }
    }

    /// <summary>"For each opponent, ...": the same thing once for every one of these players, who is "that player" in it.</summary>
    internal sealed class ForEachPlayer : Effect
    {
        private readonly PlayerSet _who;
        private readonly Effect _effect;

        public ForEachPlayer(PlayerSet who, Effect effect)
        {
            _who = who;
            _effect = effect;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var before = context.DecidingPlayerId;
            foreach (var player in _who.Find(context))
            {
                context.DecidingPlayerId = player.PlayerId;
                foreach (var request in _effect.Run(context)) yield return request;
            }
            context.DecidingPlayerId = before;
        }
    }

    /// <summary>"Each opponent sacrifices a creature with the greatest mana value among creatures they control."</summary>
    internal sealed class SacrificeGreatest : Effect
    {
        private readonly PlayerSet _who;
        private readonly CardFilter _filter;
        private readonly Func<CardInstance, int> _size;

        public SacrificeGreatest(PlayerSet who, CardFilter filter, Func<CardInstance, int> size)
        {
            _who = who;
            _filter = filter;
            _size = size;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var chosen = new List<int>();
            foreach (var player in _who.Find(context))
            {
                var own = player.Battlefield.Where(c => _filter.Matches(c, context)).ToList();
                if (own.Count == 0) continue;
                var greatest = own.Max(_size);
                var options = own.Where(c => _size(c) == greatest).ToList();
                if (options.Count == 1)
                {
                    chosen.Add(options[0].InstanceId);
                    continue;
                }
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: sacrifice one.", options, "Sacrifice {0}");
                yield return ask;
                if (ask.CardId is int id) chosen.Add(id);
            }
            context.Game.Sacrifice(chosen);
        }
    }

    /// <summary>"Search your library for a Forest card and a Plains card": a different search for each card.</summary>
    internal sealed class SearchForEach : Effect
    {
        private readonly CardFilter[] _filters;
        private readonly ZoneType _to;
        private readonly bool _isTapped;

        /// <param name="filters">One for each card that may be found, as in "a Forest card and a Plains card".</param>
        /// <param name="to">Where they go.</param>
        /// <param name="isTapped">For the battlefield.</param>
        public SearchForEach(CardFilter[] filters, ZoneType to, bool isTapped)
        {
            _filters = filters;
            _to = to;
            _isTapped = isTapped;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var you = context.Controller;
            context.Game.ReportSearch(you.PlayerId);
            var found = new List<int>();
            foreach (var filter in _filters)
            {
                var options = you.Library.Where(c => !found.Contains(c.InstanceId) && filter.Matches(c, context)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(you.PlayerId, $"{context.Source.Name}: find {filter.Text}.", options, "Take {0}", "Find nothing");
                yield return ask;
                if (ask.CardId is int id) found.Add(id);
            }
            if (_to == ZoneType.Battlefield)
            {
                foreach (var request in context.Game.PutOntoBattlefieldTogether(found, _ => you.PlayerId, _isTapped)) yield return request;
            }
            else
            {
                context.Game.MoveCards(found, _to);
            }
            context.Game.Shuffle(you.PlayerId);
            context.Selected.Clear();
            context.Selected.AddRange(found);
        }
    }

    /// <summary>"Reveal the top card of your library. If it's a land card, ... Otherwise, ...", and the same for a look at it.</summary>
    internal sealed class SortTopCard : Effect
    {
        private readonly bool _isRevealed;
        private readonly PlayerSet _whose;

        public SortTopCard(bool isRevealed, PlayerSet whose = null)
        {
            _isRevealed = isRevealed;
            _whose = whose ?? PlayerSet.You;
        }

        /// <summary>What happens to a card that fits, and what to one that does not. Each gets it as the selected card.</summary>
        public (CardFilter Filter, Effect Then, bool IsOptional)[] Cases { get; set; } = Array.Empty<(CardFilter, Effect, bool)>();
        public Effect Otherwise { get; set; }

        /// <summary>For "if you don't put the card onto the battlefield": also when the player does not want to.</summary>
        public bool IsAlsoForNo { get; set; }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var player in _whose.Find(context))
            {
                var card = player.Library.FirstOrDefault();
                if (card == null) continue;
                if (_isRevealed) context.Game.Write($"{player.Name} reveals {card.Name}.");
                context.Selected.Clear();
                context.Selected.Add(card.InstanceId);
                var isDone = false;
                foreach (var (filter, then, isOptional) in Cases)
                {
                    if (!filter.Matches(card, context)) continue;
                    if (isOptional)
                    {
                        var ask = ChoiceRequest.YesOrNo(context.ControllerId, $"{context.Source.Name}: the top card is {card.Name}. Use it?", card.InstanceId);
                        yield return ask;
                        if (!ask.IsYes)
                        {
                            isDone = !IsAlsoForNo;
                            break;
                        }
                    }
                    foreach (var request in then.Run(context)) yield return request;
                    isDone = true;
                    break;
                }
                if (isDone || Otherwise == null) continue;
                foreach (var request in Otherwise.Run(context)) yield return request;
            }
        }
    }

    /// <summary>"Sacrifice any number of lands. ... that many": asks one by one.</summary>
    internal sealed class SacrificeAnyNumber : Effect
    {
        private readonly CardFilter _filter;

        public SacrificeAnyNumber(CardFilter filter)
        {
            _filter = filter;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var chosen = new List<int>();
            while (true)
            {
                var options = context.Controller.Battlefield.Where(c => !chosen.Contains(c.InstanceId) && _filter.Matches(c, context)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: sacrifice how many? ({chosen.Count} so far)", options, "Sacrifice {0}", "Done");
                yield return ask;
                if (!(ask.CardId is int id)) break;
                chosen.Add(id);
            }
            context.Game.Sacrifice(chosen);
            context.LastAmount = chosen.Count;
        }
    }

    /// <summary>"Search your library for up to that many land cards": a number that is only known when it happens.</summary>
    internal sealed class SearchForAmount : Effect
    {
        private readonly CardFilter _filter;
        private readonly Amount _count;
        private readonly ZoneType _to;
        private readonly bool _isTapped;

        public SearchForAmount(CardFilter filter, Amount count, ZoneType to, bool isTapped)
        {
            _filter = filter;
            _count = count;
            _to = to;
            _isTapped = isTapped;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context) =>
            new SearchLibrary(_filter, Enumerable.Repeat(_to, Math.Min(100, Math.Max(0, _count.Evaluate(context)))).ToArray()) { IsTapped = _isTapped }.Run(context);
    }

    /// <summary>"Each player loses half their life, rounded up": an amount that is different for every player.</summary>
    internal sealed class ForEachOwnAmount : Effect
    {
        private readonly PlayerSet _who;
        private readonly Func<PlayerState, EffectContext, int> _count;
        private readonly Func<PlayerSet, Amount, Effect> _create;

        public ForEachOwnAmount(PlayerSet who, Func<PlayerState, EffectContext, int> count, Func<PlayerSet, Amount, Effect> create)
        {
            _who = who;
            _count = count;
            _create = create;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            // Everybody's number is counted before anything changes.
            foreach (var (player, count) in _who.Find(context).Select(p => (p, _count(p, context))).ToList())
            {
                foreach (var request in _create(new PlayerSet(player.Name, _ => new[] { player }), count).Run(context)) yield return request;
            }
        }
    }
}
