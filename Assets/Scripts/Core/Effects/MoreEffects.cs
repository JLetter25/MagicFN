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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context) => _run(context);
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var request in RunFor(_who.Find(context), _effect, context)) yield return request;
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var you = context.Controller;
            context.Selected.Clear();
            var cards = new List<CardInstance>();
            foreach (var filter in _filters)
            {
                var before = cards.ToList();
                var one = new List<CardInstance>();
                foreach (var request in Searching.Choose(context, you, you, _ => Wording.One(filter.Text), c => filter.Matches(c, context) && !before.Contains(c), 1, one)) yield return request;
                cards.AddRange(one);
            }
            Searching.Finish(context, you, you, cards);
            var found = cards.Select(c => c.InstanceId).ToList();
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

    /// <summary>What can happen to the top card of a library.</summary>
    internal sealed class TopCardWay
    {
        public TopCardWay(string text, Effect effect, bool isOptional)
        {
            Text = text;
            Effect = effect;
            IsOptional = isOptional;
        }

        /// <summary>For the button, such as "Put it into your hand".</summary>
        public string Text { get; }
        public Effect Effect { get; }

        /// <summary>For "you may".</summary>
        public bool IsOptional { get; }
    }

    /// <summary>
    /// "Reveal the top card of your library. If it's a land card, ... Otherwise, ...", and the same for a look at it. All that the player may do
    /// with the card is one question.
    /// </summary>
    internal sealed class SortTopCard : Effect
    {
        private readonly bool _isRevealed;
        private readonly PlayerSet _whose;

        public SortTopCard(bool isRevealed, PlayerSet whose = null)
        {
            _isRevealed = isRevealed;
            _whose = whose ?? PlayerSet.You;
        }

        /// <summary>What happens to a card that fits, which is the selected one then. The first one that fits counts.</summary>
        public (CardFilter Filter, TopCardWay Way)[] Cases { get; set; } = Array.Empty<(CardFilter, TopCardWay)>();

        /// <summary>What happens to all others, and also when the player does not want what they may do with a card that fits. Null for nothing.</summary>
        public TopCardWay Otherwise { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var player in _whose.Find(context))
            {
                var card = player.Library.FirstOrDefault();
                if (card == null) continue;
                if (_isRevealed) context.Game.Write($"{player.Name} reveals {card.Name}.");
                context.Selected.Clear();
                context.Selected.Add(card.InstanceId);
                var ways = new[] { Cases.FirstOrDefault(o => o.Filter.Matches(card, context)).Way, Otherwise }.Where(w => w != null).ToList();
                var must = ways.FirstOrDefault(w => !w.IsOptional);
                var choices = ways.TakeWhile(w => w.IsOptional).ToList();
                var then = must;
                // Whoever looks at the card gets to see it, also when there is nothing to decide.
                if (choices.Count > 0 || (must == null && !_isRevealed))
                {
                    var options = choices.Select((w, i) => new ChoiceOption(context.FillIn(w.Text), value: i + 1)).Append(new ChoiceOption(must == null ? "Leave it on top" : context.FillIn(must.Text))).ToList();
                    var ask = new ChoiceRequest(ChoiceType.YesOrNo, context.ControllerId, $"{context.Source.Name}: {card.Name} is on top of your library.", options, card.InstanceId) { IsAlwaysAsked = true };
                    yield return ask;
                    if (ask.Value > 0) then = choices[ask.Value - 1];
                }
                if (then != null) foreach (var request in then.Effect.Run(context)) yield return request;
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
        internal override bool IsForGroup => Who.IsDeciding;

        public SearchForAmount(CardFilter filter, Amount count, ZoneType to, bool isTapped)
        {
            _filter = filter;
            _count = count;
            _to = to;
            _isTapped = isTapped;
        }

        /// <summary>The search with the numbers as they are now.</summary>
        internal SearchLibrary Create(EffectContext context)
        {
            var counts = Who.Find(context).ToDictionary(p => p, p => Math.Min(100, Math.Max(0, context.EvaluateFor(p, _count))));
            return new SearchLibrary(_filter, Enumerable.Repeat(_to, counts.Values.DefaultIfEmpty(0).Max()).ToArray()) { IsTapped = _isTapped, Who = Who, Most = player => counts[player] };
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context) => Create(context).Run(context);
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

        internal override bool IsForGroup => _who.IsDeciding;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // Everybody's number is counted before anything changes, and then all of them do it at the same time (101.4).
            var counts = _who.Find(context).Select(p => (Player: p, Count: _count(p, context))).ToList();
            var players = new PlayerSet(string.Join(" and ", counts.Select(c => c.Player.Name)), _ => counts.Select(c => c.Player));
            return _create(players, new Amount("their number", c => counts.Where(n => n.Player.PlayerId == c.CurrentPlayerId).Sum(n => n.Count))).Run(context);
        }
    }

    /// <summary>Discards the cards that were chosen before, and draws as many, or some more.</summary>
    internal sealed class DiscardSelectedAndDraw : Effect
    {
        private readonly int _more;
        public DiscardSelectedAndDraw(int more) => _more = more;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
        private readonly Question _question;
        private readonly Effect _yes;
        private readonly Effect _no;

        /// <summary>What the two buttons say.</summary>
        internal (string Yes, string No) Answers { get; set; } = ("Yes", "No");

        public AskPlayer(PlayerSet who, Question question, Effect yes, Effect no)
        {
            _who = who;
            _question = question;
            _yes = yes;
            _no = no;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var answers = new List<(PlayerState Player, bool IsYes)>();
            foreach (var player in _who.Find(context))
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: {_question.For(context, player)}", context.Source.InstanceId, Answers.Yes, Answers.No);
                yield return ask;
                answers.Add((player, ask.IsYes));
            }
            // "That player" in what follows is whoever answered.
            foreach (var request in RunFor(answers.Where(a => a.IsYes).Select(a => a.Player).ToList(), _yes, context)) yield return request;
            foreach (var request in RunFor(answers.Where(a => !a.IsYes).Select(a => a.Player).ToList(), _no, context)) yield return request;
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

        /// <summary>For "up to two": a player may also keep fewer.</summary>
        internal bool IsUpTo { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var sacrificed = new List<int>();
            foreach (var player in _who.Find(context))
            {
                var left = player.Battlefield.Where(c => _filter.Matches(c, context)).ToList();
                var count = _count.Evaluate(context);
                if (left.Count <= count)
                {
                    if (left.Count == 0 || !IsUpTo) continue;
                    // One answer is enough for what nearly everybody wants.
                    var all = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: you may keep {string.Join(" and ", left.Select(c => c.Name))}.", context.Source.InstanceId,
                        left.Count == 1 ? "Keep it" : "Keep them all", left.Count == 1 ? "Sacrifice it" : "Sacrifice some");
                    yield return all;
                    if (all.IsYes) continue;
                    if (left.Count == 1) count = 0;
                }
                for (; count > 0 && left.Count > 0; count--)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: which do you keep?", left, "Keep {0}", IsUpTo ? "Keep no more" : null);
                    yield return ask;
                    if (ask.CardId == null) break;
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var all = _cards.Recall(context).SelectMany(o => Enumerable.Repeat(o, 1 << Math.Min(4, context.State.FindRules(RuleType.ExploresAgain, context.State.GetPlayer(context.Remember(o).ControllerId)).Count()))).ToList();
            foreach (var creature in all)
            {
                if (context.State.IsMoveOpen) yield return null;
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                foreach (var request in CounterMoves.Remove(context, card, _count.Evaluate(context), IsExact)) yield return request;
            }
        }
    }

    /// <summary>The controller of the ability looks at cards. The others learn no more than that.</summary>
    internal sealed class LookAtCards : SimpleEffect
    {
        private readonly PlayerSet _whose;
        private readonly Func<PlayerState, IEnumerable<CardInstance>> _find;
        private bool _isHand;

        public LookAtCards(PlayerSet whose, Func<PlayerState, IEnumerable<CardInstance>> find)
        {
            _whose = whose;
            _find = find;
        }

        /// <summary>For "look at target player's hand". The cards are found as <see cref="CardSet.Selected"/> for "from among those cards".</summary>
        public static LookAtCards Hand(PlayerSet whose) => new LookAtCards(whose, p => p.Hand) { _isHand = true };

        protected override void Apply(EffectContext context)
        {
            if (_isHand) context.Selected.Clear();
            foreach (var player in _whose.Find(context))
            {
                var cards = _find(player).ToList();
                context.Game.LookAt(context.ControllerId, cards);
                if (!_isHand) continue;
                context.Selected.AddRange(cards.Select(c => c.InstanceId));
                context.Game.Write(cards.Count == 0 ? $"{player.Name} has no cards in hand." : $"{context.Controller.Name} looks at the hand of {player.Name}.");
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var you = context.Controller;
            var cards = you.Library.Take(Math.Max(0, _count.Evaluate(context))).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(you.PlayerId, $"{context.Source.Name}: put one onto the battlefield?", cards.Where(c => _filter.Matches(c, context)), "Put {0} onto the battlefield", "None of them").Showing(cards);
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
            CardOrders.PutOnBottomAtRandom(context, cards.Where(c => c != taken));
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
            if (_rest == ZoneType.Library) CardOrders.PutOnBottomAtRandom(context, rest.Select(context.State.GetCard));
            else context.Game.MoveCards(rest, _rest);
        }
    }
}
