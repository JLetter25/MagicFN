using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.State
{
    /// <summary>
    /// Questions about the names of several cards (201.2). A split card has two names, and something face down has none, so it has neither
    /// the same name as something else nor a different one.
    /// </summary>
    internal static class CardNames
    {
        /// <summary>The cards under each name that they have.</summary>
        public static IEnumerable<IGrouping<string, CardInstance>> Group(IEnumerable<CardInstance> cards) =>
            cards.SelectMany(c => c.Names.Select(n => (Name: n, Card: c))).GroupBy(p => p.Name, p => p.Card);

        /// <summary>Whether a card can join others, so that all of them have different names.</summary>
        public static bool IsNew(CardInstance card, IEnumerable<CardInstance> others) => card.Names.Count > 0 && !others.Any(card.HasNameOf);

        /// <summary>The most cards among these that all have different names.</summary>
        public static int CountDifferent(IEnumerable<CardInstance> cards)
        {
            var names = new HashSet<string>();
            var count = 0;
            // What has two names can stand in the way of two others, so it comes last.
            foreach (var card in cards.Where(c => c.Names.Count > 0).OrderBy(c => c.Names.Count))
            {
                if (card.Names.Any(names.Contains)) continue;
                names.UnionWith(card.Names);
                count++;
            }
            return count;
        }
    }
}
