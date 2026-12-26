using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // Effects that only a few cards have.

    /// <summary>Does the same several times, as in "repeat the following process X times".</summary>
    internal sealed class Repeat : Effect
    {
        private readonly Amount _times;
        private readonly Effect _effect;

        public Repeat(Amount times, Effect effect)
        {
            _times = times;
            _effect = effect;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var times = _times.Evaluate(context);
            for (var i = 0; i < times; i++)
            {
                foreach (var request in _effect.Run(context)) yield return request;
            }
        }
    }

    /// <summary>"For each creature exiled this way, its controller ...": one at a time, with that card as <see cref="CardSet.Selected"/>.</summary>
    internal sealed class ForEachSelected : Effect
    {
        private readonly Effect _effect;
        public ForEachSelected(Effect effect) => _effect = effect;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var id in context.Selected.ToList())
            {
                context.Selected.Clear();
                context.Selected.Add(id);
                foreach (var request in _effect.Run(context)) yield return request;
            }
        }
    }

    /// <summary>
    /// "Each opponent loses 3 life unless that player sacrifices a permanent or discards a card." Everybody decides in turn order, then what they
    /// have chosen happens at the same time, and then it happens to all others.
    /// </summary>
    internal sealed class EachUnless : Effect
    {
        private readonly PlayerSet _who;
        private readonly (string Text, Cost Cost)[] _ways;
        private readonly Effect _otherwise;

        /// <param name="who">The players who decide.</param>
        /// <param name="ways">What they can do instead.</param>
        /// <param name="otherwise">What happens if they do not, with them as <see cref="PlayerSet.Deciding"/>.</param>
        public EachUnless(PlayerSet who, (string Text, Cost Cost)[] ways, Effect otherwise)
        {
            _who = who;
            _ways = ways;
            _otherwise = otherwise;
        }

        /// <summary>For "for each blight counter on it, each opponent ...": how often they decide before anything happens.</summary>
        public Amount Times { get; internal set; } = 1;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var before = context.DecidingPlayerId;
            var refused = new List<int>();
            var ids = _who.Find(context).Select(p => p.PlayerId).ToList();
            var ways = _ways.Select(w => (w.Text, Cost: w.Cost.For(context))).ToList();
            string DescribeRefusal(int playerId)
            {
                context.DecidingPlayerId = playerId;
                return _otherwise.DescribeForDeciding(context) ?? (ways.Count == 2 ? "Neither" : "None of these");
            }
            if (_ways.All(w => w.Cost.Mana == null))
            {
                foreach (var request in context.Game.PayTogether(ids, ways, Times.Evaluate(context), DescribeRefusal, context.Source, refused)) yield return request;
            }
            else
            {
                // Mana is made while somebody pays, so they pay one after the other.
                foreach (var id in ids)
                {
                    var payment = new Outcome();
                    foreach (var (text, cost) in ways)
                    {
                        foreach (var request in context.Game.Pay(id, cost, text + "?", context.Source, payment)) yield return request;
                        if (payment.IsSuccess) break;
                    }
                    if (!payment.IsSuccess) refused.Add(id);
                }
            }
            foreach (var id in refused)
            {
                context.DecidingPlayerId = id;
                foreach (var request in _otherwise.Run(context)) yield return request;
            }
            context.DecidingPlayerId = before;
        }
    }

    /// <summary>"When you do, ...": a new ability that goes on the stack by itself and has its own targets.</summary>
    internal sealed class WhenYouDo : SimpleEffect
    {
        private readonly string _text;
        private readonly Mode[] _modes;

        public WhenYouDo(string text, params Mode[] modes)
        {
            _text = text;
            _modes = modes;
        }

        /// <summary>For "when you do, choose two".</summary>
        public (int Minimum, int Maximum) Number { get; set; } = (1, 1);

        protected override void Apply(EffectContext context) => SetUp(context.Game, context);

        /// <summary>Also for what happens without an effect that resolves, such as "when damage is prevented this way".</summary>
        internal void SetUp(IGameEffects game, EffectContext context)
        {
            // What "it" and "that much" were stays known, but the targets are chosen now.
            game.AddReflexiveTrigger(new DelayedTrigger
            {
                Ability = new TriggeredAbility(_text.Replace("~", context.Source.Name), new TriggerCondition(TriggerType.EndStep), _modes) { MinimumModes = Number.Minimum, MaximumModes = Number.Maximum },
                Source = context.Source,
                SourceSnapshot = context.IsSourceStillThere ? new CardSnapshot(context.Source) : context.Item.SourceSnapshot,
                ControllerId = context.ControllerId,
                Memory = new EffectMemory(context) { HasOwnTargets = true }
            }, context.Trigger);
        }
    }

    /// <summary>"Put a quest counter on ~. When you do, ...": not at all when it could not be done, and once for each time that it was (603.12a).</summary>
    internal sealed class WhenCountersArePut : Effect
    {
        private readonly AddCounters _first;
        private readonly WhenYouDo _then;

        public WhenCountersArePut(AddCounters first, WhenYouDo then)
        {
            _first = first;
            _then = then;
        }

        internal override bool IsPossible(EffectContext context) => _first.IsPossible(context);

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            for (var times = _first.Put(context); times > 0; times--) foreach (var request in _then.Run(context)) yield return request;
        }
    }

    internal sealed class DiscardAtRandom : Effect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;

        public DiscardAtRandom(PlayerSet who, Amount count)
        {
            _who = who;
            _count = count;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var count = _count.Evaluate(context);
            foreach (var player in _who.Find(context))
            {
                var hand = player.Hand.Select(c => c.InstanceId).ToList();
                context.State.Random.Shuffle(hand);
                foreach (var request in context.Game.DiscardByEffect(player.PlayerId, hand.Take(count).ToList())) yield return request;
            }
        }
    }

    /// <summary>"Draw up to two cards": the player says how many.</summary>
    internal sealed class DrawUpTo : Effect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;

        public DrawUpTo(PlayerSet who, Amount count)
        {
            _who = who;
            _count = count;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var count = _count.Evaluate(context);
            foreach (var player in _who.Find(context))
            {
                var ask = new ChoiceRequest(ChoiceType.X, player.PlayerId, $"{context.Source.Name}: how many cards do you draw?",
                    Enumerable.Range(0, count + 1).Reverse().Select(n => new ChoiceOption(n.ToString(), value: n)), context.Source.InstanceId);
                yield return ask;
                foreach (var request in Draws.Take(context, player.PlayerId, ask.Value)) yield return request;
            }
        }
    }

    /// <summary>Everybody sees the hand in the log. There is no window that only one player can look at.</summary>
    internal sealed class ShowHand : SimpleEffect
    {
        private readonly PlayerSet _who;
        public ShowHand(PlayerSet who) => _who = who;

        /// <summary>For "from among those cards": the cards are found as <see cref="CardSet.Selected"/>.</summary>
        internal bool SelectsCards { get; set; }

        protected override void Apply(EffectContext context)
        {
            if (SelectsCards) context.Selected.Clear();
            foreach (var player in _who.Find(context))
            {
                if (SelectsCards) context.Selected.AddRange(player.Hand.Select(c => c.InstanceId));
                context.Game.Write($"{player.Name}'s hand: {(player.Hand.Count == 0 ? "no cards" : string.Join(", ", player.Hand.Select(c => c.Name)))}.");
            }
        }
    }

    /// <summary>Gives control of permanents to somebody else, who is chosen if there are several.</summary>
    internal sealed class GiveControl : Effect
    {
        private readonly CardSet _cards;
        private readonly PlayerSet _to;

        public GiveControl(CardSet cards, PlayerSet to)
        {
            _cards = cards;
            _to = to;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var players = _to.Find(context);
            var cards = _cards.Find(context);
            if (players.Count == 0 || cards.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Player, context.ControllerId, $"{context.Source.Name}: who gains control of {string.Join(", ", cards.Select(c => c.Name))}?",
                players.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), context.Source.InstanceId);
            yield return ask;
            context.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification(), Duration.Permanent, context.ControllerId) { NewControllerId = ask.Value });
        }
    }

    /// <summary>"Double the power and toughness of each creature you control": every creature by its own.</summary>
    internal sealed class DoubleStats : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly bool _power;
        private readonly bool _toughness;

        public DoubleStats(CardSet cards, bool power, bool toughness)
        {
            _cards = cards;
            _power = power;
            _toughness = toughness;
        }

        protected override void Apply(EffectContext context)
        {
            // All of them are looked at before any of them changes.
            var changes = _cards.Find(context).Where(c => c.Zone == ZoneType.Battlefield).Select(c => (Card: c, c.Power, c.Toughness)).ToList();
            foreach (var (card, power, toughness) in changes)
            {
                var change = new Modification { Power = _power ? power : 0, Toughness = _toughness ? toughness : 0 };
                context.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, change, Duration.EndOfTurn, context.ControllerId));
            }
        }
    }

    internal sealed class DoubleCounters : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly string _type;

        /// <param name="cards">What has the counters.</param>
        /// <param name="type">Which counters, or null for each kind.</param>
        public DoubleCounters(CardSet cards, string type)
        {
            _cards = cards;
            _type = type;
        }

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                foreach (var counter in card.Counters.Where(c => c.Value > 0 && (_type == null || c.Key == _type)).ToList()) context.Game.AddCounters(card.InstanceId, counter.Key, counter.Value);
            }
        }
    }

    /// <summary>"Each creature deals 1 damage to its controller."</summary>
    internal sealed class HurtControllers : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly Amount _amount;

        public HurtControllers(CardSet cards, Amount amount)
        {
            _cards = cards;
            _amount = amount;
        }

        protected override void Apply(EffectContext context)
        {
            var amount = _amount.Evaluate(context);
            foreach (var (id, controllerId) in _cards.Find(context).Select(c => (c.InstanceId, c.ControllerId)).ToList()) context.Game.DealDamage(id, GameTarget.Player(controllerId), amount);
        }
    }

    /// <summary>"Distribute three +1/+1 counters among one, two, or three target creatures." Each target gets at least one.</summary>
    internal sealed class DistributeCounters : Effect
    {
        private readonly CardSet _cards;
        private readonly string _type;
        private readonly Amount _count;

        public DistributeCounters(CardSet cards, string type, Amount count)
        {
            _cards = cards;
            _type = type;
            _count = count;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var cards = _cards.Find(context).Where(c => c.Zone == ZoneType.Battlefield).ToList();
            var announced = context.Targets.Zip(context.Shares, (t, share) => (Card: cards.FirstOrDefault(c => c.InstanceId == t.CardId), Share: share)).Where(t => t.Card != null && t.Share > 0).ToList();
            if (announced.Count > 0)
            {
                foreach (var (card, share) in announced) context.Game.AddCounters(card.InstanceId, _type, share);
                yield break;
            }
            // Only a number that was not known when the targets were chosen is divided now.
            var given = cards.ToDictionary(c => c, _ => 1);
            for (var left = _count.Evaluate(context) - cards.Count; left > 0 && cards.Count > 0; left--)
            {
                var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: who gets another {_type} counter ({left} left)?", cards, "{0}");
                yield return ask;
                given[context.State.GetCard(ask.CardId.Value)]++;
            }
            foreach (var pair in given) context.Game.AddCounters(pair.Key.InstanceId, _type, pair.Value);
        }
    }

    internal sealed class PhaseOut : SimpleEffect
    {
        private readonly CardSet _cards;
        public PhaseOut(CardSet cards) => _cards = cards;

        internal bool UntilSourceLeaves { get; set; }

        /// <summary>For "Tap that creature as it phases in this way."</summary>
        internal bool EntersTapped { get; set; }

        protected override void Apply(EffectContext context)
        {
            // Without its source nothing happens (610.3b).
            if (UntilSourceLeaves && (!context.IsSourceStillThere || context.Source.Zone != ZoneType.Battlefield)) return;
            context.Game.PhaseOut(_cards.Find(context).Select(c => c.InstanceId).ToList(), UntilSourceLeaves ? context.Source : null, EntersTapped);
        }
    }

    /// <summary>"This land becomes a copy of target land."</summary>
    internal sealed class BecomeCopy : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly CardSet _original;
        private readonly CopyChanges _changes;
        private readonly bool _isUntilEndOfTurn;

        public BecomeCopy(CardSet cards, CardSet original, CopyChanges changes, bool isUntilEndOfTurn)
        {
            _cards = cards;
            _original = original;
            _changes = changes;
            _isUntilEndOfTurn = isUntilEndOfTurn;
        }

        /// <summary>For "until your next turn", or "until the next end step" of any player.</summary>
        internal Duration Lasts { get; set; } = Duration.Permanent;

        internal override bool IsPossible(EffectContext context) => _cards.Find(context).Count > 0 && _original.Recall(context).Count > 0;

        protected override void Apply(EffectContext context)
        {
            // What it becomes a copy of may be gone, as in "Exile target creature. This permanent becomes a copy of it" (608.2h).
            var there = _original.Find(context);
            foreach (var original in there.DefaultIfEmpty(_original.Recall(context).FirstOrDefault()).Where(o => o != null).Take(1).ToList())
            {
                var face = there.Contains(original) ? original.FaceToCopy : context.Remember(original).Face;
                foreach (var card in _cards.Find(context)) context.Game.BecomeCopy(card.InstanceId, face.With(_changes, card.Face), _isUntilEndOfTurn ? Duration.EndOfTurn : Lasts, context.ControllerId);
            }
        }
    }

    /// <summary>"Gains protection from the color of your choice", which is chosen now.</summary>
    internal sealed class ProtectFromChosenColor : Effect
    {
        private readonly CardSet _cards;
        private readonly string _keyword;

        public ProtectFromChosenColor(CardSet cards, string keyword)
        {
            _cards = cards;
            _keyword = keyword;
        }

        /// <summary>For "It can't be blocked by creatures of that color this turn."</summary>
        public bool AlsoCannotBeBlocked { get; set; }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var names = new[] { "white", "blue", "black", "red", "green" };
            var ask = new ChoiceRequest(ChoiceType.Color, context.ControllerId, $"{context.Source.Name}: choose a color.", names.Select((n, i) => new ChoiceOption(n, value: i)), context.Source.InstanceId);
            yield return ask;
            context.Game.AddContinuousEffect(new ContinuousEffect(_cards.Find(context), new Modification { Keywords = new[] { _keyword + names[ask.Value] } }, Duration.EndOfTurn, context.ControllerId));
            if (!AlsoCannotBeBlocked) yield break;
            var color = (ManaType)ask.Value;
            var protectedNow = _cards.Find(context).ToDictionary(c => c.InstanceId, c => c.ZoneChangeCount);
            context.Game.AddRule(context.Source, context.ControllerId, new StaticAbility($"It can't be blocked by {names[ask.Value]} creatures")
            {
                Rule = new RuleChange(RuleType.BlockRestriction)
                {
                    Cards = new CardFilter("it") { Where = (card, _) => protectedNow.TryGetValue(card.InstanceId, out var n) && n == card.ZoneChangeCount },
                    OtherCards = new CardFilter("creatures of other colors") { Where = (card, _) => !card.Effective.Colors.Contains(color) }
                }
            }, Duration.EndOfTurn);
        }
    }

    /// <summary>"Each player exiles all creature cards from their graveyard, then sacrifices all creatures they control, then puts the exiled cards onto the battlefield."</summary>
    internal sealed class SwapWithGraveyard : Effect
    {
        private readonly CardFilter _cards;
        public SwapWithGraveyard(CardFilter cards) => _cards = cards;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var exiled = context.State.LivingPlayers.SelectMany(p => p.Graveyard).Where(c => _cards.Matches(c, context)).ToList();
            context.Game.MoveCards(exiled.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var counts = exiled.ToDictionary(c => c, c => c.ZoneChangeCount);
            context.Game.Sacrifice(context.State.Battlefield.Where(c => _cards.Matches(c, context)).Select(c => c.InstanceId).ToList());
            var returning = exiled.Where(c => c.Zone == ZoneType.Exile && c.ZoneChangeCount == counts[c]).Select(c => c.InstanceId).ToList();
            foreach (var request in context.Game.PutOntoBattlefieldTogether(returning, card => card.OwnerId, false)) yield return request;
        }
    }

    /// <summary>"Search your library and/or graveyard for a card." The library is only shuffled if it was searched.</summary>
    internal sealed class SearchLibraryAndGraveyard : Effect
    {
        private readonly CardFilter _filter;
        private readonly ZoneType _to;

        public SearchLibraryAndGraveyard(CardFilter filter, ZoneType to)
        {
            _filter = filter;
            _to = to;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var player = context.Controller;
            context.Selected.Clear();
            var canSearch = Searching.IsPossible(context, player);
            var where = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{context.Source.Name}: where do you search?",
                (canSearch ? new[] { "Library and graveyard", "Only graveyard" } : new[] { "Only graveyard" }).Select((t, i) => new ChoiceOption(t, value: canSearch ? i : 1)), context.Source.InstanceId);
            yield return where;
            var isInLibrary = where.Value == 0;
            var options = (isInLibrary ? Searching.FindCards(context, player, player).Concat(player.Graveyard) : player.Graveyard).Where(c => _filter.Matches(c, context))
                .GroupBy(c => (c.Name, c.Zone)).Select(g => g.First()).ToList();
            CardInstance found = null;
            if (options.Count > 0)
            {
                var ask = new ChoiceRequest(ChoiceType.Card, isInLibrary ? Searching.FindChooser(context, player, player) : player.PlayerId, $"{context.Source.Name}: search for {Wording.One(_filter.Text)}.",
                    options.Select(c => new ChoiceOption($"Find {c.Name} ({c.Zone.ToString().ToLowerInvariant()})", c.InstanceId)).Concat(new[] { new ChoiceOption("Find nothing") }), context.Source.InstanceId);
                yield return ask;
                if (ask.CardId != null) found = context.State.GetCard(ask.CardId.Value);
            }
            if (found?.Zone == ZoneType.Library)
            {
                var taken = new List<CardInstance> { found };
                Searching.GiveAway(context, player, player, taken);
                found = taken.FirstOrDefault();
            }
            if (found != null)
            {
                context.Selected.Add(found.InstanceId);
                if (_to != ZoneType.Battlefield) context.Game.MoveCard(found.InstanceId, _to);
                else foreach (var request in context.Game.PutOntoBattlefield(found.InstanceId, player.PlayerId, false)) yield return request;
            }
            if (!isInLibrary) yield break;
            context.Game.ReportSearch(player.PlayerId);
            context.Game.Shuffle(player.PlayerId);
        }
    }

    /// <summary>Fact or Fiction: an opponent divides the top cards into two piles, and you take one of them.</summary>
    internal sealed class SplitIntoPiles : Effect
    {
        private readonly int _count;
        public SplitIntoPiles(int count) => _count = count;

        /// <summary>For "and the other on the bottom of your library in any order".</summary>
        internal bool IsRestOnBottom { get; set; }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var player = context.Controller;
            var cards = player.Library.Take(_count).ToList();
            var opponents = PlayerSet.Opponents.Find(context);
            if (cards.Count == 0 || opponents.Count == 0) yield break;
            context.Game.Write($"{player.Name} reveals {string.Join(", ", cards.Select(c => c.Name))}.");
            var who = new ChoiceRequest(ChoiceType.Player, player.PlayerId, $"{context.Source.Name}: who makes the piles?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), context.Source.InstanceId);
            yield return who;
            var first = new List<CardInstance>();
            foreach (var card in cards)
            {
                var ask = ChoiceRequest.YesOrNo(who.Value, $"{context.Source.Name}: where does {card.Name} go?", card.InstanceId, "Into the first pile", "Into the second pile");
                yield return ask;
                if (ask.IsYes) first.Add(card);
            }
            string Describe(IEnumerable<CardInstance> pile) => pile.Any() ? string.Join(", ", pile.Select(c => c.Name)) : "nothing";
            var second = cards.Except(first).ToList();
            var choose = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: which pile goes into your hand?", context.Source.InstanceId, Describe(first), Describe(second));
            yield return choose;
            context.Game.MoveCards((choose.IsYes ? first : second).Select(c => c.InstanceId).ToList(), ZoneType.Hand);
            context.Game.MoveCards((choose.IsYes ? second : first).Select(c => c.InstanceId).ToList(), IsRestOnBottom ? ZoneType.Library : ZoneType.Graveyard, toLibraryBottom: IsRestOnBottom);
        }
    }

    /// <summary>"Look at the top cards. Put up to one of them on top of your library and the rest on the bottom in a random order."</summary>
    internal sealed class KeepOneOnTop : Effect
    {
        private readonly Amount _count;
        public KeepOneOnTop(Amount count) => _count = count;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var cards = context.Controller.Library.Take(_count.Evaluate(context)).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: which card stays on top?", cards, "Keep {0} on top", "None of them");
            yield return ask;
            var rest = cards.Where(c => c.InstanceId != ask.CardId).Select(c => c.InstanceId).ToList();
            context.State.Random.Shuffle(rest);
            context.Game.MoveCards(rest, ZoneType.Library, toLibraryBottom: true);
        }
    }

    /// <summary>"Put any number of cards from your hand on the bottom of your library, then draw that many cards plus one."</summary>
    internal sealed class ExchangeHand : Effect
    {
        private readonly int _more;
        public ExchangeHand(int more) => _more = more;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var player = context.Controller;
            var chosen = new List<int>();
            while (chosen.Count < player.Hand.Count)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: put cards from your hand on the bottom ({chosen.Count} so far).",
                    player.Hand.Where(c => !chosen.Contains(c.InstanceId)), "Put {0} on the bottom", "No more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(ask.CardId.Value);
            }
            context.Game.MoveCards(chosen, ZoneType.Library, toLibraryBottom: true);
            foreach (var request in Draws.Take(context, player.PlayerId, chosen.Count + _more)) yield return request;
        }
    }

    /// <summary>"Creates two tokens that are copies of that creature, except their power and toughness are half of it, rounded up."</summary>
    internal sealed class SplitInHalf : Effect
    {
        private readonly CardSet _cards;
        public SplitInHalf(CardSet cards) => _cards = cards;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var original in _cards.Recall(context).Select(context.Remember).ToList())
            {
                var changes = new CopyChanges { Power = Half(original.Power), Toughness = Half(original.Toughness) };
                foreach (var request in context.Game.CreateTokenCopies(original.ControllerId, new[] { original }, 2, false, changes, new List<int>())) yield return request;
            }
        }

        private static int Half(int number) => number <= 0 ? number / 2 : (number + 1) / 2;
    }

    /// <summary>"Each player sacrifices a creature. Each player who can't discards a card."</summary>
    internal sealed class SacrificeOrDiscard : Effect
    {
        private readonly PlayerSet _who;
        private readonly CardFilter _filter;

        public SacrificeOrDiscard(PlayerSet who, CardFilter filter)
        {
            _who = who;
            _filter = filter;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var chosen = new List<int>();
            var others = new List<PlayerState>();
            foreach (var player in _who.Find(context))
            {
                var options = player.Battlefield.Where(c => c.CanBeSacrificed && _filter.Matches(c, context)).ToList();
                if (options.Count == 0)
                {
                    others.Add(player);
                    continue;
                }
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: sacrifice {_filter.One}.", options, "Sacrifice {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            context.Game.Sacrifice(chosen);
            foreach (var request in new DiscardCards(new PlayerSet("those who can't", _ => others), 1).Run(context)) yield return request;
        }
    }

    /// <summary>"You may draw two additional cards. If you do, choose two cards in your hand drawn this turn. For each of them, pay 4 life or put it on top of your library."</summary>
    internal sealed class SylvanLibrary : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var player = context.Controller;
            var may = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: draw two additional cards?", context.Source.InstanceId, "Draw two cards", "No");
            yield return may;
            if (!may.IsYes) yield break;
            foreach (var request in Draws.Take(context, player.PlayerId, 2)) yield return request;
            var chosen = new List<CardInstance>();
            while (chosen.Count < 2)
            {
                var options = player.Hand.Where(c => c.DrawnOnTurn == context.State.TurnNumber && !chosen.Contains(c)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: choose a card that you drew this turn.", options, "Choose {0}");
                yield return ask;
                chosen.Add(context.State.GetCard(ask.CardId.Value));
            }
            foreach (var card in chosen)
            {
                if (player.CanPayLife(4))
                {
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: pay 4 life to keep {card.Name}?", card.InstanceId, "Pay 4 life", "Put it on top of your library");
                    yield return ask;
                    if (ask.IsYes)
                    {
                        context.Game.ChangeLife(player.PlayerId, -4);
                        continue;
                    }
                }
                context.Game.MoveCard(card.InstanceId, ZoneType.Library);
            }
        }
    }

    /// <summary>"Roll a d20." The result is "that much" for what comes after it.</summary>
    internal sealed class RollDie : Effect
    {
        private readonly int _sides;
        public RollDie(int sides) => _sides = sides;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var request in RollDice.Roll(context, 1, _sides)) yield return request;
            context.LastAmount = context.DieResult;
        }
    }

    /// <summary>"Look at the top three cards of your library. Put one of them into your hand, one on the bottom, and exile one. You may play the exiled card this turn."</summary>
    internal sealed class SortThree : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var player = context.Controller;
            var cards = player.Library.Take(3).ToList();
            context.Selected.Clear();
            foreach (var (question, zone) in new[] { ("into your hand", ZoneType.Hand), ("on the bottom of your library", ZoneType.Library), ("into exile, where you may play it this turn", ZoneType.Exile) })
            {
                if (cards.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: which card goes {question}?", cards, "Put {0} there");
                yield return ask;
                cards.RemoveAll(c => c.InstanceId == ask.CardId);
                context.Game.MoveCard(ask.CardId.Value, zone, toLibraryBottom: true);
                if (zone == ZoneType.Exile) context.Selected.Add(ask.CardId.Value);
            }
        }
    }

    /// <summary>"Put it into its owner's library seventh from the top."</summary>
    internal sealed class PutIntoLibraryAt : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly int _position;

        public PutIntoLibraryAt(CardSet cards, int position)
        {
            _cards = cards;
            _position = position;
        }

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context))
            {
                var above = context.State.GetPlayer(card.OwnerId).Library.Take(_position - 1).Select(c => c.InstanceId).ToList();
                context.Game.MoveCard(card.InstanceId, ZoneType.Library);
                // A token that is a copy, or a commander that goes elsewhere, is not there.
                if (card.Zone == ZoneType.Library) context.Game.ArrangeLibraryTop(card.OwnerId, above.Concat(new[] { card.InstanceId }).ToList());
            }
        }
    }

    /// <summary>"Move a counter from one permanent onto another."</summary>
    internal sealed class MoveCounter : Effect
    {
        private readonly CardSet _from;
        private readonly CardSet _to;

        /// <summary>The kind that moves, or null when the player chooses.</summary>
        public string Type { get; internal set; }

        public MoveCounter(CardSet from, CardSet to)
        {
            _from = from;
            _to = to;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var from = _from.Find(context).FirstOrDefault();
            var to = _to.Find(context).FirstOrDefault();
            var types = from?.Counters.Where(c => c.Value > 0 && (Type == null || c.Key == Type)).Select(c => c.Key).ToList();
            if (to == null || types == null || types.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: which counter moves?", types.Select((t, i) => new ChoiceOption(t, value: i)), context.Source.InstanceId);
            yield return ask;
            context.Game.AddCounters(from.InstanceId, types[ask.Value], -1);
            context.Game.AddCounters(to.InstanceId, types[ask.Value], 1);
        }
    }

    /// <summary>"Creatures your opponents control attack this turn if able", which also counts for creatures that come later.</summary>
    internal sealed class ChangeEvenLater : SimpleEffect
    {
        private readonly CardFilter _cards;
        private readonly Func<EffectContext, Modification> _change;
        private readonly Duration _duration;

        public ChangeEvenLater(CardFilter cards, Func<EffectContext, Modification> change, Duration duration)
        {
            _cards = cards;
            _change = change;
            _duration = duration;
        }

        protected override void Apply(EffectContext context)
        {
            var about = new EffectContext(context.State, context.Source, context.ControllerId);
            context.Game.AddContinuousEffect(new ContinuousEffect(new CardInstance[0], _change(context), _duration, context.ControllerId) { AlsoLater = card => _cards.Matches(card, about) });
        }
    }
}
