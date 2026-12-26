using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// A cost that takes any number of cards which have to be something together, such as "exile any number of other cards from your
    /// graveyard with four or more card types among them". The player picks one after the other and says when it is enough.
    /// </summary>
    internal sealed class CostGathering
    {
        private readonly Func<IReadOnlyList<CardInstance>, EffectContext, bool> _isEnough;

        /// <param name="text">For the player, such as "historic cards with total mana value 30 or greater".</param>
        /// <param name="kind">What happens to the cards, which also says where they are.</param>
        /// <param name="cards">Which cards can be picked.</param>
        /// <param name="isEnough">Whether these are enough. More cards must never be too many, except for <see cref="IsOfTotalX"/>.</param>
        public CostGathering(string text, CostKind kind, CardFilter cards, Func<IReadOnlyList<CardInstance>, EffectContext, bool> isEnough)
        {
            Text = text;
            Kind = kind;
            Cards = cards;
            _isEnough = isEnough;
        }

        public string Text { get; }
        public CostKind Kind { get; }
        public CardFilter Cards { get; }

        /// <summary>For "up to three permanents".</summary>
        public Func<EffectContext, int> Most { get; set; }

        /// <summary>For "one or more artifacts with total mana value X".</summary>
        public bool IsOfTotalX { get; set; }

        public bool IsEnough(IReadOnlyList<CardInstance> chosen, EffectContext context) =>
            IsOfTotalX ? chosen.Count > 0 && chosen.Sum(c => c.ManaValue) == context.X : _isEnough(chosen, context);

        /// <summary>Whether enough of them can be found among the cards that are left.</summary>
        public bool CanComplete(IReadOnlyList<CardInstance> chosen, IReadOnlyList<CardInstance> left, EffectContext context)
        {
            if (!IsOfTotalX) return _isEnough(chosen.Concat(left).ToList(), context);
            if (context.IsXOpen) return chosen.Count + left.Count > 0;
            var missing = context.X - chosen.Sum(c => c.ManaValue);
            return chosen.Count > 0 && missing == 0 || missing >= 0 && FindTotals(left).Contains(missing);
        }

        /// <summary>The cards that can be picked next.</summary>
        public List<CardInstance> FindNext(IReadOnlyList<CardInstance> chosen, IReadOnlyList<CardInstance> left, EffectContext context) =>
            chosen.Count >= (Most?.Invoke(context) ?? int.MaxValue) ? new List<CardInstance>()
                : left.Where(c => CanComplete(chosen.Append(c).ToList(), left.Where(o => o != c).ToList(), context)).ToList();

        /// <summary>The mana values that one or more of these cards can have together.</summary>
        public static HashSet<int> FindTotals(IEnumerable<CardInstance> cards)
        {
            var totals = new HashSet<int>();
            foreach (var value in cards.Select(c => c.ManaValue)) totals.UnionWith(totals.Select(t => t + value).Append(value).ToList());
            return totals;
        }
    }
}
