using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>Finds out whether a player can pay a mana cost, and how to do it with the least loss.</summary>
    /// <remarks>
    /// It takes every possibility into account, but not one by one. What is still needed is only a number for each kind of need, such as "one blue
    /// and two of anything". Every use of a card takes needs away that its mana can pay for, and of all the ways that lead to the same needs only the
    /// cheapest is kept.
    /// A mana ability that costs mana itself, as on a Signet, then adds its own price to the needs. Only mana that was made before it can pay for
    /// that. So these are looked at first and backwards: the one that is used last is the first to be looked at.
    /// It can also find a way that leaves enough for a second cost. Then each card is used now, or later for the second cost only.
    /// Some spells do more for certain mana, such as for each color with converge. Then there are more ways to divide the cost, which ask for that mana.
    /// </remarks>
    internal sealed partial class ManaSearch
    {
        /// <summary>After so many states no more abilities that cost mana are tried. It takes a lot of different ones to get there.</summary>
        private const int MostStates = 20_000;

        /// <summary>For so many cards at most it is remembered that only one of several abilities can use them up. With more, there is more mana than anybody needs.</summary>
        private const int MostShared = 8;

        private readonly ManaSupply _supply;

        /// <summary>The ways to divide the cost into needs. None if it cannot be paid anyway.</summary>
        private readonly List<Demand> _ways;
        private readonly List<Source> _sources = new List<Source>();

        /// <summary>For each kind of need, which kinds of mana can pay for it: first now, and then again later.</summary>
        private readonly List<bool[]> _kinds = new List<bool[]>();

        /// <summary>A state is one number that has the open needs of each kind as its digits. These are what they are multiplied with, and how many values they have.</summary>
        private long[] _places;
        private int[] _sizes;

        /// <summary>The place after the digits of all needs. If what a state has below it is zero, nothing is needed any more.</summary>
        private long _end;

        private readonly Limit _life;
        private readonly Limit _energy;

        /// <summary>One for each number of permanents that the rest of the cost can do without, and for each card that several abilities could use up.</summary>
        private readonly List<Limit> _spare;
        private Use _pool;

        /// <summary>Something else than mana that a player has only so much of. If it could run out, one more digit of a state says how much is left.</summary>
        private sealed class Limit
        {
            public Limit(int amount, ManaSupply supply, Func<CardUse, int> takes)
            {
                Amount = Math.Max(0, amount);
                Takes = takes;
                CanRunOut = supply.Sources.Sum(s => (long)s.Uses.Max(takes)) > Amount;
            }

            public int Amount { get; }
            public Func<CardUse, int> Takes { get; }
            public bool CanRunOut { get; }
            public long Place { get; set; }

            /// <summary>How many values the digit has.</summary>
            public long Size => CanRunOut ? 1L + Amount : 1;
        }

        /// <summary>One symbol of a cost, or one generic mana.</summary>
        private sealed class Need
        {
            private readonly PaymentTerms _terms;
            private readonly ManaCost.Symbol _symbol;
            private readonly bool _isPrice;
            private readonly bool _takesTapped;
            private readonly ManaType? _only;

            /// <param name="terms">What the mana is for.</param>
            /// <param name="symbol">The symbol, or null for generic mana.</param>
            /// <param name="isPrice">Whether it is the price of a mana ability. Convoke, improvise and delve do not help with that, and mana that is only made after it cannot pay for it.</param>
            /// <param name="takesTapped">False for generic mana that permanents cannot be tapped for.</param>
            /// <param name="isLater">Whether it is needed later, so that mana can also be made for it later.</param>
            /// <param name="only">The only type of mana that is wanted for it, or null.</param>
            public Need(PaymentTerms terms, ManaCost.Symbol symbol, bool isPrice, bool takesTapped, bool isLater, ManaType? only = null)
            {
                _terms = terms;
                _symbol = symbol;
                _isPrice = isPrice;
                _takesTapped = takesTapped;
                _only = only;
                IsLater = isLater;
            }

            /// <summary>Whether nothing but this type can pay for it.</summary>
            public bool IsOnlyFor(ManaType type) => _only == type || (_only == null && _symbol?.IsSnow == false && _symbol.Types.Count == 1 && _symbol.Types[0] == type);

            /// <returns>The same with this type only, or null when that is not possible or changes nothing.</returns>
            public Need OnlyFor(ManaType type) =>
                _only != null || IsOnlyFor(type) || (_symbol != null && !_symbol.IsSnow && !_symbol.Types.Contains(type)) ? null : new Need(_terms, _symbol, _isPrice, false, IsLater, type);

            public bool IsLater { get; }

            /// <summary>Needs that the same mana can pay for have the same number.</summary>
            public int Kind { get; set; }

            /// <returns>What the mana has to be to pay for this, or null when it cannot.</returns>
            public ManaType? FindType(ComingMana mana)
            {
                if ((mana.IsTapped && !_takesTapped) || (mana.IsLast && _isPrice)) return null;
                foreach (var type in mana.Types)
                {
                    if (_only != null && type != _only) continue;
                    var unit = mana.As(type);
                    if (!(unit.IsHelp && (_isPrice || IsLater || _only != null)) && _terms.Accepts(unit) && (_symbol == null ? unit.Restriction?.IsNotForGeneric != true : _symbol.Accepts(unit))) return type;
                }
                return null;
            }
        }

        /// <summary>One way to pay a cost: how much of each need it has.</summary>
        private sealed class Demand
        {
            public Demand(IReadOnlyList<(Need Need, int Count)> parts)
            {
                Parts = parts;
                Count = parts.Sum(p => p.Count);
            }

            public IReadOnlyList<(Need Need, int Count)> Parts { get; }
            public int Count { get; }

            /// <summary>How many wishes of the spell it fulfills.</summary>
            public int Granted { get; set; }

            /// <summary>The state in which only this is needed.</summary>
            public long State { get; set; }

            public int CountOf(int kind) => Parts.Where(p => p.Need.Kind == kind).Sum(p => p.Count);
        }

        private sealed class Use
        {
            /// <summary>Null for the mana that is already in the pool.</summary>
            public CardUse Of;
            public bool IsLater;

            /// <summary>How much mana there is that can pay for which needs, as one bit for each kind.</summary>
            public (ulong Needs, int Count)[] Mana;

            /// <summary>What it costs to use it, or null when that is no mana. Then there is one way or several.</summary>
            public IReadOnlyList<Demand> Prices;
            public long Weight;

            /// <summary>What it takes of <see cref="_spare"/>.</summary>
            public int[] Spare;

            public bool IsAsGoodAs(Use other) => Weight == other.Weight && Of.Life == other.Of.Life && Of.Energy == other.Of.Energy && Spare.SequenceEqual(other.Spare) && Mana.SequenceEqual(other.Mana) &&
                (Prices == null ? other.Prices == null : other.Prices != null && Prices.Select(p => p.State).SequenceEqual(other.Prices.Select(p => p.State)));
        }

        private sealed class Source
        {
            public ManaSource Of;
            public readonly List<Use> All = new List<Use>();

            // The ones that are different enough to be looked at: what the player wants, what costs mana, and the rest.
            public readonly List<Use> Wanted = new List<Use>();
            public readonly List<Use> Priced = new List<Use>();
            public readonly List<Use> Free = new List<Use>();

            /// <summary>The most mana that it can make for this cost.</summary>
            public int Most;

            /// <summary>The one before it does exactly the same, so that has to be used first.</summary>
            public bool IsAnother;

            /// <summary>Weighs all uses again, and leaves out those that do the same as another one.</summary>
            public void Sort(Func<Use, long> weigh)
            {
                foreach (var uses in new[] { Wanted, Priced, Free }) uses.Clear();
                foreach (var use in All)
                {
                    use.Weight = weigh(use);
                    var uses = use.Prices != null ? Priced : use.Weight < 0 ? Wanted : Free;
                    if (!uses.Any(u => u.IsAsGoodAs(use))) uses.Add(use);
                }
            }

            public bool IsAsGoodAs(Source other) => AreAsGoodAs(Wanted, other.Wanted) && AreAsGoodAs(Priced, other.Priced) && AreAsGoodAs(Free, other.Free);

            private static bool AreAsGoodAs(List<Use> some, List<Use> others) => some.Count == others.Count && some.Zip(others, (a, b) => a.IsAsGoodAs(b)).All(s => s);
        }

        /// <param name="supply">What the player can pay with.</param>
        /// <param name="cost">The mana cost.</param>
        /// <param name="terms">What changes the cost, and what the mana is for.</param>
        /// <param name="spareLife">How much life the player can lose for mana without dying.</param>
        /// <param name="mostTapped">How much of the cost permanents can be tapped for, other than for mana.</param>
        /// <param name="later">Another cost for which enough has to be left, or null.</param>
        /// <param name="mayTap">False when only the pool may be used now.</param>
        /// <param name="grantsWishes">Whether to look for the mana that the spell does more for.</param>
        /// <param name="rest">What the cost takes besides mana, or null.</param>
        public ManaSearch(ManaSupply supply, ManaCost cost, PaymentTerms terms, int spareLife, int mostTapped = int.MaxValue, (ManaCost Cost, PaymentTerms Terms)? later = null, bool mayTap = true, bool grantsWishes = false, RestOfCost rest = null)
        {
            _supply = supply;
            _life = new Limit(spareLife, supply, use => use.Life);
            _energy = new Limit(supply.Energy - (rest?.Energy ?? 0), supply, use => use.Energy);
            _spare = (rest ?? new RestOfCost()).Needs.Select(need => new Limit(need.Spare, supply, need.CountTaken)).Where(limit => limit.CanRunOut).ToList();
            _spare.AddRange(supply.FindShared().Select(isTaken => new Limit(1, supply, use => isTaken(use) ? 1 : 0)).Where(limit => limit.CanRunOut).Take(MostShared));
            _ways = new List<Demand>();
            if (!CanBeDivided(cost, terms) || (later != null && !CanBeDivided(later.Value.Cost, later.Value.Terms))) return;
            if (cost.CountLeast(terms) + (later?.Cost.CountLeast(later.Value.Terms) ?? 0) > supply.Most) return;

            _ways = Divide(cost, terms, false, mostTapped, false);
            if (grantsWishes && terms.Wishes.Count > 0) _ways = _ways.SelectMany(way => Grant(way, terms.Wishes)).ToList();
            if (later != null)
            {
                var others = Divide(later.Value.Cost, later.Value.Terms, false, int.MaxValue, true);
                _ways = _ways.SelectMany(_ => others, (way, other) => new Demand(way.Parts.Concat(other.Parts).ToList()) { Granted = way.Granted }).ToList();
            }
            foreach (var need in _ways.SelectMany(w => w.Parts).Select(p => p.Need)) Sort(need);
            if (!MayBeEnough()) return;

            var count = _kinds.Count;
            var prices = new Dictionary<(CardUse, bool), IReadOnlyList<Demand>>();
            FindPrices(prices, false);
            if (later != null) FindPrices(prices, true);
            if (!SetPlaces(prices))
            {
                // It takes dozens of different prices to get here, so those are left out.
                prices.Clear();
                _kinds.RemoveRange(count, _kinds.Count - count);
                SetPlaces(prices);
            }
            Compile(prices, mayTap, later == null ? (Func<CardUse, bool>)null : use => rest?.Leaving.Contains(use.Card) != true);
        }

        private static bool CanBeDivided(ManaCost cost, PaymentTerms terms) => cost.IsSupported && terms.PhyrexianPaidWithLife <= cost.PhyrexianCount;

        /// <summary>Lists the ways to pay a cost. There are several with symbols such as {2/W}, and when life can pay for different symbols.</summary>
        private static List<Demand> Divide(ManaCost cost, PaymentTerms terms, bool isPrice, int mostTapped, bool isLater)
        {
            var symbols = new List<(ManaCost.Symbol Symbol, int Count)>();
            foreach (var symbol in cost.Symbols)
            {
                var index = symbols.FindIndex(s => s.Symbol.IsLike(symbol));
                if (index < 0) symbols.Add((symbol, 1));
                else symbols[index] = (symbol, symbols[index].Count + 1);
            }
            var needs = symbols.Select(s => new Need(terms, s.Symbol, isPrice, true, isLater)).ToList();
            var (generic, tapped) = (new Need(terms, null, isPrice, mostTapped == int.MaxValue, isLater), new Need(terms, null, isPrice, true, isLater));
            var (all, less) = cost.FindGeneric(terms);
            var ways = new List<Demand>();
            Choose(0, new List<(Need, int)>(), all - less, terms.PhyrexianPaidWithLife);
            return ways;

            void Choose(int index, List<(Need, int)> parts, int rest, int withLife)
            {
                if (index == symbols.Count)
                {
                    if (withLife > 0) return;
                    var forTapped = mostTapped == int.MaxValue ? 0 : Math.Max(0, Math.Min(rest, mostTapped));
                    ways.Add(new Demand(parts.Append((tapped, forTapped)).Append((generic, Math.Max(0, rest) - forTapped)).Where(p => p.Item2 > 0).ToList()));
                    return;
                }
                var (symbol, count) = symbols[index];
                for (var life = 0; life <= (symbol.IsPhyrexian ? Math.Min(count, withLife) : 0); life++)
                {
                    for (var other = 0; other <= (symbol.GenericAlternative > 0 ? count - life : 0); other++)
                    {
                        Choose(index + 1, parts.Append((needs[index], count - life - other)).ToList(), rest + other * symbol.GenericAlternative, withLife - life);
                    }
                }
            }
        }

        /// <summary>Lists the ways to pay the same and to fulfill none, some or all of these wishes.</summary>
        private static IEnumerable<Demand> Grant(Demand way, IReadOnlyList<IReadOnlyList<ManaType>> wishes)
        {
            for (var chosen = 0; chosen < 1 << Math.Min(wishes.Count, 8); chosen++)
            {
                var granted = wishes.Where((_, i) => (chosen >> i & 1) != 0).ToList();
                // The same mana counts for all of them, and so does what the cost asks for anyway.
                var missing = granted.SelectMany(wish => wish.GroupBy(type => type)).GroupBy(g => g.Key)
                    .SelectMany(g => Enumerable.Repeat(g.Key, Math.Max(0, g.Max(same => same.Count()) - way.Parts.Where(p => p.Need.IsOnlyFor(g.Key)).Sum(p => p.Count)))).ToList();
                foreach (var parts in Narrow(way.Parts, missing, 0)) yield return new Demand(parts) { Granted = granted.Count };
            }
        }

        private static IEnumerable<IReadOnlyList<(Need Need, int Count)>> Narrow(IReadOnlyList<(Need Need, int Count)> parts, List<ManaType> missing, int index)
        {
            if (index == missing.Count) return new[] { parts };
            return parts.Where(p => p.Count > 0).Select(p => (Old: p, New: p.Need.OnlyFor(missing[index]))).Where(p => p.New != null)
                .SelectMany(p => Narrow(parts.Where(o => o.Need != p.Old.Need).Append((p.Old.Need, p.Old.Count - 1)).Where(o => o.Item2 > 0).Append((p.New, 1)).ToList(), missing, index + 1));
        }

        private void Sort(Need need)
        {
            var now = _supply.Kinds.Select(kind => need.FindType(kind) != null).ToList();
            var row = now.Concat(now.Select(pays => pays && need.IsLater)).ToArray();
            need.Kind = _kinds.FindIndex(k => k.SequenceEqual(row));
            if (need.Kind >= 0) return;
            need.Kind = _kinds.Count;
            _kinds.Add(row);
        }

        /// <summary>Leaves out the ways for which there is too little of one kind of mana, or in all. That is quick, and most cards in a hand cost too much.</summary>
        private bool MayBeEnough()
        {
            var most = _kinds.Select(row =>
            {
                int Count(IReadOnlyList<ComingMana> mana) => mana.Sum(m => row[m.Kind] ? m.Count : 0);
                return Count(_supply.Pool) + _supply.Sources.Sum(s => s.Uses.Max(u => Count(u.Mana)));
            }).ToList();
            _ways.RemoveAll(w => w.Count > _supply.Most || most.Where((count, kind) => w.CountOf(kind) > count).Any());
            return _ways.Count > 0;
        }

        /// <summary>Finds what the mana abilities cost that cost mana.</summary>
        private void FindPrices(Dictionary<(CardUse, bool), IReadOnlyList<Demand>> prices, bool isLater)
        {
            // For which card it is only matters to mana that cannot be spent on everything.
            var isAlike = _supply.Kinds.All(k => k.As(k.Types[0]).Restriction == null);
            var known = new Dictionary<(string, CardInstance), IReadOnlyList<Demand>>();
            foreach (var use in _supply.Sources.SelectMany(s => s.Uses).Where(u => u.Price?.Count > 0))
            {
                var key = (use.Price.Kind, isAlike ? null : use.Card);
                if (!known.TryGetValue(key, out var ways))
                {
                    var all = Divide(use.Price.Cost, use.Price.Terms, true, int.MaxValue, isLater);
                    foreach (var need in all.SelectMany(w => w.Parts).Select(p => p.Need)) Sort(need);
                    known.Add(key, ways = all.Where(w => w.Parts.All(p => _kinds[p.Need.Kind].Contains(true))).ToList());
                }
                if (ways.Count > 0) prices.Add((use, isLater), ways);
            }
        }

        /// <summary>Gives each kind of need its digit in the number of a state.</summary>
        /// <returns>False when there are too many kinds for one number.</returns>
        private bool SetPlaces(Dictionary<(CardUse Use, bool), IReadOnlyList<Demand>> prices)
        {
            var bySource = prices.GroupBy(p => (p.Key.Use.Card, p.Key.Use.Part)).Select(g => g.SelectMany(p => p.Value).ToList()).ToList();
            _sizes = Enumerable.Range(0, _kinds.Count).Select(kind => 1 + _ways.Max(w => w.CountOf(kind)) + bySource.Sum(s => s.Max(p => p.CountOf(kind)))).ToArray();
            _places = new long[_sizes.Length];
            var limits = new[] { _energy, _life }.Concat(_spare).ToList();
            if (_sizes.Length > 60 || _sizes.Aggregate(limits.Aggregate(1.0, (product, limit) => product * limit.Size), (product, size) => product * size) > long.MaxValue / 4) return false;
            _end = 1;
            for (var i = 0; i < _sizes.Length; i++)
            {
                _places[i] = _end;
                _end *= _sizes[i];
            }
            var place = _end;
            foreach (var limit in limits)
            {
                limit.Place = place;
                place *= limit.Size;
            }
            foreach (var demand in _ways.Concat(prices.Values.SelectMany(p => p))) demand.State = demand.Parts.Sum(p => p.Count * _places[p.Need.Kind]);
            return true;
        }

        /// <summary>Works out for each use of a card which needs its mana can pay for.</summary>
        /// <param name="prices">The abilities that cost mana.</param>
        /// <param name="mayTap">False when only the pool may be used now.</param>
        /// <param name="isThereLater">What can still be used for the second cost, or null when there is none.</param>
        private void Compile(Dictionary<(CardUse, bool), IReadOnlyList<Demand>> prices, bool mayTap, Func<CardUse, bool> isThereLater)
        {
            _pool = new Use { Mana = Count(_supply.Pool, false) };
            foreach (var source in _supply.Sources)
            {
                var compiled = new Source { Of = source };
                foreach (var use in source.Uses)
                {
                    if (mayTap) Add(compiled, use, false);
                    // What helps to pay for this spell does not help with another one.
                    if (isThereLater?.Invoke(use) == true && use.Option.Help == null) Add(compiled, use, true);
                }
                if (compiled.All.Count == 0) continue;
                compiled.Most = compiled.All.Max(u => u.Mana.Sum(m => m.Count));
                _sources.Add(compiled);
            }

            (ulong, int)[] Count(IReadOnlyList<ComingMana> all, bool isLater) =>
                all.Select(m => (Needs: FindNeeds(m, isLater), m.Count)).Where(m => m.Needs != 0).GroupBy(m => m.Needs).Select(g => (g.Key, g.Sum(m => m.Count))).OrderBy(m => m.Key).ToArray();

            void Add(Source source, CardUse use, bool isLater)
            {
                IReadOnlyList<Demand> price = null;
                if (use.Price?.Count > 0 && !prices.TryGetValue((use, isLater), out price)) return;
                var mana = Count(use.Mana, isLater);
                if (mana.Length > 0) source.All.Add(new Use { Of = use, IsLater = isLater, Mana = mana, Prices = price, Spare = _spare.Select(s => s.Takes(use)).ToArray() });
            }
        }

        private ulong FindNeeds(ComingMana mana, bool isLater)
        {
            var needs = 0UL;
            for (var need = 0; need < _kinds.Count; need++) if (_kinds[need][mana.Kind + (isLater ? _supply.Kinds.Count : 0)]) needs |= 1UL << need;
            return needs;
        }
    }
}
