using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// One building block of what a card does. Effects are immutable data, so one instance is shared by every
    /// copy of a card.
    /// </summary>
    /// <remarks>
    /// Do is an iterator so that an effect can stop in the middle to ask a player something: it yields the
    /// question, and reads the answer from it when the engine continues. Null only lets the engine finish what it
    /// has begun, such as asking where a commander goes. Whatever looks at cards that it has just moved or destroyed
    /// has to do that first: "if (context.State.IsMoveOpen) yield return null;".
    /// </remarks>
    public abstract class Effect
    {
        protected abstract IEnumerable<ChoiceRequest> Do(EffectContext context);

        /// <summary>All that is asked about the cards it moves is answered before the next effect, which can depend on it.</summary>
        public IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var request in Do(context)) yield return request;
            if (context.State.IsMoveOpen) yield return null;
        }

        /// <summary>
        /// Whether a player may choose to do this. Nobody can choose what is impossible (608.2d), so "you may exile it. If you do, ..."
        /// does nothing when "it" is gone.
        /// </summary>
        internal virtual bool IsPossible(EffectContext context) => true;

        /// <summary>False when nobody has to choose anything for it, so that what comes after it does not depend on such a choice.</summary>
        internal virtual bool HasChoice => true;

        /// <summary>
        /// Whether this can be done by all of <see cref="PlayerSet.Deciding"/> at once: everybody chooses first, and then it happens at the
        /// same time (101.4 and 608.2e). Otherwise one player does all of it before the next one.
        /// </summary>
        internal virtual bool IsForGroup => false;

        /// <summary>What it does to <see cref="PlayerSet.Deciding"/>, in words for a button. Null when it does something else.</summary>
        internal virtual string DescribeForDeciding(EffectContext context) => null;

        /// <summary>
        /// The mana that its controller would get now, if this belongs to a mana ability. There are several such lists when one choice counts for all of
        /// it, as in "three mana of any one color", and none for what makes no mana.
        /// </summary>
        /// <param name="context">Who uses which ability.</param>
        /// <param name="like">One mana from that permanent, whose type is still to be set.</param>
        internal virtual IEnumerable<IReadOnlyList<ComingMana>> FindMana(EffectContext context, ManaUnit like) => Array.Empty<IReadOnlyList<ComingMana>>();

        /// <summary>
        /// What comes before the next instruction, because that one may depend on it: whoever has to decide where a card goes does so, and
        /// what was exiled until something left the battlefield returns (610.3).
        /// </summary>
        internal static IEnumerable<ChoiceRequest> CatchUp(IGameEffects game)
        {
            if (game.State.IsMoveOpen) yield return null;
            foreach (var request in game.ReturnExiledCards()) yield return request;
        }

        /// <summary>Lets several players do this, together if it can be done together. The active player is the first (101.4).</summary>
        internal static IEnumerable<ChoiceRequest> RunFor(IReadOnlyCollection<PlayerState> all, Effect effect, EffectContext context)
        {
            var before = context.DecidingPlayerId;
            var players = context.State.TurnOrderFrom(context.State.ActivePlayerId).Where(all.Contains).ToList();
            if (effect.IsForGroup && players.Count > 1)
            {
                context.DecidingPlayers = players.Select(p => p.PlayerId).ToList();
                foreach (var request in effect.Run(context)) yield return request;
                context.DecidingPlayers = null;
                yield break;
            }
            foreach (var player in players)
            {
                context.DecidingPlayerId = player.PlayerId;
                foreach (var request in effect.Run(context)) yield return request;
            }
            context.DecidingPlayerId = before;
        }
    }

    /// <summary>An effect that never has to ask anything.</summary>
    public abstract class SimpleEffect : Effect
    {
        internal sealed override bool HasChoice => false;

        protected abstract void Apply(EffectContext context);

        protected sealed override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            Apply(context);
            yield break;
        }
    }

    /// <summary>Several effects, one after the other.</summary>
    public sealed class Sequence : Effect
    {
        public Sequence(params Effect[] steps)
        {
            Steps = steps;
        }

        public IReadOnlyList<Effect> Steps { get; }

        /// <summary>True for one sentence and all that come after it.</summary>
        internal bool IsBySentence { get; set; }

        /// <summary>Without a choice at the beginning, one possible step is enough. After one, the others are about what was chosen.</summary>
        internal override bool IsPossible(EffectContext context) =>
            Steps.Count == 0 || Steps[0].IsPossible(context) || (!Steps[0].HasChoice && Steps.Skip(1).Any(step => step.IsPossible(context)));

        internal override bool IsForGroup => Steps.All(step => step.IsForGroup);

        internal override IEnumerable<IReadOnlyList<ComingMana>> FindMana(EffectContext context, ManaUnit like)
        {
            var all = Steps.Select(step => step.FindMana(context, like).ToList()).Where(ways => ways.Count > 0).ToList();
            return all.Count == 0 ? base.FindMana(context, like) : all.Aggregate((before, ways) => before.SelectMany(_ => ways, (one, other) => (IReadOnlyList<ComingMana>)one.Concat(other).ToList()).ToList());
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var step in Steps)
            {
                foreach (var request in CatchUp(context.Game)) yield return request;
                foreach (var request in step.Run(context)) yield return request;
                // What a permanent does as something happens to it does not wait for the other steps.
                foreach (var request in context.Game?.DoWhatHappened() ?? Enumerable.Empty<ChoiceRequest>()) yield return request;
            }
        }
    }

    /// <summary>"If it's a land card, create a Treasure token. If it's a nonland card, ...": the second part is still about that card, and not about the token.</summary>
    internal sealed class AboutTheSame : Effect
    {
        private readonly Effect _first;
        private readonly Effect _second;

        public AboutTheSame(Effect first, Effect second)
        {
            _first = first;
            _second = second;
        }

        internal override bool IsPossible(EffectContext context) => _first.IsPossible(context) || _second.IsPossible(context);

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var selected = context.Selected.ToList();
            foreach (var request in _first.Run(context)) yield return request;
            context.Selected.Clear();
            context.Selected.AddRange(selected);
            foreach (var request in _second.Run(context)) yield return request;
        }
    }

    /// <summary>
    /// "... If you do, ..." and "... When you do, ...": the first part is a cost, so it has to be possible, but what other effects make of
    /// it does not matter (118.12).
    /// </summary>
    internal sealed class IfYouDo : Effect
    {
        private readonly Effect _cost;
        private readonly Effect _then;

        public IfYouDo(Effect cost, Effect then)
        {
            _cost = cost;
            _then = then;
        }

        internal IEnumerable<Effect> Effects => new[] { _cost, _then };

        private IReadOnlyList<Effect> Parts => _cost is Sequence sequence && !sequence.IsBySentence ? sequence.Steps : new[] { _cost };

        internal override bool IsPossible(EffectContext context) => Parts.Count == 0 || Parts[0].IsPossible(context);

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var part in Parts)
            {
                // Who has to do it does as much as possible, but that is not enough for the rest.
                var isPossible = part.IsPossible(context);
                foreach (var request in part.Run(context)) yield return request;
                foreach (var request in CatchUp(context.Game)) yield return request;
                if (!isPossible) yield break;
            }
            foreach (var request in _then.Run(context)) yield return request;
        }
    }

    /// <summary>
    /// "Return it to the battlefield. It's a Zombie in addition to its other types." It already is one as it enters
    /// (611.2e), so whatever looks at what enters sees a Zombie.
    /// </summary>
    internal sealed class EnterAs : Effect
    {
        private readonly Effect _enter;
        private readonly Effect _change;

        /// <summary>What returns only later, such as at the next end step, also changes only then.</summary>
        public static Effect Create(Effect enter, Effect change) =>
            enter is SetUpTrigger later ? later.With(effect => new EnterAs(effect, change)) : (Effect)new EnterAs(enter, change);

        private EnterAs(Effect enter, Effect change)
        {
            _enter = enter;
            _change = change;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var hasChanged = false;
            context.Game.AsItEnters = card =>
            {
                hasChanged = true;
                var before = context.Selected.ToList();
                context.Selected.Clear();
                context.Selected.Add(card.InstanceId);
                foreach (var request in _change.Run(context)) if (request != null) throw new InvalidOperationException("Nothing can be asked while a card enters.");
                context.Selected.Clear();
                context.Selected.AddRange(before);
            };
            context.Game.IsEnteringWithoutAbilities = _change is ChangeUntilEot change && change.RemovesAbilities(context);
            try
            {
                foreach (var request in _enter.Run(context)) yield return request;
            }
            finally
            {
                context.Game.AsItEnters = null;
                context.Game.IsEnteringWithoutAbilities = false;
            }
            if (hasChanged) yield break;
            foreach (var request in _change.Run(context)) yield return request;
        }
    }

    /// <summary>
    /// "Return it to the battlefield with a +1/+1 counter on it." It has the counter as it enters (122.6a), so whatever looks at what enters sees it,
    /// and what adds to counters does so once for all that it enters with.
    /// </summary>
    internal sealed class EnterWith : Effect
    {
        private readonly Effect _enter;
        private readonly (string Type, Amount Count, CardFilter OnlyOn)[] _counters;

        public static Effect Create(Effect enter, string type, Amount count, CardFilter onlyOn = null) => Create(enter, (type, count, onlyOn));

        /// <summary>What returns only later, such as at the next end step, also gets its counters only then.</summary>
        public static Effect Create(Effect enter, params (string Type, Amount Count, CardFilter OnlyOn)[] counters) =>
            enter is SetUpTrigger later ? later.With(effect => new EnterWith(effect, counters)) : (Effect)new EnterWith(enter, counters);

        private EnterWith(Effect enter, (string, Amount, CardFilter)[] counters)
        {
            _enter = enter;
            _counters = counters;
        }

        internal override bool IsPossible(EffectContext context) => _enter.IsPossible(context);
        internal override bool HasChoice => _enter.HasChoice;
        internal override bool IsForGroup => _enter.IsForGroup;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // How many there are is certain before anything moves (608.2h).
            var gets = _counters.Select(c => (c.Type, Amount: c.Count.Evaluate(context), c.OnlyOn)).Where(c => c.Amount > 0).ToList();
            var before = context.Game.CountersForEntering;
            context.Game.CountersForEntering = card => gets.Where(g => g.OnlyOn?.Matches(card, context) != false).Select(g => (g.Type, g.Amount)).Concat(before?.Invoke(card) ?? Array.Empty<(string, int)>());
            try
            {
                foreach (var request in _enter.Run(context)) yield return request;
            }
            finally
            {
                context.Game.CountersForEntering = before;
            }
        }
    }

    /// <summary>"Return those cards to the battlefield. If a land enters this way, it enters tapped."</summary>
    internal sealed class EnterTapped : Effect
    {
        private readonly Effect _enter;
        private readonly CardFilter _which;

        /// <summary>What returns only later, such as at the next end step, is also tapped only then.</summary>
        public static Effect Create(Effect enter, CardFilter which) => enter is SetUpTrigger later ? later.With(effect => new EnterTapped(effect, which)) : (Effect)new EnterTapped(enter, which);

        private EnterTapped(Effect enter, CardFilter which)
        {
            _enter = enter;
            _which = which;
        }

        internal override bool IsPossible(EffectContext context) => _enter.IsPossible(context);

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var before = context.Game.EntersTapped;
            context.Game.EntersTapped = card => _which.Matches(card, context) || before?.Invoke(card) == true;
            try
            {
                foreach (var request in _enter.Run(context)) yield return request;
            }
            finally
            {
                context.Game.EntersTapped = before;
            }
        }
    }

    /// <summary>For "if ..., do this" and "... instead".</summary>
    public sealed class Conditional : Effect
    {
        private readonly Condition _condition;
        private readonly Effect _then;
        private readonly Effect _otherwise;

        public Conditional(Condition condition, Effect then, Effect otherwise = null)
        {
            _condition = condition;
            _then = then;
            _otherwise = otherwise;
        }

        internal override bool IsPossible(EffectContext context) => (_condition.IsMet(context) ? _then : _otherwise)?.IsPossible(context) != false;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context) =>
            (_condition.IsMet(context) ? _then : _otherwise)?.Run(context) ?? Enumerable.Empty<ChoiceRequest>();
    }

    /// <summary>"You may ..." and "You may pay ... If you do, ...".</summary>
    public sealed class OptionalMay : Effect
    {
        private readonly Question _question;
        private readonly Effect _effect;

        public OptionalMay(Question question, Effect effect)
        {
            _question = question;
            _effect = effect;
        }

        /// <summary>Who decides. Usually the controller.</summary>
        public PlayerSet Who { get; internal set; } = PlayerSet.You;

        /// <summary>For "Do this only once each turn."</summary>
        internal bool IsOncePerTurn { get; set; }

        /// <summary>What it costs to say yes, or null.</summary>
        public Cost Cost { get; internal set; }

        /// <summary>For "you may pay {1}. If you do, draw a card. If ..., draw two cards instead." The cost is the same.</summary>
        internal OptionalMay With(Condition condition, Effect instead) =>
            new OptionalMay(_question, new Conditional(condition, instead, _effect)) { Who = Who, IsOncePerTurn = IsOncePerTurn, Cost = Cost };

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            if (IsOncePerTurn && context.WasDone(this)) yield break;
            // For "each opponent who doesn't": how much everybody did.
            var did = new Dictionary<int, int>();
            var players = Who.Find(context).ToList();
            // Everybody decides before anybody does it (101.4).
            var doing = new List<(PlayerState Player, Outcome Payment)>();
            if (Cost == null && players.Count > 1 && _effect.IsForGroup && (_effect is SearchLibrary || _effect is SearchForAmount))
            {
                foreach (var player in players) did[player.PlayerId] = 0;
                foreach (var request in SearchInTurn(context, players, did)) yield return request;
                players.Clear();
            }
            foreach (var player in players)
            {
                did[player.PlayerId] = 0;
                var question = _question.For(context, player);
                if (Cost == null)
                {
                    if (!IsPossibleFor(player, context)) continue;
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: {question}", context.Source.InstanceId);
                    yield return ask;
                    if (players.Count > 1) context.Game.Write($"{player.Name} says {(ask.IsYes ? "yes" : "no")} to {context.Source.Name}.");
                    if (ask.IsYes) doing.Add((player, null));
                    continue;
                }
                // What has left cannot be given any more, even if the card has come back (400.7).
                if ((Cost.SacrificesSource || Cost.ExilesSource) && !context.IsSourceStillThere) continue;
                var payment = new Outcome { IsHeld = players.Count > 1 };
                foreach (var request in context.Game.Pay(player.PlayerId, Cost.For(context), question, context.Source, payment)) yield return request;
                if (payment.IsSuccess) doing.Add((player, payment));
            }
            if (Cost != null && players.Count > 1) context.Game.PayTogether(doing.Select(d => d.Payment).ToList());
            if (context.State.IsMoveOpen) yield return null;
            if (IsOncePerTurn && doing.Count > 0) context.NoteDone(this);

            foreach (var together in _effect.IsForGroup ? new[] { doing } : doing.Select(d => new List<(PlayerState Player, Outcome Payment)> { d }))
            {
                if (together.Count == 0) continue;
                foreach (var (_, payment) in together.Where(d => d.Payment != null)) context.Pay(payment.PaidCards);
                context.AmountByPlayer.Clear();
                foreach (var request in RunFor(together.Select(d => d.Player).ToList(), _effect, context)) yield return request;
                foreach (var (player, _) in together) did[player.PlayerId] = context.AmountByPlayer.TryGetValue(player.PlayerId, out var amount) ? amount : 1;
                context.DecidingPlayerId = together[together.Count - 1].Player.PlayerId;
            }
            if (did.Count < 2 && Who.Text == PlayerSet.You.Text) yield break;
            context.AmountByPlayer.Clear();
            foreach (var pair in did) context.AmountByPlayer[pair.Key] = pair.Value;
        }

        /// <summary>For searches, which belong to the decision: one player after the other says yes or no and finds something.</summary>
        private IEnumerable<ChoiceRequest> SearchInTurn(EffectContext context, IReadOnlyCollection<PlayerState> players, Dictionary<int, int> did)
        {
            var willing = new List<PlayerState>();
            context.DecidingPlayers = context.State.TurnOrderFrom(context.State.ActivePlayerId).Where(p => players.Contains(p) && IsPossibleFor(p, context)).Select(p => p.PlayerId).ToList();
            var search = _effect is SearchForAmount many ? many.Create(context) : (SearchLibrary)_effect;
            foreach (var request in search.Asking(_question, willing).Run(context)) yield return request;
            context.DecidingPlayers = null;
            foreach (var player in willing) did[player.PlayerId] = 1;
            if (willing.Count > 0) context.DecidingPlayerId = willing[willing.Count - 1].PlayerId;
        }

        private bool IsPossibleFor(PlayerState player, EffectContext context)
        {
            var before = context.DecidingPlayerId;
            context.DecidingPlayerId = player.PlayerId;
            var isPossible = _effect.IsPossible(context);
            context.DecidingPlayerId = before;
            return isPossible;
        }
    }

    /// <summary>"... unless that player pays ...": the effect happens when they do not.</summary>
    public sealed class UnlessPays : Effect
    {
        private readonly PlayerSet _who;
        private readonly Func<EffectContext, Cost> _findCost;
        private readonly Effect _otherwise;

        internal Effect Otherwise => _otherwise;

        /// <summary>For "if they do, surveil 2".</summary>
        internal Effect IfPaid { get; set; }

        public UnlessPays(PlayerSet who, Cost cost, Effect otherwise) : this(who, _ => cost, otherwise) { }

        /// <param name="who">Who can pay.</param>
        /// <param name="findCost">For a cost that is only known when it is paid, such as {X}.</param>
        /// <param name="otherwise">What happens when they do not.</param>
        public UnlessPays(PlayerSet who, Func<EffectContext, Cost> findCost, Effect otherwise)
        {
            _who = who;
            _findCost = findCost;
            _otherwise = otherwise;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var payment = new Outcome();
            var cost = _findCost(context).For(context);
            foreach (var player in _who.Find(context))
            {
                foreach (var request in context.Game.Pay(player.PlayerId, cost, Wording.DescribePayment(cost.Text) + "?", context.Source, payment)) yield return request;
            }
            var next = payment.IsSuccess ? IfPaid : _otherwise;
            if (next == null) yield break;
            foreach (var request in next.Run(context)) yield return request;
        }
    }

    /// <summary>
    /// "Choose one" while the effect happens. Modes that are chosen when a spell is cast, as on Charms, are
    /// <see cref="Ability.Modes"/> instead, because they decide the targets.
    /// </summary>
    public sealed class ModalChoice : Effect
    {
        private readonly PlayerSet _who;
        private readonly (string Text, Effect Effect)[] _modes;

        internal IEnumerable<Effect> Effects => _modes.Select(m => m.Effect);

        /// <summary>For a villainous choice, which can also be something impossible (701.55b).</summary>
        internal bool AllowsImpossible { get; set; }

        internal override bool IsPossible(EffectContext context) => _modes.Any(m => m.Effect.IsPossible(context));

        public ModalChoice(PlayerSet who, params (string Text, Effect Effect)[] modes)
        {
            _who = who;
            _modes = modes;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var player in _who.Find(context))
            {
                var options = _modes.Select((m, i) => new ChoiceOption(m.Text.Replace("~", context.Source.Name), value: i)).Where(o => AllowsImpossible || _modes[o.Value].Effect.IsPossible(context)).ToList();
                if (options.Count == 0) continue;
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{context.Source.Name}: choose one.", options, context.Source.InstanceId);
                yield return ask;
                if (ask.WasLeftOpen) continue;
                foreach (var request in _modes[ask.Value].Effect.Run(context)) yield return request;
            }
        }
    }

    /// <summary>Tells the caller of an iterator how it went, because iterators cannot return a value.</summary>
    public sealed class Outcome
    {
        public bool IsSuccess { get; set; }

        /// <summary>For a payment: what was sacrificed, discarded and so on, as it was before that.</summary>
        internal IReadOnlyList<(Cards.CostKind Kind, CardSnapshot Card)> PaidCards { get; set; } = Array.Empty<(Cards.CostKind, CardSnapshot)>();

        /// <summary>For players who pay at the same time: each only chooses what to pay with, until <see cref="IGameEffects.PayTogether"/>.</summary>
        internal bool IsHeld { get; set; }

        /// <summary>The cards that were chosen for this payment, and before that those that another one already needs.</summary>
        internal List<int> Chosen { get; set; } = new List<int>();

        /// <summary>What was chosen and is not paid yet, except for mana, which is spent already. Null when nothing is held.</summary>
        internal Announcement Held { get; set; }

        /// <summary>Whether the player has already said yes to this cost, so that only the cards for it are left to choose.</summary>
        internal bool IsAgreed { get; set; }

        /// <summary>Whether the player has made mana for it by hand. That stays also when they do not pay in the end.</summary>
        internal bool HasMadeMana { get; set; }
    }

    /// <summary>
    /// Carries out the abilities that cards are made of (<see cref="Ability"/>). This is what the engine uses
    /// unless it is given another resolver.
    /// </summary>
    public sealed class CardEffectResolver : IEffectResolver
    {
        public IEnumerable<ChoiceRequest> Resolve(StackItem item, IGameEffects game)
        {
            if (item.Ability == null) yield break;

            // Each chosen mode sees only its own targets.
            var start = 0;
            int? paid = null;
            foreach (var mode in item.Modes.Select(index => item.Ability.Modes[index]))
            {
                var context = new EffectContext(game, item, item.LegalTargets.Skip(start).Take(mode.Targets.Count).ToList())
                {
                    Shares = item.Shares.Skip(start).Take(mode.Targets.Count).ToList()
                };
                // "The amount of {E} paid this way" can be in the next line of the same spell.
                if (paid != null) context.ChosenNumber = paid.Value;
                start += mode.Targets.Count;
                foreach (var request in Effect.CatchUp(game)) yield return request;
                foreach (var request in mode.Effect.Run(context)) yield return request;
                paid = context.ChosenNumber;
            }
            // All of it happens before the spell or ability is over.
            foreach (var request in Effect.CatchUp(game)) yield return request;
        }
    }
}
