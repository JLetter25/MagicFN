using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Works out which permanents to tap for a cost, so that players do not have to tap them one by one.
    /// </summary>
    /// <remarks>
    /// <see cref="ManaUses"/> finds what there is to pay with, and <see cref="ManaSearch"/> the best way to do it. This class knows what a player would rather keep.
    /// </remarks>
    internal sealed class ManaPlanner
    {
        // What it means to a player to use a card. Each of these counts more than any number of the ones after it.
        private const long Lost = 10_000_000_000;
        private const long Life = 10_000_000;
        private const long Wish = 1_000_000;
        private const long Later = 500_000;
        private const long Creature = 100_000;
        private const long Mana = 1_000;
        private const long Color = 20;

        /// <summary>For helpers that the player has chosen: as many of them are used as the cost can take.</summary>
        private const long Chosen = -1_000 * Lost;

        private readonly GameState _state;
        private readonly PlayerState _player;

        private readonly RestOfCost _rest;

        /// <summary>The life that is left once the rest of the cost has been paid.</summary>
        private readonly int _life;

        /// <summary>See <see cref="ManaUses.FindSupplies"/>. The first is what there usually is.</summary>
        private readonly IReadOnlyList<ManaSupply> _supplies;
        private readonly bool _isChosen;
        private readonly int _mostTapped;

        /// <summary>How many cards can make mana of each type.</summary>
        private readonly Dictionary<ManaType, int> _colorCounts;

        /// <param name="state">The game.</param>
        /// <param name="player">Who pays.</param>
        /// <param name="mayUse">Which cards and mana abilities may be used. The others may be needed for the rest of the cost.</param>
        /// <param name="helpers">What could be tapped or exiled for convoke, improvise and delve.</param>
        /// <param name="isChosen">Whether the player has chosen these helpers. Otherwise lands come first.</param>
        /// <param name="mostTapped">How many of the helpers can be tapped at most, or null without a limit.</param>
        /// <param name="rest">What the cost takes besides mana.</param>
        /// <param name="begun">The card whose ability is paid for, or null.</param>
        /// <param name="isByHand">Whether to count what the player could do by hand. Then it can only tell what is possible, and there is no plan.</param>
        public ManaPlanner(GameState state, PlayerState player, Func<CardUse, bool> mayUse, IReadOnlyList<(CardInstance Card, ManaOption Option)> helpers, bool isChosen, int? mostTapped, RestOfCost rest, CardInstance begun, bool isByHand)
        {
            _state = state;
            _player = player;
            _rest = rest;
            _life = player.Life - state.CountLostLife(player, null, rest.Life);
            _isChosen = isChosen && helpers.Count > 0;
            _mostTapped = mostTapped ?? int.MaxValue;
            // A creature can be tapped for mana or for convoke, but not for both.
            _supplies = ManaUses.FindSupplies(state, player, begun, isByHand).Select(s => (helpers.Count > 0 ? s.With(helpers.Select(h => CreateHelp(h.Card, h.Option))) : s).Only(mayUse)).ToList();
            _colorCounts = _supplies[0].Sources.SelectMany(s => s.Uses.SelectMany(u => u.Mana).SelectMany(m => m.Types).Distinct()).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        }

        private CardUse CreateHelp(CardInstance card, ManaOption option) =>
            new CardUse(card, option, ManaUses.FindOwnMana(_state, _player, card, option).Select(u => new ComingMana(u, new[] { u.Type }, option.Help != Keyword.Delve)).ToList());

        /// <summary>The most mana the player could have now. No cost above this can be paid.</summary>
        public static int CountAvailable(GameState state, PlayerState player, bool isByHand = false) => ManaUses.FindSupplies(state, player, null, isByHand).Max(s => s.Most);

        /// <summary>Whether there is a way to pay this.</summary>
        /// <param name="cost">The mana cost.</param>
        /// <param name="terms">What changes the cost, and what the mana is for.</param>
        public bool CanPay(ManaCost cost, PaymentTerms terms) => _supplies.Any(s => new ManaSearch(s, cost, terms, FindSpareLife(terms), _mostTapped, rest: _rest).IsPossible());

        /// <summary>How much life the player can lose for mana without dying.</summary>
        private int FindSpareLife(PaymentTerms terms) => _life - FindLifeFor(terms) - 1;

        /// <summary>The life that is paid for some of the mana.</summary>
        private int FindLifeFor(PaymentTerms terms) => _state.CountLostLife(_player, null, terms.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol);

        /// <summary>
        /// Finds the best way to pay. It loses as little as possible, then it uses the mana that the spell does more for, and of all such ways it
        /// leaves enough for as many of the other costs as it can.
        /// </summary>
        /// <param name="cost">The mana cost.</param>
        /// <param name="terms">What changes the cost, and what the mana is for.</param>
        /// <param name="others">What else the player might want to pay afterwards, one of them or the other. Null for nothing.</param>
        /// <returns>Null when nothing is enough.</returns>
        public ManaPlan FindPlan(ManaCost cost, PaymentTerms terms, IEnumerable<(ManaCost Cost, PaymentTerms Terms)> others = null)
        {
            // What is left for them. Permanents that leave for this cost are not there any more.
            var supply = _supplies[0].Only(use => use.Option.Help == null && !_rest.Leaving.Contains(use.Card));
            var possible = (others ?? Enumerable.Empty<(ManaCost Cost, PaymentTerms Terms)>()).Where(o => new ManaSearch(supply, o.Cost, o.Terms, FindSpareLife(o.Terms)).IsPossible()).ToList();
            var colors = possible.SelectMany(o => o.Cost.Colors).GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());

            // What the player has already made is used first, and then nothing else is tapped.
            var mayTap = _isChosen || !cost.TryPay(_player.ManaPool, terms, out _);
            var spareLife = FindSpareLife(terms);
            ManaPlan Find((ManaCost Cost, PaymentTerms Terms)? later) => _supplies.Select(s => new ManaSearch(s, cost, terms, later == null ? spareLife : spareLife - FindLifeFor(later.Value.Terms), _mostTapped, later, mayTap, true, _rest).FindBest((source, use) => Weigh(source, use, terms, colors), Wish))
                .Where(p => p != null).OrderBy(p => p.Weight).FirstOrDefault();

            var first = Find(null);
            if (first == null) return null;
            List<(ManaCost, PaymentTerms)> FindKept(ManaPlan plan)
            {
                var (rest, life) = (supply.After(plan), spareLife - plan.Uses.Sum(u => u.Use.Life));
                return possible.Where(o => new ManaSearch(rest, o.Cost, o.Terms, life - FindLifeFor(o.Terms)).IsPossible()).ToList();
            }

            var (best, kept) = (first, FindKept(first));
            foreach (var other in possible)
            {
                if (kept.Count == possible.Count) break;
                if (kept.Contains(other) || !(Find(other) is ManaPlan plan) || FindLoss(plan) > FindLoss(first) || terms.CountGranted(plan.Payment) < terms.CountGranted(first.Payment)) continue;
                var now = FindKept(plan);
                if (now.Count > kept.Count) (best, kept) = (plan, now);
            }

            // Of all the mana that is there in the end, what is good for the least is spent, unless that would spoil something.
            var usual = best.PayingFor(cost, terms, _player.ManaPool);
            return usual != null && terms.CountGranted(usual.Payment) >= terms.CountGranted(best.Payment) && FindKept(usual).Count >= kept.Count ? usual : best;
        }

        /// <summary>What does not come back: life, and what is used up. The game never gives up more of that for a card that the player may not even want to cast.</summary>
        private long FindLoss(ManaPlan plan) => plan.Uses.Sum(u => FindLoss(u.Use));

        private long FindLoss(CardUse use)
        {
            var loss = use.Life * Life;
            if (use.Option.Help != null || (IsLeaving(use) && !use.IsWatched)) return loss;
            // A land is worth the most, and an artifact that stays tapped more than a Treasure. A counter less than either, unless it is the last one.
            if (use.Leaves) loss += use.Card.Effective.HasType("Land") ? 3 * Lost : Lost;
            else if (use.Option.Extra != null) loss += Lost / 2;
            if (use.IsWatched) loss += Lost * 9 / 10;
            // Radiation takes life and cards later. Life for opponents is not as bad as losing some.
            if (use.Option.After is AddPlayerCounters) loss += 2 * Life;
            else if (use.Option.After is GainLife) loss += Life / 2;
            return use.Option.TapsSource && use.Card.HasKeyword(Keyword.DoesNotUntap) ? loss + Lost * 3 / 2 : loss;
        }

        /// <summary>The permanent leaves for the rest of the cost anyway, as when Llanowar Elves are tapped for mana and then sacrificed.</summary>
        private bool IsLeaving(CardUse use) => use.Option.TakesCard && _rest.Leaving.Contains(use.Card);

        /// <summary>What it means to the player to use a card for its mana now.</summary>
        /// <param name="source">The card.</param>
        /// <param name="use">What it is used for.</param>
        /// <param name="terms">What the mana is for.</param>
        /// <param name="colors">How many other cards need each color.</param>
        private long Weigh(ManaSource source, CardUse use, PaymentTerms terms, Dictionary<ManaType, int> colors)
        {
            if (use.Option.Help != null) return _isChosen ? Chosen : Creature;
            var weight = FindLoss(use);
            if (IsLeaving(use)) return weight + 1;
            // It could attack or block.
            if (use.Card.IsCreature && use.Option.TakesCard) weight += Creature;
            // It does something else besides, or it could make more later in the turn, as Vivi Ornitier does. The player may want to wait with that.
            if (use.Option.DoesMore || (use.Option.OnceFor != null && use.Option.CountOf != null)) weight += Later;

            // What it could be used for instead. Mana that does something for the spell is used first, and then what is not good for everything.
            var limits = source.Uses.SelectMany(u => u.Mana).Select(m => m.As(m.Types[0]).Restriction).ToList();
            var doesMore = use.Mana.Any(m => DoesMore(m, terms));
            weight += Math.Max(1, source.Gain) * (doesMore ? Mana / 10 : limits.All(l => l?.IsLimit == true) ? Mana / 2 : Mana);
            var types = source.Uses.SelectMany(u => u.Mana).SelectMany(m => m.Types).Distinct().ToList();
            weight += types.Where(t => t != ManaType.C).Sum(t => Color + (colors.TryGetValue(t, out var count) ? 5 * Color * Math.Min(count, 4) : 0));
            // It has an ability that needs it untapped, or its mana would do more for another spell.
            if ((use.Option.TakesCard && HasOtherUse(source.Card)) || (!doesMore && limits.Any(l => l?.IsLimit == false))) weight += Color / 2;
            if (source.Uses.Any(u => u.Mana.Any(m => m.As(m.Types[0]).IsSnow))) weight += terms.PrefersSnow ? -Mana / 2 : Color / 2;
            // Of the colors, the one there is most of. Everything weighs something, so that nothing is tapped for nothing.
            return Math.Max(1, weight - types.Select(t => _colorCounts.TryGetValue(t, out var cards) ? Math.Min(9, cards) : 0).DefaultIfEmpty(0).Max());
        }

        /// <summary>Whether the mana does something for the spell that it pays for, as that of Cavern of Souls does.</summary>
        private bool DoesMore(ComingMana mana, PaymentTerms terms)
        {
            var unit = mana.As(mana.Types[0]);
            if (!(unit.Restriction is ManaRestriction limit) || terms.Purpose?.Spell == null || !terms.Accepts(unit)) return false;
            bool Fits(CardFilter spells) => spells == null || terms.Purpose.IsSpellThat(spells, new EffectContext(_state, unit.From, _player.PlayerId));
            return limit.MakesUncounterable || (limit.Gift != null && Fits(limit.Gift.Spells)) || (limit.WhenSpent != null && Fits(limit.WhenSpent.Value.Spells));
        }

        /// <summary>Whether it has an ability for which it has to stay untapped, or a land one that can turn it into a creature.</summary>
        private static bool HasOtherUse(CardInstance card) => card.Effective.Activated.Any(a => !a.IsNoAbility && !a.IsManaAbility && a.Zone == ZoneType.Battlefield && (a.Cost.TapsSource || card.Effective.HasType("Land")));
    }
}
