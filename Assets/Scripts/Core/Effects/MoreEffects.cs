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

        /// <summary>What it takes to do this, if that is not always possible.</summary>
        internal Func<EffectContext, bool> Needs { get; set; }

        internal override bool IsPossible(EffectContext context) => Needs?.Invoke(context) != false;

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

        /// <summary>What it takes to do this, if that is not always possible.</summary>
        internal Func<EffectContext, bool> Needs { get; set; }

        internal override bool IsPossible(EffectContext context) => Needs?.Invoke(context) != false;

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

        /// <summary>They exile it instead of sacrificing it.</summary>
        internal bool IsExile { get; set; }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var chosen = new List<int>();
            foreach (var player in _who.Find(context))
            {
                var own = player.Battlefield.Where(c => _filter.Matches(c, context)).ToList();
                if (own.Count == 0) continue;
                var greatest = own.Max(_size);
                var options = own.Where(c => _size(c) == greatest && (IsExile ? c.CanBeExiled : c.CanBeSacrificed)).ToList();
                if (options.Count == 0) continue;
                if (options.Count == 1)
                {
                    chosen.Add(options[0].InstanceId);
                    continue;
                }
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: {(IsExile ? "exile" : "sacrifice")} one.", options, IsExile ? "Exile {0}" : "Sacrifice {0}");
                yield return ask;
                if (ask.CardId is int id) chosen.Add(id);
            }
            if (!IsExile)
            {
                context.Game.Sacrifice(chosen);
                yield break;
            }
            context.Game.MoveCards(chosen, ZoneType.Exile);
            context.Selected.Clear();
            context.Selected.AddRange(chosen);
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
            context.Selected.Clear();
            if (!Searching.IsPossible(context, you))
            {
                context.Game.Shuffle(you.PlayerId);
                yield break;
            }
            context.Game.ReportSearch(you.PlayerId);
            var found = new List<int>();
            foreach (var filter in _filters)
            {
                var options = Searching.FindCards(context, you, you).Where(c => !found.Contains(c.InstanceId) && filter.Matches(c, context)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(Searching.FindChooser(context, you, you), $"{context.Source.Name}: find {filter.Text}.", options, "Take {0}", "Find nothing");
                yield return ask;
                if (ask.CardId is int id) found.Add(id);
            }
            var cards = found.Select(context.State.GetCard).ToList();
            Searching.GiveAway(context, you, you, cards);
            if (cards.Count == 0) found.Clear();
            if (_to == ZoneType.Battlefield)
            {
                foreach (var request in context.Game.PutOntoBattlefieldTogether(found, _ => you.PlayerId, _isTapped)) yield return request;
            }
            else
            {
                context.Game.MoveCards(found, _to);
            }
            context.Game.Shuffle(you.PlayerId);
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
                var options = context.Controller.Battlefield.Where(c => !chosen.Contains(c.InstanceId) && c.CanBeSacrificed && _filter.Matches(c, context)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: sacrifice how many ({chosen.Count} so far)?", options, "Sacrifice {0}", "Done");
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

        public PlayerSet Who { get; set; } = PlayerSet.You;

        public SearchForAmount(CardFilter filter, Amount count, ZoneType to, bool isTapped)
        {
            _filter = filter;
            _count = count;
            _to = to;
            _isTapped = isTapped;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context) =>
            new SearchLibrary(_filter, Enumerable.Repeat(_to, Math.Min(100, Math.Max(0, _count.Evaluate(context)))).ToArray()) { IsTapped = _isTapped, Who = Who }.Run(context);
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

    /// <summary>Discards the cards that were chosen before, and draws as many, or some more.</summary>
    internal sealed class DiscardSelectedAndDraw : Effect
    {
        private readonly int _more;
        public DiscardSelectedAndDraw(int more) => _more = more;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var cards = context.Selected.ToList();
            if (cards.Count > 0) foreach (var request in context.Game.DiscardByEffect(context.ControllerId, cards)) yield return request;
            foreach (var request in Draws.Take(context, context.ControllerId, cards.Count + _more)) yield return request;
        }
    }

    /// <summary>"Target opponent may have you draw three cards. If they don't, ...": they choose what happens.</summary>
    internal sealed class AskPlayer : Effect
    {
        private readonly PlayerSet _who;
        private readonly string _question;
        private readonly Effect _yes;
        private readonly Effect _no;

        /// <summary>The cards whose names take the place of {0} in the question.</summary>
        internal CardSet About { get; set; }

        /// <summary>What the two buttons say.</summary>
        internal (string Yes, string No) Answers { get; set; } = ("Yes", "No");

        public AskPlayer(PlayerSet who, string question, Effect yes, Effect no)
        {
            _who = who;
            _question = question;
            _yes = yes;
            _no = no;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var before = context.DecidingPlayerId;
            foreach (var player in _who.Find(context))
            {
                var question = About == null ? _question : _question.Replace("{0}", string.Join(" and ", About.Find(context).Select(c => c.Name)));
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: {question}", context.Source.InstanceId, Answers.Yes, Answers.No);
                yield return ask;
                // "That player" in what follows is whoever answered.
                context.DecidingPlayerId = player.PlayerId;
                foreach (var request in (ask.IsYes ? _yes : _no).Run(context)) yield return request;
            }
            context.DecidingPlayerId = before;
        }
    }

    /// <summary>"Each player chooses two creatures they control, then sacrifices the rest."</summary>
    internal sealed class KeepSome : Effect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;
        private readonly CardFilter _filter;

        public KeepSome(PlayerSet who, Amount count, CardFilter filter)
        {
            _who = who;
            _count = count;
            _filter = filter;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var sacrificed = new List<int>();
            foreach (var player in _who.Find(context))
            {
                var left = player.Battlefield.Where(c => _filter.Matches(c, context)).ToList();
                for (var i = _count.Evaluate(context); i > 0 && left.Count > 0; i--)
                {
                    if (left.Count <= i)
                    {
                        left.Clear();
                        break;
                    }
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: which do you keep?", left, "Keep {0}");
                    yield return ask;
                    left.Remove(context.State.GetCard(ask.CardId.Value));
                }
                sacrificed.AddRange(left.Select(c => c.InstanceId));
            }
            context.Game.Sacrifice(sacrificed);
        }
    }

    /// <summary>"Reveal the top card of your library. If it's a land, put it into your hand. Otherwise, put a +1/+1 counter on this ..."</summary>
    internal sealed class Explore : Effect
    {
        private readonly CardSet _cards;
        public Explore(CardSet cards) => _cards = cards;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var all = _cards.Recall(context).SelectMany(o => Enumerable.Repeat(o, 1 << Math.Min(4, context.State.FindRules(RuleType.ExploresAgain, context.State.GetPlayer(context.Remember(o).ControllerId)).Count()))).ToList();
            foreach (var creature in all)
            {
                var player = context.State.GetPlayer(context.Remember(creature).ControllerId);
                var card = player.Library.FirstOrDefault();
                if (card != null) context.Game.Write($"{player.Name} reveals {card.Name}.");
                if (card != null && card.Effective.HasType("Land"))
                {
                    context.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                    context.Game.Report(new TriggerEvent(TriggerType.Explores) { Card = creature, Source = card, PlayerId = player.PlayerId });
                    continue;
                }
                if (creature.Zone == ZoneType.Battlefield && _cards.Find(context).Contains(creature)) context.Game.AddCounters(creature.InstanceId, CounterType.PlusOnePlusOne, 1);
                if (card != null)
                {
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{creature.Name} explores: put {card.Name} into your graveyard?", card.InstanceId, "Into the graveyard", "Leave it on top");
                    yield return ask;
                    if (ask.IsYes) context.Game.MoveCard(card.InstanceId, ZoneType.Graveyard);
                }
                context.Game.Report(new TriggerEvent(TriggerType.Explores) { Card = creature, Source = card, PlayerId = player.PlayerId });
            }
        }
    }

    /// <summary>"Return target spell or permanent to its owner's hand."</summary>
    internal sealed class ReturnSpellOrPermanent : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly ZoneType _to;

        public ReturnSpellOrPermanent(CardSet cards, ZoneType to)
        {
            _cards = cards;
            _to = to;
        }

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                if (card.Zone == ZoneType.Stack) context.Game.TakeFromStack(card.InstanceId, _to);
                else context.Game.MoveCard(card.InstanceId, _to);
            }
        }
    }

    /// <summary>
    /// "Deals 4 damage divided as you choose among any number of targets." The division was announced with the targets. Only a
    /// number that was not known then is divided when it happens.
    /// </summary>
    internal sealed class DivideDamage : Effect
    {
        private readonly Amount _amount;
        private readonly int _first;
        private readonly int _count;

        public DivideDamage(Amount amount, int first, int count)
        {
            _amount = amount;
            _first = first;
            _count = count;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var announced = context.Targets.Zip(context.Shares, (t, share) => (Target: t, Share: share)).Skip(_first).Take(_count).Where(t => !t.Target.IsNone && t.Share > 0).ToList();
            if (announced.Count > 0)
            {
                context.Game.DealDamage(context.Source.InstanceId, announced);
                yield break;
            }
            var targets = context.Targets.Skip(_first).Take(_count).Where(t => !t.IsNone).ToList();
            var amount = _amount.Evaluate(context);
            // Everything that is targeted gets at least 1.
            var given = targets.Take(Math.Max(0, amount)).Select(_ => 1).ToList();
            if (given.Count == 0) yield break;
            string NameOf(GameTarget t) => t.PlayerId is int id ? context.State.GetPlayer(id).Name : context.State.GetCard(t.CardId.Value).Name;
            if (given.Count == 1)
            {
                given[0] = amount;
            }
            else
            {
                for (var left = amount - given.Count; left > 0; left--)
                {
                    var ask = new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: who gets another point of damage ({left} left)?",
                        given.Select((n, i) => new ChoiceOption($"{NameOf(targets[i])} ({n})", targets[i].CardId, i)), context.Source.InstanceId);
                    yield return ask;
                    given[ask.Value]++;
                }
            }
            context.Game.DealDamage(context.Source.InstanceId, given.Select((n, i) => (targets[i], n)).ToList());
        }
    }

    /// <summary>"Remove up to three counters from target permanent."</summary>
    internal sealed class RemoveUpTo : Effect
    {
        private readonly CardSet _cards;
        private readonly Amount _count;

        /// <summary>For "remove a counter": the player only chooses which kind.</summary>
        internal bool IsExact { get; set; }

        public RemoveUpTo(CardSet cards, Amount count)
        {
            _cards = cards;
            _count = count;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                for (var left = _count.Evaluate(context); left > 0; left--)
                {
                    var kinds = card.Counters.Where(c => c.Value > 0).Select(c => c.Key).ToList();
                    if (kinds.Count == 0) break;
                    var ask = new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: remove a counter from {card.Name}{(IsExact || left > 1000 ? "" : $" ({left} left)")}?",
                        kinds.Select((k, i) => new ChoiceOption($"Remove {Wording.AddArticle(k)} counter", value: i)).Concat(new[] { new ChoiceOption("Done", value: -1) }.Where(_ => !IsExact)), card.InstanceId);
                    yield return ask;
                    if (ask.Value < 0) break;
                    context.Game.AddCounters(card.InstanceId, kinds[ask.Value], -1);
                }
            }
        }
    }

    /// <summary>Shows cards to the controller of the ability only.</summary>
    internal sealed class LookAtCards : Effect
    {
        private readonly PlayerSet _whose;
        private readonly Func<PlayerState, IEnumerable<CardInstance>> _find;

        public LookAtCards(PlayerSet whose, Func<PlayerState, IEnumerable<CardInstance>> find)
        {
            _whose = whose;
            _find = find;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var player in _whose.Find(context))
            {
                var names = _find(player).Select(c => c.Name).ToList();
                if (names.Count > 0) yield return new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: you see {string.Join(", ", names)}.", new[] { new ChoiceOption("OK") }, context.Source.InstanceId);
            }
        }
    }

    /// <summary>"Look at the top four cards. You may put a land onto the battlefield. If you don't, put a card into your hand."</summary>
    internal sealed class BattlefieldOrHand : Effect
    {
        private readonly Amount _count;
        private readonly CardFilter _filter;
        private readonly bool _isTapped;

        public BattlefieldOrHand(Amount count, CardFilter filter, bool isTapped)
        {
            _count = count;
            _filter = filter;
            _isTapped = isTapped;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var you = context.Controller;
            var cards = you.Library.Take(Math.Max(0, _count.Evaluate(context))).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(you.PlayerId, $"{context.Source.Name}: put one onto the battlefield?", cards.Where(c => _filter.Matches(c, context)), "Put {0} onto the battlefield", "None of them");
            yield return ask;
            CardInstance taken = null;
            if (ask.CardId is int id)
            {
                taken = context.State.GetCard(id);
                foreach (var request in context.Game.PutOntoBattlefield(id, you.PlayerId, _isTapped)) yield return request;
            }
            else
            {
                var other = ChoiceRequest.ForCards(you.PlayerId, $"{context.Source.Name}: which card goes into your hand?", cards, "Take {0}");
                yield return other;
                taken = context.State.GetCard(other.CardId.Value);
                context.Game.MoveCard(taken.InstanceId, ZoneType.Hand);
            }
            var rest = cards.Where(c => c != taken).Select(c => c.InstanceId).ToList();
            context.State.Random.Shuffle(rest);
            context.Game.MoveCards(rest, ZoneType.Library, toLibraryBottom: true);
        }
    }

    /// <summary>"Reveal cards from the top of your library until you reveal a land card. Put that card onto the battlefield tapped and the rest ..."</summary>
    internal sealed class DigFor : Effect
    {
        private readonly CardFilter _filter;
        private readonly ZoneType _to;
        private readonly bool _isTapped;
        private readonly ZoneType _rest;

        public DigFor(CardFilter filter, ZoneType to, bool isTapped, ZoneType rest)
        {
            _filter = filter;
            _to = to;
            _isTapped = isTapped;
            _rest = rest;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var you = context.Controller;
            var found = you.Library.FirstOrDefault(c => _filter.Matches(c, context));
            var rest = you.Library.TakeWhile(c => c != found).Select(c => c.InstanceId).ToList();
            context.Game.Write($"{you.Name} reveals {string.Join(", ", rest.Select(id => context.State.GetCard(id).Name).Concat(found == null ? new string[0] : new[] { found.Name }))}.");
            context.Selected.Clear();
            if (found != null)
            {
                context.Selected.Add(found.InstanceId);
                if (_to == ZoneType.Battlefield)
                {
                    foreach (var request in context.Game.PutOntoBattlefield(found.InstanceId, you.PlayerId, _isTapped)) yield return request;
                }
                else
                {
                    context.Game.MoveCard(found.InstanceId, _to);
                }
            }
            if (_rest == ZoneType.Library) context.State.Random.Shuffle(rest);
            context.Game.MoveCards(rest, _rest, toLibraryBottom: _rest == ZoneType.Library);
        }
    }
}
