using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // Effects on permanents and other cards.

    /// <summary>
    /// "Return a land you control ...": lets a player pick cards without targeting them. Later effects find them
    /// as <see cref="CardSet.Selected"/>.
    /// </summary>
    public sealed class ChooseCards : Effect
    {
        private readonly PlayerSet _who;
        private readonly CardFilter _filter;
        private readonly ZoneType _zone;
        private readonly Amount _count;

        /// <summary>For "up to three" and "any number of".</summary>
        public bool IsUpTo { get; internal set; }

        /// <summary>For "from among them": only cards that an effect before this one has found.</summary>
        internal bool IsFromSelected { get; set; }

        /// <summary>For "from their graveyard": everybody chooses among cards of their own.</summary>
        internal bool IsFromOwn { get; set; }

        /// <summary>What the card says about the chosen cards, so that whoever chooses knows what for.</summary>
        internal string Sentence { get; set; }

        public ChooseCards(PlayerSet who, CardFilter filter, ZoneType zone, Amount count)
        {
            _who = who;
            _filter = filter;
            _zone = zone;
            _count = count;
        }

        /// <param name="player">Who chooses.</param>
        /// <param name="context">What has happened so far.</param>
        /// <param name="among">What was found before, or null. Those cards can be somewhere else than expected, such as in exile after they were milled.</param>
        private IEnumerable<CardInstance> FindFor(PlayerState player, EffectContext context, List<CardInstance> among) =>
            (among == null ? _filter.FindIn(_zone, context) : _filter.FindAmong(among, context)).Where(c => (_zone != ZoneType.Hand && !IsFromOwn) || c.OwnerId == player.PlayerId);

        internal override bool IsPossible(EffectContext context)
        {
            var count = IsUpTo ? 0 : _count.Evaluate(context);
            return count <= 0 || _who.Find(context).Any(p => FindFor(p, context, IsFromSelected ? context.FindSelected() : null).Take(count).Count() == count);
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var among = IsFromSelected ? context.FindSelected() : null;
            context.Selected.Clear();
            foreach (var player in _who.Find(context))
            {
                var count = _count.Evaluate(context);
                for (var i = 1; i <= count; i++)
                {
                    var options = FindFor(player, context, among).Where(c => !context.Selected.Contains(c.InstanceId))
                        .OrderBy(c => c.ControllerId == player.PlayerId ? 0 : 1).ToList();
                    if (options.Count == 0) break;
                    var number = count == 1 ? "" : count >= Numbers.Highest ? $" ({i - 1} so far)" : $" ({i} of {(IsUpTo ? "up to " : "")}{count})";
                    var what = Sentence == null ? "choose" : Wording.Capitalize(Sentence.Replace("~", context.Source.Name).TrimEnd('.')) + ". Choose";
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: {what} {Wording.One(_filter.Text)}{number}.", options, "Choose {0}", IsUpTo ? "Nothing more" : null);
                    yield return ask;
                    if (ask.CardId == null || ask.WasLeftOpen) break;
                    context.Selected.Add(ask.CardId.Value);
                }
            }
        }
    }

    public sealed class DestroyPermanent : Effect
    {
        private readonly CardSet _cards;
        public DestroyPermanent(CardSet cards) => _cards = cards;

        /// <summary>For "it can't be regenerated" in the next sentence.</summary>
        public bool CannotRegenerate { get; internal set; }

        /// <summary>Whether later effects find what was really destroyed as <see cref="CardSet.Selected"/>, and how many as "that many".</summary>
        public bool SelectsCards { get; internal set; }

        internal override bool IsPossible(EffectContext context) => _cards.Find(context).Any(c => c.Zone == ZoneType.Battlefield);
        internal override bool HasChoice => false;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var cards = _cards.Find(context).Where(c => c.Zone == ZoneType.Battlefield).Select(c => (Card: c, Count: c.ZoneChangeCount)).ToList();
            context.Game.Destroy(cards.Select(c => c.Card.InstanceId).ToList(), !CannotRegenerate);
            if (!SelectsCards) yield break;
            if (context.State.IsMoveOpen) yield return null;
            context.Selected.Clear();
            context.Selected.AddRange(cards.Where(c => c.Card.ZoneChangeCount != c.Count).Select(c => c.Card.InstanceId));
            context.LastAmount = context.Selected.Count;
        }
    }

    public sealed class ExilePermanent : SimpleEffect
    {
        private readonly CardSet _cards;
        public ExilePermanent(CardSet cards) => _cards = cards;

        /// <summary>Whether later effects find the exiled cards as <see cref="CardSet.Selected"/>.</summary>
        public bool SelectsCards { get; internal set; }

        /// <summary>For "until this enchantment leaves the battlefield".</summary>
        public bool UntilSourceLeaves { get; internal set; }

        /// <summary>A hand without cards can be exiled too.</summary>
        internal override bool IsPossible(EffectContext context) => _cards.IsThere(context) && _cards.Find(context) is var cards && (cards.Count == 0 || cards.Any(c => c.CanBeExiled));

        protected override void Apply(EffectContext context)
        {
            // When the permanent has already left, that time is over before it began.
            if (UntilSourceLeaves && (!context.IsSourceStillThere || context.Source.Zone != ZoneType.Battlefield)) return;
            var cards = _cards.Find(context);
            context.Game.MoveCards(cards.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            if (context.Item?.SourceSnapshot != null) context.Game.LinkExiledCards(context.Item, cards.Select(c => c.InstanceId).ToList(), UntilSourceLeaves);
            if (!SelectsCards) return;
            context.Selected.Clear();
            context.Selected.AddRange(cards.Where(c => c.Zone == ZoneType.Exile).Select(c => c.InstanceId));
        }
    }

    /// <summary>Returns cards to their owners' hands.</summary>
    public sealed class ReturnToHand : SimpleEffect
    {
        private readonly CardSet _cards;
        public ReturnToHand(CardSet cards) => _cards = cards;
        internal override bool IsPossible(EffectContext context) => _cards.IsThere(context);

        protected override void Apply(EffectContext context) =>
            context.Game.MoveCards(_cards.Find(context).Select(c => c.InstanceId).ToList(), ZoneType.Hand);
    }

    public sealed class MoveToZone : Effect
    {
        private readonly CardSet _cards;
        private readonly ZoneType _zone;

        public MoveToZone(CardSet cards, ZoneType zone)
        {
            _cards = cards;
            _zone = zone;
        }

        public bool ToLibraryBottom { get; internal set; }

        /// <summary>For cards that enter the battlefield.</summary>
        public bool IsTapped { get; internal set; }

        /// <summary>Otherwise cards enter under their owner's control.</summary>
        public bool UnderYourControl { get; internal set; }

        /// <summary>Whether later effects find the permanents as <see cref="CardSet.Selected"/>. They are new objects.</summary>
        public bool SelectsCards { get; internal set; }

        internal override bool IsPossible(EffectContext context) => _cards.IsThere(context);

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var cards = _cards.Find(context);
            if (_zone != ZoneType.Battlefield)
            {
                context.Game.MoveCards(cards.Select(c => c.InstanceId).ToList(), _zone, ToLibraryBottom);
                yield break;
            }
            var before = SelectsCards ? cards.Select(c => new CardSnapshot(c)).ToList() : null;
            foreach (var request in context.Game.PutOntoBattlefieldTogether(cards.Select(c => c.InstanceId).ToList(),
                         card => UnderYourControl ? context.ControllerId : card.OwnerId, IsTapped)) yield return request;
            if (!SelectsCards) yield break;
            context.Selected.Clear();
            context.Selected.AddRange(cards.Where(c => c.Zone == ZoneType.Battlefield).Select(c => c.InstanceId));
            context.MeetAgain(before);
        }
    }

    /// <summary>Puts permanents into their owners' libraries and shuffles those libraries.</summary>
    public sealed class ShuffleIntoLibrary : SimpleEffect
    {
        private readonly CardSet _cards;
        public ShuffleIntoLibrary(CardSet cards) => _cards = cards;

        /// <summary>Who shuffles even if there is nothing to put into the library.</summary>
        internal PlayerSet AlsoShuffles { get; set; }

        internal override bool IsPossible(EffectContext context) => AlsoShuffles != null || _cards.IsThere(context);

        protected override void Apply(EffectContext context)
        {
            var cards = _cards.Find(context);
            context.Game.MoveCards(cards.Select(c => c.InstanceId).ToList(), ZoneType.Library);
            var others = AlsoShuffles?.Find(context).Select(p => p.PlayerId) ?? Enumerable.Empty<int>();
            foreach (var owner in cards.Select(c => c.OwnerId).Concat(others).Distinct().ToList()) context.Game.Shuffle(owner);
        }
    }

    public sealed class CounterSpell : SimpleEffect
    {
        private readonly CardSet _spells;
        public CounterSpell(CardSet spells) => _spells = spells;
        internal override bool IsPossible(EffectContext context) => _spells.Find(context).Count > 0;

        /// <summary>"If that spell is countered this way, exile it instead."</summary>
        internal bool Exiles { get; set; }

        /// <summary>"If a permanent spell is countered this way, exile it instead." All others go to the graveyard.</summary>
        internal bool ExilesOnlyPermanents { get; set; }

        /// <summary>For "put it into its owner's hand instead of into that player's graveyard".</summary>
        internal ZoneType? PutsInto { get; set; }

        protected override void Apply(EffectContext context)
        {
            foreach (var spell in _spells.Find(context).ToList())
            {
                // One that cannot be countered stays where it is.
                if (PutsInto != null) context.Game.CounterInto(spell.InstanceId, PutsInto.Value);
                else if (!Exiles && !(ExilesOnlyPermanents && spell.Effective.IsPermanent)) context.Game.CounterSpell(spell.InstanceId);
                else context.Game.CounterAndExile(spell.InstanceId);
            }
        }
    }

    /// <summary>For ward and the like: counters whatever has just targeted something, be it a spell or an ability.</summary>
    public sealed class CounterTriggeringItem : SimpleEffect
    {
        protected override void Apply(EffectContext context)
        {
            if (context.Trigger?.Item != null) context.Game.CounterStackItem(context.Trigger.Item.Id);
        }
    }

    public sealed class CreateToken : Effect
    {
        private readonly Func<EffectContext, CardDefinition> _token;
        private readonly Amount _count;
        private readonly PlayerSet _who;

        public CreateToken(CardDefinition token, Amount count, PlayerSet who = null)
        {
            _token = _ => token;
            _count = count;
            _who = who ?? PlayerSet.You;
        }

        /// <summary>For tokens whose size is only known when they are created.</summary>
        internal CreateToken(Func<EffectContext, CardDefinition> token, Amount count, PlayerSet who)
        {
            _token = token;
            _count = count;
            _who = who;
        }

        /// <summary>For the second kind of token in "create a Food token and a Treasure token". All of them enter at the same moment.</summary>
        internal CreateToken Also { get; private set; }

        internal CreateToken And(CreateToken other)
        {
            var last = this;
            while (last.Also != null) last = last.Also;
            last.Also = other;
            return this;
        }

        /// <summary>The same tokens, but as often as the number says for whoever creates them.</summary>
        internal CreateToken Times(Amount number) => new CreateToken(_token, _count.Times(number), _who) { Also = Also?.Times(number), IsInAddition = IsInAddition, IsTapped = IsTapped };

        /// <summary>For tokens that count as "those cards" together with what was selected before.</summary>
        internal bool IsInAddition { get; set; }

        public bool IsTapped { get; internal set; }

        /// <summary>Also for "you create a token for each opponent who ...": all of them are created together.</summary>
        internal override bool IsForGroup => true;

        /// <summary>Who creates what. "That player" in it is each of the players who decided.</summary>
        private IEnumerable<(int PlayerId, TokenKind Kind)> FindTokens(EffectContext context)
        {
            var (one, all) = (context.DecidingPlayerId, context.DecidingPlayers);
            foreach (var deciding in all?.Select(id => (int?)id) ?? new[] { one })
            {
                (context.DecidingPlayerId, context.DecidingPlayers) = (deciding, null);
                for (var part = this; part != null; part = part.Also)
                {
                    var token = part._token(context);
                    foreach (var player in part._who.Find(context)) yield return (player.PlayerId, new TokenKind(token, Math.Max(0, context.EvaluateFor(player, part._count)), part.IsTapped));
                }
            }
            (context.DecidingPlayerId, context.DecidingPlayers) = (one, all);
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var tokens = FindTokens(context).ToList();
            // Not before that, because "a number of tokens equal to that card's mana value" is about what was selected so far.
            var before = IsInAddition ? context.Selected.Count : 0;
            if (!IsInAddition) context.Selected.Clear();
            foreach (var request in context.Game.CreateTokens(tokens, context.Selected)) yield return request;
            var created = context.Selected.Skip(before).Select(context.State.GetCard).ToList();
            foreach (var card in created)
            {
                card.CreatedBy = (context.Source.InstanceId, context.Remember(context.Source).ZoneChangeCount);
                if (card.Face.Behavior.NamesGiver) card.OwnFaces = card.OwnFaces.With(new CopyChanges { Giver = card.CreatedBy });
            }
        }
    }

    /// <summary>"Create a token that's a copy of ...".</summary>
    public sealed class CreateTokenCopy : Effect
    {
        private readonly CardSet _cards;
        private readonly Amount _count;
        private readonly PlayerSet _who;
        private readonly CopyChanges _changes;

        /// <param name="cards">What to copy. A permanent that has left is copied as it last was.</param>
        /// <param name="count">How many tokens for each of them.</param>
        /// <param name="who">Who gets them.</param>
        /// <param name="changes">The part after "except", or null.</param>
        public CreateTokenCopy(CardSet cards, Amount count, PlayerSet who = null, CopyChanges changes = null)
        {
            _cards = cards;
            _count = count;
            _who = who ?? PlayerSet.You;
            _changes = changes;
        }

        public bool IsTapped { get; internal set; }
        internal override bool IsForGroup => _who.IsDeciding;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // Looked up first, because the card to copy may itself be one of the selected ones.
            var originals = _cards.Recall(context).Select(context.Remember).ToList();
            var (players, count) = (_who.Find(context), _count.Evaluate(context));
            context.Selected.Clear();
            foreach (var request in context.Game.CreateTokenCopies(players, originals, count, IsTapped, _changes, context.Selected)) yield return request;
            foreach (var card in context.Selected.Select(context.State.GetCard)) card.CreatedBy = (context.Source.InstanceId, context.Remember(context.Source).ZoneChangeCount);
            if (_changes?.Abilities.IsAboutExiledCard != true) yield break;
            // All tokens of this one time mean the card that was exiled for them, and no other one. A copy of such a token means none (607.1d).
            var exiled = context.MovedCards.Where(m => m.To == ZoneType.Exile).Select(m => m.Card).Where(o => context.State.TryGetCard(o.CardId, out var card) && card.Zone == ZoneType.Exile && card.ZoneChangeCount == o.ZoneChangeCount + 1).ToList();
            foreach (var token in context.Selected.Select(context.State.GetCard))
            {
                context.State.LinkedExiles.AddRange(exiled.Select(o => new LinkedExile(token.InstanceId, token.ZoneChangeCount, context.State.GetCard(o.CardId)) { IsForToken = true }));
            }
        }
    }

    public sealed class AddCounters : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly string _type;
        private readonly Amount _amount;

        public AddCounters(CardSet cards, string type, Amount amount)
        {
            _cards = cards;
            _type = type;
            _amount = amount;
        }

        internal override bool IsPossible(EffectContext context) => _cards.IsWhole || _cards.Find(context).Any(c => context.Game.CanGetCounters(c.InstanceId, _type));

        protected override void Apply(EffectContext context) => Put(context);

        /// <returns>How often this was done: twice when Doubling Season has put twice as many there.</returns>
        internal int Put(EffectContext context)
        {
            // Counted once, because the counters themselves may change the number: "put X +1/+1 counters on each creature you
            // control, where X is this creature's power".
            var amount = Math.Max(0, _amount.Evaluate(context));
            var times = 0;
            context.Game.PutTogether(() =>
            {
                foreach (var card in _cards.Find(context))
                {
                    var before = card.GetCounters(_type);
                    context.Game.AddCounters(card.InstanceId, _type, amount);
                    var more = card.GetCounters(_type) - before;
                    if (more > 0) times = Math.Max(times, Math.Max(1, more / amount));
                }
            });
            return times;
        }
    }

    /// <summary>"Put a +1/+1 counter, a reach counter, and a deathtouch counter on target creature": all of them at the same time.</summary>
    internal sealed class AddSeveralKinds : SimpleEffect
    {
        private readonly IReadOnlyList<AddCounters> _kinds;

        public AddSeveralKinds(IReadOnlyList<AddCounters> kinds) => _kinds = kinds;

        internal override bool IsPossible(EffectContext context) => _kinds.Any(k => k.IsPossible(context));

        protected override void Apply(EffectContext context) => context.Game.PutTogether(() =>
        {
            foreach (var kind in _kinds) kind.Put(context);
        });
    }

    /// <summary>Permanents and players of your choice get another counter of each kind they already have.</summary>
    public sealed class Proliferate : Effect
    {
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var times = context.State.FindStatics(context.Controller, s => s.Replacement?.Type == Cards.ReplacementType.Proliferate).Aggregate(1, (n, s) => n * s.Replacement.Times);
            for (var i = 0; i < times; i++) foreach (var request in RunOnce(context)) yield return request;
        }

        private static IEnumerable<ChoiceRequest> RunOnce(EffectContext context)
        {
            var state = context.State;
            var left = state.Battlefield.Where(c => c.Counters.Count > 0)
                .Select(c => new ChoiceOption($"{c.Name} ({state.GetPlayer(c.ControllerId).Name})", c.InstanceId) { Target = GameTarget.Card(c.InstanceId) })
                .Concat(state.LivingPlayers.Where(p => p.PoisonCounters > 0 || p.Counters.Values.Any(n => n > 0)).Select(p => new ChoiceOption(p.Name) { Target = GameTarget.Player(p.PlayerId) })).ToList();
            var chosen = new List<GameTarget>();
            while (left.Count > 0)
            {
                var ask = new ChoiceRequest(ChoiceType.Card, context.ControllerId, $"{context.Source.Name}: proliferate. Choose what gets another counter of each kind.",
                    left.Append(new ChoiceOption("Nothing more")), context.Source.InstanceId);
                yield return ask;
                if (ask.Answer.Target.IsNone) break;
                chosen.Add(ask.Answer.Target);
                left.Remove(ask.Answer);
            }

            context.Game.PutTogether(() =>
            {
                foreach (var target in chosen)
                {
                    if (target.PlayerId is int playerId)
                    {
                        if (state.GetPlayer(playerId).PoisonCounters > 0) context.Game.AddPoison(playerId, 1);
                        foreach (var type in state.GetPlayer(playerId).Counters.Where(c => c.Value > 0).Select(c => c.Key).ToList()) context.Game.AddPlayerCounters(playerId, type, 1);
                    }
                    else foreach (var type in state.GetCard(target.CardId.Value).Counters.Keys.ToList()) context.Game.AddCounters(target.CardId.Value, type, 1);
                }
            });
            context.Game.Report(new TriggerEvent(TriggerType.Proliferates) { PlayerId = context.ControllerId });
        }
    }

    public sealed class RemoveCounters : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly string _type;
        private readonly Amount _amount;

        public RemoveCounters(CardSet cards, string type, Amount amount)
        {
            _cards = cards;
            _type = type;
            _amount = amount;
        }

        /// <summary>One counter cannot be removed when it has to be two.</summary>
        internal override bool IsPossible(EffectContext context)
        {
            var amount = _amount.Evaluate(context);
            return _cards.Find(context).Any(c => c.GetCounters(_type) >= amount);
        }

        protected override void Apply(EffectContext context)
        {
            var amount = Math.Max(0, _amount.Evaluate(context));
            foreach (var card in _cards.Find(context)) context.Game.AddCounters(card.InstanceId, _type, -amount);
        }
    }

    /// <summary>"... gets +X/+Y [and gains ...] until end of turn". The numbers are fixed when it resolves.</summary>
    public sealed class ModifyStatsUntilEot : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly Amount _power;
        private readonly Amount _toughness;
        private readonly string[] _keywords;

        public ModifyStatsUntilEot(CardSet cards, Amount power, Amount toughness, params string[] keywords)
        {
            _cards = cards;
            _power = power;
            _toughness = toughness;
            _keywords = keywords;
        }

        /// <summary>For "until end of combat".</summary>
        internal Duration Duration { get; set; } = Duration.EndOfTurn;

        protected override void Apply(EffectContext context)
        {
            var cards = _cards.Find(context).ToList();
            context.Receiver = cards.Count == 1 ? cards[0] : null;
            var (power, toughness) = (_power.Evaluate(context), _toughness.Evaluate(context));
            context.Receiver = null;
            context.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification { Power = power, Toughness = toughness, Keywords = _keywords }, Duration, context.ControllerId));
        }
    }

    public sealed class GrantKeywordUntilEot : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly string[] _keywords;

        public GrantKeywordUntilEot(CardSet cards, params string[] keywords)
        {
            _cards = cards;
            _keywords = keywords;
        }

        /// <summary>For "until end of combat".</summary>
        internal Duration Duration { get; set; } = Duration.EndOfTurn;

        protected override void Apply(EffectContext context)
        {
            // "Creatures can't be blocked this turn" changes no creature but the rules, so it is also about those that come later (611.2c).
            var group = _keywords.All(Keyword.IsRestriction) ? _cards.Group : null;
            context.Game.AddContinuousEffect(new ContinuousEffect(group == null ? _cards.Find(context) : new List<CardInstance>(), new Modification { Keywords = _keywords },
                Duration, context.ControllerId) { AlsoLater = group == null ? null : (Func<CardInstance, bool>)(card => group.Matches(card, context)) });
        }
    }

    /// <summary>
    /// Any other change until end of turn, such as "becomes a 4/4" or "gains all creature types". What exactly
    /// changes is worked out when it resolves.
    /// </summary>
    public sealed class ChangeUntilEot : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly Func<EffectContext, Modification> _create;

        public ChangeUntilEot(CardSet cards, Func<EffectContext, Modification> create)
        {
            _cards = cards;
            _create = create;
        }

        /// <summary>For "until your next turn", and for changes that never end, such as "it gains haste".</summary>
        public Duration Duration { get; internal set; }

        /// <summary>For "this combat". The change is over when there is another combat phase in the same turn.</summary>
        internal bool IsOnlyThisCombat { get; set; }

        internal bool RemovesAbilities(EffectContext context) => _create(context)?.RemovesAbilities == true;

        protected override void Apply(EffectContext context)
        {
            var (state, number) = (context.State, context.State.CombatsThisTurn);
            context.Game.AddContinuousEffect(new ContinuousEffect(_cards.Find(context), _create(context), Duration, context.ControllerId) { IsOver = IsOnlyThisCombat ? () => state.CombatsThisTurn != number : (Func<bool>)null });
        }
    }

    public sealed class GainControl : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly Duration _duration;

        public GainControl(CardSet cards, Duration duration)
        {
            _cards = cards;
            _duration = duration;
        }

        /// <summary>Who gains control.</summary>
        internal PlayerSet Who { get; set; } = PlayerSet.You;

        internal override bool IsPossible(EffectContext context) => Who.Find(context).Count > 0 && _cards.IsThere(context);

        protected override void Apply(EffectContext context)
        {
            var player = Who.Find(context).FirstOrDefault();
            if (player == null) return;
            context.Game.AddContinuousEffect(new ContinuousEffect(_cards.Find(context), new Modification(), _duration, context.ControllerId) { NewControllerId = player.PlayerId });
        }
    }

    /// <summary>Sacrifices certain permanents, or lets players choose what to sacrifice.</summary>
    public sealed class Sacrifice : Effect
    {
        private readonly CardSet _cards;
        private readonly PlayerSet _who;
        private readonly Amount _count;
        private readonly CardFilter _filter;

        public Sacrifice(CardSet cards) => _cards = cards;

        /// <summary>For "its controller may sacrifice it", which somebody else's card allows.</summary>
        internal bool IsByTheirControllers { get; set; }

        /// <param name="who">Each of them chooses from their own permanents.</param>
        /// <param name="count">How many each of them sacrifices.</param>
        /// <param name="filter">What they can choose. The side is ignored.</param>
        public Sacrifice(PlayerSet who, Amount count, CardFilter filter)
        {
            _who = who;
            _count = count;
            _filter = filter;
        }

        /// <summary>Only the controller of a permanent can sacrifice it.</summary>
        private IEnumerable<CardInstance> FindCertain(EffectContext context) =>
            _cards.Find(context).Where(c => (IsByTheirControllers || c.ControllerId == context.ControllerId) && c.CanBeSacrificed);

        internal override bool IsPossible(EffectContext context)
        {
            if (_cards != null) return FindCertain(context).Any();
            var count = _count.Evaluate(context);
            return count <= 0 || count >= Numbers.Highest ||
                _who.Find(context).Any(p => p.Battlefield.Count(c => c.CanBeSacrificed && _filter.Matches(c, context)) >= count);
        }

        internal override bool IsForGroup => _who?.IsDeciding == true;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var chosen = new List<int>();
            if (_cards != null)
            {
                chosen.AddRange(FindCertain(context).Select(c => c.InstanceId));
            }
            else
            {
                var players = _who.Find(context).Select(p => (Player: p, Count: context.EvaluateFor(p, _count))).ToList();
                context.AmountByPlayer.Clear();
                foreach (var (player, count) in players)
                {
                    var before = chosen.Count;
                    context.AmountByPlayer[player.PlayerId] = 0;
                    for (var i = 0; i < count; i++)
                    {
                        var options = player.Battlefield.Where(c => !chosen.Contains(c.InstanceId) && c.CanBeSacrificed && _filter.Matches(c, context)).ToList();
                        if (options.Count <= count - i)
                        {
                            // Everything there is, so there is nothing to choose.
                            chosen.AddRange(options.Select(c => c.InstanceId));
                            context.AmountByPlayer[player.PlayerId] += options.Count;
                            break;
                        }
                        var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: sacrifice {_filter.One}{(count > 1 && count < Numbers.Highest ? $" ({i + 1} of {count})" : "")}.", options, "Sacrifice {0}");
                        yield return ask;
                        chosen.Add(ask.CardId.Value);
                        context.AmountByPlayer[player.PlayerId]++;
                    }
                    // Who chooses after that knows it (101.4).
                    if (players.Count > 1 && chosen.Count > before) context.Game.Write($"{player.Name} chooses {string.Join(" and ", chosen.Skip(before).Select(id => context.State.GetCard(id).Name))}.");
                }
            }
            context.LastAmount = chosen.Count;
            context.Pay(chosen.Select(id => (Cards.CostKind.Sacrifice, new CardSnapshot(context.State.GetCard(id)))).ToList());
            context.Game.Sacrifice(chosen);
        }
    }

    public sealed class TapPermanent : SimpleEffect
    {
        private readonly CardSet _cards;
        public TapPermanent(CardSet cards) => _cards = cards;

        /// <summary>Only untapped permanents can be tapped (701.26a).</summary>
        internal override bool IsPossible(EffectContext context) => _cards.Find(context).Any(c => c.Zone == ZoneType.Battlefield && !c.IsTapped);

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context)) context.Game.SetTapped(card.InstanceId, true);
        }
    }

    public sealed class UntapPermanent : SimpleEffect
    {
        private readonly CardSet _cards;
        public UntapPermanent(CardSet cards) => _cards = cards;

        internal override bool IsPossible(EffectContext context) => _cards.Find(context).Any(c => c.Zone == ZoneType.Battlefield && c.IsTapped);

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context)) context.Game.SetTapped(card.InstanceId, false);
        }
    }

    public sealed class AttachTo : SimpleEffect
    {
        private readonly CardSet _what;
        private readonly CardSet _to;

        public AttachTo(CardSet what, CardSet to)
        {
            _what = what;
            _to = to;
        }

        internal override bool IsPossible(EffectContext context) => _what.Find(context).Count > 0 && _to.Find(context).Count > 0;

        protected override void Apply(EffectContext context)
        {
            var to = _to.Find(context).FirstOrDefault();
            foreach (var card in to == null ? new List<CardInstance>() : _what.Find(context)) context.Game.Attach(card.InstanceId, to.InstanceId);
        }
    }

    /// <summary>Turns a double-faced permanent over.</summary>
    public sealed class Transform : SimpleEffect
    {
        private readonly CardSet _cards;
        public Transform(CardSet cards) => _cards = cards;

        internal override bool IsPossible(EffectContext context) => _cards.Find(context).Any(c => context.Game.CanTransform(c.InstanceId));

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context)) context.Game.Transform(card.InstanceId);
        }
    }

    /// <summary>For a defeated Siege: it leaves and comes back with its other side up.</summary>
    public sealed class ExileAndReturnTransformed : Effect
    {
        private readonly CardSet _cards;
        public ExileAndReturnTransformed(CardSet cards) => _cards = cards;

        internal bool IsTapped { get; set; }

        /// <summary>For a card that has just died: it returns from there.</summary>
        internal bool FromGraveyard { get; set; }

        /// <summary>For "under your control". Otherwise it returns under its owner's control.</summary>
        internal bool UnderYourControl { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                if (!FromGraveyard) context.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                // Something without another side stays where it is (712.11a), such as a Clone that was a copy of such a card.
                if (card.Zone != (FromGraveyard ? ZoneType.Graveyard : ZoneType.Exile) || !card.IsDoubleFaced) continue;
                foreach (var request in context.Game.PutOntoBattlefield(card.InstanceId, UnderYourControl ? context.ControllerId : card.OwnerId, IsTapped, faceIndex: 1)) yield return request;
            }
        }
    }

    /// <summary>Two creatures deal damage equal to their power to each other.</summary>
    public sealed class Fight : SimpleEffect
    {
        private readonly CardSet _first;
        private readonly CardSet _second;

        public Fight(CardSet first, CardSet second)
        {
            _first = first;
            _second = second;
        }

        /// <summary>Nobody fights when one of them is gone or is no creature any more.</summary>
        internal override bool IsPossible(EffectContext context) =>
            new[] { _first, _second }.All(s => s.Find(context).FirstOrDefault() is CardInstance card && card.Zone == ZoneType.Battlefield && card.IsCreature);

        protected override void Apply(EffectContext context)
        {
            if (!IsPossible(context)) return;
            var (first, second) = (_first.Find(context).First(), _second.Find(context).First());
            context.Game.DealDamage(new[] { (first.InstanceId, GameTarget.Card(second.InstanceId), first.Power), (second.InstanceId, GameTarget.Card(first.InstanceId), second.Power) });
            var moment = new object();
            foreach (var card in new[] { first, second }.Distinct()) context.Game.Report(new TriggerEvent(TriggerType.Fights) { Card = card, PlayerId = card.ControllerId, Moment = moment });
        }
    }
}
