using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // What the wordings in OracleParser.StapleGaps.cs do.

    /// <summary>"Move all counters from ~ onto target creature" and "move any number of counters from ... onto ...".</summary>
    internal sealed class MoveCounters : Effect
    {
        private readonly CardSet _from;
        private readonly CardSet _to;
        private readonly bool _movesAll;

        public MoveCounters(CardSet from, CardSet to, bool movesAll)
        {
            _from = from;
            _to = to;
            _movesAll = movesAll;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var from = _from.Find(context).FirstOrDefault();
            var to = _to.Find(context).FirstOrDefault();
            if (from == null || to == null || from == to) yield break;
            foreach (var (type, count) in from.Counters.Where(c => c.Value > 0).Select(c => (c.Key, c.Value)).ToList())
            {
                var number = count;
                if (!_movesAll)
                {
                    var ask = new ChoiceRequest(ChoiceType.X, context.ControllerId, $"{context.Source.Name}: how many {type} counters move from {from.Name} to {to.Name}?",
                        Enumerable.Range(0, count + 1).Reverse().Select(n => new ChoiceOption(n == 0 ? "None" : n.ToString(), value: n)), context.Source.InstanceId);
                    yield return ask;
                    number = ask.Value;
                }
                if (number == 0) continue;
                context.Game.AddCounters(from.InstanceId, type, -number);
                context.Game.AddCounters(to.InstanceId, type, number);
            }
        }
    }

    /// <summary>"It gains "When this creature dies, exile it."", without an end. A spell keeps it as the permanent it becomes.</summary>
    internal sealed class GainForGood : SimpleEffect
    {
        private readonly CardSet _cards;
        private readonly CardBehavior _abilities;

        public GainForGood(CardSet cards, CardBehavior abilities)
        {
            _cards = cards;
            _abilities = abilities;
        }

        protected override void Apply(EffectContext context)
        {
            var cards = _cards.Find(context).ToList();
            // From the stack to the battlefield is exactly one move.
            var spells = cards.Where(c => c.Zone == ZoneType.Stack).ToDictionary(c => c, c => c.ZoneChangeCount + 1);
            context.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification { Abilities = _abilities }, Duration.Permanent, context.ControllerId)
            {
                AlsoLater = spells.Count == 0 ? null : (Func<CardInstance, bool>)(c => c.Zone == ZoneType.Battlefield && spells.TryGetValue(c, out var count) && c.ZoneChangeCount == count)
            });
        }
    }

    /// <summary>
    /// Animate Dead and the like: the creature card comes back, and the Aura can only be on that creature from then on. Once the
    /// Aura leaves, whoever controls the creature sacrifices it.
    /// </summary>
    internal sealed class Reanimate : Effect
    {
        private readonly CardSet _card;
        private readonly bool _isTapped;
        private readonly bool _becomesAura;

        public Reanimate(CardSet card, bool isTapped, bool becomesAura)
        {
            _card = card;
            _isTapped = isTapped;
            _becomesAura = becomesAura;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            if (!context.IsSourceStillThere) yield break;
            var aura = context.Source;
            var card = _card.Find(context).FirstOrDefault();
            if (card != null) foreach (var request in context.Game.PutOntoBattlefield(card.InstanceId, context.ControllerId, _isTapped)) yield return request;
            var isBack = card?.Zone == ZoneType.Battlefield;
            // Without a creature there is nothing left that it could enchant.
            aura.EnchantsOnly = isBack ? (card.InstanceId, card.ZoneChangeCount) : (-1, 0);
            if (_becomesAura) context.Game.AddContinuousEffect(new ContinuousEffect(new[] { aura }, new Modification { AddTypes = new[] { "Aura" } }, Duration.Permanent, context.ControllerId));
            context.State.Touch();
            if (!isBack) yield break;
            context.Game.Attach(aura.InstanceId, card.InstanceId);
            var count = card.ZoneChangeCount;
            var creature = new CardSet("that creature", _ => card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == count ? new[] { card } : Array.Empty<CardInstance>());
            foreach (var request in new SetUpTrigger("When ~ leaves the battlefield, that creature's controller sacrifices it.", new TriggerCondition(TriggerType.LeavesBattlefield, TriggerSubject.Matching), new Sacrifice(creature)) { Cards = CardSet.Source }.Run(context)) yield return request;
        }
    }

    /// <summary>"There's an additional combat phase after this phase. At the beginning of that combat, ..."</summary>
    internal sealed class AddCombatWith : SimpleEffect
    {
        private readonly string _text;
        private readonly Effect _then;
        private readonly TurnStep[] _more;

        /// <param name="text">What happens at the beginning of that combat, in words.</param>
        /// <param name="then">What happens then.</param>
        /// <param name="more">The phases after that combat.</param>
        public AddCombatWith(string text, Effect then, params TurnStep[] more)
        {
            _more = more;
            _text = text;
            _then = then;
        }

        protected override void Apply(EffectContext context)
        {
            // The new phase comes first, so it has begun once only those are left that were there before.
            int CountCombats() => context.State.ExtraPhases.Count(p => p == TurnStep.BeginningOfCombat);
            var before = CountCombats();
            context.Game.AddExtraPhases(new[] { TurnStep.BeginningOfCombat }.Concat(_more).ToArray());
            var when = new TriggerCondition(TriggerType.BeginningOfCombat) { Fits = (_, __) => CountCombats() == before };
            foreach (var _ in new SetUpTrigger("At the beginning of that combat, " + _text, when, _then) { IsOnlyThisTurn = true }.Run(context)) { }
        }
    }

    /// <summary>Who really searches a library, and what becomes of the cards. Every effect that searches goes through this.</summary>
    internal static class Searching
    {
        public static bool IsPossible(EffectContext c, PlayerState searcher) => !c.State.FindRules(RuleType.CannotSearchLibraries, searcher).Any(r => !r.Ability.Rule.OnlyByOwnEffects || c.ControllerId == searcher.PlayerId);

        /// <summary>The cards that the player gets to see: all of them, or only the top ones with Aven Mindcensor.</summary>
        public static IEnumerable<CardInstance> FindCards(EffectContext c, PlayerState searcher, PlayerState library) =>
            library.Library.Take(c.State.FindRules(RuleType.SearchesOnlyTop, searcher).Select(r => r.Ability.Rule.Number).DefaultIfEmpty(int.MaxValue).Min());

        /// <summary>Opposition Agent: its controller makes the choices of whoever searches. The newest one counts.</summary>
        private static PlayerState FindAgent(EffectContext c, PlayerState searcher) =>
            c.State.FindRules(RuleType.TakesSearches, searcher).OrderByDescending(r => r.Source?.Timestamp ?? 0).Select(r => c.State.GetPlayer(r.ControllerId)).FirstOrDefault();

        /// <param name="c">What makes the player search.</param>
        /// <param name="searcher">The player who searches.</param>
        /// <param name="library">Whose library it is.</param>
        public static int FindChooser(EffectContext c, PlayerState searcher, PlayerState library) => (searcher == library ? FindAgent(c, searcher) : null)?.PlayerId ?? searcher.PlayerId;

        /// <summary>Exiles what was found, if somebody else takes it. The list is empty after that.</summary>
        public static void GiveAway(EffectContext c, PlayerState searcher, PlayerState library, List<CardInstance> found)
        {
            var agent = searcher == library ? FindAgent(c, searcher) : null;
            if (agent == null || found.Count == 0) return;
            c.Game.MoveCards(found.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            foreach (var card in found.Where(o => o.Zone == ZoneType.Exile))
            {
                c.Game.AllowPlaying(new PlayPermission { PlayerId = agent.PlayerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, Spends = ManaUse.AnyColor, Duration = Duration.Permanent });
                c.Game.Write($"{agent.Name} takes {card.Name} from the search and may play it.");
            }
            found.Clear();
        }
    }

    internal static class StapleScripts
    {
        /// <summary>Copies cards in exile, and lets the controller cast any of the copies for free. The others cease to exist.</summary>
        public static IEnumerable<ChoiceRequest> CastCopies(EffectContext c, IReadOnlyList<CardInstance> cards)
        {
            var copies = cards.Select(card => c.Game.CopyInExile(card.InstanceId, c.ControllerId)).ToList();
            foreach (var request in new CastNow(new CardSet("the copies", _ => copies)) { IsAnyNumber = true }.Run(c)) yield return request;
            foreach (var copy in copies.Where(o => o.Zone == ZoneType.Exile && !c.State.StrayTokens.Contains(o))) c.State.StrayTokens.Add(copy);
        }

        public static IEnumerable<ChoiceRequest> ExileAndCopy(EffectContext c, CardSet cards)
        {
            var found = cards.Find(c).ToList();
            c.Game.MoveCards(found.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            return CastCopies(c, found.Where(o => o.Zone == ZoneType.Exile).ToList());
        }

        public static IEnumerable<ChoiceRequest> ProliferateAndHide(EffectContext c)
        {
            var before = c.Controller.Battlefield.ToDictionary(o => o.InstanceId, o => o.Counters.Sum(n => n.Value));
            foreach (var request in new Proliferate().Run(c)) yield return request;
            var left = c.Controller.Battlefield.Where(o => before.TryGetValue(o.InstanceId, out var count) && o.Counters.Sum(n => n.Value) > count).ToList();
            var chosen = new List<int>();
            while (left.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which of these phase out until your next turn?", left, "Phase out {0}", chosen.Count == 0 ? "None" : "Nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(ask.CardId.Value);
                left.RemoveAll(o => o.InstanceId == ask.CardId);
            }
            c.Game.PhaseOut(chosen);
        }

        public static IEnumerable<ChoiceRequest> BeseechTheMirror(EffectContext c, Condition wasBargained, int most)
        {
            var you = c.Controller;
            CardInstance card = null;
            if (Searching.IsPossible(c, you))
            {
                var options = Searching.FindCards(c, you, you).GroupBy(o => o.Name).Select(g => g.First()).ToList();
                if (options.Count > 0)
                {
                    var ask = ChoiceRequest.ForCards(Searching.FindChooser(c, you, you), $"{c.Source.Name}: search for a card.", options, "Find {0}");
                    yield return ask;
                    var found = new List<CardInstance> { c.State.GetCard(ask.CardId.Value) };
                    Searching.GiveAway(c, you, you, found);
                    card = found.FirstOrDefault();
                    if (card != null) c.Game.ExileFaceDown(new[] { card.InstanceId }, you.PlayerId);
                }
                c.Game.ReportSearch(you.PlayerId);
            }
            c.Game.Shuffle(you.PlayerId);
            if (card == null || card.Zone != ZoneType.Exile) yield break;
            var count = card.ZoneChangeCount;
            if (wasBargained.IsMet(c)) foreach (var request in new CastNow(new CardSet("the exiled card", _ => new[] { card })) { MaximumManaValue = most }.Run(c)) yield return request;
            if (card.Zone == ZoneType.Exile && card.ZoneChangeCount == count) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
        }

        public static IEnumerable<ChoiceRequest> PromiseOfLoyalty(EffectContext c, string type)
        {
            var kept = new List<CardInstance>();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                var creatures = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (creatures.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which creature do you keep? You sacrifice the others.", creatures, "Keep {0}");
                yield return ask;
                kept.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var card in kept) c.Game.AddCounters(card.InstanceId, type, 1);
            c.Game.Sacrifice(c.State.Battlefield.Where(o => o.IsCreature && !kept.Contains(o)).Select(o => o.InstanceId).ToList());
            foreach (var card in kept.Where(o => o.Zone == ZoneType.Battlefield))
            {
                var count = card.ZoneChangeCount;
                var filter = new CardFilter(card.Name) { Where = (o, _) => o == card && o.ZoneChangeCount == count && o.GetCounters(type) > 0 };
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{card.Name} can't attack you or planeswalkers you control for as long as it has a {type} counter on it.")
                {
                    Rule = new RuleChange(RuleType.AttackLimit) { Player = Side.You, Cards = filter, IncludesPlaneswalkers = true }
                }, Duration.Permanent);
            }
        }

        public static IEnumerable<ChoiceRequest> PlayMarkedCard(EffectContext c, string type)
        {
            var cards = c.State.Players.Where(p => p.PlayerId != c.ControllerId).SelectMany(p => p.Exile).Where(o => o.GetCounters(type) > 0).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card may you play for free this turn?", cards, "Choose {0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Game.AllowPlaying(new PlayPermission { PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, IsFree = true });
            c.Game.Write($"{c.Controller.Name} may play {card.Name} this turn without paying its mana cost.");
        }
    }
}
