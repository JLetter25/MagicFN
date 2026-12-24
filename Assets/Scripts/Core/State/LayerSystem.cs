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
    /// its face, there are no text-changing effects, and effects in the same layer never depend on each other.
    /// </remarks>
    internal static class LayerSystem
    {
        private enum Layer { Types, Colors, Abilities, SetStats, ChangeStats }

        /// <summary>One effect during the calculation, with the permanents it turned out to affect.</summary>
        private sealed class Applied
        {
            public Modification Change;
            public int Timestamp;
            public CardInstance Source;
            public EffectContext Context;
            public Func<IEnumerable<CardInstance>> FindAffected;
            public List<CardInstance> Affected;
        }

        /// <summary>
        /// A card outside the battlefield. Only two things work there: abilities that define its own power and
        /// toughness, and effects such as "creature cards you own that aren't on the battlefield are Elves".
        /// </summary>
        public static void CalculateAlone(CardInstance card, GameState state)
        {
            var looks = new Characteristics(card.Face);
            card.SetEffective(looks, state.Version);
            if (looks.HasType("Creature") && !card.HasLeftGame)
            {
                foreach (var (source, change) in state.TypeChangesInAllZones.Where(c => c.Source.ControllerId == card.ControllerId)) looks.ChangeTypes(change, source.ChosenType);
            }
            DefineStats(card, state);
        }

        public static void Recalculate(GameState state)
        {
            var permanents = state.Battlefield.ToList();
            foreach (var card in permanents) card.SetEffective(new Characteristics(card.Face), state.Version);

            var effects = FindEffects(state, permanents);
            foreach (var card in permanents) AddCounterKeywords(card);
            Apply(Layer.Types, effects, c => c.ChangesTypes, (card, change, context) => card.ChangeTypes(change, context?.Source.ChosenType));
            Apply(Layer.Colors, effects, c => c.SetColors != null, (card, change, _) => card.SetColors(change.SetColors));
            Apply(Layer.Abilities, effects, c => c.RemovesAbilities || c.Keywords.Count > 0 || c.Abilities != null, (card, change, _) =>
            {
                if (change.RemovesAbilities) card.RemoveAbilities();
                foreach (var keyword in change.Keywords) card.AddKeyword(keyword);
                if (change.Abilities != null) card.AddAbilities(change.Abilities);
            });

            foreach (var card in permanents) DefineStats(card, state);
            Apply(Layer.SetStats, effects, c => c.SetPower != null || c.SetToughness != null, (card, change, context) =>
            {
                if (change.SetPower != null) card.Power = change.SetPower.Evaluate(context);
                if (change.SetToughness == null) return;
                card.Toughness = change.SetToughness.Evaluate(context);
                card.HasUnknownToughness = false;
            });
            foreach (var card in permanents)
            {
                var bonus = card.GetCounters(CounterType.PlusOnePlusOne) - card.GetCounters(CounterType.MinusOneMinusOne);
                card.Effective.Power += bonus;
                card.Effective.Toughness += bonus;
            }
            Apply(Layer.ChangeStats, effects, c => c.Power != null || c.Toughness != null, (card, change, context) =>
            {
                card.Power += change.Power?.Evaluate(context) ?? 0;
                card.Toughness += change.Toughness?.Evaluate(context) ?? 0;
            });
        }

        private static List<Applied> FindEffects(GameState state, List<CardInstance> permanents)
        {
            var effects = new List<Applied>();
            var elsewhere = state.LivingPlayers.SelectMany(p => p.Graveyard).Where(c => c.Face.Behavior.Statics.Any(s => s.WorksInGraveyard)).ToList();
            foreach (var source in permanents.Concat(elsewhere).Concat(state.Emblems))
            {
                foreach (var ability in source.Zone == ZoneType.Battlefield ? source.Effective.Statics : source.Face.Behavior.Statics)
                {
                    if (ability.Change == null || ability.WorksInGraveyard != (source.Zone == ZoneType.Graveyard)) continue;
                    var context = new EffectContext(state, source, source.ControllerId);
                    effects.Add(new Applied
                    {
                        Change = ability.Change,
                        Timestamp = source.Timestamp,
                        Source = source,
                        Context = context,
                        FindAffected = () => ability.Condition?.IsMet(context) == false ? Enumerable.Empty<CardInstance>() : FindAffected(ability, source, context, permanents)
                    });
                }
            }
            foreach (var effect in state.ContinuousEffects)
            {
                effects.Add(new Applied
                {
                    Change = effect.Change,
                    Timestamp = effect.Timestamp,
                    FindAffected = () => permanents.Where(effect.Affects)
                });
            }
            return effects.OrderBy(e => e.Timestamp).ToList();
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

        private static void Apply(Layer layer, List<Applied> effects, Func<Modification, bool> isInLayer,
            Action<Characteristics, Modification, EffectContext> change)
        {
            foreach (var effect in effects)
            {
                if (!isInLayer(effect.Change)) continue;
                if (effect.Affected == null)
                {
                    // An ability that has been removed no longer starts to apply, but one that already did goes on.
                    if (layer >= Layer.Abilities && effect.Source?.Zone == ZoneType.Battlefield && effect.Source.Effective.HasLostAbilities) continue;
                    effect.Affected = effect.FindAffected().ToList();
                }
                foreach (var card in effect.Affected) change(card.Effective, effect.Change, effect.Context);
            }
        }

        private static void AddCounterKeywords(CardInstance card)
        {
            foreach (var granted in card.GrantedKeywords) card.Effective.AddKeyword(granted);
            foreach (var counter in card.Counters.Keys.Where(type => Keyword.Simple.Any(k => Keyword.Is(k, type)))) card.Effective.AddKeyword(counter);
        }

        private static void DefineStats(CardInstance card, GameState state)
        {
            var behavior = card.Face.Behavior;
            var looks = card.Effective;
            looks.HasUnknownToughness = card.Face.HasVariableToughness && behavior.Toughness == null;
            if (behavior.Power == null && behavior.Toughness == null) return;
            var context = new EffectContext(state, card, card.ControllerId);
            if (behavior.Power != null) looks.Power = behavior.Power.Evaluate(context);
            if (behavior.Toughness != null) looks.Toughness = behavior.Toughness.Evaluate(context);
        }
    }
}
