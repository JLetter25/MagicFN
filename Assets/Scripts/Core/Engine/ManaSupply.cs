using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>Mana that a player has or could make, as much as there is of the same. Of several types, one is chosen for each while it is made.</summary>
    internal sealed class ComingMana
    {
        private readonly ManaUnit _unit;

        /// <param name="unit">One of them, whatever its type is.</param>
        /// <param name="types">What it can be.</param>
        /// <param name="isTapped">See <see cref="IsTapped"/>.</param>
        public ComingMana(ManaUnit unit, IReadOnlyList<ManaType> types, bool isTapped = false)
        {
            _unit = unit;
            Types = types;
            IsTapped = isTapped;
        }

        public IReadOnlyList<ManaType> Types { get; }
        public int Count { get; private set; } = 1;

        /// <summary>It is no mana, but a permanent that is tapped to help to pay.</summary>
        public bool IsTapped { get; }

        /// <summary>It is only made after everything with a price, so it cannot pay for a price.</summary>
        public bool IsLast { get; private set; }

        public ComingMana AsLast() => new ComingMana(_unit, Types, IsTapped) { Count = Count, IsLast = true };

        /// <summary>The number of its kind in <see cref="ManaSupply.Kinds"/>.</summary>
        public int Kind { get; set; }

        public ManaUnit As(ManaType type) => _unit.As(type);

        /// <summary>Whether it can always pay for the same things.</summary>
        public bool PaysLike(ComingMana other) => IsTapped == other.IsTapped && IsLast == other.IsLast && _unit.IsHelp == other._unit.IsHelp && _unit.IsSnow == other._unit.IsSnow &&
            _unit.Restriction?.Text == other._unit.Restriction?.Text && Types.SequenceEqual(other.Types);

        /// <summary>Counts what is the same together, because a single land can make thousands.</summary>
        /// <param name="mana">All of it, in the order in which it is made.</param>
        public static List<ComingMana> Join(IEnumerable<ComingMana> mana)
        {
            var joined = new List<ComingMana>();
            foreach (var one in mana)
            {
                var last = joined.Count == 0 ? null : joined[joined.Count - 1];
                if (last != null && last.PaysLike(one) && last._unit.From == one._unit.From && last._unit.IsSameAs(one._unit.As(last._unit.Type))) last.Count += one.Count;
                else joined.Add(one);
            }
            return joined;
        }
    }

    /// <summary>The mana that a mana ability costs now, with everything that changes it, and how much of it is paid with life instead.</summary>
    internal sealed class ManaPrice
    {
        public ManaPrice(ManaCost cost, PaymentTerms terms)
        {
            Cost = cost;
            Terms = terms;
            Count = cost.CountLeast(terms);
            Kind = $"{cost.Text} {terms.ExtraGeneric} {terms.PhyrexianPaidWithLife} {string.Join(",", cost.Symbols.Select(s => string.Concat(s.Types)))}";
        }

        public ManaCost Cost { get; }
        public PaymentTerms Terms { get; }

        /// <summary>How much mana it takes at least.</summary>
        public int Count { get; }
        public int Life => Terms.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol;

        /// <summary>The same mana can pay for prices of the same kind, unless it may only be spent on certain cards.</summary>
        public string Kind { get; }
    }

    /// <summary>One way to use a card for a payment: a mana ability as it would work now, or what the card does for convoke, improvise or delve.</summary>
    internal sealed class CardUse
    {
        public CardUse(CardInstance card, ManaOption option, IReadOnlyList<ComingMana> mana, int life = 0, ManaPrice price = null)
        {
            Card = card;
            Option = option;
            Mana = mana;
            Life = life;
            Price = price;
            Count = mana.Sum(m => m.Count);
            TakesCard = option.TakesCard;
        }

        /// <summary>The card that is used up for it, which is nearly always the one with the ability.</summary>
        public CardInstance Card { get; private set; }

        /// <summary>Whether the card is tapped for it, or leaves the place where it is. Without that it can do the same again, or something else as well.</summary>
        public bool TakesCard { get; private set; }

        /// <summary>The card with the ability if that takes another one, as when Ashnod's Altar sacrifices a creature. Otherwise null.</summary>
        public CardInstance By { get; private set; }

        /// <summary>Whether <see cref="By"/> is used up as well, as when Phyrexian Tower is tapped to sacrifice a creature.</summary>
        public bool TakesBy { get; private set; }
        public ManaOption Option { get; }

        /// <summary>What is used up of the card if it is neither tapped nor sacrificed: one of its counters, or what it can do once each turn. The card can be used once for each part.</summary>
        public (string What, int Number) Part { get; set; }

        /// <summary>All of its mana. What the ability makes itself comes before what other cards add.</summary>
        public IReadOnlyList<ComingMana> Mana { get; private set; }
        public int Count { get; }

        /// <summary>The life that it costs, together with the damage that comes with the mana or a little later.</summary>
        public int Life { get; }

        /// <summary>The types that the player chooses for the mana that the ability itself makes, if what other cards add depends on them.</summary>
        public IReadOnlyList<ManaType> Chosen { get; set; } = Array.Empty<ManaType>();

        /// <summary>The energy that it costs.</summary>
        public int Energy => Option.Extra?.Energy ?? 0;

        /// <summary>The mana that has to be paid first, as on a Signet. Null for an ability that costs none.</summary>
        public ManaPrice Price { get; private set; }

        /// <summary>How much more mana the player has afterwards.</summary>
        public int Gain => Count - (Price?.Count ?? 0);

        /// <summary>The card is sacrificed for it, or because this takes its last counter. By hand it can also be exiled, discarded or returned.</summary>
        public bool Leaves { get; set; }

        /// <summary>An opponent has an ability that triggers then, and hardly to help the player.</summary>
        public bool IsWatched { get; set; }

        /// <summary>The price is only so low if nothing else is used before it.</summary>
        public bool IsFirst { get; private set; }

        /// <summary>Whether a card is tapped for it.</summary>
        public bool Taps(CardInstance card) => (card == Card && TakesCard && (!Leaves || (By == null && Option.TapsSource))) || (card == By && Option.TapsSource);

        /// <summary>Whether a card leaves the place where it is.</summary>
        public bool Removes(CardInstance card) => (card == Card && Leaves) || (card == By && Option.SacrificesSource);

        /// <summary>The same with what is given up for it.</summary>
        /// <param name="card">The card, which can be another one or this one.</param>
        /// <param name="isTapped">Whether it is only tapped. Otherwise it leaves the place where it is.</param>
        public CardUse Taking(CardInstance card, bool isTapped)
        {
            var copy = (CardUse)MemberwiseClone();
            if (card != Card) (copy.Card, copy.By, copy.TakesBy) = (card, Card, TakesCard);
            (copy.TakesCard, copy.Leaves) = (true, !isTapped);
            return copy;
        }

        public CardUse AsFirst(ManaPrice price)
        {
            var copy = (CardUse)MemberwiseClone();
            (copy.Price, copy.IsFirst) = (price, true);
            return copy;
        }

        /// <summary>The same, but only after everything with a price.</summary>
        public CardUse AsLast()
        {
            var copy = (CardUse)MemberwiseClone();
            copy.Mana = Mana.Select(m => m.AsLast()).ToList();
            return copy;
        }

        /// <summary>Whether it costs and brings the same.</summary>
        public bool IsAsGoodAs(CardUse other) => Life == other.Life && Energy == other.Energy && Price?.Kind == other.Price?.Kind && Mana.Count == other.Mana.Count && Mana.Zip(other.Mana, (a, b) => a.Count == b.Count && a.PaysLike(b)).All(s => s);
    }

    /// <summary>A card, or a part of what it can do, that can be used for a payment once, in one of several ways.</summary>
    internal sealed class ManaSource
    {
        private readonly (string, int) _part;

        public ManaSource(IReadOnlyList<CardUse> uses)
        {
            Card = uses[0].Card;
            _part = uses[0].Part;
            Uses = uses;
            Gain = Math.Max(0, uses.Max(u => u.Gain));
        }

        public CardInstance Card { get; }
        public IReadOnlyList<CardUse> Uses { get; }

        /// <summary>Whether this is what a use takes.</summary>
        public bool IsFor(CardUse use) => use.Card == Card && use.Part == _part;

        /// <summary>The most mana that a player can get out of it.</summary>
        public int Gain { get; }
    }

    /// <summary>All that a player can pay with: the mana in the pool, and what their cards could make now.</summary>
    internal sealed class ManaSupply
    {
        private readonly List<ComingMana> _kinds;

        public ManaSupply(IEnumerable<ManaUnit> pool, int energy, IEnumerable<CardUse> uses) : this(new List<ComingMana>(), Count(pool), energy, uses) { }

        /// <param name="kinds">The kinds that are known already. They keep their numbers, so that supplies can share the same uses.</param>
        /// <param name="pool">The mana that the player has.</param>
        /// <param name="energy">See <see cref="Energy"/>.</param>
        /// <param name="uses">What the player could use.</param>
        private ManaSupply(List<ComingMana> kinds, IReadOnlyList<ComingMana> pool, int energy, IEnumerable<CardUse> uses)
        {
            _kinds = kinds;
            Pool = pool;
            Energy = energy;
            Sources = uses.GroupBy(u => (u.Card, u.Part)).Select(g => new ManaSource(g.ToList())).ToList();
            foreach (var mana in Pool.Concat(Sources.SelectMany(s => s.Uses).SelectMany(u => u.Mana)))
            {
                mana.Kind = _kinds.FindIndex(mana.PaysLike);
                if (mana.Kind >= 0) continue;
                mana.Kind = _kinds.Count;
                _kinds.Add(mana);
            }
        }

        public IReadOnlyList<ComingMana> Pool { get; }

        /// <summary>How much energy the player has. All of the uses together can take no more than that.</summary>
        public int Energy { get; }
        public IReadOnlyList<ManaSource> Sources { get; }

        /// <summary>One of each kind of mana there is. All of one kind can pay for the same things.</summary>
        public IReadOnlyList<ComingMana> Kinds => _kinds;

        /// <summary>The most mana that the player can have. No cost above this can be paid.</summary>
        public int Most => Pool.Sum(m => m.Count) + Sources.Sum(s => s.Gain);

        private IEnumerable<CardUse> Uses => Sources.SelectMany(s => s.Uses);

        /// <summary>
        /// For each card that several sources would use up: whether a use does so, because only one of them is possible. That is so when an ability takes
        /// another card. A creature can be tapped for its mana and then be sacrificed for more, but not be sacrificed twice.
        /// </summary>
        public IEnumerable<Func<CardUse, bool>> FindShared()
        {
            var others = Uses.Where(u => u.By != null).ToList();
            foreach (var by in others.Where(u => u.TakesBy).Select(u => u.By).Distinct()) yield return use => (use.By == by && use.TakesBy) || (use.Card == by && use.TakesCard && use.Part.What == null);
            // What helps to pay has to be there until the end, too.
            bool IsGone(CardUse use) => use.Leaves || use.Option.Help != null;
            foreach (var card in others.Where(u => u.Leaves).Select(u => u.Card).Distinct().Where(c => Sources.Count(s => s.Card == c && s.Uses.Any(IsGone)) > 1)) yield return use => use.Card == card && IsGone(use);
        }

        /// <summary>The same without some of the uses.</summary>
        public ManaSupply Only(Func<CardUse, bool> keep) => Uses.All(keep) ? this : new ManaSupply(_kinds.ToList(), Pool, Energy, Uses.Where(keep));

        /// <summary>The same with some more. Cards that are there already can then be used in one way or the other.</summary>
        public ManaSupply With(IEnumerable<CardUse> uses) => new ManaSupply(_kinds.ToList(), Pool, Energy, Uses.Concat(uses));

        /// <summary>What is there after a payment.</summary>
        public ManaSupply After(ManaPlan plan) => new ManaSupply(_kinds.ToList(), Count(plan.Left), Energy - plan.Uses.Sum(u => u.Use.Energy), Uses.Where(use => plan.Uses.All(u => u.Use.Card != use.Card || (u.Use.Part != use.Part && !u.Use.Leaves))));

        private static List<ComingMana> Count(IEnumerable<ManaUnit> pool) => ComingMana.Join(pool.Select(unit => new ComingMana(unit, new[] { unit.Type })));
    }

    /// <summary>How a cost is paid.</summary>
    internal sealed class ManaPlan
    {
        public ManaPlan(IReadOnlyList<(CardUse, ManaOption)> uses, IReadOnlyList<ManaUnit> payment, IReadOnlyList<ManaUnit> left, long weight)
        {
            Uses = uses;
            Payment = payment;
            Left = left;
            Weight = weight;
        }

        /// <summary>The mana abilities to use, in this order, and then the cards that help to pay. The options also say what is decided meanwhile.</summary>
        public IReadOnlyList<(CardUse Use, ManaOption Option)> Uses { get; }

        /// <summary>The mana to spend on the cost, with what helps to pay.</summary>
        public IReadOnlyList<ManaUnit> Payment { get; }

        /// <summary>The mana that will be left in the pool.</summary>
        public IReadOnlyList<ManaUnit> Left { get; }

        /// <summary>What it means to the player. The less, the better.</summary>
        public long Weight { get; }

        /// <summary>The same uses, but the cost is paid as it is with any other mana in a pool. Null if something that was tapped or exiled would be left over.</summary>
        /// <param name="cost">The mana cost.</param>
        /// <param name="terms">What changes the cost, and what the mana is for.</param>
        /// <param name="before">What the player has now. That comes first, in the same order.</param>
        public ManaPlan PayingFor(ManaCost cost, PaymentTerms terms, ManaPool before)
        {
            var (pool, first) = (new ManaPool(), before.Units.ToList());
            int FindPlace(ManaUnit unit) => first.FindIndex(unit.IsSameAs) is var place && place < 0 ? first.Count : place;
            foreach (var unit in Payment.Concat(Left).OrderBy(FindPlace)) pool.Add(unit);
            if (!cost.TryPay(pool, terms, out var payment)) return null;
            pool.Spend(payment);
            return pool.Units.Any(u => u.IsHelp) ? null : new ManaPlan(Uses, payment, pool.Units.ToList(), Weight);
        }
    }
}
