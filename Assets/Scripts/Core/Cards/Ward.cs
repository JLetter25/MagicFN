using System;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// Ward is written as a keyword so that it can be granted like one, but works as a triggered ability: "Ward
    /// {2}", "Ward 3 life", "Ward discard".
    /// </summary>
    internal static class Ward
    {
        private static readonly Regex Text = new Regex(@"^Ward (?:(?<mana>(?:\{[^}]+\})+)|(?<life>\d+) life|(?<discard>discard))$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <returns>The ability, or null when the keyword is not ward.</returns>
        public static TriggeredAbility Parse(string keyword)
        {
            if (!keyword.StartsWith(Keyword.Ward, StringComparison.OrdinalIgnoreCase)) return null;
            var match = Text.Match(keyword);
            if (!match.Success)
            {
                // "Ward—Sacrifice a creature." and other costs, which are written in the keyword as on the card.
                var other = keyword.Length > Keyword.Ward.Length + 1 && keyword[Keyword.Ward.Length] == '—' ? ParseCost(keyword.Substring(Keyword.Ward.Length + 1)) : null;
                return other == null ? null : Create(keyword, other);
            }

            var cost = match.Groups["mana"].Success ? Cost.OfMana(match.Groups["mana"].Value)
                : match.Groups["life"].Success ? new Cost { Life = int.Parse(match.Groups["life"].Value) }
                : new Cost { DiscardCount = 1 };
            return Create(keyword, cost);
        }

        /// <summary>A cost that ward can have, or null when it is not understood.</summary>
        public static Cost ParseCost(string text)
        {
            var cost = OracleParser.ParseCostText(text) ?? OracleParser.ParseCostText(text, isSeldom: true) ?? OracleParser.ParseCostText(text, isSeldom: true, isLast: true);
            return cost == null || cost.HasX || cost.TapsSource || cost.SacrificesSource || cost.RemovesCounterType != null ? null : cost;
        }

        private static TriggeredAbility Create(string keyword, Cost cost)
        {
            // The player in the event is whoever controls the spell or ability.
            return new TriggeredAbility(keyword, new TriggerCondition(TriggerType.BecomesTarget, TriggerSubject.Source),
                new Mode(keyword, new UnlessPays(PlayerSet.TriggerPlayer, cost, new CounterTriggeringItem())));
        }
    }
}
