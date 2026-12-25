using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// What "craft with ..." asks for (702.167). The player picks one card after the other, and is only offered those that leave a way
    /// to find the rest.
    /// </summary>
    internal sealed class CraftMaterials
    {
        private readonly IReadOnlyList<CardFilter> _each;

        /// <param name="text">For the player, such as "two creatures".</param>
        /// <param name="each">What has to be found, one entry for each card.</param>
        public CraftMaterials(string text, IReadOnlyList<CardFilter> each)
        {
            Text = text;
            _each = each;
        }

        public string Text { get; }

        /// <summary>For "one or more": the player can go on with cards like the last one.</summary>
        public bool OrMore { get; set; }

        /// <summary>For "two that share a card type".</summary>
        public bool ShareCardType { get; set; }

        public bool IsComplete(int chosen) => chosen >= _each.Count;

        /// <summary>The cards that can be picked next.</summary>
        public List<CardInstance> FindNext(IReadOnlyList<CardInstance> chosen, IReadOnlyList<CardInstance> cards, EffectContext context)
        {
            if (IsComplete(chosen.Count)) return OrMore ? cards.Where(c => _each[_each.Count - 1].Matches(c, context)).ToList() : new List<CardInstance>();
            return cards.Where(c => Fits(c, chosen, context) && CanComplete(chosen.Append(c).ToList(), cards.Where(o => o != c).ToList(), context)).ToList();
        }

        /// <summary>Whether everything that is still missing can be found among these cards.</summary>
        public bool CanComplete(IReadOnlyList<CardInstance> chosen, IReadOnlyList<CardInstance> cards, EffectContext context)
        {
            if (IsComplete(chosen.Count)) return true;
            // With the same words for all of them it is enough to count.
            if (!ShareCardType && _each.All(f => f == _each[0])) return cards.Count(c => _each[0].Matches(c, context)) >= _each.Count - chosen.Count;
            return cards.Any(c => Fits(c, chosen, context) && CanComplete(chosen.Append(c).ToList(), cards.Where(o => o != c).ToList(), context));
        }

        private bool Fits(CardInstance card, IReadOnlyList<CardInstance> chosen, EffectContext context) => _each[chosen.Count].Matches(card, context) &&
            (!ShareCardType || chosen.All(c => OracleParser.CardTypes.Any(t => c.Effective.HasType(t) && card.Effective.HasType(t))));
    }
}
