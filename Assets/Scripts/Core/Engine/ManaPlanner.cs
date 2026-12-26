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
    /// A plan is only returned after it was tried out on a copy of the mana pool, with the same rules that take
    /// the payment. It uses each permanent once, and never sacrifices another permanent for mana.
    /// </remarks>
    internal sealed class ManaPlanner
    {
        /// <summary>A search that takes longer gives up, and the cost then counts as too high.</summary>
        private const int MaximumSteps = 4000;

        /// <summary>So many sets of permanents that make enough mana are tried out. Only those that cost mana themselves can fail there.</summary>
        private const int MaximumTries = 30;

        private readonly PlayerState _player;
        private readonly ManaCost _cost;
        private readonly PaymentTerms _terms;
        private readonly List<Source> _sources;
        private readonly List<ManaUnit> _spare;
        private readonly List<OpenMana> _open = new List<OpenMana>();
        private readonly List<Tap> _taps = new List<Tap>();
        private readonly int _mostTapped;
        private int _steps;
        private int _tries;
        private IReadOnlyList<(CardInstance, ManaOption)> _found;

        private sealed class Source
        {
            public List<Use> Uses;
            public int Rank;
            public string Signature;
            public bool IsTapped;
        }

        /// <summary>One mana that another card adds, and whose type is chosen by what it is needed for.</summary>
        private sealed class OpenMana
        {
            public AddedMana Added;

            /// <summary>Those of its types that can pay for this cost.</summary>
            public List<ManaType> Types;

            /// <summary>What it is used as, or null as long as it can still be any of them.</summary>
            public ManaType? Chosen;

            public ManaType? FindType(ManaCost.Symbol symbol)
            {
                foreach (var type in Types)
                {
                    if (symbol.Accepts(Added.As(type))) return type;
                }
                return null;
            }

            public bool IsSameAs(OpenMana other) => Added.IsSnow == other.Added.IsSnow && Types.SequenceEqual(other.Types);
        }

        /// <summary>One mana ability of a permanent, with the mana it would make now.</summary>
        private sealed class Use
        {
            private static readonly List<OpenMana> NoOpenMana = new List<OpenMana>();

            public Use(CardInstance card, ManaOption option, ManaYield yield, int damage, PaymentTerms terms)
            {
                Card = card;
                Option = option;
                Yield = yield;
                Mana = yield.Own.Concat(yield.Added.Where(a => !a.IsOpen).Select(a => a.As(a.Types[0]))).Where(u => IsUsable(u, terms)).ToList();
                Open = yield.Added.Any(a => a.IsOpen) ? yield.Added.Where(a => a.IsOpen).Select(a => new OpenMana { Added = a, Types = a.Types.Where(t => IsUsable(a.As(t), terms)).ToList() }).ToList() : NoOpenMana;
                Life = option.LifeCost + option.DamageToController + damage;
            }

            public CardInstance Card { get; }
            public ManaOption Option { get; }

            /// <summary>All of its mana, also what cannot pay for this cost.</summary>
            public ManaYield Yield { get; }

            /// <summary>The mana for this cost whose type is certain.</summary>
            public List<ManaUnit> Mana { get; }

            /// <summary>The mana whose type is not, in the order of <see cref="ManaYield.Added"/>.</summary>
            public List<OpenMana> Open { get; }
            public int Life { get; }

            /// <summary>Mana to pay first, as on Signets.</summary>
            public int Price => Option.Cost?.ManaValue ?? 0;

            /// <summary>How much more mana there is for this cost afterwards.</summary>
            public int Gain => Mana.Count + Open.Count(o => o.Types.Count > 0) - Price;

            public IEnumerable<ManaType> Types => Mana.Select(m => m.Type).Concat(Open.SelectMany(o => o.Types));
        }

        private readonly struct Tap
        {
            public Tap(Use use, bool isForSymbol)
            {
                Use = use;
                IsForSymbol = isForSymbol;
            }

            public Use Use { get; }
            public bool IsForSymbol { get; }
        }

        private ManaPlanner(PlayerState player, ManaCost cost, PaymentTerms terms, List<Source> sources, int mostTapped)
        {
            _mostTapped = mostTapped;
            _player = player;
            _cost = cost;
            _terms = terms;
            _sources = sources;
            _spare = player.ManaPool.Units.Where(IsUsable).ToList();
        }

        /// <param name="state">The game.</param>
        /// <param name="player">Who pays.</param>
        /// <param name="cost">The mana cost.</param>
        /// <param name="terms">What changes the cost, and what the mana is for.</param>
        /// <param name="reserved">Permanents that are needed for the rest of the cost and must not be tapped, or null.</param>
        /// <param name="canSacrifice">False when permanents such as Treasures have to stay for the rest of the cost.</param>
        /// <param name="helpers">What could be tapped or exiled for convoke, improvise and delve, or null.</param>
        /// <param name="onlyHelpers">True to leave out mana abilities.</param>
        /// <param name="mostTapped">How many of the helpers can be tapped at most, or null without a limit.</param>
        /// <returns>The mana abilities to use, in order. Empty when the pool is enough, and null when nothing is.</returns>
        public static IReadOnlyList<(CardInstance Card, ManaOption Option)> FindTaps(GameState state, PlayerState player, ManaCost cost,
            PaymentTerms terms, IReadOnlyCollection<CardInstance> reserved = null, bool canSacrifice = true,
            IReadOnlyList<(CardInstance Card, ManaOption Option)> helpers = null, bool onlyHelpers = false, int? mostTapped = null)
        {
            if (cost.TryPay(player.ManaPool, terms, out _)) return Array.Empty<(CardInstance, ManaOption)>();
            if (!cost.IsSupported || terms.PhyrexianPaidWithLife > cost.PhyrexianCount) return null;

            var sources = onlyHelpers ? new List<Source>() : FindSources(state, player, terms, reserved, canSacrifice);
            if (helpers != null) AddHelpers(state, player, sources, helpers, reserved);
            // Permanents that need mana themselves make the search longer, so they only come in when they are needed.
            var plain = sources.Where(s => s.Uses.All(u => u.Price == 0)).ToList();
            var limit = mostTapped ?? int.MaxValue;
            return new ManaPlanner(player, cost, terms, plain, limit).Find() ??
                   (plain.Count == sources.Count ? null : new ManaPlanner(player, cost, terms, sources, limit).Find());
        }

        /// <summary>The most mana the player could have now. No cost above this can be paid.</summary>
        public static int CountAvailable(GameState state, PlayerState player) => player.ManaPool.Total +
            FindSources(state, player, null, null, canSacrifice: true).Sum(s => s.Uses.Max(u => Math.Max(0, u.Gain)));

        private static List<Source> FindSources(GameState state, PlayerState player, PaymentTerms terms, IReadOnlyCollection<CardInstance> reserved, bool canSacrifice)
        {
            var sources = new List<Source>();
            foreach (var card in player.Battlefield)
            {
                if (reserved?.Contains(card) == true) continue;
                var uses = card.Effective.ManaOptions
                    .Where(o => o.Sacrifice == null && o.Extra == null && !o.IsCareful && o.AnyCombinationOf == null && o.Zone == ZoneType.Battlefield && (o.TapsSource || o.SacrificesSource) && (canSacrifice || !o.SacrificesSource) &&
                                ActionRules.GetManaError(state, player, card, o, ignoresMana: true) == null)
                    .Select(o => CreateUse(state, player, card, o, terms)).Where(u => u.Gain > 0).ToList();
                if (uses.Count == 0) continue;
                sources.Add(new Source
                {
                    Uses = uses.OrderBy(u => u.Life).ToList(),
                    Rank = GetRank(card, uses),
                    Signature = string.Join("|", uses.Select(Describe))
                });
            }

            // Whatever can do the least else is tapped first, and of the colors the one there is most of.
            var counts = sources.SelectMany(s => s.Uses.SelectMany(u => u.Types).Distinct()).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
            return sources.OrderByDescending(s => terms?.PrefersSnow == true && s.Uses.Any(u => u.Mana.Any(m => m.IsSnow))).ThenBy(s => s.Rank).ThenByDescending(s => s.Uses.SelectMany(u => u.Types).Max(t => counts[t])).ToList();
        }

        private static Use CreateUse(GameState state, PlayerState player, CardInstance card, ManaOption option, PaymentTerms terms)
        {
            var changes = FindChanges(state, player, card, option);
            return new Use(card, option, changes.Apply(FindOwnMana(state, player, card, option)), changes.Damage.Sum(d => d.Amount), terms);
        }

        /// <summary>A creature can be tapped for mana or for convoke, but not for both.</summary>
        private static void AddHelpers(GameState state, PlayerState player, List<Source> sources, IReadOnlyList<(CardInstance Card, ManaOption Option)> helpers, IReadOnlyCollection<CardInstance> reserved)
        {
            foreach (var group in helpers.Where(h => reserved?.Contains(h.Card) != true).GroupBy(h => h.Card))
            {
                var uses = group.Select(h => new Use(h.Card, h.Option, new ManaYield(FindOwnMana(state, player, h.Card, h.Option)), 0, null)).ToList();
                var source = sources.Find(s => s.Uses[0].Card == group.Key);
                if (source == null) source = new Source { Uses = new List<Use>(), Rank = 5 };
                else sources.Remove(source); // It goes to the end with the others, so that lands are tapped first.
                source.Uses.AddRange(uses);
                source.Signature = string.Join("|", source.Uses.Select(Describe));
                sources.Add(source);
            }
        }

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

        private static int GetRank(CardInstance card, List<Use> uses)
        {
            var colors = uses.SelectMany(u => u.Types).Distinct().ToList();
            var rank = colors.Count(c => c != ManaType.C);
            if (uses.All(u => u.Option.Restriction != null)) rank -= 10; // It may not be good for anything else.
            if (card.IsCreature) rank += 10; // It could attack or block.
            if (uses.Min(u => u.Price) > 0) rank += 20;
            if (uses.Min(u => u.Life) > 0) rank += 40;
            if (uses.All(u => u.Option.SacrificesSource)) rank += 80;
            return rank;
        }

        private static string Describe(Use use) => use.Option.Help + string.Concat(use.Mana.Select(m => (m.IsSnow ? "s" : "") + m.Type + m.Restriction?.Text)) +
            string.Concat(use.Open.Select(o => $"[{(o.Added.IsSnow ? "s" : "")}{string.Concat(o.Types)}]")) +
            $"/{use.Option.Cost?.Text}/{use.Life}/{use.Option.SacrificesSource}/{use.Card.IsCreature}";

        private static bool IsUsable(ManaUnit unit, PaymentTerms terms) => terms?.Accepts(unit) ?? unit.Restriction == null;

        private bool IsUsable(ManaUnit unit) => IsUsable(unit, _terms);

        // ---------------------------------------------------------------- Search

        private IReadOnlyList<(CardInstance, ManaOption)> Find()
        {
            var (generic, less) = _cost.FindGeneric(_terms);
            return Cover(0, generic, less, _terms.PhyrexianPaidWithLife) ? _found : null;
        }

        /// <summary>Finds mana for one symbol after the other, and goes back when a later one is left without.</summary>
        /// <param name="index">The symbol to pay for now.</param>
        /// <param name="generic">The generic mana to pay in the end.</param>
        /// <param name="less">What is left of a reduction, for symbols such as {2/W}.</param>
        /// <param name="lifeLeft">For how many symbols life still has to be paid.</param>
        private bool Cover(int index, int generic, int less, int lifeLeft)
        {
            if (++_steps > MaximumSteps) return false;
            if (index == _cost.Symbols.Count) return lifeLeft == 0 && Complete(generic);

            var symbol = _cost.Symbols[index];
            for (var i = 0; i < _spare.Count; i++)
            {
                var unit = _spare[i];
                if (!symbol.Accepts(unit) || _spare.Take(i).Any(u => u.IsSameAs(unit))) continue;
                _spare.RemoveAt(i);
                if (Cover(index + 1, generic, less, lifeLeft)) return true;
                _spare.Insert(i, unit);
            }
            // Mana that can still be of several types comes after the rest, so that it is left for other symbols.
            for (var i = 0; i < _open.Count; i++)
            {
                var mana = _open[i];
                mana.Chosen = _open.Take(i).Any(o => o.IsSameAs(mana)) ? null : mana.FindType(symbol);
                if (mana.Chosen == null) continue;
                _open.RemoveAt(i);
                if (Cover(index + 1, generic, less, lifeLeft)) return true;
                _open.Insert(i, mana);
                mana.Chosen = null;
            }

            var tried = new HashSet<string>();
            foreach (var source in _sources)
            {
                if (source.IsTapped || !tried.Add(source.Signature)) continue;
                foreach (var use in source.Uses)
                {
                    var found = use.Mana.FindIndex(symbol.Accepts);
                    var chosen = found >= 0 ? null : use.Open.Find(o => o.FindType(symbol) != null);
                    if (found < 0 && chosen == null) continue;
                    var rest = use.Mana.Where((_, i) => i != found).ToList();
                    var open = use.Open.Where(o => o != chosen && o.Types.Count > 0).ToList();
                    if (chosen != null) chosen.Chosen = chosen.FindType(symbol);
                    source.IsTapped = true;
                    _taps.Add(new Tap(use, isForSymbol: true));
                    _spare.AddRange(rest);
                    _open.AddRange(open);
                    if (Cover(index + 1, generic + use.Price, less, lifeLeft)) return true;
                    _open.RemoveRange(_open.Count - open.Count, open.Count);
                    _spare.RemoveRange(_spare.Count - rest.Count, rest.Count);
                    _taps.RemoveAt(_taps.Count - 1);
                    source.IsTapped = false;
                    if (chosen != null) chosen.Chosen = null;
                }
            }

            if (symbol.IsPhyrexian && lifeLeft > 0 && Cover(index + 1, generic, less, lifeLeft - 1)) return true;
            var alternative = symbol.GenericAlternative;
            return alternative > 0 && Cover(index + 1, generic + Math.Max(0, alternative - less), Math.Max(0, less - alternative), lifeLeft);
        }

        private static bool IsTapped(Use use) => use.Option.Help != null && use.Option.Help != Keyword.Delve;

        /// <summary>
        /// Covers the generic part as well, and tries whether the permanents can be used one after the other. If not, the search goes on, because
        /// a different choice for a symbol may leave the color that a filter land needs.
        /// </summary>
        private bool Complete(int generic)
        {
            var added = CoverGeneric(generic);
            if (added == null) return false;
            _found = Arrange();
            if (_found != null) return true;
            foreach (var source in added) source.IsTapped = false;
            _taps.RemoveRange(_taps.Count - added.Count, added.Count);
            if (++_tries == MaximumTries) _steps = MaximumSteps;
            return false;
        }

        /// <returns>What is tapped for it, or null when that is not enough.</returns>
        private List<Source> CoverGeneric(int generic)
        {
            var missing = generic - _spare.Count - _open.Count;
            var added = new List<(Source Source, Use Use)>();
            foreach (var source in _sources.Where(s => !s.IsTapped))
            {
                if (missing <= 0) break;
                var isFull = added.Count(a => IsTapped(a.Use)) >= _mostTapped;
                var use = source.Uses.Where(u => !isFull || !IsTapped(u)).OrderByDescending(u => u.Gain).FirstOrDefault();
                if (use == null) continue;
                added.Add((source, use));
                missing -= use.Gain;
            }
            if (missing > 0) return null;

            // A permanent that makes a lot of mana may have made an earlier one unnecessary.
            foreach (var one in added.ToList())
            {
                if (missing + one.Use.Gain > 0) continue;
                missing += one.Use.Gain;
                added.Remove(one);
            }
            foreach (var (source, use) in added)
            {
                source.IsTapped = true;
                _taps.Add(new Tap(use, isForSymbol: false));
            }
            return added.Select(a => a.Source).ToList();
        }

        /// <summary>
        /// Puts the taps in an order in which each can be paid for, and tries them out. Mana for the generic part goes
        /// into permanents that need some themselves, so that the colors are left.
        /// </summary>
        private IReadOnlyList<(CardInstance, ManaOption)> Arrange()
        {
            if (_taps.Sum(t => t.Use.Life) + _terms.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol >= _player.Life && _taps.Any(t => t.Use.Life > 0)) return null;
            return Try(_taps.OrderBy(t => t.Use.Price > 0 ? 1 : t.IsForSymbol ? 2 : 0).Select(t => t.Use).ToList()) ?? Try(_taps.OrderBy(t => t.Use.Price).Select(t => t.Use).ToList());
        }

        /// <summary>
        /// Mana that no symbol of the cost needs can have any of its types. Permanents that cost mana themselves may need a certain one, so each is tried.
        /// </summary>
        private IReadOnlyList<(CardInstance, ManaOption)> Try(List<Use> uses)
        {
            var open = uses.SelectMany(u => u.Open).Where(o => o.Chosen == null).ToList();
            if (open.Count == 0) return Works(uses) ? ToResult(uses) : null;
            foreach (var type in open.SelectMany(o => o.Added.Types).Distinct().ToList())
            {
                foreach (var mana in open) mana.Chosen = mana.Added.Types.Contains(type) ? type : mana.Added.Types[0];
                if (Works(uses)) return ToResult(uses);
            }
            foreach (var mana in open) mana.Chosen = null;
            return null;
        }

        private static IReadOnlyList<(CardInstance, ManaOption)> ToResult(List<Use> uses) =>
            uses.Select(u => (u.Card, u.Open.Count == 0 ? u.Option : u.Option.WithAdded(u.Open.Select(o => o.Chosen.Value).ToList()))).ToList();

        private bool Works(List<Use> uses)
        {
            var pool = new ManaPool();
            foreach (var unit in _player.ManaPool.Units) pool.Add(unit);
            foreach (var use in uses)
            {
                if (use.Option.Cost != null)
                {
                    if (!use.Option.Cost.TryPay(pool, new PaymentTerms { Purpose = ManaPurpose.Activate(use.Card) }, out var price)) return false;
                    pool.Spend(price);
                }
                foreach (var unit in use.Yield.Own) pool.Add(unit);
                foreach (var added in use.Yield.Added.Where(a => !a.IsOpen)) pool.Add(added.As(added.Types[0]));
                foreach (var mana in use.Open) pool.Add(mana.Added.As(mana.Chosen.Value));
            }
            return _cost.TryPay(pool, _terms, out _);
        }
    }
}
