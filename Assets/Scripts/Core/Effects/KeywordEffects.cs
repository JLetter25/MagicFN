using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // What some keywords do that no other card text says in the same way.

    /// <summary>
    /// Cascade and discover: exiles cards from the top until there is a nonland card that costs little enough, which can be
    /// cast for free. Everything that is left goes to the bottom.
    /// </summary>
    internal sealed class DigForSpell : Effect
    {
        private readonly Amount _maximum;
        private readonly bool _isDiscover;

        public PlayerSet Who { get; set; } = PlayerSet.You;

        /// <param name="maximum">The highest mana value that is found.</param>
        /// <param name="isDiscover">Whether the card goes to the hand when it is not cast.</param>
        public DigForSpell(Amount maximum, bool isDiscover)
        {
            _maximum = maximum;
            _isDiscover = isDiscover;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var maximum = _maximum.Evaluate(context);
            if (!(Who.Find(context).FirstOrDefault() is PlayerState player)) yield break;
            var library = player.Library.ToList();
            var index = library.FindIndex(c => !c.Face.IsLand && c.ManaValue <= maximum);
            var cards = index < 0 ? library : library.Take(index + 1).ToList();
            if (cards.Count == 0) yield break;
            context.Game.Write($"{player.Name} exiles {string.Join(", ", cards.Select(c => c.Name))}.");
            context.Game.MoveCards(cards.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var exiled = cards.Where(c => c.Zone == ZoneType.Exile).Select(c => (Card: c, Count: c.ZoneChangeCount)).ToList();
            var found = index < 0 ? null : cards[index];
            foreach (var rule in _isDiscover ? Enumerable.Empty<ActiveStatic>() : context.State.FindRules(RuleType.TakesLandWhileCascading, context.Controller).ToList())
            {
                var lands = exiled.Select(e => e.Card).Where(c => c.Zone == ZoneType.Exile && c.Face.IsLand).ToList();
                if (lands.Count == 0) break;
                var ask = ChoiceRequest.ForCards(context.ControllerId, $"{rule.Source.Name}: which land do you put onto the battlefield tapped?", lands, "Put {0}", "None");
                yield return ask;
                if (ask.CardId is int land) foreach (var request in context.Game.PutOntoBattlefield(land, context.ControllerId, true)) yield return request;
            }
            context.Selected.Clear();
            if (found?.Zone == ZoneType.Exile)
            {
                context.Selected.Add(found.InstanceId);
                foreach (var request in new CastNow(CardSet.Selected) { MaximumManaValue = maximum, Who = Who }.Run(context)) yield return request;
                if (_isDiscover && exiled.Any(e => e.Card == found && e.Count == found.ZoneChangeCount)) context.Game.MoveCard(found.InstanceId, ZoneType.Hand);
            }
            var rest = exiled.Where(e => e.Card.Zone == ZoneType.Exile && e.Card.ZoneChangeCount == e.Count).Select(e => e.Card.InstanceId).ToList();
            context.State.Random.Shuffle(rest);
            context.Game.MoveCards(rest, ZoneType.Library, toLibraryBottom: true);
        }
    }

    /// <summary>Hideaway: looks at the top cards, exiles one of them face down for this permanent, and puts the rest on the bottom.</summary>
    internal sealed class Hideaway : Effect
    {
        private readonly int _count;
        public Hideaway(int count) => _count = count;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var cards = context.Controller.Library.Take(_count).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: choose the card to hide.", cards, "Hide {0}");
            yield return ask;
            context.Game.ExileFaceDown(new[] { ask.CardId.Value }, context.ControllerId);
            context.Game.LinkExiledCards(context.Item, new[] { ask.CardId.Value }, false);
            var rest = cards.Where(c => c.InstanceId != ask.CardId).Select(c => c.InstanceId).ToList();
            context.State.Random.Shuffle(rest);
            context.Game.MoveCards(rest, ZoneType.Library, toLibraryBottom: true);
        }
    }

    /// <summary>Connive: its controller draws and discards that many cards, and it gets a +1/+1 counter for each nonland card among those.</summary>
    internal sealed class Connive : Effect
    {
        private readonly CardSet _cards;
        private readonly Amount _count;

        public Connive(CardSet cards, Amount count)
        {
            _cards = cards;
            _count = count;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var card in _cards.Recall(context))
            {
                var player = context.State.GetPlayer(context.Remember(card).ControllerId);
                var count = _count.Evaluate(context);
                foreach (var _ in context.State.FindRules(RuleType.DrawsBeforeConniving, player).ToList()) context.Game.DrawCards(player.PlayerId, 1);
                context.Game.DrawCards(player.PlayerId, count);
                if (context.State.IsMoveOpen) yield return null;
                var discarded = new List<CardInstance>();
                while (discarded.Count < count && player.Hand.Count > discarded.Count)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Remember(card).Name} connives: choose a card to discard.", player.Hand.Except(discarded), "Discard {0}");
                    yield return ask;
                    discarded.Add(context.State.GetCard(ask.CardId.Value));
                }
                var nonlands = discarded.Count(c => !c.Effective.HasType("Land"));
                foreach (var request in context.Game.DiscardByEffect(player.PlayerId, discarded.Select(c => c.InstanceId).ToList())) yield return request;
                if (nonlands > 0 && card.Zone == ZoneType.Battlefield) context.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, nonlands);
                context.Game.Report(new TriggerEvent(TriggerType.Connives) { Card = card, Snapshot = context.Remember(card), PlayerId = player.PlayerId });
            }
        }
    }

    /// <summary>Goaded creatures attack each combat if able, and somebody else if able, until the next turn of whoever goaded them.</summary>
    internal sealed class Goad : SimpleEffect
    {
        private readonly CardSet _cards;
        public Goad(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            var cards = _cards.Find(context).Where(c => c.Zone == ZoneType.Battlefield).ToList();
            if (cards.Count == 0) return;
            context.Game.Write($"{context.Controller.Name} goads {string.Join(", ", cards.Select(c => c.Name))}.");
            context.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification { Keywords = new[] { Keyword.GoadedBy + context.ControllerId } }, Duration.UntilYourNextTurn, context.ControllerId));
        }
    }

    internal sealed class Regenerate : SimpleEffect
    {
        private readonly CardSet _cards;
        public Regenerate(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context).Where(c => c.Zone == ZoneType.Battlefield)) card.RegenerationShields++;
        }
    }

    /// <summary>"Remove target attacking creature from combat."</summary>
    internal sealed class RemoveFromCombat : SimpleEffect
    {
        private readonly CardSet _cards;
        public RemoveFromCombat(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context)) context.Game.RemoveFromCombat(card.InstanceId);
        }
    }

    /// <summary>A Class reaches its next level.</summary>
    internal sealed class SetClassLevel : SimpleEffect
    {
        private readonly int _level;
        public SetClassLevel(int level) => _level = level;

        protected override void Apply(EffectContext context)
        {
            if (context.IsSourceStillThere) context.Game.SetClassLevel(context.Source.InstanceId, _level);
        }
    }

    /// <summary>"If it would leave the battlefield, exile it instead of putting it anywhere else."</summary>
    internal sealed class ExileWhenLeaving : SimpleEffect
    {
        private readonly CardSet _cards;
        public ExileWhenLeaving(CardSet cards) => _cards = cards;

        protected override void Apply(EffectContext context)
        {
            foreach (var card in _cards.Find(context).Where(c => c.Zone == ZoneType.Battlefield)) card.IsExiledWhenLeaving = true;
        }
    }

    /// <summary>Myriad: a copy for each opponent who is not attacked by the original, until the end of combat.</summary>
    internal sealed class Myriad : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var created = new List<int>();
            var original = context.Remember(context.Source);
            foreach (var opponent in PlayerSet.Opponents.Find(context).Where(p => p.PlayerId != context.Trigger?.PlayerId))
            {
                var ask = ChoiceRequest.YesOrNo(context.ControllerId, $"{context.Source.Name}: create a copy that attacks {opponent.Name}?", context.Source.InstanceId, "Create a copy", "Do nothing");
                yield return ask;
                if (!ask.IsYes) continue;
                var tokens = new List<int>();
                foreach (var request in context.Game.CreateTokenCopies(context.ControllerId, new[] { original }, 1, true, null, tokens)) yield return request;
                foreach (var id in tokens) context.Game.PutIntoAttack(id, GameTarget.Player(opponent.PlayerId));
                created.AddRange(tokens);
            }
            if (created.Count == 0) yield break;
            context.Selected.Clear();
            context.Selected.AddRange(created);
            foreach (var request in new SetUpTrigger("Exile the tokens.", new TriggerCondition(TriggerType.EndOfCombat), new ExilePermanent(CardSet.Selected)).Run(context)) yield return request;
        }
    }

    /// <summary>Cumulative upkeep: one more age counter, and then the cost for each of them or the permanent is sacrificed.</summary>
    internal sealed class CumulativeUpkeep : Effect
    {
        private readonly Func<int, Cost> _costFor;
        public CumulativeUpkeep(Func<int, Cost> costFor) => _costFor = costFor;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            if (!context.IsSourceStillThere || context.Source.Zone != ZoneType.Battlefield) yield break;
            context.Game.AddCounters(context.Source.InstanceId, "age", 1);
            var age = context.Source.GetCounters("age");
            if (age == 0) yield break; // Counters can't be put on it (Solemnity), so there is nothing to pay.
            var cost = _costFor(age);
            foreach (var request in new UnlessPays(PlayerSet.You, cost, new Sacrifice(CardSet.Source)).Run(context)) yield return request;
        }
    }
}
