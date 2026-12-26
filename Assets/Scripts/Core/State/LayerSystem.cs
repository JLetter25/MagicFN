using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>
    /// Works out what permanents look like. Effects apply layer by layer and, within a layer, in the order in
    /// which they started. Control is not part of this, because it moves cards between players: see
    /// GameEngine.UpdateControl.
    /// </summary>
    /// <remarks>
    /// Simplified compared to the full rules: copies are made when a permanent enters and are part of
    /// its face, there are no text-changing effects, and an effect depends on another one in the same layer (613.8) only if that one
    /// changes whether its ability exists or what it applies to.
    /// </remarks>
    internal static class LayerSystem
    {
        /// <summary>
        /// Everything that effects do to a permanent now, in the order in which they are applied. Counters for power and
        /// toughness and who controls it are not part of this.
        /// </summary>
        public static IReadOnlyList<AppliedChange> Explain(GameState state, CardInstance card)
        {
            var changes = new List<AppliedChange>();
            if (card.Zone != ZoneType.Battlefield || card.HasLeftGame) return changes;
            state.RefreshBattlefield();
            Recalculate(state, (one, source, effect, layer, before) =>
            {
                if (one == card) changes.Add(new AppliedChange(source, effect, before, one.Effective.Copy(), layer == Layer.SetStats));
            });
            return changes;
        }

        /// <summary>The same for all permanents at once, by card, which is much faster than one after the other.</summary>
        public static ILookup<int, AppliedChange> ExplainAll(GameState state)
        {
            var changes = new List<(int CardId, AppliedChange Change)>();
            state.RefreshBattlefield();
            Recalculate(state, (one, source, effect, layer, before) =>
                changes.Add((one.InstanceId, new AppliedChange(source, effect, before, one.Effective.Copy(), layer == Layer.SetStats))));
            return changes.ToLookup(c => c.CardId, c => c.Change);
        }

        private delegate void Recorder(CardInstance card, CardInstance source, ContinuousEffect effect, Layer layer, Characteristics before);

        /// <summary>The last one is not a layer of the rules: "can't block" is no ability, so it comes after everything that decides whom it is about.</summary>
        private enum Layer { Types, Colors, Abilities, SetStats, ChangeStats, SwitchStats, Restrictions }

        /// <summary>One effect during the calculation, with the permanents it turned out to affect.</summary>
        private sealed class Applied
        {
            public Modification Change;
            public int Timestamp;
            public CardInstance Source;

            /// <summary>For effects of static abilities. Null for the others, which nothing can take away.</summary>
            public StaticAbility Ability;
            public EffectContext Context;

            /// <summary>For what a resolved spell or ability has left behind.</summary>
            public ContinuousEffect Lasting;
            public Func<IEnumerable<CardInstance>> FindAffected;

            /// <summary>Set for good once it starts to apply (613.6). Before that, it is what would be affected now.</summary>
            public List<CardInstance> Affected;
            public bool HasStarted;

            /// <summary>What <see cref="FindAffected"/> looked at.</summary>
            public Aspects Reads;

            /// <summary>Whether something of that has changed since.</summary>
            public bool IsOutdated;
            public Layer? DoneIn;

            public void Look()
            {
                IsOutdated = false;
                Characteristics.Reads = Aspects.None;
                Affected = FindAffected().ToList();
                Reads = Characteristics.Reads;
            }

            public bool Exists => HasStarted || Ability == null || Source.Zone != ZoneType.Battlefield || Source.Effective.HasStatic(Ability);
        }

        /// <summary>
        /// A card outside the battlefield. Only two things work there: abilities that define its own power and
        /// toughness, and effects such as "creature cards you own that aren't on the battlefield are Elves".
        /// </summary>
        public static void CalculateAlone(CardInstance card, GameState state)
        {
            var looks = new Characteristics(card.Face);
            card.SetEffective(looks, state.Version);
            if (card.Face.Behavior.ElsewhereIs is Modification elsewhere && !card.HasLeftGame && card.Zone != ZoneType.Battlefield)
            {
                looks.ChangeTypes(elsewhere, null);
                (looks.Power, looks.Toughness, looks.HasUnknownToughness) = (elsewhere.SetPower.Evaluate(null), elsewhere.SetToughness.Evaluate(null), false);
            }
            if (!card.HasLeftGame)
            {
                // "Target spell becomes white until end of turn." and "All cards that aren't on the battlefield are colorless."
                var painted = card.Zone != ZoneType.Stack ? Enumerable.Empty<(int Timestamp, ManaType? Added)>() : state.ContinuousEffects
                    .Where(e => e.Change.SetColors != null && e.Affects(card)).SelectMany(e => e.Change.SetColors.Select(o => ((ManaType?)o)).Prepend(null).Select(o => (e.Timestamp, o)));
                looks.SetColors(state.ChangeColors(looks.Colors.ToList(), painted));
            }
            if (!card.HasLeftGame)
            {
                foreach (var (source, ability) in state.TypeChangesInAllZones.Where(c => c.Source.ControllerId == card.ControllerId))
                {
                    if (ability.OnlySpellsElsewhere && card.Zone != ZoneType.Stack) continue;
                    if (ability.CardsElsewhere?.Invoke(looks) ?? looks.HasType("Creature")) looks.ChangeTypes(ability.Change, source.ChosenType);
                }
            }
            if (card.ChangeAsSpell != null) looks.ChangeTypes(card.ChangeAsSpell, null);
            if (card.HasGainedSuspend && !card.Face.Behavior.HasSuspend) looks.AddAbilities(Suspend.WhileExiled, state.Version);
            if ((card.Zone == ZoneType.Hand || card.Zone == ZoneType.Graveyard || card.Zone == ZoneType.Library) && !card.HasLeftGame)
            {
                foreach (var (source, given) in state.GivenElsewhere.Where(g => g.Given.Zone == card.Zone && (g.Given.IsForEverybody || g.Source.ControllerId == card.OwnerId)))
                {
                    if (!given.Cards.Matches(card, new EffectContext(state, source, source.ControllerId))) continue;
                    if ((given.Of == null ? given.Abilities : given.Of(card)) is CardBehavior abilities) looks.AddAbilities(abilities, source.Timestamp);
                }
            }
            if (card.Given != null) looks.AddAbilities(card.Given, card.Timestamp);
            DefineStats(card, state);
            (looks.BasePower, looks.BaseToughness) = (looks.Power, looks.Toughness);
            // Counters count in every zone in which a card has them.
            AddStatCounters(card);
            if (card.HasLeftGame || !looks.HasType("Creature")) return;
            // A spell belongs to whoever controls it, and a card in any other zone to its owner.
            var whose = card.Zone == ZoneType.Stack ? card.ControllerId : card.OwnerId;
            foreach (var (_, power, toughness) in state.StatsElsewhere.Where(s => s.ControllerId == whose))
            {
                (looks.Power, looks.Toughness) = (Numbers.Add(looks.Power, power), Numbers.Add(looks.Toughness, toughness));
            }
        }

        private static void AddStatCounters(CardInstance card)
        {
            var bonus = card.GetCounters(CounterType.PlusOnePlusOne) - card.GetCounters(CounterType.MinusOneMinusOne);
            var (power, toughness) = card.FindOtherStatCounters();
            card.Effective.Power = Numbers.Limit((long)card.Effective.Power + bonus + power);
            card.Effective.Toughness = Numbers.Limit((long)card.Effective.Toughness + bonus + toughness);
        }

        public static void Recalculate(GameState state) => Recalculate(state, null);

        private static void Recalculate(GameState state, Recorder record)
        {
            var permanents = state.Battlefield.ToList();
            foreach (var card in permanents)
            {
                card.SetEffective(new Characteristics(card.Face), state.Version);
                if (card.Given != null) card.Effective.AddAbilities(card.Given, card.Timestamp);
            }

            var effects = new List<Applied>();
            FindAbilities(state, permanents, effects);
            FindOtherEffects(state, permanents, effects);
            foreach (var card in permanents) AddGrantedKeywords(card);
            void Apply(Layer layer) => LayerSystem.Apply(layer, state, permanents, effects, record);

            Apply(Layer.Types);
            foreach (var card in permanents) card.Effective.DropTypesOfOthers();
            foreach (var card in permanents) card.Effective.AddLandMana();
            Apply(Layer.Colors);
            Apply(Layer.Abilities);
            foreach (var card in permanents) DefineStats(card, state);
            Apply(Layer.SetStats);
            foreach (var card in permanents)
            {
                (card.Effective.BasePower, card.Effective.BaseToughness) = (card.Effective.Power, card.Effective.Toughness);
                AddStatCounters(card);
            }
            foreach (var equipment in permanents.Where(c => c.GetCounters(CounterType.Hone) > 0 && c.Effective.HasType("Equipment")))
            {
                if (equipment.AttachedToId is int id && permanents.FirstOrDefault(c => c.InstanceId == id) is CardInstance host && host.Effective.HasType("Creature")) host.Effective.Power += equipment.GetCounters(CounterType.Hone);
            }
            Apply(Layer.ChangeStats);
            Apply(Layer.SwitchStats);
            Apply(Layer.Restrictions);
        }

        /// <summary>Adds the effects of the static abilities that are there now and were not before.</summary>
        private static void FindAbilities(GameState state, List<CardInstance> permanents, List<Applied> effects)
        {
            var known = effects.Where(e => e.Ability != null).GroupBy(e => (e.Source, e.Ability)).ToDictionary(g => g.Key, g => g.Count());
            var elsewhere = state.LivingPlayers.SelectMany(p => p.Graveyard).Where(c => c.Face.Behavior.Statics.Any(s => s.WorksInGraveyard)).ToList();
            foreach (var source in permanents.Concat(elsewhere).Concat(state.Emblems))
            {
                foreach (var ability in source.Zone == ZoneType.Battlefield ? source.Effective.Statics : source.Face.Behavior.Statics)
                {
                    if (ability.Change == null || ability.WorksInGraveyard != (source.Zone == ZoneType.Graveyard)) continue;
                    // The same ability may be there twice, when two effects give it.
                    if (known.TryGetValue((source, ability), out var count) && count > 0)
                    {
                        known[(source, ability)] = count - 1;
                        continue;
                    }
                    var context = new EffectContext(state, source, source.ControllerId);
                    effects.Add(new Applied
                    {
                        Change = ability.Change,
                        Timestamp = Math.Max(source.Timestamp, source.Effective.GetStaticTimestamp(ability)),
                        Source = source,
                        Ability = ability,
                        Context = context,
                        FindAffected = () => ability.Condition?.IsMet(context) == false ? Enumerable.Empty<CardInstance>() : FindAffected(ability, source, context, permanents)
                    });
                }
            }
        }

        private static void FindOtherEffects(GameState state, List<CardInstance> permanents, List<Applied> effects)
        {
            foreach (var effect in state.ContinuousEffects)
            {
                effects.Add(new Applied
                {
                    Change = effect.Change,
                    Timestamp = effect.Timestamp,
                    Lasting = effect,
                    FindAffected = () => permanents.Where(effect.Affects)
                });
            }
            foreach (var card in permanents)
            {
                foreach (var counter in card.KeywordCounterTimestamps)
                {
                    var change = new Modification { Keywords = new[] { counter.Key } };
                    effects.Add(new Applied { Change = change, Timestamp = counter.Value, Source = card, FindAffected = () => new[] { card } });
                }
            }
        }

        private static IEnumerable<CardInstance> FindAffected(StaticAbility ability, CardInstance source, EffectContext context, List<CardInstance> permanents)
        {
            switch (ability.AppliesTo)
            {
                case TriggerSubject.Source: return new[] { source };
                case TriggerSubject.Attached: return permanents.Where(c => c.InstanceId == source.AttachedToId);
                case TriggerSubject.Matching: return permanents.Where(c => ability.Cards.Matches(c, context));
                default: return Enumerable.Empty<CardInstance>();
            }
        }

        private static bool IsIn(Layer layer, Modification change)
        {
            switch (layer)
            {
                case Layer.Types: return change.ChangesTypes;
                case Layer.Colors: return change.SetColors != null || change.SetsChosenColor;
                case Layer.Abilities: return change.RemovesAbilities || change.Keywords.Any(k => !Keyword.IsRestriction(k)) || change.RemoveKeywords.Count > 0 || change.Abilities != null || change.ActivatedOf != null || change.KeywordsOf != null;
                case Layer.SetStats: return change.SetPower != null || change.SetToughness != null;
                case Layer.ChangeStats: return change.Power != null || change.Toughness != null;
                case Layer.SwitchStats: return change.SwitchesStats;
                default: return change.Goads || change.LifeForMana > 0 || change.Keywords.Any(Keyword.IsRestriction);
            }
        }

        private static void Change(Layer layer, Applied effect, CardInstance card)
        {
            var (looks, change, context) = (card.Effective, effect.Change, effect.Context);
            if (context != null) context.Affected = card;
            switch (layer)
            {
                case Layer.Types:
                    looks.ChangeTypes(change, context?.Source.ChosenType);
                    if (change.TypesOf != null) looks.AddTypes(change.TypesOf(context).ToList());
                    break;
                case Layer.Colors:
                    var colors = !change.SetsChosenColor ? change.SetColors : ManaCost.TryParseColor(context?.Source.ChosenType, out var chosenColor) ? new[] { chosenColor } : null;
                    if (colors != null && change.AddsColors) looks.AddColors(colors);
                    else if (colors != null) looks.SetColors(colors);
                    break;
                case Layer.Abilities:
                    if (change.RemovesAbilities) looks.RemoveAbilities();
                    foreach (var keyword in change.RemoveKeywords) looks.RemoveKeyword(keyword, change.RemovesForGood);
                    foreach (var keyword in change.Keywords.Where(k => !Keyword.IsRestriction(k) && effect.Lasting?.NeverGives(card, k) != true)) looks.AddKeyword(keyword);
                    if (change.Abilities != null) looks.AddAbilities(context?.Source.Give(change.Abilities) ?? change.Abilities, effect.Timestamp);
                    if (change.ActivatedOf != null) foreach (var other in change.ActivatedOf(context).ToList()) looks.AddActivated(other, effect.Timestamp, change.OnlyLoyaltyOf, change.OnceEachOf, change.AlsoTriggeredOf);
                    if (change.KeywordsOf != null) foreach (var keyword in change.KeywordsOf(context).Distinct().ToList()) looks.AddKeyword(keyword);
                    break;
                case Layer.SetStats:
                    if (change.SetPower != null) looks.Power = change.SetPower.Evaluate(context);
                    if (change.SetToughness == null) return;
                    looks.Toughness = change.SetToughness.Evaluate(context);
                    looks.HasUnknownToughness = false;
                    break;
                case Layer.ChangeStats:
                    looks.Power = Numbers.Add(looks.Power, change.Power?.Evaluate(context) ?? 0);
                    looks.Toughness = Numbers.Add(looks.Toughness, change.Toughness?.Evaluate(context) ?? 0);
                    break;
                case Layer.SwitchStats:
                    (looks.Power, looks.Toughness) = (looks.Toughness, looks.Power);
                    break;
                default:
                    foreach (var keyword in change.Keywords.Where(Keyword.IsRestriction)) looks.AddKeyword(keyword);
                    if (change.LifeForMana > 0) looks.ChargeLifeForMana(change.LifeForMana);
                    if (change.Goads && (context?.ControllerId ?? effect.Lasting?.ControllerId) is int goader) looks.AddKeyword(Keyword.GoadedBy + goader);
                    break;
            }
        }

        /// <summary>What an effect in this layer changes, as far as other effects in it could look at that.</summary>
        private static Aspects AspectOf(Layer layer)
        {
            switch (layer)
            {
                case Layer.Types: return Aspects.Types;
                case Layer.Colors: return Aspects.Colors;
                case Layer.Abilities: return Aspects.Abilities;
                case Layer.SetStats:
                case Layer.ChangeStats:
                case Layer.SwitchStats: return Aspects.Stats;
                // Restrictions are kept with the keywords, and one can be about another: "Goaded creatures can't block."
                default: return Aspects.Abilities;
            }
        }

        private static bool TakesAwayAbilities(Layer layer, Modification change) =>
            layer == Layer.Types ? change.SetsLandTypes : layer == Layer.Abilities && change.RemovesAbilities;

        private static void Apply(Layer layer, GameState state, List<CardInstance> permanents, List<Applied> effects, Recorder record)
        {
            var aspect = AspectOf(layer);
            var waiting = new List<Applied>();
            void FindWaiting()
            {
                foreach (var effect in effects.Where(e => e.DoneIn != layer && !waiting.Contains(e) && e.Exists && IsIn(layer, e.Change)))
                {
                    if (!effect.HasStarted) effect.Look();
                    waiting.Add(effect);
                }
                waiting.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
            }

            FindWaiting();
            while (waiting.Count > 0)
            {
                var next = FindNext(layer, aspect, waiting);
                waiting.Remove(next);
                (next.HasStarted, next.DoneIn) = (true, layer);
                foreach (var card in next.Affected)
                {
                    var before = record == null ? null : card.Effective.Copy();
                    Change(layer, next, card);
                    record?.Invoke(card, next.Source, next.Lasting, layer, before);
                }
                if (next.Affected.Count == 0) continue;

                if (TakesAwayAbilities(layer, next.Change)) waiting.RemoveAll(e => !e.Exists);
                if (layer == Layer.Abilities && next.Change.Abilities?.Statics.Count > 0)
                {
                    FindAbilities(state, permanents, effects);
                    FindWaiting();
                }
                foreach (var effect in waiting.Where(e => !e.HasStarted && (e.Reads & aspect) != 0)) effect.IsOutdated = true;
            }
        }

        /// <summary>The oldest effect that does not have to wait for another one. Those that would wait for each other go by their age (613.8b).</summary>
        private static Applied FindNext(Layer layer, Aspects aspect, List<Applied> waiting)
        {
            // What a spell or ability has left behind often depends on nothing. The others only have to look again when it is their turn, because there may be hundreds of these.
            if (waiting[0].HasStarted || (waiting[0].Ability == null && (waiting[0].Reads & aspect) == 0)) return waiting[0];
            foreach (var effect in waiting.Where(e => e.IsOutdated)) effect.Look();
            if (waiting.Count == 1 || !waiting.Any(e => !e.HasStarted && ((e.Reads & aspect) != 0 || waiting.Any(o => TakesAwayAbilities(layer, o.Change) && o.Affected.Contains(e.Source))))) return waiting[0];

            var known = new Dictionary<Applied, List<Applied>>();
            List<Applied> FindNeeded(Applied effect) => known.TryGetValue(effect, out var needed) ? needed
                : known[effect] = waiting.Where(other => other != effect && DependsOn(layer, aspect, effect, other)).ToList();
            HashSet<Applied> FindAllNeeded(Applied effect)
            {
                var all = new HashSet<Applied>();
                var open = new Stack<Applied>(FindNeeded(effect));
                while (open.Count > 0)
                {
                    var one = open.Pop();
                    if (!all.Add(one)) continue;
                    foreach (var more in FindNeeded(one)) open.Push(more);
                }
                return all;
            }
            return waiting.FirstOrDefault(e => FindAllNeeded(e).All(other => other == e || FindAllNeeded(other).Contains(e))) ?? waiting[0];
        }

        /// <summary>Whether applying the other effect first would change that this one exists, or what it applies to (613.8a). It is tried out.</summary>
        private static bool DependsOn(Layer layer, Aspects aspect, Applied effect, Applied other)
        {
            if (effect.HasStarted || other.Affected.Count == 0) return false;
            var mayVanish = effect.Ability != null && TakesAwayAbilities(layer, other.Change) && other.Affected.Contains(effect.Source);
            var mayMove = (effect.Reads & aspect) != 0;
            if (!mayVanish && !mayMove) return false;

            var before = other.Affected.Select(c => c.Effective).ToList();
            foreach (var card in other.Affected) card.SetEffective(card.Effective.Copy(), card.EffectiveVersion);
            foreach (var card in other.Affected) Change(layer, other, card);
            var isDifferent = !effect.Exists || (mayMove && !effect.FindAffected().SequenceEqual(effect.Affected));
            for (var i = 0; i < before.Count; i++) other.Affected[i].SetEffective(before[i], other.Affected[i].EffectiveVersion);
            return isDifferent;
        }

        private static void AddGrantedKeywords(CardInstance card)
        {
            foreach (var granted in card.GrantedKeywords) card.Effective.AddKeyword(granted);
            if (card.HasSuspendHaste) card.Effective.AddKeyword(Keyword.Haste);
        }

        private static void DefineStats(CardInstance card, GameState state)
        {
            var behavior = card.Face.Behavior;
            var looks = card.Effective;
            // Without the ability that says what it is, a star is zero, which is what the face has.
            if (looks.HasLostAbilities) return;
            looks.HasUnknownToughness = card.Face.HasVariableToughness && behavior.Toughness == null;
            if (behavior.Power == null && behavior.Toughness == null) return;
            var context = new EffectContext(state, card, card.ControllerId);
            if (behavior.Power != null) looks.Power = behavior.Power.Evaluate(context);
            if (behavior.Toughness != null) looks.Toughness = behavior.Toughness.Evaluate(context);
        }
    }

    /// <summary>One step of <see cref="LayerSystem.Explain"/>.</summary>
    internal sealed class AppliedChange
    {
        public AppliedChange(CardInstance source, ContinuousEffect effect, Characteristics before, Characteristics after, bool setsStats)
        {
            Source = source;
            Effect = effect;
            Before = before;
            After = after;
            SetsStats = setsStats;
        }

        /// <summary>The card with the static ability, or the permanent itself for a counter such as flying.</summary>
        public CardInstance Source { get; }

        /// <summary>For what a spell or ability has left behind, with its duration and <see cref="ContinuousEffect.SourceCardId"/>. Otherwise null.</summary>
        public ContinuousEffect Effect { get; }
        public Characteristics Before { get; }
        public Characteristics After { get; }

        /// <summary>Whether this says what the base power and toughness are ("is 6/6"), and does not add to them ("gets +5/+5").</summary>
        public bool SetsStats { get; }
    }
}
