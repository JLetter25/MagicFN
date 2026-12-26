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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var times = _times.Evaluate(context);
            for (var i = 0; i < times; i++)
            {
                foreach (var request in _effect.Run(context)) yield return request;
            }
        }
    }

    /// <summary>"For each creature exiled this way, its controller ...": all of it at the same time if that is possible (608.2f), with those cards as <see cref="CardSet.Selected"/>.</summary>
    internal sealed class ForEachSelected : Effect
    {
        private readonly Effect _effect;
        private readonly Effect _together;

        public ForEachSelected(Effect effect)
        {
            var theirs = new Amount("the number of them", c => c.Selected.Count(id => FindController(c, id) == c.CurrentPlayerId));
            _effect = effect;
            _together = effect is CreateToken tokens ? tokens.Times(theirs) : (effect as SearchLibrary)?.Times(theirs);
        }

        /// <summary>Whoever controlled it before something happened to it.</summary>
        private static int FindController(EffectContext context, int cardId) => context.Remember(context.State.GetCard(cardId)).ControllerId;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var controllers = context.Selected.Select(id => FindController(context, id)).ToList();
            // When each of them is somebody else's, everybody does it once anyway.
            var together = controllers.Distinct().Count() == controllers.Count ? _effect : _together;
            if (together != null)
            {
                foreach (var request in together.Run(context)) yield return request;
                yield break;
            }
            foreach (var id in context.Selected.ToList())
            {
                context.Selected.Clear();
                context.Selected.Add(id);
                foreach (var request in _effect.Run(context)) yield return request;
            }
        }
    }

    /// <summary>
    /// "Each opponent loses 3 life unless that player sacrifices a permanent or discards a card." Each of them in turn order makes their
    /// choices, and then all of it happens at the same time.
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

        /// <summary>For "for each blight counter on it, each opponent ...": how often each of them chooses. Nothing can be chosen twice.</summary>
        internal Amount Times { get; set; } = 1;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var (before, times, players) = (context.DecidingPlayerId, Times.Evaluate(context), _who.Find(context).ToList());
            var (payments, refused) = (new List<Outcome>(), new List<(PlayerState Player, int Times)>());
            foreach (var player in players)
            {
                context.DecidingPlayerId = player.PlayerId;
                var ways = _ways.Select(w => (w.Text, w.Cost.For(context))).ToList();
                var refusal = _otherwise.DescribeForDeciding(context) ?? (ways.Count == 2 ? "Neither" : "None of these");
                var (chosen, often) = (new List<int>(), 0);
                for (var i = 1; i <= times; i++)
                {
                    var payment = new Outcome { IsHeld = players.Count > 1 || times > 1, Chosen = chosen };
                    foreach (var request in context.Game.Pay(player.PlayerId, ways, times > 1 ? $" ({i} of {times})" : "", refusal, context.Source, payment)) yield return request;
                    if (payment.IsSuccess) payments.Add(payment);
                    else often++;
                }
                if (often > 0) refused.Add((player, often));
            }
            context.DecidingPlayerId = before;
            context.Game.PayTogether(payments);
            if (context.State.IsMoveOpen) yield return null;
            for (var i = 1; refused.Any(r => r.Times >= i); i++)
            {
                foreach (var request in RunFor(refused.Where(r => r.Times >= i).Select(r => r.Player).ToList(), _otherwise, context)) yield return request;
            }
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

        /// <summary>For "when you do, if ...": checked now and again when it resolves.</summary>
        public Condition Condition { get; set; }

        protected override void Apply(EffectContext context) => SetUp(context.Game, context);

        /// <summary>Whether there is anything that it could target now. Without that, nothing would come of it (603.3d).</summary>
        internal bool HasTargets(EffectContext context) => _modes.Any(m => Targeting.CanChooseAll(m.Targets, context));

        /// <summary>Also for what happens without an effect that resolves, such as "when damage is prevented this way".</summary>
        internal void SetUp(IGameEffects game, EffectContext context)
        {
            if (Condition?.IsMet(context) == false) return;
            // What "it" and "that much" were stays known, but the targets are chosen now.
            var name = context.Source.Name;
            game.AddReflexiveTrigger(new DelayedTrigger
            {
                Ability = new TriggeredAbility(_text.Replace("~", name), new TriggerCondition(TriggerType.EndStep), _modes.Select(m => m.With(name)).ToArray()) { MinimumModes = Number.Minimum, MaximumModes = Number.Maximum, Condition = Condition },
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var count = _count.Evaluate(context);
            foreach (var player in _who.Find(context).Where(p => count > 0 && context.State.CanDraw(p)))
            {
                var ask = new ChoiceRequest(ChoiceType.X, player.PlayerId, $"{context.Source.Name}: how many cards do you draw?",
                    Enumerable.Range(0, count + 1).Where(n => context.State.CanDraw(player, n)).Reverse().Select(n => new ChoiceOption(n.ToString(), value: n)), context.Source.InstanceId);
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
            context.Game.DealDamage(_cards.Find(context).Select(c => (c.InstanceId, GameTarget.Player(c.ControllerId), amount)).ToList());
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
            // What it becomes a copy of may be gone, as in "Exile target creature. This permanent becomes a copy of it" (608.2h). If that was a Clone,
            // it is the creature that the Clone was a copy of, and no longer what the card says in exile.
            var there = _original.Find(context);
            foreach (var original in there.DefaultIfEmpty(_original.Recall(context).FirstOrDefault()).Where(o => o != null).Take(1).ToList())
            {
                var face = original.Zone == ZoneType.Battlefield && there.Contains(original) ? original.FaceToCopy : context.Remember(original).Face;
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var exiled = context.State.LivingPlayers.SelectMany(p => p.Graveyard).Where(c => _cards.Matches(c, context)).ToList();
            context.Game.MoveCards(exiled.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var counts = exiled.ToDictionary(c => c, c => c.ZoneChangeCount);
            context.Game.Sacrifice(context.State.Battlefield.Where(c => _cards.Matches(c, context)).Select(c => c.InstanceId).ToList());
            if (context.State.IsMoveOpen) yield return null;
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var player = context.Controller;
            context.Selected.Clear();
            var canSearch = Searching.IsPossible(context, player);
            var where = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{context.Source.Name}: where do you search?",
                (canSearch ? new[] { "Library and graveyard", "Only graveyard" } : new[] { "Only graveyard" }).Select((t, i) => new ChoiceOption(t, value: canSearch ? i : 1)), context.Source.InstanceId);
            yield return where;
            var isInLibrary = where.Value == 0;
            var found = new List<CardInstance>();
            var (what, graveyard) = (Wording.One(_filter.Text), player.Graveyard.ToList());
            if (isInLibrary) foreach (var request in Searching.Run(context, player, player, what, c => _filter.Matches(c, context), 1, found, others: graveyard)) yield return request;
            else foreach (var request in Searching.ChooseFrom(context, player.PlayerId, _ => what, graveyard, c => _filter.Matches(c, context), 1, found)) yield return request;
            foreach (var card in found)
            {
                context.Selected.Add(card.InstanceId);
                if (_to != ZoneType.Battlefield) context.Game.MoveCard(card.InstanceId, _to);
                else foreach (var request in context.Game.PutOntoBattlefield(card.InstanceId, player.PlayerId, false)) yield return request;
            }
            if (isInLibrary) context.Game.Shuffle(player.PlayerId);
        }
    }

    /// <summary>Fact or Fiction: an opponent divides the top cards into two piles, and you take one of them.</summary>
    internal sealed class SplitIntoPiles : Effect
    {
        private readonly int _count;
        public SplitIntoPiles(int count) => _count = count;

        /// <summary>For "and the other on the bottom of your library in any order".</summary>
        internal bool IsRestOnBottom { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
                var ask = ChoiceRequest.YesOrNo(who.Value, $"{context.Source.Name}: where does {card.Name} go?", card.InstanceId, "Into the first pile", "Into the second pile")
                    .Showing(cards, c => cards.IndexOf(c) >= cards.IndexOf(card) ? null : first.Contains(c) ? "first pile" : "second pile").OrSomebodyElse();
                yield return ask;
                if (ask.IsYes) first.Add(card);
            }
            string Describe(IEnumerable<CardInstance> pile) => pile.Any() ? string.Join(", ", pile.Select(c => c.Name)) : "nothing";
            var second = cards.Except(first).ToList();
            var choose = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: which pile goes into your hand?", context.Source.InstanceId, Describe(first), Describe(second))
                .Showing(first.Concat(second), c => first.Contains(c) ? "first pile" : "second pile");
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var cards = context.Controller.Library.Take(_count.Evaluate(context)).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: which card stays on top?", cards, "Keep {0} on top", "None of them");
            yield return ask;
            CardOrders.PutOnBottomAtRandom(context, cards.Where(c => c.InstanceId != ask.CardId));
        }
    }

    /// <summary>"Put any number of cards from your hand on the bottom of your library, then draw that many cards plus one."</summary>
    internal sealed class ExchangeHand : Effect
    {
        private readonly int _more;
        public ExchangeHand(int more) => _more = more;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var player = context.Controller;
            if (!context.State.CanDraw(player, 2)) yield break;
            var may = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: draw two additional cards?", context.Source.InstanceId, "Draw two cards", "No");
            yield return may;
            if (!may.IsYes) yield break;
            foreach (var request in Draws.Take(context, player.PlayerId, 2)) yield return request;
            var drawn = player.Hand.Where(c => c.DrawnOnTurn == context.State.TurnNumber).ToList();
            var chosen = drawn.Count <= 2 ? drawn : new List<CardInstance>();
            while (chosen.Count < Math.Min(2, drawn.Count))
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: choose a card that you drew this turn.", drawn.Except(chosen), "Choose {0}");
                yield return ask;
                chosen.Add(context.State.GetCard(ask.CardId.Value));
            }
            var back = new List<int>();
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
                back.Add(card.InstanceId);
            }
            // Together, so that the player can put them in any order (401.4).
            context.Game.MoveCards(back, ZoneType.Library);
        }
    }

    /// <summary>"Roll a d20." The result is "that much" for what comes after it.</summary>
    internal sealed class RollDie : Effect
    {
        private readonly int _sides;
        public RollDie(int sides) => _sides = sides;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var request in RollDice.Roll(context, 1, _sides)) yield return request;
            context.LastAmount = context.DieResult;
        }
    }

    /// <summary>"Look at the top three cards of your library. Put one of them into your hand, one on the bottom, and exile one. You may play the exiled card this turn."</summary>
    internal sealed class SortThree : Effect
    {
        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
        private readonly Amount _position;

        /// <param name="cards">Permanents, spells or cards anywhere.</param>
        /// <param name="position">Counted from the top, where the first card is 1.</param>
        public PutIntoLibraryAt(CardSet cards, Amount position)
        {
            _cards = cards;
            _position = position;
        }

        protected override void Apply(EffectContext context)
        {
            var above = Math.Max(0, _position.Evaluate(context) - 1);
            foreach (var card in _cards.Find(context).ToList()) context.Game.PutBeneath(card.InstanceId, above);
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var from = _from.Find(context).FirstOrDefault();
            var to = _to.Find(context).FirstOrDefault();
            if (from == null || to == null || from == to) yield break;
            var types = from.Counters.Where(c => c.Value > 0 && (Type == null || c.Key == Type) && context.Game.CanGetCounters(to.InstanceId, c.Key)).Select(c => c.Key).ToList();
            if (types.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: which counter moves?", types.Select((t, i) => new ChoiceOption(t, value: i)), context.Source.InstanceId);
            yield return ask;
            context.Game.MoveCounters(from.InstanceId, to.InstanceId, types[ask.Value]);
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
