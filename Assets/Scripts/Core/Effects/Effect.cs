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
    /// Run is an iterator so that an effect can stop in the middle to ask a player something: it yields the
    /// question, and reads the answer from it when the engine continues. Null only lets the engine finish what it
    /// has begun, such as asking where a commander goes.
    /// </remarks>
    public abstract class Effect
    {
        public abstract IEnumerable<ChoiceRequest> Run(EffectContext context);

        /// <summary>
        /// Whether a player may choose to do this. Nobody can choose what is impossible (608.2d), so "you may exile it. If you do, ..."
        /// does nothing when "it" is gone.
        /// </summary>
        internal virtual bool IsPossible(EffectContext context) => true;

        /// <summary>
        /// The same for several players at once, instead of <see cref="PlayerSet.Deciding"/>, so that all of them choose before anything happens
        /// (608.2e). Null when each of them has to do it alone.
        /// </summary>
        internal virtual Effect ForAll(PlayerSet who) => null;

        /// <summary>What it does to <see cref="PlayerSet.Deciding"/>, in words for a button. Null when it does something else.</summary>
        internal virtual string DescribeForDeciding(EffectContext context) => null;

        /// <summary>
        /// What comes before the next instruction, because that one may depend on it: whoever has to decide where a card goes does so, and
        /// what was exiled until something left the battlefield returns (610.3).
        /// </summary>
        internal static IEnumerable<ChoiceRequest> CatchUp(IGameEffects game)
        {
            if (game.State.IsMoveOpen) yield return null;
            foreach (var request in game.ReturnExiledCards()) yield return request;
        }
    }

    /// <summary>An effect that never has to ask anything.</summary>
    public abstract class SimpleEffect : Effect
    {
        protected abstract void Apply(EffectContext context);

        public sealed override IEnumerable<ChoiceRequest> Run(EffectContext context)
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
            Steps.Count == 0 || Steps[0].IsPossible(context) || (Steps[0] is SimpleEffect && Steps.Skip(1).Any(step => step.IsPossible(context)));

        internal override Effect ForAll(PlayerSet who)
        {
            var steps = Steps.Select(step => step.ForAll(who)).ToArray();
            return steps.Contains(null) ? null : new Sequence(steps) { IsBySentence = IsBySentence };
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var step in Steps)
            {
                foreach (var request in CatchUp(context.Game)) yield return request;
                foreach (var request in step.Run(context)) yield return request;
            }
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

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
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

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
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

        public override IEnumerable<ChoiceRequest> Run(EffectContext context) =>
            (_condition.IsMet(context) ? _then : _otherwise)?.Run(context) ?? Enumerable.Empty<ChoiceRequest>();
    }

    /// <summary>"You may ..." and "You may pay ... If you do, ...".</summary>
    public sealed class OptionalMay : Effect
    {
        private readonly string _question;
        private readonly Effect _effect;

        public OptionalMay(string question, Effect effect)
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

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            if (IsOncePerTurn && context.WasDone(this)) yield break;
            var question = _question.Replace("~", context.Source.Name);
            // For "each opponent who doesn't": how much everybody did.
            var did = new Dictionary<int, int>();
            var players = Who.Find(context).ToList();
            // Everybody decides before anybody does it (101.4).
            var answers = new Dictionary<int, bool>();
            foreach (var player in Cost == null && players.Count > 1 ? players : new List<PlayerState>())
            {
                if (!IsPossibleFor(player, context))
                {
                    answers[player.PlayerId] = false;
                    continue;
                }
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: {question}", context.Source.InstanceId);
                yield return ask;
                answers[player.PlayerId] = ask.IsYes;
            }
            var willing = players.Where(p => answers.TryGetValue(p.PlayerId, out var isYes) && isYes).ToList();
            if (willing.Count > 1 && !IsOncePerTurn && _effect.ForAll(new PlayerSet("those who do it", _ => willing)) is Effect together)
            {
                context.AmountByPlayer.Clear();
                foreach (var request in together.Run(context)) yield return request;
                foreach (var player in players) did[player.PlayerId] = !willing.Contains(player) ? 0 : context.AmountByPlayer.TryGetValue(player.PlayerId, out var amount) ? amount : 1;
                players.Clear();
            }
            foreach (var player in players)
            {
                did[player.PlayerId] = 0;
                if (answers.TryGetValue(player.PlayerId, out var isYes))
                {
                    if (!isYes) continue;
                }
                else if (Cost != null)
                {
                    // What has left cannot be given any more, even if the card has come back (400.7).
                    if ((Cost.SacrificesSource || Cost.ExilesSource) && !context.IsSourceStillThere) continue;
                    var payment = new Outcome();
                    foreach (var request in context.Game.Pay(player.PlayerId, Cost.For(context), question, context.Source, payment)) yield return request;
                    if (!payment.IsSuccess) continue;
                    context.Pay(payment.PaidCards);
                }
                else
                {
                    if (!IsPossibleFor(player, context)) continue;
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: {question}", context.Source.InstanceId);
                    yield return ask;
                    if (!ask.IsYes) continue;
                }
                if (IsOncePerTurn) context.NoteDone(this);
                context.DecidingPlayerId = player.PlayerId;
                context.AmountByPlayer.Clear();
                foreach (var request in _effect.Run(context)) yield return request;
                did[player.PlayerId] = context.AmountByPlayer.TryGetValue(player.PlayerId, out var amount) ? amount : 1;
            }
            if (did.Count < 2 && Who.Text == PlayerSet.You.Text) yield break;
            context.AmountByPlayer.Clear();
            foreach (var pair in did) context.AmountByPlayer[pair.Key] = pair.Value;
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

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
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

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var player in _who.Find(context))
            {
                var options = _modes.Select((m, i) => new ChoiceOption(m.Text, value: i)).Where(o => AllowsImpossible || _modes[o.Value].Effect.IsPossible(context)).ToList();
                if (options.Count == 0) continue;
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{context.Source.Name}: choose one.", options, context.Source.InstanceId);
                yield return ask;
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
