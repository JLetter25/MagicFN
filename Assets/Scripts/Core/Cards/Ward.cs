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
            if (!match.Success) return null;

            var cost = match.Groups["mana"].Success ? Cost.OfMana(match.Groups["mana"].Value)
                : match.Groups["life"].Success ? new Cost { Life = int.Parse(match.Groups["life"].Value) }
                : new Cost { DiscardCount = 1 };
            // The player in the event is whoever controls the spell or ability.
            return new TriggeredAbility(keyword, new TriggerCondition(TriggerType.BecomesTarget, TriggerSubject.Source),
                new Mode(keyword, new UnlessPays(PlayerSet.TriggerPlayer, cost, new CounterTriggeringItem())));
        }
    }
}
