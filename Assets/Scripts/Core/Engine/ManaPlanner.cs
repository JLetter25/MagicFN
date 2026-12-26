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

        private readonly GameState _state;
        private readonly PlayerState _player;
        private readonly ManaCost _cost;
        private readonly PaymentTerms _terms;
        private readonly List<Source> _sources;
        private readonly List<ManaUnit> _spare;
        private readonly List<Tap> _taps = new List<Tap>();
        private readonly int _mostTapped;
        private int _steps;

        private sealed class Source
        {
            public List<Use> Uses;
            public int Rank;
            public string Signature;
            public bool IsTapped;
        }

        /// <summary>One mana ability of a permanent, with the mana it would make now.</summary>
        private sealed class Use
        {
            public CardInstance Card;
            public ManaOption Option;
            public List<ManaUnit> Mana;
            public int Life => Option.LifeCost + Option.DamageToController;

            /// <summary>Mana to pay first, as on Signets.</summary>
            public int Price => Option.Cost?.ManaValue ?? 0;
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

        private ManaPlanner(GameState state, PlayerState player, ManaCost cost, PaymentTerms terms, List<Source> sources, int mostTapped)
        {
            _mostTapped = mostTapped;
            _state = state;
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
            return new ManaPlanner(state, player, cost, terms, plain, limit).Find() ??
                   (plain.Count == sources.Count ? null : new ManaPlanner(state, player, cost, terms, sources, limit).Find());
        }

        /// <summary>The most mana the player could have now. No cost above this can be paid.</summary>
        public static int CountAvailable(GameState state, PlayerState player) => player.ManaPool.Total +
            FindSources(state, player, null, null, canSacrifice: true).Sum(s => s.Uses.Max(u => Math.Max(0, u.Mana.Count - u.Price)));

        private static List<Source> FindSources(GameState state, PlayerState player, PaymentTerms terms, IReadOnlyCollection<CardInstance> reserved, bool canSacrifice)
        {
            var sources = new List<Source>();
            foreach (var card in player.Battlefield)
            {
                if (reserved?.Contains(card) == true) continue;
                var uses = card.Effective.ManaOptions
                    .Where(o => o.Sacrifice == null && o.Extra == null && !o.IsCareful && o.AnyCombinationOf == null && o.Zone == ZoneType.Battlefield && (o.TapsSource || o.SacrificesSource) && (canSacrifice || !o.SacrificesSource) &&
                                ActionRules.GetManaError(state, player, card, o, ignoresMana: true) == null)
                    .Select(o => new Use { Card = card, Option = o, Mana = GetMana(state, player, card, o).Where(u => IsUsable(u, terms)).ToList() })
                    .Where(u => u.Mana.Count > u.Price).ToList();
                if (uses.Count == 0) continue;
                sources.Add(new Source
                {
                    Uses = uses.OrderBy(u => u.Life).ToList(),
                    Rank = GetRank(card, uses),
                    Signature = string.Join("|", uses.Select(Describe))
                });
            }

            // Whatever can do the least else is tapped first, and of the colors the one there is most of.
            var counts = sources.SelectMany(s => s.Uses.SelectMany(u => u.Mana.Select(m => m.Type)).Distinct()).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
            return sources.OrderByDescending(s => terms?.PrefersSnow == true && s.Uses.Any(u => u.Mana.Any(m => m.IsSnow))).ThenBy(s => s.Rank).ThenByDescending(s => s.Uses.SelectMany(u => u.Mana).Max(m => counts[m.Type])).ToList();
        }

        /// <summary>A creature can be tapped for mana or for convoke, but not for both.</summary>
        private static void AddHelpers(GameState state, PlayerState player, List<Source> sources, IReadOnlyList<(CardInstance Card, ManaOption Option)> helpers, IReadOnlyCollection<CardInstance> reserved)
        {
            foreach (var group in helpers.Where(h => reserved?.Contains(h.Card) != true).GroupBy(h => h.Card))
            {
                var uses = group.Select(h => new Use { Card = h.Card, Option = h.Option, Mana = GetMana(state, player, h.Card, h.Option).ToList() }).ToList();
                var source = sources.Find(s => s.Uses[0].Card == group.Key);
                if (source == null) source = new Source { Uses = new List<Use>(), Rank = 5 };
                else sources.Remove(source); // It goes to the end with the others, so that lands are tapped first.
                source.Uses.AddRange(uses);
                source.Signature = string.Join("|", source.Uses.Select(Describe));
                sources.Add(source);
            }
        }

        /// <param name="sacrificed">What is sacrificed for it, because the amount can depend on that.</param>
        internal static IEnumerable<ManaUnit> GetMana(GameState state, PlayerState player, CardInstance card, ManaOption option, CardInstance sacrificed = null)
        {
            if (option.Help != null) return option.Produces.Select(type => new ManaUnit(type, isHelp: true));
            var context = new EffectContext(state, card, player.PlayerId);
            if (sacrificed != null) context.Pay(new[] { (CostKind.Sacrifice, new CardSnapshot(sacrificed)) });
            var units = Math.Max(0, option.CountOf?.Evaluate(context) ?? 1);
            var isSnow = card.Effective.HasType("Snow");
            var restriction = option.Restriction?.For(card);
            var produces = option.ProducesNow?.Invoke(context) ?? option.Produces;
            var mana = Enumerable.Repeat(produces, units).SelectMany(m => m).Select(type => new ManaUnit(type, isSnow, restriction, isFromTreasure: card.Effective.HasType("Treasure"), from: card)).ToList();
            if (!option.TapsSource || mana.Count == 0) return mana;
            if (card.Effective.HasType("Land") && state.FindRules(RuleType.LandsProduceOnly).Where(r => mana.Count >= r.Ability.Rule.Number).Select(r => r.Ability.Rule.OnlyFor).FirstOrDefault() is ManaType all)
            {
                mana = new List<ManaUnit> { new ManaUnit(all, isSnow, restriction, from: card) };
            }

            // First what the permanent makes is multiplied, and then comes what other cards add to it.
            var rules = state.FindRules(RuleType.ExtraMana, player).Where(r => r.Fits(r.Ability.Rule.Cards, card)).ToList();
            if (rules.Count == 0) return mana;
            var times = rules.Aggregate(1, (total, r) => total * r.Ability.Rule.Times);
            mana = Enumerable.Repeat(mana, times).SelectMany(m => m).ToList();
            foreach (var (source, ability) in rules)
            {
                var rule = ability.Rule;
                if (rule.OnlyFor is ManaType only && mana.All(u => u.Type != only)) continue;
                if (rule.OnlyForChosenColor && !(ManaCost.TryParseColor(source.ChosenType, out var needed) && mana.Any(u => u.Type == needed))) continue;
                var number = rule.Amount?.Evaluate(new EffectContext(state, source, source.ControllerId)) ?? 1;
                if (rule.AddsMana != null) mana.AddRange(Enumerable.Repeat(rule.AddsMana, Math.Max(0, number)).SelectMany(types => types).Select(type => new ManaUnit(type, source.Effective.HasType("Snow"))));
                if (rule.AddsSameMana) mana.Add(new ManaUnit(mana[0].Type, source.Effective.HasType("Snow")));
                if (rule.AddsChosenColor && ManaCost.TryParseColor(source.ChosenType, out var chosen)) mana.Add(new ManaUnit(chosen, source.Effective.HasType("Snow")));
            }
            return mana;
        }

        private static int GetRank(CardInstance card, List<Use> uses)
        {
            var colors = uses.SelectMany(u => u.Mana.Select(m => m.Type)).Distinct().ToList();
            var rank = colors.Count(c => c != ManaType.C);
            if (uses.All(u => u.Option.Restriction != null)) rank -= 10; // It may not be good for anything else.
            if (card.IsCreature) rank += 10; // It could attack or block.
            if (uses.Min(u => u.Price) > 0) rank += 20;
            if (uses.Min(u => u.Life) > 0) rank += 40;
            if (uses.All(u => u.Option.SacrificesSource)) rank += 80;
            return rank;
        }

        private static string Describe(Use use) => use.Option.Help + string.Concat(use.Mana.Select(m => m.Type)) + (use.Mana[0].IsSnow ? "s" : "") +
            $"{use.Mana[0].Restriction?.Text}/{use.Option.Cost?.Text}/{use.Life}/{use.Option.SacrificesSource}/{use.Card.IsCreature}";

        private static bool IsUsable(ManaUnit unit, PaymentTerms terms) => terms?.Accepts(unit) ?? unit.Restriction == null;

        private bool IsUsable(ManaUnit unit) => IsUsable(unit, _terms);

        // ---------------------------------------------------------------- Search

        private IReadOnlyList<(CardInstance, ManaOption)> Find()
        {
            var (generic, less) = _cost.FindGeneric(_terms);
            return Cover(0, generic, less, _terms.PhyrexianPaidWithLife) ? Arrange() : null;
        }

        /// <summary>Finds mana for one symbol after the other, and goes back when a later one is left without.</summary>
        /// <param name="index">The symbol to pay for now.</param>
        /// <param name="generic">The generic mana to pay in the end.</param>
        /// <param name="less">What is left of a reduction, for symbols such as {2/W}.</param>
        /// <param name="lifeLeft">For how many symbols life still has to be paid.</param>
        private bool Cover(int index, int generic, int less, int lifeLeft)
        {
            if (++_steps > MaximumSteps) return false;
            if (index == _cost.Symbols.Count) return lifeLeft == 0 && CoverGeneric(generic);

            var symbol = _cost.Symbols[index];
            for (var i = 0; i < _spare.Count; i++)
            {
                var unit = _spare[i];
                if (!symbol.Accepts(unit) || _spare.Take(i).Any(u => u.IsSameAs(unit))) continue;
                _spare.RemoveAt(i);
                if (Cover(index + 1, generic, less, lifeLeft)) return true;
                _spare.Insert(i, unit);
            }

            var tried = new HashSet<string>();
            foreach (var source in _sources)
            {
                if (source.IsTapped || !tried.Add(source.Signature)) continue;
                foreach (var use in source.Uses.Where(u => u.Mana.Any(symbol.Accepts)))
                {
                    var rest = use.Mana.ToList();
                    rest.RemoveAt(rest.FindIndex(symbol.Accepts));
                    source.IsTapped = true;
                    _taps.Add(new Tap(use, isForSymbol: true));
                    _spare.AddRange(rest);
                    if (Cover(index + 1, generic + use.Price, less, lifeLeft)) return true;
                    _spare.RemoveRange(_spare.Count - rest.Count, rest.Count);
                    _taps.RemoveAt(_taps.Count - 1);
                    source.IsTapped = false;
                }
            }

            if (symbol.IsPhyrexian && lifeLeft > 0 && Cover(index + 1, generic, less, lifeLeft - 1)) return true;
            var alternative = symbol.GenericAlternative;
            return alternative > 0 && Cover(index + 1, generic + Math.Max(0, alternative - less), Math.Max(0, less - alternative), lifeLeft);
        }

        private static bool IsTapped(Use use) => use.Option.Help != null && use.Option.Help != Keyword.Delve;

        private bool CoverGeneric(int generic)
        {
            var missing = generic - _spare.Count;
            var added = new List<(Source Source, Use Use)>();
            foreach (var source in _sources.Where(s => !s.IsTapped))
            {
                if (missing <= 0) break;
                var isFull = added.Count(a => IsTapped(a.Use)) >= _mostTapped;
                var use = source.Uses.Where(u => !isFull || !IsTapped(u)).OrderByDescending(u => u.Mana.Count - u.Price).FirstOrDefault();
                if (use == null) continue;
                added.Add((source, use));
                missing -= use.Mana.Count - use.Price;
            }
            if (missing > 0) return false;

            // A permanent that makes a lot of mana may have made an earlier one unnecessary.
            foreach (var one in added.ToList())
            {
                var amount = one.Use.Mana.Count - one.Use.Price;
                if (missing + amount > 0) continue;
                missing += amount;
                added.Remove(one);
            }
            foreach (var (source, use) in added)
            {
                source.IsTapped = true;
                _taps.Add(new Tap(use, isForSymbol: false));
            }
            return true;
        }

        /// <summary>
        /// Puts the taps in an order in which each can be paid for, and tries them out. Mana for the generic part goes
        /// into permanents that need some themselves, so that the colors are left.
        /// </summary>
        private IReadOnlyList<(CardInstance, ManaOption)> Arrange()
        {
            if (_taps.Sum(t => t.Use.Life) + _terms.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol >= _player.Life && _taps.Any(t => t.Use.Life > 0)) return null;
            var colorsLast = _taps.OrderBy(t => t.Use.Price > 0 ? 1 : t.IsForSymbol ? 2 : 0).Select(t => t.Use).ToList();
            if (Works(colorsLast)) return ToResult(colorsLast);
            var pricesLast = _taps.OrderBy(t => t.Use.Price).Select(t => t.Use).ToList();
            return Works(pricesLast) ? ToResult(pricesLast) : null;
        }

        private static IReadOnlyList<(CardInstance, ManaOption)> ToResult(List<Use> uses) => uses.Select(u => (u.Card, u.Option)).ToList();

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
                foreach (var unit in GetMana(_state, _player, use.Card, use.Option)) pool.Add(unit);
            }
            return _cost.TryPay(pool, _terms, out _);
        }
    }
}
