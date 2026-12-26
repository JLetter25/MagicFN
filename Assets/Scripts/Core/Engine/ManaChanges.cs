using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>One mana that another card adds when a permanent is tapped for mana.</summary>
    internal sealed class AddedMana
    {
        public AddedMana(CardInstance source, IReadOnlyList<ManaType> types)
        {
            Source = source;
            Types = types;
        }

        /// <summary>The card that adds it. It makes this mana, so a limit on the mana of the tapped permanent does not count for it.</summary>
        public CardInstance Source { get; }

        /// <summary>Several when the player chooses one of them.</summary>
        public IReadOnlyList<ManaType> Types { get; }

        public bool IsOpen => Types.Count > 1;
        public bool IsSnow => Source.Effective.HasType("Snow");

        public ManaUnit As(ManaType type) => new ManaUnit(type, IsSnow, from: Source);
    }

    /// <summary>All that comes from using one mana ability.</summary>
    internal sealed class ManaYield
    {
        public ManaYield(IReadOnlyList<ManaUnit> own, IReadOnlyList<AddedMana> added = null)
        {
            Own = own;
            Added = added ?? Array.Empty<AddedMana>();
        }

        /// <summary>What the permanent itself makes.</summary>
        public IReadOnlyList<ManaUnit> Own { get; }

        /// <summary>What other cards add to it. They do not add anything to what other cards add.</summary>
        public IReadOnlyList<AddedMana> Added { get; }

        public int Count => Own.Count + Added.Count;
    }

    /// <summary>
    /// What other cards do to the mana of a permanent that is tapped for it (106.12). They are found before it is tapped or
    /// sacrificed, because they ask what it is then, and are applied once it is certain which mana it makes.
    /// </summary>
    internal sealed class ManaChanges
    {
        private static readonly ManaType[] AllColors = { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };

        /// <summary>So often the mana of one permanent can be repeated. Many copies of Nyxbloom Ancient would make more than fits into the memory.</summary>
        private const int MostMana = 10_000;

        private readonly List<(ManaType Type, int Least)> _onlyOne = new List<(ManaType, int)>();
        private readonly List<(CardInstance Source, RuleChange Rule, int Number)> _extra = new List<(CardInstance, RuleChange, int)>();
        private readonly CardInstance _card;

        private ManaChanges(CardInstance card)
        {
            _card = card;
        }

        /// <param name="state">The game.</param>
        /// <param name="player">Who uses the mana ability.</param>
        /// <param name="card">The permanent.</param>
        /// <param name="isTapped">Whether {T} is in the cost. Without it only few cards care.</param>
        /// <param name="leaving">What is sacrificed for it, or null. It is gone by the time the mana is made.</param>
        public static ManaChanges Find(GameState state, PlayerState player, CardInstance card, bool isTapped, CardInstance leaving = null)
        {
            var changes = new ManaChanges(card);
            if (isTapped && card.Effective.HasType("Land")) changes._onlyOne.AddRange(state.FindRules(RuleType.LandsProduceOnly).Where(r => r.Source != leaving).Select(r => (r.Ability.Rule.OnlyFor.Value, r.Ability.Rule.Number)));
            foreach (var active in state.FindRules(RuleType.ExtraMana, player))
            {
                var rule = active.Ability.Rule;
                if (active.Source == leaving || (!isTapped && !rule.CountsUntapped) || !active.Fits(rule.Cards, card)) continue;
                var number = rule.Amount?.Evaluate(new EffectContext(state, active.Source, active.ControllerId)) ?? 1;
                // All but "it produces twice as much" are abilities that trigger, so Roaming Throne can make them do it again.
                for (var i = rule.Times > 1 ? 0 : CountMoreTriggers(state, active.Source); i >= 0; i--) changes._extra.Add((active.Source, rule, number));
            }
            return changes;
        }

        private static int CountMoreTriggers(GameState state, CardInstance source) => source.Zone != ZoneType.Battlefield ? 0
            : state.FindStatics(s => s.Replacement?.Type == ReplacementType.TriggersAgain && s.Replacement.Cause == null).Count(s => RuleChange.IsAbout(s.Ability.Replacement.Player, s.ControllerId, source.ControllerId) &&
                s.Ability.Replacement.Cards?.Matches(source, new EffectContext(state, s.Source, s.ControllerId)) != false);

        /// <summary>Whether anything changes at all.</summary>
        public bool IsAny => _onlyOne.Count + _extra.Count > 0;

        /// <summary>The damage that comes with the added mana, and what deals it.</summary>
        public IEnumerable<(CardInstance Source, int Amount)> Damage => _extra.Where(e => e.Rule.DamageWithMana > 0).Select(e => (e.Rule.IsDamageOfTapped ? _card : e.Source, e.Rule.DamageWithMana));

        public ManaYield Apply(IReadOnlyList<ManaUnit> mana)
        {
            if (mana.Count == 0 || (_onlyOne.Count == 0 && _extra.Count == 0)) return new ManaYield(mana);
            var (times, other) = FindMostMana(mana.Count, _extra.Select(e => e.Rule.Times).Where(t => t > 1).ToList(), _onlyOne);
            if (other is ManaType only) mana = new[] { mana[0].As(only) };
            if (times > 1) mana = Enumerable.Repeat(mana, times).SelectMany(m => m).ToList();

            var types = mana.Select(u => u.Type).Distinct().ToArray();
            var added = new List<AddedMana>();
            foreach (var (source, rule, number) in _extra)
            {
                var chosen = ManaCost.TryParseColor(source.ChosenType, out var color) ? new[] { color } : Array.Empty<ManaType>();
                if ((rule.OnlyFor is ManaType needed && !types.Contains(needed)) || (rule.OnlyForChosenColor && !types.Intersect(chosen).Any())) continue;
                if (rule.AddsMana != null) added.AddRange(Enumerable.Repeat(rule.AddsMana, Math.Max(0, number)).SelectMany(m => m).Select(type => new AddedMana(source, new[] { type })));
                if (rule.AddsSameMana) added.Add(new AddedMana(source, types));
                if (rule.AddsAnyColor) added.Add(new AddedMana(source, AllColors));
                if (rule.AddsChosenColor && chosen.Length > 0) added.Add(new AddedMana(source, chosen));
            }
            return new ManaYield(mana, added);
        }

        /// <summary>
        /// "It produces twice as much of that mana instead" and "it produces {C} instead of any other type and amount". Whoever taps the permanent
        /// chooses the order (616.1). That is not asked, because more mana is better, but nothing can be left out: a land that makes only one
        /// mana makes two because of Mana Reflection, and then Damping Sphere turns them into one.
        /// </summary>
        /// <param name="count">How much mana it is without all of that.</param>
        /// <param name="factors">2 for "twice as much".</param>
        /// <param name="onlyOne">The type of the one mana that is left, and how much it takes for that.</param>
        /// <returns>How often to repeat the mana, or else the one mana of the type that takes its place.</returns>
        private static (int Times, ManaType? Only) FindMostMana(int count, IReadOnlyList<int> factors, IReadOnlyList<(ManaType Type, int Least)> onlyOne)
        {
            // With more than a few, all the orders would take too long.
            if (onlyOne.Count == 0 || factors.Count + onlyOne.Count > 7) return (factors.Aggregate(1, (product, factor) => Math.Min(MostMana, product * factor)), onlyOne.Count == 0 ? (ManaType?)null : onlyOne[0].Type);
            return Try(1, null, factors, onlyOne);

            (int, ManaType?) Try(int times, ManaType? only, IReadOnlyList<int> more, IReadOnlyList<(ManaType Type, int Least)> less)
            {
                var amount = times * (only == null ? count : 1);
                var ways = more.Distinct().Select(f => Try(times * f, only, Without(more, f), less))
                    .Concat(less.Distinct().Where(o => amount >= o.Least).Select(o => Try(1, o.Type, more, Without(less, o)))).ToList();
                return ways.Count == 0 ? (times, only) : ways.OrderByDescending(w => w.Item1 * (w.Item2 == null ? count : 1)).ThenBy(w => w.Item2 == ManaType.C).First();
            }

            static IReadOnlyList<T> Without<T>(IReadOnlyList<T> all, T one)
            {
                var rest = all.ToList();
                rest.Remove(one);
                return rest;
            }
        }
    }
}
