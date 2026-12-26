using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// "For as long as that player is the monarch": what the other effect starts ends as soon as that is no longer so, and it does not even start after it
    /// (611.2b). It does not matter what becomes of the card with the ability, unlike in <see cref="ForAsLongAs"/>.
    /// </summary>
    internal sealed class WhileSo : Effect
    {
        private readonly Effect _effect;
        private readonly Func<EffectContext, Func<bool>> _find;

        /// <param name="effect">What happens.</param>
        /// <param name="find">Finds out, as this happens, what has to stay so.</param>
        public WhileSo(Effect effect, Func<EffectContext, Func<bool>> find)
        {
            _effect = effect;
            _find = find;
        }

        internal override bool IsPossible(EffectContext context) => _find(context)() && _effect.IsPossible(context);

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var isSo = _find(context);
            if (!isSo()) yield break;
            var before = context.State.ContinuousEffects.ToList();
            foreach (var request in _effect.Run(context)) yield return request;
            foreach (var effect in context.State.ContinuousEffects.Except(before)) (effect.IsOver, effect.Duration) = (() => !isSo(), Duration.Permanent);
        }
    }

    /// <summary>"You may return one of them to the battlefield tapped under its owner's control with a flying counter on it": for cards that have left it together.</summary>
    internal sealed class ReturnOne : Effect
    {
        private readonly CardSet _cards;
        public ReturnOne(CardSet cards) => _cards = cards;

        public bool IsTapped { get; set; }
        public (string Type, int Count) Counters { get; set; }

        private List<CardInstance> FindOptions(EffectContext context) => _cards.Find(context).Where(o => o.Zone == ZoneType.Graveyard).Distinct().ToList();

        internal override bool IsPossible(EffectContext context) => FindOptions(context).Count > 0;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var options = FindOptions(context);
            context.LastAmount = 0;
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: return one of them to the battlefield?", options, "Return {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            // It is done now, whether the card can enter or not.
            context.LastAmount = 1;
            var enter = EnterWith.Create(new MoveToZone(new CardSet("that card", c => new[] { c.State.GetCard(id) }), ZoneType.Battlefield) { IsTapped = IsTapped, SelectsCards = true }, Counters.Type, Counters.Count);
            foreach (var request in enter.Run(context)) yield return request;
            context.LastAmount = 1;
        }
    }

    /// <summary>What cards of the newest sets do when it takes more than a few lines. See OracleParser.NewSets.cs.</summary>
    internal static class NewSetScripts
    {
        /// <summary>The chosen cards are revealed, the rest goes on the bottom, and then each kind of the revealed ones to a place of its own.</summary>
        public static IEnumerable<ChoiceRequest> PutRevealed(EffectContext c, params (CardFilter What, PilePlace To)[] kinds)
        {
            if (c.Pile == null) yield break;
            var shown = c.Selected.Select(c.State.GetCard).Where(o => c.Pile.IsThere(o.InstanceId)).ToList();
            if (shown.Count > 0) c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", shown.Select(o => o.Name))}.");
            foreach (var request in new PutPileAway(new PilePlace { Zone = ZoneType.Library, IsRandom = true }).Run(c)) yield return request;
            foreach (var (what, to) in kinds)
            {
                foreach (var request in to.Put(c, shown.Where(o => c.Pile.IsThere(o.InstanceId) && what.Matches(o, c)).ToList())) yield return request;
                if (c.State.IsMoveOpen) yield return null;
            }
        }

        // ---------------------------------------------------------------- Counters

        /// <summary>"Put a stun counter on one of them": the player chooses which one now, among those that are still there.</summary>
        public static IEnumerable<ChoiceRequest> PutOnOne(EffectContext c, CardSet cards, string type)
        {
            if (c.State.IsMoveOpen) yield return null;
            var options = cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).Distinct().ToList();
            if (options.Count == 0) yield break;
            var card = options[0];
            if (options.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which one gets {Wording.AddArticle(type)} counter?", options, "{0}");
                yield return ask;
                card = c.State.GetCard(ask.CardId.Value);
            }
            c.Game.AddCounters(card.InstanceId, type, 1);
        }

        /// <summary>For "Remove all counters from target permanent. Draw a card for each counter removed this way."</summary>
        public static void RemoveAll(EffectContext c, CardSet cards)
        {
            var removed = 0;
            foreach (var card in cards.Find(c).ToList())
            {
                foreach (var kind in card.Counters.ToList())
                {
                    var before = card.GetCounters(kind.Key);
                    c.Game.AddCounters(card.InstanceId, kind.Key, -kind.Value);
                    removed += before - card.GetCounters(kind.Key);
                }
            }
            c.LastAmount = removed;
        }

        // ---------------------------------------------------------------- Hands and copies

        /// <summary>"As ~ enters, look at an opponent's hand": which opponent is chosen first.</summary>
        public static IEnumerable<ChoiceRequest> LookAtHand(EffectContext c)
        {
            var opponents = PlayerSet.Opponents.Find(c);
            if (opponents.Count == 0) yield break;
            var opponent = opponents[0];
            if (opponents.Count > 1)
            {
                var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: whose hand do you look at?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), c.Source.InstanceId);
                yield return ask;
                opponent = c.State.GetPlayer(ask.Value);
            }
            c.Game.Write($"{c.Controller.Name} looks at the hand of {opponent.Name}.");
            c.Game.LookAt(c.ControllerId, opponent.Hand);
        }

        /// <summary>"Copy those exiled cards. You may cast up to three of the copies without paying their mana costs." The other copies are gone after that.</summary>
        /// <param name="total">The mana value that all of them may have together, or null for any.</param>
        public static IEnumerable<ChoiceRequest> CastSomeCopies(EffectContext c, CardSet cards, int most, int? total = null)
        {
            var copies = cards.Find(c).Where(o => o.Zone == ZoneType.Exile && !o.IsToken).ToList().Select(o => c.Game.CopyCard(o.InstanceId, c.ControllerId)).ToList();
            foreach (var request in new CastNow(new CardSet("the copies", _ => copies)) { IsAnyNumber = true, Most = most, TotalManaValue = total is int all ? (Amount)all : null }.Run(c)) yield return request;
            c.State.StrayTokens.AddRange(copies.Where(o => o.Zone == ZoneType.Exile));
        }

        // ---------------------------------------------------------------- Permanents that change

        /// <summary>
        /// "You may have ~ become a copy of an artifact or creature card from among those cards until end of turn", for cards that have left the graveyard
        /// together. Only what is printed on the card counts, whatever it is by now.
        /// </summary>
        public static IEnumerable<ChoiceRequest> CopyOneThatLeft(EffectContext c, CardFilter filter)
        {
            if (c.Trigger == null || !c.IsSourceStillThere) yield break;
            var left = (c.Trigger.Moment == null ? new[] { c.Trigger } : c.State.History.Where(e => e.Type == TriggerType.LeavesGraveyard && Equals(e.Moment, c.Trigger.Moment)))
                .Where(e => e.PlayerId == c.ControllerId && e.Card != null && e.Snapshot != null && filter.MatchesSnapshot(e.Snapshot, c)).Select(e => e.Card).Distinct().ToList();
            if (left.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what does it become a copy of until end of turn?", left, "{0}", "Nothing");
            yield return ask;
            if (ask.CardId is int id) c.Game.BecomeCopy(c.Source.InstanceId, c.State.GetCard(id).GetFace(0), Duration.EndOfTurn, c.ControllerId);
        }

        /// <summary>"Exile ~, then return it to the battlefield under an opponent's control."</summary>
        public static IEnumerable<ChoiceRequest> GoTo(EffectContext c, PlayerSet to)
        {
            if (!c.IsSourceStillThere) yield break;
            c.Game.MoveCard(c.Source.InstanceId, ZoneType.Exile);
            if (c.State.IsMoveOpen) yield return null;
            if (c.Source.Zone != ZoneType.Exile || !(to.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(c.Source.InstanceId, player.PlayerId, false)) yield return request;
        }

        /// <summary>"You may attach an Equipment you control to that creature. If you do, unattach it at the beginning of the next end step."</summary>
        public static IEnumerable<ChoiceRequest> AttachForNow(EffectContext c, CardSet to)
        {
            var host = new CardSet(to.Text, _ => to.Find(c).ToList());
            var found = host.Find(c);
            c.Selected.Clear();
            foreach (var request in SeldomRest.AttachOne(c, new CardSet(to.Text, _ => found))) yield return request;
            if (c.Selected.Count == 0) yield break;
            var later = new Act(x => { foreach (var card in CardSet.Selected.Find(x).ToList()) x.Game.Unattach(card.InstanceId); });
            foreach (var request in new SetUpTrigger("At the beginning of the next end step, unattach it.", new TriggerCondition(TriggerType.EndStep), later).Run(c)) yield return request;
        }

        /// <summary>"Choose a creature type. You get an emblem with "Creatures you control of the chosen type ..."": the emblem says which one.</summary>
        public static IEnumerable<ChoiceRequest> GetEmblemOfType(EffectContext c, Func<string, CardDefinition> create)
        {
            var ask = ChooseCreatureType.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, Subtypes.CreatureTypes);
            yield return ask;
            foreach (var request in new CreateEmblem(create(ask.Answer.Label)).Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Cards that somebody else chooses

        /// <summary>
        /// "Search your library for exactly four legendary creature cards with different names, then reveal those cards. An opponent chooses two of them. Put the
        /// chosen cards into your hand and shuffle the rest into your library."
        /// </summary>
        public static IEnumerable<ChoiceRequest> SearchExactly(EffectContext c, CardFilter filter, int count, int chosen)
        {
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, c.Controller, c.Controller, $"{Wording.Number(count)} {filter.Text}s with different names", o => filter.Matches(o, c), count, found, hasDifferentNames: true)) yield return request;
            if (found.Count < count) found.Clear();
            if (found.Count > 0)
            {
                c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", found.Select(o => o.Name))}.");
                foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                var taken = new List<CardInstance>();
                while (ChooseOpponent.Chosen.Find(c).FirstOrDefault() is PlayerState opponent && taken.Count < chosen)
                {
                    var ask = ChoiceRequest.ForCards(opponent.PlayerId, $"{c.Source.Name}: which card does {c.Controller.Name} put into their hand?", found.Except(taken), "{0}").OrSomebodyElse();
                    yield return ask;
                    taken.Add(c.State.GetCard(ask.CardId.Value));
                }
                c.Game.MoveCards(taken.Select(o => o.InstanceId).ToList(), ZoneType.Hand);
            }
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Coin of Fate, about the two cards that were exiled to pay for it: one goes under the library, and the other returns.</summary>
        public static IEnumerable<ChoiceRequest> KeepOther(EffectContext c, bool isTapped)
        {
            var cards = CardSet.ExiledWithSource.Find(c).ToList();
            if (cards.Count == 0) yield break;
            var away = cards[0];
            // Only one of them may be left. Then it has to be that one.
            if (cards.Count > 1)
            {
                foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                if (!(ChooseOpponent.Chosen.Find(c).FirstOrDefault() is PlayerState opponent)) yield break;
                var ask = ChoiceRequest.ForCards(opponent.PlayerId, $"{c.Source.Name}: which card goes under the library? The other one returns to the battlefield.", cards, "{0}").OrSomebodyElse();
                yield return ask;
                away = c.State.GetCard(ask.CardId.Value);
            }
            c.Game.MoveCard(away.InstanceId, ZoneType.Library, toLibraryBottom: true);
            if (c.State.IsMoveOpen) yield return null;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(cards.Where(o => o != away).Select(o => o.InstanceId).ToList(), _ => c.ControllerId, isTapped)) yield return request;
        }

        // ---------------------------------------------------------------- Cards for their owners

        /// <summary>"Exile target nonland permanent and the top card of your library. For each of those cards, its owner may play it until the end of their next turn."</summary>
        public static IEnumerable<ChoiceRequest> ExileWithTopCard(EffectContext c, CardSet cards)
        {
            var exiled = cards.Find(c).Concat(c.Controller.Library.Take(1)).Distinct().ToList();
            c.Game.MoveCards(exiled.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            if (c.State.IsMoveOpen) yield return null;
            foreach (var card in exiled.Where(o => o.Zone == ZoneType.Exile && !o.IsToken))
            {
                var owner = card.OwnerId;
                var allow = new AllowPlaying(new CardSet("that card", _ => new[] { card }), Duration.UntilEndOfYourNextTurn) { Who = new PlayerSet("its owner", _ => new[] { c.State.GetPlayer(owner) }) };
                foreach (var request in allow.Run(c)) yield return request;
            }
        }

        // ---------------------------------------------------------------- Damage

        /// <summary>"That creature" in "whenever damage from a creature is prevented this way", as long as it is still there.</summary>
        public static CardSet PreventedSource { get; } = new CardSet("that creature", c =>
            c.Prevented is DamagePart part && part.Source.Zone == ZoneType.Battlefield && part.Source.ZoneChangeCount == part.ZoneChangeCount ? new[] { part.Source } : Array.Empty<CardInstance>());
    }
}
