using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>Finds everything that a player could make mana with now, and what each of it brings and costs.</summary>
    /// <remarks>
    /// The automatic payment uses only abilities that ask the player for nothing: no other card is sacrificed or discarded for them. A permanent can be
    /// tapped or sacrificed once. Besides that it can do what works once each turn, give up one counter after the other, or change mana into other mana.
    /// What players do by hand is in ManaUses.ByHand.cs.
    /// </remarks>
    internal sealed partial class ManaUses
    {
        /// <summary>So many cards at most are sacrificed for the price of an ability that counts them.</summary>
        private const int MostLeavingFirst = 2;

        /// <summary>For so much mana at most, every combination of types is tried when other cards add something to it. With five colors those are 126.</summary>
        private const int MostChosen = 5;

        /// <summary>So many counters of one permanent at most are looked at one by one.</summary>
        private const int MostCounters = 100;

        /// <summary>So often at most something is used that nothing limits but its price, such as Energy Refractor.</summary>
        private const int MostTimes = 10;

        private readonly GameState _state;
        private readonly PlayerState _player;
        private readonly CardInstance _begun;

        /// <summary>The abilities that trigger when something is tapped, such as those of City of Brass and Manabarbs. The mana that some add is no part of this.</summary>
        private readonly List<(CardInstance Source, TriggeredAbility Ability)> _watchers;

        private ManaUses(GameState state, PlayerState player, CardInstance begun)
        {
            _state = state;
            _player = player;
            _begun = begun;
            _watchers = state.Battlefield.SelectMany(c => c.Effective.Triggers.Where(t => t.When.Type == TriggerType.BecomesTapped || t.When.Type == TriggerType.TapsForMana).Select(t => (c, t))).ToList();
        }

        /// <summary>
        /// All that the player could make mana with now, and what is in the pool. The first is what there usually is. The others are for abilities
        /// that depend on what is used first. Each of them is what there is if that is one certain card, or two.
        /// </summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Whose mana it is.</param>
        /// <param name="begun">The card whose ability is paid for, or null.</param>
        /// <param name="isByHand">Whether to count what the player could do by hand, too. That is only good for finding out what is possible.</param>
        public static IReadOnlyList<ManaSupply> FindSupplies(GameState state, PlayerState player, CardInstance begun = null, bool isByHand = false)
        {
            var isFirstCheaper = Announcement.IsFirstCheaper(state, player, begun);
            // What is needed for something else that is being paid cannot be used.
            return state.Recall((typeof(ManaSupply), player.PlayerId, isFirstCheaper, isByHand, state.Paying), () => isByHand ? AddByHand(state, player, FindSupplies(state, player, begun), begun)
                : new ManaUses(state, player, begun).FindSupplies(isFirstCheaper));
        }

        private IReadOnlyList<ManaSupply> FindSupplies(bool isFirstCheaper)
        {
            var supply = new ManaSupply(_player.ManaPool.Units, _player.GetCounters(CounterType.Energy), _player.Battlefield.SelectMany(Find));
            var supplies = FindWithoutLeaving(supply) ?? new[] { supply };
            return isFirstCheaper ? supplies.Concat(FindWithDiscount(supplies[0])).ToList() : supplies;
        }

        /// <summary>
        /// "The first activated ability of an artifact you activate each turn costs {2} less to activate." Only one card gets that, and has to be
        /// used first. It is not counted on if there is still something to pay then.
        /// </summary>
        private IEnumerable<ManaSupply> FindWithDiscount(ManaSupply supply)
        {
            // Of what a card can do several times, it does not matter which one is the first.
            foreach (var source in supply.Sources.Where(s => s.Uses[0].Part.Number <= 1))
            {
                var first = source.Uses.Where(u => u.Price?.Count > 0).Select(u => u.AsFirst(Announcement.ForMana(_state, _player, u.Card, u.Option, _begun).FindPrices().First())).Where(u => u.Price.Count == 0).ToList();
                if (first.Count > 0) yield return supply.Only(u => !source.IsFor(u)).With(first);
            }
        }

        /// <summary>
        /// An ability can count what is sacrificed for its own price: with Urborg, Cabal Coffers makes one mana less if Crystal Vein was sacrificed
        /// for the {2}. So usually such a card comes after everything with a price, and only in the other supplies it comes first.
        /// </summary>
        /// <returns>Null when no ability depends on that.</returns>
        private IReadOnlyList<ManaSupply> FindWithoutLeaving(ManaSupply supply)
        {
            var counting = supply.Sources.Where(s => s.Uses.Any(u => u.Price?.Count > 0 && u.Option.DependsOnGame)).ToList();
            // Those that look the same count the same, such as many Treasures.
            var leaving = counting.Count == 0 ? new List<List<ManaSource>>() : supply.Sources.Where(s => s.Uses.Any(u => u.Leaves)).GroupBy(s => (s.Card.Name, s.Card.IsToken, string.Join(" ", s.Card.Effective.Types))).Select(g => g.ToList()).ToList();
            List<CardUse> FindWithout(IReadOnlyList<ManaSource> gone) => _state.WithoutPermanents(gone.Select(s => s.Card).ToList(), () => counting.Select(s => s.Card).Distinct().Where(c => !gone.Any(s => s.Card == c)).SelectMany(Find).ToList());
            leaving.RemoveAll(g => FindWithout(g.Take(1).ToList()) is var after && counting.All(s => s.Card == g[0].Card || (after.Where(s.IsFor).ToList() is var now && now.Count == s.Uses.Count && now.Zip(s.Uses, (a, b) => a.IsAsGoodAs(b)).All(same => same))));
            if (leaving.Count == 0) return null;

            var usual = supply.Only(u => !leaving.Any(g => g.Any(s => s.IsFor(u)))).With(leaving.SelectMany(g => g).SelectMany(s => s.Uses).Select(u => u.Leaves ? u.AsLast() : u));
            var supplies = new List<ManaSupply> { usual };
            Add(new List<ManaSource>(), 0);
            return supplies;

            void Add(List<ManaSource> gone, int group)
            {
                for (var i = group; i < leaving.Count; i++)
                {
                    if (!(leaving[i].FirstOrDefault(s => !gone.Contains(s)) is ManaSource next)) continue;
                    var first = gone.Append(next).ToList();
                    supplies.Add(usual.Only(u => !first.Concat(counting).Any(s => s.Card == u.Card)).With(first.SelectMany(s => s.Uses).Where(u => u.Leaves).Concat(FindWithout(first))));
                    if (first.Count < MostLeavingFirst) Add(first, i);
                }
            }
        }

        private IEnumerable<CardUse> Find(CardInstance card)
        {
            var options = card.Effective.ManaOptions.Where(option => IsAutomatic(card, option) && ActionRules.GetManaError(_state, _player, card, option, ignoresMana: true) == null).ToList();
            var whenTapped = options.Any(o => o.TapsSource) ? FindWatchers(card) : default;
            return options.SelectMany(option => option.TakesCard ? Find(card, option, option.TapsSource ? whenTapped : default) : FindParts(card, option).SelectMany(part => Find(card, option, default, part)));
        }

        /// <summary>Whether the game uses a mana ability by itself. It leaves to the player what other cards are given up for, and what works from the hand.</summary>
        internal static bool IsAutomatic(CardInstance card, ManaOption option) =>
            option.Sacrifice == null && !option.IsForAnother && option.Zone == ZoneType.Battlefield && option.Extra?.TakesOnlyCounters != false && (option.TakesCard || FindParts(card, option).Any());

        /// <summary>
        /// What a mana ability uses up for which the card is neither tapped nor sacrificed: that it works once each turn, one counter after the
        /// other, or nothing but its price. There is nothing for what only the player can decide, such as to give up +1/+1 counters.
        /// </summary>
        private static IEnumerable<(string What, int Number)> FindParts(CardInstance card, ManaOption option)
        {
            var counter = option.Extra?.RemovesCounterType;
            if (counter == CounterType.PlusOnePlusOne) return Enumerable.Empty<(string, int)>();
            if (option.OnceFor != null) return new[] { (option.OnceFor, 1) };
            if (counter != null) return Enumerable.Range(1, Math.Min(MostCounters, card.GetCounters(counter) / option.Extra.RemovesCounterCount)).Select(n => (counter, n));
            return option.Extra == null && option.Cost != null ? Enumerable.Range(1, MostTimes).Select(n => (option.Cost.Text, n)) : Enumerable.Empty<(string, int)>();
        }

        /// <summary>One mana ability as it is now. If some of its price can be paid with life, there is one use for each way to pay.</summary>
        /// <param name="card">The card.</param>
        /// <param name="option">The mana ability.</param>
        /// <param name="whenTapped">What happens because it is tapped. See <see cref="FindWatchers"/>.</param>
        /// <param name="part">See <see cref="CardUse.Part"/>.</param>
        /// <param name="sacrificed">What the player sacrifices for it, or null.</param>
        private IEnumerable<CardUse> Find(CardInstance card, ManaOption option, (int Damage, bool IsWatched) whenTapped, (string, int) part = default, CardInstance sacrificed = null)
        {
            var changes = FindChanges(_state, _player, card, option, sacrificed);
            var own = FindOwnMana(_state, _player, card, option, sacrificed);
            if (own.Count == 0) yield break;
            var ways = option.AnyCombinationOf == null ? new[] { (Mana: Find(changes.Apply(own)), Chosen: Array.Empty<ManaType>()) }
                : !changes.IsAny || own.Count > MostChosen ? new[] { (own.Select(u => new ComingMana(u, option.AnyCombinationOf)).ToList(), Array.Empty<ManaType>()) }
                // What other cards add can depend on the types that the player chooses, so then there is one way for every choice.
                : ManaOption.FindCombinations(option.AnyCombinationOf, own.Count).Select(types => (Find(changes.Apply(own.Zip(types, (unit, type) => unit.As(type)).ToList())), types));

            var after = option.After is LoseLife loses ? loses.CountForPlayer(new EffectContext(_state, card, _player.PlayerId), _player.PlayerId) : 0;
            var life = Lose(null, option.LifeCost + after) + Lose(card, option.DamageToController) + changes.Damage.Sum(d => Lose(d.Source, d.Amount)) + whenTapped.Damage;
            var leaves = option.SacrificesSource || (option.SacrificedWithout != null && card.GetCounters(option.SacrificedWithout) <= (option.Extra?.RemovesCounterCount ?? 0));
            var prices = option.Cost == null ? new ManaPrice[] { null } : Announcement.ForMana(_state, _player, card, option, countsFirst: false).FindPrices().ToArray();
            foreach (var (mana, chosen) in ways)
            {
                var joined = ComingMana.Join(mana);
                foreach (var price in prices) yield return new CardUse(card, option, joined, life + Lose(null, price?.Life ?? 0), price) { Part = part, Chosen = chosen, Leaves = leaves, IsWatched = whenTapped.IsWatched && !leaves };
            }
        }

        private static List<ComingMana> Find(ManaYield yield) =>
            yield.Own.Select(u => new ComingMana(u, new[] { u.Type })).Concat(yield.Added.Select(a => new ComingMana(a.As(a.Types[0]), a.Types))).ToList();

        /// <summary>How much life the player really loses for damage from a permanent, or for life that they pay. That is not always the same.</summary>
        private int Lose(CardInstance source, int amount) => _state.CountLostLife(_player, source, amount);

        /// <summary>What happens because a permanent is tapped for mana, once the abilities that trigger then have resolved.</summary>
        /// <returns>The damage to the player, and whether an opponent has an ability that does something else, such as that of Treasure Nabber.</returns>
        private (int Damage, bool IsWatched) FindWatchers(CardInstance card)
        {
            var (damage, isWatched) = (0, false);
            if (_watchers.Count == 0) return (damage, isWatched);
            var snapshot = new CardSnapshot(card);
            var events = new[] { TriggerType.BecomesTapped, TriggerType.TapsForMana }.Select(type => new TriggerEvent(type) { Card = card, Snapshot = snapshot, PlayerId = _player.PlayerId, DoneBy = _player.PlayerId }).ToList();
            foreach (var (source, ability) in _watchers)
            {
                foreach (var happened in events.Where(e => GameEngine.WaitsFor(_state, ability, source, e)))
                {
                    var context = EffectContext.ForEvent(_state, source, happened);
                    if (!context.Allows(ability)) continue;
                    var amount = ability.Modes.Count == 1 && ability.Modes[0].Effect is DealDamage deals ? Lose(source, deals.CountForPlayer(context, _player.PlayerId)) : 0;
                    damage += amount;
                    isWatched |= amount == 0 && source.ControllerId != _player.PlayerId;
                }
            }
            return (damage, isWatched);
        }

        // ---------------------------------------------------------------- The mana of one ability

        /// <summary>All the mana that comes from using a mana ability now.</summary>
        internal static ManaYield FindYield(GameState state, PlayerState player, CardInstance card, ManaOption option, CardInstance sacrificed = null) =>
            FindChanges(state, player, card, option, sacrificed).Apply(FindOwnMana(state, player, card, option, sacrificed));

        /// <summary>What other cards do to that mana.</summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who uses the ability.</param>
        /// <param name="card">The permanent.</param>
        /// <param name="option">The mana ability.</param>
        /// <param name="sacrificed">What is sacrificed for it, or null.</param>
        internal static ManaChanges FindChanges(GameState state, PlayerState player, CardInstance card, ManaOption option, CardInstance sacrificed = null) =>
            ManaChanges.Find(state, player, card, option.TapsSource, sacrificed ?? (option.SacrificesSource ? card : null));

        /// <summary>The mana that the ability itself makes. For "in any combination of colors" the player still has to choose the types.</summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who uses the ability.</param>
        /// <param name="card">The permanent.</param>
        /// <param name="option">The mana ability.</param>
        /// <param name="sacrificed">What is sacrificed for it, because the amount can depend on that.</param>
        internal static List<ManaUnit> FindOwnMana(GameState state, PlayerState player, CardInstance card, ManaOption option, CardInstance sacrificed = null)
        {
            if (option.Help != null) return option.Produces.Select(type => new ManaUnit(type, isHelp: true)).ToList();
            var context = new EffectContext(state, card, player.PlayerId);
            if (sacrificed != null) context.Pay(new[] { (CostKind.Sacrifice, new CardSnapshot(sacrificed)) });
            var units = Math.Max(0, option.CountOf?.Evaluate(context) ?? 1);
            var like = CreateMana(card).As(ManaType.C, option.Restriction?.For(card), isKept: false);
            return Enumerable.Repeat(option.ProducesNow?.Invoke(context) ?? option.Produces, units).SelectMany(m => m).Select(like.As).ToList();
        }

        /// <summary>One mana from this permanent as it is now, whose type is still to be set.</summary>
        internal static ManaUnit CreateMana(CardInstance card) => new ManaUnit(ManaType.C, card.Effective.HasType("Snow"), isFromTreasure: card.Effective.HasType("Treasure"), from: card);
    }
}
