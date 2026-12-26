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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var from = _from.Find(context).FirstOrDefault();
            var to = _to.Find(context).FirstOrDefault();
            if (from == null || to == null || from == to) yield break;
            var moves = new List<(int FromId, int ToId, string CounterType, int Count)>();
            foreach (var (type, count) in CounterMoves.FindRemovable(context, from).Where(c => context.Game.CanGetCounters(to.InstanceId, c.Name)))
            {
                var number = count;
                if (!_movesAll)
                {
                    var ask = new ChoiceRequest(ChoiceType.X, context.ControllerId, $"{context.Source.Name}: how many {type} counters move from {from.Name} to {to.Name}?",
                        Enumerable.Range(0, count + 1).Reverse().Select(n => new ChoiceOption(n == 0 ? "None" : n.ToString(), value: n)), context.Source.InstanceId);
                    yield return ask;
                    number = ask.Value;
                }
                moves.Add((from.InstanceId, to.InstanceId, type, number));
            }
            context.Game.MoveCounters(moves);
        }
    }

    /// <summary>
    /// For "move any number of counters" when there is more than one place to take them from or to put them: the player says which, where to and how
    /// many, as often as they like. All of them move at the end, so that Hardened Scales adds one only once.
    /// </summary>
    internal static class CounterMoves
    {
        /// <param name="from">Where they may come from.</param>
        /// <param name="to">Where they may go.</param>
        /// <param name="type">The kind that moves, or null for any.</param>
        /// <param name="mustMove">For "move one or more counters".</param>
        public static IEnumerable<ChoiceRequest> Choose(EffectContext c, IReadOnlyList<CardInstance> from, IReadOnlyList<CardInstance> to, string type = null, bool mustMove = false)
        {
            var picked = new List<(int FromId, int ToId, string CounterType, int Count)>();
            while (true)
            {
                var options = FindOptions(c, from, to, type, picked);
                if (options.Count == 0) break;
                var (one, other, kind, left) = options[0];
                var isOnlyOne = options.Count == 1 && picked.Count == 0;
                if (!isOnlyOne)
                {
                    var ask = AskWhich(c, options, from.Count == 1, to.Count == 1, mustMove && picked.Count == 0);
                    yield return ask;
                    if (ask.Value < 0) break;
                    (one, other, kind, left) = options[ask.Value];
                }
                var least = isOnlyOne && !mustMove ? 0 : 1;
                var count = left;
                if (left > least)
                {
                    var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: how many {kind} counters move{(from.Count == 1 ? "" : $" from {one.Name}")} onto {other.Name}?",
                        Enumerable.Range(least, left - least + 1).Reverse().Select(n => new ChoiceOption(n == 0 ? "None" : n.ToString(), value: n)), other.InstanceId);
                    yield return ask;
                    count = ask.Value;
                }
                picked.Add((one.InstanceId, other.InstanceId, kind, count));
            }
            c.Game.MoveCounters(picked);
        }

        /// <summary>The counters on a permanent that an effect can remove or move.</summary>
        public static List<(string Name, int Count)> FindRemovable(EffectContext c, CardInstance card) =>
            card.Counters.Where(p => p.Value > 0 && c.Game.CanLoseCounters(card.InstanceId, p.Key)).Select(p => (p.Key, p.Value)).ToList();

        /// <summary>
        /// The player chooses how many counters of each kind a permanent loses, and all of them are removed at once. <see cref="EffectContext.LastAmount"/>
        /// is how many it really were.
        /// </summary>
        /// <param name="most">No more than that.</param>
        /// <param name="isExact">For "remove a counter": as many as possible, so that the player only chooses which.</param>
        public static IEnumerable<ChoiceRequest> Remove(EffectContext c, CardInstance card, int most, bool isExact = false)
        {
            var kinds = FindRemovable(c, card);
            var picked = new List<(string Name, int Count)>();
            if (most == 1 && kinds.Count > 0)
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which counter do you remove from {card.Name}?",
                    kinds.Select((k, i) => new ChoiceOption($"Remove {Wording.AddArticle(k.Name)} counter", value: i)).Concat(new[] { new ChoiceOption("Remove none", value: -1) }.Where(_ => !isExact)), card.InstanceId);
                yield return ask;
                if (ask.Value >= 0) picked.Add((kinds[ask.Value].Name, 1));
            }
            for (var i = 0; i < kinds.Count && most > 1; i++)
            {
                var left = most - picked.Sum(p => p.Count);
                var highest = Math.Min(left, kinds[i].Count);
                var least = !isExact ? 0 : Math.Min(highest, Math.Max(0, left - kinds.Skip(i + 1).Sum(k => k.Count)));
                var count = highest;
                if (least < highest)
                {
                    var limit = kinds.Count > 1 && left < kinds.Skip(i).Sum(k => k.Count) ? $" You can remove {left}{(picked.Count > 0 ? " more" : "")} in all." : "";
                    var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: how many {kinds[i].Name} counters do you remove from {card.Name}?{limit}",
                        Enumerable.Range(least, highest - least + 1).Reverse().Select(n => new ChoiceOption(n == 0 ? "None" : n.ToString(), value: n)), card.InstanceId);
                    yield return ask;
                    count = ask.Value;
                }
                if (count > 0) picked.Add((kinds[i].Name, count));
            }
            foreach (var (name, count) in picked) c.Game.AddCounters(card.InstanceId, name, -count);
            c.LastAmount = picked.Sum(p => p.Count);
        }

        private static List<(CardInstance From, CardInstance To, string Kind, int Left)> FindOptions(EffectContext c, IReadOnlyList<CardInstance> from, IReadOnlyList<CardInstance> to, string type,
            IReadOnlyCollection<(int FromId, int ToId, string CounterType, int Count)> picked)
        {
            var found = new List<(CardInstance, CardInstance, string, int)>();
            foreach (var one in from)
            {
                foreach (var (kind, count) in FindRemovable(c, one).Where(p => type == null || p.Name == type))
                {
                    var left = count - picked.Where(p => p.FromId == one.InstanceId && p.CounterType == kind).Sum(p => p.Count);
                    if (left > 0) found.AddRange(to.Where(o => o != one && !picked.Any(p => p.FromId == one.InstanceId && p.ToId == o.InstanceId && p.CounterType == kind) && c.Game.CanGetCounters(o.InstanceId, kind)).Select(o => (one, o, kind, left)));
                }
            }
            return found;
        }

        private static ChoiceRequest AskWhich(EffectContext c, IReadOnlyList<(CardInstance From, CardInstance To, string Kind, int Left)> options, bool isFromOne, bool isToOne, bool mustMove)
        {
            string Name((CardInstance From, CardInstance To, string Kind, int Left) option) =>
                (isToOne ? $"{Wording.Count(option.Left, option.Kind + " counter")}{(isFromOne ? "" : " from " + option.From.Name)}" : $"Move {option.Kind} counters onto {option.To.Name}");
            var answers = options.Select((o, i) => new ChoiceOption(Name(o), isToOne ? o.From.InstanceId : o.To.InstanceId, i)).ToList();
            if (!mustMove) answers.Add(new ChoiceOption("Move no more", value: -1));
            var what = isToOne ? $"which counters move onto {options[0].To.Name}?" : $"onto what do counters move? {Wording.Count(options[0].Left, "counter")} {(options[0].Left == 1 ? "is" : "are")} left.";
            // Permanents that differ can be clicked on the table.
            return new ChoiceRequest(isToOne ? ChoiceType.Mode : ChoiceType.Card, c.ControllerId, $"{c.Source.Name}: {what}", answers, c.Source.InstanceId);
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
            // Lasting effects change only permanents and spells. A card in exile keeps what it gained until it moves again.
            foreach (var card in cards.Where(c => c.Zone == ZoneType.Exile))
            {
                var given = new CardBehavior();
                if (card.Given != null) given.Include(card.Given);
                given.Include(_abilities);
                card.Given = given;
                context.State.Touch();
            }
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

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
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
        /// <param name="c">What makes the player search.</param>
        /// <param name="searcher">The player who searches.</param>
        /// <param name="library">Whose library it is, or null for the searcher's own one.</param>
        public static bool IsPossible(EffectContext c, PlayerState searcher, PlayerState library = null) => !c.State.FindRules(RuleType.CannotSearchLibraries, searcher)
            // "Spells and abilities can't cause their controller to search their library" leaves them the libraries of all others.
            .Any(r => !r.Ability.Rule.OnlyByOwnEffects || (c.ControllerId == searcher.PlayerId && (library ?? searcher) == searcher));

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

        /// <summary>
        /// A player looks for cards, chooses them, and gets them, unless somebody else takes them. Several players who search at once first all
        /// <see cref="Choose"/> and then all <see cref="Finish"/> (701.23i).
        /// </summary>
        /// <param name="c">What makes the player search.</param>
        /// <param name="library">Whose library it is.</param>
        /// <param name="searcher">Who searches.</param>
        /// <param name="what">What can be found, for the question. It may depend on how many cards were found before.</param>
        /// <param name="fits">Whether a card can be found. It may look at what was found before.</param>
        /// <param name="count">How many cards can be found altogether.</param>
        /// <param name="found">Gets the cards. It is empty in the end if somebody else takes them.</param>
        /// <param name="hasDifferentNames">For "with different names".</param>
        /// <param name="mustFind">For "a card" and "three cards": without any quality, as many as possible have to be found (701.23d).</param>
        /// <param name="others">Cards in other zones that are searched together with the library. Null for none.</param>
        /// <param name="isAllOrNothing">For "exactly two cards with different names": all of them, or none.</param>
        public static IEnumerable<ChoiceRequest> Run(EffectContext c, PlayerState library, PlayerState searcher, string what, Func<CardInstance, bool> fits, int count, List<CardInstance> found,
            bool hasDifferentNames = false, bool mustFind = false, IReadOnlyCollection<CardInstance> others = null, bool isAllOrNothing = false)
        {
            foreach (var request in Choose(c, library, searcher, _ => what, fits, count, found, hasDifferentNames, mustFind, others, isAllOrNothing)) yield return request;
            Finish(c, library, searcher, found);
        }

        public static IEnumerable<ChoiceRequest> Choose(EffectContext c, PlayerState library, PlayerState searcher, Func<int, string> what, Func<CardInstance, bool> fits, int count, List<CardInstance> found,
            bool hasDifferentNames = false, bool mustFind = false, IReadOnlyCollection<CardInstance> others = null, bool isAllOrNothing = false)
        {
            var isPossible = IsPossible(c, searcher, library);
            var cards = (isPossible ? FindCards(c, searcher, library) : Enumerable.Empty<CardInstance>()).Concat(others ?? Array.Empty<CardInstance>()).ToList();
            return ChooseFrom(c, isPossible ? FindChooser(c, searcher, library) : searcher.PlayerId, what, cards, fits, count, found, hasDifferentNames, mustFind, isAllOrNothing);
        }

        /// <summary>The questions of a search, also for one that is in no library. The parameters are those of <see cref="Run"/>.</summary>
        public static IEnumerable<ChoiceRequest> ChooseFrom(EffectContext c, int chooser, Func<int, string> what, IReadOnlyCollection<CardInstance> cards, Func<CardInstance, bool> fits, int count, List<CardInstance> found,
            bool hasDifferentNames = false, bool mustFind = false, bool isAllOrNothing = false)
        {
            while (found.Count < count)
            {
                // Copies of the same card are interchangeable in a library, so each name is offered once.
                var options = cards.Except(found).Where(o => fits(o) && (!hasDifferentNames || CardNames.IsNew(o, found))).GroupBy(o => (o.Name, o.Zone)).Select(g => g.First()).ToList();
                if (options.Count == 0 || (isAllOrNothing && CardNames.CountDifferent(options) < count - found.Count)) yield break;
                var note = count > 1 && count < 100 ? $" ({found.Count + 1} of {(mustFind || isAllOrNothing ? "" : "up to ")}{count})" : "";
                var ask = new ChoiceRequest(ChoiceType.Card, chooser, $"{c.Source.Name}: search for {what(found.Count).Replace("~", c.Source.Name)}{note}.",
                    options.Select(o => new ChoiceOption($"Find {o.Name}{(o.Zone == ZoneType.Library ? "" : $" ({o.Zone.ToString().ToLowerInvariant()})")}", o.InstanceId))
                        .Concat(mustFind || (isAllOrNothing && found.Count > 0) ? Array.Empty<ChoiceOption>() : new[] { new ChoiceOption(found.Count == 0 ? "Find nothing" : "Find nothing more") }));
                yield return ask;
                if (ask.CardId == null) yield break;
                found.Add(c.State.GetCard(ask.CardId.Value));
            }
        }

        public static void Finish(EffectContext c, PlayerState library, PlayerState searcher, List<CardInstance> found)
        {
            if (!IsPossible(c, searcher, library)) return;
            GiveAway(c, searcher, library, found);
            c.Game.ReportSearch(searcher.PlayerId, library.PlayerId);
        }
    }

    internal static class StapleScripts
    {
        /// <summary>Copies cards in exile, and lets the controller cast any of the copies for free. The others cease to exist.</summary>
        public static IEnumerable<ChoiceRequest> CastCopies(EffectContext c, IReadOnlyList<CardInstance> cards)
        {
            var copies = cards.Select(card => c.Game.CopyCard(card.InstanceId, c.ControllerId)).ToList();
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
            var (you, found) = (c.Controller, new List<CardInstance>());
            foreach (var request in Searching.Run(c, you, you, "a card", _ => true, 1, found, mustFind: true)) yield return request;
            var card = found.FirstOrDefault();
            if (card != null) c.Game.ExileFaceDown(new[] { card.InstanceId }, you.PlayerId);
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
            foreach (var card in kept) c.Game.AddCounters(card.InstanceId, type, 1, card.ControllerId);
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
