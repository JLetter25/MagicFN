using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Commander.Core.Cards
{
    /// <summary>Small changes that make texts from cards fit into a question.</summary>
    public static class Wording
    {
        // "creatures and/or planeswalkers", but not "Plains" or "colorless", and not what is counted, as in "less than or equal to the number of lands you control".
        private static readonly Regex Plural = new Regex(@"(?<!\bnumber of (?:[a-z]+ )?)\b(?<one>card|creature|permanent|land|artifact|enchantment|token|planeswalker|spell|player|opponent)s\b", RegexOptions.CultureInvariant);
        // Where a text stops naming things and begins to say more about them.
        private static readonly Regex MoreAboutThem = new Regex(@" (?:you|with|without|that|which|of|from|in|on|other|owned|exiled|an?)\b.*$", RegexOptions.CultureInvariant);
        private static readonly Regex EachNoun = new Regex(@"(?<noun>[A-Za-z]+)(?=(?:,? (?:and/or|or|and) |, |$))", RegexOptions.CultureInvariant);

        /// <summary>"land cards" becomes "a land card", for choosing one at a time.</summary>
        public static string One(string things)
        {
            var one = Plural.Replace(things, "${one}");
            var first = one.Split(' ')[0].ToLowerInvariant();
            return new[] { "a", "an", "another", "any", "the", "one", "this", "that", "target", "each" }.Contains(first) ? one : AddArticle(one);
        }

        /// <summary>"artifact or creature you control" becomes "artifacts or creatures you control". What is about several already stays as it is.</summary>
        public static string Several(string things)
        {
            var more = MoreAboutThem.Match(things);
            var what = more.Success ? things.Substring(0, more.Index) : things;
            if (what.Split(' ').Any(Subtypes.IsPlural)) return things;
            var last = what.Substring(what.LastIndexOf(' ') + 1);
            // In "artifact or creature card" only the last word is about all of them.
            var several = last == "card" || last == "token" ? what + "s" : EachNoun.Replace(what, m => Subtypes.Pluralize(m.Value));
            return several + more.Value;
        }

        public static string AddArticle(string thing) => thing.StartsWith("other ", StringComparison.Ordinal) ? "an" + thing : (thing.Length > 0 && "aeiouAEIOU".IndexOf(thing[0]) >= 0 ? "an " : "a ") + thing;

        /// <summary>For example "1 card" or "2 cards".</summary>
        public static string Count(int number, string thing) => number == 1 ? $"1 {thing}" : $"{number} {thing}s";

        private static readonly string[] Numbers = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };

        /// <summary>"two" for 2, as rules text writes it.</summary>
        public static string Number(int number) => number >= 0 && number < Numbers.Length ? Numbers[number] : number.ToString();

        public static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

        /// <summary>Long texts end after the last whole word that fits.</summary>
        public static string Shorten(string text, int most)
        {
            if (text.Length <= most) return text;
            var end = text.LastIndexOf(' ', most);
            return text.Substring(0, end > 0 ? end : most).TrimEnd(',', '.', ';') + "\u2026";
        }

        private static readonly Regex Limit = new Regex(@"(?<=[.:] )Activate only (?!as a sorcery\.|once each turn\.|as a sorcery and only once each turn\.)[^.]+\.", RegexOptions.CultureInvariant);

        /// <summary>"Activate only if you control a Swamp." in the text of an ability, or null.</summary>
        internal static string FindLimit(string text) => Limit.Match(text) is { Success: true } limit ? limit.Value : null;

        /// <summary>"Pay {2}" and "Pay 2 life", but "Sacrifice a creature".</summary>
        public static string DescribePayment(string cost) => cost[0] == '{' || char.IsDigit(cost[0]) ? "Pay " + cost : Capitalize(cost);

        /// <summary>"Kicker ({2} more)", "Flashback {1}{U}, pay 3 life" or "Evoke: exile a white card from your hand", for one way to cast a card.</summary>
        /// <param name="name">What the way is called. Some have no name but what they cost.</param>
        /// <param name="mana">The mana that is paid instead of the mana cost, or null.</param>
        /// <param name="extra">What else is paid, or null.</param>
        /// <param name="isOnTop">Whether the mana cost is paid as well.</param>
        internal static string DescribeWay(string name, string mana, string extra, bool isOnTop)
        {
            var costs = string.Join(", ", new[] { mana, extra }.Where(c => !string.IsNullOrEmpty(c)));
            if (costs.Length == 0) return name;
            // "3 life" and "energy" among other costs are something to do as well.
            var does = Life.Replace(costs, "pay $0");
            var isMana = OnlyMana.IsMatch(costs);
            if (name.Equals(costs, StringComparison.OrdinalIgnoreCase)) return isMana ? $"Pay {costs}{(isOnTop ? " more" : "")}" : Capitalize(does);
            if (name.EndsWith(costs, StringComparison.OrdinalIgnoreCase)) return name;
            if (name == "Alternative cost") return $"Instead of its mana cost: {does}";
            return isOnTop ? $"{name} ({does}{(isMana ? " more" : "")})" : $"{name}{(costs[0] == '{' ? "" : ":")} {does}";
        }

        private static readonly Regex Life = new Regex(@"(?<=^|, )(?:(?:\d+|X) (?:life|energy)|life equal to)\b", RegexOptions.CultureInvariant);
        private static readonly Regex OnlyMana = new Regex(@"^(?:\{[^}]+\})+$", RegexOptions.CultureInvariant);
    }
}
